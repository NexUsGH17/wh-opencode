using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using WhaleFocus.Ai;

namespace WhaleFocus
{
    // Lives with the workspace. No second chat request, timer or write path.
    internal sealed class AgentScene : MonoBehaviour
    {
        ProjectAgent agent;
        WhaleFocusApp app;
        ChatPanel chat;
        DeskProgress display;
        CompanionMotion speaker;
        string lastBrief;
        float until;
        bool returning,wasBusy;

        internal void Bind(ProjectAgent project, WhaleFocusApp owner, Font font)
        {
            agent=project;app=owner;chat=project.ai.panel;
            agent.ApproachDesk=Approach;
            display=new DeskProgress(font);
        }

        // Local tools have no network wait. Let her reach the keyboard first.
        IEnumerator Approach()
        {
            float limit=Time.unscaledTime+app.turnDuration+1;
            while(agent.Running && app.characterRoot && app.ArmBlend<.93f && Time.unscaledTime<limit)
                yield return null;
            if(agent.Running && agent.Local)yield return new WaitForSecondsRealtime(.68f);
        }

        internal void Refresh()
        {
            if(!agent || !ProjectAgent.Open)return;
            display.Invalidate();
            if(agent.Running){
                if(!wasBusy){
                    EndReport();
                    lastBrief=null;
                }
                wasBusy=true;
                return;
            }
            wasBusy=false;
            if(string.IsNullOrEmpty(agent.Brief)){
                EndReport();lastBrief=null;
            }else if(lastBrief!=agent.Brief){
                EndReport();
                lastBrief=agent.Brief;
                until=Time.unscaledTime+8;
                ProjectAgent.Presenting=returning=true;
            }
            if(!ProjectAgent.AtDesk && !returning && chat){
                chat.ProjectLine(null);
                if(speaker)speaker.ProjectLine(null);
            }
        }

        void LateUpdate()
        {
            if(!agent || !ProjectAgent.Open)return;
            display.Render(agent);
            if(returning && (app.TurnBlend<.08f || !app.characterRoot)){
                returning=false;
                until=Time.unscaledTime+Mathf.Clamp(lastBrief.Length*.19f,4.8f,7.6f);
                if(ProjectAgent.AtDesk){
                    var actor=app.characterRoot;
                    if(actor){
                        var look=actor.GetComponentInChildren<LookAtCamera>();
                        if(look)look.Acknowledge(!agent.NeedsReview && !agent.Interrupted);
                        speaker=actor.GetComponent<CompanionMotion>();
                        if(speaker)speaker.ProjectLine(lastBrief);
                    }
                    // The desk caption carries this line while the actor still speaks.
                    chat.ProjectLine(null);
                }
            }
            if(!agent.Running && !agent.NeedsReview && ProjectAgent.Presenting && Time.unscaledTime>=until){
                EndReport();
            }
        }

        void EndReport()
        {
            if(speaker)speaker.ProjectLine(null);
            speaker=null;
            if((ProjectAgent.Presenting || lastBrief!=null) && chat)chat.ProjectLine(null);
            ProjectAgent.Presenting=returning=false;
        }
        void OnDisable()
        {
            EndReport();lastBrief=null;wasBusy=false;
            display?.Dispose();
        }
    }

    // The wardrobe swaps geometry in place, so track the aspect as well as the renderer.
    internal sealed class DeskProgress
    {
        readonly Font font;
        static readonly int Active=Shader.PropertyToID("_AgentActive");
        static readonly int View=Shader.PropertyToID("_AgentTex");
        static readonly int Aspect=Shader.PropertyToID("_PanelRatio");
        static readonly Color pale=new Color(.76f,.86f,.95f);
        static readonly Color[] colors={new Color(.63f,.80f,1),new Color(.39f,.86f,1),
            new Color(.41f,.96f,.79f),new Color(1,.80f,.40f),new Color(1,.57f,.48f)};
        Camera camera;
        Renderer screen;
        RenderTexture target;
        MaterialPropertyBlock before;
        RectTransform root;
        Text source,project,state,task,message,counts;
        Image dot,track;
        int width;
        bool dirty,attached;
        float next;
        internal DeskProgress(Font font){this.font=font;}
        internal void Invalidate(){dirty=true;}

