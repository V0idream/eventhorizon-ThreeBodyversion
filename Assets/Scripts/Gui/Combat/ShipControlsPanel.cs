using System.Collections.Generic;
using System.Linq;
using Combat.Component.Ship;
using Combat.Unit;
using Services.Settings;
using Gui.Windows;
using Services.Gui;
using Services.Resources;
using UnityEngine;
using UnityEngine.UI;
using Zenject;
using Combat.Ai;
using Combat.Component.Systems.Devices;
using RingCue = Combat.Component.Systems.Devices.SingerSpatialRingDevice.Cue;

namespace Gui.Combat
{
    public class ShipControlsPanel : MonoBehaviour
    {
        [SerializeField] private ShipNavigationPanel _navigationPanel;

        [Inject] private readonly PlayerInputSignal.Trigger _playerInputTrigger;
        [Inject] private readonly IGameSettings _gameSettings;
        [Inject] private readonly IResourceLocator _resourceLocator;

        public void Load(IShip ship)
        {
            if (!ship.IsActive())
            {
                Window.Close(WindowExitCode.Ok);
                return;
            }

            Window.Open();
            Initialize(ship);
        }

        public void Reload()
        {
            var ship = _ship;
            if (ship.IsActive() && GetComponent<IWindow>().IsVisible)
                Initialize(ship);
        }

        public void OnJoystickPressed(Vector2 direction)
        {
            _joystickDirection = direction;
        }

        public void OnJoystickReleased()
        {
            _joystickDirection = Vector2.zero;
            if (_thrustWithJoystick && _ship != null)
                _ship.Controls.Throttle = 0f;
        }

        public void OnThrustPressed()
        {
            if (_ship.IsActive())
                _ship.Controls.Throttle = 1;
        }

        public void OnThrustReleased()
        {
            if (_ship.IsActive())
                _ship.Controls.Throttle = 0;
        }

        public void OnLeftPressed()
        {
            _leftPressed = true;
        }

        public void OnRightPressed()
        {
            _rightPressed = true;
        }

        public void OnLeftRightReleased()
        {
            _rightPressed = _leftPressed = false;
            if (_ship.IsActive())
                _ship.Controls.Course = null;
        }

        public void ActivateSystem(int id)
        {
            if (GetRing(id) is SingerSpatialRingDevice ring)
            {
                ring.RequestActivation();
                _playerInputTrigger.Fire();
                return;
            }
            if (GetClosure(id) is FourSpaceClosureDevice closure)
            {
                closure.RequestActivation();
                _playerInputTrigger.Fire();
                return;
            }
            if (GetAegis(id) is FourSpaceAegisDevice aegis)
            {
                aegis.RequestToggle();
                _playerInputTrigger.Fire();
                return;
            }
            if (TryBeginSmallUniversePress(id))
            {
                _playerInputTrigger.Fire();
                return;
            }

            if (TryRequestSophonActivation(id))
            {
                _playerInputTrigger.Fire();
                return;
            }

            if (IsClickToggle(id))
            {
                _ship.Controls.Systems.SetState(id, !_ship.Controls.Systems[id]);
                return;
            }

            ActiveButtons++;
            if (_ship.IsActive())
                _ship.Controls.Systems.SetState(id, true);
        }

        public void DeactivateSystem(int id)
        {
            if (GetAegis(id) != null || GetClosure(id) != null || GetRing(id) != null) return;
            if (TryEndSmallUniversePress(id))
                return;

            // Sophon activation is queued directly on the device and consumed by
            // its next physics update. Pointer-up must not clear that queued request.
            if (IsSophonSystem(id))
                return;

            if (IsClickToggle(id))
                return;

            ActiveButtons--;
            if (_ship.IsActive())
                _ship.Controls.Systems.SetState(id, false);
        }

        private SingerSpatialRingDevice GetRing(int id) =>
            _ship.IsActive() && id >= 0 && id < _ship.Systems.All.Count ? _ship.Systems.All[id] as SingerSpatialRingDevice : null;

