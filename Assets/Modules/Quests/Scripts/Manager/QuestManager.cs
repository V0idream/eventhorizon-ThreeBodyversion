using System;
using System.Collections.Generic;
using System.Linq;
using GameDatabase;
using GameDatabase.DataModel;
using GameDatabase.Enums;
using Zenject;

namespace Domain.Quests
{
    // Local encounters are temporary. Keep the initiating actor on that exact
    // encounter, rather than guessing from the player's current map position.
    public interface IEncounterInitiative
    {
        bool PlayerInitiated(int starId);
    }

    public class QuestManager : IQuestManager, IInitializable, IDisposable, ITickable, IEncounterInitiative
	{
	    public QuestManager(
            IDatabase database,
			QuestFactory questFactory,
			RequirementsFactory requirementsFactory,
			IQuestManagerContext questManagerContext)
	    {
			_database = database;
			_factory = questFactory;
			_requirementsFactory = requirementsFactory;
			_context = questManagerContext;
		}

		public bool ActionRequired { get; private set; }

	    public void InvokeAction(IQuestActionProcessor processor)
	    {
	        var current = _activeQuest;
            if (current == null || !_quests.Contains(current)) return;
            bool checkpoint = AfterCeasefireQuestBuilder.Handles(current.Id) ||
                current.Id == BorderWarQuestBuilder.QuestId || current.Model.StartCondition == StartCondition.FactionMission;
            if (checkpoint && current.Status != QuestStatus.ActionRequired) return;
            if (current.Model.StartCondition == StartCondition.FactionMission &&
                (current.Id == QuestExtensions.SupplyCommission || current.Id == QuestExtensions.CourierCommission))
            {
                // A quest accepted before the station changed hands must not take
                // cargo, accrue a debt or pay relations to its new owner.
                var origin = _context.StarMapDataProvider.GetStarData(current.StarId).Region;
                if (origin == null || origin.IsCaptured || origin.IsHome ||
                    (current.Id == QuestExtensions.SupplyCommission && current.NodeId == 6 &&
                     _context.StarMapDataProvider.CurrentStar.Id != current.StarId))
                {
                    AbandonQuest(current);
                    return;
                }
            }
            if (!current.TryInvokeAction(processor)) return;
            // LootNode consumes synchronously. Persist its terminal transition before
            // a pause or save can happen between InvokeAction and the next tick.
            if (checkpoint) SaveQuestProgress(current);
            if (!checkpoint || !_recentlyUpdatedQuests.Contains(current))
                _recentlyUpdatedQuests.Add(current);
	    }

	    public IEnumerable<IQuest> Quests => _quests.Cast<IQuest>(); 

        public bool IsQuestObjective(int starId)
        {
            return _questBeacons.Count > 0 && _questBeacons.Contains(starId);
        }

		public void Initialize()
        {
			_context.EventProvider.QuestEventOccured += OnQuestEvent;
			_context.EventProvider.SessionLoaded += Reset;
			_context.EventProvider.SessionCreated += LoadQuests;
		}

		public void Dispose()
        {
			_context.EventProvider.QuestEventOccured -= OnQuestEvent;
			_context.EventProvider.SessionLoaded -= Reset;
			_context.EventProvider.SessionCreated -= LoadQuests;
		}

		public void Tick()
	    {
			if (!_context.GameDataProvider.IsGameStarted) return;

            var counter = 100;
            while (_recentlyUpdatedQuests.Count > 0)
            {
                if (--counter == 0)
                {
                    var currentQuest = _recentlyUpdatedQuests.Last();
                    UnityEngine.Debug.LogException(new InvalidOperationException(
                        "QuestManager - infinite loop. Quest:" + currentQuest.Id + " Node:" + currentQuest.NodeId));
                    UnityEngine.Debug.Break();
                    break;
                }

                var index = _recentlyUpdatedQuests.Count - 1;
                var quest = _recentlyUpdatedQuests[index];
                _recentlyUpdatedQuests.RemoveAt(index);
                OnQuestUpdated(quest);
            }

            if (_context.GameDataProvider.TotalPlayTime - _lastUpdateTime > UpdateCooldown)
            {
                _lastUpdateTime = _context.GameDataProvider.TotalPlayTime;
				OnQuestEvent(SimpleEventData.Timer);
            }
        }

