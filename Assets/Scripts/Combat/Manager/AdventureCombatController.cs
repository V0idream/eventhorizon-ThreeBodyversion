using System;
using System.Collections.Generic;
using System.Linq;
using Combat.Component.Unit.Classification;
using Combat.Domain;
using Combat.Factory;
using Combat.Scene;
using Combat.Unit;
using Combat.Unit.Object;
using Constructor.Extensions;
using Constructor.Ships;
using Game.Adventure;
using GameDatabase;
using GameServices.Gui;
using Gui.Combat;
using Services.GameApplication;
using Services.Localization;
using Services.Messenger;
using Services.Resources;
using UnityEngine;
using Zenject;
using CombatShip = Combat.Component.Ship.IShip;

namespace Combat.Manager
{
    /// <summary>Scene orchestration only. Run checkpoints and UI have separate owners.</summary>
    public sealed class AdventureCombatController : IInitializable, ITickable, IDisposable
    {
        private readonly AdventureRun _run;
        private readonly AdventureCombatModel _model;
        private readonly IDatabase _database;
        private readonly CombatManager _combatManager;
        private readonly IScene _scene;
        private readonly SpaceObjectFactory _objects;
        private readonly RadarPanel _radar;
        private readonly IMessenger _messenger;
        private readonly IApplication _application;
        private readonly ILocalization _localization;
        private readonly IResourceLocator _resources;
        private readonly System.Random _random;
        private readonly List<IShipInfo> _enemies = new();
        private readonly List<Supply> _supplies = new();
        private ExpeditionView _view;
        private bool _started, _paused, _disposed, _ending;
        private float _scanTimer, _supplyTimer, _hudTimer;
        private Supply _searching;
        private ExpeditionProgress Progress => _run.Expedition;
        private const float AdventureEnemySpawnMinDistance = 55f;
        private const float AdventureEnemySpawnMaxDistance = 70f;

