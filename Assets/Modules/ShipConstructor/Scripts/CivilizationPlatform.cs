using Constructor.Ships;
using Constructor.Satellites;
using GameDatabase.Enums;
using GameDatabase.Model;
using GameDatabase.DataModel;

namespace Constructor
{
    // Ownership and unlocks live in the database/inventory. A carrier only
    // limits what it can launch; the mounted orange mask determines the fit.
    public static class CivilizationPlatform
    {
        public static int PlatformCells(int id)
        {
            switch (id)
            {
                case 950: case 961: case 962: case 963: return 4;
                case 964: case 952: case 966: case 967: return 6;
                case 968: case 969: case 953: case 971:
                case 972: case 973: case 954: case 975: return 9;
                case 976: case 977: case 978: case 955:
                case 980: case 981: case 957: case 983: return 16;
                default: return 0;
            }
        }

        public static int DeviceCells(int id)
        {
            switch (id)
            {
                case 1040: case 1041: case 1043: case 1080: case 1081: return 4;
                case 1044: case 949: case 965: return 6;
                case 966: case 1051: case 311:
                case 980: case 1091: return 9;
                case 1056: case 1057: case 1058: case 997:
                case 1029: case 1090: return 16;
                default: return 0;
            }
        }

        public const int PrismPlateId = 1060;
        public const int LateralDeflectionId = 1061;
        public const int StabilityRingId = 1063;

        // These immutable ids moved off the science platforms. Keep the
        // platform id and component id namespaces separate (e.g. S952 vs #952).
        public static bool IsRetiredBayFit(Satellite platform, int componentId)
        {
            if (platform == null || PlatformCells(platform.Id.Value) == 0) return false;
            switch (componentId)
            {
                case 1042: case 1045: case 1047: case 1048:
                case 1049: case 1052: case 1053: case 1055:
                case PrismPlateId: case LateralDeflectionId: case StabilityRingId: return true;
                default: return false;
            }
        }

        public static bool Accepts(IShipModel hull, Satellite platform)
        {
            if (hull == null || hull.ShipType == ShipType.Starbase || platform == null) return false;
            if (!CivilizationTier.CanLaunch(hull, platform.Id.Value)) return false;
            if (!platform.IsSuitable(hull.MaxSatelliteSize, hull.MaxSatelliteModelSize)) return false;
            int expected = PlatformCells(platform.Id.Value);
            return expected == 0 || HasOrangeFootprint(platform.Layout, expected);
        }

        // Validate the real grid rather than treating total area as a shape.
        // In particular the 2 x 3 platform occupies two columns of a 3 x 3 canvas.
        private static bool HasOrangeFootprint(Layout bay, int expected)
        {
            if (bay.CellCount != expected) return false;
            int width = expected == 4 || expected == 6 ? 2 : expected == 9 ? 3 : 4;
            int height = expected / width;
            if (bay.Size < height) return false;
            for (int y = 0; y < height; ++y)
            for (int x = 0; x < width; ++x)
                if ((CellType)bay[x, y] != CellType.Special) return false;
            return true;
        }

        // Load, presets and battle reconstruction agree with the editor,
        // including old half-turned 2 x 3 parts anchored one cell to the left.
        // No temporary rotated layout is allocated on the reconstruction path.
        public static bool Fits(IShipModel hull, Satellite platform, IntegratedComponent component)
        {
            if (component == null || component.Info.Data == null) return false;
            var part = component.Info.Data;
            // A retired item still in a legacy bay is inert until recovered.
            if (!CivilizationTier.CanEquip(hull, part.Id.Value)) return false;
            if (platform != null && !CivilizationTier.CanLaunch(hull, platform.Id.Value)) return false;
            if (IsRetiredBayFit(platform, part.Id.Value)) return false;
            int cells = DeviceCells(part.Id.Value);
            if (cells == 0) return true;
            if (platform == null || cells != PlatformCells(platform.Id.Value) || !Accepts(hull, platform)) return false;
            var template = part.Layout;
            var bay = platform.Layout;
            if (part.CellType != CellType.Special || template.CellCount != cells) return false;
            int n = template.Size - 1;
            int turns = component.Rotation & 3;
            for (int y = 0; y <= n; ++y)
            for (int x = 0; x <= n; ++x)
            {
                if ((CellType)template[x, y] == CellType.Empty) continue;
                int col = x, row = y;
                switch (turns)
                {
                    case 1: col = n - y; row = x; break;
                    case 2: col = n - x; row = n - y; break;
                    case 3: col = y; row = n - x; break;
                }
                // Empty padding is ignored. Each real cell needs orange support.
                if ((CellType)bay[col + component.X, row + component.Y] != CellType.Special)
                    return false;
            }
            return true;
        }
    }
}
