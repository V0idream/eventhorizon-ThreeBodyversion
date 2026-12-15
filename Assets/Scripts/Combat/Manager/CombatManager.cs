using UnityEngine;
using System.Linq;
using System.Collections.Generic;
using Combat.Ai;
using Combat.Component.Ship;
using Combat.Component.Triggers;
using Combat.Component.Bullet;
using Combat.Component.Controller;
using Combat.Component.Unit;
using Combat.Component.Unit.Classification;
using Combat.Domain;
using Combat.Factory;
using Combat.Scene;
using Combat.Unit;
using Combat.Unit.Ship.Effects.Special;
using GameStateMachine.States;
using Services.Audio;
using Services.Messenger;
using GameDatabase;
using Gui.Combat;
using Maths;
using Zenject;
using GameDatabase.Enums;
using GameDatabase.Extensions;
using Combat.Ai.Calculations;
using Combat.Component.Platform;
using Combat.Component.Systems.Weapons;
using Combat.Component.Systems.Devices;
using GameServices.Player;
using GameServices.Captains;
using Game.Adventure;

namespace Combat.Manager
{
    public class CombatManager : IInitializable, ITickable
    {
        public enum AllyOrder
        {
            Free,
            Attack,
            Defend,
        }

        [Inject]
        private CombatManager(
            IMessenger messenger,
            ISoundPlayer soundPlayer,
            ExitSignal.Trigger exitTrigger,
            CombatRetreatSignal.Trigger combatRetreatTrigger,
            CaptainService captains)
        {
            _soundPlayer = soundPlayer;
            _exitTrigger = exitTrigger;
            _combatRetreatTrigger = combatRetreatTrigger;
            _captains = captains;
            _messenger = messenger;

            _messenger.AddListener(EventType.EscapeKeyPressed, OnEscapeKeyPressed);
            _messenger.AddListener<IShip>(EventType.CombatShipCreated, OnShipCreated);
            _messenger.AddListener<IShip>(EventType.CombatShipDestroyed, OnShipDestroyed);
        }

        [Inject] private readonly IScene _scene;
        [InjectOptional] private LandingSites _landing;
        [Inject] private readonly IDatabase _database;
        [Inject] private readonly ShipControlsPanel _shipControlsPanel;
        [Inject] private readonly ShipFactory _shipFactory;
        [Inject] private readonly ControllerFactory _controllerFactory;
        [Inject] private readonly SpaceObjectFactory _spaceObjectFactory;
        [Inject] private readonly EffectFactory _effectFactory;

        [Inject] private readonly ShipSelectionPanel _shipSelectionPanel;
        [Inject] private readonly ShipStatsPanel _playerStatsPanel;
        [Inject] private readonly ShipStatsPanel _enemyStatsPanel;
        [Inject] private readonly CombatMenu _combatMenu;
        [Inject] private readonly Settings _settings;
        [Inject] private readonly RadarPanel _radarPanel;
        [Inject] private readonly ICombatModel _combatModel;
        [Inject] private readonly AdventureRun _adventureRun;
        [InjectOptional] private readonly global::Services.Localization.ILocalization _captainLocale;
        private readonly CaptainDuty _captainDuty = new();

        public void Initialize()
        {
            UnityEngine.Debug.Log("OnCombatStarted");
            if (_landing == null && !_adventureRun.Active && _combatModel is CombatModel &&
                GameServices.Multiplayer.MultiplayerSession.Instance?.IsActive != true)
                _landing = new LandingSites(_scene.Settings.AreaWidth, _scene.Settings.AreaHeight);
            // Snapshot once. A retry starts fresh, but a change of hull does not.
            _captainDuty.Begin(_captains.Selected, _scene.Settings.RtsMode,
                GameServices.Multiplayer.MultiplayerSession.Instance?.IsActive == true, _captainLocale);
            _zhangBeihaiRescueUsed = false;
            _chuYanDamageBonuses.Clear();
            _pendingCaptainBonusShip = null;

            var random = new System.Random();

            var level = _database.GalaxySettings.EnemyLevel(_combatModel.Rules.StarLevel);
            var powerMultiplier = Experience.LevelToPowerMultiplier(level);

            if (!_combatModel.Rules.DisableAsteroids)
            {
                for (int i = 0; i < 10; ++i)
                {
                    var size = Random.Range(2f, 5f);
                    var position = _scene.FindFreePlace(20f, UnitSide.Undefined);

                    var weight = size * size * 5f;
                    var hitPoints = size * size * 100 * powerMultiplier;
                    var damageMultiplier = powerMultiplier;

                    var velocity = Random.insideUnitCircle * 10 / size;
                    _spaceObjectFactory.CreateAsteroid(position, velocity, size, weight, hitPoints, damageMultiplier);
                }
            }

            if (!_combatModel.Rules.DisablePlanet)
            {
                var r = random.NextFloat();
                var g = Mathf.Sqrt(1f - r * r);
                var b = random.NextFloat();
                var color = Color.Lerp(new Color(r, g, b), Color.gray, 0.5f);

                var position = new Vector2(_scene.Settings.AreaWidth * random.NextFloat(), _scene.Settings.AreaHeight * random.NextFloat());
                var size = 30 + random.NextFloat() * 10;
                _spaceObjectFactory.CreatePlanet(position, size, color);
            }

            // The original implementation relied on an update-tick fallback to
            // create the first enemy. That leaves the battlefield empty during
            // scene startup and lets the counter prefab display its placeholder
            // value. Create the complete initial wave here instead.
            var initialEnemies = _combatModel.IsStarbaseDefense
                ? _combatModel.EnemyFleet.Ships.Count
                : Mathf.Max(1, _combatModel.Rules.InitialEnemyShips);
            var enemiesToCreate = Mathf.Max(0, initialEnemies - ActiveEnemyCount());
            foreach (var ship in _combatModel.EnemyFleet.Ships
                         .Where(item => item.Status == ShipStatus.Ready)
                         .Take(enemiesToCreate)
                         .ToArray())
                CreateShip(ship);

            foreach (var ally in _combatModel.AllyFleet.Ships
                         .Where(item => !item.IsCollaborativeAlly)
                         .Where(item => item.Status == ShipStatus.Ready)
                         .ToArray())
                CreateShip(ally);

            UpdateEnemyCounter(true);
            CheckIfCanCallNextEnemy();
        }

