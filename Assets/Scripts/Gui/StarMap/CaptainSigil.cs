using GameServices.Captains;
using UnityEngine;
using UnityEngine.UI;

namespace Gui.StarMap
{
    // Original, resolution-independent duty insignia. Every mark is geometry,
    // so no external portrait, texture lookup or per-frame RenderTexture.
    public sealed class CaptainSigil : MaskableGraphic
    {
        private CaptainId _officer;
        private Vector2 _center;
        private float _scale;
        private Color _ink;

        internal static Color Tint(CaptainId officer) => officer switch
        {
            CaptainId.LateSignal => new Color(.39f, .93f, .95f),
            CaptainId.Afterbeat => new Color(1f, .74f, .42f),
            CaptainId.LinHui => new Color(.58f, 1f, .73f),
            _ => new Color(.80f, .85f, 1f),
        };

        internal void Configure(CaptainId officer)
        {
            _officer = officer;
            raycastTarget = false;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var rect = rectTransform.rect;
            _scale = Mathf.Min(rect.width, rect.height) / 100f;
            if (_scale <= 0f) return;
            _center = rect.center;
            _ink = Tint(_officer);
            var faint = _ink;
            faint.a = .34f;
            Ring(vh, 0, 0, 43, 1, 0, 360, faint);
            Ring(vh, 0, 0, 39, 1.8f, 18, 71, _ink);
            Ring(vh, 0, 0, 39, 1.8f, 198, 251, _ink);
            switch (_officer)
            {
                case CaptainId.LateSignal:
                    // Three suns and a listener's dish.
                    Ring(vh, -18, 18, 3.5f, 3, 0, 360, _ink);
                    Ring(vh, 3, 27, 2.5f, 4, 0, 360, _ink);
                    Ring(vh, 21, 12, 3f, 2, 0, 360, _ink);
                    Ring(vh, 0, 8, 24, 3, 194, 346, _ink);
                    Ring(vh, 0, 8, 17, 1.5f, 194, 346, faint);
                    Line(vh, 0, -16, 0, 6, 2, _ink);
                    Ring(vh, 0, 7, 2f, 3, 0, 360, Color.white);
                    Line(vh, -9, -28, 0, -16, 2, _ink);
                    Line(vh, 0, -16, 9, -28, 2, _ink);
                    Line(vh, -15, -28, 15, -28, 2, _ink);
                    break;
                case CaptainId.Afterbeat:
                    // An observed period and the faint return between beats.
                    Ring(vh, 0, 0, 29f, 1.4f, 25, 155, _ink);
                    Ring(vh, 0, 0, 29f, 1.4f, 205, 335, _ink);
                    for (int i = -4; i <= 4; ++i)
                    {
                        float h = (i * i) switch { 0 => 21, 1 => 8, 4 => 14, 9 => 5, _ => 2 };
                        Line(vh, i * 7, -h, i * 7, h, 2.7f, i == 0 ? Color.white : _ink);
                    }
                    break;
                case CaptainId.LinHui:
                    // Offset nested sections, joined through the fourth direction.
                    Square(vh, -5, -3, 21, _ink);
                    Square(vh, 7, 6, 11, Color.white);
                    for (int x = -1; x <= 1; x += 2)
                    for (int y = -1; y <= 1; y += 2)
                        Line(vh, -5 + x * 21, -3 + y * 21, 7 + x * 11, 6 + y * 11, 1.8f, _ink);
                    break;
                default:
                    // If a legacy portrait was removed, keep a purposeful insignia.
                    Ring(vh, 0, 10, 10, 2.5f, 0, 360, _ink);
                    Ring(vh, 0, -25, 21, 2.5f, 0, 180, _ink);
                    break;
            }
        }

        private void Square(VertexHelper vh, float x, float y, float s, Color c)
        {
            Line(vh, x - s, y - s, x - s, y + s, 2.1f, c);
            Line(vh, x - s, y + s, x + s, y + s, 2.1f, c);
            Line(vh, x + s, y + s, x + s, y - s, 2.1f, c);
            Line(vh, x + s, y - s, x - s, y - s, 2.1f, c);
        }

        private void Ring(VertexHelper vh, float x, float y, float radius, float width, float start, float end, Color c)
        {
            int count = Mathf.Max(6, Mathf.CeilToInt((end - start) * radius / 225f));
            Vector2 point = new Vector2(x, y);
            for (int i = 0; i <= count; ++i)
            {
                float angle = Mathf.Lerp(start, end, (float)i / count) * Mathf.Deg2Rad;
                var next = new Vector2(x, y) + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                if (i > 0) Line(vh, point.x, point.y, next.x, next.y, width, c);
                point = next;
            }
        }

        private void Line(VertexHelper vh, float x, float y, float tx, float ty, float width, Color c)
        {
            var a = _center + new Vector2(x, y) * _scale;
            var b = _center + new Vector2(tx, ty) * _scale;
            var half = new Vector2(y - ty, tx - x).normalized * (_scale * width * .5f);
            int start = vh.currentVertCount;
            vh.AddVert(a + half, c, Vector2.zero);
            vh.AddVert(b + half, c, Vector2.zero);
            vh.AddVert(b - half, c, Vector2.zero);
            vh.AddVert(a - half, c, Vector2.zero);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
