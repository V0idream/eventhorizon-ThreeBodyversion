using System.Collections.Generic;
using Combat.Collision.Manager;
using Combat.Component.Unit;
using Combat.Component.Systems.Weapons;
using Combat.Component.Unit.Classification;

using Combat.Component.Body;
using Combat.Component.Bullet;
using Combat.Component.Ship;
using Combat.Component.Stats;
using Combat.Component.Systems.Devices;
using Combat.Component.View;
using Combat.Scene;
using Combat.Unit;
using UnityEngine;
namespace Combat.Collision.Behaviour
{
    public class BulletCollisionBehaviour : ICollisionBehaviour
    {
        // A physical contact must be filtered before assigning collider state,
        // not just before subtracting hull. On-collision triggers can spend a
        // round even when their damage is zero.
        internal bool Conventional { get; set; }
        private IShip _firstCrossing;
        private List<IShip> _moreCrossings;

        internal static bool Crosses(IUnit a, IUnit b, Vector2? point = null, Vector2? direction = null)
        {
            if (b is IShip target)
                return Skip(a, target, point, direction);
            return a is IShip hull && Skip(b, hull, point, direction);
        }

        private static bool Skip(IUnit carrier, IShip target, Vector2? point, Vector2? direction)
        {
            if (carrier?.CollisionBehaviour is not BulletCollisionBehaviour hit || !hit.Conventional ||
                !ShipStats.IsFourDimensionalUnit(target) || FourSpaceAegisDevice.OpenOn(target) ||
                ShipStats.IsFourDimensionalUnit(carrier))
                return false;

            // Volume effects keep their own lives. No extra entity, fabricated
            // hit or repeated flashes while a beam stays on the same hull.
            if (carrier is IBullet && target.View is ShipView view && target.Body != null &&
                carrier.Body != null && carrier.IsActive() && target.IsActive() &&
                (carrier.Type.CanHitAllies || CombatRelations.AreEnemies(carrier.Type, target.Type)) &&
                hit.FirstCrossing(target))
            {
                var frame = target.Body;
                var origin = frame.WorldPosition();
                var contact = point ?? carrier.Body.WorldPosition();
                var axis = direction ?? carrier.Body.WorldVelocity();
                if (axis.sqrMagnitude < .000001f) return true;
                var offset = BattlefieldGeometry.Delta(origin, contact) / Mathf.Max(.001f, frame.WorldScale());
                float angle = -frame.WorldRotation();
                view.SignalFourSpaceTransit(RotationHelpers.Transform(offset, angle), RotationHelpers.Transform(axis, angle));
            }
            return true;
        }

        private bool FirstCrossing(IShip ship)
        {
            if (ReferenceEquals(ship, _firstCrossing)) return false;
            if (_firstCrossing == null) { _firstCrossing = ship; return true; }
            if (_moreCrossings == null) _moreCrossings = new List<IShip>(2);
            for (int i = 0; i < _moreCrossings.Count; ++i)
                if (ReferenceEquals(ship, _moreCrossings[i])) return false;
            _moreCrossings.Add(ship);
            return true;
        }

        public int DefenseAmmo { get; set; }

        public void Process(IUnit self, IUnit target, CollisionData collisionData, ref Impact selfImpact, ref Impact targetImpact)
        {
            // Also gate collision actions: incidental overlaps must not apply
            // stasis, damage or self-destruction to a passing ship or friendly.
            if (DefenseAmmo != 0)
            {
                var guard = self.Type.Owner;
                if (!InterceptionTargetCoordinator.Eligible(guard, target, DefenseAmmo == 913 || DefenseAmmo == 943) ||
                    !InterceptionTargetCoordinator.ThreatensProtectedShip(guard, target, out _)) return;
                // Energy bolts have no HP pool. Partition cancels only the bolt;
                // missiles still resolve damage against their own durability.
                if (DefenseAmmo == 943 && target.Type.Class == UnitClass.EnergyBolt)
                    targetImpact.Effects |= CollisionEffect.Destroy;
            }
            var count = _actions.Count;
            for (var i = 0; i < count; ++i)
            {
                var action = _actions[i];
                action.Invoke(self, target, collisionData, ref selfImpact, ref targetImpact);
            }
        }

        public void Dispose()
        {
            foreach (var action in _actions)
                action.Dispose();
        }

        public void AddAction(ICollisionAction action)
        {
            _actions.Add(action);
        }

        private readonly List<ICollisionAction> _actions = new List<ICollisionAction>();
    }
}
