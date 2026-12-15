using System;
using System.Collections.Generic;
using System.Linq;
using GameModel;
using Session;
using UnityEngine;

namespace Galaxy.StarContent
{
    /// <summary>
    /// Star-cell ownership is separate from procedural regions: station shops,
    /// quests and native fleets keep their identity when political borders move.
    /// Negative CommonObjects keys are reserved here; normal challenge keys are
    /// nonnegative star IDs. Thus territory travels with exports and save slots.
    /// </summary>
    public sealed class StationTerritories
    {
        private const int Header = -1900000000;
        private readonly ISessionData _session;
        private readonly RegionMap _map;
        private readonly Dictionary<int, int> _owners = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _groups = new Dictionary<int, int>();
        private readonly HashSet<int> _initializedStations = new HashSet<int>();
        public const string PlayerFactionName = "天外来客";
        public static Color PlayerColor => ReUI.ReUIPalette.ThemeColor;
        public int Revision { get; private set; }
        public int PendingSource { get; private set; }
        public int PendingTarget { get; private set; }
        public int LastExpansion { get; private set; }
        public IEnumerable<int> OwnedStars => _owners.Keys;

        public StationTerritories(ISessionData session, RegionMap map)
        {
            _session = session;
            _map = map;
            var data = session.CommonObjects;
            var count = data.GetIntValue(Header);
            if (count < 0 || count > 1000000) throw new InvalidOperationException("Invalid territory save length");
            for (int i = 0; i < count; i++)
            {
                int star = data.GetIntValue(Header + 10 + i * 3);
                int owner = data.GetIntValue(Header + 11 + i * 3);
                int group = data.GetIntValue(Header + 12 + i * 3);
                if (star > 0 && owner > Region.PlayerHomeRegionId)
                {
                    _owners[star] = owner;
                    _groups[owner] = group > Region.PlayerHomeRegionId ? group : owner;
                }
            }
            PendingSource = data.GetIntValue(Header + 1);
            PendingTarget = data.GetIntValue(Header + 2);
            Revision = 1;
        }

        public void EnsureStation(Region station)
        {
            if (station.Id <= Region.PlayerHomeRegionId || !station.IsCaptured) return;
            if (!_initializedStations.Add(station.Id)) return;
            bool changed = !_owners.TryGetValue(station.HomeStar, out int owner) || owner != station.Id;
            _owners[station.HomeStar] = station.Id;
            if (!_groups.ContainsKey(station.Id)) _groups[station.Id] = station.Id;
            // Mark initialized before querying native regions: RegionMap calls
            // EnsureStation while resolving stars, including this same station.
            for (int radius = 1; radius <= station.Size; radius++)
                foreach (int star in StarLayout.GetAdjacentStars(station.HomeStar, radius))
                    if (_map.GetStarRegion(star).Id == station.Id && !_owners.ContainsKey(star))
                    {
                        _owners[star] = station.Id;
                        changed = true;
                    }
            if (changed) Save();
        }

        public void CaptureChanged(Region station)
        {
            if (station.IsCaptured) EnsureStation(station);
            else
            {
                foreach (int star in _owners.Where(p => p.Value == station.Id).Select(p => p.Key).ToArray())
                    _owners.Remove(star);
                _groups.Remove(station.Id);
                _initializedStations.Remove(station.Id);
                if (PendingSource == station.Id || PendingTarget == station.Id) PendingSource = PendingTarget = 0;
                Save();
            }
        }

        public int Owner(int star)
        {
            // Also migrates captured stations from older saves lazily.
            var native = _map.GetStarRegion(star);
            return _owners.TryGetValue(star, out int owner) ? owner : 0;
        }

        public int Group(int station) => _groups.TryGetValue(station, out int group) ? group : station;
        public bool IsOwned(int star) => Owner(star) > Region.PlayerHomeRegionId;
        public int CellCount(int station) => _owners.Count(p => Group(p.Value) == Group(station));

        public int StationCellCount(int station)
        {
            EnsureStation(_map[station]);
            NormalizeConnectedOwnership();
            return _owners.Count(p => p.Value == station);
        }
        public int ExtraSystems(int station) => Math.Max(0, StationCellCount(station) - 1);
        public decimal OutputMultiplier(int station) => 1m + ExtraSystems(station) / 10m;

        // Carry fractional tenths in the save, separately for each station and
        // output kind (credits, stars, research). No daily bonus is rounded away.
        public int CollectOutput(int station, int baseAmount, int kind)
        {
            if (baseAmount <= 0) return 0;
            if (station <= Region.PlayerHomeRegionId) return baseAmount;
            int key = checked(-1700000000 + station * 3 + kind);
            long tenths = (long)baseAmount * (10L + ExtraSystems(station)) +
                _session.CommonObjects.GetIntValue(key);
            _session.CommonObjects.SetIntValue(key, (int)(tenths % 10));
            return (int)Math.Min(int.MaxValue, tenths / 10);
        }

        // Centers and outer cells share one continuous political outline.
        // Station markers identify the centers without cutting the territory.
        public int BorderId(int star)
        {
            int owner = Owner(star);
            if (owner > 0) return -Group(owner);
            var native = _map.GetStarRegion(star);
            return native.IsCaptured && native.Id != Region.PlayerHomeRegionId ? 0 : native.Id;
        }

        public Color MapColor(int star)
        {
            if (IsOwned(star)) return PlayerColor;
            var native = _map.GetStarRegion(star);
            if (native.Id == Region.PlayerHomeRegionId) return PlayerColor;
            return native.IsCaptured && native.Id != Region.PlayerHomeRegionId
                ? new Color(0.5f, 0.55f, 0.6f) : (Color)native.Faction.Color;
        }

