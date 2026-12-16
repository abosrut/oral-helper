import Foundation

struct LocalError: LocalizedError {
    let message: String
    init(_ text: String) { message = text }
    var errorDescription: String? { message }
}
final class Direct: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) { completionHandler(nil) }
}
@MainActor final class Local {
    let address = URL(string: "http://127.0.0.1:11434/api/")!
    private var server: Process?
    private let session: URLSession = {
        let config = URLSessionConfiguration.ephemeral
        config.urlCache = nil
        config.httpCookieStorage = nil
        config.connectionProxyDictionary = [:]
        config.timeoutIntervalForRequest = 80
        return URLSession(configuration: config, delegate: Direct(), delegateQueue: nil)
    }()
    func available() async -> Bool {
        var request = URLRequest(url: address.appendingPathComponent("version"))
        request.timeoutInterval = 0.75
        guard let (_, response) = try? await session.data(for: request) else { return false }
        return (response as? HTTPURLResponse)?.statusCode == 200
    }
    func connect() async throws {
        if await available() { return }
        try Task.checkCancellation()
        if server?.isRunning != true {
            let choices = ["/opt/homebrew/bin/ollama","/usr/local/bin/ollama","/Applications/Ollama.app/Contents/Resources/ollama"]
            guard let file = choices.first(where: {FileManager.default.isExecutableFile(atPath: $0)}) else {
                throw LocalError("Не найден Ollama. Проверьте установку.")
            }
            let child = Process()
            child.executableURL = URL(fileURLWithPath:file)
            child.arguments = ["serve"]
            var env = ProcessInfo.processInfo.environment
            env["OLLAMA_HOST"] = "127.0.0.1:11434"
            env["OLLAMA_NO_CLOUD"] = "1"
            env["OLLAMA_DEBUG"] = "0"
            child.environment = env
            child.standardOutput = FileHandle.nullDevice
            child.standardError = FileHandle.nullDevice
            child.standardInput = FileHandle.nullDevice
            try child.run()
            server = child
        }
        for _ in 0..<80 {
            try await Task.sleep(nanoseconds: 250_000_000)
            if await available() { return }
        }
        throw LocalError("Ollama не запустился. Повторите попытку.")
    }
    func call(_ question:String?, language:String = "", course:Bool = false, context:String = "", token: (String)->Void) async throws {
        try await connect()
        var request = URLRequest(url:address.appendingPathComponent("generate"))
        request.httpMethod = "POST"
        request.setValue("application/json", forHTTPHeaderField:"Content-Type")
        let q = question?.lowercased() ?? ""
        let list = q.range(of:"перечис|переліч|назв[іи]|назов|навед|привед|пункт|ознаки|признаки|етапи|этапы|причини|причины|види |виды |які |какие |складові|список|кілька|несколько",options:.regularExpression) != nil
        var instruction = language.contains("україн") ?
            "Відповідай лише українською як студент на усному опитуванні. " + (list ? "Дай весь потрібний перелік, максимально стисло, через кому." : "Дай ОДНЕ просте речення до 20 слів. Без вступу, прикладів та пояснень.") + " Якщо термін неясний, попроси його повторити. /no_think" :
            "Ответь на языке вопроса как студент на устном опросе. " + (list ? "Назови все запрошенные пункты кратко через запятую." : "Дай ОДНО простое предложение, до 20 слов. Без вступления, примеров и пояснений.") + " Если термин неясен, попроси повторить его. /no_think"
        if course {
            instruction = """
            Ти відповідаєш на усному заліку з предмета «Захист України». Відповідай виключно українською, навіть на російське запитання. Відразу дай суть, далі поясни її конкретною деталлю, відмінністю чи прикладом. Два короткі природні речення, до 45 слів, без вступу, заголовків і міркувань. Якщо просять перелік, назви всі пункти без скорочень. Не вигадуй дат, номерів статей, імен або юридичних наслідків. Якщо бракує даних, скажи, що саме треба уточнити. Не давай практичних інструкцій щодо зброї або охорони об’єктів.
            """
            if !context.isEmpty {instruction += "\nСпирайся на ці факти й відповідай лише на запитання.\n"+context}
        }
        let clean = q.isEmpty ? "" : question!.replacingOccurrences(of:"<|",with:"").replacingOccurrences(of:"/think",with:"")
        let lead = course ? "Відповідь українською:" : language.contains("україн") ? "Коротка відповідь:" : "Краткий ответ:"
        let prompt = question == nil ? "" : "<|im_start|>system\n\(instruction)<|im_end|>\n<|im_start|>user\n\(clean) /no_think<|im_end|>\n<|im_start|>assistant\n<think>\n\n</think>\n\n\(lead)"
        let body:[String:Any] = ["model":"qwen3:4b","prompt":prompt,"raw":true,"think":false,"stream":true,"keep_alive":"30m","options":["temperature":0.1,"num_ctx":3072,"num_predict":list ? 320 : (course ? 260 : 150),"repeat_penalty":1.08,"stop":["<|im_end|>","<|im_start|>","<think>","</think>"]]]
        request.httpBody = try JSONSerialization.data(withJSONObject:body)
        let (bytes,response) = try await session.bytes(for:request)
        guard let http = response as? HTTPURLResponse, http.statusCode == 200 else {
            throw LocalError("Проверьте наличие qwen3:4b в Ollama и повторите.")
        }
        var done = false, output = ""
        for try await line in bytes.lines {
            try Task.checkCancellation()
            guard let obj = try JSONSerialization.jsonObject(with:Data(line.utf8)) as? [String:Any] else {continue}
            if obj["error"] != nil {throw LocalError("Ошибка локальной модели. Попробуйте ещё раз.")}
            if let part = obj["response"] as? String, !part.isEmpty {
                let part = output.isEmpty ? part.trimmingCharacters(in:.whitespacesAndNewlines) : part
                output += part
                if course && !list {
                    let regex=try NSRegularExpression(pattern:#"(?<!\d)[.?!](?=\s|$)"#)
                    let matches=regex.matches(in:output,range:NSRange(output.startIndex...,in:output))
                    if matches.count>=2, let r=Range(matches[1].range,in:output) {
                        token(String(output[..<r.upperBound].dropFirst(output.count-part.count)))
                        return
                    }
                }
                if !course && !list, let stop = output.range(of:#"[!?](?=\s|$)|(?<!\d)\.(?=\s|$)|\n"#,options:.regularExpression),output[..<stop.lowerBound].count > 5 {
                    let n = output.count-part.count
                    let end = String(output[..<stop.upperBound])
                    token(String(end.dropFirst(n)))
                    return
                }
                token(part)
            }
            if obj["done"] as? Bool == true { done = true; break }
        }
        if !done { throw LocalError("Ollama прервал ответ. Повторите вопрос.") }
    }
    func shutdown() { if let server,server.isRunning { server.terminate() } }
}
