using System;
using System.Collections.Generic;
using System.Linq;
using Combat.Ai;
using Combat.Component.Ship;
using Combat.Unit;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gui.Combat
{
    public sealed partial class RtsCombatPanel
    {
        private readonly List<IShip> _selection = new();
        private readonly List<IShip>[] _groups = { new(), new(), new() };
        private bool _addSelection, _boxMode, _boxDragging;
        private Vector2 _boxStart;
        private RectTransform _box;
        private RtsOrder? _pendingOrder;
        private Text _modeText;
        public IReadOnlyList<IShip> SelectedShips => _selection;
        public bool IsSelected(IShip ship) => _selection.Contains(ship);
        public void Select(IShip ship)
        {
            _selection.Clear(); if (_battle.Get(ship) != null) _selection.Add(ship);
            Focus(ship);
        }
        public void RosterSelect(IShip ship)
        {
            if (_pendingOrder == RtsOrder.Escort) { IssueEscort(ship); return; }
            if (!_addSelection) { Select(ship); return; }
            if (_selection.Contains(ship)) _selection.Remove(ship); else if (_battle.Get(ship) != null) _selection.Add(ship);
            Focus(_selection.Contains(ship) ? ship : _selection.FirstOrDefault());
        }
        private void SelectSet(IEnumerable<IShip> ships)
        {
            var list = ships.Where(s => _battle.Get(s) != null).Distinct().ToArray();
            _selection.Clear(); _selection.AddRange(list); Focus(_selection.FirstOrDefault());
        }
        private void PruneSelection()
        {
            _selection.RemoveAll(s => _battle.Get(s) == null);
            if (_battle.Get(_selected) == null) Focus(_selection.FirstOrDefault() ?? _ships.FirstOrDefault());
            if (_selection.Count == 0 && _battle.Get(_selected) != null) _selection.Add(_selected);
        }
        private void BuildFleetCommands()
        {
            var row = Rect("Fleet commands", _bar); row.anchorMin = new Vector2(0, 1); row.anchorMax = Vector2.one;
            row.pivot = new Vector2(.5f, 0); row.offsetMin = new Vector2(0, 7); row.offsetMax = new Vector2(0, 59);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>(); layout.spacing = 5;
            layout.childControlWidth = layout.childControlHeight = true; layout.childForceExpandWidth = true;
            Button("全选", row, () => SelectSet(_ships));
            var multi = Button("多选：关", row, () => { _addSelection = !_addSelection; RefreshFleetMode(); });
            _modeText = multi.GetComponentInChildren<Text>();
            Button("框选", row, () => { _boxMode = !_boxMode; _pendingOrder = null; RefreshFleetMode(); });
            Button("进攻移动", row, () => { _pendingOrder = RtsOrder.AttackMove; _boxMode = false; RefreshFleetMode(); });
            Button("护航", row, () => { _pendingOrder = RtsOrder.Escort; _boxMode = false; RefreshFleetMode(); });
            for (int i = 0; i < 3; i++)
            {
                int group = i;
                var button = Button("编队 " + (i + 1), row, null);
                var pointer = button.gameObject.AddComponent<RtsGroupPointer>();
                pointer.Pressed = save =>
                {
                    if (save) { _groups[group].Clear(); _groups[group].AddRange(_selection); }
                    else SelectSet(_groups[group]);
                    button.GetComponentInChildren<Text>().text = "编队 " + (group + 1) + " · " + _groups[group].Count(s => _battle.Get(s) != null);
                    RefreshFleetMode();
                };
            }
            foreach (var label in row.GetComponentsInChildren<Text>()) label.fontSize = 19;
            _box = Rect("Box selection", _safe); _box.anchorMin = _box.anchorMax = new Vector2(.5f, .5f);
            _box.gameObject.AddComponent<Image>().color = new Color(.25f, .85f, 1, .12f);
            _box.GetComponent<Image>().raycastTarget = false;
            var outline = _box.gameObject.AddComponent<Outline>(); outline.effectColor = new Color(.3f, .9f, 1, .9f);
            _box.gameObject.SetActive(false);
        }
        private void RefreshFleetMode()
        {
            if (_modeText != null) _modeText.text = "多选：" + (_addSelection ? "开" : "关");
            if (_targetText == null) return;
            if (_boxMode) _targetText.text = "拖出矩形框选 · 双指仍可缩放";
            else if (_pendingOrder == RtsOrder.AttackMove) _targetText.text = "点空地：编队进攻移动";
            else if (_pendingOrder == RtsOrder.Escort) _targetText.text = "点友舰：编队护航";
            else if (_selection.Count > 1) _targetText.text = "已选 " + _selection.Count + " 艘 · 长按编队保存";
        }
        public static Vector2 FormationOffset(int index, int count, float spacing)
        {
            int columns = Mathf.CeilToInt(Mathf.Sqrt(Mathf.Max(1, count))), rows = Mathf.CeilToInt(count / (float)columns);
            int row = index / columns, inRow = Mathf.Min(columns, count - row * columns);
            return new Vector2((index % columns - (inRow - 1) * .5f) * spacing, (row - (rows - 1) * .5f) * spacing);
        }
        public void IssueMove(Vector2 destination, bool attackMove = false)
        {
            PruneSelection();
            float spacing = _selection.Count == 0 ? 10 : Mathf.Max(10, _selection.Max(s => s.Body.Scale) * 1.5f + 4);
            var offsets = _selection.Select((s, i) => FormationOffset(i, _selection.Count, spacing)).ToArray();
            if (offsets.Length > 0)
            {
                // Translate the whole formation at map edges; do not pile every ship into one clamped point.
                destination.x = Mathf.Clamp(destination.x, -_scene.Settings.AreaWidth * .5f - offsets.Min(o => o.x), _scene.Settings.AreaWidth * .5f - offsets.Max(o => o.x));
                destination.y = Mathf.Clamp(destination.y, -_scene.Settings.AreaHeight * .5f - offsets.Min(o => o.y), _scene.Settings.AreaHeight * .5f - offsets.Max(o => o.y));
            }
            for (int i = 0; i < _selection.Count; i++)
            {
                var command = _battle.Get(_selection[i]);
                if (attackMove) command?.AttackMove(destination + offsets[i]); else command?.Move(destination + offsets[i]);
            }
            _pendingOrder = null; RefreshLabels();
        }
        private void IssueAttack(IShip target) { foreach (var ship in _selection) _battle.Get(ship)?.Attack(target); _pendingOrder = null; }
        private void IssueEscort(IShip target)
        {
            var ships = _selection.Where(s => s != target).ToArray();
            float spacing = Mathf.Max(12, target.Body.Scale * 1.5f + 4);
            for (int i = 0; i < ships.Length; i++) _battle.Get(ships[i])?.Escort(target, FormationOffset(i, ships.Length, spacing) + Vector2.down * spacing);
            _pendingOrder = null; RefreshLabels();
        }
        private void GestureBegin(Vector2 point)
        {
            bool blocked = OverUi(point); _gesture.Begin(point, blocked);
            _boxDragging = _boxMode && !blocked; _boxStart = point;
        }
        private void GestureDrag(Vector2 point)
        {
            var delta = _gesture.Drag(point, DragThreshold);
            if (!_boxDragging) { Pan(delta); return; }
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_safe, _boxStart, null, out var a);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_safe, point, null, out var b);
            _box.gameObject.SetActive(true); _box.anchoredPosition = (a + b) * .5f; _box.sizeDelta = new Vector2(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y));
        }
        private void GestureEnd(Vector2 point, bool cancelled = false)
        {
            bool tap = _gesture.End(point, DragThreshold);
            if (_boxDragging)
            {
                _boxDragging = false; _box.gameObject.SetActive(false); _boxMode = false;
                if (!cancelled)
                {
                    var bounds = UnityEngine.Rect.MinMaxRect(Mathf.Min(point.x, _boxStart.x), Mathf.Min(point.y, _boxStart.y), Mathf.Max(point.x, _boxStart.x), Mathf.Max(point.y, _boxStart.y));
                    var selected = _ships.Where(s => bounds.Contains(_camera.WorldToScreenPoint(s.Body.VisualWorldPosition()))).ToArray();
                    SelectSet(_addSelection ? _selection.Concat(selected).ToArray() : selected);
                }
            }
            else if (!cancelled && tap && !OverUi(point)) Tap(point);
        }
    }
    public sealed class RtsGroupPointer : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public Action<bool> Pressed;
        private float _start; private bool _down;
        public void OnPointerDown(PointerEventData e) { _start = Time.unscaledTime; _down = true; }
        public void OnPointerUp(PointerEventData e) { if (!_down) return; _down = false; if (RectTransformUtility.RectangleContainsScreenPoint((RectTransform)transform, e.position, e.pressEventCamera)) Pressed?.Invoke(Time.unscaledTime - _start >= .6f); }
        private void OnDisable() => _down = false;
    }
}
