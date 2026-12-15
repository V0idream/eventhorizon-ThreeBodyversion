using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static ReUI.ReUIBridge;
using static ReUI.ReUIFlightDeck;

namespace ReUI
{
    /// <summary>
    /// Read-only projection of the live faction rows. GameMenu continues to own the source Text
    /// instances and refreshes them on every visit. A future row format falls back to verbatim text.
    /// </summary>
    [DisallowMultipleComponent]
    internal sealed class ReUIRelationsDeck : MonoBehaviour
    {
        private const int Capacity=10;
        private static readonly Regex Pattern=new(@"^\s*(\d+)\s+(.+?)\s+([+\-]?\d+)\s+(友好|敬畏|中立|敌对)\s*$",
            RegexOptions.CultureInvariant);
        private static readonly string[] Labels={"全部","友好","中立","敌对"};
        private static readonly string[] English={"All","Friendly","Neutral","Hostile"};
        private readonly struct Reading
        {
            internal readonly string Id,Title,Value;
            internal readonly int State,Ordinal;
            internal Reading(string raw,int ordinal)
            {
                Ordinal=ordinal;
                var match=Pattern.Match(raw);
                Id=match.Success?match.Groups[1].Value:"";
                Title=match.Success?match.Groups[2].Value:raw;
                Value=match.Success?match.Groups[3].Value:"";
                State=match.Success?System.Array.IndexOf(Labels,match.Groups[4].Value):0;
            }
        }
        private sealed class Card
        {
            internal RectTransform Frame;
            internal Text Code,Title,Value,State;
        }
        private RectTransform _root;
        private Button _source,_close,_back,_forward;
        private Text _count,_empty,_position;
        private readonly List<Reading> _rows=new();
        private readonly List<Reading> _filtered=new();
        private readonly Button[] _filters=new Button[4];
        private readonly int[] _counts=new int[4];
        private readonly Card[] _cards=new Card[Capacity];
        private int _state,_page;
        private static string StateText(int i)=>Local(Labels[i],English[i]);
        private static Color Tint(int i)=>i switch {1=>new Color(.46f,.95f,.82f),2=>new Color(1f,.82f,.52f),3=>Warn,_=>Accent};
        internal static void Apply(RectTransform panel,Button source)
        {
            var view=panel.GetComponent<ReUIRelationsDeck>()??panel.gameObject.AddComponent<ReUIRelationsDeck>();
            view._source=source;
            if(!view._root)view.Create(panel);
            view.Refresh();
        }

        private Button Action(string name,string value,UnityEngine.Events.UnityAction press)
        {
            var go=new GameObject(name,typeof(RectTransform),typeof(CanvasRenderer),typeof(Image),typeof(Button));
            go.layer=gameObject.layer;
            go.transform.SetParent(_root,false);
            var button=go.GetComponent<Button>();
            var bg=go.GetComponent<Image>();
            button.targetGraphic=bg;
            button.onClick.AddListener(press);
            Actuator(button,bg,DeckSurface.Utility);
            ModernGlass.Project(bg,HoloGlassKind.Utility);
            var caption=Label(go.transform,"Caption",value,22,ReUIFlightDeck.Text,TextAnchor.MiddleCenter);
            Stretch(caption.rectTransform,6,3,6,3);
            return button;
        }

        private void Dismiss()
        {
            if(_source&&_source.isActiveAndEnabled&&_source.IsInteractable())
            {
                SetActive(transform,false);
                if(EventSystem.current)EventSystem.current.SetSelectedGameObject(_source.gameObject);
            }
            else SetActive(transform,false);
        }
        private void Create(RectTransform panel)
        {
            _root=panel;
            Unlock(panel);
            Label(panel,"Map heading",Local("势力关系","Diplomacy"),32,ReUIFlightDeck.Text,TextAnchor.MiddleLeft,FontStyle.Bold);
            _count=Label(panel,"Reading count","",20,Muted,TextAnchor.MiddleLeft);
            _close=Action("RelationsDismiss",Local("关闭","Close"),Dismiss);
            _back=Action("RelationsPrevious",Local("上一页","Previous"),()=>{_page--;ShowPage();});
            _forward=Action("RelationsNext",Local("下一页","Next"),()=>{_page++;ShowPage();});
            _position=Label(panel,"Page position","",22,Muted,TextAnchor.MiddleCenter);
            _empty=Label(panel,"No records","",25,Muted,TextAnchor.MiddleCenter);
            for(int i=0;i<_filters.Length;i++)
            {
                int state=i;
                _filters[i]=Action("RelationsFilter"+i,StateText(i),()=>{_state=state;_page=0;ShowPage();});
            }
            for(int i=0;i<Capacity;i++)
            {
                var bg=Ornament<Image>(panel,"Faction record "+i);
                ModernGlass.Style(bg,DeckSurface.Row);
                ModernGlass.Project(bg,HoloGlassKind.Inlay);
                var cell=bg.rectTransform;
                _cards[i]=new Card
                {
                    Frame=cell,
                    Code=Label(cell,"No.","",18,Muted),
                    Title=Label(cell,"Polity","",24,ReUIFlightDeck.Text,TextAnchor.MiddleLeft,FontStyle.Bold),
                    Value=Label(cell,"Standing","",24,ReUIFlightDeck.Text,TextAnchor.MiddleRight),
                    State=Label(cell,"Relation","",21,Muted,TextAnchor.MiddleCenter)
                };
            }
        }

