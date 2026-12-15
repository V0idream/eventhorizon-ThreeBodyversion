using System;
using System.Collections.Generic;
using System.Linq;
using Constructor.Ships;
using GameDatabase.DataModel;
using GameDatabase.Enums;
using GameDatabase.Model;
using Services.Resources;
using ReUI;
using Services.Localization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Deck = ReUI.ReUIFlightDeck;

namespace Gui.MainMenu
{
    // Counts belong to MainMenu and go to QuickCombatState unfiltered. This view
    // only decides which rows to bind. No build, affiliation or stat is rewritten.
    internal sealed class QuickFleetPicker : MonoBehaviour, IScrollHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        internal const int Any = int.MinValue;
        internal const int PageSize = 8;
        private static readonly int[] MainFactions = { 21, 22, 23, 25, 24, 27 };

        internal readonly struct Hull
        {
            public readonly int Build, Faction, Class;
            public readonly string Name, Detail;
            public readonly int HullId;
            public readonly SpriteId Icon;
            public Hull(int build, int faction, int kind, string name, string detail,
                int hullId = 0, SpriteId icon = default)
            {
                Build = build; Faction = faction; Class = kind; Name = name; Detail = detail;
                HullId = hullId; Icon = icon;
            }
        }

        // Some distinct vessels even share an icon, name, class and owner. Add a stable hull
        // number only to those names that actually repeat, never a page- or filter-relative index.
        internal static void NameVariants(List<Hull> all)
        {
            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var repeated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var hull in all)
                if (!unique.Add(hull.Name)) repeated.Add(hull.Name);
            if (repeated.Count == 0) return;
            for (int i = 0; i < all.Count; i++)
            {
                var h = all[i];
                if (!repeated.Contains(h.Name)) continue;
                all[i] = new Hull(h.Build, h.Faction, h.Class, h.Name + "  ·  " + h.HullId.ToString("000"),
                    h.Detail, h.HullId, h.Icon);
            }
        }

        internal sealed class Roster
        {
            private readonly Dictionary<int, int> _counts;
            private readonly List<Hull> _all;
            public readonly List<Hull> Items;
            public int Faction { get; private set; } = Any;
            public int Class { get; private set; } = Any;
            public int Total { get; private set; }
            public int Page { get; private set; }
            public int Pages => (Items.Count + PageSize - 1) / PageSize;
            public bool SelectedOnly { get; private set; }

            public Roster(List<Hull> all, Dictionary<int, int> counts)
            {
                _counts = counts;
                _all = all;
                Items = new List<Hull>(all.Count);
                foreach (int n in counts.Values) Total += n;
                Filter(Any, Any);
            }

            public int Count(int id) => _counts.TryGetValue(id, out var count) ? count : 0;

            public void Filter(int faction, int kind, bool selectedOnly = false, int page = 0)
            {
                Faction = faction; Class = kind; SelectedOnly = selectedOnly;
                Items.Clear();
                foreach (var item in _all)
                    if ((faction == Any || faction == item.Faction) && (kind == Any || kind == item.Class) &&
                        (!selectedOnly || Count(item.Build) > 0))
                        Items.Add(item);
                Go(page);
            }

            public void Go(int page) => Page = Math.Max(0, Math.Min(page, Pages - 1));

            public void Step(int id, int delta)
            {
                int before = Count(id);
                int next = Math.Max(0, Math.Min(99, before + delta));
                if (before == next) return;
                if (next == 0) _counts.Remove(id); else _counts[id] = next;
                Total += next - before;
                if (SelectedOnly && next == 0) Filter(Any, Any, Total > 0, Page);
            }

            public void ClearTeam()
            {
                _counts.Clear(); Total = 0;
                if (SelectedOnly) Filter(Any, Any);
            }
        }

        private sealed class Cell
        {
            public Image Tile, Preview;
            public ReUIIconGraphic Fallback;
            public bool Bound;
            public Text Name, Detail, Count;
            public GameObject Mark;
            public FleetStepButton Minus, Plus;
            public int Id;
        }

        private sealed class Option
        {
            public int Id;
            public Image Face;
            public HoloGlassKind Rest;
            public Text Label;
            public GameObject Mark;
        }

        private readonly Dictionary<int, string> _factions = new();
        private readonly Dictionary<int, string> _classes = new();
        private readonly List<Option> _factionBar = new(), _classBar = new(), _others = new();
        private readonly Cell[] _cells = new Cell[PageSize];
        private Roster _roster;
        private RectTransform _sheet, _grid;
        private CanvasGroup _body;
        private Canvas _canvas;
        private GameObject _empty, _more;
        private Option _extra, _chosen;
        private Text _result, _page, _total, _emptyLabel;
        private RectTransform _pageFill;
        private IResourceLocator _resources;
        private bool _glass;
        private string _totalFormat;
        private Button _previous, _next, _clear;
        private int _dragId = Any;
        private float _lastScroll = float.NegativeInfinity;

        public static GameObject Create(Canvas canvas, IEnumerable<ShipBuild> builds,
            ILocalization local, bool ally, Dictionary<int, int> counts, IResourceLocator resources = null)
        {
            var root = new GameObject(ally ? "QuickAllyFleetPanel" : "QuickEnemyFleetPanel",
                typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster), typeof(CanvasRenderer), typeof(Image));
            root.layer = canvas.gameObject.layer;
            root.transform.SetParent(canvas.transform, false);
            Deck.Stretch((RectTransform)root.transform);
            var overlay = root.GetComponent<Canvas>();
            overlay.overrideSorting = true;
            overlay.sortingOrder = Mathf.Min(32760, canvas.sortingOrder + 100);
            root.GetComponent<Image>().color = new Color(.012f, .022f, .044f, .78f);
            var picker = root.AddComponent<QuickFleetPicker>();
            picker._resources = resources;
            picker._glass = ReUIBootstrap.IsEnabled;
            picker.Build(canvas, builds, local, ally, counts);
            return root;
        }

        public static bool Back(GameObject root)
        {
            if (!root || !root.activeInHierarchy) return false;
            var picker = root.GetComponent<QuickFleetPicker>();
            if (picker && picker._more && picker._more.activeSelf) picker.More(false);
            else root.SetActive(false);
            return true;
        }

        private void Build(Canvas canvas, IEnumerable<ShipBuild> builds, ILocalization local, bool ally,
            Dictionary<int, int> counts)
        {
            _canvas = canvas.rootCanvas;
            _totalFormat = ReUIBridge.Local("已选 {0} 艘", "{0} selected");
            var all = new List<Hull>();
            foreach (var build in builds)
            {
                var ship = build.Ship;
                // A station can have many assigned operators. Its hull is still
                // neutral, so do not accidentally bind it to the first build's flag.
                int faction = ship.Faction?.Id.Value ?? 0;
                int kind = (int)ship.SizeClass;
                if (!_factions.TryGetValue(faction, out var nation))
                {
                    nation = local.GetString(faction == 0 ? "$NeutralFaction" : ship.Faction.Name);
                    _factions.Add(faction, nation);
                }
                if (!_classes.TryGetValue(kind, out var size))
                {
                    size = ship.SizeClass == SizeClass.Undefined ? ReUIBridge.Local("其他","Other") : ship.SizeClass.ToString(local);
                    _classes.Add(kind, size);
                }
                if (ship.ShipType == ShipType.Drone) size = local.GetString("$ClassDrone");
                var name = local.GetString(ship.Name);
                if (string.IsNullOrWhiteSpace(name) || name.StartsWith("$", StringComparison.Ordinal)) name = size;
                all.Add(new Hull(build.Id.Value, faction, kind, name, nation + "  /  " + size,
                    ship.Id.Value, ship.IconImage ? ship.IconImage : ship.ModelImage));
            }
            NameVariants(all);
            _roster = new Roster(all, counts);
            _sheet = Panel(transform, "FleetPicker", Deck.Surface, DeckSurface.Popup).rectTransform;
            Fit();
            _body = Child(_sheet, "Roster", typeof(CanvasGroup)).GetComponent<CanvasGroup>();
            var body = (RectTransform)_body.transform;
            Deck.Stretch(body);
            var insignia = Deck.Glyph(body, "Fleet insignia", ally ? ReUIIconKind.Shield : ReUIIconKind.Battle,
                ally ? Deck.Accent : new Color(1f, .705f, .525f));
            Box(insignia.rectTransform, .025f, .022f, .054f, .083f);
            Label(body, "Title", ally ? ReUIBridge.Local("指定友军舰队", "Allied fleet") :
                ReUIBridge.Local("指定敌方舰队", "Enemy fleet"), 30, TextAnchor.MiddleLeft,
                Deck.Text, .065f, .002f, .314f, .096f, true);
            _result = Label(body, "ResultCount", "", 22, TextAnchor.MiddleLeft, Deck.Soft, .324f, .002f, .57f, .096f);
            _chosen = Chip(body, "SelectedOnly", 0, "只看已选", .585f, .004f, .78f, .10f,
                () => Filter(Any, Any, !_roster.SelectedOnly));
            ActionButton(body, "ResetFilters", ReUIBridge.Local("清除筛选", "Reset filters"), .78f, .004f, .985f, .10f, () => Filter(Any, Any));
            BuildFilters(body);

            _grid = Child(body, "Viewport");
            Box(_grid, .015f, .326f, .985f, .876f);
            for (int i = 0; i < PageSize; ++i) _cells[i] = CreateCell(i);
            _empty = Child(_grid, "EmptyState").gameObject;
            Deck.Stretch((RectTransform)_empty.transform);
            _emptyLabel = Label(_empty.transform, "Explanation", "", 27, TextAnchor.MiddleCenter,
                Deck.Text, .1f, .19f, .90f, .46f);
            ActionButton(_empty.transform, "ShowAll", ReUIBridge.Local("查看全部舰船", "Show all ships"), .36f, .50f, .64f, .75f, () => Filter(Any, Any));

            _clear = ActionButton(body, "Clear", ReUIBridge.Local("清空编队", "Clear fleet"), .015f, .882f, .19f, .994f, () =>
            {
                _roster.ClearTeam();
                Refresh();
            }, DeckSurface.Danger);
            _previous = ActionButton(body, "Previous", ReUIBridge.Local("上一页", "Previous"), .198f, .882f, .334f, .994f, () => Turn(-1));
            _page = Label(body, "Page", "", 23, TextAnchor.MiddleCenter, Deck.Text, .334f, .882f, .445f, .975f);
            var track = Deck.Decor(body, "Page track", ReUIDeckMotif.Rule, Deck.Alpha(Deck.Soft,.23f)).rectTransform;
            Box(track, .348f, .969f, .431f, .973f);
            _pageFill = Deck.Decor(track, "Progress", ReUIDeckMotif.Rule, Deck.Accent).rectTransform;
            Deck.Stretch(_pageFill);
            _next = ActionButton(body, "Next", ReUIBridge.Local("下一页", "Next"), .445f, .882f, .581f, .994f, () => Turn(1));
            _total = Label(body, "FleetTotal", "", 25, TextAnchor.MiddleCenter, Deck.Accent,
                .586f, .882f, .80f, .994f, true);
            ActionButton(body, "Done", ReUIBridge.Local("完成", "Done"), .80f, .882f, .985f, .994f, () => gameObject.SetActive(false),
                DeckSurface.Primary);
            Refresh();
        }

        private static HoloGlassKind Strip(int index, int count) =>
            count == 1 ? HoloGlassKind.NavSingle : index == 0 ? HoloGlassKind.NavFirst :
            index == count - 1 ? HoloGlassKind.NavLast : HoloGlassKind.NavMiddle;

        private void BuildFilters(Transform body)
        {
            var pinned = MainFactions.Where(_factions.ContainsKey).ToList();
            var rest = _factions.Keys.Except(pinned).OrderBy(k => k).ToList();
            pinned.Insert(0, Any);
            int count = pinned.Count + (rest.Count == 0 ? 0 : 1);
            float width = .97f / count;
            foreach (int id in pinned)
            {
                float x = .015f + _factionBar.Count * width;
                _factionBar.Add(Chip(body, id == Any ? "FactionAll" : "Faction_" + id, id,
                    id == Any ? ReUIBridge.Local("全部阵营", "All factions") : _factions[id], x, .103f, x + width, .211f,
                    () => Filter(id, _roster.Class), Strip(_factionBar.Count, count)));
            }
            if (rest.Count > 0)
            {
                _extra = Chip(body, "MoreFactions", Any, "更多阵营", .985f - width, .103f, .985f, .211f,
                    () => More(true), HoloGlassKind.NavLast);
                BuildMore(rest);
            }
            var kinds = _classes.Keys.OrderBy(k => k < 0 ? int.MaxValue : k).ToList();
            kinds.Insert(0, Any);
            width = .97f / kinds.Count;
            foreach (int id in kinds)
            {
                float x = .015f + _classBar.Count * width;
                _classBar.Add(Chip(body, id == Any ? "ClassAll" : "Class_" + id, id,
                    id == Any ? ReUIBridge.Local("全部舰级", "All classes") : _classes[id], x, .213f, x + width, .321f,
                    () => Filter(_roster.Faction, id), Strip(_classBar.Count, kinds.Count)));
            }
        }

        private void BuildMore(List<int> rest)
        {
            _more = Panel(_sheet, "FactionDirectory", Deck.Surface, DeckSurface.Popup).gameObject;
            Deck.Stretch((RectTransform)_more.transform);
            Label(_more.transform, "Title", ReUIBridge.Local("更多阵营", "Other factions"), 32, TextAnchor.MiddleLeft,
                Deck.Text, .035f, .02f, .56f, .152f, true);
            ActionButton(_more.transform, "DirectoryBack", ReUIBridge.Local("返回编队", "Back to fleet"), .77f, .025f, .98f, .15f, () => More(false));
            const int columns = 4;
            int rows = Math.Max(1, (rest.Count + columns - 1) / columns);
            float h = .79f / rows;
            foreach (int id in rest)
            {
                float x = .02f + _others.Count % columns * .24f;
                float y = .17f + _others.Count / columns * h;
                _others.Add(Chip(_more.transform, "Faction_" + id, id, _factions[id], x, y, x + .24f, y + h, () =>
                {
                    More(false);
                    Filter(id, _roster.Class);
                }));
            }
            _more.SetActive(false);
        }

        private void More(bool open)
        {
            _dragId = Any;
            _body.interactable = _body.blocksRaycasts = !open;
            _body.alpha = open ? 0 : 1;
            _more.SetActive(open);
        }

        private Cell CreateCell(int i)
        {
            var tile = Panel(_grid, "FleetSlot", Deck.Raised, DeckSurface.Row);
            float x = (i % 2) * .5f;
            float y = (i / 2) * .25f;
            Box(tile.rectTransform, x, y, x + .5f, y + .25f, 5, 4);
            var c = new Cell { Tile = tile };
            c.Mark = Deck.Decor(tile.transform, "SelectedStripe", ReUIDeckMotif.Current, Deck.Accent).gameObject;
            Box((RectTransform)c.Mark.transform, .008f, .12f, .165f, .88f);
            c.Preview = Deck.Ornament<Image>(tile.transform, "Preview");
            c.Preview.preserveAspect = true;
            c.Preview.color = Color.white;
            Box(c.Preview.rectTransform, .021f, .10f, .142f, .90f);
            c.Fallback = Deck.Glyph(tile.transform, "Hull outline", ReUIIconKind.Ship, Deck.Soft);
            Box(c.Fallback.rectTransform, .040f, .20f, .12f, .80f);
            c.Name = Label(tile.transform, "Name", "", 25, TextAnchor.MiddleLeft,
                Deck.Text, .161f, .038f, .581f, .57f, true);
            c.Detail = Label(tile.transform, "Details", "", 19, TextAnchor.MiddleLeft,
                Deck.Soft, .161f, .547f, .581f, .961f);
            c.Minus = StepButton(tile.transform, c, -1, .586f, .734f);
            c.Count = Label(tile.transform, "Count", "", 26, TextAnchor.MiddleCenter,
                Deck.Text, .734f, .03f, .840f, .97f, true);
            c.Plus = StepButton(tile.transform, c, 1, .840f, .988f);
            return c;
        }

        // Only visible cards acquire an icon. Eight Image components are reused, and
        // ResourceLocator retains ownership of shared resources and orientation fixes.
        private void Preview(Cell c, Hull h)
        {
            if (c.Bound && c.Id == h.Build) return;
            c.Bound = true;
            Sprite art = null;
            if (_resources != null && h.Icon)
            {
                try { art = _resources.GetSprite(h.Icon); }
                catch (Exception e) when (e is ArgumentException || e is InvalidOperationException ||
                    e is KeyNotFoundException || e is UnityException || e is NullReferenceException ||
                    e is System.IO.IOException || e is FormatException)
                {
                    // A broken optional mod icon should not hide this hull or prevent selection.
                    art = null;
                }
            }
            c.Preview.sprite = art;
            c.Preview.enabled = art != null;
            c.Fallback.enabled = art == null;
        }

        private FleetStepButton StepButton(Transform parent, Cell cell, int step, float x, float right)
        {
            var button = (FleetStepButton)ActionButton(parent, step > 0 ? "Plus" : "Minus", step > 0 ? "+" : "−",
                x, .04f, right, .96f, () =>
                {
                    if (!_body.interactable || !cell.Tile.gameObject.activeInHierarchy) return;
                    _roster.Step(cell.Id, step);
                    if (step < 0 && _roster.Count(cell.Id) == 0) Refresh();
                    else
                    {
                        UpdateAmount(cell);
                        UpdateTotals();
                    }
                }, DeckSurface.Action, true);
            return button;
        }

        private void Filter(int faction, int kind, bool selectedOnly = false)
        {
            _roster.Filter(faction, kind, selectedOnly);
            Refresh();
        }

        private void Turn(int delta)
        {
            if (!_body.interactable) return;
            int page = _roster.Page;
            _roster.Go(page + delta);
            if (page != _roster.Page) Refresh();
        }

        private void UpdateAmount(Cell c)
        {
            int value = _roster.Count(c.Id);
            c.Count.text = value.ToString();
            c.Count.color = value > 0 ? Deck.Accent : Deck.Soft;
            c.Mark.SetActive(value > 0);
            if (_glass) ModernGlass.Project(c.Tile, value > 0 ? HoloGlassKind.LedgerOpen : HoloGlassKind.Ledger);
            c.Minus.interactable = value > 0;
            c.Plus.interactable = value < 99;
        }

        private void UpdateTotals()
        {
            _total.text = string.Format(_totalFormat, _roster.Total);
            _clear.interactable = _roster.Total > 0;
        }

        private void Refresh()
        {
            _dragId = Any;
            int faction = _roster.Faction, kind = _roster.Class;
            bool extra = false;
            foreach (var pair in _factionBar) Mark(pair, faction == pair.Id);
            foreach (var pair in _classBar) Mark(pair, kind == pair.Id);
            foreach (var pair in _others)
            {
                Mark(pair, faction == pair.Id);
                if (faction == pair.Id) extra = true;
            }
            if (_extra != null)
            {
                _extra.Label.text = extra ? _factions[faction] : ReUIBridge.Local("更多阵营", "More");
                Mark(_extra, extra);
            }
            Mark(_chosen, _roster.SelectedOnly);
            _chosen.Label.text = _roster.SelectedOnly ? ReUIBridge.Local("返回全部", "Show all") : ReUIBridge.Local("只看已选", "Selected only");
            _result.text = string.Format(ReUIBridge.Local("匹配 {0} 种", "{0} matches"), _roster.Items.Count);
            _pageFill.anchorMax = new Vector2(_roster.Pages > 0 ? (_roster.Page + 1f) / _roster.Pages : 0f, 1f);
            _page.text = _roster.Pages > 0 ? (_roster.Page + 1) + " / " + _roster.Pages : "0 / 0";
            _previous.interactable = _roster.Page > 0;
            _next.interactable = _roster.Page + 1 < _roster.Pages;
            _empty.SetActive(_roster.Items.Count == 0);
            if (_empty.activeSelf) _emptyLabel.text = _roster.SelectedOnly ?
                ReUIBridge.Local("编队里还没有舰船", "Your fleet is empty") :
                ReUIBridge.Local("没有符合当前筛选的舰船", "No ships match these filters");
            for (int i = 0; i < PageSize; ++i)
            {
                var c = _cells[i];
                int index = _roster.Page * PageSize + i;
                var row = c.Tile.gameObject;
                if (index >= _roster.Items.Count)
                {
                    row.SetActive(false);
                    row.name = "FleetSlot";
                    continue;
                }
                var item = _roster.Items[index];
                Preview(c, item);
                c.Id = item.Build;
                row.name = "Ship_" + item.Build;
                c.Name.text = item.Name;
                c.Detail.text = item.Detail;
                c.Plus.BoundId = c.Minus.BoundId = item.Build;
                UpdateAmount(c);
                row.SetActive(true);
            }
            UpdateTotals();
        }

        private static Option Chip(Transform parent, string name, int id, string caption,
            float x, float y, float right, float bottom, Action clicked, HoloGlassKind rest = HoloGlassKind.Key)
        {
            var b = ActionButton(parent, name, caption, x, y, right, bottom, clicked, DeckSurface.Category);
            var mark = ReUILaunchTrace.Bind(b.transform, "Check", ReUILaunchTrace.Motif.Check, Deck.Accent);
            Box(mark, .035f, .28f, .195f, .72f);
            return new Option
            {
                Id = id, Label = b.transform.Find("Label").GetComponent<Text>(), Mark = mark.gameObject,
                Face = b.GetComponent<Image>(), Rest = rest
            };
        }

        private void Mark(Option o, bool selected)
        {
            o.Mark.SetActive(selected);
            // Explicit ModernGlass roles own the mesh colour. A tint alone left a selected
            // filter visually identical to every other filter on the glass theme.
            if (_glass) ModernGlass.Project(o.Face, selected ? HoloGlassKind.NavActive : o.Rest);
            else o.Face.color = selected ? new Color(.133f, .329f, .412f, .99f) : Deck.Raised;
            o.Label.color = selected ? Deck.Accent : ReUIHoloGlass.Caption;
            o.Label.fontStyle = selected ? FontStyle.Bold : FontStyle.Normal;
            Box(o.Label.rectTransform, selected ? .185f : .015f, .045f, .985f, .98f);
        }

        private static RectTransform Child(Transform parent, string name, params Type[] components)
        {
            var obj = new GameObject(name, typeof(RectTransform));
            obj.layer = parent.gameObject.layer;
            obj.transform.SetParent(parent, false);
            foreach (var type in components) obj.AddComponent(type);
            return (RectTransform)obj.transform;
        }

        private static void Box(RectTransform rect, float x, float y, float right, float bottom,
            float padX = 0, float padY = 0)
        {
            rect.anchorMin = new Vector2(x, 1 - bottom);
            rect.anchorMax = new Vector2(right, 1 - y);
            rect.offsetMin = new Vector2(padX, padY);
            rect.offsetMax = new Vector2(-padX, -padY);
        }

        private static Image Panel(Transform parent, string name, Color color, DeckSurface role)
        {
            var image = Child(parent, name, typeof(Image)).GetComponent<Image>();
            image.color = color;
            if (ReUIBootstrap.IsEnabled)
            {
                ModernGlass.Style(image, role);
                if (role == DeckSurface.Popup) ModernGlass.Project(image, HoloGlassKind.Instrument);
            }
            return image;
        }

        private static Text Label(Transform parent, string name, string value, int size, TextAnchor align,
            Color color, float x, float y, float right, float bottom, bool bold = false)
        {
            var t = Deck.Label(parent, name, value, size, color, align, bold ? FontStyle.Bold : FontStyle.Normal);
            Box(t.rectTransform, x, y, right, bottom);
            t.resizeTextMinSize = Mathf.Min(size, 13);
            t.supportRichText = false;
            return t;
        }

        private static Button ActionButton(Transform parent, string name, string label, float x, float y,
            float right, float bottom, Action click, DeckSurface role = DeckSurface.Action, bool step = false)
        {
            var rect = Child(parent, name, typeof(Image));
            Box(rect, x, y, right, bottom, role == DeckSurface.Category ? 1.5f : step ? 1f : 4f, step ? 1f : 3f);
            var b = step ? rect.gameObject.AddComponent<FleetStepButton>() : rect.gameObject.AddComponent<Button>();
            var face = b.targetGraphic = rect.GetComponent<Image>();
            face.color = role == DeckSurface.Primary ? Deck.Accent :
                role == DeckSurface.Danger ? new Color(.31f, .13f, .19f) : Deck.Raised;
            Label(rect, "Label", label, step ? 32 : 22, TextAnchor.MiddleCenter,
                role == DeckSurface.Primary ? Deck.Ink : Deck.Text, .02f, .02f, .98f, .98f, true);
            if (ReUIBootstrap.IsEnabled)
            {
                Deck.Actuator(b, (Image)face, role);
                if (role != DeckSurface.Primary && role != DeckSurface.Category)
                    ModernGlass.Project((Image)face, role == DeckSurface.Danger ? HoloGlassKind.KeyWarning :
                        step ? HoloGlassKind.Key : HoloGlassKind.Action);
            }
            b.onClick.AddListener(() => click());
            return b;
        }

        private void Fit()
        {
            if (!_sheet || !_canvas) return;
            // safeArea is measured in display pixels, not render-target pixels.
            // Normalize in display space first (camera viewport / render scaling may differ).
            Rect display = new Rect(0, 0, Screen.width, Screen.height);
            var camera = _canvas.renderMode == RenderMode.ScreenSpaceCamera ? _canvas.worldCamera : null;
            Rect viewport = camera ? camera.rect : new Rect(0, 0, 1, 1);
            Rect area = Screen.safeArea;
            if (display.width <= 0 || display.height <= 0 || area.width <= 0 || area.height <= 0)
            {
                Box(_sheet, .03f, .025f, .97f, .975f);
                return;
            }
            var min = Rect.PointToNormalized(viewport, Rect.PointToNormalized(display, area.min));
            var max = Rect.PointToNormalized(viewport, Rect.PointToNormalized(display, area.max));
            min = Vector2.Max(Vector2.zero, min);
            max = Vector2.Min(Vector2.one, max);
            if (max.x <= min.x || max.y <= min.y) { min = Vector2.zero; max = Vector2.one; }
            _sheet.anchorMin = Vector2.LerpUnclamped(min, max, .026f);
            _sheet.anchorMax = Vector2.LerpUnclamped(min, max, .974f);
            _sheet.offsetMin = _sheet.offsetMax = Vector2.zero;
        }

        private void OnEnable() => Fit();
        private void OnRectTransformDimensionsChange() => Fit();
        private void OnDisable() => _dragId = Any;

        private bool InGrid(Vector2 point) => _body && _body.interactable &&
            RectTransformUtility.RectangleContainsScreenPoint(_grid, point,
                _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera);

        public void OnScroll(PointerEventData e)
        {
            if (!InGrid(e.position) || Time.unscaledTime - _lastScroll < .11f || e.scrollDelta.y == 0) return;
            _lastScroll = Time.unscaledTime;
            Turn(e.scrollDelta.y < 0 ? 1 : -1);
        }

        public void OnBeginDrag(PointerEventData e)
        {
            if (_dragId == Any && e.button == PointerEventData.InputButton.Left && InGrid(e.pressPosition))
                _dragId = e.pointerId;
        }

        public void OnDrag(PointerEventData e) { }

        public void OnEndDrag(PointerEventData e)
        {
            if (_dragId != e.pointerId) return;
            _dragId = Any;
            var delta = e.position - e.pressPosition;
            float travel = Mathf.Abs(delta.x) > Mathf.Abs(delta.y) ? -delta.x : delta.y;
            if (Mathf.Abs(travel) >= .085f * _canvas.pixelRect.height) Turn(travel > 0 ? 1 : -1);
        }
    }

    // If another finger paged the roster, a held +/− must not apply to the new hull.
    internal sealed class FleetStepButton : Button
    {
        internal int BoundId;
        private int _pressedId, _pointer;
        private bool _held;
        public override void OnPointerDown(PointerEventData e)
        {
            base.OnPointerDown(e);
            if (e.button != PointerEventData.InputButton.Left || !IsInteractable()) return;
            _held = true;
            _pressedId = BoundId;
            _pointer = e.pointerId;
        }
        public override void OnPointerClick(PointerEventData e)
        {
            if (!_held || e.pointerId != _pointer) return;
            _held = false;
            if (_pressedId == BoundId) base.OnPointerClick(e);
        }
        protected override void OnDisable()
        {
            _held = false;
            base.OnDisable();
        }
    }
}
