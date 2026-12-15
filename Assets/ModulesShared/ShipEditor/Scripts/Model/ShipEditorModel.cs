using System;
using System.Linq;
using System.Collections.Generic;
using ShipEditor.Context;
using Constructor;
using Constructor.Ships;
using Constructor.Satellites;
using GameDatabase.DataModel;
using GameDatabase.Enums;
using Constructor.Model;

namespace ShipEditor.Model
{
	public enum SatelliteLocation
	{
		Left,
		Right,
	}

	public enum ShipElementType
	{
		Ship,
		SatelliteL,
		SatelliteR,
	}
	
	public interface IShipEditorModel
	{
		IShipEditorEvents Events { get; }

		IShip Ship { get; }
        IShipPresetStorage Presets { get; }
        IInventoryProvider Inventory { get; }
        IShipDataProvider ShipDataProvider { get; }
        IComponentUpgradesProvider UpgradesProvider { get; }
        ICompatibilityChecker CompatibilityChecker { get; }
		IEnumerable<IComponentModel> InstalledComponents { get; }
        bool IsShipNameEditable { get; }
		string ShipName { get; set; }

		IShipLayoutModel Layout(SatelliteLocation location);
		IShipLayoutModel Layout(ShipElementType elementType);

		Satellite Satellite(SatelliteLocation location);
		bool HasSatellite(SatelliteLocation location);
		void RemoveSatellite(SatelliteLocation location);
		bool TryInstallSatellite(SatelliteLocation location, Satellite satellite);
		void InstallSatellite(SatelliteLocation location, ISatellite satellite);

		void SelectShip(IShip ship);
        void SaveShip();
        void SaveShipToPreset(IShipPreset preset);
        bool LoadShipFromPreset(IShipPreset preset);

        bool TryFindComponent(ShipElementType elementType, UnityEngine.Vector2Int position, ComponentInfo info, out IComponentModel component);
		bool TryInstallComponent(ShipElementType shipElement, UnityEngine.Vector2Int position, ComponentInfo componentInfo, ComponentSettings settings);
		bool TryDisassembleCell(ShipElementType shipElement, UnityEngine.Vector2Int position, ComponentInfo disassembler, out IReadOnlyList<DisassembledComponent> removedComponents);
		bool TryRestoreDisassembledComponents(ShipElementType shipElement, IReadOnlyList<DisassembledComponent> components);
		void RemoveComponent(IComponentModel component);
		void RemoveAllComponents();

		void SetComponentKeyBinding(IComponentModel component, int key);
		void SetComponentBehaviour(IComponentModel component, int behaviour);
		void SetComponentPersistedBarrelId(IComponentModel component, int barrelId);
		bool TrySetComponentModification(IComponentModel component, ComponentMod modification);
		bool TryRotateComponent(IComponentModel component);

		bool CanBeUnlocked(IComponentModel component);
		void UnlockComponent(IComponentModel component);
	}

	// Session-only: report physical transfers once, when the player actually
    // opens this ship. Do not add fields to the save or touch inventory here.
    public static class FormerBayNotice
    {
        private sealed class Lines
        {
            public readonly List<Component> Moved = new();
            public readonly List<Component> Returned = new();
            public bool RecoveryShown;
            public int ExcessModules, ExcessBays;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IShip, Lines>
            Notes = new();

        private static bool TooHigh(IShipModel hull, IEnumerable<IntegratedComponent> parts)
            => parts != null && parts.Any(p => !CivilizationTier.CanEquip(hull, p.Info.Data.Id.Value));
        public static bool Over(IShipModel hull, ISatellite platform)
            => platform != null && (!CivilizationTier.CanLaunch(hull, platform.Information.Id.Value)
                || TooHigh(hull, platform.Components));
        public static bool HasOvertier(IShip ship)
            => CivilizationTier.HullTier(ship.Model) > 0 && (TooHigh(ship.Model, ship.Components)
                || Over(ship.Model, ship.FirstSatellite) || Over(ship.Model, ship.SecondSatellite));

        // Only physical inventory is refunded. A preset is a recipe, never a source of parts.
        public static void Recover(IShip ship, Action<ComponentInfo> givePart, Action<Satellite> giveBay)
        {
            if (ship == null || givePart == null || giveBay == null) return;
            var note = Notes.GetValue(ship, _ => new Lines());
            void Filter(IList<IntegratedComponent> parts, bool all)
            {
                for (int i = parts.Count - 1; i >= 0; --i)
                {
                    var part = parts[i];
                    if (!all && CivilizationTier.CanEquip(ship.Model, part.Info.Data.Id.Value)) continue;
                    givePart(part.Info);
                    parts.RemoveAt(i);
                    ++note.ExcessModules;
                    ship.DataChanged = true;
                }
            }
            ISatellite Reclaim(ISatellite bay)
            {
                if (bay == null) return null;
                bool remove = !CivilizationTier.CanLaunch(ship.Model, bay.Information.Id.Value);
                Filter(bay.Components, remove);
                if (!remove) return bay;
                giveBay(bay.Information);
                ++note.ExcessBays;
                ship.DataChanged = true;
                return null;
            }
            Filter(ship.Components, false);
            var first = ship.FirstSatellite;
            var second = ship.SecondSatellite;
            var left = Reclaim(first);
            if (left == null && first != null) ship.FirstSatellite = null;
            if (second != null && (ReferenceEquals(first, second) ? left : Reclaim(second)) == null)
                ship.SecondSatellite = null;
        }

