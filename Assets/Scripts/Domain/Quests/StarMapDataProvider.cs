using Session;
using System;
using System.Collections.Generic;
using Galaxy.StarContent;
using GameModel;
using GameServices.Random;

namespace Domain.Quests
{
    public class StarMapDataProvider : IStarMapDataProvider, IPlayerDataProvider
    {
        private readonly SessionDataLoadedSignal _sessionDataLoadedSignal;
        private readonly ISessionData _session;
        private readonly RegionMap _regionMap;
		private readonly Occupants _occupants;
		private readonly IRandom _random;

		private StarDataProvider _currentStar;
        private StarDataProvider _lastStar;

        public StarMapDataProvider(
            ISessionData session,
			Occupants occupants,
            RegionMap regionMap,
            IRandom random,
            SessionDataLoadedSignal sessionDataLoadedSignal)
        {
            _session = session;
			_occupants = occupants;
            _regionMap = regionMap;
			_random = random;
            _sessionDataLoadedSignal = sessionDataLoadedSignal;
            _sessionDataLoadedSignal.Event += OnSessionDataLoaded;
        }

        public IStarDataProvider CurrentStar
        {
            get
            {
                var id = _session.StarMap.PlayerPosition;
                if (_currentStar != null && _currentStar.Id == id) 
                    return _currentStar;

                return _currentStar = new StarDataProvider(id, _occupants, _regionMap, _session.Game.Seed);
            }
        }

        public IStarDataProvider GetStarData(int id)
        {
            if (_lastStar != null && _lastStar.Id == id) 
                return _lastStar;

            return _lastStar = new StarDataProvider(id, _occupants, _regionMap, _session.Game.Seed);
        }

        public int RandomStarAtDistance(int centerStarId, int distance, Random random)
        {
            return GameModel.StarLayout.GetAdjacentStars(centerStarId, distance).RandomElement(random);
        }

		public IEnumerable<int> GetStarsAtDistance(int centerStarId, int distance)
		{
			return GameModel.StarLayout.GetAdjacentStars(centerStarId, distance);
		}

		public bool HasHive(int starId)
		{
			// StarData reserves the handcrafted inner systems and region home stars
			// before evaluating the deterministic 600..649 hive range. Mirror that
			// rule here so quest beacons always point to a real, selectable hive.
			if (starId < 24)
				return false;

			var star = GetStarData(starId);
			if (star?.Region == null || star.Region.IsHome ||
				star.Region.Faction == null || star.Region.Faction.Id.Value == 0)
				return false;

			var value = _random.RandomInt(starId, 1000);
			return value >= 600 && value < 650;
		}

        public IEnumerable<IRegionDataProvider> GetRegionsNearby(int centerStarId, int minDistance, int maxDistance)
        {
            List<GameModel.Region> regions = new();
            _regionMap.GetAdjacentRegions(centerStarId, minDistance, maxDistance, regions);

            foreach (var item in regions)
                yield return new RegionDataProvider(item);
        }

        public int FindFactionStarbase(int originStarId, int factionId, int seed, int stage,
            ICollection<int> excluded)
        {
            var random = new Random(unchecked(seed ^ (factionId * 65537) ^ (stage * 7919)));
            StarLayout.IdToPosition(originStarId, out var originX, out var originY);
            originX -= ((originX % 6) + 6) % 6;
            originY -= ((originY % 4) + 4) % 4;
            var best = -1;
            var bestDistance = int.MaxValue;
            for (var attempt = 0; attempt < 4096; attempt++)
            {
                var x = originX + random.Next(-240, 241) * 6;
                var y = originY + random.Next(-360, 361) * 4;
                var candidate = StarLayout.PositionToId(x, y);
                var distance = StarLayout.Distance(originStarId, candidate);
                if (distance < 500 || distance > 1200 || excluded.Contains(candidate))
                    continue;
                var region = GetStarData(candidate).Region;
                if (region == null || region.HomeStarId != candidate || region.IsCaptured ||
                    region.Faction == null || region.Faction.Id.Value != factionId)
                    continue;
                if (distance < bestDistance)
                {
                    best = candidate;
                    bestDistance = distance;
                    if (bestDistance < 560) break;
                }
            }
            return best;
        }

        private void OnSessionDataLoaded()
        {
            _currentStar = null;
            _lastStar = null;
        }
    }
}
