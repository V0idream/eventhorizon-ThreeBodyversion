using Combat.Component.Ship;
using Combat.Component.Ship.Effects;
using Combat.Component.Unit.Classification;
using Combat.Scene;
using Combat.Unit;

namespace Combat.Ai
{
	public class Computer : IController
	{
		public Computer(IScene scene, IShip ship, int level, bool autopilotMode)
		{
			_ship = ship;
			_level = level;
			_scene = scene;
			_autopilotMode = autopilotMode;
			_attackRange = Helpers.ShipMaxRange(_ship);
			_targets = new TargetList(_scene);
			_threats = new ThreatList(_scene);
		}

		public ControllerStatus Status
		{
            get
            {
				if (!_ship.IsActive()) return ControllerStatus.Dead;
				if (_autopilotMode && _autoPilotCooldown > 0) return ControllerStatus.Idle;
				return ControllerStatus.Active;
			}
		}

		public void Update(float deltaTime, in AiManager.Options options)
		{
			if (_autopilotMode)
			{
				if (_ship.Controls.DataChanged)
				{
					_ship.Controls.DataChanged = false;
					_autoPilotCooldown = AutoPilotDelay;
				}

				if (_autoPilotCooldown > 0)
				{
					RadarStatus.Pilot(_ship, false);
					_autoPilotCooldown -= deltaTime;
					return;
				}
			}

			if (_autopilotMode) RadarStatus.Pilot(_ship, true);
			var enemy = GetEnemy();
			if (enemy == null)
			{
				Stop();
				return;
			}
			var strategy = GetStrategy();
			if (strategy == null)
			{
				// A dynamically spawned combatant can temporarily have no
				// applicable strategy (for example while ranges are being
				// recalculated). Normal battles do not expose this because their
				// fleet initialization happens before the first AI tick. Adventure
				// ships can appear during runtime, so fall back to the standard
				// close-range combat behaviour instead of freezing the ship.
				strategy = new CloseRange(_ship, enemy, _level, _scene);
				_strategy = strategy;
			}

			_threats.Update(deltaTime, _ship, strategy);
		    _targets.Update(deltaTime, _ship, enemy);
			var context = new Context(_ship, enemy, _targets, _threats, _currentTime);

			strategy.Apply(context, _controls);
			_controls.Apply(_ship);

			_currentTime += deltaTime;
			_enemyUpdateCooldown -= deltaTime;
			_strategyUpdateCooldown -= deltaTime;

			if (_autopilotMode)
				_ship.Controls.DataChanged = false;
		}

		private void Stop()
		{
			_ship.Controls.Throttle = 0;
			_ship.Controls.Course = null;
			_ship.Controls.Systems.Clear();
		}

		private IStrategy GetStrategy()
		{
		    if (!_enemy.IsActive())
		        return null;//_strategy = _ship.Type.Side == UnitSide.Player ? new CollectLoot() : null;
		    if (_level < 0)
		        return null;

			if (_strategy != null && _strategyUpdateCooldown > 0)
				return _strategy;

			_strategy = StrategySelector./*BestAvailable*/Random(_ship, _enemy, _level, new System.Random(), _scene);
			_strategyUpdateCooldown = StrategyUpdateInterval;

			//UnityEngine.Debug.Log("Strategy: " + _strategy.GetType().Name);
			return _strategy;
		}

		private IShip GetEnemy()
		{
			if (RadarStatus.ShortScan(_ship))
			{
				var local = RadarStatus.ResolveLocal(_ship, _scene);
				if (local != _enemy) _strategy = null;
				_enemyUpdateCooldown = 0;
				return _enemy = local;
			}
			if (_enemy.IsActive() && CombatRelations.AreEnemies(_ship.Type, _enemy.Type) &&
				_enemyUpdateCooldown > 0)
				return _enemy;

			_enemyUpdateCooldown = EnemyUpdateInterval;

			var newEnemy = _scene.Ships.GetEnemyForMissile(_ship, 0, _attackRange, 360, true, true);
			// Adventure enemies are spawned as active combatants around the player.
			// Keep the same lock behaviour as a normal encounter: if the normal
			// missile target resolver does not return a target immediately, the
			// hostile ship directly acquires the player instead of entering an idle
			// strategy state.
			if (newEnemy == null && _ship.Type.Side == UnitSide.Enemy &&
				_scene.PlayerShip != null && _scene.PlayerShip.IsActive() &&
				CombatRelations.AreEnemies(_ship.Type, _scene.PlayerShip.Type))
			{
				newEnemy = _scene.PlayerShip;
			}
			if (newEnemy != _enemy)
				_strategy = null;

			return _enemy = newEnemy;
		}

		private IShip _enemy;
		private float _enemyUpdateCooldown;
		private float _strategyUpdateCooldown;
		private float _currentTime;
		private float _autoPilotCooldown = AutoPilotDelay;
		private IStrategy _strategy;
		private readonly bool _autopilotMode;
		private readonly ShipControls _controls = new();
	    private readonly ThreatList _threats;
	    private readonly TargetList _targets;
        private readonly float _attackRange;
		private readonly int _level;
 		private readonly IShip _ship;
	    private readonly IScene _scene;
		private const float EnemyUpdateInterval = 5.0f;
		private const float StrategyUpdateInterval = 10.0f;
	    private const float AutoPilotDelay = 2.0f;

        public class Factory : IControllerFactory
        {
			public Factory(IScene scene, int level, bool autopilotMode = false)
			{
				_scene = scene;
				_level = level;
				_autopilotMode = autopilotMode;
			}

			public IController Create(IShip ship)
            {
				return new Computer(_scene, ship, _level, _autopilotMode);
			}

			private readonly bool _autopilotMode;
			private readonly int _level;
			private readonly IScene _scene;
        }
	}
}