        private FourSpaceClosureDevice GetClosure(int id) =>
            _ship.IsActive() && id >= 0 && id < _ship.Systems.All.Count ? _ship.Systems.All[id] as FourSpaceClosureDevice : null;

        private FourSpaceAegisDevice GetAegis(int id) =>
            _ship.IsActive() && id >= 0 && id < _ship.Systems.All.Count ? _ship.Systems.All[id] as FourSpaceAegisDevice : null;

        private bool IsClickToggle(int id)
        {
            return _ship != null && _ship.IsActive() && id >= 0 && id < _ship.Systems.All.Count &&
                   (_ship.Systems.All[id] is DimensionalAscensionDevice ||
                    _ship.Systems.All[id] is FourSpaceAegisDevice ||
                    _ship.Systems.All[id] is SophonGuidanceDevice ||
                    _ship.Systems.All[id] is SpecialEnergyShieldDevice ||
                    _ship.Systems.All[id] is MirrorSeaFieldDevice);
        }

        private bool TryRequestSophonActivation(int id)
        {
            if (!IsSophonSystem(id))
                return false;

            ((SophonJammerDevice)_ship.Systems.All[id]).RequestActivation();
            return true;
        }

        private bool IsSophonSystem(int id)
        {
            return _ship != null && _ship.IsActive() && id >= 0 && id < _ship.Systems.All.Count &&
                   _ship.Systems.All[id] is SophonJammerDevice;
        }

        private bool TryBeginSmallUniversePress(int id)
        {
            if (!TryGetSmallUniverseDevice(id, out var device)) return false;
            device.BeginPress();
            return true;
        }

        private bool TryEndSmallUniversePress(int id)
        {
            if (!TryGetSmallUniverseDevice(id, out var device)) return false;
            device.EndPress();
            return true;
        }

        private bool TryGetSmallUniverseDevice(int id, out SmallUniverseEntranceDevice device)
        {
            device = null;
            if (_ship == null || !_ship.IsActive() || id < 0 || id >= _ship.Systems.All.Count)
                return false;
            device = _ship.Systems.All[id] as SmallUniverseEntranceDevice;
            return device != null;
        }

        public void ActivateDroneBays()
        {
            ActiveButtons++;
            if (_ship.IsActive())
                foreach (var id in _ship.Systems.All.GetDroneBayIndices())
                    _ship.Controls.Systems.SetState(id, true);
        }

        public void DeactivateDroneBays()
        {
            ActiveButtons--;
            if (_ship.IsActive())
                foreach (var id in _ship.Systems.All.GetDroneBayIndices())
                    _ship.Controls.Systems.SetState(id, false);
        }

        public void OnKeyPressed(int key)
        {
            if (key < _keyBindings.Count)
                foreach (var id in _keyBindings[key])
                    ActivateSystem(id);
        }

        public void OnKeyReleased(int key)
        {
            if (key < _keyBindings.Count)
                foreach (var id in _keyBindings[key])
                    DeactivateSystem(id);
        }

