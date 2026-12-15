using UnityEngine;
using D = Combat.Component.Systems.Devices.FourSpaceClosureDevice;

namespace Combat.Component.Systems.Devices
{
    // Small value handoff. Physics supplies actual moves; the cue cannot invent hits.
    internal sealed class ClosureFrame
    {
        internal Vector2 Center, Axis;
        internal float Age;
        internal int Count;
        internal readonly Vector2[] From = new Vector2[D.PullLimit], To = new Vector2[D.PullLimit];
        internal void Begin(Vector2 center, Vector2 axis)
        {
            Center = center; Axis = axis; Age = 0; Count = 0;
        }
        internal void Trace(Vector2 start, Vector2 end)
        {
            if (Count >= From.Length) return;
            From[Count] = start; To[Count] = end; ++Count;
        }
        internal void Copy(ClosureFrame p)
        {
            Begin(p.Center,p.Axis); Age = p.Age;
            for (int i = 0; i < p.Count; ++i) Trace(p.From[i],p.To[i]);
        }
    }

    // The runtime and test recorder consume exactly the same authored geometry.
    // Transparent quads, one mesh, no particles, line-object churn or fullscreen post.
    internal sealed class FourSpaceClosureGlyph
    {
        internal const int Capacity = 176;
        internal struct Stroke
        {
            internal Vector2 A, B;
            internal float Width, Tip;
            internal Color Color;
        }
        internal readonly Stroke[] Lines = new Stroke[Capacity];
        internal int Count { get; private set; }
        private readonly Vector2[] _p = new Vector2[16];
        private static readonly Color Ice = new Color(.43f,.94f,1f);
        private static readonly Color Iris = new Color(.70f,.46f,1f);
        private static readonly Color White = new Color(.96f,.96f,1f);
        private static readonly Color Pink = new Color(1f,.54f,.88f);
        private static readonly Color Shade = new Color(.32f,.24f,.92f);
        private const float L = D.HalfLine, W = D.HalfBand, R = D.HalfCut;

        private static float Curve(float n)
        {
            n = Mathf.Clamp01(n);
            return n*n*(3-2*n);
        }

        private void Edge(Vector2 p, Vector2 q, Color c, float alpha, float width, float tip = -1f)
        {
            if (alpha < 1f / 255f || Count >= Lines.Length || (q-p).sqrMagnitude < .00001f) return;
            c.a = Mathf.Clamp01(alpha);
            Lines[Count++] = new Stroke { A = p, B = q, Width = width, Tip = tip < 0f ? width : tip, Color = c };
        }

        private void Bar(float x1, float y1, float x2, float y2, Color c, float alpha, float width, float tip = -1f)
            => Edge(new Vector2(x1,y1),new Vector2(x2,y2),c,alpha,width,tip);

        private void Crystal(float angle,float close,float opacity)
        {
            float ca = Mathf.Cos(angle), sa = Mathf.Sin(angle);
            float b = .5f - angle*.45f, cb = Mathf.Cos(b), sb = Mathf.Sin(b);
            // A 4-cube: XW and YZ rotate separately. Collapse only its projection;
            // the outer warning rectangle and actual collision window stay fixed.
            for (int i = 0; i < 16; ++i)
            {
                float x = (i&1) == 0 ? -1f : 1f, y = (i&2) == 0 ? -1f : 1f;
                float z = (i&4) == 0 ? -1f : 1f, w = (i&8) == 0 ? -1f : 1f;
                float u = x*ca-w*sa, depth = x*sa+w*ca;
                float v = y*cb-z*sb, far = z*cb+y*sb;
                float perspective = 1f/(1.55f + .30f*depth + .17f*far);
                float px = (u+.22f*far)*perspective;
                float py = (v-.114f*u)*perspective;
                // Strictly inside the telegraph, including at maximum W rotation.
                _p[i] = new Vector2(L*.91f*px/Mathf.Max(1.06f,Mathf.Abs(px)),
                    W*.90f*py/Mathf.Max(1.06f,Mathf.Abs(py))*(1f-.985f*close));
            }
            for (int i = 0; i < 16; ++i)
            for (int bit = 1; bit <= 8; bit *= 2)
            {
                if ((i & bit) != 0) continue;
                bool spine = bit == 8;
                Color c = spine ? White : (i&8)==0 ? Ice : Iris;
                Edge(_p[i], _p[i|bit], c, opacity*(spine ? .32f : .55f), spine ? .125f : .19f);
            }
            for (int i = 0; i < 16; ++i)
            {
                var p = _p[i]; var r = new Vector2(.39f,0);
                Edge(p-r,p+r,White,opacity*.72f,.42f);
            }
        }