        private void Refresh()
        {
            _rows.Clear();
            System.Array.Clear(_counts,0,_counts.Length);
            int order=0;
            foreach(Transform entry in _root)
            {
                if(entry.name!="Row"||!entry.TryGetComponent<Text>(out var data))continue;
                // Preserve the original row object and its string for refresh, localization and diagnostics.
                data.enabled=false;
                if(data.text=="玩家势力关系" || string.IsNullOrWhiteSpace(data.text))continue;
                var reading=new Reading(data.text,order++);
                _rows.Add(reading);
                if(reading.State>0)_counts[reading.State]++;
            }
            _counts[0]=_rows.Count;
            _rows.Sort((a,b)=>{
                int p=(a.State==0?4:a.State).CompareTo(b.State==0?4:b.State);
                return p!=0?p:a.Ordinal.CompareTo(b.Ordinal);
            });
            ShowPage();
        }

        private void ShowPage()
        {
            float w=_root.rect.width,h=_root.rect.height;
            float pad=Mathf.Clamp(w*.027f,18f,35f);
            float gap=Mathf.Clamp(h*.014f,7,12);
            float button=Mathf.Clamp(h*.096f,52f,68f);
            float navY=h-26-button*2-gap;
            var title=_root.Find("Map heading");
            Box(title,pad,h-12-button,210,button);
            _count.text=Local(_rows.Count+" 个势力",_rows.Count+" factions");
            Box(_count.transform,pad+214,h-14-button,210,button);
            Box(_close.transform,w-pad-142,h-12-button,142,button);
            float sectionW=(w-pad*2-3*gap)/4f;
            for(int i=0;i<_filters.Length;i++)
            {
                var tab=_filters[i];
                Box(tab.transform,pad+i*(sectionW+gap),navY,sectionW,button);
                var bg=tab.GetComponent<Image>();
                bool chosen=_state==i;
                Actuator(tab,bg,chosen?DeckSurface.Primary:DeckSurface.Utility);
                ModernGlass.Project(bg,chosen?HoloGlassKind.Launch:HoloGlassKind.Utility);
                var text=tab.transform.Find("Caption").GetComponent<Text>();
                text.text=StateText(i)+"  "+_counts[i];
                text.color=chosen?Ink:Tint(i);
                text.fontStyle=chosen?FontStyle.Bold:FontStyle.Normal;
            }
            _filtered.Clear();
            foreach(var row in _rows)if(_state==0 || row.State==_state)_filtered.Add(row);
            int pages=Mathf.Max(1,(_filtered.Count+Capacity-1)/Capacity);
            _page=Mathf.Clamp(_page,0,pages-1);
            _back.interactable=_page>0;
            _forward.interactable=_page+1<pages;
            _position.text=(_page+1)+"   /   "+pages;
            Box(_back.transform,pad,15,195,button);
            Box(_forward.transform,w-pad-195,15,195,button);
            Box(_position.transform,w*.5f-90,15,180,button);
            float lower=15+button+gap*1.5f;
            float rowH=(navY-gap*1.5f-lower-gap*4)/5f;
            float rowW=(w-pad*2-gap*1.5f)/2f;
            SetActive(_empty.transform,_filtered.Count==0);
            if(_filtered.Count==0)
            {
                _empty.text=Local("目前没有"+Labels[_state]+"势力","No "+English[_state].ToLowerInvariant()+" factions");
                Box(_empty.transform,pad,lower,w-pad*2,navY-lower);
            }
            for(int i=0;i<Capacity;i++)
            {
                int n=_page*Capacity+i;
                var cell=_cards[i];
                SetActive(cell.Frame,n<_filtered.Count);
                if(n>=_filtered.Count)continue;
                var row=_filtered[n];
                Box(cell.Frame,pad+i%2*(rowW+gap*1.5f),lower+(4-i/2)*(rowH+gap),rowW,rowH);
                cell.Code.text=row.Id;
                cell.Title.text=row.Title;
                cell.Value.text=row.Value;
                cell.State.text=row.State==0?"":StateText(row.State);
                cell.State.color=cell.Value.color=Tint(row.State);
                Box(cell.Code.transform,14,0,44,rowH);
                Box(cell.Title.transform,row.State==0?14:62,0,rowW-(row.State==0?30:250),rowH);
                Box(cell.Value.transform,rowW-187,0,71,rowH);
                Box(cell.State.transform,rowW-108,0,99,rowH);
            }
            var pager=_back.interactable?_back:_forward.interactable?_forward:_close;
            for(int i=0;i<_filters.Length;i++)
            {
                Chain(_filters[i],i>0?_filters[i-1]:null,i<3?_filters[i+1]:_close,_close,pager);
            }
            Chain(_back,null,_forward.interactable?_forward:_close,_filters[0],_source);
            Chain(_forward,_back.interactable?_back:_close,null,_filters[3],_source);
            Chain(_close,_filters[3],null,_source,_filters[_state]);
        }
    }
}