        public static void Record(IShip ship, Component part, bool moved)
        {
            var note = Notes.GetValue(ship, _ => new Lines());
            (moved ? note.Moved : note.Returned).Add(part);
        }

        public static string Take(IShipEditorModel editor, Func<string, string> name)
        {
            var ship = editor.Ship;
            if (ship == null) return null;
            var recovery = editor.InstalledComponents.Any(c => c.Location != ShipElementType.Ship &&
                CivilizationPlatform.IsRetiredBayFit(editor.Satellite(c.Location.ToSatelliteLocation()), c.Data.Id.Value));
            if (!Notes.TryGetValue(ship, out var note))
            {
                if (!recovery) return null;
                note = Notes.GetValue(ship, _ => new Lines());
            }
            var lines = new List<string>();
            if (note.ExcessModules != 0 || note.ExcessBays != 0)
            {
                string parts = note.ExcessModules > 0 ? $"{note.ExcessModules} 件装备" : "";
                string bays = note.ExcessBays > 0 ? $"{note.ExcessBays} 座僚机平台" : "";
                string join = parts.Length > 0 && bays.Length > 0 ? "和" : "";
                lines.Add($"母舰阶级不足，{parts}{join}{bays}已退回仓库。");
                note.ExcessModules = note.ExcessBays = 0;
            }
            if (note.Moved.Count != 0)
                lines.Add("已从橙格移到舰体：" + string.Join("、", note.Moved.Select(c => name(c.Name))) + "。");
            if (note.Returned.Count != 0)
                lines.Add("没有合适的空位或已装同款，以下装置已退回仓库：" +
                    string.Join("、", note.Returned.Select(c => name(c.Name))) + "。");
            if (recovery && !note.RecoveryShown)
                lines.Add("旧平台上还有未启用的装置，点选后卸下即可收回仓库。");
            note.Moved.Clear();
            note.Returned.Clear();
            note.RecoveryShown |= recovery;
            return lines.Count == 0 ? null : string.Join("\n", lines);
        }
    }

    // 140107: only the Singer flagship changed its hull mask. The retired C bay
    // moved inboard. Two port M bays shifted one row; the row-major M pairs now
    // enumerate port before starboard. Never treat a saved recipe as inventory.
    public static class SingerFlagshipRefit
    {
        private enum Region { Other, OldC, Core, InnerL, InnerR, OuterL, OuterR }

        private static Region Affected(IntegratedComponent p)
        {
            var mask = ComponentPlacement.GetLayout(p.Info.Data, p.Rotation);
            if (p.X > 73 || p.X + mask.Size <= 8 || p.Y > 48 || p.Y + mask.Size <= 38) return Region.Other;
            for (int j = 0; j < mask.Size; ++j)
            for (int i = 0; i < mask.Size; ++i)
            {
                if ((CellType)mask[i, j] == CellType.Empty) continue;
                int x = p.X + i, y = p.Y + j;
                if (x >= 8 && x <= 12 && y >= 41 && y <= 46) return Region.OldC;
                if (x >= 41 && x <= 46 && y >= 43 && y <= 48 && p.Info.Data.CellType != CellType.Weapon) return Region.Core;
                if (x >= 18 && x <= 20 && y >= 39 && y <= 44 && (p.BarrelId == 8 || y == 44)) return Region.InnerL;
                if (x >= 67 && x <= 69 && y >= 38 && y <= 43 && p.BarrelId == 7) return Region.InnerR;
                if (x >= 14 && x <= 16 && y >= 40 && y <= 45 && (p.BarrelId == 10 || y == 45)) return Region.OuterL;
                if (x >= 71 && x <= 73 && y >= 39 && y <= 44 && p.BarrelId == 9) return Region.OuterR;
            }
            return Region.Other;
        }

        // The second LC is legal in either place. Move it only if *all* 138
        // physical parts match the stock build after applying the known delta.
        private static bool Stock(IShip ship, IList<IntegratedComponent> parts)
        {
            if (parts.Count != 138 || ship.Model.Database == null) return false;
            var build = ship.Model.Database.GetShipBuild(new GameDatabase.Model.ItemId<ShipBuild>(11003));
            if (build == null || build.Components.Count != 138 || build.Ship != ship.Model.OriginalShip) return false;
            var target = new Dictionary<(int, int), InstalledComponent>();
            foreach (var p in build.Components)
                if (!target.TryAdd((p.X, p.Y), p)) return false;
            int exact = 0;
            foreach (var p in parts)
            {
                int x = p.X, y = p.Y, b = p.BarrelId;
                switch ((p.Info.Data.Id.Value, x, y, b))
                {
                    case (1072, 8, 41, 11): x = 41; y = 43; break;
                    case (987, 18, 39, 8): y--; b = 7; break;
                    case (987, 67, 38, 7): b = 8; break;
                    case (987, 14, 40, 10): y--; b = 9; break;
                    case (987, 71, 39, 9): b = 10; break;
                    case (984, 28, 17, 3): x = 59; y = 18; b = 4; break;
                    default: exact++; break;
                }
                if (!target.TryGetValue((x, y), out var t) || t.BarrelId != b ||
                    p.Info != new ComponentInfo(t.Component, t.Modification, t.Quality) ||
                    p.Behaviour != t.Behaviour || p.KeyBinding != t.KeyBinding ||
                    p.Rotation != t.Rotation || p.Locked != parts[0].Locked) return false;
                target.Remove((x, y));
            }
            return exact == 132 && target.Count == 0;
        }

