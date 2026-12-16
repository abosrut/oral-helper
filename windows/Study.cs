using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.IO;
using System.Reflection;
using System.Web.Script.Serialization;

namespace Oral {
internal static class Files {
    public static string Resource(string name) {
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using(var reader=new StreamReader(stream)) return reader.ReadToEnd();
    }
    public static string Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OralHelper");
    public static string At(params string[] p) { return Path.Combine(Home,Path.Combine(p)); }
}
internal class Study {
    public string[][] cards {get;set;}
    public string[][] @short {get;set;}
    public object[][] rules {get;set;}
    public static readonly Study Book=new JavaScriptSerializer().Deserialize<Study>(Files.Resource("course.json"));
    public static string Normalize(string s) {return " "+Regex.Replace(s.ToLowerInvariant(),@"[^\p{L}0-9]+"," ").Trim()+" ";}
    public string Lookup(string input, bool audio, out string context) {
        context="";
        var t=Normalize(input).Replace(" з с у "," зсу ").Replace(" зе ес у "," зсу ").Replace(" в с у "," всу ")
            .Replace(" стаття сімнадцять "," стаття 17 ").Replace(" стаття двадцять "," стаття 20 ").Replace(" стаття сто шість "," стаття 106 ");
        t=Regex.Replace(t,@"\bпр[иеіы][сз][еє]г[ауиіоюе]\b","присяга");
        t=t.Replace("добовий на ряд","добовий наряд");
        Func<string,bool> has=p=>Regex.IsMatch(t,p,RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(250));
        foreach(var rule in rules) {
            var checks=(System.Collections.IEnumerable)rule[0]; bool all=true;
            foreach(System.Collections.IEnumerable pair in checks) {
                var v=pair.Cast<object>().Select(x=>x.ToString()).ToArray();
                if(has(v[1])!=(v[0]!="!")) {all=false;break;}
            }
            if(all)return rule[1].ToString();
        }
        string rest=t;var parts=new SortedDictionary<int,string>();
        foreach(var kv in @short.OrderByDescending(x=>x[0].Length)) {
            var key=" "+kv[0]+" "; int i=rest.IndexOf(key,StringComparison.Ordinal);
            if(i>=0){parts[i]=kv[1];rest=rest.Replace(key,new string(' ',key.Length));}
        }
        if(parts.Count>0 && (has("розшифр|расшифр|скороченн|абревіатур|аббревиатур|як читаєть") || @short.Any(p=>t.Trim()==p[0])))
            return String.Join(". ",parts.Values)+".";
        var items=cards.Where(n=>has(n[1])).ToList();
        Func<string,bool> hit=id=>items.Any(n=>n[0]==id);
        Action<string> drop=id=>items.RemoveAll(n=>n[0]==id);
        if(hit("mission")||hit("alternative")||hit("command")||hit("council"))drop("constitution");
        if(hit("statutes") && items.Count>1 && !has("загальновійськов|общевоинск|чотири статут|четыре устав"))drop("statutes");
        if(hit("food")||hit("sleep")){drop("schedule");drop("internal");drop("lesson");}
        if(hit("dutyRoster"))drop("duty");
        if(hit("foreign")||hit("ceremony"))drop("oath");
        if(hit("naval"))drop("banner");
        if(hit("council")&&!has("відрізн|різниц|порівн|разниц|отлич"))drop("command");
        if(hit("statutes")&&has("загальновійськов|общевоинск|чотири.{0,14}статут|четыре.{0,14}устав"))items.RemoveAll(n=>n[0]!="statutes");
        if(items.Count==0) {
            if(parts.Count>0 && has("що таке|что такое|що означає|что означает"))return String.Join(". ",parts.Values)+".";
            if(has("статт[яіею]|стать[яеию]|законодав|законодат|конституц|правов.{0,8}норм|строк служ|срок служб"))
                return "У конспекті немає достатніх даних для точної правової відповіді. Уточніть, будь ласка, документ або статтю.";
            if(has("всу|зсу|військов|військов|военн|збройн|оборон|мобіліз|мобилиз|генштаб|статут|присяг|командир") ||
                (audio && has("що таке|що означає|что такое|что означает|скільки|сколько|розшифруй")))
                return "Не вдалося надійно визначити термін за конспектом. Повторіть, будь ласка, ключове слово.";
        }
        context=String.Join("\n",items.Take(3).Select(x=>x[2]));
        return items.Count==1 && !has("чому |почему |приклад|пример|порівн|сравн|різниц|разниц|відрізн|отлич|обґрунт|обосну|детальн|вплива|наслід|історі|коли |в якому році") ? items[0][2] : null;
    }
}
internal sealed class Conversation {
    DateTime until, recentTime; string recent="", tail="";
    internal bool Armed(DateTime at){return at<until;}
    internal string Last(DateTime at){return (at-recentTime).TotalSeconds<=95 ? recent : "";}
    internal void Consume(){until=DateTime.MinValue;}
    internal string Hear(string text,string names,DateTime at,bool split=false) {
        if(tail.Length>0){text=tail+" "+text;tail="";}
        if(split){tail=text.Substring(Math.Max(0,text.Length-1300));recent=tail;recentTime=at;return null;}
        string norm=Study.Normalize(text);
        string[] w=norm.Trim().Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
        if(w.Length==0)return null;
        var aliases=Study.Normalize(names).Trim().Split(' ');
        bool me=w.Take(5).Concat(w.Skip(w.Length-1)).Any(x=>aliases.Contains(x));
        var q=Regex.Match(text,@"(?i)\b(що|чим|чому|як[аеіий]*|навіщо|де|коли|скільки|хто|чи|назви|назвіть|поясніть|розкажіть|порівняйте|охарактеризуйте|перелічіть|розшифруйте|дайте|скажіть|как[оиае]*|чем|что|почему|когда|где|кто|сколько|назовите|назови|перечислите|объясните|расскажите)\b");
        bool other=!me && (Regex.IsMatch(norm,@" (софі[яєїю]|софи[яиею]|софь[яе]|соня|андрій|андрію|марія|маріє|іван|іване|олена|олено|анно|максиме) ") ||
            Regex.IsMatch(norm,@" (питання до тебе|вопрос к тебе) ") || Regex.IsMatch(text,@"(?i)^\s*\p{L}+[,!]\s+(що|як|чим|поясніть|назвіть|что|как|почему|вопрос|питання)\b"));
        if(other)Consume();
        if(me)until=at.AddSeconds(26);
        if((me||other)&&!q.Success&&(w.Length<4||norm.Contains(" питання ")||norm.Contains(" вопрос "))){recent="";return null;}
        if(me||other){if(q.Success && q.Index>0 && q.Index<65)text=text.Substring(q.Index);}
        if(q.Success||text.Contains("?")||Armed(at)||(at-recentTime).TotalSeconds>6)recent=text;
        else if(!recent.EndsWith("?"))recent+=" "+text;
        else return null;
        recentTime=at;
        if(!other && Armed(at) && (q.Success||text.Contains("?")||w.Length>=3)) {Consume();return recent;}
        return null;
    }
}
}
