using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Oral {
internal static class Local {
    internal const string Model="qwen3:4b";
    static readonly HttpClient client=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){
        BaseAddress=new Uri("http://127.0.0.1:11434/api/"),Timeout=TimeSpan.FromMinutes(2)
    };
    static readonly SemaphoreSlim gate=new SemaphoreSlim(1);
    static Process server;
    static string AsJson(object x){return new JavaScriptSerializer().Serialize(x);}
    static StringContent Json(object x){return new StringContent(AsJson(x),Encoding.UTF8,"application/json");}
    static Dictionary<string,object> Parse(string s){return new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(s);}
    static string Get(Dictionary<string,object> d,string k){return d.ContainsKey(k)?Convert.ToString(d[k]):"";}
    internal static string Exe() {
        var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var paths=new[]{Path.Combine(local,"Programs","Ollama","ollama.exe"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Ollama","ollama.exe"),Files.At("ollama","ollama.exe")};
        return paths.FirstOrDefault(File.Exists);
    }
    internal static async Task<bool> Alive(){
        try {using(var t=new CancellationTokenSource(1200))
             using(var r=await client.GetAsync("version",t.Token).ConfigureAwait(false))
             return r.IsSuccessStatusCode && Parse(await r.Content.ReadAsStringAsync().ConfigureAwait(false)).ContainsKey("version");}
        catch{return false;}
    }
    internal static async Task Ready(CancellationToken ct){
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try{
            if(await Alive().ConfigureAwait(false))return;
            var exe=Exe();
            if(exe==null)throw new IOException("Не найден Ollama. Повторите установку.");
            if(server==null||server.HasExited) {
                var start=new ProcessStartInfo(exe,"serve"){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(exe)};
                start.EnvironmentVariables["OLLAMA_HOST"]="127.0.0.1:11434";
                start.EnvironmentVariables["OLLAMA_NO_CLOUD"]="1";
                start.EnvironmentVariables["OLLAMA_DEBUG"]="0";
                server=Process.Start(start);
            }
            for(int i=0;i<50;i++){await Task.Delay(400,ct).ConfigureAwait(false);if(await Alive().ConfigureAwait(false))return;}
            throw new IOException("Ollama не запустился на 127.0.0.1:11434.");
        }finally{gate.Release();}
    }
    internal static async Task<bool> Installed(CancellationToken ct){
        using(var r=await client.PostAsync("show",Json(new{model=Model}),ct).ConfigureAwait(false)){
            if(r.StatusCode==System.Net.HttpStatusCode.NotFound)return false;
            r.EnsureSuccessStatusCode();return true;
        }
    }
    static async Task Stream(string endpoint,object body,Func<Dictionary<string,object>,bool> emit,CancellationToken ct){
        using(var req=new HttpRequestMessage(HttpMethod.Post,endpoint){Content=Json(body)})
        using(var r=await client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct).ConfigureAwait(false)){
            if(!r.IsSuccessStatusCode)throw new IOException("Ollama, код "+(int)r.StatusCode+". Проверьте установку "+Model+".");
            using(var stream=await r.Content.ReadAsStreamAsync().ConfigureAwait(false))
            using(var reg=ct.Register(()=>stream.Dispose()))
            using(var reader=new StreamReader(stream,Encoding.UTF8)){
                while(true){
                    string line=await reader.ReadLineAsync().ConfigureAwait(false);
                    ct.ThrowIfCancellationRequested();
                    if(line==null)throw new IOException("Локальный сервер прервал ответ.");
                    if(line.Trim().Length==0)continue;
                    var data=Parse(line);if(data.ContainsKey("error"))throw new IOException(Get(data,"error"));
                    if(emit(data))return;
                }
            }
        }
    }
    internal static Task Pull(Action<string,int> report,CancellationToken ct){
        return Stream("pull",new{model=Model,stream=true},d=>{
            long total,got;
            int pc=Int64.TryParse(Get(d,"total"),out total)&&total>0&&Int64.TryParse(Get(d,"completed"),out got)?(int)(100L*got/total):-1;
            report("Qwen 3 · "+Get(d,"status"),pc);return Get(d,"status")=="success";
        },ct);
    }
    internal static async Task Answer(string q,bool course,string facts,Action<string> update,CancellationToken ct){
        await Ready(ct).ConfigureAwait(false);
        bool list=q!=null && Regex.IsMatch(q,"переліч|назв[іи]|назов|перечис|складові|перерах|пункт|які |какие |навед|кілька",RegexOptions.IgnoreCase);
        string instruction=course?
            "Ти відповідаєш на усному заліку з предмета «Захист України». Відповідай лише українською, навіть на російське запитання. Дай суть і конкретну деталь, відмінність чи приклад. Два природні речення до 45 слів загалом. Не вигадуй дат, статей, імен і юридичних наслідків. Якщо даних бракує, попроси уточнення. Не давай інструкцій щодо зброї або охорони об’єктів.":
            "Дай коротку відповідь на усне запитання мовою запитання. Одне речення до 20 слів. Якщо термін неясний, попроси повторити його.";
        if(list)instruction+=" Для переліку назви всі запитані пункти.";
        if(!String.IsNullOrEmpty(facts))instruction+="\nВикористай лише потрібні факти з конспекту.\n"+facts;
        string lead=course||Regex.IsMatch(q??"","[іїєґ]|що таке",RegexOptions.IgnoreCase)?"Відповідь українською:":"Краткий ответ:";
        string prompt=q==null?"":"<|im_start|>system\n"+instruction+"<|im_end|>\n<|im_start|>user\n"+q.Replace("<|","").Replace("/think","")+" /no_think<|im_end|>\n<|im_start|>assistant\n<think>\n\n</think>\n\n"+lead;
        var body=new{model=Model,prompt,raw=true,think=false,stream=true,keep_alive="30m",options=new{temperature=0.1,num_ctx=3072,num_predict=list?320:course?260:150,repeat_penalty=1.08,stop=new[]{"<|im_end|>","<|im_start|>","<think>","</think>"}}};
        string output="";
        await Stream("generate",body,d=>{
            string piece=Get(d,"response");
            if(piece!=""){
                output=(output+piece).TrimStart();
                var stops=Regex.Matches(output,@"(?<!\d)[.?!](?=\s|$)");
                int limit=course?2:1;
                if(!list && stops.Count>=limit){update(output.Substring(0,stops[limit-1].Index+1));return true;}
                update(output);
            }
            return Get(d,"done")=="True";
        },ct).ConfigureAwait(false);
        if(q!=null && String.IsNullOrWhiteSpace(output))throw new IOException("Qwen не вернула текст. Повторите вопрос.");
    }
}
}