        public void OnShipCreated(IShip ship)
        {
            if (ship.Type.Class != UnitClass.Ship)
                return;

            CheckIfCanCallNextEnemy();

            switch (ship.Type.Side)
            {
                case UnitSide.Player:
					_manualShipChangePending = false;
                    if (_controllerFactory.Rts?.Enabled != true) _shipControlsPanel.Load(ship);
                    if (_captainDuty.Selected == CaptainId.ChuYan && ship.Type.Owner == null)
                        _pendingCaptainBonusShip = ship;
                    _messenger.Broadcast(EventType.PlayerShipCountChanged,
                        _combatModel.PlayerFleet.Ships.Count(item => item.Status == ShipStatus.Ready));
                    break;
                case UnitSide.Enemy:
                    _radarPanel.Add(ship);
                    // Factory events are raised before ShipInfo stores the new
                    // unit. Defer the authoritative status/count refresh.
                    _enemyCounterDirty = true;
                    break;
                case UnitSide.Ally:
                    _radarPanel.Add(ship);
                    break;
            }
        }

        public void OnShipDestroyed(IShip ship)
        {
            if (ship.Type.Class != UnitClass.Ship)
                return;

            TryRestoreZhangBeihaiShip(ship);
            TryApplyChuYanBattleBonus(ship);

            if (ship.Type.Side == UnitSide.Enemy)
            {
                // ShipInfo is updated after the factory event is emitted, so
                // the authoritative count is synchronized on the next Tick.
                _enemyCounterDirty = true;
            }
			else if (ship.Type.Side == UnitSide.Ally)
			{
				var allyInfo = _combatModel.AllyFleet.GetInfo(ship);
				if (allyInfo != null && allyInfo.IsCollaborativeAlly && !ReferenceEquals(allyInfo, _collaboratorBeingTransferred))
				{
					// A carried ship destroyed while fighting as an ally must also
					// disappear from the player's reserve. Otherwise the takeover
					// path can recreate that already-destroyed hull.
					var reserve = _combatModel.PlayerFleet.Ships.FirstOrDefault(item =>
						ReferenceEquals(item.ShipData, allyInfo.ShipData));
					if (reserve != null && reserve.Status == ShipStatus.Ready)
						reserve.Destroy();
				}
			}

            CheckIfCanCallNextEnemy();
        }

        public void CreateShip(IShipInfo ship)
        {
            if (_scene.Settings.RtsMode && ship?.Side == UnitSide.Player && _combatModel.PlayerFleet.Ships.Contains(ship))
            {
                DeployRtsFleet(ship);
                return;
            }
            if (_adventureRun.Active && ship != null && ship.Side == UnitSide.Player)
            {
                var adventureAlly = _combatModel.AllyFleet.Ships.FirstOrDefault(item =>
                    ReferenceEquals(item.ShipData, ship.ShipData) && item.Status == ShipStatus.Active);
                adventureAlly?.Destroy();
            }
            PlaceShip(ship, _scene.FindFreePlace(40, ship.Side), null, _landing);
        }

        public void DeployRtsFleet(IShipInfo first)
        {
            if (!_scene.Settings.RtsMode) return;
            var ready = _combatModel.PlayerFleet.Ships.Where(s => s.Status == ShipStatus.Ready)
                .OrderBy(s => ReferenceEquals(s, first) ? 0 : 1).ToArray();
            if (ready.Length == 0) return;
            var spacing = Mathf.Max(10f, ready.Max(s => s.ShipData.Model.ModelScale) * 1.5f + 4f);
            var columns = Mathf.CeilToInt(Mathf.Sqrt(ready.Length));
            var origin = _scene.FindFreePlace(60, UnitSide.Player);
            var halfWidth = Mathf.Max(0, _scene.Settings.AreaWidth * .5f - columns * spacing * .5f);
            var halfHeight = Mathf.Max(0, _scene.Settings.AreaHeight * .5f - columns * spacing * .5f);
            origin = new Vector2(Mathf.Clamp(origin.x, -halfWidth, halfWidth), Mathf.Clamp(origin.y, -halfHeight, halfHeight));
            for (var i = 0; i < ready.Length; i++)
            {
                // Campaign/adventure allies can reference the same owned hull.
                // Deploy its PlayerFleet record exactly once so damage/loss is retained.
                foreach (var duplicate in _combatModel.AllyFleet.Ships.Where(a =>
                    ReferenceEquals(a.ShipData, ready[i].ShipData) && a.Status == ShipStatus.Active).ToArray())
                    duplicate.ShipUnit.Vanish();
                var offset = new Vector2(i % columns - (columns - 1) * .5f, i / columns - (columns - 1) * .5f) * spacing;
                PlaceShip(ready[i], origin + offset, 0, _landing, i);
            }
            _hasActivatedPlayerShip = true;
            _nextPlayerShipCooldown = 0;
        }

        public void CycleAllyOrder()
        {
            AllyTactic = AllyTactic == AllyOrder.Free
                ? AllyOrder.Attack
                : AllyTactic == AllyOrder.Attack
                    ? AllyOrder.Defend
                    : AllyOrder.Free;
        }

        public AllyOrder AllyTactic { get; private set; } = AllyOrder.Free;

        public string AllyOrderName => AllyTactic switch
        {
            AllyOrder.Attack => "攻击",
            AllyOrder.Defend => "防御",
            _ => "自由",
        };

        // Explicit story coordinates and transfers keep their authored position.
        internal void CreateShip(IShipInfo ship, Vector2 position, float? initialRotation = null) =>
            PlaceShip(ship, position, initialRotation, null);

