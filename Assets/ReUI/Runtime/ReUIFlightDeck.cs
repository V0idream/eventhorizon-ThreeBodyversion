using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace ReUI
{
    // The deck is a presentation layer, not a second theme or an input router.
    // Keep the stored accent intact, including a player's very dark/custom selection.
    internal static class ReUIFlightDeck
    {
        internal static readonly Color Ink = new(.025f, .052f, .080f);
        internal static readonly Color Surface = new(.046f, .077f, .115f);
        internal static readonly Color Raised = new(.088f, .132f, .181f);
        internal static readonly Color Text = new(.938f, .965f, .990f);
        internal static readonly Color Soft = new(.707f, .778f, .846f);
        internal static readonly Color Quiet = new(.571f, .657f, .745f);

        internal static Color Accent
        {
            get
            {
                if (!ReUIPalette.HasCustomThemeColor) return new Color(.490f, .883f, .935f);
                Color c = ReUIPalette.ThemeColor;
                float light = c.r * .213f + c.g * .715f + c.b * .072f;
                return light >= .71f ? c : Color.Lerp(c, Color.white, (.71f - light) / (1f - light));
            }
        }

        internal static Color Alpha(Color c, float alpha) => ReUIPalette.WithAlpha(c, alpha);

        internal static void Stretch(RectTransform rect, float left=0, float bottom=0, float right=0, float top=0)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        internal static void Place(RectTransform rect, float x, float y, float w, float h,
            float anchorX=0, float anchorY=1, float pivotX=0, float pivotY=1)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(anchorX, anchorY);
            rect.pivot = new Vector2(pivotX, pivotY);
            rect.sizeDelta = new Vector2(w, h);
            rect.anchoredPosition = new Vector2(x, y);
        }

        // IgnoreLayout and raycastTarget=false keep ornaments out of both layout and hit testing.
        internal static T Ornament<T>(Transform parent, string name) where T : Graphic
        {
            var existing = parent.Find(name);
            if (existing != null) return existing.GetComponent<T>();
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(LayoutElement));
            go.layer = parent.gameObject.layer;
            go.GetComponent<LayoutElement>().ignoreLayout = true;
            go.transform.SetParent(parent, false);
            var item = go.AddComponent<T>();
            item.raycastTarget = false;
            return item;
        }

        internal static Text Label(Transform parent, string name, string value, int size, Color color,
            TextAnchor alignment = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal)
        {
            var text = Ornament<Text>(parent, name);
            text.text = value;
            Typeset(text, size, color, alignment, style);
            return text;
        }

        internal static void Typeset(Text text, int size, Color color, TextAnchor alignment,
            FontStyle style = FontStyle.Normal)
        {
            if (text == null) return;
            var font = ReUITextReadability.BodyFont;
            if (font != null) text.font = font;
            else if (text.font == null) text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.color = color;
            text.alignment = alignment;
            text.fontSize = size;
            text.fontStyle = style;
            text.resizeTextForBestFit = true;
            text.resizeTextMaxSize = size;
            text.resizeTextMinSize = Mathf.Min(18, size);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            foreach (var shadow in text.GetComponents<Shadow>()) shadow.enabled = false;
        }

        internal static ReUIIconGraphic Glyph(Transform parent, string name, ReUIIconKind kind, Color c)
        {
            var glyph = Ornament<ReUIIconGraphic>(parent, name);
            glyph.Kind = kind;
            glyph.color = c;
            if (!glyph.gameObject.activeSelf) glyph.gameObject.SetActive(true);
            return glyph;
        }

        internal static ReUIDeckGraphic Decor(Transform parent, string name, ReUIDeckMotif motif, Color c)
        {
            var item = Ornament<ReUIDeckGraphic>(parent, name);
            item.Motif = motif;
            item.color = c;
            item.SetVerticesDirty();
            return item;
        }

        internal static void Focus(Selectable target, bool onLight=false)
        {
            if (target == null) return;
            var frame = Decor(target.transform, "Deck focus", ReUIDeckMotif.Focus, onLight ? Ink : Accent);
            Stretch(frame.rectTransform, 2, 2, 2, 2);
            frame.rectTransform.SetAsLastSibling();
            var state = target.GetComponent<ReUIDeckFocus>() ?? target.gameObject.AddComponent<ReUIDeckFocus>();
            state.Bind(target, frame);
        }

        internal static void Actuator(Selectable target, Image image, DeckSurface role)
        {
            if (target == null || image == null) return;
            ModernGlass.Style(image, role);
            if (target.targetGraphic == null) target.targetGraphic = image;
            if (target.targetGraphic == image && target.transition != Selectable.Transition.Animation)
            {
                var c = target.colors;
                c.normalColor = Color.white;
                c.selectedColor = c.highlightedColor = new Color(.94f, .98f, 1f, 1f);
                c.pressedColor = new Color(.75f, .82f, .89f, 1f);
                c.disabledColor = new Color(.64f, .69f, .76f, .65f);
                c.colorMultiplier = 1f;
                c.fadeDuration = .085f;
                target.transition = Selectable.Transition.ColorTint;
                target.colors = c;
            }
            Focus(target, role == DeckSurface.Primary);
        }

        internal static LayoutElement RowSize(Transform item, float width, float minHeight, float height)
        {
            var size = item.GetComponent<LayoutElement>() ?? item.gameObject.AddComponent<LayoutElement>();
            size.layoutPriority = 5;
            size.minWidth = size.preferredWidth = width;
            size.flexibleWidth = size.flexibleHeight = 0;
            size.minHeight = minHeight;
            size.preferredHeight = height;
            return size;
        }

        // A legacy focus sprite may be the transition target; keep it translucent and
        // leave the Toggle's native on/off animation in charge of its own Graphic.
        internal static void StyleRail(Selectable action, DeckSurface role)
        {
            var root = action.transform;
            var bg = root.Find("Background")?.GetComponent<Image>() ?? root.GetComponent<Image>();
            var overlay = root.Find("Focus")?.GetComponent<Image>();
            if (overlay && overlay != bg)
            {
                ModernGlass.Style(overlay,DeckSurface.Overlay);
                overlay.color = Alpha(Accent,.26f);
            }
            if (bg) Actuator(action,bg,role);
            else Focus(action);
            var icon = root.Find("Icon")?.GetComponent<Image>();
            if (!icon) return;
            Color tint = role == DeckSurface.Danger ? new Color(1f,.63f,.60f) : Accent;
            icon.color = tint;
            foreach (var glyph in icon.GetComponentsInChildren<ReUIIconGraphic>(true))
                glyph.color = tint;
        }

        // Convert only the unsafe insets; do not rescale any camera, drag surface or world-space canvas.
        internal static Vector4 Insets(RectTransform canvas)
        {
            if (canvas == null || Screen.width <= 0 || Screen.height <= 0) return Vector4.zero;
            Rect safe = Screen.safeArea;
            if (safe.width <= 0 || safe.height <= 0) return Vector4.zero;
            float sx = canvas.rect.width / Screen.width, sy = canvas.rect.height / Screen.height;
            return new Vector4(Mathf.Max(0, safe.xMin * sx), Mathf.Max(0, safe.yMin * sy),
                Mathf.Max(0, (Screen.width - safe.xMax) * sx), Mathf.Max(0, (Screen.height - safe.yMax) * sy));
        }
    }

    // Observe existing focus/hover only. Never take over selection, dragging, onClick, or navigation.
    [DisallowMultipleComponent]
    internal sealed class ReUIDeckFocus : MonoBehaviour, ISelectHandler, IDeselectHandler,
        IPointerEnterHandler, IPointerExitHandler
    {
        private Selectable _target;
        private ReUIDeckGraphic _frame;
        private Toggle _toggle;
        private bool _selected, _over;

        internal void Bind(Selectable target, ReUIDeckGraphic frame)
        {
            _target = target;
            _frame = frame;
            _toggle = target as Toggle;
            Listen();
        }

        private void OnEnable() => Listen();
        private void OnDisable()
        {
            if (_toggle) _toggle.onValueChanged.RemoveListener(Changed);
            _selected = _over = false;
            if (_frame) _frame.enabled = false;
        }

        private void Listen()
        {
            if (!_target || !isActiveAndEnabled)
            {
                if (_frame) _frame.enabled = false;
                return;
            }
            if (_toggle)
            {
                _toggle.onValueChanged.RemoveListener(Changed);
                _toggle.onValueChanged.AddListener(Changed);
            }
            _selected = EventSystem.current && EventSystem.current.currentSelectedGameObject == gameObject;
            UpdateFrame();
        }

        private void Changed(bool _) => UpdateFrame();
        public void OnSelect(BaseEventData _) { _selected = true; UpdateFrame(); }
        public void OnDeselect(BaseEventData _) { _selected = false; UpdateFrame(); }
        public void OnPointerEnter(PointerEventData _) { _over = true; UpdateFrame(); }
        public void OnPointerExit(PointerEventData _) { _over = false; UpdateFrame(); }
        private void UpdateFrame()
        {
            if (!_frame || !_target) return;
            bool active = _toggle && _toggle.isOn;
            _frame.enabled = active || (_target.IsInteractable() && (_selected || _over));
            _frame.Motif = active ? ReUIDeckMotif.Current : ReUIDeckMotif.Focus;
            _frame.SetVerticesDirty();
        }
    }

    internal enum ReUIDeckMotif { Rule, Focus, Current, Brackets, Orbit, FadeLeft, FadeRight, FadeBottom, Tab, Index }

    // Crisp vector details stay independent of texture scale and do not require a capture shader.
    internal sealed class ReUIDeckGraphic : MaskableGraphic
    {
        internal ReUIDeckMotif Motif;
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            float w = rect.width, h = rect.height;
            if (w < 1 || h < 1) return;
            var c = color;
            var zero = ReUIFlightDeck.Alpha(c, 0);
            void Line(float x1, float y1, float x2, float y2, float size, Color tint)
            {
                var a = new Vector2(x1,y1) + rect.min;
                var b = new Vector2(x2,y2) + rect.min;
                var d = (b-a).normalized;
                var n = new Vector2(-d.y,d.x)*(.5f*size);
                int i = mesh.currentVertCount;
                mesh.AddVert(a-n,tint,Vector2.zero); mesh.AddVert(a+n,tint,Vector2.zero);
                mesh.AddVert(b+n,tint,Vector2.zero); mesh.AddVert(b-n,tint,Vector2.zero);
                mesh.AddTriangle(i,i+1,i+2); mesh.AddTriangle(i,i+2,i+3);
            }
            void Fill(Color a, Color b, Color d, Color e)
            {
                int i = mesh.currentVertCount;
                mesh.AddVert(rect.min,a,Vector2.zero);
                mesh.AddVert(new Vector2(rect.xMin,rect.yMax),b,Vector2.zero);
                mesh.AddVert(rect.max,d,Vector2.zero);
                mesh.AddVert(new Vector2(rect.xMax,rect.yMin),e,Vector2.zero);
                mesh.AddTriangle(i,i+1,i+2); mesh.AddTriangle(i,i+2,i+3);
            }
            switch (Motif)
            {
                case ReUIDeckMotif.FadeLeft: Fill(c,c,zero,zero); break;
                case ReUIDeckMotif.FadeRight: Fill(zero,zero,c,c); break;
                case ReUIDeckMotif.FadeBottom: Fill(c,zero,zero,c); break;
                case ReUIDeckMotif.Current:
                    var low = ReUIFlightDeck.Alpha(c,.14f);
                    Fill(low,low,zero,zero);
                    Line(3,8,3,h-8,4,c);
                    break;
                case ReUIDeckMotif.Brackets:
                case ReUIDeckMotif.Focus:
                    float arm = Mathf.Min(Motif == ReUIDeckMotif.Brackets ? 23 : 12, Mathf.Min(w,h)*.24f);
                    for (int i=0; i<4; ++i)
                    {
                        float x = i%2==0 ? 2 : w-2, y = i<2 ? 2 : h-2;
                        Line(x,y,x+(i%2==0 ? arm : -arm),y,2.5f,c);
                        Line(x,y,x,y+(i<2 ? arm : -arm),2.5f,c);
                    }
                    break;
                case ReUIDeckMotif.Tab:
                    Line(1,h*.23f,1,h*.77f,3,c);
                    break;
                case ReUIDeckMotif.Index:
                    Line(0,.5f,Mathf.Min(w,52),.5f,1.5f,c);
                    Line(Mathf.Min(w,52),.5f,w,.5f,1,ReUIFlightDeck.Alpha(c,.22f));
                    break;
                case ReUIDeckMotif.Orbit:
                    // Three suns in tilted, inclined orbits. A logo, not a simulation readout.
                    float r = Mathf.Min(w,h);
                    for (int j=0; j<3; ++j)
                    {
                        float angle = Mathf.PI * j / 3f + .33f;
                        float cs=Mathf.Cos(angle), sn=Mathf.Sin(angle);
                        Vector2 At(float a)
                        {
                            float x=Mathf.Cos(a)*r*.48f, y=Mathf.Sin(a)*r*.18f;
                            return new Vector2(w*.5f+x*cs-y*sn,h*.5f+x*sn+y*cs);
                        }
                        var start = At(0);
                        for (int i=1;i<=48;++i)
                        {
                            var end = At(i * Mathf.PI / 24f);
                            Line(start.x,start.y,end.x,end.y,Mathf.Max(1,r*.020f),ReUIFlightDeck.Alpha(c,.76f));
                            start=end;
                        }
                        var point=At(j*2f+.54f);
                        Line(point.x-r*.045f,point.y,point.x+r*.045f,point.y,r*.09f,c);
                    }
                    break;
                default: Fill(c,c,c,c); break;
            }
        }
    }
}
