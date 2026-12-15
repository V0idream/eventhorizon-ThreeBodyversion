using System;
using System.Collections.Generic;
using Domain.Quests;
using Services.Audio;
using Session;
using static Domain.Quests.ThreeBodyMainlineFlow;
using static Gui.StarMap.StoryReviewText;
using Branch = Gui.StarMap.MainlineAssignments.Branch;

namespace Gui.StarMap
{
    // Plain values only: no Quest, transition, world actions, rewards or decoder callbacks.
    // Rebuild on every open from the current save. Do not retain a list across saves.
    internal static class StoryReviewCatalog
    {
        internal sealed class Chapter
        {
            internal readonly int Id;
            internal readonly string Tag, Title;
            internal readonly List<Page> Pages = new List<Page>();
            internal bool HasMovie { get; private set; }
            internal bool Partial { get; private set; }

            internal Chapter(int id, string tag, string title)
            {
                Id = id; Tag = tag; Title = title;
            }

            internal void Add(string words, string picture = null, string movie = null, StoryCue? score = null)
            {
                Pages.Add(new Page(words, picture, movie, score));
                HasMovie |= movie != null;
            }

            internal void MissingChoice()
            {
                Partial = true;
                Add("这份存档没有留下当时的选择。\n回顾只收录能确认的共同片段。");
            }
        }

        internal readonly struct Page
        {
            internal readonly string Text, Picture, Movie;
            internal readonly StoryCue? Score;
            internal Page(string words, string picture, string movie, StoryCue? cue)
            {
                Text = words; Picture = picture; Movie = movie; Score = cue;
            }
        }

