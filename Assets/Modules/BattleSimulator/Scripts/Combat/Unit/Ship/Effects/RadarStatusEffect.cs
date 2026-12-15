using Combat.Component.Engine;
using Combat.Unit;
using Combat.Component.Features;
using Combat.Component.Ship;
using Combat.Component.Stats;
using Combat.Component.Systems;
using Combat.Component.Systems.Weapons;
using Combat.Component.Triggers;
using Combat.Component.Unit;
using Combat.Component.Unit.Classification;
using System.Collections.Generic;
using UnityEngine;

namespace Combat.Component.Ship.Effects
{
    public enum RadarStatusKind
    {
        Jammed,
        Stealthed,
    }

    public sealed class RadarStatusEffect : IShipEffect, IFeaturesModification
    {
        public RadarStatusEffect(RadarStatusKind kind, float duration, float energyDrainPerSecond = 0f,
            float maximumActiveDuration = 0f, float immunityDuration = 0f)
        {
            _kind = kind;
            _remaining = Mathf.Max(0f, duration);
            _energyDrainPerSecond = Mathf.Max(0f, energyDrainPerSecond);
            _maximumActiveDuration = Mathf.Max(0f, maximumActiveDuration);
            _immunityDuration = Mathf.Max(0f, immunityDuration);
            if (_maximumActiveDuration > 0f)
                _remaining = Mathf.Min(_remaining, _maximumActiveDuration);
        }

        public RadarStatusKind Kind => _kind;
        public bool IsAlive => _remaining > 0f || _immunityRemaining > 0f;
        public bool IsStatusActive => _remaining > 0f;
        public bool IsEmpLimited => _maximumActiveDuration > 0f;

        public void Refresh(float duration, float energyDrainPerSecond = 0f)
        {
            // Strategic effects such as the Sophon use the unrestricted path.
            // If one arrives during ordinary EMP immunity it deliberately
            // overrides that immunity instead of inheriting the EMP cap.
            _maximumActiveDuration = 0f;
            _immunityDuration = 0f;
            _immunityRemaining = 0f;
            _activeDuration = 0f;
            _remaining = Mathf.Max(_remaining, Mathf.Max(0f, duration));
            _energyDrainPerSecond = Mathf.Max(_energyDrainPerSecond, Mathf.Max(0f, energyDrainPerSecond));
        }

        public bool TryRefreshEmp(float duration, float energyDrainPerSecond)
        {
            if (!IsEmpLimited || _immunityRemaining > 0f)
                return false;

            var available = Mathf.Max(0f, _maximumActiveDuration - _activeDuration);
            if (available <= 0f)
                return false;

            _remaining = Mathf.Min(Mathf.Max(_remaining, Mathf.Max(0f, duration)), available);
            _energyDrainPerSecond = Mathf.Max(_energyDrainPerSecond, Mathf.Max(0f, energyDrainPerSecond));
            return _remaining > 0f;
        }

        public void UpdatePhysics(IShip ship, float elapsedTime)
        {
            var deltaTime = Mathf.Max(0f, elapsedTime);
            if (_remaining > 0f)
            {
                var available = IsEmpLimited
                    ? Mathf.Max(0f, _maximumActiveDuration - _activeDuration)
                    : _remaining;
                var appliedTime = Mathf.Min(_remaining, Mathf.Min(deltaTime, available));
                _remaining -= appliedTime;
                _activeDuration += appliedTime;

                if (_kind == RadarStatusKind.Jammed && _energyDrainPerSecond > 0f)
                    ship.Stats.Energy.Get(_energyDrainPerSecond * appliedTime);

                if (IsEmpLimited && (_remaining <= 0f || _activeDuration >= _maximumActiveDuration))
                {
                    _remaining = 0f;
                    _immunityRemaining = _immunityDuration;
                }
                return;
            }

            if (_immunityRemaining > 0f)
                _immunityRemaining = Mathf.Max(0f, _immunityRemaining - deltaTime);
        }

        public void UpdateView(IShip ship, float elapsedTime) { }
        public void Dispose() { }

        public bool TryApplyModification(ref FeaturesData data)
        {
            if (!IsStatusActive)
                return false;

            if (_kind == RadarStatusKind.Stealthed)
                data.TargetPriority = TargetPriority.None;

            return true;
        }

