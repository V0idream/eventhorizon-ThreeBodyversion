using System.Linq;
using Session;
using Session.Content;

namespace GameServices.Player
{
    // These are private curriculum ids, not Database.Technology entries. No blueprints,
    // native skill points or global preferences are awarded by selecting a doctrine.
    internal enum Trial
    {
        None = 0,
        Survey = 22101, Listen = 22102, Interrupt = 22103,
        Charts = 22201, Reserve = 22202, Pathfinder = 22203,
        Lattice = 22301, Deflect = 22302, Anneal = 22303
    }

    internal static class ThreeBodyResearch
    {
        internal static readonly Trial[] Roots = { Trial.Survey, Trial.Charts, Trial.Lattice };

        // Exactly one value per branch in the existing save-local int dictionary.
        private static int Key(Trial root)
        {
            switch (root)
            {
                case Trial.Survey: return -2102262000;
                case Trial.Charts: return -2102262001;
                case Trial.Lattice: return -2102262002;
                default: return 0;
            }
        }

        internal static Trial Root(Trial id)
        {
            switch (id)
            {
                case Trial.Survey:
                case Trial.Listen:
                case Trial.Interrupt: return Trial.Survey;
                case Trial.Charts:
                case Trial.Reserve:
                case Trial.Pathfinder: return Trial.Charts;
                case Trial.Lattice:
                case Trial.Deflect:
                case Trial.Anneal: return Trial.Lattice;
                default: return Trial.None;
            }
        }

        internal static int Technology(Trial id)
        {
            switch (id)
            {
                case Trial.Survey: return 396;     // Alpha
                case Trial.Listen: return 570;     // Sophon Shutter
                case Trial.Interrupt: return 418;  // Sophon Launcher
                case Trial.Charts: return 391;
                case Trial.Reserve: return 399;
                case Trial.Pathfinder: return 405;
                case Trial.Lattice: return 392;
                case Trial.Deflect: return 420;
                case Trial.Anneal: return 417;     // Mother's Tears reward only
                default: return 0;
            }
        }

        internal static bool Foundation(Trial root)
        {
            switch (root)
            {
                case Trial.Survey: return ThreeBodySkillState.AdvancedRadarUnlocked;
                case Trial.Charts: return ThreeBodySkillState.HyperspaceEngineUnlocked;
                case Trial.Lattice: return ThreeBodySkillState.CollaborativeCombatUnlocked;
                default: return false;
            }
        }

        private static bool Has(IResearchData research, Trial id)
        {
            return research != null && Technology(id) != 0 && research.Technologies.Contains(Technology(id));
        }

        private static Trial Stored(ICommonObjectData store, Trial root)
        {
            if (store == null || Key(root) == 0) return Trial.None;
            var value = (Trial)store.GetIntValue(Key(root));
            return Root(value) == root ? value : Trial.None;
        }

        internal static Trial Active(ISessionContent session, Trial root)
        {
            var saved = Stored(session?.CommonObjects, root);
            if (saved == Trial.None || !Foundation(root) || !Has(session.Research, root)) return Trial.None;
            // Losing a blueprint suspends its bonus, without deleting the player's choice.
            return saved == root || Has(session.Research, saved) ? saved : root;
        }

        internal static bool CanSelect(ISessionContent session, Trial id)
        {
            var root = Root(id);
            if (session?.CommonObjects == null || !Foundation(root) || !Has(session.Research, id)) return false;
            var current = Active(session, root);
            if (id == root) return current == Trial.None;
            return current != Trial.None && current != id;
        }

        internal static bool Select(ISessionContent session, Trial id)
        {
            if (!CanSelect(session, id)) return false;
            session.CommonObjects.SetIntValue(Key(Root(id)), (int)id);
            return true;
        }

        // The trade-offs (especially energy and travel time) are optional.
        // Standing down here must never go through the paid legacy reset.
        internal static bool StandDown(ISessionContent session, Trial id)
        {
            var root = Root(id);
            var current = Active(session, root);
            if (current == Trial.None || (id != root && id != current)) return false;
            session.CommonObjects.SetIntValue(Key(root), id == root ? 0 : (int)root);
            return true;
        }

        internal static bool HasSelections(ISessionContent session)
        {
            foreach (var root in Roots)
                if (Stored(session?.CommonObjects, root) != Trial.None) return true;
            return false;
        }

        internal static void Clear(ISessionContent session)
        {
            foreach (var root in Roots)
                if (Stored(session?.CommonObjects, root) != Trial.None)
                    session.CommonObjects.SetIntValue(Key(root), 0);
        }

        // Star-map preview and execution use the same quote. The fuel floor and
        // no-fuel flight rules belong to MotherShip, not this extension.
        internal static int Fuel(Trial mode, bool known, int required, int aboard)
        {
            return mode == Trial.Reserve && known && required >= 2 && aboard > 0 ? required - 1 : required;
        }

        internal static float TimeFactor(Trial mode, bool known, int required, int aboard)
        {
            if (aboard <= 0 || Root(mode) != Trial.Charts) return 1f;
            if (known) return mode == Trial.Reserve && required >= 2 ? 1.10f : 0.90f;
            return mode == Trial.Pathfinder && aboard - required >= 2 ? 0.75f : 1f;
        }
    }
}