        internal static List<Chapter> Read(ISessionData session, Func<string,string> localize)
        {
            var result = new List<Chapter>();
            var quests = session?.Quests;
            if (quests == null || session.CommonObjects == null) return result;
            string L(string key)
            {
                var text = localize?.Invoke("$" + key);
                return string.IsNullOrWhiteSpace(text) || text == key || text[0] == '$'
                    ? "这段对白暂未收录。" : text.Replace("\\n", "\n").Trim();
            }
            string Said(string key, string reply) => L(key) + "\n\n›  " + L(reply);
            Chapter New(int id, string tag, string title)
            {
                var chapter = new Chapter(id, tag, title);
                result.Add(chapter);
                return chapter;
            }

            bool prologue = quests.HasBeenCompleted(201);
            bool journey = quests.HasBeenCompleted(202);
            if (prologue || journey)
            {
                var c = journey ? New(202, "启程", "前进四") : New(201, "序章", "广播纪元");
                if (prologue)
                {
                    const string prefix = "Textures/ThreeBodyPrologue/story_0";
                    // The original Chinese captions are printed on the images, not in zh.xml.
                    c.Add(L("ThreeBodyPrologue_Message1") + "\n\n自广播纪元来临，", prefix + "1", "Story/Departure201_v2");
                    c.Add("无数人都在恐惧那一天的到来，", prefix + "2");
                    c.Add("而现在，已经来临——", prefix + "3");
                    c.Add("黑暗森林打击来了。", prefix + "4");
                    c.Add("而你，身为星舰地球的一份子，\n即将使用母舰曲率前往星辰大海，恢复人类的荣光！", prefix + "5");
                    c.Add("前进四。", prefix + "6");
                }
                if (journey) c.Add("离开太阳系，驱动母舰驶向星辰大海。\n撤离舰队已经抵达，后续航程等待确认。");
            }
            if (quests.HasBeenCompleted(203))
            {
                var c = New(203, "支线", "圣母的眼泪");
                for (int i = 1; i <= 6; i++)
                    c.Add(L("MothersTears_Image0" + i), "Story/MothersTears/story_0" + i);
            }
            if (quests.HasBeenCompleted(204))
            {
                var c = New(204, "支线", "万年风雪");
                const string prefix = "Story/BeautifulProminence/story_0";
                c.Add(L("BeautifulProminence_Image01"), prefix + "1");
                c.Add(L("BeautifulProminence_Image02"), prefix + "2");
                c.Add(Said("BeautifulProminence_FileExplanation", "BeautifulProminence_CoincidenceOption"));
                c.Add(L("BeautifulProminence_Image03"), prefix + "3");
                c.Add(L("BeautifulProminence_Image04"), prefix + "4");
                c.Add(Said("BeautifulProminence_Dialog1", "BeautifulProminence_NameOption"));
                c.Add(Said("BeautifulProminence_Dialog2", "BeautifulProminence_HistoryOption"));
                c.Add(Said("BeautifulProminence_Dialog3", "BeautifulProminence_SaluteOption"));
            }
            if (quests.HasBeenCompleted(205))
            {
                var c = New(205, "边境", "边界战争");
                const string prefix = "Story/BorderWar/story_0";
                c.Add(L("BorderWar_Image01"), prefix + "1", "Story/Notices205_10");
                int side = StoryReviewHistory.Choice(session, 205);
                if (side == 0) { c.Add(L("BorderWar_Choice")); c.MissingChoice(); }
                else
                {
                    var route = side == 1 ? "Singer" : side == 2 ? "Edge" : "Independent";
                    c.Add(Said("BorderWar_Choice", "BorderWar_Choose" + route));
                    var picture = prefix + (side + 1);
                    c.Add(L("BorderWar_Image0" + (side + 1)), picture, side == 3 ? "Story/Independent205_690" : null);
                    if (side != 3)
                    {
                        c.Add(L("BorderWar_" + route + "Turn"), picture);
                        c.Add(L("BorderWar_" + route + "Finale"), picture);
                    }
                }
            }
            if (quests.HasBeenCompleted(206))
            {
                var c = New(206, "边境", "停火之后");
                c.Add(Said("AC_Radio", "AC_Acknowledge"), movie:"Story/Harbor206_v1");
                c.Add(Said("AC_Dock","AC_SetOut"));
                // A stopped patrol and an active patrol have different dialogue. Never infer
                // the patrol's state on a maintenance detour from current database contents.
                switch (StoryReviewHistory.Choice(session, 206))
                {
                    case 1: c.Add(Said("AC_Patrol", "AC_Engage")); break;
                    case 2: c.Add(L("AC_Bypass") + "\n\n" + L("AC_Wire")); break;
                    default: c.MissingChoice(); break;
                }
                c.Add(Said("AC_Relit", "AC_Answer"));
                c.Add(Said("AC_Meet", "AC_Pilot"));
                c.Add(Said("AC_Order", "AC_AskTime"), movie:"Story/Delivery206_75");
                c.Add(L("AC_Seven"), movie:"Story/Watch206_76");
            }
            if (quests.HasBeenCompleted(207))
            {
                var c = New(207, "委托", "失物清单");
                c.Add(L("LM_Offer"));
                c.Add(L("LM_Frame"));
                switch (StoryReviewHistory.Choice(session, 207))
                {
                    case 1: c.Add(Said("LM_Pods", "LM_SeedLetters")); c.Add(L("LM_NoPump")); break;
                    case 2: c.Add(Said("LM_Pods", "LM_SeedPump")); c.Add(L("LM_NoLetters")); break;
                    case 3: c.Add(Said("LM_Pods", "LM_LettersPump")); c.Add(L("LM_NoSeed")); break;
                    default: c.Add(L("LM_Pods")); c.MissingChoice(); break;
                }
            }
            if (quests.HasBeenCompleted(208))
            {
                var c = New(208, "委托", "没有识别码的船");
                c.Add(L("US_Offer"));
                c.Add(L("US_Radio"));
                switch (StoryReviewHistory.Choice(session, 208))
                {
                    case 1: c.Add(Said("US_Call", "US_Check")); c.Add(L("US_Record")); c.Add(L("US_Intel")); break;
                    case 2: c.Add(Said("US_Call", "US_Guide")); c.Add(L("US_Turn")); c.Add(L("US_Supply")); break;
                    case 3: c.Add(Said("US_Call", "US_Wave")); c.Add(L("US_Receipt")); break;
                    default: c.Add(L("US_Call")); c.MissingChoice(); break;
                }
            }
            if (journey) Mainline(session, result);
            return result;
        }

