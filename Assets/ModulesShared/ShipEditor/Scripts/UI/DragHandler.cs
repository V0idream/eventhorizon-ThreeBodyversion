using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;

namespace ShipEditor.UI
{
    public class DragHandler : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, ICanvasRaycastFilter
    {
		[SerializeField] private UnityEvent<PointerEventData> _dragStarted;

		[SerializeField] private float _thresholdX = 0.1f;
		[SerializeField] private float _thresholdY = 0.1f;

		// Keep the editor's drag surface everywhere except the book itself.
        // ScrollRect clipping prevents a scrolled-out title from making a hole.
        internal RectTransform BookTarget { get; set; }
        public bool IsRaycastLocationValid(Vector2 point, Camera cam)
        {
            if (!BookTarget || !BookTarget.gameObject.activeInHierarchy ||
                !RectTransformUtility.RectangleContainsScreenPoint(BookTarget, point, cam)) return true;
            var scroll=BookTarget.GetComponentInParent<UnityEngine.UI.ScrollRect>();
            if (!scroll) return false;
            var clip=scroll.viewport ? scroll.viewport : scroll.transform as RectTransform;
            return clip && !RectTransformUtility.RectangleContainsScreenPoint(clip, point, cam);
        }

        private bool _dragging;
		private Vector2 _startPosition;

		public void OnBeginDrag(PointerEventData eventData)
        {
			_startPosition = eventData.pressPosition;
			ExecuteEvents.ExecuteHierarchy<IBeginDragHandler>(transform.parent.gameObject, eventData, ExecuteEvents.beginDragHandler);
        }

		public void OnDrag(PointerEventData eventData)
		{
			ExecuteEvents.ExecuteHierarchy<IDragHandler>(transform.parent.gameObject, eventData, ExecuteEvents.dragHandler);

			if (_dragging) return;

			var delta = (eventData.position - _startPosition);
			delta.x /= Screen.width;
			delta.y /= Screen.height;

			if (Math.Abs(delta.x) < _thresholdX && Math.Abs(delta.y) < _thresholdY) return;
			_dragging = true;

			ExecuteEvents.Execute<IEndDragHandler>(gameObject, eventData, ExecuteEvents.endDragHandler);
			_dragStarted?.Invoke(eventData);
		}

		public void OnEndDrag(PointerEventData eventData)
		{
			_dragging = false;
			ExecuteEvents.ExecuteHierarchy<IEndDragHandler>(transform.parent.gameObject, eventData, ExecuteEvents.endDragHandler);
		}
	}
}