        // Plan against the same live hull and fitting rules as the editor.
        // Keep legal custom positions first, then place only displaced parts.
        internal static IList<IntegratedComponent> Plan(IShip ship, IList<IntegratedComponent> parts,
            out List<IntegratedComponent> overflow)
        {
            overflow = null;
            if (ship?.Model == null || ship.Model.Id.Value != 11003 || ship.Model.OriginalName != "$SingerFlagship"
                || parts == null || parts.Count == 0) return parts;
            var model = ship.Model;
            if (model.Barrels.Count != 12 || !model.Layout.Rect.IsInsideRect(41, 43)
                || model.Layout[41, 43] != CellType.Weapon || model.Layout[46, 48] != CellType.Weapon
                || !parts.Any(p => Affected(p) != Region.Other)) return parts;

            var tracker = new ComponentTracker(ship);
            var hull = new ShipLayoutModel(ShipElementType.Ship, model.Layout, model.Barrels, tracker);
            var result = parts.ToArray();
            bool stock = Stock(ship, parts);
            bool changed = false;
            var pending = new List<int>();
            void Place(int index, int x, int y, bool remap)
            {
                var p = parts[index];
                var cell = hull.InstallComponent(x, y, p.Info,
                    new ComponentSettings(p.KeyBinding, p.Behaviour, p.Locked, p.BarrelId, p.Rotation));
                int barrel = remap && p.Info.Data.CellType == CellType.Weapon ? hull.GetBarrelId(cell) : p.BarrelId;
                if (x == p.X && y == p.Y && barrel == p.BarrelId) return;
                result[index] = new IntegratedComponent(p.Info, x, y, barrel, p.KeyBinding, p.Behaviour, p.Locked, p.Rotation);
                changed = true;
            }
            for (int i = 0; i < parts.Count; ++i)
            {
                var p = parts[i];
                var region = Affected(p);
                var mask = ComponentPlacement.GetLayout(p.Info.Data, p.Rotation);
                if (stock && p.Info.Data.Id.Value == 984 && p.X == 28 && p.Y == 17 &&
                    hull.IsSuitableLocation(59, 18, p.Info.Data, mask))
                    Place(i, 59, 18, true);
                else if (hull.IsSuitableLocation(p.X, p.Y, p.Info.Data, mask))
                    Place(i, p.X, p.Y, region != Region.Other);
                else if (region != Region.Other)
                    pending.Add(i); // unrelated invalid records remain under the ordinary validator
            }
            foreach (int i in pending)
            {
                var p = parts[i];
                var mask = ComponentPlacement.GetLayout(p.Info.Data, p.Rotation);
                var region = Affected(p);
                int x = p.X, y = p.Y;
                if (region == Region.OldC) { x += 33; y += 2; }
                else if (region == Region.InnerL || region == Region.OuterL) --y;
                bool fits = tracker.IsCompatible(p.Info.Data);
                if (fits && hull.IsSuitableLocation(x, y, p.Info.Data, mask))
                {
                    Place(i, x, y, true);
                    continue;
                }
                // A player may have used the former inner cells. Reuse the
                // closest legal free area; keep rotation, quality and binding.
                int best = int.MaxValue;
                if (fits)
                for (int row = hull.Rect.yMin - mask.Size + 1; row <= hull.Rect.yMax; ++row)
                for (int col = hull.Rect.xMin - mask.Size + 1; col <= hull.Rect.xMax; ++col)
                {
                    int dist = Math.Abs(row - p.Y) + Math.Abs(col - p.X);
                    if (dist >= best || !hull.IsSuitableLocation(col, row, p.Info.Data, mask)) continue;
                    x = col; y = row; best = dist;
                }
                if (best < int.MaxValue) Place(i, x, y, true);
                else
                {
                    result[i] = null;
                    (overflow ??= new List<IntegratedComponent>()).Add(p);
                }
            }
            return overflow != null ? result.Where(p => p != null).ToArray() : changed ? result : parts;
        }

