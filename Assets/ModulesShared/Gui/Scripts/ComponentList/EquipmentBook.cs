using System;
using Constructor;
using GameDatabase.DataModel;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Part = GameDatabase.DataModel.Component;

namespace Gui.ComponentList
{
    // The binding is attached to an existing details icon, not to an inventory
    // object. A pooled cell can change identity; rebinding closes its old book.
    // All visuals use UI geometry and the game's existing CJK font.
    public sealed class EquipmentBook : MonoBehaviour
    {
        private static EquipmentBook _active;
        private RectTransform _buttonRoot;
        private RectTransform _headerSlot;
        public RectTransform TouchTarget => _buttonRoot;
        private RectTransform _dimmer;
        private Text _sample;
        private EquipmentLeaf _data;
        private GameObject _previous;
        private int _shipTier;
        private int _cells;
        private bool _shipScaled;
        private bool _binding;
        private string _atlasTitle;
        // No inventory or fabricated hull is needed when opening a catalogue article.
        // A dedicated instance belongs to the atlas overlay, never to a pooled inventory icon.
        internal bool AtlasPageOpen => _active == this && _dimmer != null;
        internal void ReadFromAtlas(EquipmentLeaf leaf, Text sample, string displayTitle, bool shipScaled)
        {
            if (leaf == null || sample == null || _dimmer) return;
            _sample = sample;
            _data = leaf;
            _atlasTitle = displayTitle ?? leaf.Title;
            _cells = _shipTier = 0;
            _shipScaled = shipScaled;
            Open();
        }
        private RectTransform _safe, _guide, _content, _rail, _thumb;
        private ScrollRect _reader;
        private Vector2 _displaySize, _pixelSize;
        private UnityEngine.Rect _safeInsets;
        private float _visibleFraction;
        private bool _layingOut;

        public static void Bind(Image icon, Text label, Part part, int hullCells = 0, int hullTier = 0)
        {
            if (icon == null) return;
            int id = part == null ? 0 : part.Id.Value;
            Apply(icon, label, EquipmentCatalog.Lookup(id, part?.Name), hullCells, hullTier,
                part?.Device != null && part.Device.Stats.ScaleEnergyWithShipSize);
        }

        public static void BindBay(Image icon, Text label, Satellite bay)
        {
            if (icon == null) return;
            Apply(icon, label, EquipmentCatalog.Lookup(bay == null ? 0 : -bay.Id.Value, bay?.Name), 0, 0, false);
        }

        public static void BindTechnology(Image icon, Text label, Technology tech)
        {
            switch (tech)
            {
                case Technology_Component part: Bind(icon, label, part.Component); break;
                case Technology_Satellite bay: BindBay(icon, label, bay.Satellite); break;
                default: Clear(icon); break;
            }
        }

        public static void Clear(Image icon)
        {
            if (icon != null && icon.TryGetComponent<EquipmentBook>(out var book)) book.Set(null, null, 0, 0, false);
        }

        private static void Apply(Image icon, Text label, EquipmentLeaf page, int cells, int tier, bool scaled)
        {
            if (page == null || label == null) { Clear(icon); return; }
            if (!icon.TryGetComponent<EquipmentBook>(out var book))
                book = icon.gameObject.AddComponent<EquipmentBook>();
            book.Set(page, label, cells, tier, scaled);
        }

        private void Set(EquipmentLeaf page, Text sample, int cells, int tier, bool scaled)
        {
            if (_data != page || _shipTier != tier || _cells != cells || _shipScaled != scaled) Close();
            _data = page;
            _sample = sample;
            _shipTier = tier;
            _cells = cells;
            _shipScaled = scaled;
            if (page == null)
            {
                if (_buttonRoot) _buttonRoot.gameObject.SetActive(false);
                if (_headerSlot) _headerSlot.gameObject.SetActive(false);
                return;
            }
            if (_buttonRoot == null) MakeButton();
            _buttonRoot.gameObject.SetActive(true);
            if (_headerSlot) _headerSlot.gameObject.SetActive(isActiveAndEnabled);
            Position();
        }

