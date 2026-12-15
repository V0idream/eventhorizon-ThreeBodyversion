using UnityEngine;
using UnityEngine.UI;
using static ReUI.ReUIBridge;
using static ReUI.ReUIFlightDeck;

namespace ReUI
{
    /// <summary>
    /// A formation on the left, the reserve on the right. HangarItem still owns each real
    /// slot. Never reparent its icon or change the order used by ManageShipsPanel's drag test.
    /// </summary>
    [DisallowMultipleComponent]
    internal sealed class ReUIFleetDeck : MonoBehaviour
    {
        private RectTransform _root,_canvas,_grid,_footer,_list;
        private Vector2 _size;
        private Rect _safe;
        private int _slots=-1,_rows=-1;
        private bool _busy;
        private static readonly Color White=ReUIFlightDeck.Text;

        internal static void Apply(Canvas canvas)
        {
            if(!canvas || !(canvas.transform.Find("Panels/ShipsPanel") is RectTransform root) ||
                !root.gameObject.activeInHierarchy)return;
            var deck=root.GetComponent<ReUIFleetDeck>()??root.gameObject.AddComponent<ReUIFleetDeck>();
            deck._canvas=(RectTransform)canvas.transform;
            deck._root=root;
            deck._grid=root.Find("Hangar/Content/Ships") as RectTransform;
            deck._list=root.Find("Right/Content/List/ListScrollRect/Content") as RectTransform;
            deck._footer=root.Find("Hangar/Footer") as RectTransform;
            deck.Arrange();
        }

        private void LateUpdate()
        {
            if(!_root||!_canvas||!_grid||!_footer||!_list||_busy)return;
            if(_size!=_canvas.rect.size||_safe!=Screen.safeArea||_grid.childCount!=_slots)Arrange();
            else if(_rows!=_list.childCount)Inventory();
        }

