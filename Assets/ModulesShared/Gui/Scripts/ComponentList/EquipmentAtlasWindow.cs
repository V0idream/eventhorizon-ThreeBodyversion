using System;
using System.Globalization;
using GameDatabase;
using GameDatabase.Model;
using Services.Localization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Part = GameDatabase.DataModel.Component;
using Satellite = GameDatabase.DataModel.Satellite;

namespace Gui.ComponentList
{
    // No dependence on profile state: the catalogue also works before a blueprint is researched.
    // Definitions in the loaded database must match *both* their ID and authored localization key.
    internal sealed class AtlasIndex
    {
        internal const int Guide = 0, Parts = 1, Special = 2, Bays = 3, All = 4;
        private readonly IDatabase _db;
        private readonly ILocalization _words;
        internal struct Row
        {
            internal EquipmentLeaf Page;
            internal string Title, Code, Subtitle;
            internal bool Scaled;
            internal bool Match(string query)
            {
                if (string.IsNullOrEmpty(query)) return true;
                return Has(Title,query) || Has(Code,query) || Has(Page.Title,query) || Has(Page.Group,query) ||
                    Has(Page.Mount,query) || Has(Page.Mechanism,query) || Has(Page.Stats,query) || Has(Page.Route,query);
            }
            private static bool Has(string value,string term) =>
                !string.IsNullOrEmpty(value) && value.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0;
        }

        private readonly Row[] _visible;
        private Row[] _items;
        internal int Count { get; private set; }
        internal Row At(int i) => _visible[i];

        internal AtlasIndex(IDatabase database, ILocalization words)
        {
            _db = database;
            _words = words;
            _visible = new Row[AtlasGuides.Entries.Length + EquipmentCatalog.ArticleKeys.Length];
        }

        private string LocalTitle(EquipmentLeaf page)
        {
            if (_words!=null && !string.IsNullOrEmpty(page.OriginalName) && page.OriginalName[0]=='$')
            {
                var label = _words.GetString(page.OriginalName);
                if (!string.IsNullOrWhiteSpace(label) && label[0]!='$' && label!=page.OriginalName)
                    return label;
            }
            return page.Title;
        }

        // Materialized once, on the first search or equipment tab. Never instantiate
        // the player's ships, inventory objects, component icons or sprite textures.
        private void Populate()
        {
            if (_items!=null) return;
            var keys=EquipmentCatalog.ArticleKeys;
            _items=new Row[keys.Length];
            for(int i=0;i<keys.Length;i++)
            {
                int key=keys[i];
                bool scaled=false;
                string name;
                if(key<0)
                {
                    var p=_db.GetSatellite(new ItemId<Satellite>(-key));
                    if(p==null || p.Id.Value!=-key) continue;
                    name=p.Name;
                }
                else
                {
                    var p=_db.GetComponent(new ItemId<Part>(key));
                    if(p==null || p.Id.Value!=key) continue;
                    name=p.Name;
                    scaled=p.Device!=null && p.Device.Stats.ScaleEnergyWithShipSize;
                }
                var leaf=EquipmentCatalog.Lookup(key,name);
                if(leaf==null) continue;
                string code=(key<0 ? "S" : "C")+Math.Abs(key).ToString(CultureInfo.InvariantCulture);
                _items[i]=new Row {Page=leaf, Title=LocalTitle(leaf), Code=code, Scaled=scaled,
                    Subtitle=code+"   /   "+leaf.Group};
            }
        }

        // Reserve an exact C/S reference for a single content family. A guide can
        // discuss C1090 or S983, but must not take the place of the requested item.
        private static int Reference(string query)
        {
            if(string.IsNullOrEmpty(query) || query.Length<2 || query.Length>7) return 0;
            bool bay=query[0]=='s' || query[0]=='S';
            if(!bay && query[0]!='C' && query[0]!='c' && query[0]!='#') return 0;
            int key=0;
            for(int i=1;i<query.Length;i++)
            {
                int digit=query[i]-'0';
                if(digit<0 || digit>9) return 0;
                key=key*10+digit;
            }
            // One/two-digit prefixes remain type-ahead, not full ship-part codes.
            return query.Length>=4 ? (bay ? -key : key) : 0;
        }

