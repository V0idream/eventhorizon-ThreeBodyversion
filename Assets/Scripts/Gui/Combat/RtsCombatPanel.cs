using System;
using System.Collections.Generic;
using System.Linq;
using Combat.Ai;
using Combat.Component.Ship;
using Combat.Component.Systems.Devices;
using Combat.Factory;
using Combat.Manager;
using Combat.Scene;
using Combat.Unit;
using GameDatabase;
using GameDatabase.Model;
using Services.Localization;
using Services.Resources;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Zenject;
using InputMouse = UnityEngine.InputSystem.Mouse;

namespace Gui.Combat
{
    public sealed partial class RtsCombatPanel : MonoBehaviour, IInitializable
    {
        [Inject] private readonly RtsBattle _battle;
        [Inject] private readonly IScene _scene;
        [Inject] private readonly CombatManager _manager;
        [Inject] private readonly ShipControlsPanel _legacyControls;
        [Inject] private readonly RadarPanel _radar;
        [Inject] private readonly IResourceLocator _resources;
        [Inject] private readonly IDatabase _database;
        [Inject] private readonly ILocalization _localization;
        private UnityEngine.Camera _camera;
        private Canvas _canvas;
        private RectTransform _safe, _bar, _skills;
        private Text _title, _targetText, _autoTargetText, _autoSkillText;
        private Button _autoTargetButton, _autoSkillsButton, _holdButton, _nextButton;
        private Font _font;
        private IShip _selected;
        private readonly List<IShip> _ships = new();
        private readonly List<SkillSlot> _slots = new();
        private readonly List<RaycastResult> _hits = new();
        private readonly RtsPointerGesture _gesture = new();
        private RtsOverlay _overlay;
        private float _scanTime, _pinchDistance;
        private Vector2 _pinchMid;
        private bool _pinching, _waitForRelease, _initialCenter;
        private int _primaryFinger = -1;
        private readonly HashSet<RtsSkillPointer> _pressedSkills = new();

        public void Initialize()
        {
            _camera = FindFirstObjectByType<global::Combat.Camera.CombatCamera>()?.GetComponent<UnityEngine.Camera>();
            if (!_battle.Enabled || _camera == null) { enabled = false; return; }
            _legacyControls.gameObject.SetActive(false);
            _radar.gameObject.SetActive(false);
            _font = Resources.Load<Font>("UI/Fonts/NotoSansCJKsc-Regular");
            BuildUi();
            _camera.orthographicSize = Mathf.Clamp(40, 8, MaxZoom);
        }

        public static float OverviewZoom(float width, float height, float aspect) =>
            Mathf.Max(60, Mathf.Max(height, width / Mathf.Max(0.5f, aspect)) * 0.75f);
        private float MaxZoom => OverviewZoom(_scene.Settings.AreaWidth, _scene.Settings.AreaHeight, _camera.aspect);

        private void Update()
        {
            if (_canvas == null) return;
            var safe = Screen.safeArea;
            _safe.anchorMin = new Vector2(safe.xMin / Screen.width, safe.yMin / Screen.height);
            _safe.anchorMax = new Vector2(safe.xMax / Screen.width, safe.yMax / Screen.height);
            bool paused = _manager.IsGamePaused || Time.timeScale <= 0;
            _bar.gameObject.SetActive(!paused);
            _overlay.gameObject.SetActive(!paused);
            if (paused)
            {
                CancelPointers();
                return;
            }
            _legacyControls.gameObject.SetActive(false);
            _scanTime -= Time.unscaledDeltaTime;
            if (_scanTime <= 0)
            {
                _scanTime = 0.25f; _ships.Clear(); _battle.Prune();
                lock (_scene.Ships.LockObject)
                    foreach (var ship in _scene.Ships.Items)
                        if (_battle.Get(ship) != null) _ships.Add(ship);
                PruneSelection();
                RefreshLabels();
            }
            if (!_initialCenter && _selected.IsActive())
            {
                CenterSelected(); _initialCenter = true;
            }
            ReadPointers();
            RefreshSkills();
            _overlay.Selection = _selection;
            _overlay.Refresh(_selected, _battle.Get(_selected)?.Read(), _camera);
        }

