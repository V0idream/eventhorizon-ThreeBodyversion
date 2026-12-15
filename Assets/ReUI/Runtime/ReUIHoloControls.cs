using UnityEngine;
using UnityEngine.UI;
using static ReUI.ReUIFlightDeck;

namespace ReUI
{
    /// <summary>Scope is the existing SettingsScene. Only the new presentation switch writes a preference.</summary>
    internal static class ReUIHoloControls
    {
        internal const string MotionKey = "ReUI.HoloReduceMotion";
        private const string SwitchName = "ReUI Projection Motion";
        private const string Extensions = "ReUI Display Extensions";

        // Honour the game's low-quality mode until the player makes an explicit choice.
        internal static bool ReduceMotion => PlayerPrefs.GetInt(MotionKey,
            PlayerPrefs.GetInt("graphicQuality",1) < 0 ? 1 : 0) != 0;

        internal static void StyleSettings(Canvas canvas, RectTransform rail, RectTransform panels)
        {
            if (!canvas || canvas.gameObject.scene.name != "SettingsScene" || !rail || !panels) return;
            ModernGlass.Project(panels.GetComponent<Image>(),HoloGlassKind.Pane);
            foreach (Transform child in rail)
            {
                if (!child.TryGetComponent<Selectable>(out _)) continue;
                var image = child.Find("Background")?.GetComponent<Image>() ?? child.GetComponent<Image>();
                ModernGlass.Project(image,child.name == "DeleteProgress" ? HoloGlassKind.Danger : HoloGlassKind.Rail);
            }

            // Keep native masks, checkmarks, sliders, dropdown templates, and tinted focus
            // overlays as they were. The opt-in is for existing backing plates only.
            foreach (var backing in panels.GetComponentsInChildren<ModernGlass>(true))
            {
                if (backing.Role != DeckSurface.Auto || backing.Dense || backing.transform == panels ||
                    !backing.TryGetComponent<Image>(out var image) || !image.enabled ||
                    image.transform.GetComponentInParent<Slider>(true) ||
                    image.transform.GetComponentInParent<Scrollbar>(true)) continue;
                var dropdown = image.GetComponentInParent<Dropdown>(true);
                if (dropdown && dropdown.template && image.transform.IsChildOf(dropdown.template)) continue;
                var toggle = image.GetComponentInParent<Toggle>(true);
                if (toggle && toggle.graphic == image) continue;
                ModernGlass.Project(image,HoloGlassKind.Inlay);
            }

            var root = canvas.rootCanvas ? canvas.rootCanvas : canvas;
            var panel = root.transform.Find(Extensions);
            if (!panel) return;
            ModernGlass.Project(panel.GetComponent<Image>(),HoloGlassKind.Dialog);
            var body = panel.Find("Content");
            if (!body || !body.GetComponent<VerticalLayoutGroup>()) return;
            EnsureSwitch(body);
        }

        private static void EnsureSwitch(Transform body)
        {
            var item = body.Find(SwitchName);
            if (!item)
            {
                var go = new GameObject(SwitchName, typeof(RectTransform), typeof(CanvasRenderer),
                    typeof(Image), typeof(Button), typeof(LayoutElement));
                go.layer = body.gameObject.layer;
                item = go.transform;
                item.SetParent(body,false);
                var dimensions = go.GetComponent<LayoutElement>();
                dimensions.minHeight = dimensions.preferredHeight = 72f;
                dimensions.flexibleWidth = 1f;
                var button = go.GetComponent<Button>();
                button.targetGraphic = go.GetComponent<Image>();
                button.onClick.AddListener(() =>
                {
                    PlayerPrefs.SetInt(MotionKey,ReduceMotion ? 0 : 1);
                    PlayerPrefs.Save();
                    StyleSwitch(button);
                });
            }
            StyleSwitch(item.GetComponent<Button>());
        }

        private static void StyleSwitch(Button button)
        {
            if (!button) return;
            var bg = button.GetComponent<Image>();
            var root = button.transform;
            var caption = Label(root,"Caption","减少动效",26,ReUIFlightDeck.Text);
            Stretch(caption.rectTransform,24,0,250,0);
            var value = Label(root,"Value",ReduceMotion ? "已开 · 静态玻璃" : "已关 · 入场轻扫",23,
                Accent,TextAnchor.MiddleRight);
            Stretch(value.rectTransform,250,0,24,0);
            Actuator(button,bg,DeckSurface.Action);
            ModernGlass.Project(bg,HoloGlassKind.Rail);
        }
    }
}
