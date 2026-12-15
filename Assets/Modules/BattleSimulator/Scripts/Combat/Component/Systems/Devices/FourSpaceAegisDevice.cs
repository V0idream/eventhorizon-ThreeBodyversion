using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Combat.Collision;
using Combat.Component.Body;
using Combat.Component.Ship;
using Combat.Component.Ship.Effects;
using Combat.Component.Stats;
using Combat.Component.Unit;
using Combat.Component.Unit.Classification;
using Combat.Scene;
using Combat.Unit;
using GameDatabase.DataModel;
using GameDatabase.Enums;
using UnityEngine;

namespace Combat.Component.Systems.Devices
{
    public sealed class FourSpaceAegisDevice : SystemBase, IDevice
    {
        public const int ComponentId = 1024;
        private readonly IShip _ship;
        private readonly IScene _scene;
        private readonly AegisCharge _charge;
        private readonly float _baseRadius;
        private readonly Color _color;
        private int _requests;
        private volatile bool _disposed;
        private bool _primary;
        private readonly object _gate = new();
        private int _pulse, _seenPulse;
        private Vector2 _pulseOrigin;
        private float _pulseRadius;
        private AegisLight _light;
        private static readonly ConditionalWeakTable<IShip, FourSpaceAegisDevice> Owners = new();

        internal FourSpaceAegisDevice(IShip ship, DeviceStats stats, int keyBinding, IScene scene)
            : base(keyBinding, stats.ControlButtonIcon)
        {
            _ship = ship; _scene = scene;
            DeviceClass = stats.DeviceClass;
            _baseRadius = stats.Range > 0 ? stats.Range : 40f;
            _charge = new AegisCharge(stats.Cooldown > 0 ? stats.Cooldown : 1.3f);
            _color = stats.Color;
            if (!Owners.TryGetValue(ship, out _)) { Owners.Add(ship, this); _primary = true; }
        }

        public DeviceClass DeviceClass { get; }
        public bool ShieldOpen { get { lock (_gate) return _primary && !_disposed && _charge.Open; } }
        public override float Cooldown { get { lock (_gate) return !_primary || _disposed ? 1f : _charge.Cooldown; } }
        public override bool CanBeActivated => _primary && !_disposed && Enabled && Cooldown <= 0f;

        // Touch, keyboard and RTS enter through explicit presses, not held activation.
        public void RequestToggle()
        {
            if (!CanBeActivated || !_ship.IsActive()) return;
            if (Interlocked.CompareExchange(ref _requests, 1, 0) == 1)
                Interlocked.CompareExchange(ref _requests, 2, 1);
        }

        // Native control removal/reset is not an attack and must not release.
        public void Deactivate() { lock (_gate) _charge.Cancel(); Interlocked.Exchange(ref _requests, 0); }

        internal static bool OpenOn(IShip ship) => Owners.TryGetValue(ship, out var device) && device.ShieldOpen;

        internal static bool Capture(IShip ship, IUnit source, ref Impact impact)
        {
            if (!Owners.TryGetValue(ship, out var d) || !d._primary || d._disposed) return false;
            // The active mirror is in front of the phased hull. Charge the
            // actual incoming channels once, before passive immunity applies.
            double amount = Positive(impact.TrueDamage) + Positive(impact.KineticDamage) +
                Positive(impact.EnergyDamage) + Positive(impact.HeatDamage) + Positive(impact.CorrosiveDamage);
            amount += Math.Min(Positive(impact.ShieldDamage), Positive(ship.Stats.Shield.Value));
            var sourceOwner = source.GetOwnerShip();
            var hazardOrEnemy = source == null || (sourceOwner == null && source.Type.Side == UnitSide.Neutral) ||
                (!ReferenceEquals(source, ship) && !ReferenceEquals(sourceOwner, ship) &&
                 CombatRelations.AreEnemies(source.Type, ship.Type) && CombatRelations.AreEnemiesForDisplay(source.Type, ship.Type));
            lock (d._gate)
                if (!d._charge.Absorb(amount, hazardOrEnemy && !impact.DoesNotChargeAegis)) return false;
            impact.RemoveDamage();
            impact.ShieldDamage = 0;
            return true;
        }
        // Two older special attacks directly debit armor rather than using Affect.
        // Only intercept their authored hull loss here; do not rewrite the closed behavior.
        internal static bool CaptureHullLoss(IShip ship, IUnit source, float amount)
        {
            var legacy = new Impact { TrueDamage = amount };
            return Capture(ship, source, ref legacy);
        }