        public static bool Recover(IShip ship, Action<ComponentInfo> refund)
        {
            if (ship?.Model == null || ship.Model.Id.Value != 11003) return true;
            var parts = Plan(ship, ship.Components, out var overflow);
            if (ReferenceEquals(parts, ship.Components)) return true;
            if (overflow != null && refund == null) return false;
            // Commit a single inventory-neutral projection; nothing remains
            // in the old coordinates on a later load, even after a refund.
            ship.Components.Assign(parts);
            ship.DataChanged = true;
            if (overflow != null)
                foreach (var item in overflow)
                {
                    refund(item.Info);
                    FormerBayNotice.Record(ship, item.Info.Data, false);
                }
            return true;
        }
    }

    public class ShipEditorModel : IShipEditorModel, IDisposable
	{
		private readonly ShipEditorEvents _events = new();
		private readonly IShipEditorContext _context;
		private ShipElementContainer<ShipLayoutModel> _layout;
		private ShipElementContainer<ISatellite> _satellite;
		private ComponentTracker _compatibilityChecker;
		private IShip _ship;
		private string _shipName;
        private List<IntegratedComponent> _heldPreviewParts;

		public IShipEditorEvents Events => _events;

		public IShip Ship => _ship;
        public IShipPresetStorage Presets => _context.ShipPresetStorage;
        public IInventoryProvider Inventory => _context.Inventory;
        public IShipDataProvider ShipDataProvider => _context.ShipDataProvider;
        public IComponentUpgradesProvider UpgradesProvider => _context.UpgradesProvider;
        public ICompatibilityChecker CompatibilityChecker => _compatibilityChecker;
		
		public IEnumerable<IComponentModel> InstalledComponents
		{
			get 
			{
				var components = (IEnumerable<IComponentModel>)_layout[ShipElementType.Ship].Components;
				if (_layout[ShipElementType.SatelliteL] != null)
					components = components.Concat(_layout[ShipElementType.SatelliteL].Components);
				if (_layout[ShipElementType.SatelliteR] != null)
					components = components.Concat(_layout[ShipElementType.SatelliteR].Components);

				return components;
			}
		}

		public IShipLayoutModel Layout(SatelliteLocation location) => _layout[location];
		public IShipLayoutModel Layout(ShipElementType elementType) => _layout[elementType];
		public bool HasSatellite(SatelliteLocation location) => _layout[location] != null;
		public Satellite Satellite(SatelliteLocation location) => _satellite[location]?.Information;
        public bool IsShipNameEditable => _context.IsShipNameEditable;

        public string ShipName 
		{
			get => _shipName ?? _ship?.Name;
            set
            {
                if (!IsShipNameEditable) return;
                _shipName = value;
            }
		}

		public ShipEditorModel(IShipEditorContext context)
		{
			_context = context;
			SelectShip(_context.Ship);
		}

		public void SelectShip(IShip ship)
		{
			SaveShip(_ship);

			_ship = ship;
			if (_context.Inventory != null && FormerBayNotice.HasOvertier(ship))
                FormerBayNotice.Recover(ship, c => _context.Inventory.AddComponent(c), s => _context.Inventory.AddSatellite(s));
            _compatibilityChecker = new ComponentTracker(ship);
			_shipName = null;

			var shipLayout = _layout[ShipElementType.Ship] = new ShipLayoutModel(
				ShipElementType.Ship, ship.Model.Layout, ship.Model.Barrels, _compatibilityChecker);

            _heldPreviewParts = null;
            if (ship is EditorModeShip || _context is DatabaseEditorContext || _context.Inventory == null)
            {
                // Editor override files are recipes, not a bag. Never write
                // on preview or mint inventory from an old off-grid recipe.
                var shown = SingerFlagshipRefit.Plan(ship, ship.Components, out _heldPreviewParts);
                InitializeLayout(shipLayout, shown);
            }
            else
            {
                if (ship.Model.Id.Value == 11003)
                    SingerFlagshipRefit.Recover(ship, item => _context.Inventory.AddComponent(item));
                InitializeLayout(shipLayout, ship.Components);
            }
			InitializeSatellite(SatelliteLocation.Left, _ship.FirstSatellite);
			InitializeSatellite(SatelliteLocation.Right, _ship.SecondSatellite);

			_events.OnShipChanged(ship);
		}

        public void SaveShip() => SaveShip(_ship);

        public void InstallSatellite(SatelliteLocation location, ISatellite satellite)
		{
			if (FormerBayNotice.Over(_ship.Model, satellite)) return;
            RemoveSatellite(location);
            InitializeSatellite(location, satellite);
		}

		public bool TryInstallSatellite(SatelliteLocation location, Satellite satellite)
		{
			if (satellite != null && !CivilizationTier.CanLaunch(_ship.Model, satellite.Id.Value)) return false;
            if (_satellite[location] == satellite) return true;
            // Reject an incompatible replacement before dismounting the existing bay.
            if (satellite != null && !_compatibilityChecker.IsCompatible(satellite)) return false;
			RemoveSatellite(location);

			if (satellite == null) return true;

            if (!_context.Inventory.TryRemoveSatellite(satellite))
                return false;

			InitializeSatellite(location, new CommonSatellite(satellite, Enumerable.Empty<IntegratedComponent>()));
            return true;
		}

