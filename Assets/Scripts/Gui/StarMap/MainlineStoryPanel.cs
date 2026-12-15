using System;
using Branch = Gui.StarMap.MainlineAssignments.Branch;
using Job = Gui.StarMap.MainlineAssignments.Job;
using Order = Gui.StarMap.MainlineAssignments.Order;
using Scan = Gui.StarMap.MainlineAssignments.Scan;
using System.Collections.Generic;
using Gui.Quests;
using Domain.Quests;
using Services.Audio;
using UnityEngine;
using UnityEngine.UI;
using static Domain.Quests.ThreeBodyMainlineFlow;
using static Gui.StarMap.StoryReviewText;

namespace Gui.StarMap
{
    internal sealed class MainlineStoryPanel
    {
        private readonly MainlineStoryRuntime _runtime;
        private readonly GameObject _sheet;
        private readonly Text _body,_status;
        private readonly Button[] _buttons=new Button[3];
        private readonly Text[] _labels=new Text[3];
        private readonly Font _font;
        private readonly Action _beforeBattle;
        private StoryCue? _shownCue;
        private int _scoreLease;
        private Action _cancelPending;
        private readonly HashSet<string> _seenFilms = new HashSet<string>();
        private readonly Button _replay;

        internal MainlineStoryPanel(RectTransform parent, MainlineStoryRuntime runtime, Action beforeBattle, Action<int> review)
        {
            _runtime=runtime;_beforeBattle=beforeBattle;
            _font=Resources.Load<Font>("UI/Fonts/NotoSansCJKsc-Regular")??Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var launch=Button(parent,"MainlineOpen","主线航程",.232f,.013f,.425f,.082f,Open).button;
            _sheet=Block(parent,"MainlineSheet",.01f,.091f,.99f,.995f).gameObject;
            var sheet=(RectTransform)_sheet.transform;
            var bg=sheet.gameObject.AddComponent<Image>();bg.color=new Color(.026f,.065f,.105f);
            Label(sheet,"RouteHeading","主线航程",.061f,.81f,.280f,.93f,34);
            var jobs=Button(sheet,"MainlineAssignments","航程委托",.293f,.81f,.51f,.93f,null);
            _jobs=jobs.button;_jobsCaption=jobs.text;
            _jobs.gameObject.SetActive(false);
            Button(sheet,"MainlineBack","返回目录",.729f,.81f,.91f,.93f,Close);
            _body=Label(sheet,"MainlineDialogue","",.06f,.37f,.94f,.8f,29);
            _status=Label(sheet,"MainlineStatus","",.06f,.275f,.94f,.36f,19);
            for(int i=0;i<3;i++)
            {
                var y=.025f+.082f*(2-i);var d=Button(sheet,"MainlineOption"+i,"",.065f,y,.935f,y+.072f,null);
                _buttons[i]=d.button;_labels[i]=d.text;
            }
            _replay=Button(sheet,"MainlineReplay","剧情回顾",.533f,.81f,.713f,.93f,()=>review(0)).button;
            _sheet.SetActive(false);
        }

        internal void Close()
        {
            var stop=_cancelPending;
            _cancelPending=null;
            _sheet.SetActive(false);
            stop?.Invoke();
            ThreeBodyCinema.CancelMainline(_sheet);
            SetScore(null);
        }
        private Session.Content.IQuestData _seenIn;
        private void Open()
        {
            if (!ReferenceEquals(_seenIn, _runtime.QuestSource))
            {
                _seenFilms.Clear();
                _seenIn = _runtime.QuestSource;
            }
            SetScore(null);
            _sheet.SetActive(true);
            _sheet.transform.SetAsLastSibling();
            Refresh(null);
        }

        private void Option(int index,string caption,Command c,bool battle=false,int epoch=-1)
        {
            var button=_buttons[index];button.gameObject.SetActive(true);
            _labels[index].text=caption;button.onClick.RemoveAllListeners();
            button.onClick.AddListener(()=>{
                if(_cancelPending!=null)return;
                var source=_runtime.Current;
                if(c==Command.JoinSinger || c==Command.JoinEdge)
                {
                    bool singer=c==Command.JoinSinger;
                    Play(singer?SingerFilm:EdgeFilm,singer?StoryCue.Singer:StoryCue.Edge,
                        source,()=>Execute(c,true,epoch));
                }
                else if(c==Command.Continue && source.Current==Node.Rendezvous)
                    Play(FirstContactFilm,StoryCue.FirstContact4D,source,()=>Execute(c,false,epoch));
                else Execute(c,battle,epoch);
            });
        }

