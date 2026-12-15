using Combat.Collision.Manager;
using Combat.Component.Ship;
using Combat.Component.Ship.Effects;
using Combat.Component.Unit;

namespace Combat.Collision.Behaviour.Action
{
    public sealed class FactionTacticalAction : ICollisionAction
    {
        private readonly IShip _owner;
        private readonly int _ammunition;
        private readonly float _power;
        private bool _used;
        public FactionTacticalAction(IShip owner, int ammunition, float power)
        { _owner = owner; _ammunition = ammunition; _power = power; }
        public void Invoke(IUnit self, IUnit target, CollisionData collisionData, ref Impact selfImpact, ref Impact targetImpact)
        {
            if (_used || !collisionData.IsNew || target is not IShip ship) return;
            _used = true;
            FactionTacticalEffect.Apply(_owner, ship, _ammunition, _power);
        }
        public void Dispose() { }
    }
}