		public void RemoveSatellite(SatelliteLocation location)
		{
			var layout = _layout[location];
			var satellite = _satellite[location];
			if (satellite == null) return;

			SaveSatellite(location);
			RemoveAllComopnents(layout);
			_events.OnMultipleComponentsChanged();

			_layout[location] = null;
			_satellite[location] = null;

			_context.Inventory.AddSatellite(satellite.Information);
			_events.OnSatelliteChanged(location);
		}

		public void SetComponentKeyBinding(IComponentModel component, int key)
		{
			if (key != component.KeyBinding)
				UpdateComponent(component, new ComponentSettings(key, component.Behaviour, component.Locked, component.PersistedBarrelId, component.Rotation));
		}

		public void SetComponentBehaviour(IComponentModel component, int behaviour)
		{
			if (behaviour != component.Behaviour)
				UpdateComponent(component, new ComponentSettings(component.KeyBinding, behaviour, component.Locked, component.PersistedBarrelId, component.Rotation));
		}

		public void SetComponentPersistedBarrelId(IComponentModel component, int barrelId)
		{
			if (barrelId != component.PersistedBarrelId)
				UpdateComponent(component, new ComponentSettings(component.KeyBinding, component.Behaviour, component.Locked, barrelId, component.Rotation));
		}

		public bool TrySetComponentModification(IComponentModel component, ComponentMod modification)
		{
			if (component == null || modification == null)
				return false;

			if (modification != ComponentMod.Empty &&
				!ThreeBodyComponentModifications.IsEligible(component.Data, modification))
				return false;

			var quality = modification == ComponentMod.Empty ? ModificationQuality.N3 : ModificationQuality.P3;
			var info = new ComponentInfo(component.Data, modification, quality, component.Info.Level);
			_layout[component.Location].UpdateComponentInfo(component, info);
			_events.OnComponentModified(component);
			return true;
		}

		public bool TryRotateComponent(IComponentModel component)
		{
			if (component == null || component.Data.CellType == CellType.Weapon || component.Data.CellType == CellType.Engine)
				return false;

			var layout = _layout[component.Location];
			if (layout == null)
				return false;

			var rotation = (component.Rotation + 1) & 3;
			var rotatedLayout = ComponentPlacement.GetLayout(component.Data, rotation);
			if (!layout.IsSuitableLocation(component.X, component.Y, component.Data, rotatedLayout, component))
				return false;

			UpdateComponent(component, new ComponentSettings(component.KeyBinding, component.Behaviour,
				component.Locked, component.PersistedBarrelId, rotation));
			return true;
		}


		public bool CanBeUnlocked(IComponentModel component)
		{
			if (!component.Locked)
				return false;
			if (component.Info.Data.Availability == Availability.Common)
				return true;

			return _context.CanBeUnlocked(component.Data);
		}

		public void UnlockComponent(IComponentModel component)
		{
			if (!CanBeUnlocked(component))
				throw new InvalidOperationException();

			if (!_context.Inventory.TryPayForUnlock(component.Info))
				throw new InvalidOperationException();

				UpdateComponent(component, new ComponentSettings(component.KeyBinding, component.Behaviour, false, component.PersistedBarrelId, component.Rotation));
		}

		public bool TryInstallComponent(ShipElementType shipElement, UnityEngine.Vector2Int position, ComponentInfo componentInfo, ComponentSettings settings)
		{
			if (componentInfo.Data.IsDisassembler)
				return TryDisassembleCell(shipElement, position, componentInfo, out _);

			var layout = _layout[shipElement];
			if (layout == null)
				return false;

			if (!_compatibilityChecker.IsCompatible(componentInfo.Data))
				return false;

			var componentLayout = ComponentPlacement.GetLayout(componentInfo.Data, settings.Rotation);
			if (!layout.IsSuitableLocation(position.x, position.y, componentInfo.Data, componentLayout))
				return false;

			if (!_context.Inventory.TryRemoveComponent(componentInfo))
			{
				// Three Body refits are selected in the editor before installation;
				// the physical inventory still stores the underlying component.
				if (!ThreeBodyComponentModifications.IsCustom(componentInfo.ModificationType) ||
					!_context.Inventory.TryRemoveComponent(new ComponentInfo(componentInfo.Data)))
					return false;
			}

			var component = layout.InstallComponent(position.x, position.y, componentInfo, settings);
			_events.OnComponentAdded(component);
			return true;
		}

		public bool TryDisassembleCell(
			ShipElementType shipElement,
			UnityEngine.Vector2Int position,
			ComponentInfo disassembler,
			out IReadOnlyList<DisassembledComponent> removedComponents)
		{
			removedComponents = Array.Empty<DisassembledComponent>();
			var layout = _layout[shipElement];
			if (layout == null || !layout.Rect.IsInsideRect(position.x, position.y))
				return false;

			var targets = layout.Components
				.Where(item => ComponentTouchesCell(item, position.x, position.y))
				.ToList();
			if (targets.Count == 0)
				return false;

			if (!_context.Inventory.TryRemoveComponent(disassembler))
				return false;

			var snapshots = targets.Select(item => new DisassembledComponent(item)).ToArray();

			foreach (var target in targets)
			{
				layout.RemoveComponent(target);
				_context.Inventory.AddComponent(target.Info);
				_events.OnComponentRemoved(target);
			}

			// The disassembler is a tool, so consuming a placement immediately
			// returns it to inventory along with the removed parts.
			_context.Inventory.AddComponent(disassembler);
			removedComponents = snapshots;

			return true;
		}

