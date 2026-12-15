using System;
using System.Linq;
using System.Collections.Generic;
using DataModel.Technology;
using GameDatabase;
using GameDatabase.DataModel;
using GameDatabase.Model;
using GameServices.Database;
using Session;
using Services.Messenger;
using Zenject;
using SurveyNode = Domain.Quests.ThreeBodyMainlineFlow.Node;
using StarOccupant = Session.Content.IStarMapData.Occupant;

namespace GameServices.Research
{
    // Price snapshots are keyed by both blueprint and product. Never reinterpret a save
    // from another database that happens to reuse a Three-Body numeric identifier.
    internal static class ThreeBodyBlueprintBook
    {
        internal readonly struct Entry
        {
            internal readonly int Faction, Kind, Product, Original, Price, Lane, Depth;
            internal readonly string Branch;
            internal Entry(int faction, int kind, int product, int original, int price, int lane, int depth, string branch)
            {
                Faction = faction; Kind = kind; Product = product; Original = original;
                Price = price; Lane = lane; Depth = depth; Branch = branch;
            }
        }

        private static readonly Dictionary<int,Entry> Index = new Dictionary<int,Entry>
        {
            {369, new Entry(21,0,301,3,2,1,0,"火力")},
            {370, new Entry(21,0,302,2,2,4,0,"装甲")},
            {371, new Entry(21,0,303,2,2,4,1,"能源")},
            {372, new Entry(21,0,304,3,3,5,2,"推进")},
            {373, new Entry(21,0,305,5,4,6,3,"航行")},
            {374, new Entry(21,0,306,2,2,4,2,"蓄能")},
            {375, new Entry(21,1,161,2,2,0,0,"舰体")},
            {376, new Entry(21,1,162,3,2,0,1,"舰体")},
            {377, new Entry(21,1,163,4,3,0,2,"舰体")},
            {378, new Entry(21,1,164,5,4,0,3,"舰体")},
            {379, new Entry(21,1,165,8,7,0,4,"旗舰")},
            {380, new Entry(21,0,901,4,3,1,1,"弹药")},
            {381, new Entry(21,0,902,6,6,1,2,"弹药")},
            {382, new Entry(21,0,911,2,2,6,0,"侦察")},
            {383, new Entry(21,0,912,4,3,6,1,"侦察")},
            {384, new Entry(21,0,913,7,5,6,2,"侦察")},
            {385, new Entry(21,0,307,6,4,2,1,"火力")},
            {386, new Entry(21,0,308,5,4,3,0,"光束")},
            {387, new Entry(21,0,309,4,5,6,4,"推进")},
            {388, new Entry(21,0,310,4,3,3,1,"拦截")},
            {389, new Entry(23,0,311,30,15,2,4,"升维")},
            {390, new Entry(21,0,314,6,5,3,2,"拦截")},
            {391, new Entry(22,0,930,8,4,3,0,"推进")},
            {392, new Entry(22,0,931,10,4,4,0,"装甲")},
            {393, new Entry(22,0,932,12,4,5,0,"投射")},
            {394, new Entry(22,0,933,12,5,6,0,"光束")},
            {395, new Entry(22,0,934,15,8,6,1,"弹药")},
            {396, new Entry(22,1,1145142,12,4,0,0,"舰体")},
            {397, new Entry(22,1,1145141,18,6,0,1,"舰体")},
            {398, new Entry(22,1,114514,25,10,0,2,"旗舰")},
            {399, new Entry(22,0,935,6,4,4,1,"蓄能")},
            {400, new Entry(21,2,950,6,3,2,3,"平台")},
            {402, new Entry(21,0,939,8,6,4,3,"放电")},
            {403, new Entry(22,0,940,8,5,5,2,"采集")},
            {404, new Entry(22,0,941,9,6,5,3,"能源")},
            {405, new Entry(22,0,942,10,6,3,1,"推进")},
            {406, new Entry(23,0,943,12,5,5,0,"光粒")},
            {407, new Entry(23,0,944,28,20,6,1,"降维")},
            {408, new Entry(23,0,945,22,10,5,1,"引力")},
            {409, new Entry(23,0,946,26,12,6,2,"黑域")},
            {410, new Entry(23,0,947,18,10,6,0,"降维")},
            {411, new Entry(22,0,948,15,10,4,2,"推进")},
            {412, new Entry(21,1,94008,45,14,0,5,"泰坦")},
            {413, new Entry(21,0,953,30,12,1,6,"弹药")},
            {414, new Entry(22,0,954,30,15,1,4,"光束")},
            {415, new Entry(22,1,1145140,40,20,0,3,"泰坦")},
            {416, new Entry(22,0,949,8,10,2,4,"引力")},
            {418, new Entry(22,1,1145148,25,10,3,2,"智子")},
            {420, new Entry(22,0,956,18,8,5,1,"护盾")},
            {421, new Entry(24,0,957,18,8,5,1,"护盾")},
            {422, new Entry(23,0,958,18,8,4,1,"护盾")},
            {423, new Entry(21,0,959,18,6,5,4,"护盾")},
            {427, new Entry(23,1,11001,12,5,0,0,"舰体")},
            {428, new Entry(23,0,960,18,5,2,0,"针束")},
            {429, new Entry(23,0,961,14,6,4,2,"推进")},
            {430, new Entry(23,0,962,14,5,3,0,"能源")},
            {431, new Entry(23,0,963,14,5,4,0,"装甲")},
            {432, new Entry(23,0,964,14,5,3,1,"蓄能")},
            {433, new Entry(23,1,11002,24,10,0,1,"舰体")},
            {434, new Entry(23,1,11003,36,15,0,2,"旗舰")},
            {435, new Entry(23,1,11004,48,20,0,3,"泰坦")},
            {436, new Entry(23,1,11009,30,20,0,4,"港站")},
            {437, new Entry(22,2,952,12,5,1,2,"平台")},
            {438, new Entry(23,2,953,18,8,1,3,"平台")},
            {439, new Entry(25,2,954,18,8,1,3,"平台")},
            {440, new Entry(22,0,965,36,15,3,3,"宇宙")},
            {441, new Entry(23,0,966,26,15,3,4,"裂隙")},
            {442, new Entry(25,0,966,42,15,3,4,"裂隙")},
            {443, new Entry(25,1,11020,12,5,0,0,"舰体")},
            {444, new Entry(25,1,11021,22,10,0,1,"舰体")},
            {445, new Entry(25,1,11022,34,15,0,2,"旗舰")},
            {446, new Entry(25,1,11023,40,20,0,3,"泰坦")},
            {447, new Entry(25,1,11024,48,20,0,4,"港站")},
            {448, new Entry(25,0,967,10,5,3,0,"推进")},
            {449, new Entry(25,0,968,8,5,3,1,"能源")},
            {450, new Entry(25,0,969,8,5,2,0,"装甲")},
            {451, new Entry(25,0,970,8,5,4,2,"蓄能")},
            {452, new Entry(25,0,975,15,5,4,0,"干扰")},
            {453, new Entry(25,0,976,18,6,6,0,"纳米")},
            {454, new Entry(25,0,977,18,10,6,1,"集群")},
            {455, new Entry(25,0,978,25,12,4,1,"入侵")},
            {456, new Entry(25,0,979,35,20,2,4,"纳米")},
            {457, new Entry(25,0,980,30,15,4,4,"突破")},
            {458, new Entry(25,0,981,22,6,2,1,"指挥")},
            {459, new Entry(25,0,982,28,12,2,2,"蜂巢")},
            {460, new Entry(25,0,983,18,5,1,0,"蜂群")},
            {461, new Entry(23,0,984,28,10,2,1,"静滞")},
            {462, new Entry(23,0,986,38,15,2,2,"静滞")},
            {463, new Entry(23,0,987,30,12,4,3,"跃迁")},
            {464, new Entry(24,1,11030,18,10,0,1,"舰体")},
            {465, new Entry(24,1,11031,28,15,0,2,"旗舰")},
            {466, new Entry(24,1,11032,38,25,0,3,"泰坦")},
            {467, new Entry(24,1,11033,36,20,1,3,"港站")},
            {468, new Entry(24,0,989,14,5,4,0,"能源")},
            {469, new Entry(24,0,990,14,5,5,0,"装甲")},
            {470, new Entry(24,0,992,18,6,4,1,"推进")},
            {471, new Entry(24,0,991,28,15,5,2,"镜海")},
            {472, new Entry(24,0,993,22,5,2,0,"信条")},
            {473, new Entry(24,0,994,32,10,3,1,"潮汐")},
            {474, new Entry(24,0,995,36,18,3,2,"分形")},
            {475, new Entry(24,0,996,45,25,1,4,"抹除")},
            {476, new Entry(24,0,997,60,30,0,5,"重启")},
            {477, new Entry(24,2,955,24,10,0,4,"平台")},
            {478, new Entry(21,0,998,24,8,2,2,"牵引")},
            {479, new Entry(22,0,999,70,12,4,3,"智子")},
            {480, new Entry(23,0,1000,38,18,4,4,"裁决")},
            {481, new Entry(24,0,1001,30,10,2,1,"回声")},
            {482, new Entry(25,0,1002,28,12,6,2,"回收")},
            {499, new Entry(27,1,11050,12,5,0,0,"舰体")},
            {500, new Entry(27,1,11051,24,10,0,1,"舰体")},
            {501, new Entry(27,1,11052,36,15,0,2,"旗舰")},
            {502, new Entry(27,1,11053,48,25,0,3,"泰坦")},
            {503, new Entry(27,1,11054,30,20,1,3,"港站")},
            {504, new Entry(27,0,1020,10,6,4,1,"推进")},
            {505, new Entry(27,0,1021,10,5,5,0,"晶甲")},
            {506, new Entry(27,0,1022,12,5,3,0,"能源")},
            {507, new Entry(27,0,1023,8,6,3,1,"蓄能")},
            {508, new Entry(27,0,1024,18,8,5,1,"护盾")},
            {509, new Entry(27,0,1025,12,5,2,0,"弦光")},
            {510, new Entry(27,0,1026,16,8,2,1,"割线")},
            {511, new Entry(27,0,1027,20,10,3,2,"绕行")},
            {512, new Entry(27,0,1028,32,20,5,3,"焦散")},
            {513, new Entry(27,0,1029,34,18,2,4,"换面")},
            {514, new Entry(27,2,957,20,8,2,3,"平台")},
            {516, new Entry(21,0,1040,8,4,2,4,"诱饵")},
            {517, new Entry(21,2,961,10,4,1,4,"平台")},
            {518, new Entry(21,0,1041,12,6,3,5,"抢修")},
            {519, new Entry(21,2,962,14,5,1,5,"平台")},
            {520, new Entry(21,0,1042,16,4,5,3,"能源")},
            {521, new Entry(21,2,963,18,6,0,6,"平台")},
            {522, new Entry(21,0,1043,22,10,0,7,"屏障")},
            {523, new Entry(22,2,964,8,4,1,1,"平台")},
            {524, new Entry(22,0,1044,11,6,2,2,"冷凝")},
            {526, new Entry(22,0,1045,15,6,5,4,"能源")},
            {527, new Entry(22,2,966,16,6,1,3,"平台")},
            {529, new Entry(22,2,967,20,8,0,4,"平台")},
            {530, new Entry(22,0,1047,25,8,5,5,"蓄能")},
            {531, new Entry(23,2,968,10,5,1,1,"平台")},
            {532, new Entry(23,0,1048,14,6,5,2,"防护")},
            {533, new Entry(23,2,969,14,6,1,2,"平台")},
            {534, new Entry(23,0,1049,18,8,3,2,"过载")},
            {537, new Entry(23,2,971,22,10,1,4,"平台")},
            {538, new Entry(23,0,1051,28,20,1,5,"静默")},
            {539, new Entry(25,2,972,10,5,1,1,"平台")},
            {540, new Entry(25,0,1052,14,6,5,1,"追踪")},
            {541, new Entry(25,2,973,14,6,1,2,"平台")},
            {542, new Entry(25,0,1053,18,8,3,2,"蜂群")},
            {545, new Entry(25,2,975,22,10,1,4,"平台")},
            {546, new Entry(25,0,1055,28,12,3,3,"蜂群")},
            {547, new Entry(24,2,976,12,5,1,1,"平台")},
            {548, new Entry(24,0,1056,17,10,2,2,"追忆")},
            {549, new Entry(24,2,977,16,6,1,2,"平台")},
            {550, new Entry(24,0,1057,21,12,4,3,"纪元")},
            {551, new Entry(24,2,978,20,8,2,3,"平台")},
            {552, new Entry(24,0,1058,25,18,2,4,"映射")},
            {555, new Entry(27,2,980,12,5,1,1,"平台")},
            {556, new Entry(27,0,1060,17,10,2,2,"分光")},
            {557, new Entry(27,2,981,16,6,1,2,"平台")},
            {558, new Entry(27,0,1061,21,12,4,3,"偏转")},
            {561, new Entry(27,2,983,24,10,0,4,"平台")},
            {562, new Entry(27,0,1063,31,30,0,5,"超胞")},
            {563, new Entry(21,0,1070,10,7,2,5,"牵引")},
            {564, new Entry(22,0,1071,14,10,2,3,"智子")},
            {565, new Entry(23,0,1072,24,12,2,3,"裁决")},
            {566, new Entry(25,0,1073,24,12,2,3,"回收")},
            {567, new Entry(24,0,1074,30,15,3,3,"余因")},
            {568, new Entry(27,0,1075,30,15,3,3,"截面")},
            {569, new Entry(27,0,1076,30,25,1,4,"包络")},
            {570, new Entry(22,0,1077,14,6,2,1,"智子")},
            {571, new Entry(27,0,1078,30,12,5,2,"隔断")},
            {575, new Entry(24,1,11034,12,5,0,0,"舰体")},
            {576, new Entry(21,0,1080,7,4,3,4,"防卫")},
            {577, new Entry(21,0,1081,7,4,4,4,"抢修")},
            {580, new Entry(27,0,1090,30,30,1,5,"超胞")},
            {581, new Entry(23,0,1091,15,15,5,4,"空间环")},
        };