        public void AbandonQuest(IQuest quest)
	    {
	        var result = _quests.Find(item => item == quest);
	        if (result == null) return;

    	    CompleteQuest(result);
            if (_activeQuest == result) FindActiveQuest();
	        UpdateQuestBeacons();
        }

		private void Reset()
	    {
			_quests.Clear();
            _manualEncounter = null;
	        _questBeacons.Clear();
            _questBeaconsOld.Clear();
            _recentlyUpdatedQuests.Clear();
	        _activeQuest = null;
            ActionRequired = false;
            _lastUpdateTime = 0;

            _beaconQuests.Clear();
            _localEncounterQuests.Clear();
            _arrivedAtStarQuests.Clear();
            _newStarExploredQuests.Clear();
            _factionQuests.Clear();
            _dailyQuests.Clear();
        }

	    private void LoadQuests()
	    {
			var currentStarId = _context.StarMapDataProvider.CurrentStar.Id;
			var discardedInvalidJourney = false;
			// Restoring a condition may immediately advance it. Add() writes that
            // progress back to this very collection, so iterate a stable snapshot.
            foreach (var item in _context.QuestDataStorage.GetActiveQuests().ToArray())
			{
				// Preview builds could start the journey quest on the current star, and
				// Beta6/Beta7 assigned destinations 100-140 light-years away. Discard
				// either invalid form so Beta8 can regenerate a reachable 45-55 LY
				// destination without requiring the player to create a new save.
				if (item.QuestId.Value == ThreeBodyJourneyQuestId &&
					(item.StarId == currentStarId ||
					 GameModel.StarLayout.Distance(currentStarId, item.StarId) > 70))
				{
					_context.QuestDataStorage.SetQuestCancelled(item.QuestId.Value, item.StarId);
					discardedInvalidJourney = true;
					continue;
				}

				Add(_factory.Create(item));
			}

	        var starId = currentStarId;
			// GameStart is emitted for both a newly-created session and a loaded
			// session in the original service layer.  Only evaluate this condition
			// for a genuinely new save; otherwise the opening transmission can be
			// offered again every time the application is launched.
			var isNewGame = !_context.GameDataProvider.IsGameStarted;

            foreach (var questData in _database.QuestList)
	                if (isNewGame && questData.StartCondition == StartCondition.GameStart && questData.CanBeStarted(_context.QuestDataStorage, starId))
	                Add(_factory.Create(questData, starId));

			// Recover saves made by the builds that either skipped the StartQuest
			// node or completed the destination objective on the current star.  A
			// completed prologue is the authoritative prerequisite; the journey is
			// still singleton, so this cannot duplicate a valid completed task.
			if (!isNewGame && (discardedInvalidJourney ||
				_context.QuestDataStorage.HasBeenCompleted(ThreeBodyPrologueQuestId)) &&
				!_context.QuestDataStorage.IsActiveOrCompleted(ThreeBodyJourneyQuestId))
			{
				var journey = _database.GetQuest(new GameDatabase.Model.ItemId<QuestModel>(ThreeBodyJourneyQuestId));
				if (journey != null && journey != QuestModel.DefaultValue)
					StartQuest(journey);
			}

            TryUnlockBorderWar();
            TryUnlockAftermath();

            var seed = _context.GameDataProvider.GameSeed;
            _beaconQuests.Assign(_database.QuestList.Where(item => item.StartCondition == StartCondition.Beacon), _requirementsFactory, seed);
	        _localEncounterQuests.Assign(_database.QuestList.Where(item => item.StartCondition == StartCondition.LocalEncounter), _requirementsFactory, seed);
	        _arrivedAtStarQuests.Assign(_database.QuestList.Where(item => item.StartCondition == StartCondition.ArrivedAtStar), _requirementsFactory, seed);
	        _newStarExploredQuests.Assign(_database.QuestList.Where(item => item.StartCondition == StartCondition.NewStarExplored), _requirementsFactory, seed);
            _factionQuests.Assign(_database.QuestList.Where(item => item.StartCondition == StartCondition.FactionMission), _requirementsFactory, seed);
			_dailyQuests.Assign(_database.QuestList.Where(item => item.StartCondition == StartCondition.Daily), _requirementsFactory, seed);
        }