        private static double Positive(float f) => f > 0f && !float.IsInfinity(f) ? f : 0d;

        protected override void OnUpdatePhysics(float elapsedTime)
        {
            if (!_primary || _disposed) return;
            var pressed = Interlocked.Exchange(ref _requests, 0);
            double damage = 0;
            lock (_gate)
            {
                _charge.Tick(elapsedTime);
                if (!Enabled || !_ship.IsActive()) { _charge.Cancel(); return; }
                while (pressed-- > 0)
                    if (_charge.Toggle(out var discharge)) damage += discharge;
            }
            if (damage > 0) Release(damage); 
        }

        private void Release(double damage)
        {
            var position = _ship.Body.WorldPosition();
            var radius = _baseRadius + Mathf.Max(0f, _ship.Body.WorldScale() * .5f);
            var inRange = new HashSet<IShip>();
            lock (_scene.Ships.LockObject)
                foreach (var other in _scene.Ships.Items)
                    if (Eligible(other, position, radius)) inRange.Add(other);
            var value = AegisCharge.Share(damage, inRange.Count);
            var dimension = ShipStats.IsFourDimensionalUnit(_ship);
            foreach (var target in inRange)
            {
                if (!Eligible(target, position, radius)) continue;
                target.Affect(new Impact
                {
                    TrueDamage = dimension ? value : 0f, EnergyDamage = dimension ? 0f : value,
                    DoesNotChargeAegis = true,
                }, _ship);
            }
            lock (_gate)
            {
                _pulseOrigin = position;
                _pulseRadius = radius;
                ++_pulse;
            }
        }

        private bool Eligible(IShip other, Vector2 position, float radius)
        {
            if (other == null || ReferenceEquals(other, _ship) || !other.IsActive() ||
                other.Type.Side is UnitSide.Neutral or UnitSide.Undefined || !CombatRelations.AreEnemies(_ship.Type, other.Type) ||
                !CombatRelations.AreEnemiesForDisplay(_ship.Type, other.Type))
                return false;
            var reach = radius + Mathf.Max(0f, other.Body.WorldScale() * .5f);
            return (other.Body.WorldPosition() - position).sqrMagnitude <= reach * reach;
        }

        internal bool LightAlive => _primary && !_disposed && Enabled && _ship.IsActive();

        protected override void OnUpdateView(float elapsedTime)
        {
            if (!_primary || _disposed) return;
            bool open;
            double stored;
            int pulse;
            Vector2 origin;
            float reach;
            lock (_gate)
            {
                open = _charge.Open;
                stored = _charge.Stored;
                pulse = _pulse;
                origin = _pulseOrigin;
                reach = _pulseRadius;
            }
            bool fire = pulse != _seenPulse;
            _seenPulse = pulse;
            if (!open && !fire && (_light == null || !_light.Visible)) return;
            if (!LightAlive) return;
            if (_light == null)
            {
                _light = new GameObject("Fourspace aegis · light").AddComponent<AegisLight>();
                _light.Init(this, _color);
            }
            var center = open ? _ship.Body.WorldPosition() : origin;
            _light.Draw(open, stored, fire, BattlefieldGeometry.NearestEquivalent(_scene.ViewPoint, center),
                Mathf.Max(.6f, _ship.Body.WorldScale() * .58f), reach, elapsedTime);
        }

        protected override void OnDispose()
        {
            _disposed = true;
            Deactivate();
            if (_primary && Owners.TryGetValue(_ship, out var existing) && ReferenceEquals(existing, this))
                Owners.Remove(_ship);
        }
    }

    // One non-additive surface per active device. The visual is a read-only
    // consumer of the actual reservoir and release serial, never a hit detector.
    internal sealed class AegisLight : MonoBehaviour
    {
        private const int Capacity = 300;
        private const float WaveDuration = .52f;
        private static readonly Color Ink = new Color(.039f,.058f,.149f);
        private static readonly Color Ice = new Color(.31f,.902f,1f);
        private static readonly Color Glass = new Color(.92f,.97f,1f);
        private static readonly Vector2 Sixth = new Vector2(.5f,.8660254f);
        private readonly List<Vector3> _v = new List<Vector3>(Capacity*4);
        private readonly List<Color32> _c = new List<Color32>(Capacity*4);
        private readonly List<int> _t = new List<int>(Capacity*6);
        private FourSpaceAegisDevice _owner;
        private MeshRenderer _renderer;
        private Mesh _mesh;
        private Color _tint;
        private bool _quiet, _open;
        private double _last;
        private float _wave = 1f, _arrival, _surge, _hold, _radius;
        internal bool Visible => _renderer != null && _renderer.enabled;

