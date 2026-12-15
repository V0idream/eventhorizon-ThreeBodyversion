using System.Collections.Generic;
using Combat.Component.Ship;
using Combat.Component.Unit;
using Combat.Component.View;
using Combat.Unit;
using UnityEngine;
using UnityEngine.Rendering;

namespace Combat.Component.Systems.Devices
{
    // A fold belongs to the scene, not the projectile. A dark-domain boundary
    // can stop a sector and a black hole can remove the expanding field without
    // respawning the ships or erasing their existing 60-second visual traces.
    public sealed class FoilLamina : MonoBehaviour
    {
        private static FoilLamina _scene;
        private readonly List<Handoff> _pending = new List<Handoff>(8);
        private readonly List<Plate> _plates = new List<Plate>(8);
        private Material _ink, _surface;
        private MaterialPropertyBlock _args;
        private CommandBuffer _buffer;
        private bool _quiet, _mobile;
        private int _pixels, _maxSide;

        internal static bool Quiet => PlayerPrefs.GetInt("ReUI.HoloReduceMotion",0)!=0 ||
            PlayerPrefs.GetInt("graphicQuality",1)<0 || Application.platform==RuntimePlatform.WebGLPlayer;

        // No fallback may interfere with native destruction. Missing sprite,
        // unsupported GPU, proxy/dead/immune unit -> keep its original visuals.
        internal static void Observe(IShip target, Vector2 epicentre)
        {
            if (!(target is Combat.Component.Ship.Ship) || !(target.Stats is Combat.Component.Stats.ShipStats)
                || target.Stats.IsAlive || !target.IsActive() || !(target.View is ShipView view) || !view) return;
            SpriteRenderer sr=view.GetComponent<SpriteRenderer>();
            if (!sr || !sr.enabled || !sr.sprite || !sr.sprite.texture) return;
            if (sr.sprite.packed && sr.sprite.packingRotation!=SpritePackingRotation.None) return;
            if (SystemInfo.graphicsShaderLevel<30 || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGB32)) return;
            if (!_scene) {
                Shader ink=Resources.Load<Shader>("DualVectorFoilBackgroundMosaic");
                Shader sheet=Resources.Load<Shader>("FoilLamina");
                if (!ink || !sheet || !ink.isSupported || !sheet.isSupported) return;
                _scene=new GameObject("Foil | common plane").AddComponent<FoilLamina>();
                _scene.Initialize(ink,sheet);
            }
            for(int i=0;i<_scene._pending.Count;i++)
                if (ReferenceEquals(_scene._pending[i].Unit,target)) return;
            var stamp=new Stamp();
            if (!stamp.Read(sr,epicentre)) return;
            _scene._pending.Add(new Handoff {Unit=target, Snapshot=stamp, Clock=Time.fixedTimeAsDouble});
        }

        // Both original OnDestroy render actions consult the same handoff,
        // in either order. Native audio, trigger order and destroyed bookkeeping
        // continue untouched. A recycled renderer is never looked up later.
        internal static bool TakeVisual(IUnit unit)
        {
            if (!_scene || unit==null || unit.State!=UnitState.Active) return false;
            var pending=_scene._pending;
            for (int i=pending.Count-1;i>=0;--i) {
                var item=pending[i];
                if (!ReferenceEquals(item.Unit,unit)) continue;
                if (item.Unit.Stats.IsAlive || !item.Snapshot.Art ||
                    Time.fixedTimeAsDouble-item.Clock>Time.fixedDeltaTime*1.5+1e-5) return false;
                item.Native=true;
                return true;
            }
            return false;
        }

        internal static void ClearScene()
        {
            if (!_scene) return;
            var current=_scene; _scene=null;
            current.gameObject.SetActive(false);
            Destroy(current.gameObject);
        }

        private void Initialize(Shader ink, Shader surface)
        {
            _quiet=Quiet;
            _mobile=Application.isMobilePlatform || SystemInfo.graphicsShaderLevel<35;
            _pixels=_quiet ? 768*512 : _mobile ? 1152*768 : 1920*1280;
            _maxSide=_quiet ? 448 : _mobile ? 768 : 1232;
            _ink=new Material(ink){name="Foil | shape coverage"};
            _surface=new Material(surface){name="Foil | single outline"};
            _args=new MaterialPropertyBlock();
            _buffer=new CommandBuffer{name="Foil | project shared relief"};
        }

