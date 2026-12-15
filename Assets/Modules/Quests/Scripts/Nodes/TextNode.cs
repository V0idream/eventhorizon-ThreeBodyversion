using System.Collections.Generic;
using System.Linq;
using System;
using GameDatabase.Enums;
using GameDatabase.Model;
using Services.Localization;

namespace Domain.Quests
{
    public class TextNode : INode
    {
        public TextNode(int id, string message, string characterName, SpriteId characterAvatar, QuestEnemyData enemyData, ILoot loot, RequiredViewMode requiredView)
        {
            _id = id;
            _message = message;
            _characterName = characterName;
            _characterAvatar = characterAvatar;
            _enemyData = enemyData;
            _loot = loot;
            _requiredView = requiredView;
        }

        public int Id { get { return _id; } }
        public NodeType Type { get { return NodeType.ShowDialog; } }

        public string GetRequirementsText(ILocalization localization)
        {
//#if UNITY_EDITOR
//            text.AppendLine(GetType().Name + " - " + _id);
//#endif

            return string.Join("\n", _transitionList.Select(item => 
                item.Requirements.GetDescription(localization)).Where(item => !string.IsNullOrEmpty(item)).ToArray());
        }

        public bool TryGetBeacons(ICollection<int> beacons)
        {
            var result = false;

            foreach (var transition in _transitionList)
            {
                if (transition.Requirements.BeaconPosition < 0) continue;
                beacons.Add(transition.Requirements.BeaconPosition);
                result = true;
            }

            return result;
        }

        public void Initialize()
        {
            ActionRequired = _transitionList.Exists(item => item.Requirements.IsMet);
        }

        public void AddAction(string buttonText, Severity severity, INodeRequirements requirements, INode node)
        {
            _transitionList.Add(new Transition { ButtonText = buttonText, Requirements = requirements, TargetNode = node, Severity = severity });
        }

        public bool TryProcessEvent(IQuestEventData eventData, out INode target)
        {
            if (eventData.Type == QuestEventType.ActionButtonPressed)
            {
                var data = (ButtonPressedEventData)eventData;
                if (data.Context != this)
                {
                    target = this;
                    return false;
                }

                var transition = _transitionList[data.Id];
                if (!transition.Requirements.IsMet)
                {
                    UnityEngine.Debug.LogError("TextNode: Requirements are not met - " + transition.Requirements.GetType().Name);
                    target = this;
                    return false;
                }

                target = data is PrologueViewed && _prologueEnd != null && LinearPrologue(_prologueEnd)
                    ? _prologueEnd : transition.TargetNode;
                return true;
            }

            ActionRequired = _transitionList.Exists(item => item.Requirements.IsMet);
            target = this;
            return false;
        }

        public bool TryProceed(out INode target)
        {
            target = this;
            return false;
        }

        public bool ActionRequired { get; private set; }

        public bool TryInvokeAction(IQuestActionProcessor processor)
        {
            var actions = new List<UserAction>();
            ActionRequired = false;

            for (var i = 0; i < _transitionList.Count; ++i)
            {
                var transition = _transitionList[i];
                if (!transition.Requirements.IsMet) continue;

                actions.Add(new UserAction(
                    new ButtonPressedEventData(this, i),
                    transition.ButtonText,
                    transition.Requirements,
                    transition.Severity));
            }

            if (actions.Count == 0) return false;

            if (actions.Count == 1 && _prologueEnd != null && LinearPrologue(_prologueEnd))
            {
                var normal = actions[0];
                normal.PrologueComplete = new UserAction(new PrologueViewed(this), normal.Text,
                    normal.Requirements, normal.Severity);
            }

            var interaction = new UserInteraction
            {
                Actions = actions,
                Message = _message,
                CharacterName = _characterName,
                CharacterAvatar = _characterAvatar,
                StoryImageResource = GetStoryImageResource(_message),
                RequiredView = _requiredView,
                EnemyData = _enemyData,
                Loot = _loot ?? EmptyLoot.Instance,
            };

            processor.ShowUiDialog(interaction);
            return true;
        }

        private static string GetStoryImageResource(string message)
        {
            if (string.IsNullOrEmpty(message)) return null;

            var key = message.TrimStart('$');
			if (key.StartsWith("BorderWar_", StringComparison.OrdinalIgnoreCase))
			{
				if (key == "BorderWar_Image01") return "Story/BorderWar/story_01";
				if (key == "BorderWar_Image02" || key == "BorderWar_SingerTurn" ||
					key == "BorderWar_SingerFinale") return "Story/BorderWar/story_02";
				if (key == "BorderWar_Image03" || key == "BorderWar_EdgeTurn" ||
					key == "BorderWar_EdgeFinale") return "Story/BorderWar/story_03";
				if (key == "BorderWar_Image04") return "Story/BorderWar/story_04";
			}
			const string mothersTearsPrefix = "MothersTears_Image";
			if (key.StartsWith(mothersTearsPrefix, StringComparison.OrdinalIgnoreCase))
			{
				var mothersTearsSuffix = key.Substring(mothersTearsPrefix.Length);
				if (int.TryParse(mothersTearsSuffix, out var mothersTearsIndex) &&
					mothersTearsIndex >= 1 && mothersTearsIndex <= 6)
					return $"Story/MothersTears/story_{mothersTearsIndex:00}";
			}

			const string beautifulProminencePrefix = "BeautifulProminence_Image";
			if (key.StartsWith(beautifulProminencePrefix, StringComparison.OrdinalIgnoreCase))
			{
				var prominenceSuffix = key.Substring(beautifulProminencePrefix.Length);
				if (int.TryParse(prominenceSuffix, out var prominenceIndex) &&
					prominenceIndex >= 1 && prominenceIndex <= 4)
					return $"Story/BeautifulProminence/story_{prominenceIndex:00}";
			}

            const string prefix = "ThreeBodyPrologue_Image";
            if (!key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;

            var suffix = key.Substring(prefix.Length);
            if (!int.TryParse(suffix, out var index) || index < 1 || index > 6) return null;
            return $"Textures/ThreeBodyPrologue/story_{index:00}";
        }

        private sealed class PrologueViewed : ButtonPressedEventData
        {
            public PrologueViewed(TextNode current) : base(current, 0) { }
        }
        private INode _prologueEnd;

        internal void LinkPrologue(INode end)
        {
            if (LinearPrologue(end)) _prologueEnd = end;
        }

        private bool LinearPrologue(INode end)
        {
            INode step = this;
            for (int page = 1; page <= 6; ++page)
            {
                if (!(step is TextNode item) || item.Id != page + 1 ||
                    item._message != "$ThreeBodyPrologue_Image0" + page ||
                    item._transitionList.Count != 1 || !string.IsNullOrEmpty(item._characterName) ||
                    item._loot?.Items?.Any() == true || item._enemyData.EnemyFleet?.Any() == true)
                    return false;
                var route = item._transitionList[0];
                if (!route.Requirements.IsMet || route.ButtonText != "$ThreeBodyPrologue_Advance")
                    return false;
                step = route.TargetNode;
            }
            return ReferenceEquals(step, end) && end is StartQuestNode && end.Id == 8;
        }

        private readonly int _id;
        private readonly RequiredViewMode _requiredView;
        private readonly string _message;
        private readonly string _characterName;
        private readonly QuestEnemyData _enemyData;
        private readonly ILoot _loot;
        private readonly SpriteId _characterAvatar;
        private readonly List<Transition> _transitionList = new List<Transition>();

        private struct Transition
        {
            public INodeRequirements Requirements;
            public INode TargetNode;
            public string ButtonText;
            public Severity Severity;
        }
    }
}
