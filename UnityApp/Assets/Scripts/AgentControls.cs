using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using WhaleFocus.Ai;

namespace WhaleFocus
{
    public partial class HudView
    {
        // The same ChatPanel owns both the composer and the history. Only attach
        // context controls to it. No full-screen overlay or second task field.
        internal void BuildAgent(AiService service, WhaleFocusApp app)
        {
            var chat=service.panel;
            var root=(RectTransform)transform;
            var font=UiFont();
            var strip=(RectTransform)root.Find("RoomControls");
            var open=MakeButton(strip,"Project",font,329,8,78,38,UiTheme.Track,null,out var title,14);
            title.text="Agent";
            var host=MakeRect("AgentContext",chat.Root);
            Place(host,Vector2.zero,Vector2.zero,new Vector2(0,50),new Vector2(360,42));
            host.gameObject.SetActive(false);
            var agent=host.gameObject.AddComponent<ProjectAgent>();
            agent.ai=service;
            agent.DeskVoice=()=>{
                var cast=app.characterRoot?app.characterRoot.GetComponentInChildren<CastModel>():null;
                int index=Array.IndexOf(CastModel.Ids,cast?.Id);
                return index<0?"":"你是桌边的"+CastModel.Labels[index]+"。"+PersonaTable.Find(cast.Id)?.tone;
            };
            var stage=host.gameObject.AddComponent<AgentScene>();
            stage.Bind(agent,app,font);
            var subtitles=MakeSubtitles(root,agent,font,app);
            var surface=UiTheme.CardBg;surface.a=.97f;
            Skin(host,surface,15).raycastTarget=true;

            RectTransform Inline(string name,float height){
                var card=MakeRect(name,host);
                Place(card,Vector2.zero,Vector2.zero,new Vector2(0,49),new Vector2(360,height));
                Skin(card,surface,16,UiTheme.CardEdge).raycastTarget=true;
                return card;
            }
            Button Chip(RectTransform parent,string id,string text,float x,float y,float w,out Text label){
                var btn=MakeButton(parent,id,font,x,y,w,32,UiTheme.Track,UiTheme.CardEdge,out label,14);
                label.supportRichText=false;label.text=text;
                return btn;
            }
            Text Line(RectTransform parent,string text,float y,int size,Color color){
                var label=At(MakeLabel("Label",parent,font,size,color,TextAnchor.MiddleLeft),13,y,334,24);
                label.supportRichText=false;label.text=text;label.raycastTarget=false;
                return label;
            }
            void Accent(Button b,Text t,bool active){
                b.image.color=active?UiTheme.Ice:UiTheme.Track;
                t.color=active?UiTheme.OnColor(UiTheme.Ice):UiTheme.Body;
            }

            var folder=Chip(host,"Pick","选择文件夹",5,5,111,out var folderText);
            var mode=Chip(host,"Mode","只读",120,5,54,out var modeText);
            var log=Chip(host,"Record","记录",178,5,54,out var logText);
            var prefs=Chip(host,"Options","选项",236,5,54,out var prefsText);
            var leave=Chip(host,"Leave","聊天",294,5,61,out _);
            var options=Inline("AgentOptions",206);
            var saved=Line(options,"",8,14,UiTheme.Cyan);
            var foldOptions=Chip(options,"Fold","收起",290,6,58,out _);
            Line(options,"Agent 模型                                  思考强度",40,13,UiTheme.Secondary);
            var fields=new ModelFields(options,font,"Agent",66,12,211,230,118);
            foldOptions.onClick.AddListener(()=>Fold());
            var engine=Chip(options,"Engine","OpenCode",12,114,116,out var engineText);
            var fresh=Chip(options,"Clear","新会话",134,114,91,out _);
            var undo=Chip(options,"Undo","撤销预览",231,114,117,out _);
            var pathLabel=Line(options,"",153,13,UiTheme.Secondary);
            pathLabel.alignment=TextAnchor.UpperLeft;
            pathLabel.rectTransform.sizeDelta=new Vector2(334,50);
            pathLabel.verticalOverflow=VerticalWrapMode.Truncate;
            var review=Inline("AgentRecord",298);
            var heading=Line(review,"",11,15,UiTheme.Cyan);
            var copy=Chip(review,"Copy","复制",219,7,61,out _);
            var collapse=Chip(review,"Collapse","收起",286,7,62,out _);
            var view=At(MakeRect("Viewport",review),12,47,336,198);
            Paint(view,UiTheme.Track).raycastTarget=true;
            view.gameObject.AddComponent<RectMask2D>();
            var scroll=view.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal=false;scroll.viewport=view;scroll.scrollSensitivity=38;
            scroll.movementType=ScrollRect.MovementType.Clamped;
            var content=At(MakeRect("Content",view),0,0,336,196);
            scroll.content=content;
            var blocks=new List<Text>();
            string displayed=null;
            void Display(bool reset){
                if(!reset&&displayed==agent.Output)return;
                displayed=agent.Output;
                int offset=0,used=0;float y=7;
                // Keep each block below the Unity UI vertex limit, including
                // unbroken diffs. Escape rich text and keep the exact text for copy.
                while(offset<displayed.Length){
                    int count=Math.Min(3600,displayed.Length-offset);
                    if(offset+count<displayed.Length){
                        int line=displayed.LastIndexOf('\n',offset+count-1,count);
                        if(line>=offset+800)count=line-offset+1;
                        else if(char.IsHighSurrogate(displayed[offset+count-1]))count--;
                    }
                    if(used==blocks.Count){
                        var part=MakeLabel("Entry",content,font,15,UiTheme.Body,TextAnchor.UpperLeft);
                        part.supportRichText=false;part.raycastTarget=false;
                        part.horizontalOverflow=HorizontalWrapMode.Wrap;
                        part.verticalOverflow=VerticalWrapMode.Overflow;
                        blocks.Add(part);
                    }
                    var label=blocks[used++];label.gameObject.SetActive(true);
                    At(label.rectTransform,9,y,318,30);
                    label.text=displayed.Substring(offset,count);
                    float height=Mathf.Ceil(label.preferredHeight)+4;
                    label.rectTransform.sizeDelta=new Vector2(318,height);
                    offset+=count;y+=height;
                }
                for(int i=used;i<blocks.Count;i++)blocks[i].gameObject.SetActive(false);
                content.sizeDelta=new Vector2(336,Mathf.Max(198,y+8));
                if(reset){scroll.StopMovement();content.anchoredPosition=Vector2.zero;}
            }
            var accept=Chip(review,"Approve","确认写入",182,254,166,out var acceptText);
            var reject=Chip(review,"Reject","拒绝并停止",12,254,162,out var rejectText);
            var actions=Inline("Actions",44);
            var see=Chip(actions,"Request","查看请求",6,6,174,out var seeText);
            var stop=Chip(actions,"Stop","停止任务",186,6,168,out var stopText);
            bool menu=false,turn=false;
            void Bind(){
                var cfg=service.config;
                fields.Bind(cfg.providerId,cfg.agentModel,cfg.agentEffort);
                saved.text=(cfg.IsPlan?"Token Plan":ProviderRegistry.Find(cfg.providerId)?.displayName)+"  ·  任务设置";
            }
            void Fold(){
                fields.Hide();menu=false;agent.ShowDesk();
            }
            void Options(){
                if(agent.Running||agent.NeedsReview)return;
                if(menu){Fold();return;}
                menu=true;Bind();agent.ShowDesk();
            }
            fields.Changed=()=>{
                var cfg=service.config;
                var pc=ProviderRegistry.Find(cfg.providerId);
                var data=app.store?.Data;
                if(pc==null||data==null||agent.Running||agent.NeedsReview){Bind();return;}
                var previous=data.models;
                var choice=ModelChoice.Read(previous,pc);
                choice.agentModel=fields.Model;choice.agentEffort=fields.Effort;
                data.models=previous==null?new List<ModelChoice>():new List<ModelChoice>(previous);
                choice.Put(data.models);
                if(!app.store.TrySave()){
                    data.models=previous;Bind();saved.text="保存失败，已还原";return;
                }
                cfg.agentModel=choice.agentModel;cfg.agentEffort=choice.agentEffort;
                turn=false;agent.ModelChanged();saved.text="任务设置已保存";
                chat.ProjectNote("已切换任务模型或思考强度，下条消息开启新任务。");
            };

            void PaintThread(){
                if(!ProjectAgent.Open)return;
                bool busy=agent.Running,ask=agent.NeedsReview,locked=busy||ask;
                bool detail=!ProjectAgent.AtDesk;
                bool connected=!string.IsNullOrEmpty(agent.ProjectName);
                if(locked||detail){if(menu)fields.Hide();menu=false;}
                string name=agent.ProjectName??"";
                folderText.text=connected?(name.Length>6?name.Substring(0,5)+"…":name):"选择文件夹";
                folder.interactable=mode.interactable=prefs.interactable=!locked;
                modeText.text=agent.Editing?"改写":"只读";
                Accent(mode,modeText,agent.Editing);
                Accent(folder,folderText,!connected);
                Accent(prefs,prefsText,menu);
                title.text=ask?"待确认":busy?"工作中":"回聊天";
                Accent(open,title,true);
                log.interactable=!string.IsNullOrEmpty(agent.Output);
                logText.text=detail?"收起":"记录";leave.interactable=!locked;
                engineText.text=agent.Engine?"OpenCode ⇄":"内置助手 ⇄";
                engine.interactable=!locked&&OpenCodeWire.Available;
                undo.interactable=agent.CanUndo;
                fields.Enable(!locked);
                pathLabel.text=connected?agent.FolderPath:"选好项目后，直接在下方聊天框发任务。";
                options.gameObject.SetActive(menu);
                bool bar=!detail&&!menu&&(locked||agent.CanUndo);
                actions.gameObject.SetActive(bar);
                seeText.text=ask?"查看请求":busy?"查看进度":"撤销预览";
                see.interactable=ask||agent.CanUndo||!string.IsNullOrEmpty(agent.Output);
                stopText.text=ask?"拒绝并停止":busy?"停止任务":"新会话";
                if(detail){
                    heading.text=ask?"核对本次操作":busy?"任务进度":"任务记录";
                    acceptText.text=agent.EngineReview?agent.ApprovalText:agent.Reverting?"确认撤销":"确认写入";
                    rejectText.text=ask?"拒绝并停止":"停止任务";
                    accept.gameObject.SetActive(ask);accept.interactable=agent.CanApprove;
                    Accent(accept,acceptText,true);
                    reject.gameObject.SetActive(locked);
                    review.sizeDelta=new Vector2(360,locked?298:256);
                    review.gameObject.SetActive(true);
                    Display(displayed==null);
                }else{review.gameObject.SetActive(false);displayed=null;}
                chat.ProjectSpace(101+(menu?213:detail?(locked?305:263):bar?51:0));
                string hint=ask?"请先查看请求，再决定是否允许":busy?"任务进行中，可以先写下一条…":
                    !connected?"选择文件夹，或在这里粘贴路径":agent.CanFollow?"接着问，或在选项里开启新会话":"输入任务，或用 /list 查看目录";
                chat.ProjectPrompt(hint,ask?"待确认":busy?"运行中":agent.CanFollow?"追问":"发送",locked);
                if(turn){
                    string status=agent.Activity??"处理任务";
                    if(!string.IsNullOrEmpty(agent.Target))status+="  ·  "+agent.Target;
                    if(!string.IsNullOrEmpty(agent.Counts))status+="\n"+agent.Counts;
                    string reply=agent.ChatResult;
                    if((agent.Interrupted||agent.ToolWarning)&&agent.Brief!=null&&agent.Brief!=(reply??agent.Summary))reply=agent.Brief+"\n"+(reply??agent.Summary);
                    if(ask)reply=agent.Brief;
                    else if(busy)reply=agent.StreamingText??status;
                    else if(string.IsNullOrWhiteSpace(reply))reply=agent.Brief??agent.Summary;
                    if(!string.IsNullOrWhiteSpace(reply))chat.ProjectUpdate(reply.Trim());
                }
                subtitles(!detail&&!menu);
                stage.Refresh();
            }
            void Welcome(){
                chat.ProjectNote(!string.IsNullOrEmpty(agent.ProjectName)?
                    "已连接 "+agent.ProjectName+"。可以交代任务，也可以输入 /list 查看目录。":
                    "先选一个可信的项目文件夹，再把任务发给我。默认只读，项目内容可能发送给所选模型。");
            }
            bool Connect(string path){
                var before=agent.FolderPath;
                if(!agent.Connect(path)){chat.ProjectNote(agent.Summary??"无法打开这个文件夹。");return false;}
                menu=turn=false;fields.Hide();
                if(before!=agent.FolderPath)chat.ClearProject();
                Welcome();agent.ShowDesk();chat.FocusInput();return true;
            }
            void Pick(){
                if(agent.Running||agent.NeedsReview)return;
                var path=ProjectFolder.Pick();
                if(!string.IsNullOrWhiteSpace(path))Connect(path);
            }
            void Submit(string value){
                string task=value.Trim();
                if(task=="/stop"&&(agent.Running||agent.NeedsReview)){
                    chat.InputText="";agent.Cancel();return;
                }
                if(agent.Running||agent.NeedsReview)return;
                if(task=="/new"){
                    chat.InputText="";Reset();return;
                }
                bool pathCommand=task.StartsWith("/cd ",StringComparison.OrdinalIgnoreCase);
                if(pathCommand||string.IsNullOrEmpty(agent.ProjectName)){
                    string path=(pathCommand?task.Substring(4):task).Trim().Trim('"');
                    if(pathCommand||System.IO.Path.IsPathRooted(path)){
                        if(Connect(path))chat.InputText="";
                    }else{
                        Pick(); // Preserve the draft. Selecting a folder never sends it.
                    }
                    return;
                }
                if(task.Length>1200||AgentWorkspace.SensitiveText(task)){
                    ShowNotice("请移除疑似凭据，并将任务控制在 1200 字内。");return;
                }
                Fold();
                chat.ProjectQuestion(task);
                turn=true;
                if(agent.SendFromChat(task)){chat.InputText="";chat.FocusInput();}
                else chat.ProjectUpdate("没有提交，请检查当前的任务状态。");
            }
            void Reset(){
                if(agent.Running||agent.NeedsReview)return;
                turn=false;Fold();agent.ResetThread();chat.ClearProject();Welcome();chat.FocusInput();
            }
            void PreviewUndo(){
                if(!agent.CanUndo)return;
                Fold();chat.ProjectQuestion("查看上一次修改的撤销预览");turn=true;agent.ReviewUndo();
                if(agent.NeedsReview)agent.Expand();
            }
            void Leave(){
                if(agent.Running||agent.NeedsReview){ShowNotice("请先停止任务，或处理待确认的请求。");return;}
                agent.Close();
            }
            folder.onClick.AddListener(Pick);
            mode.onClick.AddListener(()=>{
                if(agent.Running||agent.NeedsReview)return;
                turn=false;Fold();agent.ToggleMode();
                chat.ProjectNote(agent.Editing?"改写已开启。运行命令和写文件前，我会逐次询问你。命令使用当前账户权限。":"已切回只读规划。只分析项目，不运行命令或改文件。");
            });
            prefs.onClick.AddListener(Options);
            log.onClick.AddListener(()=>{if(ProjectAgent.AtDesk)agent.Expand();else Fold();});
            collapse.onClick.AddListener(Fold);
            copy.onClick.AddListener(()=>{GUIUtility.systemCopyBuffer=agent.Output;ShowNotice("已复制任务记录");});
            engine.onClick.AddListener(()=>{turn=false;agent.ChooseEngine(!agent.Engine);chat.ClearProject();Fold();Welcome();});
            fresh.onClick.AddListener(Reset);
            undo.onClick.AddListener(PreviewUndo);
            see.onClick.AddListener(()=>{if(!agent.Running&&!agent.NeedsReview)PreviewUndo();else agent.Expand();});
            stop.onClick.AddListener(()=>{if(agent.Running||agent.NeedsReview)agent.Cancel();else Reset();});
            reject.onClick.AddListener(()=>{if(agent.Running||agent.NeedsReview)agent.Cancel();});
            accept.onClick.AddListener(()=>{if(agent.CanApprove)agent.Accept();});
            leave.onClick.AddListener(Leave);
            var companion=GetComponent<CompanionMode>();
            if(companion)agent.Completed=companion.ProjectFinished;
            agent.Updated=PaintThread;
            agent.Closed=()=>{
                turn=menu=false;fields.Hide();subtitles(false);
                if(chat)chat.EndProject();
                title.text="Agent";Accent(open,title,false);
            };
            service.ProviderChanged+=()=>{if(agent&&ProjectAgent.Open)agent.Close();};
            open.onClick.AddListener(()=>{
                if(ProjectAgent.Open){if(agent.NeedsReview||agent.Running)agent.Expand();else Leave();return;}
                if(service.Busy){ShowNotice("请等这一条聊天回复结束");return;}
                ClosePopups();
                var companionMode=GetComponent<CompanionMode>();
                if(companionMode)companionMode.Suspend();
                chat.ProjectLine(null);chat.BeginProject(Submit);
                Bind();host.gameObject.SetActive(true);
                if(agent.FolderPath.Length>0)agent.Connect(agent.FolderPath);
                Welcome();agent.ShowDesk();
            });
        }
    }
}
