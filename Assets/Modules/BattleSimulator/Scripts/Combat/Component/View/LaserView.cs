using GameDatabase.Enums;
using GameDatabase.Extensions;
using UnityEngine;

namespace Combat.Component.View
{
    [RequireComponent(typeof(LineRenderer))]
    public class LaserView : BaseView
    {
        [SerializeField] private float _alphaScale = 1.0f;
        [SerializeField] private float _thickness = 1.0f;
        [SerializeField] private float _borderSize = 0.2f;
        [SerializeField] private Color _startColor = Color.white;
        [SerializeField] private Color _endColor = Color.white;
        [SerializeField] private Color _baseColor = Color.white;
        [SerializeField] private ColorMode _colorMode = ColorMode.TakeFromOwner;
        
        public void Initialize(Color baseColor, ColorMode colorMode)
        {
            _baseColor = baseColor;
            _colorMode = colorMode;
            if (_coreRenderer != null && _lineRenderer != null)
                _coreRenderer.sharedMaterial = _lineRenderer.sharedMaterial;
        }

        public override void Dispose()
        {
            if(_lineRenderer)_lineRenderer.enabled=false;
            if(_coreRenderer)_coreRenderer.enabled=false;
            if(_haloRenderer)_haloRenderer.enabled=false;
            if(_impactRenderer)_impactRenderer.enabled=false;
            _phase=0;
        }

        public override void UpdateView(float elapsedTime)
        {
            base.UpdateView(elapsedTime);
            if(!_impactRenderer || !_impactRenderer.enabled)return;
            _phase+=Mathf.Max(0,elapsedTime);
            if (_wakeBlock!=null)
            {
                float cells=Mathf.Clamp(_beamLength/Mathf.Max(6f,_beamWidth*14),1,4);
                _wakeBlock.SetVector(PathId,new Vector4(cells,_quiet?0:Mathf.Repeat(_phase*1.23f,1),_quiet?0:1,0));
                _haloRenderer.SetPropertyBlock(_wakeBlock);
            }
            var radius=Mathf.Clamp(_beamWidth*.45f,.05f,.65f)*(1+.08f*Mathf.Sin(_phase*18));
            for(int i=0;i<_impactPoints.Length;i++)
            {
                var angle=i*Mathf.PI*2/(_impactPoints.Length-1);
                _impactPoints[i]=new Vector3(_beamLength+Mathf.Cos(angle)*radius,Mathf.Sin(angle)*radius,0);
            }
            _impactRenderer.SetPositions(_impactPoints);
        }

        public float BorderSize { get { return _borderSize; } set { _borderSize = value; } }
        public float Thickness { get { return _thickness; } set { _thickness = value; } }

        protected override void OnGameObjectCreated()
        {
            _lineRenderer = GetComponent<LineRenderer>();
            _lineRenderer.positionCount = 4;
            _lineRenderer.enabled = false;

            var core = new GameObject("Native HDR Core");
            core.layer = gameObject.layer;
            core.transform.SetParent(transform, false);
            _coreRenderer = core.AddComponent<LineRenderer>();
            _coreRenderer.useWorldSpace = _lineRenderer.useWorldSpace;
            _coreRenderer.alignment = _lineRenderer.alignment;
            _coreRenderer.textureMode = _lineRenderer.textureMode;
            _coreRenderer.numCapVertices = _lineRenderer.numCapVertices;
            _coreRenderer.numCornerVertices = _lineRenderer.numCornerVertices;
            _coreRenderer.sortingLayerID = _lineRenderer.sortingLayerID;
            _coreRenderer.sortingOrder = _lineRenderer.sortingOrder + 1;
            _coreRenderer.sharedMaterial = _lineRenderer.sharedMaterial;
            _coreRenderer.positionCount = 4;
            _coreRenderer.enabled = false;

            _haloRenderer=CreateAccent("Beam soft corona",-1);
            _haloRenderer.positionCount=4;
            // Reuse the existing outer corona. Core, contact timing, endpoint
            // and the native HDR settings are deliberately not changed.
            if (!_wake)
            {
                var shader=Resources.Load<Shader>("BeamWake");
                if (shader && shader.isSupported) _wake=new Material(shader){name="Beam | moving sheath"};
            }
            if (_wake)
            {
                _haloRenderer.sharedMaterial=_wake;
                _haloRenderer.textureMode=LineTextureMode.Stretch;
                _haloRenderer.numCapVertices=0;
                _wakeBlock=new MaterialPropertyBlock();
            }
            _quiet=Combat.Component.Systems.Devices.FoilLamina.Quiet;
            _impactRenderer=CreateAccent("Beam contact pulse",2);
            _impactRenderer.positionCount=_impactPoints.Length;
        }

        private LineRenderer CreateAccent(string name,int order)
        {
            var host=new GameObject(name);host.layer=gameObject.layer;host.transform.SetParent(transform,false);
            var line=host.AddComponent<LineRenderer>();line.useWorldSpace=false;
            line.sharedMaterial=Ship.Effects.CombatVisualMaterials.Glow;
            line.sortingLayerID=_lineRenderer.sortingLayerID;line.sortingOrder=_lineRenderer.sortingOrder+order;
            line.numCapVertices=3;line.enabled=false;return line;
        }