        public IEngineModification EngineModification => null;
        public IFeaturesModification FeaturesModification => _kind == RadarStatusKind.Stealthed ? this : null;
        public ISystemsModification SystemsModification => null;
        public IStatsModification StatsModification => null;
        public IUnitAction UnitAction => null;

        private readonly RadarStatusKind _kind;
        private float _remaining;
        private float _energyDrainPerSecond;
        private float _maximumActiveDuration;
        private float _immunityDuration;
        private float _activeDuration;
        private float _immunityRemaining;
    }

    // CombatCamera owns the camera and is the sole publisher.  AI jobs can
    // read this immutable-for-the-read snapshot, never UnityEngine.Camera.
    // A new battle gets a new sight, including after a quick restart.
    internal sealed class CombatSight
    {
        private readonly object _sync = new();
        private Matrix4x4 _clip;
        private Rect _viewport;
        private bool _ready;

        public void Publish(UnityEngine.Camera camera)
        {
            if (camera == null || !camera.isActiveAndEnabled ||
                camera.pixelWidth <= 0 || camera.pixelHeight <= 0)
            {
                lock (_sync) _ready = false;
                return;
            }
            var clip = camera.projectionMatrix * camera.worldToCameraMatrix;
            var viewport = camera.rect;
            lock (_sync)
            {
                _clip = clip;
                _viewport = viewport;
                _ready = true;
            }
        }

        public bool Contains(Vector2 point)
        {
            Matrix4x4 m;
            Rect rect;
            lock (_sync)
            {
                if (!_ready) return false;
                m = _clip;
                rect = _viewport;
            }
            // Test the actual rendered centre, not the radar radius, desired
            // zoom, or an offscreen copy in the toroidal simulation.
            var p = m * new Vector4(point.x, point.y, 0, 1);
            // Round-off margin under .01 pixels even at 4K. Exactly on the edge is visible.
            const float edge = 0.000002f;
            if (!(p.w > 0f && Mathf.Abs(p.x) <= p.w * (1 + edge) && Mathf.Abs(p.y) <= p.w * (1 + edge) &&
                  Mathf.Abs(p.z) <= p.w)) return false;
            var x = rect.x + rect.width * (.5f + .5f * p.x / p.w);
            var y = rect.y + rect.height * (.5f + .5f * p.y / p.w);
            return x >= -edge && x <= 1 + edge && y >= -edge && y <= 1 + edge;
        }
    }

    public static class RadarStatus
    {
        public static bool IsJammed(IShip ship) => HasStatus(ship, RadarStatusKind.Jammed);
        public static bool IsStealthed(IShip ship) => HasStatus(ship, RadarStatusKind.Stealthed);
        public static bool IsStealthedFrom(IShip target, IShip observer)
        {
            if (!IsStealthed(target))
                return false;

            return observer == null || !HasStealthReveal(observer.Type.Side);
        }

        internal static bool HasHelm(IShip ship) =>
            ship?.Systems is ShipSystems { Sight: not null } &&
            (ship.Type.Side == UnitSide.Player || ship.Type.Side == UnitSide.Ally &&
             ship is Ship { RtsCommand: not null });

        // Manual control, autonomous control and scripted entities are distinct.
        // Only top-level ships use this fallback. No shared scene lock, camera or RNG.
        internal const float LocalFraction = .30f;
        // Match the existing guard cap: a 420-range ship on the
        // 200-wide wrapped map would otherwise still see almost everyone.
        private const float RadarCeiling = Combat.Ai.RtsShipController.GuardCeiling;
        private const float MaxError = 11f;
        internal static bool AiHull(IShip ship) =>
            ship?.Systems is ShipSystems systems && ship.Type.Class == UnitClass.Ship &&
            ship.Type.Owner == null && ship.Type.Side != UnitSide.Neutral &&
            (!HasHelm(ship) || systems.ComputerPilot);

        internal static bool ShortScan(IShip ship) => AiHull(ship) && IsJammed(ship);
        internal static bool OpticalOnly(IShip ship) => HasHelm(ship) &&
            !((ShipSystems)ship.Systems).ComputerPilot && IsJammed(ship);

