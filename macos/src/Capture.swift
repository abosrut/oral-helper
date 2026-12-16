import AppKit
import ScreenCaptureKit
import SwiftUI

struct Source:Identifiable {let id:String;let title:String}
extension State {
    func start() {
        warm()
        sources=NSWorkspace.shared.runningApplications.compactMap { app -> Source? in
            guard app.activationPolicy == .regular,let id=app.bundleIdentifier,id != Bundle.main.bundleIdentifier,let title=app.localizedName else{return nil}
            return Source(id:id,title:title)
        }.sorted { $0.title.localizedCaseInsensitiveCompare($1.title) == .orderedAscending }
        var ids=Set<String>()
        sources=sources.filter{ids.insert($0.id).inserted}
        sources.removeAll{$0.id=="us.zoom.xos"}
        sources.insert(Source(id:"us.zoom.xos",title:"Zoom"),at:0)
        choosing=true
        permission=false;issue=""
        Task { _ = await recognizer.load() }
    }
    func select(_ id:String) {
        sourceID=id
        let name=sources.first{$0.id==id}?.title ?? "Приложение"
        choosing=false;permission=false;issue=""
        opening=true;phase="Подключаю "+name
        let key=UUID();captureID=key
        Task {
            defer {if captureID==key {opening=false}}
            do {
                if id=="us.zoom.xos",NSRunningApplication.runningApplications(withBundleIdentifier:id).isEmpty,
                   let url=NSWorkspace.shared.urlForApplication(withBundleIdentifier:id) {
                    let cfg=NSWorkspace.OpenConfiguration();cfg.activates=false
                    _ = try await NSWorkspace.shared.openApplication(at:url,configuration:cfg)
                    try await Task.sleep(nanoseconds:1_500_000_000)
                }
                guard key==captureID else{return}
                let content=try await SCShareableContent.excludingDesktopWindows(false,onScreenWindowsOnly:false)
                let selected=content.applications.filter{$0.bundleIdentifier==id || (id=="us.zoom.xos" && $0.bundleIdentifier.hasPrefix("us.zoom."))}
                guard let display=content.displays.first,!selected.isEmpty else {throw LocalError("Откройте "+name+" и повторите выбор источника.")}
                guard await recognizer.load() else {throw LocalError("Не удалось открыть Whisper small. Проверьте целостность приложения.")}
                guard key==captureID else{return}
                let filter=SCContentFilter(display:display,including:selected,exceptingWindows:[])
                let cfg=SCStreamConfiguration()
                cfg.capturesAudio=true;cfg.excludesCurrentProcessAudio=true
                cfg.sampleRate=16000;cfg.channelCount=1
                cfg.width=4;cfg.height=4;cfg.minimumFrameInterval=CMTime(value:1,timescale:1)
                cfg.showsCursor=false;cfg.captureMicrophone=false
                let tap=AudioTap()
                tap.level = { [weak self] volume,sound in
                    DispatchQueue.main.async {
                        guard let self,self.captureID==key else{return}
                        self.meter=volume;self.speaking=sound;self.updatePhase()
                    }
                }
                tap.stopped = { [weak self] msg in
                    DispatchQueue.main.async {
                        guard let self,self.captureID==key else{return}
                        self.stop();self.issue="Захват прерван. "+msg
                    }
                }
                tap.segment = { [weak self] pcm,end,split in
                    DispatchQueue.main.async {
                        guard let self,self.captureID==key else{return}
                        self.pending+=1;self.updatePhase()
                        self.recognizer.transcribe(pcm,end:end,split:split,language:self.speechLanguage) { [weak self] h in
                            DispatchQueue.main.async {
                                guard let self,self.captureID==key else{return}
                                self.pending-=1;self.receive(h)
                            }
                        }
                    }
                }
                let stream=SCStream(filter:filter,configuration:cfg,delegate:tap)
                try stream.addStreamOutput(tap,type:.audio,sampleHandlerQueue:tap.queue)
                try await stream.startCapture()
                guard key==captureID else {try? await stream.stopCapture();return}
                self.tap=tap;self.stream=stream;tap.run()
                sourceName=name;active=true;updatePhase()
                hint="Жду обращения или ⌥⌘J"
                showPanel()
            } catch {
                guard key==captureID else{return}
                phase="Нет подключения"
                if error is LocalError {issue=error.localizedDescription}
                else if !CGPreflightScreenCaptureAccess() || (error as NSError).code == -3801 {permission=true}
                else {issue=error.localizedDescription}
            }
        }
    }
    func stop() {
        captureID=UUID();active=false;opening=false;choosing=false;pending=0
        tap?.close();tap=nil
        if let old=stream { Task {try? await old.stopCapture()} }
        stream=nil;meter=0;phase="Готов к работе";speaking=false
        phrase="";history=Conversation();manualPending=false
        delayed?.cancel();generation?.cancel();waiting=false;answer="";latency=""
        hint="Введите вопрос или начните слушать.";hidePanel()
    }
    func updatePhase() {
        guard active else{return}
        let next = pending>0 ? "Распознаю речь" : (speaking ? "Слышу речь" : (history.addressed ? "Жду вопрос" : "Слушаю · "+sourceName))
        if phase != next {phase=next}
    }
    func receive(_ h:Heard) {
        defer { updatePhase() }
        guard !h.text.isEmpty,h.confidence>=0.32 else {
            if history.addressed || manualPending {unclear(h.lang)}
            manualPending=false;return
        }
        phrase=h.text
        let auto=history.receive(h,names:names)
        if manualPending && pending==0 { manualPending=false;respondRecent();return }
        if auto != nil && automatic {scheduleResponse()}
        else if history.addressed && history.candidate==nil {
            if !waiting {answer="";hint="Обращение услышано. Жду вопрос…";latency=""}
        }
    }
    func scheduleResponse() {
        delayed?.cancel()
        delayed=Task {
            try? await Task.sleep(nanoseconds:300_000_000)
            while !Task.isCancelled && (speaking || pending>0) {try? await Task.sleep(nanoseconds:100_000_000)}
            guard !Task.isCancelled,active,automatic,let q=history.candidate else{return}
            history.consume();showAnswer(q)
        }
    }
    func unclear(_ language:String) {
        generation?.cancel();waiting=false;answer=""
        hint=(course || language=="uk") ? "Не розібрав ключове слово. Повторіть, будь ласка." : "Не разобрал ключевое слово. Повторите, пожалуйста."
        showPanel()
    }
    func showAnswer(_ h:Heard) {
        if h.confidence<0.47 {unclear(h.lang);return}
        ask(h.text,end:h.end,lang:h.lang)
    }
    func respondRecent() {
        delayed?.cancel()
        if let h=history.recent(now()) {history.consume();showAnswer(h)}
        else if !active && !lastManual.isEmpty {ask(lastManual)}
        else {showPanel();hint="Пока нет недавнего вопроса.";answer=""}
    }
    func last() {
        if active && (speaking || pending>0 || meter>0.01) {
            manualPending=true;tap?.flush()
            Task {try? await Task.sleep(nanoseconds:800_000_000);if manualPending && pending==0 {manualPending=false;respondRecent()}}
        } else if active {
            manualPending=true;tap?.flush()
            Task {try? await Task.sleep(nanoseconds:100_000_000);if manualPending && pending==0 {manualPending=false;respondRecent()}}
        } else {respondRecent()}
    }
}
