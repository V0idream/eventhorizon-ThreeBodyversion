using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static ReUI.ReUIFlightDeck;
using static ReUI.ReUIBridge;

namespace ReUI
{
    /// <summary>One navigation rail and a persistent header. Preserve the ToggleGroup,
    /// panel order and callbacks: opening a page has the same effects as the stock menu.</summary>
    [DisallowMultipleComponent]
    internal sealed class ReUISettingsDeck : MonoBehaviour
    {
        private RectTransform _root,_screen,_body,_rail;
        private readonly List<Selectable> _pages = new();
        private Text _title,_page;
        private RectTransform _separator,_trail;
        private Transform _back,_palette;
        private Toggle _selected;
        private Rect _safe;
        private int _stamp;
        private bool _busy;

        internal static void Mount(RectTransform root,RectTransform rail,RectTransform body)
        {
            var deck=root.GetComponent<ReUISettingsDeck>()??root.gameObject.AddComponent<ReUISettingsDeck>();
            deck.Bind(root,rail,body);
        }

        private void Bind(RectTransform root,RectTransform rail,RectTransform body)
        {
            _root=root; _screen=root.parent as RectTransform;
            _body=body; _rail=rail;
            if(!_screen)return;
            Unlock(root);
            Unlock(rail);
            Stretch(root);
            _title=Label(root,"System title",Local("设置","Settings"),36,ReUIFlightDeck.Text,
                TextAnchor.MiddleLeft,FontStyle.Bold);
            _page=Label(root,"Active section","",27,Accent);
            _trail=Glyph(root,"Section divider",ReUIIconKind.Forward,Muted).rectTransform;
            _separator=Rule(root,"Header line");
            _back=rail.Find("Exit");
            _palette=rail.Find("ReUI Theme Palette Button");
            _selected=null;
            Arrange();
            SelectPage();
        }

        private int Signature()
        {
            int active=_rail.childCount;
            foreach(Transform t in _rail)active=active*31+(t.gameObject.activeSelf?1:0);
            return active;
        }

        private void OnRectTransformDimensionsChange()
        {
            if(_separator&&_body&&_rail&&_screen)Arrange();
        }

        private void LateUpdate()
        {
            if(!_separator||!_body||!_rail||!_screen)return;
            if(_safe!=Screen.safeArea||_stamp!=Signature())Arrange();
            SelectPage();
        }

        private void SelectPage()
        {
            Toggle active=null;
            foreach(var choice in _pages)if(choice is Toggle toggle&&toggle&&toggle.isOn){active=toggle;break;}
            if(active==_selected&&_page.text.Length>0)return;
            _selected=active;
            if(_body)Secondary(_body,_body.rect.height);
            var label=active?active.transform.Find("Deck caption")?.GetComponent<Text>():null;
            _page.text=label?label.text:"";
            ReUIBridge.SetActive(_trail,label);
            foreach(var choice in _pages)
            {
                if(!(choice is Toggle toggle)||!toggle)continue;
                bool current=choice==active;
                var text=toggle.transform.Find("Deck caption")?.GetComponent<Text>();
                if(text)Typeset(text,26,current?Accent:ReUIFlightDeck.Text,TextAnchor.MiddleLeft,
                    current?FontStyle.Bold:FontStyle.Normal);
                var selected=Decor(toggle.transform,"Current page",ReUIDeckMotif.Rule,Accent);
                Place(selected.rectTransform,7,0,4,30,0,.5f,0,.5f);
                ReUIBridge.SetActive(selected.transform,current);
            }
        }

