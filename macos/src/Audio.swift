import Foundation
import ScreenCaptureKit
import CoreMedia
import AVFoundation
import AppKit

struct Heard {
    var text:String
    var lang:String
    var confidence:Float
    var end:Double
    var split:Bool
}
final class Recognizer: @unchecked Sendable {
    private let queue=DispatchQueue(label:"speech.decode",qos:.userInitiated)
    private var ctx:UnsafeMutableRawPointer?
    deinit {speech_free(ctx)}
    func load() async -> Bool {
        await withCheckedContinuation { continuation in
            queue.async { [self] in
                if ctx == nil,let model=Bundle.main.path(forResource:"ggml-small",ofType:"bin"),let path=Bundle.main.privateFrameworksPath {
                    ctx = speech_create(model,path)
                }
                continuation.resume(returning:ctx != nil)
            }
        }
    }
    func transcribe(_ pcm:[Float], end:Double, split:Bool, language:String, completion:@escaping(Heard)->Void) {
        queue.async { [self] in
            func decode(_ lang:String)->Heard {
                var bytes=[CChar](repeating:0,count:8192), confidence:Float=0
                let code=speech_text(ctx,pcm,Int32(pcm.count),lang,&bytes,8192,&confidence)
                let text=String(cString:bytes).trimmingCharacters(in:.whitespacesAndNewlines)
                return Heard(text: text,lang:code==1 ? "uk" : (code==2 ? "ru" : lang),confidence:confidence,end:end,split:split)
            }
            var result = decode(language == "auto" ? "uk" : language)
            if language == "auto" {
                let rus=decode("ru")
                if rus.confidence > result.confidence + 0.025 || result.text.isEmpty {result=rus}
            }
            completion(result)
        }
    }
}
final class AudioTap:NSObject,SCStreamOutput,SCStreamDelegate {
    let queue=DispatchQueue(label:"speech.capture",qos:.userInitiated)
    var level:((Double,Bool)->Void)?
    var segment:(([Float],Double,Bool)->Void)?
    var stopped:((String)->Void)?
    private var samples=[Float](), pre=[Float]()
    private var lastVoice=0.0, lastMeter=0.0, voiced=0
    private var timer:DispatchSourceTimer?
    private var closed=false
    func run() {
        let t=DispatchSource.makeTimerSource(queue:queue)
        t.schedule(deadline:.now(),repeating:.milliseconds(40))
        t.setEventHandler { [weak self] in
            guard let self,!self.closed else{return}
            if !self.samples.isEmpty && now()-self.lastVoice > 0.48 {self.finish(false)}
            if now()-self.lastMeter > 0.16 { self.level?(0,false);self.lastMeter=now() }
        }
        timer=t;t.resume()
    }
    func close(){queue.async {self.closed=true;self.timer?.cancel();self.samples=[];self.pre=[]}}
    func flush(){queue.async {if !self.samples.isEmpty { self.finish(false) }}}
    private func finish(_ split:Bool) {
        if voiced >= 2100 {
            if samples.count<18400 {samples += [Float](repeating:0,count:18400-samples.count)}
            segment?(samples,lastVoice,split)
        }
        pre=split ? Array(samples.suffix(2400)) : []
        samples=[];voiced=0
    }
    func stream(_ stream:SCStream,didStopWithError error:Error) {stopped?(error.localizedDescription)}
    func stream(_ stream:SCStream,didOutputSampleBuffer buffer:CMSampleBuffer,of type:SCStreamOutputType) {
        guard !closed,type == .audio,buffer.isValid,let fmt=buffer.formatDescription?.audioStreamBasicDescription,fmt.mFormatFlags & kAudioFormatFlagIsFloat != 0 else{return}
        let rate=fmt.mSampleRate
        var chunk=[Float]()
        try? buffer.withAudioBufferList { buffers,_ in
            guard let buf=buffers.first,let raw=buf.mData else {return}
            let input=raw.assumingMemoryBound(to:Float.self)
            let channels=max(1,Int(buf.mNumberChannels))
            let n=Int(buf.mDataByteSize)/4/channels
            let step=rate/16000
            guard step>0 else{return}
            for i in 0..<Int(Double(n)/step) {
                let start=Int(Double(i)*step)
                let stop=min(n,max(start+1,Int(Double(i+1)*step)))
                var sum:Float=0
                for j in start..<stop {sum += input[j*channels]}
                chunk.append(sum/Float(stop-start))
            }
        }
        guard !chunk.isEmpty else{return}
        let volume=sqrt(Double(chunk.reduce(Float(0)) {$0+$1*$1})/Double(chunk.count))
        let time=now()
        let voice=volume>0.004
        if voice {
            if samples.isEmpty {samples=pre;pre=[]}
            lastVoice=time
            voiced += chunk.count
        }
        if voice || !samples.isEmpty {
            samples.append(contentsOf:chunk)
            if samples.count>=224000 {finish(true)}
        } else {
            pre.append(contentsOf:chunk)
            if pre.count>4000 {pre.removeFirst(pre.count-4000)}
        }
        if time-lastMeter>=0.065 {
            level?(min(1,max(0,(20*log10(max(volume,0.00001))+58)/52)),voice || time-lastVoice<0.2)
            lastMeter=time
        }
    }
}
