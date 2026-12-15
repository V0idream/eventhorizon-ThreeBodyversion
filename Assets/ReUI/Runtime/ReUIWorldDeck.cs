using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using static ReUI.ReUIFlightDeck;
using static ReUI.ReUIBridge;

namespace ReUI
{
    /// <summary>
    /// The chart is still driven by GameMenu and the native window manager. This presenter
    /// lays out the real buttons and presents one deck sheet at a time; it never changes
    /// a ship, reputation, mission or the active map mode.
    /// </summary>
    [DisallowMultipleComponent]
    internal sealed class ReUIWorldDeck : MonoBehaviour
    {
        private readonly struct Tab
        {
            public readonly string Path, Zh, En, Sheet;
            public readonly ReUIIconKind Icon;
            public readonly bool BreakBefore;
            public Tab(string path, string zh, string en, ReUIIconKind icon, bool separate=false, string sheet=null)
            {
                Path=path; Zh=zh; En=en; Icon=icon; BreakBefore=separate; Sheet=sheet;
            }
        }
        private static readonly Tab[] Tabs =
        {
            new("StarViewButton", "星系", "System", ReUIIconKind.SystemView),
            new("GalaxyViewButton", "星图", "Chart", ReUIIconKind.GalaxyView),
            new("Buttons/Fleet", "舰队", "Fleet", ReUIIconKind.Fleet,true),
            new("Buttons/CargoHold", "货舱", "Cargo", ReUIIconKind.Equipment),
            new("Buttons/Research", "研究", "Research", ReUIIconKind.Technology),
            new("Buttons/Skills", "技能", "Skills", ReUIIconKind.Skills),
            new("Buttons/ThreeBodyCaptainButton", "舰长", "Captain", ReUIIconKind.Captain,true,"CaptainPanel"),
            new("Buttons/Preview5RelationsButton", "外交", "Diplomacy", ReUIIconKind.Faction,false,"Preview5RelationsPanel"),
            new("Buttons/Quests", "任务", "Missions", ReUIIconKind.Missions,true),
            new("Buttons/ThreeBodyStorylineButton", "剧情", "Story", ReUIIconKind.Story,false,"StorylinePanel"),
            new("ThreeBodyAtlasButton", "模组百科", "Mod Atlas", ReUIIconKind.Encyclopedia),
            new("Buttons/Exit", "主菜单", "Menu", ReUIIconKind.ExitDoor,true)
        };

        private RectTransform _frame, _menu, _bar, _status, _resources, _filters, _info;
        private Image _shade;
        private readonly Button[] _keys = new Button[Tabs.Length];
        private readonly RectTransform[] _sheets = new RectTransform[Tabs.Length];
        private readonly List<int> _visible = new List<int>(Tabs.Length);
        private Vector2 _size;
        private Rect _safe;
        private int _mask=-1,_count=-1;
        private bool _busy;

        internal static void Apply(Canvas canvas)
        {
            if(!canvas || !(canvas.transform.Find("GameMenu") is RectTransform menu)) return;
            var deck=canvas.GetComponent<ReUIWorldDeck>()??canvas.gameObject.AddComponent<ReUIWorldDeck>();
            deck._frame=(RectTransform)canvas.transform;
            deck._menu=menu;
            deck._bar=menu.Find("Buttons") as RectTransform;
            deck._filters=menu.Find("Filters") as RectTransform;
            deck._status=canvas.transform.Find("StatusPanel") as RectTransform;
            deck._resources=deck._status?.Find("Resources") as RectTransform;
            deck._info=canvas.transform.Find("Panels/InformationPanel") as RectTransform;
            deck.Arrange();
            ReUIFleetDeck.Apply(canvas);
        }

        private void Bind()
        {
            for(int i=0;i<Tabs.Length;i++)
            {
                var element=_menu.Find(Tabs[i].Path);
                if(!element || !element.TryGetComponent<Button>(out var b) || _keys[i]==b)continue;
                _keys[i]=b;
                int slot=i;
                b.onClick.AddListener(()=>AfterAction(slot));
            }
            _count=(_bar.childCount+_menu.childCount);
        }

