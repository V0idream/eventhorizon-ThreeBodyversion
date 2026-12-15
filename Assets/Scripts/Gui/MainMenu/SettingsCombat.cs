using Services.Settings;
using GameStateMachine.States;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace Gui.MainMenu
{
    public class SettingsCombat : MonoBehaviour
    {
        [SerializeField] Slider _cameraZoomSlider;
        [SerializeField] Toggle _centerOnPlayerToggle;
		[SerializeField] Toggle _showDamageToogle;
		[SerializeField] Toggle _enemyTransmissions;

		[Inject] private readonly IGameSettings _gameSettings;
        [Inject] private readonly ConfigureControlsSignal.Trigger _configureControlsTrigger;

        public void SetCameraZoom(float value)
        {
            _gameSettings.CameraZoom = value;
        }

        public void ConfigureControls()
        {
            _configureControlsTrigger.Fire();
        }

        public void SetCenterOnPlayer(bool enabled)
        {
            _gameSettings.CenterOnPlayer = enabled;
        }

		public void ShowEnemyTransmissions(bool enabled)
		{
			_gameSettings.ShowEnemyMessages = enabled;
		}

        public void SetShowDamage(bool enabled)
        {
            _gameSettings.ShowDamage = enabled;
        }

        private void OnEnable()
        {
            _cameraZoomSlider.value = _gameSettings.CameraZoom;
            _centerOnPlayerToggle.isOn = _gameSettings.CenterOnPlayer;
            _showDamageToogle.isOn = _gameSettings.ShowDamage;
			_enemyTransmissions.isOn = _gameSettings.ShowEnemyMessages;
            CreateCombatMapSizeSelector();
            CreateRtsSelector();
            CreateAdjutantSelector(false);
            CreateAdjutantSelector(true);
            CreateVoiceSelector();
            CreateBattleDebriefSwitch();
            EnsureCombatScroll();
        }

        private RectTransform _scrollContent;
        private Transform ContentRoot => _scrollContent != null ? _scrollContent : transform;
        private void EnsureCombatScroll()
        {
            if (_scrollContent != null) return;
            var viewport = (RectTransform)transform;
            var oldLayout = GetComponent<VerticalLayoutGroup>();
            if (oldLayout == null) return;
            // Preserve a viewport size for the outer settings page layout: a ScrollRect
            // does not report the preferred dimensions that the old layout supplied.
            var extent = GetComponent<LayoutElement>() ?? gameObject.AddComponent<LayoutElement>();
            extent.preferredWidth = Mathf.Max(900, viewport.rect.width);
            extent.preferredHeight = Mathf.Clamp(viewport.rect.height, 560, 680);
            extent.minHeight = 560; extent.flexibleWidth = 1;
            oldLayout.enabled = false;
            var content = new GameObject("Combat settings content", typeof(RectTransform));
            _scrollContent = content.GetComponent<RectTransform>(); _scrollContent.SetParent(transform, false);
            _scrollContent.anchorMin = new Vector2(0, 1); _scrollContent.anchorMax = Vector2.one; _scrollContent.pivot = new Vector2(.5f, 1);
            _scrollContent.anchoredPosition = Vector2.zero; _scrollContent.sizeDelta = Vector2.zero;
            while (transform.childCount > 1) { var child = transform.GetChild(0); if (child == _scrollContent) child = transform.GetChild(1); child.SetParent(_scrollContent, false); }
            var layout = content.AddComponent<VerticalLayoutGroup>(); layout.padding = oldLayout.padding; layout.spacing = oldLayout.spacing;
            layout.childAlignment = oldLayout.childAlignment; layout.childControlWidth = true; layout.childControlHeight = true;
            layout.childForceExpandWidth = false; layout.childForceExpandHeight = false;
            content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            gameObject.AddComponent<RectMask2D>(); var image = gameObject.AddComponent<Image>(); image.color = new Color(0, 0, 0, .001f);
            var scroll = gameObject.AddComponent<ScrollRect>(); scroll.viewport = viewport; scroll.content = _scrollContent;
            scroll.horizontal = false; scroll.vertical = true; scroll.movementType = ScrollRect.MovementType.Clamped;
        }

        private void CreateAdjutantSelector(bool rts)
        {
            string name = rts ? "RtsAdjutantSelector" : "DirectAdjutantSelector";
            var selector = ContentRoot.Find(name);
            if (selector == null)
            {
                var template = ContentRoot.Find("CombatMapSize"); if (template == null) return;
                selector = Instantiate(template.gameObject, ContentRoot).transform; selector.name = name;
                var button = selector.GetComponent<Button>(); button.onClick.RemoveAllListeners();
                button.onClick.AddListener(() => { global::Combat.Helpers.AdjutantPreferences.Toggle(rts); CreateAdjutantSelector(rts); });
            }
            var text = selector.Find("Text")?.GetComponent<Text>();
            if (text != null) { text.font = ReUI.ReUITextReadability.BodyFont ?? text.font; text.resizeTextForBestFit = false; text.fontSize = 24;
                text.text = (rts ? "RTS 副官：" : "普通战斗副官：") + (global::Combat.Helpers.AdjutantPreferences.Enabled(rts) ? "开" : "关") + "  · 点击切换"; }
        }

        private void CreateBattleDebriefSwitch()
        {
            const string id = "BattleDebriefSwitch";
            var row=ContentRoot.Find(id);
            if(!row)
            {
                var template=ContentRoot.Find("EnemyTransmissions");
                if(!template) return;
                row=Instantiate(template.gameObject,ContentRoot).transform;
                row.name=id;
                // The template has serialized game settings callbacks. Discard those on this clone only.
                var switchControl=row.GetComponentInChildren<Toggle>(true);
                if(!switchControl) { Destroy(row.gameObject); return; }
                switchControl.onValueChanged=new Toggle.ToggleEvent();
                switchControl.SetIsOnWithoutNotify(global::Gui.Combat.BattleCommandHud.ShowPostBattleDebrief);
                switchControl.onValueChanged.AddListener(value=>global::Gui.Combat.BattleCommandHud.ShowPostBattleDebrief=value);
                row.SetSiblingIndex(template.GetSiblingIndex()+1);
                row.gameObject.SetActive(true);
            }
            var toggle=row.GetComponentInChildren<Toggle>(true);
            if(toggle) toggle.SetIsOnWithoutNotify(global::Gui.Combat.BattleCommandHud.ShowPostBattleDebrief);
            var label=(row.Find("Text")??row.Find("Label"))?.GetComponent<Text>();
            if(label)
            {
                label.font=ReUI.ReUITextReadability.BodyFont??label.font;
                label.text=ReUI.ReUIBridge.Local("战后显示结算窗口","Show post-battle debrief");
            }
        }

        private void CreateVoiceSelector()
        {
            const string name = "AdjutantVoiceSelector";
            var selector = ContentRoot.Find(name);
            if (selector == null)
            {
                var template = ContentRoot.Find("CombatMapSize"); if (template == null) return;
                selector = Instantiate(template.gameObject, ContentRoot).transform; selector.name = name;
                var button = selector.GetComponent<Button>(); button.onClick.RemoveAllListeners();
                button.onClick.AddListener(() => {
                    global::Combat.Helpers.AdjutantPreferences.VoiceEnabled = !global::Combat.Helpers.AdjutantPreferences.VoiceEnabled;
                    CreateVoiceSelector();
                });
            }
            var text = selector.Find("Text")?.GetComponent<Text>();
            if (text != null) {
                text.font = ReUI.ReUITextReadability.BodyFont ?? text.font;
                text.resizeTextForBestFit = false; text.fontSize = 24;
                text.text = "内置副官语音：" + (global::Combat.Helpers.AdjutantPreferences.VoiceEnabled ? "开" : "关") + " · 点击切换";
            }
        }

        private void CreateRtsSelector()
        {
            var selector = ContentRoot.Find("RtsModeSelector");
            if (selector == null)
            {
                var template = ContentRoot.Find("CombatMapSize");
                if (template == null) return;
                selector = Instantiate(template.gameObject, ContentRoot).transform;
                selector.name = "RtsModeSelector";
                var button = selector.GetComponent<Button>();
                button.onClick.RemoveAllListeners();
                button.onClick.AddListener(() =>
                {
                    if (FindFirstObjectByType<global::Combat.Camera.CombatCamera>() != null) return;
                    global::Combat.Ai.RtsPreferences.Enabled = !global::Combat.Ai.RtsPreferences.Enabled;
                    UpdateRtsSelector(selector);
                });
                selector.SetSiblingIndex(template.GetSiblingIndex() + 1);
            }
            UpdateRtsSelector(selector);
        }

        private static void UpdateRtsSelector(Transform selector)
        {
            bool inBattle = FindFirstObjectByType<global::Combat.Camera.CombatCamera>() != null;
            selector.GetComponent<Button>().interactable = !inBattle;
            var text = selector.Find("Text")?.GetComponent<Text>();
            if (text == null) return;
            text.font = ReUI.ReUITextReadability.BodyFont ?? text.font;
            text.resizeTextForBestFit = false; text.fontSize = 24;
            text.text = "战斗模式：" + (global::Combat.Ai.RtsPreferences.Enabled ? "RTS 指挥" : "直接驾驶") +
                (inBattle ? "（战斗外切换）" : "  · 点击切换");
        }

        private void CreateCombatMapSizeSelector()
        {
            var existing = ContentRoot.Find("CombatMapSize");
            if (existing != null)
            {
                UpdateCombatMapSizeText(existing);
                return;
            }

            var template = ContentRoot.Find("EnemyTransmissions");
            if (template == null)
                return;

            var selector = Instantiate(template.gameObject, ContentRoot);
            selector.name = "CombatMapSize";
            selector.SetActive(true);

            var toggle = selector.GetComponentInChildren<Toggle>(true);
            Graphic targetGraphic = null;
            if (toggle != null)
            {
                targetGraphic = toggle.targetGraphic;
                toggle.onValueChanged.RemoveAllListeners();
                toggle.enabled = false;
            }

            var button = selector.AddComponent<Button>();
            button.targetGraphic = targetGraphic;
            button.onClick.AddListener(() =>
            {
                ThreeBody.CombatMapSizeSettings.Next();
                UpdateCombatMapSizeText(selector.transform);
            });

            UpdateCombatMapSizeText(selector.transform);
            selector.transform.SetSiblingIndex(template.GetSiblingIndex() + 1);
        }

        private static void UpdateCombatMapSizeText(Transform selector)
        {
            var label = selector.Find("Text")?.GetComponent<Text>();
            if (label != null)
                label.text = ThreeBody.CombatMapSizeSettings.GetDisplayText();
        }

    }
}
