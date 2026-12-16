import SwiftUI
import AppKit
import ScreenCaptureKit

func now() -> Double { ProcessInfo.processInfo.systemUptime }
func languageOf(_ text:String) -> String {
    let t = " " + text.lowercased() + " "
    if t.range(of:"[іїєґ]|\\b(як|що|чому|чим|назви|де|хто|яка|який|таке|скільки|коли|це|питання)\\b",options:.regularExpression) != nil {return "uk"}
    if t.range(of:"[ыэъё]|\\b(как|что|чем|почему|какой|кто|назови|вопрос|сколько|такое)\\b",options:.regularExpression) != nil {return "ru"}
    return ""
}
@MainActor final class State: ObservableObject {
    @Published var input = ""
    @Published var phrase = ""
    @Published var answer = ""
    @Published var hint = "Введите вопрос или начните слушать."
    @Published var phase = "Готов к работе"
    @Published var speaking = false
    @Published var waiting = false
    @Published var active = false
    @Published var meter = 0.0
    @Published var warming = false
    @Published var shortcut = true
    @Published var latency = ""
    @Published var fontSize = UserDefaults.standard.object(forKey:"size") as? Double ?? 23.0 {
        didSet { UserDefaults.standard.set(fontSize,forKey:"size") }
    }
    @Published var names = UserDefaults.standard.string(forKey:"names") ?? "Михайло, Михайле, Миша, Міша, Дідик, Дидик" {
        didSet { UserDefaults.standard.set(names,forKey:"names") }
    }
    @Published var course = (UserDefaults.standard.object(forKey:"ukCourse") as? Bool) ?? true {
        didSet {UserDefaults.standard.set(course,forKey:"ukCourse")}
    }
    @Published var answerSource=""
    @Published var automatic=true
    @Published var permission=false
    @Published var issue=""
    @Published var sources:[Source]=[]
    @Published var choosing=false
    @Published var opening=false
    @Published var speechLanguage="auto"
    @Published var sourceName=""
    var captureID=UUID()
    var sourceID="us.zoom.xos"
    var stream:SCStream?
    var tap:AudioTap?
    var pending=0
    var history=Conversation()
    var delayed:Task<Void,Never>?
    var manualPending=false
    let recognizer=Recognizer()
    let local = Local()
    var generation:Task<Void,Never>?
    var warmup:Task<Void,Never>?
    var showPanel: ()->Void = {}
    var hidePanel: ()->Void = {}
    var startTime:Double?
    var firstVisible = false
    var lastManual = ""
    var status:String { waiting ? (answer.isEmpty ? "Готовлю ответ" : "Пишу ответ") : phase }
    func warm() {
        guard !warming else {return}
        warming = true
        warmup = Task {
            defer {warming = false}
            do {try await local.call(nil) {_ in}} catch {if !Task.isCancelled && !waiting {hint = error.localizedDescription}}
        }
    }
    func manual() {
        let q = input.trimmingCharacters(in:.whitespacesAndNewlines)
        guard !q.isEmpty else {return}
        lastManual = q
        ask(q)
    }
    func ask(_ q:String, end:Double? = nil, lang:String = "") {
        generation?.cancel()
        showPanel()
        answer = ""; latency = ""; firstVisible = false; startTime = end
        answerSource=""
        let language = course ? "uk" : (languageOf(q).isEmpty ? lang : languageOf(q))
        if q.range(of:"(?i)нерозбір|неразбор|не розчу|не расслыш|\\[.*?\\]|…|\\.{3}|\\?\\?") != nil {
            hint = language == "uk" ? "Не розібрав ключове слово. Повторіть його, будь ласка." : "Не разобрал ключевое слово. Повторите его, пожалуйста."
            waiting = false; return
        }
        let match=course ? Course.lookup(q,audio:end != nil) : nil
        if let prepared=match?.direct {
            answerSource="Конспект"
            waiting=false; answer=prepared
            return
        }
        let facts=match?.context ?? ""
        answerSource=facts.isEmpty ? "Qwen" : "Конспект + Qwen"
        waiting = true; hint = "Готовлю ответ…"
        generation = Task {
            do {
                let rule = language == "uk" ? "Відповідай тільки українською мовою." : (language == "ru" ? "Ответь по-русски." : "")
                try await local.call(q,language:rule,course:course,context:facts) { part in
                    if !Task.isCancelled {answer += part}
                }
                guard !Task.isCancelled else {return}
                if answer.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty {hint = "Пустой ответ. Попробуйте ещё раз."}
            } catch {
                guard !Task.isCancelled else {return}
                answer = ""; hint = error.localizedDescription
            }
            waiting = false
        }
    }
    func displayed() {
        guard !firstVisible, !answer.isEmpty, (!waiting || answer.contains(" ")), let startTime else {return}
        firstVisible = true
        let elapsed = now()-startTime
        DispatchQueue.main.async {self.latency = String(format:"%.2f с",elapsed)}
    }
    func shutdown() { stop(); generation?.cancel();warmup?.cancel();local.shutdown() }
}