        private void BuildUi()
        {
            var go = new GameObject("RTS Command Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            _canvas = go.GetComponent<Canvas>(); _canvas.renderMode = RenderMode.ScreenSpaceOverlay; _canvas.sortingOrder = 110;
            var scaler = go.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 900); scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1;
            _safe = Rect("Safe area", go.transform); Stretch(_safe);
            var overlay = Rect("Selection and orders", _safe); Stretch(overlay);
            _overlay = overlay.gameObject.AddComponent<RtsOverlay>(); _overlay.raycastTarget = false;
            _bar = Rect("RTS Orders", _safe); _bar.anchorMin = new Vector2(0.15f, 0); _bar.anchorMax = new Vector2(0.73f, 0);
            _bar.pivot = new Vector2(0.5f, 0); _bar.anchoredPosition = new Vector2(0, 16); _bar.sizeDelta = new Vector2(0, 216);
            Panel(_bar, new Color(0.025f, 0.05f, 0.10f, 0.96f));
            _title = Label("Ship", _bar, 26, TextAnchor.MiddleLeft);
            Place(_title.rectTransform, 18, -8, 520, 38);
            _targetText = Label("Order", _bar, 20, TextAnchor.MiddleRight);
            _targetText.rectTransform.anchorMin = new Vector2(0.52f, 1); _targetText.rectTransform.anchorMax = Vector2.one;
            _targetText.rectTransform.pivot = Vector2.one; _targetText.rectTransform.offsetMin = new Vector2(0, -48); _targetText.rectTransform.offsetMax = new Vector2(-18, -8);
            var row = Rect("Commands", _bar); row.anchorMin = new Vector2(0, 1); row.anchorMax = Vector2.one;
            row.pivot = new Vector2(0.5f, 1); row.offsetMin = new Vector2(14, -103); row.offsetMax = new Vector2(-14, -51);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>(); layout.spacing = 8;
            layout.childControlWidth = layout.childControlHeight = true; layout.childForceExpandWidth = true;
            _nextButton = Button("切换舰船", row, () => CycleShip());
            _holdButton = Button("停止 / 驻守", row, () => { foreach (var ship in _selection) _battle.Get(ship)?.Hold(); });
            _autoTargetButton = Button("自动锁敌：开", row, () =>
            {
                var c = _battle.Get(_selected); if (c != null) { bool value = !c.Read().AutoTarget; foreach (var ship in _selection) _battle.Get(ship)?.SetAutoTarget(value); } RefreshLabels();
            });
            _autoTargetText = _autoTargetButton.GetComponentInChildren<Text>();
            _autoSkillsButton = Button("自动技能：开", row, () =>
            {
                var c = _battle.Get(_selected); if (c != null) { bool value = !c.Read().AutoSkills; foreach (var ship in _selection) _battle.Get(ship)?.SetAutoSkills(value); }
                Focus(_selected); RefreshSkills();
            });
            _autoSkillText = _autoSkillsButton.GetComponentInChildren<Text>();
            Button("定位选中舰", row, CenterSelected);

            var viewport = Rect("Skills viewport", _bar); viewport.anchorMin = Vector2.zero; viewport.anchorMax = new Vector2(1, 0);
            viewport.pivot = Vector2.zero; viewport.offsetMin = new Vector2(14, 35); viewport.offsetMax = new Vector2(-14, 105);
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = viewport.gameObject.AddComponent<ScrollRect>(); scroll.horizontal = true; scroll.vertical = false;
            scroll.movementType = ScrollRect.MovementType.Clamped; scroll.viewport = viewport;
            _skills = Rect("Installed skills", viewport); _skills.anchorMin = _skills.anchorMax = new Vector2(0, 0.5f);
            _skills.pivot = new Vector2(0, 0.5f); _skills.sizeDelta = new Vector2(0, 68); scroll.content = _skills;
            var skillsLayout = _skills.gameObject.AddComponent<HorizontalLayoutGroup>(); skillsLayout.spacing = 8;
            skillsLayout.childControlWidth = skillsLayout.childControlHeight = true; skillsLayout.childForceExpandWidth = false;
            var fitter = _skills.gameObject.AddComponent<ContentSizeFitter>(); fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            var hint = Label("Gesture help", _bar, 18, TextAnchor.MiddleCenter);
            hint.text = "多选 / 框选组队 · 长按编队保存、轻点召回 · 拖动画面 · 双指缩放";
            hint.rectTransform.anchorMin = Vector2.zero; hint.rectTransform.anchorMax = new Vector2(1, 0);
            hint.rectTransform.pivot = Vector2.zero; hint.rectTransform.offsetMin = new Vector2(8, 3); hint.rectTransform.offsetMax = new Vector2(-8, 32);
            BuildFleetCommands();
        }

