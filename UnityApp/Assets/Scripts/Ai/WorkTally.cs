using System;
using System.IO;
using System.Collections.Generic;
namespace WhaleFocus.Ai
{
    internal sealed class WorkTally
    {
        readonly Dictionary<string,string> kinds=new Dictionary<string,string>();
        readonly HashSet<string> done=new HashSet<string>();
        readonly int[] count=new int[6];
        static readonly string[] Labels={"命令","图像","读取","写入","搜索","网页"};
        internal string Compact{
            get{
                var items=new List<string>();
                for(int i=0;i<count.Length;i++)if(count[i]>0)items.Add(Labels[i]+" "+count[i]);
                return string.Join("  ",items);
            }
        }
        internal int Total=>done.Count;
        internal string[] Lines{get;private set;}=new string[6];
        internal string Caption=>string.Join("　",Array.FindAll(Lines,x=>!string.IsNullOrEmpty(x)));
        internal bool Done(string id)=>done.Contains(id);
        internal static bool Image(string path){
            string ext=(Path.GetExtension(path??"")??"").ToLowerInvariant();
            return ext==".jpg"||ext==".png"||ext==".jpeg"||ext==".gif"||ext==".webp"||ext==".bmp";
        }
        internal string Classify(string id,string kind,string name,string path){
            kinds.TryGetValue(id,out var previous);
            if(previous=="image"||kind=="read"&&Image(path))kind="image";
            if(name=="shell")kind="execute";
            return kinds[id]=!string.IsNullOrEmpty(kind)?kind:previous??"other";
        }
        internal string Name(string id)=>kinds[id] switch{
            "image"=>"查看图像","execute"=>"运行命令","read"=>"阅读文件","edit"=>"编辑文件","search"=>"搜索项目","fetch"=>"查看网页",_=>"处理任务"
        };
        internal bool End(string id,bool completed,bool image){
            if(!done.Add(id))return false;
            if(!completed)return true;
            if(image)kinds[id]="image";
            int n=kinds[id] switch{"execute"=>0,"image"=>1,"read"=>2,"edit"=>3,"search"=>4,"fetch"=>5,_=>-1};
            if(n<0)return true;
            int v=++count[n];
            Lines[n]=n switch{0=>"已运行 "+v+" 条命令",1=>"已查看 "+v+" 张图像",2=>"已读取 "+v+" 次文件",
                3=>"已写入 "+v+" 次修改",4=>"已搜索 "+v+" 次",_=>"已访问 "+v+" 次网页"};
            return true;
        }
        internal void Clear(){done.Clear();kinds.Clear();Array.Clear(count,0,count.Length);Lines=new string[6];}
    }
}
