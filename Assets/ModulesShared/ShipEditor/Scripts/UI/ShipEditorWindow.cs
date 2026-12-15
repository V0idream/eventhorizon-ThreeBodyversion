using System.Linq;
using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using ShipEditor.Model;
using Zenject;
using Constructor.Ships;
using Constructor;
using Services.Gui;
using Gui.Utils;
using Services.Audio;
using Services.Localization;
using Services.Resources;
using GameDatabase;
using UnityEngine.EventSystems;

namespace ShipEditor.UI
{
	public class ShipEditorWindow : MonoBehaviour
	{
		public enum PanelType
		{
			ShipList,
			ComponentList,
			SatelliteList,
            Component,
            BuildList,
        }

        [Inject] private readonly IShipEditorModel _shipEditor;
		[Inject] private readonly IGuiManager _guiManager;
		[Inject] private readonly ILocalization _localization;
		[Inject] private readonly CommandList _commandList;
		[Inject] private readonly ISoundPlayer _soundPlayer;
		[Inject] private readonly IResourceLocator _resourceLocator;
		[Inject] private readonly IDatabase _database;
		[InjectOptional] private readonly CloseEditorSignal.Trigger _closeEditorTrigger;

		[SerializeField] private ShipView _shipView;

        [SerializeField] private RectTransform _editorWindow;
		[SerializeField] private ComponentsPanel _componentListPanel;
		[SerializeField] private ShipsPanel _shipListPanel;
		[SerializeField] private SatellitesPanel _satelliteListPanel;
		[SerializeField] private ComponentPanel _componentPanel;
        [SerializeField] private BuildsPanel _buildsPanel;
        [SerializeField] private DraggableComponent _draggableComponent;
		[SerializeField] private UnityEngine.UI.Button _undoButton;
        [SerializeField] private UnityEngine.UI.Button _backButton;
        [SerializeField] private UnityEngine.UI.InputField _shipNameInputField;
        [SerializeField] private GameObject _shipsButton;
        [SerializeField] private AudioClip _installSound;

		[SerializeField] private float _cameraZoomMin = 3;
		[SerializeField] private float _cameraZoomMax = 25;
		[SerializeField] private float _cameraMargins = 0.1f;
		[SerializeField] private CameraController _camera;
		[SerializeField] private RectTransform _cameraFocusDefault;
		[SerializeField] private RectTransform _cameraFocusCenter;
		[SerializeField] private UnityEvent _overviewModeEnabled;
		[SerializeField] private UnityEvent _overviewModeDisabled;

		private string _shipInitialName;
		private bool _overviewMode;
        private Rect _workArea;

        // Presentation only: retain all existing screen-to-world paths and zoom targets.
        public void SetHolographicWorkArea(Rect normalized)
        {
            if (normalized.width < .2f || normalized.height < .3f || normalized == _workArea)
                return;
            _workArea = normalized;
            if (!_overviewMode && _cameraFocusDefault)
            {
                _cameraFocusDefault.anchorMin = _cameraFocusDefault.anchorMax = normalized.center;
                if (_shipView && _shipEditor?.Ship != null) ZoomToShip();
            }
        }
		private bool _areaFillMode;
		private bool _areaDragging;
		private bool _hasAreaComponent;
		private ComponentInfo _areaComponent;
		private ShipElementType _areaElement;
		private Vector2Int _areaStart;
		private Vector2Int _areaEnd;
		private NavigationPanel _navigationPanel;
		private UnityEngine.UI.Button _paintButton;
		private UnityEngine.UI.Button _restoreArtworkButton;
		private GameObject _artworkToolbar;

		public int CurrentShipId => _shipEditor?.Ship?.Model?.OriginalShip?.Id.Value ?? 0;
		public GameDatabase.DataModel.UiSettings UiSettings => _database?.UiSettings;
		public Sprite OriginalShipSprite
		{
			get
			{
				if (_shipEditor?.Ship == null) return null;
				var sprite = _resourceLocator.GetSprite(_shipEditor.Ship.Model.ModelImage);
				if (sprite != null) return sprite;
				return _resourceLocator.GetSprite(_shipEditor.Ship.Model.OriginalShip.IconImage);
			}
		}
		public Sprite CurrentShipSprite
		{
			get
			{
				if (_shipEditor == null || _shipEditor.Ship == null)
					return null;
				var fallback = OriginalShipSprite;
				return PlayerShipTextureOverrides.Get(CurrentShipId, fallback);
			}
		}

