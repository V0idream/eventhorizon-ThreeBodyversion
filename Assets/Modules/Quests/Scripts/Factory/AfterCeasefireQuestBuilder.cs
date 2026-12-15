using System;
using System.Collections.Generic;
using System.Linq;
using GameDatabase.DataModel;
using GameDatabase.Enums;
using GameDatabase.Model;

namespace Domain.Quests
{
    /// <summary>
    /// Manual, single-completion stories. The station is Quest.StarId; a branch is
    /// persisted by its node number, never by a process-global choice or counter.
    /// Published node IDs and route salts are part of the save format.
    /// </summary>
    public static class AfterCeasefireQuestBuilder
    {
        public const int Main = 206;
        public const int Manifest = 207;
        public const int Unmarked = 208;
        public const int Offer = 5;

        public static bool Handles(int id) => id == Main || id == Manifest || id == Unmarked;

        public static bool IsDialog(IQuest item) =>
            item is Quest quest && Handles(quest.Id) && quest.CurrentDialog != null;

        public static Quest Build(QuestModel model, int station, int seed, int activeNode, IQuestBuilderContext context)
        {
            var story = new Story(context, station, seed);
            switch (model.Id.Value)
            {
                case Main: story.BuildMain(); break;
                case Manifest: story.BuildManifest(); break;
                case Unmarked: story.BuildUnmarked(); break;
                default: throw new ArgumentOutOfRangeException(nameof(model));
            }

            var quest = new Quest(model, station, seed);
            quest.Initialize(story.Resolve(activeNode));
            return quest;
        }

        private sealed class Story
        {
            private readonly Dictionary<int, INode> _nodes = new();
            private readonly IQuestBuilderContext _context;
            private readonly int _station;
            private readonly int _seed;
            private readonly INode _done;

            public Story(IQuestBuilderContext context, int station, int seed)
            {
                _context = context;
                _station = station;
                _seed = seed;
                _done = Add(new TerminalNode(900, NodeType.CompleteQuest));
            }

            public INode Resolve(int id) => _nodes.TryGetValue(id, out var node) ? node : _nodes[Offer];

            // Keep candidates independent of mutable occupation, discovery and player position.
            private int Stop(int ring, int salt)
            {
                var candidates = _context.StarMapDataProvider.GetStarsAtDistance(_station, ring)
                    .Where(id => id >= 0 && id != _station).Distinct().OrderBy(id => id).ToArray();
                if (candidates.Length == 0)
                    return GameModel.StarLayout.GetAdjacentStars(_station, ring).First(id => id >= 0 && id != _station);
                return candidates[(int)((uint)(_seed ^ salt) % (uint)candidates.Length)];
            }

            private T Add<T>(T node) where T : INode
            {
                _nodes.Add(node.Id, node);
                return node;
            }

            private void Invite(string message, INode first) =>
                Add(new BorderWarOfferNode(Offer, message, first, QuestEventType.AftermathAccepted));

            private TextNode Dialog(int id, string message) =>
                Add(new TextNode(id, message, null, SpriteId.Empty, default,
                    EmptyLoot.Instance, RequiredViewMode.Any));

            private static void Choice(TextNode dialog, string label, INode next, Severity severity = Severity.Info) =>
                dialog.AddAction(label, severity, EmptyRequirements.Instance, next);

            private TextNode Say(int id, string message, string label, INode next)
            {
                var dialog = Dialog(id, message);
                Choice(dialog, label, next);
                return dialog;
            }

            private INode Travel(int id, int target, string objective, INode next) =>
                Add(new ConditionNode(id, objective)
                {
                    Requirements = new StarRequirements(target, true, _context.PlayerDataProvider),
                    TargetNode = next
                });

            private INode Pay(int id, int credits, int fuel = 0, int chart = -1)
            {
                var loot = _context.LootItemFactory;
                // The side-job floor is guaranteed. Match the normal +2 credits
                // per distance level above 100, retaining each branch's premium.
                int level = _context.StarMapDataProvider.GetStarData(_station).Level;
                credits += Math.Max(0, level - 100) * 2;
                var items = new List<LootItem> { loot.CreateMoney(credits) };
                if (fuel > 0) items.Add(loot.CreateFuel(fuel));
                if (chart >= 0) items.Add(loot.CreateStarMap(chart));
                return Add(new LootNode(id, new BorderWarFixedLoot(items)) { TargetNode = _done });
            }

