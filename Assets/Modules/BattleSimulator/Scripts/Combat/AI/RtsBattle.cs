using System;
using System.Collections.Generic;
using Combat.Component.Ship;
using Combat.Component.Ship.Effects;
using Combat.Component.Systems.Devices;
using Combat.Component.Unit;
using Combat.Component.Systems;
using Combat.Component.Systems.Weapons;
using Combat.Component.Unit.Classification;
using Combat.Scene;
using Combat.Unit;
using UnityEngine;

namespace Combat.Ai
{
    public static class RtsPreferences
    {
        public const string Key = "ThreeBody.RtsMode";
        public static bool Enabled
        {
            get => PlayerPrefs.GetInt(Key, 0) != 0;
            set { PlayerPrefs.SetInt(Key, value ? 1 : 0); PlayerPrefs.Save(); }
        }
    }

    public enum RtsOrder { Automatic, Move, Attack, Hold, AttackMove, Escort }

    public static class RtsTargeting
    {
        public static RtsShipCommand Command(IUnit unit) =>
            (unit as Ship)?.RtsCommand ?? (unit?.Type.Owner as Ship)?.RtsCommand;
    }

    // One instance per combat scene. UI publishes orders under a short lock;
    // the existing background AI consumes them without using Unity UI APIs.
    public sealed class RtsBattle
    {
        public readonly bool Enabled;
        private readonly IScene _scene;
        private readonly Dictionary<IShip, RtsShipCommand> _commands = new();
        private readonly object _gate = new();
        public RtsBattle(IScene scene, bool enabled) { _scene = scene; Enabled = enabled; }

        public IController CreateController(IShip ship)
        {
            if (!Enabled || !CanCommand(ship)) return null;
            lock (_gate)
            {
                var command = new RtsShipCommand(ship);
                if (ship is Ship concrete) concrete.RtsCommand = command;
                _commands[ship] = command;
                return new RtsShipController(_scene, ship, command);
            }
        }

        public static bool CanCommand(IShip ship) => ship.IsActive() && ship.Type.Class == UnitClass.Ship &&
            ship.Type.Owner == null && (ship.Type.Side == UnitSide.Player || ship.Type.Side == UnitSide.Ally);

        public RtsShipCommand Get(IShip ship)
        {
            if (ship == null || !CanCommand(ship)) return null;
            lock (_gate) return _commands.TryGetValue(ship, out var value) ? value : null;
        }

        public void Prune()
        {
            lock (_gate)
            {
                var dead = new List<IShip>();
                foreach (var pair in _commands) if (!pair.Key.IsActive()) dead.Add(pair.Key);
                foreach (var ship in dead) _commands.Remove(ship);
            }
        }
    }

    public sealed class RtsShipCommand
    {
        public struct Snapshot
        {
            public RtsOrder Order;
            public Vector2 Destination;
            public IShip Target;
            public IShip Aggressor;
            public IShip Escort;
            public Vector2 FormationOffset;
            public bool AutoSkills, AutoTarget;
            public bool BlindFire;
            public int Revision;
        }
        private readonly object _gate = new();
        private readonly IShip _ship;
        private Snapshot _data = new() { Order = RtsOrder.Automatic, AutoSkills = true, AutoTarget = true };
        private readonly Dictionary<int, float> _manual = new();
        private float _retaliationTime;
        public RtsShipCommand(IShip ship) { _ship = ship; }
        private IShip _orderedTarget;
        public Snapshot Read()
        {
            Snapshot state;
            IShip ordered;
            lock (_gate) { state = _data; ordered = _orderedTarget; }
            // An interrupted explicit attack may continue straight ahead.
            // Keep its identity private so UI, movement, active devices and
            // aiming code cannot follow an offscreen position.
            if (state.Target != null && RadarStatus.OpticalOnly(_ship) &&
                !RadarStatus.OnScreen(_ship, state.Target))
            {
                state.BlindFire = state.Order == RtsOrder.Attack && state.Target == ordered &&
                    ordered.IsActive() && CombatRelations.AreEnemies(_ship.Type, ordered.Type) &&
                    !RadarStatus.IsStealthed(ordered) && !SmallUniverseTransitEffect.IsInTransit(ordered);
                state.Target = null;
            }
            return state;
        }