		public bool TryRestoreDisassembledComponents(ShipElementType shipElement, IReadOnlyList<DisassembledComponent> components)
		{
			if (components == null || components.Count == 0)
				return true;

			var layout = _layout[shipElement];
			if (layout == null)
				return false;

			foreach (var group in components.GroupBy(item => item.Info))
				if (_context.Inventory.GetQuantity(group.Key) < group.Count())
					return false;

			foreach (var item in components)
			{
				if (!CivilizationTier.CanEquip(_ship.Model, item.Info.Data.Id.Value)) return false;
                var itemLayout = ComponentPlacement.GetLayout(item.Info.Data, item.Settings.Rotation);
				if (itemLayout.CellCount > 0 &&
					!layout.IsSuitableLocation(item.X, item.Y, item.Info.Data, itemLayout))
					return false;
			}

			var consumed = new List<ComponentInfo>(components.Count);
			foreach (var item in components)
			{
				if (_context.Inventory.TryRemoveComponent(item.Info))
				{
					consumed.Add(item.Info);
					continue;
				}

				foreach (var info in consumed)
					_context.Inventory.AddComponent(info);
				return false;
			}

			foreach (var item in components)
			{
				var restored = layout.InstallComponent(item.X, item.Y, item.Info, item.Settings);
				_events.OnComponentAdded(restored);
			}

			return true;
		}

		public void RemoveComponent(IComponentModel component)
		{
			if (component.Locked)
				throw new InvalidOperationException();

			_layout[component.Location].RemoveComponent(component);
			_context.Inventory.AddComponent(component.Info);
			_events.OnComponentRemoved(component);
            if (component.Location != ShipElementType.Ship)
                RestoreEmptyRack(component.Location.ToSatelliteLocation());
		}

		public void RemoveAllComponents()
		{
			RemoveAllComopnents(_layout[ShipElementType.Ship]);
			RemoveAllComopnents(_layout[ShipElementType.SatelliteL]);
			RemoveAllComopnents(_layout[ShipElementType.SatelliteR]);
            RestoreEmptyRack(SatelliteLocation.Left);
            RestoreEmptyRack(SatelliteLocation.Right);
			_events.OnMultipleComponentsChanged();
		}

		public void Dispose()
		{
			SaveShip(_ship);
		}

		public bool TryFindComponent(ShipElementType elementType, UnityEngine.Vector2Int position, ComponentInfo info, out IComponentModel component)
		{
			component = _layout[elementType].FindComponent(position.x, position.y, info);
			return component != null;
		}

        public void SaveShipToPreset(IShipPreset preset)
        {
            var shipLayout = _layout[ShipElementType.Ship];
            preset.Components.Assign(ExportComponents(shipLayout));

            var firstSatellite = _satellite[SatelliteLocation.Left];
            if (firstSatellite != null)
                firstSatellite = new CommonSatellite(firstSatellite.Information, ExportComponents(_layout[SatelliteLocation.Left]));

            var secondSatellite = _satellite[SatelliteLocation.Right];
            if (secondSatellite != null)
                secondSatellite = new CommonSatellite(secondSatellite.Information, ExportComponents(_layout[SatelliteLocation.Right]));

            preset.FirstSatellite = firstSatellite;
            preset.SecondSatellite = secondSatellite;
        }

        public bool LoadShipFromPreset(IShipPreset preset)
        {
            if (preset.Ship != _ship.Model.OriginalShip) return false;
            if (preset.Components.Any(p => !CivilizationTier.CanEquip(_ship.Model, p.Info.Data.Id.Value)) ||
                FormerBayNotice.Over(_ship.Model, preset.FirstSatellite) ||
                FormerBayNotice.Over(_ship.Model, preset.SecondSatellite)) return false;

            // Resolve an old recipe before removing the current loadout.
            var requested = SingerFlagshipRefit.Plan(_ship, preset.Components, out var blocked);
            if (blocked != null) return false;
            bool result = true;
            RemoveAllComponents();
            RemoveSatellite(SatelliteLocation.Left);
            RemoveSatellite(SatelliteLocation.Right);

            result &= InstallComponentsFromPreset(requested, ShipElementType.Ship);

            if (preset.FirstSatellite != null)
                result &= TryInstallSatellite(SatelliteLocation.Left, preset.FirstSatellite.Information) && 
                    InstallComponentsFromPreset(preset.FirstSatellite.Components, ShipElementType.SatelliteL);

            if (preset.SecondSatellite != null)
                result &= TryInstallSatellite(SatelliteLocation.Right, preset.SecondSatellite.Information) &&
                    InstallComponentsFromPreset(preset.SecondSatellite.Components, ShipElementType.SatelliteR);

            _events.OnSatelliteChanged(SatelliteLocation.Left);
            _events.OnSatelliteChanged(SatelliteLocation.Right);
            _events.OnMultipleComponentsChanged();

            return result;
        }

