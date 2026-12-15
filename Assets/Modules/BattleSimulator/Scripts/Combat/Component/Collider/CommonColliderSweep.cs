using System.Collections.Generic;
using Combat.Component.Body;
using Combat.Component.Unit;
using Combat.Unit;
using UnityEngine;

namespace Combat.Component.Collider
{
    public partial class CommonCollider
    {
        public float SweepRadius { get; private set; }
        private Vector2 _sweepPosition;
        private IUnit _sweepSource;
        private readonly HashSet<IUnit> _sweptUnits = new();
        private readonly List<RaycastHit2D> _sweepHits = new();

        public void ConfigureSweptHits(float radius)
        {
            SweepRadius = Mathf.Max(0, radius);
            _sweepPosition = Unit.Body.WorldPosition();
            _sweepSource = Source;
            _sweptUnits.Clear();
        }

        private void ResetSweptHits()
        {
            SweepRadius = 0; _sweptUnits.Clear(); _sweepHits.Clear(); _sweepSource = null;
        }

        private void UpdateSweptHits(float elapsed)
        {
            if (SweepRadius <= 0 || !Enabled || !Unit.IsActive() || _collisionManager == null) return;
            var end = Unit.Body.WorldPosition();
            var start = _sweepPosition;
            _sweepPosition = end;
            if (_sweepSource != Source) { _sweptUnits.Clear(); _sweepSource = Source; }
            var delta = end - start;
            var length = delta.magnitude;
            // A map wrap/teleport is not a shot across the intervening map.
            if (length > Unit.Body.Velocity.magnitude * Mathf.Max(elapsed, .02f) * 2 + 4) return;
            if (length < .0001f) return;
            var filter = new ContactFilter2D();
            filter.SetLayerMask(Unit.Type.CollisionMask); filter.useTriggers = true;
            _sweepHits.Clear();
            Physics2D.CircleCast(start, SweepRadius, delta / length, filter, _sweepHits, length);
            _sweepHits.Sort((a, b) => a.distance.CompareTo(b.distance));
            foreach (var hit in _sweepHits)
            {
                if (!Unit.IsActive()) break;
                var other = hit.collider.GetComponent<ICollider>() ?? hit.collider.GetComponentInParent<ICollider>();
                if (!IsValidCollider(other) || !other.Unit.IsActive() || other.Unit == Unit) continue;
                if (Combat.Collision.Behaviour.BulletCollisionBehaviour.Crosses(Unit, other.Unit, hit.point, delta) || !_sweptUnits.Add(other.Unit)) continue;
                ActiveTrigger = LastCollision = other.Unit;
                LastContactPoint = hit.point;
                var incomingVelocity = Unit.Body.Velocity;
                _collisionManager.OnCollision(Unit, other.Unit,
                    Combat.Collision.Manager.CollisionData.FromObjects(Unit, other.Unit, hit.point, true, elapsed));
                // A reflecting shield ends this segment. Contacts beyond it
                // belong to the old trajectory and must not receive damage.
                if (Source != _sweepSource || Vector2.Dot(incomingVelocity, Unit.Body.Velocity) < 0) break;
            }
        }
    }
}