        internal static bool Match(ITechnology technology, out Entry entry)
        {
            entry = default;
            if (technology?.Data == null || technology.Special || technology.Hidden ||
                !Index.TryGetValue(technology.Data.Id.Value, out entry) ||
                technology.Faction == null || technology.Faction.Id.Value != entry.Faction ||
                technology.Price != entry.Price) return false;

            return technology.Data switch
            {
                Technology_Component c => entry.Kind == 0 && c.Component != null && c.Component.Id.Value == entry.Product,
                Technology_Ship s => entry.Kind == 1 && s.Ship != null && s.Ship.Id.Value == entry.Product,
                Technology_Satellite a => entry.Kind == 2 && a.Satellite != null && a.Satellite.Id.Value == entry.Product,
                _ => false
            };
        }

        // A price reduction alone must not add late designs to cheap random drops.
        internal static int LootBand(ITechnology item)
            => Match(item, out var e) ? Math.Max(e.Original, e.Price) : item.Price;
    }

	public sealed class Research : GameServiceBase
	{
        [Inject]
		public Research(ISessionData session, ITechnologies technologies, IMessengerContext messenger, SessionDataLoadedSignal dataLoadedSignal, SessionCreatedSignal sessionCreatedSignal, IDatabase database)
            : base(dataLoadedSignal, sessionCreatedSignal)
        {
            _session = session;
            _technologies = technologies;
            _messenger = messenger;
            _database = database;
        }

