using UnityEngine;
using UnityEngine.UI;

namespace ReUI
{
    internal enum HoloGlassKind { None, Launch, Action, Utility, Pane, Rail, Danger, Inlay, Dialog,
        // A map and an editor are long-lived work surfaces, not a launch sequence.
        NavFirst, NavMiddle, NavLast, NavSingle, NavActive,
        Gauge, Instrument, Underlay, Key, KeyWarning, Ledger, LedgerOpen, ScrollGrip }

    /// <summary>
    /// A single translucent skin in the original Image mesh. The stock UI material still
    /// owns clip/stencil, Selectable tint and inherited alpha. No capture, render texture,
    /// secondary canvas, shader variant or per-control Update.
    /// </summary>
    internal static class ReUIHoloGlass
    {
        internal static readonly Color Caption = new(.876f,.929f,.98f);
        internal const float Duration = .64f;
        internal static bool HasSweep(HoloGlassKind kind) =>
            kind == HoloGlassKind.Launch || kind == HoloGlassKind.Pane;

        private static readonly Color Ice = new(.32f,.88f,.99f);
        private static readonly Color Warning = new(1f,.42f,.40f);
        private static readonly Color Deep = new(.016f,.044f,.081f);
        private static readonly Color Sea = new(.025f,.097f,.167f);
        private const int Ring = 24; // four 4-segment roundovers and four side midpoints

        private static Color A(Color color, float alpha) { color.a = alpha; return color; }

        // Edge light is cool by default. A custom colour is borrowed, never written back.
        private static Color Tint(HoloGlassKind kind,Color accent) => kind == HoloGlassKind.Danger ?
            Warning : Color.Lerp(Ice,accent,.58f);

        private static Color Body(HoloGlassKind kind, Color tint, float x, float y)
        {
            float top = y*y;
            float face = 1f - Mathf.Abs(2f*y - 1f);
            float clear = x*x;
            var baseTint = Color.Lerp(Deep,Sea,top);
            switch (kind)
            {
                // Keep the near-black primary label legible on an empty black star field.
                case HoloGlassKind.Launch:
                    return A(Color.Lerp(tint,Color.white,.20f + .22f*top - .10f*x),
                        .72f + .13f*face + .06f*y - .10f*clear);
                case HoloGlassKind.Pane:
                    return A(Color.Lerp(baseTint,tint,.028f + .050f*top),
                        .735f + .06f*face - .13f*clear - .08f*top);
                case HoloGlassKind.Dialog:
                    return A(Color.Lerp(baseTint,tint,.038f + .035f*top),.945f - .065f*top);
                case HoloGlassKind.Danger:
                    return A(Color.Lerp(new Color(.12f,.03f,.065f),tint,.14f*top),.84f - .14f*top);
                case HoloGlassKind.Inlay:
                    return A(Color.Lerp(baseTint,tint,.032f + .026f*top),.55f - .21f*top);
                case HoloGlassKind.Action:
                    return A(Color.Lerp(baseTint,tint,.056f + .072f*top),
                        .787f + .06f*face - .165f*clear - .14f*top);
                default:
                    return A(Color.Lerp(baseTint,tint,.024f + .044f*top),
                        .75f + .072f*face - .12f*clear - .125f*top);
            }
        }