        private void Arrange()
        {
            if(_busy||!_screen||_screen.rect.width<1||!_separator)return;
            _busy=true;
            try
            {
                _safe=Screen.safeArea;
                _stamp=Signature();
                var view=new Frame(_screen,.056f,.034f);
                float w=Mathf.Min(view.W,1540);
                float left=view.X+(view.W-w)*.5f;
                if(left<84){w-=84-left;left=84;}
                float h=Mathf.Clamp(view.H*.083f,58,72);
                float y=view.Top-h;
                float column=Mathf.Clamp(w*.188f,212,258);
                float gap=Mathf.Clamp(w*.016f,16,27);
                float pane=y-30-view.Y;
                Box(_rail,left,view.Y,column,pane);
                Box(_body,left+column+gap,view.Y,w-column-gap,pane);
                float titleWidth=Local("设置","Settings")=="设置"?85:152;
                Box(_title.transform,left,y,titleWidth,h);
                Box(_trail,left+titleWidth+3,y+(h-25)*.5f,25,25);
                Box(_page.transform,left+titleWidth+44,y,Mathf.Max(86,w-440-titleWidth),h);
                Box(_separator,left,y-14,w,1.4f);
                Box(_back,w-157,y-view.Y,157,h);
                Box(_palette,w-365,y-view.Y,195,h);
                _pages.Clear();
                int split=-1;
                foreach(Transform item in _rail)
                {
                    if(item==_back||item==_palette||!item.gameObject.activeSelf||!item.TryGetComponent<Selectable>(out var opt))continue;
                    if(split<0&&(item.name=="Database"||item.name=="DefaultShip"||item.name=="FactionEditor"))split=_pages.Count;
                    _pages.Add(opt);
                }
                int count=Mathf.Max(1,_pages.Count);
                float extra=split>0?16:0;
                float space=8,cell=Mathf.Min(92,(pane-space*(count-1)-extra)/count),cursor=pane;
                for(int i=0;i<_pages.Count;i++)
                {
                    if(i==split&&i>0)cursor-=extra;
                    if(_pages[i].name=="DeleteProgress")cursor=cell;
                    Box(_pages[i].transform,0,cursor-cell,column,cell);
                    if(_pages[i].name=="DeleteProgress") PlaceDeleteGlyph(_pages[i].transform,cell);
                    cursor-=cell+space;
                }
                var general=_body.Find("General/Scroll View/Content/General");
                if(general)General(general,pane);
                Secondary(_body,pane);
            }
            finally{_busy=false;}
        }

        private static void PlaceDeleteGlyph(Transform button,float cell)
        {
            var mark=Glyph(button,"Delete progress mark",ReUIIconKind.Delete,new Color(1,.69f,.64f));
            // The safe-area-adjusted rail owns screen placement; the glyph stays inside its own button.
            float size=Mathf.Clamp(cell-14,12,36);
            Place(mark.rectTransform,37,0,size,size,0,.5f,.5f,.5f);
            mark.raycastTarget=false;
        }

        // Keep the ScrollRect and its real content fitter. On an ordinary landscape phone
        // the essential controls fit without a scroll; additional platform rows can scroll.
        private static void General(Transform general,float pane)
        {
            if(!general.TryGetComponent<VerticalLayoutGroup>(out var form))return;
            int count=0;
            foreach(Transform row in general)
                if(row.gameObject.activeSelf&&row.name!="Separator"&&row.GetComponent<LayoutElement>()?.ignoreLayout!=true)count++;
            float cell=Mathf.Clamp((pane-73)/Mathf.Max(count,1)-5,59,82);
            if(general.parent.TryGetComponent<VerticalLayoutGroup>(out var body))
            {
                body.padding=new RectOffset(36,36,17,17);
                body.childControlWidth=body.childForceExpandWidth=true;
                body.childControlHeight=true;
                body.childForceExpandHeight=false;
            }
            form.padding=new RectOffset(0,0,0,0);
            form.spacing=5;
            form.childControlWidth=form.childForceExpandWidth=form.childControlHeight=true;
            form.childForceExpandHeight=false;
            foreach(Transform row in general)
            {
                bool thin=row.name=="Separator";
                float height=thin?4:row.name=="Language"?cell+7:cell;
                var size=RowSize(row,0,height,height);
                size.flexibleWidth=1;
                if(thin)
                {
                    var line=Rule(row,"Section rule");
                    Stretch(line);line.anchorMin=new Vector2(0,.5f);line.anchorMax=new Vector2(1,.5f);
                    line.sizeDelta=new Vector2(0,1);
                    continue;
                }
                switch(row.name)
                {
                    case "Sound":case "Music":Volume(row);break;
                    case "GraphicQuality":Quality(row,height);break;
                    case "OneCellComponents":case "FullScreenMode":case "RunInBackground":
                        Check(row,height);break;
                    case "Language":
                        if(row.Find("LanguageLabel")?.GetComponent<Text>() is Text caption)
                            Typeset(caption,26,ReUIFlightDeck.Text,TextAnchor.MiddleLeft);
                        if(row.Find("Dropdown")?.GetComponent<Dropdown>() is Dropdown dropdown)
                        {
                            Typeset(dropdown.captionText,26,ReUIFlightDeck.Text,TextAnchor.MiddleLeft);
                            if(dropdown.transform.Find("Arrow") is RectTransform arrow)
                            {
                                if(arrow.TryGetComponent<Image>(out var old))old.enabled=false;
                                var chevron=Glyph(arrow,"Expand",ReUIIconKind.Forward,Accent);
                                Stretch(chevron.rectTransform);chevron.rectTransform.localEulerAngles=new Vector3(0,0,-90);
                            }
                            var layout=RowSize(dropdown.transform,390,height,height);layout.flexibleWidth=0;
                            if(dropdown.transform.Find("Icon") is RectTransform flag)
                            {
                                var side=Mathf.Min(55,height-10);
                                RowSize(flag,side,side,side);
                            }
                        }
                        break;
                    case "ReUI Display Extensions Button":
                        if(row.Find("Label")?.GetComponent<Text>() is Text primary)
                        {
                            Typeset(primary,25,ReUIFlightDeck.Text,TextAnchor.MiddleLeft);
                            Stretch(primary.rectTransform,19,1,0,1);primary.rectTransform.anchorMax=new Vector2(.4f,1);
                        }
                        if(row.Find("Hint")?.GetComponent<Text>() is Text hint)
                        {
                            Typeset(hint,20,Muted,TextAnchor.MiddleRight);
                            Stretch(hint.rectTransform,0,1,63,1);hint.rectTransform.anchorMin=new Vector2(.4f,0);
                        }
                        var arrowNext=Glyph(row,"Show extensions",ReUIIconKind.Forward,Accent);
                        Place(arrowNext.rectTransform,-16,0,31,31,1,.5f,1,.5f);
                        break;
                }
            }
            LayoutRebuilder.MarkLayoutForRebuild((RectTransform)general);
        }