        public ITechnologies Technologies { get { return _technologies; } }

		public bool IsTechResearched(ITechnology technology)
		{
			return _researchedTech.Contains(technology) || HasOtherArchive(technology);
		}

		public bool IsTechAvailable(ITechnology technology)
		{
			return IsAvailabe(technology, false);
		}

        // A blueprint item may be manufactured via either archive. The corresponding
        // faction debit, however, belongs to the one actual record in the save.
        internal bool HasOwnRecord(ITechnology technology) => _researchedTech.Contains(technology);

        private bool HasOtherArchive(ITechnology technology)
        {
            if (technology?.Data == null) return false;
            int id = technology.Data.Id.Value;
            if ((id != 441 && id != 442) || !ThreeBodyBlueprintBook.Match(technology, out _))
                return false;
            foreach (var item in _researchedTech)
                if (item.Data.Id.Value == (id == 441 ? 442 : 441) && ThreeBodyBlueprintBook.Match(item, out _))
                    return true;
            return false;
        }

        // Session.Research stores cumulative grants, not the wallet. An old learned ID
        // with no receipt was paid for at its 140101 price, including free blueprints
        // which received a matching credit when acquired. Do not rewrite old saves.
        private static int Receipt(ITechnology item) => -2102263000 - item.Data.Id.Value;

