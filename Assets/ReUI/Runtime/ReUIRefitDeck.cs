using UnityEngine;
using UnityEngine.UI;
using static ReUI.ReUIBridge;
using static ReUI.ReUIFlightDeck;

namespace ReUI
{
    /// <summary>
    /// Three cooperating work areas: the ship view, the item browser, and the command rail.
    /// The existing editor controls the camera, the placement grid, list pooling and drag coordinates.
    /// </summary>
    [DisallowMultipleComponent]
    internal sealed class ReUIRefitDeck : MonoBehaviour
    {
        private RectTransform _canvas,_window,_browser,_header,_toolbar,_paint,_mini;
        private Vector2 _size;
        private Rect _safe;
        private int _stamp=-1;
        private bool _busy;

        internal static void Mount(Canvas canvas,Transform window)
        {
            if(!canvas || !window || !(window.Find("RightPanel") is RectTransform browser))return;
            var deck=window.GetComponent<ReUIRefitDeck>()??window.gameObject.AddComponent<ReUIRefitDeck>();
            deck._canvas=(RectTransform)canvas.transform;
            deck._window=(RectTransform)window;
            deck._browser=browser;
            deck._header=window.Find("Header") as RectTransform;
            deck._toolbar=window.Find("Buttons") as RectTransform;
            deck._paint=window.Find("ArtworkToolbar") as RectTransform;
            deck._mini=window.Find("StatsPanel/StatsMini") as RectTransform;
            deck.StyleLibrary();
            deck.Arrange();
        }

        private void StyleLibrary()
        {
            // The native virtualized list and its Scrollbar still receive every touch.
            // Do not trim or disable the transparent hit border with the painted thumb.
            foreach(Transform child in _browser)
            {
                switch(child.name)
                {
                    case "ShipList": case "BuildList": case "ComponentList": case "SatelliteList":
                        Skin(child, DeckSurface.Window, HoloGlassKind.Instrument);
                        break;
                    case "Component": case "ComponentPanel":
                        Skin(child, DeckSurface.Popup, HoloGlassKind.Instrument);
                        break;
                }
            }
            foreach(var scroll in _browser.GetComponentsInChildren<Scrollbar>(true))
            {
                if(!scroll.handleRect || (scroll.direction!=Scrollbar.Direction.BottomToTop &&
                   scroll.direction!=Scrollbar.Direction.TopToBottom))continue;
                Skin(scroll.handleRect, DeckSurface.Utility, HoloGlassKind.ScrollGrip);
            }
        }

        private int ViewStamp()
        {
            int value=_window.childCount+(_browser.gameObject.activeInHierarchy?2048:0);
            for(int i=0;i<_browser.childCount;i++)
                value=value*31+(_browser.GetChild(i).gameObject.activeSelf?1:0);
            return value;
        }

        private void LateUpdate()
        {
            if(_busy||!_window||!_canvas||!_browser)return;
            if(_stamp!=ViewStamp()||_safe!=Screen.safeArea||_size!=_canvas.rect.size)Arrange();
        }

