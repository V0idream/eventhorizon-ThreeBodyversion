using System;
using System.Linq;
using Session.Content;
using static Domain.Quests.ThreeBodyMainlineFlow;
using Node = Domain.Quests.ThreeBodyMainlineFlow.Node;

namespace Gui.StarMap
{
    // Optional jobs only. Node, Epoch, EntryStar and the ending gift are owned by the main story.
    // The three save-local keys are append-only. A receipt is the terminal job state, not an
    // inventory count: changing ships, selling a component or replaying a film cannot re-arm it.
    internal static class MainlineAssignments
    {
        internal const int PortKey = -2102262150, BranchKey = -2102262151, SurveyKey = -2102262152;
        internal const int BeamId = 984, HiveId = 982, PrismId = 11052, PrismBuild = 1145172;

        internal enum Job { Relief, Survey }
        internal enum Branch { None, SingerOffer = 10, SingerPickup, SingerReturn, SingerDone,
                                EdgeOffer = 20, EdgePickup, EdgeReturn, EdgeDone }
        internal enum Scan { None, Sampled, Aligned, Delivered }
        internal enum Order { None, Accept, Recover, Board, HandOver, Chart, Sample, Align, Receive }
        internal enum Item { None, Beam, Hive, SurveyShip }

        // Prepare first, reserve the receipt, then deliver synchronously. Re-entrant UI callbacks
        // see the reservation. Recoverable failures undo only the exact object/quantity added.
        internal sealed class Delivery
        {
            internal readonly Action Apply;
            internal readonly Action Undo;
            internal readonly string Confirmation;
            internal Delivery(Action apply, Action undo, string confirmation)
            { Apply=apply; Undo=undo; Confirmation=confirmation; }
        }

        internal readonly struct Journal
        {
            internal readonly Node Phase;
            internal readonly int Epoch, Port, Position, First, Second, Detour;
            internal readonly Branch Route;
            internal readonly Scan Progress;
            internal readonly bool Valid;
            internal Journal(ICommonObjectData data, Snapshot story, int position)
            {
                Phase=story.Current; Epoch=story.Epoch; Position=position;
                var savedPort=data.GetIntValue(PortKey);
                Route=(Branch)data.GetIntValue(BranchKey);
                Progress=(Scan)data.GetIntValue(SurveyKey);
                Valid=savedPort>=0 && Enum.IsDefined(typeof(Branch),Route) &&
                    Enum.IsDefined(typeof(Scan),Progress) && story.Epoch>=0;
                // Never guess a missing branch from an old shared checkpoint or from faction reputation.
                var evidence=RouteAt(Phase);
                if(Route==Branch.None) Route=evidence;
                else if(evidence!=Branch.None && ((int)evidence/10!=(int)Route/10)) Valid=false;
                Port=savedPort>0?savedPort-1:HasOriginalPort(Phase)?story.EntryStar:-1;
                if(Port<0 && (Progress!=Scan.None || Route!=Branch.None)) Valid=false;
                // These three indices deliberately match MainlineStoryRuntime.RequiredStar.
                First=Second=Detour=-1;
                if(Port>=0)
                {
                    var port=Port;
                    var ids=GameModel.StarLayout.GetAdjacentStars(port).Where(i=>i>=0 && i!=port)
                        .Distinct().OrderBy(i=>i).Take(3).ToArray();
                    if(ids.Length==3){First=ids[0];Second=ids[1];Detour=ids[2];}
                    else Valid=false;
                }
                if(HasOriginalPort(Phase) && savedPort>0 && story.EntryStar>=0 && story.EntryStar!=Port)
                    Valid=false;
            }
            internal bool IsSinger => Route is Branch.SingerOffer or Branch.SingerPickup or Branch.SingerReturn or Branch.SingerDone;
            internal bool ReliefDone => Route is Branch.SingerDone or Branch.EdgeDone;
            internal bool MetGuests => Phase is Node.FourSpace or Node.ReturnerOffer or Node.RememberChoice or
                Node.RefuseConfirm or Node.NewUniverse or Node.NewUniverseGift or Node.MemoryPreserved or
                Node.Sovereign or Node.ParallelTimeline;
            internal bool CanSurvey => Phase is Node.SignalA or Node.SignalB or Node.Rendezvous || MetGuests;
            internal bool IsOpen => Valid && (Phase is Node.SingerAfterWar or Node.EdgeAfterWar or Node.EdgeDetour || CanSurvey);
            internal bool SameAs(Journal other) => Phase==other.Phase && Epoch==other.Epoch && Port==other.Port &&
                Position==other.Position && Route==other.Route && Progress==other.Progress && Valid==other.Valid;
            internal int Reference => 11 + Port%5;
            internal int Drift => (Port%2==0?1:-1)*(1+(Port/2)%3);
            internal string Pulses(int shift) => $"{Reference+shift:D2}   {Reference+4+shift:D2}   {Reference+11+shift:D2}";
            internal Order Next(Job job)
            {
                if(!IsOpen) return Order.None;
                if(job==Job.Relief)
                    return Route switch
                    {
                        Branch.SingerOffer or Branch.EdgeOffer => Order.Accept,
                        Branch.SingerPickup => Order.Recover,
                        Branch.EdgePickup => Order.Board,
                        Branch.SingerReturn or Branch.EdgeReturn => Order.HandOver,
                        _ => Order.None
                    };
                if(job!=Job.Survey || !CanSurvey) return Order.None;
                if(Port<0) return Order.Chart;
                return Progress switch
                {
                    Scan.None => Order.Sample,
                    Scan.Sampled when Phase!=Node.SignalA => Order.Align,
                    Scan.Aligned when MetGuests => Order.Receive,
                    _ => Order.None
                };
            }
            internal int Target(Order action) => action switch
            {
                Order.Accept or Order.HandOver or Order.Receive => Port,
                Order.Recover or Order.Sample => First,
                Order.Board => Detour,
                Order.Align => Second,
                Order.Chart => Position,
                _ => -1
            };
        }