        private void RecordPurchase(ITechnology item)
        {
            if (ThreeBodyBlueprintBook.Match(item, out _))
                _session.CommonObjects.SetIntValue(Receipt(item), item.Price);
        }

        private int Charged(ITechnology item)
        {
            if (!ThreeBodyBlueprintBook.Match(item, out var entry)) return item.Price;
            int paid = _session.CommonObjects.GetIntValue(Receipt(item));
            return paid > 0 ? paid : entry.Original;
        }

        // No balance test here: callers need a reliable quote even when unable to pay.
        public bool TryQuotePath(ITechnology technology, out int total)
        {
            total = 0;
            if (technology == null || technology.Hidden || technology.Special || IsTechResearched(technology))
                return false;
            var path = BuildResearchPath(technology);
            if (path == null) return false;
            bool authored = ThreeBodyBlueprintBook.Match(technology, out _);
            foreach (var t in path)
            {
                if (authored && (t.Hidden || t.Special || t.Faction != technology.Faction ||
                    !ThreeBodyBlueprintBook.Match(t, out _))) return false;
                total += t.Price;
            }
            return true;
        }

        public void ResearchTechForFree(ITechnology technology)
		{
			if (technology == null || IsTechResearched(technology) || !_researchedTech.Add(technology))
				return;

			_availableTech.Add(technology);
			var faction = technology.Faction;
			_session.Research.SetResearchPoints(faction, _session.Research.GetResearchPoints(faction) + technology.Price);
			RecordPurchase(technology);
			_session.Research.AddTechnology(technology.Data.Id);

			CheckConsistency();
            _messenger.Broadcast(EventType.TechResearched);
		}