        internal void Paint(ClosureFrame f, bool quiet)
        {
            Count = 0;
            float t = f.Age;
            if (t < 0f || t >= D.FinishAt) return;
            float pre = Mathf.Clamp01(t / D.FoldAt);
            float close = quiet ? (t >= D.FoldAt ? 1 : 0) : Curve((t - .79f)/(D.FoldAt-.79f));
            float sweep = Mathf.Clamp01((t-D.StrikeAt)/(D.FinishAt-D.StrikeAt));
            float fade = 1f-Curve(sweep);
            float born = quiet ? 1f : .40f+.60f*Curve(t/.17f);
            float shrink = quiet ? 1f : 1f-.87f*close;
            float y = W * shrink;
            float guide = t < D.FoldAt ? 1f : 0f;

            // Outer marks give the exact capture footprint for the whole warning.
            if (guide > 0f)
            {
                for (int sign = -1; sign <= 1; sign+=2)
                {
                    var c = sign<0 ? Iris : Ice;
                    Bar(-L,sign*W,L,sign*W,c,.62f,.20f);
                    Bar(sign*L,-W,sign*L,W,c,.56f,.20f);
                    Bar(-L,sign*W*.5f,L,sign*W*.5f,c,.064f,W);
                    for (int side=-1; side<=1; side+=2)
                    {
                        Bar(side*L,sign*W,side*(L-5.5f),sign*W,White,.91f,.48f,.15f);
                        Bar(side*L,sign*W,side*L,sign*(W-4.5f),White,.91f,.48f,.15f);
                    }
                    Bar(-L,sign*y,L,sign*y,c,born*.20f,1.36f);
                    Bar(-L,sign*y,L,sign*y,c,born*.88f,.29f);
                    float arrow = sign*(quiet?14f:Mathf.Lerp(18f,5.5f,Curve(pre)));
                    for(int j=-1;j<=1;j++)
                    {
                        float u = 28f*j;
                        Bar(u-2.5f,arrow+sign*1.7f,u,arrow,c,.72f,.28f,.50f);
                        Bar(u+2.5f,arrow+sign*1.7f,u,arrow,c,.72f,.28f,.50f);
                    }
                }
            }
            float crystal = t<D.FoldAt ? 1f : 1f-Curve((t-D.FoldAt)/.14f);
            if (crystal>0 && (!quiet || t<D.FoldAt))
                Crystal(quiet ? .39f : .31f+1.26f*pre,close,crystal*born*(quiet ? .67f : 1f));

            // The center strip is visible even before the ship displacement.
            Bar(-L,0,L,0,Shade,.13f*fade,2*R);
            for(int sign=-1;sign<=1;sign+=2)
            {
                Bar(-L,sign*R,L,sign*R,Pink,.49f*fade,.17f);
                Bar(sign*(L-3f),-R,sign*L,0,White,.86f*fade,.23f,.46f);
                Bar(sign*(L-3f),R,sign*L,0,White,.86f*fade,.23f,.46f);
            }
            Bar(-L,0,L,0,Ice,.58f*fade,.18f);
            if (t < D.FoldAt) return;

            float wake = 1-Curve((t-D.FoldAt)/.31f);
            if (!quiet && wake>0)
            for(int i=0;i<f.Count;i++)
            {
                var a=f.From[i]; var b=f.To[i]; var c=a.y>0?Ice:Iris;
                Edge(a,b,c,.20f*wake,1.65f,.2f);
                Edge(a,b,White,.81f*wake,.14f,.57f);
                Edge(b-new Vector2(1.1f,0),b+new Vector2(1.1f,0),c,.83f*wake,.74f);
            }

            float charge = Curve((t-D.FoldAt)/(D.StrikeAt-D.FoldAt));
            float intensity = (quiet ? .55f : 1f)*fade;
            Bar(-L,0,L,0,Iris,(.15f+.10f*charge)*intensity,5f);
            Bar(-L,0,L,0,Ice,(.19f+.18f*charge)*intensity,2.7f);
            Bar(-L,0,L,0,White,(.50f+.38f*charge)*intensity,.38f+.39f*charge);
            if (t < D.StrikeAt || quiet) return;
            // Only the afterglow sweeps; the entire narrow line strikes once.
            float flash = 1-Curve(sweep/.54f);
            float x = -L+2f*L*Curve(sweep/.68f);
            Bar(-L,0,L,0,White,.61f*flash,2.15f);
            Bar(x,-8f,x,8f,White,.96f*flash,.085f,.64f);
            Bar(x-3f,0,x+3f,0,White,flash,1.84f,.09f);
            for (int n=0;n<11;n++)
            {
                float u = -33f + 6.6f*n;
                float v = (n%2==0?1f:-1f)*(4f+(n*7)%8);
                Bar(u,v*sweep*.93f,u+4f,v*(sweep+.18f),n%2==0?Ice:Pink,fade*.65f,.26f,.06f);
            }
        }
    }
}