        private void Focus(IShip ship)
        {
            ReleaseSkills(); _selected = ship;
            foreach (Transform child in _skills) Destroy(child.gameObject);
            _slots.Clear();
            if (ship.IsActive())
                for (int i = 0; i < ship.Systems.All.Count; i++)
                {
                    var system = ship.Systems.All[i];
                    if (!RtsShipController.IsSkill(system)) continue;
                    int index = i;
                    var button = Button("装置", _skills, null);
                    if (system is FourSpaceClosureDevice || system is SingerSpatialRingDevice) button.transform.SetAsFirstSibling();
                    var element = button.gameObject.AddComponent<LayoutElement>(); element.preferredWidth = 178;
                    var text = button.GetComponentInChildren<Text>(); text.fontSize = 19;
                    text.rectTransform.offsetMin = new Vector2(56, 4); text.rectTransform.offsetMax = new Vector2(-4, -4);
                    var icon = Rect("Device icon", button.transform).gameObject.AddComponent<Image>();
                    icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0, 0.5f);
                    icon.rectTransform.pivot = new Vector2(0, 0.5f); icon.rectTransform.anchoredPosition = new Vector2(6, 0); icon.rectTransform.sizeDelta = new Vector2(48, 48);
                    icon.sprite = _resources.GetSprite(system.ControlButtonIcon); icon.preserveAspect = true; icon.raycastTarget = false;
                    var pointer = button.gameObject.AddComponent<RtsSkillPointer>();
                    pointer.Press = () => { SkillPress(ship, index, true); _pressedSkills.Add(pointer); };
                    pointer.Release = () => { SkillPress(ship, index, false); _pressedSkills.Remove(pointer); };
                    var slot = new SkillSlot { Ship = ship, Index = i, Button = button, Text = text, Name = SkillName(ship, i) };
                if (system is FourSpaceClosureDevice)
                {
                    // The icon remains clickable. No transient strings, no new text over the art.
                    text.text = slot.Name;
                    var veil = Rect("Closure cooldown", icon.transform);
                    Stretch(veil);
                    var radial = veil.gameObject.AddComponent<Image>();
                    radial.sprite = icon.sprite;
                    radial.type = Image.Type.Filled;
                    radial.fillMethod = Image.FillMethod.Radial360;
                    radial.fillOrigin = (int)Image.Origin360.Top;
                    radial.fillClockwise = false;
                    radial.fillAmount = system.Cooldown;
                    radial.preserveAspect = true;
                    radial.color = new Color(.025f, .045f, .095f, .73f);
                    radial.raycastTarget = false;
                    slot.ClosureDial = radial;
                }
                _slots.Add(slot);
                }
            if (_slots.Count == 0)
            {
                var label = Label("No active devices", _skills, 22, TextAnchor.MiddleCenter);
                label.text = "当前舰船无主动装置 · 武器根据锁定目标自动开火";
                label.gameObject.AddComponent<LayoutElement>().preferredWidth = 800;
            }
            _skills.anchoredPosition = Vector2.zero;
            RefreshLabels();
        }

        private string SkillName(IShip ship, int index)
        {
            var system = ship.Systems.All[index];
            var installed = ship.Specification.Devices.FirstOrDefault(d =>
                d.Device.ControlButtonIcon.Equals(system.ControlButtonIcon));
            if (installed != null && installed.ComponentId > 0)
            {
                var component = _database.GetComponent(new ItemId<GameDatabase.DataModel.Component>(installed.ComponentId));
                if (component != null) return _localization.GetString(component.Name);
            }
            return system is IDevice ? "主动装置 " + (index + 1) : "无人机装置";
        }