        internal int Select(int tab,string query)
        {
            Count=0;
            int reference=Reference(query), exact=-1;
            if(tab==Guide || (tab==All && reference==0))
                foreach(var guide in AtlasGuides.Entries)
                    if(guide.Match(query)) _visible[Count++]=guide;
            if(tab==Guide) return Count;
            Populate();
            for(int i=0;i<_items.Length;i++)
            {
                var item=_items[i];
                var page=item.Page;
                if(page==null) continue;
                int k=page.Key;
                if(tab==Parts && k<0 || tab==Bays && k>0 || tab==Special && (k<0 || page.MinTier<=0))
                    continue;
                if(reference!=0)
                {
                    if(k!=reference) continue;
                    _visible[0]=item;
                    Count=1;
                    return Count;
                }
                if(!item.Match(query)) continue;
                if(string.Equals(item.Title,query,StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(page.Title,query,StringComparison.OrdinalIgnoreCase)) exact=Count;
                _visible[Count++]=item;
            }
            if(exact>0)
            {
                var match=_visible[exact];
                Array.Copy(_visible,0,_visible,1,exact);
                _visible[0]=match;
            }
            return Count;
        }
    }

    public static class EquipmentAtlas
    {
        private static EquipmentAtlasWindow _active;
        public static bool IsOpen => _active && _active.isActiveAndEnabled;

        public static void Open(Transform anchor, IDatabase db, Action onClosed,
            Text sample=null, ILocalization localization=null)
        {
            if(IsOpen) return;
            var parent=anchor ? anchor.GetComponentInParent<Canvas>() : null;
            var root=parent ? parent.rootCanvas : null;
            if(!root || !root.isActiveAndEnabled || db==null) { onClosed?.Invoke(); return; }
            EquipmentBook.DismissActive();
            var overlay=new GameObject("EquipmentAtlasOverlay",typeof(RectTransform));
            overlay.transform.SetParent(root.transform,false);
            overlay.layer=root.gameObject.layer;
            _active=overlay.AddComponent<EquipmentAtlasWindow>();
            try { _active.Build(anchor,root,db,sample,localization,onClosed); }
            catch { Close(); throw; }
        }

        // Android back and the map's own back button are routed by the map host, once.
        public static bool Back()
        {
            if(!IsOpen) return false;
            if(!_active.DismissReader()) Close();
            return true;
        }
        public static void Close() { if(_active) _active.End(); }
        internal static void Released(EquipmentAtlasWindow owner)
        {
            if(ReferenceEquals(owner,_active)) _active=null;
        }
    }


    public sealed class EquipmentAtlasWindow : MonoBehaviour
    {
        private static readonly Color Ink=new Color(.024f,.055f,.095f,.995f);
        private static readonly Color Paper=new Color(.91f,.96f,1f);
        private static readonly Color CardInk=new Color(.053f,.117f,.174f);
        private static readonly Color Soft=new Color(.62f,.80f,.89f);
        private static readonly Color Edge=new Color(.28f,.855f,.955f);
        private static readonly Color Selected=new Color(.07f,.295f,.36f);
        private static readonly Color Muted=new Color(.069f,.155f,.215f);
        private static readonly Color Gold=new Color(1f,.812f,.47f);
        private static readonly string[] Tabs={"指南","组件","特装","载台","全部"};
        private const int SlotCount=10;
        private struct Slot
        {
            internal RectTransform Rect;
            internal Text Title, Note;
            internal Image Rule;
        }
        private readonly Slot[] _rows=new Slot[SlotCount];
        private readonly Image[] _tabs=new Image[5];
        private readonly Text[] _tabsText=new Text[5];
        private Transform _anchor;
        private RectTransform _overlay,_safe,_panel,_searchBox,_clear,_empty;
        private Text _title, _count, _summary;
        private Button _prev,_next;
        private InputField _search;
        private Font _font;
        private Vector2 _display,_pixels;
        private Rect _area;
        private GameObject _previous;
        private EquipmentBook _reader;
        private AtlasIndex _index;
        private int _page, _tab, _capacity=8;
        private string _query="";
        private Action _onClosed;
        private bool _ended, _laidOut;

