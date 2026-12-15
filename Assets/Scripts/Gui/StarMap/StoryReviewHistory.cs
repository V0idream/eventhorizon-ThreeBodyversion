using Session;
using Session.Content;
using Node = Domain.Quests.ThreeBodyMainlineFlow.Node;

namespace Gui.StarMap
{
    // Normal progress owns these receipts. Viewing an archive does not create, repair, migrate
    // or clear any save key. QuestData discards the final node once it records success, so
    // observe the actual branch on the way to Success and commit only *after* success.
    internal sealed class StoryReviewHistory
    {
        private const int FirstChoiceKey = -2102262160;
        private const int EndingsKey = -2102262164;

        private struct Pending
        {
            internal IQuestData Source;
            internal int Star, Seed;
            internal int Choice;
            internal bool AtSuccess;

            internal bool Matches(ISessionData session, int star, int seed)
            {
                return ReferenceEquals(Source, session.Quests) &&
                       Star == star && Seed == seed;
            }
        }

        private readonly Pending[] _pending = new Pending[4];

        // A resumed final page (notably the independent exchange) may go directly
        // to 900. Recover its previous node from this exact quest, never reputation.
        internal void BeforeTerminal(ISessionData session, int id, int star, int seed)
        {
            foreach (var previous in session.Quests.GetQuestProgress(id))
                if (previous.StarId == star && previous.Seed == seed && previous.ActiveNode != 900)
                    Observe(session, id, star, seed, previous.ActiveNode);
        }

        internal void Observe(ISessionData session, int id, int star, int seed, int node)
        {
            if (id < 205 || id > 208) return;
            int slot = id - 205;
            var p = _pending[slot];
            if (node == 5 || (id == 206 && (node == 35 || node == 42 || node == 43)) || !p.Matches(session, star, seed))
                p = new Pending { Source = session.Quests, Star = star, Seed = seed };

            int choice = Branch(id, node);
            if (choice != 0) p.Choice = choice;
            p.AtSuccess = node == 900;
            _pending[slot] = p;
        }

        private static int Branch(int id, int node)
        {
            switch (id)
            {
                case 205:
                    if (node == 170 || node == 180) return 1; // 歌者
                    if (node == 370 || node == 380) return 2; // 边缘
                    if (node == 690 || node == 700) return 3; // 独立航线
                    break;
                case 206:
                    if (node == 40) return 1;
                    if (node == 46 || node == 47 || node == 48) return 2;
                    break;
                case 207:
                    if (node == 41 || node == 42) return 1;
                    if (node == 51 || node == 52) return 2;
                    if (node == 61 || node == 62) return 3;
                    break;
                case 208:
                    if (node == 33 || node == 34) return 1;
                    if (node == 43 || node == 44) return 2;
                    if (node == 53 || node == 54) return 3;
                    break;
            }
            return 0;
        }

        internal void Finish(ISessionData session, int id, int star, bool success)
        {
            if (id < 205 || id > 208) return;
            int slot = id - 205;
            var p = _pending[slot];
            _pending[slot] = default;
            if (!success || !p.AtSuccess || p.Choice == 0 ||
                !p.Matches(session, star, p.Seed) ||
                session.Quests.GetQuestStatistics(id).CompletionCount != 1) return;

            int key = FirstChoiceKey - slot;
            if (session.CommonObjects.GetIntValue(key) == 0)
                session.CommonObjects.SetIntValue(key, p.Choice);
        }

        internal static int Choice(ISessionData session, int id)
        {
            if (id < 205 || id > 208 || !session.Quests.HasBeenCompleted(id)) return 0;
            int value = session.CommonObjects.GetIntValue(FirstChoiceKey - (id - 205));
            return value >= 1 && value <= (id == 206 ? 2 : 3) ? value : 0;
        }

        internal static int Ending(Node state)
        {
            switch (state)
            {
                case Node.NewUniverse:
                case Node.NewUniverseGift: return 1;
                case Node.MemoryPreserved: return 2;
                case Node.Sovereign: return 4;
                case Node.ParallelTimeline: return 8;
                default: return 0;
            }
        }

        // Include the previous ending when an older save revisits the crossroads. Previously
        // completed, unrecorded alternatives cannot be reconstructed from the epoch alone.
        internal static void RecordEnding(ISessionData session, Node from, Node to)
        {
            int bits = Ending(from) | Ending(to);
            if (bits == 0) return;
            int prior = session.CommonObjects.GetIntValue(EndingsKey);
            if ((prior & bits) != bits) session.CommonObjects.SetIntValue(EndingsKey, (prior & 15) | bits);
        }

        internal static int RecordedEndings(ISessionData session)
        {
            int bits = session.CommonObjects.GetIntValue(EndingsKey);
            return bits >= 0 && bits <= 15 ? bits : 0;
        }
    }
}

