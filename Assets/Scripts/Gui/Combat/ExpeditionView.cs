using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Gui.Combat
{
    /// <summary>Owns expedition UI only. It never mutates a fleet or pays rewards.</summary>
    public sealed class ExpeditionView : MonoBehaviour
    {
        public sealed class Choice
        {
            public string Title;
            public string Description;
            public Sprite Icon;
            public Action Select;
        }
        private Font _font;
        private Text _objective;
        private Text _collection;
        private Image _progress;
        private GameObject _collectRoot;
        private Text _toast;
        private CanvasGroup _toastGroup;
        private float _toastUntil;
        private GameObject _modal;
        private CanvasGroup _hudGroup;

        public static ExpeditionView Create(Canvas canvas)
        {
            var root = new GameObject("Expedition UI", typeof(RectTransform), typeof(ExpeditionView));
            root.transform.SetParent(canvas.transform, false);
            root.layer = canvas.gameObject.layer;
            var rect = root.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var view = root.GetComponent<ExpeditionView>();
            foreach (var text in canvas.GetComponentsInChildren<Text>(true))
                if (text.font != null) { view._font = text.font; break; }
            view._font ??= Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            view.Build();
            return view;
        }

        private void Build()
        {
            var hud = Panel("Objective", transform, new Vector2(.30f, .89f), new Vector2(.70f, .985f));
            _hudGroup = hud.gameObject.AddComponent<CanvasGroup>();
            _hudGroup.blocksRaycasts = false;
            _objective = Label(hud, "", 21, new Vector2(.03f,.08f), new Vector2(.97f,.92f));
            _objective.alignment = TextAnchor.MiddleLeft;

            var collect = Panel("Collection", transform, new Vector2(.34f,.15f), new Vector2(.66f,.23f));
            _collectRoot = collect.gameObject;
            collect.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
            _collection = Label(collect, "", 22, new Vector2(.03f,.28f), new Vector2(.97f,.98f));
            var track = Panel("Track", collect, new Vector2(.04f,.1f), new Vector2(.96f,.2f));
            _progress = Panel("Progress", track, Vector2.zero, Vector2.one).GetComponent<Image>();
            _progress.color = new Color(.24f,.88f,.92f,1);
            _collectRoot.SetActive(false);

            var toast = Panel("Notification", transform, new Vector2(.30f,.77f), new Vector2(.70f,.86f));
            _toastGroup = toast.gameObject.AddComponent<CanvasGroup>();
            _toastGroup.blocksRaycasts = false;
            _toastGroup.alpha = 0;
            _toast = Label(toast, "", 24, new Vector2(.04f,.05f), new Vector2(.96f,.95f));
        }

        public void SetObjective(string value) { if (_objective.text != value) _objective.text = value; }
        public void Collection(float progress)
        {
            var visible = progress >= 0;
            if (_collectRoot.activeSelf != visible) _collectRoot.SetActive(visible);
            if (!visible) return;
            var label = "采集物资  " + Mathf.RoundToInt(progress * 100) + "%";
            if (_collection.text != label) _collection.text = label;
            _progress.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(progress), 1);
        }
        public void Notify(string text)
        {
            _toast.text = text;
            _toastUntil = Time.unscaledTime + 3f;
            _toastGroup.alpha = 1;
        }
        private void Update()
        {
            if (_toastGroup != null) _toastGroup.alpha = Mathf.Clamp01((_toastUntil - Time.unscaledTime) * 3f);
        }

        public void CloseChoices()
        {
            if (_modal != null)
            {
                _modal.SetActive(false);
                if (Application.isPlaying) Destroy(_modal); else DestroyImmediate(_modal);
            }
            _modal = null;
            if (_hudGroup != null) _hudGroup.alpha = 1;
        }
        public void ShowChoices(string title, string description, IReadOnlyList<Choice> choices)
        {
            CloseChoices();
            _hudGroup.alpha = 0;
            var root = Panel("Decision", transform, Vector2.zero, Vector2.one);
            _modal = root.gameObject;
            // Cover the custom radar while the paused decision is open.
            var canvas = _modal.AddComponent<Canvas>();
            canvas.overrideSorting = true; canvas.sortingOrder = 32010;
            _modal.AddComponent<GraphicRaycaster>();
            root.GetComponent<Image>().color = new Color(.012f,.018f,.035f,.98f);
            root.GetComponent<Image>().raycastTarget = true;
            Label(root, title, 38, new Vector2(.1f,.83f), new Vector2(.9f,.94f));
            var subtitle = Label(root, description, 23, new Vector2(.12f,.71f), new Vector2(.88f,.83f));
            subtitle.color = new Color(.65f,.78f,.85f,1);
            var viewport = Panel("Viewport", root, new Vector2(.12f,.10f), new Vector2(.88f,.69f));
            viewport.GetComponent<Image>().raycastTarget = true;
            viewport.gameObject.AddComponent<RectMask2D>();
            var content = new GameObject("Choices", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(viewport,false);
            var cr = content.GetComponent<RectTransform>();
            cr.anchorMin = new Vector2(0,1); cr.anchorMax = Vector2.one; cr.pivot = new Vector2(.5f,1);
            cr.sizeDelta = Vector2.zero;
            var layout = content.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 12; layout.padding = new RectOffset(10,10,10,10);
            layout.childControlHeight = layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport; scroll.content = cr; scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            var committed = false;
            foreach (var choice in choices)
            {
                var row = Panel("Choice", cr, Vector2.zero, Vector2.one);
                var le = row.gameObject.AddComponent<LayoutElement>(); le.preferredHeight = 116; le.minHeight = 100;
                row.GetComponent<Image>().color = new Color(.06f,.13f,.19f,1);
                row.GetComponent<Image>().raycastTarget = true;
                var button = row.gameObject.AddComponent<Button>();
                button.targetGraphic = row.GetComponent<Image>();
                var colors = button.colors; colors.highlightedColor = new Color(.65f,.95f,1,1);
                colors.pressedColor = new Color(.4f,.65f,.8f,1); button.colors = colors;
                button.onClick.AddListener(() =>
                {
                    if (committed) return;
                    committed = true;
                    CloseChoices(); choice.Select?.Invoke();
                });
                var label = Label(row, choice.Title, 28, new Vector2(.14f,.5f), new Vector2(.96f,.92f));
                label.alignment = TextAnchor.MiddleLeft;
                var detail = Label(row, choice.Description, 20, new Vector2(.14f,.05f), new Vector2(.96f,.5f));
                detail.alignment = TextAnchor.MiddleLeft;
                detail.color = new Color(.68f,.81f,.86f,1);
                if (choice.Icon != null)
                {
                    var icon = Panel("Icon", row, new Vector2(.02f,.12f), new Vector2(.12f,.88f)).GetComponent<Image>();
                    icon.sprite = choice.Icon; icon.color = Color.white; icon.preserveAspect = true;
                }
                else
                {
                    var glyph = new GameObject("Action symbol", typeof(RectTransform), typeof(CanvasRenderer), typeof(ReUI.ReUIIconGraphic));
                    glyph.layer = row.gameObject.layer; glyph.transform.SetParent(row,false);
                    var graphic = glyph.GetComponent<ReUI.ReUIIconGraphic>();
                    graphic.Kind = choice.Title.Contains("维修") ? ReUI.ReUIIconKind.ShipEditor : choice.Title.Contains("撤离") ? ReUI.ReUIIconKind.Back : choice.Title.Contains("打捞") ? ReUI.ReUIIconKind.Equipment : ReUI.ReUIIconKind.Technology;
                    var gr = graphic.rectTransform; gr.anchorMin = new Vector2(.025f,.2f); gr.anchorMax = new Vector2(.115f,.8f); gr.offsetMin = gr.offsetMax = Vector2.zero;
                }
            }
        }

        private RectTransform Panel(string name, Transform parent, Vector2 min, Vector2 max)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.layer = parent.gameObject.layer; go.transform.SetParent(parent,false);
            var rect = go.GetComponent<RectTransform>(); rect.anchorMin = min; rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var image = go.GetComponent<Image>(); image.color = new Color(.02f,.045f,.075f,.9f); image.raycastTarget = false;
            if (name == "Choice" || name == "Objective" || name == "Collection" || name == "Notification")
                ReUI.ModernGlass.Apply(image, name != "Choice");
            return rect;
        }
        private Text Label(Transform parent, string value, int size, Vector2 min, Vector2 max)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            go.layer = parent.gameObject.layer; go.transform.SetParent(parent,false);
            var rect = go.GetComponent<RectTransform>(); rect.anchorMin = min; rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var label = go.GetComponent<Text>(); label.font = _font; label.fontSize = size;
            label.alignment = TextAnchor.MiddleCenter; label.text = value; label.color = Color.white;
            label.raycastTarget = false;
            return label;
        }
    }
}