        internal void Build(Transform anchor,Canvas root,IDatabase db,Text sample,ILocalization words,Action closed)
        {
            _onClosed=closed;
            _anchor=anchor;
            var events=EventSystem.current;
            _previous=events ? events.currentSelectedGameObject : null;
            _font=sample ? sample.font : null;
            if(!_font)
            {
                var label=root.GetComponentInChildren<Text>(true);
                _font=label ? label.font : null;
            }
            if(!_font) _font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _index=new AtlasIndex(db,words);
            _overlay=(RectTransform)transform;
            Fill(_overlay);
            gameObject.AddComponent<LayoutElement>().ignoreLayout=true;
            var canvas=gameObject.AddComponent<Canvas>();
            canvas.overrideSorting=true;
            canvas.sortingLayerID=root.sortingLayerID;
            canvas.sortingOrder=32750;
            gameObject.AddComponent<GraphicRaycaster>();
            _reader=gameObject.AddComponent<EquipmentBook>();

            var veil=Box("AtlasBackdrop",_overlay,new Color(.004f,.011f,.024f,.82f),true);
            Press(veil,End);
            _safe=Node("AtlasSafe",_overlay);
            _panel=Box("AtlasPanel",_safe,Ink,true).rectTransform;
            _panel.anchorMin=_panel.anchorMax=_panel.pivot=new Vector2(.5f,.5f);
            var line=Box("Line",_panel,Edge,false).rectTransform;
            line.anchorMin=new Vector2(0,1);line.anchorMax=Vector2.one;
            line.offsetMin=new Vector2(0,-3);line.offsetMax=Vector2.zero;
            Place(Box("Pip",_panel,Gold,false).rectTransform,0,0,110,3);
            _title=Label("AtlasTitle",_panel,"星图百科",32,Paper);
            _summary=Label("AtlasHint",_panel,"",19,Soft);
            ActionButton("AtlasClose",_panel,"关闭",End);
            _searchBox=Box("AtlasSearch",_panel,CardInk,true).rectTransform;
            var placeholder=Label("Prompt",_searchBox,"搜索名称、编号或效果",22,Soft);
            Fill(placeholder.rectTransform,14);
            var edit=Label("Input",_searchBox,"",23,Paper);
            Fill(edit.rectTransform,14);
            edit.resizeTextForBestFit=false;
            edit.horizontalOverflow=HorizontalWrapMode.Wrap;
            edit.verticalOverflow=VerticalWrapMode.Truncate;
            _search=_searchBox.gameObject.AddComponent<InputField>();
            _search.targetGraphic=_searchBox.GetComponent<Image>();
            _search.lineType=InputField.LineType.SingleLine;
            _search.textComponent=edit;
            _search.placeholder=placeholder;
            _search.characterLimit=42;
            _search.navigation=new Navigation {mode=Navigation.Mode.None};
            _search.onValueChanged.AddListener(Filter);
            _clear=(RectTransform)ActionButton("AtlasClear",_panel,"清空",Clear).transform;
            for(int i=0;i<Tabs.Length;i++)
            {
                int tab=i;
                var image=Box("AtlasTab"+i,_panel,Muted,true);
                Press(image,()=>SetTab(tab));
                _tabs[i]=image;
                _tabsText[i]=Label("Name",image.rectTransform,Tabs[i],23,Paper,true);
            }
            for(int i=0;i<_rows.Length;i++)
            {
                int slot=i;
                var tile=Box("AtlasCard"+i,_panel,CardInk,true);
                Press(tile,()=>Choose(slot));
                var rect=tile.rectTransform;
                var bar=Box("Mark",rect,Edge,false);
                bar.rectTransform.anchorMin=Vector2.zero;
                bar.rectTransform.anchorMax=Vector2.up;
                bar.rectTransform.offsetMin=new Vector2(0,7);
                bar.rectTransform.offsetMax=new Vector2(4,-7);
                _rows[i]=new Slot {Rect=rect,Rule=bar,
                    Title=Label("Name",rect,"",25,Paper), Note=Label("Context",rect,"",18,Soft)};
                var action=Label("Read",rect,"›",30,Edge,true).rectTransform;
                action.anchorMin=Vector2.right; action.anchorMax=Vector2.one;
                action.offsetMin=new Vector2(-38,0);action.offsetMax=new Vector2(-5,0);
            }
            _empty=Label("AtlasEmpty",_panel,"没有匹配的条目。试试「全部」或缩短关键词。",24,Soft,true).rectTransform;
            _prev=ActionButton("AtlasPrev",_panel,"上一页",Prev);
            _next=ActionButton("AtlasNext",_panel,"下一页",Next);
            _count=Label("AtlasCount",_panel,"",21,Paper,true);
            RefreshFilter();
            Reflow();
            Canvas.preWillRenderCanvases+=Reflow;
        }

