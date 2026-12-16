using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Linq;
using System.Web.Script.Serialization;
using Oral;
class Tests {
    static void Check(bool v,string name){if(!v)throw new Exception(name);}
    static void Main(string[] args){
        string ctx;int n=0,fail=0;
        foreach(var t in new JavaScriptSerializer().Deserialize<string[][]>(File.ReadAllText("tests/cases.json"))){
            var a=Study.Book.Lookup(t[0],false,out ctx);
            if(a==null||!a.Contains(t[1])){Console.WriteLine("FAIL "+t[0]+" -> "+a);fail++;}
            n++;
        }
        Console.WriteLine((n-fail)+"/"+n+" study checks"); Check(fail==0,"study");
        var now=DateTime.UtcNow;
        var names="Михайло, Михайле, Миша, Міша, Дідик, Дидик";
        foreach(string name in names.Split(',').Concat(new[]{"Софіє","Софії","София","Олено"})) {
            var c=new Conversation();
            Check(c.Hear(name.Trim()+", питання до тебе.",names,now)==null,"address");
            string q="Що таке військова присяга?";
            Check((c.Hear(q,names,now.AddSeconds(8))==q)==names.Contains(name),name);
            Check(c.Last(now.AddSeconds(15))==q && c.Last(now.AddSeconds(110))=="","history");
            Check(c.Hear(q,names,now.AddSeconds(17))==null,"duplicate");
        }
        Check(Marshal.SizeOf(typeof(Variant))==24 && Marshal.SizeOf(typeof(Wave))==18,"WASAPI layout");
        var vad=new Segmenter();int clips=0;long end=0;
        vad.Level=(level,on)=>Check(level>=0 && level<=100,"meter");
        vad.Clip=(data,stamp,split)=>{Check(data.Length>=18400 && !split,"clip");clips++;end=stamp;};
        for(int i=0;i<25;i++)vad.Feed(new short[160],i*10);
        for(int i=25;i<115;i++)vad.Feed(Enumerable.Repeat((short)1250,160).ToArray(),i*10);
        vad.Tick(1600);Check(clips==0,"too soon");vad.Tick(1630);
        Check(clips==1 && end==1140 && !vad.Pending,"VAD endpoint");
        var wav=Audio.Wav(new short[]{-2,1});
        Check(wav.Length==48&&BitConverter.ToInt32(wav,24)==16000&&BitConverter.ToInt16(wav,44)==-2,"RIFF");
        Console.WriteLine("Names, history, WASAPI layouts, VAD and RIFF OK.");
    }
}
