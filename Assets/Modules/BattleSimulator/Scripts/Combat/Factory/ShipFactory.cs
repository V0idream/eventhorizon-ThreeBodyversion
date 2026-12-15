using System;
using System.Collections.Generic;
using System.Linq;
using Combat.Ai;
using Combat.Component.Body;
using Combat.Component.Collider;
using Combat.Component.Controls;
using Combat.Component.Engine;
using Combat.Component.Physics;
using Combat.Component.Platform;
using Combat.Component.Stats;
using Combat.Component.Systems.DroneBays;
using Combat.Component.Unit.Classification;
using Combat.Component.Systems.Devices;
using Combat.Component.Triggers;
using Combat.Component.View;
using Combat.Helpers;
using Combat.Scene;
using Constructor;
using Constructor.Model;
using GameDatabase;
using GameDatabase.DataModel;
using GameDatabase.Enums;
using Services.Audio;
using Services.ObjectPool;
using Services.Resources;
using UnityEngine;
using Zenject;
using IShip = Combat.Component.Ship.IShip;
using Ship = Combat.Component.Ship.Ship;
using Collider2DOptimization;
using Combat.Component.Unit;
using Combat.Collision.Manager;
using Combat.Component.Ship;
using GameDatabase.Extensions;

namespace Combat.Factory
{
    public class ShipFactory
    {
		[Inject] private readonly IResourceLocator _resourceLocator;
		[Inject] private readonly IAiManager _aiManager;
		[Inject] private readonly IScene _scene;
		[Inject] private readonly ISoundPlayer _soundPlayer;
		[Inject] private readonly IDatabase _database;
		[Inject] private readonly IObjectPool _objectPool;
		[Inject] private readonly WeaponFactory _weaponFactory;
		[Inject] private readonly DeviceFactory _deviceFactory;
		[Inject] private readonly DroneBayFactory _droneBayFactory;
		[Inject] private readonly SatelliteFactory _satelliteFactory;
		[Inject] private readonly PrefabCache _prefabCache;
        [Inject] private readonly Services.MaterialCache _materialCache;
        [Inject] private readonly ICollisionManager _collisionManager;
        [Inject] private readonly EffectFactory _effectFactory;
		[Inject] private readonly RadioTransmitter _radioTransmitter;
        [InjectOptional] private readonly BattleTelemetry _telemetry;
        [Inject] private readonly ControllerFactory _controllerFactory;
		private const float _droneBayPlatformCooldown = 0.4f;
		private readonly Settings _settings;
        private int _droneBayUniqueId = 1;

        public ShipFactory(Settings settings)
        {
            _settings = settings;
        }