        private void LateUpdate()
        {
            double now=Time.timeAsDouble;
            bool changed=false;
            for (int i=0;i<_pending.Count;++i) {
                var p=_pending[i];
                if (p.Native && p.Unit.State==UnitState.Destroyed && !p.Unit.Stats.IsAlive && p.Snapshot.Art) {
                    p.Snapshot.Start=now;
                    Add(p.Snapshot); changed=true;
                } else if (!p.Native && p.Unit.State==UnitState.Active && !p.Unit.Stats.IsAlive &&
                    Time.fixedTimeAsDouble-p.Clock<=Time.fixedDeltaTime*1.5+1e-5) continue;
                _pending.RemoveAt(i--);
            }
            for (int n=_plates.Count-1;n>=0;--n) {
                var tile=_plates[n];
                for(int i=tile.Hulls.Count-1;i>=0;--i) {
                    var sample=tile.Hulls[i];
                    if (sample.Art && now-sample.Start<60) continue;
                    tile.Hulls.RemoveAt(i);tile.Dirty=changed=true;
                }
                if (tile.Hulls.Count==0) {
                    tile.Release();_plates.RemoveAt(n);
                }
            }
            if (changed) FitBudget();
            for(int n=0;n<_plates.Count;n++) _plates[n].Render(this,now);
            if (_plates.Count==0 && _pending.Count==0) ClearScene();
        }

        // AABB-connected stamps share one RGBA union in world space. The atlas
        // does not pan, rotate, sample the framebuffer or depend on HUD size.
        private void Add(Stamp sample)
        {
            // One affine map per touching group. Scaling each individual piece
            // about its own centre would separate rivets that met at a seam.
            // Once a piece has been drawn, no later arrival moves its anchor.
            float largest=0f;
            for(int n=0;n<_plates.Count;n++) {
                Plate group=_plates[n];
                if (sample.Centre.x+sample.Half.x<group.Min.x || sample.Centre.x-sample.Half.x>group.Max.x ||
                    sample.Centre.y+sample.Half.y<group.Min.y || sample.Centre.y-sample.Half.y>group.Max.y) continue;
                for(int j=0;j<group.Hulls.Count;j++) {
                    Stamp peer=group.Hulls[j];
                    if(peer.Reach<=largest||sample.Start-peer.Start>2f) continue;
                    float reach=sample.Reach+peer.Reach;
                    if((sample.Centre-peer.Centre).sqrMagnitude>reach*reach ||
                        (sample.Centre-peer.Pivot).sqrMagnitude>2.25f*reach*reach) continue;
                    sample.Pivot=peer.Pivot;largest=peer.Reach;
                }
            }
            sample.Drift=Vector2.Scale(sample.Centre-sample.Pivot,new Vector2(.30f,-.22f));
            sample.Half+=new Vector2(Mathf.Abs(sample.Drift.x),Mathf.Abs(sample.Drift.y));
            sample.Radius+=Mathf.Abs(Vector2.Dot(sample.Drift,sample.Normal));
            Vector2 min=sample.Centre-sample.Half;
            Vector2 max=sample.Centre+sample.Half;
            Plate target=null;
            for (int n=_plates.Count-1;n>=0;--n) {
                var p=_plates[n];
                if (p==target || min.x>p.Max.x || min.y>p.Max.y || max.x<p.Min.x || max.y<p.Min.y) continue;
                min=Vector2.Min(min,p.Min); max=Vector2.Max(max,p.Max);
                if (target==null) target=p;
                else {
                    target.Hulls.AddRange(p.Hulls);
                    p.Release();_plates.RemoveAt(n);
                }
                n=_plates.Count; // a growth can also bridge a previous neighbour
            }
            if (target==null) {
                target=new Plate(transform,_surface);
                _plates.Add(target);
            }
            target.Hulls.Add(sample);target.Min=min;target.Max=max;
            target.Dirty=true;
        }

        private void FitBudget()
        {
            float density=_quiet?16:_mobile?24:36;
            for(int iteration=0;iteration<24;iteration++) {
                long required=0;
                for(int i=0;i<_plates.Count;i++) {
                    Plate plate=_plates[i];
                    Vector2 size=plate.Max-plate.Min;
                    float rate=Mathf.Min(density,_maxSide/Mathf.Max(size.x,size.y));
                    plate.Width=Mathf.Max(8,Mathf.CeilToInt(size.x*rate));
                    plate.Height=Mathf.Max(8,Mathf.CeilToInt(size.y*rate));
                    required+=(long)plate.Width*plate.Height;
                }
                if(required<=_pixels) break;
                density*=Mathf.Min(.94f,Mathf.Sqrt(_pixels/(float)required)*.99f);
            }
        }