        private void AfterAction(int clicked)
        {
            // GameMenu creates these sheets lazily, and owns every original button callback.
            if(!_frame || !_menu)return;
            for(int i=0;i<Tabs.Length;i++)
            {
                string path=Tabs[i].Sheet;
                if(path==null)continue;
                if(!_sheets[i])_sheets[i]=_frame.Find(path) as RectTransform;
                if(!_sheets[i])continue;
                if(i!=clicked) SetActive(_sheets[i],false);
                else if(_sheets[i].gameObject.activeSelf)_sheets[i].SetAsLastSibling();
            }
            Arrange();
        }

        private int State()
        {
            int mask=0;
            for(int i=0;i<Tabs.Length;i++)
            {
                if(_keys[i]&&_keys[i].isActiveAndEnabled)mask|=1<<i;
                if(_sheets[i]&&_sheets[i].gameObject.activeInHierarchy)mask|=1<<(i+12);
            }
            if(_resources)for(int n=0;n<Mathf.Min(5,_resources.childCount);n++)
                if(_resources.GetChild(n).gameObject.activeSelf) mask|=1<<(n+24);
            if(HasInfo())mask|=1<<29;
            if(_filters&&_filters.gameObject.activeInHierarchy)mask|=1<<30;
            return mask;
        }
        private bool HasInfo()=>_info && _info.gameObject.activeInHierarchy &&
            _info.TryGetComponent<Gui.Windows.AnimatedWindow>(out var window) && window.IsVisible;

        private void LateUpdate()
        {
            if(!_frame || !_menu || !_bar || _busy)return;
            if(_safe!=Screen.safeArea || _frame.rect.size!=_size || (_bar.childCount+_menu.childCount)!=_count || State()!=_mask)
                Arrange();
        }

