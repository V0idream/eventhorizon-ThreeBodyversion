using System.Collections.Generic;
using UnityEngine;

namespace Combat.Component.Ship.Effects
{
    // Render-only replacement for three old four-line cues. Lives on an
    // existing OrbitLight lease. All simulation radii and progress values
    // come from the same entry points that drive the original glyphs.
    internal sealed class OrbitContourView
    {
        private const int Capacity = 352;
        private const float Tau = 6.28318530718f;
        private static readonly Color Ink = new Color(.027f,.046f,.111f);
        private static readonly Color Blue = new Color(.27f,.84f,1f);
        private static readonly Color Iris = new Color(.65f,.43f,1f);
        private static readonly Color Rose = new Color(1f,.33f,.65f);
        private static readonly Color Mint = new Color(.35f,1f,.75f);
        private static readonly Color Pearl = new Color(.95f,.974f,1f);
        private static readonly Color Gold = new Color(1f,.76f,.36f);
        private readonly List<Vector3> _points = new List<Vector3>(4*Capacity);
        private readonly List<Color32> _colors = new List<Color32>(4*Capacity);
        private readonly List<int> _triangles = new List<int>(6*Capacity);
        private readonly MeshRenderer _renderer;
        private readonly Transform _root;
        private readonly Mesh _mesh;
        private bool _quiet;
        private int _id, _phase;
        private float _time, _fade;
        private Vector2 _pair;

        internal OrbitContourView(GameObject root)
        {
            _root=root.transform;
            _mesh=new Mesh { name="Orbit | refracted section" };
            _mesh.MarkDynamic();
            root.AddComponent<MeshFilter>().sharedMesh=_mesh;
            _renderer=root.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial=CombatVisualMaterials.Line;
            _renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows=false;
            _renderer.sortingOrder=46;
            _renderer.enabled=false;
        }

        internal void Hide() { _renderer.enabled=false; }
        internal void Dispose() { if (_mesh != null) UnityEngine.Object.Destroy(_mesh); }

        internal void Paint(int id,Vector2 origin,Vector2 other,int phase,float t)
        {
            _root.position=new Vector3(origin.x,origin.y,0);
            t=Mathf.Clamp01(t);
            var pair=other-origin;
            if (_renderer.enabled && _id==id && _phase==phase && _time==t &&
                (_pair-pair).sqrMagnitude<.000001f) return;
            if (!_renderer.enabled || _id!=id || _phase!=phase)
                _quiet=PlayerPrefs.GetInt("ReUI.HoloReduceMotion",0)!=0 ||
                    PlayerPrefs.GetInt("graphicQuality",1)<0 || Application.platform==RuntimePlatform.WebGLPlayer;
            _id=id; _phase=phase; _time=t; _pair=pair;
            bool guide=phase==1, miss=phase==3;
            // Dim withdrawal on a miss, never a simulated hit confirmation.
            _fade=guide ? 1f : (miss ? .29f : .86f)*(1f-Ease(t));
            _points.Clear(); _colors.Clear(); _triangles.Clear();
            if (id==931) Twin(pair,guide,miss,t);
            else if (id==941) IrisGate(guide,miss,t);
            else if (id==921) Erasure(guide,t);
            _mesh.Clear(false);
            if (_points.Count==0) { _renderer.enabled=false; return; }
            _mesh.SetVertices(_points);
            _mesh.SetColors(_colors);
            _mesh.SetTriangles(_triangles,0,false);
            _mesh.bounds=new Bounds(Vector3.zero,new Vector3(88f,88f,4f));
            _renderer.enabled=true;
        }

        private static Vector2 Polar(float a)=>new Vector2(Mathf.Cos(a),Mathf.Sin(a));
        private static Vector2 Cross(Vector2 v)=>new Vector2(-v.y,v.x);
        private static Vector2 Rotate(Vector2 a,Vector2 b)=>new Vector2(a.x*b.x-a.y*b.y,a.x*b.y+a.y*b.x);
        private static float Ease(float u) { u=Mathf.Clamp01(u); return u*u*(3f-2f*u); }

