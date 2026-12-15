using Combat.Scene;
using UnityEngine;

namespace Combat.Component.Ship.Effects
{
    // Shared lifetime and geometry budget. No per-shot material, texture,
    // canvas, camera, coroutine or fullscreen pass. Guides reserve eight slots.
    internal sealed class OrbitLight : MonoBehaviour
    {
        internal readonly struct Ticket
        {
            internal readonly OrbitLight Slot;
            private readonly int _generation;
            internal Ticket(OrbitLight slot) { Slot = slot; _generation = slot._generation; }
            internal bool Valid => OnViewThread && Slot != null && Slot._generation == _generation && Slot._running;
            internal void Stop() { if (Valid) Slot.Release(); }
        }

        private const int Ambient = 14, Capacity = 22;
        private static readonly OrbitLight[] Pool = new OrbitLight[Capacity];
        private static int _frame, _starts;
        private static int _viewThread;
        private static bool OnViewThread => _viewThread != 0 &&
            System.Threading.Thread.CurrentThread.ManagedThreadId == _viewThread;
        private int _id, _phase, _generation, _seen;
        private float _age, _length, _progress;
        private Vector2 _a, _b;
        private bool _tracking, _running;
        private readonly LineRenderer[] _lines = new LineRenderer[OrbitGlyph.Channels];
        private readonly OrbitGlyph _glyph = new OrbitGlyph();
        private OrbitContourView _contour;

        internal static void EnableView()
        {
            if (_viewThread == 0) _viewThread = System.Threading.Thread.CurrentThread.ManagedThreadId;
        }

        private static OrbitLight Allocate()
        {
            var root = new GameObject("Orbital optics");
            var slot = root.AddComponent<OrbitLight>();
            for (int j = 0; j < OrbitGlyph.Channels; ++j)
            {
                var segment = new GameObject("Contour");
                segment.transform.SetParent(root.transform, false);
                var line = slot._lines[j] = segment.AddComponent<LineRenderer>();
                line.enabled = false;
                line.sharedMaterial = j == 0 ? CombatVisualMaterials.Glow : CombatVisualMaterials.Line;
                line.useWorldSpace = true;
                line.sortingOrder = 45 + j;
                line.positionCount = OrbitGlyph.PointCount;
                line.numCapVertices = 1;
                line.numCornerVertices = 0;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
            }
            return slot;
        }

        // Both halves of a timed cue use the same budget. Requiring an
        // ambient token for the result used to erase it in crowded battles.
        private static bool TimedCue(int id) =>
            id == 931 || id == 941 || id == 1061 || id == 1063;

        private static OrbitLight Borrow(bool telegraph, bool tracked)
        {
            if (!OnViewThread) return null;
            int frame = Time.frameCount;
            if (_frame != frame) { _frame = frame; _starts = 0; }
            if (!tracked && !telegraph && _starts >= 4) return null;

            OrbitLight choice = null;
            float best = -1f;
            for (int i = 0; i < (telegraph ? Capacity : Ambient); ++i)
            {
                var slot = Pool[i];
                if (slot == null || !slot._running)
                {
                    choice = slot != null ? slot : (Pool[i] = Allocate());
                    break;
                }

                // If every slot is live, only a new warning may retire a
                // resolved cue. Prefer a faded miss, then the oldest flash.
                // Never evict a live guide or an unrelated tracked effect.
                if (!telegraph || !tracked || slot._tracking || !TimedCue(slot._id) ||
                    (slot._phase != 2 && slot._phase != 3)) continue;
                float rank = (slot._phase == 3 ? 1f : 0f) + slot._age / slot._length;
                if (rank > best) { best = rank; choice = slot; }
            }
            if (choice == null) return null;
            if (!tracked && !telegraph) ++_starts;
            ++choice._generation;
            choice._age = 0;
            choice._tracking = false;
            choice._running = true;
            choice.gameObject.SetActive(true);
            return choice;
        }

