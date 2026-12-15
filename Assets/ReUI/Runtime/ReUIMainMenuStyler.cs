using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using static ReUI.ReUIFlightDeck;

namespace ReUI
{
    /// <summary>Inventory, buttons, localization, state transitions and events stay with MainMenu.</summary>
    internal static class ReUIMainMenuStyler
    {
        public static void Apply(Canvas canvas)
        {
            if (!canvas || canvas.gameObject.scene.name != "MainMenuScene") return;
            var root = canvas.transform.Find("MainMenu") as RectTransform;
            if (!root || !root.GetComponent<Gui.MainMenu.MainMenu>()) return;
            // The static background also stays mounted behind additive Settings.
            // It is decorative, not a full-screen hit target.
            var backdrop=canvas.transform.Find("BackgroundImage")?.GetComponent<RawImage>();
            if(backdrop)backdrop.raycastTarget=false;
            var layout = root.GetComponent<VerticalLayoutGroup>();
            if (!layout) return;
            if (!root.TryGetComponent<ReUIMenuRuler>(out var ruler))
                ruler = root.gameObject.AddComponent<ReUIMenuRuler>();
            ruler.Initialize(layout);
            foreach (Transform row in root)
            {
                var button = row.GetComponent<Button>();
                if (!button) continue;
                if (button.name == "PrivacyPolicy")
                {
                    // It is an Android-only hyperlink, positioned independently of the game actions.
                    // The legacy layout mirrored both the row and its text. A right-pivot
                    // anchor needs positive scale on both to keep the hit box inside the safe area.
                    button.transform.localScale = Vector3.one;
                    if (!button.TryGetComponent<LayoutElement>(out var link))
                        link = button.gameObject.AddComponent<LayoutElement>();
                    link.ignoreLayout = true;
                    var content = button.GetComponent<ContentSizeFitter>();
                    if (content) content.enabled = false;
                    var group = button.GetComponent<HorizontalLayoutGroup>();
                    if (group) group.enabled = false;
                    var legal = button.GetComponentInChildren<Text>(true);
                    if (legal)
                    {
                        legal.rectTransform.localScale = Vector3.one;
                        Typeset(legal,19,ReUIHoloGlass.Caption,TextAnchor.MiddleCenter);
                        Stretch(legal.rectTransform,8,2,8,2);
                    }
                    Actuator(button, button.targetGraphic as Image, DeckSurface.Utility);
                    ModernGlass.Project(button.targetGraphic as Image,HoloGlassKind.Key);
                    continue;
                }
                StyleAction(button);
            }
            // Editor-enabled databases add an extra, mirrored action outside MainMenu.
            // Give it its own lane rather than covering the title with a legacy 450px button.
            var reload = canvas.transform.Find("LeftPanel/ReloadDatabase")?.GetComponent<Button>();
            if (reload)
            {
                reload.transform.localScale = Vector3.one;
                StyleAction(reload);
                reload.GetComponent<LayoutElement>().ignoreLayout = true;
                var label = reload.transform.Find("Right/Text")?.GetComponent<Text>();
                if (label) Typeset(label,19,ReUIHoloGlass.Caption,TextAnchor.MiddleLeft);
            }
            StyleMasthead(canvas);
            ruler.Arrange();
            ReUIHangarScene.Attach(canvas);
        }

        // Additive settings keep the menu scene alive. Suppress the independent
        // branding and version while it is covered; do not alter the menu animator.
        internal static void DockOverlays()
        {
            var menu = SceneManager.GetSceneByName("MainMenuScene");
            if (menu.IsValid() && menu.isLoaded)
            {
                bool visible = !SceneManager.GetSceneByName("SettingsScene").isLoaded;
                foreach (var root in menu.GetRootGameObjects())
                {
                    if (!root.GetComponent<Canvas>()) continue;
                    SetMenuLayer(root.transform.Find("ThreeBodyBranding"),visible);
                    SetMenuLayer(root.transform.Find("VerstionInfo"),visible);
                }
            }
            var common = SceneManager.GetSceneByName("CommonGuiScene");
            if (!common.IsValid() || !common.isLoaded) return;
            foreach (var root in common.GetRootGameObjects())
            {
                if (!(root.transform is RectTransform frame) ||
                    !(frame.Find("DebugLogButton") is RectTransform log)) continue;
                var safe = Insets(frame);
                bool leftHud = SceneManager.GetSceneByName("CombatScene").isLoaded;
                // Leave the debug action's own visibility, callback and focus behaviour alone.
                Place(log,safe.x + (leftHud ? 186 : 16),safe.y + 16,58,58,0,0,0,0);
                if (log.Find("Icon") is RectTransform glyph) Place(glyph,0,0,38,38,.5f,.5f,.5f,.5f);
            }
        }

