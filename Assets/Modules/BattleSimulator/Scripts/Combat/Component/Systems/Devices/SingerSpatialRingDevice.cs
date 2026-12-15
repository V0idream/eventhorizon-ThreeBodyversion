using System.Threading;
using Combat.Ai;
using Combat.Collision;
using Combat.Component.Body;
using Combat.Component.Platform;
using Combat.Component.Ship;
using Combat.Component.Ship.Effects;
using Combat.Component.Unit;
using Combat.Component.Unit.Classification;
using Combat.Scene;
using Combat.Unit;
using GameDatabase.DataModel;
using GameDatabase.Enums;
using UnityEngine;
using Trigger = Combat.Component.Triggers.ConditionType;
using LiveShip = Combat.Component.Ship.Ship;

namespace Combat.Component.Systems.Devices
{
    // Only direct, installed guns ask for an origin. No global projectile interception,
    // target-side listener, damage replay or simulated second shot.
    public sealed class SingerSpatialRingDevice : SystemBase, IDevice
    {
        public const int ComponentId = 1091;
        public enum Cue { NeedLock, OutOfRange, LowEnergy, Blocked, Ready, Projecting, CooldownPending }

        private readonly IShip _ship;
        private readonly IScene _scene;
        private readonly float _cost, _range, _duration;
        private IShip _focus;
        private volatile Cue _cue;
        private volatile bool _active, _disposed;
        private bool _held;
        private float _elapsed, _retry, _nextHint;
        private int _requests, _cancel, _serial;
        private SingerSpatialRingView _light;
        private readonly object _gate = new();
        private Frame _frame;
        private struct Frame
        {
            public Vector2 Center;
            public float Phase, Radius, Age, LastShot;
            public int Emission;
        }

        internal SingerSpatialRingDevice(IShip ship, DeviceStats stats, int keyBinding, IScene scene)
            : base(keyBinding, stats.ControlButtonIcon)
        {
            _ship = ship;
            _scene = scene;
            DeviceClass = stats.DeviceClass;
            _duration = stats.Lifetime > 0f ? stats.Lifetime : 12f;
            _cost = stats.EnergyConsumption > 0f ? stats.EnergyConsumption : 18000f;
            _range = stats.Range > 0f ? stats.Range : 108f;
            MaxCooldown = stats.Cooldown > 0f ? stats.Cooldown : 45f;
        }

        public DeviceClass DeviceClass { get; }
        public override float ActivationCost => _cost;
        public override bool CanBeActivated => !_disposed && !_active && base.CanBeActivated &&
            _ship.IsActive() && _ship.Stats.IsAlive && _ship.Stats.Energy.Value >= _cost;
        public bool Projecting => _active && !_disposed && Enabled && _ship.IsActive() && _ship.Stats.IsAlive;
        public float TimeRemaining => Projecting ? Mathf.Max(0f, _duration - _elapsed) : 0f;
        public Cue Guidance => !_disposed && Enabled ? _cue : Cue.Blocked;

        public void RequestActivation()
        {
            if (!_disposed && !_active && Enabled) Interlocked.Exchange(ref _requests, 1);
        }

        public void Deactivate()
        {
            Interlocked.Exchange(ref _requests, 0);
            Interlocked.Exchange(ref _cancel, 1);
        }

        private static bool InTransit(IShip t) =>
            (t is LiveShip live && live.IsArriving) || SmallUniverseTransitEffect.IsInTransit(t);

        private IShip Selected()
        {
            var cmd = RtsTargeting.Command(_ship);
            return cmd != null ? cmd.Read().Target :
                _ship.Type.Side == UnitSide.Player ? _scene.LockedEnemyShip : null;
        }

