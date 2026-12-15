namespace Combat.Ai.BehaviorTree.Nodes
{
	public class IsNotPlayerControlled : INode
	{
        private float _cooldown;

        public IsNotPlayerControlled(float cooldown)
        {
            _cooldown = cooldown;
        }

		public NodeState Evaluate(Context context)
		{
            bool pilot = context.TimeSinceLastPlayerInput > _cooldown;
            Combat.Component.Ship.Effects.RadarStatus.Pilot(context.Ship, pilot);
            return pilot ? NodeState.Success : NodeState.Failure;
		}
	}
}