        internal void Init(FourSpaceAegisDevice owner, Color tint)
        {
            _owner = owner;
            _tint = tint;
            _mesh = new Mesh { name = "4D | Mirror facets" };
            _mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = CombatVisualMaterials.Line;
            _renderer.sortingOrder = 43;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.enabled = false;
        }

        internal void Draw(bool open, double stored, bool fire, Vector2 center, float radius, float reach, float dt)
        {
            if (!(radius > 0f && radius < 10000f) || !(Mathf.Abs(center.x)<1e7f && Mathf.Abs(center.y)<1e7f))
            {
                _renderer.enabled = _open = false;
                _wave = 1f;
                return;
            }
            if (!(dt >= 0f && dt < float.PositiveInfinity)) dt = 0f;
            if ((open && !_open) || fire)
                _quiet = PlayerPrefs.GetInt("ReUI.HoloReduceMotion",0)!=0 ||
                    PlayerPrefs.GetInt("graphicQuality",1)<0 || Application.platform==RuntimePlatform.WebGLPlayer;
            transform.position = new Vector3(center.x,center.y,0f);
            if (open)
            {
                _wave = 1f;
                if (!_open) { _arrival = _surge = _hold = 0f; _last = 0d; }
                // Uncapped charge: hollow/faceted is a binary signal, not a
                // fictional percent meter. Dense volleys blend to one swell.
                bool fresh = stored > _last;
                bool steady = _quiet || (_arrival>=1f && _surge<=0f && _hold<=0f);
                if (_open && _radius==radius && steady && Visible &&
                    (_last==stored || (_quiet && _last>0d && stored>0d))) return;
                _open = true; _last = stored; _radius = radius;
                if (fresh) _hold = .105f;
                _surge = Mathf.MoveTowards(_surge, _hold>0f ? 1f : 0f, dt*(_hold>0f ? 8f : 3f));
                _hold = Mathf.Max(0f, _hold-dt);
                _arrival = _quiet ? 1f : Mathf.Min(1f,_arrival+dt/.28f);
                Begin();
                Mantle(radius,stored>0d,Ease(_arrival),_quiet ? 0f : Ease(_surge));
                Commit(2f*radius);
            }
            else
            {
                _open = false;
                _wave = fire ? 0f : Mathf.Min(1f,_wave+dt/WaveDuration);
                if (_wave >= 1f || !(reach > 0f && reach < 10000f))
                {
                    _renderer.enabled = false;
                    return;
                }
                Begin();
                // This marks emission, not a guarantee that anything was hit.
                Release(Mathf.Min(radius,reach),reach,_wave);
                Commit(reach*1.2f);
            }
        }

        private void Begin() { _v.Clear(); _c.Clear(); _t.Clear(); }
        private void Commit(float extent)
        {
            _renderer.enabled = _v.Count != 0;
            if (!_renderer.enabled) return;
            _mesh.Clear(false);
            _mesh.SetVertices(_v);
            _mesh.SetColors(_c);
            _mesh.SetTriangles(_t,0,false);
            _mesh.bounds = new Bounds(Vector3.zero,new Vector3(2f*extent,2f*extent,4f));
        }

        private static float Ease(float x) { x=Mathf.Clamp01(x); return x*x*(3f-2f*x); }
        private static Vector2 Turn(Vector2 a,Vector2 b) => new Vector2(a.x*b.x-a.y*b.y,a.x*b.y+a.y*b.x);
        private static Vector2 Polar(float degrees)
        {
            float a=degrees*Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(a),Mathf.Sin(a));
        }