        private static bool HasOriginalPort(Node n) => n is Node.SingerAfterWar or Node.EdgeAfterWar or
            Node.EdgeDetour or Node.SignalA or Node.SignalB or Node.Rendezvous or Node.FourSpace;

        private static Branch RouteAt(Node n) => n switch
        {
            Node.SingerAfterWar => Branch.SingerOffer,
            Node.EdgeAfterWar or Node.EdgeDetour => Branch.EdgeOffer,
            _ => Branch.None
        };

        // Called only when a successful player action leaves a known port/stop. No items, no
        // dialogue transitions, no film callbacks. Late 140101 saves may instead chart a new port.
        internal static void Remember(ICommonObjectData data,Snapshot prior,Command command)
        {
            if(prior.EntryStar<0 || prior.EntryStar==int.MaxValue || data==null) return;
            bool fromBranch=command==Command.Continue && RouteAt(prior.Current)!=Branch.None;
            if(!fromBranch && !(prior.Current==Node.FourSpace && command==Command.ContinueFromFourSpace))return;
            int port=data.GetIntValue(PortKey);
            if(port==0)data.SetIntValue(PortKey,prior.EntryStar+1);
            else if(port!=prior.EntryStar+1)return;
            if(fromBranch && data.GetIntValue(BranchKey)==0)
                data.SetIntValue(BranchKey,(int)RouteAt(prior.Current));
        }

        internal static string Perform(ICommonObjectData data, Snapshot story, int position, Journal displayed,
            Job job,Order action,int dial,Func<Item,Delivery> provision)
        {
            var j=new Journal(data,story,position);
            if(!j.SameAs(displayed) || action==Order.None || action!=j.Next(job))
                return "航程有变化，请重新查看委托。";
            if(position<0 || position==int.MaxValue || position!=j.Target(action))
                return "请先抵达委托指定的星系。";

            int key=BranchKey,value;
            var item=Item.None;
            switch(action)
            {
                case Order.Chart: key=PortKey;value=position+1;break;
                case Order.Accept: value=(int)(j.IsSinger?Branch.SingerPickup:Branch.EdgePickup);break;
                case Order.Recover: value=(int)Branch.SingerReturn;break;
                case Order.Board: value=(int)Branch.EdgeReturn;break;
                case Order.HandOver:
                    item=j.IsSinger?Item.Beam:Item.Hive;
                    value=(int)(j.IsSinger?Branch.SingerDone:Branch.EdgeDone);break;
                case Order.Sample: key=SurveyKey;value=(int)Scan.Sampled;break;
                case Order.Align:
                    if(dial != -j.Drift)return "三次脉冲还没对齐。调整乙站时钟，再试一次。";
                    key=SurveyKey;value=(int)Scan.Aligned;break;
                case Order.Receive: item=Item.SurveyShip;key=SurveyKey;value=(int)Scan.Delivered;break;
                default:return "本次委托无需操作。";
            }

            var before=data.GetIntValue(key);
            var oldPort=data.GetIntValue(PortKey);
            Delivery gift=null;
            if(item!=Item.None)
            {
                gift=provision(item);
                if(gift==null)return "交接资料还没备齐，委托已保留。稍后可回来领取。";
            }
            if(data.GetIntValue(key)!=before || data.GetIntValue(PortKey)!=oldPort)
                return "委托已更新，请重新查看。";
            bool delivering=false;
            try
            {
                if(key!=PortKey && oldPort==0)data.SetIntValue(PortKey,checked(j.Port+1));
                data.SetIntValue(key,value);
                if(gift==null)return null;
                delivering=true;
                gift.Apply();
                return gift.Confirmation;
            }
            catch
            {
                // Fail closed on an unrecoverable error in Undo: retaining the receipt is safer
                // than accidentally issuing a second ship. Ordinary write/delivery failures retry.
                if(delivering)gift.Undo();
                if(data.GetIntValue(key)!=before)data.SetIntValue(key,before);
                if(key!=PortKey && oldPort==0 && data.GetIntValue(PortKey)!=oldPort)data.SetIntValue(PortKey,oldPort);
                throw;
            }
        }
    }
}