        private void Execute(Command command,bool battle,int epoch)
        {
            var error=_runtime.Execute(command,epoch);
            if(error==null&&battle){Close();_beforeBattle?.Invoke();}
            else Refresh(error);
        }

        private void Play(string film,StoryCue? cue,Snapshot source,Action after)
        {
            if(_cancelPending!=null||!_sheet.activeInHierarchy)return;
            // A clip gets a fresh cue from the first presented frame, even if the
            // preceding dialogue or replay used the same cue.
            SetScore(null);
            foreach(var button in _buttons)button.interactable=false;
            _replay.interactable=false;
            _jobs.interactable=false;
            bool settled=false;
            Action unlock=()=>{
                foreach(var button in _buttons)button.interactable=true;
                _replay.interactable=true;
                _jobs.interactable=true;
            };
            _cancelPending=()=>{settled=true;unlock();};
            ThreeBodyCinema.ShowMainline(_sheet,MainlineFilms+film,()=>{
                if(settled||!_sheet.activeInHierarchy)return 0;
                SetScore(cue);
                return _scoreLease;
            },result=>{
                if(settled)return;
                settled=true;
                _cancelPending=null;
                unlock();
                if(!_sheet.activeInHierarchy)return;
                var now=_runtime.Current;
                if(result==CutResult.Cancelled || now.Current!=source.Current ||
                   now.Epoch!=source.Epoch || now.EntryStar!=source.EntryStar ||
                   now.GiftClaimed!=source.GiftClaimed){Refresh(null);return;}
                // Fallback (missing clip, decoder error or reduced motion) and Skip both
                // let the confirmed action finish once, without making the film authoritative.
                if(after!=null)after();else Refresh(null);
            });
        }

        internal Action PauseForReview()
        {
            if (_cancelPending != null) return null;
            var earlier = _shownCue;
            SetScore(null);
            // Do not Refresh here: it may start a live arrival sequence.
            return () => { if (_sheet && _sheet.activeInHierarchy) SetScore(earlier); };
        }

        private void AtObjective(string title)
        {
            var target=_runtime.RequiredStar;
            if(target<0){_status.text="航点不可用，当前进度已保留。";return;}
            if(_runtime.Position==target){Option(0,title,Command.Continue);return;}
            _status.text="目标星系编号："+target;
            var b=_buttons[0];b.gameObject.SetActive(true);_labels[0].text="前往目标星系";
            b.onClick.AddListener(()=>{
                if(_cancelPending!=null)return;
                if(_runtime.TravelToObjective()){Close();_beforeBattle?.Invoke();}
                else _status.text="航线暂不可达，请先在星图补给或靠近目标。";
            });
        }

        private readonly Button _jobs;
        private readonly Text _jobsCaption;
        private int _clockOffset;

        private void JobOption(int index,string caption,Action action)
        {
            var button=_buttons[index];
            _labels[index].text=caption;
            button.gameObject.SetActive(true);
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(()=>{if(_cancelPending==null)action();});
        }

        private void JobPage(string back,Action goBack)
        {
            foreach(var button in _buttons)
            {
                button.gameObject.SetActive(false);
                button.onClick.RemoveAllListeners();
            }
            _jobsCaption.text=back;
            _jobs.onClick.RemoveAllListeners();
            _jobs.onClick.AddListener(()=>{if(_cancelPending==null)goBack();});
            _status.text="";
        }

