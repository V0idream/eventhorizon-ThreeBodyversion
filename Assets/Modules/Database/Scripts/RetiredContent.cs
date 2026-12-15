using System.Collections.Generic;
using System.Linq;
using GameDatabase.DataModel;

namespace GameDatabase
{
    public partial class Database
    {
        // Lookups by saved item ID must continue to resolve. Enumeration is for
        // discovery (research, trade, quick battles, drops, recruitment, etc.).
        // Do not hide unrelated mod data which happens to reuse a numeric ID.
        private bool HasRetiredTable => _shipMap.TryGetValue(11040, out var first) &&
            first.Name == "$GraveyardChime" && first.Faction?.Id.Value == 26;

        private IEnumerable<Faction> Published(IEnumerable<Faction> rows) =>
            HasRetiredTable ? rows.Where(item => item.Id.Value != 26) : rows;
        private IEnumerable<Ship> Published(IEnumerable<Ship> rows) =>
            HasRetiredTable ? rows.Where(item => item.Id.Value < 11040 || item.Id.Value > 11044) : rows;
        private IEnumerable<ShipBuild> Published(IEnumerable<ShipBuild> rows) =>
            HasRetiredTable ? rows.Where(item => item.Id.Value < 1145160 || item.Id.Value > 1145164) : rows;
        private IEnumerable<Satellite> Published(IEnumerable<Satellite> rows) =>
            HasRetiredTable ? rows.Where(item => item.Id.Value != 956) : rows;
        private IEnumerable<SatelliteBuild> Published(IEnumerable<SatelliteBuild> rows) =>
            HasRetiredTable ? rows.Where(item => item.Id.Value != 956) : rows;
        private IEnumerable<Technology> Published(IEnumerable<Technology> rows) =>
            HasRetiredTable ? rows.Where(item => item.Id.Value < 483 || item.Id.Value > 498) : rows;
        private IEnumerable<Component> Published(IEnumerable<Component> rows) =>
            HasRetiredTable ? rows.Where(item => item.Id.Value < 1010 || item.Id.Value > 1019) : rows;
        private IEnumerable<Device> Published(IEnumerable<Device> rows) =>
            HasRetiredTable ? rows.Where(item => item.Id.Value < 921 || item.Id.Value > 922) : rows;
        private IEnumerable<ComponentStats> Published(IEnumerable<ComponentStats> rows) =>
            HasRetiredTable ? rows.Where(item => item.Id.Value < 980 || item.Id.Value > 989) : rows;
        private IEnumerable<Weapon> Published(IEnumerable<Weapon> rows) =>
            HasRetiredTable ? rows.Where(item => item.Id.Value < 169 || item.Id.Value > 172) : rows;
        private IEnumerable<Ammunition> Published(IEnumerable<Ammunition> rows) =>
            HasRetiredTable ? rows.Where(item => item.Id.Value < 927 || item.Id.Value > 930) : rows;
    }
}
