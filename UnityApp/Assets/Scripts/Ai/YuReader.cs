using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace WhaleFocus.Ai
{
    // One private child per active voice. The main thread only polls completed
    // work. At most one phrase is being prepared ahead of the one playing.
    internal sealed class YuReader : IDisposable
    {
        const int Rate=44100;
        const string InstallError="未找到新版大肥鱼语音包，可选系统朗读";
        readonly string home,python,script;
        Process process;
        Task<Result> request;
        Queue<string> lines;
        string currentPhrase, provisional;
        bool discard,loading,bright;
        float deadline,idleUntil;
        internal bool Ready {get;}
        internal bool Busy=>lines!=null;
        internal bool Loading=>loading;
        internal bool Waiting=>provisional!=null;
        internal bool Resident=>process!=null;

        internal YuReader()
        {
            try{
                var pack=Path.Combine(Path.GetDirectoryName(Application.dataPath),"WhaleVoicePack");
                python=Path.Combine(pack,"Python","python.exe");
                home=Path.Combine(pack,"Yu01");
                script=Path.Combine(home,"reader.py");
                if(!File.Exists(python) || !File.Exists(script))return;
                foreach(var name in new[]{"testb.py","network.py","rmvpe_net.py","yu01.pth",
                    "hubert_base.pt","rmvpe.pt","yu01_added_IVF902_Flat_nprobe_4_yu01_v2.index"})
                    if(!File.Exists(Path.Combine(home,name)))return;
                foreach(var name in new[]{"model.onnx","tokens.txt","voices.bin","lexicon-zh.txt","lexicon-us-en.txt"})
                    if(!File.Exists(Path.Combine(pack,"Kokoro",name)))return;
                Ready=File.ReadAllText(Path.Combine(pack,"version.txt")).Trim()=="WH-OP-YU01-2";
            }catch(Exception){Ready=false;}
        }

        // Only these two fixed greetings are cached. Conversational PCM lives
        // in the pipe and the playing AudioClip, never in the preview folder.
        internal float[] Greeting(bool lively)
        {
            if(!Ready)return null;
            try{
                var sample=new FileInfo(Path.Combine(Path.GetDirectoryName(home),"Preview",lively?"C.pcm":"D.pcm"));
                if(!sample.Exists || sample.Length<4*Rate || sample.Length>4*Rate*10 || sample.Length%4!=0)return null;
                byte[] bytes=File.ReadAllBytes(sample.FullName);
                var data=new float[bytes.Length/4];
                Buffer.BlockCopy(bytes,0,data,0,bytes.Length);
                foreach(float f in data)if(float.IsNaN(f)||Math.Abs(f)>1f)return null;
                return data;
            }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
        }

        readonly struct Result
        {
            public readonly float[] Samples;
            public readonly string Error;
            public Result(float[] samples,string error=null){Samples=samples;Error=error;}
        }

        static Result Exchange(Process child,string text,bool bright)
        {
            try{
                if(text!=null){
                    var bytes=Encoding.ASCII.GetBytes((bright?"C":"D")+Convert.ToBase64String(Encoding.UTF8.GetBytes(text))+"\n");
                    var input=child.StandardInput.BaseStream;
                    input.Write(bytes,0,bytes.Length);
                    input.Flush();
                }
                using var reader=new BinaryReader(child.StandardOutput.BaseStream,Encoding.UTF8,true);
                int count=reader.ReadInt32();
                if(count==-2)return new Result(null,"这段文字无法合成，请检查语音包和语言");
                if(count==-3)return new Result(null,"大肥鱼转换失败，请检查运行环境或改用系统朗读");
                if(count==-1)return new Result(null,"大肥鱼模型加载失败，请检查本机模型与显卡环境");
                if(text==null && count==0)return new Result(null);
                if(text==null || count<=0 || count>45*Rate)throw new InvalidDataException();
                var pcm=reader.ReadBytes(count*4);
                if(pcm.Length!=count*4)throw new EndOfStreamException();
                var samples=new float[count];
                Buffer.BlockCopy(pcm,0,samples,0,pcm.Length);
                return new Result(samples);
            }catch(Exception){return new Result(null,"大肥鱼朗读服务已中断，可点重听回复再试");}
        }

        void Submit(string phrase)
        {
            var child=process;
            currentPhrase=phrase;
            loading=phrase==null;
            discard=false;
            deadline=Time.realtimeSinceStartup+(loading?90:120);
            bool tone=bright;
            request=Task.Run(()=>Exchange(child,phrase,tone));
        }

        internal string Warm()
        {
            if(!Ready)return InstallError;
            idleUntil=Time.realtimeSinceStartup+240;
            if(process!=null)return null;
            try{
                var info=new ProcessStartInfo{
                    FileName=python,WorkingDirectory=home,Arguments="-I -B -u \""+script+"\"",
                    UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
                    RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true
                };
                string windows=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                info.EnvironmentVariables["PATH"]=Path.Combine(windows,"System32")+";"+windows;
                process=Process.Start(info);
                process.ErrorDataReceived+=IgnoreDiagnostics;
                process.BeginErrorReadLine();
                Submit(null);
                return null;
            }catch(Exception){Dispose();return "无法启动本机大肥鱼配音环境";}
        }
        static void IgnoreDiagnostics(object sender,DataReceivedEventArgs e){}

        // A full first sentence can be synthesized while the reply is still
        // arriving. Never play it unless the successful final answer matches.
        internal string Prime(string first,bool lively)
        {
            if(Busy || string.IsNullOrEmpty(first))return null;
            var error=Warm();
            if(error!=null)return error;
            bright=lively;
            provisional=first;
            lines=new Queue<string>();
            lines.Enqueue(first);
            return null;
        }

        internal string Begin(string text,bool lively)
        {
            var phrases=SpokenReply.Phrases(text);
            if(Waiting && phrases.Count>0 && bright==lively && phrases.Peek()==provisional){
                provisional=null;
                if(lines.Count==0)phrases.Dequeue();
                lines=phrases;
                return null;
            }
            Cancel();
            if(phrases.Count==0)return "这条回复没有可朗读的正文";
            var error=Warm();
            bright=lively;
            if(error==null)lines=phrases;
            return error;
        }

        internal void Cancel()
        {
            provisional=null;
            lines=null;
            currentPhrase=null;
            if(request!=null && !loading)discard=true;
        }

        internal void Poll(bool playing,Action<float[],int,string> play,Action<string> notice)
        {
            if(process==null)return;
            var now=Time.realtimeSinceStartup;
            if(request!=null){
                if(!request.IsCompleted){
                    if(now>=deadline){Dispose();notice("大肥鱼朗读超时，已停止");}
                    return;
                }
                if((playing || Waiting) && !discard && !loading)return;
                var result=request.Result;
                request=null;
                loading=false;
                if(result.Error!=null && !discard){Dispose();notice(result.Error);return;}
                if(!discard && Busy && result.Samples!=null){
                    play(result.Samples,Rate,currentPhrase);
                    playing=true;
                }
                currentPhrase=null;
                discard=false;
            }
            if(Busy){
                idleUntil=now+240;
                if(lines.Count>0)Submit(lines.Dequeue());
                else if(!playing && !Waiting)lines=null;
            }
            if(!Busy && (now>=idleUntil || process.HasExited))Dispose();
        }

        public void Dispose()
        {
            Cancel();
            request=null;
            loading=discard=false;
            var child=process;
            process=null;
            if(child==null)return;
            try{if(!child.HasExited)child.Kill();}catch(Exception){}
            child.Dispose();
        }
    }
}
