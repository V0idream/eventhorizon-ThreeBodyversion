using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ReUI
{
    /// <summary>
    /// A live, private perspective pass. The menu and the rest of the game have no
    /// shared cameras, layers, lighting, post-processing or input targets with it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ReUIHangarScene : MonoBehaviour
    {
        private const double Period = ReUIHangarDrag.Period;
        private const string SurfaceName = "Orbital panorama";
        private static readonly string[] CoveredBy =
        {
            "SettingsScene", "StarMapScene", "CombatScene", "EhopediaScene", "ExplorationScene",
            "ShipEditorScene", "SkillTreeScene", "ConfigureControlsScene"
        };
        private Canvas _canvas;
        private Transform _menu;
        private RawImage _surface;
        private ReUIHangarDrag _drag;
        private CanvasGroup _menuGroup;
        private bool _unfocused;
        private Camera _camera;
        private CommandBuffer _commands;
        private RenderTexture _rt;
        private Material _sky, _hull, _plume;
        private Mesh _carrier, _serviceDeck;
        private Texture2D _plate, _geodesic, _filaments;
        private RenderTexture _sunDepth;
        private static readonly int WheelAngles=Shader.PropertyToID("_Wheels");
        private bool _fine;
        private Mesh _leadGlow, _wingGlow, _carrierGlow;
        private static readonly int Pulse = Shader.PropertyToID("_Pulse");
        private Mesh _skyQuad, _lead, _wing, _scout;
        private readonly Matrix4x4[] _fleetPose = new Matrix4x4[12];
        private bool _failed, _stopped, _covered, _dirty = true, _still, _mobile, _thrifty;
        private int _width, _height;
        private double _elapsed, _next, _preferencesAt;
        private int _renderCount;
        private bool _quickBattleOpen;

        internal bool CanOrbit => isActiveAndEnabled && !_failed && !_covered && !_stopped &&
            !_unfocused && !_quickBattleOpen && _canvas && _canvas.isActiveAndEnabled &&
            _surface && _surface.isActiveAndEnabled && _menu && _menu.gameObject.activeInHierarchy &&
            (!_menuGroup || (_menuGroup.interactable && _menuGroup.blocksRaycasts));

        internal bool InViewport(Vector2 point, int width, int height)
        {
            var pixels = _canvas.pixelRect;
            return width == Mathf.RoundToInt(pixels.width) && height == Mathf.RoundToInt(pixels.height) &&
                pixels.Contains(point);
        }

        private void InputLayer(bool allow)
        {
            if (_surface && _surface.raycastTarget != allow) _surface.raycastTarget = allow;
            if (!allow && _drag) _drag.Release();
        }

        internal static void KeepQuickBattleBackdrop(Transform menu,bool open)
        {
            var canvas=menu?menu.GetComponentInParent<Canvas>(true):null;
            if(!canvas || !canvas.TryGetComponent<ReUIHangarScene>(out var scene))return;
            scene._quickBattleOpen=open;
            if (open) scene.InputLayer(false);
            scene._dirty=true;
        }

        // The styler runs on refresh as well as scene load. Never duplicate this pass.
        public static void Attach(Canvas canvas)
        {
            if (!canvas || !Application.isPlaying || !ReUIBootstrap.IsEnabled ||
                canvas.gameObject.scene.name != "MainMenuScene" || !canvas.transform.Find("MainMenu")) return;
            if (canvas.TryGetComponent<ReUIHangarScene>(out var previous)) return;
            var stage = canvas.gameObject.AddComponent<ReUIHangarScene>();
            stage._canvas = canvas;
            stage._menu = canvas.transform.Find("MainMenu");
            stage._mobile = Application.isMobilePlatform;
            stage._thrifty = PlayerPrefs.GetInt("graphicQuality",1) < 0;
            stage.CheckCover();
        }

        private void OnEnable()
        {
            _dirty=true;
            SceneManager.sceneLoaded += Loaded;
            SceneManager.sceneUnloaded += Unloaded;
            Application.lowMemory += Trim;
            CheckCover();
        }
        private void OnDisable()
        {
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneUnloaded -= Unloaded;
            Application.lowMemory -= Trim;
            Hide();
        }
        private void Loaded(Scene scene, LoadSceneMode mode) => CheckCover();
        private void Unloaded(Scene scene) => CheckCover();
        private void CheckCover()
        {
            _covered=false;
            for (int i=0;i<CoveredBy.Length;i++)
                if (SceneManager.GetSceneByName(CoveredBy[i]).isLoaded) { _covered=true; break; }
            _dirty=true;
            if (_covered) Hide();
        }
        private void OnApplicationFocus(bool focused)
        {
            _unfocused=!focused;
            if (!focused) InputLayer(false);
        }
        private void OnApplicationPause(bool value)
        {
            _stopped=value;
            _dirty=true;
            if (value) Hide();
        }
        private void Trim()
        {
            _thrifty=true;
            if(_hull)
            {
                _hull.EnableKeyword("ORBIT_LEAN");
                _hull.SetTexture("_Solar",null); _hull.SetTexture("_Yard",null);
            }
            _fine=false;
            Drop(ref _serviceDeck); DropSun(); Drop(ref _plate);
            Hide();
            FreeTarget();
        }
        private void Hide()
        {
            InputLayer(false);
            if (_surface) _surface.enabled=false;
            _dirty=true;
        }
        private void LateUpdate()
        {
            if (_failed || !_canvas) return;
            if (_stopped || _covered || !_canvas.isActiveAndEnabled || !_menu || (!_menu.gameObject.activeInHierarchy && !_quickBattleOpen))
            {
                Hide();
                return;
            }
            try
            {
                var now=Time.unscaledTimeAsDouble;
                if (_dirty || now>=_preferencesAt)
                {
                    if (!ReUIBootstrap.IsEnabled) { Hide(); return; }
                    bool reduce=ReUIHoloControls.ReduceMotion;
                    if (reduce!=_still) { _still=reduce; _dirty=true; }
                    _preferencesAt=now+.25;
                }
                var pixels=_canvas.pixelRect;
                int width=Mathf.RoundToInt(pixels.width),height=Mathf.RoundToInt(pixels.height);
                if (width<8 || height<8) { Hide(); return; }
                if (!_camera) Build();
                if (!_rt || !_rt.IsCreated() || width!=_width || height!=_height)
                    Resize(width,height);
                InputLayer(CanOrbit);
                double dt=Math.Min(Time.unscaledDeltaTime,.1f);
                if (!_still) _elapsed=(_elapsed+dt)%Period; // plume light is independent of drag
                _drag.Advance(dt,_still);
                if (!_dirty && ((_still && !_drag.Pending) || now+.0005<_next)) return;
                var interval=1.0/(_thrifty?18:(_mobile?24:30));
                _next = _dirty || now-_next>interval ? now+interval : _next+interval;
                Draw((float)_drag.Phase);
                _drag.Presented();
                _dirty=false;
            }
            catch(Exception error)
            {
                _failed=true;
                Hide();
                DisposeStage();
                Debug.LogWarning("[Hangar] Original background retained: "+error.Message);
                enabled=false;
            }
        }

        private static Material LoadPass(string id)
        {
            var shader=Resources.Load<Shader>("Materials/ReUIHangar"+id);
            if (!shader || !shader.isSupported) throw new InvalidOperationException("Unavailable pass: "+id);
            return new Material(shader) { name="Orbit • "+id, hideFlags=HideFlags.DontSave };
        }

        private static Texture2D Texture(string resource)
        {
            var tex=Resources.Load<Texture2D>("ReUIOrbital/"+resource);
            if(!tex) throw new InvalidOperationException("Missing texture: "+resource);
            return tex;
        }

        // These are author-time, ship-local coefficients, not per-view paintings.
        // Environment and direct light remain separately switchable for inspection.
        private static byte[] AsterAsset(string name)
        {
            var file=Resources.Load<TextAsset>("ReUIOrbital/"+name);
            if (!file) return null;
            byte[] payload=file.bytes;
            Resources.UnloadAsset(file);
            return payload;
        }
        private static Texture2D AsterMap(string name, int w, int h, TextureFormat format, int bpp, bool mip)
        {
            if (!SystemInfo.SupportsTextureFormat(format) || SystemInfo.maxTextureSize<Mathf.Max(w,h)) return null;
            byte[] data=AsterAsset(name);
            if (data==null || data.Length!=w*h*bpp) return null;
            Texture2D texture=null;
            try
            {
                texture=new Texture2D(w,h,format,mip,true)
                {
                    name="Orbit / "+name, hideFlags=HideFlags.DontSave,
                    filterMode=mip?FilterMode.Trilinear:FilterMode.Point,
                    wrapMode=mip?TextureWrapMode.Repeat:TextureWrapMode.Clamp,
                    anisoLevel=mip?2:0
                };
                texture.SetPixelData(data,0);
                texture.Apply(mip,true);
                return texture;
            }
            catch(Exception)
            {
                Drop(ref texture);
                return null;
            }
        }
        private void DropSun()
        {
            if (_sunDepth) _sunDepth.Release();
            Drop(ref _sunDepth);
        }
        private bool SunTarget()
        {
            int w=_mobile?1024:1536, h=w*3/8;
            if (_sunDepth && _sunDepth.width!=w) DropSun();
            if (_sunDepth && _sunDepth.IsCreated()) return true;
            if (_hull.passCount<2) return false;
            if (SystemInfo.maxTextureSize<w) return false;
            try
            {
                if (!_sunDepth)
                    _sunDepth=new RenderTexture(w,h,16,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear) {
                        name="Orbit / revolving solar depth", hideFlags=HideFlags.DontSave,
                        filterMode=FilterMode.Point, wrapMode=TextureWrapMode.Clamp,
                        useMipMap=false, autoGenerateMips=false, antiAliasing=1
                    };
                if (_sunDepth.Create())
                {
                    _hull.SetTexture("_Solar",_sunDepth);
                    return true;
                }
            }
            catch(Exception) { /* Keep the phase-averaged mobile fallback. */ }
            DropSun();
            return false;
        }
        private byte[] LoadAster()
        {
            var transfer=AsterAsset("AsterLight");
            bool ok=transfer!=null && transfer.Length>=28 && transfer[0]==65 && transfer[1]==83 &&
                transfer[2]==84 && transfer[3]==56 && BitConverter.IsLittleEndian;
            if(ok)
            {
                int n=28;
                for(int j=0;j<6;j++)
                {
                    int count=BitConverter.ToInt32(transfer,4+j*4);
                    if(count<=0 || count>=65536){ok=false;break;}
                    n+=count*8;
                }
                ok&=n==transfer.Length;
            }
            if(!ok) transfer=null;
            if(!_thrifty)
            {
                _plate=AsterMap("AsterPlate",512,512,TextureFormat.RGBA32,4,true);
                // A static sun map would leave a second set of spokes on
                // the hull. Reproject just the hero into a local 16-bit
                // packed depth target when a new panorama frame is due.
                if (_plate && SunTarget())
                    _hull.SetVector("_Transfer",new Vector4(1f,1f,1f,1f));
            }
            _fine= !_thrifty && _plate && _sunDepth;
            if (!_fine) { _hull.EnableKeyword("ORBIT_LEAN"); Drop(ref _plate); DropSun(); }
            if (_plate) _hull.SetTexture("_Yard",_plate);
            _hull.SetTexture("_Deep",_sky.GetTexture("_CinemaSky"));
            _hull.SetVector("_Aster",new Vector4(1f,1f,1f,ok?1f:0f));
            return transfer;
        }

        private static Texture2D Table(string label,int w,int h,Color32[] data,bool flow)
        {
            var texture=new Texture2D(w,h,TextureFormat.RGBA32,flow,true)
            {
                name=label, hideFlags=HideFlags.HideAndDontSave,
                filterMode=flow?FilterMode.Trilinear:FilterMode.Bilinear,
                wrapMode=flow?TextureWrapMode.Repeat:TextureWrapMode.Clamp,anisoLevel=0
            };
            try { texture.SetPixels32(data); texture.Apply(flow,true); return texture; }
            catch { Drop(ref texture); throw; }
        }

        private void Build()
        {
            if (GraphicsSettings.currentRenderPipeline!=null || !SystemInfo.supportsRenderTextures ||
                SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGB32))
                throw new NotSupportedException("No built-in offscreen pass.");
            // Never wait for a worker. A skip, pressure signal, low preset or
            // unfinished input takes the same immediate local path as before.
            var prepared=ReUIHangarBoot.TakeInputs(_thrifty);
            _sky=LoadPass("Sky"); _hull=LoadPass("Hull");
            _sky.SetTexture("_CinemaSky",Texture("CinemaMilkyWay"));
            _geodesic=Table("Lagrange • orbit transfer",384,98,prepared?.Rays ?? ReUIHangarInputs.Meridian(),false);
            _filaments=Table("Lagrange • ion flow",128,256,prepared?.Flow ?? ReUIHangarInputs.Threads(),true);
            _sky.SetTexture("_Meridian",_geodesic);
            _sky.SetTexture("_Threads",_filaments);
            // Independent shared visuals attached to the cached, stationary ship poses.
            _plume=LoadPass("Plume");
            _leadGlow=ReUIHangarMeshes.Jets(true).Bake("Flagship / exhaust");
            _wingGlow=ReUIHangarMeshes.Jets(false).Bake("Escort / exhaust");
            _carrierGlow=ReUIHangarMeshes.CarrierJets().Bake("Tender / exhaust");
            _skyQuad=ReUIHangarMeshes.Sky().Bake("Deep sky");
            var transfer=LoadAster();
            _lead=(prepared?.Lead ?? ReUIHangarMeshes.Flagship(!_thrifty)).Bake("Polar ring flagship",transfer,_thrifty?2:0);
            if(!_thrifty)
                _serviceDeck=(prepared?.Deck ?? ReUIHangarMeshes.Superstructure()).Bake("Shipyard / pressure decks",transfer,1);
            _wing=(prepared?.Guard ?? ReUIHangarMeshes.Escort(false)).Bake("Fleet guard",transfer,3);
            _carrier=(prepared?.Carrier ?? ReUIHangarMeshes.Carrier()).Bake("Lunar heavy transport",transfer,5);
            _scout=(prepared?.Scout ?? ReUIHangarMeshes.Escort(true)).Bake("Distant escort",transfer,4);
            for (int i=0;i<_fleetPose.Length;i++)
            {
                var vessel=ReUIHangarPath.Vessel(i);
                _fleetPose[i]=Matrix4x4.TRS(vessel.Position,Quaternion.Euler(vessel.Orientation),Vector3.one*vessel.Scale);
            }
            // The camera never participates in the automatic stack. Its culling
            // mask is empty. Only the explicit mesh draws below can reach its RT.
            var rig=new GameObject("ReUI Orbit • private camera");
            rig.hideFlags=HideFlags.DontSave;
            _camera=rig.AddComponent<Camera>();
            _camera.enabled=false;
            if (gameObject.scene.isLoaded && gameObject.scene!=rig.scene)
                SceneManager.MoveGameObjectToScene(rig,gameObject.scene);
            _camera.clearFlags=CameraClearFlags.SolidColor;
            _camera.backgroundColor=new Color(.014f,.033f,.067f,1f);
            _camera.cullingMask=0; _camera.useOcclusionCulling=false;
            _camera.allowHDR=false; _camera.allowMSAA=false;
            _camera.depthTextureMode=DepthTextureMode.None;
            _camera.renderingPath=RenderingPath.Forward;
            _camera.nearClipPlane=.75f; _camera.farClipPlane=162f;
            _commands=new CommandBuffer { name="ThreeBody / private menu panorama" };
            _camera.AddCommandBuffer(CameraEvent.BeforeForwardOpaque,_commands);
            var group=new GameObject(SurfaceName,typeof(RectTransform),typeof(CanvasRenderer),typeof(RawImage));
            group.layer=_canvas.gameObject.layer;
            _surface=group.GetComponent<RawImage>();
            _surface.enabled=false; _surface.raycastTarget=false;
            _menuGroup=_menu.GetComponent<CanvasGroup>();
            _drag=group.AddComponent<ReUIHangarDrag>();
            _drag.Bind(this);
            var plane=_surface.rectTransform;
            plane.SetParent(_canvas.transform,false);
            plane.anchorMin=Vector2.zero; plane.anchorMax=Vector2.one;
            plane.offsetMin=plane.offsetMax=Vector2.zero;
            var original=_canvas.transform.Find("BackgroundImage");
            plane.SetSiblingIndex(original ? original.GetSiblingIndex()+1:0);
        }

        private void Resize(int w,int h)
        {
            FreeTarget();
            bool generous=!_mobile || (SystemInfo.systemMemorySize>=5800 && SystemInfo.graphicsShaderLevel>=35);
            int cap=_thrifty?768:_mobile?(generous?1536:1152):2048;
            float scale=Mathf.Min(1f,Mathf.Min(cap,SystemInfo.maxTextureSize)/(float)Mathf.Max(w,h));
            int width=Mathf.Max(8,Mathf.RoundToInt(w*scale)), height=Mathf.Max(8,Mathf.RoundToInt(h*scale));
            // The inboard pass needs a much closer near plane. Retain depth
            // resolution on overlapping armour when memory allows.
            int bits=_mobile && (!generous||_thrifty)?16:24;
            _rt=new RenderTexture(width,height,bits,RenderTextureFormat.ARGB32)
            {
                name="ReUI Orbit • color", hideFlags=HideFlags.DontSave, useMipMap=false,
                autoGenerateMips=false, filterMode=FilterMode.Bilinear, wrapMode=TextureWrapMode.Clamp
            };
            int aa=_thrifty || !generous ? 1:_mobile?2:4;
            if (aa>1)
            {
                var desc=_rt.descriptor;
                desc.msaaSamples=aa;
                aa=Mathf.Max(1,SystemInfo.GetRenderTextureSupportedMSAASampleCount(desc));
            }
            _rt.antiAliasing=aa;
            _camera.allowMSAA=aa>1;
            if (!_rt.Create())
            {
                _rt.antiAliasing=1;
                _camera.allowMSAA=false;
                if (!_rt.Create())
                {
                    _rt.depth=16;
                    if (!_rt.Create()) throw new InvalidOperationException("Target allocation failed.");
                }
            }
            _camera.targetTexture=_rt; _camera.aspect=width/(float)height;
            _width=w; _height=h; _dirty=true;
            _drag.Viewport(w,h);
        }

        private void Draw(float phase)
        {
            var frame=ReUIHangarPath.Sample(phase,_camera.aspect);
            float near=ReUIHangarPath.NearPlane(frame.Eye);
            if(_camera.nearClipPlane!=near) _camera.nearClipPlane=near;
            frame=ReUIHangarPath.WithPitch(frame,_camera.aspect,_drag.Pitch);
            var rotation=Quaternion.LookRotation(frame.Focus-frame.Eye,Vector3.up)
                *Quaternion.AngleAxis(frame.Bank,Vector3.forward);
            _camera.transform.SetPositionAndRotation(frame.Eye,rotation);
            _camera.fieldOfView=frame.Fov;
            float span=135f*Mathf.Tan(frame.Fov*Mathf.Deg2Rad*.5f)*1.012f;
            _hull.SetVector(WheelAngles,ReUIHangarPath.Wheels(phase));
            _commands.Clear();
            if (_fine)
            {
                if (SunTarget())
                {
                    _commands.SetRenderTarget(_sunDepth);
                    _commands.ClearRenderTarget(true,true,Color.clear);
                    _commands.DrawMesh(_lead,_fleetPose[0],_hull,0,1);
                    if(_serviceDeck) _commands.DrawMesh(_serviceDeck,_fleetPose[0],_hull,0,1);
                    _commands.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
                }
                else
                {
                    _fine=false;
                    _hull.EnableKeyword("ORBIT_LEAN");
                    _hull.SetTexture("_Solar",null);
                }
            }
            _commands.DrawMesh(_skyQuad,Matrix4x4.TRS(frame.Eye+rotation*Vector3.forward*135f,rotation,
                new Vector3(span*_camera.aspect,span,1f)),_sky,0,0);
            int count=_thrifty?5:_mobile?9:12;
            for (int i=count-1;i>=0;i--)
            {
                Mesh body=i==0?_lead:(i==4?_carrier:(i<=3?_wing:_scout));
                _commands.DrawMesh(body,_fleetPose[i],_hull,0,0);
                if(i==0 && !_thrifty && _serviceDeck)
                    _commands.DrawMesh(_serviceDeck,_fleetPose[0],_hull,0,0);
            }
            // Closed phase and constant poses: visual engine light only, no thrust.
            float lightPhase=_still?0f:(float)(_elapsed/Period);
            var pulse=new Vector4(.975f,lightPhase,_thrifty ? .81f : 1f,_thrifty ? 0f : 1f);
            _sky.SetVector(Pulse,pulse);
            _plume.SetVector(Pulse,pulse);
            for (int i=count-1;i>=0;i--)
            {
                _commands.DrawMesh(i==0?_leadGlow:(i==4?_carrierGlow:_wingGlow),
                    _fleetPose[i],_plume,0,0);
            }
            _camera.Render();
            if (_surface.texture!=_rt) _surface.texture=_rt;
            _surface.enabled=true;
            InputLayer(CanOrbit);
            _renderCount++;
        }

        private void FreeTarget()
        {
            if(_camera) _camera.targetTexture=null;
            if(_surface) { _surface.enabled=false; _surface.texture=null; }
            if(_rt) { _rt.Release(); Destroy(_rt); _rt=null; }
        }
        private void OnDestroy() => DisposeStage();
        private void DisposeStage()
        {
            FreeTarget();
            if(_commands!=null)
            {
                if(_camera) _camera.RemoveCommandBuffer(CameraEvent.BeforeForwardOpaque,_commands);
                _commands.Release(); _commands=null;
            }
            if(_camera) { Destroy(_camera.gameObject); _camera=null; }
            if(_surface) { Destroy(_surface.gameObject); _surface=null; }
            _drag=null; _menuGroup=null;
            Drop(ref _sky); Drop(ref _hull);
            Drop(ref _geodesic); Drop(ref _filaments);
            Drop(ref _plume); Drop(ref _carrier); Drop(ref _serviceDeck);
            Drop(ref _plate); DropSun();
            Drop(ref _leadGlow); Drop(ref _wingGlow); Drop(ref _carrierGlow);
            Drop(ref _skyQuad); Drop(ref _lead); Drop(ref _wing); Drop(ref _scout);
        }
        private static void Drop<T>(ref T item) where T:UnityEngine.Object
        {
            if(item) Destroy(item);
            item=null;
        }
    }

    // A single, boot-owned, one-use bundle of value data. Kept separate from
    // the scene class so its Shader.PropertyToID initializers cannot run on
    // the worker. No GameObjects, resources, mesh upload, or settings here.
    internal sealed class ReUIHangarInputs
    {
        internal Color32[] Rays, Flow;
        internal ReUIHangarMeshes.Shape Lead, Deck, Guard, Carrier, Scout;
        private volatile bool _cancelled;
        private volatile bool _published;

        internal static ReUIHangarInputs Begin()
        {
#if UNITY_WEBGL || TB_DISABLE_HANGAR_PREWARM
            return null;
#else
            var pending = new ReUIHangarInputs();
            try
            {
                return System.Threading.ThreadPool.QueueUserWorkItem(pending.Prepare) ? pending : null;
            }
            catch (Exception)
            {
                // Thread pools may not be available on all targets.
                return null;
            }
#endif
        }

        internal void Cancel() => _cancelled = true;

        // The volatile publication is the hand-off fence. Never inspect an
        // incomplete bundle; cancelling before a worker runs costs no arrays.
        internal ReUIHangarInputs Take()
        {
            if (_cancelled) return null;
            Cancel();
            return _published ? this : null;
        }

        private void Prepare(object unused)
        {
            try
            {
                if (_cancelled) return;
                Lead = ReUIHangarMeshes.Flagship();
                if (_cancelled) return;
                Deck = ReUIHangarMeshes.Superstructure();
                if (_cancelled) return;
                Guard = ReUIHangarMeshes.Escort(false);
                if (_cancelled) return;
                Carrier = ReUIHangarMeshes.Carrier();
                if (_cancelled) return;
                Scout = ReUIHangarMeshes.Escort(true);
                if (_cancelled) return;
                Rays = Meridian();
                if (_cancelled) return;
                Flow = Threads();
                if (!_cancelled) _published = true;
            }
            catch (Exception)
            {
                // Leave unpublished. The main-thread fallback retains normal
                // error reporting and the original static backdrop on failure.
                Cancel();
            }
        }

        // One optical lookup per live menu, never per frame. Incoming impact
        // b is measured in units of the critical shadow radius. In this unit the
        // Schwarzschild null-ray equation is u'' = u*u/sqrt(3) - u (u=1/r).
        // Store inverse radii for the first two equatorial crossings half an
        // orbit apart. Last row: the outgoing direction of rays escaping to sky.
        // RGBA8, including on GLES: 384x98, no float textures or compute pass.
        private static float Bend(float u) => u*(.57735026919f*u-1f);
        private static void StoreRadius(ref Color32 pixel,float u,bool secondary)
        {
            float fixedPoint=Mathf.Clamp01(u*.80f)*255f;
            byte hi=(byte)fixedPoint;
            byte lo=(byte)((fixedPoint-hi)*255f+.5f);
            if (secondary) { pixel.b=hi; pixel.a=lo; }
            else { pixel.r=hi; pixel.g=lo; }
        }
        internal static Color32[] Meridian()
        {
            const int w=384, n=96;
            const float dt=Mathf.PI/n;
            var pixels=new Color32[w*(n+2)];
            for(int x=0;x<w;x++)
            {
                float s=x*(4f/(w-1))-1f;
                float b=Mathf.Max(.001f,1f+s*Mathf.Abs(s));
                float u=0f, v=1f/b, deflect=0f;
                for(int j=1;j<=5*n;j++)
                {
                    // Fourth-order integration, no ray marches in the fragment.
                    float a=Bend(u), b2=Bend(u+v*(dt*.5f));
                    float c=Bend(u+(v+a*(dt*.5f))*(dt*.5f));
                    float e=Bend(u+(v+b2*(dt*.5f))*dt);
                    float prev=u;
                    u+=dt*(v+dt*((a+b2+c)/6f));
                    v+=dt*(a+2f*b2+2f*c+e)/6f;
                    bool escaped=u<=0f, captured=u>=2.5980762f;
                    if(escaped) deflect=(j-1+prev/(prev-u))*dt-Mathf.PI;
                    if(escaped||captured)
                    {
                        if (captured) for(int k=j;k<=2*n;k++) {
                            if(k<=n) StoreRadius(ref pixels[x+k*w],1.25f,false);
                            if(k>=n) StoreRadius(ref pixels[x+(k-n)*w],1.25f,true);
                        }
                        break;
                    }
                    if (j<=n) StoreRadius(ref pixels[x+j*w],u,false);
                    if (j>=n&&j<=2*n) StoreRadius(ref pixels[x+(j-n)*w],u,true);
                }
                // Split both components across bytes: a single byte makes
                // distant stars stall, then jump as a ray crosses the field.
                StoreRadius(ref pixels[x+(n+1)*w],.625f*(1f+Mathf.Cos(deflect)),false);
                StoreRadius(ref pixels[x+(n+1)*w],.625f*(1f+Mathf.Sin(deflect)),true);
            }
            return pixels;
        }

        // Four band-limited, periodic fields on a cylinder. Longitude wraps,
        // radius varies much faster. Bilinear reads follow individual filaments
        // instead of flickering randomly between frames.
        private static byte Eddy(byte[] field,int x,int y,int sx,int sy,int lane)
        {
            int ix=x>>sx, iy=y>>sy, jx=(ix+1)&((128>>sx)-1), jy=(iy+1)&((256>>sy)-1);
            float fx=(x&((1<<sx)-1))/(float)(1<<sx),fy=(y&((1<<sy)-1))/(float)(1<<sy);
            fx*=fx*(3f-2f*fx); fy*=fy*(3f-2f*fy);
            int row=(lane+iy*128)&32767, next=(lane+jy*128)&32767;
            float a=field[row+ix], b=field[next+ix];
            a+=fx*(field[row+jx]-a); b+=fx*(field[next+jx]-b);
            return (byte)(a+fy*(b-a)+.5f);
        }
        internal static Color32[] Threads()
        {
            var pixels=new Color32[128*256];
            var field=new byte[pixels.Length];
            uint z=0xc1ba77u;
            for(int i=0;i<field.Length;i++)
            {
                z^=z<<13; z^=z>>17; z^=z<<5;
                field[i]=(byte)(z>>24);
            }
            for (int y=0;y<256;y++) for(int x=0;x<128;x++)
            {
                pixels[x+y*128]=new Color32(Eddy(field,x,y,4,4,256),Eddy(field,x,y,3,1,6016),
                                             Eddy(field,x,y,1,0,0),Eddy(field,x,y,5,0,2560));
            }
            return pixels;
        }
    }
}