        private void PlaceShip(IShipInfo ship, Vector2 position, float? initialRotation, LandingSites sites, int seat = -1)
        {
            if (ship == null || ship.Status != ShipStatus.Ready)
                return;
            if (sites != null && !sites.Resolve(ship, seat, position, out position))
                return; // A saturated field leaves the reserve intact and Ready.

            ship.Create(_shipFactory, position, ship.Side == UnitSide.Enemy
                ? _combatModel.EnemyFleet.AiLevel
                : ship.Side == UnitSide.Ally
                    ? _combatModel.AllyFleet.AiLevel
                    : _combatModel.PlayerFleet.AiLevel,
                initialRotation);
            sites?.Register(ship);
            if (ship.ShipUnit is Combat.Component.Ship.Ship arriving &&
                arriving.Specification.Info.ShipType != ShipType.Starbase &&
                arriving.Type.Class == UnitClass.Ship)
            {
                var camera = UnityEngine.Camera.main;
                var angle = initialRotation ?? arriving.Body.Rotation;
                var direction = RotationHelpers.Direction(angle);
                var distance = camera != null && camera.orthographic
                    ? Mathf.Max(camera.orthographicSize * (camera.aspect + 1), 35) : 45;
                distance = Mathf.Clamp(distance + arriving.Body.Scale, 35, 160);
                arriving.BeginArrival(position - direction * distance, position, sites == null ? null : sites.Landing);
            }
        }

        public bool IsGamePaused { get { return _pausedCount > 0 || _reportPending || OverlayPaused; } }
        [InjectOptional] private readonly Combat.Helpers.BattleTelemetry _telemetry;
        public event System.Action<System.Action, string> ReportRequested;
        public bool OverlayPaused { get; set; }
        private bool _reportPending;
        private void EndWithReport(System.Action finish, string title)
        {
            if (_reportPending) return;
            if (ReportRequested == null) { finish(); return; }
            _reportPending = true; _telemetry?.Finish();
            ReportRequested.Invoke(finish, title);
        }

        public void OnEscapeKeyPressed()
        {
            if (_combatMenu)
                _combatMenu.Open();
        }

        public void Surrender()
        {
            _combatModel.PlayerFleet.DestroyAllShips();
            Exit();
        }

        public void Retreat()
        {
            EndWithReport(() => _combatRetreatTrigger.Fire(), "撤退复盘");
        }

        public void Exit()
        {
            EndWithReport(() => { _exitTrigger.Fire(); _scene.Clear(); }, "战后复盘");
        }

        public bool CanChangeShip()
        {
            if (_scene.Settings.RtsMode) return false;
            if (_adventureRun.Active)
                return _combatModel.PlayerFleet.Ships.Any(item => item.Status != ShipStatus.Destroyed);
            if (_combatModel.Rules.ShipSelection != PlayerShipSelectionMode.Default) return false;
            return _combatModel.PlayerFleet.IsAnyShipLeft();
        }

        public bool CanKillAllEnemies => _combatModel.Rules.KillThemAllButton;

        public void ChangeShip()
        {
            if (_scene.Settings.RtsMode) return;
            var player = _scene.PlayerShip;
            if (!player.IsActive() || player.Effects.All.OfType<ShipRetreatEffect>().Any())
                return;

            if (_captainDuty.Selected == CaptainId.ZhangBeihai)
            {
                _manualShipChangePending = true;
                _nextPlayerShipCooldown = _nextShipMaxCooldown;
                player.Vanish();
                return;
            }

			_manualShipChangePending = true;
			_nextPlayerShipCooldown = 0f;
            var chargeEffect = new ShipRetreatingEffect(player, _effectFactory, ConditionType.OnActivate, ConditionType.OnDeactivate);
            var warpEffect = new ShipWarpEffect(player, _effectFactory, _soundPlayer, _settings.ShipWarpSound, ConditionType.OnDeactivate);
            var soundEffect = new SoundLoopEffect(_soundPlayer, _settings.ShipRetreatSound, ConditionType.OnActivate, ConditionType.OnDeactivate);
            // Changing the active ship is not a combat retreat.  Firing the retreat
            // signal here moves the star-map state while the combat ship-selection
            // flow is still running, which leaves the regular combat scene black.
            player.AddEffect(new ShipRetreatEffect(7.0f, null, soundEffect, warpEffect, chargeEffect));
        }

        public void KillAllEnemies()
        {
            _combatModel.EnemyFleet.DestroyAllShips();
        }

        public bool CanCallNextEnemy() { return _canCallNextEnemy; }

        public void CallNextEnemy()
        {
            if (!CanCallNextEnemy())
                return;

            var shipInfo = GetNextEnemy();
            if (shipInfo == null)
                return;

            CreateShip(shipInfo);
            if (shipInfo.Status == ShipStatus.Active) _soundPlayer.Play(_settings.ReinforcementSound);
        }

        public bool TryCallNextEnemyAutomatically()
        {
            var activeEnemies = ActiveEnemyCount();
            if (activeEnemies >= AutoEnemyLimit || _reinforcementCooldown < AutoEnemySpawnCooldown)
                return false;

            var shipInfo = GetNextEnemy();
            if (shipInfo == null)
                return false;

            CreateShip(shipInfo);
            if (shipInfo.Status != ShipStatus.Active)
            {
                _reinforcementCooldown = AutoEnemySpawnCooldown - .5f;
                return false;
            }
            _reinforcementCooldown = 0;
            _soundPlayer.Play(_settings.ReinforcementSound);
            return true;
        }

        private void CheckIfCanCallNextEnemy()
        {
            _canCallNextEnemy = _combatModel.Rules.NextEnemyButton &&
                                _combatModel.EnemyFleet.AnyAvailableShip() != null;
        }

        public void Tick()
        {
            if (_reportPending || OverlayPaused) return;
            if (_combatModel == null)
                return;

            ProcessUniverseRestartRequest();

            ApplyPendingCaptainBonus();
            UpdateLocalGame();
        }

