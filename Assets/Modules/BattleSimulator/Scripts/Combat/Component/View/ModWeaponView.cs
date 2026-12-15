using Combat.Component.Ship.Effects;
using Combat.Services;
using UnityEngine;

namespace Combat.Component.View
{
    /// <summary>Presentation only: forwards every gameplay-facing view property unchanged.</summary>
    public sealed class ModWeaponView : IView
    {
        private readonly IView _inner;
        private readonly ModProjectileVisual _visual;
        private ModWeaponView(IView inner,ModProjectileVisual visual){_inner=inner;_visual=visual;}
        public static bool Supports(int id) => id==167||id==168||id==169||id==170||id==904||id==916||id==918||id==919||id==921||(id>=922&&id<=926);
        public static IView Wrap(IView inner,Transform host,int ammunitionId,float scale)
        {
            if(!Supports(ammunitionId) || ModProjectileVisual.ActiveCount>=96)return inner;
            var child=host.Find("Mod weapon presentation");
            if(child==null){child=new GameObject("Mod weapon presentation").transform;child.SetParent(host,false);child.gameObject.layer=host.gameObject.layer;}
            var visual=child.GetComponent<ModProjectileVisual>()??child.gameObject.AddComponent<ModProjectileVisual>();
            visual.Configure(ammunitionId,scale);
            return new ModWeaponView(inner,visual);
        }
        public Vector2 Position{get=>_inner.Position;set=>_inner.Position=value;}
        public float Rotation{get=>_inner.Rotation;set=>_inner.Rotation=value;}
        public float Size{get=>_inner.Size;set=>_inner.Size=value;}
        public Color Color{get=>_inner.Color;set=>_inner.Color=value;}
        public float Life{get=>_inner.Life;set=>_inner.Life=value;}
        public void ApplyHsv(float hue,float saturation,MaterialCache cache)=>_inner.ApplyHsv(hue,saturation,cache);
        public void UpdateView(float elapsedTime){_inner.UpdateView(elapsedTime);_visual.Step(elapsedTime);}
        public void Dispose(){_visual.Release();_inner.Dispose();}
    }