        private Ship CreateShip(
            IShipSpecification spec,
            IControllerFactory controllerFactory,
            Vector2 position,
            float rotation,
            IShip motherShip,
            UnitSide unitSide,
            bool createShadow)
        {
            EdgeDroneRuntime.Configure(_scene, this, _database);
            //UnityEngine.Debug.Log("CreateShip: " + spec.Info.Id);

            bool isDrone = motherShip != null;

            var stats = spec.Stats;

            var shipGameObject = CreateShipObject(stats, spec.Stats.ShipColor, unitSide);
            var body = CreateBody(shipGameObject, stats, position, rotation);
            var collider = CreateCollider(shipGameObject);
            var view = CreateView(shipGameObject);
            var physics = shipGameObject.GetComponent<PhysicsManager>();
            var shipStats = new Component.Stats.ShipStats(spec, false);

            var ship = isDrone ?
                new Ship(spec, motherShip, body, view, shipStats, collider, physics) :
                new Ship(spec, unitSide, body, view, shipStats, collider, physics);

            ship.AddResource(shipGameObject);
            if (!isDrone && view is ShipView hullView)
                hullView.EnableFourSpaceSlices(spec.Info.Id.Value, stats.ShipModel.Faction?.Id.Value ?? 0);
            if (unitSide == UnitSide.Ally && !isDrone)
                shipGameObject.AddComponent<AllyShipMarker>();

            if (!_settings.NoDamageIndicator && !isDrone)
                shipStats.DamageIndicator = new DamageIndicator(ship, _effectFactory, unitSide == UnitSide.Player ? 0.75f : 0.5f);

            var isMassProducedEdgeDrone = isDrone &&
                spec.Info.Id.Value >= EdgeDroneRuntime.NormalBuildId &&
                spec.Info.Id.Value <= EdgeDroneRuntime.DefenseBuildId;

            ship.Engine = CreateEngine(stats, isMassProducedEdgeDrone);
            ship.Controls = new CommonControls();

            if (!isMassProducedEdgeDrone)
                CreateEngineEffect(ship, stats, isDrone ? "DroneTrail" : "ShipTrail");

            if (createShadow)
                ship.AddTrigger(CreateShadow(ship));

            CreateDestructionEffect(ship, stats.ShipModel, spec.Stats.ShipColor.Color);

            if (spec.Stats.ShieldPoints > 0)
                ship.AddTrigger(CreateShield(ship, stats.ShipModel.EngineColor));

            foreach (var item in spec.Platforms)
            {
                if (item.Companion == null && !item.Weapons.Any() && !item.WeaponsObsolete.Any())
                    continue;

                var weapons = item.Weapons.ToArray();
                var obsoleteWeapons = item.WeaponsObsolete.ToArray();
                var needsSharedPlatform = item.Companion != null || obsoleteWeapons.Length > 0 ||
                                          weapons.Any(weapon => !IsIndependentPointDefense(weapon));
                IWeaponPlatform sharedPlatform = null;
                if (needsSharedPlatform)
                {
                    sharedPlatform = CreatePlatform(ship, item, 0.04f, spec.Stats.TurretColor);
                    ship.AddPlatform(sharedPlatform);
                }

                foreach (var weaponSpec in weapons)
                {
                    IWeaponPlatform weaponPlatform;
                    if (IsIndependentPointDefense(weaponSpec) && item.Companion == null)
                    {
                        // Every autonomous interceptor owns an independent
                        // platform body and target slot. Sharing the hull
                        // barrel's platform made the last interceptor overwrite
                        // all previous targets, so several installed guns still
                        // behaved as one turret.
                        weaponPlatform = CreateIndependentPointDefensePlatform(ship, item, 0.04f);
                        ship.AddPlatform(weaponPlatform);
                    }
                    else
                    {
                        sharedPlatform ??= CreatePlatform(ship, item, 0.04f, spec.Stats.TurretColor);
                        if (!needsSharedPlatform)
                        {
                            ship.AddPlatform(sharedPlatform);
                            needsSharedPlatform = true;
                        }
                        weaponPlatform = sharedPlatform;
                    }

                    var weapon = _weaponFactory.Create(weaponSpec, weaponPlatform,
                        spec.Stats.ArmorMultiplier.Value, ship);
                    ship.AddSystem(weapon);
                    weapon.Aim();
                }

                foreach (var weaponSpec in obsoleteWeapons)
                {
                    var weapon = _weaponFactory.Create(weaponSpec, sharedPlatform,
                        spec.Stats.ArmorMultiplier.Value, ship);
                    ship.AddSystem(weapon);
                    weapon.Aim();
                }
            }

            foreach (var item in spec.Devices)
            {
                var device = _deviceFactory.Create(item, ship, spec);

                if (device != null)
                    ship.AddSystem(device);
            }

            if (!isDrone)
                CreateDroneBays(ship, spec);

            shipGameObject.IsActive = true;

            ship.Telemetry = _telemetry;
            _telemetry?.Register(ship);
            _scene.AddUnit(ship);
            _aiManager.Add(_controllerFactory.Rts?.CreateController(ship) ?? controllerFactory.Create(ship));

            if (!isMassProducedEdgeDrone && (!_settings.NoEnemyMessages || ship.Type.Side == UnitSide.Player || ship.Type.Side == UnitSide.Ally))
                ship.RadioTransmitter = _radioTransmitter;

            return ship;
        }

