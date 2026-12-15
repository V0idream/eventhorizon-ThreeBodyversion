using Combat.Collision;
using Combat.Component.Body;
using Combat.Component.Engine;
using Combat.Component.Features;
using Combat.Component.Ship;
using Combat.Component.Stats;
using Combat.Component.Systems;
using Combat.Component.Triggers;
using Combat.Component.Unit.Classification;
using Combat.Component.View;
using UnityEngine;

namespace Combat.Component.Ship.Effects
{
    // One status of each kind per target, including its recovery window. More guns
    // improve coverage across a fleet, but cannot multiply a single-target lock.
    public sealed class FactionTacticalEffect : IShipEffect
    {
        public const int FirstAmmo = 922;
        public readonly int Kind;
        private readonly IShip _source;
        private readonly Vector2 _anchor;
        private readonly float _power;
        private float _age;
        private bool _ended, _triggered;
        private GameObject _visual;
        private LineRenderer _line;
        public static int VisualCount => FactionTacticalVisualLease.ActiveCount;
        public float Duration => Kind == 1 ? 2f : Kind == 3 ? 2.5f : Kind == 4 ? 4f : 3f;
        public bool IsActive => !_ended && _age < Duration;
        public bool IsAlive => !_ended && _age < Duration + 3f;
        public Vector2 Anchor => _anchor;
        public bool Triggered => _triggered;

        private FactionTacticalEffect(IShip source, IShip target, int kind, float power)
        { _source = source; Kind = kind; _power = Mathf.Max(0, power); _anchor = target.Body.WorldPosition(); }

        public static bool Apply(IShip source, IShip target, int ammunition, float power)
        {
            int kind = ammunition - FirstAmmo;
            if (kind < 0 || kind > 4 || !Valid(source, target)) return false;
            foreach (var old in target.Effects.All)
                if (old is FactionTacticalEffect status && status.Kind == kind && status.IsAlive) return false;
            var effect = new FactionTacticalEffect(source, target, kind, power);
            target.AddEffect(effect);
            if (kind == 1) RadarStatus.TryApplyEmpJammed(target, 2f, 0f, source);
            return true;
        }

        private static bool Valid(IShip source, IShip target) => source != null && target != null && source != target &&
            source.Stats.IsAlive && target.Stats.IsAlive && source.State == Combat.Unit.UnitState.Active &&
            target.State == Combat.Unit.UnitState.Active && CombatRelations.AreEnemies(source.Type, target.Type) &&
            !target.Features.ImmuneToEffects && !ShipStats.IsFourDimensionalUnit(target) &&
            !SmallUniverseTransitEffect.IsInTransit(target) && !SmallUniverseTransitEffect.IsInTransit(source);

        public void UpdatePhysics(IShip ship, float elapsedTime)
        {
            if (_ended) return;
            if (!Valid(_source, ship)) { _ended = true; return; }
            float step = Mathf.Min(Mathf.Max(0, elapsedTime), Mathf.Max(0, Duration - _age));
            _age += Mathf.Max(0, elapsedTime);
            if (step <= 0) return;
            var delta = _source.Body.WorldPosition() - ship.Body.WorldPosition();
            if ((Kind == 0 && delta.magnitude > 350) || (Kind == 4 && delta.magnitude > 190))
            { _age = Duration; return; }
            switch (Kind)
            {
                case 0: // Harpoon: spring traction weakens naturally against heavy hulls.
                    float massFactor = Mathf.Clamp(30f / Mathf.Sqrt(Mathf.Max(1, ship.Body.Weight)), .1f, 1f);
                    ship.Body.ApplyAcceleration((delta.normalized * 18f - ship.Body.Velocity * .35f) * massFactor * step);
                    break;
                case 1: // Only energy actually removed can be recovered; empty batteries yield nothing.
                    float available = Mathf.Min(ship.Stats.Energy.Value, _power * step);
                    float drained = ship.Stats.Energy.Get(available);
                    _source.Stats.Energy.Get(-Mathf.Max(0, drained) * .3f);
                    break;
                case 2: // A rest note marks a place; crossing its boundary triggers exactly once.
                    if (!_triggered && Vector2.Distance(ship.Body.WorldPosition(), _anchor) > 12f)
                    {
                        _triggered = true;
                        ship.Affect(new Impact { EnergyDamage = _power }, _source);
                        ship.Body.ApplyAcceleration(-ship.Body.Velocity * .65f);
                    }
                    break;
                case 3: // Telegraph remains at the original impact point, so movement can evade it.
                    if (_age >= Duration && !_triggered)
                    {
                        _triggered = true;
                        if (Vector2.Distance(ship.Body.WorldPosition(), _anchor) <= 18f)
                            ship.Affect(new Impact { EnergyDamage = _power }, _source);
                    }
                    break;
                case 4: // Reclamation repairs from actual hull loss, never shield hits or overkill.
                    float before = ship.Stats.Armor.Value;
                    ship.Affect(new Impact { CorrosiveDamage = _power * step }, _source);
                    float lost = Mathf.Max(0, before - ship.Stats.Armor.Value);
                    if (lost > 0) _source.Affect(new Impact { Repair = lost * .4f }, _source);
                    break;
            }
        }

