using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Combat.Domain;
using Constructor.Ships;
using Constructor;
using Constructor.Satellites;
using Domain.Quests;
using GameDatabase;
using GameDatabase.DataModel;
using GameDatabase.Model;
using GameServices.Player;
using GameStateMachine.States;
using Session;
using static Domain.Quests.ThreeBodyMainlineFlow;
using Node = Domain.Quests.ThreeBodyMainlineFlow.Node;

namespace Gui.StarMap
{
    internal sealed class MainlineStoryRuntime
    {
        private const int NodeKey = -2102262140, EpochKey = -2102262141, StarKey = -2102262142, GiftKey = -2102262143;
        private const int GiftBuild = 411, GiftHull = 160;
        private readonly ISessionData _session;
        private readonly IDatabase _database;
        private readonly PlayerFleet _fleet;
        private readonly MotherShip _ship;
        private readonly CombatModelBuilder.Factory _battle;
        private readonly StartBattleSignal.Trigger _start;
        private readonly StartTravelSignal.Trigger _travel;

        internal global::GameServices.Research.Research ResearchSurvey { get; set; }
        private bool _busy;

        internal MainlineStoryRuntime(ISessionData session, IDatabase database, PlayerFleet fleet, MotherShip ship,
            CombatModelBuilder.Factory battle, StartBattleSignal.Trigger start, StartTravelSignal.Trigger travel)
        { _session=session;_database=database;_fleet=fleet;_ship=ship;_battle=battle;_start=start;_travel=travel; }

        internal static Snapshot Read(ISessionData session)
        {
            var mem=session?.CommonObjects;
            return mem==null ? Snapshot.Empty : new Snapshot((ThreeBodyMainlineFlow.Node)mem.GetIntValue(NodeKey),mem.GetIntValue(EpochKey),
               mem.GetIntValue(StarKey)-1,mem.GetIntValue(GiftKey)==1);
        }
        internal static bool Reveres(ISessionData session,int faction) => Read(session).IsFreeTrade(faction);
        internal Session.Content.IQuestData QuestSource => _session.Quests;
        internal bool JourneyComplete => _session.Quests.HasBeenCompleted(202);
        internal Snapshot Current => Read(_session);
        internal int Position => _ship.Position;
        internal int RequiredStar
        {
            get
            {
                var c=Current;
                if(c.EntryStar<0)return -1;
                if(c.Current is Node.Ceasefire or Node.SingerAfterWar or Node.EdgeAfterWar or Node.Rendezvous)
                    return c.EntryStar;
                if(c.Current is not (Node.SignalA or Node.SignalB or Node.EdgeDetour))return -1;
                var stars=GameModel.StarLayout.GetAdjacentStars(c.EntryStar).Where(star=>star>=0&&star!=c.EntryStar)
                    .Distinct().OrderBy(star=>star).ToArray();
                var index=c.Current==Node.SignalA?0:c.Current==Node.SignalB?1:2;
                return stars.Length>index?stars[index]:-1;
            }
        }
        internal bool TravelToObjective()
        {
            var target=RequiredStar;
            if(target<0 || target==Position || !_ship.IsStarReachable(target))return false;
            _travel.Fire(target);
            return true;
        }
        private void Store(Snapshot s)
        {
            var mem=_session.CommonObjects;
            mem.SetIntValue(EpochKey,s.Epoch);
            mem.SetIntValue(StarKey,s.EntryStar+1);
            mem.SetIntValue(GiftKey,s.GiftClaimed?1:0);
            mem.SetIntValue(NodeKey,(int)s.Current);
        }