		public void ForgetTech(ITechnology technology)
		{
			if (!_researchedTech.Remove(technology))
				return;

			_availableTech.Remove(technology);
			_session.Research.RemoveTechnology(technology.Data.Id);
            if (ThreeBodyBlueprintBook.Match(technology, out _))
            {
                // Removing a blueprint must not turn a free grant into points on reload.
                var faction = technology.Faction;
                int gross = _session.Research.GetResearchPoints(faction);
                _session.Research.SetResearchPoints(faction, Math.Max(0, gross - Charged(technology)));
                _session.CommonObjects.SetIntValue(Receipt(technology), 0);
            }

			CheckConsistency();
			_messenger.Broadcast(EventType.TechResearched);
		}

		public bool ResearchTech(ITechnology technology)
		{
			if (technology == null || IsTechResearched(technology) || !IsAvailabe(technology, false))
				return false;

			var faction = technology.Faction;
			var points = _researchPoints[faction.Id.Value] - technology.Price;

			if (points < 0)
				return false;
			if (!_researchedTech.Add(technology))
				return false;

			_researchPoints [faction.Id.Value] = points;
			_availableTech.Add(technology);
			RecordPurchase(technology);
			_session.Research.AddTechnology(technology.Data.Id);

			CheckConsistency();
            _messenger.Broadcast(EventType.TechResearched);
			return true;
		}

