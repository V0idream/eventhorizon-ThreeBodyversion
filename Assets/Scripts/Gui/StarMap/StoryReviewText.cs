using Domain.Quests;
using static Domain.Quests.ThreeBodyMainlineFlow;
using Services.Audio;

namespace Gui.StarMap
{
    // Both the live dialogue and the reader use one copy of the authored text and music map.
    internal static class StoryReviewText
    {
        internal static string Dialogue(Node node) => node switch
        {
            Node.Trisolaris => "导航员：「逃出来的船还在用地球的呼号。我们现在关广播，后面的船就找不到我们了。」\n舰长：「频道留着。带他们过去。」",
            Node.Ceasefire => "返港提交三体战报。\n一三七九号监听员：「停火后的十七分钟，频道里一点声音都没有。第十八分钟，有人用你们的呼号求救。」",
            Node.Contacts => "中立站收到两份联络。\n歌者：「中继站还在往外发坐标。再等下去，我的船就得留在靶心上。」\n边缘世界：「最后一艘疏散船还没出来。你先关站，它就找不到出口。」",
            Node.SingerEdge => "导航员：「两条线只够跑一趟。去哪边，我现在改航向。」\n歌者：打退边缘编队、关停中继，走捷径。\n边缘世界：打退歌者伏击、接应疏散船，绕行一站。",
            Node.SingerAfterWar => "歌者：「信号断了。右侧航道已经清出来了，你们直接走。」\n导航员：「那艘疏散船没再回话。」",
            Node.EdgeAfterWar => "边缘世界：「最后一艘过了。别等我们道谢，先离开这里。」\n导航员：「歌者关了近路。得从中立站绕过去。」",
            Node.EdgeDetour => "边缘航路先绕过一座补给星系，然后再核对信标。",
            Node.SignalA => "修理员：「这块星图一直是空的。可刚才，测绘船从里面回来了。」\n先核对第一处信标的实测坐标。",
            Node.SignalB => "导航员：「编号没变。但两张坐标，都是真的。」",
            Node.Rendezvous => "扫描不到入口。信号是从舱内来的。\n陌生来客：「别再沿着外壳找门了。我们就在里面。」",
            Node.FourSpace => "导航员：「对方问我，为什么把『远处』和『外面』分开说。我没答上来。」\n来客：「我们送你一组坐标。那里有人一直在等宇宙安静下来。」",
            Node.ReturnerOffer => "归零者：「旧宇宙走到这里了。要不要和我们一起重启？」",
            Node.RememberChoice => "重启之前，你是否保存记忆体？",
            Node.RefuseConfirm => "归零者：「如果你要我们停下，就亲自来拦。」",
            Node.NewUniverse => "宇宙正常重启。新宇宙寄来一份礼物：旗舰「空幻之梦」。",
            Node.NewUniverseGift => "宇宙正常重启。新宇宙寄来的旗舰「空幻之梦」已在本档领取。",
            Node.MemoryPreserved => "可用于重启的质量不足，宇宙仍停在三维。\n新的三维宇宙里，一个文明找到了你的记忆体。你的全部战舰、星图和科技，都由他们继承。",
            Node.Sovereign => "归零者的舰队再没发来讯号。\n从那天起，所有文明都为你的舰队让开了航道。",
            Node.ParallelTimeline => "你败了。旧宇宙开始重启。\n归零者：「仍愿与我们一战的人，不多。去吧。有一条时间线，和你走过的路一模一样。」",
            _ => string.Empty
        };

        internal static string ArrivalFilm(Node node)
        {
            switch(node)
            {
                case Node.Ceasefire: return "Trisolaris_After_Ceasefire";
                case Node.SingerAfterWar:
                case Node.EdgeAfterWar: return "Neutral_Station_After_Battle";
                case Node.ReturnerOffer: return "zeroer_decision";
                case Node.NewUniverse:
                case Node.NewUniverseGift: return "ending_a_dawn";
                case Node.MemoryPreserved: return "ending_b_memory";
                case Node.Sovereign: return "ending_c_sovereign";
                case Node.ParallelTimeline: return "ending_d_parallel";
                default: return null;
            }
        }

        internal static StoryCue? ScoreFor(Node node)
        {
            switch (node)
            {
                case Node.Ceasefire:
                case Node.Contacts:
                case Node.SingerEdge: return StoryCue.NeutralStation;
                case Node.SingerFight:
                case Node.SingerAfterWar: return StoryCue.Singer;
                case Node.EdgeFight:
                case Node.EdgeAfterWar:
                case Node.EdgeDetour: return StoryCue.Edge;
                case Node.Rendezvous:
                case Node.FourSpace: return StoryCue.FirstContact4D;
                case Node.ReturnerOffer:
                case Node.RememberChoice:
                case Node.RefuseConfirm: return StoryCue.ZeroerDecision;
                case Node.NewUniverse:
                case Node.NewUniverseGift: return StoryCue.EndingA;
                case Node.MemoryPreserved: return StoryCue.EndingB;
                case Node.Sovereign: return StoryCue.EndingC;
                case Node.ParallelTimeline: return StoryCue.EndingD;
                default: return null;
            }
        }

        internal const string MainlineFilms = "Story/Mainline/";
        internal const string SingerFilm = "Singer_Silence_Window";
        internal const string EdgeFilm = "Edge_The_Last_Shuttle";
        internal const string FirstContactFilm = "FourSpace_First_Contact";
        internal const string Salvage1 = "静默打捞\n歌者：「中继站已经关了。还有一只记录匣在绕着第一座信标飞。关掉应答器，把它带回来。」";
        internal const string Salvage2 = "静默打捞\n记录匣每隔几分钟就掠过信标一次。它还亮着，里面有人把整个撤离频道录了下来。";
        internal const string Salvage3 = "静默打捞\n监听员戴上耳机。「别擦掉最后那段。他们在点名。」";
        internal const string Evacuation1 = "晚到的名单\n港务员：「最后一班船是过来了。可名单上还有六个人没签字。他们在绕行站照顾伤员，能接他们一程吗？」";
        internal const string Evacuation2 = "晚到的名单\n五个人已经在气闸旁了。第六个抱着一只折好的担架，说这是他们从家里带出来的最后一件东西。";
        internal const string Evacuation3 = "晚到的名单\n第六个人最后一个签完字，问港务员：「这回，人齐了吗？」";
        internal const string Survey1 = "两地一星\n测绘员：「第一座信标每轮敲三下。把时刻记准，在第二座听听看。」\n两站对时并完成四维接触后，可接收一艘测绘装「多胞体」。";
        internal const string Survey2 = "两地一星\n来客：「你们在两个地方听见的，是同一艘船。」\n会合点外停着四维旗舰「多胞体」。测绘员在交接单上写下新名字：回声。";
        internal const string Survey3 = "两地一星\n「多胞体·回声」的交接单已签收。";
        internal const string Salvage4 = "记录匣留在了中立站。频道从此只在耳机里响起。";
        internal const string Evacuation4 = "六个人的名字都移到了抵达栏。";
    }
}