	    public void StartQuest(QuestModel questModel, int seedIncrement = 0)
	    {
            if (questModel == null) return;

	        var starId = _context.StarMapDataProvider.CurrentStar.Id;
			StartQuestAt(questModel, starId, seedIncrement);
        }

		public void AcceptMothersTearsOffer()
		{
			var quest = _quests.FirstOrDefault(item =>
				item.Id == MothersTearsQuestBuilder.QuestId &&
				item.NodeId == MothersTearsQuestBuilder.OfferNodeId);
			if (quest == null ||
				!quest.TryProcessEvent(new SimpleEventData(QuestEventType.MothersTearsAccepted)))
				return;

			// The task-list button should enter the storyline immediately instead
			// of waiting for the next QuestManager tick. Persist the accepted node,
			// select it as the active interaction, and refresh the task list now.
			_recentlyUpdatedQuests.Remove(quest);
			OnQuestUpdated(quest);
			_context.EventProvider.FireQuestsUpdatedEvent();
		}

		public void AcceptBeautifulProminenceOffer()
		{
			var quest = _quests.FirstOrDefault(item =>
				item.Id == BeautifulProminenceQuestBuilder.QuestId &&
				item.NodeId == BeautifulProminenceQuestBuilder.OfferNodeId);
			if (quest == null ||
				!quest.TryProcessEvent(new SimpleEventData(QuestEventType.BeautifulProminenceAccepted)))
				return;

			_recentlyUpdatedQuests.Remove(quest);
			OnQuestUpdated(quest);
			_context.EventProvider.FireQuestsUpdatedEvent();
		}

        public void OpenAftermathCard(IQuest card, int displayedNode)
        {
            // Bind the click to this live card and this exact step. Ignore a second
            // tap, a recycled list element or a callback from a previous session.
            var quest = _quests.FirstOrDefault(item => ReferenceEquals(item, card));
            if (quest == null || quest.NodeId != displayedNode ||
                !AfterCeasefireQuestBuilder.Handles(quest.Id)) return;
            if (displayedNode == AfterCeasefireQuestBuilder.Offer)
            {
                if (!quest.TryProcessEvent(new SimpleEventData(QuestEventType.AftermathAccepted))) return;
            }
            else
            {
                // Back may dismiss a dialog without clicking a choice. Only reopen
                // text; never re-run a battle, give loot or bypass a travel step.
                if (quest.CurrentDialog == null) return;
                quest.CurrentDialog.Initialize();
            }

            _recentlyUpdatedQuests.Remove(quest);
            OnQuestUpdated(quest);
            _context.EventProvider.FireQuestsUpdatedEvent();
        }

