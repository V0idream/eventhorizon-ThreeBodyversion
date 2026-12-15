using System;
using System.Collections.Generic;
using System.Threading;
using Combat.Ai;
using Combat.Collision;
using Combat.Component.Body;
using Combat.Component.Engine;
using Combat.Component.Features;
using Combat.Component.Ship;
using Combat.Component.Ship.Effects;
using Combat.Component.Stats;
using Combat.Component.Triggers;
using Combat.Component.Unit;
using Combat.Component.Unit.Classification;
using Combat.Scene;
using Combat.Unit;
using GameDatabase.DataModel;
using GameDatabase.Enums;
using UnityEngine;
using Trigger = Combat.Component.Triggers.ConditionType;
using HullClass = GameDatabase.Enums.SizeClass;
using HullKind = GameDatabase.Enums.ShipType;
using LiveShip = Combat.Component.Ship.Ship;

namespace Combat.Component.Systems.Devices
{
    // One cast, one fixed warning footprint, one fold, one ordinary Affect per hit.
    // All decisions run on combat time. No state is saved with a hull or blueprint.
    public sealed class FourSpaceClosureDevice : SystemBase, IDevice
    {
        public const int ComponentId = 1090;
        // Published by simulation only. The view must never inspect a target or
        // query another craft's effects from a pointer event / render thread.
        public enum Cue { NeedLock, OutOfRange, LowEnergy, Blocked, Ready, Closing, Folded, Strike, CooldownPending }
        private volatile Cue _cue;
        private float _nextHint;
        public Cue Guidance => !_disposed && Enabled ? _cue : Cue.Blocked;
        internal const float FoldAt = 1.25f, StrikeAt = 1.55f, FinishAt = 2.05f;
        internal const float HalfLine = 40f, HalfBand = 22f, HalfCut = 3.5f;
        internal const float MaxShift = 24f, Refractory = 4f;
        internal const int PullLimit = 6, HitLimit = 8;
        private const float DamageCap = 280000f, PoolCap = 720000f;
        private readonly IShip _ship;
        private readonly IScene _scene;
        private readonly float _cost, _range, _power;
        private readonly IShip[] _picks = new IShip[HitLimit];
        private readonly float[] _rank = new float[HitLimit];
        private int _count, _request, _cancel;
        private IShip _focus;
        private bool _held, _folded, _cut;
        private float _retry, _time;
        private volatile bool _running, _disposed;
        private Vector2 _center, _axis, _normal;
        private readonly object _gate = new object();
        private readonly ClosureFrame _frame = new ClosureFrame();
        private readonly ClosureFrame _viewFrame = new ClosureFrame();
        private FourSpaceClosureLight _light;

        internal FourSpaceClosureDevice(IShip ship, DeviceStats stats, int keyBinding, IScene scene)
            : base(keyBinding, stats.ControlButtonIcon)
        {
            _ship = ship;
            _scene = scene;
            DeviceClass = stats.DeviceClass;
            MaxCooldown = stats.Cooldown >= 8f ? stats.Cooldown : 20f;
            _cost = stats.EnergyConsumption > 0f ? stats.EnergyConsumption : 28000f;
            _range = stats.Range > 0f ? stats.Range : 108f;
            _power = stats.Power > 0f ? Mathf.Min(DamageCap, stats.Power) : DamageCap;
        }

        public DeviceClass DeviceClass { get; }
        public bool Projecting => _running && !_disposed && Enabled && _ship.IsActive() && _ship.Stats.IsAlive;
        public override float ActivationCost => _cost;
        public override bool CanBeActivated => !_disposed && !_running && base.CanBeActivated &&
            _ship.IsActive() && _ship.Stats.IsAlive && _ship.Stats.Energy.Value >= _cost;

        // A pointer-up cannot eat a tap before the next simulation step.
        public void RequestActivation()
        {
            if (!_disposed && !_running && Enabled) Interlocked.Exchange(ref _request, 1);
        }

        public void Deactivate()
        {
            Interlocked.Exchange(ref _request, 0);
            Interlocked.Exchange(ref _cancel, 1);
        }

