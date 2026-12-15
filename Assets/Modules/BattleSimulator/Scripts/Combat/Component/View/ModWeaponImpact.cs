using System.Collections.Generic;
using Combat.Collision;
using Combat.Component.Body;
using Combat.Component.Bullet;
using Combat.Component.Bullet.Action;
using Combat.Component.Ship.Effects;
using UnityEngine;

namespace Combat.Component.View
{
    public sealed class ModWeaponImpactAction : IAction
    {
        private readonly IBullet _bullet;private readonly int _id;private float _last=-100;
        public ModWeaponImpactAction(IBullet bullet,int id){_bullet=bullet;_id=id;}
        public ConditionType Condition=>ConditionType.OnCollide;
        public CollisionEffect Invoke()
        {
            if(Time.time-_last>.12f)
            {
                _last=Time.time;
                ModWeaponImpact.Play(_bullet.Body.WorldPosition(),_id,Mathf.Clamp(_bullet.Body.WorldScale(),1,4));
            }
            return CollisionEffect.None;
        }
        public void Dispose(){}
    }

    /// <summary>Bounded pool of short impact accents; contains no collision or damage code.</summary>
    public sealed class ModWeaponImpact : MonoBehaviour
    {
        private static readonly Stack<ModWeaponImpact> Pool=new Stack<ModWeaponImpact>();
        public static int ActiveCount{get;private set;}
        private LineRenderer _ring;
        private Mesh _spray;
        private bool _quiet;
        private const int Count=13;
        private readonly Vector3[] _points=new Vector3[Count*6];
        private readonly Color32[] _colors=new Color32[Count*6];
        private readonly Vector2[] _dirs=new Vector2[Count];
        private readonly float[] _speed=new float[Count];
        private MeshRenderer _flash;
        private MaterialPropertyBlock _properties;
        private readonly Vector3[] _circle=new Vector3[49];
        private float _age,_size;private Color _color;private bool _alive;
        public static ModWeaponImpact Play(Vector2 position,int id,float size)
        {
            if(ActiveCount>=32)return null;
            ModWeaponImpact effect=null;
            while(Pool.Count>0 && effect==null)effect=Pool.Pop();
            if(effect==null)effect=new GameObject("Mod weapon impact").AddComponent<ModWeaponImpact>();
            effect.gameObject.SetActive(true);effect.transform.position=position;
            effect.Begin(id,size);return effect;
        }
        private void Begin(int id,float size)
        {
            if(_flash==null)
            {
                gameObject.AddComponent<MeshFilter>().sharedMesh=ModProjectileVisual.Quad;
                _flash=gameObject.AddComponent<MeshRenderer>();_flash.sharedMaterial=CombatVisualMaterials.Energy;_flash.sortingOrder=49;
                _ring=Line("Shock front",49);CreateSpray();
                _ring.positionCount=_circle.Length;
                _properties=new MaterialPropertyBlock();
            }
            _quiet=Combat.Component.Systems.Devices.FoilLamina.Quiet;
            // A stable event phase; never advance the game's Random stream.
            float angle=Mathf.Repeat(id*.42f+transform.position.x*.79f+transform.position.y*.36f,6.2831853f);
            for(int i=0;i<Count;i++) {
                angle+=2.39996323f;
                _dirs[i]=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                _speed[i]=.73f+.79f*Mathf.Repeat(i*.427f+id*.071f,1);
            }
            _age=0;_size=Mathf.Clamp(size,1,4);_color=ModProjectileVisual.Tint(id);_alive=true;ActiveCount++;
            Advance(0);
        }
        private LineRenderer Line(string label,int order)
        {
            var host=new GameObject(label);host.transform.SetParent(transform,false);
            var line=host.AddComponent<LineRenderer>();line.useWorldSpace=false;line.sortingOrder=order;
            line.sharedMaterial=CombatVisualMaterials.Glow;return line;
        }
        private void Update()=>Advance(Time.deltaTime);
        public void Advance(float elapsed)
        {
            if(!_alive)return;
            _age+=Mathf.Max(0,elapsed);float t=Mathf.Clamp01(_age/.55f);
            if(t>=1){Recycle();return;}
            var radius=.2f+Mathf.Sqrt(t)*2.6f;
            transform.localScale=Vector3.one*_size;
            for(int i=0;i<_circle.Length;i++){var a=i*Mathf.PI*2/(_circle.Length-1);_circle[i]=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*radius;}
            _ring.SetPositions(_circle);
            _ring.startWidth=_ring.endWidth=.16f*(1-t);
            var color=_color;color.a=(1-t)*(1-t);
            _ring.startColor=_ring.endColor=color;
            DrawSpray(t,radius,color);
            color.a*=Mathf.Exp(-t*5);_properties.SetColor("_Color",color);_flash.SetPropertyBlock(_properties);
        }
        private void CreateSpray()
        {
            var h=new GameObject("Impact | tapered splinters");
            h.layer=gameObject.layer;
            h.transform.SetParent(transform,false);
            var r=h.AddComponent<MeshRenderer>();
            r.sortingOrder=50;r.sharedMaterial=CombatVisualMaterials.Glow;
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows=false;r.lightProbeUsage=UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage=UnityEngine.Rendering.ReflectionProbeUsage.Off;
            _spray=new Mesh{name="Impact | pooled glints"};_spray.MarkDynamic();
            var uv=new Vector2[Count*6];
            var tri=new int[Count*12];
            for(int i=0,k=0;i<Count;i++)
            {
                int n=i*6;
                for(int j=0;j<6;j++)uv[n+j]=new Vector2((j/2)*.5f,j%2);
                for(int row=n;row<n+4;row+=2) {
                    tri[k++]=row;tri[k++]=row+1;tri[k++]=row+2;
                    tri[k++]=row+1;tri[k++]=row+3;tri[k++]=row+2;
                }
            }
            _spray.vertices=_points;_spray.uv=uv;_spray.triangles=tri;
            _spray.bounds=new Bounds(Vector3.zero,new Vector3(12,12,1));
            h.AddComponent<MeshFilter>().sharedMesh=_spray;
        }
        private void DrawSpray(float t,float radius,Color color)
        {
            int count=_quiet?5:Count;
            float eventScale=_quiet?.65f:1;
            for(int i=0;i<Count;i++)
            {
                int n=i*6;
                if (i>=count) {
                    for(int k=n;k<n+6;k++){_points[k]=Vector3.zero;_colors[k]=default;}
                    continue;
                }
                Vector2 d=_dirs[i], normal=new Vector2(-d.y,d.x);
                float offset=_speed[i];
                float travel=eventScale*(.20f+(radius-.20f)*offset);
                float body=(.43f+.41f*(1-t))*offset*eventScale;
                float width=(.074f-.05f*t)*eventScale;
                Vector2 corner=d*travel;
                Vector2 start=d*Mathf.Max(.07f,travel-body);
                Vector2 end=d*(travel+.14f*offset);
                _points[n]=start-normal*(width*.46f);_points[n+1]=start+normal*(width*.46f);
                _points[n+2]=corner-normal*width;_points[n+3]=corner+normal*width;
                _points[n+4]=_points[n+5]=end;
                var spark=Color.Lerp(color,Color.white,.58f);
                spark.a=Mathf.Min(.91f,Mathf.Sqrt(color.a)*offset*eventScale*.84f);
                Color tail=color;tail.a=0;
                _colors[n]=_colors[n+1]=_colors[n+4]=_colors[n+5]=tail;
                _colors[n+2]=_colors[n+3]=spark;
            }
            _spray.vertices=_points;
            _spray.colors32=_colors;
        }
        private void Recycle()
        {
            _alive=false;ActiveCount=Mathf.Max(0,ActiveCount-1);gameObject.SetActive(false);
            if(Pool.Count<32)Pool.Push(this);else Destroy(gameObject);
        }
        private void OnDestroy(){if(_spray)Destroy(_spray);if(_alive)ActiveCount=Mathf.Max(0,ActiveCount-1);}
    }
}
