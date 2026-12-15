using System;
using System.Collections.Generic;
using System.Linq;
using GameDatabase.DataModel;
using GameDatabase.Enums;
using GameDatabase.Model;
using Services.Localization;
using UnityEngine;

namespace Domain.Quests
{
    /// <summary>A three-way, save-stable campaign after Advance Four and either follow-up story.</summary>
    public static class BorderWarQuestBuilder
    {
        public const int QuestId = 205;
        public const int OfferNodeId = 5;
        public const int ExchangeNodeId = 700;
        private static readonly int[] SingerShips = { 11001, 11002, 11003, 11004 };
        private static readonly int[] EdgeShips = { 11020, 11021, 11022, 11023, 11024 };

        public static bool IsBorderWar(QuestModel model) => model != null && model.Id.Value == QuestId;

        public static bool UnlockRequirementsMet(bool advanceFourCompleted,
            bool beautifulProminenceCompleted, bool mothersTearsCompleted) =>
            advanceFourCompleted && (beautifulProminenceCompleted || mothersTearsCompleted);

        public static Quest Build(QuestModel model, int originStarId, int seed, int activeNodeId, IQuestBuilderContext context)
        {
            var nodes = new Dictionary<int, INode>();
            var completed = new TerminalNode(900, NodeType.CompleteQuest);
            nodes.Add(completed.Id, completed);

            var singer = BuildAlliance(nodes, context, seed, originStarId, 23, 25, 100, completed);
            var edge = BuildAlliance(nodes, context, seed, originStarId, 25, 23, 300, completed);

            var exchange = new BorderWarExchangeNode(ExchangeNodeId, context, seed, completed,
                SingerShips, EdgeShips);
            nodes.Add(exchange.Id, exchange);
            var independentImage = Image(690, "$BorderWar_Image04", exchange);
            nodes.Add(independentImage.Id, independentImage);

            var singerChoice = new BorderWarAllegianceNode(80, context, originStarId, 23, singer);
            var edgeChoice = new BorderWarAllegianceNode(81, context, originStarId, 25, edge);
            var independentChoice = new BorderWarAllegianceNode(82, context, originStarId, 0, independentImage);
            nodes.Add(80, singerChoice);
            nodes.Add(81, edgeChoice);
            nodes.Add(82, independentChoice);

            var choice = new TextNode(20, "$BorderWar_Choice", null, SpriteId.Empty,
                default, EmptyLoot.Instance, RequiredViewMode.Any);
            choice.AddAction("$BorderWar_ChooseSinger", Severity.Info, EmptyRequirements.Instance, singerChoice);
            choice.AddAction("$BorderWar_ChooseEdge", Severity.Info, EmptyRequirements.Instance, edgeChoice);
            choice.AddAction("$BorderWar_ChooseIndependent", Severity.Warning, EmptyRequirements.Instance, independentChoice);
            nodes.Add(choice.Id, choice);
            var opening = Image(10, "$BorderWar_Image01", choice);
            nodes.Add(opening.Id, opening);

            var offer = new BorderWarOfferNode(OfferNodeId, "$BorderWar_Offer", opening);
            nodes.Add(offer.Id, offer);

            if (!nodes.TryGetValue(activeNodeId, out var active))
                active = offer;
            var quest = new Quest(model, originStarId, seed);
            quest.Initialize(active);
            return quest;
        }

