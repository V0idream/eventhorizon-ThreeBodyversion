using System.Threading;
using UnityEngine;

namespace Combat.Component.View
{
    // Owns the material substitution for one existing SpriteRenderer. No cloned
    // hull, camera texture, additional draw pass, collider or per-frame arrays.
    internal sealed class FourSpaceSliceView
    {
        private static readonly int BoundsId=Shader.PropertyToID("_SliceBounds");
        private static readonly int PlanesId=Shader.PropertyToID("_SlicePlanes");
        private static readonly int EventId=Shader.PropertyToID("_SliceHit");
        private static readonly int TransitId=Shader.PropertyToID("_SliceTransit");
        private static readonly int HsvId=Shader.PropertyToID("_HSVAAdjust");
        private static readonly int EdgeId=Shader.PropertyToID("_SliceEdge");
        private static Material _surface;
        private static bool _loaded;
        private readonly SpriteRenderer _renderer;
        private readonly Material _native;
        private readonly MaterialPropertyBlock _nativeProperties, _params;
        private readonly FourSpaceSliceMotion _motion;
        private readonly bool _quiet;
        private Sprite _sprite;
        private int _hit;
        private float _afterUpdate;
        private Color _hsv;

        // Single producer claim. 0=ready, 1=publishing, 2=ready for the view,
        // 3=holding. Busy input is discarded, not queued for a later flash.
        private int _slot;
        private Vector2 _contact, _direction;
        private const float Duration=.36f, RestUntil=.56f;
        private float _age=1, _entry, _exit;
        private bool _readable, _clear;
        private Vector4 _path, _local;
        private Vector2[] _xy;
        private ushort[] _tri;

        internal static FourSpaceSliceView TryAttach(SpriteRenderer renderer,int hull)
        {
            if (!_loaded)
            {
                _surface=Resources.Load<Material>("Combat/FourSpace/FourSpaceSlice");
                _loaded=true;
            }
            if (renderer==null || renderer.sprite==null || _surface==null ||
                _surface.shader==null || !_surface.shader.isSupported)
                return null;
            return new FourSpaceSliceView(renderer,hull);
        }

        private FourSpaceSliceView(SpriteRenderer renderer,int hull)
        {
            _renderer=renderer;
            _native=renderer.sharedMaterial;
            _nativeProperties=new MaterialPropertyBlock();
            _params=new MaterialPropertyBlock();
            renderer.GetPropertyBlock(_nativeProperties);
            renderer.GetPropertyBlock(_params);
            _hsv=_native!=null && _native.HasProperty(HsvId) ? _native.GetColor(HsvId) : Color.clear;
            _params.SetVector(HsvId,_hsv);
            _quiet=PlayerPrefs.GetInt("ReUI.HoloReduceMotion",0)!=0 ||
                PlayerPrefs.GetInt("graphicQuality",1)<0 ||
                Application.platform==RuntimePlatform.WebGLPlayer;
            _motion=new FourSpaceSliceMotion(hull,_quiet,renderer.GetInstanceID());
            renderer.sharedMaterial=_surface;
            Apply(_motion.Step(0,0f,0));
        }

        internal void Signal(bool dimensional)
        {
            if (dimensional) Interlocked.Exchange(ref _hit,2);
            else Interlocked.CompareExchange(ref _hit,1,0);
        }

        // This may be called on the simulation thread. No Unity objects or
        // allocations here. In particular this must not sample a CPU texture.
        internal void Transit(Vector2 localContact, Vector2 localDirection)
        {
            if (_quiet || Interlocked.CompareExchange(ref _slot,1,0)!=0) return;
            _contact=localContact;
            _direction=localDirection;
            Volatile.Write(ref _slot,2);
        }

        internal void Step(float elapsed)
        {
            if (_renderer==null) return;
            var hit=Interlocked.Exchange(ref _hit,0);
            if (_quiet)
            {
                if (_sprite!=_renderer.sprite) Apply(_motion.Step(0,0,0));
                return;
            }
            if (float.IsNaN(elapsed) || float.IsInfinity(elapsed) || elapsed<0) elapsed=0;
            if (!_renderer.isVisible || _renderer.sprite==null)
            {
                _afterUpdate=0;
                if (_readable) { _clear=true; _readable=false; }
                // Suppress offscreen work and stale signals after a camera cut.
                int state=Volatile.Read(ref _slot);
                if (state==2) Interlocked.CompareExchange(ref _slot,0,2);
                if (state==3)
                {
                    // Short visibility changes cannot restart a contact early.
                    _age+=Mathf.Min(.1f,elapsed);
                    if (_age>=RestUntil) Volatile.Write(ref _slot,0);
                }
                return;
            }
            _afterUpdate+=elapsed;
            if (_afterUpdate<.032f && hit==0 && !_clear && _sprite==_renderer.sprite) return;
            var readout=_motion.Step(_afterUpdate,0f,hit);
            if (Volatile.Read(ref _slot)==3)
            {
                _age+=Mathf.Min(.1f,_afterUpdate);
                if (_age>=Duration) _readable=false;
                if (_age>=RestUntil) Volatile.Write(ref _slot,0);
            }
            _afterUpdate=0;
            _clear=false;
            Apply(readout);
        }