        internal static void Pilot(IShip ship, bool active)
        {
            if (ship?.Systems is not ShipSystems systems || ship.Type.Side != UnitSide.Player ||
                ship is Ship { RtsCommand: not null } || systems.ComputerPilot == active) return;
            systems.LocalContact = null;
            systems.ComputerPilot = active;
        }

        internal static float LocalRange(IShip ship) =>
            Mathf.Min(RadarCeiling, ((ShipSystems)ship.Systems).Reach) * LocalFraction;

        private static bool LocalCandidate(IShip ship, IShip candidate) =>
            candidate != null && candidate != ship && candidate.IsActive() &&
            CombatRelations.AreEnemies(ship.Type, candidate.Type) && !IsStealthed(candidate) &&
            Combat.Ai.Helpers.Distance(ship, candidate) <= LocalRange(ship) &&
            !SmallUniverseTransitEffect.IsInTransit(candidate) &&
            (candidate.Features.TargetPriority != TargetPriority.None || IsJammed(candidate));

        internal static IShip Contact(IShip ship)
        {
            if (ship?.Systems is not ShipSystems systems) return null;
            var target = systems.LocalContact;
            return LocalCandidate(ship, target) ? target : null;
        }

        // Run in the native controller, not in camera or HUD updates.
        // Recheck on use: a contact may leave, despawn or change side mid-tick.
        internal static IShip ResolveLocal(IShip ship, Combat.Scene.IScene scene)
        {
            var systems = (ShipSystems)ship.Systems;
            if (FirewallCollapseEffect.TryGetForcedTarget(ship, out var forced))
                return systems.LocalContact = LocalCandidate(ship, forced) ? forced : null;
            var current = Contact(ship);
            if (current != null) return current;
            float best = float.PositiveInfinity;
            var ships = scene.Ships;
            lock (ships.LockObject)
            {
                var entries = ships.Items;
                for (int i = 0; i < entries.Count; ++i)
                {
                    var item = entries[i];
                    if (!LocalCandidate(ship, item)) continue;
                    var distance = Combat.Ai.Helpers.Distance(ship, item);
                    if (distance >= best) continue;
                    best = distance;
                    current = item;
                }
            }
            return systems.LocalContact = current;
        }

        // A bounded, reproducible angular penalty for direct shots. Do not
        // perturb random numbers consumed by other effects, or change damage.
        internal static float NextError(IShip ship)
        {
            var n = unchecked(++((ShipSystems)ship.Systems).LocalSequence);
            var scale = ((n * 5u) & 7u) + 4f;
            // Pairs in the second half cancel bias over each 16-shot cycle.
            return (((n ^ (n >> 3)) & 1u) == 0 ? -scale : scale) * (MaxError / 11f);
        }

        public static bool OnScreen(IShip observer, IUnit unit) =>
            unit != null && unit.Body != null && HasHelm(observer) &&
            ((ShipSystems)observer.Systems).Sight?.Contains(unit.Body.VisualWorldPosition()) == true;

        internal static bool AllowsGuidance(IShip observer, IUnit unit) =>
            ShortScan(observer) ? unit is IShip candidate && LocalCandidate(observer, candidate) :
            !OpticalOnly(observer) || (unit is IShip target
                ? CanDetect(observer, target)
                : OnScreen(observer, unit));

        public static bool CanDetect(IShip observer, IShip target)
        {
            if (ShortScan(observer)) return LocalCandidate(observer, target);
            return observer != null && target != null &&
                   (!IsJammed(observer) || OnScreen(observer, target)) &&
                   !SmallUniverseTransitEffect.IsInTransit(target) && !IsStealthedFrom(target, observer);
        }

        public static void ApplyJammed(IShip ship, float duration, float energyDrainPerSecond)
        {
            Apply(ship, RadarStatusKind.Jammed, duration, energyDrainPerSecond);
            ClearTargeting(ship);
        }

