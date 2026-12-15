using Game;
using UnityEngine;
using UnityEngine.UI;
using GameServices.Player;
using GameStateMachine.States;
using Services.Messenger;
using Gui.Windows;
using Services.Gui;
using Zenject;
using System.Linq;
using GameDatabase;
using Combat.Component.Unit.Classification;
using Services.Localization;
using Session;
using System.Collections.Generic;
using GameServices.Captains;
using Gui.Common;

namespace Gui.StarMap
{
    public class GameMenu : MonoBehaviour
    {
        [Inject] private readonly MotherShip _motherShip;
        [Inject] private readonly ExitSignal.Trigger _exitTrigger;
        [Inject] private readonly Galaxy.StarMap _starMap;
        [Inject] private readonly HolidayManager _holidayManager;
        [Inject] private readonly IMessenger _messenger;
        [Inject] private readonly IDatabase _database;
        [Inject] private readonly ILocalization _localization;
        [Inject] private readonly ISessionData _session;
        [Inject] private readonly GameModel.RegionMap _regionMap;
        [Inject] private readonly CaptainService _captains;
        [Inject] private readonly PlayerFleet _mainlineFleet;
        [Inject] private readonly global::GameServices.Research.Research _surveyService;
        [Inject] private readonly PlayerInventory _mainlineInventory;
        [Inject] private readonly global::Combat.Domain.CombatModelBuilder.Factory _mainlineBattle;
        [Inject] private readonly StartBattleSignal.Trigger _mainlineStart;
        [Inject] private readonly StartTravelSignal.Trigger _mainlineTravel;

        private MainlineStoryPanel _mainline;

        public AnimatedWindow InformationPanel;
        public AnimatedWindow CargoHoldPanel;
        public AnimatedWindow FleetPanel;
        public AnimatedWindow ResearchPanel;

        public AnimatedWindow SurvivalPanel;
        public AnimatedWindow ArenaPanel;
        public AnimatedWindow RuinsPanel;
        public AnimatedWindow XmasPanel;
        public AnimatedWindow MilitaryPanel;
        public AnimatedWindow PlanetPanel;
        public AnimatedWindow BossPanel;
        public AnimatedWindow FactionPanel;
        public AnimatedWindow WormholePanel;
        public AnimatedWindow BlackMarketPanel;
        public AnimatedWindow ChallengePanel;
        public AnimatedWindow IapStoreWindow;
        public AnimatedWindow QuestLogWindow;

        [SerializeField] private Button StarViewButton;
        [SerializeField] private Button GalaxyViewButton;
        [SerializeField] private GameObject GalaxyButtonsGroup;
        [SerializeField] private GameObject FiltersGroup;
        [SerializeField] private Toggle BookmarkFilterToggle;
        [SerializeField] private Toggle BossFilterToggle;
        [SerializeField] private Toggle ShopFilterToggle;
        [SerializeField] private Toggle ArenaFilterToggle;
        [SerializeField] private Toggle XmasFilterToggle;
        
        public void ShowInformation() { InformationPanel.Open(); }
        public void ShowCargoHold() { CargoHoldPanel.Open(); }
        public void ShowFleet() { FleetPanel.Open(); }
        public void ShowResearch() { ResearchPanel.Open(); }
        public void ShowSurvival() { SurvivalPanel.Open(); }
        public void ShowArena() { ArenaPanel.Open(); }
        public void ShowRuins() { RuinsPanel.Open(); }
        public void ShowXmas() { XmasPanel.Open(); }
        public void ShowMilitaryBase() { MilitaryPanel.Open(); }
        public void ShowPandemic() { PlanetPanel.Open(new WindowArgs(Game.Exploration.Planet.InfectedPlanetId)); }
        public void ShowPlanet(int id) { PlanetPanel.Open(new WindowArgs(id)); }
        public void ShowBoss() { BossPanel.Open(); }
        public void ShowFaction() { FactionPanel.Open(); }
        public void ShowWormhole() { WormholePanel.Open(); }
        public void ShowBlackMarket() { BlackMarketPanel.Open(); }
        public void ShowChallenge() { ChallengePanel.Open(); }
        public void ShowIapStore() { IapStoreWindow.Open(); }
        public void ShowQuestLog() { QuestLogWindow.Open(); }

        public void ExitToMainMenu()
        {
            _exitTrigger.Fire();
        }

        public void OnFiltersChanged()
        {
            _starMap.ShowBosses = BossFilterToggle.isOn;
            _starMap.ShowStores = ShopFilterToggle.isOn;
            _starMap.ShowBookmarks = BookmarkFilterToggle.isOn;
            _starMap.ShowArenas = ArenaFilterToggle.isOn;
            _starMap.ShowXmas = XmasFilterToggle.isOn && _holidayManager.IsChristmas;
            _messenger.Broadcast(EventType.StarMapContentChanged);
        }