        private void Arrange()
        {
            if(_busy || !_frame || !_menu || !_bar || _frame.rect.width<10)return;
            _busy=true;
            try
            {
                if((_bar.childCount+_menu.childCount)!=_count)Bind();
                _size=_frame.rect.size;
                _safe=Screen.safeArea;
                _mask=State();
                var view=new Frame(_frame,.016f,.02f);
                LayoutStatus(view);
                if(HasInfo())LayoutInspector();
                if(!_menu.gameObject.activeInHierarchy)
                {
                    if(_shade)_shade.gameObject.SetActive(false);
                    return;
                }
                Unlock(_menu);Unlock(_bar);
                var room=HasInfo()? Mathf.Min(view.W*.38f,_info.rect.width+12f):0;
                float host=view.W-room;
                float height=Mathf.Clamp(view.H*.123f,100,116);
                _menu.sizeDelta=new Vector2(_frame.rect.width,height+view.Y+10);
                Stretch(_bar);
                _visible.Clear();
                int splits=0;
                for(int i=0;i<_keys.Length;i++)
                {
                    if(!_keys[i]||!_keys[i].isActiveAndEnabled) continue;
                    if(Tabs[i].BreakBefore && _visible.Count>0)splits++;
                    _visible.Add(i);
                }
                if(_visible.Count==0)return;
                float debugGap=70f;
                float usable=host-debugGap;
                // Connected controls form a single reading group. Smaller internal seams
                // put the recovered width into the real buttons, not invisible siblings.
                const float gap=1.5f;
                float breakGap=Mathf.Clamp(usable*.010f,7f,14f);
                float available=usable-gap*(_visible.Count-1)-breakGap*splits;
                int longKeys=0;
                for (int j=0;j<_visible.Count;j++) if (_visible[j]==10) longKeys++;
                float extra=Mathf.Clamp(22f+(76f-available/_visible.Count),20f,42f);
                float item=Mathf.Min(146f,(available-extra*longKeys)/_visible.Count);
                float width=item*_visible.Count+extra*longKeys+gap*(_visible.Count-1)+breakGap*splits;
                float x=view.X+Mathf.Max(debugGap,(host-width)*.5f);
                if(!_bar.gameObject.activeInHierarchy || _visible.Count==1)x=view.X+debugGap;
                for(int j=0;j<_visible.Count;j++)
                {
                    int index=_visible[j];
                    var tab=Tabs[index];
                    var key=_keys[index];
                    if(j>0 && tab.BreakBefore)x+=breakGap;
                    float span=item+(index==10?extra:0);
                    bool active=_sheets[index] && _sheets[index].gameObject.activeSelf;
                    bool first=j==0 || tab.BreakBefore;
                    bool last=j+1==_visible.Count || Tabs[_visible[j+1]].BreakBefore;
                    var shape=active ? HoloGlassKind.NavActive :
                        first && last ? HoloGlassKind.NavSingle :
                        first ? HoloGlassKind.NavFirst : last ? HoloGlassKind.NavLast : HoloGlassKind.NavMiddle;
                    DockKey(key,tab,x,view.Y,span,height,active,shape);
                    if(_bar.gameObject.activeInHierarchy)
                        Chain(key,j>0?_keys[_visible[j-1]]:null,j+1<_visible.Count?_keys[_visible[j+1]]:null,
                            active?_sheets[index].GetComponentInChildren<Button>():null,null);
                    else
                    {
                        var nav=key.navigation;
                        if(nav.mode==Navigation.Mode.Explicit){nav.mode=Navigation.Mode.Automatic;key.navigation=nav;}
                    }
                    x+=span+gap;
                }
                if(_filters && _filters.gameObject.activeInHierarchy)
                    Box(_filters,x+gap,view.Y,Mathf.Min(850f,view.X+host-x-2*gap),height);
                float top=view.Top-86f, bottom=view.Y+height+15f;
                float panelW=Mathf.Min(view.W-26f,1210f);
                float panelH=Mathf.Min(802f,top-bottom);
                bool hasSheet=false;
                for(int k=0;k<_sheets.Length;k++)
                {
                    var sheet=_sheets[k];
                    if(!sheet || !sheet.gameObject.activeSelf)continue;
                    if(!hasSheet)
                    {
                        if(!_shade)_shade=Ornament<Image>(_frame,"Chart sheet shield");
                        _shade.color=new Color(.008f,.018f,.038f,.59f);
                        _shade.raycastTarget=true;
                        _shade.gameObject.SetActive(true);
                        Stretch(_shade.rectTransform,0,bottom-10);
                        _shade.transform.SetAsLastSibling();
                        hasSheet=true;
                    }
                    sheet.SetAsLastSibling();
                    float w=k==6?Mathf.Min(1020f,panelW):panelW;
                    Box(sheet,view.X+(view.W-w)*.5f,bottom+(top-bottom-panelH)*.5f,w,panelH);
                    SurfaceFor(sheet,DeckSurface.Window,HoloGlassKind.Pane);
                    if(sheet.name=="Preview5RelationsPanel")ReUIRelationsDeck.Apply(sheet,_keys[k]);
                    else if(sheet.name=="StorylinePanel")LayoutStory(sheet);
                    else if(sheet.name=="CaptainPanel")LayoutRoster(sheet);
                }
                if(!hasSheet && _shade)_shade.gameObject.SetActive(false);
            }
            finally {_busy=false;}
        }

        private static void SurfaceFor(Transform t, DeckSurface role,HoloGlassKind kind)
        {
            if(!t || !t.TryGetComponent<Image>(out var bg))return;
            ModernGlass.Style(bg,role); ModernGlass.Project(bg,kind);
        }

