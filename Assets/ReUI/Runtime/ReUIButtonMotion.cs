using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using System.Collections;

namespace ReUI
{
    /// <summary>
    /// Short press feedback; native Selectable retains ownership of all colors.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Selectable))]
    public sealed class ReUIButtonMotion : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private Selectable _selectable;
        private Vector3 _restScale;
        private bool _animating;
        private bool _pressed;

        private void Awake() { _selectable = GetComponent<Selectable>(); }
        public void OnPointerDown(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left || !_selectable.IsInteractable()) return;
            _pressed = true;
            if (_animating) return;
            _restScale = transform.localScale;
            _animating = true;
            StartCoroutine(AnimatePress());
        }
        public void OnPointerUp(PointerEventData data) { _pressed = false; }
        public void OnPointerExit(PointerEventData data) { _pressed = false; }
        private IEnumerator AnimatePress()
        {
            while (_animating)
            {
                if (!_selectable.IsInteractable()) _pressed = false;
                var target = _restScale * (_pressed ? 0.965f : 1f);
                transform.localScale = Vector3.Lerp(transform.localScale, target, 1f - Mathf.Exp(-28f * Time.unscaledDeltaTime));
                if (!_pressed && (transform.localScale - target).sqrMagnitude < 0.000001f)
                {
                    transform.localScale = _restScale;
                    _animating = false;
                }
                yield return null;
            }
        }
        private void OnDisable()
        {
            StopAllCoroutines();
            if (_animating) transform.localScale = _restScale;
            _animating = _pressed = false;
        }
        public void RefreshVisualState()
        {
            // Intentionally empty: retain the authored Selectable transition,
            // alpha and child graphics without a second presentation writer.
        }
    }
}