        internal string Execute(Command c,int epoch=-1)
        {
            if(_busy||_session?.CommonObjects==null)return "本次操作还没结束。";
            var prior=Current;
            var p=Transition(prior,c,JourneyComplete,_ship.Position,0,epoch,RequiredStar);
            if(!p.Allowed)return "当前阶段无法执行这个选项。";
            _busy=true;
            var priorStar=_ship.Position;
            CommonShip supplied=null;
            var moveTo=-1;
            ICombatModel model=null;
            try
            {
                switch(p.NativeEffect)
                {
                    case Effect.GrantFlagshipOnce:
                        var gift=Build(GiftBuild);
                        if(gift==null||gift.Ship.Id.Value!=GiftHull)return "奖励舰资料缺失，尚未领取。";
                        // Also reconcile old imports that already carry this unique hull.
                        if(!_fleet.Ships.Any(v=>v.Id.Value==GiftHull))
                        {
                            supplied=new CommonShip(gift,_database);
                            _fleet.Ships.Add(supplied);
                        }
                        break;
                    case Effect.MoveOnlyToStartingStar:
                    case Effect.RestoreBranchEntryStar:
                        // No game reset/load, fleet transfer, discovery clear or reseeding.
                        moveTo=p.TargetStar;
                        break;
                    case Effect.StartTrisolaris:
                    case Effect.StartSingerFleet:
                    case Effect.StartEdgeFleet:
                    case Effect.StartReturnerFleet:
                        model=PrepareBattle(p.NativeEffect,p.Next.Epoch);
                        if(model==null)return "请先装配至少一艘可出战的战舰，或检查敌方舰队资料。";
                        RouteBattle.Register(model,result => Execute(result,p.Next.Epoch));
                        break;
                }
                Store(p.Next);
                if (prior.Current == Node.Rendezvous && p.Next.Current == Node.FourSpace)
                    ResearchSurvey?.BeginFourSpaceSurvey();
                if(moveTo>=0)_ship.Position=moveTo;

                if(model!=null)_start.Fire(model,null);
                if(c==Command.Continue || c==Command.ContinueFromFourSpace)
                {
                    // Retain the historical branch before the shared route loses that information.
                    // Missing optional data must never roll back the main story or award anything.
                    try { MainlineAssignments.Remember(_session.CommonObjects,prior,c); }
                    catch(Exception e) { UnityEngine.Debug.LogException(e); }
                }
                try { StoryReviewHistory.RecordEnding(_session, prior.Current, p.Next.Current); }
                catch (Exception e) { UnityEngine.Debug.LogException(e); }
                return null;
            }
            catch(Exception e)
            {
                if(model!=null)RouteBattle.Remove(model);
                if(supplied!=null && _fleet.Ships.Contains(supplied))_fleet.Ships.Remove(supplied);
                _ship.Position=priorStar;
                Store(prior);
                UnityEngine.Debug.LogException(e);
                return "操作未完成，已保留分支入口。";
            }
            finally {_busy=false;}
        }

        internal PlayerInventory AssignmentInventory { private get; set; }
        internal MainlineAssignments.Journal AssignmentLog =>
            new MainlineAssignments.Journal(_session.CommonObjects,Current,Position);

        internal bool TravelForJob(MainlineAssignments.Job job,MainlineAssignments.Journal display)
        {
            if(_busy)return false;
            var log=AssignmentLog;
            if(!log.SameAs(display))return false;
            var target=log.Target(log.Next(job));
            if(target<0 || target==Position || !_ship.IsStarReachable(target))return false;
            _travel.Fire(target);
            return true;
        }

        internal string AdvanceJob(MainlineAssignments.Journal display,MainlineAssignments.Job job,
            MainlineAssignments.Order order,int offset)
        {
            if(_busy || _session?.CommonObjects==null)return "操作正在进行，请稍后再试。";
            _busy=true;
            try
            {
                return MainlineAssignments.Perform(_session.CommonObjects,Current,Position,
                    display,job,order,offset,PrepareDelivery);
            }
            catch(Exception e)
            {
                UnityEngine.Debug.LogException(e);
                return "交接中断，请重新查看委托。主线航程没有改变。";
            }
            finally {_busy=false;}
        }

        private MainlineAssignments.Delivery PrepareDelivery(MainlineAssignments.Item item)
        {
            if(item==MainlineAssignments.Item.SurveyShip)
            {
                var fleet=_fleet.Ships;
                // Old imports can contain this named handover hull but lack the new receipt.
                // An unrelated purchased ship of the class is NOT a story receipt.
                if(fleet.Any(ship=>ship!=null && ship.Id.Value==MainlineAssignments.PrismId && ship.Name==SurveyName))
                    return new MainlineAssignments.Delivery(()=>{},()=>{},"已核对在册的测绘舰，未重复发放。");
                var craft=CreateSurveyShip(Build(MainlineAssignments.PrismBuild),_database);
                if(craft==null)return null;
                return new MainlineAssignments.Delivery(()=>fleet.Add(craft),
                    ()=>{if(fleet.Contains(craft))fleet.Remove(craft);},"已入库：四维旗舰「多胞体」一艘，测绘装。");
            }
            if(item!=MainlineAssignments.Item.Beam && item!=MainlineAssignments.Item.Hive)return null;
            var inventory=AssignmentInventory?.Components;
            if(inventory==null)return null;
            bool beam=item==MainlineAssignments.Item.Beam;
            int id=beam?MainlineAssignments.BeamId:MainlineAssignments.HiveId;
            var part=_database.GetComponent(new ItemId<GameDatabase.DataModel.Component>(id));
            if(part==null || part.Id.Value!=id || part.Availability!=GameDatabase.Enums.Availability.Common)return null;
            var info=new ComponentInfo(part);
            int previous=inventory.GetQuantity(info);
            if(previous<0 || previous==int.MaxValue)return null;
            return new MainlineAssignments.Delivery(()=>inventory.Add(info),
                ()=>{if(inventory.GetQuantity(info)==previous+1)inventory.Remove(info);},
                beam?"已入库：静滞光束一件。":"已入库：无人机母巢一件。");
        }

