using System;
using Combat.Component.Body;
using Combat.Component.Ship;
using Combat.Component.Ship.Effects;
using Combat.Component.Unit;
using Combat.Component.Unit.Classification;
using Combat.Unit;
using Services.Settings;
using UnityEngine;
using Zenject;
using Combat.Component.Systems.Devices;

namespace Combat.Scene
{
    public class Scene : IScene, ITickable, IFixedTickable, IDisposable
    {
        [Inject] private readonly ShipCreatedSignal.Trigger _shipCreatedTrigger;
        [Inject] private readonly ShipDestroyedSignal.Trigger _shipDestroyedTrigger;

        [Inject]
        public Scene(IGameSettings gameSettings, SceneSettings settings, IViewRect viewRect)
        {
            _viewRect = viewRect;

            if (gameSettings.CenterOnPlayer)
                settings.PlayerAlwaysInCenter = true;

            _settings = settings;
            BattlefieldGeometry.Configure(settings);

            _unitList.UnitAdded += OnUnitAdded;
            _unitList.UnitRemoved += OnUnitRemoved;
        }

        public SceneSettings Settings => _settings;

        public void AddUnit(IUnit unit)
        {
            _unitList.Add(unit);
        }

        public IUnitList<IShip> Ships => _shipList;
        public IUnitList<IUnit> Units => _unitList;

        public Vector2 ViewPoint => _viewRect.Center;

        public Rect ViewRect
        {
            get
            {
                var offset = _disturbance * RotationHelpers.Direction(_random.Next(360));
                var rect = _viewRect.Rect;
                rect.x += offset.x;
                rect.y += offset.y;
                return rect;
            }
        }

        public IShip PlayerShip
        {
            get
            {
                if (_settings.RtsMode && !_activePlayerShip.IsActive())
                {
                    lock (_shipList.LockObject)
                        foreach (var ship in _shipList.Items)
                            if (ship.IsActive() && ship.Type.Side == UnitSide.Player && ship.Type.Class == UnitClass.Ship)
                            { _activePlayerShip = ship; break; }
                }
                return _activePlayerShip;
            }
        }
        public IShip EnemyShip => LockedEnemyShip != null && LockedEnemyShip.IsActive() ? LockedEnemyShip : null;
        private readonly CombatSight _sight = new();
        public void PublishSight(UnityEngine.Camera camera)
        {
            _sight.Publish(camera);
            // Pan/zoom may change between physics ticks, including in RTS.
            if (_lockedTarget != null && !VisibleDuringInterference(_lockedTarget))
                _lockedTarget = null;
        }

        private bool VisibleDuringInterference(IUnit unit) =>
            !RadarStatus.IsJammed(_activePlayerShip) || RadarStatus.OnScreen(_activePlayerShip, unit);

        public IShip LockedEnemyShip => LockedTarget as IShip;
        public IUnit LockedTarget => _lockedTarget != null && VisibleDuringInterference(_lockedTarget) ? _lockedTarget : null;
        public void LockTarget(IShip ship)
        {
            LockUnit(ship);
        }

        public void LockUnit(IUnit unit)
        {
            if (unit == null)
            {
                _lockedTarget = null;
                return;
            }

            if (!unit.IsActive() || _activePlayerShip == null || !_activePlayerShip.IsActive() ||
                !VisibleDuringInterference(unit))
            {
                _lockedTarget = null;
                return;
            }

            if (unit is IShip ship)
            {
                // Fringe World mass-produced drones remain combat units, but
                // they are intentionally not valid player radar-lock targets.
                // This only affects explicit radar locking; weapons, collision
                // and AI targeting keep their normal drone behaviour.
                if (ship.Type.Class == UnitClass.Drone && ship.Type.FactionId == 25)
                {
                    _lockedTarget = null;
                    return;
                }

                var detectable = RadarStatus.CanDetect(_activePlayerShip, ship);
                var normalEnemy = CombatRelations.AreEnemiesForDisplay(_activePlayerShip.Type, ship.Type);
                var convertedFallback = TemporaryConversionEffect.CanPlayerAttack(_activePlayerShip, ship);
                _lockedTarget = detectable && (normalEnemy || convertedFallback)
                    ? ship
                    : null;
                return;
            }

            // Special projectiles such as the player-fired macro-electron are
            // valid radar targets even though they are not ships.  Keep this
            // lock separate from LockedEnemyShip so weapon auto-aim continues
            // to use the enemy ship lock when one is selected.
            if (unit.Type.Owner == _activePlayerShip ||
                CombatRelations.AreEnemies(_activePlayerShip.Type, unit.Type) ||
                CombatRelations.AreAllies(_activePlayerShip.Type, unit.Type))
                _lockedTarget = unit;
        }
        