        private void ProcessUniverseRestartRequest()
        {
            if (!UniverseRestartRuntime.TryConsume(out var source) || source == null)
                return;

            // Universe Restart is a player-side emergency reset. Enemy AI does
            // not own the ship-selection UI and therefore cannot execute the
            // player-facing replacement flow safely.
            if (source.Type.Side != UnitSide.Player)
                return;

            var sourceInfo = _combatModel.PlayerFleet.GetInfo(source);
            if (sourceInfo == null)
                return;

            // "Clear the battlefield" is capped at ten ships. The restart hull
            // itself always pays the activation price and is not counted toward
            // that cap. When more than ten other ships are present, choose ten
            // without replacement rather than favoring a side or size class.
            var candidates = _scene.Ships.Items
                .Where(item => item != null && item != source && item.IsActive())
                .ToList();
            var clearCount = Mathf.Min(10, candidates.Count);
            for (var i = 0; i < clearCount; ++i)
            {
                var index = Random.Range(i, candidates.Count);
                (candidates[i], candidates[index]) = (candidates[index], candidates[i]);
                var clearedShip = candidates[i];
                if (clearedShip.Type.Side == UnitSide.Enemy)
                {
                    // Vanish() only makes a ShipInfo Ready again, so the old
                    // implementation appeared to erase enemies and then simply
                    // respawned them. Mark the fleet entry Destroyed instead.
                    var enemyInfo = _combatModel.EnemyFleet.GetInfo(clearedShip);
                    if (enemyInfo != null)
                        enemyInfo.Destroy();
                    else
                        clearedShip.Vanish();
                }
                else
                {
                    clearedShip.Vanish();
                }
            }

            source.Vanish();
            if (_adventureRun.Active)
                _adventureRun.RemoveShip(sourceInfo.ShipData);
            _combatModel.PlayerFleet.Remove(sourceInfo);

            // Every surviving player-owned hull is restored to a clean ready
            // state, including ships destroyed before the reset was activated.
            // Active player ships are withdrawn first so the user makes an
            // explicit post-reset selection instead of being auto-deployed.
            foreach (var info in _combatModel.PlayerFleet.Ships.ToArray())
            {
                if (info.ShipUnit != null && info.ShipUnit.IsActive())
                    info.ShipUnit.Vanish();
                if (info is ShipInfo concrete)
                    concrete.RestoreForNextActivation(1f);
            }

            // Universe Restart restores friendly participants too. They remain
            // allies rather than being moved into the player's selectable list.
            foreach (var info in _combatModel.AllyFleet.Ships.ToArray())
            {
                if (info.ShipUnit != null && info.ShipUnit.IsActive())
                    info.ShipUnit.Vanish();
                if (info is ShipInfo concrete)
                    concrete.RestoreForNextActivation(1f);
            }

            if (_combatModel.PlayerFleet.Ships.Count == 0)
            {
                // The activating hull is consumed by the device. With no other
                // player hull to restore/select, the reset is an immediate loss
                // rather than an empty ship-selection screen.
                if (_adventureRun.Active)
                    _adventureRun.MarkDefeat();
                _manualShipChangePending = false;
                _nextPlayerShipCooldown = _nextShipMaxCooldown + 1f;
                return;
            }

            _manualShipChangePending = true;
            _nextPlayerShipCooldown = 0f;
            _shipSelectionPanel.Open(_combatModel);
        }

        private void TryRestoreZhangBeihaiShip(IShip destroyedShip)
        {
            if (_captainDuty.Selected != CaptainId.ZhangBeihai || _zhangBeihaiRescueUsed ||
                destroyedShip.Type.Side != UnitSide.Player ||
                destroyedShip.State != UnitState.Destroyed)
                return;

            var shipInfo = _combatModel.PlayerFleet.GetInfo(destroyedShip);
            if (shipInfo == null)
                return;

            _zhangBeihaiRescueUsed = true;
            shipInfo.RestoreForNextActivation(0.10f);
            _manualShipChangePending = true;
            _nextPlayerShipCooldown = _nextShipMaxCooldown;
        }

        private void TryApplyChuYanBattleBonus(IShip destroyedShip)
        {
            if (_captainDuty.Selected != CaptainId.ChuYan || destroyedShip.Type.Side != UnitSide.Ally ||
                destroyedShip.State != UnitState.Destroyed || destroyedShip.Type.Owner != null)
                return;

            var player = _scene.PlayerShip;
            if (!player.IsActive() || player.Type.Side != UnitSide.Player || player.Type.Owner != null)
                return;

            var playerInfo = _combatModel.PlayerFleet.GetInfo(player);
            if (playerInfo == null)
                return;

            var previousBonus = _chuYanDamageBonuses.TryGetValue(playerInfo, out var savedBonus)
                ? savedBonus
                : 0f;
            var damageBonus = Mathf.Min(2.0f, previousBonus + 0.20f);
            _chuYanDamageBonuses[playerInfo] = damageBonus;

            player.Stats.Armor.Get(-player.Stats.Armor.MaxValue * 0.15f);
            player.Stats.Energy.Get(-player.Stats.Energy.MaxValue * 0.50f);
            ApplyCaptainDamageBonus(player, damageBonus);
            player.Broadcast($"黑暗战役：装甲与能量已恢复，伤害 +{Mathf.RoundToInt(damageBonus * 100f)}%", new Color(0.38f, 0.86f, 1f));
        }

        private void ApplyPendingCaptainBonus()
        {
            if (_pendingCaptainBonusShip == null)
                return;

            // Creation events precede ShipInfo registration, but this is the next
            // manager tick. Never retain a stale clone or a vanished hull.
            var ship = _pendingCaptainBonusShip;
            _pendingCaptainBonusShip = null;
            if (!ship.IsActive() || ship.Type.Side != UnitSide.Player || ship.Type.Owner != null)
                return;
            var shipInfo = _combatModel.PlayerFleet.GetInfo(ship);
            if (shipInfo == null)
                return;

            if (_captainDuty.Selected != CaptainId.ChuYan ||
                !_chuYanDamageBonuses.TryGetValue(shipInfo, out var damageBonus))
                return;

            ApplyCaptainDamageBonus(ship, damageBonus);
        }