		private void OnEnable()
		{
			_commandList.DataChanged += OnUndoListChanged;
			_shipEditor.Events.ShipChanged += OnShipChanged;
			_shipEditor.Events.SatelliteChanged += OnSatelliteChanged;
			_shipEditor.Events.ComponentAdded += OnComponentAdded;
			_shipEditor.Events.ComponentRemoved += OnComponentRemoved;
			_shipEditor.Events.ComponentModified += OnComponentModified;
			_shipEditor.Events.MultipleComponentsChanged += OnMultipleComponentsChanged;
		}

		private void OnDisable()
		{
			_commandList.DataChanged -= OnUndoListChanged;
			_shipEditor.Events.ShipChanged -= OnShipChanged;
			_shipEditor.Events.SatelliteChanged -= OnSatelliteChanged;
			_shipEditor.Events.ComponentAdded -= OnComponentAdded;
			_shipEditor.Events.ComponentRemoved -= OnComponentRemoved;
			_shipEditor.Events.ComponentModified -= OnComponentModified;
			_shipEditor.Events.MultipleComponentsChanged -= OnMultipleComponentsChanged;
		}

		private IEnumerator Start()
        {
            _shipsButton.SetActive(_shipEditor.Inventory.Ships.Any());
            _shipNameInputField.interactable = _shipEditor.IsShipNameEditable;
            _componentPanel.AreaFillRequested += ToggleAreaFill;
            HookNavigationPanel();
            UpdateBackButton();
			EnsureArtworkButtons();

            yield return new WaitForEndOfFrame();

			OnShipChanged(_shipEditor.Ship);
			OnSatelliteChanged(SatelliteLocation.Left);
			OnSatelliteChanged(SatelliteLocation.Right);
			OpenComponentList();
			ZoomToShip();
        }

		public void OpenShipList() => ShowPanel(PanelType.ShipList);

		public void BackButtonPressed()
		{
			if (_areaFillMode)
			{
				SetAreaFillMode(false);
				return;
			}

			if (!_componentListPanel.Visible)
				ShowPanel(PanelType.ComponentList);
			else
				_componentListPanel.GoBack();
		}

		public void OpenComponentList()
		{
			ShowPanel(PanelType.ComponentList);
			_componentListPanel.ShowAll();
		}

        public void OpenBuildList()
        {
            ShowPanel(PanelType.BuildList);
        }

        public void OpenComponentPanel(ComponentInfo component)
		{
			_areaComponent = component;
			_hasAreaComponent = true;
			_componentPanel.SetInventoryComponent(component);
			_componentPanel.SetAreaFillActive(_areaFillMode);
			ShowPanel(PanelType.Component);
		}

		public void OpenEditComponentPanel(IComponentModel component)
		{
			_areaComponent = component.Info;
			_hasAreaComponent = true;
			_componentPanel.SetInstalledComponent(component);
			_componentPanel.SetAreaFillActive(_areaFillMode);
			ShowPanel(PanelType.Component);
		}

		public void OpenLeftSatellitePanel() => OpenSatellitePanel(SatelliteLocation.Left);
		public void OpenRightSatellitePanel() => OpenSatellitePanel(SatelliteLocation.Right);

		public void OpenSatellitePanel(SatelliteLocation satelliteLocation)
		{
			_satelliteListPanel.Location = satelliteLocation;
			ShowPanel(PanelType.SatelliteList);
		}

		public void ShowPlacement(DraggableComponent.Content item, Vector2 position)
		{
			_shipView.ShowSelection(position, item);
		}

		public void DropComponent(DraggableComponent.Content item, Vector2 position)
		{
			_shipView.ClearSelection();

			if (!_commandList.TryExecute(CreateInstallCommand(ShipElementType.Ship, item, position)))
				if (!_commandList.TryExecute(CreateInstallCommand(ShipElementType.SatelliteL, item, position)))
					if (!_commandList.TryExecute(CreateInstallCommand(ShipElementType.SatelliteR, item, position)))
						return;
		}

		public void Undo()
		{
			_commandList.Undo();
		}

		public void Exit()
		{
			if (_areaFillMode)
			{
				SetAreaFillMode(false);
				return;
			}

			if (_overviewMode)
			{
				SetOverviewMode(false);
				return;
			}

            _shipEditor.SaveShip();
			_closeEditorTrigger?.Fire();
		}