        private void Arrange()
        {
            if(!_root||!_canvas||!_grid||!_footer||!_list||_busy||_canvas.rect.width<4)return;
            _busy=true;
            try
            {
                _slots=_grid.childCount;
                _size=_canvas.rect.size;
                _safe=Screen.safeArea;
                var view=new Frame(_canvas,.022f,.023f);
                var backdrop=Ornament<Image>(_root,"Frost underlay");
                backdrop.transform.SetAsFirstSibling();
                Stretch(backdrop.rectTransform);
                backdrop.color=new Color(.012f,.027f,.047f,.85f);
                backdrop.raycastTarget=false;

                // Do not unmirror Right; its item list and Close control cancel the inherited X scale.
                if(_root.TryGetComponent<HorizontalLayoutGroup>(out var split))
                {
                    split.padding=new RectOffset(Mathf.RoundToInt(view.X),Mathf.RoundToInt(_size.x-view.Right),
                        Mathf.RoundToInt(_size.y-view.Top+84),Mathf.RoundToInt(view.Y));
                    split.spacing=view.Gap;
                    split.childControlWidth=split.childControlHeight=true;
                    split.childForceExpandWidth=false;
                    split.childForceExpandHeight=true;
                    split.childAlignment=TextAnchor.UpperLeft;
                }
                var right=_root.Find("Right");
                var left=_root.Find("Hangar");
                var reserveW=Mathf.Clamp(view.W*.295f,391,520);
                var leftW=view.W-reserveW-view.Gap;
                SetWidth(right,reserveW);
                SetWidth(left,leftW);
                Header("Formation",Local("舰队编组","Fleet formation"),ReUIIconKind.Fleet,
                    view.X,view.Top-66,leftW,Local("拖动或点选舰船，调整出战阵容","Drag or choose a ship to assign a berth"));
                Header("Reserve",Local("待命舰船","In reserve"),ReUIIconKind.Ship,
                    view.Right-reserveW,view.Top-66,reserveW,null);
                if(left && left.TryGetComponent<VerticalLayoutGroup>(out var stack))stack.spacing=14;
                if(_grid.TryGetComponent<TableLayoutGroup>(out var layout))
                {
                    layout.Spacing=10;
                    layout.padding=new RectOffset(16,16,16,16);
                }
                var gridBase=left.Find("Content/Background")?.GetComponent<Image>();
                if(gridBase){gridBase.enabled=false;gridBase.raycastTarget=false;}
                var border=left.Find("Content/Border")?.GetComponent<Image>();
                if(border) { border.enabled=false;border.raycastTarget=false; }
                for(int i=0;i<_slots;i++)
                {
                    var slot=_grid.GetChild(i);
                    if(!slot.TryGetComponent<Toggle>(out var toggle))continue;
                    if(slot.TryGetComponent<Image>(out var tile))
                    {
                        ModernGlass.Style(tile,DeckSurface.Row);
                        ModernGlass.Project(tile,HoloGlassKind.Inlay);
                    }
                    // Keep lock/unlock and selection graphics live. A muted blue padlock
                    // distinguishes a locked berth without competing with a selected ship.
                    if(slot.Find("Lock")?.GetComponent<Image>() is Image locked)
                    {
                        locked.color=new Color(.39f,.55f,.66f,.92f);
                        locked.raycastTarget=false;
                        Place(locked.rectTransform,0,0,49,49,.5f,.5f,.5f,.5f);
                    }
                    // Artwork, padlock, validity and activation are never synthesized from names.
                    var id=Label(slot,"Berth",(i+1).ToString("00"),20,Muted);
                    Place(id.rectTransform,15,-9,64,29);
                    var selected=slot.Find("Focus")?.GetComponent<Image>();
                    if(selected)
                    {
                        ModernGlass.Style(selected,DeckSurface.Overlay);
                        selected.color=Alpha(Accent,.29f);
                        selected.raycastTarget=false;
                    }
                    Focus(toggle);
                }
                Inventory();
                Footer(leftW);
                var leave=right.Find("ExitButton");
                var close=leave?.GetComponent<Button>();
                if(close)
                {
                    Skin(leave.Find("Left"),DeckSurface.Utility,HoloGlassKind.Utility);
                    Skin(leave.Find("Right"),DeckSurface.Utility,HoloGlassKind.Utility);
                    Focus(close);
                    var text=leave.Find("Right/Text")?.GetComponent<Text>();
                    if(text)Typeset(text,24,White,TextAnchor.MiddleLeft);
                }
                LayoutRebuilder.MarkLayoutForRebuild(_root);
            }
            finally{ _busy=false; }
        }

        private static void SetWidth(Transform holder,float size)
        {
            if(!holder)return;
            var el=holder.GetComponent<LayoutElement>()??holder.gameObject.AddComponent<LayoutElement>();
            el.layoutPriority=4;el.minWidth=el.preferredWidth=size;el.flexibleWidth=0;
        }

        private void Header(string id,string name,ReUIIconKind kind,float x,float y,float width,string note)
        {
            var glyph=Glyph(_root,id+" glyph",kind,Accent);
            Box(glyph.transform,x+2,y+11,42,42);
            var text=Label(_root,id+" title",name,31,White,TextAnchor.MiddleLeft,FontStyle.Bold);
            Box(text.transform,x+56,y,Mathf.Min(width-60,300),65);
            if(!string.IsNullOrEmpty(note))
            {
                var hint=Label(_root,id+" hint",note,20,Muted,TextAnchor.MiddleRight);
                Box(hint.transform,x+300,y,width-316,60);
            }
            Box(Rule(_root,id+" line"),x,y-4,width,1);
        }