        public void Tick()
        {
            _unitList.UpdateCollection();
            _unitList.UpdateItems(UpdateUnitView);

            _viewRect.Update(_activePlayerShip, _nearestEnemyShip, _playerInCenter);
            _disturbance *= 1 - 2 * Time.unscaledDeltaTime;
        }

        public void FixedTick()
        {
            _unitList.UpdateItems(UpdateUnitPhysics);
            WarpTrailEffect.ApplySceneEffects(this);
            UpdateEnemies();
            CheckBounds();

            _lastUpdateTime = Time.fixedTime;
        }

        public Vector2 FindFreePlace(float minDistance, UnitSide unitSide)
        {
            var center = _activePlayerShip?.Body.WorldPosition() ?? Vector2.zero;

            for (var i = 0; i < 100; ++i)
            {
                var position = new Vector2(center.x + _random.Next(-_settings.AreaWidth/2, _settings.AreaWidth / 2), center.y + _random.Next(-_settings.AreaHeight / 2, _settings.AreaHeight / 2));

                var isFree = true;

                lock (_shipList.LockObject)
                {
                    foreach (var ship in _shipList.Items)
                    {
                        if (ship.Type.Side.IsAlly(unitSide))
                            continue;
                        if (BattlefieldGeometry.Distance(ship.Body.WorldPosition(), position) >= minDistance)
                            continue;

                        isFree = false;
                        break;
                    }
                }

                if (isFree)
                    return position;
            }

            return center;
        }

        public void Shake(float amplitude)
        {
            _disturbance = Mathf.Max(_disturbance, amplitude);
        }

        public void Dispose()
        {
			Clear();
        }

		public void Clear()
		{
            _sight.Publish(null);
            _lockedTarget = null;
            global::Combat.Factory.EdgeDroneRuntime.Release(this);
            WarpTrailEffect.ClearAll();
            TimeRiftField.ClearAll();
			_unitList.Clear();
			_shipList.Clear();
		}

		private bool UpdateUnitView(IUnit unit)
        {
            unit.UpdateView(Time.deltaTime);
            return unit.IsActive();
        }

        private bool UpdateUnitPhysics(IUnit unit)
        {
            var deltaTime = _lastUpdateTime > 0 ? Time.fixedTime - _lastUpdateTime : Time.fixedDeltaTime;
            unit.UpdatePhysics(deltaTime);
            return unit.IsActive();
        }

        private void OnUnitAdded(IUnit unit)
        {
            if (!(unit is IShip ship))
                return;

            _shipList.Add(ship);

            if (ship.Type.Class == UnitClass.Ship)
            {
                switch (ship.Type.Side)
                {
                    case UnitSide.Player:
                        if (!_activePlayerShip.IsActive())
                            _activePlayerShip = ship;
                        _viewRect.Zoom();
                        break;
                    case UnitSide.Enemy:
                        if (!_nearestEnemyShip.IsActive())
                            _nearestEnemyShip = ship;
                        break;
                }
            }

            // Only a player-controlled hull gets the player's optical view.
            // Enemy AI, uncommanded collaborators, decoys and drones do not.
            if (ship.Type.Class == UnitClass.Ship && ship.Type.Owner == null &&
                (_settings.RtsMode ? ship.Type.Side == UnitSide.Player || ship.Type.Side == UnitSide.Ally :
                    ReferenceEquals(ship, _activePlayerShip)) &&
                ship.Systems is Combat.Component.Systems.ShipSystems systems)
                systems.Sight = _sight;
            _shipCreatedTrigger.Fire(ship);
        }