        private void CreateDroneBays(IShip ship, IShipSpecification spec)
        {
            foreach (var item in spec.ClonningCenters)
            {
                var clonningCenter = _deviceFactory.Create(item, ship, spec);
                ship.AddSystem(clonningCenter);
            }

            IWeaponPlatform droneBayPlatform = null;
            if (spec.DroneBays.Any())
            {
                droneBayPlatform = CreateDroneBayPlatform(ship);
                ship.AddPlatform(droneBayPlatform);
            }

            if (spec.DroneBays.Any())
            {
                IDroneReplicator droneReplicator = null;
                if (spec.Stats.DroneBuildSpeed > 0)
                {
                    droneReplicator = new DroneReplicator(ship, spec.Stats.DroneBuildSpeed);
                    ship.AddSystem(droneReplicator);
                }

                if (droneBayPlatform == null)
                    droneBayPlatform = CreateDroneBayPlatform(ship);
                ship.AddPlatform(droneBayPlatform);

                foreach (var item in spec.DroneBays)
                {
                    var droneBay = _droneBayFactory.Create(droneBayPlatform, item, ship, droneReplicator);
                    ship.AddSystem(droneBay);
                }
            }
        }

        private IWeaponPlatform CreateDroneBayPlatform(IShip ship)
        {
            var platformBody = SimpleBody.Create(ship.Body, Vector2.zero, 0f, 1.0f, 0, 0);
            var droneBayPlatform = new FixedPlatform(ship, platformBody, _droneBayPlatformCooldown);
            return droneBayPlatform;
        }

		public Ship CreateEnemyShip(IShipSpecification spec, Vector2 position, float rotation, int aiLevel)
        {
            return CreateAiShip(spec, position, rotation, aiLevel, UnitSide.Enemy);
        }

        public Ship CreateAiShip(IShipSpecification spec, Vector2 position, float rotation, int aiLevel, UnitSide side)
        {
            // Dynamically spawned hostile ships (including Adventure waves)
            // must use the combat AI rather than a ship-specific behavior tree.
            // Imported/custom trees can legally contain non-combat routines and
            // leave a newly spawned enemy without a player target.
            var customAi = side == UnitSide.Enemy ? null : spec.CustomAi;
            return CreateShip(spec, _controllerFactory.CreateDefaultAiController(aiLevel, customAi, side == UnitSide.Enemy), side, position, rotation);
        }

        public Ship CreateAdventureEnemyShip(IShipSpecification spec, Vector2 position, float rotation, int aiLevel)
        {
            return CreateShip(spec, _controllerFactory.CreateDefaultAiController(aiLevel, null, true), UnitSide.Enemy, position, rotation);
        }

        public Ship CreatePlayerShip(IShipSpecification spec, Vector2 position, float rotation)
        {
            var controllerFactory = _controllerFactory.CreateKeyboardController();
            var ship = CreateShip(spec, controllerFactory, position, rotation, null, UnitSide.Player, _settings.Shadows);

            if (spec.Stats.Autopilot && _controllerFactory.Rts?.Enabled != true)
                _aiManager.Add(_controllerFactory.CreateAutopilotController().Create(ship));

            return ship;
        }

        public Ship CreateClone(IShipSpecification spec, Vector2 position, float rotation, IShip motherShip)
        {
            return CreateShip(spec, _controllerFactory.CreateCloneController(spec.CustomAi), position, rotation, motherShip, UnitSide.Undefined, _settings.Shadows);
        }

        public Ship CreateShip(IShipSpecification spec, IControllerFactory controllerFactory, UnitSide side, Vector2 position, float rotation)
        {
            return CreateShip(spec, controllerFactory, position, rotation, null, side, _settings.Shadows);
        }

        public IShip CreateDrone(IShipSpecification spec, IShip motherShip, float range, Vector2 position, float rotation, DroneBehaviour behaviour, bool improvedAi, BehaviorTreeModel behaviorTree)
        {
            var isPredatorDrone = spec.Info.Id.Value == EdgeDroneRuntime.PredatorBuildId;
            if (ThreeBodyContentRules.ShouldForceAggressiveDrone(spec.Stats.ShipModel))
            {
                // Mod drones default to an offensive role even if an imported
                // bay/build accidentally requests Defensive. The dedicated
                // Edge defense drone is explicitly exempted by the content rule.
                behaviour = DroneBehaviour.Aggressive;
                behaviorTree = _database.CombatSettings.OffensiveDroneAI;
                improvedAi = true;
            }

            // Mass-produced Edge drones are frequently spawned by the hundred.
            // Their per-object shadows add a large serial setup cost and draw
            // call pressure without improving their tiny on-screen silhouette.
            var createShadow = _settings.Shadows && (spec.Info.Id.Value < 11010 || spec.Info.Id.Value > 11012);
            var controller = isPredatorDrone
                ? (IControllerFactory)new EmptyController.Factory()
                : _controllerFactory.CreateDroneController(behaviour, range, improvedAi, behaviorTree);
            return CreateShip(spec, controller, position, rotation, motherShip, UnitSide.Undefined, createShadow);
        }