        private static void SetMenuLayer(Transform item, bool visible)
        {
            if (!item) return;
            if (!item.TryGetComponent<CanvasGroup>(out var layer)) layer = item.gameObject.AddComponent<CanvasGroup>();
            layer.alpha = visible ? 1 : 0;
            layer.blocksRaycasts = visible;
            layer.interactable = visible;
        }

        private static void StyleAction(Button button)
        {
            var left = button.transform.Find("Left") as RectTransform;
            var right = button.transform.Find("Right") as RectTransform;
            if (!left || !right || !(button.targetGraphic is Image target)) return;
            bool hero = button.name == "NewGame" || button.name == "Continue";
            bool mode = button.name == "Combat" || button.name == "Adventure";
            bool customInput = button.GetComponentInChildren<InputField>(true) != null;
            var source = left.Find("Image")?.GetComponent<Image>();
            var label = right.Find("Text")?.GetComponent<Text>();
            var icon = button.name switch
            {
                "NewGame" => ReUIIconKind.Begin,
                "Continue" => ReUIIconKind.Resume,
                "Combat" => ReUIIconKind.QuickBattle,
                "Adventure" => ReUIIconKind.Adventure,
                "Encyclopedia" => ReUIIconKind.Encyclopedia,
                "Constructor" => ReUIIconKind.ShipEditor,
                "ReloadDatabase" => ReUIIconKind.Reload,
                "Settings" => ReUIIconKind.Settings,
                "RestorePurchases" => ReUIIconKind.Store,
                "Exit" => ReUIIconKind.ExitDoor,
                _ => ReUIIconKind.None
            };
            // The original focus graphic sits over two independent mirrored chrome halves.
            // Keep its binding as the full-sized hit surface; move it behind the live content.
            target.transform.SetAsFirstSibling();
            target.enabled = true;
            target.color = Color.white;
            target.raycastTarget = true;
            Stretch(target.rectTransform);
            Actuator(button,target,hero ? DeckSurface.Primary : mode ? DeckSurface.Action : DeckSurface.Utility);
            ModernGlass.Project(target,hero ? HoloGlassKind.Launch :
                mode ? HoloGlassKind.Action : HoloGlassKind.Key);
            var horizontal = button.GetComponent<HorizontalLayoutGroup>();
            if (horizontal) horizontal.enabled = false;
            if (left.TryGetComponent<Image>(out var oldLeft)) oldLeft.enabled = false;
            if (right.TryGetComponent<Image>(out var oldRight)) oldRight.enabled = false;
            float inset=hero?90:mode?76:56;
            left.anchorMin = new Vector2(0,0);
            left.anchorMax = new Vector2(0,1);
            left.pivot = new Vector2(0,.5f);
            left.anchoredPosition = Vector2.zero;
            left.sizeDelta = new Vector2(inset,0);
            // Original art mirrored both the right cap and its child.
            left.localScale = right.localScale = Vector3.one;
            if (source) source.rectTransform.localScale = Vector3.one;
            if (label) label.rectTransform.localScale = Vector3.one;
            if (customInput && right.Find("InputField") is RectTransform field &&
                field.TryGetComponent<InputField>(out var input))
            {
                field.localScale = Vector3.one;
                Stretch(field,107,6,0,6);
                var command = Label(right,"Deck editor caption",ReUIBridge.Local("舰船编辑","Ship editor"),21,ReUIHoloGlass.Caption);
                Place(command.rectTransform,0,0,103,43,0,.5f,0,.5f);
                // This label is the editor command, adjacent to a separately focusable hull ID field.
                command.raycastTarget=true;
                if(right.TryGetComponent<Image>(out var actionPlate))
                {
                    actionPlate.enabled=true;
                    actionPlate.color=Color.clear;
                    actionPlate.raycastTarget=true;
                }
                if (input.placeholder is Text hint)
                {
                    hint.rectTransform.localScale = Vector3.one;
                    hint.text = ReUIBridge.Local("舰船 ID","Ship ID");
                    Typeset(hint,19,Quiet,TextAnchor.MiddleCenter);
                    Stretch(hint.rectTransform,6,2,6,2);
                }
                if (input.textComponent)
                {
                    var value = input.textComponent;
                    value.rectTransform.localScale = Vector3.one;
                    Typeset(value,20,ReUIFlightDeck.Text,TextAnchor.MiddleCenter);
                    Stretch(value.rectTransform,6,2,6,2);
                }
                Actuator(input,field.GetComponent<Image>(),DeckSurface.Action);
                ModernGlass.Project(field.GetComponent<Image>(),HoloGlassKind.Inlay);
            }
            Stretch(right,inset,0,hero?82:mode?27:14,0);
            if (source && icon != ReUIIconKind.None)
            {
                source.enabled = false;
                foreach (var previous in source.GetComponentsInChildren<ReUIIconGraphic>(true))
                    if (previous.name != "Deck icon") previous.gameObject.SetActive(false);
                float side=hero?51:mode?43:32;
                Place(source.rectTransform,0,0,side,side,.5f,.5f,.5f,.5f);
                var glyph = Glyph(source.transform,"Deck icon",icon,hero ? Ink : mode ? Accent : Soft);
                Stretch(glyph.rectTransform);
            }
            if (!customInput && label)
            {
                Typeset(label,hero ? 37 : mode ? 31 : 22,hero ? Ink : mode ? ReUIFlightDeck.Text : ReUIHoloGlass.Caption,
                    TextAnchor.MiddleLeft,hero||mode?FontStyle.Bold:FontStyle.Normal);
                if(hero||mode)
                {
                    // A two-line card separates story play from the two self-contained game modes.
                    var copy=button.name switch
                    {
                        "NewGame"=>ReUIBridge.Local("从序章出发，探索星图","Begin the campaign"),
                        "Continue"=>ReUIBridge.Local("接续上次的航程","Resume your voyage"),
                        "Combat"=>ReUIBridge.Local("自由编组双方舰队","Build both fleets"),
                        _=>ReUIBridge.Local("驾驶护卫舰穿越四个星区","Frigate run · Four sectors")
                    };
                    var detail=Label(right,"Mode summary",copy,hero?22:20,
                        hero?new Color(.026f,.128f,.166f):new Color(.80f,.882f,.94f));
                    void Band(RectTransform line,float y0,float y1)
                    {
                        line.anchorMin=new Vector2(0,y0);
                        line.anchorMax=new Vector2(1,y1);
                        line.offsetMin=line.offsetMax=Vector2.zero;
                    }
                    Band(label.rectTransform,.405f,.907f);
                    Band(detail.rectTransform,.103f,.403f);
                }
                else Stretch(label.rectTransform,0,1,0,1);
            }
            if (hero || mode)
            {
                // A small etched flight path ends at the edge of the card, never over its text.
                var trace=ReUILaunchTrace.Bind(button.transform,"Course trace",hero ?
                    ReUILaunchTrace.Motif.Launch : button.name=="Combat" ?
                    ReUILaunchTrace.Motif.Encounter : ReUILaunchTrace.Motif.Transit, hero ? Ink : Accent);
                Place(trace,-10,0,70,72,1,.5f,1,.5f);
            }
            if (hero)
            {
                var arrow = Glyph(button.transform,"Deck launch",ReUIIconKind.Forward,Ink);
                Place(arrow.rectTransform,-45,0,26,26,1,.5f,.5f,.5f);
            }
            // Preserve an editor-enabled database's interactive ID field and its caret.
            if (!button.TryGetComponent<LayoutElement>(out var element))
                element = button.gameObject.AddComponent<LayoutElement>();
            element.layoutPriority = 5;
            element.minWidth = 0;
            element.preferredWidth = 0;
            element.flexibleWidth = 1;
            element.minHeight = hero ? 68 : mode ? 58 : 48;
            element.preferredHeight = hero ? 106 : mode ? 83 : 66;
            element.flexibleHeight = 0;
        }

