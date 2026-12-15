using UnityEngine;
using UnityEngine.UI;
using static ReUI.ReUIFlightDeck;

namespace ReUI
{
    internal static class ModernSettingsLayout
    {
        // These are authored icon slots, not check marks, focus layers or slider handles.
        // Reuse a glyph already created from a known sprite if available.
        private static ReUIIconGraphic BindSymbol(RectTransform slot, ReUIIconKind kind, Color tint)
        {
            if (slot.TryGetComponent<Image>(out var old)) old.enabled=false;
            var glyph=Glyph(slot,"Modern action glyph",kind,tint);
            glyph.raycastTarget=false;
            Stretch(glyph.rectTransform);
            return glyph;
        }

        internal static void Apply(Canvas canvas)
        {
            var root = canvas.transform.Find("Settings") as RectTransform;
            var nav = root?.Find("Buttons") as RectTransform;
            var panels = root?.Find("Panels") as RectTransform;
            if (!nav || !panels || !nav.TryGetComponent<VerticalLayoutGroup>(out _)) return;
            ModernGlass.Style(panels.GetComponent<Image>(),DeckSurface.Window);
            foreach (Transform child in nav)
            {
                if (!child.TryGetComponent<Selectable>(out var action)) continue;
                var caption = child.name switch
                {
                    "General" => "通用", "Combat" => "战斗", "Controls" => "操作",
                    "Account" => "账户", "LoadSave" => "存档", "Database" => "数据库",
                    "DefaultShip" => "默认舰船", "FactionEditor" => "阵营编辑",
                    "DeleteProgress" => "删除进度", "Exit" => "返回", _ => null
                };
                if (child.name == "ReUI Theme Palette Button")
                {
                    Actuator(action,child.GetComponent<Image>(),DeckSurface.Action);
                    var label = child.Find("Label")?.GetComponent<Text>();
                    if (label)
                    {
                        Typeset(label,23,ReUIFlightDeck.Text,TextAnchor.MiddleLeft);
                        Stretch(label.rectTransform,22,0,46,0);
                    }
                    // Preserve the real user-selected colour swatch and the palette callback.
                    if (child.Find("Preview") is RectTransform swatch) Place(swatch,-21,0,21,21,1,.5f,1,.5f);
                    continue;
                }
                if (caption == null) continue;
                bool destructive = child.name == "DeleteProgress";
                StyleRail(action,destructive ? DeckSurface.Danger : DeckSurface.Utility);
                string iconName = child.name switch
                {
                    "DefaultShip" => "ShipIcon", "FactionEditor" => "FactionIcon",
                    "DeleteProgress" => "ProhibitedIcon", _ => "Icon"
                };
                if (destructive)
                {
                    // The native DeleteProgress button owns input and confirmation. Its icon must be button-relative.
                    if (child.Find(iconName) is RectTransform authoredIcon) authoredIcon.gameObject.SetActive(false);
                }
                else if (child.Find(iconName) is RectTransform icon)
                {
                    Place(icon,16,0,40,40,0,.5f,0,.5f);
                    icon.localScale = Vector3.one;
                    var symbol = child.name switch
                    {
                        "General" => ReUIIconKind.Settings, "Combat" => ReUIIconKind.Battle,
                        "Controls" => ReUIIconKind.Controls, "Account" => ReUIIconKind.Captain,
                        "LoadSave" => ReUIIconKind.Save, "Database" => ReUIIconKind.Database,
                        "DefaultShip" => ReUIIconKind.Ship, "FactionEditor" => ReUIIconKind.Faction,
                        _ => ReUIIconKind.Back
                    };
                    BindSymbol(icon,symbol,destructive ? new Color(1,.69f,.64f) : Accent);
                }
                var text = Label(child,"Deck caption",caption,25,
                    destructive ? new Color(1,.7f,.68f) : ReUIFlightDeck.Text);
                Stretch(text.rectTransform,69,0,10,0);
            }
            var general = panels.Find("General/Scroll View/Content/General");
            if (general)
            {
                foreach (var path in new[] { "Language/LanguageLabel", "GraphicQuality/Text",
                    "FullScreenMode/Text", "RunInBackground/Text" })
                {
                    var text = general.Find(path)?.GetComponent<Text>();
                    if (text) Typeset(text,28,ReUIFlightDeck.Text,TextAnchor.MiddleLeft);
                }
                var language = general.Find("Language/Dropdown")?.GetComponent<Dropdown>();
                if (language && language.captionText)
                    Typeset(language.captionText,30,ReUIFlightDeck.Text,TextAnchor.MiddleLeft);
                foreach (var id in new[]{"Sound","Music"})
                {
                    if (!(general.Find(id+"/Image") is RectTransform source)) continue;
                    var glyph = BindSymbol(source,id == "Sound" ? ReUIIconKind.Sound : ReUIIconKind.Music,Accent);
                    Place(glyph.rectTransform,0,0,52,52,.5f,.5f,.5f,.5f);
                }
                foreach (var slider in general.GetComponentsInChildren<Slider>(true))
                {
                    if (!slider.handleRect || !slider.handleRect.parent) continue;
                    var railLine = Decor(slider.handleRect.parent,"Deck track",ReUIDeckMotif.Rule,Alpha(Soft,.42f));
                    var bar = railLine.rectTransform;
                    bar.anchorMin = new Vector2(0,.5f); bar.anchorMax = new Vector2(1,.5f);
                    bar.sizeDelta = new Vector2(0,3);
                    bar.anchoredPosition = Vector2.zero;
                    bar.SetAsFirstSibling();
                    if (slider.handleRect.TryGetComponent<Image>(out var handle)) handle.color = Accent;
                }
            }
            ReUIHoloControls.StyleSettings(canvas,nav,panels);
            ReUISettingsDeck.Mount(root,nav,panels);
        }
    }
}
