using System;
using Combat.Component.Body;
using UnityEngine;

namespace Combat.Component.Ship
{
    /// <summary>Short, deterministic spawn transit; never used by drones, stations or preview ships.</summary>
    public sealed class ArrivalTransit : IDisposable
    {
        public const float Duration = 1.65f;
        public Vector2 Destination { get; }
        private readonly IShip _ship;
        private readonly Vector2 _start, _direction;
        private readonly bool _colliderWasEnabled;
        private readonly Rigidbody2D _rigid;
        private readonly bool _simulated;
        private readonly ArrivalRift _rift;
        private float _elapsed;
        private bool _disposed;
        public static float Ease(float t) => 1-Mathf.Pow(1-Mathf.Clamp01(t),3);
        private readonly Func<IShip,Vector2,Vector2?> _landing;
        private float _retry;
        public ArrivalTransit(IShip ship, Vector2 start, Vector2 destination) : this(ship, start, destination, null) {}
        public ArrivalTransit(IShip ship, Vector2 start, Vector2 destination, Func<IShip,Vector2,Vector2?> landing)
        {
            _landing=landing;
            _ship=ship; _start=start; Destination=destination;
            _direction=(destination-start).normalized;
            // Fit the cosmetic aperture to the shorter, vertical axis as well.
            // The start, destination, easing and duration never depend on it.
            var distance=Vector2.Distance(start,destination);
            var reach=Mathf.Lerp(12.8f,6.25f,Mathf.Abs(_direction.y));
            var riftDistance=Mathf.Min(distance*.5f,Mathf.Min(Mathf.Clamp(ship.Body.Scale*1.5f,6f,16f),reach));
            _rift=new ArrivalRift(destination-_direction*riftDistance,_direction,ship.Body.Scale,distance,riftDistance);
            _colliderWasEnabled=ship.Collider.Enabled; ship.Collider.Enabled=false;
            if(ship.Body is RigidBodyAdapter adapter)
            {
                _rigid=adapter.GetComponent<Rigidbody2D>(); _simulated=_rigid.simulated; _rigid.simulated=false;
            }
            ship.Body.Move(start); ship.Body.Turn(Mathf.Atan2(_direction.y,_direction.x)*Mathf.Rad2Deg);
        }
        public bool Tick(float dt)
        {
            if(_disposed) return false;
            _elapsed+=Mathf.Max(0,dt);
            var t=Mathf.Clamp01(_elapsed/Duration);
            _rift.Tick(t);
            var position=Vector2.Lerp(_start,Destination,Ease(t));
            _ship.Body.Move(position);
            // Unity physics is suspended; no stale high velocity remains at handoff.
            if(_ship.Body is RigidBodyAdapter body){body.Velocity=Vector2.zero;body.AngularVelocity=0;}
            if(t<1) return true;
            if(_landing!=null)
            {
                if(_elapsed<_retry) return true;
                var clear=_landing(_ship,Destination);
                // A full map is not permission to reactivate inside another hull.
                if(!clear.HasValue) { _retry=_elapsed+.25f; return true; }
                if(clear.Value!=Destination) _ship.Body.Move(clear.Value);
            }
            Dispose();return false;
        }
        public void Dispose()
        {
            if(_disposed) return;_disposed=true;
            _ship.Collider.Enabled=_colliderWasEnabled;
            if(_rigid!=null) _rigid.simulated=_simulated;
            _rift.Dispose();
        }
    }
}