        // The ship editor has a full-rect drag target above its detail pane.
        // Give the book its own slot in the header. It follows scrolling and
        // does not rotate with the component or obscure the product icon.
        public void PlaceInHeader(RectTransform header)
        {
            if (!_buttonRoot || !header || !header.TryGetComponent<HorizontalLayoutGroup>(out var layout)) return;
            if (!_headerSlot)
            {
                _headerSlot=Node("EquipmentBookSlot",header);
                // Only this dedicated button escapes the read-only item's
                // authored CanvasGroup. Masking and drag on the rest remain.
                var group=_headerSlot.gameObject.AddComponent<CanvasGroup>();
                group.interactable=true;
                group.blocksRaycasts=true;
                group.ignoreParentGroups=true;
                var slot=_headerSlot.gameObject.AddComponent<LayoutElement>();
                slot.minWidth=slot.preferredWidth=70-Mathf.Min(0f,layout.spacing);
                slot.minHeight=slot.preferredHeight=70;
                slot.flexibleWidth=0f;
                _buttonRoot.SetParent(_headerSlot,false);
                _buttonRoot.anchorMin=_buttonRoot.anchorMax=_buttonRoot.pivot=new Vector2(.5f,.5f);
                _buttonRoot.anchoredPosition=new Vector2(-Mathf.Min(0f, layout.spacing)*.5f,0f);
                _buttonRoot.localRotation=Quaternion.identity;
                _buttonRoot.localScale=Vector3.one;
                _buttonRoot.sizeDelta=new Vector2(62f,62f);
            }
            _headerSlot.gameObject.SetActive(isActiveAndEnabled && _data!=null);
        }

        private void OnEnable() { if (_headerSlot) _headerSlot.gameObject.SetActive(_data!=null); Position(); }
        private void OnDisable() { if (_headerSlot && _headerSlot.gameObject.activeInHierarchy) _headerSlot.gameObject.SetActive(false); Close(); }
        private void OnDestroy() { Canvas.preWillRenderCanvases-=AdjustToScreen; if (_headerSlot && _headerSlot.gameObject.activeInHierarchy) Destroy(_headerSlot.gameObject); }
        private void OnRectTransformDimensionsChange() { Position(); }

        private static readonly Color Ink = new Color(.028f,.068f,.105f,.99f);
        private static readonly Color Edge = new Color(.16f,.72f,.86f,1f);
        private static readonly Color Paper = new Color(.83f,.965f,1f);
        private static readonly Color Tint = new Color(.075f,.16f,.226f,.995f);
        private static readonly Color Accent = new Color(.40f,.91f,1f);
        private static readonly Color Gold = new Color(1f,.825f,.48f);

        private void Position()
        {
            if (_binding || _headerSlot || !_buttonRoot || _data == null) return;
            _binding = true;
            var icon = (RectTransform)transform;
            // Mounted components can turn by 90 degrees. Keep both the glyph
            // and its corner fixed with respect to the surrounding UI.
            float side = Mathf.Max(1, Mathf.Min(icon.rect.width, icon.rect.height));
            float edge = Mathf.Clamp(side * .43f, 46, 62);
            _buttonRoot.localRotation = Quaternion.Inverse(icon.localRotation);
            _buttonRoot.sizeDelta = new Vector2(edge,edge);
            var offset = new Vector3((side-edge)*.5f, (edge-side)*.5f,0f);
            _buttonRoot.anchoredPosition = (Vector2)(_buttonRoot.localRotation * offset);
            _binding = false;
        }

        private void MakeButton()
        {
            _buttonRoot = Node("EquipmentBookButton",transform);
            _buttonRoot.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            _buttonRoot.anchorMin = _buttonRoot.anchorMax = new Vector2(.5f,.5f);
            PaintButton(_buttonRoot,Edge,Open);
            Panel("Inset",_buttonRoot,Ink,.04f,.04f,.96f,.96f);
            // A book, not a generic info badge: two spread pages, gold bookmark,
            // raised central crease and three dark printed rules per side.
            Panel("LeftCover",_buttonRoot,Edge,.115f,.18f,.493f,.715f,-6);
            Panel("RightCover",_buttonRoot,Edge,.507f,.18f,.885f,.715f,6);
            Panel("LeftPage",_buttonRoot,Paper,.15f,.255f,.478f,.795f,-6);
            Panel("RightPage",_buttonRoot,Paper,.522f,.255f,.85f,.795f,6);
            for (int j = 0; j < 3; ++j)
            {
                float y = .64f - j*.107f;
                Panel("TextL",_buttonRoot,Ink,.198f,y,j==2?.354f:.42f,y+.041f,-6);
                Panel("TextR",_buttonRoot,Ink,.58f,y,j==2?.726f:.802f,y+.041f,6);
            }
            Panel("Bookmark",_buttonRoot,Gold,.66f,.095f,.758f,.343f);
        }

