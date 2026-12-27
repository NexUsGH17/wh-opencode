using UnityEngine;
using UnityEngine.UI;
using WhaleFocus.Ai;

namespace WhaleFocus
{
    public partial class HudView
    {
        // Draw in screen space so the caption remains legible when the
        // camera moves or the display in the room is seen at an angle.
        static System.Action<bool> MakeSubtitles(RectTransform root,ProjectAgent agent,Font font,WhaleFocusApp app)
        {
            var board=MakeRect("WorkSubtitles",root);
            Place(board,new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(0,36),new Vector2(530,110));
            Skin(board,new Color(.032f,.046f,.086f,.86f),18).raycastTarget=true;
            var click=board.gameObject.AddComponent<Button>();click.transition=Selectable.Transition.None;
            click.onClick.AddListener(agent.Expand);
            Text Ink(string id,Transform parent,string text,int size,Color color,TextAnchor anchor){
                var t=MakeLabel(id,parent,font,size,color,anchor);t.text=text;t.supportRichText=false;
                t.horizontalOverflow=HorizontalWrapMode.Wrap;t.verticalOverflow=VerticalWrapMode.Truncate;
                t.raycastTarget=false;return t;
            }
            var mint=new Color(.62f,.94f,.88f);
            var soft=new Color(.81f,.85f,.91f);
            var caption=Ink("Subtitle",board,"",21,Color.white,TextAnchor.MiddleCenter);
            var name=Ink("Speaker",board,"",14,mint,TextAnchor.MiddleCenter);
            var rows=new RectTransform[6];
            var labels=new Text[6];
            for(int i=0;i<6;i++){
                var r=rows[i]=MakeRect("Activity"+i,board);
                labels[i]=Ink("Count",r,"",16,soft,TextAnchor.MiddleLeft);
                At(labels[i].rectTransform,29,0,162,28);
                void Line(float x,float y,float len,float angle=0){
                    var b=At(MakeRect("Stroke",r),x,y,len,1.6f);
                    b.pivot=new Vector2(0,.5f);b.anchoredPosition=new Vector2(x,-y);
                    b.localRotation=Quaternion.Euler(0,0,angle);Paint(b,soft);
                }
                void Box(float x,float y,float w,float h){
                    Line(x,y,w);Line(x,y+h,w);Line(x,y,h,-90);Line(x+w,y,h,-90);
                }
                if(i==0){Box(1,7,18,14);Line(5,11,4.5f,-40);Line(5,17,4.5f,40);Line(11,17,5);}
                if(i==1){Box(1,9,14,13);Line(5,6,14);Line(19,6,12,-90);Line(3,19,6,46);Line(7,15,6,-41);Line(10,12,2);}
                if(i==2){Box(3,5,14,18);Line(6,11,8);Line(6,15,8);Line(6,19,5);}
                if(i==3){Line(4,18,16,46);Line(7,21,16,46);Line(4,18,4,-46);Line(15,6,4,-46);Line(3,23,15);}
                if(i==4){for(int j=0;j<12;j++)Line(8+6*Mathf.Cos(j*Mathf.PI/6),12-6*Mathf.Sin(j*Mathf.PI/6),3.4f,j*30+105);Line(13,17,8,-45);}
                if(i==5){Box(1,7,18,14);Line(1,11,18);Line(5,7,4,-90);}
            }
            board.gameObject.SetActive(false);
            var fade=board.gameObject.AddComponent<CanvasGroup>();
            var motion=board.gameObject.AddComponent<SubtitleFade>();
            motion.group=fade;
            return small=>{
                bool active=small && (agent.Running||agent.NeedsReview||!string.IsNullOrEmpty(agent.Brief));
                board.gameObject.SetActive(active);
                if(!active)return;
                int idx=System.Array.IndexOf(CastModel.Ids,app.characterRoot?app.characterRoot.GetComponentInChildren<CastModel>()?.Id:null);
                string actor=idx>=0?CastModel.Labels[idx]:"项目助手";
                var lines=agent.Metrics;
                int count=0;foreach(var s in lines)if(!string.IsNullOrEmpty(s))count++;
                int col=count<2?1:2, row=(count+col-1)/col;
                int slot=0;
                float width=Mathf.Clamp(root.rect.width-795,392,530);
                int slotWidth=width<440?168:185;
                name.text=actor+"    /    "+(agent.NeedsReview?"等你确认":agent.Running?"工作中":agent.Interrupted?"已停止":agent.ToolWarning?"请核对":"已完成");
                name.color=(agent.NeedsReview||agent.ToolWarning)?new Color(1,.82f,.51f):mint;
                caption.text=agent.NeedsReview?agent.Brief:agent.Running?agent.Headline??("正在"+agent.Activity+"…"):agent.Brief;
                At(name.rectTransform,8,9,width-16,22);
                caption.rectTransform.sizeDelta=new Vector2(width-32,68);
                float lineHeight=Mathf.Clamp(caption.preferredHeight+7,36,67);
                At(caption.rectTransform,16,31,width-32,lineHeight);
                board.sizeDelta=new Vector2(width,43+lineHeight+row*29);
                for(int i=0;i<6;i++){
                    bool has=!string.IsNullOrEmpty(lines[i]);rows[i].gameObject.SetActive(has);
                    if(!has)continue;
                    labels[i].text=lines[i];
                    bool single=slot==count-1 && slot%2==0;
                    float left=single?width/2-77:width/2+(slot%col-1)*slotWidth+12;
                    At(rows[i],left,32+lineHeight+(slot/col)*29,slotWidth,28);slot++;
                }
            };
        }
    }
    internal sealed class SubtitleFade:MonoBehaviour
    {
        internal CanvasGroup group;
        float start;
        void OnEnable(){start=Time.unscaledTime;if(group)group.alpha=0;}
        void Update(){if(group)group.alpha=Mathf.SmoothStep(0,1,(Time.unscaledTime-start)/.22f);}
    }
}