        private void TryUnlockAftermath(int? finishedAt = null)
        {
            var progress = _context.QuestDataStorage;
            if (progress.HasBeenCompleted(AfterCeasefireQuestBuilder.Main))
            {
                // Recover a save taken between the two offers without relocating its sibling.
                var manifest = AfterCeasefireQuestBuilder.Manifest;
                var unmarked = AfterCeasefireQuestBuilder.Unmarked;
                if (progress.IsActiveOrCompleted(manifest) && progress.IsActiveOrCompleted(unmarked)) return;
                int home = finishedAt ?? _quests.FirstOrDefault(q => q.Id == manifest || q.Id == unmarked)?.StarId
                    ?? LocalStation();
                OfferStory(manifest, home);
                OfferStory(unmarked, home);
                return;
            }

            if (progress.IsActiveOrCompleted(AfterCeasefireQuestBuilder.Main)) return;
            if (progress.HasBeenCompleted(BorderWarQuestBuilder.QuestId))
            {
                // All legacy endings qualify, even without an old local exchange ledger.
                OfferStory(AfterCeasefireQuestBuilder.Main, LocalStation());
                return;
            }

            var independent = _quests.FirstOrDefault(q => q.Id == BorderWarQuestBuilder.QuestId &&
                q.NodeId == BorderWarQuestBuilder.ExchangeNodeId);
            if (independent == null) return;
            var homeStar = BorderWarExchangeNode.FirstCapturedStation(
                _context.GameDataProvider.GameSeed, independent.Seed, _context.StarMapDataProvider);
            if (homeStar.HasValue) OfferStory(AfterCeasefireQuestBuilder.Main, homeStar.Value);
        }

        private int LocalStation()
        {
            var map = _context.StarMapDataProvider;
            var current = map.CurrentStar;
            if (current.Region != null && current.Region.HomeStarId >= 0 &&
                (current.Region.IsHome || current.Region.IsCaptured || current.Region.IsVisited))
                return current.Region.HomeStarId;
            // An old completed save can have moved into unclaimed space.
            var nearby = map.GetRegionsNearby(current.Id, 0, 30)
                .Where(region => region != null && region.HomeStarId >= 0)
                .OrderByDescending(region => region.IsCaptured || region.IsHome)
                .ThenBy(region => GameModel.StarLayout.Distance(current.Id, region.HomeStarId))
                .FirstOrDefault();
            return nearby?.HomeStarId ?? (current.Region?.HomeStarId >= 0 ? current.Region.HomeStarId : current.Id);
        }

        private void OfferStory(int id, int home)
        {
            if (_context.QuestDataStorage.IsActiveOrCompleted(id)) return;
            var model = _database.GetQuest(new GameDatabase.Model.ItemId<QuestModel>(id));
            if (model == null || model == QuestModel.DefaultValue) return;
            StartQuestAt(model, home, 0);
        }

        public void AcceptBorderWarOffer()
        {
            var quest = _quests.FirstOrDefault(item =>
                item.Id == BorderWarQuestBuilder.QuestId &&
                item.NodeId == BorderWarQuestBuilder.OfferNodeId);
            if (quest == null ||
                !quest.TryProcessEvent(new SimpleEventData(QuestEventType.BorderWarAccepted)))
                return;

            _recentlyUpdatedQuests.Remove(quest);
            OnQuestUpdated(quest);
            _context.EventProvider.FireQuestsUpdatedEvent();
        }

        public void OpenBorderWarExchange()
        {
            var quest = _quests.FirstOrDefault(item =>
                item.Id == BorderWarQuestBuilder.QuestId &&
                item.NodeId == BorderWarQuestBuilder.ExchangeNodeId);
            if (quest == null ||
                !quest.TryProcessEvent(new SimpleEventData(QuestEventType.BorderWarExchangeOpened)))
                return;
            _recentlyUpdatedQuests.Remove(quest);
            OnQuestUpdated(quest);
            _context.EventProvider.FireQuestsUpdatedEvent();
        }

        private void TryUnlockBorderWar()
        {
            var progress = _context.QuestDataStorage;
            if (!BorderWarQuestBuilder.UnlockRequirementsMet(
                    progress.HasBeenCompleted(ThreeBodyJourneyQuestId),
                    progress.HasBeenCompleted(BeautifulProminenceQuestBuilder.QuestId),
                    progress.HasBeenCompleted(MothersTearsQuestBuilder.QuestId)))
                return;

            var model = _database.GetQuest(new GameDatabase.Model.ItemId<QuestModel>(BorderWarQuestBuilder.QuestId));
            if (model != null && model != QuestModel.DefaultValue &&
                !progress.IsActiveOrCompleted(BorderWarQuestBuilder.QuestId))
                StartQuest(model);
        }

