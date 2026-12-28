using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Text.Json;
using WhaleFocus.Ai;
namespace UnityEngine{
 public static class Application{public static string dataPath=>AppContext.BaseDirectory;}
 public static class Time{public static float realtimeSinceStartup=>Environment.TickCount64/1000f;}
 public class Coroutine{}
 public class GameObject{public void SetActive(bool b){}}
 public class MonoBehaviour{
    public GameObject gameObject=new GameObject();
    public bool isActiveAndEnabled=true;
    public Coroutine StartCoroutine(IEnumerator x){Pump(x);return new Coroutine();}
    public void StopCoroutine(Coroutine c){}
    static void Pump(IEnumerator x){while(x.MoveNext()){if(x.Current is IEnumerator nested)Pump(nested);}}
    public static bool operator !(MonoBehaviour o)=>o==null;
 }
 public struct Vector2{public Vector2(float x,float y){}}
 public class Mathf{public static float Max(float x,float y)=>Math.Max(x,y);}
 public class Canvas{public static void ForceUpdateCanvases(){}}
 public class JsonUtility{public static T FromJson<T>(string s)=>JsonSerializer.Deserialize<T>(s,new JsonSerializerOptions{IncludeFields=true});}
}
namespace UnityEngine.UI{
 public class InputField{public static implicit operator bool(InputField i)=>i!=null;public string text="";public bool interactable;}
 public class Transform{public Transform rect=>this; public int height=400;public UnityEngine.Vector2 sizeDelta;}
 public class Text{public string text="";public int preferredHeight=>30;public Transform rectTransform=new Transform();public static implicit operator bool(Text o)=>o!=null;}
 public class Button{public bool interactable;public Transform transform=new Transform();public static bool operator !(Button b)=>b==null;}
 public class ScrollRect{public float verticalNormalizedPosition; public Transform viewport=new Transform();}
}
namespace WhaleFocus.Ai{
 public class AiService:UnityEngine.MonoBehaviour{public string PreferredName="小麦";public IChatProvider provider;public ChatConfig config=new ChatConfig{apiKey="dummy"};}
 public class UnityChatTransport:IChatTransport{
  public UnityChatTransport(int i){}
  public void Cancel(){}
  public IEnumerator Post(string u,string b,Dictionary<string,string> h,Action<string> c,Action<string> e,Action d){throw new Exception("network disabled");}
 }
 class Fixture:IChatProvider{
  public string Id=>"offline";
  public int count; public string goal;
  public Queue<string> commands=new Queue<string>();
  public IEnumerator StreamChat(ChatConfig cfg,IList<ChatMessage> messages,IChatTransport t,Action<string> delta,Action<string> error,Action done){
   count++;goal=messages[1].text;
   if(messages[0].role!=Role.System || !messages[0].text.Contains("称呼用户为「小麦」"))
       throw new Exception("agent address");
   if(messages.Count>8)throw new Exception("long context");
   string result=commands.Dequeue();delta(result.Substring(0,3));delta(result.Substring(3));done();yield break;
  }
 }
 class Test{
  static void Check(bool b,string name){if(!b)throw new Exception(name);}
  static void Main(){
   var root=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"whaletest-"+Guid.NewGuid().ToString("N"))).FullName;
   string f=Path.Combine(root,"test.cs");
   File.WriteAllText(f,"const int count=3;");
   try{
    var nested="{\"messages\":[{\"content\":\"test, } \\\"temperature\\\"\"}],\"tools\":[{\"properties\":{\"temperature\":{}}}]";
    var opt=ModelRelay.Options(nested+",\"temperature\":0.4,\"max_tokens\":1234}","openai","gpt-5","high");
    Check(opt==nested+",\"max_completion_tokens\":1234,\"reasoning_effort\":\"high\"}","preserve prompt and tool schema");
    opt=ModelRelay.Options("{\"generationConfig\":{\"maxOutputTokens\":125,\"thinkingConfig\":{}}}","gemini","gemini-3.5-flash","low");
    Check(opt=="{\"generationConfig\":{\"maxOutputTokens\":125,\"thinkingConfig\":{\"thinkingLevel\":\"LOW\"}}}","gemini generation config");
    Check(ModelRelay.Options("{}","deepseek","deepseek-flash","off").Contains("\"type\":\"disabled\""),"deepseek disabled");
    Check(ModelRelay.Options("{}","qwen","qwen4-max","high").Contains("\"enable_thinking\":true"),"qwen high");
    var progress=new WorkTally();
    progress.Classify("a","execute","shell",null);
    progress.Classify("a","execute","shell",null);
    Check(progress.Caption=="" && progress.End("a",true,false) && !progress.End("a",true,false),"count once per completed call");
    progress.Classify("b","read","read","art.png");
    progress.Classify("b",null,null,null);
    progress.End("b",true,true);
    progress.Classify("c","execute","shell",null);
    progress.End("c",false,false);
    Check(progress.Caption=="已运行 1 条命令　已查看 1 张图像","no failed or duplicate counts");
    progress.Clear();Check(progress.Caption=="" && progress.Total==0,"reset");
    var fake=new Fixture();
    var p=new ProjectAgent{ai=new AiService{provider=fake}};
    typeof(ProjectAgent).GetMethod("OnEnable",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(p,null);
    p.ChooseEngine(false);
    string task="";
    int finished=0;bool sawWork=false,sawReview=false,sawRead=false;
    p.Completed=()=>finished++;
    p.Updated=()=>{
        if(p.Running && ProjectAgent.Pose(false))sawWork=true;
        if(p.NeedsReview && !ProjectAgent.Pose(true))sawReview=true;
        if(ProjectAgent.Reading)sawRead=true;
    };
    Check(p.Connect(root) && ProjectAgent.AtDesk,"dock");
    Check(p.ScreenView().State=="就绪","screen ready");
    Check(!p.Submit("why",true),"no implicit history");
    Check(p.Submit("/find count",false),"desk local");Check(fake.count==0 && p.Output.Contains("test.cs"),"local");
    Check(p.Brief.Contains("匹配")&&!p.Brief.Contains("const")&&p.Local,"no local contents on stage");
    Check(ProjectAgent.ShortAnswer("有三个结果。\n/path/file.cs:2")=="有三个结果。","one sentence");
    Check(!ProjectAgent.ShortAnswer("api_key=sample_private_text").Contains("sample"),"no credential in speech");
    p.Expand();
    Check(p.ScreenView().State=="已完成" && !p.ScreenView().Task.Contains("count") && !p.ScreenView().Message.Contains("test.cs"),"no local query or file contents");
    task="adjust";
    string edit="{\"action\":\"replace\",\"path\":\"test.cs\",\"before\":\"count=3\",\"after\":\"count=4\"}";
    fake.commands.Enqueue(edit);
    p.ShowDesk();p.Submit(task,false);Check(!p.CanApprove && File.ReadAllText(f).Contains("3"),"readonly");
    p.ToggleMode();
    foreach(bool accept in new[]{false,true}){
     fake.commands.Enqueue("{\"action\":\"list\",\"path\":\".\"}");
     fake.commands.Enqueue("{\"action\":\"search\",\"path\":\".\",\"query\":\"count\"}");
     fake.commands.Enqueue("{\"action\":\"read\",\"path\":\"test.cs\"}");
     fake.commands.Enqueue(edit);
     p.ShowDesk();p.Submit(task,false);Check(ProjectAgent.AtDesk && !p.CanApprove && p.Output.Contains("- count=3") && File.ReadAllText(f).Contains("3"),"review");
     Check(p.ScreenView().State=="待确认" && p.ScreenView().Message.Contains("test.cs") && !p.ScreenView().Message.Contains("count"),"safe screen preview");
     Check(!p.Connect(root) && !p.Submit("overlap",false),"review lock");
     p.Accept();Check(p.NeedsReview && File.ReadAllText(f).Contains("3"),"no offscreen approval");
     Check(p.Brief.Contains("test.cs") && p.Brief.Contains("吗") && !p.Brief.Contains("count"),"ask before edit");
     if(accept){p.Expand();Check(p.CanApprove,"explicit review");p.Accept();}else p.Cancel();
     Check(!p.CanApprove && File.ReadAllText(f).Contains(accept?"4":"3"),"decision");
    }
    Check(sawWork && sawReview && sawRead && finished==1,"activity and commit");
    Check(ProjectAgent.Pose(true) && !ProjectAgent.Pose(false),"timer restored");
    p.ReviewUndo();Check(p.NeedsReview && ProjectAgent.AtDesk && p.Brief.Contains("撤销") && !p.CanApprove && File.ReadAllText(f).Contains("4"),"undo review");
    Check(p.ScreenView().State=="撤销确认","undo screen");
    p.Expand();p.Accept();Check(File.ReadAllText(f).Contains("3") && !p.CanUndo,"undo");
    Check(p.ScreenView().State=="已撤销","undo result");
    task="/lines 1 test.cs";p.ShowDesk();p.Submit(task,false);Check(p.Output.Contains("count"),"lines");
    string done="{\"action\":\"finish\",\"message\":\"CONTEXT\"}";
    fake.commands.Enqueue(done);Check(p.Submit("first",false)&&finished==2,"desk finish");
    fake.commands.Enqueue(done);Check(p.SendFromChat("why"),"automatic chat follow");
    Check(p.ScreenView().Task=="why","follow-up on monitor");
    Check(fake.goal.Contains("CONTEXT") && fake.goal.Contains("first"),"follow");
    task="fresh";fake.commands.Enqueue(done);p.ShowDesk();p.Submit(task,false);Check(fake.goal=="fresh","isolation");
    fake.commands.Enqueue("{\"action\":\"read\",\"path\":\"test.cs\"}");
    fake.commands.Enqueue(edit);p.ShowDesk();p.Submit(task,false);p.Expand();Check(p.CanApprove,"pending before switch");
    p.ai.provider=new Fixture();p.Accept();
    Check(!p.CanApprove && File.ReadAllText(f).Contains("3"),"stale proposal blocked");
    p.ai.provider=fake;
    int prior=fake.count;
    for(int i=0;i<6;i++)fake.commands.Enqueue("{\"action\":\"list\",\"path\":\".\"}");
    p.ShowDesk();p.Submit(task,false);Check(fake.count-prior==6 && !p.Running && !p.CanApprove,"cap");
    Check(p.Interrupted&&p.Brief.Contains("没能"),"limit not reported as success");
    fake.commands.Enqueue("{\"action\":\"create\",\"path\":\"note.txt\",\"after\":\"draft\"}");
    p.ShowDesk();p.Submit(task,false);Check(p.NeedsReview&&p.Brief.Contains("新建")&&!File.Exists(Path.Combine(root,"note.txt")),"ask before creating");
    p.Cancel();Check(!p.NeedsReview && p.Interrupted,"reject creation");
    Check(p.ScreenView().State=="已停止","cancel on screen");
    p.ResetThread();Check(p.ScreenView().Task=="等待任务","new screen session");
    Check(p.Brief==null&&p.Target==null&&p.Summary==null,"clear stage");
    Console.WriteLine("MOCK PASS scene reports, explicit review, desk, activity, local, plan, chained tools, reject, approve, undo, lines, follow, isolation, six-step cap");
   }finally{File.Delete(f);Directory.Delete(root);}
  }
 }
}