        private static void ApplyCaptainDamageBonus(IShip ship, float damageBonus)
        {
            foreach (var weapon in ship.Systems.All.OfType<IWeapon>())
                weapon.SetCaptainDamageMultiplier(1.0f + damageBonus);
        }

        private void UpdateLocalGame()
        {
            var player = _scene.PlayerShip;
            var enemy = _scene.EnemyShip;

            UpdateEnemyCounter();

            if (player.IsActive() && !IsGamePaused)
            {
                _hasActivatedPlayerShip = true;
                DeployCollaborativeAllies(player);
                ApplyAllyOrders(player);

                var activeEnemies = ActiveEnemyCount();
                if (_captainDuty.Enabled)
                    _captainDuty.Tick(activeEnemies > 0 ? player : null, _scene.LockedEnemyShip,
                        _combatModel.PlayerFleet, Time.deltaTime);

                if (activeEnemies == 0)
                {
                    var nextEnemy = GetNextEnemy();
                    if (nextEnemy != null)
                    {
                        _reinforcementCooldown = 0;
                        CreateShip(nextEnemy);
                        _soundPlayer.Play(_settings.ReinforcementSound);
                    }
                }

                if (GetNextEnemy() != null && ActiveEnemyCount() < AutoEnemyLimit)
                {
                    _reinforcementCooldown += Time.deltaTime;
                    TryCallNextEnemyAutomatically();
                }

                if (!_adventureRun.Active && ActiveEnemyCount() == 0 && _combatModel.EnemyFleet.AnyAvailableShip() == null)
                {
                    _battleEndCooldown += Time.deltaTime;
                    if (_battleEndCooldown >= _nextShipMaxCooldown)
                    {
                        Exit();
                        return;
                    }
                }
                else
                {
                    _battleEndCooldown = 0;
                }
            }

            if (!player.IsActive())
            {
                if (_captainDuty.Enabled) _captainDuty.Detach();
				// The selection window is a deliberate pause in the replacement flow.
				// Without this guard, a later update can create the first ready ship
				// while the player is still looking at the ship-selection screen.
				if (_shipSelectionPanel.IsOpen)
					return;

				if (TryDeployDefenseStarbase())
                    return;

				if (!_manualShipChangePending && _hasActivatedPlayerShip && ThreeBodySkillState.CollaborativeCombatUnlocked && TakeControlOfLargestCollaborator())
                    return;

                _nextPlayerShipCooldown += Time.deltaTime;
                if (_nextPlayerShipCooldown > _nextShipMaxCooldown)
                {
                    _nextPlayerShipCooldown = 0;

                    if (IsPlayerDefeated())
                    {
                        UnityEngine.Debug.Log("No more ships");
                        Exit();
                    }
                    else if (_combatModel.Rules.ShipSelection.CanChooseShip())
                    {
                        _shipSelectionPanel.Open(_combatModel);
                    }
                    else
                    {
                        var shipInfo = _combatModel.PlayerFleet.AnyAvailableShip();
                        CreateShip(shipInfo);
                    }
                }
            }
            else if (player.IsActive() && enemy.IsActive() && !IsGamePaused &&
                     !TargetingHelpers.CantDetectTarget(player, enemy))
            {
                _playerStatsPanel.Open(player);
                OpenLockedTargetPanel(enemy);
            }
            else if (player.IsActive() && !IsGamePaused)
            {
                _playerStatsPanel.Open(player);
                OpenLockedTargetPanel(null);
            }
        }

        private void OpenLockedTargetPanel(IShip fallbackEnemy)
        {
            var target = _scene.LockedTarget;
            if (target is Combat.Component.Bullet.Bullet bullet && bullet.Controller is BallLightningController ballLightning && ballLightning.IsActive)
                _enemyStatsPanel.OpenBallLightning(ballLightning);
            else if (target is Combat.Component.Bullet.Bullet strategicBullet &&
                     strategicBullet.Controller is StrategicWeaponController strategic &&
                     strategic.Kind == StrategicWeaponController.WeaponKind.DualVectorFoil && strategic.IsActive)
                _enemyStatsPanel.OpenStrategicProjectile(strategic);
            else if (target is Decoy { IsCounterElectron: true } counterElectron && counterElectron.IsActive())
                _enemyStatsPanel.OpenCounterElectronDecoy(counterElectron);
            else if (fallbackEnemy != null && fallbackEnemy.IsActive())
                _enemyStatsPanel.Open(fallbackEnemy);
            else
                _enemyStatsPanel.Close();
        }

        private void DeployCollaborativeAllies(IShip player)
        {
            if (_scene.Settings.RtsMode) return;
            if (!ThreeBodySkillState.CollaborativeCombatUnlocked)
                return;

            var playerInfo = _combatModel.PlayerFleet.GetInfo(player);
            if (playerInfo == null)
                return;

            foreach (var ally in _combatModel.AllyFleet.Ships
                         .Where(item => item.IsCollaborativeAlly && item.Status == ShipStatus.Ready)
                         .Where(item => !ReferenceEquals(item.ShipData, playerInfo.ShipData))
                         .ToArray())
                CreateShip(ally);
        }

        private bool TakeControlOfLargestCollaborator()
        {
            var candidates = _combatModel.PlayerFleet.Ships
                .Where(item => item.Status == ShipStatus.Ready)
				.Where(item =>
				{
					var ally = FindCollaborativeAlly(item.ShipData);
					return ally == null || ally.Status != ShipStatus.Destroyed;
				})
                .ToArray();
            if (candidates.Length == 0)
                return false;

            var largestClass = candidates.Max(item => (int)item.ShipData.Model.SizeClass);
            var largest = candidates
                .Where(item => (int)item.ShipData.Model.SizeClass == largestClass)
                .OrderBy(_ => UnityEngine.Random.value)
                .FirstOrDefault();
            if (largest == null)
                return false;

			var collaborator = FindCollaborativeAlly(largest.ShipData);

            var position = collaborator?.ShipUnit?.Body.WorldPosition() ?? _scene.FindFreePlace(40, UnitSide.Player);
            // The friendly version represents the same carried craft.  Remove
            // it before recreating the unit with the player's controller.
			_collaboratorBeingTransferred = collaborator;
			collaborator?.Destroy();
			_collaboratorBeingTransferred = null;
            CreateShip(largest, position);
            _nextPlayerShipCooldown = 0;
            return true;
        }