            public void BuildMain()
            {
                int light = Stop(2, 0x234d), maintenance = Stop(1, 0x414b), freighter = Stop(3, 0x4346);

                var close = Say(76, "$AC_Seven", "$AC_Sign", Pay(80, 450, fuel: 8));
                var order = Say(75, "$AC_Order", "$AC_AskTime", close);
                var berth = Travel(70, _station, "$AC_ToBerth", order);
                var meet = Say(65, "$AC_Meet", "$AC_Pilot", berth);
                var locate = Travel(60, freighter, "$AC_Find", meet);
                var relit = Say(50, "$AC_Relit", "$AC_Answer", locate);

                var backToLight = Travel(48, light, "$AC_BackToLight", relit);
                var wire = Say(47, "$AC_Wire", "$AC_Connect", backToLight);
                var detour = Travel(46, maintenance, "$AC_ToRelay", wire);

                // One old automated patrol ship. Missing build in a reduced database?
                // The maintenance route is always available, never start an empty battle.
                var hull = _context.Database.GetShipBuild(new ItemId<ShipBuild>(196));
                bool available = hull != null && hull != ShipBuild.DefaultValue;
                var patrol = Dialog(35, available ? "$AC_Patrol" : "$AC_PatrolSilent");
                var toLight = Travel(30, light, "$AC_ToLight", patrol);
                var regroup = Travel(43, _station, "$AC_Regroup", toLight);
                var lost = Dialog(42, "$AC_Failed");
                Choice(lost, "$AC_Return", regroup);
                Choice(lost, "$AC_Bypass", detour);
                if (available)
                {
                    int level = Math.Max(1, _context.StarMapDataProvider.GetStarData(light).Level);
                    var enemy = new QuestEnemyData
                    {
                        EnemyFleet = new[] { hull },
                        Rules = _context.Database.CombatSettings.DefaultCombatRules,
                        StarLevel = level, EnemyLevel = level, Seed = _seed ^ 0x4346
                    };
                    var battle = Add(new BattleNode(40, enemy, EmptyLoot.Instance)
                    {
                        VictoryNode = relit, DefeatNode = lost
                    });
                    Choice(patrol, "$AC_Engage", battle, Severity.Warning);
                }
                Choice(patrol, "$AC_Bypass", detour);

                var dock = Say(25, "$AC_Dock", "$AC_SetOut", toLight);
                var station = Travel(20, _station, "$AC_Home", dock);
                Invite("$AC_Offer", Say(10, "$AC_Radio", "$AC_Acknowledge", station));
            }

            public void BuildManifest()
            {
                // Two sealed tow points on the station's borrowed frame, not an
                // invented limit on the player's cargo hold or inventory.
                var manifest = Dialog(35, "$LM_Pods");
                var seedLetters = Say(41, "$LM_NoPump", "$LM_Sign", Pay(42, 320, fuel: 6));
                var seedPump = Say(51, "$LM_NoLetters", "$LM_Sign", Pay(52, 520));
                var lettersPump = Say(61, "$LM_NoSeed", "$LM_Sign", Pay(62, 320, chart: Stop(6, 0x4c4d)));
                Choice(manifest, "$LM_SeedLetters", Travel(40, _station, "$LM_BringSeedLetters", seedLetters));
                Choice(manifest, "$LM_SeedPump", Travel(50, _station, "$LM_BringSeedPump", seedPump));
                Choice(manifest, "$LM_LettersPump", Travel(60, _station, "$LM_BringLettersPump", lettersPump));

                var salvage = Travel(30, Stop(4, 0x534c), "$LM_Search", manifest);
                var brief = Say(25, "$LM_Frame", "$LM_Launch", salvage);
                Invite("$LM_Offer", Travel(20, _station, "$LM_Station", brief));
            }

            public void BuildUnmarked()
            {
                int relay = Stop(3, 0x554e), fairway = Stop(2, 0x5049);

                var verify = Say(33, "$US_Intel", "$US_Log", Pay(34, 300, chart: Stop(7, 0x4348)));
                var records = Say(31, "$US_Record", "$US_Clear",
                    Travel(32, _station, "$US_File", verify));
                var pilot = Say(43, "$US_Supply", "$US_Log", Pay(44, 300, fuel: 12));
                var turn = Say(41, "$US_Turn", "$US_Lead",
                    Travel(42, _station, "$US_Dock", pilot));
                var wave = Say(53, "$US_Receipt", "$US_Log", Pay(54, 300));

                var choose = Dialog(25, "$US_Call");
                Choice(choose, "$US_Check", Travel(30, relay, "$US_Relay", records));
                Choice(choose, "$US_Guide", Travel(40, fairway, "$US_Fairway", turn));
                Choice(choose, "$US_Wave", Travel(50, _station, "$US_Report", wave));

                var approach = Travel(20, Stop(5, 0x4254), "$US_Contact", choose);
                Invite("$US_Offer", Say(10, "$US_Radio", "$US_Hail", approach));
            }
        }
    }
}