        protected override void OnUpdatePhysics(float elapsedTime)
        {
            if (_disposed || !(elapsedTime > 0f) || float.IsInfinity(elapsedTime)) return;
            bool pressed = Interlocked.Exchange(ref _request, 0) != 0;
            bool edge = Active && !_held;
            _held = Active;
            if (Interlocked.Exchange(ref _cancel, 0) != 0 || !Enabled || !_ship.IsActive() || !_ship.Stats.IsAlive)
            {
                StopCast();
                _cue = Cue.Blocked;
                _nextHint = 0f;
                return;
            }

            if (_running)
            {
                if (InTransit(_ship)) { StopCast(); _cue = Cue.Blocked; return; }
                // Never compress the warning, fold and strike into a hitch frame.
                _time += Mathf.Min(.125f, elapsedTime);
                if (!_folded && _time >= FoldAt) { _folded = true; Fold(); }
                if (!_cut && _time >= StrikeAt) { _cut = true; Strike(); }
                if (_time >= FinishAt) { StopCast(); return; }
                _cue = _cut ? Cue.Strike : _folded ? Cue.Folded : Cue.Closing;
                lock (_gate) _frame.Age = _time;
                return;
            }

            _retry -= elapsedTime;
            _nextHint -= elapsedTime;
            if (!pressed && !edge && (!Active || _retry > 0f))
            {
                if (_nextHint <= 0f) Preview();
                return;
            }
            if (!CanBeActivated) { Preview(); return; }
            var command = RtsTargeting.Command(_ship);
            // Player input is edge-triggered. Only RTS auto-skills may retry.
            if (!pressed && !edge && (command == null || !command.Read().AutoSkills))
            {
                if (_nextHint <= 0f) Preview();
                return;
            }
            _retry = .2f;
            if (InTransit(_ship) || !FirstInstalled()) { NotReady(); return; }
            // Direct press events, like standard controls, must obey system locks.
            // ShipSystems has already checked/notified them when Active is true.
            if (!Active && !_ship.Systems.Modifications.CanActivateSystem(this)) { NotReady(); return; }
            _cue = ResolveAim(command, out var focus, out var delta);
            if (_cue != Cue.Ready) { _nextHint = .125f; return; }
            if (!_ship.Stats.Energy.TryGet(_cost)) { _cue = Cue.LowEnergy; _nextHint = .125f; return; }

            _focus = focus;
            _center = focus.Body.WorldPosition();
            _axis = delta.sqrMagnitude < .0001f ? Vector2.right : delta.normalized;
            _normal = new Vector2(-_axis.y, _axis.x);
            _folded = _cut = false;
            _time = 0f;
            TimeFromLastUse = 0f;
            lock (_gate) _frame.Begin(_center, _axis);
            _cue = Cue.Closing;
            _running = true;
            if (!Active) _ship.Systems.Modifications.OnSystemActivated(this);
            InvokeTriggers(Trigger.OnActivate);
        }

        private void NotReady()
        {
            // Keep an actual system-lock denial legible without ever deferring
            // another tap. The timer throttles the idle preview, not firing.
            _cue = Cue.Blocked;
            _nextHint = .75f;
        }

        private void Preview()
        {
            _nextHint = .125f;
            if (TimeFromLastUse < MaxCooldown) { _cue = Cue.CooldownPending; return; }
            if (!(_ship.Stats.Energy.Value >= _cost)) { _cue = Cue.LowEnergy; return; }
            if (InTransit(_ship) || !FirstInstalled()) { _cue = Cue.Blocked; return; }
            // Do not poll native activation hooks or acquire a new lock.
            _cue = ResolveAim(RtsTargeting.Command(_ship), out _, out _);
        }

        private Cue ResolveAim(RtsShipCommand command, out IShip focus, out Vector2 delta)
        {
            delta = Vector2.zero;
            focus = command != null ? command.Read().Target :
                _ship.Type.Side == UnitSide.Player ? _scene.LockedEnemyShip : null;
            if (!Enemy(focus) || !RtsShipCommand.ValidTarget(_ship, focus)) return Cue.NeedLock;
            delta = BattlefieldGeometry.Delta(_ship.Body.WorldPosition(), focus.Body.WorldPosition());
            return delta.sqrMagnitude <= _range * _range ? Cue.Ready : Cue.OutOfRange;
        }

