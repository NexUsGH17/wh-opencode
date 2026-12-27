using System;
using System.IO;
using System.Threading;
using System.Collections.Generic;
using System.Diagnostics;
using WhaleFocus.Ai;
namespace UnityEngine {
    public static class Application {public static string dataPath;}
    public static class Time {static Stopwatch watch=Stopwatch.StartNew();public static float realtimeSinceStartup=>(float)watch.Elapsed.TotalSeconds;}
}
// Standalone test for the real packaged Python engine. No account, LLM or user text.
static class CheckYu {
    static YuReader voice;
    static readonly List<string> played=new List<string>();
    static readonly Stopwatch clock=Stopwatch.StartNew();
    static double Now=>clock.Elapsed.TotalSeconds;
    static string path,group;
    static double playEnd,start;
    static bool Playing=>Now<playEnd;
    static void Check(bool ok,string reason){if(!ok)throw new Exception(reason);}
    static void Notice(string error){throw new Exception(error);}
    static void Save(float[] pcm,int rate,string text){
        Check(!Playing,"overlap");Check(rate==44100,"rate");
        double rms=0;foreach(float s in pcm){Check(!float.IsNaN(s)&&Math.Abs(s)<.99f,"bad sample");rms+=s*s;}
        Check(Math.Sqrt(rms/pcm.Length)>.012,"silent");
        played.Add(text);
        string name=group+played.Count+".pcm";
        var bytes=new byte[pcm.Length*4];Buffer.BlockCopy(pcm,0,bytes,0,bytes.Length);
        File.WriteAllBytes(Path.Combine(path,name),bytes);
        Console.WriteLine("audio {0} after {1:F2}s, duration {2:F2}s",name,Now-start,(double)pcm.Length/rate);
        playEnd=Now+(double)pcm.Length/rate;
    }
    static void Pump(double limit,Func<bool> done){
        double end=Now+limit;
        do{
            voice.Poll(Playing,Save,Notice);
            if(done())return;
            Thread.Sleep(12);
        }while(Now<end);
        throw new Exception("timeout");
    }
    static void Begin(string id,string text,bool bright=false){
        group=id;played.Clear();playEnd=0;start=Now;
        string error=voice.Begin(text,bright);Check(error==null,error);
    }
    static void Main(string[] args){
        UnityEngine.Application.dataPath=Path.Combine(args[0],"WhaleFocus_Data");
        path=args[1];
        Check(SpokenReply.Phrases("**你好**。"+new string((char)96,3)+"example"+new string((char)96,3)+"[好](https://example.org)").Count==2,"markdown");
        Check(SpokenReply.Phrases("https://example.org/a?b=123").Count==0,"url");
        Check(SpokenReply.Phrases("🌊🍅").Count==0,"emoji");
        Check(SpokenReply.Phrases(new string('茶',8000)).Count<=36,"budget");
        using(voice=new YuReader()){
            Check(voice.Ready,"not installed");
            start=Now;
            Check(voice.Warm()==null,"warm");
            Pump(91,()=>!voice.Loading);
            Console.WriteLine("warm {0:F2}s", Now-start);
            string intro="今天想先做点什么？我陪你。";
            Begin("D",intro);
            Pump(32,()=>!voice.Busy);
            Check(played.Count==2 && played[1]=="我陪你。","first reading");
            Check(voice.Prime("这句话出错了。",false)==null,"prime");
            Pump(15,()=>Now-playEnd>1.5);
            Check(played.Count==2 && voice.Waiting,"played unconfirmed");
            voice.Cancel();
            Check(voice.Prime("今天想先做点什么？",true)==null,"prime");
            double until=Now+1.25;Pump(12,()=>Now>until);
            Check(played.Count==2 && voice.Waiting,"played before commit");
            Begin("C",intro,true);
            Pump(30,()=>!voice.Busy);
            Check(played.Count==2&&played[0]=="今天想先做点什么？","double");
            Begin("Old","不该接着读了。第二句也作废。");
            Pump(10,()=>played.Count==1);
            voice.Cancel();
            Begin("New","我在呢。");
            Pump(30,()=>!voice.Busy);
            Check(played.Count==1 && played[0]=="我在呢。","stale playback");
            Begin("Demo","哎，等一下。你刚才说，还有五分钟就休息的呀。别急，慢慢来。");
            Pump(50,()=>!voice.Busy);
            Check(played.Count==3,"missing phrase");
            Begin("Clock","下午 3:15 开始，先专注 25 分钟。");
            Pump(36,()=>!voice.Busy);
            Check(played.Count==1,"clock");
            Check(voice.Prime("预读的内容不一致。",false)==null,"mismatch start");
            Pump(5,()=>true);
            Begin("Verified","没关系，慢慢来。");
            Pump(18,()=>!voice.Busy);
            Check(played.Count==1 && played[0]=="没关系，慢慢来。","unconfirmed audio");
            voice.Dispose();
            Check(!voice.Busy && !voice.Resident,"shutdown");
            Console.WriteLine("PASS voice integration");
        }
    }
}