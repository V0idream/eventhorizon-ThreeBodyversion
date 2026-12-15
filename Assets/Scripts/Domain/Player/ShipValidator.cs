using System.Collections.Generic;
using Constructor;
using Constructor.Extensions;
using Constructor.Model;
using Constructor.Ships;
using GameDatabase.DataModel;
using ShipEditor.Model;

namespace Domain.Shipyard
{
    public interface IShipPartsStorage
    {
        public void AddComponent(ComponentInfo component);
        public void AddSatellite(Satellite satellite);
        public bool TryGetComponentReplacement(ComponentInfo original, out ComponentInfo replacement);
    }

    public static class ShipValidator
    {
        public static bool HasForbiddenComponents(IShip ship)
        {
            if (HasForbiddenComponents(ship.Components)) return true;
            if (HasForbiddenComponents(ship.FirstSatellite?.Components)) return true;
            if (HasForbiddenComponents(ship.SecondSatellite?.Components)) return true;
            return false;
        }

        public static bool IsLayoutValid(IShip ship)
        {
            if (FormerBayNotice.HasOvertier(ship)) return false;
            var componentTracker = new ComponentTracker(ship);
            if (HasInvalidComponents(CreateShipLayout(ship, componentTracker), ship.Components, componentTracker)) return false;
            if (IsSatelliteInvalid(ship, ship.FirstSatellite, componentTracker)) return false;
            if (IsSatelliteInvalid(ship, ship.SecondSatellite, componentTracker)) return false;
            return true;
        }

        public static void RemoveInvalidParts(IShip ship, IShipPartsStorage storage = null)
        {
            var componentTracker = new ComponentTracker(ship);
            if (FormerBayNotice.HasOvertier(ship))
            {
                // No inventory in pure preview/AI modes: retain the inert items for a later owner.
                if (storage == null) return;
                FormerBayNotice.Recover(ship, storage.AddComponent, storage.AddSatellite);
            }
            if (ship.Model.Id.Value == 11003 &&
                !SingerFlagshipRefit.Recover(ship, storage == null ? null : storage.AddComponent)) return;
            var hull = CreateShipLayout(ship, componentTracker);
            RemoveInvalidComponents(hull, ship.Components, componentTracker, storage);
            ValidateComponentsConfiguration(ship.Components, storage);
            MoveFormerBonuses(ship, ship.FirstSatellite, hull, componentTracker, storage);
            MoveFormerBonuses(ship, ship.SecondSatellite, hull, componentTracker, storage);
            ship.FirstSatellite = ValidateSatellite(ship, ship.FirstSatellite, componentTracker, storage);
            ship.SecondSatellite = ValidateSatellite(ship, ship.SecondSatellite, componentTracker, storage);
        }

        private static void MoveFormerBonuses(IShip ship, Constructor.Satellites.ISatellite satellite,
            ShipLayoutModel hull, ComponentTracker tracker, IShipPartsStorage storage)
        {
            if (satellite == null || CivilizationPlatform.PlatformCells(satellite.Information.Id.Value) == 0) return;
            var items = satellite.Components;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var old = items[i];
                if (!CivilizationPlatform.IsRetiredBayFit(satellite.Information, old.Info.Data.Id.Value)) continue;
                if (hull.TryPlaceFormerBonus(old, satellite.Information, tracker, out var moved))
                {
                    hull.InstallFormerBonus(moved);
                    ship.Components.Add(moved);
                }
                else if (storage != null)
                    storage.AddComponent(old.Info);
                else
                    continue; // No inventory in this mode. Leave an inert recovery item.
                items.RemoveAt(i); // Consumed exactly once, before normal satellite validation.
                ship.DataChanged = true;
                FormerBayNotice.Record(ship, old.Info.Data, moved != null);
            }
        }

        private static void ReturnSatelliteToStorage(Constructor.Satellites.ISatellite satellite, IShipPartsStorage storage)
        {
            if (storage == null || satellite == null) return;
            storage.AddSatellite(satellite.Information);
            foreach (var item in satellite.Components)
                storage.AddComponent(item.Info);
        }

        private static bool IsSatelliteInvalid(IShip ship, Constructor.Satellites.ISatellite satellite, ComponentTracker componentTracker)
        {
            if (satellite == null) return false;
            if (!ship.IsSuitableSatelliteSize(satellite.Information))
            {
                GameDiagnostics.Trace.LogError($"Incompatible satellite found: {satellite.Information.Name}");
                return true;
            }

            var layout = new ShipLayoutModel(ShipElementType.SatelliteL, new ShipLayoutAdapter(satellite.Information.Layout),
                satellite.Information.Barrels, componentTracker);

            return HasInvalidComponents(layout, satellite.Components, componentTracker);
        }