        // SettingsCombat creates extra controls on first activation. Leave its callbacks
        // and the ScrollRect's ownership intact, then lay out those actual rows.
        private static void Secondary(Transform body,float pane)
        {
            var battle=body.Find("Combat/Scroll View/Content/Combat");
            var form=battle?.Find("Combat settings content") as RectTransform;
            if(form && form.gameObject.activeInHierarchy && form.TryGetComponent<VerticalLayoutGroup>(out var group))
            {
                if(battle.parent.TryGetComponent<VerticalLayoutGroup>(out var outer))
                {
                    outer.padding=new RectOffset(36,36,17,17);
                    outer.childControlWidth=outer.childForceExpandWidth=true;
                    outer.childControlHeight=true;
                    outer.childForceExpandHeight=false;
                }
                float content=Mathf.Max(390,pane-38);
                RowSize(battle,0,content,content).flexibleWidth=1;
                group.spacing=5;
                group.padding=new RectOffset(0,0,0,0);
                group.childControlHeight=group.childControlWidth=group.childForceExpandWidth=true;
                group.childForceExpandHeight=false;
                int total=0,breaks=0;
                foreach(Transform row in form)if(row.gameObject.activeSelf){if(row.name=="Separator")breaks++;else total++;}
                float h=Mathf.Clamp((content-breaks*11-8)/Mathf.Max(1,total)-5,60,81);
                foreach(Transform row in form)
                {
                    bool split=row.name=="Separator";
                    float cell=split?5:h;
                    RowSize(row,0,cell,cell).flexibleWidth=1;
                    if(split)
                    {
                        var rule=Rule(row,"Section rule");
                        Stretch(rule);
                        rule.anchorMin=new Vector2(0,.5f);rule.anchorMax=new Vector2(1,.5f);
                        rule.sizeDelta=new Vector2(0,1);
                    }
                    else if(row.name=="Zoom")Zoom(row);
                    else if(row.TryGetComponent<Button>(out var change))
                    {
                        Unlock(row);
                        var action=row.GetComponent<Image>()??row.gameObject.AddComponent<Image>();
                        action.raycastTarget=true;
                        Actuator(change,action,DeckSurface.Utility);
                        ModernGlass.Project(action,HoloGlassKind.Inlay);
                        var icon=row.Find("Enabled") as RectTransform;
                        if(icon)
                        {
                            Place(icon,-12,0,47,47,1,.5f,1,.5f);
                            var mark=icon.GetComponent<Toggle>();
                            if(mark&&mark.graphic)mark.graphic.color=Accent;
                            foreach(var graphic in icon.GetComponentsInChildren<Graphic>(true))graphic.raycastTarget=false;
                        }
                        var label=row.Find("Text")?.GetComponent<Text>();
                        if(label)
                        {
                            Typeset(label,24,ReUIFlightDeck.Text,TextAnchor.MiddleLeft);
                            Stretch(label.rectTransform,17,0,76,0);
                            label.raycastTarget=false;
                        }
                    }
                    else Check(row,cell);
                }
                LayoutRebuilder.MarkLayoutForRebuild(form);
            }
            var keys=body.Find("KeySetup/Scroll View/Content/KeySetup/ControlsPanel") as RectTransform;
            if(!keys||!keys.gameObject.activeInHierarchy)return;
            if(keys.parent.parent.TryGetComponent<VerticalLayoutGroup>(out var page))
                page.padding=new RectOffset(36,36,17,17);
            if(keys.TryGetComponent<VerticalLayoutGroup>(out var rows))
            {
                rows.spacing=6;
                rows.childControlWidth=rows.childForceExpandWidth=rows.childControlHeight=true;
                rows.childForceExpandHeight=false;
            }
            foreach(Transform binding in keys)
            {
                if(binding.TryGetComponent<Text>(out var heading))
                {
                    Typeset(heading,26,Accent,TextAnchor.MiddleLeft,FontStyle.Bold);
                    RowSize(binding,0,48,48).flexibleWidth=1;
                    continue;
                }
                var key=binding.Find("Key")?.GetComponent<Toggle>();
                if(!key)continue;
                Unlock(binding);
                float height=Mathf.Clamp((pane-96)/10-6,59,76);
                RowSize(binding,0,height,height).flexibleWidth=1;
                var action=binding.Find("Name")?.GetComponent<Text>();
                if(action)
                {
                    Typeset(action,25,ReUIFlightDeck.Text,TextAnchor.MiddleLeft);
                    Stretch(action.rectTransform,4,0,326,0);
                }
                Place((RectTransform)key.transform,-2,0,310,height,1,.5f,1,.5f);
                StyleRail(key,DeckSurface.Utility);
                var caption=key.transform.Find("Name")?.GetComponent<Text>();
                if(caption)Typeset(caption,24,ReUIFlightDeck.Text,TextAnchor.MiddleCenter,FontStyle.Bold);
            }
            LayoutRebuilder.MarkLayoutForRebuild(keys);
        }

