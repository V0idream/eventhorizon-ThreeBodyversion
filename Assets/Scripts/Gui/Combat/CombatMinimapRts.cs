using Combat.Ai;
using Combat.Component.Ship;
using Combat.Component.Ship.Effects;
using Combat.Component.Unit.Classification;
using Combat.Unit;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Gui.Combat
{
    public sealed partial class CombatMinimap
    {
        private RtsCombatPanel _rtsPanel;
        private Camera _rtsCamera;
        private bool _rtsRadarReady;

        // Screen pixels: invisible touch padding is independent of marker size.
        public static bool RtsRadarHitWins(float distanceSquared, float radius, float bestSquared,
            bool preferred, bool bestPreferred)
        {
            if (distanceSquared > radius * radius) return false;
            return distanceSquared < bestSquared ||
                distanceSquared == bestSquared && preferred && !bestPreferred;
        }

        private void PickRtsRadar(PointerEventData pointer)
        {
            if (!_scene.Settings.RtsMode || Time.timeScale <= 0 || pointer.button != PointerEventData.InputButton.Left) return;
            var current = (_rtsPanel?.SelectedShip as Ship)?.RtsCommand?.Read().Target;
            IShip nearest = null;
            float best = float.PositiveInfinity;
            float radius = Mathf.Max(22, Screen.height * 0.032f);
            foreach (var entry in _markers)
            {
                if (!entry.Key.IsActive() || !_visibleShips.Contains(entry.Key)) continue;
                var center = RectTransformUtility.WorldToScreenPoint(pointer.pressEventCamera, entry.Value.Rect.position);
                float distance = (center - pointer.position).sqrMagnitude;
                if (!RtsRadarHitWins(distance, radius, best, entry.Key == current, nearest == current)) continue;
                nearest = entry.Key; best = distance;
            }
            if (nearest != null) _rtsPanel.RadarSelect(nearest);
        }

        // The map is a rectangular projection of the camera viewport: moving or
        // zooming the camera changes its origin and extent, never the flagship.
        public static Vector2 RtsRadarPosition(Camera camera, Vector2 world) => camera.WorldToViewportPoint(world);
        public static bool InsideRtsRadar(Vector2 point) => point.x >= 0 && point.x <= 1 && point.y >= 0 && point.y <= 1;

        private void UpdateRtsRadar()
        {
            _rtsPanel ??= FindFirstObjectByType<RtsCombatPanel>();
            _rtsCamera ??= FindFirstObjectByType<global::Combat.Camera.CombatCamera>()?.GetComponent<Camera>();
            if (_rtsPanel == null || _rtsCamera == null) return;
            SetRadarVisible(Time.timeScale > 0);
            if (Time.timeScale <= 0) return;
            if (!_rtsRadarReady)
            {
                _rtsRadarReady = true;
                _map.GetComponent<Image>().raycastTarget = true;
                _map.gameObject.AddComponent<RtsRadarPointer>().Clicked = PickRtsRadar;
                _root.Find("EngineSpeedLimit")?.gameObject.SetActive(false);
                _root.Find("EngineThrottle")?.gameObject.SetActive(false);
                var center = _map.Find("Player")?.GetComponent<Image>();
                if (center != null) { center.name = "View center"; center.color = new Color(0.55f, 0.9f, 1, 0.6f); center.rectTransform.sizeDelta = new Vector2(4, 4); }
                var text = _root.Find("LockNearest")?.GetComponentInChildren<Text>();
                if (text != null) text.text = "定位选舰";
                _rangeText.font = ReUI.ReUITextReadability.BodyFont;
                foreach (var label in _root.GetComponentsInChildren<Text>(true)) label.font = ReUI.ReUITextReadability.BodyFont ?? label.font;
            }
            _root.sizeDelta = new Vector2(_expanded ? 390 : 290, (_expanded ? 390 : 290) / _rtsCamera.aspect + 64);
            _root.anchoredPosition = new Vector2(-112, 45);
            SetRadarStatic(false);
            var observer = _rtsPanel.SelectedShip;
            var target = (observer as Ship)?.RtsCommand?.Read().Target;
            _visibleShips.Clear(); _detectedShips.Clear();
            lock (_scene.Ships.LockObject)
                foreach (var ship in _scene.Ships.Items)
                {
                    if (!ship.IsActive()) continue;
                    var position = RtsRadarPosition(_rtsCamera, ship.Body.VisualWorldPosition());
                    if (!InsideRtsRadar(position)) continue;
                    bool friendly = ship.Type.Side == UnitSide.Player || ship.Type.Side == UnitSide.Ally;
                    if (!friendly && (!observer.IsActive() || !RadarStatus.CanDetect(observer, ship))) continue;
                    _visibleShips.Add(ship);
                    if (!friendly) _detectedShips.Add(ship);
                    if (!_markers.TryGetValue(ship, out var marker)) { marker = CreateMarker(ship); _markers.Add(ship, marker); }
                    marker.Image.raycastTarget = false;
                    marker.Rect.anchorMin = marker.Rect.anchorMax = position;
                    SetDot(marker.Rect, Vector2.zero, ship == observer || ship == target ? 11 : 7);
                    marker.Image.color = ship == observer ? Color.cyan : friendly ? new Color(0.3f, 0.8f, 1) : new Color(1, 0.25f, 0.23f);
                    marker.Cross.SetActive(ship == observer || ship == target);
                }
            _staleShips.Clear();
            foreach (var ship in _markers.Keys) if (!_visibleShips.Contains(ship)) _staleShips.Add(ship);
            foreach (var ship in _staleShips) { Destroy(_markers[ship].Root); _markers.Remove(ship); }
            _visibleProjectiles.Clear();
            lock (_scene.Units.LockObject)
                foreach (var unit in _scene.Units.Items)
                {
                    if (!unit.IsActive() || unit.Type.Class != UnitClass.Missile && unit.Type.Class != UnitClass.EnergyBolt) continue;
                    var position = RtsRadarPosition(_rtsCamera, unit.Body.VisualWorldPosition());
                    if (!InsideRtsRadar(position)) continue;
                    _visibleProjectiles.Add(unit);
                    if (!_projectileMarkers.TryGetValue(unit, out var marker))
                    { marker = CreateProjectileMarker(unit); _projectileMarkers.Add(unit, marker); marker.Image.raycastTarget = false; }
                    marker.Rect.anchorMin = marker.Rect.anchorMax = position;
                    SetDot(marker.Rect, Vector2.zero, 3);
                    marker.Image.color = unit.Type.Side == UnitSide.Enemy ? new Color(1, 0.65f, 0.3f) : new Color(0.4f, 1, 0.65f);
                    marker.Cross?.SetActive(false);
                }
            _staleProjectiles.Clear();
            foreach (var unit in _projectileMarkers.Keys) if (!_visibleProjectiles.Contains(unit)) _staleProjectiles.Add(unit);
            foreach (var unit in _staleProjectiles) { Destroy(_projectileMarkers[unit].Root); _projectileMarkers.Remove(unit); }
            _status.text = RadarStatus.IsJammed(observer) ? "雷达干扰 · 目视" : "视野雷达 · 中心随镜头";
            _rangeText.text = (_rtsCamera.orthographicSize * 2 * _rtsCamera.aspect).ToString("0") + " × " + (_rtsCamera.orthographicSize * 2).ToString("0");
            if (observer.IsActive()) UpdateTargetCard(observer, target);
        }

        private void CycleRtsTarget()
        {
            var selected = _rtsPanel?.SelectedShip as Ship;
            if (selected?.RtsCommand == null || _detectedShips.Count == 0) return;
            var current = selected.RtsCommand.Read().Target;
            var index = _detectedShips.IndexOf(current);
            for (int i = 1; i <= _detectedShips.Count; i++)
            {
                var next = _detectedShips[(index + i) % _detectedShips.Count];
                if (RtsShipCommand.ValidTarget(selected, next)) { _rtsPanel.RadarSelect(next); return; }
            }
        }
    }

    public sealed class RtsRadarPointer : MonoBehaviour, IPointerClickHandler
    {
        public System.Action<PointerEventData> Clicked;
        public void OnPointerClick(PointerEventData eventData) => Clicked?.Invoke(eventData);
    }
}