        private bool InstallComponentsFromPreset(IEnumerable<IntegratedComponent> components, ShipElementType shipElement)
        {
            bool result = true;
            var layout = _layout[shipElement];

            foreach (var component in components)
            {
                // Presets are recipes, not physical inventory. Never credit a
                // component from a recipe. Take it only after finding space.
                if (shipElement != ShipElementType.Ship &&
                    CivilizationPlatform.IsRetiredBayFit(Satellite(shipElement.ToSatelliteLocation()), component.Info.Data.Id.Value))
                {
                    var hull = _layout[ShipElementType.Ship];
                    if (hull.Components.Any(item => item.Info == component.Info)) continue;
                    if (!hull.TryPlaceFormerBonus(component, Satellite(shipElement.ToSatelliteLocation()),
                            _compatibilityChecker, out var moved) || !_context.Inventory.TryRemoveComponent(component.Info))
                    {
                        result = false;
                        continue;
                    }
                    hull.InstallFormerBonus(moved);
                    continue;
                }
                if (layout.FindComponent(component.X, component.Y, component.Info) != null) continue;
                var componentLayout = ComponentPlacement.GetLayout(component.Info.Data, component.Rotation);
                if (!layout.IsSuitableLocation(component.X, component.Y, component.Info.Data, componentLayout) ||
                    !_compatibilityChecker.IsCompatible(component.Info.Data) ||
                    !_context.Inventory.TryRemoveComponent(component.Info))
                {
                    result = false;
                    continue;
                }

				var keyBinding = component.KeyBinding;
				var persistedBarrelId = component.BarrelId;
				if (component.Info.Data.Id.Value == ThreeBodyContentRules.CreativeWorkshopComponentId && persistedBarrelId < 0)
				{
					persistedBarrelId = keyBinding;
					keyBinding = 0;
				}

				layout.InstallComponent(component.X, component.Y, component.Info,
					new ComponentSettings(keyBinding, component.Behaviour, component.Locked, persistedBarrelId, component.Rotation));
            }

            return result;
        }

        private ISatellite SaveSatellite(SatelliteLocation location)
		{
			var satellite = _satellite[location];
			if (satellite != null && _layout[location].DataChanged)
			{
				satellite.Components.Assign(ExportComponents(_layout[location]));
				_layout[location].DataChanged = false;
			}

			return satellite;
		}

		private void SaveShip(IShip ship)
		{
			if (ship == null) return;

			if (!string.IsNullOrEmpty(_shipName))
				Ship.Name = _shipName;

			var shipLayout = _layout[ShipElementType.Ship];
			if (shipLayout.DataChanged)
			{
                var saved = ExportComponents(shipLayout);
                if (_heldPreviewParts != null) saved = saved.Concat(_heldPreviewParts);
                Ship.Components.Assign(saved);
				shipLayout.DataChanged = false;
			}

			_ship.FirstSatellite = SaveSatellite(SatelliteLocation.Left);
			_ship.SecondSatellite = SaveSatellite(SatelliteLocation.Right);
		}

		private static IEnumerable<IntegratedComponent> ExportComponents(ShipLayoutModel layout)
		{
			if (layout == null) yield break;
			foreach (var model in layout.Components.OrderBy(GetComponentSortOrder))
			{
				var barrelId = model.Data.Id.Value == ThreeBodyContentRules.CreativeWorkshopComponentId
					? (model.PersistedBarrelId == int.MinValue ? 0 : model.PersistedBarrelId)
					: layout.GetBarrelId(model);
				yield return new IntegratedComponent(model.Info, model.X, model.Y,
					barrelId, model.KeyBinding, model.Behaviour, model.Locked, model.Rotation);
			}
		}

        private static int GetComponentSortOrder(IComponentModel componentModel)
        {
            return componentModel.Y * 10000 + componentModel.X;
        }

		private void RemoveAllComopnents(ShipLayoutModel layout, bool keepLocked = true)
		{
			if (layout == null) return;

			foreach (var item in layout.Components)
				if (!keepLocked || !item.Locked)
					_context.Inventory.AddComponent(item.Info);

			layout.RemoveAll(keepLocked);
		}

		private void UpdateComponent(IComponentModel component, ComponentSettings settings)
		{
			_layout[component.Location].UpdateComponent(component, settings);
			_events.OnComponentModified(component);
		}

		private static bool ComponentTouchesCell(IComponentModel component, int x, int y)
		{
			var layout = component.Layout;
			if (layout.CellCount == 0)
				return component.X == x && component.Y == y;

			for (var row = 0; row < layout.Size; ++row)
				for (var column = 0; column < layout.Size; ++column)
					if ((CellType)layout[column, row] != CellType.Empty &&
						component.X + column == x &&
						component.Y + row == y)
						return true;

			return false;
		}