		private IShipInfo FindCollaborativeAlly(Constructor.Ships.IShip shipData)
		{
			return _combatModel.AllyFleet.Ships.FirstOrDefault(item =>
				item.IsCollaborativeAlly && ReferenceEquals(item.ShipData, shipData));
		}

        private void ApplyAllyOrders(IShip player)
        {
            if (_controllerFactory.Rts?.Enabled == true) return;
            if (AllyTactic == AllyOrder.Free || player == null || !player.IsActive())
                return;

            var target = AllyTactic == AllyOrder.Attack
                ? _scene.LockedEnemyShip
                : FindNearestEnemyTo(player);
            if (target == null || !target.IsActive() || !CombatRelations.AreEnemies(player.Type, target.Type))
                return;

            lock (_scene.Ships.LockObject)
            {
                foreach (var ally in _scene.Ships.Items)
                {
                    if (!ally.IsActive() || ally.Type.Side != UnitSide.Ally)
                        continue;

                    foreach (var weapon in ally.Systems.All.OfType<IWeapon>())
                    {
                        weapon.Platform.ActiveTarget = target;
                        if (weapon.Platform is IUnitTargetingPlatform unitTargetingPlatform)
                            unitTargetingPlatform.ActiveUnitTarget = target;
                    }
                }
            }
        }

        private IShip FindNearestEnemyTo(IShip player)
        {
            IShip nearest = null;
            var nearestDistance = float.PositiveInfinity;
            lock (_scene.Ships.LockObject)
            {
                foreach (var candidate in _scene.Ships.Items)
                {
                    if (!candidate.IsActive() || !CombatRelations.AreEnemies(player.Type, candidate.Type))
                        continue;

                    var distance = (candidate.Body.Position - player.Body.Position).sqrMagnitude;
                    if (distance >= nearestDistance)
                        continue;

                    nearest = candidate;
                    nearestDistance = distance;
                }
            }

            return nearest;
        }

        private int ActiveEnemyCount()
        {
            return _combatModel.EnemyFleet.Ships.Count(item => item.Status == ShipStatus.Active);
        }

        public int ReinforcementTimeLeft
        {
            get
            {
                if (GetNextEnemy() == null)
                    return 0;

                return Mathf.Max(0, Mathf.CeilToInt(AutoEnemySpawnCooldown - _reinforcementCooldown));
            }
        }

        private int RemainingEnemyCount()
        {
            return _combatModel.EnemyFleet.Ships.Count(item => item.Status != ShipStatus.Destroyed);
        }

        public int RemainingAllyCount
		{
			get
			{
				if (_combatModel?.AllyFleet == null)
					return 0;

				var activePlayerData = _scene?.PlayerShip != null && _scene.PlayerShip.IsActive()
					? _combatModel.PlayerFleet.GetInfo(_scene.PlayerShip)?.ShipData
					: null;
				return _combatModel.AllyFleet.Ships.Count(item =>
					item.Status != ShipStatus.Destroyed &&
					(!item.IsCollaborativeAlly || !ReferenceEquals(item.ShipData, activePlayerData)));
			}
		}

        public bool HasAlliedParticipants => RemainingAllyCount > 0;

        private void UpdateEnemyCounter(bool force = false)
        {
            var count = RemainingEnemyCount();
            if (!force && !_enemyCounterDirty && count == _lastEnemyCount)
                return;

            _enemyCounterDirty = false;
            _lastEnemyCount = count;
            _messenger.Broadcast(EventType.EnemyShipCountChanged, count);
            CheckIfCanCallNextEnemy();
        }

        private IShipInfo GetNextEnemy()
        {
            return _combatModel.EnemyFleet.Ships.FirstOrDefault(item => item.Status == ShipStatus.Ready);
        }

        private bool IsPlayerDefeated()
        {
            // The legacy reserve check only counts Ready ships. In RTS all
            // surviving hulls are already Active, so they must count as well.
            if (_scene.Settings.RtsMode && _combatModel.PlayerFleet.Ships.Any(s =>
                s.Status == ShipStatus.Active || s.Status == ShipStatus.Ready)) return false;
            if (_adventureRun.Active)
                return _adventureRun.Defeat;

            if (_combatModel.DefenseStarbase != null &&
                _combatModel.DefenseStarbase.Status != ShipStatus.Destroyed)
                return false;

            if (!_scene.Settings.RtsMode && _combatModel.Rules.ShipSelection == PlayerShipSelectionMode.OnlyOneShip &&
                _scene.PlayerShip != null && _scene.PlayerShip.State == UnitState.Destroyed)
                return true;

            if (!_combatModel.PlayerFleet.IsAnyShipLeft())
                return true;

            return false;
        }

        private bool TryDeployDefenseStarbase()
        {
            var station = _combatModel.DefenseStarbase;
            if (station == null || station.Status != ShipStatus.Ready || _combatModel.PlayerFleet.IsAnyShipAlive())
                return false;

            var position = new Vector2(_scene.Settings.AreaWidth * 0.5f, _scene.Settings.AreaHeight * 0.5f);
            CreateShip(station, position);
            _nextPlayerShipCooldown = 0f;
            _manualShipChangePending = false;
            return true;
        }

        private bool _canCallNextEnemy;
        private bool _hasActivatedPlayerShip;
		private bool _manualShipChangePending;
		private IShipInfo _collaboratorBeingTransferred;
        private bool _zhangBeihaiRescueUsed;
        private IShip _pendingCaptainBonusShip;
        private readonly Dictionary<IShipInfo, float> _chuYanDamageBonuses = new();

