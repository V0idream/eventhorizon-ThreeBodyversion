using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ReUI
{
    // This receiver lives on the existing, bottom-most panorama RawImage, not
    // the Canvas. A press on a button cannot bubble up to this sibling.
    [DisallowMultipleComponent]
    public sealed class ReUIHangarDrag : MonoBehaviour, ICanvasRaycastFilter,
        IPointerDownHandler, IBeginDragHandler, IDragHandler, IPointerUpHandler,
        IEndDragHandler, IPointerExitHandler, ICancelHandler
    {
        internal const double Period = 48.0;
        private const double Ramp = .24, Return = .62;
        private const float PitchLimit = 9f;
        private ReUIHangarScene _stage;
        private int _owner, _width, _height;
        private Vector2 _last;
        private double _seconds, _age = Return;
        private float _from;
        private bool _reduced;
        internal bool Held { get; private set; }
        internal float Pitch { get; private set; }
        internal double Phase => _seconds / Period;
        internal bool Pending { get; private set; }

        internal void Bind(ReUIHangarScene stage) => _stage = stage;
        internal void Presented() => Pending = false;

        internal void Viewport(int width, int height)
        {
            if (width == _width && height == _height) return;
            Release(); // Never integrate the coordinate jump during rotation.
            _width = width;
            _height = height;
        }

        public bool IsRaycastLocationValid(Vector2 position, Camera eventCamera) =>
            isActiveAndEnabled && _stage && _stage.CanOrbit && _width >= 8 && _height >= 8;

        private bool Background(PointerEventData e) =>
            e.pointerPressRaycast.gameObject == gameObject &&
            e.pointerCurrentRaycast.gameObject == gameObject &&
            IsRaycastLocationValid(e.position, null) &&
            _stage.InViewport(e.position, _width, _height);

        private bool Owns(PointerEventData e) =>
            Held && e.pointerId == _owner && e.button == PointerEventData.InputButton.Left;

        public void OnPointerDown(PointerEventData e)
        {
            if (Held || e.button != PointerEventData.InputButton.Left || !Background(e)) return;
            Held = true;
            _owner = e.pointerId;
            _last = e.position;
        }

        public void OnBeginDrag(PointerEventData e)
        {
            if (Owns(e) && !Background(e)) Release();
        }

        public void OnDrag(PointerEventData e)
        {
            if (!Owns(e)) return;
            if (!Background(e)) { Release(); return; }
            // EventSystem's normal drag threshold stays in effect. Integrate
            // screen-space deltas, never scaled RT pixels or device DPI.
            // Drag the ship, not the camera. Invert only the manual delta;
            // the orbit clock, release speed and pitch return keep their sign.
            var d = _last - e.position;
            _last = e.position;
            Shift(Period * .4 * d.x / _width);
            Pitch = Mathf.Clamp(Pitch + 36f * d.y / _height, -PitchLimit, PitchLimit);
            Pending = true;
        }

        public void OnPointerUp(PointerEventData e) { if (Owns(e)) Release(); }
        public void OnEndDrag(PointerEventData e) { if (Owns(e)) Release(); }
        public void OnPointerExit(PointerEventData e) { if (Held && _owner == e.pointerId) Release(); }
        public void OnCancel(BaseEventData e) => Release();
        private void OnDisable() => Release();

        internal void Release()
        {
            if (!Held) return;
            Held = false;
            _age = 0;
            _from = Pitch;
            if (_reduced) ResetPitch();
        }

        private void ResetPitch()
        {
            if (Pitch != 0f) Pending = true;
            Pitch = _from = 0;
        }

        private void Shift(double delta)
        {
            _seconds = (_seconds + delta) % Period;
            if (_seconds < 0) _seconds += Period;
        }

        // Integral of smoothstep. Restart the original orbit at zero speed
        // without steering back to the heading from before the press.
        private static double Travel(double t)
        {
            if (t >= Ramp) return t - Ramp * .5;
            double u = t / Ramp;
            return t * u * u * (1.0 - .5 * u);
        }

        internal void Advance(double dt, bool reduced)
        {
            _reduced = reduced;
            if (Held) return;
            if (reduced) { ResetPitch(); return; }
            if (_age >= Return) { Shift(dt); return; }

            Shift(Travel(_age + dt) - Travel(_age));
            _age = Math.Min(_age + dt, Return);
            // Quintic ease has zero velocity and acceleration at both ends.
            double u = 1.0 - _age / Return;
            Pitch = (float)(_from * u * u * u * (10.0 + u * (6.0 * u - 15.0)));
        }
    }
}