        private static void StyleMasthead(Canvas canvas)
        {
            var branding = canvas.transform.Find("ThreeBodyBranding") as RectTransform;
            if (!branding) return;
            var title = branding.Find("Title")?.GetComponent<Text>();
            var people = branding.Find("Developers")?.GetComponent<Text>();
            var credit = branding.Find("OriginalAuthor")?.GetComponent<Text>();
            if (!title || !people || !credit) return;
            Stretch(branding);
            var wash = ReUILaunchTrace.Bind(branding,"Deck shade",ReUILaunchTrace.Motif.Shade,Ink);
            wash.SetAsFirstSibling();
            var footer = Decor(branding,"Deck credits shade",ReUIDeckMotif.FadeBottom,Alpha(Ink,.97f));
            footer.transform.SetSiblingIndex(1);

            // Preserve every credit. Only split the existing lines into columns, never invent staff names.
            if (branding.Find("Deck crew B") == null)
            {
                string[] lines = people.text.Split('\n');
                if (lines.Length == 6)
                {
                    people.text = lines[0] + "\n" + lines[3];
                    Label(branding,"Deck crew B",lines[1] + "\n" + lines[4],19,Soft);
                    Label(branding,"Deck crew C",lines[2] + "\n" + lines[5],19,Soft);
                }
            }
            Typeset(title,88,ReUIFlightDeck.Text,TextAnchor.MiddleLeft,FontStyle.Bold);
            Typeset(people,19,Soft,TextAnchor.MiddleLeft);
            Typeset(credit,17,Soft,TextAnchor.MiddleLeft);
            var version = canvas.transform.Find("VerstionInfo")?.GetComponent<Text>();
            if (version)
            {
                if (version.transform.GetSiblingIndex() < branding.GetSiblingIndex())
                    version.transform.SetSiblingIndex(branding.GetSiblingIndex());
                Typeset(version,18,Accent,TextAnchor.MiddleRight);
#if !UNITY_EDITOR
                // The packed build can have a newer release id than the database.
                if(!string.IsNullOrWhiteSpace(Application.version))version.text=Application.version;
#endif
            }
            Decor(branding,"Deck seal",ReUIDeckMotif.Orbit,Accent);
            var sceneName=Label(branding,"Deck subtitle","THREE BODY  /  EVENT HORIZON",17,Accent);
            sceneName.resizeTextMinSize=14;
            Decor(branding,"Deck rule",ReUIDeckMotif.Rule,Alpha(Accent,.54f));
            Decor(branding,"Deck credit line",ReUIDeckMotif.Index,Alpha(Soft,.78f));
        }

