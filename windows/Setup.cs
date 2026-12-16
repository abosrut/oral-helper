using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;

[assembly:AssemblyTitle("Установка • Устный помощник")]
[assembly:AssemblyVersion("1.1.0.0")]
namespace Oral {
internal static class Install {
    internal const string WhisperHash="49dcc16de826f20bd53d44f947a1ae49dfa81f86cad67a64d80820cb192d674a";
    internal const string ModelHash="1be3a9b2063867b937e64e2ec7483364a79917e157fa98c5d94b5c1fffea987b";
    internal const string OllamaHash="8c07d3b7cdc20d8d5a5e129b44f2001e1bd55a06623c448ddcfa91673103f0a8";
    internal const string VcHash="cc0ff0eb1dc3f5188ae6300faef32bf5beeba4bdd6e8e445a9184072096b713b";
    const string WhisperUrl="https://github.com/ggml-org/whisper.cpp/releases/download/v1.9.2/whisper-bin-x64.zip";
    const string ModelUrl="https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small.bin?download=true";
    const string OllamaUrl="https://github.com/ollama/ollama/releases/download/v0.40.22/ollama-windows-amd64.zip";
    const string VcUrl="https://download.visualstudio.microsoft.com/download/pr/ced55bd0-7b56-4221-832d-ba87f2f40e8c/CC0FF0EB1DC3F5188AE6300FAEF32BF5BEEBA4BDD6E8E445A9184072096B713B/VC_redist.x64.exe";
    internal static readonly string App=Files.At("OralHelper.exe");
    static readonly HttpClient Net=new HttpClient {Timeout=TimeSpan.FromMinutes(5)};
    internal static string Sha(string path){
        using(var input=File.OpenRead(path))using(var sha=SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
    }
    static void Replace(string part,string destination){
        if(File.Exists(destination))File.Replace(part,destination,null);
        else File.Move(part,destination);
    }
    internal static async Task Download(string url,string path,string hash,string name,Action<string,int> progress,CancellationToken ct){
        string part=path+".part";
        if(File.Exists(path)&&Sha(path)==hash)return;
        for(int attempt=1;attempt<=4;attempt++){
            ct.ThrowIfCancellationRequested();
            try{
                long saved=File.Exists(part)?new FileInfo(part).Length:0;
                using(var request=new HttpRequestMessage(HttpMethod.Get,url)){
                    if(saved>0)request.Headers.Range=new System.Net.Http.Headers.RangeHeaderValue(saved,null);
                    request.Headers.UserAgent.ParseAdd("OralHelperSetup/1.1");
                    using(var response=await Net.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct)){
                        if((int)response.StatusCode==416){File.Delete(part);throw new IOException("Файл нужно загрузить заново.");}
                        response.EnsureSuccessStatusCode();
                        if(response.RequestMessage.RequestUri.Scheme!="https")throw new IOException("Ожидалось защищённое соединение.");
                        if(response.StatusCode!=HttpStatusCode.PartialContent)saved=0;
                        else if(response.Content.Headers.ContentRange?.From!=saved)throw new IOException("Неверная позиция продолжения загрузки.");
                        long total=(response.Content.Headers.ContentLength??0)+saved;
                        using(var source=await response.Content.ReadAsStreamAsync())
                        using(var target=new FileStream(part,saved==0?FileMode.Create:FileMode.Append,FileAccess.Write,FileShare.None,131072,true)){
                            byte[] buffer=new byte[131072];int n;long last=0;
                            while(true){
                                using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct)){
                                    timeout.CancelAfter(TimeSpan.FromSeconds(90));
                                    using(timeout.Token.Register(()=>source.Dispose()))
                                        n=await source.ReadAsync(buffer,0,buffer.Length,timeout.Token);
                                }
                                if(n==0)break;
                                await target.WriteAsync(buffer,0,n,ct);saved+=n;
                                if(saved-last>=1048576 || saved==total){
                                    progress(name+" · "+(saved/1048576)+" МБ",total>0?(int)Math.Min(100,100*saved/total):-1);last=saved;
                                }
                            }
                        }
                    }
                }
                progress("Проверка SHA-256 · "+name,-1);
                if(Sha(part)!=hash){File.Delete(part);throw new IOException("Не совпала контрольная сумма "+name);}
                Replace(part,path);return;
            }catch(Exception e){
                ct.ThrowIfCancellationRequested();
                if(attempt==4)throw new IOException(name+" — "+e.GetBaseException().Message,e);
                progress("Повтор загрузки · "+name,-1);await Task.Delay(1500*attempt,ct);
            }
        }
    }
    internal static void Extract(string path,string target,string exe,CancellationToken ct){
        var tmp=target+"-stage-"+Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(tmp);
        try{
            using(var zip=ZipFile.OpenRead(path)){
                var main=zip.Entries.FirstOrDefault(e=>String.Equals(e.Name,exe,StringComparison.OrdinalIgnoreCase));
                if(main==null)throw new InvalidDataException("Нет "+exe+" в архиве");
                string prefix=main.FullName.Substring(0,main.FullName.Length-main.Name.Length);
                foreach(var e in zip.Entries){
                    ct.ThrowIfCancellationRequested();
                    if(e.Name==""||!e.FullName.StartsWith(prefix,StringComparison.Ordinal))continue;
                    var rel=e.FullName.Substring(prefix.Length);
                    if(rel.Contains(":")||rel.StartsWith("/")||rel.Contains("\\")||rel.Split('/').Contains(".."))
                        throw new InvalidDataException("Некорректный путь архива");
                    if(exe=="whisper-cli.exe"&&!e.Name.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)&&e.Name!=exe)continue;
                    string output=Path.GetFullPath(Path.Combine(tmp,rel));
                    if(!output.StartsWith(Path.GetFullPath(tmp)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
                    Directory.CreateDirectory(Path.GetDirectoryName(output));e.ExtractToFile(output);
                }
            }
            if(!File.Exists(Path.Combine(tmp,exe)))throw new InvalidDataException("Нет "+exe);
            if(Directory.Exists(target)){
                string old=target+"-old-"+Guid.NewGuid().ToString("N");
                Directory.Move(target,old);
                try{Directory.Move(tmp,target);}catch{Directory.Move(old,target);throw;}
                Directory.Delete(old,true);
            }else Directory.Move(tmp,target);
        }finally{if(Directory.Exists(tmp))Directory.Delete(tmp,true);}
    }
    internal static void WriteProgram(string target){
        string tmp=target+".new";
        using(var r=Assembly.GetExecutingAssembly().GetManifestResourceStream("OralHelper.exe"))
        using(var f=File.Create(tmp))r.CopyTo(f);
        Replace(tmp,target);
    }
    [DllImport("kernel32.dll")] static extern uint SetErrorMode(uint flags);
    static bool CanRunWhisper(){
        var exe=Files.At("whisper","whisper-cli.exe");
        if(!File.Exists(exe))return false;
        uint old=SetErrorMode(0x8001);
        try{
            using(var p=Process.Start(new ProcessStartInfo(exe,"--help"){WorkingDirectory=Files.Home,CreateNoWindow=true,UseShellExecute=false})){
                if(!p.WaitForExit(18000)){p.Kill();return false;}return p.ExitCode==0;
            }
        }catch{return false;}finally{SetErrorMode(old);}
    }
    static void Shortcut(string dir){
        if(String.IsNullOrEmpty(dir))return;
        Directory.CreateDirectory(dir);
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic link=shell.CreateShortcut(Path.Combine(dir,"Устный помощник.lnk"));
        link.TargetPath=App;link.WorkingDirectory=Files.Home;link.IconLocation=App+",0";link.Save();
    }
    internal static async Task Run(Action<string,int> log,CancellationToken ct){
        if(Environment.OSVersion.Version.Build<22000 || !Environment.Is64BitOperatingSystem)throw new PlatformNotSupportedException("Требуется Windows 11 x64.");
        if(Process.GetProcessesByName("OralHelper").Length>0)throw new IOException("Закройте Устный помощник и повторите.");
        Directory.CreateDirectory(Files.Home);ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        log("Проверка места и локальных зависимостей",-1);
        bool live=await Local.Alive(), haveOllama=Local.Exe()!=null;
        bool model=File.Exists(Files.At("ggml-small.bin"))&&Sha(Files.At("ggml-small.bin"))==ModelHash;
        long required=(!haveOllama?7000:0)+(!model?520:0)+((live&&await Local.Installed(ct))?0:2900)+300;
        if(new DriveInfo(Path.GetPathRoot(Files.Home)).AvailableFreeSpace<required*1048576L)
            throw new IOException("Освободите не менее "+Math.Ceiling(required/1024d)+" ГБ на системном диске.");
        string whisper=Files.At("whisper-1.9.2.zip");
        if(!File.Exists(Files.At("whisper","whisper-cli.exe"))||!File.Exists(Files.At("whisper","whisper.dll"))||!CanRunWhisper()){
            log("Получаю whisper.cpp",-1);await Download(WhisperUrl,whisper,WhisperHash,"whisper.cpp",log,ct);
            Extract(whisper,Files.At("whisper"),"whisper-cli.exe",ct);File.Delete(whisper);
        }
        if(!CanRunWhisper()){
            string vc=Files.At("vc_redist.x64.exe");
            await Download(VcUrl,vc,VcHash,"Microsoft Visual C++",log,ct);
            log("Подтвердите установку Microsoft Visual C++ в Windows",-1);
            using(var p=Process.Start(new ProcessStartInfo(vc,"/install /passive /norestart"){UseShellExecute=true,Verb="runas"})){
                p.WaitForExit();if(p.ExitCode!=0 && p.ExitCode!=3010 && p.ExitCode!=1638)throw new IOException("Microsoft Visual C++, код "+p.ExitCode);
            }
            File.Delete(vc);
            if(!CanRunWhisper())throw new IOException("Не запустился whisper.cpp. Перезагрузите Windows и повторите установку.");
        }
        if(!model)await Download(ModelUrl,Files.At("ggml-small.bin"),ModelHash,"Whisper small",log,ct);
        log("Проверка распознавания в памяти",-1);
        await Audio.Recognize(new short[24000],"uk",ct);
        if(!haveOllama){
            string zip=Files.At("ollama-win.zip");
            await Download(OllamaUrl,zip,OllamaHash,"Ollama x64",log,ct);
            log("Распаковываю Ollama",-1);Extract(zip,Files.At("ollama"),"ollama.exe",ct);File.Delete(zip);
        }
        log("Запускаю локальный сервер",-1);await Local.Ready(ct);
        if(!await Local.Installed(ct))await Local.Pull(log,ct);
        log("Проверка ответа Qwen",-1);
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct)){
            timeout.CancelAfter(TimeSpan.FromMinutes(4));
            await Local.Answer("Скільки буде два плюс два?",true,"",s=>{},timeout.Token);
        }
        ct.ThrowIfCancellationRequested();WriteProgram(App);
        Shortcut(Environment.GetFolderPath(Environment.SpecialFolder.Programs));
        Shortcut(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        log("Готово. Модели проверены, ярлыки созданы.",100);
    }
}
sealed class Wizard:Form {
    readonly Label status;readonly ProgressBar progress=new ProgressBar();readonly Button button;
    CancellationTokenSource active;bool done;
    internal Wizard(){
        Design.Init(this,"Установка · Устный помощник",580,340);
        Design.Label(this,"Устный помощник",25,18,505,43,19,true);
        Design.Label(this,"Windows 11 x64   ·   Установка для текущего пользователя",27,66,532,27,10,true).ForeColor=Design.Teal;
        Design.Label(this,"Установщик проверит зависимости и загрузит недостающее.\nWhisper small, Ollama и Qwen 3 займут несколько гигабайт.\nЕсли понадобится Visual C++, Windows запросит подтверждение.",27,101,526,78);
        status=Design.Label(this,"На время установки подключитесь к интернету.",27,182,526,49);
        progress.SetBounds(27,240,525,10);Controls.Add(progress);
        button=Design.Button(this,"Установить",362,273,190,42,Run,true);
        Design.Button(this,"Папка установки",26,273,186,42,()=>{Directory.CreateDirectory(Files.Home);Process.Start("explorer.exe","\""+Files.Home+"\"");});
        FormClosing+=(o,e)=>{if(active!=null){e.Cancel=true;active.Cancel();status.Text="Останавливаю загрузку…";}};
    }
    async void Run(){
        if(done){Process.Start(Install.App);Close();return;}
        if(active!=null){active.Cancel();return;}
        active=new CancellationTokenSource();var ct=active.Token;button.Text="Отменить";
        try{
            await Task.Run(()=>Install.Run((s,n)=>{if(!ct.IsCancellationRequested)BeginInvoke((Action)(()=>{
                status.Text=s;progress.Style=n<0?ProgressBarStyle.Marquee:ProgressBarStyle.Continuous;
                progress.Value=Math.Max(0,Math.Min(n,100));
            }));},ct));
            done=true;button.Text="Открыть";
        }catch(Exception ex){
            progress.Style=ProgressBarStyle.Continuous;
            string reason=ct.IsCancellationRequested?"Установка остановлена. Можно продолжить позже.":ex.GetBaseException().Message;
            status.Text=reason;button.Text="Повторить";
            if(!ct.IsCancellationRequested)MessageBox.Show(this,reason,"Установка не завершена",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }finally{active.Dispose();active=null;}
    }
    [STAThread] static int Main(string[] args){
        if(args.Length==1&&args[0]=="--verify"){
            using(var r=Assembly.GetExecutingAssembly().GetManifestResourceStream("OralHelper.exe")){
                byte[] bytes=new byte[r.Length];r.Read(bytes,0,bytes.Length);
                return Assembly.ReflectionOnlyLoad(bytes).GetName().Name=="OralHelper"?0:1;
            }
        }
        using(var guard=new Mutex(true,@"Local\OralHelper.Setup",out bool created)){
            if(!created)return 1;Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new Wizard());
        }
        return 0;
    }
}
}
