import Foundation
func now()->Double {ProcessInfo.processInfo.systemUptime}
struct Heard {
    var text:String
    var lang:String
    var confidence:Float
    var end:Double
    var split:Bool
}
@main struct Run {
    static func main(){
        let names="Михайло, Михайле, Миша, Міша, Дідик, Дидик"
        let question="Чим вільні коливання відрізняються від вимушених?"
        func h(_ s:String,_ offset:Double)->Heard{Heard(text:s,lang:"uk",confidence:0.8,end:now()+offset,split:false)}
        for n in names.components(separatedBy:", ")+["Софія","Софії","Софіє","София","андрій","Валерія"] {
            var c=Conversation()
            precondition(c.receive(h(n+", питання до тебе",0),names:names)==nil)
            let r=c.receive(h(question,4),names:names)
            precondition((r != nil)==names.contains(n))
            precondition(c.recent(now()+6)?.text==question)
            c.consume()
            precondition(c.receive(h(question,10),names:names)==nil)
            print(n,r != nil ? "1 ответ" : "пропуск")
        }
        var c=Conversation()
        _=c.receive(h("Михайле, питання до тебе",0),names:names)
        _=c.receive(h("Софіє, питання до тебе",3),names:names)
        precondition(c.receive(h(question,7),names:names)==nil)
        _=c.receive(h("Миша, вопрос к тебе",10),names:names)
        precondition(c.receive(h(question,39),names:names)==nil)
        precondition(c.receive(h("Дидик, что такое инерция?",43),names:names)?.text == "что такое инерция?")
        precondition(c.recent(now()+165)==nil)
        print("смена адресата, таймер, прямой вопрос, срок хранения: OK")
    }
}