        internal static void QuickBattleSetup(Transform dialog,bool allyConfigured)
        {
            if(!ReUIBootstrap.IsEnabled || !dialog) return;
            QuickBattleRow(dialog.Find("UseMyFleet"),true,ReUIIconKind.Fleet,false);
            QuickBattleRow(dialog.Find("UseConfiguredAllies"),true,ReUIIconKind.Shield,false);
            QuickBattleRow(dialog.Find("ConfigureEnemyFleet"),false,ReUIIconKind.QuickBattle,true);
            QuickBattleRow(dialog.Find("ConfigureAllyFleet"),false,ReUIIconKind.Fleet,allyConfigured);
            QuickBattleRow(dialog.Find("QuickBattleBack"),false,ReUIIconKind.Back,false);
            if(dialog is RectTransform rt) LayoutRebuilder.MarkLayoutForRebuild(rt);
        }

        private static void QuickBattleRow(Transform row,bool toggleRow,ReUIIconKind kind,bool emphasized)
        {
            if(!row || !(row is RectTransform rt)) return;
            var surface=row.GetComponent<Image>();
            var action=row.GetComponent<Selectable>();
            if(!surface || !action) return;
            Actuator(action,surface,emphasized?DeckSurface.Action:DeckSurface.Utility);
            ModernGlass.Project(surface,emphasized?HoloGlassKind.Action:HoloGlassKind.Utility);
            var layout=row.GetComponent<LayoutElement>();
            if(layout) layout.minHeight=layout.preferredHeight=toggleRow?56:58;
            var label=row.Find("Label")?.GetComponent<Text>();
            if(label)
            {
                Typeset(label,23,action.interactable?ReUIFlightDeck.Text:Quiet,TextAnchor.MiddleLeft,
                    emphasized?FontStyle.Bold:FontStyle.Normal);
                label.rectTransform.anchorMin=Vector2.zero;
                label.rectTransform.anchorMax=Vector2.one;
                label.rectTransform.offsetMin=new Vector2(67f,0f);
                label.rectTransform.offsetMax=new Vector2(-20f,0f);
                label.raycastTarget=false;
            }
            if(toggleRow)
            {
                var check=row.Find("CheckBackground")?.GetComponent<Image>();
                if(check)
                {
                    ModernGlass.Style(check,DeckSurface.Row);
                    var r=check.rectTransform;
                    r.anchorMin=r.anchorMax=new Vector2(0,.5f);
                    r.pivot=new Vector2(0,.5f);r.anchoredPosition=new Vector2(24f,0);
                    r.sizeDelta=new Vector2(27f,27f);check.raycastTarget=false;
                }
                var mark=row.Find("CheckBackground/Checkmark")?.GetComponent<Image>();
                if(mark){mark.color=Accent;mark.raycastTarget=false;}
            }
            else
            {
                var glyph=Glyph(row,"Configuration glyph",kind,emphasized?Accent:Soft);
                Place(glyph.rectTransform,38,0,26,26,0,.5f,.5f,.5f);
                glyph.raycastTarget=false;
            }
        }