        private static INode BuildAlliance(Dictionary<int, INode> nodes, IQuestBuilderContext context,
            int seed, int origin, int ally, int enemy, int firstId, INode completed)
        {
            var allyShips = ally == 23 ? SingerShips : EdgeShips;
            var enemyShips = enemy == 23 ? SingerShips : EdgeShips;
            var allyFaction = context.Database.GetFaction(new ItemId<Faction>(ally));

            var finalLoot = new List<LootItem>
            {
                context.LootItemFactory.CreateShip(Build(context, allyShips[3])),
                context.LootItemFactory.CreateResearchPoints(allyFaction, 120),
            };
            if (allyShips.Length > 4)
                finalLoot.Add(context.LootItemFactory.CreateShip(Build(context, allyShips[4])));
            foreach (var shipId in enemyShips)
                finalLoot.Add(context.LootItemFactory.CreateShip(Build(context, shipId)));
            var finish = new LootNode(firstId + 80, new BorderWarFixedLoot(finalLoot));
            finish.TargetNode = completed;
            nodes.Add(finish.Id, finish);
            var finaleImage = Image(firstId + 70, ally == 23 ? "$BorderWar_SingerFinale" : "$BorderWar_EdgeFinale", finish);
            nodes.Add(finaleImage.Id, finaleImage);

            var stage3 = Capture(firstId + 60, "$BorderWar_Stage3", context, seed,
                origin, enemy, 3, finaleImage);
            nodes.Add(stage3.Id, stage3);
            var stage3Image = Image(firstId + 50, ally == 23 ? "$BorderWar_SingerTurn" : "$BorderWar_EdgeTurn", stage3);
            nodes.Add(stage3Image.Id, stage3Image);
            var reward2 = Reward(firstId + 40, context, allyFaction, allyShips[2], 30, stage3Image);
            nodes.Add(reward2.Id, reward2);
            var stage2 = Capture(firstId + 30, "$BorderWar_Stage2", context, seed,
                origin, enemy, 2, reward2);
            nodes.Add(stage2.Id, stage2);
            var reward1 = Reward(firstId + 20, context, allyFaction, allyShips[1], 20, stage2);
            nodes.Add(reward1.Id, reward1);
            var stage1 = Capture(firstId + 10, "$BorderWar_Stage1", context, seed,
                origin, enemy, 1, reward1);
            nodes.Add(stage1.Id, stage1);
            var opening = Image(firstId, ally == 23 ? "$BorderWar_Image02" : "$BorderWar_Image03", stage1);
            nodes.Add(opening.Id, opening);
            return opening;
        }

        private static LootNode Reward(int id, IQuestBuilderContext context, Faction ally,
            int shipId, int research, INode next)
        {
            var node = new LootNode(id, new BorderWarFixedLoot(new[]
            {
                context.LootItemFactory.CreateShip(Build(context, shipId)),
                context.LootItemFactory.CreateResearchPoints(ally, research),
            }));
            node.TargetNode = next;
            return node;
        }

        private static MothersTearsCaptureTargetNode Capture(int id, string text,
            IQuestBuilderContext context, int seed, int origin, int enemy, int stage, INode next)
        {
            var node = new MothersTearsCaptureTargetNode(id, text,
                () => GetOrCreateTarget(context, seed, origin, enemy, stage), next);
            node.BindStarMap(context.StarMapDataProvider);
            return node;
        }

        private static int GetOrCreateTarget(IQuestBuilderContext context, int seed, int origin,
            int factionId, int stage)
        {
            var key = $"ThreeBody.BorderWar.{context.GameDataProvider.GameSeed}.{seed}.{factionId}.target{stage}";
            if (PlayerPrefs.HasKey(key))
                return PlayerPrefs.GetInt(key);

            var excluded = new HashSet<int>();
            for (var previous = 1; previous < stage; previous++)
            {
                var previousKey = $"ThreeBody.BorderWar.{context.GameDataProvider.GameSeed}.{seed}.{factionId}.target{previous}";
                if (PlayerPrefs.HasKey(previousKey))
                    excluded.Add(PlayerPrefs.GetInt(previousKey));
            }

            // Singer and Edge bases start hundreds of light-years from Earth.
            // Sampling home-star lattice sites discovers actual generated bases
            // without requiring those distant sectors to have been explored.
            var best = context.StarMapDataProvider.FindFactionStarbase(origin, factionId,
                seed, stage, excluded);
            if (best < 0)
                Debug.LogError($"Border War: no station for faction {factionId} at stage {stage}.");
            PlayerPrefs.SetInt(key, best);
            PlayerPrefs.Save();
            return best;
        }

        private static TextNode Image(int id, string text, INode next)
        {
            var node = new TextNode(id, text, null, SpriteId.Empty, default,
                EmptyLoot.Instance, RequiredViewMode.Any);
            node.AddAction("$BorderWar_Continue", Severity.Info, EmptyRequirements.Instance, next);
            return node;
        }

        private static ShipBuild Build(IQuestBuilderContext context, int id) =>
            context.Database.GetShipBuild(new ItemId<ShipBuild>(id));
    }