        public bool CanResearchPath(ITechnology technology)
        {
            return TryQuotePath(technology, out var total) && total <= GetAvailablePoints(technology.Faction);
        }

        public bool ResearchPath(ITechnology technology)
        {
            if (!CanResearchPath(technology))
                return false;

            foreach (var item in BuildResearchPath(technology))
                if (!ResearchTech(item))
                    return false;

            return true;
        }

		public int GetAvailablePoints(Faction faction)
		{
			return _researchPoints[faction.Id.Value];
		}

		public void AddResearchPoints(Faction faction, int amount)
		{
			_researchPoints[faction.Id.Value] = UnityEngine.Mathf.Max(0, _researchPoints[faction.Id.Value] + amount);
			_session.Research.SetResearchPoints(faction, UnityEngine.Mathf.Max(0, _session.Research.GetResearchPoints(faction) + amount));
		    _messenger.Broadcast(EventType.TechPointsChanged);
		}

		public IEnumerable<ITechnology> GetAvailableTechs()
		{
			return _technologies.All.Where(item => !IsTechResearched(item) && IsAvailabe(item, false));
		}

		public IEnumerable<ITechnology> GetAvailableTechs(Faction faction)
	    {
	        return GetAvailableTechs().OfFaction(faction);
	    }

		public bool AnyResearchPointsObtained(Faction faction)
        {
			return _session.Research.GetResearchPoints(faction) > 0;
        }

	    protected override void OnSessionDataLoaded()
	    {
            _flightFrom = _flightTo = -1;
            _surveyBusy = false;
            _researchedTech.Clear();
            _researchPoints.Clear();
            _availableTech.Clear();

            foreach (var tech in _technologies.All.Free())
                _researchedTech.Add(tech);

            foreach (var item in _session.Research.Technologies)
            {
                var tech = _technologies.Get(new ItemId<Technology>(item));
                if (tech == null)
                {
                    UnityEngine.Debug.Log("unknown tech: " + item);
                    continue;
                    //ExceptionHandler.HandleException(new System.ArgumentOutOfRangeException("unknown tech: " + item));
                }

                _researchedTech.Add(tech);
            }

            _researchPoints = _database.FactionsWithEmpty.ToDictionary(item => item.Id.Value, item => (ObscuredInt)_session.Research.GetResearchPoints(item));

            foreach (var tech in _researchedTech)
                _researchPoints[tech.Faction.Id.Value] = Math.Max(0, _researchPoints[tech.Faction.Id.Value] - Charged(tech));

            foreach (var tech in _researchedTech)
                if (IsAvailabe(tech, true))
                    _availableTech.Add(tech);
	    }

	    protected override void OnSessionCreated()
	    {
            // 140101 saves already beyond first contact get the initial chart once.
            // No historical stars are counted.
            BeginFourSpaceSurvey();
        }

        // These markers belong to the running save. No timestamp, UI, movie, or
        // optional item quest can issue a grant. A scan that merely reveals the map
        // is not a survey. 31 positive bits per word, disjoint from story/receipts.
        private const int SurveyIntroKey = -2102262170;
        private const int SurveyCountKey = -2102262171;
        private const int SurveyBitmapStart = -2102000000;
        private int _flightFrom = -1, _flightTo = -1;
        private bool _surveyBusy;