        private void LateUpdate() { if(!_anchor) End(); }
        internal bool DismissReader() => _reader && _reader.AtlasPageOpen && EquipmentBook.DismissActive();

        internal void End()
        {
            if(_ended) return;
            if(gameObject.activeInHierarchy) gameObject.SetActive(false);
            Finish();
        }
        private void OnDisable() { Finish(); }
        private void OnDestroy() { Finish(); }
        private void Finish()
        {
            if(_ended) return;
            _ended=true;
            Canvas.preWillRenderCanvases-=Reflow;
            if(_search) _search.onValueChanged.RemoveListener(Filter);
            var notify=_onClosed;
            _onClosed=null;
            EquipmentAtlas.Released(this);
            try
            {
                DismissReader();
                var events=EventSystem.current;
                if(events && !events.alreadySelecting && _previous && _previous.activeInHierarchy)
                    events.SetSelectedGameObject(_previous);
                _index=null;
                Destroy(gameObject);
            }
            finally { notify?.Invoke(); }
        }

        private void Choose(int slot)
        {
            int index=_page*_capacity+slot;
            if(_ended || slot>=_capacity || index>=_index.Count) return;
            var item=_index.At(index);
            _reader.ReadFromAtlas(item.Page,_title,item.Title,item.Scaled);
        }
        private void Clear()
        {
            if(_search.text.Length==0) return;
            _search.SetTextWithoutNotify("");
            _query="";
            RefreshFilter();
        }
        private void Filter(string input)
        {
            if(_ended) return;
            string term=(input??"").Trim();
            if(term==_query) return;
            if(_query.Length==0 && term.Length>0) _tab=AtlasIndex.All;
            _query=term;
            RefreshFilter();
        }
        private void SetTab(int value)
        {
            if(_ended || _tab==value) return;
            _tab=value;
            RefreshFilter();
        }
        private void RefreshFilter()
        {
            _page=0;
            _index.Select(_tab,_query);
            for(int i=0;i<_tabs.Length;i++)
            {
                _tabs[i].color=_tab==i ? Selected : Muted;
                _tabsText[i].color=_tab==i ? Gold : Paper;
            }
            _summary.text=_tab==AtlasIndex.Guide ? "从这里开始" : _tab==AtlasIndex.Special ? "含已迁至蓝绿格的特装" :
                _tab==AtlasIndex.Bays ? "随舰搭载，依舰型选用" : "未获得也可查阅";
            if(_laidOut) RenderPage();
        }
        private void Prev() { if(!_ended && _page>0) { _page--; RenderPage(); } }
        private void Next()
        {
            if(!_ended && (_page+1)*_capacity<_index.Count) { _page++; RenderPage(); }
        }
        private void RenderPage()
        {
            if(_ended) return;
            int total=_index.Count;
            int pages=(total+_capacity-1)/_capacity;
            int first=_page*_capacity;
            for(int i=0;i<_rows.Length;i++)
            {
                var slot=_rows[i];
                bool show=i<_capacity && first+i<total;
                if(slot.Rect.gameObject.activeSelf!=show) slot.Rect.gameObject.SetActive(show);
                if(!show) continue;
                var row=_index.At(first+i);
                slot.Title.text=row.Title;
                slot.Note.text=row.Subtitle;
                slot.Rule.color=row.Page.Key==0 ? Gold : Edge;
            }
            _empty.gameObject.SetActive(total==0);
            _prev.interactable=_page>0;
            _next.interactable=_page+1<pages;
            _count.text=total==0 ? "0 条" : (1+_page)+" / "+pages+" 页   ·   "+total+" 条";
        }

