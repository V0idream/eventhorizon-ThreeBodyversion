using Session;
using GameDatabase;
using System.Linq;
using System.Collections.Generic;
using Services.InternetTime;
using GameDatabase.DataModel;

namespace Domain.Quests
{
    public class QuestDataProvider : IQuestDataStorage
    {
        private readonly ISessionData _session;
        private readonly GameTime _gameTime;
        private readonly Utilites.PcgRandom _random = new();

        public QuestDataProvider(
            ISessionData session,
            GameTime gameTime)
        {
            _session = session;
            _gameTime = gameTime;
        }

        public bool HasBeenCompleted(int id) => _session.Quests.HasBeenCompleted(id);
        public bool IsActive(int id) => _session.Quests.IsQuestActive(id);
        public bool IsActive(int id, int starId) => _session.Quests.IsQuestActive(id, starId);
        public bool IsActiveOrCompleted(int id) => _session.Quests.IsActiveOrCompleted(id);
        public long LastCompletionTime(int id) => _session.Quests.LastCompletionTime(id);
        public long LastStartTime(int id) => _session.Quests.LastStartTime(id);
        public long QuestStartTime(int id, int starId) => _session.Quests.QuestStartTime(id, starId);
        public int TotalQuestCount() => _session.Quests.TotalQuestCount();
        public IEnumerable<QuestProgress> GetActiveQuests() =>
            _session.Quests.GetActiveQuests().Select(item => new QuestProgress(item.QuestId, item.StarId, item.ActiveNode, item.Seed));

        private readonly global::Gui.StarMap.StoryReviewHistory _storyHistory = new();

        public void SetQuestProgress(QuestProgress data)
        {
            var id = data.QuestId.Value;
            bool tracked = id >= 205 && id <= 208;
            if (tracked && data.ActiveNode == 900)
                _storyHistory.BeforeTerminal(_session, id, data.StarId, data.Seed);
            _session.Quests.SetQuestProgress(id, data.StarId, data.Seed, data.ActiveNode, _gameTime.TotalPlayTime);
            if (tracked) _storyHistory.Observe(_session, id, data.StarId, data.Seed, data.ActiveNode);
        }

        public void SetQuestCompleted(int questId, int starId)
        {
            _session.Quests.SetQuestCompleted(questId, starId, true, _gameTime.TotalPlayTime);
            // The archive is optional. Never undo a real completion for missing history.
            try { _storyHistory.Finish(_session, questId, starId, true); }
            catch (System.Exception e) { UnityEngine.Debug.LogException(e); }
        }

        public void SetQuestFailed(int questId, int starId)
        {
            _session.Quests.SetQuestCompleted(questId, starId, false, _gameTime.TotalPlayTime);
            _storyHistory.Finish(_session, questId, starId, false);
        }

        public void SetQuestCancelled(int questId, int starId)
        {
            _session.Quests.CancelQuest(questId, starId);
            _storyHistory.Finish(_session, questId, starId, false);
        }

        public int GetFactionRelations(int starId) => _session.Quests.GetFactionRelations(starId);
        public void SetFactionRelations(int starId, int value) => _session.Quests.SetFactionRelations(starId, value);

        public int GenerateSeed(QuestModel quest, int starId)
        {
            if (quest.UseRandomSeed) return _random.Next();

            var id = quest.Id.Value;
            var statistics = _session.Quests.GetQuestStatistics(id);
            var totalStartCount = _session.Quests.GetQuestProgress(id).Count() + statistics.CompletionCount + statistics.FailureCount;
            var seed = _session.Game.Seed + (id + starId + 1)*(totalStartCount + 1);
            return seed;
        }

    }
}