        internal static Ticket Show(int id, Vector2 a, Vector2 b, int phase = 2, float length = 0)
        {
            var slot = Borrow(TimedCue(id) && (phase == 2 || phase == 3), false);
            if (slot == null) return default;
            slot._id = id;
            slot._phase = phase;
            slot._a = a;
            slot._b = BattlefieldGeometry.NearestEquivalent(a, b);
            slot._length = length > 0 ? length : phase == 3 ? .34f : id == 168 ? 1.1f : .68f;
            slot.Draw(0);
            return new Ticket(slot);
        }

        internal static Ticket Track(Ticket previous, int id, Vector2 a, Vector2 b, float progress)
        {
            // Time-sensitive evade/anchor cues have eight slots reserved.
            // Decorative clock, lens and branch effects use ambient capacity.
            bool urgent = TimedCue(id);
            var slot = previous.Valid ? previous.Slot : Borrow(urgent, true);
            if (slot == null) return default;
            slot._id = id;
            slot._phase = 1;
            slot._a = a;
            slot._b = b;
            slot._tracking = true;
            slot._seen = Time.frameCount;
            slot._progress = Mathf.Clamp01(progress);
            slot.Draw(slot._progress);
            return new Ticket(slot);
        }

        private void Update()
        {
            if (!_running) return;
            if (_tracking)
            {
                if (Time.frameCount - _seen > 3) Release();
                return;
            }
            _age += Time.deltaTime;
            if (_age >= _length) { Release(); return; }
            Draw(_age / _length);
        }

        private void Draw(float t)
        {
            if (_id == 931 || _id == 941 || _id == 921)
            {
                if (_contour == null) _contour = new OrbitContourView(gameObject);
                for (int i = 0; i < _lines.Length; ++i)
                    if (_lines[i].enabled) _lines[i].enabled = false;
                _contour.Paint(_id, _a, _b, _phase, t);
                return;
            }

            _contour?.Hide();
            _glyph.Paint(_id, _a, _b, _phase, t);
            for (int i = 0; i < _lines.Length; ++i)
            {
                var line = _lines[i];
                var trace = _glyph.Traces[i];
                if ((line.enabled = trace.Width > 0))
                {
                    line.startColor = trace.Tint;
                    line.endColor = trace.End;
                    line.startWidth = trace.Width;
                    line.endWidth = trace.Tip;
                    line.SetPositions(trace.Points);
                }
            }
        }

        private void Release()
        {
            if (!_running) return;
            _contour?.Hide();
            _running = false;
            gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            _contour?.Dispose();
            _running = false;
            bool live = false;
            for (int i = 0; i < Capacity; ++i)
            {
                if (ReferenceEquals(Pool[i], this)) Pool[i] = null;
                if (!ReferenceEquals(Pool[i], null)) live = true;
            }
            if (!live) _viewThread = 0;
        }
    }

    // Draw geometry is kept independent of scene state. Coordinates are in
    // combat space: cue rings use exactly the radii tested by the simulation.
    public sealed class OrbitGlyph
    {
        public const int Channels = 4, PointCount = 33;
        public sealed class Trace
        {
            public readonly Vector3[] Points = new Vector3[PointCount];
            public float Width, Tip;
            public Color Tint, End;
        }
        public readonly Trace[] Traces = { new Trace(), new Trace(), new Trace(), new Trace() };
        private const float Tau = Mathf.PI * 2;
        private float _fade;
        private static readonly Color Iris = new Color(.67f,.42f,1f),
            Mint = new Color(.23f,1f,.75f),
            Blue = new Color(.26f,.86f,1f),
            Pearl = new Color(.94f,1f,1f),
            Gold = new Color(1f,.72f,.22f),
            Peach = new Color(1f,.49f,.30f),
            Rose = new Color(1f,.27f,.67f);

        private static Vector2 Polar(float a) => new Vector2(Mathf.Cos(a), Mathf.Sin(a));

        private Trace Ink(int k, Color c, float w, float alpha = 1, float taper = 1)
        {
            var line = Traces[k];
            c.a = Mathf.Clamp01(alpha * _fade);
            line.Tint = c;
            c.a *= .35f + .65f * taper;
            line.End = c;
            line.Width = w;
            line.Tip = w * taper;
            return line;
        }

