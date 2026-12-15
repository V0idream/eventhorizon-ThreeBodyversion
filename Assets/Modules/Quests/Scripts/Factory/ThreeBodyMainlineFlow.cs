using System;

namespace Domain.Quests
{
    /// <summary>Save-compatible scripted branch core. No save, UI, fleet or scene side effects.</summary>
    public static class ThreeBodyMainlineFlow
    {
        public const int TrisolarisQuest = 211;
        public const int SingerEdgeQuest = 212;
        public const int FourSpaceQuest = 213;
        public const int ReturnersQuest = 214;
        public const string EndingNotice = "（以下选项均可回溯，不会实际删除存档。）";

        // Once published these are native QuestProgress node numbers; never renumber.
        public enum Node
        {
            Dormant = 0, Trisolaris = 110, TrisolarisFight = 115, Ceasefire = 117, Contacts = 118,
            SingerEdge = 120, SingerFight = 121, EdgeFight = 122,
            SingerAfterWar = 124, EdgeAfterWar = 125, EdgeDetour = 126, SignalA = 127, SignalB = 128, Rendezvous = 129, FourSpace = 130, ReturnerOffer = 140, RememberChoice = 141,
            RefuseConfirm = 142, ReturnerFight = 145,
            NewUniverse = 150, NewUniverseGift = 151, MemoryPreserved = 152,
            Sovereign = 153, ParallelTimeline = 154
        }

        public enum Command
        {
            Begin, EngageTrisolaris, Continue, JoinSinger, JoinEdge, ContinueFromFourSpace,
            Agree, Refuse, Back, ForgetMemory, KeepMemory, EngageReturners,
            Victory, Defeat, Retreat, ClaimGift, Revisit
        }

        // An adapter commits a successful transition together with its native effects exactly once.
        public enum Effect
        {
            None, StartTrisolaris, StartSingerFleet, StartEdgeFleet, StartReturnerFleet,
            GrantFlagshipOnce, MoveOnlyToStartingStar, RestoreBranchEntryStar
        }

        public readonly struct Snapshot
        {
            public readonly Node Current;
            public readonly int Epoch;
            public readonly int EntryStar;
            public readonly bool GiftClaimed;

            public Snapshot(Node current, int epoch, int entryStar, bool giftClaimed)
            {
                Current = current;
                Epoch = epoch;
                EntryStar = entryStar;
                GiftClaimed = giftClaimed;
            }

            public static Snapshot Empty => new Snapshot(Node.Dormant, 0, -1, false);
            public bool IsSovereign => Current == Node.Sovereign;
            public int DisplayRelation(int civilization, int native) => IsSovereign && civilization > 0 ? 999 : native;
            public bool IsFreeTrade(int civilization) => IsSovereign && civilization > 0;
            public bool IsTerminal => Current is Node.NewUniverse or Node.NewUniverseGift or Node.MemoryPreserved
                or Node.Sovereign or Node.ParallelTimeline;
        }

        public readonly struct Step
        {
            public readonly bool Allowed;
            public readonly Snapshot Next;
            public readonly Effect NativeEffect;
            public readonly int TargetStar;

            internal Step(bool allowed, Snapshot next, Effect effect = Effect.None, int targetStar = -1)
            {
                Allowed = allowed; Next = next; NativeEffect = effect; TargetStar = targetStar;
            }
        }

