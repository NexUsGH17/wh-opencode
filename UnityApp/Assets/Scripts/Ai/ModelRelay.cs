using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WhaleFocus.Ai
{
    // The child sees only an ephemeral loopback route. A project shell never
    // inherits the provider key via command-line flags, config, or environment.
    internal sealed class ModelRelay : IDisposable
    {
        readonly HttpListener server=new HttpListener();
        readonly HttpClient http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false});
        readonly CancellationTokenSource stop=new CancellationTokenSource();
        readonly string upstream,provider,secret,route,model,effort;
        internal readonly string Address;
        internal int Calls;
        internal volatile int LastError;
        internal ModelRelay(ChatConfig cfg)
        {
            provider=cfg.providerId; secret=cfg.apiKey; model=cfg.model; effort=cfg.effort;
            var uri=new Uri(cfg.baseUrl);
            if(uri.Scheme!="https" && !uri.IsLoopback)throw new IOException("服务地址需要 HTTPS");
            upstream=cfg.baseUrl.TrimEnd('/');
            if(provider=="claude"&&!upstream.EndsWith("/v1"))upstream+="/v1";
            route="/"+Guid.NewGuid().ToString("N")+"/";
            var reserve=new TcpListener(IPAddress.Loopback,0);
            reserve.Start();int port=((IPEndPoint)reserve.LocalEndpoint).Port;reserve.Stop();
            Address="http://127.0.0.1:"+port+route.TrimEnd('/');
            server.Prefixes.Add(Address+"/");
            http.Timeout=TimeSpan.FromMinutes(4);
            try{server.Start();}catch{Dispose();throw;}
            _=Listen(stop.Token);
        }
        // Replace only top-level provider options. Tool arguments and messages may
        // themselves contain JSON, quoted braces or identical option names.
        static string Map(string json,Func<string,string,string> map,Func<string> append){
            var dst=new StringBuilder(json.Length+140).Append('{');
            int start=json.IndexOf('{')+1,depth=0;bool quoted=false;
            if(start<=0)throw new InvalidDataException();
            for(int i=start;i<json.Length;i++){
                char ch=json[i];
                if(quoted){
                    if(ch=='\\')i++;
                    else if(ch=='"')quoted=false;
                    continue;
                }
                if(ch=='"'){quoted=true;continue;}
                if(ch=='{'||ch=='['){depth++;continue;}
                if((ch=='}'||ch==']')&&depth>0){depth--;continue;}
                if(depth!=0 || (ch!=','&&ch!='}'))continue;
                string member=json.Substring(start,i-start).Trim();start=i+1;
                if(member.Length>0){
                    int sep=member.IndexOf(':');
                    if(sep<3)throw new InvalidDataException();
                    var mapped=map(member.Substring(0,sep).Trim().Trim('"'),member.Substring(sep+1));
                    if(mapped!=null){
                        if(dst.Length>1)dst.Append(',');
                        dst.Append(mapped);
                    }
                }
                if(ch=='}'){
                    string extra=append();
                    if(extra.Length>0){if(dst.Length>1)dst.Append(',');dst.Append(extra);}
                    return dst.Append('}').ToString();
                }
            }
            throw new InvalidDataException();
        }
        internal static string Options(string json,string provider,string model,string effort){
            bool gpt5=provider=="openai"&&model.StartsWith("gpt-5");
            bool custom=effort=="off"||effort=="on"||effort=="low"||effort=="medium"||effort=="high"||effort=="max";
            bool google=provider=="gemini",claude=provider=="claude",qwen=provider=="qwen";
            if(!custom&&!gpt5)return json;
            string Keep(string key,string val)=>"\""+key+"\":"+val;
            string extra="";
            string Thinking(string config)=>Map(config,(k,v)=>k=="thinkingConfig"?null:Keep(k,v),
                ()=>"\"thinkingConfig\":{\"thinkingLevel\":\""+effort.ToUpperInvariant()+"\"}");
            if(custom){
                if(google)extra=Keep("generationConfig",Thinking("{}"));
                else if(claude)extra="\"thinking\":{\"type\":\"adaptive\"},\"output_config\":{\"effort\":\""+effort+"\"}";
                else if(qwen)extra="\"enable_thinking\":"+(effort=="off"?"false":"true");
                else if(provider=="deepseek")extra="\"thinking\":{\"type\":\""+(effort=="off"?"disabled":"enabled")+"\"}";
                if(effort!="off"&&(gpt5||provider=="deepseek"||provider=="kimi"||provider=="glm"||provider=="xai"||model=="qwen4-max"))
                    extra+=(extra.Length>0?",":"")+Keep("reasoning_effort","\""+effort+"\"");
            }
            return Map(json,(key,val)=>{
                if(gpt5&&key=="max_tokens")return Keep("max_completion_tokens",val);
                if((gpt5||provider=="kimi"||provider=="glm"||provider=="xai"||(claude&&custom))&&key=="temperature")return null;
                if(custom){
                    if(google&&key=="generationConfig"){extra="";return Keep(key,Thinking(val));}
                    if((provider=="deepseek"||claude)&&key=="thinking" || claude&&key=="output_config" ||
                        qwen&&key=="enable_thinking" || key=="reasoning_effort")return null;
                }
                return Keep(key,val);
            },()=>extra);
        }
        async Task Listen(CancellationToken ct){
            try{
                while(!ct.IsCancellationRequested){
                    var c=await server.GetContextAsync().ConfigureAwait(false);
                    _=Forward(c,ct);
                }
            }catch(Exception){if(!ct.IsCancellationRequested)LastError=-1;}
        }
        async Task Forward(HttpListenerContext c,CancellationToken ct)
        {
            var r=c.Request;var w=c.Response;
            try{
                var path=r.Url.AbsolutePath;
                if(r.HttpMethod!="POST"||!path.StartsWith(route,StringComparison.Ordinal)||r.Headers["Origin"]!=null ||
                   !IPAddress.IsLoopback(r.RemoteEndPoint.Address)){w.StatusCode=403;return;}
                string part=path.Substring(route.Length);
                bool google=provider=="gemini",anthropic=provider=="claude";
                bool valid=google?System.Text.RegularExpressions.Regex.IsMatch(part,@"^models/[a-zA-Z0-9._-]+:(streamGenerateContent|generateContent)$")
                    :part==(anthropic?"messages":"chat/completions");
                if(!valid || r.ContentLength64>32*1024*1024){w.StatusCode=400;LastError=400;return;}
                if(Interlocked.Increment(ref Calls)>100){w.StatusCode=429;LastError=429;return;}
                string url=upstream+"/"+part+(google&&part.EndsWith(":streamGenerateContent")?"?alt=sse":"");
                using var req=new HttpRequestMessage(HttpMethod.Post,url);
                using var body=new MemoryStream();
                byte[] buffer=new byte[32768];int n;
                while((n=await r.InputStream.ReadAsync(buffer,0,buffer.Length,ct).ConfigureAwait(false))>0){
                    if(body.Length+n>32*1024*1024){w.StatusCode=413;return;}
                    body.Write(buffer,0,n);
                }
                var json=Encoding.UTF8.GetString(body.GetBuffer(),0,(int)body.Length);
                req.Content=new ByteArrayContent(Encoding.UTF8.GetBytes(Options(json,provider,model,effort)));
                req.Content.Headers.ContentType=new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
                if(google)req.Headers.Add("x-goog-api-key",secret);
                else if(anthropic){req.Headers.Add("x-api-key",secret);req.Headers.Add("anthropic-version","2023-06-01");}
                else req.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",secret);
                using var res=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct).ConfigureAwait(false);
                w.StatusCode=(int)res.StatusCode;
                if(!res.IsSuccessStatusCode){
                    LastError=w.StatusCode;
                    var b=Encoding.UTF8.GetBytes("{\"error\":{\"message\":\"Model HTTP "+w.StatusCode+"\"}}");
                    w.ContentType="application/json";w.ContentLength64=b.Length;
                    await w.OutputStream.WriteAsync(b,0,b.Length,ct).ConfigureAwait(false);return;
                }
                LastError=0;
                w.ContentType=res.Content.Headers.ContentType?.ToString()??"text/event-stream";
                w.SendChunked=true;w.KeepAlive=false;
                using var source=await res.Content.ReadAsStreamAsync().ConfigureAwait(false);
                while((n=await source.ReadAsync(buffer,0,buffer.Length,ct).ConfigureAwait(false))!=0){
                    await w.OutputStream.WriteAsync(buffer,0,n,ct).ConfigureAwait(false);
                    await w.OutputStream.FlushAsync(ct).ConfigureAwait(false);
                }
            }catch(Exception){
                if(!ct.IsCancellationRequested && LastError==0)LastError=-1;
                try{w.StatusCode=502;}catch{}
            }finally{try{w.Close();}catch{}}
        }
        public void Dispose(){stop.Cancel();try{server.Close();}catch{}http.Dispose();stop.Dispose();}
    }
}