        private static void DockKey(Button key,Tab tab,float x,float y,float w,float h,bool current,HoloGlassKind shape)
        {
            Transform root=key.transform;
            Unlock(root);
            Box(root,x,y,w,h);
            var bg=root.Find("Background")?.GetComponent<Image>()??root.GetComponent<Image>();
            if(bg)
            {
                if(bg.transform!=root)Stretch(bg.rectTransform);
                bg.raycastTarget=true;
                Actuator(key,bg,DeckSurface.Action);
                ModernGlass.Project(bg,shape);
            }
            var tint=current ? Accent : tab.Icon==ReUIIconKind.ExitDoor ? Muted :
                Color.Lerp(ReUIFlightDeck.Text,Accent,.57f);
            var holder=root.Find("Icon");
            float side=Mathf.Min(45f,h*.425f,w*.54f);
            var icon=holder?holder:root;
            if(holder)
            {
                // Legacy map controls serialize Icon before Background. Full-size glass
                // would obscure the symbol. Raise only the non-interactive decoration,
                // leaving the hit target, slider, badge and focus ordering alone.
                if(bg && bg.transform.parent==root && holder.GetSiblingIndex()<bg.transform.GetSiblingIndex())
                    holder.SetSiblingIndex(bg.transform.GetSiblingIndex());
                Unlock(holder);
                Box(holder,(w-side)*.5f,h*.674f-side*.5f,side,side);
                if(holder.TryGetComponent<Image>(out var sprite))sprite.enabled=false;
            }
            var semantic=icon.Find("Modern semantic action");
            var name=semantic?"Modern semantic action":"Modern action glyph";
            var glyph=Glyph(icon,name,tab.Icon,tint);
            if(holder)Stretch(glyph.rectTransform);
            else Box(glyph.transform,(w-side)*.5f,h*.674f-side*.5f,side,side);
            int fontSize=w<95?21:23;
            var caption=Label(root,"Deck caption",Local(tab.Zh,tab.En),fontSize,
                ReUIFlightDeck.Text,TextAnchor.MiddleCenter,current?FontStyle.Bold:FontStyle.Normal);
            Line(caption);
            // Noto CJK needs a complete ascender/descender line. Keep names on one row.
            Box(caption.transform,2,5,w-4,h*.365f);
            caption.resizeTextForBestFit=true;
            caption.resizeTextMinSize=16;
            caption.resizeTextMaxSize=fontSize;
            if(root.Find("Slider") is RectTransform gain)
            {
                Box(gain,11,5,w-22,4);
                foreach(var g in gain.GetComponentsInChildren<Graphic>(true))g.raycastTarget=false;
            }
        }

        private void LayoutInspector()
        {
            // Native InformationPanel owns location, factions, bookmark editing, route and objects.
            // Keep this inspector anchored at the chart edge so the map remains directly usable.
            var body=_info.Find("Body");
            if(!body)return;
            SurfaceFor(_info,DeckSurface.Tray,HoloGlassKind.Underlay);
            SurfaceFor(body,DeckSurface.Window,HoloGlassKind.Instrument);
            var plate=body.Find("Background")?.GetComponent<Image>();
            if(plate)
            {
                plate.raycastTarget=false;
                var tint=plate.color;tint.a=.065f;plate.color=tint;
            }
            var title=body.Find("StarName")?.GetComponent<Text>();
            if(title)
            {
                Typeset(title,34,ReUIFlightDeck.Text,TextAnchor.MiddleCenter,FontStyle.Bold);
                // This prefab contains a white oval on top of the name itself.
                var bloom=title.transform.Find("Image")?.GetComponent<Image>();
                if(bloom) bloom.color=Alpha(Accent,.055f);
            }
            var civil=body.Find("Info/Faction")?.GetComponent<Text>();
            if(civil)Typeset(civil,22,civil.color,TextAnchor.MiddleCenter);
            var bookmark=body.Find("Info/Bookmark");
            if(bookmark)
            {
                SurfaceFor(bookmark,DeckSurface.Utility,HoloGlassKind.Key);
                var input=bookmark.Find("InputField")?.GetComponent<InputField>();
                if(input)
                {
                    if(input.placeholder is Text label)Typeset(label,20,Muted,TextAnchor.MiddleCenter);
                    if(input.textComponent)Typeset(input.textComponent,22,ReUIFlightDeck.Text,TextAnchor.MiddleCenter);
                }
            }
            var planets=body.Find("Planets");
            if(planets)
                foreach(Transform planet in planets)
                {
                    if(planet.name=="Separator" && planet.TryGetComponent<Image>(out var divider))
                    {
                        // Keep both prefab separators in the existing vertical layout;
                        // they now read as quiet rules instead of neon banners.
                        divider.color=Alpha(Muted,.22f);
                        foreach(var glow in divider.GetComponents<Shadow>()) glow.enabled=false;
                        continue;
                    }
                    var name=planet.Find("Panel/Name")?.GetComponent<Text>();
                    var kind=planet.Find("Panel/Type")?.GetComponent<Text>();
                    if(name)Typeset(name,23,ReUIFlightDeck.Text,TextAnchor.MiddleLeft);
                    if(kind)Typeset(kind,18,Muted,TextAnchor.MiddleLeft);
                }
            var objects=body.Find("Objects");
            if(!objects)return;
            foreach(Transform t in objects)
            {
                if(!t.TryGetComponent<Button>(out var b))continue;
                if(t.TryGetComponent<Image>(out var tile))
                {
                    Actuator(b,tile,DeckSurface.Action);
                    ModernGlass.Project(tile,HoloGlassKind.Key);
                }
                var label=t.Find("Name")?.GetComponent<Text>();
                if(label)Typeset(label,23,ReUIFlightDeck.Text,TextAnchor.MiddleLeft);
                var icon=t.Find("Image/Modern action glyph")?.GetComponent<ReUIIconGraphic>();
                if(icon){icon.Kind=ReUIIconKind.Forward;icon.color=Accent;}
            }
        }

