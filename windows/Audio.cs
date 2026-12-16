using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
namespace Oral {
// Windows SDK mmdeviceapi.h, audioclient.h, audioclientactivationparams.h.
// Do not substitute the device-wide loopback stream on failure.
[ComImport,Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IOperation { [PreserveSig] int GetActivateResult(out int hr,[MarshalAs(UnmanagedType.IUnknown)]out object result); }
[ComVisible(true),Guid("41D949AB-9862-444A-80F6-C261334DA5EB"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ICompletion { [PreserveSig] int ActivateCompleted(IOperation op); }
[ComVisible(true),Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IAgile {}
[ComVisible(true),ClassInterface(ClassInterfaceType.None)]
public sealed class Activation:ICompletion,IAgile {
    internal readonly TaskCompletionSource<object> Ready=new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
    public int ActivateCompleted(IOperation op){
        try{int hr;object result;Marshal.ThrowExceptionForHR(op.GetActivateResult(out hr,out result));Marshal.ThrowExceptionForHR(hr);Ready.TrySetResult(result);}
        catch(Exception e){Ready.TrySetException(e);}return 0;
    }
}
[StructLayout(LayoutKind.Sequential,Pack=2)]
internal struct Wave {public ushort tag,channels;public uint rate,avg;public ushort align,bits,extra;}
[StructLayout(LayoutKind.Explicit,Size=24)]
internal struct Variant{[FieldOffset(0)]public ushort type;[FieldOffset(8)]public uint length;[FieldOffset(16)]public IntPtr blob;}
[ComImport,Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IClient {
    void Initialize(int mode,uint flags,long duration,long period,ref Wave wave,IntPtr session);
    void GetBufferSize(out uint frames);void GetStreamLatency(out long time);
    void GetCurrentPadding(out uint frames);void IsFormatSupported();void GetMixFormat();void GetDevicePeriod();
    void Start();void Stop();void Reset();void SetEventHandle(IntPtr h);
    void GetService(ref Guid id,[MarshalAs(UnmanagedType.IUnknown)]out object service);
}
[ComImport,Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ICapture {
    [PreserveSig] int GetBuffer(out IntPtr ptr,out uint frames,out uint flags,IntPtr device,IntPtr clock);
    void ReleaseBuffer(uint frames);void GetNextPacketSize(out uint frames);
}
internal class Segmenter {
    readonly List<short> audio=new List<short>();readonly Queue<short> pre=new Queue<short>();
    int voiced;long end,lastMeter;
    public bool Pending {get{return audio.Count!=0;}}
    public Action<short[],long,bool> Clip;
    public Action<int,bool> Level;
    public static long Now {get{return Stopwatch.GetTimestamp()*1000L/Stopwatch.Frequency;}}
    public void Feed(short[] data,long now){
        double sum=0;foreach(short x in data)sum+=(double)x*x;
        double rms=Math.Sqrt(sum/Math.Max(1,data.Length))/32768;
        if(rms>0.004){if(!Pending){audio.AddRange(pre);pre.Clear();}voiced+=data.Length;end=now;}
        if(voiced>0){audio.AddRange(data);if(audio.Count>=224000)Finish(true);}
        else foreach(short x in data){pre.Enqueue(x);if(pre.Count>4000)pre.Dequeue();}
        if(now-lastMeter>=75){lastMeter=now;Level?.Invoke((int)Math.Max(0,Math.Min(100,(20*Math.Log10(rms+1e-7)+58)*1.9)),Pending);}
        Tick(now);
    }
    public void Tick(long now){
        if(Pending&&now-end>=480)Finish(false);
        if(now-lastMeter>160){lastMeter=now;Level?.Invoke(0,Pending);}
    }
    void Finish(bool split){
        if(voiced>=2100){
            var pcm=new short[Math.Max(18400,audio.Count)];audio.CopyTo(pcm);
            Clip?.Invoke(pcm,end,split);
        }
        audio.Clear();voiced=0;
    }
}
internal static class Audio {
    [DllImport("Mmdevapi.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int ActivateAudioInterfaceAsync(string path,ref Guid id,ref Variant parameters,
        [MarshalAs(UnmanagedType.Interface)]ICompletion handler,out IOperation operation);
    public static void Capture(int pid,Segmenter vad,Action started,CancellationToken ct){
        var cb=new Activation();IOperation operation=null;
        var param=new Variant{type=65,length=12,blob=Marshal.AllocHGlobal(12)};
        IClient client=null;ICapture audio=null;
        using(var pulse=new AutoResetEvent(false))
        using(var target=Process.GetProcessById(pid)){
            bool running=false;
            try{
                Marshal.Copy(new int[]{1,pid,0},0,param.blob,3);
                Guid id=typeof(IClient).GUID;
                Marshal.ThrowExceptionForHR(ActivateAudioInterfaceAsync(@"VAD\Process_Loopback",ref id,ref param,cb,out operation));
                if(!cb.Ready.Task.Wait(12000,ct))throw new TimeoutException("Windows не подключила звук процесса.");
                client=(IClient)cb.Ready.Task.GetAwaiter().GetResult();
                var format=new Wave{tag=1,channels=1,rate=16000,avg=32000,align=2,bits=16};
                client.Initialize(0,0x80060000U,0,0,ref format,IntPtr.Zero);
                Guid captureId=typeof(ICapture).GUID;object service;
                client.GetService(ref captureId,out service);audio=(ICapture)service;
                client.SetEventHandle(pulse.SafeWaitHandle.DangerousGetHandle());client.Start();running=true;started();
                WaitHandle[] waits={ct.WaitHandle,pulse};
                while(!ct.IsCancellationRequested){
                    int signaled=WaitHandle.WaitAny(waits,60);
                    if(signaled==0)break;
                    if(target.HasExited)throw new IOException("Источник закрылся. Выберите приложение заново.");
                    uint size;audio.GetNextPacketSize(out size);
                    while(size>0&&!ct.IsCancellationRequested) {
                        uint frames,flags;IntPtr data;
                        int hr=audio.GetBuffer(out data,out frames,out flags,IntPtr.Zero,IntPtr.Zero);
                        if(hr==0x8890001)break;
                        Marshal.ThrowExceptionForHR(hr);
                        short[] pcm=new short[frames];
                        try{if((flags&2)==0&&data!=IntPtr.Zero)Marshal.Copy(data,pcm,0,pcm.Length);}
                        finally{audio.ReleaseBuffer(frames);}
                        vad.Feed(pcm,Segmenter.Now);audio.GetNextPacketSize(out size);
                    }
                    vad.Tick(Segmenter.Now);
                }
            }finally{
                if(running)try{client.Stop();}catch(COMException){}
                if(audio!=null)Marshal.ReleaseComObject(audio);
                if(client!=null)Marshal.ReleaseComObject(client);
                if(operation!=null)Marshal.ReleaseComObject(operation);
                Marshal.FreeHGlobal(param.blob);GC.KeepAlive(cb);
            }
        }
    }
    internal static byte[] Wav(short[] samples){
        using(var b=new MemoryStream())using(var w=new BinaryWriter(b)){
            w.Write(Encoding.ASCII.GetBytes("RIFF"));w.Write(36+samples.Length*2);w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16);w.Write((short)1);w.Write((short)1);w.Write(16000);w.Write(32000);w.Write((short)2);w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data"));w.Write(samples.Length*2);
            byte[] bytes=new byte[samples.Length*2];Buffer.BlockCopy(samples,0,bytes,0,bytes.Length);w.Write(bytes);return b.ToArray();
        }
    }
    internal static async Task<string> Recognize(short[] pcm,string lang,CancellationToken ct){
        if(lang!="uk" && lang!="ru" && lang!="auto")throw new ArgumentException("Язык");
        // -of memory keeps the segment callback on stdout. No output-file option is set.
        var info=new ProcessStartInfo(Files.At("whisper","whisper-cli.exe"),"-m ggml-small.bin -l "+lang+" -f - -of memory -np -nt -nf -bs 1 -bo 1 -t 4"){
            WorkingDirectory=Files.Home,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
        using(var p=Process.Start(info))using(var timer=CancellationTokenSource.CreateLinkedTokenSource(ct)){
            timer.CancelAfter(TimeSpan.FromSeconds(90));
            using(timer.Token.Register(()=>{try{if(!p.HasExited)p.Kill();}catch{}})){
                var output=p.StandardOutput.ReadToEndAsync();var errors=p.StandardError.ReadToEndAsync();
                var bytes=Wav(pcm);await p.StandardInput.BaseStream.WriteAsync(bytes,0,bytes.Length,ct).ConfigureAwait(false);p.StandardInput.Close();
                string text=(await output.ConfigureAwait(false)).Trim();string err=await errors.ConfigureAwait(false);
                p.WaitForExit();ct.ThrowIfCancellationRequested();
                if(p.ExitCode!=0||err.Contains("error:"))throw new IOException("Whisper не смог распознать речь. Проверьте установку и язык.");
                return text;
            }
        }
    }
}
}
