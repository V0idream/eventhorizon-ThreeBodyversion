using System.Collections.Generic;
using Combat.Component.Ship.Effects;
using UnityEngine;

namespace Combat.Component.Systems.Devices
{
    // Singer • a gold astrolabe fixed to the target, not to the player camera.
    // Draw is a one-way consumer of the published cast. It never relocates
    // projectiles, infers hits, rotates the target or touches its material.
    internal sealed class SingerSpatialRingView : MonoBehaviour
    {
        private const float Deg = .017453292519943295f;
        private const int Capacity = 448;
        private static readonly Color Gold = new Color(1f, .82745f, .3098f);
        private static readonly Color Sun = new Color(1f, .963f, .778f);
        private static readonly Color Ember = new Color(1f, .482f, .18f);
        private static readonly Color Ice = new Color(.442f, .913f, 1f);
        private static readonly Color Ink = new Color(.089f, .064f, .135f);

        private readonly List<Vector3> _v = new List<Vector3>(4*Capacity);
        private readonly List<Color32> _c = new List<Color32>(4*Capacity);
        private readonly List<int> _t = new List<int>(6*Capacity);
        private readonly float[] _portAngle = new float[3], _portTime = new float[3];
        private Mesh _mesh;
        private MeshRenderer _renderer;
        private SingerSpatialRingDevice _owner;
        private int _seen, _emission, _ports;
        private float _last = -1f, _phase, _radius, _duration;
        private bool _quiet;

        internal void Draw(SingerSpatialRingDevice source, Vector2 center, float radius,
            float phaseDegrees, float elapsed, float duration, int emission, float shotDegrees)
        {
            if (source == null || !source.Projecting || !(duration > 0f) ||
                !(elapsed >= 0f && elapsed < duration) || !(radius > 0f && radius < 10000f) ||
                float.IsNaN(phaseDegrees) || float.IsInfinity(phaseDegrees) ||
                float.IsNaN(center.x) || float.IsNaN(center.y) ||
                float.IsInfinity(center.x) || float.IsInfinity(center.y))
            {
                if (_renderer != null) _renderer.enabled = false;
                return;
            }
            if (_mesh == null) Create();
            if (!ReferenceEquals(_owner,source) || elapsed < _last || emission < _emission)
            {
                _ports = _emission = 0;
                _last = -1f;
            }
            _owner = source;
            _seen = Time.frameCount;
            transform.position = new Vector3(center.x,center.y,0f);
            _renderer.enabled = true;
            if (_last == elapsed && _radius == radius && _phase == phaseDegrees &&
                _duration == duration && _emission == emission) return;

            if (emission > _emission && !float.IsNaN(shotDegrees) && !float.IsInfinity(shotDegrees))
                Register(shotDegrees,elapsed);
            _emission = emission;
            _last = elapsed;
            _phase = phaseDegrees;
            _radius = radius;
            _duration = duration;
            _v.Clear(); _c.Clear(); _t.Clear();
            Paint(radius, _quiet ? 0f : phaseDegrees, elapsed, duration);
            _mesh.Clear(false);
            _mesh.SetVertices(_v);
            _mesh.SetColors(_c);
            _mesh.SetTriangles(_t,0,false);
            float span = 2.8f*radius + 2f;
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(span,span,4f));
        }

        private void Create()
        {
            _quiet = PlayerPrefs.GetInt("ReUI.HoloReduceMotion",0)!=0 ||
                PlayerPrefs.GetInt("graphicQuality",1)<0 || Application.platform==RuntimePlatform.WebGLPlayer;
            _mesh = new Mesh { name = "Singer | Aperture" };
            _mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = CombatVisualMaterials.Line;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.sortingOrder = 47;
        }

        private void Register(float angle, float elapsed)
        {
            // Count jumps can mean an entire volley in one frame. Mark only
            // the release azimuth actually supplied, never hypothetical shots.
            // Coalesce adjacent samples so a beam does not strobe every step.
            if (_ports>0 && (elapsed-_portTime[0]<.075f ||
                Mathf.Abs(Mathf.DeltaAngle(angle,_portAngle[0])) < 10f))
            {
                _portAngle[0] = angle;
                _portTime[0] = elapsed;
                return;
            }
            if (_ports < _portTime.Length) ++_ports;
            for (int i=_ports-1; i>0; --i)
            {
                _portTime[i]=_portTime[i-1]; _portAngle[i]=_portAngle[i-1];
            }
            _portTime[0]=elapsed; _portAngle[0]=angle;
        }

        private static Vector2 Polar(float degrees) =>
            new Vector2(Mathf.Cos(degrees*Deg), Mathf.Sin(degrees*Deg));
        private static Vector2 Turn(Vector2 a,Vector2 b) =>
            new Vector2(a.x*b.x-a.y*b.y,a.x*b.y+a.y*b.x);
        private static float Ease(float t)
        {
            t=Mathf.Clamp01(t);
            return t*t*(3f-2f*t);
        }