        internal static bool CanFireForward(ISystem system) => system is IWeapon &&
            system is not AutoPointDefenseCannon && system is not AutoPointDefenseLaser &&
            system is not StrategicFieldWeapon;
        public void Move(Vector2 destination)
        {
            lock (_gate) { _data.Order = RtsOrder.Move; _data.Destination = destination; _data.Target = _orderedTarget = null; _data.Revision++; }
        }
        public void AttackMove(Vector2 destination)
        { lock (_gate) { _data.Order = RtsOrder.AttackMove; _data.Destination = destination; _data.Target = _orderedTarget = null; _data.Revision++; } }
        public bool Escort(IShip target, Vector2 offset)
        {
            if (target == _ship || !target.IsActive() || CombatRelations.AreEnemies(_ship.Type, target.Type)) return false;
            lock (_gate) { _data.Order = RtsOrder.Escort; _data.Escort = target; _data.FormationOffset = offset; _data.Target = _orderedTarget = null; _data.Revision++; } return true;
        }
        public bool Attack(IShip target)
        {
            if (!ValidTarget(_ship, target)) return false;
            lock (_gate) { _data.Order = RtsOrder.Attack; _data.Target = _orderedTarget = target; _data.Revision++; }
            return true;
        }
        public void Hold()
        {
            lock (_gate) { _data.Order = RtsOrder.Hold; _data.Destination = _ship.Body.WorldPosition(); _data.Target = _orderedTarget = null; _data.Revision++; }
        }
        public void SetAutoTarget(bool value)
        {
            lock (_gate)
            {
                _data.AutoTarget = value;
                if (_data.Order != RtsOrder.Attack) _data.Target = null;
                _data.Revision++;
            }
        }
        public void SetAutoSkills(bool value) { lock (_gate) { _data.AutoSkills = value; _data.Revision++; } }
        public void DamagedBy(IUnit source)
        {
            var attacker = source as IShip ?? source?.Type.Owner;
            if (attacker == null || attacker == _ship || !CombatRelations.AreEnemies(_ship.Type, attacker.Type)) return;
            lock (_gate) { _data.Aggressor = attacker; _retaliationTime = 12; }
        }
        public void Tick(float delta)
        {
            lock (_gate) { _retaliationTime -= delta; if (_retaliationTime <= 0) _data.Aggressor = null; }
        }
        public void Arrived(int revision)
        {
            lock (_gate) if (_data.Revision == revision && (_data.Order == RtsOrder.Move || _data.Order == RtsOrder.AttackMove)) _data.Order = RtsOrder.Hold;
        }
        public void PublishTarget(IShip target, int revision)
        {
            lock (_gate) if (_data.Revision == revision)
            {
                if (_orderedTarget != target) _orderedTarget = null;
                _data.Target = target;
            }
        }
        public void Manual(int index, bool pressed, bool toggle = false)
        {
            lock (_gate)
            {
                if (toggle) _manual[index] = _manual.TryGetValue(index, out var old) && old > 0 ? 0 : float.PositiveInfinity;
                else _manual[index] = pressed ? float.PositiveInfinity : 0.15f;
            }
        }
        public void ApplyManual(ShipControls controls, float delta)
        {
            lock (_gate)
            {
                // The set is tiny (installed active devices); no allocation on AI ticks.
                for (var i = 0; i < _ship.Systems.All.Count; i++)
                    if (_manual.TryGetValue(i, out var time) && time > 0)
                    {
                        controls.ActivateSystem(i);
                        _manual[i] = Mathf.Max(0, time - delta);
                    }
            }
        }
        public static bool ValidTarget(IShip ship, IShip target) => target.IsActive() &&
            CombatRelations.AreEnemies(ship.Type, target.Type) && RadarStatus.CanDetect(ship, target);
    }