        public static Step Transition(Snapshot state, Command cmd, bool journeyComplete = false,
            int atStar = -1, int startingStar = -1, int battleEpoch = -1, int requiredStar = -1)
        {
            if (state.Epoch < 0 || !Enum.IsDefined(typeof(Node), state.Current)) return Deny(state);
            var n = state.Current;
            Step Move(Node next, Effect effect = Effect.None, bool claimed = false,
                bool isBattle = false, int? entry = null, int location = -1) =>
                isBattle && state.Epoch == int.MaxValue ? Deny(state) :
                new Step(true, new Snapshot(next, isBattle ? state.Epoch + 1 : state.Epoch,
                    entry ?? state.EntryStar, state.GiftClaimed || claimed), effect, location);

            if (cmd is Command.Victory or Command.Defeat or Command.Retreat)
            {
                // A result from another encounter, an earlier replay or a duplicate completion is ignored.
                if (battleEpoch <= 0 || battleEpoch != state.Epoch) return Deny(state);
                bool won = cmd == Command.Victory;
                return n switch
                {
                    Node.TrisolarisFight => Move(won ? Node.Ceasefire : Node.Trisolaris),
                    Node.SingerFight => Move(won ? Node.SingerAfterWar : Node.SingerEdge),
                    Node.EdgeFight => Move(won ? Node.EdgeAfterWar : Node.SingerEdge),
                    Node.ReturnerFight when won => Move(Node.Sovereign),
                    Node.ReturnerFight when cmd == Command.Defeat => Move(Node.ParallelTimeline),
                    Node.ReturnerFight => Move(Node.ReturnerOffer),
                    _ => Deny(state)
                };
            }

            if (cmd == Command.Revisit && state.IsTerminal)
                return n == Node.MemoryPreserved
                    ? state.EntryStar < 0 ? Deny(state) : Move(Node.ReturnerOffer, Effect.RestoreBranchEntryStar, entry: -1, location: state.EntryStar)
                    : Move(Node.ReturnerOffer, entry: -1);

            return (n, cmd) switch
            {
                (Node.Dormant, Command.Begin) when journeyComplete && atStar >= 0 => Move(Node.Trisolaris, entry: atStar),
                (Node.Trisolaris, Command.EngageTrisolaris) => Move(Node.TrisolarisFight, Effect.StartTrisolaris, isBattle: true),
                (Node.Ceasefire, Command.Continue) when requiredStar >= 0 && requiredStar == atStar => Move(Node.Contacts),
                (Node.Contacts, Command.Continue) => Move(Node.SingerEdge),
                (Node.SingerAfterWar, Command.Continue) when requiredStar >= 0 && requiredStar == atStar => Move(Node.SignalA),
                (Node.EdgeAfterWar, Command.Continue) when requiredStar >= 0 && requiredStar == atStar => Move(Node.EdgeDetour),
                (Node.EdgeDetour, Command.Continue) when requiredStar >= 0 && requiredStar == atStar => Move(Node.SignalA),
                (Node.SignalA, Command.Continue) when requiredStar >= 0 && requiredStar == atStar => Move(Node.SignalB),
                (Node.SignalB, Command.Continue) when requiredStar >= 0 && requiredStar == atStar => Move(Node.Rendezvous),
                (Node.Rendezvous, Command.Continue) when requiredStar >= 0 && requiredStar == atStar => Move(Node.FourSpace),
                (Node.SingerEdge, Command.JoinSinger) => Move(Node.SingerFight, Effect.StartSingerFleet, isBattle: true),
                (Node.SingerEdge, Command.JoinEdge) => Move(Node.EdgeFight, Effect.StartEdgeFleet, isBattle: true),
                (Node.FourSpace, Command.ContinueFromFourSpace) => Move(Node.ReturnerOffer),
                (Node.ReturnerOffer, Command.Agree) => Move(Node.RememberChoice),
                (Node.ReturnerOffer, Command.Refuse) => Move(Node.RefuseConfirm),
                (Node.RememberChoice, Command.Back) or (Node.RefuseConfirm, Command.Back) => Move(Node.ReturnerOffer),
                (Node.RefuseConfirm, Command.EngageReturners) when atStar >= 0 => Move(Node.ReturnerFight,
                    Effect.StartReturnerFleet, isBattle: true, entry: atStar),
                (Node.RememberChoice, Command.ForgetMemory) => Move(state.GiftClaimed ? Node.NewUniverseGift : Node.NewUniverse),
                (Node.RememberChoice, Command.KeepMemory) when atStar >= 0 && startingStar >= 0 =>
                    Move(Node.MemoryPreserved, Effect.MoveOnlyToStartingStar, entry: atStar, location: startingStar),
                (Node.NewUniverse, Command.ClaimGift) when !state.GiftClaimed =>
                    Move(Node.NewUniverseGift, Effect.GrantFlagshipOnce, claimed: true),
                _ => Deny(state)
            };
        }

        private static Step Deny(Snapshot state) => new Step(false, state);
    }
}