        private void Start()
        {
            ThreeBodyUiPalette.Configure(_database.UiSettings);
            ApplyPreview4FactionIcon();
            CreateRelationsButton();
            CreateCaptainButton();
            CreateStorylineButton();
            CreateAtlasButton();
            HidePremiumBuyButton();
            _messenger.AddListener<int>(EventType.PlayerPositionChanged, OnPlayerPositionChanged);
            _messenger.AddListener<ViewMode>(EventType.ViewModeChanged, OnMapStateChanged);
            _messenger.AddListener<Galaxy.StarObjectType>(EventType.ArrivedToObject, OnArrivedToObject);
            _messenger.AddListener<int>(EventType.ArrivedToPlanet, OnArrivedToPlanet);

            XmasFilterToggle.gameObject.SetActive(_holidayManager.IsChristmas);

            InitButtons();
            OnFiltersChanged();
        }

        // One deck key, independent of the inventory and the current map scale.
        private Button _atlasKey;
        private bool _atlasOwner;
        private static int _atlasReleasedFrame = -1;
        internal static bool AtlasOwnsMap =>
            global::Gui.ComponentList.EquipmentAtlas.IsOpen || StoryReviewPanel.OwnsMap || Time.frameCount == _atlasReleasedFrame;

        private void CreateAtlasButton()
        {
            if (_atlasKey) return;
            var node = new GameObject("ThreeBodyAtlasButton", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(Image), typeof(Button), typeof(LayoutElement));
            node.layer = gameObject.layer;
            node.transform.SetParent(transform, false);
            var slot = node.GetComponent<LayoutElement>();
            slot.minWidth = 104; slot.preferredWidth = 136; slot.preferredHeight = 108;
            var skin = node.GetComponent<Image>();
            skin.color = ThreeBodyUiPalette.Button;
            _atlasKey = node.GetComponent<Button>();
            _atlasKey.targetGraphic = skin;
            _atlasKey.onClick.AddListener(OpenAtlas);
        }

        private void OpenAtlas()
        {
            if (_atlasOwner || AtlasOwnsMap || !_atlasKey || !_atlasKey.IsInteractable()) return;
            _atlasOwner = true;
            try
            {
                var sample = _atlasKey.GetComponentInChildren<Text>(true);
                global::Gui.ComponentList.EquipmentAtlas.Open(_atlasKey.transform, _database, LeaveAtlas, sample, _localization);
            }
            finally
            {
                if (_atlasOwner && !global::Gui.ComponentList.EquipmentAtlas.IsOpen) LeaveAtlas();
            }
        }

        private void LeaveAtlas()
        {
            _atlasOwner = false;
            // Ignore the pointer-up and wheel events still queued on the closing frame.
            _atlasReleasedFrame = Time.frameCount;
        }

        private void OnDisable()
        {
            StoryReviewPanel.CloseFor(_storylinePanel);
            if (_atlasOwner) global::Gui.ComponentList.EquipmentAtlas.Close();
        }

