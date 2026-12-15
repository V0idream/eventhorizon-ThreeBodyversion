using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;

namespace ViewModel
{
    public class MapNavigationPanelViewModel :
        MonoBehaviour,
        IEventSystemHandler,
        IPointerClickHandler,
        IDragHandler,
        IBeginDragHandler,
        IEndDragHandler,
        IScrollHandler
    {
        [Range(0f,1f)][SerializeField] private float _mouseScrollSensibility = 0.1f;

        [SerializeField] private UnityEvent<Vector2> _mapMoved = new();
        public UnityEvent<Vector2> _clicked = new();
        public UnityEvent<float> _mapZoomed = new();

        private Dictionary<int, Vector2> _touches = new Dictionary<int, Vector2>();
        private float _touchZoomDistance;
        private Vector2 _speed;
        private Vector2 _currentPosition;
        private CanvasGroup _canvasGroup;

        private bool Interactable => !global::Gui.StarMap.GameMenu.AtlasOwnsMap && isActiveAndEnabled && (!_canvasGroup || _canvasGroup.interactable);

        public void OnPointerClick(PointerEventData data)
        {
            if (!Interactable)
                return;

            var camera = Camera.main;
            if (!data.dragging && camera)
                _clicked.Invoke(camera.ScreenToWorldPoint(data.position));
        }

        public void OnDrag(PointerEventData data)
        {
            // Unity may continue delivering the old drag after a modal closes.
            // A move must not resurrect a pointer that lost ownership.
            if (Interactable && _touches.ContainsKey(data.pointerId))
                _touches[data.pointerId] = data.position;
        }

        public void OnBeginDrag(PointerEventData data)
        {
            if (!Interactable) return;
            _touches[data.pointerId] = data.position;
            _currentPosition = AveragePosition;
            _touchZoomDistance = 0;

            //Debug.LogWarning("OnBeginDrag: " + data.pointerId + " / " + string.Join(",", _touches));
        }

        public void OnEndDrag(PointerEventData data)
        {
            if (!_touches.Remove(data.pointerId)) return;
            _currentPosition = AveragePosition;
            _touchZoomDistance = 0;

            //Debug.LogWarning("OnEndDrag: " + data.pointerId + " / " + string.Join(",", _touches));
        }

        public void OnScroll(PointerEventData data)
        {
            if (!Interactable) return;
            UpdateZoom(-_mouseScrollSensibility * (data.scrollDelta.y + data.scrollDelta.x));
        }

        public void OnWindowActivated(bool active)
        {
            ResetGesture();
        }

        private void OnDisable() => ResetGesture();
        private void OnApplicationFocus(bool focused) { if (!focused) ResetGesture(); }
        private void OnApplicationPause(bool paused) { if (paused) ResetGesture(); }

        private void ResetGesture()
        {
            _touches.Clear();
            _currentPosition = Vector2.zero;
            _speed = Vector2.zero;
            _touchZoomDistance = 0;
        }

        private Vector2 AveragePosition
        {
            get
            {
                Vector2 position = Vector2.zero;
                var count = _touches.Count;
                if (count > 0)
                {
                    foreach (var item in _touches.Values)
                        position += item;
                    position /= _touches.Count;
                }

                return position;
            }
        }

        private void Awake()
        {
            _canvasGroup = GetComponent<CanvasGroup>();
        }

        private void Update()
        {
            if (!Interactable)
            {
                if (_touches.Count != 0 || _speed != Vector2.zero) ResetGesture();
                return;
            }
            // A delayed frame should stop inertia, never reverse it.
            _speed *= Mathf.Max(0f, 1f - Time.deltaTime * 5f);

            var count = _touches.Count;
            if (count > 0)
            {
                var camera = Camera.main;
                if (!camera) { ResetGesture(); return; }
                var lastPosition = _currentPosition;
                _currentPosition = AveragePosition;
                var delta = (Vector2) camera.ScreenToWorldPoint(_currentPosition) -
                            (Vector2) camera.ScreenToWorldPoint(lastPosition);
                _mapMoved.Invoke(delta);
                if (_touches.Count != count || !camera || !Interactable) return;
                var deltaTime = Mathf.Max(0.01f, Time.deltaTime);
                _speed = _speed*0.9f + 0.2f*delta/deltaTime;

                var speedLimit = camera.orthographicSize*10;
                _speed.x = Mathf.Clamp(_speed.x, -speedLimit, speedLimit);
                _speed.y = Mathf.Clamp(_speed.y, -speedLimit, speedLimit);

                if (count > 1)
                {
                    var lastDistance = _touchZoomDistance;
                    float total = 0f;
                    foreach (var point in _touches.Values)
                        total += Vector2.Distance(point, _currentPosition);
                    _touchZoomDistance = total / count;
                    if (lastDistance > 0.001f)
                        UpdateZoom(1f - _touchZoomDistance/lastDistance);
                }
            }
            else if (_speed.magnitude > 0.1f)
            {
                _mapMoved.Invoke(_speed*Time.deltaTime);
            }

            //_timeLeft -= Time.unscaledDeltaTime;
            //if (_timeLeft < 0)
            //{
            //    if (Mathf.Abs(_zoom) > 0.001f)
            //        _mapZoomed.Invoke(1f + _zoom*_zoomSpeed);

            //    _timeLeft = _zoomCooldown;
            //    _zoom *= 1 - _zoomSpeed;
            //}
        }

        private void UpdateZoom(float zoom)
        {
            _mapZoomed.Invoke(1f + zoom);
        }
    }
}