    internal sealed class BorderWarOfferNode : INode
    {
        public BorderWarOfferNode(int id, string requirementsText, INode acceptedTarget,
            QuestEventType acceptedEvent = QuestEventType.BorderWarAccepted)
        {
            Id = id;
            _acceptedEvent = acceptedEvent;
            _requirementsText = requirementsText;
            _acceptedTarget = acceptedTarget;
        }

        public int Id { get; }
        public NodeType Type => NodeType.Condition;
        public bool ActionRequired => false;
        public string GetRequirementsText(ILocalization localization) =>
            localization.GetString(_requirementsText);
        public bool TryGetBeacons(ICollection<int> beacons) => false;
        public void Initialize() { }
        public bool TryProceed(out INode target)
        {
            target = null;
            return false;
        }
        public bool TryProcessEvent(IQuestEventData data, out INode target)
        {
            target = data.Type == _acceptedEvent ? _acceptedTarget : null;
            return target != null;
        }
        public bool TryInvokeAction(IQuestActionProcessor processor) => false;

        private readonly string _requirementsText;
        private readonly INode _acceptedTarget;
        private readonly QuestEventType _acceptedEvent;
    }

    internal sealed class BorderWarFixedLoot : ILoot
    {
        public BorderWarFixedLoot(IEnumerable<LootItem> items) => Items = items.ToArray();
        public IEnumerable<LootItem> Items { get; }
        public bool CanBeRemoved => true;
    }

    internal sealed class BorderWarAllegianceNode : ActionNode
    {
        public BorderWarAllegianceNode(int id, IQuestBuilderContext context, int origin, int ally, INode next)
            : base(id, NodeType.ReceiveItem)
        {
            _context = context;
            _origin = origin;
            _ally = ally;
            TargetNode = next;
        }

        protected override void InvokeAction(IQuestActionProcessor processor)
        {
            var singerRelation = _ally == 23 ? 50 : -50;
            var edgeRelation = _ally == 25 ? 50 : -50;
            processor.SetFactionRelations(-23, singerRelation, false);
            processor.SetFactionRelations(-25, edgeRelation, false);
            foreach (var region in _context.StarMapDataProvider.GetRegionsNearby(_origin, 0, 5000))
            {
                if (region.Faction?.Id.Value == 23)
                    processor.SetFactionRelations(region.HomeStarId, singerRelation, false);
                else if (region.Faction?.Id.Value == 25)
                    processor.SetFactionRelations(region.HomeStarId, edgeRelation, false);
            }

            var loot = new List<LootItem>();
            if (_ally == 0 || _ally == 23)
                loot.Add(_context.LootItemFactory.CreateShip(_context.Database.GetShipBuild(new ItemId<ShipBuild>(11001))));
            if (_ally == 0 || _ally == 25)
                loot.Add(_context.LootItemFactory.CreateShip(_context.Database.GetShipBuild(new ItemId<ShipBuild>(11020))));
            if (_ally == 0)
            {
                foreach (var techId in new[] { 427, 443 })
                    loot.Add(_context.LootItemFactory.CreateBlueprint(
                        _context.Database.GetTechnology(new ItemId<Technology>(techId))));
                foreach (var factionId in new[] { 23, 25 })
                    loot.Add(_context.LootItemFactory.CreateResearchPoints(
                        _context.Database.GetFaction(new ItemId<Faction>(factionId)), 30));
            }
            new BorderWarFixedLoot(loot).Consume();
        }

        private readonly IQuestBuilderContext _context;
        private readonly int _origin;
        private readonly int _ally;
    }

    internal sealed class BorderWarExchangeNode : INode
    {
        public BorderWarExchangeNode(int id, IQuestBuilderContext context, int seed, INode completed,
            int[] singerShips, int[] edgeShips)
        {
            Id = id;
            _context = context;
            _completed = completed;
            _singerShips = singerShips;
            _edgeShips = edgeShips;
            _key = ExchangeKey(context.GameDataProvider.GameSeed, seed);
        }

        private static string ExchangeKey(int gameSeed, int seed) =>
            $"ThreeBody.BorderWar.{gameSeed}.{seed}.exchange";