        internal static void FleetPicker(RectTransform panel, bool adventure)
        {
            if (!ReUIBootstrap.IsEnabled || !panel) return;
            ModernGlass.Style(panel.GetComponent<Image>(), DeckSurface.Popup);
            var title = panel.Find("Title")?.GetComponent<Text>();
            if (title)
            {
                Typeset(title,30,ReUIFlightDeck.Text,TextAnchor.MiddleLeft,FontStyle.Bold);
                title.rectTransform.anchorMin = new Vector2(.044f, adventure ? .86f : .91f);
                title.rectTransform.anchorMax = new Vector2(.96f,.996f);
                title.rectTransform.offsetMin = title.rectTransform.offsetMax = Vector2.zero;
            }
            var note = panel.Find("Note")?.GetComponent<Text>();
            if (note)
            {
                Typeset(note,20,Soft,TextAnchor.MiddleLeft);
                note.rectTransform.anchorMin = new Vector2(.044f,.756f);
                note.rectTransform.anchorMax = new Vector2(.956f,.864f);
            }
            var list = panel.Find(adventure ? "Ships" : "Viewport");
            if (list && list.TryGetComponent<Image>(out var bg)) bg.color = Alpha(Ink,.9f);
            var content = list?.Find(adventure ? "Viewport/Content" : "Content");
            if (content)
            {
                int index = 0;
                foreach (Transform row in content)
                {
                    var entry = row.GetComponent<Image>();
                    if (entry && !adventure)
                        entry.color = index++ % 2 == 0 ? Raised : Surface;
                    var name = row.Find(adventure ? "Label" : "Name")?.GetComponent<Text>();
                    if (name) Typeset(name,23,ReUIFlightDeck.Text,TextAnchor.MiddleLeft);
                    var count = row.Find("Count")?.GetComponent<Text>();
                    if (count) Typeset(count,24,Accent,TextAnchor.MiddleCenter,FontStyle.Bold);
                }
            }
            foreach (var button in panel.GetComponentsInChildren<Button>(true))
            {
                bool primary = button.name == "Done";
                var image = button.GetComponent<Image>();
                Actuator(button,image,primary ? DeckSurface.Primary :
                    button.name == "Clear" ? DeckSurface.Danger : DeckSurface.Action);
                var label = button.GetComponentInChildren<Text>(true);
                if (label && button.name != "Ship")
                    Typeset(label,24,primary ? Ink : ReUIFlightDeck.Text,TextAnchor.MiddleCenter,FontStyle.Bold);
            }
        }
    }