        private bool FirstInstalled()
        {
            var all = _ship.Systems.All;
            for (int i = 0; i < all.Count; i++)
                if (all[i] is FourSpaceClosureDevice) return ReferenceEquals(all[i], this);
            return false;
        }

        private static bool InTransit(IShip ship) =>
            (ship is LiveShip live && live.IsArriving) || SmallUniverseTransitEffect.IsInTransit(ship);

        private bool Enemy(IShip t)
        {
            return t != null && !ReferenceEquals(t, _ship) && t.IsActive() && t.Stats?.IsAlive == true && t.Effects != null &&
                t.Type.Side != UnitSide.Neutral && t.Type.Side != UnitSide.Undefined &&
                CombatRelations.AreEnemies(_ship.Type, t.Type) && CombatRelations.AreEnemiesForDisplay(_ship.Type, t.Type) &&
                !InTransit(t);
        }

        private static bool Mobile(IShip t)
        {
            if (t.Body.Parent != null || t.Features.ImmuneToEffects || t.Features.Invulnerable) return false;
            var info = t.Specification.Info;
            if (info.ShipType != HullKind.Common && info.ShipType != HullKind.Drone) return false;
            if (info.SizeClass != HullClass.Frigate && info.SizeClass != HullClass.Destroyer &&
                info.SizeClass != HullClass.Cruiser) return false;
            if (t.Body.WorldScale() > 24f) return false;
            foreach (var effect in t.Effects.All)
                if (effect is FoldMemory && effect.IsAlive) return false;
            return true;
        }

        private Vector2 Local(IShip t)
        {
            var r = BattlefieldGeometry.Delta(_center, t.Body.WorldPosition());
            return new Vector2(Vector2.Dot(r, _axis), Vector2.Dot(r, _normal));
        }

        private static float Radius(IShip t) => Mathf.Max(.5f, t.Body.WorldScale() * .5f);

        private bool Inside(IShip t, bool strike)
        {
            var p = Local(t);
            float allowance = strike ? Mathf.Min(8f, Radius(t)) : 0f;
            return Mathf.Abs(p.x) <= HalfLine + allowance &&
                Mathf.Abs(p.y) <= (strike ? HalfCut + allowance : HalfBand);
        }

        // Stable top-k; lock first if still inside, otherwise nearest to center.
        // The structural snapshot (UnitList.Items) is immutable in 140101.
        private IReadOnlyList<IShip> Select(bool strike)
        {
            _count = 0;
            IReadOnlyList<IShip> ships;
            lock (_scene.Ships.LockObject) ships = _scene.Ships.Items;
            int max = strike ? HitLimit : PullLimit;
            for (int i = 0; i < ships.Count; ++i)
            {
                var t = ships[i];
                if (!Enemy(t) || !Inside(t, strike)) continue;
                var p = Local(t);
                if (!strike && (Mathf.Abs(p.y) < .6f || !Mobile(t))) continue;
                float score = ReferenceEquals(t, _focus) ? -1f : p.sqrMagnitude;
                int j = 0;
                bool duplicate = false;
                for (int k = 0; k < _count; ++k)
                {
                    if (ReferenceEquals(_picks[k], t)) { duplicate = true; break; }
                    if (_rank[k] <= score) ++j;
                }
                if (duplicate || j >= max) continue;
                if (_count < max) ++_count;
                for (int k = _count - 1; k > j; --k) { _rank[k] = _rank[k - 1]; _picks[k] = _picks[k - 1]; }
                _picks[j] = t;
                _rank[j] = score;
            }
            return ships;
        }

