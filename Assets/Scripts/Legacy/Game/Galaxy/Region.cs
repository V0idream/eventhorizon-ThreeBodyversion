using GameDatabase;
using GameDatabase.DataModel;
using GameDatabase.Extensions;
using Session;
using UnityEngine;
using Galaxy.StarContent;

namespace GameModel
{
    // Scores use the existing -factionId slot and the existing home-star slots.
    // Never enumerate the live RegionMap to read scores: doing so generates regions.
    internal static class FactionDiplomacy
    {
        internal const int FleetPenalty = 10;
        internal const int DeclarationOfWar = -100;

        internal static int Initial(int id) =>
            id == Region.StarshipEarthFactionId ? 50 : id == Region.TrisolarisFactionId ? -50 : 0;

        internal static int GetReputation(ISessionData session, Faction faction)
        {
            if (faction == null || faction == Faction.Empty || faction.Id.Value <= 0) return 0;
            var id = faction.Id.Value;
            if (Gui.StarMap.MainlineStoryRuntime.Reveres(session,id)) return 999;
            if (session.Quests.HasFactionRelations(-id))
                return session.Quests.GetFactionRelations(-id);

            // Pre-diplomacy saves may only have per-station records. Choose a stable
            // unoccupied-by-player representative, without modifying those records.
            int first = int.MaxValue;
            foreach (var regionId in session.Regions.Regions)
            {
                if (regionId <= Region.PlayerHomeRegionId || regionId >= first ||
                    session.Regions.IsRegionCaptured(regionId) ||
                    !session.Regions.TryGetRegionFactionId(regionId, out var owner) || owner != faction.Id)
                    continue;
                if (session.Quests.HasFactionRelations(RegionLayout.GetRegionHomeStar(regionId)))
                    first = regionId;
            }

            return first == int.MaxValue ? Initial(id) : session.Quests.GetFactionRelations(RegionLayout.GetRegionHomeStar(first));
        }

        // Tag the concrete battle only after a player actually chooses to attack.
        // An unstarted/previewed battle costs nothing, and a reloaded scene cannot
        // charge twice. A weak key also handles aborted state transitions.
        private sealed class Assault
        {
            internal Region Target;
            internal bool Station;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Combat.Domain.ICombatModel, Assault>
            Pending = new();

        internal static void MarkAttack(Combat.Domain.ICombatModel model, Region target, bool station)
        {
            if (model == null || !CanChange(target) || Pending.TryGetValue(model, out _)) return;
            Pending.Add(model, new Assault { Target = target, Station = station });
        }

        internal static void OnBattleStarted(ISessionData session, Combat.Domain.ICombatModel model)
        {
            if (model == null || !Pending.TryGetValue(model, out var attack) || !Pending.Remove(model)) return;
            Apply(session, attack.Target, -FleetPenalty, attack.Station);
        }

        private static bool CanChange(Region target)
        {
            if (target == null || target.Id <= Region.PlayerHomeRegionId || target.IsCaptured) return false;
            var faction = target.Faction;
            return faction != null && faction != Faction.Empty && faction.Id.Value > 0;
        }

        internal static void Apply(ISessionData session, Region target, int delta, bool war = false)
        {
            if (!CanChange(target)) return;
            var id = target.Faction.Id.Value;
            // Old saves can contain a campaign-wide value and independent local
            // penalties. Never let the first attack raise the target's score, or
            // the first successful delivery lower it.
            var score = target.PlayerReputation;
            if (session.Quests.HasFactionRelations(-id))
            {
                var shared = session.Quests.GetFactionRelations(-id);
                score = delta < 0 ? Mathf.Min(score, shared) : Mathf.Max(score, shared);
            }
            var next = war ? DeclarationOfWar : Mathf.Clamp(score + delta, -100, 100);
            session.Quests.SetFactionRelations(-id, next);
            session.Quests.SetFactionRelations(target.HomeStar, next);

            foreach (var regionId in session.Regions.Regions)
            {
                if (regionId <= Region.PlayerHomeRegionId || regionId == target.Id ||
                    session.Regions.IsRegionCaptured(regionId) ||
                    !session.Regions.TryGetRegionFactionId(regionId, out var owner) || owner.Value != id)
                    continue;
                session.Quests.SetFactionRelations(RegionLayout.GetRegionHomeStar(regionId), next);
            }
            Combat.Component.Unit.Classification.CombatRelations.SetRelation(0, id, next > 25);
        }
    }