        // Consult the existing deduplicated capture ledger, never the spendable score.
        // Do not allocate another preference or change the exchange's completion rules.
        internal static int? FirstCapturedStation(int gameSeed, int seed, IStarMapDataProvider map)
        {
            var ledger = PlayerPrefs.GetString(ExchangeKey(gameSeed, seed) + ".captured", string.Empty);
            foreach (var entry in ledger.Split(','))
            {
                if (!int.TryParse(entry, out var star) || star < 0) continue;
                var region = map.GetStarData(star)?.Region;
                int faction = region?.Faction?.Id.Value ?? 0;
                if (region != null && region.IsCaptured && region.HomeStarId == star && (faction == 23 || faction == 25))
                    return star;
            }
            return null;
        }

        public int Id { get; }
        public NodeType Type => NodeType.Condition;
        public bool ActionRequired { get; private set; }

        public string GetRequirementsText(ILocalization localization) =>
            localization.GetString("$BorderWar_ExchangeProgress", Score,
                CountPurchased(), _singerShips.Length + _edgeShips.Length,
                ResearchPurchased(23), ResearchPurchased(25));

        public bool TryGetBeacons(ICollection<int> beacons) => false;

        public void Initialize()
        {
            if (!PlayerPrefs.HasKey(_key + ".ships"))
            {
                // Both cruisers and their blueprints were awarded at the choice.
                PlayerPrefs.SetInt(_key + ".ships", (1 << 0) | (1 << _singerShips.Length));
                PlayerPrefs.Save();
            }
            ActionRequired = _menuRequested || PlayerPrefs.GetInt(_key + ".opened") == 0;
            _menuRequested = false;
        }

        public bool TryProceed(out INode target)
        {
            target = IsComplete ? _completed : this;
            return IsComplete;
        }

        public bool TryProcessEvent(IQuestEventData data, out INode target)
        {
            target = this;
            if (data.Type == QuestEventType.BorderWarExchangeOpened)
            {
                _menuRequested = true;
                return true;
            }
            if (data.Type == QuestEventType.StarbaseCaptured)
            {
                var starId = ((StarEventData)data).StarId;
                var region = _context.StarMapDataProvider.GetStarData(starId).Region;
                var faction = region?.Faction?.Id.Value ?? 0;
                if (faction != 23 && faction != 25 || region == null || !region.IsCaptured)
                    return false;
                var captured = new HashSet<int>(PlayerPrefs.GetString(_key + ".captured")
                    .Split(',').Select(s => int.TryParse(s, out var id) ? id : -1));
                if (!captured.Add(starId))
                    return false;
                PlayerPrefs.SetString(_key + ".captured", string.Join(",", captured.Where(id => id >= 0)));
                PlayerPrefs.SetInt(_key + ".score", Score + 200);
                PlayerPrefs.Save();
                return true;
            }
            if (data.Type != QuestEventType.ActionButtonPressed)
                return false;
            var button = (ButtonPressedEventData)data;
            if (button.Context != this)
                return false;
            if (button.Id >= 0 && button.Id <= 3)
                _page = button.Id + 1;
            else if (button.Id == 90)
                _page = 0;
            else if (button.Id == 4)
            {
                _page = 0;
                return true;
            }
            else if (button.Id >= 10 && button.Id < 10 + _singerShips.Length)
                PurchaseShip(button.Id - 10, _singerShips[button.Id - 10], 23);
            else if (button.Id >= 20 && button.Id < 20 + _edgeShips.Length)
                PurchaseShip(_singerShips.Length + button.Id - 20,
                    _edgeShips[button.Id - 20], 25);
            else if (button.Id == 30 || button.Id == 31)
                PurchaseResearch(button.Id == 30 ? 23 : 25);

            _menuRequested = true;
            target = IsComplete ? _completed : this;
            return true;
        }

