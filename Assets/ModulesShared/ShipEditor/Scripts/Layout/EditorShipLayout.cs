using UnityEngine;
using GameDatabase.Enums;
using GameDatabase.Model;
using Constructor.Model;

namespace ShipEditor
{
	public class EditorShipLayout : MonoBehaviour
	{
		[SerializeField] private Color _innerCellColor;
		[SerializeField] private Color _outerCellColor;
		[SerializeField] private Color _engineCellColor;
		[SerializeField] private Color _weaponCellColor;
		[SerializeField] private Color _validCellColor;
		[SerializeField] private Color _invalidCellColor;
		[SerializeField] private Color _lockedCellColor;

		[SerializeField] private Transform _content;
		[SerializeField] private ShipLayoutElement _body;
		[SerializeField] private ShipModulesLayout _modules;
		[SerializeField] private ShipLayoutElement _selection;
		[SerializeField] private ShipLayoutElement _lockedCells;
		[SerializeField] private WeaponClassLayout _weaponClasses;
		[SerializeField] private SpriteRenderer _shipImage;

		[SerializeField] private float _lockSize = 0.5f;

		private float _cellSize;

        public float X0 => _shipLayout == null ? 0 : _shipLayout.Rect.xMin;
        public float Y0 => _shipLayout == null ? 0 : _shipLayout.Rect.yMin;
        public float Width => _shipLayout == null ? 0 : _shipLayout.Rect.Width * _cellSize;
		public float Height => _shipLayout == null ? 0 : _shipLayout.Rect.Height * _cellSize;
        public int OriginalSize => _shipLayout.OriginalSize;

        public Vector3 ContentOffset => _content.localPosition;

		private LockedCellsMeshBuilder _lockedCellBuilder;
		private Model.IShipLayoutModel _shipLayout;
		private Vector2Int _selectedPosition;
		private GameDatabase.DataModel.Component _previewComponent;
		private string _previewFootprint;

		private void InvalidatePreview()
		{
			_previewComponent = null;
			_previewFootprint = null;
		}

		private bool SameFootprint(Layout layout)
		{
			// Layout wraps a mutable builder. Compare cells, not a boxed struct or size alone.
			var n = layout.Size;
			if (_previewFootprint == null || _previewFootprint.Length != n * n) return false;
			for (int y = 0; y < n; ++y)
				for (int x = 0; x < n; ++x)
					if (_previewFootprint[y * n + x] != layout[x, y]) return false;
			return true;
		}

		public void Initialize(Model.IShipLayoutModel layout, Sprite sprite, float cellSize, float imageScaleMultiplier = 1f)
		{
			_cellSize = cellSize;
			_shipLayout = layout;
			_selection.SetMesh(null);

			GenerateMesh();
			GenerateModules();
			GenerateWeaponClasses();

			_shipImage.gameObject.SetActive(sprite != null);
			if (sprite != null)
			{
				_shipImage.sprite = sprite;
                var size = _shipLayout == null ? 0 : _shipLayout.OriginalSize;
                var offsetX = _shipLayout == null ? 0 : (0.5f*size - _shipLayout.Rect.xMin) * _cellSize;
                var offsetY = _shipLayout == null ? 0 : (0.5f*size - _shipLayout.Rect.yMin) * _cellSize;

                var imagePosition = new Vector3(offsetX, -offsetY, _shipImage.transform.localPosition.z);
                // Every ship sprite now uses the database grid's native 1.0 scale.
                // Per-name multipliers caused both visual/grid mismatch and editor
                // pointer-offset reports when switching between ship variants.
                var imageScale = size * _cellSize * Mathf.Max(0.01f, imageScaleMultiplier);
				// Keep the source aspect ratio.  The circular hull sections are the
				// calibration reference: any per-axis correction turns them into an
				// ellipse and makes the artwork look stretched against the grid.
                _shipImage.transform.localPosition = imagePosition;
				_shipImage.transform.localScale = imageScale * Vector3.one;
			}

			_content.localPosition = new Vector3(-Width / 2, Height / 2, 0);
		}

		public void GenerateModules()
		{
			InvalidatePreview();
			if (_shipLayout == null)
            {
                _modules.Initialize(_cellSize,0,0);
                _lockedCells.SetMesh(null);
                _lockedCellBuilder = null;
                return;
            }

            _modules.Initialize(_cellSize, _shipLayout.Rect.xMin, _shipLayout.Rect.yMin);
			foreach (var item in _shipLayout.Components)
				_modules.AddComponent(item, false);

			_modules.UpdateMesh();

			GenerateLockedCells();
		}

		public void UpdateComponent(Model.IComponentModel component)
		{
			// A rotation changes the occupied-cell outline as well as the image.
			// Rebuilding keeps locked overlays and weapon-slot labels in sync.
			GenerateModules();
			GenerateWeaponClasses();
		}

		public void ShowSelection(Vector2Int position, GameDatabase.DataModel.Component component, Layout layout)
		{
			if (component == null || _shipLayout == null)
			{
				InvalidatePreview();
				_selection.SetMesh(null);
				return;
			}

			if (position == _selectedPosition && ReferenceEquals(_previewComponent, component)
				&& SameFootprint(layout)) return;

			var cellValidator = new CellValidator(_shipLayout, component);
			var builder = new SelectionMeshBuilder(cellValidator, _cellSize, _shipLayout.Rect.xMin, _shipLayout.Rect.yMin);
			builder.ValidCellColor = _validCellColor;
			builder.InvalidCellColor = _invalidCellColor;
			builder.Build(layout, position.x, position.y);
			_selection.SetMesh(builder.CreateMesh());
			_selectedPosition = position;
			_previewComponent = component;
			_previewFootprint = layout.Data;
		}

