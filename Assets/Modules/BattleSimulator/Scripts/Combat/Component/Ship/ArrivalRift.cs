using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Combat.Component.Ship
{
    /// <summary>
    /// A local, side-on lens. XY is aligned to the existing approach vector; the
    /// two surfaces straddle the sprite, so the rim can light the crossing while
    /// the dark throat and the wake never paint a stripe over the ship itself.
    /// </summary>
    public sealed class ArrivalRift : IDisposable
    {
        private readonly GameObject _root;
        private readonly Sheet _depth, _light;
        private readonly int _steps, _grains;
        private readonly float[] _height, _round;
        private readonly float _travel, _landing, _halfHull;
        private readonly bool _quiet;
        private float _last = -1f;
        private bool _disposed;

        // Coordinates are normalized to the half-height of the lens, not to
        // viewport pixels. Nothing samples the screen, allocates a texture,
        // changes the camera or uses the shared game random stream.
        public ArrivalRift(Vector2 center, Vector2 direction, float shipScale)
            : this(center, direction, shipScale, 45f, Mathf.Clamp(shipScale*1.5f,8f,16f)) { }

        internal ArrivalRift(Vector2 center, Vector2 direction, float shipScale, float travel, float landing)
        {
            var radius = Mathf.Clamp(shipScale*.475f, 3.2f, 18f);
            _travel = travel/radius;
            _landing = landing/radius;
            _halfHull = Mathf.Clamp(.37f*shipScale/radius,.17f,.91f);
            _quiet = PlayerPrefs.GetInt("ReUI.HoloReduceMotion",0)!=0 ||
                PlayerPrefs.GetInt("graphicQuality",1)<0 || Application.platform==RuntimePlatform.WebGLPlayer;
            bool lean = Application.isMobilePlatform || SystemInfo.graphicsShaderLevel < 35;
            _steps = _quiet ? 20 : lean ? 32 : 48;
            _grains = _quiet ? 0 : lean ? 12 : 20;
            _height = new float[_steps+1];
            _round = new float[_steps+1];
            for (int i=0;i<=_steps;i++) {
                float angle = Mathf.PI*(i/(float)_steps-.5f);
                _height[i]=Mathf.Sin(angle);
                _round[i]=Mathf.Max(0, Mathf.Cos(angle));
            }

            _root=new GameObject("Arrival space tear");
            var pose=_root.transform;
            pose.position=center;
            pose.rotation=Quaternion.Euler(0,0,Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg);
            pose.localScale=Vector3.one*radius;
            _depth=new Sheet(pose,"Arrival | well", -2, _steps, 19, 3);
            _light=new Sheet(pose,"Arrival | caustic", 5, _steps, 12, _grains+4);
            Tick(0);
        }

        // Zero-slope envelopes at both ends; one pulse as the moving hull
        // actually crosses the throat, even with variable zoom and vessel size.
        private static float Rise(float value)
        {
            float x=Mathf.Clamp01(value); return x*x*(3f-2f*x);
        }

        public void Tick(float progress)
        {
            if (_disposed || !_root || progress==_last) return;
            _last=progress;
            if (progress>=.95f || progress<=0f) {
                if (_root.activeSelf) _root.SetActive(false);
                return;
            }
            if (!_root.activeSelf) _root.SetActive(true);
            float opening=Rise(progress/.15f), closing=1f-Rise((progress-.60f)/.35f);
            float fade=opening*closing;
            float span=_quiet ? 1f : (.32f+.68f*opening)*(.08f+.92f*closing);
            float width=_quiet ? 1f : (.09f+.91f*opening)*(.02f+.98f*closing*closing);
            float ship=_landing-_travel*(1f-ArrivalTransit.Ease(progress));
            float peak=_quiet ? 0f : 1f/(1f+ship*ship*2.75f);
            float glow=fade*(_quiet ? .55f : .74f+.26f*peak);
            float phase=_quiet ? 0f : progress*5.8f;
            float swell=_quiet ? 0f : Rise((progress-.12f)/.57f);
            _depth.Begin(); _light.Begin();
            for (int i=0; i<=_steps; ++i)
            {
                float h=_height[i], r=_round[i], y=h*span, crown=r*r;
                float first=_quiet ? 0f : Mathf.Sin(h*7.5f-phase);
                float second=_quiet ? 0f : Mathf.Sin(h*12f+1.5f*phase);
                float third=_quiet ? 0f : Mathf.Sin(h*22f-phase*2.1f);
                float center=.036f*crown*width;
                float bend=(.21f+.013f*first+.006f*second)*width;
                float far=center-r*bend, near=center+r*bend;
                float feather=(.3f+.7f*r)*(.16f+.84f*width);
                float back=glow*(.74f+.17f*second+.08f*third);
                float front=glow*(.82f+.13f*first+.05f*third);

                // Receding arc, indigo scattering, asymmetric well and its
                // interior return. The fading tip rows meet at one point.
                float a=(1f-.11f*first)*feather;
                float inner=near-far;
                float lobe=(.5f+.5f*first)*peak;
                _depth.Point(far-.45f*a, y, 0x192372, 0f);
                _depth.Point(far-.19f*a, y, 0x3348be, back*.13f);
                _depth.Point(far-.078f*a, y, 0x4268f8, back*.36f);
                _depth.Point(far-.025f*a, y, 0x6798ff, back*.68f);
                _depth.Point(far-.006f*a, y, 0xafceff, back*.91f);
                _depth.Point(far, y, 0xd8eaff, back);
                _depth.Point(far+.032f*inner, y, 0x628cef, back*.83f);
                _depth.Point(far+.11f*inner, y, 0x304dc6, fade*.84f);
                _depth.Point(far+.25f*inner, y, 0x152773, fade*.92f);
                _depth.Point(far+.49f*inner, y, 0x080f32, fade*.94f);
                _depth.Point(far+.67f*inner, y, 0x050c22, fade*.94f);
                _depth.Point(far+.76f*inner, y, 0x0a224a, fade*.89f);
                _depth.Point(far+.82f*inner, y, 0x1d4a82, fade*(.74f+.14f*first));
                _depth.Point(far+.87f*inner, y, 0x0c274f, fade*.89f);
                _depth.Point(far+.96f*inner, y, 0x147ca1, fade*.72f);
                _depth.Point(near, y, 0x5ebddf, back*.83f);
                _depth.Point(near+.034f*a, y, 0x1396d9, back*.58f);
                _depth.Point(near+.13f*a, y, 0x1473db, back*.22f);
                _depth.Point(near+.36f*a, y, 0x1459aa, 0f);

                // The near bank is transparent on the hull. Its short broken
                // secondary front bends away from the lens rather than pulsing
                // the whole screen, and is absent in the quiet profile.
                float b=feather*(.78f+.12f*first+.1f*second);
                float edge=near+.004f*third*feather;
                float echo=edge+feather*(.143f+.32f*swell+.029f*second);
                float reflection=front*(.095f+.39f*lobe);
                _light.Point(edge-.16f*b, y, 0x1164a2, 0f);
                _light.Point(edge-.063f*b, y, 0x148db7, front*.25f);
                _light.Point(edge-.021f*b, y, 0x2dc9ea, front*.62f);
                _light.Point(edge-.006f*b, y, 0x7deeff, front*.93f);
                _light.Point(edge, y, 0xe0fcff, front);
                _light.Point(edge+.008f*b, y, 0xb2f9ff, front*.94f);
                _light.Point(edge+.028f*b, y, 0x48d6ff, front*.52f);
                _light.Point(edge+.069f*b, y, 0x1e8feb, front*.22f);
                _light.Point(Mathf.Lerp(edge+.069f*b,echo,.55f), y, 0x0971bc,0f);
                _light.Point(echo-.008f*b, y, 0x2b8dc3, 0f);
                _light.Point(echo, y, 0x77d4ff, _quiet ? 0f : reflection);
                _light.Point(echo+.016f*b, y, 0x3da4ff, 0f);
            }

            // Tapered wake behind the sprite. No round-ended white bar through
            // the bow. Waiting, pause, time scaling and despawn share one clock.
            float bow=Mathf.Max(.07f,ship-.42f*_halfHull);
            float tail=Mathf.Max(.06f,bow-1.75f);
            float wake=Rise((ship-.02f)/.56f)*glow;
            _depth.Feather(new Vector2(tail,0),new Vector2(bow,0),.089f,.155f,0x279cdb,wake*.49f);
            _depth.Feather(new Vector2(tail,0),new Vector2(bow,0),.017f,.075f,0x6acdee,wake*.66f);
            _depth.Feather(new Vector2(tail,0),new Vector2(bow,0),.003f,.019f,0xccffff,wake*.82f);

            // Tight, cool lens flare at the two folds only. No camera flashes.
            for(int sign=-1;sign<=1;sign+=2) {
                float y=span*sign;
                float beam=glow*(_quiet ? .26f : .65f+.26f*peak);
                float ray=.15f+.16f*peak;
                _light.Feather(new Vector2(-ray,y),new Vector2(ray,y),.012f,.012f,0xc6faff,beam);
                _light.Feather(new Vector2(0,y-.14f),new Vector2(0,y+.14f),.033f,.033f,0x9eefff,beam*.87f);
            }
            for (int i=0;i<_grains;i++)
            {
                // Stratified caustic paths; no particle systems, allocations,
                // or per-ship use of UnityEngine.Random.
                float seed=(i*.61803399f)%1f;
                float u=(progress*1.83f+i*.41421356f)%1f;
                float lat=(2f*seed-1f)*.87f;
                float x=(.84f+.51f*seed)*u-.18f;
                float y=lat*span;
                float alpha=glow*4f*u*(1f-u)*(.21f+.37f*peak);
                float spread=(i%3-1)*.066f;
                float len=.11f+.048f*(i%4);
                _light.Feather(new Vector2(x-len,y),new Vector2(x,y+spread*span),
                    .003f,.009f,(i&1)==0?0x7de6ff:0xa5bfff,alpha);
            }
            _depth.Flush(); _light.Flush();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed=true;
            if (_root) { _root.SetActive(false); UnityEngine.Object.Destroy(_root); }
            _depth.Dispose();
            _light.Dispose();
        }

        // Immutable topology, retained arrays. The bank and all small caustics
        // on each side of the sprite are submitted as a single surface.
        private sealed class Sheet : IDisposable
        {
            private readonly Vector3[] _positions;
            private readonly Color32[] _colors;
            private readonly Mesh _mesh;
            private int _cursor;
            public Sheet(Transform anchor,string name,int order,int steps,int columns,int rays)
            {
                int count=(steps+1)*columns+9*rays;
                _positions=new Vector3[count];
                _colors=new Color32[count];
                _mesh=new Mesh{name=name};
                _mesh.MarkDynamic();
                var child=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
                child.transform.SetParent(anchor,false);
                child.GetComponent<MeshFilter>().sharedMesh=_mesh;
                var draw=child.GetComponent<MeshRenderer>();
                draw.sharedMaterial=Effects.CombatVisualMaterials.Line;
                draw.sortingOrder=order;
                draw.receiveShadows=false;
                draw.shadowCastingMode=ShadowCastingMode.Off;
                draw.lightProbeUsage=LightProbeUsage.Off;
                draw.reflectionProbeUsage=ReflectionProbeUsage.Off;
                draw.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
                var indices=new int[6*(steps*(columns-1)+4*rays)];
                int next=0;
                void Quad(int k,int span)
                {
                    indices[next++]=k; indices[next++]=k+1; indices[next++]=k+span;
                    indices[next++]=k+span; indices[next++]=k+1; indices[next++]=k+span+1;
                }
                for(int i=0;i<steps;i++)
                    for(int j=0;j<columns-1;j++) Quad(i*columns+j,columns);
                for(int i=0;i<rays;i++) {
                    int k=(steps+1)*columns+9*i;
                    Quad(k,3);Quad(k+1,3);Quad(k+3,3);Quad(k+4,3);
                }
                _mesh.vertices=_positions;
                _mesh.colors32=_colors;
                _mesh.SetTriangles(indices,0,false);
                _mesh.bounds=new Bounds(Vector3.zero,new Vector3(7f,2.46f,1f));
            }

            public void Begin() { _cursor=0; }

            public void Point(float x,float y,int rgb,float alpha)
            {
                _positions[_cursor]=new Vector3(x,y,0f);
                _colors[_cursor++]=new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,
                    (byte)(Mathf.Clamp01(alpha)*255f+.5f));
            }

            public void Feather(Vector2 from,Vector2 to,float left,float right,int rgb,float alpha)
            {
                var axis=to-from;
                Vector2 n=new Vector2(-axis.y,axis.x).normalized;
                for(int row=0;row<3;row++){
                    float k=row*.5f;
                    Vector2 p=from+axis*k, side=n*Mathf.Lerp(left,right,k);
                    Point(p.x-side.x,p.y-side.y,rgb,0f);
                    Point(p.x,p.y,rgb,row==1?alpha:0f);
                    Point(p.x+side.x,p.y+side.y,rgb,0f);
                }
            }

            public void Flush()
            {
                const MeshUpdateFlags flags=MeshUpdateFlags.DontRecalculateBounds;
                _mesh.SetVertices(_positions,0,_positions.Length,flags);
                _mesh.SetColors(_colors,0,_colors.Length,flags);
            }
            public void Dispose() { if (_mesh) UnityEngine.Object.Destroy(_mesh); }
        }
    }
}