        internal static void Draw(VertexHelper mesh,Rect r,HoloGlassKind kind,Color accent,float phase)
        {
            if ((int)kind >= (int)HoloGlassKind.NavFirst)
            {
                Instrument(mesh, r, kind, accent);
                return;
            }
            bool pane = kind == HoloGlassKind.Pane || kind == HoloGlassKind.Dialog;
            bool hero = kind == HoloGlassKind.Launch;
            bool inlay = kind == HoloGlassKind.Inlay;
            bool action = kind == HoloGlassKind.Action;
            var tint = Tint(kind,accent);
            float extent = Mathf.Min(r.width,r.height);
            float radius = Mathf.Min(pane ? 19f : hero ? 16f : inlay ? 8f : 12f,extent*.215f);
            float rim = Mathf.Min(radius*.42f,pane || hero ? 1.6f : 1.3f);
            float bloom = Mathf.Min(radius-.35f,pane ? 10f : hero ? 7.8f : inlay ? 3f : 5f);
            float strength = inlay ? .32f : hero ? .96f : action ? .68f : pane ? .64f : .53f;
            var lamp = Color.Lerp(tint,Color.white,hero ? .73f : .38f);
            int center = mesh.currentVertCount;
            mesh.AddVert(r.center,Body(kind,tint,.5f,.5f),Vector2.zero);
            for (int i = 0; i < Ring; i++)
            {
                Edge(r,radius,i,out Vector2 point,out Vector2 normal);
                float x = (point.x-r.xMin)/r.width, y = (point.y-r.yMin)/r.height;
                float glint = .51f + .36f*y + .13f*(1f-x);
                var stroke = A(Color.Lerp(tint,lamp,glint*glint),strength*glint);
                var field = Body(kind,tint,x,y);
                var glow = Color.Lerp(field,lamp,(.036f + .155f*glint)*strength);
                glow.a = field.a + (1f-field.a)*strength*.18f;
                mesh.AddVert(point,stroke,Vector2.zero);
                mesh.AddVert(point-normal*rim,stroke,Vector2.zero);
                mesh.AddVert(point-normal*rim,glow,Vector2.zero);
                mesh.AddVert(point-normal*bloom,field,Vector2.zero);
            }
            for (int i=0; i<Ring; i++)
            {
                int v = center+1+i*4, w = center+1+((i+1)%Ring)*4;
                mesh.AddTriangle(v,w,w+1); mesh.AddTriangle(v,w+1,v+1);
                mesh.AddTriangle(v+2,w+2,w+3); mesh.AddTriangle(v+2,w+3,v+3);
                mesh.AddTriangle(center,v+3,w+3);
            }

            if (inlay || r.width < 104f || r.height < 40f) return;
            // Paired registration marks stop inside the plate. They never compete with
            // the four independent focus brackets or mimic enabled controls.
            float arm = Mathf.Min(r.width*.16f,pane ? 68f : hero ? 50f : 25f);
            float brightness = pane || hero ? .92f : action ? .80f : .61f;
            var clear = A(lamp,0f);
            var light = A(lamp,brightness);
            float a = r.xMin+radius, b = r.xMax-radius;
            Strip(mesh,a,r.yMax-rim,a+arm,r.yMax,light,clear);
            Strip(mesh,b-arm,r.yMin,b,r.yMin+rim,clear,light);
            // Pair two open insets with their opposite bevels. The four outer corners
            // remain reserved for the game's separate keyboard/gamepad focus indicator.
            float cap = pane ? 8f : hero ? 6f : 5f;
            float elbow = Mathf.Min(r.height*.19f,pane ? 12f : hero ? 9f : 7f);
            float rise = Mathf.Min(r.height*.15f,pane ? 25f : 9f);
            float run = Mathf.Min(arm*.75f,r.width*.13f);
            var key = A(lamp,hero || pane ? .95f : action ? .82f : .63f);
            for (int i=0; i<2; i++)
            {
                float sign = i == 0 ? 1 : -1;
                float x = i == 0 ? r.xMin+cap : r.xMax-cap;
                float y = i == 0 ? r.yMax-cap : r.yMin+cap;
                var step = new Vector2(sign*elbow,-sign*elbow);
                var knee = new Vector2(x,y);
                var p = knee + new Vector2(0,step.y);
                var q = knee + new Vector2(step.x,0);
                Stroke(mesh,p + Vector2.down*(sign*rise),p,1.7f,clear,key);
                Stroke(mesh,p,q,1.85f,key,key);
                Stroke(mesh,q,q + Vector2.right*(sign*run),1.7f,key,clear);
            }
            if (hero || pane)
            {
                // Three etched strata at the top of the pane. They sit in the quiet
                // upper margin rather than drawing raster lines through captions.
                float lead = Mathf.Min(arm*1.30f,r.width*.22f);
                for (int i=0; i<3; i++)
                {
                    float start = a + lead + i*9f;
                    Strip(mesh,start,r.yMax-2.8f,start+5f,r.yMax,light,light);
                    float y = r.yMax - cap - 3.2f*i;
                    var line = A(lamp,(hero ? .42f : .31f)-.068f*i);
                    Strip(mesh,b-Mathf.Min(arm*2.85f,r.width*.30f)+6f*i,y,b-i*12f,y+1.1f,clear,line);
                }
            }
            if (pane && r.width > 420 && r.height > 300)
            {
                // The calibration ticks stay inside the empty outer margin, outside content.
                for (int i=0; i<11; i++)
                {
                    float y = r.center.y + (i-5)*9f;
                    var c = A(tint,i%5 == 0 ? .57f : .24f);
                    Strip(mesh,r.xMin+5f,y,r.xMin+(i%5 == 0 ? 18f : 11f),y+1.15f,c,c);
                }
            }
            if (HasSweep(kind) && phase > 0 && phase < 1)
            {
                float u = phase*phase*(3f-2f*phase);
                float x = Mathf.Lerp(a,b,u);
                float fade = 4f*phase*(1f-phase);
                float wing = Mathf.Min((b-a)*.16f,104f);
                float lo = Mathf.Max(a,x-wing), hi = Mathf.Min(b,x+wing);
                // Broad sheen never masks text. Only the top rim gets a bright reflection.
                var core = A(lamp,(pane ? .038f : .088f)*fade);
                Strip(mesh,lo,r.yMin+radius,x,r.yMax-radius,clear,core);
                Strip(mesh,x,r.yMin+radius,hi,r.yMax-radius,core,clear);
                var spec = A(Color.white,.75f*fade);
                Strip(mesh,lo,r.yMax-2.5f,x,r.yMax,A(Color.white,0f),spec);
                Strip(mesh,x,r.yMax-2.5f,hi,r.yMax,spec,A(Color.white,0f));
            }
        }