        // A node describes the *next* live decision. Only predecessors proved by that node
        // belong here. In particular: starting, losing or retreating from a fight is not winning it.
        private static void Mainline(ISessionData session, List<Chapter> result)
        {
            var state = MainlineStoryRuntime.Read(session);
            if (state.Epoch < 0) return;
            var n = state.Current;
            var stage = n switch
            {
                Node.Ceasefire => 1,
                Node.Contacts => 2,
                Node.SingerEdge or Node.SingerFight or Node.EdgeFight => 3,
                Node.SingerAfterWar or Node.EdgeAfterWar => 4,
                Node.EdgeDetour => 5,
                Node.SignalA => 6,
                Node.SignalB => 7,
                Node.Rendezvous => 8,
                Node.FourSpace => 9,
                Node.ReturnerOffer or Node.RememberChoice or Node.RefuseConfirm or Node.ReturnerFight => 10,
                Node.NewUniverse or Node.NewUniverseGift or Node.MemoryPreserved or
                    Node.Sovereign or Node.ParallelTimeline => 11,
                _ => 0
            };
            if (stage == 0) return;
            Chapter New(int id, string tag, string title)
            {
                var chapter = new Chapter(id, tag, title);
                result.Add(chapter);
                return chapter;
            }

            var tri = New(211, "主线", "地球的呼号");
            tri.Add(Dialogue(Node.Trisolaris));
            if (stage >= 2) tri.Add(Dialogue(Node.Ceasefire), movie:MainlineFilms + ArrivalFilm(Node.Ceasefire), score:StoryCue.NeutralStation);
            if (stage >= 3) tri.Add(Dialogue(Node.Contacts));
            if (stage < 4) return;

            var data = session.CommonObjects;
            var branch = (Branch)data.GetIntValue(MainlineAssignments.BranchKey);
            var port = data.GetIntValue(MainlineAssignments.PortKey);
            // The local assignment ledger is written by the main story at the shared checkpoint.
            // The unrelated 205 allegiance, diplomacy score and equipment are never evidence.
            bool valid = port > 0 && (stage > 9 || state.EntryStar < 0 || port - 1 == state.EntryStar);
            bool singer = n == Node.SingerAfterWar || (stage >= 6 && valid &&
                branch is Branch.SingerOffer or Branch.SingerPickup or Branch.SingerReturn or Branch.SingerDone);
            bool edge = n is Node.EdgeAfterWar or Node.EdgeDetour || (stage >= 6 && valid &&
                branch is Branch.EdgeOffer or Branch.EdgePickup or Branch.EdgeReturn or Branch.EdgeDone);

            var war = New(212, "主线", singer ? "静默窗口" : edge ? "最后一班" : "中立站");
            war.Add(Dialogue(Node.SingerEdge));
            if (singer || edge)
            {
                var outcome = singer ? Node.SingerAfterWar : Node.EdgeAfterWar;
                war.Add(singer ? "静默窗口：站在歌者一边" : "最后一班：协助边缘世界撤离",
                    movie:MainlineFilms + (singer ? SingerFilm : EdgeFilm), score:ScoreFor(outcome));
                if (stage >= 5)
                    war.Add(Dialogue(outcome), movie:MainlineFilms + ArrivalFilm(outcome), score:StoryCue.NeutralStation);
                if (edge && stage >= 6) war.Add(Dialogue(Node.EdgeDetour));
            }
            else
            {
                war.MissingChoice();
                war.Add("中立站 · 战后", movie:MainlineFilms + ArrivalFilm(Node.SingerAfterWar), score:StoryCue.NeutralStation);
            }

            if (valid && singer && branch == Branch.SingerDone)
            {
                var c = New(221, "委托", "静默打捞");
                c.Add(Salvage1); c.Add(Salvage2); c.Add(Salvage3); c.Add(Salvage4);
            }
            if (valid && edge && branch == Branch.EdgeDone)
            {
                var c = New(222, "委托", "晚到的名单");
                c.Add(Evacuation1); c.Add(Evacuation2); c.Add(Evacuation3); c.Add(Evacuation4);
            }
            if (stage < 7) return;
            var contact = New(213, "主线", "两处信标");
            contact.Add(Dialogue(Node.SignalA));
            if (stage >= 8) contact.Add(Dialogue(Node.SignalB));
            if (stage >= 9)
                contact.Add(Dialogue(Node.Rendezvous), movie:MainlineFilms + FirstContactFilm, score:StoryCue.FirstContact4D);
            if (stage >= 10) contact.Add(Dialogue(Node.FourSpace));
            if (stage >= 9 && valid && data.GetIntValue(MainlineAssignments.SurveyKey) == (int)MainlineAssignments.Scan.Delivered)
            {
                var c = New(223, "委托", "两地一星");
                c.Add(Survey1); c.Add(Survey2); c.Add(Survey3);
            }

            if (stage < 10) return;
            int endings = StoryReviewHistory.RecordedEndings(session) | StoryReviewHistory.Ending(n) |
                          (state.GiftClaimed ? 1 : 0);
            if (endings == 0) return;
            var question = New(214, "主线", "归零者的提问");
            question.Add(Dialogue(Node.ReturnerOffer), movie:MainlineFilms + ArrivalFilm(Node.ReturnerOffer), score:StoryCue.ZeroerDecision);
            void End(int id, Node ending, string title, string reply)
            {
                if ((endings & StoryReviewHistory.Ending(ending)) == 0) return;
                var c = New(id, "结局", title);
                var prompt = ending is Node.NewUniverse or Node.NewUniverseGift or Node.MemoryPreserved
                    ? Node.RememberChoice : Node.RefuseConfirm;
                c.Add(Dialogue(prompt) + "\n\n›  " + reply);
                c.Add(Dialogue(ending), movie:MainlineFilms + ArrivalFilm(ending), score:ScoreFor(ending));
            }
            End(231, state.GiftClaimed ? Node.NewUniverseGift : Node.NewUniverse, "新宇宙的礼物", "不保存记忆体");
            End(232, Node.MemoryPreserved, "记忆体", "保存记忆体");
            End(233, Node.Sovereign, "宇宙主宰", "向归零者开战");
            End(234, Node.ParallelTimeline, "另一条时间线", "向归零者开战");
        }
    }
}