    public sealed class RtsShipController : IController
    {
        private readonly IScene _scene;
        private readonly IShip _ship;
        private readonly RtsShipCommand _command;
        private readonly ShipControls _controls = new();
        private readonly TargetList _targets;
        private readonly ThreatList _threats;
        private IShip _enemy;
        private IStrategy _strategy;
        private float _clock, _targetCooldown;
        private Vector2 _idleAnchor;
        private bool _waiting;
        internal const float GuardCeiling = 120f;
        public static float GuardRange(IShip ship) => Mathf.Clamp(Helpers.ShipMaxRange(ship) * 1.25f, 35f, GuardCeiling);
        public RtsShipController(IScene scene, IShip ship, RtsShipCommand command)
        {
            _scene = scene; _ship = ship; _command = command;
            _targets = new TargetList(scene); _threats = new ThreatList(scene);
        }
        public ControllerStatus Status => _ship.IsActive() ? ControllerStatus.Active : ControllerStatus.Dead;

        public void Update(float deltaTime, in AiManager.Options options)
        {
            if (!_ship.IsActive()) return;
            if (_ship is Ship arriving && arriving.IsArriving) return;
            if (!RtsBattle.CanCommand(_ship))
            {
                _ship.Controls.Systems.Clear(); _ship.Controls.Throttle = 0; return;
            }
            var state = _command.Read();
            _command.Tick(deltaTime);
            _controls.Reset();
            _clock += deltaTime; _targetCooldown -= deltaTime;
            IShip target = RtsShipCommand.ValidTarget(_ship, state.Target) ? state.Target : null;
            if (state.Order != RtsOrder.Attack)
            {
                if (!state.AutoTarget || target != null && BattlefieldGeometry.Distance(_ship.Body.WorldPosition(), target.Body.WorldPosition()) > GuardRange(_ship) * 1.5f)
                    target = null;
                if (state.AutoTarget && RtsShipCommand.ValidTarget(_ship, state.Aggressor)) target = state.Aggressor;
            }
            if (!state.BlindFire && target == null && state.AutoTarget && _targetCooldown <= 0)
            {
                target = FindTarget(); _targetCooldown = 0.35f;
            }
            if (!ReferenceEquals(target, _enemy))
            {
                _enemy = target;
                _strategy = target != null ? new CloseRange(_ship, target, 60, _scene) : null;
            }
            if (!state.BlindFire) _command.PublishTarget(target, state.Revision);

            bool stationed = state.Order == RtsOrder.Move || state.Order == RtsOrder.Hold || state.Order == RtsOrder.Escort;
            if (state.Order == RtsOrder.Escort)
            {
                if (!state.Escort.IsActive()) { _command.Hold(); state = _command.Read(); }
                else state.Destination = state.Escort.Body.WorldPosition() + state.FormationOffset;
            }
            if (state.BlindFire)
            {
                // Freeze steering requests rather than navigating toward a
                // hidden contact. Standard weapon activation gates still apply.
                _controls.Thrust = 0;
                for (var i = 0; i < _ship.Systems.All.Count; i++)
                    if (RtsShipCommand.CanFireForward(_ship.Systems.All[i])) _controls.ActivateSystem(i);
            }
            else if (stationed)
            {
                Navigate(state.Destination, state);
            }
            else if (state.Order == RtsOrder.AttackMove && target == null)
            {
                Navigate(state.Destination, state);
            }
            else if (target == null)
            {
                if (!_waiting) _idleAnchor = _ship.Body.WorldPosition();
                Navigate(_idleAnchor, state);
            }
            _waiting = target == null;
            if (target != null && _strategy != null)
            {
                _threats.Update(deltaTime, _ship, _strategy);
                _targets.Update(deltaTime, _ship, target);
                _strategy.Apply(new Context(_ship, target, _targets, _threats, _clock), _controls);
            }
            // Filter only active devices/drone bays. Weapons retain their firing logic,
            // and truly passive systems retain the game's own automatic behavior.
            if (!state.AutoSkills)
                for (int i = 0; i < _ship.Systems.All.Count; i++)
                    if (IsSkill(_ship.Systems.All[i])) _controls.ActivateSystem(i, false);
            if (state.AutoSkills) AutoDevices(target);
            _command.ApplyManual(_controls, deltaTime);
            if (options.CeaseFire) _controls.DisableSystems();
            _controls.Apply(_ship);
            foreach (var system in _ship.Systems.All)
                if (system is IWeapon weapon && system is not AutoPointDefenseCannon && system is not AutoPointDefenseLaser)
                    weapon.Platform.ActiveTarget = target;
        }