        internal bool FourSpaceArchiveOpen => _session.CommonObjects?.GetIntValue(SurveyIntroKey) == 1;
        internal int SurveyCount => FourSpaceArchiveOpen ? Math.Max(0, _session.CommonObjects.GetIntValue(SurveyCountKey)) : 0;

        private static bool ContactReached(global::Domain.Quests.ThreeBodyMainlineFlow.Node current)
        {
            return current is SurveyNode.FourSpace or SurveyNode.ReturnerOffer or SurveyNode.RememberChoice
                or SurveyNode.RefuseConfirm or SurveyNode.ReturnerFight or SurveyNode.NewUniverse
                or SurveyNode.NewUniverseGift or SurveyNode.MemoryPreserved or SurveyNode.Sovereign
                or SurveyNode.ParallelTimeline;
        }

        internal bool IsArchiveOrder(ITechnology item, Faction workshop)
        {
            return workshop != null && workshop.Id.Value != 27 && item?.Faction?.Id.Value == 27 &&
                FourSpaceArchiveOpen && ThreeBodyBlueprintBook.Match(item, out _) && HasOwnRecord(item);
        }

        internal IEnumerable<ITechnology> WorkshopDesigns(Faction workshop)
        {
            // Existing native workshop rules are unchanged. Projecting a Four-Space
            // design requires actual research; receiving a hull does not grant its plan.
            return _technologies.All.Where(t => IsTechResearched(t) &&
                (t.Faction == workshop || t.Faction == Faction.Empty || IsArchiveOrder(t, workshop)));
        }

        internal void BeginFourSpaceSurvey()
        {
            try
            {
                if (_session.CommonObjects == null || FourSpaceArchiveOpen ||
                    !ContactReached(global::Gui.StarMap.MainlineStoryRuntime.Read(_session).Current)) return;
                CreditSurvey(0, 0, 30);
            }
            catch (Exception error) { UnityEngine.Debug.LogException(error); }
        }

        internal void ArmSurveyFlight(int from, int destination)
        {
            _flightFrom = _flightTo = -1;
            try
            {
                var map = _session.StarMap;
                if (map == null || destination <= 0 || from < 0 || from == destination ||
                    !FourSpaceArchiveOpen || map.PlayerPosition != from) return;
                var before = map.GetEnemy(destination);
                if (before != StarOccupant.Unknown && before != StarOccupant.Agressive) return;
                _flightFrom = from;
                _flightTo = destination;
            }
            catch (Exception error) { UnityEngine.Debug.LogException(error); }
        }

        internal void OnSurveyArrival(int star)
        {
            if (_flightTo != star) _flightFrom = _flightTo = -1;
        }

        internal void OnSurveySecured(int star)
        {
            if (star <= 0 || star != _flightTo || _surveyBusy) return;
            try
            {
                var map = _session.StarMap;
                if (map == null || map.PlayerPosition != star || map.LastPlayerPosition != _flightFrom ||
                    !FourSpaceArchiveOpen) return;
                var after = map.GetEnemy(star);
                if (after != StarOccupant.Passive && after != StarOccupant.Empty) return;
                _flightFrom = _flightTo = -1;
                int n = checked(SurveyCount + 1);
                int gain = 2 + (n == 3 ? 10 : n == 6 ? 15 : n == 10 ? 20 : 0);
                CreditSurvey(star, n, gain);
            }
            catch (Exception error) { UnityEngine.Debug.LogException(error); }
        }