        [Inject]
        public AdventureCombatController(AdventureRun run, AdventureCombatModel model, IDatabase database,
            CombatManager combatManager, IScene scene, SpaceObjectFactory spaceObjectFactory, RadarPanel radarPanel,
            IMessenger messenger, IApplication application, ILocalization localization, IResourceLocator resources)
        {
            _run = run; _model = model; _database = database; _combatManager = combatManager;
            _scene = scene; _objects = spaceObjectFactory; _radar = radarPanel; _messenger = messenger;
            _application = application; _localization = localization; _resources = resources;
            _random = new System.Random(run.Seed ^ (run.Expedition.Sector * 7919));
        }
        public void Initialize()
        {
            if (!_run.Active) return;
            _messenger.AddListener<CombatShip>(EventType.CombatShipDestroyed, OnShipDestroyed);
            var canvas = _radar.GetComponentInParent<Canvas>();
            if (canvas != null) _view = ExpeditionView.Create(canvas);
        }
        public void Tick()
        {
            if (!_run.Active || _disposed || _ending) return;
            if (_run.Defeat) { Finish(false); return; }
            if (!_started)
            {
                if (!_scene.PlayerShip.IsActive()) return;
                _started = true;
                ResumeCheckpoint();
            }
            _hudTimer += Time.unscaledDeltaTime;
            if (_hudTimer >= .2f) { _hudTimer = 0; RefreshHud(); }
            if (_paused || Time.deltaTime <= 0) return;
            if (Progress.Phase != ExpeditionPhase.Combat && Progress.Phase != ExpeditionPhase.Flagship) return;
            _scanTimer += Time.deltaTime;
            if (_scanTimer >= .1f)
            {
                _scanTimer = 0;
                // Silent executions need the same single award as normal death events.
                for (var i = _enemies.Count - 1; i >= 0; --i)
                    if (_enemies[i].Status == ShipStatus.Destroyed) DefeatedEnemy(_enemies[i]);
                if (_enemies.Count == 0)
                {
                    if (Progress.Phase == ExpeditionPhase.Flagship) Finish(true);
                    else if (Progress.CompleteSector()) { RecoverRemainingSupplies(); ClearSupplies(); ShowRefit(); }
                    return;
                }
            }
            _supplyTimer += Time.deltaTime;
            if (_supplyTimer >= 22 && _supplies.Count < 3) { _supplyTimer = 0; SpawnSupply(); }
            SearchSupplies();
        }
        private void ResumeCheckpoint()
        {
            switch (Progress.Phase)
            {
                case ExpeditionPhase.Departure: StartNextWave(); break;
                case ExpeditionPhase.Refit: ShowRefit(); break;
                case ExpeditionPhase.Promotion: ShowPromotion(); break;
                case ExpeditionPhase.Finished: Exit(); break;
                default:
                    if (_run.HasEncounterCheckpoint)
                    {
                        foreach (var saved in _run.EncounterCheckpoint)
                        {
                            var info = _model.Enemies.Add(saved.Ship);
                            info.RestoreForNextActivation(saved.Condition);
                            _enemies.Add(info); SpawnAdventureEnemy(info, _enemies.Count * 137.5f);
                        }
                        _run.EncounterCheckpoint.Clear(); _run.HasEncounterCheckpoint = false;
                    }
                    else if (Progress.Phase == ExpeditionPhase.Flagship) SpawnFlagship();
                    else SpawnEnemyWave();
                    if (_run.SalvageCheckpoint.Exists)
                    {
                        _supplyTimer = _run.SalvageCheckpoint.SpawnElapsed;
                        foreach (var saved in _run.SalvageCheckpoint.Crates)
                            CreateSupply(new Vector2(saved.X, saved.Y), saved.Recovery);
                    }
                    else SpawnSupply();
                    break;
            }
        }
        internal static int GetWaveEnemyCount(int wave) => Mathf.Clamp(2 + wave, 3, 6);
        internal static int GetWaveEnemyLevel(int wave) => Mathf.Clamp(6 + wave * 6, 12, 36);
        private void StartNextWave()
        {
            Resume();
            _model.Enemies.Ships.Clear(); _enemies.Clear();
            Progress.BeginSector();
            _run.SalvageCheckpoint.Reset(); _supplyTimer = 0;
            if (Progress.Phase == ExpeditionPhase.Flagship) SpawnFlagship();
            else SpawnEnemyWave();
            SpawnSupply();
            _view?.Notify(Progress.Phase == ExpeditionPhase.Flagship ? "最终接触：敌方旗舰" : "跃入第 " + Progress.Sector + " 星区");
        }
        private void SpawnEnemyWave()
        {
            var count = GetWaveEnemyCount(Progress.Sector);
            var level = GetWaveEnemyLevel(Progress.Sector);
            var rank = Math.Max(0, _run.OwnedShips.Max(AdventureRun.GetAdventureRank));
            for (var i = 0; i < count; i++)
            {
                var build = _run.GetRandomEnemyBuild(_random, Math.Min(3, rank));
                if (build == null) continue;
                var data = new EnemyShip(build, _database); data.SetLevel(level);
                var info = _model.Enemies.Add(data); _enemies.Add(info);
                SpawnAdventureEnemy(info, 360f * i / count);
            }
            if (_enemies.Count == 0) AbortMissingEncounter();
        }
        private void SpawnAdventureEnemy(IShipInfo info, float angle)
        {
            var player = _scene.PlayerShip;
            if (!player.IsActive()) { _combatManager.CreateShip(info); return; }
            var distance = Mathf.Lerp(AdventureEnemySpawnMinDistance, AdventureEnemySpawnMaxDistance, (float)_random.NextDouble());
            var position = player.Body.WorldPosition() + RotationHelpers.Direction(angle) * distance;
            var rotation = RotationHelpers.Angle(BattlefieldGeometry.Delta(position, player.Body.WorldPosition()));
            _combatManager.CreateShip(info, position, rotation);
        }
        private void SpawnFlagship()
        {
            var build = _run.GetBossBuild();
            if (build == null) { AbortMissingEncounter(); return; }
            var data = new EnemyShip(build, _database); data.SetLevel(40);
            var info = _model.Enemies.Add(data); _enemies.Add(info);
            SpawnAdventureEnemy(info, (float)_random.NextDouble() * 360);
        }
        private void AbortMissingEncounter()
        {
            Pause(); _ending = true; Progress.Finish();
            _view.ShowChoices("航线中断", "当前数据库缺少可用敌舰，远征已中止。正常舰队未受影响。", new[]
            {
                new ExpeditionView.Choice { Title = "返回港口", Description = "退出本次远征", Select = Exit }
            });
        }
        private void OnShipDestroyed(CombatShip ship)
        {
            if (!_run.Active || _ending || _disposed || ship == null || ship.State != UnitState.Destroyed) return;
            var enemy = _model.Enemies.GetInfo(ship);
            if (enemy != null) { DefeatedEnemy(enemy); return; }
            if (ship.Type.Side != UnitSide.Player) return;
            var own = _model.Player.GetInfo(ship);
            if (own == null || !_run.RemoveShip(own.ShipData)) return;
            _model.Player.Remove(own);
            if (_run.OwnedShips.Count == 0) { _run.MarkDefeat(); return; }
            _view?.Notify("舰船损失：可从剩余远征舰队中重新部署");
        }
        private void DefeatedEnemy(IShipInfo info)
        {
            if (!_enemies.Remove(info)) return;
            _run.RegisterKill(); Progress.AddSalvage(150 + 50 * Progress.Sector);
        }
        private void SpawnSupply()
        {
            var player = _scene.PlayerShip;
            if (!player.IsActive() || _supplies.Count >= 3) return;
            var position = player.Body.WorldPosition() + RotationHelpers.Direction((float)_random.NextDouble() * 360) * 28;
            CreateSupply(position, new SalvageRecovery());
        }
        private void CreateSupply(Vector2 position, SalvageRecovery recovery)
        {
            var unit = _objects.CreatePlanetaryFloatingContainer(position, 5f, new Color(.35f,.88f,1,1));
            // A loot container is a sensor target, not a massive docking obstacle.
            unit.Collider.Enabled = false;
            _radar.AddBeacon(unit); _supplies.Add(new Supply { Unit = unit, Recovery = recovery });
        }
        private void SearchSupplies()
        {
            var player = _scene.PlayerShip;
            if (!player.IsActive()) { _view?.Collection(-1); return; }
            Supply nearest = null; float distance = float.MaxValue;
            for (var i = _supplies.Count - 1; i >= 0; i--)
            {
                var supply = _supplies[i];
                if (!supply.Unit.IsActive()) { _radar.RemoveBeacon(supply.Unit); _supplies.RemoveAt(i); continue; }
                var sqr = BattlefieldGeometry.SqrDistance(player.Body.WorldPosition(), supply.Unit.Body.WorldPosition());
                var range = Mathf.Max(22, (player.Body.WorldScale() + supply.Unit.Body.WorldScale()) * 1.2f);
                var ready = supply.Recovery.Tick(Mathf.Sqrt(sqr), range, Time.deltaTime);
                if (supply.Recovery.Acquired)
                {
                    var delta = BattlefieldGeometry.Delta(supply.Unit.Body.WorldPosition(), player.Body.WorldPosition());
                    supply.Unit.Body.Move(supply.Unit.Body.Position + delta * Mathf.Clamp01(Time.deltaTime * 5));
                    if (sqr < distance) { nearest = supply; distance = sqr; }
                }
                if (ready)
                {
                    RewardSupply();
                    _supplies.RemoveAt(i); _radar.RemoveBeacon(supply.Unit); supply.Unit.Vanish();
                    if (nearest == supply) nearest = null;
                }
            }
            if (_searching != nearest)
            {
                _searching = nearest;
            }
            if (nearest == null) { _view?.Collection(-1); return; }
            _view?.Collection(nearest.Recovery.Progress);
        }
        private void RewardSupply()
        {
            _run.RegisterSupply(); _run.AwardCredits(300);
            var player = _scene.PlayerShip;
            if (player.IsActive()) player.Stats.Energy.Get(-player.Stats.Energy.MaxValue * .25f);
            _view?.Notify("牵引回收完成  +300 信用点已到账\n当前舰船恢复 25% 能量");
        }
        private void RecoverRemainingSupplies()
        {
            foreach (var supply in _supplies)
                if (supply.Unit.IsActive() && !supply.Recovery.Collected) RewardSupply();
        }
        private void ClearSupplies()
        {
            foreach (var supply in _supplies) { _radar.RemoveBeacon(supply.Unit); supply.Unit.Vanish(); }
            _supplies.Clear(); _searching = null; _view?.Collection(-1);
        }
        private void ShowRefit()
        {
            Pause();
            _view.ShowChoices("星区 " + Progress.Sector + " 已肃清", "整备三选一，然后领取下一阶舰船；也可以带走目前的战利品。", new[]
            {
                new ExpeditionView.Choice { Title = "纳米维修", Description = "远征舰队所有存活舰船恢复 35% 装甲", Select = () => SelectRefit(0) },
                new ExpeditionView.Choice { Title = "储能补给", Description = "当前舰船能量与护盾补满，另获 200 战利品", Select = () => SelectRefit(1) },
                new ExpeditionView.Choice { Title = "打捞协议", Description = "获得两件临时组件与 600 战利品，可在选船界面改装", Select = () => SelectRefit(2) },
                new ExpeditionView.Choice { Title = "撤离远征", Description = "结算 " + Progress.Salvage.ToString("N0") + " 信用点；不领取旗舰战奖励", Select = Extract }
            });
        }
        private void SelectRefit(int option)
        {
            if (_disposed || !Progress.ChooseRefit()) return;
            if (option == 0)
            {
                foreach (var info in _model.Player.Ships)
                {
                    if (info.Status == ShipStatus.Destroyed) continue;
                    if (info.ShipUnit.IsActive()) info.ShipUnit.Stats.Armor.Get(-info.ShipUnit.Stats.Armor.MaxValue * .35f);
                    else info.RestoreForNextActivation(Mathf.Min(1, info.Condition + .35f));
                    _run.RememberHullCondition(info.ShipData, info.Condition);
                }
            }
            else if (option == 1)
            {
                var player = _scene.PlayerShip;
                if (player.IsActive()) { player.Stats.Energy.Get(-player.Stats.Energy.MaxValue); player.Stats.Shield.Get(-player.Stats.Shield.MaxValue); }
                Progress.AddSalvage(200);
            }
            else
            {
                for (var i = 0; i < 2; i++) { var component = _run.GetRandomTemporaryComponent(_random); if (component) _run.AddComponent(component); }
                Progress.AddSalvage(600);
            }
            ShowPromotion();
        }
        private void ShowPromotion()
        {
            Pause();
            var builds = _run.GetUpgradeChoices();
            if (builds.Count == 0) { StartNextWave(); return; }
            var choices = new List<ExpeditionView.Choice>();
            foreach (var build in builds)
            {
                var selected = build;
                choices.Add(new ExpeditionView.Choice
                {
                    Title = _localization.GetString(build.Ship.Name),
                    Description = "加入独立远征舰队 · 从暂停菜单选择部署或改装",
                    Icon = _resources.GetSprite(build.Ship.IconImage),
                    Select = () =>
                    {
                        if (_disposed || Progress.Phase != ExpeditionPhase.Promotion) return;
                        var data = _run.AddShip(selected);
                        if (data != null)
                        {
                            data.SetLevel(GetWaveEnemyLevel(Progress.Sector));
                            _model.Player.Add(data);
                        }
                        StartNextWave();
                    }
                });
            }
            _view.ShowChoices("舰队增援", "选择一艘下一阶舰船。原有舰船仍保留，战损只移除被击毁的那艘。", choices);
        }
        private void Extract()
        {
            if (_ending || Progress.Phase != ExpeditionPhase.Refit) return;
            _ending = true; Progress.Finish(); _run.AwardCredits(Progress.Salvage); Exit();
        }
        private void Finish(bool victory)
        {
            if (_ending) return;
            _ending = true; Progress.Finish(); Pause();
            if (victory) { RecoverRemainingSupplies(); ClearSupplies(); _run.AwardCredits(Progress.Salvage); _run.AwardVictoryRewards(); }
            else _run.MarkDefeat();
            _view.ShowChoices(victory ? "远征完成" : "远征失联",
                victory ? "旗舰已击败。战利品、旗舰战奖励和研究点已结算到正常存档。" : "远征舰队已全部损失。本次未撤离战利品丢失，正常舰队不受影响。",
                new[] { new ExpeditionView.Choice { Title = "返回港口", Description = "击毁 " + _run.Kills + " 艘 · 回收 " + _run.SuppliesCollected + " 份物资", Select = Exit } });
        }
        private void RefreshHud()
        {
            var heading = Progress.Phase == ExpeditionPhase.Flagship ? "最终旗舰战" : "远征  " + Progress.Sector + " / " + ExpeditionProgress.SectorCount;
            _view?.SetObjective(heading + "    敌舰 " + _enemies.Count + "\n舰队 " + _run.OwnedShips.Count + "    战利品 " + Progress.Salvage.ToString("N0"));
        }
        private void Pause() { if (!_paused) { _application.Pause(this); _paused = true; } }
        private void Resume() { _view?.CloseChoices(); if (_paused) { _application.Resume(this); _paused = false; } }
        private void Exit() { Resume(); _combatManager.Exit(); }
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            // Combat's scene-scoped Messenger already detaches these listeners at SceneBeforeUnload.
            // Calling its stub RemoveListener<T> would abort the checkpoint handoff.
            if (_run.Active && !_ending && _started && (Progress.Phase == ExpeditionPhase.Combat || Progress.Phase == ExpeditionPhase.Flagship))
                _run.SalvageCheckpoint.Save(_supplies.Where(s => s.Unit.IsActive() && !s.Recovery.Collected)
                    .Select(s => new SalvageCheckpoint.Crate(s.Unit.Body.WorldPosition().x, s.Unit.Body.WorldPosition().y, s.Recovery)), _supplyTimer);
            if (_run.Active && !_ending && _started && !_run.HasEncounterCheckpoint && (Progress.Phase == ExpeditionPhase.Combat || Progress.Phase == ExpeditionPhase.Flagship))
            {
                _run.EncounterCheckpoint.Clear();
                foreach (var info in _enemies)
                    if (info.Status != ShipStatus.Destroyed)
                        _run.EncounterCheckpoint.Add(new AdventureRun.EncounterShip { Ship = info.ShipData, Condition = info.Condition });
                _run.HasEncounterCheckpoint = true;
            }
            Resume();
            if (_view != null) UnityEngine.Object.Destroy(_view.gameObject);
        }
        private sealed class Supply { public SpaceObject Unit; public SalvageRecovery Recovery; }
    }
}