		private void StartQuestAt(QuestModel questModel, int starId, int seedIncrement)
		{
            var seed = _context.QuestDataStorage.GenerateSeed(questModel, starId) + seedIncrement;

            // This storyline objective is a destination about 50 light-years from
            // the prologue system. Manual quests normally bind to the current
            // star, which made ComeToOrigin true immediately and completed the
            // task before the quest list could render it.
            if (questModel.Id.Value == ThreeBodyJourneyQuestId)
            {
                var destination = _requirementsFactory.CreateQuestGiver(questModel.Origin)
                    .GetStartSystem(starId, seed);
                if (destination < 0 || destination == starId)
                {
                    UnityEngine.Debug.LogError("QuestManager.StartQuest: unable to resolve the journey destination");
                    return;
                }

                starId = destination;
            }

	        if (questModel.StartCondition != StartCondition.Manual)
	        {
	            UnityEngine.Debug.LogException(new ArgumentException("QuestManager.StartQuest: Wrong start condition - " + questModel.StartCondition));
	            return;
	        }

            if (!questModel.CanBeStarted(_context.QuestDataStorage, starId))
	        {
	            UnityEngine.Debug.LogError(new ArgumentException("QuestManager.StartQuest: Quest can't be started - " + questModel.Id.Value));
                return;
	        }

	        if (!_requirementsFactory.CreateForQuest(questModel.Requirement, seed).CanStart(starId, seed))
	        {
	            UnityEngine.Debug.LogError(new ArgumentException("QuestManager.StartQuest: Requirements are not met - " + questModel.Id.Value));
	            return;
	        }

	        Add(_factory.Create(questModel, starId, seedIncrement));
        }

        private void Add(Quest quest)
	    {
			if (quest == null)
	        {
	            //UnityEngine.Debug.LogException(new ArgumentException("QuestManager: quest is null"));
                return;
	        }

	        if (quest.Model.QuestType == QuestType.Temporary && quest.Model == _database.GalaxySettings?.CaptureStarbaseQuest &&
                _quests.Any(item => item.Id == quest.Id && item.StarId == quest.StarId))
                return;

            UnityEngine.Debug.Log("new quest: " + quest.Model.Name);

	        _quests.Add(quest);
            SaveQuestProgress(quest);

            _recentlyUpdatedQuests.Add(quest);
			_context.EventProvider.FireQuestsUpdatedEvent();
	    }

        private void OnQuestUpdated(Quest quest)
        {
            if (!_quests.Contains(quest)) return;
            SaveQuestProgress(quest);

            if (quest.Id == BorderWarQuestBuilder.QuestId && quest.NodeId == BorderWarQuestBuilder.ExchangeNodeId)
                TryUnlockAftermath();

            if (quest.Status.IsFinished())
            {
                CompleteQuest(quest);
                FindActiveQuest();
            }
            else if (quest.Status == QuestStatus.ActionRequired)
		    {
		        if (_activeQuest == null || _activeQuest == quest || _activeQuest.Status != QuestStatus.ActionRequired || _quests.IndexOf(quest) > _quests.IndexOf(_activeQuest))
		        {
		            _activeQuest = quest;
		            ActionRequired = true;
					_context.EventProvider.FireActionRequiredEvent();
				}
            }
            else if (quest == _activeQuest || _activeQuest == null)
            {
                FindActiveQuest();
            }

            UpdateQuestBeacons();
        }

