using Gui.ComponentList;
using UnityEngine;
using UnityEngine.UI;
using static ReUI.ReUIFlightDeck;

namespace ReUI
{
    internal static class ReUIShipEditorStyler
    {
        internal static void Apply(Canvas canvas)
        {
            if (!canvas || canvas.gameObject.scene.name != "ShipEditorScene") return;
            var window = ReUISpecializedVisuals.FindPath(canvas.transform, "ShipEditorWindow");
            if (!window) return;
            var safe = Insets((RectTransform)canvas.transform);
            // Insets live on the existing rails, not on the editor camera or its projection.
            // Never modify the grid, drag handling, or the measured width of the component inspector.
            var toolbar = window.Find("Buttons") as RectTransform;
            if (toolbar && toolbar.TryGetComponent<VerticalLayoutGroup>(out var layout))
            {
                toolbar.offsetMin = new Vector2(-128-safe.z, safe.y);
                toolbar.offsetMax = new Vector2(-safe.z, -safe.w);
                layout.spacing = 8;
                layout.padding = new RectOffset(9,10,10,10);
                layout.childControlHeight = layout.childControlWidth = true;
                layout.childForceExpandHeight = false;
                layout.childForceExpandWidth = true;
                foreach (Transform child in toolbar)
                {
                    if (!child.TryGetComponent<Selectable>(out var action))
                    {
                        if (child.name == "Separator" && child.TryGetComponent<LayoutElement>(out var spacer))
                        {
                            spacer.minHeight = 0;
                            spacer.preferredHeight = 20;
                            spacer.flexibleHeight = 1;
                        }
                        continue;
                    }
                    var caption = child.name switch
                    {
                        "BackButton" => "上一级", "ShipsButton" => "舰船", "UndoButton" => "撤销",
                        "BuildsButton" => "方案", "ClearButton" => "清空", "ExitButton" => "退出",
                        _ => null
                    };
                    if (caption == null) continue;
                    RowSize(child,84,66,99);
                    bool clear = child.name == "ClearButton";
                    StyleRail(action,clear ? DeckSurface.Danger : DeckSurface.Action);
                    if (child.Find("Icon") is RectTransform icon)
                    {
                        Place(icon,0,12,38,38,.5f,.5f,.5f,.5f);
                        icon.localScale = Vector3.one;
                    }
                    var text = Label(child,"Deck caption",caption,20,clear ? new Color(1,.77f,.74f) :
                        ReUIFlightDeck.Text, TextAnchor.MiddleCenter);
                    Place(text.rectTransform,0,-19,90,27,.5f,.5f,.5f,.5f);
                }
                LayoutRebuilder.MarkLayoutForRebuild(toolbar);
            }
            var header = window.Find("Header") as RectTransform;
            if (header && header.TryGetComponent<HorizontalLayoutGroup>(out var row))
            {
                // Reserve the same 500 + 128 used by the native editor.
                header.offsetMin = new Vector2(safe.x,-safe.w-96);
                header.offsetMax = new Vector2(-628-safe.z,-safe.w);
                row.spacing = 10;
                foreach (Transform child in header)
                {
                    if (child.TryGetComponent<Selectable>(out var action))
                    {
                        StyleRail(action,DeckSurface.Utility);
                        if (child.Find("Icon") is RectTransform glyph) Place(glyph,0,0,39,39,.5f,.5f,.5f,.5f);
                    }
                    if (child.name == "ShipName")
                    {
                        ModernGlass.Style(child.GetComponent<Image>(),DeckSurface.Tray);
                        var edit = child.GetComponentInChildren<InputField>(true);
                        if (!edit) continue;
                        if (edit.textComponent) edit.textComponent.color = ReUIFlightDeck.Text;
                        if (edit.placeholder) edit.placeholder.color = Soft;
                        edit.selectionColor = Alpha(Accent,.33f);
                    }
                }
            }
            var inspector = window.Find("RightPanel") as RectTransform;
            if (!inspector) return;
            inspector.offsetMin = new Vector2(-628-safe.z,safe.y);
            inspector.offsetMax = new Vector2(-128-safe.z,-safe.w);
            foreach (Transform sheet in inspector)
            {
                var bg = sheet.GetComponent<Image>();
                if (!bg) continue;
                bool detail = sheet.GetComponent<ShipEditor.UI.ComponentPanel>();
                ModernGlass.Style(bg,detail ? DeckSurface.Popup : DeckSurface.Window);
            }
            ReUIRefitDeck.Mount(canvas,window);
        }