        // All surfaces share the native UI material, Selectable tint and stencil. No
        // render target, extra pass, per-frame tint updates or secondary raycast object.
        private static void Instrument(VertexHelper mesh, Rect r, HoloGlassKind k, Color accent)
        {
            if (r.width < 1 || r.height < 1) return;
            if (k == HoloGlassKind.ScrollGrip)
            {
                // Only thin the painted handle — its RectTransform is still the native drag target.
                float arm = Mathf.Min(r.width * .19f, 3.2f);
                var c = A(Color.Lerp(new Color(.46f,.57f,.67f),accent,.24f),.64f);
                Strip(mesh,r.center.x-arm,r.yMin+1,r.center.x+arm,r.yMax-1,c,c);
                return;
            }
            bool tab = (int)k <= (int)HoloGlassKind.NavActive;
            bool current = k == HoloGlassKind.NavActive || k == HoloGlassKind.LedgerOpen;
            bool sheet = k == HoloGlassKind.Instrument;
            bool tray = k == HoloGlassKind.Gauge;
            bool row = k == HoloGlassKind.Ledger || k == HoloGlassKind.LedgerOpen;
            bool danger = k == HoloGlassKind.KeyWarning;
            bool outer = k == HoloGlassKind.Underlay;
            var tint = danger ? new Color(1,.57f,.54f) : accent;
            var floor = outer ? new Color(.021f,.047f,.075f,.45f) :
                danger ? new Color(.18f,.071f,.10f,.88f) :
                current ? A(Color.Lerp(new Color(.050f,.147f,.206f),accent,.097f),.965f) :
                row ? new Color(.079f,.138f,.192f,.88f) :
                sheet ? new Color(.031f,.069f,.109f,.895f) :
                new Color(.026f,.058f,.098f,.865f);
            var top = Color.Lerp(floor,tint,outer ? .008f : current ? .119f :
                row ? .024f : sheet ? .047f : tray ? .052f : danger ? .065f : .087f);
            top.a = floor.a - (outer ? .18f : sheet ? .06f : current ? .03f : .07f);
            var rim = Color.Lerp(new Color(.54f,.67f,.76f),tint,current||danger ? .90f : .27f);
            float opacity = outer ? .035f : current ? .73f : danger ? .37f : row ? .145f :
                sheet ? .385f : tab ? .27f : .225f;
            float rad = Mathf.Min(Mathf.Min(r.width,r.height)*.28f,
                sheet||outer ? 25f : tray ? 18f : row ? 12f : tab ? 19f : 14f);
            float lip = Mathf.Min(rad*.28f, current ? 1.7f : 1.05f);
            bool squareLeft = k == HoloGlassKind.NavMiddle || k == HoloGlassKind.NavLast;
            bool squareRight = k == HoloGlassKind.NavMiddle || k == HoloGlassKind.NavFirst;
            int origin = mesh.currentVertCount;
            mesh.AddVert(r.center,Color.Lerp(floor,top,.43f),Vector2.zero);
            for (int i=0;i<Ring;i++)
            {
                bool lhs = i>=12 && i<23;
                float rr = (lhs?squareLeft:squareRight) ? Mathf.Min(3f,rad) : rad;
                Edge(r,rr,i,out var point,out var normal);
                float y = Mathf.Clamp01((point.y-r.yMin)/r.height);
                float light = .52f+.48f*y;
                if ((squareLeft && normal.x<-.66f) || (squareRight && normal.x>.66f)) light *= .27f;
                var edge = A(rim,opacity*light);
                var body = Color.Lerp(floor,top,y);
                mesh.AddVert(point,edge,Vector2.zero);
                mesh.AddVert(point-normal*lip,edge,Vector2.zero);
                mesh.AddVert(point-normal*lip,body,Vector2.zero);
            }
            for (int i=0;i<Ring;i++)
            {
                int p=origin+1+3*i, q=origin+1+3*((i+1)%Ring);
                mesh.AddTriangle(p,q,q+1); mesh.AddTriangle(p,q+1,p+1);
                mesh.AddTriangle(origin,p+2,q+2);
            }
            if (outer) return;
            if (k == HoloGlassKind.NavActive)
            {
                // Selection is a shape too, not just a change of hue.
                float arm = Mathf.Min(24f,r.width*.25f);
                Strip(mesh,r.center.x-arm,r.yMax-5f,r.center.x+arm,r.yMax-1f,tint,tint);
            }
            if (k == HoloGlassKind.LedgerOpen)
                Strip(mesh,r.xMin+2f,r.yMin+rad,r.xMin+5f,r.yMax-rad,tint,tint);
            if (sheet||tray)
            {
                float x = r.xMin + rad;
                float y = r.yMax - 1.7f;
                Strip(mesh,x,y,x+Mathf.Min(r.width*.3f,162f),r.yMax,A(tint,.67f),A(tint,0));
            }
        }