        // A tight sprite may be packed, flipped, have holes and an offset
        // pivot. Intersect its real mesh, not a circle or the UV atlas bounds.
        // The shader still respects the original pixel alpha at every point.
        private bool Chord()
        {
            if (_xy==null || _tri==null || _tri.Length<3) return false;
            float fx=_renderer.flipX ? -1f : 1f;
            float fy=_renderer.flipY ? -1f : 1f;
            float x=_direction.x*fx*_local.z, y=_direction.y*fy*_local.w;
            float q=x*x+y*y;
            if (!(q>1e-10f) || float.IsInfinity(q)) return false;
            float inv=1f/Mathf.Sqrt(q); x*=inv; y*=inv;
            float u=(_contact.x*fx-_local.x)*_local.z;
            float v=(_contact.y*fy-_local.y)*_local.w;
            float side=x*v-y*u;
            if (!(Mathf.Abs(side)<1.42f)) return false;
            float lo=10, hi=-10;
            for (int j=0;j+2<_tri.Length;j+=3)
            {
                Vector2 a=_xy[_tri[j+2]];
                float s=x*a.y-y*a.x-side, p=x*a.x+y*a.y;
                for (int k=j;k<j+3;k++)
                {
                    Vector2 b=_xy[_tri[k]];
                    float t=x*b.y-y*b.x-side, r=x*b.x+y*b.y;
                    if (s==0f || (s<0f && t>0f) || (s>0f && t<0f))
                    {
                        float m=s==0f ? p : p+(r-p)*(s/(s-t));
                        lo=Mathf.Min(lo,m); hi=Mathf.Max(hi,m);
                    }
                    s=t; p=r;
                }
            }
            if (!(hi-lo>.015f)) return false;
            _entry=lo;
            _exit=hi;
            _path=new Vector4(x,y,side,Mathf.Min(1f,(hi-lo)*2.8f));
            return true;
        }

        private void Apply(FourSpaceSliceMotion.Cut cut)
        {
            if (_sprite!=_renderer.sprite)
            {
                _sprite=_renderer.sprite;
                if (_sprite==null) return;
                var b=_sprite.bounds;
                _local=new Vector4(b.center.x,b.center.y,
                    1f/Mathf.Max(.001f,b.extents.x),1f/Mathf.Max(.001f,b.extents.y));
                _params.SetVector(BoundsId,_local);
                _readable=false;
                if (!_quiet)
                {
                    // Sprite.vertices returns a private copy. Cache it, normalized
                    // once per sprite, so subsequent contacts are allocation-free.
                    _xy=_sprite.vertices; _tri=_sprite.triangles;
                    for (int j=0;j<_xy.Length;j++)
                        _xy[j]=new Vector2((_xy[j].x-_local.x)*_local.z,(_xy[j].y-_local.y)*_local.w);
                }
            }
            _params.SetVector(PlanesId,new Vector4(cut.Sweep,cut.Strength,0,0));
            if (Volatile.Read(ref _slot)==2)
            {
                _readable=Chord();
                _age=0f;
                Volatile.Write(ref _slot,_readable ? 3 : 0);
            }
            float t=_readable ? Mathf.Min(1f,(_age+.012f)/Duration) : 0f;
            _params.SetVector(EventId,new Vector4(cut.Pulse,_entry,_exit,t));
            _params.SetVector(TransitId,_path);
            _params.SetFloat(EdgeId,_quiet ? 0f : 1f);
            _renderer.SetPropertyBlock(_params);
        }

        internal void Restore()
        {
            if (_renderer==null) return;
            if (_renderer.sharedMaterial==_surface) _renderer.sharedMaterial=_native;
            _renderer.SetPropertyBlock(_nativeProperties.isEmpty ? null : _nativeProperties);
        }
    }
}

