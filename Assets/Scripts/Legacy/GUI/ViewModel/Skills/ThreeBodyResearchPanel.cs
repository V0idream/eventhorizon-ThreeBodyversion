using System;
using System.Collections.Generic;
using GameServices.Player;
using Services.Localization;
using Session;
using UnityEngine;
using UnityEngine.UI;

namespace ViewModel.Skills
{
    // A fixed panel on the existing second tab. Do not put it under the original
    // 3000-unit pan/zoom content: that would shrink the touch targets on phones.
    internal sealed class ThreeBodyResearchPanel
    {
        private sealed class Card
        {
            public Image Face;
            public Image Marker;
            public Text Status;
            public string Title;
            public string Detail;
            public Trial Trial;
            public Func<bool> Unlocked;
            public Action Unlock;
            public Color Accent;
        }

        private static readonly Color Sky = new Color(.38f, .85f, .99f);
        private static readonly Color Mint = new Color(.47f, .93f, .72f);
        private static readonly Color Amber = new Color(1f, .77f, .45f);
        private static readonly Color Slate = new Color(.11f, .19f, .27f);
        private static readonly Color Muted = new Color(.71f, .79f, .85f);
        private readonly List<Card> _cards = new List<Card>();
        private readonly ISessionContent _session;
        private readonly ILocalization _local;
        private readonly Font _font;
        private readonly Action _changed;
        private readonly RectTransform _canvas;
        private readonly Text _heading;
        private readonly Text _detail;
        private readonly Text _action;
        private readonly Button _apply;
        private Card _selected;

        internal ThreeBodyResearchPanel(RectTransform canvas, ISessionContent session,
            ILocalization local, Font font, Action changed)
        {
            _canvas = canvas;
            _session = session;
            _local = local;
            _font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _changed = changed;
            canvas.anchorMin = Vector2.zero;
            canvas.anchorMax = Vector2.one;
            canvas.offsetMin = new Vector2(28f, 102f);
            canvas.offsetMax = new Vector2(-28f, -134f);
            canvas.GetComponent<Image>().color = new Color(.028f, .065f, .108f, .99f);

            AddBranch(0, Sky, Trial.Survey, Trial.Listen, Trial.Interrupt);
            AddBranch(1, Mint, Trial.Charts, Trial.Reserve, Trial.Pathfinder);
            AddBranch(2, Amber, Trial.Lattice, Trial.Deflect, Trial.Anneal);

            var area = Fill(canvas, "DescriptionPanel", 0f, 0f, 1f, .282f, Slate, 6f);
            _heading = Label(area.rectTransform, "Requirement", 0f, .61f, .811f, 1f, 25, TextAnchor.MiddleLeft);
            _detail = Label(area.rectTransform, "Description", 0f, 0f, .811f, .61f, 23, TextAnchor.MiddleLeft);
            _apply = ActionButton(area.rectTransform, "Apply", .815f, .11f, .994f, .89f, Apply);
            _action = Label((RectTransform)_apply.transform, "Action", 0f, 0f, 1f, 1f, 26);
            _action.color = Color.white;
            // SkillTreeScene moves Exit to the bottom right. Keep the touch area
            // clear and put the save/switch rule in the unused left-hand footer.
            var hint = Label(canvas, "Guidance", 0f, 0f, .84f, 0f, 21, TextAnchor.MiddleLeft);
            hint.rectTransform.offsetMin = new Vector2(10f, -85f);
            hint.rectTransform.offsetMax = new Vector2(-10f, -15f);
            hint.color = Muted;
            hint.text = L("Guidance");
            _selected = _cards[0];
        }

        internal void AddLegacy(int index, string name, string title, string detail,
            Func<bool> unlocked, Action unlock)
        {
            var tile = Make(_canvas, name, index * .25f, .821f, (index + 1) * .25f, 1f,
                title, detail, new Color(.77f,.84f,1f));
            tile.Unlocked = unlocked;
            tile.Unlock = unlock;
        }

        private void AddBranch(int column, Color accent, Trial root, Trial left, Trial right)
        {
            var rect = Box(_canvas, root + "Branch", column / 3f, .282f, (column + 1) / 3f, .821f, 4f);
            var title = Label(rect, "Family", 0f, .833f, 1f, 1f, 23);
            title.color = accent;
            title.text = L("Family" + root);
            Fill(rect, "Fork", .248f, .414f, .752f, .427f, accent, 0f);
            Fill(rect, "Spine", .497f, .42f, .503f, .54f, accent, 0f);
            Fill(rect, "Left", .248f, .31f, .254f, .426f, accent, 0f);
            Fill(rect, "Right", .746f, .31f, .752f, .426f, accent, 0f);
            AddTrial(rect, root, .04f, .475f, .96f, .845f, accent);
            AddTrial(rect, left, 0f, 0f, .5f, .368f, accent);
            AddTrial(rect, right, .5f, 0f, 1f, .368f, accent);
        }

        private void AddTrial(RectTransform parent, Trial id, float x, float y, float w, float h, Color accent)
        {
            var tile = Make(parent, "Tb" + id, x, y, w, h, L("Title" + id), L("Detail" + id), accent);
            tile.Trial = id;
        }