	public class Region
	{
		public Region(int id, bool isPirateBase, ISessionData session, IDatabase database, BaseCapturedSignal.Trigger baseCapturedTrigger, RegionFleetDefeatedSignal.Trigger regionFleetDefeatedTrigger, System.Action<Region> captureChanged = null)
        {
            _captureChanged = captureChanged;
            _session = session;
            _database = database;
            _baseCapturedTrigger = baseCapturedTrigger;
            _regionFleetDefeatedTrigger = regionFleetDefeatedTrigger;

			Id = Mathf.Max(id, 0);
			OwnerId = Id;

            if (Id == PlayerHomeRegionId)
            {
                _faction = _database.GetFaction(new GameDatabase.Model.ItemId<GameDatabase.DataModel.Faction>(StarshipEarthFactionId));
                Size = RegionLayout.RegionFourthSize * 2 - 1;
                _session.Regions.SetRegionFactionId(Id, _faction.Id);
                EnsureInitialRelations(_faction);
            }
			else if (Id == 0 || isPirateBase)
			{
				_faction = Faction.Empty;
			    Size = 0;
			}
			else
			{
				Size = RegionLayout.RegionFourthSize*2 - 1;// Game.Data.RandomInt(id, 1, RegionLayout.RegionMaxSize);
			}

			_isCaptured = Id == PlayerHomeRegionId || _session.Regions.IsRegionCaptured(Id);
		}

		public void OnFleetDefeated()
		{
			UnityEngine.Debug.Log("RegionFleetDefeated: " + Id);

			if (Id == UnoccupiedRegionId)
				return;

            BaseDefensePower -= _database.FactionsSettings.DefenseLossPerEnemyDefeated;
            _regionFleetDefeatedTrigger.Fire(this);
		}

		private readonly System.Action<Region> _captureChanged;
        public int Id { get; private set; }
		public int OwnerId { get; private set; }
		public int Size { get; private set; }

		public int PlayerReputation => _session.Quests.GetFactionRelations(HomeStar);

	    public bool IsPirateBase => _faction == Faction.Empty;

        public int Relations
        {
            get
            {
                if (Id == PlayerHomeRegionId || IsCaptured) return 100;
                if (_session == null) return 0;
                return Gui.StarMap.MainlineStoryRuntime.Reveres(_session,Faction?.Id.Value ?? 0)
                    ? 999 : _session.Quests.GetFactionRelations(HomeStar);
            }
        }

        public bool IsCaptured 
		{
			get
			{
				return _isCaptured;
			}
			set
			{
				if (Id == UnoccupiedRegionId || _isCaptured == value)
					return;

				_isCaptured = value;
                _session.Regions.SetRegionCaptured(Id, _isCaptured);
                _captureChanged?.Invoke(this);
                _baseCapturedTrigger.Fire(this);
			}
		}

		public bool IsVisited => IsCaptured || _session.StarMap.IsVisited(HomeStar);

		public int BaseDefensePower 
		{
			get
			{
                if (!_session.Regions.TryGetStarbaseDefensePower(Id, out var power))
                    power = (uint)_database.FactionsSettings.StarbaseInitialDefense(NaturalHomeStarLevel);

				return (int)power;
			}
            set
            {
                var min = _database.FactionsSettings.StarbaseMinDefense;
                _session.Regions.SetStarbaseDefensePower(Id, value > min ? (uint)value : (uint)min);
            }
		}