    // Static vector ink on UGUI's shared material. No tick, texture, second camera or input.
    // Kept outside the orbital scene so pressing a line still hits the original control.
    [DisallowMultipleComponent]
    internal sealed class ReUILaunchTrace : MaskableGraphic
    {
        internal enum Motif { Shade, Launch, Encounter, Transit, Check }
        private Motif _motif;
        internal static RectTransform Bind(Transform parent,string id,Motif motif,Color ink)
        {
            var item=Ornament<ReUILaunchTrace>(parent,id);
            item.raycastTarget=false;
            item.color=ink;
            if(item._motif!=motif){item._motif=motif;item.SetVerticesDirty();}
            return item.rectTransform;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var r=GetPixelAdjustedRect();
            if(r.width<1 || r.height<1)return;
            var ink=color;
            if(_motif==Motif.Shade)
            {
                // Feather both axes, leaving the centre and accretion disc unobscured.
                for(int j=0;j<4;j++)
                for(int i=0;i<4;i++)
                {
                    float a=(i==0?.86f:i==1?.77f:i==2?.49f:0f)*(j==0?0f:j==1?.83f:1f);
                    mesh.AddVert(r.min+new Vector2(r.width*i/3f,r.height*j/3f),Alpha(ink,a),Vector2.zero);
                    if(i==0||j==0)continue;
                    int k=j*4+i;
                    mesh.AddTriangle(k-5,k-1,k);mesh.AddTriangle(k-5,k,k-4);
                }
                return;
            }

            float scale=Mathf.Min(r.width,r.height)/70f;
            void Stroke(Vector2 a,Vector2 b,float weight,float opacity)
            {
                var dir=(b-a).normalized;
                var n=new Vector2(-dir.y,dir.x)*(.5f*weight*scale);
                var c=Alpha(ink,opacity);
                int v=mesh.currentVertCount;
                a=r.center+a*scale;b=r.center+b*scale;
                mesh.AddVert(a-n,c,Vector2.zero);mesh.AddVert(a+n,c,Vector2.zero);
                mesh.AddVert(b+n,c,Vector2.zero);mesh.AddVert(b-n,c,Vector2.zero);
                mesh.AddTriangle(v,v+1,v+2);mesh.AddTriangle(v,v+2,v+3);
            }
            void Dot(float x,float y,float radius,float a)
                =>Stroke(new Vector2(x-radius,y),new Vector2(x+radius,y),radius*2f,a);
            void Arc(float radius,float start,float sweep,int steps,float weight,float opacity)
            {
                Vector2 Point(float deg)
                    =>new Vector2(Mathf.Cos(deg*Mathf.Deg2Rad),Mathf.Sin(deg*Mathf.Deg2Rad))*radius;
                var p=Point(start);
                for(int i=1;i<=steps;i++)
                {
                    var q=Point(start+sweep*i/steps);
                    Stroke(p,q,weight,opacity);p=q;
                }
            }
            switch(_motif)
            {
                case Motif.Check:
                    Stroke(new Vector2(-25,1),new Vector2(-6,-18),9.5f,1f);
                    Stroke(new Vector2(-10,-18),new Vector2(26,20),9.5f,1f);
                    break;
                case Motif.Launch:
                    Arc(23f,0,360,32,1.6f,.39f);
                    Arc(29f,124,93,10,1.9f,.58f);
                    Dot(16,24,2.2f,.75f);
                    break;
                case Motif.Encounter:
                    Arc(22f,18,108,11,1.2f,.40f);
                    Arc(22f,198,108,11,1.2f,.40f);
                    Stroke(new Vector2(-26,-17),new Vector2(23,16),1.1f,.28f);
                    Stroke(new Vector2(-16,16),new Vector2(15,-15),1.1f,.28f);
                    Dot(-16,16,2.1f,.72f);Dot(23,16,2.1f,.50f);Dot(-26,-17,2.1f,.76f);
                    break;
                case Motif.Transit:
                    Stroke(new Vector2(-23,-12),new Vector2(-7,6),1.3f,.38f);
                    Stroke(new Vector2(-7,6),new Vector2(9,2),1.3f,.38f);
                    Stroke(new Vector2(9,2),new Vector2(21,21),1.3f,.38f);
                    Dot(-23,-12,2.5f,.84f);Dot(-7,6,2f,.61f);
                    Dot(9,2,2f,.61f);Dot(21,21,2.5f,.84f);
                    Arc(23f,189,118,12,1.2f,.32f);
                    break;
            }
        }
    }

    // Keep both legacy animation envelopes and their input/back-button handlers. Cards
    // can extend beyond the right envelope; their hit boxes are still the original buttons.
    [DisallowMultipleComponent]
    internal sealed class ReUIMenuRuler : MonoBehaviour
    {
        private RectTransform _menu, _canvas;
        private bool _arranging;
        private Rect _lastSafe;
        private int _visible;
        private Button _main,_start,_resume,_combat,_expedition,_settings,_leave,_edit,_reload,_legal;
        private readonly System.Collections.Generic.List<Button> _tools = new();
        private readonly System.Collections.Generic.List<Button> _strip = new();