        private void OnDestroy()
        {
            if (_scene==this) _scene=null;
            for(int n=_plates.Count-1;n>=0;--n) _plates[n].Release();
            _plates.Clear(); _pending.Clear();
            if (_surface) Destroy(_surface);
            if (_ink) Destroy(_ink);
            _buffer?.Release(); _buffer=null;
        }

        private sealed class Handoff
        {
            public IShip Unit;
            public double Clock;
            public bool Native;
            public Stamp Snapshot;
        }

        private sealed class Stamp
        {
            public Texture Art,SplitAlpha;
            public Vector4 Hsv;
            public Vector2 Centre,Half,Normal,Pivot,Drift;
            public float Reach;
            public Vector4 Inverse, UV;
            public Color Tint;
            public float Radius;
            public double Start;

            public bool Read(SpriteRenderer sr, Vector2 centre)
            {
                var tr=sr.transform;
                Sprite sprite=sr.sprite;
                var bounds=sprite.bounds;
                // GetOuterUV is the trimmed ink, but a full-rect renderer can
                // include large transparent gutters. Pair UV and geometry in
                // the same sprite coordinate system or the first frame jumps
                // to a square. The packed path uses actual vertex UV pairs;
                // no mesh array is requested for ordinary loose resources.
                if (sprite.packed)
                {
                    Vector2[] vtx=sprite.vertices;
                    Vector2[] tex=sprite.uv;
                    if(vtx.Length<3 || tex.Length!=vtx.Length)return false;
                    Vector2 mn=vtx[0],mx=vtx[0],low=tex[0],high=tex[0];
                    for(int k=1;k<vtx.Length;k++) {
                        mn=Vector2.Min(mn,vtx[k]);mx=Vector2.Max(mx,vtx[k]);
                        low=Vector2.Min(low,tex[k]);high=Vector2.Max(high,tex[k]);
                    }
                    bounds=new Bounds((mn+mx)*.5f,mx-mn);
                    UV=new Vector4(low.x,low.y,high.x,high.y);
                }
                else
                {
                    var rect=sprite.rect;
                    Vector2 dims=rect.size;
                    if (sprite.pixelsPerUnit<=0 || dims.x<=0 || dims.y<=0) return false;
                    bounds=new Bounds((dims*.5f-sprite.pivot)/sprite.pixelsPerUnit,dims/sprite.pixelsPerUnit);
                    UV=new Vector4(rect.xMin/sprite.texture.width,rect.yMin/sprite.texture.height,
                       rect.xMax/sprite.texture.width,rect.yMax/sprite.texture.height);
                }
                var offset=bounds.center;
                if(sr.flipX) offset.x=-offset.x;
                if(sr.flipY) offset.y=-offset.y;
                Centre=tr.TransformPoint(offset);
                Pivot=tr.position;
                Vector2 u=tr.TransformVector(Vector3.right*(sr.flipX?-bounds.extents.x:bounds.extents.x));
                Vector2 v=tr.TransformVector(Vector3.up*(sr.flipY?-bounds.extents.y:bounds.extents.y));
                float det=u.x*v.y-u.y*v.x;
                if(!(Mathf.Abs(det)>1e-7f) || float.IsInfinity(det))return false;
                Inverse=new Vector4(v.y,-v.x,-u.y,u.x)/det;
                Art=sprite.texture;
                SplitAlpha=sprite.associatedAlphaSplitTexture;
                Material native=sr.sharedMaterial;
                if (native && native.HasProperty("_HSVAAdjust")) Hsv=native.GetVector("_HSVAAdjust");
                Hsv.w=SplitAlpha ? 1:0;
                Tint=sr.color;
                float width=Mathf.Abs(u.x)+Mathf.Abs(v.x), height=Mathf.Abs(u.y)+Mathf.Abs(v.y);
                float pad=.18f+Mathf.Max(width,height)*.05f;
                Reach=Mathf.Max(width,height);
                Half=new Vector2(width*1.32f+pad,height+pad);
                Normal=Centre-centre;
                Normal=Normal.sqrMagnitude<1e-5f ? Vector2.right : Normal.normalized;
                Radius=Mathf.Max(.01f,Mathf.Abs(Vector2.Dot(u,Normal))+Mathf.Abs(Vector2.Dot(v,Normal)),
                   Mathf.Abs(Vector2.Dot(new Vector2(u.x*1.3f,u.y*.78f),Normal))+
                   Mathf.Abs(Vector2.Dot(new Vector2(v.x*1.3f,v.y*.78f),Normal)));
                return Half.sqrMagnitude>0 && Half.sqrMagnitude<1e7f &&
                    UV.z>UV.x && UV.w>UV.y;
            }
        }