        public static bool DismissActive()
        {
            if (!_active || !_active._dimmer) return false;
            _active.Close();
            return true;
        }

        private void Close()
        {
            if (_active == this) _active = null;
            Canvas.preWillRenderCanvases-=AdjustToScreen;
            if (!_dimmer) return;
            if (_reader) _reader.onValueChanged.RemoveListener(SlideBookmark);
            _reader=null;
            _safe=_guide=_content=_rail=_thumb=null;
            var old = _dimmer;
            _dimmer = null;
            old.gameObject.SetActive(false);
            Destroy(old.gameObject);
            var events = EventSystem.current;
            if (events && !events.alreadySelecting && _previous && _previous.activeInHierarchy)
                events.SetSelectedGameObject(_previous);
            _previous = null;
        }

        private void Open()
        {
            if (_data == null || !_sample || !isActiveAndEnabled || _dimmer) return;
            var parent = GetComponentInParent<Canvas>();
            if (!parent || !parent.rootCanvas) return;
            var root = parent.rootCanvas;
            DismissActive();
            _active = this;
            _previous = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
            _dimmer = Node("EquipmentBookOverlay",root.transform);
            Fit(_dimmer,0,0,1,1);
            _dimmer.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var canvas = _dimmer.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingLayerID = root.sortingLayerID;
            canvas.sortingOrder = 32760;
            _dimmer.gameObject.AddComponent<GraphicRaycaster>();
            var veil = Node("DismissBackdrop",_dimmer);
            Fit(veil,0,0,1,1);
            PaintButton(veil,new Color(.002f,.009f,.025f,.81f),Close);
            var safe = Node("Safe",_dimmer);
            var area = Screen.safeArea;
            if (Screen.width>0 && Screen.height>0 && area.width>0 && area.height>0)
                Fit(safe,area.xMin/Screen.width,area.yMin/Screen.height,area.xMax/Screen.width,area.yMax/Screen.height);
            else Fit(safe,0,0,1,1);
            var panel = Node("EquipmentGuide",safe);
            float w = Mathf.Max(1,safe.rect.width), h = Mathf.Max(1,safe.rect.height);
            float factor = Mathf.Min(w/610f,h/528f,Mathf.Max(1f,Mathf.Min(w/1000f,h/790f)));
            float width = Mathf.Min(865, w*.948f/factor);
            float height = Mathf.Min(965,h*.934f/factor);
            panel.anchorMin = panel.anchorMax = new Vector2(.5f,.5f);
            panel.sizeDelta = new Vector2(width,height);
            panel.localScale = new Vector3(factor,factor,1);
            Paint(panel,Ink,true);
            Rect("Rule",panel,Edge,0,0,width,4);
            Rect("Tab",panel,Gold,0,0,106,4);
            Label("Heading",panel,(_atlasTitle==null ? "舰装百科    /    " : "星图百科    /    ")+_data.Group,22,Accent,24,13,width-156,31);
            var title = Label("Title",panel,_atlasTitle ?? _data.Title,36,Paper,22,45,width-150,59);
            title.resizeTextForBestFit=true; title.resizeTextMinSize=23; title.resizeTextMaxSize=36;
            title.alignment=TextAnchor.MiddleLeft;
            var close = Node("Close",panel);
            Size(close,width-116,20,96,69);
            PaintButton(close,Tint,Close);
            Label("CloseLabel",close,_atlasTitle==null ? "关闭" : "返回",26,Paper,0,0,96,69).alignment=TextAnchor.MiddleCenter;
            Rect("Divider",panel,Tint,20,108,width-40,2);

            var scroll = Node("Scroll",panel);
            Size(scroll,12,116,width-24,height-129);
            Paint(scroll,new Color(0,0,0,0),true);
            var view = Node("Viewport",scroll);
            Fit(view,0,0,1,1);
            view.gameObject.AddComponent<RectMask2D>();
            var content = Node("Content",view);
            content.anchorMin = new Vector2(0,1);
            content.anchorMax = new Vector2(1,1);
            content.pivot = new Vector2(.5f,1);
            content.sizeDelta = Vector2.zero;
            content.anchoredPosition = Vector2.zero;
            float x = width-24, y = 4;
            bool guide = _data.Key==0;
            int min = guide ? 0 : _data.MinTier;
            var required = guide ? null : _data.Requirement(_shipTier);
            var body = _data.DisplayMechanism(_shipScaled, _cells);
            var mount = string.IsNullOrEmpty(required) ? _data.Mount : required + "\n" + _data.Mount;
            Section(content,guide ? "如何启用" : "如何生效",body,Accent,x,ref y);
            Section(content,guide ? "怎么操作" : "装配条件",mount,min>_shipTier && _shipTier>0 ? Gold : Accent,x,ref y);
            Section(content,guide ? "实际效果" : "基础数值",_data.Stats,Accent,x,ref y);
            Section(content,guide ? "留意这点" : "如何获得",_data.Route,Gold,x,ref y);
            content.sizeDelta = new Vector2(0,y+9);
            var drag = scroll.gameObject.AddComponent<ScrollRect>();
            drag.horizontal=false; drag.vertical=true; drag.viewport=view; drag.content=content;
            drag.movementType=ScrollRect.MovementType.Clamped; drag.scrollSensitivity=45;
            drag.inertia=true; drag.decelerationRate=.092f; drag.verticalNormalizedPosition=1f;
            _safe=safe; _guide=panel; _reader=drag; _content=content;
            _rail=Rect("ScrollTrack",panel,Tint,width-12,120,5,height-144);
            _thumb=Panel("Position",_rail,Edge,0,0,1,1);
            drag.onValueChanged.AddListener(SlideBookmark);
            _displaySize=Vector2.zero;
            AdjustToScreen();
            Canvas.preWillRenderCanvases+=AdjustToScreen;
        }