        // Standard sprite material; no extra pass, shared-material writes,
        // screen-space flash, collider, per-frame allocation or ship masking.
        private void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color hue,float inner,float outer)
        {
            int k=_points.Count;
            if (k>=4*Capacity || (inner*_fade<.004f && outer*_fade<.004f)) return;
            _points.Add(a); _points.Add(b); _points.Add(c); _points.Add(d);
            hue.a=inner*_fade; Color32 x=hue;
            hue.a=outer*_fade; Color32 y=hue;
            _colors.Add(x); _colors.Add(y); _colors.Add(y); _colors.Add(x);
            _triangles.Add(k); _triangles.Add(k+1); _triangles.Add(k+2);
            _triangles.Add(k); _triangles.Add(k+2); _triangles.Add(k+3);
        }

        private void Arc(Vector2 center,float from,float to,float start,float turns,int count,
            Color hue,float a,float b)
        {
            if(turns<.001f || to<=from)return;
            var u=Polar(start);
            var step=Polar(Tau*turns/count);
            for(int i=0;i<count;++i)
            {
                var v=Rotate(u,step);
                Quad(center+u*from,center+u*to,center+v*to,center+v*from,hue,a,b);
                u=v;
            }
        }

        private void Stroke(Vector2 a,Vector2 b,float start,float finish,Color hue,float alpha)
        {
            var n=Cross(b-a).normalized*.5f;
            Quad(a-n*start,a+n*start,b+n*finish,b-n*finish,hue,alpha,alpha);
        }