        // The old track is drawn by the row *beside* its Slider. A thumb-only raycast area
        // makes track taps no-ops, especially at 0/100%. Keep the actual Slider as the handler.
        private static void HitStrip(Slider slider)
        {
            var strip=Ornament<Image>(slider.transform,"Slider touch area");
            strip.transform.SetAsFirstSibling();
            Stretch(strip.rectTransform);
            strip.raycastTarget=true;
            strip.color=new Color(0,0,0,.005f);
        }

        private static void Zoom(Transform row)
        {
            var center=row.Find("Center") as RectTransform;
            var slider=center?.Find("Slider")?.GetComponent<Slider>();
            if(!center||!slider)return;
            Unlock(row);
            // Move the native label off the thumb so the text cannot be hidden when the slider is centred.
            ReUIBridge.SetActive(row.Find("Left"),false);ReUIBridge.SetActive(row.Find("Right"),false);
            var label=slider.transform.Find("Text")?.GetComponent<Text>();
            if(label)label.enabled=false;
            var eye=Glyph(row,"Camera",ReUIIconKind.Visibility,Accent);
            Place(eye.rectTransform,3,0,39,39,0,.5f,0,.5f);
            var field=Label(row,"Field",label?label.text:Local("视野","View"),25,ReUIFlightDeck.Text);
            Place(field.rectTransform,56,0,110,48,0,.5f,0,.5f);
            var number=Label(row,"Zoom percent","",24,Accent,TextAnchor.MiddleRight);
            Place(number.rectTransform,-8,0,93,49,1,.5f,1,.5f);
            Stretch(center,171,2,114,2); Stretch((RectTransform)slider.transform,10,0,10,0);
            HitStrip(slider);
            if(slider.handleRect)
            {
                Unlock(slider.handleRect);
                slider.handleRect.sizeDelta=new Vector2(32,32);
                slider.handleRect.anchorMin=new Vector2(slider.handleRect.anchorMin.x,.5f);
                slider.handleRect.anchorMax=new Vector2(slider.handleRect.anchorMax.x,.5f);
                if(slider.handleRect.TryGetComponent<Image>(out var knob))knob.color=Accent;
            }
            var rail=Rule(center,"Zoom track");
            Stretch(rail,22,0,22,0);rail.anchorMin=new Vector2(0,.5f);rail.anchorMax=new Vector2(1,.5f);
            rail.sizeDelta=new Vector2(-44,2);rail.SetSiblingIndex(1);
            var monitor=slider.GetComponent<ReUISettingReadout>()??slider.gameObject.AddComponent<ReUISettingReadout>();
            monitor.Bind(number,slider,null);
        }