		public void ShowAreaSelection(Vector2Int first, Vector2Int second,
			GameDatabase.DataModel.Component component, int rotation)
		{
			InvalidatePreview();
			if (component == null || _shipLayout == null)
			{
				_selection.SetMesh(null);
				return;
			}

			var x0 = Mathf.Min(first.x, second.x);
			var x1 = Mathf.Max(first.x, second.x);
			var y0 = Mathf.Min(first.y, second.y);
			var y1 = Mathf.Max(first.y, second.y);
			var width = x1 - x0 + 1;
			var height = y1 - y0 + 1;
			var size = Mathf.Max(width, height);
			var data = new char[size * size];
			for (var i = 0; i < data.Length; ++i) data[i] = (char)CellType.Empty;
			for (var y = 0; y < height; ++y)
				for (var x = 0; x < width; ++x)
					data[y * size + x] = (char)CellType.Outer;

			var area = new Layout(new string(data));
			var cellValidator = new AreaCellValidator(_shipLayout, component, rotation);
			var builder = new SelectionMeshBuilder(cellValidator, _cellSize, _shipLayout.Rect.xMin, _shipLayout.Rect.yMin)
			{
				ValidCellColor = _validCellColor,
				InvalidCellColor = _invalidCellColor,
			};
			builder.Build(area, x0, y0);
			_selection.SetMesh(builder.CreateMesh());
		}

		public void AddComponent(Model.IComponentModel component)
		{
			InvalidatePreview();
			_modules.AddComponent(component);
			_weaponClasses.AddComponent(component.X, component.Y, component.Layout);
		}

		public void RemoveComponent(Model.IComponentModel component)
		{
			// TODO: implement removal of individual components in the case of performance issues
			GenerateModules();
			_weaponClasses.RemoveComponent(component.X, component.Y, component.Layout);
		}

		public void GenerateWeaponClasses()
		{
			if (_shipLayout == null)
			{
				_weaponClasses.Cleanup();
				return;
			}

			_weaponClasses.Initialize(_cellSize, new LayoutAdapter(_shipLayout), _shipLayout.Components);
		}

		private void GenerateMesh()
		{
			_body.SetMesh(null);
			if (_shipLayout == null) return;

			// Preserve the exact same mesh coordinates, selection, component and collision meshes.
			// Hologrid changes only the body overlay; the placement sprite remains the source artwork.
			var builder = new ShipMeshBuilder(_cellSize) { Hologrid = gameObject.scene.name == "ShipEditorScene" };
			builder.OuterCellColor = builder.Hologrid ? new Color32(40,148,255,255) : (Color32)_outerCellColor;
			builder.InnerCellColor = builder.Hologrid ? new Color32(46,232,123,255) : (Color32)_innerCellColor;
			builder.EngineCellColor = builder.Hologrid ? new Color32(255,226,116,255) : (Color32)_engineCellColor;
			builder.WeaponCellColor = builder.Hologrid ? new Color32(243,124,142,255) : (Color32)_weaponCellColor;
			builder.Build(new LayoutAdapter(_shipLayout));

			_body.SetMesh(builder.CreateMesh());
		}

		private void GenerateLockedCells()
		{
			_lockedCells.SetMesh(null);
			if (_shipLayout == null) return;

			_lockedCellBuilder = new(_cellSize, _shipLayout.Rect.xMin, _shipLayout.Rect.yMin, _lockSize);
			_lockedCellBuilder.Color = _lockedCellColor;

			foreach (var item in _shipLayout.Components)
				if (item.Locked)
					_lockedCellBuilder.TryAddElement(item.Layout, item.X, item.Y);

			_lockedCells.SetMesh(_lockedCellBuilder.CreateMesh());
		}

		private class CellValidator : SelectionMeshBuilder.ICellValidator
		{
			private readonly Model.IShipLayoutModel _model;
			private readonly GameDatabase.DataModel.Component _component;

			public CellValidator(Model.IShipLayoutModel model, GameDatabase.DataModel.Component component)
			{
				_model = model;
				_component = component;
			}

			public bool IsValid(int x, int y)
			{
				return _model.IsCellCompatible(x, y, _component);
			}

			public bool IsVisible(int x, int y)
			{
				return _model.Rect.IsInsideRect(x,y);
			}
		}

		private class AreaCellValidator : SelectionMeshBuilder.ICellValidator
		{
			private readonly Model.IShipLayoutModel _model;
			private readonly GameDatabase.DataModel.Component _component;
			private readonly Layout _layout;
			private readonly Vector2Int _anchorOffset;

			public AreaCellValidator(Model.IShipLayoutModel model,
				GameDatabase.DataModel.Component component, int rotation)
			{
				_model = model;
				_component = component;
				_layout = Model.ComponentPlacement.GetLayout(component, rotation);
				_anchorOffset = Model.ComponentPlacement.GetAnchorOffset(component, rotation);
			}

			public bool IsValid(int x, int y)
			{
				var origin = new Vector2Int(x, y) - _anchorOffset;
				return _model.IsSuitableLocation(origin.x, origin.y, _component, _layout);
			}

			public bool IsVisible(int x, int y) => _model.Rect.IsInsideRect(x, y);
		}

		private class LayoutAdapter : ShipMeshBuilder.ILayout
		{
			private readonly Model.IShipLayoutModel _model;
			public LayoutAdapter(Model.IShipLayoutModel model) => _model = model;
            public ref readonly LayoutRect Rect => ref _model.Rect;
            public CellType this[int x, int y] => _model.Cell(x,y);
			public string GetWeaponClasses(int x, int y) => _model.Barrel(x,y)?.WeaponClass;
		}
	}
}