        private void Arc(int k, Vector2 origin, float r, Color c, float width, float angle = 0,
            float sweep = 1, int sides = 0, float flatten = 1, float tilt = 0, float alpha = 1)
        {
            var line = Ink(k, c, width, alpha, sweep < .999f ? .20f : 1);
            Vector2 x = tilt == 0 ? Vector2.right : Polar(tilt), y = new Vector2(-x.y, x.x) * flatten;
            var p0 = Polar(angle);
            var p1 = p0;
            var step = Polar(Tau * (sides >= 3 ? 1f / sides : sweep / (PointCount - 1)));
            int index = -1;
            for (int i = 0; i < PointCount; ++i)
            {
                float f = i * sweep / (PointCount - 1);
                Vector2 p;
                if (sides >= 3)
                {
                    float n = f * sides;
                    int corner = (int)n;
                    if (index != corner)
                    {
                        index = corner;
                        p0 = p1;
                        p1 = new Vector2(p0.x * step.x - p0.y * step.y, p0.y * step.x + p0.x * step.y);
                    }
                    p = Vector2.Lerp(p0, p1, n - corner);
                }
                else
                {
                    p = p0;
                    p0 = new Vector2(p0.x * step.x - p0.y * step.y, p0.y * step.x + p0.x * step.y);
                }
                line.Points[i] = origin + r * (x * p.x + y * p.y);
            }
        }

        private void Thread(int k, Vector2 a, Vector2 b, Color c, float width, float bend, float wave, float phase, float alpha = 1)
        {
            var line = Ink(k, c, width, alpha, .30f);
            Vector2 d = b - a;
            var normal = new Vector2(-d.y,d.x).normalized;
            for (int i = 0; i < PointCount; ++i)
            {
                float f = i / (float)(PointCount - 1);
                line.Points[i] = bend == 0 ? a + d * f :
                    a + d * f + normal * (bend * Mathf.Sin(f * Mathf.PI) * Mathf.Cos(wave * f * Tau + phase));
            }
        }

