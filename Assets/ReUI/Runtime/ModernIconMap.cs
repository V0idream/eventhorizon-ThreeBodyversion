using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
namespace ReUI
{
    public static class ModernIconMap
    {
        private static Dictionary<Sprite,ReUIIconKind> _icons;
        public static void Apply(Canvas canvas)
        {
            if (_icons == null)
            {
                _icons = new();
                void Add(string name, ReUIIconKind kind) { var sprite=Resources.Load<Sprite>("Textures/GUI/"+name);if(sprite!=null)_icons[sprite]=kind; }
                void Library(string name, ReUIIconKind kind) { foreach(var folder in new[]{"Icons/","Textures/Icons/"}) {var sprite=Resources.Load<Sprite>(folder+name);if(sprite!=null)_icons[sprite]=kind;} }
                Library("icon_gear",ReUIIconKind.Settings);Library("icon_fleet",ReUIIconKind.Fleet);Library("icon_ship",ReUIIconKind.Fleet);
                Library("icon_eye",ReUIIconKind.Visibility);
                Library("icon_journal",ReUIIconKind.Missions);Library("icon_swords",ReUIIconKind.Battle);Library("icon_weapon",ReUIIconKind.Battle);
                Library("icon_scanner",ReUIIconKind.StarMap);Library("icon_starmap",ReUIIconKind.StarMap);Library("icon_starsystem",ReUIIconKind.StarMap);
                Library("icon_left",ReUIIconKind.Back);Library("icon_exit",ReUIIconKind.Back);Library("icon_remove",ReUIIconKind.Close);
                Library("icon_refresh",ReUIIconKind.Reload);Library("icon_undo",ReUIIconKind.Undo);
                Library("icon_techtree",ReUIIconKind.Technology);Library("icon_player",ReUIIconKind.Captain);Library("icon_user",ReUIIconKind.Captain);
                Library("icon_cargo",ReUIIconKind.Equipment);Library("icon_resource",ReUIIconKind.Equipment);
                Library("icon_blueprint",ReUIIconKind.ShipEditor);Library("icon_repair",ReUIIconKind.ShipEditor);
                Library("icon_loadgame",ReUIIconKind.Load);Library("icon_savegame",ReUIIconKind.Save);Library("icon_moreinfo",ReUIIconKind.Info);
                Add("mothership_icon",ReUIIconKind.Fleet);Add("scull_icon",ReUIIconKind.QuickBattle);Add("controls",ReUIIconKind.Controls);
                Add("quest",ReUIIconKind.Missions);Add("tech_icon",ReUIIconKind.Technology);
                Add("skill",ReUIIconKind.Skills);Add("skill2",ReUIIconKind.Skills);
                Add("select_ship_icon",ReUIIconKind.Fleet);Add("ship",ReUIIconKind.Fleet);
                Add("shop_icon",ReUIIconKind.Store);Add("shoping_cart",ReUIIconKind.Store);
                Add("fight",ReUIIconKind.Battle);Add("starmap",ReUIIconKind.StarMap);Add("starmap2",ReUIIconKind.StarMap);
                Add("cross",ReUIIconKind.Close);Add("cross2",ReUIIconKind.Close);Add("left",ReUIIconKind.Back);
                Add("retreat_icon",ReUIIconKind.Back);Add("scrap_icon",ReUIIconKind.Equipment);
            }
            foreach(var image in canvas.GetComponentsInChildren<Image>(true))
            {
                if(IsContentArtwork(image)) { RestoreArtwork(image); continue; }
                if(image.GetComponentInParent<Gui.ComponentList.GroupListItem>() != null) continue;
                if(image.sprite==null || !_icons.TryGetValue(image.sprite,out var kind))continue;
                var button=image.GetComponentInParent<Selectable>();
                if(button==null || button.transform.parent?.GetComponent<Gui.MainMenu.MainMenu>() != null)continue;
                if(button.transform.Find("DeployLabel")!=null)continue;
                if(button is Toggle toggle && toggle.graphic==image)continue;
                var existing=image.transform.Find("Modern action glyph");
                if(!image.enabled && existing==null)continue;
                // The stock menu reuses artwork for unrelated actions (e.g. repair/settings).
                // Prefer its authored action over the fallback sprite meaning.
                if(button is Button action)
                    for(int i=0;i<action.onClick.GetPersistentEventCount();i++)
                    {
                        if(!(action.onClick.GetPersistentTarget(i) is Gui.MainMenu.MainMenu))continue;
                        switch(action.onClick.GetPersistentMethodName(i))
                        {
                            case "OpenSettings": kind=ReUIIconKind.Settings;break;
                            case "OpenConstructor": kind=ReUIIconKind.ShipEditor;break;
                            case "StartBattle": kind=ReUIIconKind.QuickBattle;break;
                            case "Exit": kind=ReUIIconKind.ExitDoor;break;
                        }
                    }
                if (button.name == "DebugLogButton") kind=ReUIIconKind.Log;
                if (button.name == "StarViewButton") kind=ReUIIconKind.SystemView;
                if (button.name == "GalaxyViewButton") kind=ReUIIconKind.GalaxyView;
                if (button.name == "KeySettings") kind=ReUIIconKind.Controls;
                if (button.name == "BuildsButton") kind=ReUIIconKind.Save;
                if (button.name == "ExitButton" && button.GetComponentInParent<ShipEditor.UI.ShipEditorWindow>()) kind=ReUIIconKind.ExitDoor;
                image.enabled=false;
                var child=existing!=null?existing.gameObject:new GameObject("Modern action glyph",typeof(RectTransform),typeof(CanvasRenderer),typeof(ReUIIconGraphic));
                child.layer=image.gameObject.layer; child.transform.SetParent(image.transform,false);
                var glyph=child.GetComponent<ReUIIconGraphic>();glyph.Kind=kind;glyph.color=Color.white;
                if(button.targetGraphic==image)
                {
                    button.targetGraphic=glyph;glyph.raycastTarget=image.raycastTarget;
                    if(button.transition==Selectable.Transition.SpriteSwap)button.transition=Selectable.Transition.ColorTint;
                }
                glyph.rectTransform.anchorMin=Vector2.zero;glyph.rectTransform.anchorMax=Vector2.one;
                glyph.rectTransform.offsetMin=glyph.rectTransform.offsetMax=Vector2.zero;
            }
            foreach(var group in canvas.GetComponentsInChildren<Gui.ComponentList.GroupListItem>(true)) ApplyGroup(group);
            foreach(var button in canvas.GetComponentsInChildren<Button>(true))
            {
                if(button.transform.parent?.GetComponent<Gui.MainMenu.MainMenu>() != null) continue;
                // Combat pause rows have separate icon/text surfaces. Their unsliced
                // legacy play/alien sprites were absent from the texture map.
                if(button.GetComponentInParent<Gui.Combat.CombatMenu>()!=null)
                {
                    for(var node=button.transform;node!=null;node=node.parent)
                    {
                        if(node.name=="Resume") { SetAction(button,ReUIIconKind.Resume); break; }
                        if(node.name=="NextEnemy") { SetAction(button,ReUIIconKind.NextEnemy); break; }
                    }
                }
                if(button.name == "ThreeBodyCaptainButton") SetAction(button,ReUIIconKind.Captain);
                else if(button.name == "Preview5RelationsButton") SetAction(button,ReUIIconKind.Faction);
                else if(button.name == "ThreeBodyStorylineButton") SetAction(button,ReUIIconKind.Story);
                for(int i=0;i<button.onClick.GetPersistentEventCount();i++)
                {
                    var method=button.onClick.GetPersistentMethodName(i);
                    if(button.onClick.GetPersistentTarget(i) is Gui.StarMap.GameMenu && method=="ShowFaction") SetAction(button,ReUIIconKind.Faction);
                    if(button.onClick.GetPersistentTarget(i) is Gui.MainMenu.MainMenu && method=="StartBattle") SetAction(button,ReUIIconKind.QuickBattle);
                }
            }
        }