        // Re-layout only when the canvas (not merely Screen.width) or safe area changes.
        // Keep the first visible item in view after a rotation; never materialize offscreen cards.
        private void Reflow()
        {
            if(_ended || !_overlay || !_panel) return;
            var size=_overlay.rect.size;
            var pixels=new Vector2(Screen.width,Screen.height);
            var area=Screen.safeArea;
            if(size.x<1 || size.y<1 || (_laidOut && _display==size && _pixels==pixels && _area==area)) return;
            _display=size; _pixels=pixels; _area=area;
            _laidOut=true;
            if(pixels.x>0 && pixels.y>0 && area.width>0 && area.height>0)
            {
                _safe.anchorMin=new Vector2(area.xMin/pixels.x,area.yMin/pixels.y);
                _safe.anchorMax=new Vector2(area.xMax/pixels.x,area.yMax/pixels.y);
                _safe.offsetMin=_safe.offsetMax=Vector2.zero;
            }
            else Fill(_safe);
            float width=Mathf.Max(1,_safe.rect.width),height=Mathf.Max(1,_safe.rect.height);
            float factor=Mathf.Min(Mathf.Min(width/625f,height/576f),Mathf.Max(1,Mathf.Min(width/1110f,height/798f)));
            float w=Mathf.Min(1140,width*.957f/factor),h=Mathf.Min(998,height*.954f/factor);
            _panel.sizeDelta=new Vector2(w,h);
            _panel.localScale=new Vector3(factor,factor,1);
            Place(_title.rectTransform,21,7,149,62);
            Place(_summary.rectTransform,173,8,w-305,61);
            Place((RectTransform)_panel.Find("AtlasClose"),w-118,10,100,54);
            Place(_searchBox,18,73,w-131,51);
            Place(_clear,w-105,73,87,51);
            float step=(w-36+7)/_tabs.Length;
            for(int i=0;i<_tabs.Length;i++) Place(_tabs[i].rectTransform,18+i*step,133,step-7,49);
            int first=_page*_capacity;
            const float gap=9;
            int cols=w>=770 ? 2 : 1;
            float body=h-268;
            int rows=Mathf.Clamp(Mathf.FloorToInt((body+gap)/78f),3,SlotCount/cols);
            _capacity=rows*cols;
            _page=first/_capacity;
            float tileW=(w-36+gap)/cols-gap, tileH=(body+gap)/rows-gap;
            for(int i=0;i<_capacity;i++)
            {
                var slot=_rows[i];
                Place(slot.Rect,18+(i%cols)*(tileW+gap),194+(i/cols)*(tileH+gap),tileW,tileH);
                Place(slot.Title.rectTransform,18,2,tileW-51,tileH*.56f);
                Place(slot.Note.rectTransform,18,tileH*.54f,tileW-51,tileH*.42f);
            }
            Place(_empty,23,194,w-46,body);
            Place((RectTransform)_prev.transform,18,h-63,128,52);
            Place(_count.rectTransform,153,h-63,w-306,52);
            Place((RectTransform)_next.transform,w-146,h-63,128,52);
            RenderPage();
        }

        private static RectTransform Node(string name,Transform parent)
        {
            var node=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;
            node.SetParent(parent,false);
            node.gameObject.layer=parent.gameObject.layer;
            Fill(node);
            return node;
        }

        private static void Place(RectTransform node,float x,float y,float width,float height)
        {
            node.anchorMin=node.anchorMax=node.pivot=Vector2.up;
            node.anchoredPosition=new Vector2(x,-y);
            node.sizeDelta=new Vector2(width,height);
        }

        private static void Fill(RectTransform node,float padding=0)
        {
            node.anchorMin=Vector2.zero;node.anchorMax=Vector2.one;
            node.offsetMin=new Vector2(padding,0);
            node.offsetMax=new Vector2(-padding,0);
        }

        private static Image Box(string name,Transform parent,Color color,bool hit)
        {
            var image=Node(name,parent).gameObject.AddComponent<Image>();
            image.raycastTarget=hit;
            image.color=color;
            return image;
        }

        private Text Label(string name,Transform parent,string text,int size,Color color,bool center=false)
        {
            var label=Node(name,parent).gameObject.AddComponent<Text>();
            label.raycastTarget=false;
            label.font=_font;
            label.supportRichText=false;
            label.alignment=center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            label.fontSize=size; label.color=color;
            label.resizeTextForBestFit=true;
            label.resizeTextMinSize=Mathf.Min(16,size);
            label.resizeTextMaxSize=size;
            label.horizontalOverflow=HorizontalWrapMode.Wrap;
            label.verticalOverflow=VerticalWrapMode.Truncate;
            label.text=text;
            return label;
        }