		public void OpenPaintCustomization() => OpenTextureCustomization();

		public void RestoreCustomArtwork()
		{
			if (_shipEditor?.Ship == null) return;
			PlayerShipTextureOverrides.Restore(CurrentShipId, OriginalShipSprite);
			RefreshShipArtwork();
		}

		public void RefreshShipArtwork()
		{
			if (_shipEditor?.Ship == null) return;
			var fallback = OriginalShipSprite;
			var sprite = PlayerShipTextureOverrides.Get(CurrentShipId, fallback);
			var imageScaleMultiplier = CurrentShipId == 94009 ? 0.085f : 1f;
			_shipView.InitializeShip(_shipEditor.Layout(ShipElementType.Ship), sprite, imageScaleMultiplier);
		}

		public void OnUndoListChanged()
		{
			_undoButton.interactable = !_commandList.IsEmpty;
		}

		public void RemoveAll()
		{
			if (_shipEditor.InstalledComponents.Any(item => !item.Locked))
				_guiManager.ShowConfirmationDialog(_localization.GetString("$RemoveAllConfirmation"), RemoveAllCompoents);
		}

		public void OnClick(Vector2 position)
		{
			if (_overviewMode || _areaFillMode) return;

			if (TrySelectComponent(position, out var component))
				OpenEditComponentPanel(component);
		}

		public void OnMove(Vector2 offset)
		{
			if (_areaFillMode) return;
			var cameraPosition = _camera.Position - offset;
            var shipPosition = _shipView.Position;
            var boundingRect = GetShipBoundingRect();
            var position = RotationHelpers.Transform(cameraPosition - shipPosition, -_camera.Rotation);
            position.x = Mathf.Clamp(position.x, -boundingRect.x/2, boundingRect.x/2);
            position.y = Mathf.Clamp(position.y, -boundingRect.y/2, boundingRect.y/2);
            _camera.Position = RotationHelpers.Transform(position, _camera.Rotation) + shipPosition;
		}

		public void OnDrag(PointerEventData eventData)
		{
			if (_overviewMode || _areaFillMode) return;

			var position = Camera.main.ScreenToWorldPoint(eventData.pressPosition);
			if (!TrySelectComponent(position, out var component)) return;
			if (component.Locked) return;

			var command = new RemoveComponentCommand(_shipEditor, component);
			if (_commandList.TryExecute(command))
				_draggableComponent.Initialize(new DraggableComponent.Content(component.Info, component.KeyBinding, component.Behaviour, component.PersistedBarrelId, component.Rotation), eventData);
		}

		public void OnZoom(float zoom)
		{
			var standardMax = _cameraZoomMax * _shipView.Scale;
            var cameraZoomMax = _overviewMode ? GetBestCameraZoom() :
                (_workArea.width > 0 ? Mathf.Max(standardMax, GetBestCameraZoom()) : standardMax);
			_camera.OrthographicSize = Mathf.Clamp(_camera.OrthographicSize * zoom, _cameraZoomMin * _shipView.Scale, cameraZoomMax);
		}

		public void OnNameChanged(string name)
		{
			_shipEditor.ShipName = name != _shipInitialName ? name : null;
		}

		public void SetOverviewMode(bool enabled)
		{
			if (_overviewMode == enabled) return;
			if (enabled && _areaFillMode)
				SetAreaFillMode(false);
			_overviewMode = enabled;

			if (!_overviewMode && _workArea.width > 0 && _cameraFocusDefault)
                _cameraFocusDefault.anchorMin = _cameraFocusDefault.anchorMax = _workArea.center;
            _camera.Focus = _overviewMode ? _cameraFocusCenter : _cameraFocusDefault;
            _camera.Position = _shipView.transform.localPosition;
            ZoomToShip();

			if (_overviewMode)
				_overviewModeEnabled?.Invoke();
			else
				_overviewModeDisabled?.Invoke();
		}

        private void UpdateBackButton()
        {
            if (!_componentListPanel.Visible)
                _backButton.interactable = true;
        }

		private void HookNavigationPanel()
		{
			if (_navigationPanel != null)
				return;

			_navigationPanel = FindObjectOfType<NavigationPanel>();
			if (_navigationPanel == null)
				return;

			_navigationPanel.PointerPressed += OnAreaPointerPressed;
			_navigationPanel.PointerDragged += OnAreaPointerDragged;
			_navigationPanel.PointerReleased += OnAreaPointerReleased;
		}