        private Cue TargetState(IShip t)
        {
            if (t == null || ReferenceEquals(t, _ship) || !t.IsActive() || !t.Stats.IsAlive ||
                t.Type.Side == UnitSide.Neutral || t.Type.Side == UnitSide.Undefined ||
                !CombatRelations.AreEnemies(_ship.Type, t.Type) ||
                !CombatRelations.AreEnemiesForDisplay(_ship.Type, t.Type) ||
                InTransit(t) || !RtsShipCommand.ValidTarget(_ship, t)) return Cue.NeedLock;
            var delta = BattlefieldGeometry.Delta(_ship.Body.WorldPosition(), t.Body.WorldPosition());
            return delta.sqrMagnitude <= _range * _range ? Cue.Ready : Cue.OutOfRange;
        }

        private Cue TryStart(out IShip focus)
        {
            focus = null;
            if (TimeFromLastUse < MaxCooldown) return Cue.CooldownPending;
            if (InTransit(_ship) || !ReferenceEquals(Installed(_ship), this) ||
                (!Active && !_ship.Systems.Modifications.CanActivateSystem(this))) return Cue.Blocked;
            if (_ship.Stats.Energy.Value < _cost) return Cue.LowEnergy;
            focus = Selected();
            return TargetState(focus);
        }

        protected override void OnUpdatePhysics(float dt)
        {
            if (_disposed || !(dt > 0f) || float.IsInfinity(dt)) return;
            bool tap = Interlocked.Exchange(ref _requests, 0) != 0;
            bool edge = Active && !_held;
            _held = Active;
            if (Interlocked.Exchange(ref _cancel, 0) != 0 || !Enabled || !_ship.IsActive() || !_ship.Stats.IsAlive)
            {
                Stop(); _cue = Cue.Blocked; return;
            }
            if (_active)
            {
                _elapsed += dt;
                if (_elapsed >= _duration || !LockIntact()) { Stop(); return; }
                Publish(false);
                return; // another press never cancels or moves this cast
            }

            _retry -= dt;
            _nextHint -= dt;
            bool fire = tap || edge;
            if (!fire && Active && _retry <= 0f)
            {
                var cmd = RtsTargeting.Command(_ship);
                fire = cmd != null && cmd.Read().AutoSkills;
            }
            if (!fire && _nextHint > 0f) return;
            _nextHint = .125f;
            _cue = TryStart(out var target);
            if (!fire) return;
            _retry = .2f;
            if (_cue != Cue.Ready) return;
            if (!_ship.Stats.Energy.TryGet(_cost)) { _cue = Cue.LowEnergy; return; }
            _focus = target;
            ++_serial;
            _elapsed = 0f;
            TimeFromLastUse = 0f;
            Publish(true);
            _active = true;
            _cue = Cue.Projecting;
            if (!Active) _ship.Systems.Modifications.OnSystemActivated(this);
            InvokeTriggers(Trigger.OnActivate);
        }

        private bool LockIntact() =>
            Projecting && _cancel == 0 && !InTransit(_ship) && ReferenceEquals(_focus, Selected()) &&
            TargetState(_focus) == Cue.Ready;

        private float Radius => Mathf.Max(5f, .64f * _focus.Body.WorldScale() + 3f);
        private float Phase => -36f * _elapsed;
        private void Publish(bool first)
        {
            lock (_gate)
            {
                if (first) _frame = default;
                _frame.Center = _focus.Body.WorldPosition();
                _frame.Radius = Radius;
                _frame.Phase = Phase;
                _frame.Age = _elapsed;
            }
        }

        private static SingerSpatialRingDevice Installed(IShip source)
        {
            var all = source.Systems?.All;
            if (all == null) return null;
            for (int i = 0; i < all.Count; ++i)
                if (all[i] is SingerSpatialRingDevice found) return found;
            return null;
        }

        internal static SingerSpatialRingDevice ForGun(IWeaponPlatform platform)
        {
            // A satellite has the same Owner but a different parent body.
            if (platform?.Owner is not IShip source || !ReferenceEquals(platform.Body?.Parent, source.Body))
                return null;
            return Installed(source);
        }

        private bool Live()
        {
            if (!_active) return false;
            if (LockIntact()) return true;
            Stop();
            return false;
        }