        private static Button Press(Image bg,UnityEngine.Events.UnityAction click)
        {
            var button=bg.gameObject.AddComponent<Button>();
            button.targetGraphic=bg;
            button.navigation=new Navigation {mode=Navigation.Mode.None};
            button.onClick.AddListener(click);
            return button;
        }
        private Button ActionButton(string name,Transform parent,string caption,UnityEngine.Events.UnityAction click)
        {
            var bg=Box(name,parent,Muted,true);
            Label("Caption",bg.rectTransform,caption,22,Paper,true);
            return Press(bg,click);
        }
    }

    // Each walkthrough describes the shipped entry point. Equipment effects and obtaining
    // conditions are read from the original equipment pages, not a second inventory list.
    internal static class AtlasGuides
    {
        private static AtlasIndex.Row Topic(string code,string section,string title,string start,string controls,string effect,string caution)
        {
            var leaf=new EquipmentLeaf(0,"",title,section,controls,start,effect,caution,0,0);
            return new AtlasIndex.Row {Page=leaf,Title=title,Code=code,Subtitle=code+"   /   "+section};
        }
        internal static readonly AtlasIndex.Row[] Entries={
            // CombatMinimap.GetRadarRange / SkillTree.CreateThreeBodyTree / ThreeBodyResearchPanel.Inspect
            Topic("01","战斗  ·  探测","雷达与目标锁定",
                "进入手操战斗，右侧自带雷达，不装组件也能用。要扩大范围，打开技能页的「三体1 · 专属」，点上方「先进雷达」即可解锁。",
                "点雷达上的标记，或点「锁定最近」。目标卡显示距离、装甲和护盾；点「切换目标」轮换，右下角箭头可放大或缩小雷达。",
                "基础范围 300。近程雷达阵列、远程雷达阵列、深空相控阵雷达分别加 100、800、2000，装进绿格即生效。所有增量先相加，先进雷达再将总范围提高 20%。只装一件近程雷达时，解锁后范围为 480。",
                "显示「雷达干扰」时会失去锁定。扩大雷达面板不等于扩大探测距离，发现目标也不代表武器或技能已经够得着。"),
            // CombatMinimap / CombatMinimapRts / Ship.EffectiveVelocityLimit
            Topic("02","战斗  ·  航速","引擎节流与限速",
                "在手操战斗的雷达旁勾选「引擎节流」。无需另装零件，也不用先点先进雷达。",
                "拖动「限速」滑条设定上限；要恢复原速，取消勾选。开关与数值会保留。",
                "滑条范围 20 到 120，初始值 40。常规飞行仍受引擎本身的最高速度限制：引擎只能跑 35，拉到 80 也不会加速到 80。",
                "这是限速器，不是加速器。即时战略模式隐藏这组手操控件。"),
            // CivilizationTier / CivilizationPlatform / EquipmentCatalog.Requirement
            Topic("03","改船  ·  平台","橙格、载台与母舰阶级",
                "先查「载台」，按母舰舰型选实验平台；再查「特装」，确认装置的格形和最低阶级。研究并制造后，到改船页装入母舰。",
                "把实验平台装在母舰的僚机位，再把匹配的装置放入平台橙格。需要手动触发的装置另选按键，进战斗后切到该舰操作。",
                "一阶地球：2×2。二阶三体：2×3。三阶歌者和边缘世界：3×3。四阶归零者和四维：4×4。按母舰原始文明判定；同阶能互换，高阶能用低阶，但仍要满足舰型、格形与限装数量。",
                "分光片等已转为蓝绿格的特装直接装在舰体上，仍保留最低阶级。普通蓝绿格组件不靠格子颜色判定文明阶级。"),
            // EquipmentBook / ShipControlsPanel / ability data
            Topic("04","改船  ·  查阅","怎样查组件和分配按键",
                "「组件」列出模组组件，「特装」是其中有阶级要求的一组，「载台」单列实验平台。无需拥有图纸或实物。",
                "开始输入时会跨分类搜索。可搜「四维」「冷却」等词，或输入 C1090 查组件、S983 查载台。再点上方分类可缩小范围。点条目查看详情，返回时保留原页。",
                "在组件详情中查看如何生效、装配条件、基础数值与获取方法。需要按键的装置在改船时编组；分到同一组的主动系统可能一起启动。",
                "目录只供查阅，不会解锁或发放物品。测试、剧情和随舰专用件不代表能常规制造。显示「× 母舰格数」时，进入具体舰船的装配详情再看本舰用量。"),
            // FourSpaceAegisDevice / DimensionalAscensionDevice / combat collisions
            Topic("05","四维  ·  防护","四维状态与镜棱护盾",
                "四维文明舰体常驻高维，不需要开盾。其他合规舰船可用歌者的「维度跃升装置」短暂进入高维。另有「镜棱护盾」，须装在绿格、分配按键。",
                "手操时点一次开启镜棱，再点一次关闭。关闭时将储存的伤害分给附近敌舰，按本舰攻击结算。普通状态返能量伤害，高维状态返维度伤害。",
                "未开盾时，常规来袭弹体和光束会穿过高维舰，维度伤害仍会命中；高维舰的输出按维度伤害结算，高维状态也免疫潮汐拉伸。镜棱开启时，优先吸收来袭伤害。",
                "返击按舰体表面之间的距离计算，间距大于 40 的目标不分摊。关盾后有独立的 1.3 秒冷却，空放也计；同舰只会有第一面镜棱生效。"),
            // FourSpaceClosureDevice; #580 / #1090
            Topic("06","四维  ·  主动","超胞闭合：怎样命中",
                "在四维科研中沿科技树研究到「四维空间·泰坦实验平台 4×4」，再研究「超胞闭合」。在工坊制造，装到四阶舰的 4×4 橙格平台，分配独立按键。",
                "手操并锁定距离 108 以内的敌舰后施放。两条边线固定在施放时的位置，不会继续追着敌舰走。尽量让敌舰横穿中线。",
                "1.25 秒后将至多 6 艘符合条件的轻舰折向中线；1.55 秒时斩击中线。重舰、星堡不被拖动，留在斩击区仍会受伤。至多 8 个目标均分 72 万维度伤害，每艘上限 28 万。",
                "这是范围斩击，不是锁定后必中的单体攻击。目标可离开截面。施放耗能 28000，冷却 20 秒。完整范围和折入条件见 C1090。"),
            // SingerSpatialRingDevice; #581 / #1091
            Topic("07","歌者  ·  主动","空间环：从外向内开火",
                "歌者科研先研究「歌者·旗舰实验平台 3×3」，再研究「空间环」。在工坊制造后装入合规 3×3 橙格，单独编组。",
                "手操本舰，锁定距离 108 以内的敌舰，点按施放后继续开火。冰蓝色外圈表示剩余时间，亮起的短箭标明新一轮发射方位。",
                "环最多维持 12 秒。本舰主动火力从环上射向目标中心；不增加弹数，也不额外扣每发能量。施放耗能 18000，立即开始 45 秒冷却。",
                "失锁、换目标、超出范围、目标被摧毁或任一方离场会提前结束。自动拦截、友舰、僚机、反伤和独立连锁不借环发射。"),
            // SkillTree / ThreeBodyResearch / ThreeBodyResearchPanel
            Topic("08","成长  ·  技能","专属技能与三条试验",
                "技能页切到「三体1 · 专属」。上面四项点击即解锁；下面的试验需先取得对应基础技能和科研图纸。",
                "智子观测先开「先进雷达」，曲率航行先开「超空间引擎」，水滴材料先开「协同作战」。点基础项查看缺少的图纸，满足后按「启用试验」，再选该支专精。",
                "同一条分支一次只保留一种专精。选择另一项后按「切换专精」；也可「退回基础」或「停用该支」。切换和停用不消耗技能点。",
                "上面四项技能由本机各存档共用，下面的试验随存档保存。图纸条件不再满足时，对应效果暂停。"),
            // MotherShip / ShipSquad / CombatModelBuilder / CombatManager
            Topic("09","成长  ·  舰队","远航、协同作战与泰坦",
                "在技能页「三体1 · 专属」上方，按需点击「超空间引擎」「协同作战」或「巨舰大炮」。",
                "超空间引擎在星图航行时生效。解锁协同作战后，用自己的玩家舰队进入非即时战略战斗。要搭载泰坦，到舰队编成中检查前两个旗舰槽。",
                "超空间引擎解除通常的航程限制，基础燃料按距离的 5% 向下取整，最低 1。协同作战让其他随行舰以友军身份参战，当前舰被击毁时可接管剩余的大型舰船。巨舰大炮允许前两个旗舰槽搭载泰坦。",
                "泰坦槽是编队许可，不是赠送舰船。曲率航行试验还可能改变最终油耗。"),
            // MainlineStoryRuntime / Research.BeginFourSpaceSurvey and OnSurveySecured
            Topic("10","成长  ·  测绘","四维科研点从哪里来",
                "推进「主线航程」，完成四维接触，开启测绘档案并一次获得 30 点四维科研点。",
                "从当前星系正常飞往未知或有敌军的星系，抵达后将当地变为空置或非敌对状态。每个符合条件的新星系只记一次。",
                "每处加 2 点。第 3、6、10 处分别额外加 10、15、20 点。连同初始 30 点，累计分别是 46、67、95 点，未扣除你已花掉的点数。",
                "反复进出已记过的星系不会再加点。解锁并拥有四维图纸后，可在其他文明的工坊查看代制项目，仍需满足工坊条件。"),
            // MainlineAssignments / MainlineStoryPanel
            Topic("11","剧情  ·  交接","航程委托与测绘舰",
                "在星图打开「剧情线」中的「主线航程」。推进至阵营选择后的交接阶段，再点「航程委托」。委托随主线进度开放。",
                "歌者线的「静默打捞」前往第一座信标取记录匣；边缘线的「晚到的名单」去绕行站接人。接下委托后按面板指示返港交接。",
                "两条路线分别领取静滞光束或无人机母巢。另在「两地一星」记录第一站脉冲、到第二站对时，完成四维接触后回交接港，可接收测绘装的「多胞体·回声」。",
                "测绘舰是基础配置，不带整套高阶装备。已交接的奖励不会因重开面板重复领取。"),
            // GameMenu / CaptainRosterView / CaptainDuty / CaptainService
            Topic("12","舰队  ·  任命","舰长与当值能力",
                "在星图打开舰长图标，滑动查看名册。点「任命」后检查当值姓名，下一场战斗生效。",
                "一三七九号监听员适合需要脱离锁定的舰船。歌者适合能长时间对准同一艘敌舰的舰船。两人的技能自动触发。",
                "监听员：护盾降到 25% 或以下时隐匿 3 秒；无盾舰按装甲 50% 判定。冷却 20 秒，每战最多 2 次。\n歌者：连续锁定同一敌舰 2 秒，缺能时每秒回复最大能量的 10%，持续 4 秒；换目标或失锁会停止，冷却 12 秒。",
                "这两位只在单人手操时生效，自动驾驶、即时战略和联机不触发。护航舰和无人机不继承当值能力。"),
            // FactionPanelViewModel / FactionDiplomacy / StarMapState
            Topic("13","星图  ·  外交","关系、委托与宣战",
                "在文明面板查看关系。到仍由该文明控制、支持委托的母星，在没有同站未结任务时可以接任务。",
                "按任务说明完成交接。会改善关系的任务按实际奖励结算。对舰队或空间站选择进攻后，正式开战才记关系变化。",
                "主动进攻舰队扣 10 点，进攻空间站按宣战处理，关系变为 −100。普通关系范围 −100 到 100，高于 25 为友好，低于 −25 为敌对，其余为中立。",
                "关系变化会影响同一文明的其他未占领区域。只查看进攻界面不会扣分。"),
            // WanNianFengXue / ShipBuilder / SilentCoreDevice / WarpDrive
            Topic("14","战斗  ·  编组","万年风雪号的三个按键",
                "进入改船页，确认曲速引擎、维修系统和沉默核心分属三组。标准配置已分开；自己改过的编组请在出战前核对。",
                "脱离险境时按住曲速引擎，松手停下；维修用它自己的按键。沉默核心是单独的手动自毁技能，按下后松手也不会取消。",
                "万年风雪号的舰体应急储能下限为 25，不额外占格。原配曲速启动要求至少 11.3 能量；持续 0.45 秒可留下黑域航迹。",
                "沉默核心会干扰敌我雷达。3 秒后本舰爆炸，即使只是短按也一样。只有确认愿意失去这艘战舰时才使用。"),
            // SettingsCombat.CreateBattleDebriefSwitch / BattleCommandHud
            Topic("15","设置  ·  结算","战后结算窗口",
                "进入设置里的战斗选项，找到「战后显示结算窗口」。",
                "打开后在战斗结束时查看结算窗；不想每次停下来查看，可以关闭。需要时再打开。",
                "这个选项只控制战后的显示步骤，不改变舰船的装配与主动技能。",
                "战斗中的武器或装置数值，请到「组件」搜索名称或编号，不需要等到结算。")
        };
    }
}