        // Interior-to-exterior opacity is interpolated in the same material.
        private void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color hue,float inner,float outer)
        {
            if ((inner<.004f && outer<.004f) || _v.Count>=4*Capacity) return;
            int k=_v.Count;
            _v.Add(a); _v.Add(b); _v.Add(c); _v.Add(d);
            hue.a=inner; Color32 x=hue;
            hue.a=outer; Color32 y=hue;
            _c.Add(x); _c.Add(y); _c.Add(y); _c.Add(x);
            _t.Add(k); _t.Add(k+1); _t.Add(k+2);
            _t.Add(k); _t.Add(k+2); _t.Add(k+3);
        }

        private void Arc(float start,float sweep,int n,float a,float b,Color hue,float inner,float outer)
        {
            if (sweep < .01f) return;
            var u=Polar(start);
            var turn=Polar(sweep/n);
            for (int i=0; i<n; ++i)
            {
                var v=Turn(u,turn);
                Quad(u*a,u*b,v*b,v*a,hue,inner,outer);
                u=v;
            }
        }

        private void Paint(float r,float phase,float elapsed,float duration)
        {
            // Always centred on the simulation's actual launch radius. A
            // subtle vignette below the gold keeps it readable over nebulae.
            float w = Mathf.Min(.065f*r,Mathf.Clamp(.105f+r*.026f,.23f,.65f));
            float show = _quiet ? 1f : (.55f+.45f*Ease(elapsed/.32f))*
                (.57f+.43f*Ease((duration-elapsed)/.34f));
            float remain = Mathf.Clamp01(1f-elapsed/duration);
            float lockIn = _quiet ? 1f : Ease(elapsed/.4f);
            float outer = r + (2.4f+1.4f*(1f-lockIn))*w;
            Arc(0,360,64,r-1.65f*w,r+2.23f*w,Ink,.44f*show,.79f*show);
            Arc(0,360,64,r-.96f*w,r+1.96f*w,Ember,.44f*show,0f);
            Arc(0,360,64,r-.55f*w,r+.40f*w,Gold,.88f*show,show);

            // A non-rotating clock scale counts down clockwise from 12 o'clock.
            // The segmented cage below it rotates with the supplied simulation
            // phase; reduced motion leaves the cage fixed.
            if (remain>.001f)
                Arc(90f-360f*remain,360f*remain,48,outer+.8f*w,outer+1.2f*w,
                    Ice,.80f*show,.74f*show);
            for(int j=0;j<8;++j)
            {
                float a=phase+45f*j;
                float opacity = (j%2==0?1f:.73f)*show;
                var u=Polar(a);
                var v=new Vector2(-u.y,u.x);
                Arc(a+5.5f,34f,6,outer-.7f*w,outer-.2f*w,Gold,.78f*opacity,.51f*opacity);
                Arc(a+8f,15f,3,r-.32f*w,r+.24f*w,Sun,opacity,opacity);
                // Eight small hollow lozenges, deliberately outside the target.
                var q = u*(r+1.04f*w);
                var dx = v*(1.32f*w);
                var dy = u*(1.66f*w);
                Quad(q-dx,q+dy,q+dx,q-dy,Sun,opacity,opacity);
                Quad(q-dx*.64f,q+dy*.68f,q+dx*.64f,q-dy*.68f,Ink,.96f,.96f);
                Quad(q-dx*.32f,q+dy*.38f,q+dx*.32f,q-dy*.38f,j%2==0?Ice:Gold,opacity,opacity);
                for (int tick=1;tick<=3;tick++)
                {
                    var m=Polar(a+11.25f*tick);
                    var n=new Vector2(-m.y,m.x)*(.145f*w);
                    float b=tick==2 ? 1.48f:1.08f;
                    Quad(m*(r+.36f*w)-n,m*(r+b*w)-n,m*(r+b*w)+n,m*(r+.36f*w)+n,Gold,opacity,.42f*opacity);
                }
            }
            for (int j=_ports-1; j>=0; --j)
            {
                float age=elapsed-_portTime[j];
                if (age<0f || age>=.34f) continue;
                float a=_portAngle[j];
                float intensity=(1f-Ease((age-.08f)/.26f))*(_quiet ? .68f : 1f);
                // A local arc and an inward-facing split chevron. The real
                // projectile supplies its own trail. Nothing crosses the hull.
                var u=Polar(a);
                var v=new Vector2(-u.y,u.x);
                Arc(a-14f,28f,7,r-.8f*w,r+3.26f*w,Ice,.84f*intensity,0f);
                Arc(a-10f,20f,5,r-.74f*w,r+.82f*w,Sun,intensity,.94f*intensity);
                var tip=u*(r-2.85f*w);
                for(int side=-1;side<=1;side+=2)
                {
                    var basePoint=u*(r+1.55f*w)+v*(2.33f*w*side);
                    Quad(tip,basePoint,basePoint+u*(1.15f*w),tip+u*(1.48f*w),Ice,intensity,intensity*.65f);
                }
                Quad(u*(r-.96f*w),u*r+v*(.7f*w),u*(r+1.12f*w),u*r-v*(.7f*w),Sun,intensity,intensity);
            }
        }

        private void LateUpdate()
        {
            if (_owner!=null && _owner.Projecting && Time.frameCount-_seen<=5) return;
            if (_renderer!=null) _renderer.enabled=false;
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_mesh!=null) Destroy(_mesh);
            _owner=null;
        }
    }
}
