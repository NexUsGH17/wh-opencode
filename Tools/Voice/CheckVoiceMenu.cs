using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
namespace WhaleFocus.Ai
{
    // Test-only file copied into a staging build by the developer.
    internal sealed class CheckVoiceMenu : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartCheck()
        {
            if(Application.isBatchMode && AppBootstrap.HasArg("-wfSmoke") && AppBootstrap.HasArg("-wfVoiceMenu"))
                new GameObject("VoiceMenuCheck").AddComponent<CheckVoiceMenu>();
        }
        static void Need(bool pass,string what){if(!pass)throw new Exception("VOICE MENU "+what);}
        static Button Get(string key){
            foreach(var b in FindObjectsByType<Button>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                if(b.name==key)return b;
            throw new Exception("Missing "+key);
        }
        IEnumerator Start(){
            yield return null;
            var menu=Get("Companion");
            menu.onClick.Invoke();
            yield return null;
            var voice=Get("Voice");
            var label=voice.GetComponentInChildren<Text>();
            var preview=Get("PreviewVoice");
            var replay=Get("ReplayVoice");
            var stop=Get("Silent");
            var area=voice.GetComponentInParent<Canvas>().transform as RectTransform;
            Canvas.ForceUpdateCanvases();
            Debug.Log("[VoiceQA] menu "+label.text+" "+preview.GetComponentInChildren<Text>().text+" "+replay.GetComponentInChildren<Text>().text);
            foreach(var b in new[]{preview,replay,voice,stop}){
                Need(b.gameObject.activeInHierarchy,"inactive "+b.name);
                var rt=(RectTransform)b.transform;
                var coordinates=new Vector3[4];rt.GetWorldCorners(coordinates);
                foreach(var p in coordinates){
                    var pt=area.InverseTransformPoint(p);
                    Need(area.rect.Contains(pt),b.name+" out of bounds "+pt);
                }
            }
            var engine=new YuReader();
            Need(engine.Ready && engine.Greeting(false).Length>44100 && engine.Greeting(true).Length>44100,"previews");
            Need(label.text.Contains("关"),"default");
            voice.onClick.Invoke();
            Need(label.text.Contains("轻柔"),"soft");
            Debug.Log("[VoiceQA] "+label.text);
            yield return null;
            voice.onClick.Invoke();
            Need(label.text.Contains("活泼"),"bright");
            voice.onClick.Invoke();
            Need(label.text.Contains("系统"),"system");
            stop.onClick.Invoke();
            Need(label.text.Contains("关"),"stop");
            Debug.Log("[VoiceQA] menu PASS");
            Application.Quit(0);
        }
    }
}