        protected override void OnGameObjectDestroyed() {}

        protected override void UpdateLife(float life)
        {
            Opacity = 1f - (1f - Life)*(1f - Life);
        }

        protected override void UpdatePosition(Vector2 position) {}
        protected override void UpdateRotation(float rotation) {}

        protected override void UpdateSize(float size)
        {
			var scale = transform.localScale.z;
            UpdateLine(size/scale, _thickness*scale);
        }

        protected override void UpdateColor(Color color)
        {
            if (!_lineRenderer) return;

            color = _colorMode.Apply(_baseColor, color);
            color.a *= _alphaScale;
            _lineRenderer.startColor = color * _startColor;
            _lineRenderer.endColor = color * _endColor;
            SetHdrIntensity(_lineRenderer, 500f);
            if (_coreRenderer != null)
            {
                var core=Color.Lerp(color,Color.white,.72f);core.a=color.a;
                _coreRenderer.startColor = core * _startColor;
                _coreRenderer.endColor = core * _endColor;
                SetHdrIntensity(_coreRenderer, 1200f);
            }
            if(_haloRenderer)
            {
                var halo=color;halo.a*=_wakeBlock==null?.08f:_quiet?.28f:.55f;
                _haloRenderer.startColor=_haloRenderer.endColor=halo;
                var impact=Color.Lerp(color,Color.white,.48f);impact.a=color.a*.72f;
                _impactRenderer.startColor=_impactRenderer.endColor=impact;
            }
        }

        private void UpdateLine(float size, float thikness)
        {
            if (!_lineRenderer) return;

            if (size < 2*_borderSize)
            {
                _lineRenderer.enabled = false;
                if (_coreRenderer != null) _coreRenderer.enabled = false;
                if(_haloRenderer)_haloRenderer.enabled=false;
                if(_impactRenderer)_impactRenderer.enabled=false;
                return;
            }

            _lineRenderer.enabled = true;
            if (_coreRenderer != null) _coreRenderer.enabled = true;
            _beamLength=size;_beamWidth=thikness;
            _lineRenderer.startWidth = thikness;
            _lineRenderer.endWidth = thikness;
            _lineRenderer.SetPosition(0, Vector3.zero);
            _lineRenderer.SetPosition(1, new Vector3(_borderSize,0,0));
            _lineRenderer.SetPosition(2, new Vector3(size - _borderSize,0,0));
            _lineRenderer.SetPosition(3, new Vector3(size, 0, 0));
            if (_coreRenderer != null)
            {
                // A narrow, very bright core inside a broader glow produces
                // genuine HDR contrast without a full-screen bloom/filter.
                var coreThickness = thikness * 0.34f;
                _coreRenderer.startWidth = coreThickness;
                _coreRenderer.endWidth = coreThickness;
                _coreRenderer.SetPosition(0, Vector3.zero);
                _coreRenderer.SetPosition(1, new Vector3(_borderSize, 0, 0));
                _coreRenderer.SetPosition(2, new Vector3(size - _borderSize, 0, 0));
                _coreRenderer.SetPosition(3, new Vector3(size, 0, 0));
            }
            if(_haloRenderer)
            {
                _haloRenderer.enabled=true;_haloRenderer.startWidth=_haloRenderer.endWidth=_wakeBlock==null?thikness*1.25f:Mathf.Min(thikness*(_quiet?1f:1.4f),.95f+size*.009f);
                _haloRenderer.SetPosition(0,Vector3.zero);_haloRenderer.SetPosition(1,new Vector3(_borderSize,0,0));
                _haloRenderer.SetPosition(2,new Vector3(size-_borderSize,0,0));_haloRenderer.SetPosition(3,new Vector3(size,0,0));
                _impactRenderer.enabled=true;_impactRenderer.startWidth=_impactRenderer.endWidth=Mathf.Clamp(thikness*.12f,.025f,.15f);
            }
        }

        private static Material _wake;
        private static readonly int PathId=Shader.PropertyToID("_BeamPath");
        private MaterialPropertyBlock _wakeBlock;
        private bool _quiet;
        private LineRenderer _lineRenderer;
        private LineRenderer _coreRenderer;
        private LineRenderer _haloRenderer,_impactRenderer;
        private readonly Vector3[] _impactPoints=new Vector3[25];
        private float _beamLength,_beamWidth,_phase;

        private static readonly int HdrIntensityId = Shader.PropertyToID("_HdrIntensity");
        private static MaterialPropertyBlock _hdrProperties;

        private static void SetHdrIntensity(Renderer renderer, float targetNits)
        {
            if (renderer == null) return;
            var properties = _hdrProperties ?? (_hdrProperties = new MaterialPropertyBlock());
            renderer.GetPropertyBlock(properties);
            properties.SetFloat(HdrIntensityId, NativeHdrContent.IntensityForNits(targetNits));
            renderer.SetPropertyBlock(properties);
        }
    }
}
