using System;
using System.Linq;
using GameDatabase.DataModel;

namespace Domain.Quests
{
    public class QuestBuilder
    {
        public QuestBuilder(
            QuestModel model, 
            int starId, 
            int seed, 
            IQuestBuilderContext context)
        {
            _model = model;
            _starId = starId;
            _seed = seed;
            _context = context;
            _lootCache = new LootCache(context.LootItemFactory, context.Database);
            _enemyCache = new EnemyCache(context.Database);
            _requirementCache = new RequirementCache(_context, _lootCache);
            _parameters = new QuestInfo(_model, _context.StarMapDataProvider.GetStarData(_starId), seed);
        }

        public Quest Build(int activeNodeId = 0)
        {
            var nodeBuilder = new NodeBuilder(_model, _parameters, _enemyCache, _requirementCache, _lootCache, _context.StarMapDataProvider);
            var nodes = nodeBuilder.Build();

            if (nodes.Count == 0)
            {
                UnityEngine.Debug.LogException(new ArgumentException("QuestBuilder: quest has no nodes - " + _model.Id));
                return null;
            }

            // Keep the original 201 graph and every save node, including the six stills.
            // A verified film may enter the very same StartQuest(202) node as page six.
            if (_model.Id.Value == 201 && nodes.TryGetValue(2, out var cover) && cover is TextNode first &&
                nodes.TryGetValue(8, out var next) && next is StartQuestNode &&
                _model.Nodes.Any(item => item is Node_StartQuest edge && edge.Id == 8 &&
                    edge.Quest?.Id.Value == 202 && edge.Transition == 9))
                first.LinkPrologue(next);

            INode activeNode;
            if (!nodes.TryGetValue(activeNodeId, out activeNode))
                activeNode = nodes.MinValue(item => (int)item.Key).Value;

            var quest = new Quest(_model, _starId, _seed);
            quest.Initialize(activeNode);
            return quest;
        }

        private readonly QuestModel _model;
        private readonly QuestInfo _parameters;
        private readonly int _starId;
        private readonly int _seed;
        private readonly IQuestBuilderContext _context;
        private readonly LootCache _lootCache;
        private readonly EnemyCache _enemyCache;
        private readonly RequirementCache _requirementCache;
    }
}