		private void InitializeLayout(ShipLayoutModel layout, IEnumerable<IntegratedComponent> components)
		{
			if (components == null) return;

			foreach (var component in components)
			{
				var componentLayout = ComponentPlacement.GetLayout(component.Info.Data, component.Rotation);
				if (!layout.IsSuitableLocation(component.X, component.Y, component.Info.Data, componentLayout) ||
					!_compatibilityChecker.IsCompatible(component.Info.Data))
				{
					GameDiagnostics.Trace.LogError($"Invalid component {component.Info.Data.Name} at [{component.X},{component.Y}]");
					continue;
				}

				var keyBinding = component.KeyBinding;
				var persistedBarrelId = component.BarrelId;
				if (component.Info.Data.Id.Value == ThreeBodyContentRules.CreativeWorkshopComponentId && persistedBarrelId < 0)
				{
					// Alpha 1.4 stored the build selector's high byte in the
					// key field. Migrate it once and release the key for the
					// player's normal action binding.
					persistedBarrelId = keyBinding;
					keyBinding = 0;
				}

				layout.InstallComponent(component.X, component.Y, component.Info,
					new ComponentSettings(keyBinding, component.Behaviour, component.Locked, persistedBarrelId, component.Rotation));
			}

			layout.DataChanged = false;
		}

        // Old saves may hold several smaller devices in a former 4x4 bay
        // or the old Earth 311. Never rewrite the save on open. Show physical
        // items in a removal-only rack so clearing the bay returns each one
        // to inventory once, rather than losing it on the next editor save.
        private sealed class RecoveryTracker : IComponentTracker
        {
            private readonly Satellite _platform;
            private readonly IComponentTracker _inner;
            public RecoveryTracker(Satellite platform, IComponentTracker inner)
            {
                _platform = platform;
                _inner = inner;
            }

            // Inert cargo is not fitted. In particular, removing a duplicate
            // from recovery must not release the hull's one-per-ship lock.
            private bool Active(Component item) => !CivilizationPlatform.IsRetiredBayFit(_platform, item.Id.Value);
            public void OnComponentAdded(Component item) { if (Active(item)) _inner.OnComponentAdded(item); }
            public void OnComponentRemoved(Component item) { if (Active(item)) _inner.OnComponentRemoved(item); }
            public void OnKeyBindingChanged(Component item, int key) { if (Active(item)) _inner.OnKeyBindingChanged(item, key); }
        }

        private bool OpenRecoveryRack(SatelliteLocation location, ISatellite satellite)
        {
            var items = satellite.Components.ToArray();
            // Imports may bypass PlayerFleet validation. Stage the move in the
            // editor model, not the live save. A full hull keeps an inert,
            // removal-only rack rather than silently skipping an old item.
            var hull = _layout[ShipElementType.Ship];
            if (items.Length == 1 && hull.TryPlaceFormerBonus(items[0], satellite.Information,
                    _compatibilityChecker, out var moved))
            {
                hull.InstallFormerBonus(moved);
                FormerBayNotice.Record(_ship, moved.Info.Data, true);
                _layout[location].DataChanged = true;
                return true;
            }
            if (!items.Any(c => CivilizationPlatform.IsRetiredBayFit(satellite.Information, c.Info.Data.Id.Value)) &&
                (!items.Any(c => CivilizationPlatform.DeviceCells(c.Info.Data.Id.Value) != 0) ||
                 (items.Length == 1 && CivilizationPlatform.Fits(_ship.Model, satellite.Information, items[0])))) return false;
            int tile = items.Max(c => c.Info.Data.InstallationLayout.Size);
            int side = (int)System.Math.Ceiling(System.Math.Sqrt(items.Length));
            int width = tile * side;
            var rack = new ShipLayoutModel(location.ToShipElement(),
                new ShipLayoutAdapter(new GameDatabase.Model.Layout(new string('6', width * width))),
                satellite.Information.Barrels, new RecoveryTracker(satellite.Information, _compatibilityChecker))
                { RecoveryRack = true };
            for (int i = 0; i < items.Length; ++i)
            {
                var item = items[i];
                rack.InstallComponent(tile * (i % side), tile * (i / side), item.Info,
                    new ComponentSettings(item.KeyBinding, item.Behaviour, false, item.BarrelId, item.Rotation));
            }
            rack.DataChanged = false;
            _layout[location] = rack;
            return true;
        }

        private void RestoreEmptyRack(SatelliteLocation location)
        {
            var layout = _layout[location];
            if (layout?.RecoveryRack == true && layout.Components.Count == 0)
                InitializeSatellite(location, SaveSatellite(location));
        }

		private void InitializeSatellite(SatelliteLocation location, ISatellite satellite)
		{
			_satellite[location] = satellite;
			if (satellite != null)
			{
				_layout[location] = new ShipLayoutModel(location.ToShipElement(),
					new ShipLayoutAdapter(satellite.Information.Layout), satellite.Information.Barrels, _compatibilityChecker);
                if (!OpenRecoveryRack(location, satellite))
                    InitializeLayout(_layout[location], satellite.Components);
			}
			else
			{
				_layout[location] = null;
			}

			_events.OnSatelliteChanged(location);
		}
	}
}
