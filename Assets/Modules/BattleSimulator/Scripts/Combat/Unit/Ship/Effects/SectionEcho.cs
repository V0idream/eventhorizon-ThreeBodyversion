using Combat.Collision;
using Combat.Collision.Manager;
using Combat.Component.Body;
using Combat.Component.Engine;
using Combat.Component.Features;
using Combat.Component.Ship;
using Combat.Component.Ship.Effects;
using Combat.Component.Stats;
using Combat.Component.Systems;
using Combat.Component.Triggers;
using Combat.Component.Unit;
using Combat.Component.Unit.Classification;
using Combat.Scene;
using Combat.Unit;
using UnityEngine;

namespace Combat.Collision.Behaviour.Action
{
    public sealed class SectionCollisionAction : ICollisionAction
    {
        private readonly IShip _owner;
        private readonly int _ammo;
        private readonly float _power;
        private bool _used;
        public SectionCollisionAction(IShip owner, int ammo, float power)
        { _owner = owner; _ammo = ammo; _power = power; }
        public void Invoke(IUnit self, IUnit target, CollisionData collision, ref Impact outgoing, ref Impact incoming)
        {
            if (_used || !collision.IsNew || target is not IShip ship) return;
            _used = SectionEcho.Apply(_owner, ship, _ammo, _power);
        }
        public void Dispose() { }
    }
}

namespace Combat.Component.Ship.Effects
{
    // One instance per target per family. This is additional to the direct
    // hit; moving the firing ship cannot move an already telegraphed section.
    public sealed class SectionEcho : IShipEffect
    {
        private readonly IShip _source;
        private readonly float _power;
        private readonly bool _fold;
        private float _age;
        private bool _closed, _ended;
        private OrbitLight.Ticket _guide;
        public readonly Vector2 Near, Far;
        public bool Triggered { get; private set; }
        public float Duration => _fold ? 1.6f : 1.2f;
        public bool IsAlive => !_ended && _age < Duration + 2f;
        public const float Radius = 7f, Gap = 24f, SafeRadius = 5f, Boundary = 33f;

        private SectionEcho(IShip source, IShip target, int ammo, float power)
        {
            _source = source;
            _fold = ammo == 934 || ammo == 940 || ammo == 941;
            _power = power * (ammo == 931 || ammo == 934 ? 2.5f : ammo == 941 ? .40f : .80f);
            Near = target.Body.WorldPosition();
            var direction = target.Body.WorldVelocity();
            if (direction.sqrMagnitude < .25f) direction = BattlefieldGeometry.Delta(source.Body.WorldPosition(), Near);
            if (direction.sqrMagnitude < .001f) direction = Vector2.right;
            Far = Near + direction.normalized * Gap;
        }

        private static bool Valid(IShip source, IShip target) => source != null && target != null &&
            source != target && source.State == UnitState.Active && target.State == UnitState.Active &&
            source.Stats?.IsAlive == true && target.Stats?.IsAlive == true && target.Effects != null &&
            CombatRelations.AreEnemies(source.Type, target.Type) &&
            source.Specification?.Stats?.ShipModel?.Faction?.Id.Value == 27 && ShipStats.IsFourDimensionalUnit(source) &&
            !target.Features.ImmuneToEffects && !SmallUniverseTransitEffect.IsInTransit(target) &&
            !SmallUniverseTransitEffect.IsInTransit(source);

        public static bool Uses(int ammo) => (ammo >= 931 && ammo <= 934) || ammo == 940 || ammo == 941;

        public static bool Apply(IShip source, IShip target, int ammo, float power)
        {
            if (!Uses(ammo) || !(power > 0) || !Valid(source, target)) return false;
            bool fold = ammo == 934 || ammo == 940 || ammo == 941;
            foreach (var old in target.Effects.All)
                if (old is SectionEcho mark && mark._fold == fold && mark.IsAlive) return false;
            target.AddEffect(new SectionEcho(source, target, ammo, power));
            return true;
        }

        public void UpdatePhysics(IShip ship, float seconds)
        {
            if (_ended || seconds <= 0) return;
            _age += seconds;
            if (_closed) return;
            if (!Valid(_source, ship)) { Dispose(); return; }
            if (_age < Duration) return;
            _closed = true;
            _guide.Stop();
            var here = ship.Body.WorldPosition();
            var move = BattlefieldGeometry.Delta(here, Near);
            float d = move.sqrMagnitude;
            Triggered = _fold ? d > SafeRadius * SafeRadius && d <= Boundary * Boundary :
                d <= Radius * Radius || BattlefieldGeometry.SqrDistance(here, Far) <= Radius * Radius;
            var center = here + move;
            OrbitLight.Show(_fold ? 941 : 931, center, center + Far - Near, Triggered ? 2 : 3);
            if (!Triggered) return;
            if (_fold) ship.Body.Move(center);
            // Go through the actual hull/source conversion; never bypass transit,
            // owner attribution, telemetry or the target's combat callbacks.
            ship.Affect(new Impact { EnergyDamage = _power }, _source);
        }

        public void UpdateView(IShip ship, float seconds)
        {
            if (_ended || _closed) return;
            var center = BattlefieldGeometry.NearestEquivalent(ship.Body.WorldPosition(), Near);
            _guide = OrbitLight.Track(_guide, _fold ? 941 : 931, center, center + Far - Near, _age / Duration);
        }

        public void Dispose() { _ended = true; _guide.Stop(); }
        public IEngineModification EngineModification => null;
        public IFeaturesModification FeaturesModification => null;
        public ISystemsModification SystemsModification => null;
        public IStatsModification StatsModification => null;
        public IUnitAction UnitAction => null;
    }
}