        private void OnRectTransformDimensionsChange() => Arrange();
        private void LateUpdate()
        {
            if(!_canvas)return;
            if(_lastSafe!=Screen.safeArea||_visible!=Signature()||_menu.childCount!=_count)Arrange();
        }

        private int _count;
        private int Signature()
        {
            int value=0;
            for(int i=0;i<_tools.Count;i++)if(Live(_tools[i]))value|=1<<i;
            return value*32+(Live(_start)?1:0)+(Live(_resume)?2:0)+(Live(_combat)?4:0)+
                (Live(_expedition)?8:0)+(Live(_legal)?16:0);
        }

        private static bool Live(Button b)=>b&&b.gameObject.activeSelf;
        private Button Get(string name)=>_menu.Find(name)?.GetComponent<Button>();
        internal void Initialize(VerticalLayoutGroup layout)
        {
            _menu=(RectTransform)transform;
            _canvas=transform.parent as RectTransform;
            layout.enabled=false;
            _start=Get("NewGame");
            _resume=Get("Continue");
            _combat=Get("Combat");
            _expedition=Get("Adventure");
            _settings=Get("Settings");
            _leave=Get("Exit");
            _legal=Get("PrivacyPolicy");
            _edit=Get("Constructor");
            _reload=_canvas.Find("LeftPanel/ReloadDatabase")?.GetComponent<Button>();
            _tools.Clear();
            _tools.Add(_leave);
            _tools.Add(_settings);
            _tools.Add(_edit);
            _tools.Add(_reload);
            foreach(Transform child in _menu)
                if(child.TryGetComponent<Button>(out var b)&&b!=_start&&b!=_resume&&b!=_combat&&
                    b!=_expedition&&b!=_legal&&!_tools.Contains(b))_tools.Add(b);
            _count=_menu.childCount;
        }