        RectTransform At(string id,int x,int y,int w,int h)
        {
            var r=(RectTransform)new GameObject(id,typeof(RectTransform)).transform;
            r.gameObject.layer=5;r.SetParent(root,false);
            r.pivot=r.anchorMin=r.anchorMax=Vector2.up;
            r.anchoredPosition=new Vector2(x,-y);r.sizeDelta=new Vector2(w,h);
            return r;
        }
        Text Ink(string id,int x,int y,int w,int h,int size,Color color)
        {
            var t=At(id,x,y,w,h).gameObject.AddComponent<Text>();
            t.font=font;t.fontSize=size;t.color=color;t.supportRichText=false;t.raycastTarget=false;
            t.alignment=TextAnchor.MiddleLeft;
            t.horizontalOverflow=HorizontalWrapMode.Overflow;
            t.verticalOverflow=VerticalWrapMode.Truncate;
            return t;
        }
        void Create(int w)
        {
            width=w;
            target=new RenderTexture(w*2,720,16,RenderTextureFormat.ARGB32){
                name="Agent · live",useMipMap=true,autoGenerateMips=true,filterMode=FilterMode.Trilinear,anisoLevel=8
            };
            var rig=new GameObject("Agent monitor");
            rig.transform.position=new Vector3(0,-8000,0);
            camera=rig.AddComponent<Camera>();
            camera.enabled=false;camera.orthographic=true;camera.orthographicSize=1.8f;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.036f,.071f,.13f);
            camera.nearClipPlane=.1f;camera.farClipPlane=3;
            camera.useOcclusionCulling=false;camera.cullingMask=1<<5;
            camera.allowHDR=false;camera.targetTexture=target;camera.aspect=w/360f;
            var canvas=new GameObject("Monitor text",typeof(RectTransform),typeof(Canvas)).GetComponent<Canvas>();
            canvas.gameObject.layer=5;canvas.renderMode=RenderMode.WorldSpace;canvas.worldCamera=camera;
            root=(RectTransform)canvas.transform;
            root.SetParent(rig.transform,false);root.sizeDelta=new Vector2(w,360);
            root.localPosition=Vector3.forward;root.localScale=Vector3.one*.01f;
            bool wide=w>1000;
            int pad=wide?92:24,body=w-2*pad;
            At("Header",0,0,w,78).gameObject.AddComponent<Image>().color=new Color(.067f,.133f,.212f);
            dot=At("Indicator",pad,31,17,17).gameObject.AddComponent<Image>();
            source=Ink("Engine",pad+32,1,204,74,38,Color.white);
            project=Ink("Workspace",pad+258,3,body-444,71,32,pale);
            state=Ink("State",w-pad-185,0,185,75,39,pale);
            state.alignment=TextAnchor.MiddleRight;
            task=Ink("Task",pad,84,body,57,wide?38:34,pale);
            message=Ink("Update",pad,142,body,120,wide?46:42,Color.white);
            track=At("Rule",pad,272,body,3).gameObject.AddComponent<Image>();
            counts=Ink("Counts",pad,279,body,70,wide?39:34,pale);
            if(wide){
                task.alignment=message.alignment=counts.alignment=TextAnchor.MiddleCenter;
                project.alignment=TextAnchor.MiddleCenter;
            }
            dirty=true;
        }

        static bool Fits(Text t,string text){
            var settings=t.GetGenerationSettings(Vector2.zero);
            return t.cachedTextGeneratorForLayout.GetPreferredWidth(text,settings)/t.pixelsPerUnit<=t.rectTransform.rect.width-3;
        }
        // Preserve graphemes; don't shrink long messages to illegible type.
        static string TrimTo(Text t,string value,bool tail=false){
            if(string.IsNullOrEmpty(value)||Fits(t,value))return value??"";
            int[] indexes=System.Globalization.StringInfo.ParseCombiningCharacters(value);
            int lo=0,hi=indexes.Length;
            string best="…";
            while(lo<hi){
                int n=(lo+hi)/2;
                string part=tail?"…"+value.Substring(indexes[indexes.Length-1-n]):value.Substring(0,indexes[n])+"…";
                if(Fits(t,part)){best=part;lo=n+1;}else hi=n;
            }
            return best;
        }
        void Paint(ProjectAgent.ScreenFrame f)
        {
            var c=colors[f.Tone];
            source.text=f.Source;
            project.text=width<740?f.Project.Substring(f.Project.LastIndexOf('/')+1).Trim():TrimTo(project,f.Project,true);
            dot.color=track.color=state.color=c;state.text=f.State;
            task.text=TrimTo(task,f.Task);
            string first=TrimTo(message,f.Message);
            if(first!=f.Message && first.Length>1){
                int end=first.Length-1;
                first=f.Message.Substring(0,end)+"\n"+TrimTo(message,f.Message.Substring(end).TrimStart(),f.Tone==1);
            }
            message.text=first;
            counts.fontSize=width>1000?39:34;
            var text=f.Footer;
            if(!Fits(counts,text)&&!string.IsNullOrEmpty(f.Compact))text=f.Compact;
            if(!Fits(counts,text))counts.fontSize=27;
            counts.text=TrimTo(counts,text);
            counts.color=f.Tone==3?colors[3]:pale;
        }
        internal void Render(ProjectAgent agent)
        {
            var current=DeskDisplay.Screen;
            if(!current||!font)return;
            int w=Mathf.RoundToInt(360*current.sharedMaterial.GetFloat(Aspect));
            if(!camera||screen!=current||width!=w||!target.IsCreated()){
                Dispose();
                screen=current;before=new MaterialPropertyBlock();screen.GetPropertyBlock(before);
                Create(w);
            }
            if(!dirty || (attached && agent.Running && Time.unscaledTime<next))return;
            Paint(agent.ScreenView());
            Canvas.ForceUpdateCanvases();
            camera.Render();
            if(!attached){
                var block=new MaterialPropertyBlock();
                screen.GetPropertyBlock(block);
                block.SetFloat(Active,1);block.SetTexture(View,target);
                screen.SetPropertyBlock(block);attached=true;
            }
            next=Time.unscaledTime+.075f;dirty=false;
        }
        internal void Dispose()
        {
            if(screen&&attached)screen.SetPropertyBlock(before);
            screen=null;before=null;attached=false;
            if(camera){camera.targetTexture=null;camera.gameObject.SetActive(false);Object.Destroy(camera.gameObject);}
            if(target){target.Release();Object.Destroy(target);}
            camera=null;target=null;root=null;
        }
    }
}