        public void UpdateView(IShip ship, float elapsedTime)
        {
            if (!IsActive) { ReleaseVisual(); return; }
            if (_visual == null)
            {
                if (VisualCount >= 48) return;
                _visual = new GameObject("Faction tactical status " + Kind, typeof(FactionTacticalVisualLease));
                _line = _visual.AddComponent<LineRenderer>(); _line.sharedMaterial = CombatVisualMaterials.Glow;
                _line.useWorldSpace = true; _line.sortingOrder = 48; _line.numCapVertices = 3;
            }
            var color = ModProjectileVisual.Tint(FirstAmmo + Kind);
            color.a = .65f + .2f * Mathf.Sin(_age * 7);
            _line.startColor = _line.endColor = color;
            _line.startWidth = _line.endWidth = Kind == 4 ? .5f : .3f;
            bool tether = Kind == 0 || Kind == 4;
            _line.positionCount = tether ? 17 : 65;
            var target = ship.Body.WorldPosition();
            var origin = tether ? _source.Body.WorldPosition() : (Kind == 1 ? target : _anchor);
            for (int i = 0; i < _line.positionCount; i++)
            {
                float fraction = i / (float)(_line.positionCount - 1);
                Vector2 p;
                if (tether)
                {
                    var direction = target - origin;
                    var normal = new Vector2(-direction.y, direction.x).normalized;
                    p = Vector2.Lerp(origin, target, fraction) + normal * Mathf.Sin(fraction * Mathf.PI) * Mathf.Sin(fraction * 25 - _age * 9) * .65f;
                }
                else
                {
                    float radius = Kind == 2 ? 12 : Kind == 3 ? 18 : Mathf.Max(2, ship.Body.WorldScale());
                    float angle = fraction * Mathf.PI * 2;
                    if (Kind == 1) radius *= 1 + .18f * Mathf.Cos(angle * 3 + _age * 5);
                    p = origin + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                }
                _line.SetPosition(i, new Vector3(p.x, p.y, 0));
            }
        }
        private void ReleaseVisual()
        {
            if (_visual == null) return;
            _visual.SetActive(false); Object.Destroy(_visual); _visual = null; _line = null;
        }
        public void Dispose() { _ended = true; ReleaseVisual(); }
        public IEngineModification EngineModification => null;
        public IFeaturesModification FeaturesModification => null;
        public ISystemsModification SystemsModification => null;
        public IStatsModification StatsModification => null;
        public IUnitAction UnitAction => null;
    }

    // Scene unload may destroy the renderer before the ship's managed effects.
    // Count native object leases here so that order cannot exhaust the next battle's budget.
    public sealed class FactionTacticalVisualLease : MonoBehaviour
    {
        public static int ActiveCount { get; private set; }
        private bool _counted;
        private void OnEnable() { if (!_counted) { _counted = true; ActiveCount++; } }
        private void OnDisable() { if (_counted) { _counted = false; ActiveCount--; } }
        private void OnDestroy() => OnDisable();
    }
}