        public bool TryInvokeAction(IQuestActionProcessor processor)
        {
            if (!ActionRequired)
                return false;
            ActionRequired = false;
            PlayerPrefs.SetInt(_key + ".opened", 1);
            PlayerPrefs.Save();
            var actions = new List<UserAction>();
            if (_page == 0)
            {
                Add(actions, 0, "兑换歌者舰船");
                Add(actions, 1, "兑换边缘世界舰船");
                Add(actions, 2, "兑换歌者科技点");
                Add(actions, 3, "兑换边缘世界科技点");
                Add(actions, 4, "暂时离开");
            }
            else if (_page == 1 || _page == 2)
            {
                var ships = _page == 1 ? _singerShips : _edgeShips;
                var offset = _page == 1 ? 0 : _singerShips.Length;
                var actionOffset = _page == 1 ? 10 : 20;
                for (var i = 0; i < ships.Length; i++)
                {
                    if ((ShipMask & (1 << (offset + i))) != 0)
                        continue;
                    Add(actions, actionOffset + i,
                        $"{ShipName(ships[i])} · {ShipPrice(i)} 积分");
                }
                Add(actions, 90, "返回兑换目录");
            }
            else
            {
                var faction = _page == 3 ? 23 : 25;
                if (ResearchPurchased(faction) < 150)
                    Add(actions, faction == 23 ? 30 : 31, "30 科技点 · 100 积分");
                Add(actions, 90, "返回兑换目录");
            }
            processor.ShowUiDialog(new UserInteraction
            {
                Message = $"战利品积分：{Score}\n歌者科技点：{ResearchPurchased(23)}/150  边缘世界科技点：{ResearchPurchased(25)}/150\n占领双方空间站均可获得 200 积分。",
                Actions = actions,
                Loot = EmptyLoot.Instance,
                RequiredView = RequiredViewMode.Any,
            });
            return true;
        }

        private void Add(List<UserAction> actions, int id, string text) =>
            actions.Add(new UserAction(new ButtonPressedEventData(this, id), text,
                EmptyRequirements.Instance, Severity.Info));

        private void PurchaseShip(int bit, int shipId, int faction)
        {
            if ((ShipMask & (1 << bit)) != 0)
                return;
            var index = faction == 23 ? bit : bit - _singerShips.Length;
            var price = ShipPrice(index);
            if (Score < price)
                return;
            _context.LootItemFactory.CreateShip(
                _context.Database.GetShipBuild(new ItemId<ShipBuild>(shipId)))
                .Type.Consume(1);
            PlayerPrefs.SetInt(_key + ".ships", ShipMask | (1 << bit));
            PlayerPrefs.SetInt(_key + ".score", Score - price);
            PlayerPrefs.Save();
        }

        private void PurchaseResearch(int factionId)
        {
            if (Score < 100 || ResearchPurchased(factionId) >= 150)
                return;
            _context.LootItemFactory.CreateResearchPoints(
                _context.Database.GetFaction(new ItemId<Faction>(factionId)), 30)
                .Type.Consume(30);
            PlayerPrefs.SetInt(_key + ".research" + factionId, ResearchPurchased(factionId) + 30);
            PlayerPrefs.SetInt(_key + ".score", Score - 100);
            PlayerPrefs.Save();
        }

        private int Score => PlayerPrefs.GetInt(_key + ".score");
        private int ShipMask => PlayerPrefs.GetInt(_key + ".ships");
        private int ResearchPurchased(int faction) => PlayerPrefs.GetInt(_key + ".research" + faction);
        private int CountPurchased()
        {
            var total = 0;
            for (var i = 0; i < _singerShips.Length + _edgeShips.Length; i++)
                if ((ShipMask & (1 << i)) != 0) total++;
            return total;
        }
        private bool IsComplete => CountPurchased() == _singerShips.Length + _edgeShips.Length &&
            ResearchPurchased(23) >= 150 && ResearchPurchased(25) >= 150;
        private static int ShipPrice(int index) => 100 + index * 30;
        private static string ShipName(int id) => id switch
        {
            11001 => "歌者巡洋舰", 11002 => "歌者战列舰", 11003 => "歌者旗舰",
            11004 => "歌者泰坦", 11020 => "边缘堆栈", 11021 => "边缘递归",
            11022 => "边缘终止", 11023 => "边缘权限", 11024 => "边缘中央处理器",
            _ => "舰船",
        };

        private readonly IQuestBuilderContext _context;
        private readonly INode _completed;
        private readonly int[] _singerShips;
        private readonly int[] _edgeShips;
        private readonly string _key;
        private int _page;
        private bool _menuRequested;
    }
}