        private sealed class Plate
        {
            private static readonly int Split=Shader.PropertyToID("_FAlpha");
            private static readonly int Adjust=Shader.PropertyToID("_FHSV");
            private static readonly int Main=Shader.PropertyToID("_MainTex");
            private static readonly int Bounds=Shader.PropertyToID("_FBounds");
            private static readonly int Rect=Shader.PropertyToID("_FRect");
            private static readonly int Region=Shader.PropertyToID("_FRegion");
            private static readonly int Fold=Shader.PropertyToID("_FFold");
            private static readonly int Inverse=Shader.PropertyToID("_FInv");
            private static readonly int Tone=Shader.PropertyToID("_FTint");
            private static readonly int Info=Shader.PropertyToID("_FInfo");
            private static readonly int Appearance=Shader.PropertyToID("_FAppearance");
            public readonly List<Stamp> Hulls=new List<Stamp>(4);
            public Vector2 Min,Max;
            public bool Dirty;
            public int Width,Height;
            private GameObject _root;
            private MeshRenderer _renderer;
            private RenderTexture _atlas;
            private double _previous=-1;
            private bool _settled;

            public Plate(Transform parent, Material mat)
            {
                _root=new GameObject("Foil | planar union");
                _root.transform.SetParent(parent,false);
                _root.AddComponent<MeshFilter>().sharedMesh=ModProjectileVisual.Quad;
                _renderer=_root.AddComponent<MeshRenderer>();
                _renderer.sharedMaterial=mat;
                _renderer.sortingOrder=-1;
                _renderer.allowOcclusionWhenDynamic=false;
                _renderer.shadowCastingMode=ShadowCastingMode.Off;
                _renderer.receiveShadows=false;
                _renderer.lightProbeUsage=LightProbeUsage.Off;
                _renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            }

            public void Render(FoilLamina host,double now)
            {
                bool allocate=!_atlas || Width!=_atlas.width || Height!=_atlas.height || !_atlas.IsCreated();
                bool fading=false;
                if (_settled) for(int j=0;j<Hulls.Count;j++)
                    if(now-Hulls[j].Start>59.0) {fading=true;break;}
                if (!Dirty && !allocate && (_previous==now || (_settled && !fading) ||
                    (now-_previous<(host._quiet?.049:host._mobile?.029:.014)))) return;
                if (allocate) {
                    Drop();
                    _atlas=new RenderTexture(Width,Height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear){
                        name="Foil | settled union", filterMode=FilterMode.Bilinear, wrapMode=TextureWrapMode.Clamp,
                        useMipMap=false,autoGenerateMips=false,antiAliasing=1
                    };
                    if (!_atlas.Create()) { _renderer.enabled=false;return; }
                }
                Vector2 size=Max-Min;
                _root.transform.position=(Max+Min)*.5f;
                _root.transform.localScale=new Vector3(size.x*.5f,size.y*.5f,1);
                var cmd=host._buffer;
                var args=host._args;
                cmd.Clear();
                cmd.SetRenderTarget(_atlas);
                cmd.ClearRenderTarget(false,true,Color.clear);
                float seam=0;
                _settled=true;
                for(int i=0;i<Hulls.Count;i++) {
                    Stamp h=Hulls[i];
                    float age=(float)(now-h.Start);
                    float t=Mathf.Clamp01(age/(host._quiet?.79f:1.06f));
                    float opacity=Mathf.Clamp01(60f-age);
                    if (t<1 || opacity<1) _settled=false;
                    if (t<1 && !host._quiet) seam=Mathf.Max(seam, Mathf.SmoothStep(0,1,t*5f)*Mathf.SmoothStep(0,1,(1-t)*3f));
                    args.Clear();
                    args.SetTexture(Main,h.Art);
                    if (h.SplitAlpha) args.SetTexture(Split,h.SplitAlpha);
                    args.SetVector(Adjust,h.Hsv);
                    args.SetVector(Bounds,new Vector4(h.Half.x,h.Half.y,h.Centre.x-Min.x,h.Centre.y-Min.y));
                    args.SetVector(Rect,new Vector4(2f/size.x,2f/size.y,h.Drift.x,h.Drift.y));
                    args.SetVector(Region,h.UV);
                    args.SetVector(Inverse,h.Inverse);
                    args.SetColor(Tone,h.Tint);
                    args.SetVector(Fold,new Vector4(h.Normal.x,h.Normal.y,1f/h.Radius,t));
                    args.SetVector(Info,new Vector4(1f/h.Art.width,1f/h.Art.height,host._quiet?0:1,opacity));
                    cmd.DrawMesh(ModProjectileVisual.Quad,Matrix4x4.identity,host._ink,0,0,args);
                }
                Graphics.ExecuteCommandBuffer(cmd);
                cmd.Clear();
                args.Clear();
                args.SetTexture(Main,_atlas);
                args.SetVector(Appearance,new Vector4(1f/Width,1f/Height,seam,host._quiet?.64f:1f));
                _renderer.SetPropertyBlock(args);
                _renderer.enabled=true;
                Dirty=false;_previous=now;
            }