        private float _reinforcementCooldown;
        private float _nextPlayerShipCooldown = _nextShipMaxCooldown;
        private float _battleEndCooldown;
        private int _lastEnemyCount = -1;
        private bool _enemyCounterDirty = true;
        private const float _nextShipMaxCooldown = 3.0f;
        private const float AutoEnemySpawnCooldown = 20.0f;
        private const int AutoEnemyLimit = 25;

        private int _pausedCount;
        private readonly ISoundPlayer _soundPlayer;
        private readonly ExitSignal.Trigger _exitTrigger;
        private readonly CombatRetreatSignal.Trigger _combatRetreatTrigger;
        private readonly IMessenger _messenger;
        private readonly CaptainService _captains;
    }

    // The first units are queued, not yet present in Scene.Ships. Even after
    // the list catches up their bodies are still flying in from off the map.
    // Plan offline rosters before SceneSettings are constructed and reserve
    // the final footprint synchronously, for friends as well as opponents.
    internal sealed class LandingSites
    {
        internal readonly struct Disc
        {
            public readonly Vector2 At;
            public readonly float Radius;
            public Disc(Vector2 at, float radius) { At = at; Radius = radius; }
        }

        internal static float Radius(float scale) => Mathf.Max(1.75f, Mathf.Abs(scale) * .56f + .8f);
        private static float Radius(IShipInfo ship) => Radius(ship.ShipData.Model.ModelScale);
        private readonly Dictionary<IShipInfo, Vector2> _positions = new();
        private readonly Dictionary<IShip, float> _live = new();
        private readonly List<IShip> _retired = new();
        private readonly List<Disc> _taken = new();
        private readonly List<Vector2> _seats = new();
        private readonly float _width, _height;
        private bool _reservePilot;
        private Disc _pilot;
        internal int Size => (int)_width;
        internal bool LocalQuick { get; }

        public LandingSites(float width, float height)
        {
            _width = width;
            _height = height;
        }

        public LandingSites(ICombatModel model, int selected, bool rts)
        {
            LocalQuick = true;
            var pilots = model.PlayerFleet.Ships.Where(x => x.Status == ShipStatus.Ready).ToArray();
            if (!rts) pilots = pilots.OrderByDescending(x => Radius(x)).Take(1).ToArray();
            var enemies = model.EnemyFleet.Ships.Where(x => x.Status == ShipStatus.Ready)
                .Take(Mathf.Max(1, model.Rules.InitialEnemyShips)).ToArray();
            var escorts = model.AllyFleet.Ships.Where(x => !x.IsCollaborativeAlly && x.Status == ShipStatus.Ready);
            var roster = pilots.Concat(enemies).Concat(escorts).ToArray();
            var radii = roster.Select(x => Radius(x)).ToArray();
            float step = pilots.Length == 0 ? 0 : Mathf.Max(10f, pilots.Max(x => x.ShipData.Model.ModelScale) * 1.5f + 4f);
            var locations = new Vector2[roster.Length];
            int size = Layout(selected, radii, pilots.Length, enemies.Length, step, locations, out bool formation);
            _width = _height = size;
            _reservePilot = !rts && pilots.Length > 0;
            for (int i = 0; i < roster.Length; i++)
            {
                if (i < pilots.Length && _reservePilot) _pilot = new Disc(locations[i], radii[i]);
                else if (i < pilots.Length && formation) _seats.Add(locations[i]);
                else _positions[roster[i]] = locations[i];
            }
        }

        // Wrapped per-axis distance avoids both diagonal and opposite-seam
        // overlaps. The solver uses the same period as Scene, not camera size.
        internal static float Delta(float x, float period) => x - Mathf.Floor(x / period + .5f) * period;
        internal static bool Clear(List<Disc> occupied, Vector2 pos, float radius, float w, float h)
        {
            for (int i = 0; i < occupied.Count; ++i)
            {
                var other = occupied[i];
                float sum = radius + other.Radius;
                float dx = Delta(pos.x - other.At.x, w);
                if (Mathf.Abs(dx) >= sum) continue;
                float dy = Delta(pos.y - other.At.y, h);
                if (dx * dx + dy * dy < sum * sum) return false;
            }
            return true;
        }

        // Exact preference first; subsequent trials are deterministic and
        // visit the entire torus. Never treat an exhausted search as (0,0).
        internal static bool Nearby(List<Disc> occupied, Vector2 origin, float radius, float w, float h, out Vector2 result)
        {
            result = origin;
            if (Clear(occupied, result, radius, w, h)) return true;
            float range = Mathf.Min(w, h) * .5f;
            float step = Mathf.Max(1f, radius * .45f);
            for (int ring = 1; ring <= 16 && ring * step <= range * 1.42f; ++ring)
            {
                int points = ring * 6;
                for (int i = 0; i < points; ++i)
                {
                    float a = Mathf.PI * 2 * i / points;
                    float dx = Mathf.Cos(a) * ring * step, dy = Mathf.Sin(a) * ring * step;
                    result = new Vector2(Delta(origin.x + dx, w), Delta(origin.y + dy, h));
                    if (Clear(occupied, result, radius, w, h)) return true;
                }
            }
            const int cells = 37;
            for (int i = 0; i < cells * cells; ++i)
            {
                result = new Vector2(((i % cells + .5f) / cells - .5f) * w, ((i / cells + .5f) / cells - .5f) * h);
                if (Clear(occupied, result, radius, w, h)) return true;
            }
            result = default;
            return false;
        }

