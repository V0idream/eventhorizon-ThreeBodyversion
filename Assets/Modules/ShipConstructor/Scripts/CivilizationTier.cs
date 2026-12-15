using Constructor.Ships;

namespace Constructor
{
    /// <summary>Compatibility for the six progression civilizations, by original hull.</summary>
    public static class CivilizationTier
    {
        public static int HullTier(IShipModel hull)
        {
            if (hull == null) return 0;
            // A disguise, a captured ship or a preset's build allegiance must not change rank.
            var native = hull.OriginalShip?.Faction ?? hull.Faction;
            return NativeFactionTier(native?.Id.Value);
        }

        // Runtime specifications expose the physical DB hull rather than IShipModel.
        public static int NativeFactionTier(int? faction)
        {
            return faction switch
            {
                21 => 1, 22 => 2, 23 or 25 => 3, 24 or 27 => 4,
                _ => 0 // other fleets, original content and the unique story reward
            };
        }

        public static int PlatformTier(int id) => CivilizationPlatform.PlatformCells(id) switch
        {
            4 => 1, 6 => 2, 9 => 3, 16 => 4, _ => 0
        };

        // Component and satellite identifiers are disjoint domains (e.g. S980 vs #980).
        // Keep the eleven retired modules on their original technology level forever.
        public static int DeviceTier(int id) => id switch
        {
            1042 => 1,
            1045 or 1047 => 2,
            1048 or 1049 or 1052 or 1053 or 1055 => 3,
            1060 or 1061 or 1063 => 4,
            _ => CivilizationPlatform.DeviceCells(id) switch
            {
                4 => 1, 6 => 2, 9 => 3, 16 => 4, _ => 0
            }
        };

        public static bool CanLaunch(IShipModel hull, int satelliteId)
            => Allows(hull, PlatformTier(satelliteId));
        public static bool CanEquip(IShipModel hull, int componentId)
            => Allows(hull, DeviceTier(componentId));

        private static bool Allows(IShipModel hull, int required)
        {
            if (hull == null) return false;
            if (required == 0) return true;
            int available = HullTier(hull);
            return available == 0 || required <= available;
        }

        public static string Reason(int required) => required switch
        {
            1 => "需要一阶及以上母舰",
            2 => "需要二阶及以上母舰",
            3 => "需要三阶及以上母舰",
            4 => "需要四阶母舰",
            _ => string.Empty
        };
    }
}