        public bool IsEnemy(Region region) => region.Id > Region.PlayerHomeRegionId &&
            !region.IsCaptured && !region.IsPirateBase &&
            region.Faction.Id.Value != Region.StarshipEarthFactionId && region.Relations <= 25;

        public List<Region> AttackTargets(int station)
        {
            var source = _map[station];
            if (station <= Region.PlayerHomeRegionId || !source.IsCaptured || PendingTarget > 0)
                return new List<Region>();
            EnsureStation(source);
            var targets = new Dictionary<int, Region>();
            foreach (int cell in _owners.Where(p => Group(p.Value) == Group(station)).Select(p => p.Key).ToArray())
                foreach (int next in StarLayout.GetAdjacentStars(cell))
                {
                    if (Owner(next) > 0) continue;
                    var region = _map.GetStarRegion(next);
                    if (IsEnemy(region)) targets[region.Id] = region;
                }
            return targets.Values.OrderBy(r => r.Id).ToList();
        }

        public bool CanAttack(int source, int target) => AttackTargets(source).Any(r => r.Id == target);

        public int ExpandAfterDefense(int station, System.Random random)
        {
            var source = _map[station];
            LastExpansion = 0;
            if (station <= Region.PlayerHomeRegionId || !source.IsCaptured) return 0;
            EnsureStation(source);
            NormalizeConnectedOwnership();
            int amount = random.Next(2) == 0 ? 1 : 3;
            for (int i = 0; i < amount; i++)
            {
                var frontier = new HashSet<int>();
                foreach (int cell in _owners.Where(p => p.Value == station).Select(p => p.Key).ToArray())
                    foreach (int next in StarLayout.GetAdjacentStars(cell))
                    {
                        if (Owner(next) > 0 || next == 0) continue;
                        var region = _map.GetStarRegion(next);
                        // Occupied enemy or friendly systems require diplomacy
                        // or station capture; defense never steals their cells.
                        if (region.Id == 0 || (region.IsCaptured && region.Id != Region.PlayerHomeRegionId))
                            frontier.Add(next);
                    }
                if (frontier.Count == 0) break;
                int nearest = frontier.Min(id => StarLayout.Distance(source.HomeStar, id));
                var candidates = frontier.Where(id => StarLayout.Distance(source.HomeStar, id) == nearest).OrderBy(id => id).ToArray();
                _owners[candidates[random.Next(candidates.Length)]] = station;
                LastExpansion++;
            }
            Save();
            return LastExpansion;
        }

        public void BeginVictoryChoice(int source, int target)
        {
            if (!_map[source].IsCaptured || source <= 1 || target <= 1) return;
            _map[target].IsCaptured = true;
            EnsureStation(_map[target]);
            PendingSource = source;
            PendingTarget = target;
            Save();
        }

        public void ResolveVictory(bool merge)
        {
            if (PendingTarget <= 1) return;
            var target = _map[PendingTarget];
            var source = _map[PendingSource];
            if (merge && source.IsCaptured && target.IsCaptured)
            {
                int targetGroup = Group(target.Id), sourceGroup = Group(source.Id);
                foreach (int owner in _groups.Keys.ToArray())
                    if (Group(owner) == targetGroup) _groups[owner] = sourceGroup;
                _groups[target.Id] = sourceGroup;
                // Both stations already own their full native region. Merging
                // changes shared borders, not per-station production ownership.
            }
            PendingSource = PendingTarget = 0;
            NormalizeConnectedOwnership();
            Save();
        }

        private bool _normalizing;
        private int _normalizedRevision = -1;
        public void NormalizeConnectedOwnership()
        {
            if (_normalizing || _normalizedRevision == Revision) return;
            _normalizing = true;
            try
            {
                // Multi-source flood fill assigns merged cells to a reachable
                // central station. Each cell has exactly one production owner.
                var centers = _groups.Keys.ToArray().Select(id => _map[id])
                    .Where(r => r.IsCaptured).OrderBy(r => r.Id).ToArray();
                var visited = new HashSet<int>();
                var queue = new Queue<KeyValuePair<int, int>>();
                foreach (var center in centers)
                {
                    visited.Add(center.HomeStar);
                    queue.Enqueue(new KeyValuePair<int, int>(center.HomeStar, center.Id));
                }
                bool changed = false;
                while (queue.Count > 0)
                {
                    var item = queue.Dequeue();
                    foreach (int next in StarLayout.GetAdjacentStars(item.Key))
                    {
                        if (!_owners.TryGetValue(next, out int owner) || Group(owner) != Group(item.Value) || !visited.Add(next)) continue;
                        if (owner != item.Value) { _owners[next] = item.Value; changed = true; }
                        queue.Enqueue(new KeyValuePair<int, int>(next, item.Value));
                    }
                }
                if (changed) Save();
            }
            finally { _normalizing = false; _normalizedRevision = Revision; }
        }

        private void Save()
        {
            var data = _session.CommonObjects;
            int i = 0;
            foreach (var pair in _owners.OrderBy(p => p.Key))
            {
                data.SetIntValue(Header + 10 + i * 3, pair.Key);
                data.SetIntValue(Header + 11 + i * 3, pair.Value);
                data.SetIntValue(Header + 12 + i * 3, Group(pair.Value));
                i++;
            }
            data.SetIntValue(Header, i);
            data.SetIntValue(Header + 1, PendingSource);
            data.SetIntValue(Header + 2, PendingTarget);
            Revision++;
        }
    }
}