		private void OnDestroy()
		{
			_componentPanel.AreaFillRequested -= ToggleAreaFill;
			if (_navigationPanel == null)
				return;

			_navigationPanel.PointerPressed -= OnAreaPointerPressed;
			_navigationPanel.PointerDragged -= OnAreaPointerDragged;
			_navigationPanel.PointerReleased -= OnAreaPointerReleased;
		}

		private void ToggleAreaFill()
		{
			if (_hasAreaComponent)
				SetAreaFillMode(!_areaFillMode);
		}

		private void SetAreaFillMode(bool enabled)
		{
			_areaFillMode = enabled && _hasAreaComponent;
			_areaDragging = false;
			if (_navigationPanel != null)
				_navigationPanel.PanAndZoomEnabled = !_areaFillMode;

			_shipView.ClearSelection();
			_componentPanel.SetAreaFillActive(_areaFillMode);
		}

		private void OnAreaPointerPressed(PointerEventData eventData)
		{
			if (!_areaFillMode || !_hasAreaComponent)
				return;

			var world = (Vector2)Camera.main.ScreenToWorldPoint(eventData.position);
			if (!TryGetLayoutCell(world, out _areaElement, out _areaStart))
				return;

			_areaEnd = _areaStart;
			_areaDragging = true;
			var settings = _componentPanel.PlacementSettings;
			_shipView.ShowAreaSelection(_areaElement, _areaStart, _areaEnd, _areaComponent.Data, settings.Rotation);
		}

		private void OnAreaPointerDragged(PointerEventData eventData)
		{
			if (_areaFillMode && _areaDragging)
				UpdateAreaEnd(eventData.position);
		}

		private void OnAreaPointerReleased(PointerEventData eventData)
		{
			if (!_areaFillMode || !_areaDragging)
				return;

			UpdateAreaEnd(eventData.position);
			_areaDragging = false;
			_shipView.ClearSelection();
			_commandList.TryExecute(new InstallAreaCommand(_shipEditor, _areaElement, _areaStart, _areaEnd,
				_areaComponent, _componentPanel.PlacementSettings));
			SetAreaFillMode(false);
		}

		private void UpdateAreaEnd(Vector2 screenPosition)
		{
			var world = (Vector2)Camera.main.ScreenToWorldPoint(screenPosition);
			var cell = _shipView.WorldToCell(world, _areaElement, 1);
			var layout = _shipEditor.Layout(_areaElement);
			if (layout == null)
				return;

			cell.x = Mathf.Clamp(cell.x, layout.Rect.xMin, layout.Rect.xMax);
			cell.y = Mathf.Clamp(cell.y, layout.Rect.yMin, layout.Rect.yMax);
			_areaEnd = cell;
			var settings = _componentPanel.PlacementSettings;
			_shipView.ShowAreaSelection(_areaElement, _areaStart, _areaEnd, _areaComponent.Data, settings.Rotation);
		}

		private bool TryGetLayoutCell(Vector2 world, out ShipElementType element, out Vector2Int cell)
		{
			if (TryGetLayoutCell(world, ShipElementType.Ship, out cell)) { element = ShipElementType.Ship; return true; }
			if (TryGetLayoutCell(world, ShipElementType.SatelliteL, out cell)) { element = ShipElementType.SatelliteL; return true; }
			if (TryGetLayoutCell(world, ShipElementType.SatelliteR, out cell)) { element = ShipElementType.SatelliteR; return true; }

			element = ShipElementType.Ship;
			cell = default;
			return false;
		}

		private bool TryGetLayoutCell(Vector2 world, ShipElementType element, out Vector2Int cell)
		{
			var layout = _shipEditor.Layout(element);
			if (layout == null)
			{
				cell = default;
				return false;
			}

			cell = _shipView.WorldToCell(world, element, 1);
			return layout.Rect.IsInsideRect(cell.x, cell.y);
		}

        private void RemoveAllCompoents()
		{
			_shipEditor.RemoveAllComponents();

			if (_componentPanel.Visible || _satelliteListPanel.Visible)
				ShowPanel(PanelType.ComponentList);
		}

