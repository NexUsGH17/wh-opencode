using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace WhaleFocus.Ai
{
    // Only the speech copy is normalized. Keep code and long links out of the
    // voice and leave the original text untouched in the bubble and history.
    internal static class SpokenReply
    {
        internal static Queue<string> Phrases(string text)
        {
            var parts=new Queue<string>();
            if(string.IsNullOrWhiteSpace(text))return parts;
            const string fence="```";
            if(text.Length>4096)text=text.Substring(0,4096);
            var blocks=text.Replace("~~~",fence).Split(new[]{fence},StringSplitOptions.None);
            for(int i=0;i<blocks.Length;i+=2){
                var line=Regex.Replace(blocks[i],@"!?\[([^\]\n]{0,256})\]\([^\n)]*\)","$1");
                line=Regex.Replace(line,@"`[^`\n]*(?:`|$)"," ");
                line=Regex.Replace(line,@"(?i)(?:https?://|www\.)[^\s，。！？、；）]+"," ");
                line=Regex.Replace(line,@"(?i)(?:sk-|xai-|AIza)[a-z\d._\-]{12,}|[a-z\d_\-]{36,}"," ");
                line=Regex.Replace(line,@"(?m)^\s*(?:#{1,6}|>|[-+*])\s+","");
                line=Regex.Replace(line,@"[\p{Cs}\p{So}\u200d\ufe0f`*#~|「」“”]","").Replace("Astra","阿斯特拉");
                line=Regex.Replace(line,@"(?i)\b(?:[a-z]:\\|/)[^\s，。！？]+"," ");
                line=Regex.Replace(line,@"[ \t]+"," ");
                foreach(var sentence in Regex.Split(line,@"(?<=[。？！!?；;])|[\r\n]+|(?<=\.)\s+")){
                    string s=sentence.Trim();
                    int start=0;
                    while(start<s.Length && parts.Count<36){
                        int limit=parts.Count==0?22:32;
                        int end=Math.Min(start+limit,s.Length);
                        if(end<s.Length){
                            for(int j=end-1;j>=start+6;j--){
                                if("，,、；;：: ".IndexOf(s[j])>=0){end=j+1;break;}
                            }
                        }
                        string chunk=s.Substring(start,end-start).Trim();
                        if(Regex.IsMatch(chunk,@"[\u3400-\u9fffa-zA-Z0-9]"))parts.Enqueue(chunk);
                        start=end;
                    }
                }
            }
            return parts;
        }
    }
}