	    private void UpdateQuestBeacons()
	    {
	        var temp = _questBeaconsOld;
	        _questBeaconsOld = _questBeacons;
	        _questBeacons = temp;

	        _questBeacons.Clear();
	        foreach (var quest in _quests)
	            quest.TryGetBeacons(_questBeacons);

            _questBeaconsOld.SymmetricExceptWith(_questBeacons);
	        if (_questBeaconsOld.Count <= 0) return;

	        foreach (var id in _questBeaconsOld)
				_context.EventProvider.FireBeaconUpdatedEvent(id);
	    }

        private void FindActiveQuest()
	    {
	        _activeQuest = null;
	        ActionRequired = false;

	        for (var i = _quests.Count - 1; i >= 0; --i)
	        {
	            var item = _quests[i];
	            if (item.Status != QuestStatus.ActionRequired)
                    continue;

                _activeQuest = item;
	            ActionRequired = true;
				_context.EventProvider.FireActionRequiredEvent();
				break;
	        }
	    }

        private void CompleteQuest(Quest quest)
	    {
            if (!_quests.Remove(quest)) return;
            _recentlyUpdatedQuests.RemoveAll(item => item == quest);
            if (_manualEncounter == quest) _manualEncounter = null;

            if (quest.Model.QuestType == QuestType.Temporary) return; 

	        switch (quest.Status)
	        {
                case QuestStatus.Completed:
                    _context.QuestDataStorage.SetQuestCompleted(quest.Id, quest.StarId);
                    // A commission pays through its own ChangeFactionRelations
                    // node, never a second blanket completion bonus.
                    // The prologue's StartQuest action can be skipped when its
                    // terminal transition and the dialog close happen in the same
                    // frame.  Guarantee the storyline follow-up is persisted and
                    // visible in the quest list after the prologue finishes.
                    if (quest.Id == ThreeBodyPrologueQuestId)
                    {
                        var journey = _database.GetQuest(new GameDatabase.Model.ItemId<QuestModel>(ThreeBodyJourneyQuestId));
                        if (journey != null && journey != QuestModel.DefaultValue &&
                            journey.CanBeStarted(_context.QuestDataStorage, quest.StarId))
                            StartQuest(journey);
                    }
                    if (quest.Id == ThreeBodyJourneyQuestId ||
                        quest.Id == MothersTearsQuestBuilder.QuestId ||
                        quest.Id == BeautifulProminenceQuestBuilder.QuestId)
                        TryUnlockBorderWar();
                    if (quest.Id == BorderWarQuestBuilder.QuestId)
                        TryUnlockAftermath();
                    if (quest.Id == AfterCeasefireQuestBuilder.Main)
                        TryUnlockAftermath(quest.StarId);
                    break;
	            case QuestStatus.Failed:
                    _context.QuestDataStorage.SetQuestFailed(quest.Id, quest.StarId);
                    break;
                case QuestStatus.Cancelled:
                case QuestStatus.ActionRequired:
                case QuestStatus.InProgress:
                    _context.QuestDataStorage.SetQuestCancelled(quest.Id, quest.StarId);
	                break;
                case QuestStatus.Error:
                default:
                    UnityEngine.Debug.LogException(new InvalidOperationException("QuestManager: Error has occured - " + quest.Model.Name));
                    _context.QuestDataStorage.SetQuestCancelled(quest.Id, quest.StarId);
                    break;
            }

            ProcessQuestEvent(SimpleEventData.Timer);
            _context.EventProvider.FireQuestsUpdatedEvent();
        }