		private void ShowPanel(PanelType panel)
		{
			if (panel != PanelType.Component && _areaFillMode)
				SetAreaFillMode(false);

			_shipListPanel.Visible = panel == PanelType.ShipList;
			_satelliteListPanel.Visible = panel == PanelType.SatelliteList;
			_componentListPanel.Visible = panel == PanelType.ComponentList;
			_componentPanel.Visible = panel == PanelType.Component;
            _buildsPanel.Visible = panel == PanelType.BuildList;
            UpdateBackButton();
		}

		private void OpenTextureCustomization()
		{
			if (_shipEditor?.Ship == null || CurrentShipSprite == null)
				return;
			if (!PlayerShipTextureOverrides.HasConsent)
			{
				ShipTextureDisclaimerPanel.Open(this, () =>
				{
					PlayerShipTextureOverrides.HasConsent = true;
					ShipTextureCustomizationPanel.Open(this);
				});
				return;
			}

			ShipTextureCustomizationPanel.Open(this);
		}

		private void EnsureArtworkButtons()
		{
			if (_shipEditor?.Ship == null || _paintButton != null)
				return;

			// The serialized _editorWindow is an animated child which can be
			// hidden while the build/component panels are switched.  Put the
			// toolbar on the ShipEditorWindow root so it is always visible and
			// remains above the normal panel hierarchy.
			var parent = transform as RectTransform;
			if (parent == null) return;

			_artworkToolbar = new GameObject("ArtworkToolbar", typeof(RectTransform), typeof(UnityEngine.UI.Image));
			_artworkToolbar.transform.SetParent(parent, false);
			_artworkToolbar.transform.SetAsLastSibling();
			var toolbarRect = (RectTransform)_artworkToolbar.transform;
			toolbarRect.anchorMin = new Vector2(0.5f, 0f);
			toolbarRect.anchorMax = new Vector2(0.5f, 0f);
			toolbarRect.pivot = new Vector2(0.5f, 0f);
			toolbarRect.anchoredPosition = new Vector2(0f, 18f);
			toolbarRect.sizeDelta = new Vector2(302f, 64f);
			var toolbarColor = (Color)_database.UiSettings.BackgroundDark;
			toolbarColor.a = 0.92f;
			_artworkToolbar.GetComponent<UnityEngine.UI.Image>().color = toolbarColor;

			_paintButton = CreateArtworkButton(_artworkToolbar.transform, "涂装", OpenPaintCustomization, 0);
			_restoreArtworkButton = CreateArtworkButton(_artworkToolbar.transform, "还原贴图", RestoreCustomArtwork, 1);
		}