        internal void Arrange()
        {
            if(!_canvas||!_menu||_canvas.rect.width<1||_arranging)return;
            _arranging=true;
            try
            {
                if(_menu.childCount!=_count)Initialize(_menu.GetComponent<VerticalLayoutGroup>());
                _lastSafe=Screen.safeArea;
                _visible=Signature();
                var b=new ReUIBridge.Frame(_canvas,.045f,.032f);
                _main=Live(_resume)?_resume:_start;
                // The border belongs to the safe rectangle, not to the physical screen.
                // The common debug key is anchored at safeLeft+16, width 58.
                var safe=Insets(_canvas);
                var nearby=Live(_legal)?_legal:null;
                float legalWidth=Mathf.Min(b.W*.178f,200f);
                float foot=Mathf.Max(b.X,safe.x+90f);
                float footEnd=b.Right-(nearby?legalWidth+16f:0f);
                float available=footEnd-foot;
                bool stacked=available<985f;
                float shelf=stacked?93f:67f;
                float stamp=b.Y+shelf+14f;
                float height=Mathf.Clamp(.145f*b.H,102f,130f);
                float margin=b.Gap;
                void Box(Button button,float x,float y,float w,float h)
                {
                    if(!button)return;
                    var rt=(RectTransform)button.transform;
                    if(button==_reload)ReUIBridge.Box(rt,x,y,w,h);
                    else Place(rt,x-_canvas.rect.width,y,w,h,1,0,0,0);
                }

                // Keep developer actions live, but leave the optical centre to the fleet.
                // Pair reload/editor on the next line if they will not fit beside the title.
                _strip.Clear();
                float x=b.Right,top=b.Top;
                float small=Mathf.Clamp(b.H*.079f,62f,75f);
                float scale=Mathf.Min(b.W*.36f/395f,Mathf.Clamp(b.H/803f,.80f,1.13f));
                float brandLimit=b.X+395f*scale+20f;
                foreach(var action in _tools)
                {
                    if(!Live(action))continue;
                    float w=action==_edit?294f:action==_reload?213f:action==_settings?139f:action==_leave?124f:198f;
                    float pair=action==_edit&&Live(_reload)?221f:0f;
                    if(x!=b.Right && x-w-pair<brandLimit){x=b.Right;top-=small+8f;}
                    Box(action,x-w,top-small,w,small);
                    x-=w+(action==_settings?18f:8f);
                    _strip.Add(action);
                }
                var quick=Live(_combat)?_combat:null;
                var journey=Live(_expedition)?_expedition:null;
                var topRight=Live(_leave)?_leave:Live(_settings)?_settings:null;
                for(int i=0;i<_strip.Count;i++)
                {
                    var control=_strip[i];
                    var down=control==_leave&&journey?journey:control==_settings&&quick?quick:_main;
                    ReUIBridge.Chain(control,i+1<_strip.Count?_strip[i+1]:null,i>0?_strip[i-1]:null,null,down);
                }

                int modes=(quick?1:0)+(journey?1:0);
                float primary=modes==0?Mathf.Min(630f,b.W):modes==1?b.W*.53f:b.W*.384f;
                float segment=modes==0?0:(b.W-primary-margin*modes)/modes;
                void Launch(Button button,float from,float width,bool hero)
                {
                    if(!button)return;
                    Box(button,from,stamp,width,height);
                    var trace=button.transform.Find("Course trace");
                    bool draw=hero?width>=440f:width>=421f;
                    ReUIBridge.SetActive(trace,draw);
                    if(button.transform.Find("Right") is RectTransform right)
                        Stretch(right,hero?90f:76f,0f,draw?83f:hero?62f:16f,0f);
                }
                Launch(_main,b.X,primary,true);
                float slot=b.X+primary+margin;
                if(quick){Launch(quick,slot,segment,false);slot+=segment+margin;}
                if(journey)Launch(journey,slot,segment,false);
                Box(_legal,b.Right-legalWidth,b.Y+5f,legalWidth,57f);
                ReUIBridge.Chain(_main,null,quick?quick:journey,Live(_edit)?_edit:_settings,nearby);
                ReUIBridge.Chain(quick,_main,journey,_settings,nearby);
                ReUIBridge.Chain(journey,quick?quick:_main,null,topRight,nearby);
                ReUIBridge.Chain(nearby,_main,null,journey?journey:quick?quick:_main,null);

                var brand=_canvas.Find("ThreeBodyBranding");
                if(!brand||!brand.Find("Deck seal"))return;
                void At(string id,float u,float v,float w,float h)=>ReUIBridge.Box(brand.Find(id),u,v,w,h);
                float titleY=b.Top-105f*scale;
                float captionY=titleY-35f*scale;
                float washH=Mathf.Min(_canvas.rect.height,(_canvas.rect.height-captionY)+118f*scale);
                At("Deck shade",0,_canvas.rect.height-washH,b.X+630f*scale,washH);
                At("Deck credits shade",0,0,_canvas.rect.width,stamp+height+28f);
                At("Title",b.X-4f,titleY,393f*scale,112f*scale);
                At("Deck seal",b.X,captionY,33f*scale,33f*scale);
                At("Deck subtitle",b.X+43f*scale,captionY,293f*scale,33f*scale);
                At("Deck rule",b.X+342f*scale,captionY+16f*scale,43f*scale,1.45f);

                // Keep all six credits, original author, release and the Android privacy link.
                // On compact screens the byline has its own baseline instead of sharing a column.
                float byline=Mathf.Min(372f,available*.33f);
                float third=(stacked?available:available-byline-22f)/3f;
                float creditY=b.Y+(stacked?27f:2f);
                At("Deck credit line",b.X,stamp-11f,b.W,1.4f);
                At("Developers",foot,creditY,third-7f,62f);
                At("Deck crew B",foot+third,creditY,third-7f,62f);
                At("Deck crew C",foot+third*2f,creditY,third-7f,62f);
                float versionWidth=stacked?Mathf.Min(251f,available*.36f):byline;
                At("OriginalAuthor",stacked?foot:footEnd-byline,b.Y+(stacked?0f:32f),
                    stacked?available-versionWidth-12f:byline,27f);
                if(brand.Find("OriginalAuthor")?.GetComponent<Text>() is Text author)
                    author.alignment=stacked?TextAnchor.MiddleLeft:TextAnchor.MiddleRight;
                if(_canvas.Find("VerstionInfo") is RectTransform version)
                    ReUIBridge.Box(version,footEnd-versionWidth,b.Y+(stacked?0f:5f),versionWidth,27f);
            }
            finally{_arranging=false;}
        }
    }
}