        internal static int Layout(int selected, float[] radii, int players, int opponents,
            float spacing, Vector2[] positions, out bool formation)
        {
            formation = true;
            if (radii.Length == 0) return selected;
            var occupied = new List<Disc>(radii.Length);
            int columns = Mathf.CeilToInt(Mathf.Sqrt(players));
            float widest = 0;
            for (int i = 0; i < players; ++i) widest = Mathf.Max(widest, radii[i]);
            // Keep the original launch order and spacing for a normal group.
            // A local player can pick any hull as flagship after the map loads.
            float room = .5f * (selected - (columns - 1) * spacing) - widest;
            float anchor = -Mathf.Min(selected * .25f, Mathf.Max(0, room));
            bool normal = room >= 0 && radii.Length <= 128;
            for (int i = 0; i < radii.Length && normal; ++i)
            {
                float radius = i < players ? widest : radii[i];
                var origin = new Vector2(anchor, 0);
                if (i < players)
                {
                    origin += new Vector2(i % columns - (columns - 1) * .5f,
                        i / columns - (columns - 1) * .5f) * spacing;
                    normal = Clear(occupied, origin, radius, selected, selected);
                    positions[i] = origin;
                }
                else
                {
                    if (i < players + opponents) origin.x += selected * .5f;
                    normal = Nearby(occupied, origin, radius, selected, selected, out positions[i]);
                }
                occupied.Add(new Disc(positions[i], radius));
            }
            if (normal) return selected;

            // A compact layout is tried on the selected map before allowing
            // any expansion. Do not count reserve ships that have not deployed.
            formation = false;
            var order = Enumerable.Range(0, radii.Length).OrderByDescending(i => radii[i]).ThenBy(i => i).ToArray();
            bool Rows(int width)
            {
                float x = 0, y = 0, row = 0;
                foreach (var i in order)
                {
                    float diameter = 2 * radii[i] + .04f;
                    if (diameter > width) return false;
                    if (x + diameter > width) { x = 0; y += row; row = 0; }
                    if (y + diameter > width) return false;
                    row = Mathf.Max(row, diameter);
                    positions[i] = new Vector2(x + diameter * .5f - width * .5f, y + diameter * .5f - width * .5f);
                    x += diameter;
                }
                return true;
            }
            if (Rows(selected)) return selected;
            // Give mixed-size crews the gaps between larger hulls before
            // concluding that the default field needs a larger safety floor.
            if (radii.Length <= 128)
            {
                occupied.Clear();
                bool compact = true;
                foreach (var i in order)
                {
                    var center = new Vector2(i >= players && i < players + opponents ? selected * .25f : -selected * .25f, 0);
                    if (!Nearby(occupied, center, radii[i], selected, selected, out positions[i])) { compact = false; break; }
                    occupied.Add(new Disc(positions[i], radii[i]));
                }
                if (compact) return selected;
            }
            int lo = selected, hi = Mathf.CeilToInt((2 * radii[order[0]] + .05f) * Mathf.Ceil(Mathf.Sqrt(radii.Length))) + 1;
            while (hi > lo + 1)
            {
                int mid = lo + (hi - lo) / 2;
                if (Rows(mid)) hi = mid;
                else lo = mid;
            }
            if (!Rows(hi)) throw new System.InvalidOperationException("Could not reserve deployment footprints");
            return hi;
        }

        // Track a hull once, not per frame. Our normal art is a unit sprite;
        // read the instantiated collider too in case a custom prow reaches farther.
        private static float PhysicalRadius(IShip ship)
        {
            float scale = Mathf.Abs(ship.Body.Scale);
            float radius = Radius(scale);
            if (ship.Body is not Combat.Component.Body.RigidBodyAdapter body || !body) return radius;
            foreach (var c in body.GetComponents<Collider2D>())
            {
                if (c.isTrigger) continue;
                if (c is PolygonCollider2D polygon)
                {
                    for (int n = 0; n < polygon.pathCount; ++n)
                        foreach (var p in polygon.GetPath(n))
                            radius = Mathf.Max(radius, (p + polygon.offset).magnitude * scale + .4f);
                }
                else if (c is CircleCollider2D round)
                    radius = Mathf.Max(radius, (round.radius + round.offset.magnitude) * scale + .4f);
                else if (c is BoxCollider2D box)
                    radius = Mathf.Max(radius, (box.size.magnitude * .5f + box.offset.magnitude) * scale + .4f);
            }
            return radius;
        }

        private void Snapshot(IShip excluded, bool keepPilot)
        {
            _taken.Clear();
            _retired.Clear();
            if (_reservePilot && keepPilot) _taken.Add(_pilot);
            foreach (var pair in _live)
            {
                var ship = pair.Key;
                if (ship.State != UnitState.Active) { _retired.Add(ship); continue; }
                if (ReferenceEquals(ship, excluded)) continue;
                Vector2 point = ship is Combat.Component.Ship.Ship { IsArriving:true } transit
                    ? transit.ArrivalDestination : ship.Body.WorldPosition();
                _taken.Add(new Disc(point, pair.Value));
            }
            foreach (var gone in _retired) _live.Remove(gone);
        }

        internal bool Resolve(IShipInfo card, int seat, Vector2 suggested, out Vector2 target)
        {
            if (card.Side == UnitSide.Player && _reservePilot) suggested = _pilot.At;
            else if (seat >= 0 && seat < _seats.Count) suggested = _seats[seat];
            else if (_positions.TryGetValue(card, out var planned)) suggested = planned;
            Snapshot(null, card.Side != UnitSide.Player);
            return Nearby(_taken, suggested, Radius(card), _width, _height, out target);
        }

        internal void Register(IShipInfo card)
        {
            if (card.Side == UnitSide.Player) _reservePilot = false;
            _positions.Remove(card);
            _live[card.ShipUnit] = PhysicalRadius(card.ShipUnit);
        }

        internal Vector2? Landing(IShip ship, Vector2 desired)
        {
            // During the 1.65-second effect another live hull can move into
            // the vacancy. Check again before the collider is turned back on.
            Snapshot(ship, true);
            float radius = _live.TryGetValue(ship, out var radiusNow) ? radiusNow : Radius(ship.Body.Scale);
            return Nearby(_taken, desired, radius, _width, _height, out var actual) ? actual : null;
        }
    }
}
