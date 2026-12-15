using System;
using System.Linq;
using Domain.Quests;
using Gui.Common;
using Session.Content;
using UnityEngine;
using UnityEngine.UI;

namespace Gui.StarMap
{
    // The story overview has no trigger or command interfaces. The log still owns all actions.
    internal sealed class StoryRoutePage
    {
        private static readonly int[] Ids =
        {
            BorderWarQuestBuilder.QuestId, AfterCeasefireQuestBuilder.Main,
            AfterCeasefireQuestBuilder.Manifest, AfterCeasefireQuestBuilder.Unmarked
        };
        private static readonly string[] Titles = { "边界战争", "停火之后", "失物清单", "没有识别码的船" };
        private static readonly string[] Tags = { "边境", "主线", "委托", "委托" };
        private readonly Func<IQuestData> _state;
        private readonly Text[] _status = new Text[4];
        private readonly Image[] _track = new Image[4];
        private readonly Text _turn;
        private readonly Image _sheet;
        private readonly Font _font;
        private readonly GameObject[] _review = new GameObject[4];

        internal StoryRoutePage(RectTransform panel, Func<IQuestData> read, Action log, Action<int> review, Action closeMainline)
        {
            _state = read;
            _font = Resources.Load<Font>("UI/Fonts/NotoSansCJKsc-Regular") ??
                Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var color = ThreeBodyUiPalette.PanelDeep;
            color.a = 1;
            _sheet = Paint(panel, "BorderPage", .01f, .091f, .99f, .995f, color);
            var root = _sheet.rectTransform;
            Label(root, "Route", "边境航线", .048f, .822f, .72f, .99f, 32,
                TextAnchor.MiddleLeft, ThreeBodyUiPalette.AccentSoft);
            Label(root, "Page", "02  /  02", .73f, .822f, .946f, .99f, 19,
                TextAnchor.MiddleRight, ThreeBodyUiPalette.TextMuted);
            for (int i = 0; i < Ids.Length; i++)
            {
                float top = .81f - i * .193f;
                var row = Paint(root, "Route" + Ids[i], .037f, top - .17f, .963f, top,
                    ThreeBodyUiPalette.PanelSoft).rectTransform;
                _track[i] = Paint(row, "State", 0, .19f, .007f, .81f, ThreeBodyUiPalette.TextMuted);
                Label(row, "Category", Tags[i], .046f, .10f, .166f, .9f, 18,
                    TextAnchor.MiddleLeft, ThreeBodyUiPalette.TextMuted);
                Label(row, "Name", Titles[i], .19f, .10f, .64f, .9f, 25,
                    TextAnchor.MiddleLeft, Color.white);
                _status[i] = Label(row, "Progress", "", .65f, .10f, .956f, .9f, 20,
                    TextAnchor.MiddleRight, ThreeBodyUiPalette.AccentSoft);
                _review[i] = StoryReviewPanel.Hit(row, Ids[i], review);
            }
            _sheet.gameObject.SetActive(false);
            _turn = Button(panel, "StoryPageTurn", "边境航线  ›", .029f, .225f, () => { closeMainline(); Toggle(); });
            Button(panel, "StoryReviewOpen", "剧情回顾", .432f, .622f, () => review(0));
            Button(panel, "OpenJourneyLog", "任务日志", .629f, .819f, log);
        }

        private void Toggle()
        {
            bool show = !_sheet.gameObject.activeSelf;
            _sheet.gameObject.SetActive(show);
            _turn.text = show ? "‹  启程" : "边境航线  ›";
            Refresh();
        }

        internal void Refresh()
        {
            if (_sheet == null || !_sheet.gameObject.activeSelf) return;
            var state = _state();
            for (int i = 0; i < Ids.Length; i++)
            {
                var label = Read(state, Ids[i]);
                bool completed = label == "已完成";
                _review[i].SetActive(completed);
                _status[i].text = completed ? "已完成 · 回顾" : label;
                _status[i].color = _track[i].color = label == "已完成"
                    ? new Color(.48f, .95f, .76f) : label.StartsWith("可") || label == "进行中"
                    ? ThreeBodyUiPalette.AccentSoft : ThreeBodyUiPalette.TextMuted;
            }
        }

        internal static string Read(IQuestData state, int id)
        {
            if (state == null) return "未读取";
            if (state.HasBeenCompleted(id)) return "已完成";
            if (state.IsQuestActive(id))
            {
                if (id == BorderWarQuestBuilder.QuestId)
                {
                    if (state.GetQuestProgress(id).Any(x => x.ActiveNode == BorderWarQuestBuilder.ExchangeNodeId))
                        return "可兑换";
                    if (state.GetQuestProgress(id).Any(x => x.ActiveNode == BorderWarQuestBuilder.OfferNodeId))
                        return "可接取";
                }
                else if (state.GetQuestProgress(id).Any(x => x.ActiveNode == AfterCeasefireQuestBuilder.Offer))
                    return id == AfterCeasefireQuestBuilder.Main ? "可接听" : "可接取";
                return "进行中";
            }
            if (id == AfterCeasefireQuestBuilder.Main) return state.HasBeenCompleted(BorderWarQuestBuilder.QuestId)
                ? "待接听" : "待边境进展";
            if (id == AfterCeasefireQuestBuilder.Manifest || id == AfterCeasefireQuestBuilder.Unmarked)
                return state.HasBeenCompleted(AfterCeasefireQuestBuilder.Main) ? "待接取" : "待复航";
            return state.HasBeenStarted(id) ? "待重试" : "待触发";
        }

        private Text Button(RectTransform parent, string name, string value, float left, float right, Action callback)
        {
            var bg = Paint(parent, name, left, .013f, right, .082f, ThreeBodyUiPalette.Button);
            var button = bg.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            button.onClick.AddListener(() => callback?.Invoke());
            return Label(bg.rectTransform, "Text", value, .035f, 0, .965f, 1, 21,
                TextAnchor.MiddleCenter, Color.white);
        }

        private static RectTransform Block(RectTransform parent, string name, float x0, float y0, float x1, float y1)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = new Vector2(x0,y0); r.anchorMax = new Vector2(x1,y1);
            r.offsetMin = r.offsetMax = Vector2.zero;
            return r;
        }

        private static Image Paint(RectTransform parent, string name, float x0, float y0,
            float x1, float y1, Color color)
        {
            var image = Block(parent, name, x0,y0,x1,y1).gameObject.AddComponent<Image>();
            image.color = color;
            return image;
        }

        private Text Label(RectTransform parent, string name, string value, float x0, float y0,
            float x1, float y1, int size, TextAnchor align, Color color)
        {
            var label = Block(parent, name, x0,y0,x1,y1).gameObject.AddComponent<Text>();
            label.font = _font; label.text = value; label.alignment = align; label.color = color;
            label.resizeTextForBestFit = true; label.fontSize = size;
            label.resizeTextMinSize = 12; label.resizeTextMaxSize = size;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            return label;
        }
    }
}