        private static bool ClearPath(IShip moving, Vector2 shift, IReadOnlyList<IShip> ships)
        {
            var start = moving.Body.WorldPosition();
            float invLength = 1f / Mathf.Max(.001f, shift.sqrMagnitude);
            for (int i = 0; i < ships.Count; ++i)
            {
                var o = ships[i];
                if (o == null || ReferenceEquals(o, moving) || !o.IsActive() || o.Stats?.IsAlive != true) continue;
                var sep = BattlefieldGeometry.Delta(start, o.Body.WorldPosition());
                float gap = Radius(moving) + Radius(o) + .55f;
                float fraction = Mathf.Clamp01(Vector2.Dot(sep, shift) * invLength);
                if ((sep - shift).sqrMagnitude < gap * gap) return false;
                if (fraction > 0f && (sep - shift * fraction).sqrMagnitude < gap * gap) return false;
            }
            return true;
        }

        private void Fold()
        {
            var all = Select(false);
            for (int j = 0; j < _count; ++j)
            {
                var t = _picks[j];
                if (!Enemy(t) || !Inside(t, false) || !Mobile(t)) continue;
                var p = Local(t);
                float spacing = Mathf.Max(2f, Radius(t) * 1.2f + .55f);
                for (int k = 0; k <= 8; k++)
                {
                    // The closest clear seat on the spine wins. If none is safe,
                    // leave the ship alone rather than pile it into a neighbour.
                    float along = ((k+1)/2) * (k%2 == 0 ? 1f : -1f) * spacing;
                    if (Mathf.Abs(p.x + along) > HalfLine) continue;
                    var shift = _axis * along - _normal * p.y;
                    if (shift.sqrMagnitude > MaxShift * MaxShift || !ClearPath(t, shift, all)) continue;
                    // Translation only: velocity, rotation, control and state stay intact.
                    t.Body.Move(t.Body.Position + shift);
                    t.AddEffect(new FoldMemory());
                    lock (_gate) _frame.Trace(p, new Vector2(p.x + along, 0));
                    break;
                }
            }
            Array.Clear(_picks, 0, _count);
        }

        private void Strike()
        {
            Select(true);
            if (_count == 0) return;
            float amount = Mathf.Min(_power, PoolCap / _count);
            for (int j = 0; j < _count; ++j)
            {
                var t = _picks[j];
                if (!Enemy(t) || !Inside(t, true)) continue;
                // Keep native shield capture, armour, 4D conversion and owner credit.
                // Immunity to displacement is not a new immunity to dimensional damage.
                t.Affect(new Impact { TrueDamage = amount }, _ship);
            }
            Array.Clear(_picks, 0, _count);
        }

        private void StopCast()
        {
            if (!_running) return;
            _running = false;
            _focus = null;
            _cue = Cue.CooldownPending;
            _nextHint = 0f;
            InvokeTriggers(Trigger.OnDeactivate);
        }

        protected override void OnDispose()
        {
            _disposed = true;
            _running = false;
            _focus = null;
            Interlocked.Exchange(ref _request, 0);
        }

        internal bool ReadFrame(ClosureFrame to)
        {
            if (!Projecting) return false;
            lock (_gate) to.Copy(_frame);
            return Projecting;
        }

        protected override void OnUpdateView(float elapsedTime)
        {
            if (!ReadFrame(_viewFrame)) return;
            if (_light == null) _light = new GameObject("Four-space / closure").AddComponent<FourSpaceClosureLight>();
            _light.Draw(this, _viewFrame, BattlefieldGeometry.NearestEquivalent(_scene.ViewPoint, _viewFrame.Center));
        }

        // Scoped to the target; other casters cannot move the same hull again for 4s.
        // There are no stat modifiers, UpdateView effects or persistent registrations.
        private sealed class FoldMemory : IShipEffect
        {
            private float _left = Refractory;
            public bool IsAlive => _left > 0f;
            public void UpdatePhysics(IShip ship, float dt) { if (dt > 0f) _left -= dt; }
            public void UpdateView(IShip ship, float dt) { }
            public void Dispose() { _left = 0f; }
            public IEngineModification EngineModification => null;
            public IFeaturesModification FeaturesModification => null;
            public ISystemsModification SystemsModification => null;
            public IStatsModification StatsModification => null;
            public IUnitAction UnitAction => null;
        }
    }
}