        private static Constructor.Satellites.ISatellite ValidateSatellite(IShip ship, Constructor.Satellites.ISatellite satellite,
            ComponentTracker componentTracker, IShipPartsStorage storage)
        {
            if (satellite == null) return null;
            if (storage == null)
                foreach (var item in satellite.Components)
                    if (CivilizationPlatform.IsRetiredBayFit(satellite.Information, item.Info.Data.Id.Value))
                        return satellite;
            if (!ship.IsSuitableSatelliteSize(satellite.Information))
            {
                ReturnSatelliteToStorage(satellite, storage);
                return null;
            }

            var layout = new ShipLayoutModel(ShipElementType.SatelliteL, new ShipLayoutAdapter(satellite.Information.Layout),
                satellite.Information.Barrels, componentTracker);

            RemoveInvalidComponents(layout, satellite.Components, componentTracker, storage);
            ValidateComponentsConfiguration(satellite.Components, storage);
            return satellite;
        }

        private static ShipLayoutModel CreateShipLayout(IShip ship, ComponentTracker componentTracker)
        {
            return new ShipLayoutModel(ShipElementType.Ship, ship.Model.Layout, ship.Model.Barrels, componentTracker);
        }

        private static void ValidateComponentsConfiguration(IList<IntegratedComponent> components, IShipPartsStorage storage)
        {
            if (components == null) return;

            int index = 0;
            while (index < components.Count)
            {
                var component = components[index];

                if (!component.Info.IsValidModification)
                {
                    ComponentInfo replacement;
                    if (storage == null)
                    {
                        replacement = new ComponentInfo(component.Info.Data, 
                            component.Info.Data.PossibleModifications.FirstOrDefault(), component.Info.ModificationQuality);
                    }
                    else if (!storage.TryGetComponentReplacement(component.Info, out replacement))
                    {
                        components.QuickRemove(index);
                        continue;
                    }

                    components[index] = new IntegratedComponent(replacement, component.X, component.Y,
                        component.BarrelId, component.KeyBinding, component.Behaviour, component.Locked);

                    GameDiagnostics.Debug.LogError($"Component replaced: {component.Info.Data.Name}");
                }

                index++;
            }
        }

        private static bool HasInvalidComponents(ShipLayoutModel layout, IList<IntegratedComponent> components, ComponentTracker componentTracker)
        {
            for (int i = 0; i < components.Count; ++i)
                if (!TryInstallComponent(components[i], layout, componentTracker))
                    return true;

            return false;
        }

        private static void RemoveInvalidComponents(ShipLayoutModel layout, IList<IntegratedComponent> components,
            ComponentTracker componentTracker, IShipPartsStorage storage)
        {
            if (components == null) return;

            int index = 0;
            while (index < components.Count)
            {
                if (!TryInstallComponent(components[index], layout, componentTracker, storage))
                {
                    components.QuickRemove(index);
                    continue;
                }

                index++;
            }
        }

        private static bool TryInstallComponent(IntegratedComponent component, ShipLayoutModel layout, ComponentTracker tracker, IShipPartsStorage storage = null)
        {
            var componentLayout = ShipEditor.Model.ComponentLayoutRotation.Get(
                component.Info.Data.Layout, component.Rotation);
            if (!layout.IsSuitableLocation(component.X, component.Y, component.Info.Data, componentLayout) ||
                !tracker.IsCompatible(component.Info.Data))
            {
                GameDiagnostics.Trace.LogError($"Invalid component {component.Info.Data.Name} at [{component.X},{component.Y}]");
                storage?.AddComponent(component.Info);
                return false;
            }

            layout.InstallComponent(component.X, component.Y, component.Info,
                new ComponentSettings(component.KeyBinding, component.Behaviour, component.Locked,
                    component.BarrelId, component.Rotation));

            return true;
        }

        private static bool HasForbiddenComponents(IList<IntegratedComponent> components)
        {
            if (components == null) return false;
            for (int i = 0; i < components.Count; ++i)
            {
                var item = components[i];
                if (item.Info.Data.Availability == GameDatabase.Enums.Availability.None)
                {
                    GameDiagnostics.Trace.LogError($"Found a module that isn't available to players: {item.Info.Data.Name}");
                    return true;
                }

                if (item.Info.Level > 0)
                {
                    GameDiagnostics.Trace.LogError($"Found a module with +{item.Info.Level} upgrade: {item.Info.Data.Name}");
                    return true;
                }

                if (item.Info.Data.Availability == GameDatabase.Enums.Availability.Special && !item.Locked)
                {
                    GameDiagnostics.Trace.LogError($"Found a special module in the wrong place: {item.Info.Data.Name}");
                    return true;
                }
            }

            return false;
        }
    }

    public struct FleetPartsStorage : IShipPartsStorage
    {
        private readonly GameServices.Player.PlayerInventory _inventory;

        public FleetPartsStorage(GameServices.Player.PlayerInventory inventory)
        {
            _inventory = inventory;
        }

        public void AddComponent(ComponentInfo component)
        {
            _inventory.Components.Add(component);
        }

        public void AddSatellite(Satellite satellite)
        {
            _inventory.Satellites.Add(satellite);
        }

        public bool TryGetComponentReplacement(ComponentInfo original, out ComponentInfo replacement)
        {
            replacement = ComponentInfo.Empty;
            return false;
        }
    }
}