        private void LayoutStatus(Frame view)
        {
            if(!_resources || !_status || !_status.gameObject.activeInHierarchy)return;
            int count=0;
            for(int i=0;i<_resources.childCount;i++)if(_resources.GetChild(i).gameObject.activeSelf)count++;
            if(count==0)return;
            Unlock(_status);Unlock(_resources);
            float w=Mathf.Clamp((view.W*.56f)/count,165,220);
            Place(_status,view.X,view.Top-_size.y,w*count+14,75,0,1,0,1);
            SurfaceFor(_status,DeckSurface.Tray,HoloGlassKind.Gauge);
            Stretch(_resources,7,0,7,0);
            int slot=0;
            foreach(Transform res in _resources)
            {
                if(!res.gameObject.activeSelf)continue;
                var name=res.name switch {
                    "CreditsPanel"=>Local("信用点","Credits"), "FuelPanel"=>Local("燃料","Fuel"),
                    "SnowflakesPanel"=>Local("雪花","Snowflakes"), "StarsPanel" or "StarPanel"=>Local("星币","Stars"),
                    _=>null };
                var value=res.GetComponentInChildren<Text>();
                var image=res.GetComponentInChildren<Image>();
                if(!value || !image || name==null)continue;
                Unlock(res);
                Box(res,w*slot++,0,w,75);
                Box(image.transform,14,19,38,38);
                image.preserveAspect=true;
                Box(value.transform,63,4,w-71,40);
                Typeset(value,28,ReUIFlightDeck.Text,TextAnchor.MiddleLeft,FontStyle.Bold);
                var title=Label(res,"Resource caption",name,18,Muted);
                Box(title.transform,63,37,w-71,31);
                var hair=Ornament<Image>(res,"Resource boundary");
                hair.color=Alpha(Muted,.19f);
                hair.enabled=slot>1;
                Box(hair.transform,0,17,1.25f,41);
            }
        }

        private static void LayoutRoster(RectTransform sheet)
        {
            // Portraits, card measurements, service-owned selection and scroll binding stay intact.
            var title=sheet.Find("Title")?.GetComponent<Text>();
            if(title)Typeset(title,30,ReUIFlightDeck.Text,TextAnchor.MiddleLeft,FontStyle.Bold);
            var hint=sheet.Find("Subtitle")?.GetComponent<Text>();
            if(hint)Typeset(hint,19,Muted,TextAnchor.MiddleLeft);
            var close=sheet.Find("Close")?.GetComponent<Button>();
            if(close&&close.targetGraphic is Image bg)
            {
                Actuator(close,bg,DeckSurface.Utility); ModernGlass.Project(bg,HoloGlassKind.Utility);
            }
        }

        private static void LayoutStory(RectTransform sheet)
        {
            var title=sheet.Find("Title")?.GetComponent<Text>();
            if(title)Typeset(title,31,ReUIFlightDeck.Text,TextAnchor.MiddleCenter,FontStyle.Bold);
            var hint=sheet.Find("Subtitle")?.GetComponent<Text>();
            if(hint)Typeset(hint,20,Muted,TextAnchor.MiddleCenter);
            foreach(Transform t in sheet)
            {
                if(t.name.StartsWith("StoryQuest_"))SurfaceFor(t,DeckSurface.Row,HoloGlassKind.Inlay);
                if(t.TryGetComponent<Button>(out var button)&&button.targetGraphic is Image bg)
                {
                    bool next=t.name=="StoryPageTurn";
                    Actuator(button,bg,next?DeckSurface.Action:DeckSurface.Utility);
                    ModernGlass.Project(bg,next?HoloGlassKind.Action:HoloGlassKind.Utility);
                    var label=t.GetComponentInChildren<Text>();
                    if(label)Typeset(label,22,next?Accent:ReUIFlightDeck.Text,TextAnchor.MiddleCenter);
                }
            }
        }
    }
}