        private void OpenJobs()
        {
            var j=_runtime.AssignmentLog;
            if(!j.IsOpen){Refresh(null);return;}
            _clockOffset=0;
            JobPage("返回主线",()=>Refresh(null));
            _body.text="航程委托\n不急着答复。航行途中，随时可以回来。";
            if(j.Port>=0)_status.text="交接港："+j.Port+"  ·  当前星系："+j.Position;
            int i=0;
            if(j.Route!=Branch.None)
                JobOption(i++,(j.IsSinger?"静默打捞":"晚到的名单")+(j.ReliefDone?"  ·  已交接":""),
                    ()=>ShowJob(Job.Relief));
            if(j.CanSurvey)
                JobOption(i++,"两地一星"+(j.Progress==Scan.Delivered?"  ·  已交接":""),
                    ()=>ShowJob(Job.Survey));
            JobOption(i,"继续主线",()=>Refresh(null));
        }

        private void ShowJob(Job job,string note=null)
        {
            var j=_runtime.AssignmentLog;
            if(!j.IsOpen){Refresh(null);return;}
            JobPage("委托目录",OpenJobs);
            var step=j.Next(job);
            int target=j.Target(step);
            var prompt="";
            bool at=target>=0&&j.Position==target;
            if(job==Job.Relief)
            {
                if(j.Route==Branch.None){OpenJobs();return;}
                var reward=j.IsSinger?"静滞光束":"无人机母巢";
                var title=j.IsSinger?"静默打捞":"晚到的名单";
                switch(step)
                {
                    case Order.Accept:
                        _body.text=j.IsSinger
                            ?Salvage1
                            :Evacuation1;
                        prompt="接下委托  ·  回港交接后获得"+reward;
                        break;
                    case Order.Recover:
                        _body.text=Salvage2;
                        prompt="关闭应答器，收回记录匣";break;
                    case Order.Board:
                        _body.text=Evacuation2;
                        prompt="接六人和担架上船";break;
                    case Order.HandOver:
                        _body.text=j.IsSinger?Salvage3
                            :Evacuation3;
                        prompt="回港交接  ·  领取"+reward;break;
                    default:
                        _body.text=title+"\n"+(j.IsSinger?Salvage4:Evacuation4)+
                            "\n已领取："+reward+"一件。";
                        break;
                }
            }
            else
            {
                switch(step)
                {
                    case Order.Chart:
                        _body.text="两地一星\n旧航海日志只留下两声回波。可在当前星系选定新的会合点，重新校准两座信标。";
                        prompt="以当前星系 "+j.Position+" 为会合点";break;
                    case Order.Sample:
                        _body.text=Survey1;
                        prompt="记录甲站三次脉冲";break;
                    case Order.Align:
                        _body.text="两地一星\n甲站记录："+j.Pulses(0)+" 秒\n乙站读数："+j.Pulses(j.Drift+_clockOffset)+
                            " 秒\n调整乙站时钟，直至三次脉冲都与甲站重合。";
                        if(at)
                        {
                            JobOption(0,"乙站时钟  ·  回拨一秒",()=>{_clockOffset=Math.Max(-3,_clockOffset-1);ShowJob(job);});
                            JobOption(1,"乙站时钟  ·  前推一秒",()=>{_clockOffset=Math.Min(3,_clockOffset+1);ShowJob(job);});
                            JobOption(2,"锁定这组读数",()=>SubmitJob(j,job,step));
                            _status.text=note??("当前调整："+_clockOffset+" 秒  ·  可调整范围：−3 至 +3 秒");
                            return;
                        }
                        break;
                    case Order.Receive:
                        _body.text=Survey2;
                        prompt="接收「多胞体·回声」  ·  基础测绘装";break;
                    default:
                        _body.text=j.Progress==Scan.Delivered?Survey3
                            :j.Progress==Scan.Sampled?"甲站记录："+j.Pulses(0)+" 秒。\n先在主线登记第一处信标，再到乙站对时。"
                            :"两张坐标上的脉冲分毫不差。等见到四维来客，再回会合点问个明白。";
                        break;
                }
            }

            _status.text=note??(target>=0?"目标星系："+target+"  ·  当前星系："+j.Position:"");
            if(step!=Order.None)
            {
                if(at)JobOption(0,prompt,()=>SubmitJob(j,job,step));
                else JobOption(0,"前往星系 "+target,()=>{
                    if(_runtime.TravelForJob(job,j)){Close();_beforeBattle?.Invoke();}
                    else ShowJob(job,"请在星图靠近目标或补给后再试。");
                });
            }
            JobOption(1,"返回委托目录",OpenJobs);
            JobOption(2,"继续主线",()=>Refresh(null));
        }