        private float Emission()
        {
            lock (_gate)
            {
                float deviation = Mathf.Repeat(_frame.Emission * 137.50776f, 360f);
                ++_frame.Emission;
                _frame.LastShot = Phase + deviation;
                return deviation;
            }
        }

        private void Pose(float deviation, out Vector2 point, out float heading)
        {
            float angle = Phase + deviation;
            var center = _focus.Body.WorldPosition();
            point = center + RotationHelpers.Direction(angle) * Radius;
            heading = angle + 180f;
        }

        internal bool Cast(out Vector2 point, out float heading)
        {
            if (!Live()) { point = default; heading = 0; return false; }
            Pose(Emission(), out point, out heading);
            return true;
        }

        internal IShip MoveLaunch(ref Vector2 point, ref float rotation, ref Vector2 velocity)
        {
            if (!Cast(out var at, out var heading)) return null;
            // Initialize both the cached velocity and Rigidbody2D in a single step.
            // Do not apply a late force: first-tick collision and trail data read that cache.
            point = at;
            rotation = heading;
            if (velocity.sqrMagnitude > 0f)
                velocity = RotationHelpers.Direction(heading) * velocity.magnitude;
            return _focus;
        }

        internal Combat.Component.Controller.IController Follow(IBody body, Combat.Component.Controller.IController native)
            => body.Parent == null ? native : new RingFollower(this, body, native);

        // The same bound beam can outlive either end of a cast. Its original parent,
        // resource owner and collision pipeline never change. Reapply its ordinary
        // local pose before native controller evaluation, and restore it on release.
        private sealed class RingFollower : Combat.Component.Controller.IController
        {
            private readonly SingerSpatialRingDevice _source;
            private readonly IBody _body;
            private readonly Combat.Component.Controller.IController _native;
            private bool _routed;
            private int _cast;
            private float _deviation, _rotation;
            private Vector2 _position;

            public RingFollower(SingerSpatialRingDevice source, IBody body, Combat.Component.Controller.IController native)
            {
                _source = source; _body = body; _native = native;
                Place();
            }
            public void UpdatePhysics(float dt)
            {
                Restore();
                _native?.UpdatePhysics(dt);
                Place();
            }
            private void Restore()
            {
                if (!_routed) return;
                _body.Move(_position); _body.Turn(_rotation);
                _routed = false;
            }
            private void Place()
            {
                if (!_source.Live()) return;
                var parent = _body.Parent;
                if (parent == null || !(parent.WorldScale() > .0001f)) return;
                if (_cast != _source._serial)
                {
                    _deviation = _source.Emission(); _cast = _source._serial;
                }
                _source.Pose(_deviation, out var point, out var heading);
                _position = _body.Position; _rotation = _body.Rotation;
                float rotation = parent.WorldRotation();
                // RayCastCollider reads WorldPositionNoOffset: convert the actual start,
                // not a screen-space sprite or the visual end of the beam.
                var local = RotationHelpers.Transform(BattlefieldGeometry.Delta(parent.WorldPosition(), point), -rotation);
                _body.Move(local / parent.WorldScale());
                _body.Turn(heading - rotation);
                _routed = true;
            }
            public void Dispose() { Restore(); _native?.Dispose(); }
        }

        private void Stop()
        {
            if (!_active) return;
            _active = false;
            _focus = null;
            _cue = Cue.CooldownPending;
            InvokeTriggers(Trigger.OnDeactivate);
        }

        protected override void OnDispose()
        {
            _disposed = true; _active = false; _focus = null;
            Interlocked.Exchange(ref _requests, 0);
        }

        protected override void OnUpdateView(float elapsedTime)
        {
            if (!Projecting) return;
            Frame snapshot;
            lock (_gate) snapshot = _frame;
            if (_light == null) _light = new GameObject("Singer / spatial ring").AddComponent<SingerSpatialRingView>();
            _light.Draw(this, BattlefieldGeometry.NearestEquivalent(_scene.ViewPoint, snapshot.Center),
                snapshot.Radius, snapshot.Phase, snapshot.Age, _duration, snapshot.Emission, snapshot.LastShot);
        }
    }
}
