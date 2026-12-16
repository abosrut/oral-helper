import SwiftUI
import AppKit
let jade = Color(red:0.08,green:0.51,blue:0.46)
struct Level: View {
    var value:Double
    var body:some View {
        HStack(spacing:3) { ForEach(0..<14,id:\.self) { i in
            Capsule().fill(Double(i) < value*14 ? Color.mint : Color.secondary.opacity(0.23)).frame(width:4,height:14)
        }}.accessibilityLabel("Уровень звука").accessibilityValue("\(Int(value*100)) %")
    }
}
struct Home:View {
    @ObservedObject var s:State
    var body:some View {
        VStack(alignment:.leading,spacing:18) {
            HStack(spacing:12) {
                Image(systemName:"waveform").font(.system(size:25,weight:.semibold)).frame(width:48,height:48).background(jade.gradient,in:RoundedRectangle(cornerRadius:14)).foregroundStyle(.white)
                VStack(alignment:.leading,spacing:4) {
                    Text("Устный помощник").font(.system(size:22,weight:.bold))
                    Text(s.warming ? "Прогреваю Qwen…" : "Локально на Mac  ·  Whisper small + Qwen 3").foregroundStyle(.secondary)
                }
                Spacer()
                Button("Панель",systemImage:"rectangle.on.rectangle") { s.showPanel() }.controlSize(.large)
            }
            HStack(spacing:10) {
                Image(systemName:"book.closed.fill").foregroundStyle(jade)
                Text("Захист України").font(.headline)
                Text(s.course ? "Відповіді українською" : "Обычный режим").foregroundStyle(.secondary).font(.callout)
                Spacer()
                Toggle("Захист України",isOn:$s.course).labelsHidden().toggleStyle(.switch).controlSize(.small)
            }
            VStack(alignment:.leading,spacing:13) {
                HStack {
                    Label(s.status,systemImage:s.active ? "waveform" : "headphones").font(.headline)
                    Spacer()
                    Level(value:s.meter)
                    Button(s.active || s.opening ? "Стоп" : "Начать"){ if s.active || s.opening {s.stop()} else {s.start()} }.buttonStyle(.borderedProminent).controlSize(.large)
                }
                if s.choosing {
                    HStack {
                        Text("Источник звука")
                        Spacer()
                        Button("Zoom"){s.select("us.zoom.xos")}.buttonStyle(.borderedProminent)
                        Menu("Другое приложение") {
                            ForEach(s.sources.dropFirst()){ src in Button(src.title){s.select(src.id)} }
                        }.fixedSize()
                    }
                }
                if s.permission {
                    Text("В Системных настройках откройте «Конфиденциальность и безопасность» → «Запись экрана и системного звука» и включите «Устный помощник».").fixedSize(horizontal:false,vertical:true)
                    HStack {
                        Button("Открыть настройки"){ NSWorkspace.shared.open(URL(string:"x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture")!) }
                        Button("Проверить снова"){s.select(s.sourceID)}
                    }
                }
                if !s.issue.isEmpty {Text(s.issue).foregroundStyle(.orange).fixedSize(horizontal:false,vertical:true)}
                HStack {
                    Toggle("Автоответ по имени",isOn:$s.automatic).toggleStyle(.switch).controlSize(.small)
                    Spacer()
                    Picker("Речь",selection:$s.speechLanguage) {
                        Text("Авто").tag("auto");Text("Українська").tag("uk");Text("Русский").tag("ru")
                    }.frame(width:165)
                }
                Divider()
                Text("Последняя реплика").foregroundStyle(.secondary).font(.subheadline)
                Text(s.phrase.isEmpty ? "Здесь появится распознанная речь" : s.phrase).foregroundStyle(s.phrase.isEmpty ? .secondary : .primary).font(.system(size:15)).frame(maxWidth:.infinity,minHeight:38,alignment:.topLeading).lineLimit(3)
                HStack {
                    Button("Ответить на последний вопрос"){ s.last() }
                    Text(s.shortcut ? "⌥ ⌘ J" : "Клавиши заняты").font(.system(.body,design:.rounded,weight:.medium)).foregroundStyle(.secondary)
                    Spacer()
                    Text(s.latency).monospacedDigit().foregroundStyle(.secondary)
                }
            }.padding(17).background(.background,in:RoundedRectangle(cornerRadius:16))
            VStack(alignment:.leading,spacing:9) {
                Text("Вопрос вручную").font(.headline)
                HStack {
                    TextField(s.course ? "Що таке військова присяга?" : "Например, что такое инерция?",text:$s.input).textFieldStyle(.roundedBorder).controlSize(.large).onSubmit {s.manual()}
                    Button("Ответить") {s.manual()}.controlSize(.large).buttonStyle(.borderedProminent).disabled(s.input.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty)
                }
            }
            if !s.answer.isEmpty {
                ScrollView {
                    Text(s.answer).font(.system(size:14)).fixedSize(horizontal:false,vertical:true).frame(maxWidth:.infinity,alignment:.leading).textSelection(.enabled)
                }.frame(height:60).accessibilityLabel(s.answerSource)
            }
            Divider()
            VStack(alignment:.leading,spacing:9) {
                Text("Мои имена и фамилии через запятую").font(.headline)
                TextField("Варианты обращения",text:$s.names).textFieldStyle(.roundedBorder).controlSize(.large)
                HStack {
                    Label("Шрифт панели",systemImage:"textformat.size")
                    Slider(value:$s.fontSize,in:17...36,step:1)
                    Text("\(Int(s.fontSize)) пт").monospacedDigit().frame(width:46)
                }
            }
            Label("Звук и реплики остаются в оперативной памяти.",systemImage:"lock").font(.callout).foregroundStyle(.secondary)
        }.padding(24).frame(width:570).tint(jade)
    }
}
final class Paint:NSView {
    var callback:(()->Void)?
    override func draw(_ dirtyRect:NSRect) {super.draw(dirtyRect);callback?()}
}
struct Painted:NSViewRepresentable {
    let s: State
    func makeNSView(context:Context)->Paint {let v = Paint();v.callback = {[weak s] in s?.displayed()};return v}
    func updateNSView(_ view:Paint,context:Context){view.needsDisplay = true}
}
struct Card:View {
    @ObservedObject var s:State
    var body:some View {
        VStack(alignment:.leading,spacing:12) {
            HStack(spacing:10) {
                Image(systemName:"waveform").foregroundStyle(.mint)
                Text(s.status).font(.system(size:14,weight:.semibold))
                Level(value:s.meter)
                Spacer()
                if !s.answer.isEmpty {Text(s.answerSource).font(.caption).foregroundStyle(.mint)}
                Text(s.latency).font(.caption).monospacedDigit().foregroundStyle(.secondary)
                Image(systemName:"line.3.horizontal").foregroundStyle(.secondary)
                Button {s.hidePanel()} label:{Image(systemName:"xmark.circle.fill").font(.system(size:18))}.buttonStyle(.plain).accessibilityLabel("Скрыть панель")
            }
            if !s.phrase.isEmpty {Text(s.phrase).font(.system(size:14)).foregroundStyle(.secondary).lineLimit(2)}
            ScrollViewReader { proxy in
                ScrollView {
                    Text(s.answer.isEmpty ? s.hint : s.answer).id("begin").font(.system(size:s.fontSize,weight:.medium)).lineSpacing(4).frame(maxWidth:.infinity,alignment:.leading).fixedSize(horizontal:false,vertical:true).background { if !s.answer.isEmpty { Painted(s:s).id(s.firstVisible ? "done" : s.answer) } }
                    Color.clear.frame(height:1).id("end")
                }.onChange(of:s.answer) {_,_ in proxy.scrollTo("begin",anchor:.top)}
            }
        }.padding(19).frame(width:570,height:280,alignment:.topLeading)
        .background(Color(red:0.074,green:0.135,blue:0.16).opacity(0.97),in:RoundedRectangle(cornerRadius:21))
        .overlay(RoundedRectangle(cornerRadius:21).strokeBorder(.white.opacity(0.15)))
        .environment(\.colorScheme,.dark)
    }
}
