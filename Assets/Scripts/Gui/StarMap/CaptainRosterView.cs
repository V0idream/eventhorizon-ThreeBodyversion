using System;
using System.Collections.Generic;
using GameServices.Captains;
using Gui.Common;
using ReUI;
using Services.Localization;
using UnityEngine;
using UnityEngine.UI;

namespace Gui.StarMap
{
    /// <summary>Created once by the existing star-map shortcut. No new prefab or scene subscription.</summary>
    public sealed class CaptainRosterView : MonoBehaviour
    {
        private const float RowHeight = 186f;
        private const float Gap = 12f;
        private readonly List<Row> _rows = new();
        private CaptainService _service;
        private ILocalization _locale;
        private Text _current;
        private Image _currentPortrait;
        private ScrollRect _scroll;

        internal static GameObject Create(RectTransform parent, int layer, CaptainService service,
            ILocalization localization, Func<string, Sprite> loadPortrait)
        {
            var root = new GameObject("CaptainPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            root.SetActive(false);
            root.layer = layer;
            var rect = (RectTransform)root.transform;
            rect.SetParent(parent, false);
            // Leave star information on the right and the bottom navigation accessible.
            rect.anchorMin = new Vector2(0.14f, 0.13f);
            rect.anchorMax = new Vector2(0.69f, 0.89f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var image = root.GetComponent<Image>();
            image.color = ThreeBodyUiPalette.PanelDeep;
            if (ReUIBootstrap.IsEnabled) ModernGlass.Style(image, DeckSurface.Popup);
            var view = root.AddComponent<CaptainRosterView>();
            view._service = service;
            view._locale = localization;
            view.Build(rect, loadPortrait);
            return root;
        }

        private string L(string suffix, string fallback) => CaptainLabels.Text(_locale, suffix, fallback);

        private void Build(RectTransform panel, Func<string, Sprite> loadPortrait)
        {
            // Header and close control remain outside the clipped list at any offset.
            var title = Label(panel, "Title", L("RosterTitle", "舰长"), 30, TextAnchor.MiddleLeft);
            Place(title.rectTransform, 0f, 0.20f, 25f, 0f, 9f, 52f);
            var assigned = Node(panel, "CurrentPortrait", typeof(CanvasRenderer), typeof(Image));
            Place(assigned, 0.25f, 0.25f, 0f, -48f, 11f, 48f);
            _currentPortrait = assigned.GetComponent<Image>();
            _currentPortrait.preserveAspect = true;
            _currentPortrait.raycastTarget = false;
            _current = Label(panel, "Current", "", 21, TextAnchor.MiddleLeft);
            Place(_current.rectTransform, 0.25f, 0.79f, 60f, 0f, 9f, 52f);

            var close = Node(panel, "Close", typeof(CanvasRenderer), typeof(Image), typeof(Button));
            Place(close, 1f, 1f, -158f, 22f, 11f, 52f);
            var closeImage = close.GetComponent<Image>();
            closeImage.color = ThreeBodyUiPalette.Button;
            if (ReUIBootstrap.IsEnabled) ModernGlass.Style(closeImage, DeckSurface.Utility);
            var closeButton = close.GetComponent<Button>();
            closeButton.targetGraphic = closeImage;
            closeButton.onClick.AddListener(() => gameObject.SetActive(false));
            Stretch(Label(close, "Text", L("RosterClose", "关闭"), 21, TextAnchor.MiddleCenter).rectTransform);

            var subtitle = Label(panel, "Subtitle",
                L("RosterHint", "滑动查看，轻触任命，下一战生效。新舰长仅限单人手操，装有自动驾驶模块时无效。"),
                18, TextAnchor.MiddleLeft);
            Place(subtitle.rectTransform, 0f, 1f, 25f, 24f, 62f, 38f);
            subtitle.color = new Color(.77f, .84f, .91f);

            var viewport = Node(panel, "CaptainViewport", typeof(CanvasRenderer),
                typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            Stretch(viewport);
            viewport.offsetMin = new Vector2(22f, 20f);
            viewport.offsetMax = new Vector2(-49f, -105f);
            viewport.GetComponent<Image>().color = Color.clear;
            _scroll = viewport.GetComponent<ScrollRect>();
            _scroll.viewport = viewport;
            _scroll.horizontal = false;
            _scroll.vertical = true;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 52f;

            var content = Node(viewport, "CaptainList", typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(.5f, 1f);
            content.sizeDelta = Vector2.zero;
            content.anchoredPosition = Vector2.zero;
            var layout = content.GetComponent<VerticalLayoutGroup>();
            layout.spacing = Gap;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _scroll.content = content;

            var track = Node(panel, "ScrollTrack", typeof(CanvasRenderer), typeof(Image), typeof(Scrollbar));
            track.anchorMin = new Vector2(1f, 0f);
            track.anchorMax = Vector2.one;
            track.offsetMin = new Vector2(-42f, 20f);
            track.offsetMax = new Vector2(-8f, -105f);
            track.GetComponent<Image>().color = Color.clear;
            var rail = Node(track, "Rail", typeof(CanvasRenderer), typeof(Image));
            Stretch(rail);
            rail.offsetMin = new Vector2(14f, 0f);
            rail.offsetMax = new Vector2(-14f, 0f);
            rail.GetComponent<Image>().color = new Color(.25f, .39f, .54f, .35f);
            var handle = Node(rail, "Handle", typeof(CanvasRenderer), typeof(Image));
            Stretch(handle);
            var bar = track.GetComponent<Scrollbar>();
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.handleRect = handle;
            bar.targetGraphic = handle.GetComponent<Image>();
            bar.targetGraphic.color = new Color(.43f, .83f, .97f);
            _scroll.verticalScrollbar = bar;

            foreach (var captain in CaptainService.Definitions)
                AddRow(content, captain, loadPortrait);
        }

        private void AddRow(RectTransform parent, CaptainDefinition captain, Func<string, Sprite> loadPortrait)
        {
            var rect = Node(parent, captain.Id + "Card", typeof(CanvasRenderer), typeof(Image),
                typeof(Button), typeof(LayoutElement));
            var layout = rect.GetComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = RowHeight;
            var button = rect.GetComponent<Button>();
            var image = rect.GetComponent<Image>();
            button.targetGraphic = image;
            var navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;
            button.onClick.AddListener(() => _service.Select(captain.Id));

            var portrait = Node(rect, "Portrait", typeof(CanvasRenderer), typeof(Image));
            Place(portrait, 0f, 0f, 16f, -150f, 17f, 152f);
            var pic = portrait.GetComponent<Image>();
            pic.raycastTarget = false;
            var sprite = string.IsNullOrEmpty(captain.PortraitPath) ? null : loadPortrait(captain.PortraitPath);
            if (sprite != null)
            {
                pic.sprite = sprite;
                pic.color = Color.white;
                pic.preserveAspect = true;
            }
            else
            {
                pic.color = new Color(.035f, .09f, .14f, 1f);
                var badge = Node(portrait, "DutySigil", typeof(CanvasRenderer), typeof(CaptainSigil));
                Stretch(badge);
                badge.GetComponent<CaptainSigil>().Configure(captain.Id);
            }

            var officer = L(captain.Id + "Name", captain.Name);
            var name = Label(rect, "Name", officer, 26, TextAnchor.MiddleLeft);
            Place(name.rectTransform, 0f, 0f, 170f, -414f, 10f, 42f);
            var origin = L(captain.Id + "Origin", captain.Origin);
            var affiliation = Label(rect, "Origin", origin, 18, TextAnchor.MiddleLeft);
            Place(affiliation.rectTransform, 0f, 1f, 426f, 142f, 12f, 40f);
            affiliation.color = new Color(.74f, .82f, .91f);

            var state = Label(rect, "State", "", 19, TextAnchor.MiddleRight);
            Place(state.rectTransform, 1f, 1f, -136f, 26f, 10f, 42f);
            var skill = Label(rect, "Skill", L(captain.Id + "Skill", captain.SkillName), 21, TextAnchor.MiddleLeft);
            Place(skill.rectTransform, 0f, 1f, 170f, 155f, 51f, 35f);
            skill.color = CaptainSigil.Tint(captain.Id);
            if (sprite != null && captain.PortraitPath.StartsWith("Textures/Factions/", StringComparison.Ordinal))
            {
                var note = Label(rect, "Adaptation", L("RosterAdapted", "文明徽记"), 17, TextAnchor.MiddleRight);
                Place(note.rectTransform, 1f, 1f, -150f, 26f, 52f, 34f);
                note.color = new Color(.70f, .76f, .84f);
            }

            var description = Label(rect, "Description", L(captain.Id + "Description", captain.Description),
                18, TextAnchor.UpperLeft);
            Place(description.rectTransform, 0f, 1f, 170f, 24f, 90f, 89f);
            description.color = new Color(.89f, .93f, .97f);
            _rows.Add(new Row { Id = captain.Id, Display = officer, Image = image, State = state, Portrait = sprite });
        }

        private void OnEnable()
        {
            if (_service == null) return;
            _service.Changed += Refresh;
            Refresh(_service.Selected);
            Center(_service.Selected);
        }

        private void OnDisable()
        {
            if (_service != null) _service.Changed -= Refresh;
        }

        private void Refresh(CaptainId id)
        {
            for (int i = 0; i < _rows.Count; ++i)
            {
                var row = _rows[i];
                var current = row.Id == id;
                row.State.text = current ? L("RosterSelected", "已任命") : L("RosterAssign", "任命");
                row.State.color = current ? new Color(.56f, 1f, .75f) : new Color(.85f, .89f, .96f);
                row.Image.color = current ? ThreeBodyUiPalette.PanelSelected : ThreeBodyUiPalette.PanelSoft;
                if (ReUIBootstrap.IsEnabled)
                    ModernGlass.Style(row.Image, current ? DeckSurface.Current : DeckSurface.Row);
                if (current)
                {
                    // Reuse the exact card sprite, even after a re-open or a
                    // selection event. A missing resource must not leave the old face.
                    _currentPortrait.sprite = row.Portrait;
                    _currentPortrait.color = row.Portrait != null ? Color.white : Color.clear;
                    _current.text = L("RosterCurrent", "当值") + " · " + row.Display + "    " + (i + 1) + " / " + _rows.Count;
                }
            }
        }

        // Center only on opening. Selecting a lower row does not jump to page 1.
        private void Center(CaptainId selected)
        {
            _scroll.StopMovement();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
            int index = _rows.FindIndex(r => r.Id == selected);
            float view = _scroll.viewport.rect.height;
            float travel = _scroll.content.rect.height - view;
            float offset = Mathf.Max(0, index) * (RowHeight + Gap) + (RowHeight - view) * .5f;
            _scroll.verticalNormalizedPosition = travel > 0f ? 1f - Mathf.Clamp01(offset / travel) : 1f;
        }

        private static RectTransform Node(Transform parent, string name, params Type[] components)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            foreach (var type in components) go.AddComponent(type);
            return rect;
        }

        private static void Place(RectTransform r, float from, float to, float left, float right, float top, float height)
        {
            r.anchorMin = new Vector2(from, 1f);
            r.anchorMax = new Vector2(to, 1f);
            r.offsetMin = new Vector2(left, -top - height);
            r.offsetMax = new Vector2(-right, -top);
        }

        private static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
        }

        private static Text Label(Transform parent, string name, string value, int size, TextAnchor align)
        {
            var text = Node(parent, name, typeof(CanvasRenderer), typeof(Text)).GetComponent<Text>();
            text.font = ReUITextReadability.BodyFont != null ? ReUITextReadability.BodyFont :
                Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.raycastTarget = false;
            text.fontSize = size;
            text.alignment = align;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.text = value;
            return text;
        }

        private sealed class Row
        {
            public CaptainId Id;
            public string Display;
            public Image Image;
            public Sprite Portrait;
            public Text State;
        }
    }
}