        public Ship CreateStarbase(IShipSpecification spec, Vector2 position, float rotation, UnitSide unitSide)
        {
            var ship = CreateShip(spec, _controllerFactory.CreateStarbaseController(spec.CustomAi, true), position, rotation, null, unitSide, _settings.Shadows);
            ship.Engine = new StarbaseEngine(10f);
            return ship;
        }

        public Ship CreatePlayerStarbase(IShipSpecification spec, Vector2 position, float rotation)
        {
            var ship = CreateShip(spec, _controllerFactory.CreateKeyboardController(), position, rotation, null,
                UnitSide.Player, _settings.Shadows);
            ship.Engine = new StarbaseEngine(10f);
            return ship;
        }

        public Ship CreateTurret(IShipSpecification spec, Vector2 position, float rotation, UnitSide side)
        {
            var ship = CreateShip(spec, _controllerFactory.CreateStarbaseController(spec.CustomAi, true), position, rotation, null, side, false);
            ship.Engine = new NullEngine();
            return ship;
        }

        public GameObjectHolder CreateShipObject(IShipStats stats, ColorScheme colorScheme)
        {
            return CreateShipObject(stats, colorScheme, UnitSide.Undefined);
        }

        private GameObjectHolder CreateShipObject(IShipStats stats, ColorScheme colorScheme, UnitSide unitSide)
        {
            GameObjectHolder gameObject;
            var prefab = _prefabCache.LoadResourcePrefab("Combat/Ships/" + stats.ShipModel.ModelImage.Id, true);
            if (prefab != null)
            {
                gameObject = new GameObjectHolder(prefab, _objectPool, false);
            }
            else
            {
                prefab = _prefabCache.LoadResourcePrefab("Combat/Ships/Default");
                gameObject = new GameObjectHolder(prefab, _objectPool, false);
                gameObject.GetComponent<SpriteRenderer>().sprite =
                    _resourceLocator.GetSprite(stats.ShipModel.ModelImage);

                if (stats.ShipModel.SizeClass == SizeClass.Undefined)
                    gameObject.AddComponent<CircleCollider2D>();
                else
                {
                    var collider = gameObject.AddComponent<PolygonCollider2D>();
                    collider.Optimize(stats.ShipModel.ColliderTolerance);
                }
            }

            var localArtworkFallback = _resourceLocator.GetSprite(stats.ShipModel.ModelImage);
            if (unitSide == UnitSide.Player &&
                PlayerShipTextureOverrides.HasOverride(stats.ShipModel.Id.Value, localArtworkFallback))
            {
                var overrideSprite = PlayerShipTextureOverrides.Get(stats.ShipModel.Id.Value, localArtworkFallback);
                var renderer = gameObject.GetComponent<SpriteRenderer>(true);
                if (renderer != null)
                    renderer.sprite = overrideSprite;
            }
            else if (unitSide == UnitSide.Enemy)
            {
                var fallback = _resourceLocator.GetSprite(stats.ShipModel.ModelImage);
                var overrideSprite = PlayerShipTextureOverrides.GetRemote(stats.ShipModel.Id.Value, fallback);
                var renderer = gameObject.GetComponent<SpriteRenderer>(true);
                if (renderer != null && overrideSprite != null)
                    renderer.sprite = overrideSprite;
            }

            gameObject.GetComponent<ICollider>().Initialize(_collisionManager);

            if (colorScheme.IsHsv)
                gameObject.GetComponent<IView>().ApplyHsv(colorScheme.Hue, colorScheme.Saturation, _materialCache);

            return gameObject;
        }