        private Card Make(RectTransform parent, string name, float x, float y, float w, float h,
            string title, string detail, Color accent)
        {
            var tile = new Card { Title = title.Replace('\n', ' '), Detail = detail, Accent = accent };
            var button = ActionButton(parent, name, x, y, w, h, () => Inspect(tile));
            tile.Face = (Image)button.targetGraphic;
            var rect = tile.Face.rectTransform;
            tile.Marker = Fill(rect, "Focus", 0f, 0f, .022f, 1f, accent, 0f);
            var label = Label(rect, "NodeLabel", .02f, .38f, 1f, 1f, 26);
            label.fontStyle = FontStyle.Bold;
            label.text = tile.Title;
            tile.Status = Label(rect, "Status", .02f, .015f, 1f, .405f, 19);
            _cards.Add(tile);
            return tile;
        }

        private void Inspect(Card item)
        {
            _selected = item;
            if (item.Unlock != null && !item.Unlocked())
            {
                item.Unlock();
                _changed();
            }
            Refresh();
        }

        private void Apply()
        {
            if (_selected == null || _selected.Unlock != null) return;
            var id = _selected.Trial;
            if (ThreeBodyResearch.CanSelect(_session, id))
            {
                if (ThreeBodyResearch.Select(_session, id)) _changed();
            }
            else if (ThreeBodyResearch.StandDown(_session, id)) _changed();
            Refresh();
        }

        private string L(string key) => _local.GetString("$TbTrial" + key);

        internal void Refresh()
        {
            foreach (var item in _cards)
            {
                var selected = ReferenceEquals(item, _selected);
                bool active;
                bool available;
                string status;
                if (item.Unlock != null)
                {
                    active = item.Unlocked();
                    available = !active;
                    status = active ? "Unlocked" : "TapUnlock";
                }
                else
                {
                    var id = item.Trial;
                    var root = ThreeBodyResearch.Root(id);
                    var current = ThreeBodyResearch.Active(_session, root);
                    active = current != Trial.None && (id == root || current == id);
                    available = ThreeBodyResearch.CanSelect(_session, id);
                    status = active ? "Active" : !available ? "Locked" :
                        current != Trial.None && current != root ? "Switch" : "Ready";
                }
                item.Face.color = Color.Lerp(Slate, item.Accent, active ? .23f : selected ? .13f : 0f);
                item.Marker.enabled = selected;
                item.Status.color = active || available ? item.Accent : Muted;
                item.Status.text = L(status);
                if (!selected) continue;
                var actionable = (active || available) && item.Unlock == null;
                _heading.color = item.Accent;
                _heading.text = item.Title + "   /   " + (item.Unlock != null ?
                    L("Legacy") : Requirement(item.Trial));
                _detail.text = item.Detail;
                _apply.interactable = actionable;
                _apply.targetGraphic.color = actionable ? Color.Lerp(Slate, item.Accent, .3f) : Slate;
                var command = item.Unlock != null ? status :
                    active ? (ThreeBodyResearch.Root(item.Trial) == item.Trial ? "StandDown" : "BaseOnly") :
                    !available ? "Missing" : status == "Switch" ? "Switch" : "Apply";
                _action.text = L(command);
            }
        }

        private string Requirement(Trial id)
        {
            var root = ThreeBodyResearch.Root(id);
            if (!ThreeBodyResearch.Foundation(root)) return L("Prerequisite" + root);
            if (id != root && ThreeBodyResearch.Active(_session, root) == Trial.None)
                return L("BaseFirst") + L("Title" + root);
            return L("Need" + id);
        }

        private static RectTransform Box(RectTransform parent, string name, float x, float y, float w, float h, float pad)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(x, y);
            rect.anchorMax = new Vector2(w, h);
            rect.offsetMin = new Vector2(pad, pad);
            rect.offsetMax = -rect.offsetMin;
            return rect;
        }

        private static Image Fill(RectTransform parent, string name, float x, float y, float w, float h, Color tint, float pad)
        {
            var face = Box(parent, name, x, y, w, h, pad).gameObject.AddComponent<Image>();
            face.color = tint;
            face.raycastTarget = false;
            return face;
        }

        private static Button ActionButton(RectTransform parent, string name, float x, float y, float w, float h, Action onClick)
        {
            var face = Fill(parent, name, x, y, w, h, Slate, 5f);
            face.raycastTarget = true;
            var button = face.gameObject.AddComponent<Button>();
            button.targetGraphic = face;
            button.onClick.AddListener(() => onClick());
            return button;
        }

        private Text Label(RectTransform parent, string name, float x, float y, float w, float h,
            int size, TextAnchor align = TextAnchor.MiddleCenter)
        {
            var rect = Box(parent, name, x, y, w, h, 1f);
            var inset = align == TextAnchor.MiddleLeft ? 18f : 6f;
            rect.offsetMin = new Vector2(inset, 1f);
            rect.offsetMax = new Vector2(-inset, -1f);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = _font;
            text.alignment = align;
            text.color = Color.white;
            text.fontSize = size;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 13;
            text.resizeTextMaxSize = size;
            text.supportRichText = false;
            text.raycastTarget = false;
            return text;
        }
    }
}
