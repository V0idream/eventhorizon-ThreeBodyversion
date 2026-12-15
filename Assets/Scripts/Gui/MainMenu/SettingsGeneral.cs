using System;
using System.Collections.Generic;
using GameDatabase;
using Gui.Common;
using GameServices.Gui;
using GameStateMachine.States;
using Services.Settings;
using Services.Audio;
using Services.Localization;
using Services.Messenger;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace Gui.MainMenu
{
    public class SettingsGeneral : MonoBehaviour
    {
        [SerializeField] Slider _soundVolumeSlider;
        [SerializeField] Slider _musicVolumeSlider;
        [SerializeField] Toggle _runInBackgroundToggle;
        [SerializeField] private Dropdown _languagesDropdown;

        [SerializeField] Toggle _lowQualityToggle;
        [SerializeField] Toggle _mediumQualityToggle;
        [SerializeField] Toggle _highQualityToggle;
        [SerializeField] Toggle _fullScreenModeToogle;

        private Toggle _oneCellComponentsToggle;

        [Inject] private readonly ISoundPlayer _soundPlayer;
        [Inject] private readonly IMusicPlayer _musicPlayer;
        [Inject] private readonly ILocalization _localization;
        [Inject] private readonly IGameSettings _gameSettings;
        [Inject] private readonly IDatabase _database;
        [Inject] private readonly GuiHelper _guiHelper;
		[Inject] private readonly ReloadUiSignal.Trigger _reloadGuiTrigger;

		[Inject]
        private void Initialize(IMessenger messenger)
        {
            _localizations = _localization.LoadLocalizationList();
        }

        public void OnLanguageChanged(int value)
        {
            var language = _localizations[value].folder;
            if (language.Equals(_gameSettings.Language, StringComparison.OrdinalIgnoreCase))
                return;

            _gameSettings.Language = language;
            _localization.Initialize(language, _database);
            _reloadGuiTrigger.Fire();
        }

        public void SetSoundVolume(float value)
        {
            _soundPlayer.Volume = value;
        }

        public void SetMusicVolume(float value)
        {
            _musicPlayer.Volume = value;
        }

        public void SetGraphicQuality(int quality)
        {
            _gameSettings.QualityMode = quality;
            QualitySettings.SetQualityLevel(quality < 0 ? 0 : 1);
        }

        public void RunInBackground(bool enabled)
        {
            _gameSettings.RunInBackground = enabled;
            Application.runInBackground = enabled;
        }

        public void SetOneCellComponents(bool enabled)
        {
            if (enabled || !_gameSettings.OneCellComponents)
            {
                _gameSettings.OneCellComponents = enabled;
                return;
            }

            _oneCellComponentsToggle?.SetIsOnWithoutNotify(true);
            _guiHelper.ShowConfirmation("关闭奇点压缩技术可能导致现有舰船组件被移除，是否继续？", () =>
            {
                _gameSettings.OneCellComponents = false;
                _oneCellComponentsToggle?.SetIsOnWithoutNotify(false);
            });
        }

        public void SetFullScreenMode(bool enabled)
        {
            if (enabled)
            {
                var resolution = Screen.currentResolution;
                Screen.SetResolution(resolution.width, resolution.height, true);
            }
            else
            {
                Screen.fullScreen = false;
            }
        }

        private void InitializeLanguageDropdown()
        {
            int selectedIndex = 0;
            // An empty preference means automatic language. Match the language actually loaded
            // without turning a display refresh into a persistent language change.
            var selectedLanguage = string.IsNullOrEmpty(_localization.Language)
                ? _gameSettings.Language : _localization.Language;
            var options = new List<Dropdown.OptionData>();
            for (var i = 0; i < _localizations.Count; ++i)
            {
                var item = _localizations[i];
                var sprite = Resources.Load<Sprite>("Textures/GUI/Flags/" + item.icon);
                options.Add(new Dropdown.OptionData(item.name, sprite));

                if (string.Equals(item.folder, selectedLanguage, StringComparison.OrdinalIgnoreCase))
                    selectedIndex = i;
            }

            _languagesDropdown.options = options;
            _languagesDropdown.SetValueWithoutNotify(selectedIndex);
            _languagesDropdown.RefreshShownValue();
        }

        private void OnEnable()
        {
            SettingsProgress.ApplyThreeBodySettingsLayout();
            EnsureOneCellComponentsToggle();
            ApplyThreeBodySettingsTheme();
            _musicVolumeSlider.value = _musicPlayer.Volume;
            _soundVolumeSlider.value = _soundPlayer.Volume;
            _runInBackgroundToggle.isOn = _gameSettings.RunInBackground;
            _oneCellComponentsToggle.SetIsOnWithoutNotify(_gameSettings.OneCellComponents);

            if (_gameSettings.QualityMode < 0)
                _lowQualityToggle.isOn = true;
            else if (_gameSettings.QualityMode > 0)
                _highQualityToggle.isOn = true;
            else
                _mediumQualityToggle.isOn = true;

            InitializeLanguageDropdown();

#if UNITY_STANDALONE
            _fullScreenModeToogle.isOn = Screen.fullScreen;
#endif
        }

        // Settings is an original scene, so these controls are styled through
        // their serialized references instead of a canvas-wide scan.  Keeping
        // the work local also makes Dropdown item clones inherit the same
        // palette from their template.
        private void ApplyThreeBodySettingsTheme()
        {
            if (_database?.UiSettings == null)
                return;

            ThreeBodyUiPalette.Configure(_database.UiSettings);
            StyleSlider(_soundVolumeSlider);
            StyleSlider(_musicVolumeSlider);
            StyleToggle(_runInBackgroundToggle);
            StyleToggle(_lowQualityToggle);
            StyleToggle(_mediumQualityToggle);
            StyleToggle(_highQualityToggle);
            EnsureQualityLabel(_lowQualityToggle, "I");
            EnsureQualityLabel(_mediumQualityToggle, "II");
            EnsureQualityLabel(_highQualityToggle, "III");
            StyleToggle(_fullScreenModeToogle);
            StyleToggle(_oneCellComponentsToggle);
            StyleLanguageDropdown(_languagesDropdown);
        }

        private void EnsureOneCellComponentsToggle()
        {
            if (_oneCellComponentsToggle != null)
                return;

            var templateRow = _lowQualityToggle.transform.parent;
            var row = new GameObject("OneCellComponents", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            var rowTransform = row.GetComponent<RectTransform>();
            rowTransform.SetParent(templateRow.parent, false);
            rowTransform.SetSiblingIndex(templateRow.GetSiblingIndex() + 1);

            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.spacing = 12f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            row.GetComponent<LayoutElement>().preferredHeight = 64f;

            var labelObject = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text), typeof(LayoutElement));
            labelObject.transform.SetParent(rowTransform, false);
            var label = labelObject.GetComponent<Text>();
            label.text = "启动奇点压缩技术";
            label.font = Gui.Theme.UiTheme.Current.GetFont(Gui.Theme.ThemeFont.Font1).Font;
            label.fontSize = 22;
            label.alignment = TextAnchor.MiddleLeft;
            label.color = _database.UiSettings.TextColor;
            var labelLayout = labelObject.GetComponent<LayoutElement>();
            labelLayout.preferredWidth = 360f;
            labelLayout.flexibleWidth = 1f;

            var toggleObject = Instantiate(_lowQualityToggle.gameObject, rowTransform, false);
            toggleObject.name = "Toggle";
            _oneCellComponentsToggle = toggleObject.GetComponent<Toggle>();
            _oneCellComponentsToggle.group = null;
            _oneCellComponentsToggle.onValueChanged = new Toggle.ToggleEvent();
            _oneCellComponentsToggle.onValueChanged.AddListener(SetOneCellComponents);
            row.SetActive(true);
        }

        private static void EnsureQualityLabel(Toggle toggle, string caption)
        {
            if (toggle == null) return;
            var existing = toggle.transform.Find("Quality level label");
            var label = existing != null ? existing.GetComponent<Text>() : null;
            if (label == null)
            {
                var child = new GameObject("Quality level label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
                child.layer = toggle.gameObject.layer; child.transform.SetParent(toggle.transform, false);
                label = child.GetComponent<Text>();
                label.rectTransform.anchorMin = Vector2.zero; label.rectTransform.anchorMax = Vector2.one;
                label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
                label.raycastTarget = false; label.alignment = TextAnchor.MiddleCenter;
            }
            label.font = Gui.Theme.UiTheme.Current.GetFont(Gui.Theme.ThemeFont.Font1).Font;
            label.fontSize = 24; label.text = caption; label.color = Color.white;
        }

        private void StyleSlider(Slider slider)
        {
            if (slider == null)
                return;

            SetImageColor(slider.GetComponent<Image>(), _database.UiSettings.WindowColor);
            SetImageColor(slider.fillRect != null ? slider.fillRect.GetComponent<Image>() : null,
                _database.UiSettings.SelectionColor);
            SetImageColor(slider.handleRect != null ? slider.handleRect.GetComponent<Image>() : null,
                _database.UiSettings.ButtonIconColor);
        }

        private void StyleToggle(Toggle toggle)
        {
            if (toggle == null)
                return;

            SetImageColor(toggle.targetGraphic as Image, _database.UiSettings.ButtonColor);
            SetImageColor(toggle.graphic as Image, _database.UiSettings.IconColor);

            var colors = toggle.colors;
            colors.normalColor = _database.UiSettings.ButtonColor;
            colors.highlightedColor = _database.UiSettings.ButtonFocusColor;
            colors.pressedColor = _database.UiSettings.SelectionColor;
            colors.selectedColor = _database.UiSettings.SelectionColor;
            colors.disabledColor = _database.UiSettings.PaleTextColor;
            colors.colorMultiplier = 1f;
            toggle.colors = colors;
        }

        private void StyleLanguageDropdown(Dropdown dropdown)
        {
            if (dropdown == null)
                return;

            SetImageColor(dropdown.targetGraphic as Image, _database.UiSettings.WindowColor);
            if (dropdown.captionText != null)
                dropdown.captionText.color = _database.UiSettings.TextColor;
            SetImageColor(dropdown.captionImage, _database.UiSettings.IconColor);

            var template = dropdown.template;
            if (template == null)
                return;

            SetImageColor(template.GetComponent<Image>(), _database.UiSettings.WindowColor);
            var viewport = template.Find("Viewport");
            SetImageColor(viewport != null ? viewport.GetComponent<Image>() : null, _database.UiSettings.BackgroundDark);
            var item = template.Find("Viewport/Content/Item");
            SetImageColor(item != null ? item.GetComponent<Image>() : null, _database.UiSettings.SelectionColor);
            var itemLabel = template.Find("Viewport/Content/Item/Item Label");
            if (itemLabel != null && itemLabel.TryGetComponent<Text>(out var label))
                label.color = _database.UiSettings.TextColor;
            var itemCheckmark = template.Find("Viewport/Content/Item/Item Checkmark");
            SetImageColor(itemCheckmark != null ? itemCheckmark.GetComponent<Image>() : null,
                _database.UiSettings.IconColor);
            var scrollbar = template.Find("Scrollbar");
            SetImageColor(scrollbar != null ? scrollbar.GetComponent<Image>() : null,
                _database.UiSettings.ScrollBarColor);
            var handle = template.Find("Scrollbar/Sliding Area/Handle");
            SetImageColor(handle != null ? handle.GetComponent<Image>() : null,
                _database.UiSettings.ButtonIconColor);

            var colors = dropdown.colors;
            colors.normalColor = _database.UiSettings.ButtonColor;
            colors.highlightedColor = _database.UiSettings.ButtonFocusColor;
            colors.pressedColor = _database.UiSettings.SelectionColor;
            colors.selectedColor = _database.UiSettings.SelectionColor;
            colors.disabledColor = _database.UiSettings.PaleTextColor;
            colors.colorMultiplier = 1f;
            dropdown.colors = colors;
        }

        private static void SetImageColor(Image image, Color color)
        {
            if (image != null)
                image.color = color;
        }

        private List<XmlLanguageInfo> _localizations;
    }
}