        private void CreateEngineEffect(Ship ship, IShipStats model, string effectType = "ShipTrail")
        {
            foreach (var engine in model.ShipModel.Engines)
            {
                ship.AddTrigger(CreateEngineLight(ship, engine.Position * 0.5f, 0f, 5 * engine.Size / model.ShipModel.ModelScale, model.ShipModel.EngineColor));
                ship.AddTrigger(CreateTrail(ship, engine.Position * 0.5f, engine.Size, model.ShipModel.EngineColor, effectType));
            }
        }

        private void CreateDestructionEffect(Ship ship, GameDatabase.DataModel.Ship shipModel, Color shipColor)
        {
            var isMassProducedEdgeDrone = shipModel.Id.Value >= EdgeDroneRuntime.NormalBuildId &&
                                          shipModel.Id.Value <= EdgeDroneRuntime.DefenseBuildId;
            var isSmallShip = isMassProducedEdgeDrone || shipModel.ModelScale < 0.9f &&
                shipModel.Id.Value != ThreeBodyContentRules.WanNianFengXueShipId; // TODO: add DB parameter
            var explosionEffect = shipModel.VisualEffects.CustomExplosionEffect;
            var explosionSound = shipModel.VisualEffects.CustomExplosionSound;

            if (explosionEffect == null)
                explosionEffect = isSmallShip ? _database.ShipSettings.DroneExplosionEffect : _database.ShipSettings.ShipExplosionEffect;
            if (!explosionSound)
                explosionSound = isSmallShip ? _database.ShipSettings.DroneExplosionSound : _database.ShipSettings.ShipExplosionSound;

            if (explosionEffect != null)
                ship.AddTrigger(new ShipExplosionAction(ship, _effectFactory, _soundPlayer, explosionEffect, explosionSound));
            else if (isSmallShip)
                ship.AddTrigger(new DroneExplosionActionObsolete(ship, _effectFactory, _soundPlayer));
            else
                ship.AddTrigger(new ShipExplosionActionObsolete(ship, _effectFactory, _soundPlayer));

            if (shipModel.VisualEffects.LeaveWreck.IsEnabled(!isSmallShip))
                ship.AddTrigger(new ShipWreckAction(ship, _effectFactory, _resourceLocator.GetSprite(shipModel.ModelImage), shipColor, _settings.StaticWrecks));
        }

        public IEngine CreateEngine(IShipStats stats, bool isDrone = false)
        {
            var engineStats = new EngineStats(stats.EnginePower, stats.TurnRate, stats.Weight, stats.Layout.CellCount, _database.ShipSettings);

            if (isDrone)
                return new DroneEngine(engineStats);
            else
            {
                var engineStatsWithoutEnergy = new EngineStats(stats.EnginePowerWihoutEnergy, stats.TurnRateWihoutEnergy,
                    stats.Weight, stats.Layout.CellCount, _database.ShipSettings);

                return new ShipEngine(engineStats, engineStatsWithoutEnergy);
            }
        }

        public static IBody CreateBody(GameObjectHolder gameObjectHolder, IShipStats stats, Vector2 position, float rotation)
        {
            var body = gameObjectHolder.GetComponent<IBodyComponent>();
            body.Initialize(null, position, rotation, stats.ShipModel.ModelScale, Vector2.zero, 0f, stats.Weight);
            return body;
        }

        public static IView CreateView(GameObjectHolder gameObjectHolder)
        {
            var view = gameObjectHolder.GetComponent<IView>();
            return view;
        }

        public static ICollider CreateCollider(GameObjectHolder gameObjectHolder)
        {
            var collider = gameObjectHolder.GetComponent<ICollider>();
            return collider;
        }

        private ShieldEffect CreateShield(IShip ship, Color color)
        {
            var effect = _effectFactory.CreateEffect("MainShield", ship.Body);
            effect.Color = color;

            return new ShieldEffect(effect, ship);
        }