        private void Arrange()
        {
            if(_busy || !_window || !_canvas || !_header || !_toolbar || !_browser || _canvas.rect.width<1)return;
            _busy=true;
            try
            {
                _stamp=ViewStamp();
                _safe=Screen.safeArea;
                _size=_canvas.rect.size;
                var safe=Insets(_canvas);
                if(!_paint)_paint=_window.Find("ArtworkToolbar") as RectTransform;
                bool compact=!_browser.gameObject.activeSelf;
                float left=safe.x+17f;
                float right=_size.x-safe.z;
                float rail = 97f;
                float library = Mathf.Clamp(_size.x * .246f, 330f, 460f);
                float end=compact?right-17f:right-rail-library-16f;
                float content=end-left;
                float top=_size.y-safe.w-16f;
                float buttonH=62f;
                const float headingWidth=144f;
                float unit=Mathf.Clamp(content*.154f,100,139);
                HangarMarks(left,safe.y,content,top-buttonH-safe.y);
                if(!compact && _window.TryGetComponent<ShipEditor.UI.ShipEditorWindow>(out var native))
                    native.SetHolographicWorkArea(Rect.MinMaxRect((left+34)/_size.x,(safe.y+94)/_size.y,
                        (end-17)/_size.x,(top-buttonH-39)/_size.y));
                _toolbar.offsetMin = new Vector2(-rail-safe.z,safe.y+5);
                _toolbar.offsetMax = new Vector2(-safe.z,-safe.w-5);
                if(_toolbar.TryGetComponent<VerticalLayoutGroup>(out var railLayout))
                    railLayout.padding = new RectOffset(4,6,8,9);
                Unlock(_header);
                Box(_header,left,top-buttonH,content,buttonH);
                
                var heading=Label(_header,"Workshop title",Local("舰船装配","Outfitting"),28,ReUIFlightDeck.Text,
                    TextAnchor.MiddleLeft,FontStyle.Bold);
                Box(heading.transform,0,0,headingWidth,buttonH);
                var field=_header.Find("ShipName");
                if(field)
                {
                    float x=headingWidth+8f;
                    Box(field,x,0,content-x-2*unit-20,buttonH);
                    var edit=field.GetComponentInChildren<InputField>(true);
                    if(edit&&edit.placeholder is Text caption)Typeset(caption,22,Muted,TextAnchor.MiddleLeft);
                    Skin(field,DeckSurface.Tray,HoloGlassKind.Gauge);
                }
                HeaderToggle(_header.Find("StatsButton"),Local("属性","Stats"),ReUIIconKind.Missions,content-2*unit-8,buttonH,unit);
                HeaderToggle(_header.Find("OverviewButton"),Local("总览","View"),ReUIIconKind.Visibility,content-unit,buttonH,unit);
                var separator=_header.Find("Separator");
                if(separator)Box(separator,0,-7,content,1);
                var divider=Rule(_header,"Header line");
                Box(divider,0,-10,content,1);
                if(_mini)Summary(left+74,safe.y+14,content-74);
                float gap=compact?0:78f;
                // The browser is still the native pooled list or selected-item panel.
                _browser.offsetMin=new Vector2(-library-rail-safe.z,safe.y+14);
                _browser.offsetMax=new Vector2(-rail-safe.z-8f,-safe.w-gap);
                var title=Label(_browser,"Browser heading",BrowserTitle(),24,ReUIFlightDeck.Text,TextAnchor.MiddleLeft,FontStyle.Bold);
                Place(title.rectTransform,18,39,Mathf.Min(160f,Mathf.Max(90f,library-Mathf.Min(230f,library-139f)-36f)),52,0,1,0,.5f);
                var headerTick=Ornament<Image>(_browser,"Browser selection mark");
                headerTick.color=Accent;
                Place(headerTick.rectTransform,4,39,4,22,0,1,0,.5f);
                if(_paint)
                {
                    float paintW=compact?230:Mathf.Min(230, library-139);
                    float x=compact?right-paintW-17:right-rail-paintW-13;
                    Box(_paint,x,_size.y-safe.w-69,paintW,58);
                    var bg=_paint.GetComponent<Image>();
                    if(bg){bg.enabled=false;bg.raycastTarget=false;}
                    for(int i=0;i<2;i++)
                    {
                        var part=_paint.Find("Artwork"+i);
                        if(!part||!part.TryGetComponent<Button>(out var button))continue;
                        float w=paintW*.39f;
                        Box(part,i==0?0:w+6,1,i==0?w:paintW-w-6,56);
                        StyleRail(button,DeckSurface.Utility);
                        Skin(part,DeckSurface.Utility,HoloGlassKind.Key);
                        var caption=part.Find("Label")?.GetComponent<Text>();
                        if(caption)Typeset(caption,19,ReUIFlightDeck.Text,TextAnchor.MiddleCenter);
                    }
                }
                foreach(Transform command in _toolbar)
                {
                    if(!command.TryGetComponent<Selectable>(out var key)) continue;
                    bool clear=command.name=="ClearButton";
                    var glyph=command.Find("Icon/Modern action glyph")?.GetComponent<ReUIIconGraphic>();
                    if(clear&&glyph)glyph.Kind=ReUIIconKind.Delete;
                    var image=command.Find("Background")?.GetComponent<Image>()??command.GetComponent<Image>();
                    if(image)ModernGlass.Project(image,clear?HoloGlassKind.KeyWarning:HoloGlassKind.Key);
                    var label=command.Find("Deck caption")?.GetComponent<Text>();
                    if(!label)continue;
                    label.text=command.name switch
                    {
                        "BackButton"=>Local("返回","Back"),
                        "ShipsButton"=>Local("换船","Ships"),
                        "UndoButton"=>Local("撤销","Undo"),
                        "BuildsButton"=>Local("装配方案","Loadouts"),
                        "ClearButton"=>Local("清空","Clear"),
                        "ExitButton"=>Local("退出","Exit"),
                        _=>label.text
                    };
                    Typeset(label,19,clear?Warn:ReUIFlightDeck.Text,TextAnchor.MiddleCenter);
                    Place(label.rectTransform,0,-20,84,32,.5f,.5f,.5f,.5f);
                }
            }
            finally{_busy=false;}
        }


