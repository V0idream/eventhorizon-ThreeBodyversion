using UnityEngine;
using UnityEngine.UI;
using static ReUI.ReUIFlightDeck;

namespace ReUI
{
    internal enum DeckSurface { Auto, Primary, Action, Utility, Window, Popup, Tray, Row, Category, Current, Overlay, Danger, Focus }

    /// <summary>
    /// Keep the standard deck by default. Only explicitly marked menu/settings surfaces project glass.
    /// Uses UGUI's own stencil-compatible material; no screen grab, refraction or blur pass.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ModernGlass : BaseMeshEffect
    {
        private static Sprite _white;
        public bool Elevated;
        public bool Dense;
        internal DeckSurface Role;
        private HoloGlassKind _projection;
        private bool _presented;
        private Coroutine _entrance;
        private float _phase = -1f;

        internal static void Project(Image image, HoloGlassKind style)
        {
            // No new image, material, target, canvas channel, or raycast participant.
            if (Protected(image) || !image.TryGetComponent<ModernGlass>(out var surface) ||
                surface.Role == DeckSurface.Overlay || surface.Role == DeckSurface.Focus) return;
            if (surface._projection == style) return;
            surface._projection = style;
            image.SetVerticesDirty();
            surface.ShowOnce();
        }

        private void ShowOnce()
        {
            if (_presented || !ReUIHoloGlass.HasSweep(_projection) || !Application.isPlaying ||
                !isActiveAndEnabled || !graphic || !graphic.isActiveAndEnabled) return;
            _presented = true;
            if (!ReUIHoloControls.ReduceMotion) _entrance = StartCoroutine(Entrance());
        }

        private System.Collections.IEnumerator Entrance()
        {
            // Animators may open with a hidden parent. Wait briefly without extending the
            // page transition. Repeated Bootstrap passes and theme updates do not replay it.
            float until = Time.unscaledTime + .85f;
            do { yield return null; }
            while (graphic && graphic.canvasRenderer.GetInheritedAlpha() < .08f && Time.unscaledTime < until);
            float start = Time.unscaledTime;
            while (graphic && graphic.isActiveAndEnabled && !ReUIHoloControls.ReduceMotion)
            {
                _phase = (Time.unscaledTime - start) / ReUIHoloGlass.Duration;
                if (_phase >= 1f) break;
                graphic.SetVerticesDirty();
                yield return null;
            }
            _phase = -1f;
            _entrance = null;
            if (graphic) graphic.SetVerticesDirty();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            ReUIPalette.ThemeChanged += OnThemeChanged;
            ShowOnce();
        }

        protected override void OnDisable()
        {
            ReUIPalette.ThemeChanged -= OnThemeChanged;
            if (_entrance != null) StopCoroutine(_entrance);
            _entrance = null;
            _phase = -1f;
            base.OnDisable();
        }

        private void OnThemeChanged(Color color) { if (graphic != null) graphic.SetVerticesDirty(); }

        private static Sprite White
        {
            get
            {
                if (_white == null)
                {
                    var texture = Texture2D.whiteTexture;
                    _white = Sprite.Create(texture, new Rect(0,0,texture.width,texture.height), Vector2.one * .5f, 100);
                    _white.name = "ReUI blank";
                    _white.hideFlags = HideFlags.HideAndDontSave;
                }
                return _white;
            }
        }

        private static bool Protected(Image image) => image == null || image.type == Image.Type.Filled ||
            image.GetComponent<Mask>() != null || image.GetComponent<RectMask2D>() != null;

        internal static void Style(Image image, DeckSurface role)
        {
            if (Protected(image)) return;
            Apply(image, role == DeckSurface.Window || role == DeckSurface.Popup || role == DeckSurface.Tray);
            var surface = image.GetComponent<ModernGlass>();
            surface.Role = role;
            image.SetVerticesDirty();
        }

        public static void Apply(Image image, bool elevated = false)
        {
            if (Protected(image)) return;
            if (image.transform.parent != null && image.transform.parent.GetComponent<LayoutGroup>() != null &&
                image.GetComponent<LayoutGroup>() == null && image.GetComponent<ContentSizeFitter>() == null &&
                image.GetComponent<LayoutElement>() == null)
            {
                // Never freeze child-driven content heights to a sprite's intrinsic size.
                var width = image.preferredWidth;
                var height = image.preferredHeight;
                var layout = image.gameObject.AddComponent<LayoutElement>();
                layout.preferredWidth = width;
                layout.preferredHeight = height;
            }
            var glass = image.GetComponent<ModernGlass>() ?? image.gameObject.AddComponent<ModernGlass>();
            glass.Elevated = elevated;
            if (image.sprite != White) image.sprite = White;
            if (image.overrideSprite != White) image.overrideSprite = null;
            image.type = Image.Type.Simple;
            image.preserveAspect = false;
            image.material = null;
            foreach (var shadow in image.GetComponents<Shadow>()) shadow.enabled = false;
            image.SetVerticesDirty();
        }

        public static void ApplyCanvas(Canvas canvas)
        {
            if (canvas == null || canvas.renderMode == RenderMode.WorldSpace) return;
            foreach (var image in canvas.GetComponentsInChildren<Image>(true))
            {
                if (Protected(image)) continue;
                if (image.GetComponent<ModernGlass>() is ModernGlass existing)
                {
                    Apply(image, existing.Elevated);
                    continue;
                }
                // Color swatches, selection markers and actual content artwork must remain real sprites.
                if (!image.enabled || image.name == "Preview" || image.name == "Selection" ||
                    image.name == "Handle" || image.name == "Class" || image.name == "Rank") continue;
                var control = image.GetComponent<Button>();
                var solid = control && control.targetGraphic == image && image.sprite == null &&
                    control.GetComponentInChildren<Text>(true) != null;
                if (!solid && (image.type != Image.Type.Sliced || image.sprite == null || image.sprite.border == Vector4.zero)) continue;
                var rect = image.rectTransform.rect;
                if (rect.width < 32 || rect.height < 28 || image.GetComponentInParent<Slider>(true) ||
                    image.GetComponentInParent<Scrollbar>(true)) continue;
                var toggle = image.GetComponentInParent<Toggle>(true);
                if (toggle != null && toggle.graphic == image) continue;
                var button = image.GetComponentInParent<Button>(true);
                // On this prefab the overlaid target is itself a foreground. Painting it
                // as an opaque button would hide both the icon and the localized label.
                bool overlay = (image.name == "Focus" || image.name == "Highlight" ||
                    (button && button.targetGraphic == image && button.transform != image.transform));
                Apply(image, !button && !toggle);
                var surface = image.GetComponent<ModernGlass>();
                if (overlay)
                    surface.Role = DeckSurface.Overlay;
                else if (!button && !toggle)
                {
                    var window = image.GetComponentInParent<Gui.Windows.AnimatedWindowBase>(true);
                    if (window != null)
                    {
                        var name = window.name.ToLowerInvariant();
                        surface.Dense = name.Contains("dialog") || name.Contains("message") || name.Contains("description");
                    }
                }
                if (button && button.targetGraphic == image && button.transition == Selectable.Transition.SpriteSwap)
                {
                    button.transition = Selectable.Transition.ColorTint;
                    var colors = ColorBlock.defaultColorBlock;
                    colors.highlightedColor = new Color(1f,1f,1f,1f);
                    colors.pressedColor = new Color(.68f,.78f,.87f,1f);
                    colors.selectedColor = new Color(.82f,.94f,1f,1f);
                    colors.disabledColor = new Color(.5f,.55f,.62f,.65f);
                    button.colors = colors;
                }
            }
            ModernIconMap.Apply(canvas);
            foreach (var button in canvas.GetComponentsInChildren<Button>(true))
                foreach (var label in button.GetComponentsInChildren<Text>(true))
                {
                    foreach (var outline in label.GetComponents<Outline>()) outline.enabled = false;
                    if (button.GetComponent<ReUIDeckFocus>() == null &&
                        label.color.b > label.color.r * 1.2f && label.color.g > label.color.r * 1.2f)
                        label.color = Alpha(ReUIFlightDeck.Text, label.color.a);
                }
            ReUITextReadability.Apply(canvas);
        }

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive()) return;
            mesh.Clear();
            var rect = graphic.rectTransform.rect;
            var source = graphic.color;
            if (source.a <= .001f || rect.width < 3 || rect.height < 3) return;
            var accent = Accent;
            if (Role == DeckSurface.Auto)
            {
                if (source.r > source.b * 1.6f && source.r > source.g * 1.5f) accent = ReUIPalette.AccentRed;
                else if (source.g > source.r * 1.6f && source.g > source.b * 1.2f) accent = ReUIPalette.AccentGreen;
            }
            var role = Role == DeckSurface.Auto ? Dense ? DeckSurface.Popup :
                Elevated ? DeckSurface.Window : DeckSurface.Action : Role;
            float margin = Role == DeckSurface.Auto && !Elevated && rect.width > 40 && rect.height > 40 ? 2.5f : 0f;
            rect = Inset(rect,margin);
            if (_projection != HoloGlassKind.None && role != DeckSurface.Overlay && role != DeckSurface.Focus &&
                rect.width >= 18f && rect.height >= 16f)
            {
                ReUIHoloGlass.Draw(mesh, rect, _projection, accent, _phase);
                return;
            }
            var fill = Raised;
            var stroke = Color.Lerp(Raised, accent, .24f);
            float edge = 1.1f, radius = 9;
            switch (role)
            {
                case DeckSurface.Primary: fill=accent; stroke=Color.Lerp(accent,Color.white,.40f); radius=12; break;
                case DeckSurface.Danger: fill=Color.Lerp(Surface, ReUIPalette.AccentRed,.21f); stroke=Color.Lerp(fill,ReUIPalette.AccentRed,.60f); break;
                case DeckSurface.Window: fill=Alpha(Surface,.95f); stroke=Alpha(Quiet,.36f); radius=12; break;
                case DeckSurface.Popup: fill=Alpha(Surface,.993f); stroke=Alpha(Quiet,.55f); radius=14; break;
                case DeckSurface.Tray: fill=Alpha(Ink,.76f); stroke=Alpha(Quiet,.22f); radius=6; break;
                case DeckSurface.Row: fill=Alpha(Raised,.72f); stroke=Alpha(Quiet,.18f); radius=4; break;
                case DeckSurface.Category: fill=Alpha(Raised,.93f); stroke=Alpha(Quiet,.20f); radius=5; break;
                case DeckSurface.Current: fill=Color.Lerp(Raised,accent,.18f); stroke=Alpha(accent,.75f); radius=5; break;
                case DeckSurface.Utility: fill=Alpha(Surface,.84f); stroke=Alpha(Quiet,.27f); radius=8; break;
                case DeckSurface.Focus: stroke=accent; fill=Alpha(accent,.08f); edge=2; radius=7; break;
                case DeckSurface.Overlay:
                    stroke=Alpha(accent,source.a*.80f); fill=Alpha(accent,source.a*.15f); radius=6; break;
                default: fill=Alpha(Color.Lerp(Raised,accent,.067f),.96f); break;
            }
            if (Role == DeckSurface.Auto && role != DeckSurface.Overlay)
            {
                float opacity = Mathf.Clamp(source.a * 2.25f, Dense ? .99f : Elevated ? .90f : .76f, 1f);
                fill.a *= opacity;
                stroke.a *= opacity;
            }
            Frame(mesh, rect, Mathf.Min(radius, Mathf.Min(rect.width,rect.height)*.21f), edge, stroke, fill);
        }

        private static Rect Inset(Rect r,float amount) =>
            new(r.x+amount,r.y+amount,r.width-amount*2,r.height-amount*2);

        // A single continuous perimeter strip, not two full overlapping translucent quads.
        // 25 vertices per surface instead of three nested 52-segment rounded passes.
        private static void Frame(VertexHelper mesh,Rect r,float cut,float edge,Color stroke,Color fill)
        {
            edge = Mathf.Min(edge, Mathf.Min(r.width,r.height)*.18f);
            var inside = Inset(r,edge);
            var bore = Mathf.Max(.1f, cut-edge*.60f);
            mesh.AddVert(r.center,fill,Vector2.zero);
            for (int i=0; i<8; ++i)
            {
                Vector2 outer = Point(r,cut,i), inner = Point(inside,bore,i);
                mesh.AddVert(outer,stroke,Vector2.zero);
                mesh.AddVert(inner,stroke,Vector2.zero);
                mesh.AddVert(inner,fill,Vector2.zero);
            }
            for (int i=0; i<8; ++i)
            {
                int a=1+i*3, b=1+((i+1)%8)*3;
                mesh.AddTriangle(a,b,b+1);
                mesh.AddTriangle(a,b+1,a+1);
                mesh.AddTriangle(0,a+2,b+2);
            }
        }

        private static Vector2 Point(Rect r,float cut,int i) => i switch
        {
            0 => new Vector2(r.xMin+cut,r.yMax),
            1 => new Vector2(r.xMax-cut,r.yMax),
            2 => new Vector2(r.xMax,r.yMax-cut),
            3 => new Vector2(r.xMax,r.yMin+cut),
            4 => new Vector2(r.xMax-cut,r.yMin),
            5 => new Vector2(r.xMin+cut,r.yMin),
            6 => new Vector2(r.xMin,r.yMin+cut),
            _ => new Vector2(r.xMin,r.yMax-cut)
        };
    }
}