        // The two circles are actual disconnected test zones of radius 7.
        // Keep the connecting interference fringes thin and visibly open.
        private void Twin(Vector2 pair,bool guide,bool miss,float t)
        {
            var dir=pair.sqrMagnitude>.0001f ? pair.normalized : Vector2.right;
            var n=Cross(dir);
            float r=SectionEcho.Radius;
            float squeeze=guide || _quiet || miss ? 1f : 1f-.88f*Ease(t);
            float span=r*squeeze;
            if (guide)
            {
                var left=dir*r; var right=pair-dir*r;
                float wave=_quiet ? .85f : 1.13f-.76f*Ease(t);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var a=left;
                    for(int k=1;k<=12;++k)
                    {
                        float u=k/12f;
                        float bend=8f*u*(1f-u)*(1f-2f*u);
                        var b=left+(right-left)*u+n*(bend*wave*sign);
                        Stroke(a,b,.17f,.16f,sign>0?Blue:Iris,.80f);
                        a=b;
                    }
                }
                var mid=pair*.5f;
                Quad(mid-dir*.84f,mid+n*.52f,mid+dir*.84f,mid-n*.52f,Pearl,.95f,.75f);
            }
            for(int j=0;j<2;++j)
            {
                var c=j==0 ? Vector2.zero : pair;
                var hue=j==0 ? Iris : Blue;
                Arc(c,span*.77f,span,0,1,32,hue,0f,.43f);
                Arc(c,span-.34f,span+.38f,0,1,32,Ink,.8f,.78f);
                Arc(c,span-.20f,span+.20f,0,1,32,hue,.99f,.92f);
                if (guide) Arc(c,r+.54f,r+.84f,Tau*(t+.25f),1f-t,28,Pearl,.90f,.77f);
                var u=Rotate(dir,new Vector2(.70710678f,.70710678f));
                for (int i=0;i<4;++i)
                {
                    var v=Cross(u);
                    float d=guide ? 1f : squeeze;
                    var tip=c+u*(span+.15f*d);
                    var tail=tip+u*(1.85f*d);
                    Stroke(tip,tail+v*(.85f*d),.40f,.07f,hue,.93f);
                    Stroke(tip,tail-v*(.85f*d),.40f,.07f,Pearl,.89f);
                    u=v;
                }
            }
        }

        // The luminous iris points inward. Its boundary and clear eye stay
        // put throughout the warning; only the outer clock counts down.
        private void IrisGate(bool guide,bool miss,float t)
        {
            float full=SectionEcho.Boundary, eye=SectionEcho.SafeRadius;
            float close=guide || miss || _quiet ? 1f : 1f-.92f*Ease(t);
            float r=full*close;
            Arc(Vector2.zero,r-1.5f,r+.45f,0,1,64,Ink,.1f,.8f);
            Arc(Vector2.zero,r-.30f,r+.30f,0,1,64,Iris,.97f,.89f);
            if (guide)
            {
                Arc(Vector2.zero,eye-.24f,eye+.24f,0,1,24,Mint,.96f,.92f);
                Arc(Vector2.zero,eye+.24f,eye+1.42f,0,1,24,Mint,.38f,0f);
                Arc(Vector2.zero,full+.60f,full+.98f,Tau*(t+.25f),1f-t,56,Pearl,.98f,.65f);
            }
            float taper=guide && !_quiet ? Ease(t) : 0f;
            var u=new Vector2(1f,0f);
            var eighth=new Vector2(.70710678f,.70710678f);
            for(int j=0;j<8;++j)
            {
                var v=Rotate(u,eighth);
                var axis=(u+v).normalized;
                var tangent=Cross(axis);
                var cap=axis*(r*.91f);
                var point=axis*(r*(.79f-.11f*taper));
                var left=cap-tangent*(.19f*r);
                var right=cap+tangent*(.19f*r);
                var hue=(j&1)==0 ? Rose : Iris;
                Quad(u*(r*.98f),left,point,cap,hue,.43f,.04f);
                Quad(v*(r*.98f),right,point,cap,hue,.08f,.43f);
                Stroke(left,point,.11f,.49f,hue,.92f);
                Stroke(right,point,.09f,.35f,Pearl,.85f);
                Stroke(u*r,u*(r*.90f),.57f,.12f,Blue,.87f);
                Stroke(u*(r*.88f),u*(r*.75f),.35f,.05f,hue,.68f);
                u=v;
            }
        }

        // Distortion is a reversible magnitude, not a timer. Each pair of
        // corners fills and drains along the existing coefficient; no pulse,
        // repeated opacity changes or extra ship-surface layer.
        private void Erasure(bool guide,float t)
        {
            float f=guide ? t : 1f;
            float r=_quiet ? 6.2f : guide ? 6.2f-.88f*t : 7f-6.5f*Ease(t);
            var axis=Vector2.right;
            for(int i=0;i<4;++i)
            {
                var tangent=Cross(axis);
                var corner=(axis+tangent)*r;
                var center=axis*r;
                // Chromatic split stays outside the centre of the target.
                var shade=(axis+tangent)*(_quiet ? .17f : .12f+.25f*f);
                var lead=corner-axis*(.58f*r);
                var tail=corner-tangent*(.58f*r);
                Stroke(lead+shade,corner+shade,.06f,.49f,Blue,.74f);
                Stroke(corner+shade,tail+shade,.49f,.06f,Blue,.74f);
                Stroke(lead,corner,.24f,.54f,Gold,.96f);
                Stroke(corner,tail,.54f,.24f,Gold,.96f);
                Quad(corner-axis*(.27f*r),corner-(axis+tangent)*(.21f*r),
                    corner-tangent*(.27f*r),corner,Blue,.34f,0f);
                for(int k=0;k<4;++k)
                {
                    float amount=Mathf.Clamp01(f*4f-k);
                    var p=center+tangent*((k-1.5f)*r*.162f);
                    var dx=axis*(r*(.13f+.14f*amount));
                    var dy=tangent*(r*.043f);
                    Quad(p-dy,p-dy+dx,p+dy+dx,p+dy,amount>.01f ? Pearl:Blue,
                        .33f+.65f*amount,.09f+.52f*amount);
                }
                if (!guide && !_quiet)
                {
                    var mark=(axis+tangent)*(4f+3.2f*t);
                    Stroke(mark,mark+axis*1.4f,.29f,.04f,Blue,.75f);
                    Stroke(mark,mark+tangent*1.4f,.29f,.04f,Pearl,.77f);
                }
                axis=tangent;
            }
        }
    }
}

