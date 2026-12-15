using System.Collections.Generic;
using Combat.Component.Ship.Effects;
using UnityEngine;

namespace Combat.Component.Systems.Devices
{
    // Unity objects are created and released on the view thread only. Remain tied
    // to the original simulation time, respecting pause and change of viewpoint.
    internal sealed class FourSpaceClosureLight : MonoBehaviour
    {
        private const int Capacity = FourSpaceClosureGlyph.Capacity;
        private readonly List<Vector3> _v = new List<Vector3>(4*Capacity);
        private readonly List<Color32> _color = new List<Color32>(4*Capacity);
        private readonly List<int> _tri = new List<int>(6*Capacity);
        private readonly FourSpaceClosureGlyph _glyph = new FourSpaceClosureGlyph();
        private Mesh _mesh;
        private FourSpaceClosureDevice _owner;
        private bool _quiet;
        private int _seen;
        private float _last = -1f;

        private void CreateSurface()
        {
            _quiet = PlayerPrefs.GetInt("ReUI.HoloReduceMotion",0)!=0 ||
                PlayerPrefs.GetInt("graphicQuality",1)<0 || Application.platform==RuntimePlatform.WebGLPlayer;
            var filter = gameObject.AddComponent<MeshFilter>();
            var renderer = gameObject.AddComponent<MeshRenderer>();
            _mesh = new Mesh { name = "4D | Closing section" };
            _mesh.MarkDynamic();
            filter.sharedMesh = _mesh;
            renderer.sharedMaterial=CombatVisualMaterials.Line;
            renderer.sortingOrder=46;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows=false;
        }

        internal void Draw(FourSpaceClosureDevice owner, ClosureFrame f, Vector2 origin)
        {
            _owner = owner;
            _seen = Time.frameCount;
            if (_mesh == null) CreateSurface();
            transform.position=new Vector3(origin.x,origin.y,0);
            if (_last == f.Age) return;
            _last=f.Age;
            _glyph.Paint(f,_quiet);
            _v.Clear(); _color.Clear(); _tri.Clear();
            var x=f.Axis; var y=new Vector2(-x.y,x.x);
            for (int i=0;i<_glyph.Count;i++)
            {
                var s=_glyph.Lines[i];
                var a=x*s.A.x+y*s.A.y;
                var b=x*s.B.x+y*s.B.y;
                var dir=(b-a).normalized;
                var n=new Vector2(-dir.y,dir.x)*.5f;
                int k=_v.Count;
                _v.Add(a-n*s.Width); _v.Add(a+n*s.Width);
                _v.Add(b+n*s.Tip); _v.Add(b-n*s.Tip);
                Color32 c=s.Color;
                _color.Add(c); _color.Add(c); _color.Add(c); _color.Add(c);
                _tri.Add(k); _tri.Add(k+1); _tri.Add(k+2);
                _tri.Add(k); _tri.Add(k+2); _tri.Add(k+3);
            }
            _mesh.Clear(false);
            if (_v.Count == 0) return; // Last fade can quantize every stroke to zero alpha.
            _mesh.SetVertices(_v);
            _mesh.SetColors(_color);
            _mesh.SetTriangles(_tri,0,false);
            _mesh.bounds=new Bounds(Vector3.zero,new Vector3(112f,112f,4f));
        }

        private void LateUpdate()
        {
            if (_owner==null || !_owner.Projecting || Time.frameCount-_seen>5) Destroy(gameObject);
        }
        private void OnDestroy()
        {
            if (_mesh!=null) Destroy(_mesh);
            _owner=null;
        }
    }
}
