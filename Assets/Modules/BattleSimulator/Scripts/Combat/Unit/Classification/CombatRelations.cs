using System;
using System.Collections.Generic;

namespace Combat.Component.Unit.Classification
{
    public static class CombatRelations
    {
        private static readonly Dictionary<long, bool> Relations = new();

        public static void SetRelation(int firstFaction, int secondFaction, bool allied)
        {
            Relations[Key(firstFaction, secondFaction)] = allied;
        }

        public static bool AreAllies(UnitType first, UnitType second)
        {
            if (first == null || second == null) return false;
            if (Combat.Component.Ship.Effects.FirewallCollapseEffect.TryResolve(first, second, out var forcedAllies))
                return forcedAllies;
            return AreAlliesBase(first, second);
        }

        // UI and player radar must continue to show the original battle
        // affiliation while Firewall Collapse temporarily rewires AI combat
        // relations. This deliberately ignores only that temporary override.
        public static bool AreEnemiesForDisplay(UnitType first, UnitType second)
        {
            if (first == null || second == null) return false;
            return !AreAlliesBase(first, second);
        }

        // Fleet assignment, not the civilization that supplied a hull, decides
        // combat teams. Read Side on demand: controlled craft and munitions
        // follow their owner, including reassignment. Explicit friendly fire
        // retains its original collision policy. No battle state is registered.
        private static bool IsCombatSide(UnitSide side) =>
            side == UnitSide.Player || side == UnitSide.Ally || side == UnitSide.Enemy;

        private static bool AreAlliesBase(UnitType first, UnitType second)
        {
            var left = first.Side;
            var right = second.Side;
            if (IsCombatSide(left) && IsCombatSide(right))
                return left.IsAlly(right);

            // Neutral, undefined and environmental contacts still use the
            // existing faction/explicit relationship fallback.
            if (first.FactionId == second.FactionId) return true;
            if (Relations.TryGetValue(Key(first.FactionId, second.FactionId), out var allied)) return allied;

            // Different factions only become allies through an explicit
            // battle-scoped invitation/relation. Strategic friendliness alone
            // must not suppress ordinary encounters.
            return false;
        }

        public static bool AreEnemies(UnitType first, UnitType second) => !AreAllies(first, second);

        private static long Key(int first, int second)
        {
            var min = Math.Min(first, second);
            var max = Math.Max(first, second);
            return ((long)min << 32) | (uint)max;
        }
    }
}