        private static bool IsContentArtwork(Image image)
        {
            for(var node=image.transform;node!=null;node=node.parent)
                foreach(var behaviour in node.GetComponents<MonoBehaviour>())
                {
                    var type=behaviour!=null?behaviour.GetType().Name:"";
                    if(type=="TechItemViewModel" || type=="SkillTreeNode" || type=="ComponentListItem" ||
                       type=="SelectShipPanelItemViewModel" || type=="FactionViewModel") return true;
                }
            return false;
        }
        private static void RestoreArtwork(Image image)
        {
            var generated=image.GetComponentsInChildren<ReUIIconGraphic>(true);
            foreach(var glyph in generated) glyph.gameObject.SetActive(false);
            if(generated.Length>0) image.enabled=true;
        }
        public static ReUIIconKind GroupKind(string name)
        {
            switch(name)
            {
                case "$GroupAll": return ReUIIconKind.Equipment;
                case "$GroupWeapons": case "$GroupWeapon": return ReUIIconKind.Battle;
                case "$GroupArmor": return ReUIIconKind.Shield;
                case "$GroupEnergy": return ReUIIconKind.Energy;
                case "$GroupDrones": return ReUIIconKind.Drone;
                case "$GroupEngines": return ReUIIconKind.Engine;
                case "$GroupSpecial": return ReUIIconKind.Special;
                case "$GroupLeftSatellite": return ReUIIconKind.LeftSatellite;
                case "$GroupRightSatellite": return ReUIIconKind.RightSatellite;
                case "原版": return ReUIIconKind.OriginalContent;
                case "三体模组": return ReUIIconKind.ThreeBodyContent;
                case "其他模组": return ReUIIconKind.OtherContent;
                default: return ReUIIconKind.None;
            }
        }
        public static void ApplyGroup(Gui.ComponentList.GroupListItem group)
        {
            if(group==null || group.Node==null || group.IconImage==null)return;
            var kind=GroupKind(group.Node.Name);
            if(kind!=ReUIIconKind.None) SetImage(group.IconImage,kind);
            else RestoreArtwork(group.IconImage);
            if(group.ExpandIcon!=null) SetImage(group.ExpandIcon.GetComponent<Image>(),ReUIIconKind.Forward);
            if(group.CollapseIcon!=null) SetImage(group.CollapseIcon.GetComponent<Image>(),ReUIIconKind.Collapse);
            ReUIShipEditorStyler.StyleGroup(group);
        }
        private static void SetImage(Image image,ReUIIconKind kind)
        {
            if(image==null)return;
            var host=image.transform.Find("Modern category glyph");
            foreach(var old in image.GetComponentsInChildren<ReUIIconGraphic>(true)) old.gameObject.SetActive(false);
            if(host==null)
            {
                host=new GameObject("Modern category glyph",typeof(RectTransform),typeof(CanvasRenderer),typeof(ReUIIconGraphic)).transform;
                host.SetParent(image.transform,false);host.gameObject.layer=image.gameObject.layer;
            }
            image.enabled=false;host.gameObject.SetActive(true);
            var glyph=host.GetComponent<ReUIIconGraphic>();glyph.Kind=kind;glyph.color=Color.white;glyph.raycastTarget=false;
            glyph.rectTransform.anchorMin=Vector2.zero;glyph.rectTransform.anchorMax=Vector2.one;
            glyph.rectTransform.offsetMin=glyph.rectTransform.offsetMax=Vector2.zero;
        }
        public static void SetAction(Button button,ReUIIconKind kind)
        {
            Transform host=null;
            foreach(var old in button.GetComponentsInChildren<ReUIIconGraphic>(true)) if(old.name=="Modern semantic action")host=old.transform;
            Image source=null;
            foreach(var candidate in button.GetComponentsInChildren<Image>(true))
                if(candidate!=button.targetGraphic&&candidate.transform!=button.transform&&candidate.sprite!=null&&candidate.type!=Image.Type.Sliced&&candidate.GetComponent<ModernGlass>()==null){source=candidate;break;}
            foreach(var old in button.GetComponentsInChildren<ReUIIconGraphic>(true)) old.gameObject.SetActive(false);
            foreach(var image in button.GetComponentsInChildren<Image>(true))
                if(image!=button.targetGraphic && image.transform!=button.transform && image.GetComponent<ModernGlass>()==null && image.type!=Image.Type.Sliced) image.enabled=false;
            if(host==null)
            {
                host=new GameObject("Modern semantic action",typeof(RectTransform),typeof(CanvasRenderer),typeof(ReUIIconGraphic)).transform;
                host.gameObject.layer=button.gameObject.layer;
            }
            host.SetParent(source!=null?source.transform:button.transform,false);
            var glyph=host.GetComponent<ReUIIconGraphic>();host.gameObject.SetActive(true);glyph.Kind=kind;glyph.color=Color.white;
            glyph.rectTransform.anchorMin=Vector2.zero;glyph.rectTransform.anchorMax=Vector2.one;
            // Use the same inset for all bottom-navigation actions.
            glyph.rectTransform.offsetMin=source!=null?Vector2.zero:Vector2.one*14;glyph.rectTransform.offsetMax=-glyph.rectTransform.offsetMin;
        }
    }
}