        private void HangarMarks(float x,float y,float w,float h)
        {
            var bracket=Ornament<Image>(_window,"Dock calibration");
            // Decorative layer never accepts pointer events, so the existing editor
            // camera, drag plane and every native hit target stay in charge.
            bracket.raycastTarget=false;
            bracket.color=Color.clear;
            bracket.transform.SetAsFirstSibling();
            Box(bracket.transform,x,y+83,w,Mathf.Max(180,h-91));
            float height=Mathf.Max(180,h-91);
            Mark(bracket.transform,"A1",2,height-2,44,2);
            Mark(bracket.transform,"A2",2,height-28,2,27);
            Mark(bracket.transform,"B1",w-45,height-2,42,2);
            Mark(bracket.transform,"B2",w-4,height-28,2,27);
            Mark(bracket.transform,"C1",2,1,44,2);
            Mark(bracket.transform,"C2",2,2,2,27);
            Mark(bracket.transform,"D1",w-45,1,42,2);
            Mark(bracket.transform,"D2",w-4,2,2,27);
            // Legend is inside the existing reserved 39-unit header margin. Decorative
            // children are non-raycast and never offset ShipEditorWindow's projection.
            float step=Mathf.Min(103f,(w-28f)/4f);
            Legend(bracket.transform,"Grid outer",Local("外层","Outer"),16,height,step,new Color(.38f,.69f,1f));
            Legend(bracket.transform,"Grid inner",Local("内部","Inner"),16+step,height,step,new Color(.38f,.89f,.64f));
            Legend(bracket.transform,"Grid mounts",Local("武器","Weapon"),16+step*2,height,step,new Color(1f,.52f,.52f));
            Legend(bracket.transform,"Grid platform",Local("平台","Bay"),16+step*3,height,step,new Color(1f,.69f,.32f));
        }

        private static void Legend(Transform parent,string id,string legend,float x,float top,float width,Color color)
        {
            var title=Label(parent,id,legend,18,ReUIBridge.Muted);
            Box(title.transform,x+18,top-33,width-19,30);
            var chip=Ornament<Image>(title.transform,"Key swatch");
            chip.color=color;
            Box(chip.transform,-18,10,10,10);
        }

        private static void Mark(Transform parent,string name,float x,float y,float w,float h)
        {
            var sign=Ornament<Image>(parent,name);
            sign.raycastTarget=false;
            sign.color=Alpha(Accent,.42f);
            Box(sign.transform,x,y,w,h);
        }