        private void SlideBookmark(Vector2 pos)
        {
            if (!_thumb || !_rail.gameObject.activeSelf) return;
            float y=Mathf.Clamp01(pos.y)*(1f-_visibleFraction);
            Fit(_thumb,0,y,1,y+_visibleFraction);
        }

        // The same window may move from a tablet aspect to a narrow phone,
        // or between two scale factors without a change in Screen.width.
        // Reuse the existing widgets; do not close/reopen or lose the scroll.
        private void AdjustToScreen()
        {
            if (_layingOut || !_dimmer || !_guide || !_reader) return;
            var canvasSize=_dimmer.rect.size;
            var pixels=new Vector2(Screen.width,Screen.height);
            var area=Screen.safeArea;
            if (canvasSize.x<1 || canvasSize.y<1 ||
                (canvasSize==_displaySize && pixels==_pixelSize && area==_safeInsets)) return;
            _layingOut=true;
            try
            {
                var oldSpan=_content.rect.height-_reader.viewport.rect.height;
                var fraction=oldSpan>1 ? Mathf.Clamp01(_content.anchoredPosition.y/oldSpan) : 0f;
                _displaySize=canvasSize; _pixelSize=pixels; _safeInsets=area;
                if (pixels.x>0 && pixels.y>0 && area.width>0 && area.height>0)
                    Fit(_safe,area.xMin/pixels.x,area.yMin/pixels.y,area.xMax/pixels.x,area.yMax/pixels.y);
                else Fit(_safe,0,0,1,1);

                float w=Mathf.Max(1,_safe.rect.width),h=Mathf.Max(1,_safe.rect.height);
                float factor=Mathf.Min(w/610f,h/528f,Mathf.Max(1f,Mathf.Min(w/1000f,h/790f)));
                float width=Mathf.Min(865f,w*.948f/factor),height=Mathf.Min(965f,h*.934f/factor);
                _guide.sizeDelta=new Vector2(width,height);
                _guide.localScale=new Vector3(factor,factor,1);
                RectTransform PartOf(string key)=>(RectTransform)_guide.Find(key);
                Size(PartOf("Rule"),0,0,width,4);
                Size(PartOf("Heading"),24,13,width-156,31);
                Size(PartOf("Title"),22,45,width-150,59);
                Size(PartOf("Close"),width-116,20,96,69);
                Size(PartOf("Divider"),20,108,width-40,2);
                Size(PartOf("Scroll"),12,116,width-24,height-129);

                float x=width-24,y=4;
                for (int i=0;i<_content.childCount;i++)
                {
                    var box=(RectTransform)_content.GetChild(i);
                    var value=box.Find("Value").GetComponent<Text>();
                    Size((RectTransform)box.Find("Caption"),26,11,x-54,35);
                    Size(value.rectTransform,23,51,x-56,1);
                    float tall=Mathf.Ceil(value.preferredHeight)+9;
                    value.rectTransform.sizeDelta=new Vector2(x-56,tall);
                    Size(box,5,y,x-12,tall+64);
                    y+=tall+75;
                }
                _content.sizeDelta=new Vector2(0,y+9);
                var span=Mathf.Max(0,y+9-(height-129));
                _reader.StopMovement();
                _content.anchoredPosition=new Vector2(0,fraction*span);
                Size(_rail,width-12,120,5,height-144);
                _rail.gameObject.SetActive(span>1);
                _visibleFraction=Mathf.Clamp((height-129)/(y+9),.05f,1f);
                SlideBookmark(new Vector2(0,1f-fraction));
            }
            finally { _layingOut=false; }
        }