        private void SkillPress(IShip ship, int index, bool pressed)
        {
            var command = _battle.Get(ship); if (command == null) return;
            var system = ship.Systems.All[index];
            if (system is SingerSpatialRingDevice ring)
            { if (pressed) ring.RequestActivation(); return; }
            if (system is FourSpaceClosureDevice closure)
            { if (pressed) closure.RequestActivation(); return; }
            if (system is SmallUniverseEntranceDevice universe)
            { if (pressed) universe.BeginPress(); else universe.EndPress(); return; }
            if (system is FourSpaceAegisDevice aegis)
            { if (pressed) aegis.RequestToggle(); return; }
            if (system is SophonJammerDevice sophon)
            { if (pressed) sophon.RequestActivation(); return; }
            bool toggle = system is DimensionalAscensionDevice || system is SophonGuidanceDevice ||
                system is SpecialEnergyShieldDevice || system is MirrorSeaFieldDevice;
            if (!toggle || pressed) command.Manual(index, pressed, toggle);
        }

        private void RefreshLabels()
        {
            var command = _battle.Get(_selected); bool active = command != null;
            _holdButton.interactable = _autoTargetButton.interactable = _autoSkillsButton.interactable = active;
            _nextButton.interactable = _ships.Count > 1;
            _title.text = active ? "RTS  /  " + ShipName(_selected) + "   ·   " + _ships.Count + " 艘可指挥" : "RTS  /  等待舰船入场";
            if (!active) { _targetText.text = "选择己方舰船下达指令"; return; }
            var s = command.Read();
            _autoTargetText.text = "自动锁敌：" + (s.AutoTarget ? "开" : "关");
            _autoSkillText.text = "自动技能：" + (s.AutoSkills ? "开" : "关");
            _targetText.text = s.Order == RtsOrder.Move ? "正在前往指定位置" :
                s.Order == RtsOrder.Hold ? "驻守指定位置" : s.Order == RtsOrder.Escort ? "正在护航友舰" :
                s.Order == RtsOrder.AttackMove ? "进攻移动" : s.Target.IsActive() ? "攻击：" + ShipName(s.Target) : "等待目标";
            RefreshFleetMode();
        }
        private string ShipName(IShip ship)
        {
            var model = _database.GetShip(ship.Specification.Info.Id);
            return model != null ? _localization.GetString(model.Name) : "舰船";
        }
        private void RefreshSkills()
        {
            foreach (var slot in _slots)
            {
                var system = slot.Ship.Systems.All[slot.Index];
                if (system is SingerSpatialRingDevice ring)
                {
                    var cue = ring.Guidance;
                    if (slot.LastDeviceCue != (int)cue)
                    {
                        slot.LastDeviceCue = (int)cue;
                        slot.Text.text = slot.Name + "\n" + ShipControlsPanel.RingText(cue);
                        slot.Text.color = ShipControlsPanel.RingColor(cue);
                    }
                    continue;
                }
                if (system is FourSpaceClosureDevice closure)
                {
                    if (slot.ClosureDial) slot.ClosureDial.fillAmount = closure.Cooldown;
                    continue;
                }
                if (system is FourSpaceAegisDevice aegis)
                {
                    if (slot.AegisBar == null) slot.AegisBar = ShipControlsPanel.AegisStrip(slot.Button.transform);
                    ShipControlsPanel.UpdateAegisStrip(slot.AegisBar, aegis);
                    slot.Text.text = slot.Name + "\n" + (aegis.ShieldOpen ? "点击释放" : aegis.Cooldown > .01f ? "正在回充" : "点击展开");
                    continue;
                }
                // Retain pointer-up on cooling devices, so held skills never become stuck.
                slot.Text.text = slot.Name + "\n" + (system.Cooldown > 0.01f ? "冷却中" :
                    !system.CanBeActivated ? "能量不足 / 不可用" : system.Active ? "已激活" : "按住释放");
                slot.Text.color = system.CanBeActivated || system.Active ? Color.white : new Color(0.63f, 0.72f, 0.82f);
            }
        }
        private void CycleShip()
        {
            if (_ships.Count == 0) return;
            Select(_ships[(_ships.IndexOf(_selected) + 1) % _ships.Count]); CenterSelected();
        }
        private void CenterSelected()
        {
            if (!_selected.IsActive()) return;
            var position = _selected is global::Combat.Component.Ship.Ship arriving && arriving.IsArriving
                ? arriving.ArrivalDestination : _selected.Body.WorldPosition();
            SetCamera(position);
        }
        public IShip SelectedShip => _selected;
        public void RadarSelect(IShip ship)
        {
            if (_battle.Get(ship) != null) RosterSelect(ship);
            else IssueAttack(ship);
            RefreshLabels();
        }
        public void RadarCenter() => CenterSelected();
        private void SetCamera(Vector2 position)
        {
            position.x = Mathf.Clamp(position.x, -_scene.Settings.AreaWidth * 0.5f, _scene.Settings.AreaWidth * 0.5f);
            position.y = Mathf.Clamp(position.y, -_scene.Settings.AreaHeight * 0.5f, _scene.Settings.AreaHeight * 0.5f);
            _camera.transform.position = new Vector3(position.x, position.y, _camera.transform.position.z);
        }
        private void Pan(Vector2 delta) => SetCamera((Vector2)_camera.transform.position - delta * (2 * _camera.orthographicSize / Screen.height));
        private void Zoom(float ratio, Vector2 anchor)
        {
            var before = (Vector2)_camera.ScreenToWorldPoint(anchor);
            _camera.orthographicSize = Mathf.Clamp(_camera.orthographicSize * ratio, 5, MaxZoom);
            var after = (Vector2)_camera.ScreenToWorldPoint(anchor);
            SetCamera((Vector2)_camera.transform.position + before - after);
        }