        internal const string SurveyName="多胞体·回声";
        internal static CommonShip CreateSurveyShip(ShipBuild build,IDatabase database)
        {
            if(build==null || build.Id.Value!=MainlineAssignments.PrismBuild || !build.AvailableForPlayer ||
                build.Ship==null || build.Ship.Id.Value!=MainlineAssignments.PrismId)return null;

            // Pick mirrored pairs from the native preset. No satellite, special device or extra
            // inventory. Fail safely instead of handing out an empty hull after a database change.
            var fit=new List<IntegratedComponent>(16);
            foreach(var pair in new[]{(1020,4),(1021,4),(1022,4),(1023,2),(1025,2)})
            {
                var stock=build.Components.Where(p=>p.Component!=null && p.Component.Id.Value==pair.Item1)
                    .Take(pair.Item2).ToArray();
                if(stock.Length!=pair.Item2)return null;
                foreach(var part in stock)fit.Add(Constructor.ComponentExtensions.FromDatabase(part));
            }
            var result=new CommonShip(build.Ship,fit,database){Name=SurveyName};
            if(!Domain.Shipyard.ShipValidator.IsLayoutValid(result) ||
               Domain.Shipyard.ShipValidator.HasForbiddenComponents(result) ||
               !Constructor.Ships.ShipValidator.IsAvailableForPlayer(result) ||
               !Constructor.Ships.ShipValidator.IsShipViable(result,database.ShipSettings))return null;
            return result;
        }

        private ShipBuild Build(int id)
        {
            var item=_database.GetShipBuild(new ItemId<ShipBuild>(id));
            return item!=null&&item!=ShipBuild.DefaultValue?item:null;
        }

        private ICombatModel PrepareBattle(Effect effect,int epoch)
        {
            int[] enemy, ally=Array.Empty<int>();
            int enemyFaction, allyFaction=0;
            switch(effect)
            {
                case Effect.StartTrisolaris: enemy=new[]{1145142,1145141,114514};enemyFaction=22;break;
                case Effect.StartSingerFleet: enemy=new[]{11020,11021,11022};ally=new[]{11001,11002,11003};enemyFaction=25;allyFaction=23;break;
                case Effect.StartEdgeFleet: enemy=new[]{11001,11002,11003};ally=new[]{11020,11021,11022};enemyFaction=23;allyFaction=25;break;
                case Effect.StartReturnerFleet: enemy=new[]{11030,11031,11032};enemyFaction=24;break;
                default:return null;
            }
            var e=enemy.Select(Build).ToArray();var a=ally.Select(Build).ToArray();
            if(e.Any(x=>x==null)||a.Any(x=>x==null))return null;
            // Copies never go into the persistent hangar. No combat wear or casualties
            // can remove/modify the original saved fleet across a reviewed ending.
            var own=_fleet.GetAllHangarShips().Where(s=>s!=null)
                .Select(Clone).ToArray();
            if(own.Length==0)return null;
            int stage=Math.Max(1,_ship.CurrentStar.Level);
            int seed=_session.Game.Seed^(epoch*37);
            var b=_battle.Create();
            b.PlayerFleet=new SnapshotFleet(own);
            b.EnemyFleet=new Model.Military.QuestFleet(_database,e,stage,seed);
            b.EnemyFactionIdOverride=enemyFaction;
            if(a.Length>0)
            {
                b.AllyFleet=new Model.Military.QuestFleet(_database,a,stage,seed^19);
                b.AllyFactionIdOverride=allyFaction;
            }
            b.StarLevel=stage;
            return b.Build();
        }

        private static IntegratedComponent ClonePart(IntegratedComponent c)=>
            new IntegratedComponent(c.Info,c.X,c.Y,c.BarrelId,c.KeyBinding,c.Behaviour,c.Locked,c.Rotation);
        private static ISatellite CloneSatellite(ISatellite s)=>
            s==null?null:new CommonSatellite(s.Information,s.Components.Select(ClonePart));
        private static IShip Clone(IShip s)=>
            new CommonShip(s.Model,s.Components.Select(ClonePart)) { Experience=s.Experience,Name=s.Name,
                FirstSatellite=CloneSatellite(s.FirstSatellite),SecondSatellite=CloneSatellite(s.SecondSatellite) };

        private sealed class SnapshotFleet : Model.Military.IFleet
        {
            internal SnapshotFleet(IShip[] ships)=>Ships=ships;
            public IEnumerable<IShip> Ships {get;}
            public int AiLevel=>0;
            public float Power=>Maths.Threat.GetShipsPower(Ships);
        }
    }

    internal static class RouteBattle
    {
        private sealed class Route {internal Action<Command> Complete;}
        private static readonly ConditionalWeakTable<ICombatModel,Route> Table=new();
        internal static void Register(ICombatModel model,Action<Command> completion)=>Table.Add(model,new Route{Complete=completion});
        internal static void Remove(ICombatModel model)=>Table.Remove(model);
        internal static bool Complete(ICombatModel model,bool retreated)
        {
            if(!Table.TryGetValue(model,out var record)||!Table.Remove(model))return false;
            record.Complete(retreated?Command.Retreat:model.IsVictory()?Command.Victory:Command.Defeat);
            return true;
        }
    }
}