        private void Section(RectTransform target,string name,string text,Color accent,float width,ref float y)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var box = Rect(name,target,Tint,5,y,width-12,1);
            var bar = Rect("Mark",box,accent,11,17,4,25);
            Label("Caption",box,name,23,accent,26,11,width-54,35);
            var value = Label("Value",box,text,26,Paper,23,51,width-56,1);
            value.lineSpacing = 1.14f;
            float tall = Mathf.Ceil(value.preferredHeight)+9;
            value.rectTransform.sizeDelta = new Vector2(width-56,tall);
            box.sizeDelta = new Vector2(width-12,tall+64);
            y += tall+75;
        }

        private Text Label(string key, RectTransform parent,string text,int size,Color color,float x,float y,float w,float h)
        {
            var t=Node(key,parent);Size(t,x,y,w,h);
            var value=t.gameObject.AddComponent<Text>();
            value.font=_sample.font;
            value.fontSize=size;value.color=color;value.raycastTarget=false;
            value.alignment=TextAnchor.UpperLeft;
            value.horizontalOverflow=HorizontalWrapMode.Wrap;
            value.verticalOverflow=VerticalWrapMode.Overflow;
            value.supportRichText=false; value.text=text;
            return value;
        }

        private static RectTransform Node(string name,Transform parent)
        {
            var t=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;
            t.SetParent(parent,false);
            t.gameObject.layer=parent.gameObject.layer;
            return t;
        }

        private static void Size(RectTransform t,float x,float y,float w,float h)
        {
            t.anchorMin=t.anchorMax=t.pivot=new Vector2(0,1);
            t.sizeDelta=new Vector2(w,h); t.anchoredPosition=new Vector2(x,-y);
        }

        private static void Fit(RectTransform t,float x,float y,float right,float top)
        {
            t.anchorMin=new Vector2(x,y); t.anchorMax=new Vector2(right,top);
            t.offsetMin=t.offsetMax=Vector2.zero;
        }

        private static RectTransform Rect(string key,RectTransform parent, Color shade,float x,float y,float w,float h)
        {
            var r=Node(key,parent);Size(r,x,y,w,h);Paint(r,shade,false);return r;
        }

        private static RectTransform Panel(string name,RectTransform parent,Color shade,float left,float bottom,float right,float top,float turn=0)
        {
            var t=Node(name,parent);Fit(t,left,bottom,right,top);
            if (turn != 0) t.localRotation=Quaternion.Euler(0,0,turn);
            Paint(t,shade,false);
            return t;
        }

        private static Image Paint(RectTransform t,Color color,bool intercept)
        {
            var bg=t.gameObject.AddComponent<Image>();bg.color=color;bg.raycastTarget=intercept;return bg;
        }

        private static void PaintButton(RectTransform t,Color color,UnityEngine.Events.UnityAction action)
        {
            var image=Paint(t,color,true);
            var b=t.gameObject.AddComponent<Button>();
            b.targetGraphic=image;
            b.navigation=new Navigation { mode=Navigation.Mode.None };
            b.onClick.AddListener(action);
        }
    }
}