        private void ReadPointers()
        {
            var touch = Touchscreen.current;
            int count = 0; UnityEngine.InputSystem.Controls.TouchControl first = null, second = null;
            if (touch != null)
                foreach (var finger in touch.touches)
                    if (finger.press.isPressed) { if (count == 0) first = finger; else if (count == 1) second = finger; count++; }
            if (count >= 2)
            {
                _gesture.Cancel(); _boxDragging = false; if (_box != null) _box.gameObject.SetActive(false); _waitForRelease = true;
                var a = first.position.ReadValue(); var b = second.position.ReadValue();
                var mid = (a + b) * 0.5f; float distance = Vector2.Distance(a, b);
                if (!_pinching)
                {
                    _pinching = !OverUi(a) && !OverUi(b);
                }
                else
                {
                    Pan(mid - _pinchMid);
                    if (distance > 5 && _pinchDistance > 5) Zoom(_pinchDistance / distance, mid);
                }
                _pinchMid = mid; _pinchDistance = distance; return;
            }
            _pinching = false;
            if (count == 0 && _waitForRelease) { _waitForRelease = false; _primaryFinger = -1; return; }
            if (_waitForRelease) return;
            if (count == 1)
            {
                var p = first.position.ReadValue();
                if (_primaryFinger < 0)
                {
                    _primaryFinger = first.touchId.ReadValue(); GestureBegin(p);
                }
                else GestureDrag(p);
                return;
            }
            if (_primaryFinger >= 0)
            {
                var p = _gesture.Last;
                bool cancelled = false;
                foreach (var finger in touch.touches)
                    if (finger.touchId.ReadValue() == _primaryFinger)
                    { p = finger.position.ReadValue(); cancelled = finger.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Canceled; break; }
                GestureEnd(p, cancelled);
                _primaryFinger = -1; return;
            }
            var mouse = InputMouse.current; if (mouse == null) return;
            var pointer = mouse.position.ReadValue();
            if (mouse.leftButton.wasPressedThisFrame) GestureBegin(pointer);
            if (mouse.leftButton.isPressed) GestureDrag(pointer);
            if (mouse.leftButton.wasReleasedThisFrame) GestureEnd(pointer);
            if (mouse.middleButton.isPressed && !OverUi(pointer)) Pan(mouse.delta.ReadValue());
            if (!OverUi(pointer) && Mathf.Abs(mouse.scroll.ReadValue().y) > 0.1f)
                Zoom(Mathf.Exp(-mouse.scroll.ReadValue().y * 0.0015f), pointer);
        }
        private float DragThreshold => Mathf.Max(10, Screen.height * 0.012f);
        private bool OverUi(Vector2 point)
        {
            if (EventSystem.current == null) return false;
            _hits.Clear(); EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, _hits);
            return _hits.Count != 0;
        }
        private void Tap(Vector2 point)
        {
            IShip friend = null, enemy = null; float friendScore = float.MaxValue, enemyScore = float.MaxValue;
            lock (_scene.Ships.LockObject)
                foreach (var ship in _scene.Ships.Items)
                {
                    if (!ship.IsActive()) continue;
                    var screen = (Vector2)_camera.WorldToScreenPoint(ship.Body.VisualWorldPosition());
                    var radius = Mathf.Max(Screen.height * 0.034f, ship.Body.Scale * Screen.height / (4 * _camera.orthographicSize));
                    var score = Vector2.Distance(screen, point) / radius;
                    if (score > 1) continue;
                    if (_battle.Get(ship) != null && score < friendScore) { friend = ship; friendScore = score; }
                    else if (_selected.IsActive() && RtsShipCommand.ValidTarget(_selected, ship) && score < enemyScore)
                    { enemy = ship; enemyScore = score; }
                }
            if (friend != null && friendScore <= enemyScore) RosterSelect(friend);
            else if (enemy != null) IssueAttack(enemy);
            else if (_pendingOrder != RtsOrder.Escort) IssueMove(_camera.ScreenToWorldPoint(point), _pendingOrder == RtsOrder.AttackMove);
            RefreshLabels();
        }
        private void ReleaseSkills()
        {
            foreach (var pointer in _pressedSkills.ToArray()) if (pointer != null) pointer.Cancel();
            _pressedSkills.Clear();
        }
        private void CancelPointers() { _boxDragging = false; if (_box != null) _box.gameObject.SetActive(false); ReleaseSkills(); _gesture.Cancel(); _waitForRelease = true; _pinching = false; }
        private void OnDisable() { ReleaseSkills(); _gesture.Cancel(); }

        private static RectTransform Rect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>(); rect.SetParent(parent, false); return rect;
        }
        private static void Stretch(RectTransform rect) { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }
        private static void Place(RectTransform rect, float x, float y, float w, float h)
        { rect.anchorMin = rect.anchorMax = new Vector2(0, 1); rect.pivot = new Vector2(0, 1); rect.anchoredPosition = new Vector2(x, y); rect.sizeDelta = new Vector2(w, h); }
        private static void Panel(RectTransform rect, Color color)
        {
            rect.gameObject.AddComponent<Image>().color = color;
            var outline = rect.gameObject.AddComponent<Outline>(); outline.effectColor = new Color(0.36f, 0.7f, 0.94f, 0.6f); outline.effectDistance = new Vector2(1, -1);
        }
        private Text Label(string name, Transform parent, int size, TextAnchor alignment)
        {
            var label = Rect(name, parent).gameObject.AddComponent<Text>(); label.font = _font; label.fontSize = size;
            label.color = Color.white; label.alignment = alignment; label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap; label.verticalOverflow = VerticalWrapMode.Truncate;
            return label;
        }
        private Button Button(string caption, Transform parent, Action action)
        {
            var rect = Rect(caption, parent); Panel(rect, new Color(0.085f, 0.16f, 0.25f, 0.97f));
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = rect.GetComponent<Image>();
            if (action != null) button.onClick.AddListener(() => action());
            var text = Label("Label", rect, 21, TextAnchor.MiddleCenter); Stretch(text.rectTransform); text.text = caption;
            text.rectTransform.offsetMin = new Vector2(4, 2); text.rectTransform.offsetMax = new Vector2(-4, -2);
            return button;
        }
        private sealed class SkillSlot { public IShip Ship; public int Index; public string Name; public Text Text; public Button Button; public Image AegisBar; public Image ClosureDial; public int LastDeviceCue = -1; }
    }

    public sealed class RtsSkillPointer : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public Action Press, Release;
        private bool _pressed;
        public void OnPointerDown(PointerEventData data) { if (_pressed) return; _pressed = true; Press?.Invoke(); }
        public void OnPointerUp(PointerEventData data) => Cancel();
        public void Cancel() { if (!_pressed) return; _pressed = false; Release?.Invoke(); }
        private void OnDisable() => Cancel();
    }

    // Pointer movement is tested independently of the hardware input backend.
    public sealed class RtsPointerGesture
    {
        private Vector2 _start;
        public Vector2 Last { get; private set; }
        private bool _active, _dragged;
        public void Begin(Vector2 point, bool blocked) { _start = Last = point; _active = !blocked; _dragged = false; }
        public Vector2 Drag(Vector2 point, float threshold)
        {
            var delta = point - Last; Last = point;
            if (!_active) return Vector2.zero;
            if (Vector2.Distance(_start, point) > threshold) _dragged = true;
            return _dragged ? delta : Vector2.zero;
        }
        public bool End(Vector2 point, float threshold)
        {
            bool tap = _active && !_dragged && Vector2.Distance(_start, point) <= threshold; Cancel(); return tap;
        }
        public void Cancel() { _active = false; _dragged = false; }
    }

    public sealed class RtsOverlay : MaskableGraphic
    {
        public IReadOnlyList<IShip> Selection;
        private IShip _ship;
        private RtsShipCommand.Snapshot? _order;
        private UnityEngine.Camera _camera;
        public void Refresh(IShip ship, RtsShipCommand.Snapshot? order, UnityEngine.Camera camera)
        { _ship = ship; _order = order; _camera = camera; SetVerticesDirty(); }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); if (!_ship.IsActive() || _camera == null || !_order.HasValue) return;
            if (Selection != null) foreach (var member in Selection)
                if (member != _ship && member.IsActive()) Ring(vh, Local(member.Body.VisualWorldPosition()), Mathf.Max(23, member.Body.Scale * Screen.height / (4 * _camera.orthographicSize)), new Color(.3f, .95f, 1, .85f));
            var center = Local(_ship.Body.VisualWorldPosition());
            var edge = Local(_ship.Body.VisualWorldPosition() + Vector2.right * _ship.Body.Scale * 0.65f);
            float radius = Mathf.Max(23, Vector2.Distance(center, edge));
            Ring(vh, center, radius, new Color(0.35f, 0.96f, 1, 0.95f));
            var command = _order.Value;
            if (command.Order == RtsOrder.Move || command.Order == RtsOrder.Hold || command.Order == RtsOrder.AttackMove)
            {
                var target = Local(BattlefieldGeometry.NearestEquivalent(_ship.Body.WorldPosition(), command.Destination));
                Line(vh, center, target, 2, new Color(0.3f, 0.9f, 1, 0.45f));
                Ring(vh, target, 12, new Color(0.3f, 0.9f, 1, 0.9f));
            }
            if (command.Target.IsActive())
            {
                var target = Local(command.Target.Body.VisualWorldPosition());
                Ring(vh, target, 26, new Color(1, 0.3f, 0.25f, 0.95f));
                Line(vh, center, target, 1.5f, new Color(1, 0.35f, 0.25f, 0.4f));
            }
        }
        private Vector2 Local(Vector2 world)
        {
            var screen = _camera.WorldToScreenPoint(world);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screen, canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, out var result);
            return result;
        }
        private static void Ring(VertexHelper vh, Vector2 center, float radius, Color color)
        {
            for (int i = 0; i < 48; i++)
            {
                if (i % 12 >= 9) continue;
                float a = i * Mathf.PI * 2 / 48, b = (i + 1) * Mathf.PI * 2 / 48;
                Line(vh, center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius,
                    center + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * radius, 2.5f, color);
            }
        }
        private static void Line(VertexHelper vh, Vector2 a, Vector2 b, float width, Color color)
        {
            var d = (b - a).normalized; var n = new Vector2(-d.y, d.x) * width * 0.5f; int start = vh.currentVertCount;
            vh.AddVert(a - n, color, Vector2.zero); vh.AddVert(a + n, color, Vector2.zero);
            vh.AddVert(b + n, color, Vector2.zero); vh.AddVert(b - n, color, Vector2.zero);
            vh.AddTriangle(start, start + 1, start + 2); vh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