        private static void Volume(Transform row)
        {
            if(!(row.Find("Right") is RectTransform right))return;
            var slider=right.GetComponentInChildren<Slider>(true);
            if(!slider)return;
            Unlock(row);
            bool sound=row.name=="Sound";
            var source=row.Find("Image") as RectTransform;
            if(source)
            {
                Place(source,0,0,44,44,0,.5f,0,.5f);
                if(source.Find("Modern action glyph") is RectTransform glyph)Stretch(glyph,3,3,3,3);
            }
            var title=Label(row,"Audio label",sound?Local("音效","Effects"):Local("音乐","Music"),25,ReUIFlightDeck.Text);
            Place(title.rectTransform,56,0,110,48,0,.5f,0,.5f);
            var percent=Label(row,"Volume percent","",24,Accent,TextAnchor.MiddleRight);
            Place(percent.rectTransform,-8,0,93,49,1,.5f,1,.5f);
            Stretch(right,171,0,114,0);
            Stretch((RectTransform)slider.transform,10,0,10,0);
            HitStrip(slider);
            var monitor=slider.GetComponent<ReUISettingReadout>()??slider.gameObject.AddComponent<ReUISettingReadout>();
            monitor.Bind(percent,slider,null);
        }

        private static void Quality(Transform row,float height)
        {
            Unlock(row);
            var label=row.Find("Text")?.GetComponent<Text>();
            if(label)
            {
                Typeset(label,26,ReUIFlightDeck.Text,TextAnchor.MiddleLeft);
                Stretch(label.rectTransform,0,0,410,0);
            }
            int index=0;
            foreach(Transform item in row)
            {
                if(!item.TryGetComponent<Toggle>(out var toggle))continue;
                var text=item.Find("Quality level label")?.GetComponent<Text>();
                if(text)
                {
                    Typeset(text,24,ReUIFlightDeck.Text,TextAnchor.MiddleCenter,FontStyle.Bold);
                    text.text=item.name switch
                    {
                        "Low"=>Local("低","Low"),
                        "High"=>Local("高","High"),
                        _=>Local("中","Medium")
                    };
                }
                Place((RectTransform)item,-(2-index)*133,0,124,height-4,1,.5f,1,.5f);
                index++;
                if(toggle.graphic)toggle.graphic.color=Alpha(Accent,.43f);
            }
        }

        private static void Check(Transform row,float height)
        {
            var toggle=row.GetComponentInChildren<Toggle>(true);
            var title=(row.Find("Text")??row.Find("Label"))?.GetComponent<Text>();
            if(!toggle||!title)return;
            Unlock(row);
            Typeset(title,25,ReUIFlightDeck.Text,TextAnchor.MiddleLeft);
            Stretch(title.rectTransform,0,0,190,0);
            var state=Label(row,"State label","",21,Muted,TextAnchor.MiddleRight);
            Place(state.rectTransform,-80,0,110,46,1,.5f,1,.5f);
            var size=Mathf.Clamp(height-5,53,66);
            Place((RectTransform)toggle.transform,-4,0,size,size,1,.5f,1,.5f);
            var monitor=toggle.GetComponent<ReUISettingReadout>()??toggle.gameObject.AddComponent<ReUISettingReadout>();
            monitor.Bind(state,null,toggle);
        }
    }

    /// <summary>UI observer only; never calls a settings setter. Unbind on refresh/reopen.</summary>
    [DisallowMultipleComponent]
    internal sealed class ReUISettingReadout : MonoBehaviour
    {
        private Slider _slider;
        private Toggle _toggle;
        private Text _destination;
        internal void Bind(Text destination,Slider slider,Toggle toggle)
        {
            Detach();
            _slider=slider;_toggle=toggle;_destination=destination;
            if(isActiveAndEnabled)Attach();
        }
        private void OnEnable()=>Attach();
        private void OnDisable()=>Detach();
        private void Detach()
        {
            if(_slider)_slider.onValueChanged.RemoveListener(Volume);
            if(_toggle)_toggle.onValueChanged.RemoveListener(Changed);
        }
        private void Attach()
        {
            if(_slider){_slider.onValueChanged.AddListener(Volume);Volume(_slider.value);}
            if(_toggle){_toggle.onValueChanged.AddListener(Changed);Changed(_toggle.isOn);}
        }
        private void Volume(float value)
        {
            if(_destination)_destination.text=Mathf.RoundToInt(_slider.normalizedValue*100f)+"%";
        }
        private void Changed(bool value)
        {
            if(!_destination)return;
            _destination.text=value?Local("已开启","On"):Local("已关闭","Off");
            _destination.color=value?Accent:Muted;
        }
    }
}