        // Each point has a unit outward normal. Offsetting along the same normal creates a
        // continuous stroke at every radius without rendering a second full-sized plane.
        private static void Edge(Rect r,float radius,int i,out Vector2 p,out Vector2 n)
        {
            int corner = i/6, step = i%6;
            if (step == 5)
            {
                switch (corner)
                {
                    case 0: p = new Vector2(r.xMax,r.center.y); n = Vector2.right; return;
                    case 1: p = new Vector2(r.center.x,r.yMin); n = Vector2.down; return;
                    case 2: p = new Vector2(r.xMin,r.center.y); n = Vector2.left; return;
                    default: p = new Vector2(r.center.x,r.yMax); n = Vector2.up; return;
                }
            }
            float x = Sine(step), y = Sine(4-step);
            n = corner switch
            {
                0 => new Vector2(x,y),
                1 => new Vector2(y,-x),
                2 => new Vector2(-x,-y),
                _ => new Vector2(-y,x)
            };
            p = new Vector2(corner <= 1 ? r.xMax-radius : r.xMin+radius,
                corner == 0 || corner == 3 ? r.yMax-radius : r.yMin+radius) + n*radius;
        }

        private static float Sine(int step) => step switch
        {
            0 => 0f, 1 => .38268343f, 2 => .70710678f, 3 => .92387953f, _ => 1f
        };

        private static void Stroke(VertexHelper mesh,Vector2 a,Vector2 b,float width,Color start,Color end)
        {
            var d = (b-a).normalized;
            var normal = new Vector2(-d.y,d.x) * (width*.5f);
            int i = mesh.currentVertCount;
            mesh.AddVert(a-normal,start,Vector2.zero);
            mesh.AddVert(a+normal,start,Vector2.zero);
            mesh.AddVert(b+normal,end,Vector2.zero);
            mesh.AddVert(b-normal,end,Vector2.zero);
            mesh.AddTriangle(i,i+1,i+2); mesh.AddTriangle(i,i+2,i+3);
        }

        private static void Strip(VertexHelper mesh,float x0,float y0,float x1,float y1,Color left,Color right)
        {
            if (x1 <= x0 || y1 <= y0) return;
            int i = mesh.currentVertCount;
            mesh.AddVert(new Vector2(x0,y0),left,Vector2.zero);
            mesh.AddVert(new Vector2(x0,y1),left,Vector2.zero);
            mesh.AddVert(new Vector2(x1,y1),right,Vector2.zero);
            mesh.AddVert(new Vector2(x1,y0),right,Vector2.zero);
            mesh.AddTriangle(i,i+1,i+2); mesh.AddTriangle(i,i+2,i+3);
        }
    }
}