        public int BaseDefendersLevel => Mathf.Max(1, NaturalHomeStarLevel * BaseDefensePower / 100);

        // The original game derives station services directly from galactic
        // distance, so improving a captured station's defence never raises its
        // shipyard or workshop level.  Captured stations now expose their
        // upgraded defence level as the effective home-star level while keeping
        // the immutable map distance for initial generation.
        public int HomeStarLevel => IsCaptured
            ? Mathf.Max(NaturalHomeStarLevel, BaseDefendersLevel)
            : NaturalHomeStarLevel;

        public int CapturedStarbaseTier => CapturedStarbaseFacilities.GetTier(this);

        public CapturedStarbaseFacilityType CapturedStarbaseFacility
        {
            get => CapturedStarbaseFacilities.GetFacilityType(_session, Id);
            set => CapturedStarbaseFacilities.SetFacilityType(_session, Id, value);
        }

        /// <summary>
        /// Captured station services must advance independently of the original
        /// map-distance level calculation.  Raise the persisted defence value
        /// enough that the effective level increases by at least one.
        /// </summary>
        public void RaiseCapturedServiceLevel()
        {
            var nextLevel = HomeStarLevel + 1;
            var requiredPower = Mathf.CeilToInt(nextLevel * 100f / Mathf.Max(1, NaturalHomeStarLevel));
            BaseDefensePower = Mathf.Max(BaseDefensePower + 1, requiredPower);
        }

        private int NaturalHomeStarLevel =>
            Mathf.RoundToInt(StarLayout.GetStarPosition(HomeStar, _session.Game.Seed).magnitude);

		public Faction Faction
		{
			get
			{
			    if (_faction != null)
			        return _faction;

                if (_session.Regions.TryGetRegionFactionId(Id, out var factionId))
                {
					_faction = _database.GetFaction(factionId);
					EnsureInitialRelations(_faction);
					return _faction;
				}

			    _faction = _database.FactionList.WithStarbases(HomeStarLevel).RandomElement(new System.Random(HomeStar + _session.Game.Seed));
			    _session.Regions.SetRegionFactionId(Id, _faction.Id);
			    EnsureInitialRelations(_faction);

                return _faction;
			}
            set
            {
				if (value == _faction) return;
                _faction = value;
				_session.Regions.SetRegionFactionId(Id, value.Id);
				EnsureInitialRelations(value);
				_baseCapturedTrigger.Fire(this);
            }
        }

        private void EnsureInitialRelations(Faction faction)
        {
            if (faction == null || faction == Faction.Empty || _session.Quests.HasFactionRelations(HomeStar))
                return;

            var factionKey = -faction.Id.Value;
            var value = _session.Quests.HasFactionRelations(factionKey)
                ? _session.Quests.GetFactionRelations(factionKey)
                : FactionDiplomacy.Initial(faction.Id.Value);
            _session.Quests.SetFactionRelations(HomeStar, value);
        }

		public int HomeStar
		{
			get
			{
				if (_homeStar < 0)
					_homeStar = RegionLayout.GetRegionHomeStar(Id);

				return _homeStar;
			}
		}

	    private Region()
	    {
	        Id = UnoccupiedRegionId;
	        OwnerId = 0;
	        Size = 0;
			_faction = Faction.Empty;
	        _isCaptured = true;
	    }

        private bool _isCaptured;
		private int _homeStar = -1;
		private Faction _faction;

	    private readonly IDatabase _database;
	    private readonly ISessionData _session;
	    private readonly BaseCapturedSignal.Trigger _baseCapturedTrigger;
	    private readonly RegionFleetDefeatedSignal.Trigger _regionFleetDefeatedTrigger;

        public const int UnoccupiedRegionId = 0;
		public const int PlayerHomeRegionId = 1;
        public const int StarshipEarthFactionId = 21;
        public const int TrisolarisFactionId = 22;

	    public static readonly Region Empty = new Region();
	}
}