		private UnityEngine.UI.Button CreateArtworkButton(Transform parent, string text,
			UnityEngine.Events.UnityAction action, int index)
		{
			var buttonObject = new GameObject("Artwork" + index, typeof(RectTransform),
				typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
			buttonObject.transform.SetParent(parent, false);
			buttonObject.name = "Artwork" + index;
			var button = buttonObject.GetComponent<UnityEngine.UI.Button>();
			button.onClick.AddListener(action);
			buttonObject.GetComponent<UnityEngine.UI.Image>().color = _database.UiSettings.ButtonColor;
			var rect = (RectTransform)buttonObject.transform;
			rect.anchorMin = new Vector2(0f, 0.5f);
			rect.anchorMax = new Vector2(0f, 0.5f);
			rect.pivot = new Vector2(0f, 0.5f);
			rect.anchoredPosition = new Vector2(8f + index * 148f, 0f);
			rect.sizeDelta = new Vector2(136f, 48f);

			var labelObject = new GameObject("Label", typeof(RectTransform), typeof(UnityEngine.UI.Text));
			labelObject.transform.SetParent(buttonObject.transform, false);
			var label = labelObject.GetComponent<UnityEngine.UI.Text>();
			label.text = text;
			label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			label.fontSize = 20;
			label.alignment = TextAnchor.MiddleCenter;
			label.color = _database.UiSettings.ButtonTextColor;
			var labelRect = (RectTransform)labelObject.transform;
			labelRect.anchorMin = Vector2.zero;
			labelRect.anchorMax = Vector2.one;
			labelRect.offsetMin = Vector2.zero;
			labelRect.offsetMax = Vector2.zero;
			return button;
		}

        // The database constructor supplies a literal ShipBuild_<id>, not a $ key.
        // Never reinterpret editable text, save names, external hull replacements,
        // named presets, or IDs that are not on this list of verified stock pairs.
        private static string StockPreviewLabel(bool editable, string current, string language,
            int build, int hull, string catalogKey)
        {
            if (editable || !string.Equals(language, "Chinese", System.StringComparison.OrdinalIgnoreCase)
                || current != "ShipBuild_" + build.ToString(System.Globalization.CultureInfo.InvariantCulture))
                return current;
            return (build, hull, catalogKey) switch
            {
                (411, 160, "$EmptyDream") => catalogKey,
                (417, 166, "水滴") => catalogKey,
                (418, 167, "观众") => catalogKey,
                (94009, 94009, "$WanNianFengXue") => "$SHIPBUILD_94009",
                (11010, 11010, "$EdgeDrone") => catalogKey,
                (11011, 11011, "$EdgePredatorDrone") => catalogKey,
                (11012, 11012, "$EdgeDefenseDrone") => catalogKey,
                (11024, 11024, "$EdgeCentralProcessor") => catalogKey,
                (412, 161, "$StarshipEarthFrigate") => catalogKey,
                (413, 162, "$StarshipEarthDestroyer") => catalogKey,
                (414, 163, "$StarshipEarthCruiser") => catalogKey,
                (415, 164, "$StarshipEarthBattleship") => catalogKey,
                (416, 165, "$StarshipEarthFlagship") => catalogKey,
                (11001, 11001, "$SingerCruiser") => catalogKey,
                (11002, 11002, "$SingerBattleship") => catalogKey,
                (11003, 11003, "$SingerFlagship") => catalogKey,
                (11004, 11004, "$SingerTitan") => catalogKey,
                (11009, 11009, "$SingerStarbase") => catalogKey,
                (11020, 11020, "$EdgeStack") => catalogKey,
                (11021, 11021, "$EdgeRecursive") => catalogKey,
                (11022, 11022, "$EdgeTerminateProcess") => catalogKey,
                (11023, 11023, "$EdgeHighestPrivilege") => catalogKey,
                (11030, 11030, "$ReturnerPi") => catalogKey,
                (11031, 11031, "$ReturnerLaw") => catalogKey,
                (11032, 11032, "$ReturnerDeath") => catalogKey,
                (11033, 11033, "$ReturnerOrder") => catalogKey,
                (94008, 94008, "$Xinghuan") => catalogKey,
                (114514, 114514, "$TrisolarisFlagship") => catalogKey,
                (1145140, 1145140, "$TrisolarisTitan") => catalogKey,
                (1145141, 1145141, "$TrisolarisBattleship") => catalogKey,
                (1145142, 1145142, "$TrisolarisCruiser") => catalogKey,
                (1145148, 1145148, "$SophonLauncher") => catalogKey,
                (1145149, 1145149, "$TrisolaranStarbase") => catalogKey,
                (1145170, 11050, "$FourSpaceSection") => catalogKey,
                (1145171, 11051, "$FourSpaceOrthogonal") => catalogKey,
                (1145172, 11052, "$FourSpacePrism") => catalogKey,
                (1145173, 11053, "$FourSpaceHypercube") => catalogKey,
                (1145174, 11054, "$FourSpaceFold") => catalogKey,
                (1145175, 11034, "$ReturnerZero") => catalogKey,
                _ => current
            };
        }

		private void OnShipChanged(IShip ship)
		{
            if (!_shipEditor.ShipDataProvider.TryGet(ship, out var data))
                data = _shipEditor.ShipDataProvider.Default;

			// External mods commonly provide their hull through the runtime database
			// image table. Even when ShipDataProvider reports a custom image, retain
			// that resolved sprite as the paint mask instead of suppressing it.
			var fallback = OriginalShipSprite;
			var shipId = ship.Model.OriginalShip.Id.Value;
			var sprite = PlayerShipTextureOverrides.Get(shipId, fallback);

			var imageScaleMultiplier = shipId == 94009 ? 0.085f : 1f;
            _shipView.InitializeShip(_shipEditor.Layout(ShipElementType.Ship), sprite, imageScaleMultiplier);
            var labelKey = _shipEditor.ShipName;
            if (ship is EditorModeShip stock)
                labelKey = StockPreviewLabel(_shipEditor.IsShipNameEditable, labelKey, _localization.Language,
                    stock.BuildId, shipId, ship.Model.OriginalShip.Name);
            _shipInitialName = _localization.GetString(labelKey);
			_shipNameInputField.text = _shipInitialName;

            _shipView.Position = data.Position;
            _shipView.Rotation = data.Rotation;
            _shipView.Scale = data.Size > 0 ? data.Size / ship.Model.Layout.Size : 1.0f;

            _commandList.Clear();
			_camera.Position = data.Position;
			_camera.Rotation = data.Rotation;
			ZoomToShip();
			EnsureArtworkButtons();
            var notice = FormerBayNotice.Take(_shipEditor, key => _localization.GetString(key));
            if (!string.IsNullOrEmpty(notice)) _guiManager.ShowMessage(notice);
		}

		private void ZoomToShip()
		{
			var cameraZoom = GetBestCameraZoom();
			var standardMax = _cameraZoomMax * _shipView.Scale;
            var cameraZoomMax = _overviewMode ? cameraZoom :
                (_workArea.width > 0 ? Mathf.Max(standardMax, cameraZoom) : standardMax);
			_camera.OrthographicSize = Mathf.Clamp(cameraZoom, _cameraZoomMin * _shipView.Scale, cameraZoomMax);
		}

		private float GetBestCameraZoom()
		{
            var boundingRect = GetShipBoundingRect();
            var zoom = !_overviewMode && _workArea.width > 0
                ? Mathf.Max(boundingRect.y / _workArea.height, boundingRect.x / (_workArea.width * _camera.Aspect)) / 2
                : Mathf.Max(boundingRect.y, boundingRect.x / _camera.AspectFromFocus) / 2;
			return zoom + zoom * _cameraMargins;
		}

        private Vector2 GetShipBoundingRect()
        {
            var scale = _shipView.Scale;
            return RotationHelpers.BoundingRect(_shipView.Width * scale, _shipView.Height * scale, _shipView.Rotation - _camera.Rotation);
        }

        private void OnComponentAdded(IComponentModel component)
		{
			_shipView.AddComponent(component);
			_soundPlayer.Play(_installSound);
		}

		private void OnComponentRemoved(IComponentModel component)
		{
			_shipView.RemoveComponent(component);
		}

		private void OnComponentModified(IComponentModel component)
		{
			_shipView.UpdateComponent(component);
		}

		private void OnSatelliteChanged(SatelliteLocation location)
		{
			var layout = _shipEditor.Layout(location);
			if (layout == null)
				_shipView.RemoveSatellite(location);
			else
			{
				var satellite = _shipEditor.Satellite(location);
				var imageScale = satellite.Id.Value == 950 || satellite.Id.Value == 951 ? 0.45f : 1f;
				_shipView.InitializeSatellite(location, layout, _resourceLocator.GetSprite(satellite.ModelImage), imageScale);
			}

			_commandList.Clear(location.ToShipElement());
		}

		private void OnMultipleComponentsChanged()
		{
			_shipView.ReloadAllComponents(ShipElementType.Ship);
			_shipView.ReloadAllComponents(ShipElementType.SatelliteL);
			_shipView.ReloadAllComponents(ShipElementType.SatelliteR);
			_commandList.Clear();
		}

		private bool TrySelectComponent(Vector2 position, out IComponentModel component)
		{
			return TrySelectComponent(position, ShipElementType.Ship, out component) ||
				TrySelectComponent(position, ShipElementType.SatelliteL, out component) ||
				TrySelectComponent(position, ShipElementType.SatelliteR, out component);
		}

		private bool TrySelectComponent(Vector2 position, ShipElementType elementType, out IComponentModel component)
		{
			var layout = _shipEditor.Layout(elementType);
			if (layout == null)
			{
				component = null;
				return false;
			}

			var cell = _shipView.WorldToCell(position, elementType, 1);
			return layout.TryGetComponentAt(cell.x, cell.y, out component);
		}

		private ICommand CreateInstallCommand(ShipElementType shipElementType, DraggableComponent.Content item, Vector2 position)
		{
			var size = item.Component.Data.IsDisassembler ? 1 : item.Layout.Size;
			var cell = _shipView.WorldToCell(position, shipElementType, size);
			var settings = new ComponentSettings(item.KeyBinding, item.Behaviour, false, item.PersistedBarrelId, item.Rotation);
			return new InstallComponentCommand(_shipEditor, shipElementType, cell, item.Component, settings);
		}
	}
}