        private void Initialize(IShip ship)
        {
            _ship = ship;
            _joystickDirection = Vector2.zero;
            _leftPressed = false;
            _rightPressed = false;
            _activeButtons = 0;

            var buttons = new Dictionary<string, RectTransform>();
            foreach (Transform item in transform)
            {
                if (item.gameObject == _navigationPanel.gameObject)
                    continue;

                item.gameObject.SetActive(false);
                buttons.Add(item.name, item.GetComponent<RectTransform>());
            }

            var layout = _gameSettings.ControlsLayout;
            if (string.IsNullOrEmpty(layout))
            {
                layout = "Action0,1430,100,180 Action1,1240,100,180 Action2,1050,100,180 Action3,860,100,180 Action4,670,100,180 Action5,480,100,180 Joystick,220,160,300";
                _slideToMove = false;
                _thrustWithJoystick = true;
                _stopWhenWeaponActive = false;
            }
            else
            {
                _slideToMove = _gameSettings.SlideToMove;
                _thrustWithJoystick = _gameSettings.ThrustWidthJoystick;
                _stopWhenWeaponActive = _gameSettings.StopWhenWeaponActive;
            }

#if UNITY_STANDALONE
            _navigationPanel.gameObject.SetActive(false);
            UpdateLayout(buttons, "Action0,1470,70,90 Action1,1370,70,90 Action2,1270,70,90 Action3,1170,70,90 Action4,1070,70,90 Action5,970,70,90");
#else
            _navigationPanel.gameObject.SetActive(_slideToMove);
            _navigationPanel.Initialize(ship);
            _navigationPanel.AllowThrust = _thrustWithJoystick;
            UpdateLayout(buttons, layout);
#endif
            UpdateActionButtons(ship, buttons);
        }