        private void Summary(float x,float y,float width)
        {
            Unlock(_mini);
            Box(_mini,x,y,width,58);
            var plate=Ornament<Image>(_mini,"Telemetry plate");
            plate.transform.SetAsFirstSibling();
            Stretch(plate.rectTransform);
            Skin(plate.transform,DeckSurface.Tray,HoloGlassKind.Gauge);
            plate.raycastTarget=false;
            float column=(width-20)/5f;
            Metric("Speed",Local("航速","Speed"),10,column);
            Metric("TurnRate",Local("转速","Turn"),10+column,column);
            Metric("HitPoints",Local("装甲","Armor"),10+column*2,column);
            Metric("Energy",Local("能量 · 回充","Energy · regen"),10+column*3,column*2);
        }

        private void Metric(string id,string title,float x,float width)
        {
            var row=_mini.Find(id);
            if(!row)return;
            Unlock(row);Box(row,x,2,width,54);
            var icon=row.Find("Image");
            bool narrow=width<116f;
            float offset=narrow?27:43;
            if(icon)
            {
                Unlock(icon);
                Box(icon,narrow?3:10,narrow?18:14,narrow?17:24,narrow?17:24);
                if(icon.TryGetComponent<Image>(out var sprite))
                {sprite.color=Accent;sprite.raycastTarget=false;}
            }
            var hair=Ornament<Image>(row,"Telemetry hairline");
            hair.enabled=id!="Speed";
            hair.color=Alpha(Muted,.22f);
            Box(hair.transform,0,10,1.3f,34);
            var caption=Label(row,"Metric",title,18,Muted);
            // A 22-unit box clips Noto CJK at 18. Give the ascenders their whole line.
            Box(caption.transform,offset,26,width-offset-4,29);
            var value=row.Find("Value")?.GetComponent<Text>();
            if(!value)return;
            Unlock(value.transform);
            // Preserve ShipStatsPanel's native warnings instead of whitening them on resize.
            var ink=value.color;
            Typeset(value,23,ink,TextAnchor.MiddleLeft,FontStyle.Bold);
            Box(value.transform,offset,-1,width-offset-4,32);
        }

        private static void HeaderToggle(Transform tab,string caption,ReUIIconKind kind,float x,float height,float width)
        {
            if(!tab)return;
            Unlock(tab);Box(tab,x,0,width,height);
            Skin(tab,DeckSurface.Utility,HoloGlassKind.Key);
            var holder=tab.Find("Icon");
            if(holder)
            {
                Unlock(holder);Box(holder,13,(height-36)/2,36,36);
                var glyph=holder.Find("Modern action glyph")?.GetComponent<ReUIIconGraphic>();
                if(glyph){glyph.Kind=kind;glyph.color=Accent;Stretch(glyph.rectTransform);}
            }
            var text=Label(tab,"Toggle legend",caption,22,ReUIFlightDeck.Text,TextAnchor.MiddleCenter);
            Box(text.transform,46,0,width-49,height);
        }

        private static void Skin(Transform t,DeckSurface surface,HoloGlassKind style)
        {
            if(!t || !t.TryGetComponent<Image>(out var image))return;
            ModernGlass.Style(image,surface);ModernGlass.Project(image,style);
        }

        private string BrowserTitle()
        {
            foreach(Transform category in _browser)
            {
                if(!category.gameObject.activeSelf)continue;
                switch(category.name)
                {
                    case "ComponentList":return Local("部件库","Parts");
                    case "Component":
                    case "ComponentPanel":return Local("部件详情","Details");
                    case "SatelliteList":return Local("僚机目录","Satellites");
                    case "ShipList":return Local("舰体目录","Hulls");
                    case "BuildList":return Local("装配方案","Loadouts");
                }
            }
            return Local("舾装","Outfitting");
        }
    }
}