        private void SubmitJob(MainlineAssignments.Journal j,Job job,Order step)
        {
            var note=_runtime.AdvanceJob(j,job,step,_clockOffset);
            ShowJob(job,note);
        }

        private void Refresh(string error)
        {
            var state=_runtime.Current;
            _status.text=error??"";
            foreach(var b in _buttons){b.gameObject.SetActive(false);b.onClick.RemoveAllListeners();}
            var text="";
            switch(state.Current)
            {
                case Node.Dormant:
                    text=_runtime.JourneyComplete?"撤离舰队已经抵达，后续航程等待确认。":"完成开篇撤离与航程任务后，再从这里进入主线。";
                    if(_runtime.JourneyComplete) Option(0,"接续航程",Command.Begin);
                    break;
                case Node.Trisolaris:
                    text=StoryReviewText.Dialogue(state.Current);
                    Option(0,"向三体舰队发起进攻",Command.EngageTrisolaris,true);break;
                case Node.Ceasefire:
                    text=StoryReviewText.Dialogue(state.Current);
                    AtObjective("返港并提交战报");break;
                case Node.Contacts:
                    text=StoryReviewText.Dialogue(state.Current);
                    Option(0,"查看可选航线",Command.Continue);break;
                case Node.SingerEdge:
                    text=StoryReviewText.Dialogue(state.Current);
                    Option(0,"静默窗口：站在歌者一边",Command.JoinSinger,true);
                    Option(1,"最后一班：协助边缘世界撤离",Command.JoinEdge,true);break;
                case Node.SingerAfterWar:
                    text=StoryReviewText.Dialogue(state.Current);
                    AtObjective("返港休整，走歌者捷径");break;
                case Node.EdgeAfterWar:
                    text=StoryReviewText.Dialogue(state.Current);
                    AtObjective("返港休整，沿边缘航路绕行");break;
                case Node.EdgeDetour:
                    text=StoryReviewText.Dialogue(state.Current);
                    AtObjective("抵达绕行站");break;
                case Node.SignalA:
                    text=StoryReviewText.Dialogue(state.Current);
                    AtObjective("记录第一处信标读数");break;
                case Node.SignalB:
                    text=StoryReviewText.Dialogue(state.Current);
                    AtObjective("记录第二处信标读数");break;
                case Node.Rendezvous:
                    text=StoryReviewText.Dialogue(state.Current);
                    AtObjective("抵达安全会合点，接触四维舰");break;
                case Node.FourSpace:
                    text=StoryReviewText.Dialogue(state.Current);
                    if (error == null && _runtime.ResearchSurvey?.FourSpaceArchiveOpen == true)
                        _status.text = "已获首测 30 点 · 新星系首次平定再获 2 点 · 各地工坊可代工";
                    Option(0,"完成四维接触，继续航行",Command.ContinueFromFourSpace);break;
                case Node.ReturnerOffer:
                    text=StoryReviewText.Dialogue(state.Current);
                    if(error==null)_status.text="（以下选项均可回溯，不会真实删档。）";
                    Option(0,"同意重启",Command.Agree);
                    Option(1,"不同意重启",Command.Refuse);break;
                case Node.RememberChoice:
                    text=StoryReviewText.Dialogue(state.Current);
                    if(error==null)_status.text="（以下选项均可回溯，不会真实删档。）";
                    Option(0,"不保存记忆体",Command.ForgetMemory);
                    Option(1,"保存记忆体",Command.KeepMemory);
                    Option(2,"回到上一个选择",Command.Back);break;
                case Node.RefuseConfirm:
                    text=StoryReviewText.Dialogue(state.Current);
                    if(error==null)_status.text="（以下选项均可回溯，不会真实删档。）";
                    Option(0,"确认，向归零者开战",Command.EngageReturners,true);
                    Option(1,"回到上一个选择",Command.Back);break;
                case Node.NewUniverse:
                    text=StoryReviewText.Dialogue(state.Current);
                    Option(0,"领取旗舰「空幻之梦」",Command.ClaimGift);
                    Option(1,"回溯到归零者的提问",Command.Revisit);break;
                case Node.NewUniverseGift:
                    text=StoryReviewText.Dialogue(state.Current);
                    Option(0,"回溯到归零者的提问",Command.Revisit);break;
                case Node.MemoryPreserved:
                    text=StoryReviewText.Dialogue(state.Current);
                    Option(0,"回溯到归零者的提问",Command.Revisit);break;
                case Node.Sovereign:
                    text=StoryReviewText.Dialogue(state.Current);
                    if(error==null)_status.text="结局结果：宇宙主宰　｜　各文明：敬畏（999）　｜　跨文明交易免付费";
                    Option(0,"回溯到归零者的提问",Command.Revisit);break;
                case Node.ParallelTimeline:
                    text=StoryReviewText.Dialogue(state.Current);
                    Option(0,"回溯到归零者的提问",Command.Revisit);break;
                case Node.TrisolarisFight:
                case Node.SingerFight:
                case Node.EdgeFight:
                case Node.ReturnerFight:
                    text="这次战斗没有提交结果。你可以回到战前选择，不会被计为战败。";
                    Option(0,"返回战前选择",Command.Retreat,epoch:state.Epoch);break;
                default:text="本档记录了当前版本无法识别的阶段，未改动进度。";break;
            }
            _body.text=text;
            _jobs.gameObject.SetActive(_runtime.AssignmentLog.IsOpen);
            _jobsCaption.text="航程委托";
            _jobs.onClick.RemoveAllListeners();
            _jobs.onClick.AddListener(()=>{if(_cancelPending==null)OpenJobs();});
            var cue=ScoreFor(state.Current);
            SetScore(cue);
            var film=ArrivalFilm(state.Current);
            bool atPort=state.Current is Node.Ceasefire or Node.SingerAfterWar or Node.EdgeAfterWar;
            if(film!=null && (!atPort || _runtime.Position==_runtime.RequiredStar) &&
               _seenFilms.Add(film+":"+state.Epoch))
                Play(film,film=="Neutral_Station_After_Battle"?StoryCue.NeutralStation:cue,state,null);
        }