        private void OnUnitRemoved(IUnit unit)
        {
            if (!(unit is IShip ship))
                return;

            if (ship.Systems is Combat.Component.Systems.ShipSystems systems && systems.Sight == _sight)
                systems.Sight = null;
            _shipList.Remove(ship);
            _shipDestroyedTrigger.Fire(ship);
        }

        private void UpdateEnemies()
        {
            if (_settings.RtsMode) _activePlayerShip = PlayerShip;
            if (_activePlayerShip == null)
                return;

            var enemyCount = 0;
            var position = _activePlayerShip.Body.Position;
            var minDistance = float.MaxValue;
            _nearestEnemyShip = null;
            if (_lockedTarget == null || !_lockedTarget.IsActive() || !VisibleDuringInterference(_lockedTarget) ||
                _lockedTarget is IShip lockedShip && !RadarStatus.CanDetect(_activePlayerShip, lockedShip))
                _lockedTarget = null;

            lock (_shipList.LockObject)
            {
                foreach (var ship in _shipList.Items)
                {
                    if (ship.IsActive() && ship.Type.Class == UnitClass.Ship &&
                        CombatRelations.AreEnemiesForDisplay(_activePlayerShip.Type, ship.Type))
                    {
                        enemyCount++;
                        var distance = BattlefieldGeometry.SqrDistance(ship.Body.Position, position);
                        if (distance < minDistance)
                        {
                            minDistance = distance;
                            _nearestEnemyShip = ship;
                        }
                    }
                }
            }

            _playerInCenter = _settings.PlayerAlwaysInCenter || enemyCount > 1;
        }

        private void CheckBounds()
        {
            if (_activePlayerShip == null)
                return;

            if (_cooldown > 0)
            {
                _cooldown -= Time.deltaTime;
                return;
            }
            _cooldown = 0.5f;

            var center = _settings.RtsMode ? Vector2.zero : _activePlayerShip.Body.Position;

            lock (_unitList.LockObject)
            {
                foreach (var unit in _unitList.Items)
                {
                    if (unit == _activePlayerShip && !_settings.RtsMode)
                        continue;
                    if (unit.Body.Parent != null)
                        continue;
                    if (unit.Type.Class == UnitClass.Limb)
                        continue;

                    var changed = false;

                    var position = unit.Body.Position;

                    if (position.x - center.x > 0.5f * _settings.AreaWidth)
                    {
                        position.x -= _settings.AreaWidth;
                        changed = true;
                    }
                    else if (position.x - center.x < -0.5f * _settings.AreaWidth)
                    {
                        position.x += _settings.AreaWidth;
                        changed = true;
                    }

                    if (position.y - center.y > 0.5f * _settings.AreaHeight)
                    {
                        position.y -= _settings.AreaHeight;
                        changed = true;
                    }
                    else if (position.y - center.y < -0.5f * _settings.AreaHeight)
                    {
                        position.y += _settings.AreaHeight;
                        changed = true;
                    }

                    if (changed)
                        unit.Body.Move(position);
                }
            }
        }

        private float _cooldown;
        private float _disturbance;
        private float _lastUpdateTime;

        private bool _playerInCenter;
        private IShip _activePlayerShip;
        private IShip _nearestEnemyShip;
        private IUnit _lockedTarget;

        private readonly UnitList<IUnit> _unitList = new UnitList<IUnit>();
        private readonly ShipList _shipList = new ShipList();

        private readonly IViewRect _viewRect;
        private readonly SceneSettings _settings;
        private readonly System.Random _random = new System.Random();
    }
}