        private EngineLightEffect CreateEngineLight(IShip ship, Vector2 position, float rotation, float size, Color color)
        {
            var effect = _effectFactory.CreateEffect("EngineLight", ship.Body);
            effect.Position = position;
            effect.Rotation = rotation;
            effect.Size = size;
            effect.Color = color;

            return new EngineLightEffect(ship, effect);
        }

        private ConstantEffect CreateShadow(IShip ship)
        {
            var effect = _effectFactory.CreateEffect("Shadow", ship.Body);
            return new ConstantEffect(effect);
        }

        private EngineLightEffect CreateTrail(IShip ship, Vector2 position, float size, Color color, string effectType = "ShipTrail")
        {
            var effect = _effectFactory.CreateEffect(effectType, ship.Body);
            effect.Position = position;
            effect.Size = size;
            effect.Color = color;

            return new EngineLightEffect(ship, effect);
        }

        private IWeaponPlatform CreatePlatform(Ship ship, IWeaponPlatformData data, float cooldown, ColorScheme color)
        {
            var satellite = _satelliteFactory.CreateSatellite(ship, data);
            var parent = (IUnit)satellite ?? ship;
            var position = data.Position * 0.5f;
            var rotation = data.Rotation;
            var offset = (data.Offset + data.Size) * 0.5f;
            var isTurret = (bool)data.Image && (data.Weapons.Any() || data.WeaponsObsolete.Any());

            IWeaponPlatform platform;
            if (data.AutoAimingArc > 0 && satellite?.AimingSystem == null)
            {
                platform = new AutoAimingPlatform(ship, parent, _scene, position, rotation, offset, data.AutoAimingArc, cooldown, data.RotationSpeed, isTurret);
            }
            else
            {
                var body = SimpleBody.Create(parent.Body, position, rotation, 1f / parent.Body.Scale, 0, offset);
                platform = new FixedPlatform(ship, body, cooldown, satellite?.AimingSystem);
            }

            if (isTurret)
            {
                var prefab = _prefabCache.LoadResourcePrefab("Combat/Guns/turret");
                var gameObject = new GameObjectHolder(prefab, _objectPool, false);
                var sprite = _resourceLocator.GetSprite(data.Image);
                var x = sprite.pivot.x / sprite.rect.width;
                var y = sprite.pivot.y / sprite.rect.height;
                var scale = 0.5f / Mathf.Max(Mathf.Max(x, 1f - x), Mathf.Max(y, 1f - y));
                var view = gameObject.GetComponent<IView>();
                gameObject.GetComponent<SpriteRenderer>().sprite = sprite;
                view.ApplyHsv(color.Hue, color.Saturation, _materialCache);
                platform.SetView(view, color.Color);
                gameObject.GetComponent<IBodyComponent>().Initialize(platform.Body, new Vector2(-0.5f * data.Size * parent.Body.Scale, 0), 0, scale * data.Size * parent.Body.Scale, Vector2.zero, 0, 0);
                gameObject.IsActive = true;
                ship.AddResource(gameObject);
            }

            return platform;
        }

        private IWeaponPlatform CreateIndependentPointDefensePlatform(
            Ship ship, IWeaponPlatformData data, float cooldown)
        {
            var position = data.Position * 0.5f;
            var rotation = data.Rotation;
            var offset = (data.Offset + data.Size) * 0.5f;
            var rotationSpeed = data.RotationSpeed > 0f ? data.RotationSpeed : 360f;
            return new AutoAimingPlatform(ship, ship, _scene, position, rotation, offset,
                360f, cooldown, rotationSpeed, false);
        }

        private static bool IsIndependentPointDefense(IWeaponData weapon)
        {
            if (weapon?.Weapon == null)
                return false;

            return weapon.Weapon.Id.Value == 137 || // interceptor laser
                   weapon.Weapon.Id.Value == 138 || // point-defence cannon
                   weapon.Weapon.Id.Value == 156 || // stasis beam
                   weapon.Weapon.Id.Value == 158 || // defence-drone laser
                   weapon.Weapon.Id.Value == 184 || weapon.Weapon.Id.Value == 185;
        }

        public struct Settings
        {
            public bool Shadows;
            public bool StaticWrecks;
            public bool NoDamageIndicator;
			public bool NoEnemyMessages;
        }
    }
}