        private void AutoDevices(IShip target)
        {
            for (int i = 0; i < _ship.Systems.All.Count; i++)
            {
                var system = _ship.Systems.All[i];
                if (!IsSkill(system)) continue;
                // A one-way strategic scuttle must only follow the explicit manual request.
                // Clear any target strategy's preliminary decision before ApplyManual runs.
                if (system is SilentCoreDevice)
                {
                    _controls.ActivateSystem(i, false);
                    continue;
                }
                if (system is RepairSystem)
                { if (_ship.Stats.Armor.Percentage < 0.85f) _controls.ActivateSystem(i); continue; }
                if (target == null) continue;
                if (system is SmallUniverseEntranceDevice)
                    _controls.ActivateSystem(i, _clock % 1f < 0.3f);
                else if (system is DimensionalAscensionDevice || system is SophonGuidanceDevice ||
                    system is SpecialEnergyShieldDevice || system is MirrorSeaFieldDevice)
                    _controls.ActivateSystem(i);
                else if (system is UniverseRestartDevice || system is DetonatorDevice)
                { if (_ship.Stats.Armor.Percentage < 0.25f) _controls.ActivateSystem(i); }
                else if (system is IDevice && !(system is TeleporterDevice) && !(system is WarpDrive) &&
                    !(system is AcceleratorDevice) && !(system is BrakeDevice))
                    _controls.ActivateSystem(i);
            }
        }

        public static bool IsSkill(ISystem system) => !(system is IWeapon) &&
            (system.KeyBinding >= 0 ||
             (system is IDevice || system is Combat.Component.Systems.DroneBays.IDroneBay) &&
             !system.ControlButtonIcon.Equals(GameDatabase.Model.SpriteId.Empty) &&
             system is not EdgeDroneHiveDevice && system is not EdgeDefenderDevice);

        private IShip FindTarget()
        {
            IShip best = null; float distance = GuardRange(_ship) * GuardRange(_ship);
            lock (_scene.Ships.LockObject)
                foreach (var candidate in _scene.Ships.Items)
                {
                    if (!RtsShipCommand.ValidTarget(_ship, candidate)) continue;
                    var d = BattlefieldGeometry.SqrDistance(_ship.Body.WorldPosition(), candidate.Body.WorldPosition());
                    if (d < distance) { distance = d; best = candidate; }
                }
            return best;
        }

        private void Navigate(Vector2 destination, RtsShipCommand.Snapshot state)
        {
            var displacement = BattlefieldGeometry.Delta(_ship.Body.WorldPosition(), destination);
            float tolerance = Mathf.Max(0.6f, _ship.Body.Scale * 0.15f);
            if (displacement.magnitude <= tolerance && _ship.Body.Velocity.magnitude < 0.8f)
            {
                _controls.Thrust = 0;
                _command.Arrived(state.Revision);
                return;
            }
            // Velocity steering brakes using the real engine rather than teleporting
            // ships or zeroing their physical velocity when an order finishes.
            var accel = Mathf.Max(0.1f, _ship.Engine.Propulsion);
            var desiredSpeed = Mathf.Min(_ship.Engine.MaxVelocity * 0.85f,
                Mathf.Sqrt(2f * accel * Mathf.Max(0f, displacement.magnitude - tolerance)) * 0.65f);
            var correction = displacement.normalized * desiredSpeed - _ship.Body.Velocity;
            if (correction.magnitude < 0.2f) { _controls.Thrust = 0; return; }
            var course = RotationHelpers.Angle(correction);
            _controls.Course = course;
            _controls.Thrust = Mathf.Abs(Mathf.DeltaAngle(_ship.Body.Rotation, course)) < 25f
                ? Mathf.Clamp01(correction.magnitude / Mathf.Max(1f, accel * 0.4f)) : 0;
        }
    }
}