        private void Inventory()
        {
            if(!_list)return;
            _rows=_list.childCount;
            var content=_root.Find("Right/Content");
            Skin(content,DeckSurface.Window,HoloGlassKind.Pane);
            for(int i=0;i<_rows;i++)
            {
                var row=_list.GetChild(i);
                if(!row.TryGetComponent<Button>(out var item))continue;
                // Retain the native name colour (ship rarity) and model icon.
                Skin(row,DeckSurface.Row,HoloGlassKind.Inlay);
                var title=row.Find("Right/Name")?.GetComponent<Text>();
                if(title)Typeset(title,26,title.color,TextAnchor.MiddleLeft,FontStyle.Bold);
                var key=row.Find("Right/Class/ShipClass")?.GetComponent<Text>();
                var value=row.Find("Right/Class/Text")?.GetComponent<Text>();
                if(key)Typeset(key,20,Muted,TextAnchor.MiddleLeft);
                if(value)Typeset(value,22,White,TextAnchor.MiddleLeft);
                Focus(item);
            }
        }

        private void Footer(float width)
        {
            Skin(_footer,DeckSurface.Tray,HoloGlassKind.Rail);
            if(_footer.TryGetComponent<HorizontalLayoutGroup>(out var row))
            {
                row.spacing=10;
                row.padding=new RectOffset(60,14,14,14);
                row.childControlWidth=row.childControlHeight=true;
                row.childForceExpandWidth=false;
                row.childForceExpandHeight=false;
                row.childAlignment=TextAnchor.MiddleLeft;
            }
            float side=Mathf.Clamp(width*.14f,108,147);
            var icon=_footer.Find("Icon");
            if(icon)RowSize(icon,side,side,side);
            var description=_footer.Find("Description");
            if(description)
            {
                var el=description.GetComponent<LayoutElement>()??description.gameObject.AddComponent<LayoutElement>();
                el.layoutPriority=8;el.minWidth=112;el.preferredWidth=134;el.flexibleWidth=1;
                var title=description.Find("NameText")?.GetComponent<Text>();
                if(title)Typeset(title,30,White,TextAnchor.MiddleLeft,FontStyle.Bold);
                var level=description.Find("Level/Label")?.GetComponent<Text>();
                var value=description.Find("Level/Text")?.GetComponent<Text>();
                if(level)Typeset(level,20,Muted,TextAnchor.MiddleLeft);
                if(value)Typeset(value,23,White,TextAnchor.MiddleLeft);
            }
            Command("RemoveButton", Local("移出编队","Withdraw"),ReUIIconKind.Back,side,false);
            Command("InstallButton", Local("编入舰队","Assign"),ReUIIconKind.Fleet,side,true);
            Command("ConstructorButton", Local("舰船装配","Outfit"),ReUIIconKind.ShipEditor,side,false);
        }

        private void Command(string name,string caption,ReUIIconKind icon,float width,bool primary)
        {
            var t=_footer.Find(name);
            if(!t || !t.TryGetComponent<Button>(out var b))return;
            var surface=primary?DeckSurface.Primary:DeckSurface.Action;
            RowSize(t,width,106,126);
            StyleRail(b,surface);
            Skin(t,surface,primary?HoloGlassKind.Launch:HoloGlassKind.Action);
            var holder=t.Find("Icon");
            if(holder is RectTransform child)
            {
                Unlock(child);
                Place(child,0,16,45,45,.5f,.5f,.5f,.5f);
                var spr=child.GetComponent<Image>();
                if(spr)spr.enabled=false;
                var glyph=Glyph(child,"Modern action glyph",icon,primary?Ink:Accent);
                Stretch(glyph.rectTransform);
            }
            var text=Label(t,"Command legend",caption,21,primary?Ink:White,TextAnchor.MiddleCenter);
            Place(text.rectTransform,0,-28,width-6,35,.5f,.5f,.5f,.5f);
        }

        private static void Skin(Transform target,DeckSurface kind,HoloGlassKind style)
        {
            if(!target||!target.TryGetComponent<Image>(out var image))return;
            ModernGlass.Style(image,kind);ModernGlass.Project(image,style);
        }
    }
}
