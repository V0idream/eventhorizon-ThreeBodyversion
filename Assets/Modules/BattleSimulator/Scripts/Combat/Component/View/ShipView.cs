using Combat.Services;
using UnityEngine;

namespace Combat.Component.View
{
    [RequireComponent(typeof(SpriteRenderer))]
    public class ShipView : BaseView
    {
        [SerializeField] private SpriteRenderer[] _extraRenderers;

        private Material _defaultMaterial;
        private SpriteRenderer _renderer;
        private FourSpaceSliceView _fourSpace;
        internal void EnableFourSpaceSlices(int hull, int faction)
        {
            if (_fourSpace == null && FourSpaceSliceMotion.AppliesTo(hull,faction))
                _fourSpace = FourSpaceSliceView.TryAttach(Renderer,hull);
        }

        internal void SignalFourSpaceHit(bool dimensional) => _fourSpace?.Signal(dimensional);
        // Signal only when the gameplay resolver actually lets an ordinary
        // contact through. Both vectors are in unscaled ship-local units.
        internal void SignalFourSpaceTransit(Vector2 localContact, Vector2 localDirection) =>
            _fourSpace?.Transit(localContact, localDirection);

        public override void UpdateView(float elapsedTime)
        {
            base.UpdateView(elapsedTime);
            _fourSpace?.Step(elapsedTime);
        }

        public override void ApplyHsv(float hue, float saturation, MaterialCache materialCache)
        {
            _defaultMaterial = materialCache.GetDefaultMaterial();
            var material = materialCache.GetHsvMaterial(hue, saturation);

            Renderer.sharedMaterial = material;

            if (_extraRenderers != null && _extraRenderers.Length > 0)
                foreach (var item in _extraRenderers)
                    item.sharedMaterial = material;
        }

        public override void Dispose()
        {
            _fourSpace?.Restore();
            _fourSpace = null;
            if (this && _defaultMaterial)
            {
                Renderer.sharedMaterial = _defaultMaterial;

                if (_extraRenderers != null && _extraRenderers.Length > 0)
                    foreach (var item in _extraRenderers)
                        item.sharedMaterial = _defaultMaterial;
            }
        }

        protected SpriteRenderer Renderer => _renderer == null ? _renderer = GetComponent<SpriteRenderer>() : _renderer;

        protected override void OnGameObjectCreated() {}

        protected override void OnGameObjectDestroyed()
        {
            _fourSpace = null;
        }

        protected override void UpdateLife(float life) {}
        protected override void UpdatePosition(Vector2 position) {}
        protected override void UpdateRotation(float rotation) {}
        protected override void UpdateSize(float size) {}

        protected override void UpdateColor(Color color)
        {
            Renderer.color = color;
        }
    }
}