        private void SetScore(StoryCue? next)
        {
            if (next == _shownCue) return;
            StoryScore.Stop(_scoreLease);
            _shownCue = next;
            // The score remains a low bed for the narrative panel; closing for actual
            // gameplay battle immediately returns music ownership to the combat playlist.
            _scoreLease = next.HasValue ? StoryScore.Begin(next.Value, _sheet, true) : 0;
        }

        private static RectTransform Block(RectTransform p,string name,float x0,float y0,float x1,float y1)
        {
            var go=new GameObject(name,typeof(RectTransform));go.layer=p.gameObject.layer;
            var r=(RectTransform)go.transform;r.SetParent(p,false);
            r.anchorMin=new Vector2(x0,y0);r.anchorMax=new Vector2(x1,y1);r.offsetMin=r.offsetMax=Vector2.zero;
            return r;
        }
        private Text Label(RectTransform p,string name,string value,float x0,float y0,float x1,float y1,int size)
        {
            var t=Block(p,name,x0,y0,x1,y1).gameObject.AddComponent<Text>();
            t.text=value;t.font=_font;t.fontSize=size;t.resizeTextForBestFit=true;t.resizeTextMinSize=14;t.resizeTextMaxSize=size;
            t.alignment=TextAnchor.MiddleLeft;t.color=Color.white;t.raycastTarget=false;
            return t;
        }
        private (Button button,Text text) Button(RectTransform p,string name,string value,float x0,float y0,float x1,float y1,Action a)
        {
            var r=Block(p,name,x0,y0,x1,y1);var bg=r.gameObject.AddComponent<Image>();bg.color=new Color(.087f,.23f,.30f);
            var button=r.gameObject.AddComponent<Button>();button.targetGraphic=bg;
            if(a!=null)button.onClick.AddListener(()=>a());
            var t=Label(r,"Caption",value,.035f,.025f,.965f,.975f,23);
            t.alignment=TextAnchor.MiddleCenter;
            return (button,t);
        }
    }
}

