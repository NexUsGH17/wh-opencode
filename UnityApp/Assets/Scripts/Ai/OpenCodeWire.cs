using System;
using System.Text;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace WhaleFocus.Ai
{
    // ACP 1, newline-delimited JSON-RPC. Keep stdout, model data and user
    // decisions separate. No command line is composed from a prompt.
    internal sealed class OpenCodeWire : IDisposable
    {
        internal static string Binary=>Path.Combine(Path.GetDirectoryName(Application.dataPath),"OpenCode","opencode.exe");
        internal static bool Available=>File.Exists(Binary);
        internal const string Version="2.6.7";
        const string Digest="EEA8F02C886AB2ED94A2B7C67B1BCEE03FB63F813C3BFB8492794A475BE0865F";
        static readonly UTF8Encoding UTF=new UTF8Encoding(false);
        readonly ConcurrentQueue<string> inbox=new ConcurrentQueue<string>();
        readonly Process child=new Process();
        readonly ModelRelay relay;
        readonly string home;
        internal string Session;
        internal readonly string Root,Model;
        internal readonly bool Edit;
        internal int Error=>relay.LastError;
        internal int Requests=>relay.Calls;
        volatile bool disposed,broken;
        internal bool Read(out string line)=>inbox.TryDequeue(out line);
        internal bool Broken=>broken||child.HasExited;
        static string Q(string s){
            var b=new StringBuilder("\"");
            foreach(char c in s??""){
                if(c=='\\'||c=='"')b.Append('\\').Append(c);
                else if(c<32)b.Append("\\u").Append(((int)c).ToString("x4"));
                else b.Append(c);
            }
            return b.Append('"').ToString();
        }
        static string Config(ChatConfig cfg,bool edit,string host){
            string model=cfg.model;
            string adapter=cfg.providerId=="claude"?"anthropic":cfg.providerId=="gemini"?"google":"openai-compatible";
            bool vision=cfg.providerId!="deepseek" && !model.StartsWith("glm-5.");
            var json="{\"update\":\"disable\",\"model\":"+Q("whalefocus/"+model)+
                ",\"providers\":{\"whalefocus\":{\"name\":\"WhaleFocus\",\"package\":\"aisdk:@ai-sdk/"+adapter+
                "\",\"settings\":{\"apiKey\":\"local-relay\",\"baseURL\":"+Q(host)+"},\"models\":{"+Q(model)+
                ":{\"name\":"+Q(model)+",\"capabilities\":{\"tools\":true,\"input\":[\"text\""+(vision?",\"image\"":"")+
                "],\"output\":[\"text\"]},\"limit\":{\"context\":64000,\"output\":8192}}}}},"+
                "\"permission\":{\"*\":\"deny\",\"external_directory\":\"deny\",\"read\":\"ask\",\"glob\":\"ask\","+
                "\"grep\":\"ask\",\"todowrite\":\"allow\",\"webfetch\":\"ask\",\"websearch\":\"ask\""+
                (edit?",\"shell\":\"ask\",\"edit\":\"ask\",\"write\":\"ask\"":"")+"}}";
            return json;
        }
        internal OpenCodeWire(ChatConfig cfg,string root,bool edit,string binary)
        {
            Root=root;Edit=edit;Model=cfg.model;
            if(!File.Exists(binary))throw new IOException("缺少内置 OpenCode，请完整解压程序。");
            using(var stream=File.OpenRead(binary))
            using(var hash=SHA256.Create()){
                if(BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","")!=Digest)
                    throw new IOException("OpenCode 校验失败，请重新解压 WH-OP 完整包。");
            }
            relay=new ModelRelay(cfg);
            try{
                var info=new ProcessStartInfo(binary,"acp"){
                    WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
                    RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=UTF,StandardErrorEncoding=UTF
                };
                var e=info.EnvironmentVariables;
                e.Clear();
                foreach(var key in new[]{"PATH","PATHEXT","SystemRoot","SystemDrive","COMSPEC","WINDIR","TEMP","TMP",
                    "ProgramFiles","ProgramFiles(x86)","ProgramW6432","NUMBER_OF_PROCESSORS","PROCESSOR_ARCHITECTURE","OS","LANG","PSModulePath"}){
                    string v=Environment.GetEnvironmentVariable(key);if(!string.IsNullOrEmpty(v))e[key]=v;
                }
                home=Path.Combine(Path.GetTempPath(),"WhaleFocus-Engine",Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path.Combine(home,"config"));
                e["HOME"]=e["USERPROFILE"]=e["OPENCODE_TEST_HOME"]=home;
                e["APPDATA"]=Path.Combine(home,"roaming");e["LOCALAPPDATA"]=Path.Combine(home,"local");
                foreach(string part in new[]{"CACHE","DATA","CONFIG","STATE"})e["XDG_"+part+"_HOME"]=Path.Combine(home,"xdg-"+part);
                e["OPENCODE_DB"]=Path.Combine(home,"session.db");
                e["OPENCODE_CONFIG_DIR"]=Path.Combine(home,"config");
                foreach(string key in new[]{"PROJECT_CONFIG","FILEWATCHER","MODELS_FETCH","AUTOUPDATE","CLAUDE_CODE","EXTERNAL_SKILLS"})
                    e["OPENCODE_DISABLE_"+key]="true";
                e["OPENCODE_FLAGS"]="-full_codemode,todo";
                e["OPENCODE_CONFIG_CONTENT"]=Config(cfg,edit,relay.Address);
                e["GIT_TERMINAL_PROMPT"]="0";e["NO_PROXY"]="localhost,127.0.0.1";
                child.StartInfo=info;
                child.Start();
                child.BeginErrorReadLine();
                _=Task.Run(()=>{
                    try{while(!disposed){
                        string s=child.StandardOutput.ReadLine();
                        if(s==null)break;
                        if(s.Length>32000000 || inbox.Count>4096)break;
                        if(s.StartsWith("{"))inbox.Enqueue(s);
                    }}catch{}finally{broken=true;}
                });
                Request(1,"initialize","\"protocolVersion\":1,\"clientCapabilities\":{},\"clientInfo\":{\"name\":\"WH-OP\",\"version\":\"1.0\"}");
            }catch{Dispose();throw;}
        }
        void Send(string msg){
            if(disposed)throw new ObjectDisposedException("OpenCode");
            byte[] data=UTF.GetBytes("{\"jsonrpc\":\"2.0\","+msg+"}\n");
            var stream=child.StandardInput.BaseStream;
            stream.Write(data,0,data.Length);stream.Flush();
        }
        void Request(int id,string method,string args)=>Send("\"id\":"+id+",\"method\":"+Q(method)+",\"params\":{"+args+"}");
        internal void New()=>Request(2,"session/new","\"cwd\":"+Q(Root)+",\"mcpServers\":[]");
        internal void Prompt(string goal)=>Request(3,"session/prompt","\"sessionId\":"+Q(Session)+",\"prompt\":[{\"type\":\"text\",\"text\":"+Q(goal)+"}]");
        internal void Decide(int id,bool ok)=>Send("\"id\":"+id+",\"result\":{\"outcome\":{\"outcome\":\"selected\",\"optionId\":\""+(ok?"once":"reject")+"\"}}");
        internal void Unsupported(int id)=>Send("\"id\":"+id+",\"error\":{\"code\":-32601,\"message\":\"Unsupported client request\"}");
        internal void Cancel(){if(!string.IsNullOrEmpty(Session))Send("\"method\":\"session/cancel\",\"params\":{\"sessionId\":"+Q(Session)+"}");}
        // Only traverse the private, randomly named profile we created. Do not
        // follow links made by tools and never touch a user's OpenCode profile.
        static void ClearProfile(DirectoryInfo dir){
            if(!dir.Exists || (dir.Attributes & FileAttributes.ReparsePoint)!=0)return;
            foreach(var entry in dir.EnumerateFileSystemInfos()){
                if((entry.Attributes & FileAttributes.ReparsePoint)!=0)continue;
                if(entry is DirectoryInfo childDir)ClearProfile(childDir);
                else entry.Delete();
            }
            dir.Delete(false);
        }
        public void Dispose(){
            if(disposed)return;
            try{Cancel();}catch{}
            disposed=true;relay.Dispose();
            try{child.StandardInput.Close();}catch{}
            _=Task.Run(()=>{
                try{if(!child.WaitForExit(1800)){child.Kill();child.WaitForExit(1200);}}catch{}finally{child.Dispose();}
                if(home==null)return;
                try{
                    var parent=new DirectoryInfo(Path.Combine(Path.GetTempPath(),"WhaleFocus-Engine"));
                    var dir=new DirectoryInfo(home);
                    if(dir.Parent?.FullName!=parent.FullName || (parent.Attributes & FileAttributes.ReparsePoint)!=0 ||
                       !Guid.TryParseExact(dir.Name,"N",out _))return;
                    for(int attempt=0;attempt<4;attempt++){
                        try{ClearProfile(dir);break;}catch(IOException){Thread.Sleep(160);dir.Refresh();}
                    }
                }catch{}
            });
        }
    }
}
