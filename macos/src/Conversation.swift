import Foundation
struct Conversation {
    var history:[Heard] = []
    var armedUntil=0.0
    var partial=""
    var lastQuestion:Heard?
    var addressed:Bool {armedUntil>now()}
    var candidate:Heard?
    static func words(_ t:String)->[String] {
        t.lowercased().split(whereSeparator:{!$0.isLetter && !$0.isNumber}).map(String.init)
    }
    static let openers=Set("що як чим яка який які яке скільки чому навіщо де коли хто чого звідки куди чи назви назвіть наведи наведіть поясни поясніть порівняй розкажи розкажіть дай дайте визнач сформулюй охарактеризуй переліч перелічіть перерахуйте визначте скажи скажіть что как чем какая какой какие какое сколько почему зачем где когда кто чего откуда куда назови назовите приведи приведите объясни объясните сравни расскажи расскажите определи сформулируй перечисли перечислите скажите бывает можно відрізняються отличается розкрийте розкрий охарактеризуйте обґрунтуйте обґрунтуй розшифруй розшифруйте расшифруй расшифруйте перечислите опишіть опиши наведіть давайте".split(separator:" ").map(String.init))
    static let others=Set("софія софії софие софіє софию софію софия соня соню софья софье софью анна ганна анно ганно олена олено елена марія маріє мария маша андрій андрію андрей іван іване иван олександр олександре александр максим максиме дмитро дмитре владислав владиславе наталя наталю петро петре".split(separator:" ").map(String.init))
    mutating func receive(_ heard:Heard,names:String) -> Heard? {
        let time=heard.end
        history.removeAll{time-$0.end>100}
        history.append(heard)
        history=Array(history.suffix(20))
        var h=heard
        if !partial.isEmpty {h.text=partial+" "+h.text;partial=""}
        if heard.split {partial=String(h.text.suffix(1300));return nil}
        let words=Self.words(h.text)
        guard !words.isEmpty else{return nil}
        let aliases=Set(Self.words(names))
        let first=words[0]
        let hasName=words.prefix(5).contains(where:aliases.contains) || words.last.map(aliases.contains) == true
        let opener=words.firstIndex(where:Self.openers.contains)
        let lead=words.prefix(4).joined(separator:" ")
        let other = !hasName && (words.prefix(4).contains(where:Self.others.contains) ||
            (!Self.openers.contains(first) && (lead.contains("питання до ") || lead.contains("вопрос к ") || (h.text.contains(",") && opener == 1 && !["так","отже","тепер","итак","теперь","тоді","тогда","ну"].contains(first)))))
        if other { armedUntil=0;candidate=nil }
        if hasName {armedUntil=time+26;candidate=nil}
        let addressOnly=(opener == nil && (hasName || other) && ((!h.text.contains("?") && words.count<4) || words.contains("питання") || words.contains("вопрос") || words.contains("тебе")))
        if addressOnly {lastQuestion=nil;return nil}
        let question = (opener != nil && words.count>=2) || h.text.contains("?") || (time<armedUntil && words.count>=3 && !lead.contains("питання до тебе") && !lead.contains("вопрос к тебе"))
        guard question || candidate != nil else{return nil}
        if let prev=candidate, time-prev.end<16 && !other && !hasName {
            h.text=prev.text+" "+h.text
            h.confidence=min(h.confidence,prev.confidence)
        } else if let i=opener,i>0,i<7,(hasName || other || lead.contains("питання") || lead.contains("вопрос")),
                  let range=h.text.range(of:"\\b"+words[i]+"\\b",options:[.caseInsensitive,.regularExpression]) {
            h.text=String(h.text[range.lowerBound...])
        }
        lastQuestion=h
        if !other && time<=armedUntil {
            candidate=h
            return h
        }
        return nil
    }
    mutating func consume() {armedUntil=0;candidate=nil}
    func recent(_ time:Double)->Heard? {
        if var h=lastQuestion,time-h.end<95 {
            let extra=history.filter {$0.end>h.end && $0.end-h.end<6}
            if let tail=extra.last {h.text += " "+extra.map(\.text).joined(separator:" ");h.end=tail.end}
            return h
        }
        guard var last=history.last,time-last.end<95 else{return nil}
        var parts=[last.text],cursor=last.end
        for item in history.dropLast().reversed().prefix(3) {
            if cursor-item.end>6 || item.text.contains("?") {break}
            parts.insert(item.text,at:0);cursor=item.end
        }
        last.text=parts.joined(separator:" ")
        return last
    }
}