        private void UpdateLayout(IDictionary<string, RectTransform> items, string layoutData)
        {
            foreach (var layout in layoutData.Split(new char[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                var data = layout.Split(new char[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries);
                var id = data[0];
                var x = System.Convert.ToSingle(data[1]);
                var y = System.Convert.ToSingle(data[2]);
                var size = System.Convert.ToSingle(data[3]);
                var doubleTaps = data.Length <= 4 || System.Convert.ToInt32(data[4]) == 0;

                RectTransform item;
                if (!items.TryGetValue(id, out item))
                {
                    UnityEngine.Debug.Log("Button not found: " + id);
                    continue;
                }

                var button = item.GetComponent<ActionButton>();
                if (button != null)
                    button.EnableDoubleTaps = doubleTaps;

                item.gameObject.SetActive(true);
                item.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, size);
                item.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, size);
                item.anchoredPosition = new Vector2(x, y);
            }
        }

        private void UpdateActionButtons(IShip ship, IDictionary<string, RectTransform> buttons)
        {
            _ringBadge.Clear();
            _keyBindings = ship.Systems.All.GetKeyBindings();
            _buttons = new List<ActionButton>();

            RectTransform item;
            for (int i = 0; buttons.TryGetValue("Action" + i, out item); i++)
            {
                if (i < _keyBindings.Count)
                {
                    item.gameObject.SetActive(true);
                    var button = item.GetComponent<ActionButton>();
                    // Do not reorder the original key group: both input paths dispatch every entry.
                    var group = _keyBindings[i];
                    var primary = group[0];
                    bool hasClosure = false;
                    SingerSpatialRingDevice ring = null;
                    foreach (var id in group)
                    {
                        var system = ship.Systems.All[id];
                        if (!hasClosure && system is FourSpaceClosureDevice)
                        {
                            primary = id;
                            hasClosure = true;
                        }
                        if (system is SingerSpatialRingDevice aperture) ring = aperture;
                        if (system is FourSpaceAegisDevice || system is FourSpaceClosureDevice || system is SingerSpatialRingDevice)
                            button.EnableDoubleTaps = false;
                    }
                    button.Image.sprite = _resourceLocator.GetSprite(ship.Systems.All[primary].ControlButtonIcon);
                    button.ReleaseImmediately = group.Select(id => ship.Systems.All[id]).ShouReleaseButtonImmediately();
                    if (ring != null) _ringBadge.Bind(item, ring, hasClosure);
                    _buttons.Add(button);
                }
                else
                {
                    item.gameObject.SetActive(false);
                }
            }
        }

        public void Update()
        {
            if (!_ship.IsActive())
            {
                Load(null);
                return;
            }

            _ringBadge.Refresh();
            bool isActive = ActiveButtons > 0;
            if (_joystickDirection != Vector2.zero)
            {
                var rotation = RotationHelpers.Angle(_joystickDirection);
                _ship.Controls.Course = rotation;
                if (_thrustWithJoystick && !(_stopWhenWeaponActive && _activeButtons > 0))
                    _ship.Controls.Throttle = Mathf.Abs(Mathf.DeltaAngle(_ship.Body.Rotation, rotation)) < 30 ? Mathf.Clamp01(_joystickDirection.magnitude * 2) : 0f;

                isActive = true;
            }

            if (_leftPressed)
            {
                _ship.Controls.Course = _ship.Body.Rotation + 175;
                isActive = true;
            }

            if (_rightPressed)
            {
                _ship.Controls.Course = _ship.Body.Rotation - 175;
                isActive = true;
            }

            for (int i = 0; i < _keyBindings.Count; ++i)
            {
                var item = _buttons[i];
                if (item == null)
                    continue;

                var systems = _keyBindings[i];
                var minCooldown = 1.0f;
                float closureCooldown = -1f;
                FourSpaceAegisDevice aegis = null;
                var countNormal = 0;
                for (int j = 0; j < systems.Count; ++j)
                {
                    var systemId = systems[j];
                    var system = _ship.Systems.All[systemId];
                    if (system is FourSpaceAegisDevice shield)
                    {
                        if (aegis == null || shield.Cooldown < aegis.Cooldown) aegis = shield;
                        continue;
                    }
                    ++countNormal;
                    var cooldown = system.Cooldown;
                    if (cooldown < minCooldown)
                        minCooldown = cooldown;
                    if (closureCooldown < 0f && system is FourSpaceClosureDevice) closureCooldown = cooldown;
                }

                item.SetCooldown(closureCooldown >= 0f ? closureCooldown : countNormal > 0 ? minCooldown : 0f);
                var strip = item.transform.Find("Fourspace Aegis cooldown");
                if (aegis != null)
                {
                    var img = AegisStrip(item.transform);
                    img.gameObject.SetActive(true);
                    UpdateAegisStrip(img, aegis);
                }
                else if (strip != null) strip.gameObject.SetActive(false);
            }

            if (isActive)
                _playerInputTrigger.Fire();
        }

        private int ActiveButtons
        {
            get
            {
                return _activeButtons;
            }
            set
            {
                _activeButtons = value;
                if (_activeButtons > 0 && _stopWhenWeaponActive && _ship.IsActive())
                {
                    _ship.Controls.Throttle = 0;
                }

                _navigationPanel.AllowThrust = _thrustWithJoystick && !(_stopWhenWeaponActive && _activeButtons > 0);
            }
        }

        private AnimatedWindow Window { get { return _window ?? (_window = GetComponent<AnimatedWindow>()); } }

        private List<List<int>> _keyBindings;
        private List<ActionButton> _buttons;

        private readonly DeviceBadge _ringBadge = new DeviceBadge();

        internal static string RingText(RingCue cue)
        {
            switch (cue)
            {
                case RingCue.NeedLock: return "先锁敌舰";
                case RingCue.OutOfRange: return "距离过远";
                case RingCue.LowEnergy: return "能量不足";
                case RingCue.Ready: return "点击展开";
                case RingCue.Projecting: return "环已展开";
                case RingCue.CooldownPending: return "冷却中";
                default: return "暂不可用";
            }
        }

        internal static Color RingColor(RingCue cue)
        {
            switch (cue)
            {
                case RingCue.Ready: return new Color(.55f,.95f,1f);
                case RingCue.Projecting: return new Color(1f,.9f,.48f);
                case RingCue.CooldownPending: return new Color(.71f,.8f,.91f);
                default: return new Color(1f,.82f,.58f);
            }
        }

        // Status bands never intercept touch, and are reused on rebind.
        private sealed class DeviceBadge
        {
            private SingerSpatialRingDevice _ring;
            private RectTransform _root, _control;
            private Text _status;
            private int _last = -1;


            internal void Clear()
            {
                _ring = null;
                _control = null;
                if (_root != null) _root.gameObject.SetActive(false);
            }

            internal void Bind(RectTransform button, SingerSpatialRingDevice ring, bool split)
            {
                if (_control != null) return;
                if (_root == null)
                {
                    var font = Resources.Load<Font>("UI/Fonts/NotoSansCJKsc-Regular");
                    if (font == null) return;
                    _root = (RectTransform)new GameObject("Singer aperture",typeof(RectTransform)).transform;
                    var title = Label("Title",font,.095f);
                    title.text = "空间环";
                    title.color = new Color(1f,.87f,.5f);
                    _status = Label("Status",font,.675f);
                }
                _control = button;
                _ring = ring;
                _root.SetParent(button,false);
                Arrange(split,true);
                _root.SetAsLastSibling();
                _root.gameObject.SetActive(true);
                _last = -1;
                Refresh();
            }

            internal void Arrange(bool split, bool top)
            {
                _root.anchorMin = new Vector2(0f,split ? (top ? .54f : .07f) : 0f);
                _root.anchorMax = new Vector2(1f,split ? (top ? 1f : .53f) : 1f);
                _root.offsetMin = _root.offsetMax = Vector2.zero;
            }

            private Text Label(string name, Font font, float bottom)
            {
                var band = new GameObject(name+" Band",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
                band.rectTransform.SetParent(_root,false);
                band.rectTransform.anchorMin = new Vector2(.08f,bottom);
                band.rectTransform.anchorMax = new Vector2(.92f,bottom+.23f);
                band.rectTransform.offsetMax = band.rectTransform.offsetMin = Vector2.zero;
                band.raycastTarget = false;
                band.color = new Color(.022f,.043f,.11f,.87f);
                var label = new GameObject(name,typeof(RectTransform),typeof(Text)).GetComponent<Text>();
                label.rectTransform.SetParent(band.transform,false);
                label.rectTransform.anchorMin = Vector2.zero;
                label.rectTransform.anchorMax = Vector2.one;
                label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
                label.font = font;
                label.alignment = TextAnchor.MiddleCenter;
                label.raycastTarget = false;
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 6;
                label.resizeTextMaxSize = 30;
                return label;
            }

            internal void Refresh()
            {
                if (_control == null || _status == null) return;
                if (_ring != null)
                {
                    var cue = _ring.Guidance;
                    if (_last == (int)cue) return;
                    _last = (int)cue;
                    _status.text = RingText(cue);
                    _status.color = RingColor(cue);
                }
            }
        }

        internal static Image AegisStrip(Transform parent)
        {
            var existing = parent.Find("Fourspace Aegis cooldown");
            if (existing != null) return existing.GetComponent<Image>();
            var root = new GameObject("Fourspace Aegis cooldown", typeof(RectTransform), typeof(Image));
            var t = (RectTransform)root.transform;
            t.SetParent(parent, false); t.anchorMin = new Vector2(.12f, 0);
            t.anchorMax = new Vector2(.88f, .075f); t.offsetMin = t.offsetMax = Vector2.zero;
            var image = root.GetComponent<Image>(); image.raycastTarget = false;
            return image;
        }

        internal static void UpdateAegisStrip(Image image, FourSpaceAegisDevice aegis)
        {
            var rt = image.rectTransform;
            var cooling = aegis.Cooldown;
            rt.anchorMax = new Vector2(Mathf.Lerp(.12f, .88f, 1f - cooling), .075f);
            image.color = aegis.ShieldOpen ? new Color(.56f, .94f, 1f) :
                cooling > 0 ? new Color(.91f, .50f, .99f) : new Color(.60f, .65f, .86f, .65f);
            if (cooling >= 1f) rt.anchorMax = new Vector2(.16f, .075f);
        }
        private int _activeButtons;
        private bool _leftPressed;
        private bool _rightPressed;
        private Vector2 _joystickDirection;

        private bool _slideToMove;
        private bool _thrustWithJoystick;
        private bool _stopWhenWeaponActive;

        private IShip _ship;

        private AnimatedWindow _window;
    }
}
