using System;
using System.Linq;
using Constructor;
using Constructor.Satellites;
using Constructor.Ships;
using GameDatabase;
using GameDatabase.DataModel;
using GameDatabase.Enums;
using GameDatabase.Extensions;
using GameDatabase.Model;
using UnityEngine;
using DatabaseComponent = GameDatabase.DataModel.Component;

namespace Game.Exploration
{
    public class EnemyShipBuilder : IEnemyShipBuilder
    {
        public EnemyShipBuilder(ItemId<ShipBuild> id, IDatabase database, int level, int seed,
            bool randomizeColor = false, bool allowSatellites = true, bool restrictRandomEquipment = true)
        {
            _database = database;
            _shipId = id.Value;
            _level = level;
            _seed = seed;
            _allowSatellites = allowSatellites;
            _randomizeColor = randomizeColor;
            _restrictRandomEquipment = restrictRandomEquipment;
        }

        public Combat.Component.Ship.Ship Build(Combat.Factory.ShipFactory shipFactory, Combat.Factory.SpaceObjectFactory objectFactory, Vector2 position, float rotation)
        {
            var model = CreateShip();
            var spec = model.CreateBuilder().Build(_database.ShipSettings);
            var ship = shipFactory.CreateEnemyShip(spec, position, rotation, Maths.Distance.AiLevel(_level));
            ship.Type.FactionId = model.Model.Faction.Id.Value;
            return ship;
        }

        private IShip CreateShip()
        {
            var random = new System.Random(_seed);

            var build = _database.GetShipBuild(new ItemId<ShipBuild>(_shipId));
            var ship = new EnemyShip(build, _database);

            if (_restrictRandomEquipment && !AuthoredPreset(build))
                SanitizeExplorationEquipment(ship, random);

            var shipLevel = _database.GalaxySettings.EnemyLevel(_level);
            shipLevel -= random.Next(shipLevel/3);
            ship.Experience = Maths.Experience.FromLevel(shipLevel);

            var satelliteClass = Maths.Distance.MaxShipClass(_level);
            if (_allowSatellites && ship.Model.ShipType == ShipType.Common && satelliteClass != DifficultyClass.Default)
            {
                var satellites = _database.SatelliteBuildList.LimitClass(satelliteClass).SuitableFor(build.Ship);
                if (_restrictRandomEquipment)
                    satellites = satellites.Where(IsAllowedExplorationSatellite);
                if (satellites.Any())
                {
                    if (ship.FirstSatellite == null && random.Next(3) != 0)
                        ship.FirstSatellite = new CommonSatellite(satellites.RandomElement(random));
                    if (ship.SecondSatellite == null && random.Next(3) != 0)
                        ship.SecondSatellite = new CommonSatellite(satellites.RandomElement(random));
                }
            }

            if (_randomizeColor)
            {
                ship.ColorScheme.Type = ShipColorScheme.SchemeType.Hsv;
                ship.ColorScheme.Hue = random.NextFloat();
            }

            return ship;
        }

        private static bool AuthoredPreset(ShipBuild build)
        {
            if (build?.Ship?.Faction == null || build.Faction != build.Ship.Faction) return false;
            var id = build.Id.Value;
            var hull = build.Ship.Id.Value;
            switch (build.Ship.Faction.Id.Value)
            {
                case 21: return (id == 414 && hull == 163) || (id == 415 && hull == 164) || (id == 416 && hull == 165) || (id == 94008 && hull == 94008) || (id == 94000 && hull == 94000);
                case 22: return (id == 1145142 && hull == 1145142) || (id == 1145141 && hull == 1145141) || (id == 114514 && hull == 114514) || (id == 1145140 && hull == 1145140) || (id == 1145148 && hull == 1145148) || (id == 1145149 && hull == 1145149);
                case 23: return (id == 11001 && hull == 11001) || (id == 11002 && hull == 11002) || (id == 11003 && hull == 11003) || (id == 11004 && hull == 11004) || (id == 11009 && hull == 11009);
                case 25: return (id == 11020 && hull == 11020) || (id == 11021 && hull == 11021) || (id == 11022 && hull == 11022) || (id == 11023 && hull == 11023) || (id == 11024 && hull == 11024);
                case 24: return (id == 1145175 && hull == 11034) || (id == 11030 && hull == 11030) || (id == 11031 && hull == 11031) || (id == 11032 && hull == 11032) || (id == 11033 && hull == 11033);
                case 27: return (id == 1145170 && hull == 11050) || (id == 1145171 && hull == 11051) || (id == 1145172 && hull == 11052) || (id == 1145173 && hull == 11053) || (id == 1145174 && hull == 11054);
                default: return false;
            }
        }

        private void SanitizeExplorationEquipment(EnemyShip ship, System.Random random)
        {
            var componentLevel = Maths.Distance.ComponentLevel(_level);
            var allowed = _database.ComponentList.Available()
                .Where(Constructor.ThreeBodyContentRules.IsAvailableInExplorationRandomEquipment)
                .ToArray();

            for (var index = ship.Components.Count - 1; index >= 0; --index)
            {
                var installed = ship.Components[index];
                if (Constructor.ThreeBodyContentRules.IsAvailableInExplorationRandomEquipment(installed.Info.Data))
                    continue;

                var replacement = FindCompatibleReplacement(installed.Info.Data, componentLevel, allowed, random);
                if (replacement == null)
                {
                    ship.Components.RemoveAt(index);
                    continue;
                }

                ship.Components[index] = new IntegratedComponent(
                    new ComponentInfo(replacement),
                    installed.X,
                    installed.Y,
                    installed.BarrelId,
                    installed.KeyBinding,
                    installed.Behaviour,
                    installed.Locked,
                    installed.Rotation);
            }
        }

        private static DatabaseComponent FindCompatibleReplacement(DatabaseComponent source, int componentLevel,
            DatabaseComponent[] allowed, System.Random random)
        {
            if (source == null || source == DatabaseComponent.DefaultValue)
                return null;

            var candidates = allowed.Where(candidate =>
                    candidate != null &&
                    candidate.Layout.Data == source.Layout.Data &&
                    candidate.DisplayCategory == source.DisplayCategory &&
                    candidate.WeaponSlotType == source.WeaponSlotType &&
                    candidate.Level <= componentLevel)
                .OrderBy(candidate => Math.Abs(candidate.Level - Math.Min(componentLevel, source.Level)))
                .Take(8)
                .ToArray();

            if (candidates.Length == 0)
                return null;

            return candidates[random.Next(candidates.Length)];
        }

        private static bool IsAllowedExplorationSatellite(SatelliteBuild build)
        {
            return build != null && build != SatelliteBuild.DefaultValue &&
                   build.Components.All(item =>
                       Constructor.ThreeBodyContentRules.IsAvailableInExplorationRandomEquipment(item.Component));
        }

        private readonly bool _randomizeColor;
        private readonly int _seed;
        private readonly int _shipId;
        private readonly int _level;
        private readonly bool _allowSatellites;
        private readonly bool _restrictRandomEquipment;
        private readonly IDatabase _database;
    }
}