        private void CreateRelationsButton()
        {
            if (transform.Find("Preview5RelationsButton") != null) return;
            var exit = GetComponentsInChildren<Button>(true).FirstOrDefault(button =>
            {
                for (var i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                    if (button.onClick.GetPersistentMethodName(i) == nameof(ExitToMainMenu)) return true;
                return false;
            });
            if (exit == null) return;

            var buttonObject = new GameObject("Preview5RelationsButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(LayoutElement));
            buttonObject.transform.SetParent(exit.transform.parent, false);
            buttonObject.name = "Preview5RelationsButton";
            var rect = buttonObject.GetComponent<RectTransform>();
            var exitRect = exit.GetComponent<RectTransform>();
            rect.anchorMin = exitRect.anchorMin;
            rect.anchorMax = exitRect.anchorMax;
            rect.pivot = exitRect.pivot;
            rect.sizeDelta = exitRect.sizeDelta;
            rect.anchoredPosition = exitRect.anchoredPosition + new Vector2(exitRect.rect.width + 12f, 0f);
            var sourceLayout = exit.GetComponent<LayoutElement>();
            var buttonLayout = buttonObject.GetComponent<LayoutElement>();
            if (sourceLayout != null)
            {
                buttonLayout.minWidth = sourceLayout.minWidth;
                buttonLayout.minHeight = sourceLayout.minHeight;
                buttonLayout.preferredWidth = sourceLayout.preferredWidth;
                buttonLayout.preferredHeight = sourceLayout.preferredHeight;
                buttonLayout.flexibleWidth = sourceLayout.flexibleWidth;
                buttonLayout.flexibleHeight = sourceLayout.flexibleHeight;
                buttonLayout.layoutPriority = sourceLayout.layoutPriority;
            }
            else
            {
                buttonLayout.preferredWidth = 120f;
                buttonLayout.preferredHeight = 120f;
            }
            var sourceImage = exit.GetComponent<Image>();
            var image = buttonObject.GetComponent<Image>();
            if (sourceImage != null)
            {
                image.sprite = sourceImage.sprite;
                image.type = sourceImage.type;
                image.color = sourceImage.color;
            }
            var button = buttonObject.GetComponent<Button>();
            button.onClick.AddListener(ToggleRelationsPanel);
            var iconObject = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var iconRect = iconObject.GetComponent<RectTransform>();
            iconRect.SetParent(buttonObject.transform, false);
            iconRect.anchorMin = Vector2.zero;
            iconRect.anchorMax = Vector2.one;
            iconRect.offsetMin = new Vector2(10f, 10f);
            iconRect.offsetMax = new Vector2(-10f, -10f);
            var iconImage = iconObject.GetComponent<Image>();
            iconImage.sprite = Resources.Load<Sprite>("Textures/UI/faction_relations_preview4");
            iconImage.preserveAspect = true;
            iconImage.raycastTarget = false;
            ReUI.ModernIconMap.SetAction(button, ReUI.ReUIIconKind.Faction);
        }

        private void CreateCaptainButton()
        {
            // The faction shortcut belongs to the star-map canvas rather than to the
            // GameMenu hierarchy in some scene variants, so look through the canvas.
            var canvasRoot = transform.root;
            var buttons = canvasRoot.GetComponentsInChildren<Button>(true);
            var existingCaptainButton = buttons.FirstOrDefault(button => button.name == "ThreeBodyCaptainButton");
            if (existingCaptainButton != null)
            {
                EnsureCaptainIcon(existingCaptainButton);
                existingCaptainButton.onClick.RemoveListener(ToggleCaptainPanel);
                existingCaptainButton.onClick.AddListener(ToggleCaptainPanel);
                return;
            }

            // Preview5RelationsButton is the faction shortcut created above.  It
            // has a runtime listener instead of a serialized ShowFaction event,
            // so the old persistent-event search could not find it and silently
            // skipped creating the captain entry.
            var factionButton = buttons.FirstOrDefault(button => button.name == "Preview5RelationsButton")
                                ?? buttons.FirstOrDefault(button =>
                                {
                                    for (var i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                                    {
                                        if (button.onClick.GetPersistentMethodName(i) == nameof(ShowFaction) ||
                                            ReferenceEquals(button.onClick.GetPersistentTarget(i), FactionPanel))
                                            return true;
                                    }
                                    return false;
                                });
            if (factionButton == null)
                return;

            var buttonObject = new GameObject("ThreeBodyCaptainButton", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(Image), typeof(Button), typeof(LayoutElement));
            buttonObject.layer = factionButton.gameObject.layer;
            buttonObject.transform.SetParent(factionButton.transform.parent, false);
            buttonObject.transform.SetSiblingIndex(factionButton.transform.GetSiblingIndex() + 1);

            var sourceRect = factionButton.GetComponent<RectTransform>();
            var rect = buttonObject.GetComponent<RectTransform>();
            rect.anchorMin = sourceRect.anchorMin;
            rect.anchorMax = sourceRect.anchorMax;
            rect.pivot = sourceRect.pivot;
            rect.sizeDelta = sourceRect.sizeDelta;
            rect.anchoredPosition = sourceRect.anchoredPosition + new Vector2(sourceRect.rect.width + 12f, 0f);

            var sourceLayout = factionButton.GetComponent<LayoutElement>();
            var layout = buttonObject.GetComponent<LayoutElement>();
            if (sourceLayout != null)
            {
                layout.minWidth = sourceLayout.minWidth;
                layout.minHeight = sourceLayout.minHeight;
                layout.preferredWidth = sourceLayout.preferredWidth;
                layout.preferredHeight = sourceLayout.preferredHeight;
                layout.flexibleWidth = sourceLayout.flexibleWidth;
                layout.flexibleHeight = sourceLayout.flexibleHeight;
                layout.layoutPriority = sourceLayout.layoutPriority;
            }

            var image = buttonObject.GetComponent<Image>();
            var sourceImage = factionButton.GetComponent<Image>();
            image.sprite = sourceImage != null ? sourceImage.sprite : null;
            image.type = sourceImage != null ? sourceImage.type : Image.Type.Sliced;
            image.color = ThreeBodyUiPalette.Button;

            var button = buttonObject.GetComponent<Button>();
            EnsureCaptainIcon(button);
            button.onClick.AddListener(ToggleCaptainPanel);
        }

        private void CreateStorylineButton()
        {
            var canvasRoot = transform.root;
            var buttons = canvasRoot.GetComponentsInChildren<Button>(true);
            var existing = buttons.FirstOrDefault(button => button.name == "ThreeBodyStorylineButton");
            if (existing != null)
            {
                EnsureStorylineIcon(existing);
                existing.onClick.RemoveListener(ToggleStorylinePanel);
                existing.onClick.AddListener(ToggleStorylinePanel);
                return;
            }

            var captainButton = buttons.FirstOrDefault(button => button.name == "ThreeBodyCaptainButton");
            if (captainButton == null)
                return;

            var buttonObject = new GameObject("ThreeBodyStorylineButton", typeof(RectTransform),
                typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(LayoutElement));
            buttonObject.layer = captainButton.gameObject.layer;
            buttonObject.transform.SetParent(captainButton.transform.parent, false);
            buttonObject.transform.SetSiblingIndex(captainButton.transform.GetSiblingIndex() + 1);

            var sourceRect = captainButton.GetComponent<RectTransform>();
            var rect = buttonObject.GetComponent<RectTransform>();
            rect.anchorMin = sourceRect.anchorMin;
            rect.anchorMax = sourceRect.anchorMax;
            rect.pivot = sourceRect.pivot;
            rect.sizeDelta = sourceRect.sizeDelta;
            rect.anchoredPosition = sourceRect.anchoredPosition + new Vector2(sourceRect.rect.width + 12f, 0f);

            var sourceLayout = captainButton.GetComponent<LayoutElement>();
            var layout = buttonObject.GetComponent<LayoutElement>();
            if (sourceLayout != null)
            {
                layout.minWidth = sourceLayout.minWidth;
                layout.minHeight = sourceLayout.minHeight;
                layout.preferredWidth = sourceLayout.preferredWidth;
                layout.preferredHeight = sourceLayout.preferredHeight;
                layout.flexibleWidth = sourceLayout.flexibleWidth;
                layout.flexibleHeight = sourceLayout.flexibleHeight;
                layout.layoutPriority = sourceLayout.layoutPriority;
            }

            var sourceImage = captainButton.GetComponent<Image>();
            var image = buttonObject.GetComponent<Image>();
            image.sprite = sourceImage != null ? sourceImage.sprite : null;
            image.type = sourceImage != null ? sourceImage.type : Image.Type.Sliced;
            image.color = ThreeBodyUiPalette.Button;

            var button = buttonObject.GetComponent<Button>();
            EnsureStorylineIcon(button);
            button.onClick.AddListener(ToggleStorylinePanel);
        }

        private static void EnsureCaptainIcon(Button button)
        {
            if (button == null) return;
            var label = button.transform.Find("Label");
            if (label != null) label.gameObject.SetActive(false);
            ReUI.ModernIconMap.SetAction(button, ReUI.ReUIIconKind.Captain);
        }

        private static void EnsureStorylineIcon(Button button)
        {
            if (button == null) return;
            var label = button.transform.Find("Label");
            if (label != null) label.gameObject.SetActive(false);
            ReUI.ModernIconMap.SetAction(button, ReUI.ReUIIconKind.Story);
            ReUI.ModernGlass.Apply(button.targetGraphic as Image);
        }

        private void HidePremiumBuyButton()
        {
            var buyButton = transform.root.GetComponentsInChildren<Button>(true)
                .FirstOrDefault(button => button.name == "BuyButton" &&
                                          button.transform.parent != null &&
                                          button.transform.parent.name == "StatusPanel");
            if (buyButton != null)
                buyButton.gameObject.SetActive(false);
        }

        private void ToggleCaptainPanel()
        {
            if (_captainPanel != null && _captainPanel.activeSelf)
            {
                _captainPanel.SetActive(false);
                return;
            }

            if (transform.root is not RectTransform root || _captains == null)
                return;
            if (_storylinePanel != null)
            {
                _mainline?.Close();
                _storylinePanel.SetActive(false);
            }
            if (_captainPanel == null)
                _captainPanel = CaptainRosterView.Create(root, gameObject.layer, _captains, _localization, GetCaptainPortrait);

            _captainPanel.transform.SetAsLastSibling();
            _captainPanel.SetActive(true);
        }

        private void OpenStoryReview(int id)
        {
            if (!_storylinePanel || !_storylinePanel.activeInHierarchy || _mainline == null) return;
            StoryReviewPanel.Open(_storylinePanel, _session, _localization, id, _mainline.PauseForReview);
        }

        private void ToggleStorylinePanel()
        {
            if (_storylinePanel != null)
            {
                var show = !_storylinePanel.activeSelf;
                if (!show) _mainline?.Close();
                _storylinePanel.SetActive(show);
                if (show)
                {
                    if (_captainPanel != null)
                        _captainPanel.SetActive(false);
                    _storylinePanel.transform.SetAsLastSibling();
                    RefreshStorylineStatus();
                }
                return;
            }

            var root = transform.root as RectTransform;
            if (root == null)
                return;

            if (_captainPanel != null)
                _captainPanel.SetActive(false);

            _storylinePanel = new GameObject("StorylinePanel", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(Image), typeof(Outline));
            _storylinePanel.layer = gameObject.layer;
            var panelRect = _storylinePanel.GetComponent<RectTransform>();
            panelRect.SetParent(root, false);
            panelRect.anchorMin = new Vector2(0.09f, 0.11f);
            panelRect.anchorMax = new Vector2(0.72f, 0.92f);
            panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.offsetMin = panelRect.offsetMax = Vector2.zero;
            _storylinePanel.GetComponent<Image>().color = ThreeBodyUiPalette.PanelDeep;
            var outline = _storylinePanel.GetComponent<Outline>();
            outline.effectColor = new Color(0.43f, 0.78f, 1f, 0.72f);
            outline.effectDistance = new Vector2(2f, -2f);
            _storylinePanel.transform.SetAsLastSibling();

            var title = NewCaptainText(panelRect, "Title", "剧情线", 34, TextAnchor.MiddleCenter);
            title.rectTransform.anchorMin = new Vector2(0.04f, 0.91f);
            title.rectTransform.anchorMax = new Vector2(0.96f, 0.99f);
            title.rectTransform.offsetMin = title.rectTransform.offsetMax = Vector2.zero;
            title.color = ThreeBodyUiPalette.AccentSoft;

            var subtitle = NewCaptainText(panelRect, "Subtitle",
                "从“前进四”启程；完成后，两条可独立推进的支线将同时展开。", 18,
                TextAnchor.MiddleCenter);
            subtitle.rectTransform.anchorMin = new Vector2(0.04f, 0.855f);
            subtitle.rectTransform.anchorMax = new Vector2(0.96f, 0.915f);
            subtitle.rectTransform.offsetMin = subtitle.rectTransform.offsetMax = Vector2.zero;
            subtitle.color = ThreeBodyUiPalette.TextMuted;

            CreateStorylineConnector(panelRect, "RootLine", new Vector2(0.4975f, 0.48f),
                new Vector2(0.5025f, 0.59f));
            CreateStorylineConnector(panelRect, "BranchLine", new Vector2(0.25f, 0.475f),
                new Vector2(0.75f, 0.485f));
            CreateStorylineConnector(panelRect, "LeftLine", new Vector2(0.2475f, 0.43f),
                new Vector2(0.2525f, 0.48f));
            CreateStorylineConnector(panelRect, "RightLine", new Vector2(0.7475f, 0.43f),
                new Vector2(0.7525f, 0.48f));

            CreateStorylineCard(panelRect, 202, "前进四", "主线起点",
                "离开太阳系，驱动母舰驶向星辰大海。完成这段航程后，两条独立的任务线将同时展开。",
                "Textures/ThreeBodyPrologue/story_06", new Vector2(0.20f, 0.59f),
                new Vector2(0.80f, 0.845f), false, true);
            CreateStorylineCard(panelRect, 203, "圣母的眼泪", "支线任务",
                "夺取 SIM 样本与技术资料，追踪水滴样本，并在无主星系迎战三体泰坦。",
                "Story/MothersTears/story_01", new Vector2(0.035f, 0.10f),
                new Vector2(0.485f, 0.43f), true, false);
            CreateStorylineCard(panelRect, 204, "万年风雪", "支线任务",
                "调查来自旧时代的异常信号，清剿感染巢穴，破译 2001 机密文件，找回被岁月掩埋的航迹。",
                "Story/BeautifulProminence/story_01", new Vector2(0.515f, 0.10f),
                new Vector2(0.965f, 0.43f), true, false);

            var close = new GameObject("Close", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image),
                typeof(Button));
            close.layer = gameObject.layer;
            close.transform.SetParent(panelRect, false);
            var closeRect = close.GetComponent<RectTransform>();
            closeRect.anchorMin = new Vector2(.826f, .013f);
            closeRect.anchorMax = new Vector2(.971f, .082f);
            closeRect.offsetMin = closeRect.offsetMax = Vector2.zero;
            close.GetComponent<Image>().color = ThreeBodyUiPalette.Button;
            var closeButton = close.GetComponent<Button>();
            closeButton.targetGraphic = close.GetComponent<Image>();
            closeButton.onClick.AddListener(() => { _mainline?.Close(); _storylinePanel.SetActive(false); });
            var closeText = NewCaptainText(close.transform, "Text", "关闭", 21, TextAnchor.MiddleCenter);
            closeText.font = Resources.Load<Font>("UI/Fonts/NotoSansCJKsc-Regular") ?? closeText.font;
            closeText.resizeTextForBestFit = true;
            closeText.resizeTextMaxSize = 21;
            closeText.resizeTextMinSize = 12;
            closeText.rectTransform.anchorMin = Vector2.zero;
            closeText.rectTransform.anchorMax = Vector2.one;
            closeText.rectTransform.offsetMin = closeText.rectTransform.offsetMax = Vector2.zero;
            _routePage = new StoryRoutePage(panelRect, () => _session?.Quests, () =>
            {
                if (QuestLogWindow == null || _storylinePanel == null) return;
                _mainline?.Close();
                _storylinePanel.SetActive(false);
                ShowQuestLog();
            }, OpenStoryReview, () => _mainline?.Close());

            _mainline = new MainlineStoryPanel(panelRect,
                new MainlineStoryRuntime(_session,_database,_mainlineFleet,_motherShip,_mainlineBattle,_mainlineStart,_mainlineTravel){ AssignmentInventory=_mainlineInventory, ResearchSurvey=_surveyService },
                () => _storylinePanel.SetActive(false), OpenStoryReview);
            RefreshStorylineStatus();
        }

        private void CreateStorylineCard(RectTransform parent, int questId, string title, string category,
            string description, string imagePath, Vector2 anchorMin, Vector2 anchorMax, bool requiresRoot,
            bool horizontal)
        {
            var card = new GameObject("StoryQuest_" + questId, typeof(RectTransform), typeof(CanvasRenderer),
                typeof(Image), typeof(Outline));
            card.layer = gameObject.layer;
            card.transform.SetParent(parent, false);
            var cardRect = card.GetComponent<RectTransform>();
            cardRect.anchorMin = anchorMin;
            cardRect.anchorMax = anchorMax;
            cardRect.offsetMin = cardRect.offsetMax = Vector2.zero;
            var background = card.GetComponent<Image>();
            background.color = ThreeBodyUiPalette.PanelSoft;
            ReUI.ModernGlass.Apply(background, true);
            var outline = card.GetComponent<Outline>();
            outline.effectColor = new Color(0.38f, 0.72f, 1f, 0.48f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            var coverObject = new GameObject("Cover", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            coverObject.layer = gameObject.layer;
            coverObject.transform.SetParent(cardRect, false);
            var cover = coverObject.GetComponent<Image>();
            cover.sprite = LoadStorySprite(imagePath);
            cover.color = Color.white;
            cover.preserveAspect = true;
            cover.raycastTarget = false;
            cover.rectTransform.anchorMin = horizontal ? new Vector2(0.02f, 0.08f) : new Vector2(0.025f, 0.49f);
            cover.rectTransform.anchorMax = horizontal ? new Vector2(0.43f, 0.92f) : new Vector2(0.975f, 0.965f);
            cover.rectTransform.offsetMin = cover.rectTransform.offsetMax = Vector2.zero;

            var categoryText = NewCaptainText(cardRect, "Category", category, horizontal ? 15 : 14,
                TextAnchor.MiddleLeft);
            categoryText.rectTransform.anchorMin = horizontal ? new Vector2(0.47f, 0.69f) : new Vector2(0.04f, 0.37f);
            categoryText.rectTransform.anchorMax = horizontal ? new Vector2(0.69f, 0.88f) : new Vector2(0.34f, 0.48f);
            categoryText.rectTransform.offsetMin = categoryText.rectTransform.offsetMax = Vector2.zero;
            categoryText.color = ThreeBodyUiPalette.Accent;

            var titleText = NewCaptainText(cardRect, "QuestTitle", title, horizontal ? 27 : 23,
                TextAnchor.MiddleLeft);
            titleText.rectTransform.anchorMin = horizontal ? new Vector2(0.47f, 0.43f) : new Vector2(0.04f, 0.25f);
            titleText.rectTransform.anchorMax = horizontal ? new Vector2(0.94f, 0.73f) : new Vector2(0.62f, 0.40f);
            titleText.rectTransform.offsetMin = titleText.rectTransform.offsetMax = Vector2.zero;
            titleText.color = Color.white;

            var status = NewCaptainText(cardRect, "Status", string.Empty, horizontal ? 17 : 15,
                TextAnchor.MiddleRight);
            status.font = Resources.Load<Font>("UI/Fonts/NotoSansCJKsc-Regular") ?? status.font;
            status.resizeTextForBestFit = true;
            status.resizeTextMaxSize = horizontal ? 17 : 15;
            status.resizeTextMinSize = 11;
            status.rectTransform.anchorMin = horizontal ? new Vector2(0.70f, 0.69f) : new Vector2(0.58f, 0.27f);
            status.rectTransform.anchorMax = horizontal ? new Vector2(0.96f, 0.88f) : new Vector2(0.96f, 0.40f);
            status.rectTransform.offsetMin = status.rectTransform.offsetMax = Vector2.zero;

            var descriptionText = NewCaptainText(cardRect, "Description", description, horizontal ? 16 : 15,
                TextAnchor.UpperLeft);
            descriptionText.rectTransform.anchorMin = horizontal ? new Vector2(0.47f, 0.08f) : new Vector2(0.04f, 0.035f);
            descriptionText.rectTransform.anchorMax = horizontal ? new Vector2(0.96f, 0.45f) : new Vector2(0.96f, 0.25f);
            descriptionText.rectTransform.offsetMin = descriptionText.rectTransform.offsetMax = Vector2.zero;
            descriptionText.color = new Color(0.90f, 0.90f, 0.96f);

            _storylineCards[questId] = new StorylineCardView
            {
                QuestId = questId,
                RequiresRoot = requiresRoot,
                Background = background,
                Cover = cover,
                Status = status,
                Review = StoryReviewPanel.Hit(cardRect, questId, OpenStoryReview),
                Outline = outline
            };
        }

        private static void CreateStorylineConnector(RectTransform parent, string name, Vector2 anchorMin,
            Vector2 anchorMax)
        {
            var connector = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            connector.transform.SetParent(parent, false);
            var rect = connector.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            connector.GetComponent<Image>().color = new Color(0.35f, 0.82f, 1f, 0.72f);
        }

        private void RefreshStorylineStatus()
        {
            _mainline?.Close();
            _routePage?.Refresh();
            var rootCompleted = _session.Quests.HasBeenCompleted(202);
            foreach (var pair in _storylineCards)
            {
                var view = pair.Value;
                var unlocked = !view.RequiresRoot || rootCompleted;
                bool completed = unlocked && _session.Quests.HasBeenCompleted(view.QuestId);
                view.Review.SetActive(completed);
                Color statusColor;
                if (!unlocked)
                {
                    view.Status.text = "完成“前进四”后解锁";
                    statusColor = ThreeBodyUiPalette.TextMuted;
                }
                else if (completed)
                {
                    view.Status.text = "已完成 · 回顾";
                    statusColor = new Color(0.42f, 1f, 0.68f);
                }
                else if (_session.Quests.IsQuestActive(view.QuestId))
                {
                    view.Status.text = "进行中";
                    statusColor = new Color(1f, 0.83f, 0.34f);
                }
                else if (_session.Quests.HasBeenStarted(view.QuestId))
                {
                    view.Status.text = "可重试";
                    statusColor = new Color(0.88f, 0.72f, 1f);
                }
                else
                {
                    view.Status.text = "待触发";
                    statusColor = ThreeBodyUiPalette.AccentSoft;
                }

                view.Status.color = statusColor;
                view.Background.color = unlocked ? ThreeBodyUiPalette.PanelSoft : new Color(0.08f, 0.10f, 0.16f, 0.88f);
                view.Cover.color = unlocked ? Color.white : new Color(0.42f, 0.44f, 0.50f, 0.48f);
                view.Outline.effectColor = unlocked
                    ? new Color(0.38f, 0.72f, 1f, 0.48f)
                    : new Color(0.36f, 0.38f, 0.46f, 0.42f);
            }
        }

        private Sprite LoadStorySprite(string path)
        {
            if (_storylineSprites.TryGetValue(path, out var cached))
                return cached;

            var sprite = Resources.Load<Sprite>(path);
            if (sprite == null)
                sprite = Resources.LoadAll<Sprite>(path).FirstOrDefault();
            if (sprite == null)
            {
                var texture = Resources.Load<Texture2D>(path);
                if (texture != null)
                    sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                        new Vector2(0.5f, 0.5f));
            }

            if (sprite != null)
                _storylineSprites[path] = sprite;
            return sprite;
        }

        private Sprite GetCaptainPortrait(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (_captainPortraits.TryGetValue(path, out var cached))
                return cached;

            var sprite = Resources.Load<Sprite>(path);
            // The faction textures retain old slice metadata. A sprite importer
            // choosing a small sub-sprite must not crop the full emblem.
            if (sprite == null || path.StartsWith("Textures/Factions/", System.StringComparison.Ordinal))
            {
                var texture = Resources.Load<Texture2D>(path);
                if (texture != null && (sprite == null ||
                    sprite.rect.width < texture.width || sprite.rect.height < texture.height))
                    sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
            }
            if (sprite != null)
                _captainPortraits[path] = sprite;
            return sprite;
        }

        private static Text NewCaptainText(Transform parent, string name, string value, int size, TextAnchor alignment)
        {
            var textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            textObject.transform.SetParent(parent, false);
            var text = textObject.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = value;
            text.fontSize = size;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        private void ToggleRelationsPanel()
        {
            if (_relationsPanel != null)
            {
                if (!_relationsPanel.activeSelf) RefreshRelationRows();
                _relationsPanel.SetActive(!_relationsPanel.activeSelf);
                return;
            }

            _relationsPanel = new GameObject("Preview5RelationsPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var rect = _relationsPanel.GetComponent<RectTransform>();
            rect.SetParent(transform.root, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(760f, 520f);
            _relationsPanel.GetComponent<Image>().color = ThreeBodyUiPalette.PanelDeep;
            _relationsPanel.transform.SetAsLastSibling();

            var layout = _relationsPanel.AddComponent<GridLayoutGroup>();
            layout.padding = new RectOffset(24, 24, 24, 24);
            layout.spacing = new Vector2(8f, 4f);
            layout.cellSize = new Vector2(350f, 28f);
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount = 2;
            var title = NewRelationText(rect, "玩家势力关系", 26);
            title.color = ThreeBodyUiPalette.AccentSoft;
            _relationRows.Clear();
            foreach (var faction in _database.FactionList.OrderBy(item => item.Id.Value))
                _relationRows[faction] = NewRelationText(rect, string.Empty, 18);
            RefreshRelationRows();
        }

        private readonly Dictionary<GameDatabase.DataModel.Faction, Text> _relationRows = new();

        private void RefreshRelationRows()
        {
            foreach (var entry in _relationRows)
            {
                var faction = entry.Key;
                var row = entry.Value;
                if (row == null) continue;
                var reputation = GetFactionReputation(faction);
                var state = reputation == 999 ? "敬畏" : reputation > 25 ? "友好" : reputation < -25 ? "敌对" : "中立";
                row.text = $"{faction.Id.Value:00}  {_localization.GetString(faction.Name)}    {reputation:+0;-0;0}  {state}";
                row.color = reputation > 25
                    ? ThreeBodyUiPalette.Accent
                    : reputation < -25
                        ? new Color(1f, 0.35f, 0.25f)
                        : new Color(0.85f, 0.85f, 0.65f);
            }
        }

        private int GetFactionReputation(GameDatabase.DataModel.Faction faction)
        {
            return GameModel.FactionDiplomacy.GetReputation(_session, faction);
        }

        private static Text NewRelationText(Transform parent, string value, int size)
        {
            var go = new GameObject("Row", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<LayoutElement>().preferredHeight = 28f;
            var text = go.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.alignment = TextAnchor.MiddleLeft;
            text.text = value;
            return text;
        }

        private void ApplyPreview4FactionIcon()
        {
            foreach (var button in GetComponentsInChildren<Button>(true))
                for (var i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                    if (button.onClick.GetPersistentMethodName(i) == nameof(ShowFaction))
                        ReUI.ModernIconMap.SetAction(button, ReUI.ReUIIconKind.Faction);
        }

        private void OnPlayerPositionChanged(int starId)
        {
            InitButtons();
        }

        private void OnMapStateChanged(ViewMode view)
        {
            InitButtons();
        }

        private void InitButtons()
        {
            CreateCaptainButton();
            CreateStorylineButton();
            var view = _motherShip.ViewMode;

            StarViewButton.gameObject.SetActive(view == ViewMode.StarMap);
            GalaxyViewButton.gameObject.SetActive(view == ViewMode.StarSystem || view == ViewMode.GalaxyMap);
            GalaxyButtonsGroup.SetActive(view == ViewMode.StarMap);
            FiltersGroup.gameObject.SetActive(view == ViewMode.GalaxyMap);
            ShowInformation();
        }

        private void OnArrivedToObject(Galaxy.StarObjectType objectType)
        {
            switch (objectType)
            {
                case Galaxy.StarObjectType.Undefined:
                    ShowInformation();
                    break;
                case Galaxy.StarObjectType.Boss:
                    ShowBoss();
                    break;
                case Galaxy.StarObjectType.StarBase:
                    ShowFaction();
                    break;
                case Galaxy.StarObjectType.Wormhole:
                    ShowWormhole();
                    break;
                case Galaxy.StarObjectType.Military:
                    ShowMilitaryBase();
                    break;
                case Galaxy.StarObjectType.Challenge:
                    ShowChallenge();
                    break;
                case Galaxy.StarObjectType.Arena:
                    ShowArena();
                    break;
                case Galaxy.StarObjectType.Ruins:
                    ShowRuins();
                    break;
                case Galaxy.StarObjectType.Xmas:
                    ShowXmas();
                    break;
                case Galaxy.StarObjectType.Survival:
                    ShowSurvival();
                    break;
                case Galaxy.StarObjectType.BlackMarket:
                    ShowBlackMarket();
                    break;
                case Galaxy.StarObjectType.Hive:
                    ShowPandemic();
                    break;
                case Galaxy.StarObjectType.Event:
                    _motherShip.CurrentStar.LocalEvent.Start();
                    break;
            }
        }

        private void OnArrivedToPlanet(int planetId)
        {
            ShowPlanet(planetId);
        }

        private GameObject _relationsPanel;
        private GameObject _captainPanel;
        private GameObject _storylinePanel;
        private StoryRoutePage _routePage;
        private readonly Dictionary<string, Sprite> _captainPortraits = new();
        private readonly Dictionary<string, Sprite> _storylineSprites = new();
        private readonly Dictionary<int, StorylineCardView> _storylineCards = new();

        private sealed class StorylineCardView
        {
            public int QuestId;
            public bool RequiresRoot;
            public Image Background;
            public Image Cover;
            public Text Status;
            public GameObject Review;
            public Outline Outline;
        }
    }
}