        // a,d are the inner edge; b,c are the outer edge.
        private void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d, Color color,float lo,float hi)
        {
            if (Mathf.Max(lo,hi)<.004f || _v.Count>=Capacity*4) return;
            int k=_v.Count;
            _v.Add(a); _v.Add(b); _v.Add(c); _v.Add(d);
            color.a=lo; Color32 x=color;
            color.a=hi; Color32 y=color;
            _c.Add(x); _c.Add(y); _c.Add(y); _c.Add(x);
            _t.Add(k); _t.Add(k+1); _t.Add(k+2);
            _t.Add(k); _t.Add(k+2); _t.Add(k+3);
        }

        private void Arc(Vector2 axis,float half,int steps,float inner,float outer,Color color,float lo,float hi)
        {
            var u=Turn(axis,Polar(-half));
            var rotation=Polar(2f*half/steps);
            for(int i=0;i<steps;++i)
            {
                var v=Turn(u,rotation);
                Quad(u*inner,u*outer,v*outer,v*inner,color,lo,hi);
                u=v;
            }
        }

        private void Mantle(float r,bool charged,float settle,float surge)
        {
            float w=Mathf.Min(.075f*r,Mathf.Clamp(.036f*r,.135f,.44f));
            var axis=Vector2.up;
            float lift=(1f-settle)*1.22f;
            float k=.70f+.30f*settle;
            for (int i=0;i<6;++i)
            {
                var side=new Vector2(-axis.y,axis.x);
                float rail=r+(2.10f+lift+.52f*surge)*w;
                Color hue=charged ? Ice : _tint;
                // The inside of the field is transparent, including on small ships.
                Arc(axis,30f,8,r-.52f*w,r+1.4f*w,Ink,.35f*k,.84f*k);
                Arc(axis,30f,8,r,r+.69f*w,_tint,.92f*k,.78f*k);
                Arc(axis,24f,7,r+.69f*w,rail+1.36f*w,hue,(.21f+.14f*surge)*k,0f);
                Arc(axis,19f,5,rail,rail+.40f*w,hue,.88f*k,.74f*k);
                if(charged) Arc(axis,12f+4f*surge,4,r+.12f*w,r+.79f*w,Glass,.86f,.76f);
                var p=axis*(rail+.17f*w);
                var x=side*(1.68f*w); var y=axis*(1.78f*w);
                Quad(p-x,p+y,p+x,p-y,Ink,.94f,.94f);
                Quad(p-x*.87f,p+y*.87f,p+x*.87f,p-y*.87f,hue,.93f*k,.95f*k);
                Quad(p-x*.58f,p+y*.58f,p+x*.58f,p-y*.58f,charged ? Glass : Ink,.98f,.98f);
                if (charged)
                {
                    var crown=p+axis*(2.38f*w);
                    Quad(crown+y*.17f,crown-x*.92f,crown+y*.57f,crown+x*.92f,Ice,.47f,.84f);
                }
                axis=Turn(axis,Sixth);
            }
        }

        private void Release(float start,float reach,float age)
        {
            float fraction=_quiet ? 1f : 1f-Mathf.Pow(1f-Mathf.Clamp01(age/.80f),2f);
            float r=Mathf.Lerp(start,reach,fraction);
            float w=Mathf.Min(.072f*r,Mathf.Clamp(.022f*r,.14f,.67f));
            float fade=(1f-Ease((age-.51f)/.49f))*(_quiet ? .64f : 1f);
            var axis=Vector2.up;
            for(int i=0;i<6;++i)
            {
                Arc(axis,28f,12,r-3.6f*w,r,Ice,0f,.34f*fade);
                Arc(axis,28f,12,r-.86f*w,r,_tint,.87f*fade,.70f*fade);
                Arc(axis,12f,5,r-.68f*w,r,Glass,.92f*fade,.79f*fade);
                var side=new Vector2(-axis.y,axis.x);
                float length=_quiet ? 2.6f*w : Mathf.Min(.26f*r,5.2f*w+(1f-fraction)*r*.21f);
                if (!_quiet)
                {
                    // A narrow tail remains behind each facet; it never
                    // touches the ship centre or extends beyond the release.
                    var tail=axis*(r-length);
                    var head=axis*(r-1.38f*w);
                    Quad(tail-side*.32f*w,head-side*1.18f*w,head+side*1.18f*w,
                        tail+side*.32f*w,Ice,0f,.47f*fade);
                }
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var tip=axis*r;
                    var end=tip-axis*Mathf.Min(length,3.72f*w)+side*(3.10f*w*sign);
                    Quad(end,tip,tip-axis*(1.38f*w),end-axis*(.52f*w),Ice,.32f*fade,.97f*fade);
                }
                axis=Turn(axis,Sixth);
            }
        }

        private void LateUpdate()
        {
            if (_owner!=null && _owner.LightAlive) return;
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