        private void OnQuestEvent(IQuestEventData data)
	    {
            var time = _context.GameDataProvider.TotalPlayTime;

            if (data.Type == QuestEventType.BeaconActivated)
	        {
	            var eventData = (BeaconEventData)data;
                _beaconQuests.UpdateQuests(eventData.StarId, eventData.Seed, time, _context);
	            Add(_beaconQuests.CreateRandomWeighted(_factory, eventData.Seed));
                return;
	        }
	        if (data.Type == QuestEventType.LocalEncounter)
	        {
	            var eventData = (LocalEncounterEventData)data;
                var currentStar = _context.StarMapDataProvider.CurrentStar;
                if (currentStar.Id != eventData.StarId ||
                    _quests.Any(item => item.Model.StartCondition == StartCondition.LocalEncounter)) return;
                _localEncounterQuests.UpdateQuests(eventData.StarId, eventData.Seed, time, _context);
                var encounter = _localEncounterQuests.CreateRandomWeighted(_factory, eventData.Seed);
                // Even a tap on a fleet already forcing combat counts as defense.
                _manualEncounter = eventData.PlayerInitiated && currentStar.IsSecured ? encounter : null;
                Add(encounter);
                return;
	        }
	        if (data.Type == QuestEventType.NewStarSystemSecured)
	        {
	            var eventData = (StarEventData)data;
                var seed = _context.GameDataProvider.GameSeed + eventData.StarId;
                _newStarExploredQuests.UpdateQuests(eventData.StarId, seed, time, _context);
	            Add(_newStarExploredQuests.CreateRandomWeighted(_factory, seed));
                return;
	        }
            if (data.Type == QuestEventType.FactionMissionAccepted)
	        {
	            var eventData = (StarEventData)data;
                CreateFactionMission(eventData.StarId, time);
                return;
	        }

	        if (data.Type == QuestEventType.ArrivedAtStarSystem)
	        {
	            var eventData = (StarEventData)data;
				TryOfferMothersTears(eventData.StarId);
				TryOfferBeautifulProminence(eventData.StarId);
	            var seed = _context.GameDataProvider.GameSeed + eventData.StarId + _context.QuestDataStorage.TotalQuestCount();
                _arrivedAtStarQuests.UpdateQuests(eventData.StarId, seed, time, _context);
	            Add(_arrivedAtStarQuests.CreateRandomWeighted(_factory, seed));
	        }

            if (data.Type == QuestEventType.Timer)
            {
                var seed = _context.GameDataProvider.GameSeed + (int)(time / TimeSpan.TicksPerMinute) + _context.QuestDataStorage.TotalQuestCount();
                _dailyQuests.UpdateQuests(_context.StarMapDataProvider.CurrentStar.Id, seed, time, _context);
                Add(_dailyQuests.CreateFirstAvailable(_factory));
            }

			ProcessQuestEvent(data);
	    }

        private void CreateFactionMission(int starId, long time)
        {
            var star = _context.StarMapDataProvider.CurrentStar;
            if (star.Id != starId || _quests.Any(item => item.IsFactionMission(starId))) return;
            var region = star.Region;
            if (region.IsCaptured || region.IsHome || region.HomeStarId != starId ||
                !region.Faction.HasStationMissions()) return;

            var seed = _context.GameDataProvider.GameSeed + starId +
                _context.QuestDataStorage.TotalQuestCount() + region.Relations;
            var civilian = region.Faction.HasCivilianCommissions();
            var lastSupply = _context.QuestDataStorage.LastCompletionTime(QuestExtensions.SupplyCommission);
            // A recent supply turn-in offers a flight instead of another instant
            // trade. This cooldown uses existing save-backed game time.
            bool allowSupply = !_context.QuestDataStorage.HasBeenCompleted(QuestExtensions.SupplyCommission) ||
                time - lastSupply >= 5 * TimeSpan.TicksPerMinute;
            _factionQuests.UpdateQuests(starId, seed, time, _context,
                model => !civilian || model.Id.Value == QuestExtensions.CourierCommission ||
                    (allowSupply && model.Id.Value == QuestExtensions.SupplyCommission));
            var offer = _factionQuests.CreateRandomWeighted(_factory, seed);
            Add(offer ?? _factionQuests.CreateFirstAvailable(_factory));
        }