            private void Drop()
            {
                if (_atlas) {
                    _atlas.Release();Destroy(_atlas);_atlas=null;
                }
            }
            public void Release()
            {
                if (_root){_root.SetActive(false);Destroy(_root);_root=null;}
                Drop();
            }
        }
    }

    // A thin Fresnel return exactly inside the 64 existing radius samples.
    // No fullscreen capture; no illumination inside a blocked spoke.
    internal sealed class FoilFront
    {
        private readonly Mesh _mesh;
        private readonly Vector3[] _vertices;
        private readonly Vector3[] _unit;
        private readonly float[] _steps;
        private const int N=64;

        public FoilFront(Transform parent)
        {
            float gain=FoilLamina.Quiet?.48f:1f;
            _steps=new[]{3.8f,1.85f,1.02f,.79f,.69f,.45f,.24f,.09f,.035f,0f};
            Color32[] ramp={
                new Color32(15,23,62,0),new Color32(21,28,73,33),new Color32(43,69,133,58),
                new Color32(149,174,218,102),new Color32(19,42,80,98),new Color32(5,15,39,163),
                new Color32(51,104,139,183),new Color32(129,219,246,209),
                new Color32(239,246,255,232),new Color32(202,195,229,75)
            };
            int w=_steps.Length;
            _mesh=new Mesh{name="Foil | tangent light"};_mesh.MarkDynamic();
            _vertices=new Vector3[N*w];
            _unit=new Vector3[N];
            var colors=new Color32[N*w];
            var indices=new int[N*(w-1)*6];int at=0;
            for(int n=0;n<N;n++) {
                float a=n*Mathf.PI*2/N;
                _unit[n]=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
                float light=gain*(.89f+.11f*Mathf.Sin(a*6));
                for(int i=0;i<w;i++) {
                    int x=n*w+i, y=((n+1)%N)*w+i;
                    var c=ramp[i]; c.a=(byte)(c.a*light);colors[x]=c;
                    if(i+1==w)continue;
                    indices[at++]=x;indices[at++]=x+1;indices[at++]=y;
                    indices[at++]=x+1;indices[at++]=y+1;indices[at++]=y;
                }
            }
            _mesh.vertices=_vertices;_mesh.colors32=colors;_mesh.triangles=indices;
            var front=new GameObject("Foil | refracting edge");
            front.layer=parent.gameObject.layer;
            front.transform.SetParent(parent,false);
            front.AddComponent<MeshFilter>().sharedMesh=_mesh;
            var renderer=front.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=Combat.Component.Ship.Effects.CombatVisualMaterials.Line;
            renderer.sortingOrder=23;renderer.receiveShadows=false;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.lightProbeUsage=LightProbeUsage.Off;
            renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
        }

        public void Draw(float[] radii)
        {
            if (radii==null || radii.Length!=N) return;
            int at=0;
            for(int n=0;n<N;n++)
                for(int j=0;j<_steps.Length;j++)
                    _vertices[at++]=_unit[n]*Mathf.Max(0,radii[n]-_steps[j]);
            _mesh.vertices=_vertices;
            _mesh.RecalculateBounds();
        }

        public void Dispose() { if (_mesh) Object.Destroy(_mesh); }
    }
}