        public static bool TryApplyEmpJammed(IShip ship, float duration, float energyDrainPerSecond,
            IShip source = null)
        {
            if (ship == null || ship.Effects == null || duration <= 0f)
                return false;

            // Ordinary EMP is hostile electronic disruption.  Keep this gate
            // inside the status layer as well as in individual collision
            // actions so attached/raycast/reflected effects cannot ever feed
            // the firing ship's own jammer state back into itself or allies.
            if (source != null &&
                (ship == source || CombatRelations.AreAllies(source.Type, ship.Type)))
                return false;

            foreach (var effect in ship.Effects.All)
            {
                if (effect is not RadarStatusEffect status || status.Kind != RadarStatusKind.Jammed)
                    continue;

                // An unrestricted strategic disruption already jams the ship;
                // ordinary EMP may still deliver its immediate energy effect.
                if (!status.IsEmpLimited)
                {
                    ClearTargeting(ship);
                    return true;
                }

                if (!status.TryRefreshEmp(duration, energyDrainPerSecond))
                    return false;

                ClearTargeting(ship);
                return true;
            }

            ship.AddEffect(new RadarStatusEffect(
                RadarStatusKind.Jammed,
                duration,
                energyDrainPerSecond,
                EmpMaximumActiveDuration,
                EmpImmunityDuration));
            ClearTargeting(ship);
            return true;
        }

        public static bool CanBeWeaponTarget(IShip observer, IShip target)
        {
            if (!CanDetect(observer, target))
                return false;

            // EMP disrupts the victim's own sensors; it
            // must not behave like stealth for everyone else.  If some other
            // feature currently lowers target priority to None, an actively
            // jammed ship remains a valid external weapon lock.  Explicit
            // RadarStatus stealth and small-universe transit are already
            // rejected by CanDetect above.
            return target.Features.TargetPriority != TargetPriority.None || IsJammed(target);
        }

        public static void ApplyStealth(IShip ship, float duration)
        {
            Apply(ship, RadarStatusKind.Stealthed, duration, 0f);
        }

        public static void RevealStealthFor(UnitSide observerSide, float duration)
        {
            if (duration <= 0f)
                return;

            var until = Time.time + duration;
            if (_stealthRevealUntil.TryGetValue(observerSide, out var current) && current > until)
                return;

            _stealthRevealUntil[observerSide] = until;
        }

        private static bool HasStealthReveal(UnitSide observerSide)
        {
            if (!_stealthRevealUntil.TryGetValue(observerSide, out var until))
                return false;

            if (until > Time.time)
                return true;

            _stealthRevealUntil.Remove(observerSide);
            return false;
        }

        private static bool HasStatus(IShip ship, RadarStatusKind kind)
        {
            if (ship == null || ship.Effects == null)
                return false;

            foreach (var effect in ship.Effects.All)
                if (effect is RadarStatusEffect status && status.Kind == kind && status.IsStatusActive)
                    return true;

            return false;
        }

        private static void Apply(IShip ship, RadarStatusKind kind, float duration, float energyDrainPerSecond)
        {
            if (ship == null || ship.Effects == null || duration <= 0f)
                return;

            foreach (var effect in ship.Effects.All)
            {
                if (effect is not RadarStatusEffect status || status.Kind != kind)
                    continue;

                status.Refresh(duration, energyDrainPerSecond);
                return;
            }

            ship.AddEffect(new RadarStatusEffect(kind, duration, energyDrainPerSecond));
        }

        private static void ClearTargeting(IShip ship)
        {
            if (ship == null || ship.Systems == null)
                return;

            // Keep held input and legal visible locks. A manual shot with
            // no contact is still paid for and emitted by the usual system.
            var optical = HasHelm(ship) || AiHull(ship);
            var systems = ship.Systems.All;
            for (int i = 0; i < systems.Count; i++)
            {
                if (systems[i] is not IWeapon weapon)
                    continue;

                if (weapon is AutoPointDefenseCannon || weapon is AutoPointDefenseLaser) continue;
                if (optical)
                {
                    if (weapon.Platform is Combat.Component.Platform.IUnitTargetingPlatform p)
                    {
                        if (p.ActiveUnitTarget != null && !AllowsGuidance(ship, p.ActiveUnitTarget))
                            p.ActiveUnitTarget = null;
                    }
                    else if (weapon.Platform.ActiveTarget != null && !CanDetect(ship, weapon.Platform.ActiveTarget))
                        weapon.Platform.ActiveTarget = null;
                    continue;
                }
                weapon.Platform.ActiveTarget = null;
                if (ship.Controls != null)
                    ship.Controls.Systems.SetState(i, false);
            }
        }

        private static readonly Dictionary<UnitSide, float> _stealthRevealUntil = new();
        private const float EmpMaximumActiveDuration = 10f;
        private const float EmpImmunityDuration = 30f;
    }
}