        private void CreditSurvey(int star, int count, int amount)
        {
            if (_surveyBusy || !_researchPoints.ContainsKey(27)) return;
            var entry = _technologies.All.FirstOrDefault(t => t.Data.Id.Value == 499);
            if (!ThreeBodyBlueprintBook.Match(entry, out _)) return;
            var faction = entry.Faction;
            var mem = _session.CommonObjects;
            int key = star == 0 ? SurveyIntroKey : SurveyBitmapStart + star / 31;
            int mask = star == 0 ? 1 : 1 << (star % 31);
            int bits = mem.GetIntValue(key);
            if ((bits & mask) != 0) return;
            int oldCount = mem.GetIntValue(SurveyCountKey);
            int balance = _researchPoints[27], gross = _session.Research.GetResearchPoints(faction);
            int updated = checked(gross + amount), available = checked(balance + amount);
            _surveyBusy = true;
            try
            {
                try
                {
                    mem.SetIntValue(key, bits | mask);
                    if (star != 0) mem.SetIntValue(SurveyCountKey, count);
                    _session.Research.SetResearchPoints(faction, updated);
                    _researchPoints[27] = available;
                }
                catch
                {
                    _researchPoints[27] = balance;
                    _session.Research.SetResearchPoints(faction, gross);
                    mem.SetIntValue(SurveyCountKey, oldCount);
                    mem.SetIntValue(key, bits);
                    throw;
                }
                // Notifications run only after all in-memory save state is consistent.
                _messenger.Broadcast(EventType.TechPointsChanged);
            }
            finally { _surveyBusy = false; }
        }

        internal string SurveyHint()
        {
            if (!FourSpaceArchiveOpen) return "会合后开启测绘，可在各地工坊委托制造";
            int n = SurveyCount;
            string prize = n < 3 ? "3 星 +10" : n < 6 ? "6 星 +15" : n < 10 ? "10 星 +20" : "里程碑已完成";
            return $"测绘 {n}  ·  新星系 +2  ·  {prize}";
        }

		private bool IsAvailabe(ITechnology technology, bool recursive)
        {
            if (technology == null || technology.Special)
                return false;
            // A legitimately learned blueprint predating the new prerequisites remains usable.
            if (_researchedTech.Contains(technology) && ThreeBodyBlueprintBook.Match(technology, out _))
                return true;

			foreach (var item in technology.Requirements)
			{
				if (!_researchedTech.Contains(item) && HasOtherArchive(item))
                {
                    // Equivalence covers only the product, never the local platform chain.
                    if (!IsAvailabe(item, recursive)) return false;
                    continue;
                }
                if (!_availableTech.Contains(item) && !recursive)
					return false;
				if (!_researchedTech.Contains(item))
					return false;
				if (!IsAvailabe(item, recursive))
					return false;
			}

			return true;
		}

        private List<ITechnology> BuildResearchPath(ITechnology technology)
        {
            var result = new List<ITechnology>();
            var visiting = new HashSet<ITechnology>();
            var visited = new HashSet<ITechnology>();
            return AppendResearchPath(technology, visiting, visited, result) ? result : null;
        }

        private bool AppendResearchPath(
            ITechnology technology,
            HashSet<ITechnology> visiting,
            HashSet<ITechnology> visited,
            List<ITechnology> result)
        {
            if (technology == null) return false;
            if (_researchedTech.Contains(technology))
                return true;
            if (visiting.Contains(technology) || technology.Special)
                return false;
            if (visited.Contains(technology))
                return true;

            visiting.Add(technology);

            foreach (var requirement in technology.Requirements)
                if (!AppendResearchPath(requirement, visiting, visited, result))
                    return false;

            visiting.Remove(technology);
            visited.Add(technology);
            if (!HasOtherArchive(technology)) result.Add(technology);
            return true;
        }

		private void CheckConsistency()
		{
			foreach (var item in _researchedTech)
			{
				if (_availableTech.Contains(item))
					continue;
				if (IsAvailabe(item, true))
					_availableTech.Add(item);
			}
		}

		private HashSet<ITechnology> _researchedTech = new HashSet<ITechnology>();
		private HashSet<ITechnology> _availableTech = new HashSet<ITechnology>();
		private Dictionary<int, ObscuredInt> _researchPoints = new Dictionary<int, ObscuredInt>();
        private readonly IDatabase _database;
        private readonly ISessionData _session;
	    private readonly IMessengerContext _messenger;
	    private readonly ITechnologies _technologies;
	}
}