        public void Paint(int id, Vector2 a, Vector2 b, int phase, float t)
        {
            t = Mathf.Clamp01(t);
            for (int j = 0; j < Channels; ++j) Traces[j].Width = 0;
            float u = t * (2 - t);
            float beat = Mathf.Sin(Mathf.PI * t);
            float theta = t * Tau;
            bool guide = phase == 1;
            _fade = guide ? .87f : Mathf.Clamp01((1 - t) * 3) * (.37f + .6f * beat);
            if (phase == 3) _fade *= .44f;
            switch (id)
            {
                case 931: // twin secants, countdown on both fixed positions
                {
                    float r = SectionEcho.Radius * (guide ? 1 : 1 - .92f * u);
                    Thread(0,a,b,Iris,.68f,0,0,0,.37f);
                    Arc(1,a,r,Iris,.37f);
                    Arc(2,b,r,Blue,.37f);
                    Arc(3,guide ? a : b,r + .6f,Pearl,.36f,-Mathf.PI/2,1-t);
                    break;
                }
                case 941: // the outer wall is dangerous; the central eye is safe
                {
                    float r = SectionEcho.Boundary * (guide ? 1 : 1 - .96f * u);
                    Arc(0,a,r,Rose,.8f,alpha:.5f);
                    Arc(1,a,r,Iris,.35f);
                    Arc(2,a,SectionEcho.SafeRadius,Mint,.42f);
                    Arc(3,a,r - 1.2f,Pearl,.32f,theta,1-t,8);
                    break;
                }
                case 311: // Singer • a resonator rising through a golden staff
                {
                    float r = guide ? 2 + 7 * u : 9 - 8*u;
                    Arc(0,a,r,Peach,.8f,theta,1,0,.36f,.14f,.62f);
                    Arc(1,a+Vector2.up*(2.8f*beat),r,Gold,.37f,-theta,.82f,0,.4f,.14f);
                    Arc(2,a-Vector2.up*(2.8f*beat),r,Pearl,.28f,theta,.86f,0,.4f,.14f);
                    Arc(3,a,r*.74f,Gold,.31f,0,1,4,1.55f,.15f);
                    break;
                }
                case 916: // Singer: resonant gate, then the two staggered rings at the exit
                {
                    var delta = b - a;
                    float rot = Mathf.Atan2(delta.y,delta.x);
                    float r = guide ? 2f+3f*u : 6.8f-3.4f*u;
                    float end = 2.1f + 4.7f * beat;
                    Arc(0,a,r,Gold,.8f,theta,1,0,.32f,rot+Mathf.PI/2);
                    Arc(1,b,end,Pearl,.48f,-theta,.89f,0,.38f,rot+Mathf.PI/2);
                    Arc(2,b,end*1.18f,Gold,.44f,theta,1,0,.38f,rot+Mathf.PI/2);
                    var head = b-Vector2.ClampMagnitude(delta,18f)*(1-u);
                    Thread(3,head,b,Peach,.44f,1.6f,0,0,.92f);
                    break;
                }
                case 1029: // 4D translational symmetry: planes turn edge-on, then reopen
                {
                    var delta = b - a;
                    float rot = Mathf.Atan2(delta.y,delta.x);
                    float lid = .25f + .75f * (1f-beat);
                    Arc(0,a,7f-4f*u,Iris,.75f,Mathf.PI/4,1,4,lid,rot+Mathf.PI/2);
                    Arc(1,b,3f+4f*u,Blue,.52f,Mathf.PI/4,1,4,lid,rot+Mathf.PI/2);
                    var center = a + delta*u;
                    Arc(2,center,4f+3f*beat,Iris,.50f,theta*.22f,1,4,.8f,rot+.4f);
                    Arc(3,center,2.8f+1.5f*beat,Pearl,.34f,-theta*.22f,1,4,.86f,rot-.4f);
                    break;
                }
                case 913: // locked hourglass
                {
                    float s = guide ? 4.8f : 2.2f + 1.1f * (1-beat);
                    Arc(0,a,s,Gold,.4f,Mathf.PI/4,1,4,1.19f,0,.80f);
                    Thread(1,a+new Vector2(-s,-s),a+new Vector2(s,s),Pearl,.23f,0,0,0);
                    Thread(2,a+new Vector2(-s,s),a+new Vector2(s,-s),Pearl,.23f,0,0,0);
                    Arc(3,a,s*1.25f,Blue,.22f,-Mathf.PI/2,1-t);
                    break;
                }
                case 168: // foil opens like a single sheet flattening into an edge
                {
                    float r = 2 + 15*u;
                    for (int k=0; k<4; ++k)
                        Arc(k,a,r*(1-.18f*k),k==0?Iris:k==1?Gold:Pearl,k==0?.75f:.27f,
                            Mathf.PI/4,1,4,1-.96f*u,.25f,.9f-.11f*k);
                    break;
                }
                case 914: // Edge • a tiny triangular flight emerging from a hex port
                {
                    Arc(0,a,2.2f+4*u,Mint,.49f,theta*.23f,1,6,1,0,.75f);
                    Vector2 dir=(b-a).sqrMagnitude>.25f?(b-a).normalized:Vector2.right;
                    float bearing=Mathf.Atan2(dir.y,dir.x);
                    for(int j=1;j<4;++j)
                        Arc(j,a+Polar(bearing+(j-2)*.55f)*(j==2?8:6)*u,1.4f-.42f*t,
                            j==2?Pearl:Mint,.30f,bearing,1,3);
                    break;
                }
                case 919: // tidal lens stretches then snaps shut
                {
                    Vector2 dir=(b-a).sqrMagnitude>.01f?(b-a).normalized:Vector2.up;
                    float stretch = guide ? 4+11*t : 14-13*u;
                    var p = a + dir*stretch;
                    var q = a - dir*stretch;
                    Thread(0,p,q,Gold,.75f,0,0,0,.52f);
                    Thread(1,p,q,Pearl,.36f,2.8f*(1-t)+.5f,0,0);
                    Thread(2,p,q,Gold,.36f,-2.8f*(1-t)-.5f,0,0);
                    Arc(3,a,stretch,Peach,.24f,0,1,4,.24f,Mathf.Atan2(dir.y,dir.x));
                    break;
                }
                case 920: // six-fold branching, bounded independently of particle count
                {
                    for (int j=0; j<4; ++j)
                    {
                        var line=Ink(j,j==0?Gold:j%2==1?Pearl:Peach,j==0?.60f:.24f,.90f-.10f*j);
                        for (int i=0;i<PointCount;++i)
                        {
                            float w=i*Tau/(PointCount-1);
                            float ridge=.70f+.29f*Mathf.Cos(6*w);
                            line.Points[i]=a+Polar(w+theta*.12f+j*.12f)*ridge*(3f+11*u)*(1-j*.18f);
                        }
                    }
                    break;
                }
                case 921: // the last corners of an erased hull
                {
                    float r=guide?8-3*t:9-8.6f*u;
                    Arc(0,a,r,Blue,.78f,Mathf.PI/4,1,4,1,0,.45f);
                    Arc(1,a,r,Gold,.33f,Mathf.PI/4,1,4);
                    Arc(2,a,r*.79f,Pearl,.27f,-Mathf.PI/2,guide?1-t:.86f,4);
                    Thread(3,a+new Vector2(-r,r*(1-2*t)),a+new Vector2(r,r*(1-2*t)),Blue,.28f,0,0,0);
                    break;
                }
                case 1061: case 1063:
                {
                    float r=id==1061?8:7;
                    Color tint=id==1061?Blue:Iris;
                    Arc(0,a,r,tint,.78f,alpha:.65f);
                    Arc(1,a,r,Pearl,.24f);
                    Arc(2,a,r*(id==1061?1+.65f*u:1-.6f*u),tint,.36f,theta*.17f,1,id==1061?3:4);
                    Arc(3,a,r+.6f,Pearl,.31f,-Mathf.PI/2,1-t);
                    break;
                }
                case 1060:
                    Arc(0,a,6+3*beat,Iris,.65f,theta,1,4,.56f,.5f,.68f);
                    Arc(1,a+Vector2.right*4*(1-u),5,Iris,.34f,theta*.3f,1,4);
                    Arc(2,a-Vector2.right*4*(1-u),5,Blue,.34f,-theta*.3f,1,4);
                    Arc(3,a,4*beat,Pearl,.23f,theta*.30f,1,8);
                    break;
                case 997: // epoch reset: three independent orbits converge into a singularity
                {
                    float r = 2 + 15f * (1f-u);
                    for (int j = 0; j < 3; ++j)
                        Arc(j,a,r,j==0 ? Gold : j==1 ? Peach : Pearl,j==0 ?.68f : .38f,
                            theta,.89f,0,.28f+.24f*beat,theta*.22f+j*Mathf.PI/3);
                    Arc(3,a,1.2f+beat*5f,Gold,.5f,-theta,1,6);
                    break;
                }
                case 1057: // a dormant epoch unfolds inside a four-sided clock
                {
                    Arc(0,a,2f+6f*u,Gold,.70f,Mathf.PI/4,1,4,1,0,.62f);
                    Arc(1,a,2.5f+6f*u,Pearl,.32f,theta*.2f,1,4);
                    Arc(2,a,3.6f+2f*beat,Peach,.34f,theta*.5f,.85f,0);
                    Thread(3,a,a+Polar(-theta)*5.2f,Gold,.4f,0,0,0);
                    break;
                }
                case 1058: case 1056:
                {
                    float r=guide?5+1.5f*beat:2+7*u;
                    Arc(0,a,r,Gold,.72f,alpha:.59f);
                    Arc(1,a,r*.82f,Pearl,.30f,theta,1-t*.8f,12);
                    Thread(2,a,a+Polar(theta)*r,Gold,.30f,0,0,0);
                    if(id==1058&&!guide) Thread(3,a,b,Blue,.34f,1.2f,4,theta);
                    else Arc(3,a,r*.61f,id==1058?Rose:Blue,.28f,-theta,1,6);
                    break;
                }
                default:
                    Arc(0,a,4.2f+3*u,Mint,.53f);
                    Thread(1,a-Vector2.right*3,a+Vector2.right*3,Mint,.65f,0,0,0);
                    Thread(2,a-Vector2.up*3,a+Vector2.up*3,Mint,.65f,0,0,0);
                    break;
            }
        }
    }
}