        // Group rows are pooled; refresh only the row that was actually rebound. Retain
        // the user's real icons when an item is outside the semantic icon dictionary.
        internal static void StyleGroup(GroupListItem group)
        {
            if (!group || group.Node == null) return;
            if (group.gameObject.scene.name != "ShipEditorScene") return;
            var root = group.transform;
            var action = root.GetComponent<Selectable>();
            bool current = group.CollapseIcon && group.CollapseIcon.activeSelf;
            bool empty = action && !action.interactable;
            var band = Ornament<Image>(root,"Deck category");
            band.transform.SetAsFirstSibling();
            Stretch(band.rectTransform,1,3,1,3);
            ModernGlass.Style(band,current ? DeckSurface.Current : empty ? DeckSurface.Row : DeckSurface.Category);
            ModernGlass.Project(band,current?HoloGlassKind.LedgerOpen:HoloGlassKind.Ledger);
            if (action)
            {
                if (action.targetGraphic is Image focus && focus != band)
                    ModernGlass.Style(focus,DeckSurface.Overlay);
                Focus(action);
            }
            // Each prefab row is pooled. The legacy Next transform was mirrored for a
            // left-facing texture, reversing the new vector chevron a second time.
            // Normalize only the decoration. Keep the button, label and row bounds intact.
            var body=root.Find("Body");
            if (body)
            {
                var layout=body.GetComponent<LayoutElement>()??body.gameObject.AddComponent<LayoutElement>();
                layout.flexibleWidth=1;
                layout.minWidth=0;
                if(body.TryGetComponent<HorizontalLayoutGroup>(out var row))
                {
                    row.spacing=6;
                    if(row.padding.left!=3||row.padding.right!=10)
                        row.padding=new RectOffset(3,10,0,0);
                }
            }
            var label=root.Find("Body/Name")?.GetComponentInChildren<Text>(true);
            if (label)
            {
                Typeset(label,23,current?Accent:empty?Soft:ReUIFlightDeck.Text,
                    TextAnchor.MiddleLeft,current?FontStyle.Bold:FontStyle.Normal);
                var slot=root.Find("Body/Name");
                var size=slot.GetComponent<LayoutElement>()??slot.gameObject.AddComponent<LayoutElement>();
                size.flexibleWidth=1; size.minWidth=0;
                size.minHeight=36; size.preferredHeight=60;
            }
            MarkArrow(group.ExpandIcon,false);
            MarkArrow(group.CollapseIcon,true);
            if(group.IconImage)
            {
                var glyph=group.IconImage.GetComponentInChildren<ReUIIconGraphic>(true);
                if(glyph)
                {
                    glyph.color=current?Accent:empty?Quiet:Color.Lerp(Soft,Accent,.49f);
                    glyph.rectTransform.localScale=Vector3.one*.77f;
                }
            }
        }

        private static void MarkArrow(GameObject host,bool expanded)
        {
            if(!host)return;
            var glyph=host.transform.Find("Modern category glyph")?.GetComponent<ReUIIconGraphic>();
            if(!glyph)return;
            if(host.TryGetComponent<LayoutElement>(out var slot))
            {
                slot.minWidth=slot.preferredWidth=34;
                slot.minHeight=slot.preferredHeight=34;
            }
            glyph.Kind=expanded?ReUIIconKind.Collapse:ReUIIconKind.Forward;
            var rect=glyph.rectTransform;
            rect.localScale=new Vector3(host.transform.localScale.x<0?-1:1,1,1);
            rect.localRotation=expanded ? Quaternion.Euler(0,0,90) : Quaternion.identity;
            glyph.color=expanded?Accent:Soft;
        }
    }
}
