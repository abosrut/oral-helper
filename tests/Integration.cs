using System;
using System.IO;
using System.Linq;
using System.Threading;
using Oral;
internal static class Integration {
    static int Main(string[] args){
        try {
            Console.OutputEncoding=new System.Text.UTF8Encoding(false);
            Files.Home=Path.GetFullPath(args[0]);var ct=CancellationToken.None;
            if(args.Length>1 && args[1]=="--recognize"){
                using(var b=new MemoryStream()){
                    Console.OpenStandardInput().CopyTo(b);var bytes=b.ToArray();
                    if(bytes.Length<32000)throw new Exception("No spoken input");
                    var pcm=new short[bytes.Length/2];Buffer.BlockCopy(bytes,0,pcm,0,bytes.Length);
                    var q=Audio.Recognize(pcm,"uk",ct).GetAwaiter().GetResult();
                    Console.WriteLine("Recognized: "+q);
                    var answer=Study.Book.Lookup(q,true,out string ctx);
                    if(answer==null||!answer.Contains("Гімн"))throw new Exception("Unexpected recognition result");
                    Console.WriteLine("Study note matched.");
                }
            }else if(args.Length>1 && args[1]=="--ollama"){
                if(!Local.Alive().GetAwaiter().GetResult())throw new Exception("No active Ollama server");
                if(!Local.Installed(ct).GetAwaiter().GetResult())throw new Exception("No Qwen");
                string q="Чим відрізняється військова присяга від Бойового Прапора?";
                Study.Book.Lookup(q,false,out string context);
                string result="";int chunks=0;
                Local.Answer(q,true,context,s=>{result=s;chunks++;},ct).GetAwaiter().GetResult();
                Console.WriteLine("Chunks: "+chunks+" · "+result);
                return chunks>=2 && result.Length>15 && result.Contains("і") ? 0:1;
            }else {
                string archive=Path.GetFullPath(args[1]);
                if(Install.Sha(archive)!=Install.WhisperHash)throw new Exception("SHA mismatch");
                Directory.CreateDirectory(Files.Home);
                Install.Extract(archive,Files.At("whisper"),"whisper-cli.exe",ct);
                Install.WriteProgram(Files.At("OralHelper.exe"));
                if(Install.Sha(Files.At("OralHelper.exe"))!=Install.Sha("dist/OralHelper.exe"))throw new Exception("payload mismatch");
                Console.WriteLine("Archive and embedded Windows payload OK.");
            }
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