		private void TryOfferMothersTears(int starId)
		{
			// The arrival that completes "Advance Four" is processed later in this
			// same event. Checking the persisted completion flag here therefore
			// intentionally waits until the player's next completed route.
			if (!_context.QuestDataStorage.HasBeenCompleted(ThreeBodyJourneyQuestId) ||
				_context.QuestDataStorage.IsActiveOrCompleted(MothersTearsQuestBuilder.QuestId))
				return;

			var quest = _database.GetQuest(
				new GameDatabase.Model.ItemId<QuestModel>(MothersTearsQuestBuilder.QuestId));
			if (quest == null || quest == QuestModel.DefaultValue)
			{
				UnityEngine.Debug.LogError("QuestManager: Mother's Tears quest data is missing.");
				return;
			}

                        // Present the storyline as an offer first. Previously this
                        // started the quest immediately on route arrival, which
                        // bypassed the player's task list and made the accept node
                        // unreachable. The player must explicitly accept it from
                        // the quest panel.
			// QuestFactory derives the deterministic seed itself. Passing that seed
			// as an increment would add it a second time and make offer persistence
			// differ between a fresh session and a reloaded save.
			Add(_factory.Create(quest, starId));
		}

		private void TryOfferBeautifulProminence(int starId)
		{
			// Beta7 intentionally mirrors the Mother's Tears offer condition so
			// both storylines appear together after the same completed route and
			// can be accepted independently.
			if (!_context.QuestDataStorage.HasBeenCompleted(ThreeBodyJourneyQuestId) ||
				_context.QuestDataStorage.IsActiveOrCompleted(BeautifulProminenceQuestBuilder.QuestId))
				return;

			var quest = _database.GetQuest(
				new GameDatabase.Model.ItemId<QuestModel>(BeautifulProminenceQuestBuilder.QuestId));
			if (quest == null || quest == QuestModel.DefaultValue)
			{
				UnityEngine.Debug.LogError("QuestManager: Beautiful Prominence quest data is missing.");
				return;
			}

			Add(_factory.Create(quest, starId));
		}

        private void ProcessQuestEvent(IQuestEventData data)
	    {
            foreach (var quest in _quests)
            {
                if (!quest.TryProcessEvent(data)) continue;
                if (AfterCeasefireQuestBuilder.Handles(quest.Id) ||
                    quest.Model.StartCondition == StartCondition.FactionMission) SaveQuestProgress(quest);
                if (!_recentlyUpdatedQuests.Contains(quest))
                    _recentlyUpdatedQuests.Add(quest);
            }
        }

        private void SaveQuestProgress(Quest quest)
        {
            if (quest.Model.QuestType != QuestType.Temporary)
                _context.QuestDataStorage.SetQuestProgress(new QuestProgress(quest.Id, quest.StarId, quest.NodeId, quest.Seed));
        }

        private Quest _activeQuest;
        private Quest _manualEncounter;

        public bool PlayerInitiated(int starId) =>
            _manualEncounter != null && _manualEncounter == _activeQuest && _manualEncounter.StarId == starId;

	    private readonly List<Quest> _recentlyUpdatedQuests = new();
        private readonly List<Quest> _quests = new();
	    private readonly QuestCollection _beaconQuests = new();
	    private readonly QuestCollection _localEncounterQuests = new();
        private readonly QuestCollection _newStarExploredQuests = new();
	    private readonly QuestCollection _arrivedAtStarQuests = new();
        private readonly QuestCollection _factionQuests = new();
        private readonly QuestCollection _dailyQuests = new();

		private HashSet<int> _questBeacons = new();
	    private HashSet<int> _questBeaconsOld = new();

        private long _lastUpdateTime;
		private readonly QuestFactory _factory;
		private readonly RequirementsFactory _requirementsFactory;
		private readonly IDatabase _database;
		private readonly IQuestManagerContext _context;

		private const long UpdateCooldown = 10 * TimeSpan.TicksPerSecond;
		private const int ThreeBodyPrologueQuestId = 201;
		private const int ThreeBodyJourneyQuestId = 202;
	}
}
