using System.Linq;
using GameDatabase.Enums;

namespace Domain.Quests
{
    public class RemoveItemNode : ActionNode
    {
        public RemoveItemNode(int id, ILoot loot)
            : base(id, NodeType.RemoveItem)
        {
            _loot = loot;
        }

        internal INode UnavailableNode { get; set; }

        protected override void InvokeAction(IQuestActionProcessor processor)
        {
            // The confirmation dialog may outlive the inventory check (including
            // a save/reload). A failed handover must not reach its reputation node.
            if (UnavailableNode != null &&
                (_loot == null || !_loot.Items.Any(item => item.Quantity > 0) || !_loot.CanBeRemoved))
            {
                TargetNode = UnavailableNode;
                return;
            }

            _loot.Remove();
        }

        private readonly ILoot _loot;
    }
}