    public sealed class ModProjectileVisual : MonoBehaviour
    {
        public static int ActiveCount{get;private set;}
        private MeshRenderer _core;
        private LineRenderer _trail,_trailGlow,_orbit;
        private readonly Vector3[] _history=new Vector3[16],_ring=new Vector3[49];
        private MaterialPropertyBlock _properties;
        private SpriteRenderer[] _original;
        private bool[] _originalEnabled;
        private float _age,_size,_kind,_sampleTime;
        private bool _leased,_replaceSprite;
        private Color _tint;
        private static Mesh _quad;
        public static Mesh Quad
        {
            get
            {
                if(_quad)return _quad;
                _quad=new Mesh{name="Shared weapon energy quad"};
                _quad.vertices=new[]{new Vector3(-1,-1),new Vector3(-1,1),new Vector3(1,1),new Vector3(1,-1)};
                _quad.uv=new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right};
                _quad.triangles=new[]{0,1,2,0,2,3};_quad.RecalculateBounds();return _quad;
            }
        }
        public static Color Tint(int id)
        {
            switch(id)
            {
                case 922:return new Color(1,.64f,.16f);
                case 923:return new Color(.2f,1,1);
                case 924:return new Color(.82f,.45f,1);
                case 925:return new Color(.82f,1,.9f);
                case 926:return new Color(.5f,1,.12f);
                case 168:return new Color(.76f,.43f,1);
                case 169:return new Color(.65f,.28f,1);
                case 170:return new Color(.25f,.32f,.72f);
                case 918:return new Color(1,.78f,.36f);
                case 921:return new Color(1,.5f,.85f);
                case 919:return new Color(.3f,.9f,1);
                default:return new Color(.35f,.76f,1);
            }
        }
        public void Configure(int id,float worldScale)
        {
            Release();
            if(_core==null)
            {
                gameObject.AddComponent<MeshFilter>().sharedMesh=Quad;
                _core=gameObject.AddComponent<MeshRenderer>();_core.sharedMaterial=CombatVisualMaterials.Energy;_core.sortingOrder=42;
                _trail=CreateLine("Ion trail core",false,40);_trailGlow=CreateLine("Ion trail glow",false,39);
                _orbit=CreateLine("Weapon signature",true,43);
                _trailGlow.sharedMaterial=CombatVisualMaterials.Glow;_orbit.sharedMaterial=CombatVisualMaterials.Glow;
                _properties=new MaterialPropertyBlock();
                _original=transform.parent.GetComponentsInChildren<SpriteRenderer>(true);
                _originalEnabled=new bool[_original.Length];
            }
            _size=Mathf.Clamp(worldScale,.75f,3.5f);_age=0;_sampleTime=0;_tint=Tint(id);
            _kind=id==168?1:id==169?2:id==170?3:id==918?5:id==921?6:id==904?7:id==919?8:id==916?4:0;
            if(id>=922&&id<=926)_kind=id==922?5:id==923?7:id==924?1:id==925?8:4;
            _replaceSprite=id>=167&&id<=170;
            for(int i=0;i<_original.Length;i++)if(_original[i])_originalEnabled[i]=_original[i].enabled;
            for(int i=0;i<_history.Length;i++)_history[i]=transform.position;
            _trail.positionCount=_trailGlow.positionCount=_history.Length;_orbit.positionCount=_ring.Length;
            _core.enabled=_trail.enabled=_trailGlow.enabled=_orbit.enabled=true;
            _leased=true;ActiveCount++;Step(0);
        }
        private LineRenderer CreateLine(string label,bool local,int order)
        {
            var child=new GameObject(label);child.layer=gameObject.layer;child.transform.SetParent(transform,false);
            var line=child.AddComponent<LineRenderer>();line.useWorldSpace=!local;line.sortingOrder=order;
            line.sharedMaterial=CombatVisualMaterials.Line;line.numCapVertices=3;return line;
        }
        public void Step(float elapsed)
        {
            if(!_leased)return;
            _age+=Mathf.Max(0,elapsed);_sampleTime+=Mathf.Max(0,elapsed);
            var parentScale=transform.parent.lossyScale;
            transform.localScale=new Vector3(_size/Mathf.Max(.001f,Mathf.Abs(parentScale.x)),_size/Mathf.Max(.001f,Mathf.Abs(parentScale.y)),1);
            var current=transform.position;
            // Teleports and wrapped battle coordinates must not paint a line across the map.
            if(Vector3.Distance(current,_history[0])>60)
                for(int i=0;i<_history.Length;i++)_history[i]=current;
            else if(_sampleTime>=.016f)
            {
                for(int i=_history.Length-1;i>0;i--)_history[i]=_history[i-1];
                _sampleTime=0;
            }
            _history[0]=current;
            _trail.SetPositions(_history);_trailGlow.SetPositions(_history);
            _trail.startWidth=_size*.12f;_trail.endWidth=0;
            _trailGlow.startWidth=_size*.28f;_trailGlow.endWidth=.005f;
            var head=Color.Lerp(_tint,Color.white,.5f);head.a=.9f;
            var tail=_tint;tail.a=0;
            _trail.startColor=head;_trail.endColor=tail;
            head=_tint;head.a=.24f;_trailGlow.startColor=head;_trailGlow.endColor=tail;
            for(int i=0;i<_ring.Length;i++)
            {
                var angle=i*Mathf.PI*2/(_ring.Length-1)+_age*(_kind==1?.45f:-1.3f);
                var direction=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                if(_kind==1||_kind==5)direction/=Mathf.Abs(direction.x)+Mathf.Abs(direction.y);
                var radius=.52f+Mathf.Exp(-_age*9)*.7f;
                if(_kind==6)radius*=.8f+.3f*Mathf.Cos(angle*4);
                if(_kind==4){direction.x*=1.25f;direction.y*=.45f;}
                if(_kind==5)direction.y*=.65f;
                if(_kind==8)direction.y*=.65f;
                _ring[i]=new Vector3(direction.x*radius*(_kind==2?1.4f:1),direction.y*radius*(_kind==2?.38f:1),0);
            }
            _orbit.SetPositions(_ring);_orbit.startWidth=_orbit.endWidth=.09f;
            head=_tint;head.a=_kind==0?.35f:.8f;_orbit.startColor=_orbit.endColor=head;
            _properties.SetColor("_Color",_tint);_properties.SetFloat("_Kind",_kind);_properties.SetFloat("_Phase",_age);
            _core.SetPropertyBlock(_properties);
            if(_replaceSprite)foreach(var sprite in _original)if(sprite)sprite.enabled=false;
        }
        public void Release()
        {
            if(!_leased)return;
            _leased=false;ActiveCount=Mathf.Max(0,ActiveCount-1);
            _core.enabled=_trail.enabled=_trailGlow.enabled=_orbit.enabled=false;
            for(int i=0;i<_original.Length;i++)if(_original[i])_original[i].enabled=_originalEnabled[i];
        }
        private void OnDisable()=>Release();
        private void OnDestroy()=>Release();
    }
}
