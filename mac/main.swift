import Cocoa
import SystemConfiguration
import UserNotifications
import Darwin
import CoreWLAN
import CoreLocation

// MARK: - Utilidades

let pastaDados: URL = {
    let base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
    return base.appendingPathComponent("Netscope", isDirectory: true)
}()

func lerLinhas(_ nome: String) -> [String] {
    guard let s = try? String(contentsOf: pastaDados.appendingPathComponent(nome), encoding: .utf8) else { return [] }
    return s.split(separator: "\n").map(String.init)
}

enum Arquivos {
    static var ultimaFalha = ""
}

func gravarLinhas(_ nome: String, _ linhas: [String]) {
    do {
        try FileManager.default.createDirectory(at: pastaDados, withIntermediateDirectories: true)
        try linhas.joined(separator: "\n").write(to: pastaDados.appendingPathComponent(nome), atomically: true, encoding: .utf8)
    } catch {
        let texto = nome + ": " + error.localizedDescription
        DispatchQueue.main.async { Arquivos.ultimaFalha = texto }
    }
}

// Executa um programa do sistema e devolve o texto de saída. Não usar na thread principal.
func executar(_ caminho: String, _ argumentos: [String]) -> String {
    let p = Process()
    p.executableURL = URL(fileURLWithPath: caminho)
    p.arguments = argumentos
    var ambiente = ProcessInfo.processInfo.environment
    ambiente["LC_ALL"] = "C"
    p.environment = ambiente
    let saida = Pipe()
    p.standardOutput = saida
    p.standardError = FileHandle.nullDevice
    do { try p.run() } catch { return "" }
    let dados = saida.fileHandleForReading.readDataToEndOfFile()
    p.waitUntilExit()
    return String(decoding: dados, as: UTF8.self)
}

func formatarTamanho(_ b: Double) -> String {
    if b >= 1_073_741_824 { return String(format: "%.2f GB", b / 1_073_741_824) }
    if b >= 1_048_576 { return String(format: "%.1f MB", b / 1_048_576) }
    if b >= 1024 { return String(format: "%.0f KB", b / 1024) }
    return String(format: "%.0f B", b)
}

func formatarVelocidade(_ bytes: Double, _ emBytes: Bool) -> String {
    if emBytes { return formatarTamanho(bytes) + "/s" }
    let bits = bytes * 8
    if bits >= 1e9 { return String(format: "%.2f Gbps", bits / 1e9) }
    if bits >= 1e6 { return String(format: "%.1f Mbps", bits / 1e6) }
    return String(format: "%.0f kbps", bits / 1e3)
}

func formatarMs(_ v: Double?) -> String {
    guard let v = v else { return "--" }
    return String(format: "%.0f ms", v)
}

func formatarData(_ d: Date, _ formato: String) -> String {
    let f = DateFormatter()
    f.locale = Locale(identifier: "en_US_POSIX")
    f.dateFormat = formato
    return f.string(from: d)
}

// MARK: - Conexão e contadores

struct Conexao {
    var interface = ""
    var nome = "Sem conexão"
    var tipo = "--"
    var ip = "--"
    var mascara = ""
    var roteador = ""
    var dns = "--"
    var mac = "--"

    static func atual(_ preferido: String = "auto") -> Conexao {
        var c = Conexao()
        guard let global = SCDynamicStoreCopyValue(nil, "State:/Network/Global/IPv4" as CFString) as? [String: Any],
              let padrao = global["PrimaryInterface"] as? String else { return c }
        var principal = padrao
        if preferido != "auto" && preferido != padrao && Conexao.temIPv4(preferido) { principal = preferido }
        c.interface = principal
        c.nome = principal
        c.tipo = "Outra (VPN, celular etc.)"
        if principal == padrao { c.roteador = global["Router"] as? String ?? "" }
        else if let v = SCDynamicStoreCopyValue(nil, "State:/Network/Interface/\(principal)/IPv4" as CFString) as? [String: Any] {
            c.roteador = v["Router"] as? String ?? ""
        }
        if let d = SCDynamicStoreCopyValue(nil, "State:/Network/Global/DNS" as CFString) as? [String: Any],
           let servidores = d["ServerAddresses"] as? [String], !servidores.isEmpty {
            c.dns = servidores.prefix(2).joined(separator: ", ")
        }
        if let todas = SCNetworkInterfaceCopyAll() as? [SCNetworkInterface] {
            for i in todas {
                guard let bsd = SCNetworkInterfaceGetBSDName(i) as String?, bsd == principal else { continue }
                if let n = SCNetworkInterfaceGetLocalizedDisplayName(i) as String? { c.nome = n }
                if let t = SCNetworkInterfaceGetInterfaceType(i) as String? {
                    if t == (kSCNetworkInterfaceTypeIEEE80211 as String) { c.tipo = "Wi-Fi" }
                    else if t == (kSCNetworkInterfaceTypeEthernet as String) { c.tipo = "Cabo (Ethernet)" }
                }
                if let m = SCNetworkInterfaceGetHardwareAddressString(i) as String? { c.mac = m.uppercased() }
            }
        }
        var lista: UnsafeMutablePointer<ifaddrs>?
        if getifaddrs(&lista) == 0 {
            var p = lista
            while let atual = p {
                let a = atual.pointee
                if String(cString: a.ifa_name) == principal, let end = a.ifa_addr, end.pointee.sa_family == UInt8(AF_INET) {
                    c.ip = textoIP(end)
                    if let m = a.ifa_netmask { c.mascara = textoIP(m) }
                    break
                }
                p = a.ifa_next
            }
            freeifaddrs(lista)
        }
        return c
    }

    static func temIPv4(_ nome: String) -> Bool {
        var achou = false
        var lista: UnsafeMutablePointer<ifaddrs>?
        if getifaddrs(&lista) == 0 {
            var p = lista
            while let atual = p {
                let a = atual.pointee
                if String(cString: a.ifa_name) == nome, (Int32(a.ifa_flags) & IFF_UP) != 0, let end = a.ifa_addr, end.pointee.sa_family == UInt8(AF_INET) { achou = true; break }
                p = a.ifa_next
            }
            freeifaddrs(lista)
        }
        return achou
    }

    static func textoIP(_ p: UnsafeMutablePointer<sockaddr>) -> String {
        var endereco = p.withMemoryRebound(to: sockaddr_in.self, capacity: 1) { $0.pointee.sin_addr }
        var texto = [CChar](repeating: 0, count: Int(INET_ADDRSTRLEN))
        inet_ntop(AF_INET, &endereco, &texto, socklen_t(INET_ADDRSTRLEN))
        return String(cString: texto)
    }
}

// Contadores de 64 bits da interface.
func contadores(_ interface: String) -> (recebido: UInt64, enviado: UInt64)? {
    let indice = if_nametoindex(interface)
    if indice == 0 { return nil }
    var mib: [Int32] = [CTL_NET, PF_ROUTE, 0, 0, NET_RT_IFLIST2, Int32(indice)]
    var tamanho = 0
    if sysctl(&mib, 6, nil, &tamanho, nil, 0) != 0 || tamanho == 0 { return nil }
    var dados = [UInt8](repeating: 0, count: tamanho)
    if sysctl(&mib, 6, &dados, &tamanho, nil, 0) != 0 { return nil }
    return dados.withUnsafeBytes { bruto -> (recebido: UInt64, enviado: UInt64)? in
        var posicao = 0
        while posicao + MemoryLayout<if_msghdr>.size <= tamanho {
            let cabecalho = bruto.loadUnaligned(fromByteOffset: posicao, as: if_msghdr.self)
            if cabecalho.ifm_msglen == 0 { break }
            if Int32(cabecalho.ifm_type) == RTM_IFINFO2 && posicao + MemoryLayout<if_msghdr2>.size <= tamanho {
                let m = bruto.loadUnaligned(fromByteOffset: posicao, as: if_msghdr2.self)
                if UInt32(m.ifm_index) == indice { return (m.ifm_data.ifi_ibytes, m.ifm_data.ifi_obytes) }
            }
            posicao += Int(cabecalho.ifm_msglen)
        }
        return nil
    }
}

// MARK: - Provedor

struct Provedor {
    var nome = "Consultando..."
    var asn = ""
    var ip = "--"
    var local = "--"

    static func consultar(_ pronto: @escaping (Provedor) -> Void) {
        baixarJSON("https://ipinfo.io/json") { j in
            if let j = j, let org = j["org"] as? String, !org.isEmpty {
                var p = Provedor()
                let partes = org.split(separator: " ", maxSplits: 1).map(String.init)
                if partes.count == 2 && partes[0].hasPrefix("AS") { p.asn = partes[0]; p.nome = partes[1] }
                else { p.nome = org }
                p.ip = j["ip"] as? String ?? "--"
                p.local = lugar(j)
                pronto(p)
                return
            }
            baixarJSON("https://ipwho.is/") { j in
                var p = Provedor()
                p.nome = "Não foi possível identificar"
                if let j = j, let c = j["connection"] as? [String: Any], let isp = c["isp"] as? String {
                    p.nome = isp
                    if let n = c["asn"] as? Int { p.asn = "AS\(n)" }
                    p.ip = j["ip"] as? String ?? "--"
                    p.local = lugar(j)
                }
                pronto(p)
            }
        }
    }

    private static func lugar(_ j: [String: Any]) -> String {
        let partes = ["city", "region", "country"].compactMap { j[$0] as? String }.filter { !$0.isEmpty }
        return partes.isEmpty ? "--" : partes.joined(separator: ", ")
    }

    // O resultado volta na thread principal.
    private static func baixarJSON(_ url: String, _ pronto: @escaping ([String: Any]?) -> Void) {
        var pedido = URLRequest(url: URL(string: url)!)
        pedido.timeoutInterval = 6
        pedido.cachePolicy = .reloadIgnoringLocalCacheData
        URLSession.shared.dataTask(with: pedido) { dados, _, _ in
            var j: [String: Any]? = nil
            if let d = dados { j = (try? JSONSerialization.jsonObject(with: d)) as? [String: Any] }
            DispatchQueue.main.async { pronto(j) }
        }.resume()
    }
}

// MARK: - Qualidade

struct Serie {
    var valores: [Double?] = []
    var jaRespondeu = false

    mutating func adicionar(_ v: Double?) {
        if v != nil { jaRespondeu = true }
        valores.append(v)
        if valores.count > 60 { valores.removeFirst() }
    }
    var atual: Double? { valores.last ?? nil }
    var media: Double? {
        let v = valores.compactMap { $0 }
        return v.isEmpty ? nil : v.reduce(0, +) / Double(v.count)
    }
    // Variação média entre respostas seguidas.
    var jitter: Double? {
        var soma = 0.0
        var n = 0
        var antes: Double? = nil
        for v in valores {
            if let a = antes, let b = v { soma += abs(b - a); n += 1 }
            antes = v
        }
        return n == 0 ? nil : soma / Double(n)
    }
    var perda: Double? {
        if valores.isEmpty { return nil }
        return 100 * Double(valores.filter { $0 == nil }.count) / Double(valores.count)
    }
}

struct Queda {
    var inicio: Date
    var fim: Date?
    var origem: String
}

final class Qualidade {
    var internet = Serie()
    var local = Serie()
    var quedas: [Queda] = []
    private var falhas = 0
    private var primeiraFalha = Date()
    private var aberta: Int?
    private var ocupado = false
    private var internetJaVista = false
    private var ultima = Date()
    private var roteadorAtual = ""
    var avisar: ((String, String) -> Void)? // título e mensagem

    init() {
        for linha in lerLinhas("quedas.csv") {
            let v = linha.split(separator: ";", omittingEmptySubsequences: false).map(String.init)
            if v.count == 3, let i = Double(v[0]), let f = Double(v[1]) {
                quedas.append(Queda(inicio: Date(timeIntervalSince1970: i), fim: f > 0 ? Date(timeIntervalSince1970: f) : nil, origem: v[2]))
            }
        }
    }

    func salvar() {
        gravarLinhas("quedas.csv", quedas.map { "\($0.inicio.timeIntervalSince1970);\($0.fim?.timeIntervalSince1970 ?? 0);\($0.origem)" })
    }

    static func pingar(_ destino: String) -> Double? {
        if destino.isEmpty { return nil }
        let s = executar("/sbin/ping", ["-n", "-c", "1", "-W", "1000", "-t", "2", destino])
        guard let r = s.range(of: "time=") else { return nil }
        return Double(s[r.upperBound...].prefix { $0.isNumber || $0 == "." })
    }

    func medir(_ roteador: String) {
        if ocupado { return }
        ocupado = true
        DispatchQueue.global(qos: .utility).async {
            var respostaLocal: Double? = nil
            let grupo = DispatchGroup()
            DispatchQueue.global(qos: .utility).async(group: grupo) { respostaLocal = Qualidade.pingar(roteador) }
            let net = Qualidade.pingar("1.1.1.1")
            // Segundo destino apenas para confirmar se a internet caiu mesmo.
            let online = net != nil || Qualidade.pingar("8.8.8.8") != nil
            grupo.wait()
            let doRoteador = respostaLocal
            DispatchQueue.main.async {
                self.registrar(roteador, net, doRoteador, online)
                self.ocupado = false
            }
        }
    }

    private func registrar(_ roteador: String, _ net: Double?, _ doRoteador: Double?, _ online: Bool) {
        let agora = Date()
        if roteador != roteadorAtual { roteadorAtual = roteador; local = Serie() }
        // Depois de o Mac dormir, não conta as falhas antigas.
        if agora.timeIntervalSince(ultima) > 20 { falhas = 0 }
        ultima = agora
        internet.adicionar(net)
        local.adicionar(doRoteador)

        if online {
            internetJaVista = true
            falhas = 0
            if let i = aberta {
                quedas[i].fim = agora
                aberta = nil
                salvar()
                avisar?("A internet voltou", t("Ficou fora por cerca de ") + Qualidade.duracao(agora.timeIntervalSince(quedas[i].inicio)) + ".")
            }
            return
        }
        if falhas == 0 { primeiraFalha = agora }
        falhas += 1
        if falhas >= 3 && aberta == nil && internetJaVista {
            let origem: String
            if roteador.isEmpty { origem = "Sem rede local" }
            else if doRoteador != nil { origem = "Provedor / internet (roteador respondia)" }
            else if local.jaRespondeu { origem = "Rede local (roteador sem resposta)" }
            else { origem = "Origem não identificada" }
            if quedas.count >= 100 { quedas.removeFirst() }
            quedas.append(Queda(inicio: primeiraFalha, fim: nil, origem: origem))
            aberta = quedas.count - 1
            salvar()
            avisar?("A internet caiu", t("Provável origem: ") + t(origem))
        }
    }

    static func duracao(_ s: TimeInterval) -> String {
        let t = Int(s)
        return t < 60 ? "\(t) s" : "\(t / 60) min \(t % 60) s"
    }
}

// MARK: - Programas (nettop, sem precisar de administrador)

struct Programa {
    var nome: String
    var down = 0.0
    var up = 0.0
    var totalDown = 0.0
    var totalUp = 0.0
}

// Usado somente na fila "fila".
final class LeitorProgramas {
    let fila = DispatchQueue(label: "netscope.programas")
    private var anteriores: [String: (Int64, Int64)] = [:]
    private var totais: [String: (Double, Double)] = [:]
    private var hora: Date?

    func ler() -> [Programa] {
        let texto = executar("/usr/bin/nettop", ["-P", "-L", "1", "-x", "-J", "bytes_in,bytes_out"])
        let agora = Date()
        var tempo = hora.map { agora.timeIntervalSince($0) } ?? 0
        hora = agora
        // Depois de uma pausa longa, os bytes acumulados não viram velocidade.
        if tempo > 10 { tempo = 0; anteriores = [:] }
        var novos: [String: (Int64, Int64)] = [:]
        var lista: [String: Programa] = [:]
        for linha in texto.split(separator: "\n") {
            let campos = linha.split(separator: ",").map(String.init)
            if campos.count < 3 { continue }
            guard let entrada = Int64(campos[campos.count - 2]), let saida = Int64(campos[campos.count - 1]) else { continue }
            let processo = campos[campos.count - 3] // formato: nome.numero
            var nome = processo
            if let ponto = processo.lastIndex(of: ".") { nome = String(processo[..<ponto]) }
            novos[processo] = (entrada, saida)
            var p = lista[nome] ?? Programa(nome: nome)
            if tempo > 0, let a = anteriores[processo] {
                let d = Double(max(0, entrada - a.0))
                let u = Double(max(0, saida - a.1))
                p.down += d / tempo
                p.up += u / tempo
                let t = totais[nome] ?? (0, 0)
                totais[nome] = (t.0 + d, t.1 + u)
            }
            lista[nome] = p
        }
        anteriores = novos
        var resultado: [Programa] = []
        for var p in lista.values {
            let t = totais[p.nome] ?? (0, 0)
            p.totalDown = t.0
            p.totalUp = t.1
            resultado.append(p)
        }
        return resultado.sorted { a, b in
            let va = a.down + a.up
            let vb = b.down + b.up
            if va != vb { return va > vb }
            return a.totalDown + a.totalUp > b.totalDown + b.totalUp
        }
    }
}

// MARK: - Conexões abertas e origem de cada uma

struct Ligacao {
    var programa: String
    var ip: String
    var porta: Int
    var publica: Bool
    var quantidade = 1
}

// Falso para endereços de rede local, CGNAT, de grupo ou reservados.
func ehPublico(_ ip: String) -> Bool {
    if ip.contains(":") {
        // Somente endereços globais (2000::/3).
        guard let c = ip.first else { return false }
        return (c == "2" || c == "3") && ip.prefix(while: { $0 != ":" }).count == 4
    }
    let p = ip.split(separator: ".").compactMap { Int($0) }
    if p.count != 4 { return false }
    if p[0] == 0 || p[0] == 10 || p[0] == 127 || p[0] >= 224 { return false }
    if p[0] == 172 && p[1] >= 16 && p[1] <= 31 { return false }
    if p[0] == 192 && p[1] == 168 { return false }
    if p[0] == 169 && p[1] == 254 { return false }
    return !(p[0] == 100 && p[1] >= 64 && p[1] <= 127)
}

// Sem administrador, o lsof mostra apenas os programas do seu usuário. Não usar na thread principal.
func lerLigacoes() -> [Ligacao] {
    let saida = executar("/usr/sbin/lsof", ["+c", "0", "-nP", "-iTCP", "-sTCP:ESTABLISHED", "-F", "pcn"])
    var programa = ""
    var achadas: [String: Ligacao] = [:]
    for linha in saida.split(separator: "\n") {
        guard let marca = linha.first else { continue }
        let valor = String(linha.dropFirst())
        if marca == "c" { programa = valor.replacingOccurrences(of: "\\x20", with: " ") }
        if marca != "n" { continue }
        guard let seta = valor.range(of: "->") else { continue }
        let remoto = String(valor[seta.upperBound...])
        guard let dois = remoto.lastIndex(of: ":"), let porta = Int(remoto[remoto.index(after: dois)...]) else { continue }
        var ip = String(remoto[..<dois]).trimmingCharacters(in: CharacterSet(charactersIn: "[]"))
        if ip.hasPrefix("::ffff:") && ip.contains(".") { ip = String(ip.dropFirst(7)) }
        if ip == "::1" || ip.hasPrefix("127.") { continue }
        let chave = "\(programa)|\(ip)|\(porta)"
        if achadas[chave] != nil { achadas[chave]!.quantidade += 1 }
        else { achadas[chave] = Ligacao(programa: programa, ip: ip, porta: porta, publica: ehPublico(ip)) }
    }
    return achadas.values.sorted { a, b in
        if a.publica != b.publica { return a.publica }
        if a.programa.lowercased() != b.programa.lowercased() { return a.programa.lowercased() < b.programa.lowercased() }
        return a.ip < b.ip
    }
}

// Consulta de quem é cada IP (ipwho.is). Uma por vez; o resultado fica só na memória.
// Usada somente na thread principal.
final class Origens {
    private(set) var prontas: [String: (empresa: String, lugar: String)] = [:]
    private var ocupado = false
    private var liberado = Date.distantPast
    var aviso = ""

    func consultar(_ lista: [Ligacao]) {
        if ocupado || Date() < liberado { return }
        guard let alvo = lista.first(where: { $0.publica && prontas[$0.ip] == nil })?.ip,
              let url = URL(string: "https://ipwho.is/" + alvo) else { return }
        ocupado = true
        var pedido = URLRequest(url: url)
        pedido.timeoutInterval = 6
        URLSession.shared.dataTask(with: pedido) { dados, resposta, _ in
            let codigo = (resposta as? HTTPURLResponse)?.statusCode ?? 0
            var j: [String: Any]? = nil
            if let d = dados, codigo == 200 { j = (try? JSONSerialization.jsonObject(with: d)) as? [String: Any] }
            DispatchQueue.main.async { self.guardar(alvo, j, codigo) }
        }.resume()
    }

    private func guardar(_ ip: String, _ json: [String: Any]?, _ codigo: Int) {
        ocupado = false
        liberado = Date().addingTimeInterval(1)
        if codigo == 429 {
            liberado = Date().addingTimeInterval(3600)
            aviso = "Limite diário do ipwho.is atingido."
            return
        }
        guard let j = json else {
            liberado = Date().addingTimeInterval(30)
            aviso = "Sem resposta do ipwho.is; tentando de novo."
            return
        }
        aviso = ""
        let c = j["connection"] as? [String: Any]
        var empresa = c?["org"] as? String ?? ""
        if empresa.isEmpty { empresa = c?["isp"] as? String ?? "" }
        if empresa.isEmpty { empresa = "Não identificada" }
        let lugar = ["city", "country"].compactMap { j[$0] as? String }.filter { !$0.isEmpty }.joined(separator: ", ")
        prontas[ip] = (empresa, lugar.isEmpty ? "--" : lugar)
    }
}

// MARK: - Roteador (página web e UPnP). Nenhuma senha é pedida ou guardada.

struct Porta {
    var remoto = ""
    var externa = ""
    var protocolo = ""
    var interna = ""
    var destino = ""
    var descricao = ""
    var ativa = true
}

// Não segue redirecionamentos.
final class SemRedirecionar: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse,
                    newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(nil)
    }
}

let sessaoRoteador: URLSession = {
    let c = URLSessionConfiguration.ephemeral
    c.timeoutIntervalForRequest = 4
    c.timeoutIntervalForResource = 6
    c.connectionProxyDictionary = [:]
    return URLSession(configuration: c, delegate: SemRedirecionar(), delegateQueue: nil)
}()

// Espera a resposta. Não usar na thread principal.
func pedir(_ pedido: URLRequest) -> (codigo: Int, dados: Data)? {
    let espera = DispatchSemaphore(value: 0)
    var resultado: (codigo: Int, dados: Data)?
    sessaoRoteador.dataTask(with: pedido) { dados, resposta, _ in
        if let h = resposta as? HTTPURLResponse { resultado = (h.statusCode, dados ?? Data()) }
        espera.signal()
    }.resume()
    espera.wait()
    return resultado
}

func valorXML(_ no: XMLNode, _ nome: String) -> String {
    let achados = (try? no.nodes(forXPath: ".//*[local-name()='\(nome)']")) ?? []
    return (achados.first?.stringValue ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
}

func escaparXML(_ s: String) -> String {
    s.replacingOccurrences(of: "&", with: "&amp;").replacingOccurrences(of: "<", with: "&lt;")
        .replacingOccurrences(of: ">", with: "&gt;").replacingOccurrences(of: "\"", with: "&quot;")
}

struct Roteador {
    var endereco = ""
    var painel = ""
    var tituloWeb = ""
    var modelo = ""
    var estado = ""
    var ipWan = ""
    var ligado: Int?
    var upnp = false
    var portas: [Porta] = []
    private var controle: URL?
    private var servico = ""

    // Não usar na thread principal.
    static func consultar(_ c: Conexao) -> Roteador {
        var r = Roteador()
        r.endereco = c.roteador
        if r.endereco.isEmpty { return r }
        r.verPagina()
        for local in r.procurarUPnP() where r.lerDescricao(local) { break }
        if r.upnp {
            r.lerEstado()
            r.lerPortas()
        }
        return r
    }

    private mutating func verPagina() {
        painel = "http://\(endereco)/"
        for esquema in ["http://", "https://"] {
            guard let url = URL(string: esquema + endereco + "/"), let resposta = pedir(URLRequest(url: url)) else { continue }
            painel = url.absoluteString
            let html = String(decoding: resposta.dados.prefix(262_144), as: UTF8.self)
            if let a = html.range(of: "<title>", options: .caseInsensitive),
               let b = html.range(of: "</title>", options: .caseInsensitive, range: a.upperBound..<html.endIndex) {
                tituloWeb = String(html[a.upperBound..<b.lowerBound].trimmingCharacters(in: .whitespacesAndNewlines).prefix(80))
            }
            return
        }
    }

    // Só aceita endereços que apontem para o próprio roteador.
    private func doRoteador(_ u: URL) -> Bool { u.scheme == "http" && u.host == endereco }

    private func procurarUPnP() -> [URL] {
        let s = socket(AF_INET, SOCK_DGRAM, 0)
        if s < 0 { return [] }
        defer { close(s) }
        var espera = timeval(tv_sec: 0, tv_usec: 700_000)
        setsockopt(s, SOL_SOCKET, SO_RCVTIMEO, &espera, socklen_t(MemoryLayout<timeval>.size))
        var grupo = sockaddr_in()
        grupo.sin_len = UInt8(MemoryLayout<sockaddr_in>.size)
        grupo.sin_family = sa_family_t(AF_INET)
        grupo.sin_port = UInt16(1900).bigEndian
        inet_pton(AF_INET, "239.255.255.250", &grupo.sin_addr)
        for versao in ["1", "2"] {
            let m = "M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\n"
                + "ST: urn:schemas-upnp-org:device:InternetGatewayDevice:\(versao)\r\n\r\n"
            let bytes = [UInt8](m.utf8)
            _ = withUnsafePointer(to: &grupo) { p in
                p.withMemoryRebound(to: sockaddr.self, capacity: 1) {
                    sendto(s, bytes, bytes.count, 0, $0, socklen_t(MemoryLayout<sockaddr_in>.size))
                }
            }
        }
        var achados: [URL] = []
        let limite = Date().addingTimeInterval(3)
        var buffer = [UInt8](repeating: 0, count: 4096)
        while Date() < limite {
            var origem = sockaddr_in()
            var tamanho = socklen_t(MemoryLayout<sockaddr_in>.size)
            let n = withUnsafeMutablePointer(to: &origem) { p in
                p.withMemoryRebound(to: sockaddr.self, capacity: 1) {
                    recvfrom(s, &buffer, 4096, 0, $0, &tamanho)
                }
            }
            if n <= 0 { continue }
            var enderecoOrigem = origem.sin_addr
            var texto = [CChar](repeating: 0, count: Int(INET_ADDRSTRLEN))
            inet_ntop(AF_INET, &enderecoOrigem, &texto, socklen_t(INET_ADDRSTRLEN))
            if String(cString: texto) != endereco { continue }
            let resposta = String(decoding: buffer[0..<Int(n)], as: UTF8.self)
            for linha in resposta.components(separatedBy: "\r\n") where linha.lowercased().hasPrefix("location:") {
                let valor = linha.dropFirst(9).trimmingCharacters(in: .whitespaces)
                if let u = URL(string: valor), !achados.contains(u) { achados.append(u) }
            }
        }
        return achados
    }

    private mutating func lerDescricao(_ url: URL) -> Bool {
        if !doRoteador(url) { return false }
        guard let r = pedir(URLRequest(url: url)), r.codigo == 200,
              let d = try? XMLDocument(data: r.dados, options: [.nodeLoadExternalEntitiesNever]) else { return false }
        modelo = (valorXML(d, "manufacturer") + " " + valorXML(d, "modelName")).trimmingCharacters(in: .whitespaces)
        for s in (try? d.nodes(forXPath: "//*[local-name()='service']")) ?? [] {
            let tipo = valorXML(s, "serviceType")
            if !tipo.contains(":WANIPConnection:") && !tipo.contains(":WANPPPConnection:") { continue }
            guard let c = URL(string: valorXML(s, "controlURL"), relativeTo: url)?.absoluteURL, doRoteador(c) else { continue }
            controle = c
            servico = tipo
            upnp = true
            // Alguns roteadores listam várias conexões: fica com a que está ativa.
            lerEstado()
            if estado == "Connected" { break }
        }
        return upnp
    }

    // Retorna nil se o roteador recusar.
    private func chamar(_ acao: String, _ argumentos: String) -> XMLDocument? {
        guard let url = controle else { return nil }
        let corpo = "<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" "
            + "s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body><u:\(acao) xmlns:u=\""
            + escaparXML(servico) + "\">" + argumentos + "</u:\(acao)></s:Body></s:Envelope>"
        var pedido = URLRequest(url: url)
        pedido.httpMethod = "POST"
        pedido.setValue("text/xml; charset=\"utf-8\"", forHTTPHeaderField: "Content-Type")
        pedido.setValue("\"\(servico)#\(acao)\"", forHTTPHeaderField: "SOAPAction")
        pedido.httpBody = Data(corpo.utf8)
        guard let r = pedir(pedido), r.codigo == 200 else { return nil }
        return try? XMLDocument(data: r.dados, options: [.nodeLoadExternalEntitiesNever])
    }

    private mutating func lerEstado() {
        estado = ""
        ipWan = ""
        ligado = nil
        if let d = chamar("GetStatusInfo", "") {
            estado = valorXML(d, "NewConnectionStatus")
            ligado = Int(valorXML(d, "NewUptime"))
        }
        if let d = chamar("GetExternalIPAddress", "") { ipWan = valorXML(d, "NewExternalIPAddress") }
    }

    private mutating func lerPortas() {
        for n in 0..<100 {
            guard let d = chamar("GetGenericPortMappingEntry", "<NewPortMappingIndex>\(n)</NewPortMappingIndex>") else { break }
            portas.append(Porta(remoto: valorXML(d, "NewRemoteHost"), externa: valorXML(d, "NewExternalPort"),
                                protocolo: valorXML(d, "NewProtocol"), interna: valorXML(d, "NewInternalPort"),
                                destino: valorXML(d, "NewInternalClient"), descricao: valorXML(d, "NewPortMappingDescription"),
                                ativa: valorXML(d, "NewEnabled") != "0"))
        }
    }

    func remover(_ p: Porta) -> Bool {
        chamar("DeletePortMapping",
               "<NewRemoteHost>\(escaparXML(p.remoto))</NewRemoteHost>"
               + "<NewExternalPort>\(escaparXML(p.externa))</NewExternalPort>"
               + "<NewProtocol>\(escaparXML(p.protocolo))</NewProtocol>") != nil
    }
}

// MARK: - Teste de velocidade (Cloudflare)

// Tudo roda na thread principal.
final class TesteVelocidade: NSObject, URLSessionDataDelegate {
    var rodando = false
    var fase = ""
    var down: Double?
    var up: Double?
    var latencia: Double?
    var erro = ""
    var terminou: (() -> Void)?

    private let duracao = 10.0
    private let aquecimento = 2.0
    private var sessao: URLSession?
    private var relogio: Timer?
    private var envio = false
    private var inicio = Date()
    private var contados = 0.0
    private var base: (bytes: Double, hora: Date)?
    private var ultimoErro = ""
    private var rodada = 0
    private let bloco = Data(count: 4_194_304)

    func iniciar() {
        if rodando { return }
        rodando = true
        down = nil; up = nil; latencia = nil
        erro = ""; ultimoErro = ""
        rodada += 1
        fase = "Medindo latência..."
        medirLatencia(5, rodada)
    }

    func cancelar() {
        if !rodando { return }
        rodada += 1
        encerrarMedicao()
        rodando = false
        fase = ""
    }

    private func medirLatencia(_ restantes: Int, _ minha: Int) {
        if minha != rodada { return }
        if restantes == 0 { medir(false); return }
        var pedido = URLRequest(url: URL(string: "https://speed.cloudflare.com/__down?bytes=0")!)
        pedido.cachePolicy = .reloadIgnoringLocalCacheData
        pedido.timeoutInterval = 10
        let antes = Date()
        URLSession.shared.dataTask(with: pedido) { _, _, falha in
            let ms = Date().timeIntervalSince(antes) * 1000
            DispatchQueue.main.async {
                if minha != self.rodada { return }
                if let f = falha { self.ultimoErro = f.localizedDescription }
                else { self.latencia = min(self.latencia ?? ms, ms) }
                self.medirLatencia(restantes - 1, minha)
            }
        }.resume()
    }

    private func medir(_ enviando: Bool) {
        envio = enviando
        fase = enviando ? "Testando upload..." : "Testando download..."
        contados = 0
        base = nil
        inicio = Date()
        let config = URLSessionConfiguration.ephemeral
        config.httpMaximumConnectionsPerHost = 4
        config.timeoutIntervalForRequest = 10
        let s = URLSession(configuration: config, delegate: self, delegateQueue: OperationQueue.main)
        sessao = s
        for _ in 0..<4 { novaTarefa(s) }
        let t = Timer(timeInterval: 0.1, repeats: true) { [weak self] _ in self?.verificar() }
        RunLoop.main.add(t, forMode: .common)
        relogio = t
    }

    private func novaTarefa(_ s: URLSession) {
        if envio {
            var pedido = URLRequest(url: URL(string: "https://speed.cloudflare.com/__up")!)
            pedido.httpMethod = "POST"
            pedido.setValue("application/octet-stream", forHTTPHeaderField: "Content-Type")
            s.uploadTask(with: pedido, from: bloco).resume()
        } else {
            s.dataTask(with: URL(string: "https://speed.cloudflare.com/__down?bytes=25000000")!).resume()
        }
    }

    private func verificar() {
        let passado = Date().timeIntervalSince(inicio)
        // Os primeiros segundos não contam: a conexão ainda está acelerando.
        if base == nil && passado >= aquecimento { base = (contados, Date()) }
        if passado < duracao { return }
        var resultado: Double? = nil
        if let b = base {
            let bytes = contados - b.bytes
            let t = Date().timeIntervalSince(b.hora)
            if bytes > 0 && t > 0 { resultado = bytes / t }
        }
        encerrarMedicao()
        if envio {
            up = resultado
            rodando = false
            fase = ""
            if down == nil || up == nil { erro = "O teste não foi concluído. " + ultimoErro }
            terminou?()
        } else {
            down = resultado
            medir(true)
        }
    }

    private func encerrarMedicao() {
        relogio?.invalidate()
        relogio = nil
        let s = sessao
        sessao = nil
        s?.invalidateAndCancel()
    }

    func urlSession(_ s: URLSession, dataTask: URLSessionDataTask, didReceive resposta: URLResponse,
                    completionHandler: @escaping (URLSession.ResponseDisposition) -> Void) {
        if let h = resposta as? HTTPURLResponse, h.statusCode != 200 {
            ultimoErro = "O servidor respondeu com erro \(h.statusCode)."
            completionHandler(.cancel)
        } else {
            completionHandler(.allow)
        }
    }

    func urlSession(_ s: URLSession, dataTask: URLSessionDataTask, didReceive dados: Data) {
        if s === sessao && !envio { contados += Double(dados.count) }
    }

    func urlSession(_ s: URLSession, task: URLSessionTask, didSendBodyData bytesSent: Int64,
                    totalBytesSent: Int64, totalBytesExpectedToSend: Int64) {
        if s === sessao && envio { contados += Double(bytesSent) }
    }

    func urlSession(_ s: URLSession, task: URLSessionTask, didCompleteWithError falha: Error?) {
        if s !== sessao { return }
        if let f = falha {
            ultimoErro = f.localizedDescription
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.3) {
                if s === self.sessao { self.novaTarefa(s) }
            }
        } else {
            novaTarefa(s)
        }
    }
}

// MARK: - Idioma (T), configuração, OUI e validação de entradas

let traducoes: [String: String] = [
    "   (pode estar bloqueando ping)": "   (may be blocking ping)",
    "   •   MTU: ": "   •   MTU: ",
    "   •   perda até o roteador: ": "   •   loss to router: ",
    " (mês)": " (month)",
    "(oculta ou sem permissão)": "(hidden or no permission)",
    "(oculta)": "(hidden)",
    "(sem nome)": "(no name)",
    "1ª consulta": "1st query",
    "A internet caiu": "Internet went down",
    "A internet voltou": "Internet is back",
    "Abrir painel do roteador": "Open router panel",
    "Abrir pasta de dados": "Open data folder",
    "Acessível": "Reachable",
    "Adicionar…": "Add…",
    "Ao ativar, os IPs que seu PC acessa são enviados ao serviço ipwho.is para identificar a origem.": "When enabled, the IPs your PC connects to are sent to ipwho.is to identify their origin.",
    "Apagar o histórico local de dispositivos vistos?": "Delete the local history of seen devices?",
    "Apelido do aparelho": "Device nickname",
    "Automático": "Automatic",
    "Avisos de aparelho novo": "New device alerts",
    "Avisos de queda de internet": "Internet drop alerts",
    "Baixado hoje": "Downloaded today",
    "Bytes baixados": "Bytes downloaded",
    "Bytes enviados": "Bytes sent",
    "Bytes totais": "Total bytes",
    "Cabo (Ethernet)": "Cable (Ethernet)",
    "Cache e conexão HTTPS já aberta afetam as amostras. Nenhuma configuração DNS é alterada.": "Cache and already-open HTTPS connections affect the samples. No DNS setting is changed.",
    "Canal menos congestionado em 2,4 GHz: ": "Least congested 2.4 GHz channel: ",
    "Clique em \"Comparar resolvedores\" para medir.": "Click \"Compare resolvers\" to measure.",
    "Clique numa linha para escolher outro.": "Click a row to choose another.",
    "Clique numa linha para remover. Endereços sem http usam ping e, se falhar, as portas 443 e 80.": "Click a row to remove it. Addresses without http use ping and, if that fails, ports 443 and 80.",
    "Comparar resolvedores": "Compare resolvers",
    "Conexão": "Connection",
    "Conexão ativa há": "Connected for",
    "Conexões": "Connections",
    "Configurações de rede": "Network settings",
    "Consulta example.com três vezes em cada resolvedor e mostra a mediana.": "Queries example.com three times on each resolver and shows the median.",
    "Conta apenas enquanto o Netscope está aberto e inclui o tráfego na rede local.": "Counts only while Netscope is open and includes local network traffic.",
    "DNS mais rápido agora: ": "Fastest DNS now: ",
    "Dados do Netscope": "Netscope data",
    "Dados em: ": "Data in: ",
    "Deixe vazio para apagar o apelido.": "Leave empty to delete the nickname.",
    "Descrição": "Description",
    "Descrição: ": "Description: ",
    "Destino (nome ou IP):": "Destination (name or IP):",
    "Destino inválido.": "Invalid destination.",
    "Diagnóstico da rede": "Network diagnostics",
    "Diagnóstico de rede do Netscope": "Netscope network diagnostics",
    "Download agora": "Download now",
    "Duração": "Duration",
    "Endereço": "Address",
    "Endereço (https://exemplo.com ou exemplo.com):": "Address (https://example.com or example.com):",
    "Endereço MAC": "MAC address",
    "Endereço e porta (exemplo: example.com:443):": "Address and port (example: example.com:443):",
    "Endereço inválido, repetido ou limite de 20 atingido.": "Invalid or duplicate address, or the limit of 20 was reached.",
    "Endereço local: ": "Local address: ",
    "Endereço: ": "Address: ",
    "Enviado hoje": "Sent today",
    "Esta ação exige administrador. Reabrir o Netscope como administrador agora?": "This action requires administrator rights. Reopen Netscope as administrator now?",
    "Estado do link: ": "Link state: ",
    "Este computador": "This computer",
    "Este mês (download + upload)": "This month (download + upload)",
    "Exportar diagnóstico": "Export diagnostics",
    "Falha ao salvar dados: ": "Failed to save data: ",
    "Falha de ICMP isolada não significa que a internet está indisponível. O IP público e nomes dos dispositivos foram omitidos.": "A single ICMP failure does not mean the internet is down. The public IP and device names were omitted.",
    "Falha de resolução ou timeout": "Resolution failure or timeout",
    "Fechada (recusou)": "Closed (refused)",
    "Ficou fora por cerca de ": "Was down for about ",
    "Fora do ar": "Down",
    "Foram encontrados dispositivos novos. Deseja receber avisos depois de cada busca?": "New devices were found. Do you want to be notified after each scan?",
    "Gerado (horário local): ": "Generated (local time): ",
    "HTTPS (example.com): ": "HTTPS (example.com): ",
    "HTTPS acessível": "HTTPS reachable",
    "HTTPS falhou / tempo esgotado": "HTTPS failed / timed out",
    "Histórico": "History",
    "Histórico local. A contagem ocorre apenas enquanto o Netscope está aberto.": "Local history. Counting happens only while Netscope is open.",
    "Hoje (download + upload)": "Today (download + upload)",
    "ICMP externo (1.1.1.1): ": "External ICMP (1.1.1.1): ",
    "ICMP do gateway: ": "Gateway ICMP: ",
    "IP na saída (WAN)": "Outgoing IP (WAN)",
    "IP público: ": "Public IP: ",
    "Identificar origem": "Identify origin",
    "Identificar origem das conexões": "Identify connection origins",
    "Indisponível": "Unavailable",
    "Iniciar com o sistema": "Start with the system",
    "Iniciar teste": "Start test",
    "Internet no roteador": "Internet at the router",
    "Já existe um traceroute em andamento. Cancele-o primeiro.": "A traceroute is already running. Cancel it first.",
    "Latência": "Latency",
    "Limite diário do ipwho.is atingido.": "ipwho.is daily limit reached.",
    "Limpar ARP, renovar IP e reparar exigem administrador.": "Clearing ARP, renewing IP and repairing require administrator rights.",
    "Limpar histórico": "Clear history",
    "Local aproximado": "Approximate location",
    "Local aproximado do servidor. Em serviços com CDN pode não ser onde a empresa fica. ": "Approximate server location. For CDN-backed services it may not be where the company is. ",
    "MAC privado (celular)": "Private MAC (phone)",
    "MAC privado (comum em celulares)": "Private MAC (common on phones)",
    "Mais rápido: ": "Fastest: ",
    "Mapa de rede": "Network map",
    "Mapa lógico (não representa cabos ou topologia física)": "Logical map (does not represent cables or physical topology)",
    "Mede conexões TCP. Tráfego UDP/QUIC (parte dos vídeos, jogos e chamadas) não entra aqui.": "Measures TCP connections. UDP/QUIC traffic (part of videos, games and calls) is not included.",
    "Medindo latência...": "Measuring latency...",
    "Modelo informado: ": "Reported model: ",
    "Monitor de sites": "Site monitor",
    "Monitorando o adaptador automático (★). ": "Monitoring the automatic adapter (★). ",
    "Monitorando o adaptador escolhido (★). ": "Monitoring the chosen adapter (★). ",
    "Mostra o caminho dos pacotes até um site, salto a salto.": "Shows the path packets take to a site, hop by hop.",
    "Mostra quem respondeu na sub-rede (até 254 endereços). Clique numa linha para dar um apelido.": "Shows who answered on the subnet (up to 254 addresses). Click a row to give it a nickname.",
    "Mostrar overlay": "Show overlay",
    "Máscara: ": "Mask: ",
    "Média": "Average",
    "Nenhum Wi-Fi ativo foi encontrado neste computador.": "No active Wi-Fi was found on this computer.",
    "Nenhum roteador encontrado nesta conexão.": "No router found on this connection.",
    "Nenhum site monitorado. Adicione um endereço para ser avisado quando ele sair do ar.": "No sites monitored. Add an address to be notified when it goes down.",
    "Nenhuma queda registrada.": "No drops recorded.",
    "Nenhuma rede vizinha encontrada.": "No neighboring networks found.",
    "Novo destino…": "New destination…",
    "Novo dispositivo na rede": "New device on the network",
    "Não": "No",
    "Não existe botão que aumente a velocidade contratada; isto limpa caches e ajuda a achar problemas.": "No button can raise your contracted speed; this clears caches and helps find problems.",
    "Não foi possível abrir: ": "Could not open: ",
    "Não foi possível identificar": "Could not identify",
    "Não foi possível resolver o endereço.": "Could not resolve the address.",
    "Não identificada": "Not identified",
    "Não identificado": "Not identified",
    "O IP de saída difere do IP público (pode ser VPN, CGNAT ou saída por IPv6).": "The outgoing IP differs from the public IP (could be VPN, CGNAT or IPv6 egress).",
    "O IP de saída é igual ao IP público visto na internet.": "The outgoing IP matches the public IP seen on the internet.",
    "O IP de saída é privado: há outro roteador antes deste ou o provedor usa CGNAT.": "The outgoing IP is private: there is another router before this one or the ISP uses CGNAT.",
    "O Netscope já está aberto. Procure o ícone perto do relógio.": "Netscope is already open. Look for the icon near the clock.",
    "O diagnóstico faz alguns testes de rede e leva alguns segundos. Clique em OK e aguarde.": "The diagnostic runs a few network tests and takes a few seconds. Click OK and wait.",
    "O programa ou aparelho que usa essa porta pode parar de receber conexões, ou criá-la de novo.": "The program or device using this port may stop receiving connections, or recreate it.",
    "O roteador não informou nenhuma porta aberta por UPnP.": "The router reported no ports opened via UPnP.",
    "O roteador não respondeu por UPnP (desligado ou sem suporte).": "The router did not answer via UPnP (disabled or unsupported).",
    "O roteador recusou a remoção. Use o painel dele.": "The router refused the removal. Use its panel.",
    "O teste não foi concluído.": "The test did not complete.",
    "Observação": "Note",
    "Opacidade do overlay": "Overlay opacity",
    "Origem não identificada": "Origin not identified",
    "Otimizar agora": "Optimize now",
    "Otimizar rede": "Optimize network",
    "Outra (VPN, celular etc.)": "Other (VPN, mobile, etc.)",
    "Para medir o consumo de cada programa, o Windows exige administrador.": "To measure each program's usage, Windows requires administrator rights.",
    "Período": "Period",
    "Ping (1.1.1.1)": "Ping (1.1.1.1)",
    "Ping para a internet: ": "Ping to the internet: ",
    "Porta externa": "External port",
    "Portas abertas por UPnP (clique em uma para remover)": "Ports opened via UPnP (click one to remove)",
    "Português (Brasil)": "Português (Brasil)",
    "Procurar aparelhos": "Scan devices",
    "Provedor / internet (roteador respondia)": "ISP / internet (router was responding)",
    "Provável origem": "Likely origin",
    "Provável origem: ": "Likely origin: ",
    "Página: ": "Page: ",
    "Queda começou": "Drop started",
    "Quedas recentes:": "Recent drops:",
    "Reabrir como administrador": "Reopen as administrator",
    "Rede local (roteador sem resposta)": "Local network (router not responding)",
    "Rede local / privada": "Local / private network",
    "Redes por canal (2,4 GHz)": "Networks by channel (2.4 GHz)",
    "Região aproximada do IP: ": "Approximate IP region: ",
    "Reinicie o computador para concluir.": "Restart the computer to finish.",
    "Relatório de tráfego do Netscope": "Netscope traffic report",
    "Remover do monitor: ": "Remove from monitor: ",
    "Renovar o IP derruba a conexão por alguns segundos. Continuar?": "Renewing the IP drops the connection for a few seconds. Continue?",
    "Reparar a rede reinicia o Winsock e o TCP/IP do Windows. Pode derrubar a conexão e exige reiniciar o computador. Continuar?": "Repairing the network resets Winsock and Windows TCP/IP. It may drop the connection and requires a restart. Continue?",
    "Reparar rede": "Repair network",
    "Role o mouse para ver os ": "Scroll to see the ",
    "Rádio": "Radio",
    "Se você usa Wi-Fi, o Windows pode exigir a permissão de localização para mostrar redes (Configurações > Privacidade > Localização).": "If you use Wi-Fi, Windows may require location permission to show networks (Settings > Privacy > Location).",
    "Sem conexão": "No connection",
    "Sem rede local": "No local network",
    "Sem resposta (filtrada ou host fora)": "No response (filtered or host down)",
    "Sem resposta DNS válida": "No valid DNS response",
    "Sem resposta ICMP": "No ICMP response",
    "Sem resposta do ipwho.is; tentando de novo.": "No response from ipwho.is; trying again.",
    "Site fora do ar: ": "Site down: ",
    "Site voltou: ": "Site is back: ",
    "Tempo de resposta HTTP": "HTTP response time",
    "Testa se uma porta TCP aceita conexão. Exemplo: example.com:443": "Tests whether a TCP port accepts connections. Example: example.com:443",
    "Testando download...": "Testing download...",
    "Testando upload...": "Testing upload...",
    "Testar porta…": "Test port…",
    "Teste de porta": "Port test",
    "Teste de velocidade": "Speed test",
    "Total medido": "Total measured",
    "Um dispositivo novo foi encontrado na última busca.": "A new device was found in the last scan.",
    "Unidade de velocidade": "Speed unit",
    "Upload agora": "Upload now",
    "Usa os servidores da Cloudflare por cerca de 20 s. Em conexões rápidas pode gastar centenas de MB ou mais.": "Uses Cloudflare servers for about 20 s. On fast connections it can use hundreds of MB or more.",
    "Use \"Procurar aparelhos\" para montar o mapa.": "Use \"Scan devices\" to build the map.",
    "Use o botão \"Abrir painel do roteador\" para gerenciar. A senha é digitada direto no painel.": "Use the \"Open router panel\" button to manage it. The password is typed directly in the panel.",
    "Use o formato endereço:porta, com porta de 1 a 65535.": "Use the address:port format, with a port from 1 to 65535.",
    "Velocidade do link": "Link speed",
    "Visto anteriormente (offline)": "Seen before (offline)",
    "Visão geral": "Overview",
    "Winsock reiniciado": "Winsock reset",
    "não foi possível executar ou passou do tempo": "could not run or timed out",
    "dispositivos novos foram encontrados na última busca.": "new devices were found in the last scan.",
    "redes em 5/6 GHz: ": "networks on 5/6 GHz: ",
    "sem retorno registrado": "no return recorded",
    "Últimas 60 medidas  •  verde: internet, laranja: roteador, vermelho: sem resposta  •  topo: ": "Last 60 samples  •  green: internet, orange: router, red: no response  •  top: ",
    "Últimos 30 dias  •  verde: download, azul: upload  •  topo: ": "Last 30 days  •  green: download, blue: upload  •  top: ",
    "Últimos 90 s  •  verde: download, azul: upload  •  topo: ": "Last 90 s  •  green: download, blue: upload  •  top: ",
    "Aberta": "Open",
    "Adaptador": "Adapter",
    "Ajustes": "Settings",
    "Alvo": "Target",
    "Ativa": "Active",
    "Ativo": "Active",
    "Atualizar": "Refresh",
    "Banda": "Band",
    "Canal": "Channel",
    "Cancelar": "Cancel",
    "Conectado": "Connected",
    "Consultar": "Query",
    "Desde": "Since",
    "Destino": "Destination",
    "Dia": "Day",
    "Disponibilidade": "Availability",
    "Dispositivos": "Devices",
    "Erro": "Error",
    "Escanear": "Scan",
    "Estado": "Status",
    "Fabricante": "Vendor",
    "Ferramentas": "Tools",
    "Hora": "Time",
    "Inativa": "Inactive",
    "Jitter": "Jitter",
    "Mediana": "Median",
    "Nome": "Name",
    "Novo": "New",
    "Perda": "Loss",
    "Perguntar": "Ask",
    "Programa": "Program",
    "Programas": "Programs",
    "Qualidade": "Quality",
    "Quando": "When",
    "Rede": "Network",
    "Resolvedor": "Resolver",
    "Resposta": "Response",
    "Respostas": "Responses",
    "Resultado": "Result",
    "Roteador": "Router",
    "Sair": "Quit",
    "Salto": "Hop",
    "Sim": "Yes",
    "Sinal": "Signal",
    "Sistema": "System",
    "Tempo": "Time",
    "Tipo": "Type",
    "Verificando": "Checking",
    "Interface: ": "Interface: ",
    "Gateway: ": "Gateway: ",
    "DNS configurado: ": "Configured DNS: ",
    "Dados do utilitário nettop, do próprio macOS. Totais contam enquanto esta tela está aberta.": "Data from nettop, a macOS utility. Totals count while this screen is open.",
    "Mostra só programas do seu usuário. ": "Shows only your user's programs. ",
    "Se faltar tudo, permita em Ajustes > Privacidade e Segurança > Rede Local (macOS 15+).": "If nothing shows up, allow it in Settings > Privacy & Security > Local Network (macOS 15+).",
    "Abrir configurações de rede do sistema": "Open system network settings",
    "Renovar IP (DHCP)": "Renew IP (DHCP)",
    "Limpar cache DNS e ARP": "Clear DNS and ARP caches",
    "Cache DNS limpo": "DNS cache cleared",
    "Cache ARP limpo": "ARP cache cleared",
    "IP renovado": "IP renewed",
    "Cancelado": "Cancelled",
    "O macOS vai pedir sua senha para executar este comando.": "macOS will ask for your password to run this command.",
    "Este computador não está usando Wi-Fi": "This computer is not using Wi-Fi",
    "Permissão de localização": "Location permission",
    "O macOS só informa o nome das redes Wi-Fi com a permissão de localização (Ajustes > Privacidade e Segurança > Serviços de Localização).": "macOS only reports Wi-Fi network names with location permission (Settings > Privacy & Security > Location Services).",
    "Segurança": "Security",
    "Redes vizinhas": "Neighboring networks",
    "Wi-Fi": "Wi-Fi",
    "Rede conectada": "Connected network",
    "Exportar CSV": "Export CSV",
    "Exportar HTML": "Export HTML",
    "Exportado em: ": "Exported to: ",
    "Nenhum aparelho encontrado.": "No devices found.",
    "Este mês": "This month",
    "Cancelar traceroute": "Cancel traceroute",
    "Traceroute concluído.": "Traceroute finished.",
    "Executando…": "Running…",
    "IP": "IP",
    "Online": "Online",
    "Em seguida": "Next",
    "Unidade: ": "Unit: ",
    "Idioma / Language": "Idioma / Language",
    "Avisos de aparelho novo: ": "New device alerts: ",
    "Opacidade do overlay: ": "Overlay opacity: ",
    "Pasta de dados": "Data folder",
    "Netscope 1.0": "Netscope 1.0",
    "Escolher este adaptador": "Choose this adapter",
    "Clique numa linha para escolher o adaptador monitorado.": "Click a row to choose the monitored adapter.",
    "Automático (rota padrão)": "Automatic (default route)",
    "Abrir o Netscope": "Open Netscope",
    "Testar": "Test",
    "Confirmar": "Confirm",
    "Remover": "Remove",
    "Remover da lista?": "Remove from list?",
    "Apagar": "Delete",
    "Obrigatório": "Required",
    "Offline": "Offline",
    "Aparelho": "Device",
    "Mais": "More",
    "Nenhum adaptador ativo.": "No active adapter.",
    "Velocidade": "Speed",
    "Fornecedor do adaptador": "Adapter vendor",
    "Máscara": "Mask",
    "Gateway": "Gateway",
    "DHCP": "DHCP",
    "MTU": "MTU",
    "Inativo": "Inactive"
]

// Texto original em português; em inglês quando o idioma ativo for o inglês. Sem tradução = o próprio texto.
func t(_ pt: String) -> String {
    if pt.isEmpty || !Config.ingles { return pt }
    return traducoes[pt] ?? pt
}

enum Config {
    private static let d = UserDefaults.standard
    // Cache em memória do idioma (lido uma vez, trocado por definirIdioma).
    static var ingles: Bool = {
        let v = UserDefaults.standard.string(forKey: "idioma") ?? ""
        if v == "en" { return true }
        if v.hasPrefix("pt") { return false }
        return !(Locale.preferredLanguages.first ?? "pt").hasPrefix("pt")
    }()
    static func definirIdioma(_ en: Bool) {
        ingles = en
        d.set(en ? "en" : "pt-BR", forKey: "idioma")
    }
    static func texto(_ chave: String, _ padrao: String) -> String { d.string(forKey: chave) ?? padrao }
    static func bool(_ chave: String, _ padrao: Bool) -> Bool {
        guard let v = d.object(forKey: chave) else { return padrao }
        if let b = v as? Bool { return b }
        if let s = v as? String { return s == "1" || s == "true" }
        return padrao
    }
    static func inteiro(_ chave: String, _ padrao: Int) -> Int {
        guard d.object(forKey: chave) != nil else { return padrao }
        return d.integer(forKey: chave)
    }
    static func definir(_ chave: String, _ valor: Any) { d.set(valor, forKey: chave) }
}

// Tabela de fabricantes (IEEE, via Nmap) em Contents/Resources/oui.txt: linhas "AABBCC Nome".
enum Oui {
    private static let tabela: [String: String] = {
        guard let caminho = Bundle.main.path(forResource: "oui", ofType: "txt"),
              let s = try? String(contentsOfFile: caminho, encoding: .utf8) else { return [:] }
        var m: [String: String] = [:]
        m.reserveCapacity(40000)
        for linha in s.split(separator: "\n") {
            if linha.count < 8 { continue }
            let chave = String(linha.prefix(6)).uppercased()
            m[chave] = String(linha.dropFirst(7)).trimmingCharacters(in: .whitespaces)
        }
        return m
    }()

    static func limpo(_ mac: String) -> String {
        String(mac.uppercased().filter { $0.isHexDigit })
    }
    // MAC aleatório/privado: segundo dígito hexadecimal do primeiro byte em {2,6,A,E}.
    static func privado(_ mac: String) -> Bool {
        let l = limpo(mac)
        guard l.count >= 2 else { return false }
        let c = l[l.index(after: l.startIndex)]
        return "26AE".contains(c)
    }
    static func nome(_ mac: String) -> String {
        let l = limpo(mac)
        if l.count < 6 { return "--" }
        return tabela[String(l.prefix(6))] ?? "--"
    }
}

// Validação de entradas do usuário (nada vai para shell: sempre lista de argumentos).
enum Entrada {
    static func hostValido(_ s: String) -> Bool {
        if s.isEmpty || s.count > 253 || s.hasPrefix("-") { return false }
        return s.allSatisfy { $0.isASCII && ($0.isLetter || $0.isNumber || $0 == "." || $0 == "-" || $0 == ":") }
    }
    static func portaValida(_ p: Int) -> Bool { p >= 1 && p <= 65535 }
    // Aceita "host:porta" ou "host porta".
    static func hostEPorta(_ s: String) -> (String, Int)? {
        let texto = s.trimmingCharacters(in: .whitespacesAndNewlines)
        var host = ""
        var porta = ""
        if let esp = texto.firstIndex(of: " ") {
            host = String(texto[..<esp])
            porta = String(texto[esp...]).trimmingCharacters(in: .whitespaces)
        } else if let dois = texto.lastIndex(of: ":"), texto.filter({ $0 == ":" }).count == 1 {
            host = String(texto[..<dois])
            porta = String(texto[texto.index(after: dois)...])
        } else { return nil }
        guard hostValido(host), !host.contains(":"), let n = Int(porta), portaValida(n) else { return nil }
        return (host, n)
    }
}

func limparCampo(_ s: String) -> String {
    s.replacingOccurrences(of: ";", with: " ").replacingOccurrences(of: "\n", with: " ")
        .replacingOccurrences(of: "\r", with: " ").trimmingCharacters(in: .whitespaces)
}

// MARK: - Adaptadores de rede

struct InfoAdaptador {
    var bsd = ""
    var nome = ""
    var tipo = ""
    var velocidade = "--"
    var mac = "--"
    var fabricante = "--"
    var ip = "--"
    var mascara = "--"
    var gateway = "--"
    var dns = "--"
    var dhcp = "--"
    var mtu = "--"
}

enum Adaptadores {
    static func ignorado(_ nome: String) -> Bool {
        for p in ["lo", "utun", "awdl", "llw", "gif", "stf", "ap", "bridge", "anpi", "ipsec"] where nome.hasPrefix(p) { return true }
        return false
    }

    // Nomes BSD com IPv4 e link ativo. Não usar na thread principal (chama programas).
    static func listar() -> [InfoAdaptador] {
        var ips: [String: (String, String)] = [:]
        var lista: UnsafeMutablePointer<ifaddrs>?
        if getifaddrs(&lista) == 0 {
            var p = lista
            while let atual = p {
                let a = atual.pointee
                let nome = String(cString: a.ifa_name)
                let ativo = (Int32(a.ifa_flags) & IFF_UP) != 0 && (Int32(a.ifa_flags) & IFF_LOOPBACK) == 0
                if ativo, !ignorado(nome), let end = a.ifa_addr, end.pointee.sa_family == UInt8(AF_INET) {
                    let m = a.ifa_netmask.map { Conexao.textoIP($0) } ?? "--"
                    ips[nome] = (Conexao.textoIP(end), m)
                }
                p = a.ifa_next
            }
            freeifaddrs(lista)
        }
        var nomes: [String: (String, String, String)] = [:] // nome amigável, tipo, MAC
        if let todas = SCNetworkInterfaceCopyAll() as? [SCNetworkInterface] {
            for i in todas {
                guard let bsd = SCNetworkInterfaceGetBSDName(i) as String? else { continue }
                var tipo = "Outra (VPN, celular etc.)"
                if let ti = SCNetworkInterfaceGetInterfaceType(i) as String? {
                    if ti == (kSCNetworkInterfaceTypeIEEE80211 as String) { tipo = "Wi-Fi" }
                    else if ti == (kSCNetworkInterfaceTypeEthernet as String) { tipo = "Cabo (Ethernet)" }
                }
                let n = SCNetworkInterfaceGetLocalizedDisplayName(i) as String? ?? bsd
                let m = (SCNetworkInterfaceGetHardwareAddressString(i) as String? ?? "--").uppercased()
                nomes[bsd] = (n, tipo, m)
            }
        }
        var saida: [InfoAdaptador] = []
        for bsd in ips.keys.sorted() {
            var x = InfoAdaptador()
            x.bsd = bsd
            x.ip = ips[bsd]!.0
            x.mascara = ips[bsd]!.1
            x.nome = nomes[bsd]?.0 ?? bsd
            x.tipo = nomes[bsd]?.1 ?? "Outra (VPN, celular etc.)"
            x.mac = nomes[bsd]?.2 ?? "--"
            x.fabricante = x.mac == "--" ? "--" : (Oui.privado(x.mac) ? "MAC privado (celular)" : Oui.nome(x.mac))
            if let v = SCDynamicStoreCopyValue(nil, "State:/Network/Interface/\(bsd)/IPv4" as CFString) as? [String: Any],
               let r = v["Router"] as? String { x.gateway = r }
            if let d = SCDynamicStoreCopyValue(nil, "State:/Network/Global/DNS" as CFString) as? [String: Any],
               let s = d["ServerAddresses"] as? [String], !s.isEmpty { x.dns = s.prefix(2).joined(separator: ", ") }
            let ifc = executar("/sbin/ifconfig", [bsd])
            if let r = ifc.range(of: "mtu ") { x.mtu = String(ifc[r.upperBound...].prefix { $0.isNumber }) }
            if let r = ifc.range(of: "base") {
                let antes = ifc[..<r.lowerBound]
                let digitos = String(antes.reversed().prefix { $0.isNumber }.reversed())
                if let v = Int(digitos), v > 0 { x.velocidade = v >= 1000 ? "\(v / 1000) Gbps" : "\(v) Mbps" }
            }
            let dhcp = executar("/usr/sbin/ipconfig", ["getpacket", bsd])
            x.dhcp = dhcp.contains("yiaddr") ? "Sim" : "Não"
            saida.append(x)
        }
        return saida
    }
}

// MARK: - Dispositivos com inventário por rede

struct Aparelho {
    var ordem: UInt32 = 0
    var ip = ""
    var mac = ""
    var nome = ""
    var apelido = ""
    var fabricante = "--"
    var online = true
    var novo = false
    var roteador = false
    var eu = false
    var primeira = ""
    var ultima = ""

    var chave: String {
        let m = Oui.limpo(mac)
        return m.count == 12 && m != "000000000000" ? m.lowercased() : "ip-" + ip
    }
    var rotulo: String {
        if !apelido.isEmpty { return apelido }
        if !nome.isEmpty { return nome }
        if fabricante != "--" && !fabricante.hasPrefix("MAC privado") { return fabricante }
        return ip
    }
    var observacao: String {
        if eu { return "Este computador" }
        if roteador { return "Roteador" }
        if novo { return "Novo" }
        if !online { return "Visto anteriormente (offline)" }
        return ""
    }
}

struct Varredura {
    var lista: [Aparelho] = []
    var novos = 0
    var idRede = ""
}

enum Dispositivos {
    private static let trava = NSLock()

    static func numero(_ ip: String) -> UInt32? {
        let p = ip.split(separator: ".").compactMap { UInt32($0) }
        if p.count != 4 || p.contains(where: { $0 > 255 }) { return nil }
        return (p[0] << 24) | (p[1] << 16) | (p[2] << 8) | p[3]
    }
    static func texto(_ n: UInt32) -> String { "\(n >> 24).\((n >> 16) & 255).\((n >> 8) & 255).\(n & 255)" }

    static func lerArp(_ interface: String) -> [String: String] {
        var r: [String: String] = [:]
        for linha in executar("/usr/sbin/arp", ["-an", "-i", interface]).split(separator: "\n") {
            let partes = linha.split(separator: " ").map(String.init)
            if partes.count < 4 { continue }
            let ip = partes[1].trimmingCharacters(in: CharacterSet(charactersIn: "()"))
            let octetos = partes[3].split(separator: ":").map(String.init)
            if octetos.count != 6 { continue }
            let mac = octetos.map { $0.count == 1 ? "0" + $0 : $0 }.joined(separator: ":").uppercased()
            guard let primeiro = UInt8(mac.prefix(2), radix: 16), primeiro & 1 == 0, mac != "00:00:00:00:00:00" else { continue }
            r[ip] = mac
        }
        return r
    }

    static func idRede(_ c: Conexao) -> String {
        if c.roteador.isEmpty { return "" }
        if let m = lerArp(c.interface)[c.roteador] { return Oui.limpo(m).lowercased() }
        return "ip-" + c.roteador
    }

    // No máximo 254 endereços. Não usar na thread principal.
    static func procurar(_ c: Conexao) -> Varredura {
        var v = Varredura()
        guard let meu = numero(c.ip), let mascaraReal = numero(c.mascara) else { return v }
        let mascara = mascaraReal | 0xFFFF_FF00
        let rede = meu & mascara
        let fim = rede | ~mascara
        if fim <= rede + 1 { return v }

        let s = socket(AF_INET, SOCK_DGRAM, 0)
        if s >= 0 {
            for _ in 0..<2 {
                for a in (rede + 1)..<fim where a != meu {
                    var destino = sockaddr_in()
                    destino.sin_len = UInt8(MemoryLayout<sockaddr_in>.size)
                    destino.sin_family = sa_family_t(AF_INET)
                    destino.sin_port = UInt16(9).bigEndian
                    destino.sin_addr.s_addr = a.bigEndian
                    var byte: UInt8 = 0
                    _ = withUnsafePointer(to: &destino) { p in
                        p.withMemoryRebound(to: sockaddr.self, capacity: 1) {
                            sendto(s, &byte, 1, 0, $0, socklen_t(MemoryLayout<sockaddr_in>.size))
                        }
                    }
                    usleep(2000)
                }
                sleep(1)
            }
            close(s)
        }

        var achados: [Aparelho] = []
        let arp = lerArp(c.interface)
        for (ip, mac) in arp {
            guard let n = numero(ip), n > rede, n < fim, n != meu else { continue }
            achados.append(montar(n, mac, c))
        }
        var eu = montar(meu, c.mac == "--" ? "" : c.mac, c)
        eu.eu = true
        eu.nome = Host.current().localizedName ?? ""
        achados.append(eu)
        achados.sort { $0.ordem < $1.ordem }
        nomear(&achados)
        v.idRede = idRede(c)
        mesclar(&v, achados)
        return v
    }

    private static func montar(_ n: UInt32, _ mac: String, _ c: Conexao) -> Aparelho {
        var a = Aparelho()
        a.ordem = n
        a.ip = texto(n)
        a.mac = mac
        a.roteador = a.ip == c.roteador
        if !mac.isEmpty { a.fabricante = Oui.privado(mac) ? "MAC privado (celular)" : Oui.nome(mac) }
        return a
    }

    private static func nomear(_ lista: inout [Aparelho]) {
        let travaNomes = NSLock()
        var nomes: [String: String] = [:]
        let grupo = DispatchGroup()
        for a in lista where a.nome.isEmpty {
            let ip = a.ip
            DispatchQueue.global(qos: .utility).async(group: grupo) {
                if let n = nomeDe(ip) {
                    travaNomes.lock(); nomes[ip] = n; travaNomes.unlock()
                }
            }
        }
        _ = grupo.wait(timeout: .now() + 4)
        travaNomes.lock()
        for i in lista.indices { if let n = nomes[lista[i].ip] { lista[i].nome = n } }
        travaNomes.unlock()
    }

    static func nomeDe(_ ip: String) -> String? {
        var destino = sockaddr_in()
        destino.sin_len = UInt8(MemoryLayout<sockaddr_in>.size)
        destino.sin_family = sa_family_t(AF_INET)
        if inet_pton(AF_INET, ip, &destino.sin_addr) != 1 { return nil }
        var nome = [CChar](repeating: 0, count: 1025)
        let r = withUnsafePointer(to: &destino) { p in
            p.withMemoryRebound(to: sockaddr.self, capacity: 1) {
                getnameinfo($0, socklen_t(MemoryLayout<sockaddr_in>.size), &nome, socklen_t(1025), nil, 0, NI_NAMEREQD)
            }
        }
        return r == 0 ? String(cString: nome) : nil
    }

    // ---- inventário: chave;primeira;ultima;ip;nome;apelido ----
    private static func arquivo(_ id: String) -> String {
        "dispositivos-" + id.filter { $0.isLetter || $0.isNumber || $0 == "-" } + ".csv"
    }

    private static func lerInventario(_ id: String) -> [String: Aparelho] {
        var m: [String: Aparelho] = [:]
        for l in lerLinhas(arquivo(id)) {
            let c = l.split(separator: ";", omittingEmptySubsequences: false).map(String.init)
            if c.count < 6 || c[0].isEmpty { continue }
            var a = Aparelho()
            a.primeira = c[1]; a.ultima = c[2]; a.ip = c[3]; a.nome = c[4]; a.apelido = c[5]
            a.ordem = numero(c[3]) ?? 0
            if c[0].hasPrefix("ip-") { a.mac = "" } else if c[0].count == 12 {
                a.mac = stride(from: 0, to: 12, by: 2).map { i -> String in
                    let ini = c[0].index(c[0].startIndex, offsetBy: i)
                    return String(c[0][ini..<c[0].index(ini, offsetBy: 2)])
                }.joined(separator: ":").uppercased()
                a.fabricante = Oui.privado(a.mac) ? "MAC privado (celular)" : Oui.nome(a.mac)
            }
            m[c[0]] = a
        }
        return m
    }

    private static func gravarInventario(_ id: String, _ m: [String: Aparelho]) {
        var itens = Array(m)
        if itens.count > 500 {
            itens.sort { x, y in
                if x.value.apelido.isEmpty != y.value.apelido.isEmpty { return !x.value.apelido.isEmpty }
                return x.value.ultima > y.value.ultima
            }
            itens = Array(itens.prefix(500))
        }
        gravarLinhas(arquivo(id), itens.map { k, a in
            [k, a.primeira, a.ultima, a.ip, limparCampo(a.nome), limparCampo(a.apelido)].joined(separator: ";")
        })
    }

    private static func mesclar(_ v: inout Varredura, _ achados: [Aparelho]) {
        if v.idRede.isEmpty { v.lista = achados; return }
        trava.lock()
        defer { trava.unlock() }
        var inv = lerInventario(v.idRede)
        let linhaDeBase = inv.isEmpty
        let agora = formatarData(Date(), "yyyy-MM-dd HH:mm")
        var vistos = Set<String>()
        var saida: [Aparelho] = []
        for var a in achados {
            let k = a.chave
            vistos.insert(k)
            if let antigo = inv[k] {
                a.apelido = antigo.apelido
                a.primeira = antigo.primeira
                if a.nome.isEmpty { a.nome = antigo.nome }
            } else {
                a.primeira = agora
                if !linhaDeBase && !a.eu { a.novo = true; v.novos += 1 }
            }
            a.ultima = agora
            inv[k] = a
            saida.append(a)
        }
        for (k, antigo) in inv where !vistos.contains(k) {
            var a = antigo
            a.online = false
            saida.append(a)
        }
        gravarInventario(v.idRede, inv)
        saida.sort { x, y in
            if x.online != y.online { return x.online }
            return x.ordem < y.ordem
        }
        v.lista = saida
    }

    static func definirApelido(_ id: String, _ chave: String, _ apelido: String) {
        if id.isEmpty { return }
        trava.lock()
        defer { trava.unlock() }
        var inv = lerInventario(id)
        guard var a = inv[chave] else { return }
        a.apelido = limparCampo(apelido)
        inv[chave] = a
        gravarInventario(id, inv)
    }

    static func limpar(_ id: String) {
        if id.isEmpty { return }
        trava.lock()
        try? FileManager.default.removeItem(at: pastaDados.appendingPathComponent(arquivo(id)))
        trava.unlock()
    }
}

// MARK: - DNS

struct ResultadoDns {
    var nome = ""
    var primeira: Double?
    var mediana: Double?
    var respostas = 0
    var endereco = "--"
    var erro = ""
}

enum AnalisadorDns {
    static func mediana(_ v: [Double]) -> Double? {
        if v.isEmpty { return nil }
        let s = v.sorted()
        return s.count % 2 == 1 ? s[s.count / 2] : (s[s.count / 2 - 1] + s[s.count / 2]) / 2
    }

    static func extrairEndereco(_ dados: Data) -> String? {
        guard let j = (try? JSONSerialization.jsonObject(with: dados)) as? [String: Any],
              let resp = j["Answer"] as? [[String: Any]] else { return nil }
        for r in resp where (r["type"] as? Int) == 1 {
            if let d = r["data"] as? String { return d }
        }
        return nil
    }

    // Não usar na thread principal.
    static func medir() -> [ResultadoDns] {
        var saida: [ResultadoDns] = []
        saida.append(medirUm("Sistema") { sistema() })
        saida.append(medirUm("Cloudflare") { doh("https://cloudflare-dns.com/dns-query?name=example.com&type=A", true) })
        saida.append(medirUm("Google") { doh("https://dns.google/resolve?name=example.com&type=A", false) })
        return saida
    }

    private static func medirUm(_ nome: String, _ f: () -> (Double?, String, String)) -> ResultadoDns {
        var r = ResultadoDns()
        r.nome = nome
        var tempos: [Double] = []
        for i in 0..<3 {
            let (ms, end, erro) = f()
            if i == 0 { r.primeira = ms }
            if let m = ms { tempos.append(m); r.endereco = end } else if r.erro.isEmpty { r.erro = erro }
        }
        r.respostas = tempos.count
        r.mediana = mediana(tempos)
        if r.respostas > 0 { r.erro = "" }
        return r
    }

    private static func sistema() -> (Double?, String, String) {
        let inicio = Date()
        var dicas = addrinfo()
        dicas.ai_family = AF_INET
        dicas.ai_socktype = SOCK_STREAM
        var res: UnsafeMutablePointer<addrinfo>?
        let r = getaddrinfo("example.com", nil, &dicas, &res)
        let ms = Date().timeIntervalSince(inicio) * 1000
        if r != 0 || res == nil { return (nil, "--", "Falha de resolução ou timeout") }
        var texto = "--"
        if let end = res?.pointee.ai_addr { texto = Conexao.textoIP(end) }
        freeaddrinfo(res)
        return (ms, texto, "")
    }

    private static func doh(_ url: String, _ cloudflare: Bool) -> (Double?, String, String) {
        guard let u = URL(string: url) else { return (nil, "--", "Falha de resolução ou timeout") }
        var p = URLRequest(url: u)
        p.timeoutInterval = 2.5
        p.cachePolicy = .reloadIgnoringLocalCacheData
        if cloudflare { p.setValue("application/dns-json", forHTTPHeaderField: "Accept") }
        let sem = DispatchSemaphore(value: 0)
        var dados: Data?
        let inicio = Date()
        URLSession.shared.dataTask(with: p) { d, resp, _ in
            if (resp as? HTTPURLResponse)?.statusCode == 200 { dados = d }
            sem.signal()
        }.resume()
        if sem.wait(timeout: .now() + 4) == .timedOut { return (nil, "--", "Falha de resolução ou timeout") }
        let ms = Date().timeIntervalSince(inicio) * 1000
        guard let d = dados else { return (nil, "--", "Falha de resolução ou timeout") }
        guard let ip = extrairEndereco(d) else { return (nil, "--", "Sem resposta DNS válida") }
        return (ms, ip, "")
    }
}

// MARK: - Teste de porta TCP (sem shell)

enum TestePorta {
    // 0 = aberta, 1 = recusou, 2 = sem resposta. Não usar na thread principal.
    static func conectar(_ host: String, _ porta: Int, _ limiteMs: Int32) -> Int {
        var dicas = addrinfo()
        dicas.ai_family = AF_UNSPEC
        dicas.ai_socktype = SOCK_STREAM
        var res: UnsafeMutablePointer<addrinfo>?
        if getaddrinfo(host, String(porta), &dicas, &res) != 0 || res == nil { return 2 }
        defer { freeaddrinfo(res) }
        var resultado = 2
        var p = res
        while let a = p {
            let info = a.pointee
            let s = socket(info.ai_family, info.ai_socktype, info.ai_protocol)
            if s >= 0 {
                let flags = fcntl(s, F_GETFL, 0)
                _ = fcntl(s, F_SETFL, flags | O_NONBLOCK)
                var r = connect(s, info.ai_addr, info.ai_addrlen)
                if r != 0 && errno == EINPROGRESS {
                    var pfd = pollfd(fd: s, events: Int16(POLLOUT), revents: 0)
                    let n = poll(&pfd, 1, limiteMs)
                    if n > 0 {
                        var erro: Int32 = 0
                        var tam = socklen_t(MemoryLayout<Int32>.size)
                        getsockopt(s, SOL_SOCKET, SO_ERROR, &erro, &tam)
                        r = erro == 0 ? 0 : -1
                        if erro != 0 { errno = erro }
                    }
                }
                if r == 0 { close(s); return 0 }
                if errno == ECONNREFUSED { resultado = 1 }
                close(s)
            }
            p = info.ai_next
        }
        return resultado
    }

    static func texto(_ r: Int) -> String {
        r == 0 ? "Aberta" : (r == 1 ? "Fechada (recusou)" : "Sem resposta (filtrada ou host fora)")
    }
}

// MARK: - Traceroute (usa /usr/sbin/traceroute, lê a saída em tempo real)

struct Salto {
    var n = 0
    var ip = "*"
    var nome = ""
    var ms: Double?
}

final class Rota {
    private var processo: Process?
    private var parcial = ""
    private(set) var rodando = false
    var saltos: [Salto] = []
    var mensagem = ""
    var aoMudar: (() -> Void)?
    private var geracao = 0

    func iniciar(_ destino: String) {
        guard Entrada.hostValido(destino) else { mensagem = "Destino inválido."; aoMudar?(); return }
        cancelar()
        geracao += 1
        let minha = geracao
        saltos = []
        mensagem = ""
        parcial = ""
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/sbin/traceroute")
        p.arguments = ["-n", "-q", "2", "-w", "1", "-m", "30", destino]
        let tubo = Pipe()
        p.standardOutput = tubo
        p.standardError = FileHandle.nullDevice
        tubo.fileHandleForReading.readabilityHandler = { [weak self] h in
            let d = h.availableData
            if d.isEmpty { h.readabilityHandler = nil; return }
            let texto = String(decoding: d, as: UTF8.self)
            DispatchQueue.main.async { self?.receber(texto, minha) }
        }
        p.terminationHandler = { [weak self] _ in
            DispatchQueue.main.async { self?.terminou(minha) }
        }
        do { try p.run() } catch { mensagem = "Não foi possível abrir: traceroute"; aoMudar?(); return }
        processo = p
        rodando = true
        aoMudar?()
    }

    func cancelar() {
        geracao += 1
        if let p = processo, p.isRunning { p.terminate() }
        processo = nil
        rodando = false
    }

    private func receber(_ texto: String, _ g: Int) {
        if g != geracao { return }
        parcial += texto
        while let fim = parcial.firstIndex(of: "\n") {
            let linha = String(parcial[..<fim])
            parcial.removeSubrange(...fim)
            if let s = Rota.interpretar(linha) { saltos.append(s) }
        }
        aoMudar?()
    }

    static func interpretar(_ linha: String) -> Salto? {
        let partes = linha.split(separator: " ").map(String.init)
        guard let primeiro = partes.first, let n = Int(primeiro) else { return nil }
        var s = Salto()
        s.n = n
        var i = 1
        while i < partes.count {
            let p = partes[i]
            let caracteresDeIP: Bool = p.allSatisfy { (ch: Character) -> Bool in ch.isHexDigit || ch == "." || ch == ":" }
            let pontos: Int = p.filter { (ch: Character) -> Bool in ch == "." }.count
            let antesDeMs: Bool = i + 1 < partes.count && partes[i + 1] == "ms"
            if s.ip == "*" && !p.isEmpty && caracteresDeIP && (pontos == 3 || p.contains(":")) && !antesDeMs {
                s.ip = p
            } else if p == "ms", i > 0, let v = Double(partes[i - 1]) {
                s.ms = min(s.ms ?? v, v)
            }
            i += 1
        }
        return s
    }

    private func terminou(_ g: Int) {
        if g != geracao { return }
        rodando = false
        processo = nil
        mensagem = "Traceroute concluído."
        aoMudar?()
        let ips = saltos.map { $0.ip }
        DispatchQueue.global(qos: .utility).async {
            var nomes: [Int: String] = [:]
            for (i, ip) in ips.enumerated() where ip != "*" { if let n = Dispositivos.nomeDe(ip) { nomes[i] = n } }
            DispatchQueue.main.async {
                if g != self.geracao { return }
                for (i, n) in nomes where i < self.saltos.count && self.saltos[i].ip == ips[i] { self.saltos[i].nome = n }
                self.aoMudar?()
            }
        }
    }
}

// MARK: - Monitor de sites

struct Site {
    var alvo: String
    var estado = 0 // 0 verificando, 1 online, 2 fora do ar
    var ms: Double?
    var certos = 0
    var total = 0
    var desde: Date?
}

// Usado somente na thread principal.
final class MonitorSites {
    var sites: [Site] = []
    var avisar: ((String, String) -> Void)?
    var aoMudar: (() -> Void)?
    private var ocupado = false
    private var proximo = 0
    private var ultimo = Date.distantPast

    init() {
        for l in lerLinhas("sites.txt").prefix(20) {
            let s = l.trimmingCharacters(in: .whitespaces)
            if validoAlvo(s) { sites.append(Site(alvo: s)) }
        }
    }

    private func validoAlvo(_ s: String) -> Bool {
        if s.lowercased().hasPrefix("http://") || s.lowercased().hasPrefix("https://") {
            return URL(string: s)?.host != nil && s.count < 300 && !s.contains(" ")
        }
        return Entrada.hostValido(s)
    }

    func adicionar(_ texto: String) -> Bool {
        let s = texto.trimmingCharacters(in: .whitespacesAndNewlines)
        if !validoAlvo(s) || sites.count >= 20 || sites.contains(where: { $0.alvo.lowercased() == s.lowercased() }) { return false }
        sites.append(Site(alvo: s))
        salvar()
        ultimo = .distantPast
        return true
    }

    func remover(_ i: Int) {
        if i < 0 || i >= sites.count { return }
        sites.remove(at: i)
        if proximo > sites.count { proximo = 0 }
        salvar()
    }

    private func salvar() { gravarLinhas("sites.txt", sites.map { $0.alvo }) }

    // Chamado todo segundo; verifica um site por vez a cada 30 s no total.
    func passo() {
        if ocupado || sites.isEmpty { return }
        if Date().timeIntervalSince(ultimo) < Double(max(2, 30 / max(1, sites.count))) { return }
        if proximo >= sites.count { proximo = 0 }
        let i = proximo
        let alvo = sites[i].alvo
        proximo += 1
        ultimo = Date()
        ocupado = true
        DispatchQueue.global(qos: .utility).async {
            let (ok, ms) = MonitorSites.verificar(alvo)
            DispatchQueue.main.async {
                self.ocupado = false
                guard let j = self.sites.firstIndex(where: { $0.alvo == alvo }) else { return }
                let antes = self.sites[j].estado
                self.sites[j].total += 1
                if ok { self.sites[j].certos += 1 }
                self.sites[j].ms = ok ? ms : nil
                let novo = ok ? 1 : 2
                if novo != antes {
                    self.sites[j].estado = novo
                    self.sites[j].desde = Date()
                    if antes == 1 && novo == 2 { self.avisar?("Site fora do ar: ", alvo) }
                    if antes == 2 && novo == 1 { self.avisar?("Site voltou: ", alvo) }
                }
                self.aoMudar?()
            }
        }
    }

    static func verificar(_ alvo: String) -> (Bool, Double?) {
        let minusculo = alvo.lowercased()
        if minusculo.hasPrefix("http://") || minusculo.hasPrefix("https://"), let u = URL(string: alvo) {
            var p = URLRequest(url: u)
            p.timeoutInterval = 5
            p.cachePolicy = .reloadIgnoringLocalCacheData
            let sem = DispatchSemaphore(value: 0)
            var ok = false
            let inicio = Date()
            URLSession.shared.dataTask(with: p) { _, r, e in
                if e == nil, let c = (r as? HTTPURLResponse)?.statusCode, c < 500 { ok = true }
                sem.signal()
            }.resume()
            if sem.wait(timeout: .now() + 7) == .timedOut { return (false, nil) }
            return (ok, ok ? Date().timeIntervalSince(inicio) * 1000 : nil)
        }
        if let ms = Qualidade.pingar(alvo) { return (true, ms) }
        for porta in [443, 80] {
            let inicio = Date()
            if TestePorta.conectar(alvo, porta, 2000) == 0 { return (true, Date().timeIntervalSince(inicio) * 1000) }
        }
        return (false, nil)
    }
}

// MARK: - Otimizar rede (comandos privilegiados via osascript; a senha é pedida pelo macOS)

enum Otimizar {
    // Executa uma linha de shell FIXA (nunca montada com texto do usuário) com administrador.
    static func comoAdmin(_ comando: String) -> (Bool, String) {
        let script = "do shell script \"" + comando.replacingOccurrences(of: "\\", with: "\\\\").replacingOccurrences(of: "\"", with: "\\\"") + "\" with administrator privileges"
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/osascript")
        p.arguments = ["-e", script]
        let err = Pipe()
        p.standardError = err
        p.standardOutput = FileHandle.nullDevice
        do { try p.run() } catch { return (false, "não foi possível executar ou passou do tempo") }
        let dados = err.fileHandleForReading.readDataToEndOfFile()
        p.waitUntilExit()
        let texto = String(decoding: dados, as: UTF8.self)
        if p.terminationStatus == 0 { return (true, "") }
        if texto.contains("-128") { return (false, "Cancelado") }
        return (false, texto.trimmingCharacters(in: .whitespacesAndNewlines))
    }

    static func limparCaches() -> (Bool, String) {
        let r = comoAdmin("/usr/bin/dscacheutil -flushcache; /usr/bin/killall -HUP mDNSResponder; /usr/sbin/arp -a -d")
        return (r.0, r.0 ? "✓ " + t("Cache DNS limpo") + "\n✓ " + t("Cache ARP limpo") : "✗ " + t(r.1))
    }

    static func renovarIp(_ interface: String) -> (Bool, String) {
        let ok = interface.count < 12 && interface.allSatisfy { $0.isLetter || $0.isNumber }
        if !ok { return (false, "✗ " + t("Destino inválido.")) }
        let r = comoAdmin("/usr/sbin/ipconfig set \(interface) DHCP")
        return (r.0, r.0 ? "✓ " + t("IP renovado") : "✗ " + t(r.1))
    }

    // Antes → depois do ping e o resolvedor mais rápido. Não usar na thread principal.
    static func agora() -> [String] {
        var linhas: [String] = []
        let antes = Qualidade.pingar("1.1.1.1")
        let r = limparCaches()
        linhas.append(contentsOf: r.1.split(separator: "\n").map(String.init))
        if !r.0 { return linhas }
        let depois = Qualidade.pingar("1.1.1.1")
        linhas.append(t("Ping para a internet: ") + formatarMs(antes) + " → " + formatarMs(depois))
        let dns = AnalisadorDns.medir().filter { $0.mediana != nil }.min { $0.mediana! < $1.mediana! }
        if let m = dns { linhas.append(t("DNS mais rápido agora: ") + t(m.nome) + " (" + formatarMs(m.mediana) + ")") }
        return linhas
    }
}

// MARK: - Diagnóstico exportável (sem IP público nem nomes de aparelhos)

enum Diagnostico {
    private static func icmp(_ alvo: String) -> String {
        if alvo.isEmpty { return t("Indisponível") }
        if let ms = Qualidade.pingar(alvo) { return t("Acessível") + " (" + String(format: "%.0f", ms) + " ms)" }
        return t("Sem resposta ICMP")
    }

    private static func https() -> String {
        guard let u = URL(string: "https://example.com") else { return "" }
        var p = URLRequest(url: u)
        p.timeoutInterval = 5
        let sem = DispatchSemaphore(value: 0)
        var codigo = 0
        URLSession.shared.dataTask(with: p) { _, r, _ in
            codigo = (r as? HTTPURLResponse)?.statusCode ?? 0
            sem.signal()
        }.resume()
        if sem.wait(timeout: .now() + 7) == .timedOut || codigo == 0 { return t("HTTPS falhou / tempo esgotado") }
        return t("HTTPS acessível") + " (\(codigo))"
    }

    // Não usar na thread principal.
    static func montar(_ c: Conexao, _ quedas: [Queda]) -> String {
        var s = t("Diagnóstico de rede do Netscope") + "\n"
        s += t("Gerado (horário local): ") + formatarData(Date(), "yyyy-MM-dd HH:mm:ss") + "\n"
        s += t("Interface: ") + c.nome + " (" + c.interface + ")\n"
        s += t("Estado do link: ") + (c.interface.isEmpty ? t("Indisponível") : t("Ativo")) + "\n"
        s += t("Endereço local: ") + c.ip + "\n"
        s += t("Gateway: ") + (c.roteador.isEmpty ? t("Indisponível") : c.roteador) + "\n"
        s += t("DNS configurado: ") + c.dns + "\n"
        s += t("ICMP do gateway: ") + icmp(c.roteador) + "\n"
        s += t("ICMP externo (1.1.1.1): ") + icmp("1.1.1.1") + "\n"
        s += t("HTTPS (example.com): ") + https() + "\n\n"
        s += t("Quedas recentes:") + "\n"
        if quedas.isEmpty { s += "  " + t("Nenhuma queda registrada.") + "\n" }
        for q in quedas.suffix(10).reversed() {
            let dur = q.fim.map { Qualidade.duracao($0.timeIntervalSince(q.inicio)) } ?? t("sem retorno registrado")
            s += "  " + formatarData(q.inicio, "yyyy-MM-dd HH:mm:ss") + "  " + dur + "  " + t(q.origem) + "\n"
        }
        s += "\n" + t("Falha de ICMP isolada não significa que a internet está indisponível. O IP público e nomes dos dispositivos foram omitidos.") + "\n"
        return s
    }

    static func emHtml(_ texto: String) -> String {
        let e = texto.replacingOccurrences(of: "&", with: "&amp;").replacingOccurrences(of: "<", with: "&lt;")
            .replacingOccurrences(of: ">", with: "&gt;")
        return "<!doctype html><meta charset=\"utf-8\"><title>" + t("Diagnóstico de rede do Netscope") + "</title><pre>" + e + "</pre>"
    }
}

// MARK: - Início automático (LaunchAgent)

enum Autostart {
    static var arquivo: URL {
        FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/LaunchAgents/local.netscope.plist")
    }
    static var ativo: Bool { FileManager.default.fileExists(atPath: arquivo.path) }

    static func definir(_ ligar: Bool) -> Bool {
        if !ligar {
            try? FileManager.default.removeItem(at: arquivo)
            return !ativo
        }
        guard let exe = Bundle.main.executablePath else { return false }
        let plist: [String: Any] = ["Label": "local.netscope", "ProgramArguments": [exe], "RunAtLoad": true]
        guard let dados = try? PropertyListSerialization.data(fromPropertyList: plist, format: .xml, options: 0) else { return false }
        try? FileManager.default.createDirectory(at: arquivo.deletingLastPathComponent(), withIntermediateDirectories: true)
        do { try dados.write(to: arquivo, options: .atomic); return true } catch { return false }
    }
}

// MARK: - Wi-Fi (CoreWLAN). O nome da rede só vem com a permissão de localização.

struct WifiInfo {
    var disponivel = false
    var ssid = ""
    var bssid = ""
    var rssi = 0
    var ruido = 0
    var taxa = 0.0
    var canal = 0
    var banda = ""
    var seguranca = ""
}

struct RedeVizinha {
    var ssid = ""
    var rssi = 0
    var canal = 0
    var banda = ""
}

final class PermissaoLocal: NSObject, CLLocationManagerDelegate {
    private let gerente = CLLocationManager()
    var aoMudar: (() -> Void)?

    override init() {
        super.init()
        gerente.delegate = self
    }
    var negada: Bool {
        let s = gerente.authorizationStatus
        return s == .denied || s == .restricted
    }
    var concedida: Bool {
        let s = gerente.authorizationStatus
        return s == .authorizedAlways
    }
    var pendente: Bool { gerente.authorizationStatus == .notDetermined }
    func pedir() { gerente.requestAlwaysAuthorization() }
    func locationManagerDidChangeAuthorization(_ manager: CLLocationManager) {
        DispatchQueue.main.async { self.aoMudar?() }
    }
}

enum WifiLeitor {
    static func nomeBanda(_ c: CWChannel?) -> String {
        guard let c = c else { return "" }
        switch c.channelBand {
        case .band2GHz: return "2,4 GHz"
        case .band5GHz: return "5 GHz"
        case .band6GHz: return "6 GHz"
        default: return ""
        }
    }

    static func seguranca(_ s: CWSecurity) -> String {
        switch s {
        case .none: return "Aberta"
        case .WEP: return "WEP"
        case .wpaPersonal, .wpaPersonalMixed: return "WPA"
        case .wpa2Personal: return "WPA2"
        case .personal: return "WPA/WPA2"
        case .wpa3Personal: return "WPA3"
        case .wpa3Transition: return "WPA2/WPA3"
        case .wpaEnterprise, .wpaEnterpriseMixed, .wpa2Enterprise, .enterprise: return "Enterprise"
        case .wpa3Enterprise: return "WPA3 Enterprise"
        default: return "--"
        }
    }

    static func interface() -> WifiInfo {
        var w = WifiInfo()
        guard let i = CWWiFiClient.shared().interface(), i.powerOn() else { return w }
        // Sem sinal e sem canal = não está associado a uma rede.
        if i.rssiValue() == 0 && i.wlanChannel() == nil { return w }
        w.disponivel = true
        w.ssid = i.ssid() ?? ""
        w.bssid = i.bssid() ?? ""
        w.rssi = i.rssiValue()
        w.ruido = i.noiseMeasurement()
        w.taxa = i.transmitRate()
        w.canal = i.wlanChannel()?.channelNumber ?? 0
        w.banda = nomeBanda(i.wlanChannel())
        w.seguranca = seguranca(i.security())
        return w
    }

    // Demora alguns segundos. Não usar na thread principal.
    static func redes() -> [RedeVizinha] {
        guard let i = CWWiFiClient.shared().interface(), i.powerOn() else { return [] }
        guard let achadas = try? i.scanForNetworks(withName: nil) else { return [] }
        var lista: [RedeVizinha] = []
        for r in achadas {
            lista.append(RedeVizinha(ssid: r.ssid ?? "", rssi: r.rssiValue, canal: r.wlanChannel?.channelNumber ?? 0, banda: nomeBanda(r.wlanChannel)))
        }
        return lista.sorted { $0.rssi > $1.rssi }
    }

    // Canal de 2,4 GHz com menos redes sobrepostas (|a-b| <= 4), ponderadas pelo sinal.
    static func melhorCanal24(_ redes: [RedeVizinha]) -> Int {
        var melhor = 1
        var menor = Double.greatestFiniteMagnitude
        for c in [1, 6, 11, 2, 3, 4, 5, 7, 8, 9, 10, 12, 13] {
            var pontos = 0.0
            for r in redes where r.banda == "2,4 GHz" && abs(r.canal - c) <= 4 { pontos += Double(max(1, 100 + r.rssi)) }
            if pontos < menor { menor = pontos; melhor = c }
        }
        return melhor
    }
}

// MARK: - Overlay (janela pequena, sempre no topo, arrastável, sem roubar foco)

final class OverlayView: NSView {
    var linha1 = "↓ --  ↑ --"
    var linha2 = "ping -- ms"
    override var isFlipped: Bool { true }
    override func draw(_ r: NSRect) {
        NSColor(srgbRed: 18 / 255, green: 20 / 255, blue: 28 / 255, alpha: 1).setFill()
        NSBezierPath(roundedRect: bounds, xRadius: 8, yRadius: 8).fill()
        texto(linha1, 13, corVerde, 10, 6, true, bounds.width - 16)
        texto(linha2, 12, .white, 10, 28, false, bounds.width - 16)
    }
    override func mouseDown(with e: NSEvent) { window?.performDrag(with: e) }
}

final class Overlay: NSObject, NSWindowDelegate {
    private var painel: NSPanel?
    private let vista = OverlayView(frame: NSRect(x: 0, y: 0, width: 190, height: 54))
    var visivel: Bool { painel?.isVisible ?? false }

    func mostrar() {
        if painel == nil {
            let p = NSPanel(contentRect: vista.frame, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
            p.level = .floating
            p.isOpaque = false
            p.backgroundColor = .clear
            p.hasShadow = false
            p.hidesOnDeactivate = false
            p.isReleasedWhenClosed = false
            p.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
            p.contentView = vista
            p.delegate = self
            let x = Config.inteiro("overlay_x", -1)
            let y = Config.inteiro("overlay_y", -1)
            if x >= 0 && y >= 0 && NSScreen.screens.contains(where: { $0.frame.contains(NSPoint(x: x, y: y)) }) {
                p.setFrameOrigin(NSPoint(x: x, y: y))
            } else if let tela = NSScreen.main {
                p.setFrameOrigin(NSPoint(x: tela.visibleFrame.maxX - 210, y: tela.visibleFrame.maxY - 74))
            }
            painel = p
        }
        painel?.alphaValue = CGFloat(min(100, max(30, Config.inteiro("overlay_opacidade", 85)))) / 100
        painel?.orderFrontRegardless()
    }

    func ocultar() { painel?.orderOut(nil) }

    func opacidade(_ v: Int) { painel?.alphaValue = CGFloat(min(100, max(30, v))) / 100 }

    func atualizar(_ down: Double, _ up: Double, _ ping: Double?, _ emBytes: Bool) {
        if !visivel { return }
        vista.linha1 = "↓ " + formatarVelocidade(down, emBytes) + "  ↑ " + formatarVelocidade(up, emBytes)
        vista.linha2 = "ping " + formatarMs(ping)
        vista.needsDisplay = true
    }

    func windowDidMove(_ n: Notification) {
        guard let o = painel?.frame.origin else { return }
        Config.definir("overlay_x", Int(o.x))
        Config.definir("overlay_y", Int(o.y))
    }
}

// MARK: - Tela (mesmo desenho da versão Windows, 920 x 620)

func rgb(_ r: CGFloat, _ g: CGFloat, _ b: CGFloat) -> NSColor {
    NSColor(srgbRed: r / 255, green: g / 255, blue: b / 255, alpha: 1)
}
let corFundo = rgb(18, 20, 28)
let corPainel = rgb(30, 33, 45)
let corApagado = rgb(150, 156, 175)
let corVerde = rgb(90, 230, 140)
let corAzul = rgb(70, 190, 255)
let corLaranja = rgb(255, 165, 60)
let corVermelho = rgb(255, 90, 110)
let corBotao = rgb(70, 100, 240)
let paginas = ["Visão geral", "Programas", "Conexões", "Dispositivos", "Mapa de rede", "Roteador", "Qualidade", "DNS",
               "Ferramentas", "Wi-Fi", "Adaptador", "Histórico", "Teste de velocidade", "Ajustes"]

// O texto fixo passa por t(); textos montados com dados não têm tradução e saem como estão.
func texto(_ s: String, _ tam: CGFloat, _ cor: NSColor, _ x: CGFloat, _ y: CGFloat,
           _ negrito: Bool = false, _ largura: CGFloat = 700, centro: Bool = false) {
    let estilo = NSMutableParagraphStyle()
    estilo.lineBreakMode = .byTruncatingTail
    estilo.alignment = centro ? .center : .left
    let atributos: [NSAttributedString.Key: Any] = [
        .font: NSFont.monospacedDigitSystemFont(ofSize: tam, weight: negrito ? .semibold : .regular),
        .foregroundColor: cor, .paragraphStyle: estilo]
    (t(s) as NSString).draw(in: NSRect(x: x, y: y, width: largura, height: tam * 1.6), withAttributes: atributos)
}

func caixa(_ r: NSRect, _ cor: NSColor) {
    cor.setFill()
    NSBezierPath(roundedRect: r, xRadius: 8, yRadius: 8).fill()
}

func cartao(_ titulo: String, _ valor: String, _ cor: NSColor, _ x: CGFloat, _ y: CGFloat, _ w: CGFloat) {
    caixa(NSRect(x: x, y: y, width: w, height: 76), corPainel)
    texto(titulo, 12, corApagado, x + 12, y + 10, false, w - 18)
    texto(valor, 20, cor, x + 12, y + 35, true, w - 18)
}

// Valores nil (sem resposta) viram marcas vermelhas.
@discardableResult
func grafico(_ r: NSRect, _ series: [[Double?]], _ cores: [NSColor], _ minimo: Double, _ pontos: Int) -> Double {
    caixa(r, corPainel)
    var topo = minimo
    for s in series { for v in s { topo = max(topo, v ?? 0) } }
    let passo = (r.width - 24) / CGFloat(max(2, pontos - 1))
    for (k, s) in series.enumerated() {
        let linha = NSBezierPath()
        var tem = false
        for (n, v) in s.enumerated() {
            let x = r.maxX - 12 - CGFloat(s.count - 1 - n) * passo
            guard let valor = v else {
                corVermelho.setFill()
                NSRect(x: x - 1.5, y: r.maxY - 20, width: 3, height: 10).fill()
                tem = false
                continue
            }
            let p = NSPoint(x: x, y: r.maxY - 10 - (r.height - 34) * CGFloat(valor / topo))
            if tem { linha.line(to: p) } else { linha.move(to: p) }
            tem = true
        }
        cores[k].setStroke()
        linha.lineWidth = 1.8
        linha.stroke()
    }
    return topo
}

final class Tela: NSView {
    private unowned let app: App
    private var areas: [(r: NSRect, acao: () -> Void)] = []
    private var rolagem = 0
    private var acumulado: CGFloat = 0
    var abaFerramentas = 0

    init(_ app: App) {
        self.app = app
        super.init(frame: NSRect(x: 0, y: 0, width: 920, height: 620))
    }
    required init?(coder: NSCoder) { fatalError("não usado") }
    override var isFlipped: Bool { true }

    override func mouseDown(with e: NSEvent) {
        let p = convert(e.locationInWindow, from: nil)
        if let a = areas.first(where: { $0.r.contains(p) }) {
            a.acao()
            needsDisplay = true
        }
    }

    override func scrollWheel(with e: NSEvent) {
        acumulado += e.hasPreciseScrollingDeltas ? e.scrollingDeltaY : e.scrollingDeltaY * 28
        let linhas = Int(acumulado / 28)
        if linhas != 0 {
            acumulado -= CGFloat(linhas) * 28
            rolagem = max(0, rolagem - linhas)
            needsDisplay = true
        }
    }

    func zerarRolagem() { rolagem = 0 }

    private func vel(_ v: Double) -> String { formatarVelocidade(v, app.emBytes) }

    private func botao(_ s: String, _ x: CGFloat, _ y: CGFloat, _ w: CGFloat, _ acao: @escaping () -> Void) {
        let r = NSRect(x: x, y: y, width: w, height: 34)
        caixa(r, corBotao)
        texto(s, 13, .white, x, y + 8, true, w, centro: true)
        areas.append((r, acao))
    }

    private func abas(_ nomes: [String], _ atual: Int, _ y: CGFloat, _ escolher: @escaping (Int) -> Void) {
        var x: CGFloat = 224
        for (n, nome) in nomes.enumerated() {
            let r = NSRect(x: x, y: y, width: 150, height: 30)
            caixa(r, n == atual ? corBotao : corPainel)
            texto(nome, 12, n == atual ? .white : corApagado, x, y + 7, n == atual, 150, centro: true)
            areas.append((r, { [unowned self] in self.rolagem = 0; escolher(n) }))
            x += 158
        }
    }

    private func lista(_ y: CGFloat, _ titulos: [String], _ larguras: [CGFloat], _ linhas: [[String]],
                       apagadas: Set<Int> = [], limite: CGFloat = 586, aoClicar: ((Int) -> Void)? = nil) {
        var x: CGFloat = 236
        for (c, ti) in titulos.enumerated() {
            texto(ti, 12, corApagado, x, y, true, larguras[c])
            x += larguras[c]
        }
        let cabem = max(1, Int((limite - y - 24) / 28))
        rolagem = min(rolagem, max(0, linhas.count - cabem))
        for n in 0..<cabem where n + rolagem < linhas.count {
            let ly = y + 24 + CGFloat(n) * 28
            if n % 2 == 0 {
                corPainel.setFill()
                NSRect(x: 224, y: ly, width: 672, height: 28).fill()
            }
            let numero = n + rolagem
            if let clique = aoClicar {
                areas.append((NSRect(x: 224, y: ly, width: 672, height: 28), { clique(numero) }))
            }
            x = 236
            let cor: NSColor = apagadas.contains(numero) ? corApagado : .white
            for (c, s) in linhas[numero].prefix(titulos.count).enumerated() {
                texto(s, 12, cor, x, ly + 6, false, larguras[c] - 6)
                x += larguras[c]
            }
        }
        if linhas.count > cabem { texto(t("Role o mouse para ver os ") + "\(linhas.count)", 11, corApagado, 224, 594) }
    }

    override func draw(_ sujo: NSRect) {
        areas = []
        corFundo.setFill()
        bounds.fill()
        corPainel.setFill()
        NSRect(x: 0, y: 0, width: 200, height: 620).fill()
        texto("Netscope", 22, .white, 20, 16, true, 170)
        for (n, nome) in paginas.enumerated() {
            let r = NSRect(x: 10, y: 54 + CGFloat(n) * 32, width: 180, height: 30)
            let ativa = app.pagina == n
            if ativa { caixa(r, corBotao) }
            texto(nome, 13, ativa ? .white : corApagado, 22, r.minY + 6, ativa, 164)
            areas.append((r, { [unowned self] in self.rolagem = 0; self.app.abrir(n) }))
        }
        texto("↓ " + vel(app.down), 13, corVerde, 20, 548, true, 170)
        texto("↑ " + vel(app.up), 13, corAzul, 20, 574, true, 170)
        texto(paginas[app.pagina], 22, .white, 224, 22, true, 440)
        switch app.pagina {
        case 0: visaoGeral()
        case 1: paginaProgramas()
        case 2: paginaConexoes()
        case 3: paginaDispositivos()
        case 4: paginaMapa()
        case 5: paginaRoteador()
        case 6: paginaQualidade()
        case 7: paginaDns()
        case 8: paginaFerramentas()
        case 9: paginaWifi()
        case 10: paginaAdaptador()
        case 11: paginaHistorico()
        case 12: paginaTeste()
        default: paginaAjustes()
        }
    }

    // ---- páginas ----

    private func visaoGeral() {
        botao((t("Unidade: ")) + (app.emBytes ? "MB/s" : "Mbps"), 756, 20, 140) { [unowned self] in self.app.trocarUnidade() }
        cartao("Download agora", vel(app.down), corVerde, 224, 70, 164)
        cartao("Upload agora", vel(app.up), corAzul, 394, 70, 164)
        let hoje = app.total(formatarData(Date(), "yyyy-MM-dd"))
        cartao("Baixado hoje", formatarTamanho(hoje.0), .white, 564, 70, 163)
        cartao("Enviado hoje", formatarTamanho(hoje.1), .white, 733, 70, 163)

        let d: [Double?] = app.graficoDown.map { $0 }
        let u: [Double?] = app.graficoUp.map { $0 }
        let topo = grafico(NSRect(x: 224, y: 156, width: 672, height: 190), [d, u], [corVerde, corAzul], 12500, 90)
        texto(t("Últimos 90 s  •  verde: download, azul: upload  •  topo: ") + vel(topo), 11, corApagado, 236, 164, false, 650)

        caixa(NSRect(x: 224, y: 358, width: 672, height: 108), corPainel)
        texto(t("SEU PROVEDOR"), 11, corApagado, 240, 368, true)
        texto(t(app.provedor.nome), 20, corLaranja, 240, 387, true, 520)
        let asn = app.provedor.asn.isEmpty ? "" : "   •   " + app.provedor.asn
        texto(t("IP público: ") + app.provedor.ip + asn, 12, .white, 240, 421, false, 640)
        texto(t("Região aproximada do IP: ") + app.provedor.local, 12, corApagado, 240, 441, false, 640)
        botao("Consultar", 786, 370, 98) { [unowned self] in self.app.consultarProvedor() }

        let c = app.conexao
        let itens: [(String, String)] = [
            ("Conexão", c.interface.isEmpty ? t(c.nome) : "\(t(c.nome)) (\(c.interface))"), ("Tipo", t(c.tipo)),
            ("IP local", c.ip), ("Roteador", c.roteador.isEmpty ? "--" : c.roteador),
            ("Endereço MAC", c.mac), ("DNS", c.dns)]
        for (n, item) in itens.enumerated() {
            let x: CGFloat = 224 + CGFloat(n % 2) * 340
            let y: CGFloat = 484 + CGFloat(n / 2) * 38
            texto(item.0, 11, corApagado, x, y, false, 320)
            texto(item.1, 12, .white, x, y + 16, true, 320)
        }
    }

    private func paginaProgramas() {
        texto("Dados do utilitário nettop, do próprio macOS. Totais contam enquanto esta tela está aberta.", 12, corApagado, 224, 62)
        let linhas: [[String]] = app.programas.map { p in
            [p.nome, vel(p.down), vel(p.up), formatarTamanho(p.totalDown + p.totalUp)]
        }
        lista(96, ["Programa", "Download", "Upload", "Total medido"], [280, 130, 130, 120], linhas)
    }

    private func paginaConexoes() {
        botao(app.identificar ? "Origem: ligada" : "Identificar origem", 726, 20, 170) { [unowned self] in self.app.trocarIdentificar() }
        let nota = app.identificar
            ? t("Local aproximado do servidor. Em serviços com CDN pode não ser onde a empresa fica. ") + t("Mostra só programas do seu usuário. ") + t(app.origens.aviso)
            : t("Ao ativar, os IPs que seu PC acessa são enviados ao serviço ipwho.is para identificar a origem.")
        texto(nota, 12, app.identificar ? corApagado : corLaranja, 224, 62, false, 672)
        var linhas: [[String]] = []
        for x in app.ligacoes {
            var empresa = "--"
            var lugar = "--"
            if !x.publica { empresa = t("Rede local / privada") }
            else if let o = app.origens.prontas[x.ip] { empresa = t(o.empresa); lugar = o.lugar }
            else if app.identificar { empresa = "Consultando..." }
            let programa = x.quantidade > 1 ? "\(x.programa) (\(x.quantidade))" : x.programa
            let ip = x.ip.contains(":") ? "[\(x.ip)]" : x.ip
            linhas.append([programa, "\(ip):\(x.porta)", empresa, lugar])
        }
        lista(96, ["Programa", "Destino", "Empresa / rede", "Local aproximado"], [140, 190, 180, 150], linhas)
    }

    private func paginaDispositivos() {
        botao(app.procurando ? "Procurando..." : "Procurar aparelhos", 726, 20, 170) { [unowned self] in self.app.procurarAparelhos() }
        botao("Limpar histórico", 576, 20, 140) { [unowned self] in self.app.limparInventario() }
        texto("Se faltar tudo, permita em Ajustes > Privacidade e Segurança > Rede Local (macOS 15+).", 12, corApagado, 224, 62)
        var linhas: [[String]] = []
        var apagadas = Set<Int>()
        for (n, a) in app.aparelhos.enumerated() {
            let nome = !a.apelido.isEmpty ? a.apelido : (a.nome.isEmpty ? t("(sem nome)") : a.nome)
            linhas.append([a.ip, nome, a.fabricante == "--" ? "--" : t(a.fabricante), a.mac.isEmpty ? "--" : a.mac, t(a.observacao)])
            if !a.online { apagadas.insert(n) }
        }
        if linhas.isEmpty && !app.procurando { texto("Nenhum aparelho encontrado.", 13, corApagado, 224, 100) }
        lista(96, ["IP", "Nome", "Fabricante", "Endereço MAC", "Observação"], [104, 170, 150, 140, 108], linhas, apagadas: apagadas) { [unowned self] n in
            self.app.renomearAparelho(n)
        }
    }

    private func paginaMapa() {
        botao(app.procurando ? "Procurando..." : "Procurar aparelhos", 726, 20, 170) { [unowned self] in self.app.procurarAparelhos() }
        texto("Mapa lógico (não representa cabos ou topologia física)", 11, corApagado, 224, 596, false, 672)
        if app.aparelhos.isEmpty {
            texto("Use \"Procurar aparelhos\" para montar o mapa.", 13, corApagado, 224, 70)
            return
        }
        let centro = NSPoint(x: 560, y: 340)
        let nos = app.aparelhos.enumerated().filter { !$0.element.roteador }
        let mostrados = Array(nos.prefix(40))
        let internet = NSPoint(x: 560, y: 96)
        func linha(_ a: NSPoint, _ b: NSPoint, _ cor: NSColor) {
            let p = NSBezierPath(); p.move(to: a); p.line(to: b); cor.setStroke(); p.lineWidth = 1; p.stroke()
        }
        linha(internet, centro, corApagado)
        for (k, item) in mostrados.enumerated() {
            let ang = 2 * Double.pi * Double(k) / Double(max(1, mostrados.count)) - Double.pi / 2
            let ponto = NSPoint(x: centro.x + CGFloat(cos(ang)) * 290, y: centro.y + CGFloat(sin(ang)) * 175)
            let a = item.element
            linha(centro, ponto, a.online ? corApagado : corPainel)
            let cor: NSColor = a.eu ? corVerde : (a.novo ? corLaranja : (a.online ? corAzul : corApagado))
            cor.setFill()
            let bolha = NSRect(x: ponto.x - 9, y: ponto.y - 9, width: 18, height: 18)
            NSBezierPath(ovalIn: bolha).fill()
            let rotulo = a.eu ? t("Este computador") : a.rotulo
            texto(rotulo, 10, a.online ? .white : corApagado, ponto.x - 55, ponto.y + 10, false, 110, centro: true)
            let indice = item.offset
            areas.append((bolha.insetBy(dx: -10, dy: -10), { [unowned self] in self.app.renomearAparelho(indice) }))
        }
        if nos.count > 40 { texto("+\(nos.count - 40)", 12, corApagado, 224, 70) }
        corLaranja.setFill()
        NSBezierPath(ovalIn: NSRect(x: centro.x - 14, y: centro.y - 14, width: 28, height: 28)).fill()
        texto("Roteador", 11, .white, centro.x - 55, centro.y + 16, true, 110, centro: true)
        corVerde.setFill()
        NSBezierPath(ovalIn: NSRect(x: internet.x - 14, y: internet.y - 14, width: 28, height: 28)).fill()
        texto("Internet", 11, .white, internet.x + 20, internet.y - 14, true, 120)
        texto(t(app.provedor.nome), 11, corLaranja, internet.x + 20, internet.y + 2, false, 220)
    }

    private func paginaRoteador() {
        let r = app.roteador
        botao(app.lendoRoteador ? "Consultando..." : "Atualizar", 576, 20, 110) { [unowned self] in self.app.consultarRoteador() }
        botao("Abrir painel do roteador", 696, 20, 200) { [unowned self] in self.app.abrirPainelRoteador() }
        let estado = r.estado == "Connected" ? "Conectado" : (r.estado.isEmpty ? "--" : r.estado)
        cartao("Internet no roteador", estado, r.estado == "Connected" ? corVerde : .white, 224, 70, 220)
        var periodo = "--"
        if let s = r.ligado {
            periodo = s >= 86400 ? "\(s / 86400) d \(s % 86400 / 3600) h" : "\(s / 3600) h \(s % 3600 / 60) min"
        }
        cartao("Conexão ativa há", periodo, .white, 450, 70, 220)
        cartao("IP na saída (WAN)", r.ipWan.isEmpty ? "--" : r.ipWan, corAzul, 676, 70, 220)

        var modelo = r.modelo
        if modelo.isEmpty { modelo = r.tituloWeb.isEmpty ? t("Não identificado") : t("Página: ") + r.tituloWeb }
        texto(t("Endereço: ") + (app.conexao.roteador.isEmpty ? "--" : app.conexao.roteador), 13, .white, 224, 160, true)
        texto(t("Modelo informado: ") + modelo, 13, .white, 224, 182, false, 672)
        texto(situacaoIp(r), 12, corLaranja, 224, 206, false, 672)

        if app.lendoRoteador {
            texto("Consultando o roteador...", 13, corApagado, 224, 250)
            return
        }
        if !r.upnp {
            texto("O roteador não respondeu por UPnP (desligado ou sem suporte).", 13, corApagado, 224, 250)
            texto("Use o botão \"Abrir painel do roteador\" para gerenciar. A senha é digitada direto no painel.", 13, corApagado, 224, 272)
            return
        }
        texto("Portas abertas por UPnP (clique em uma para remover)", 13, .white, 224, 238, true)
        if r.portas.isEmpty {
            texto("O roteador não informou nenhuma porta aberta por UPnP.", 13, corApagado, 224, 270)
            return
        }
        let linhas: [[String]] = r.portas.map { p in
            ["\(p.externa) \(p.protocolo)", "\(p.destino):\(p.interna)", p.descricao.isEmpty ? " " : p.descricao, t(p.ativa ? "Ativa" : "Inativa")]
        }
        lista(266, ["Porta externa", "Vai para", "Descrição", "Estado"], [120, 190, 270, 80], linhas, aoClicar: { [unowned self] n in
            if n < r.portas.count { self.app.removerPorta(r.portas[n]) }
        })
    }

    private func situacaoIp(_ r: Roteador) -> String {
        if r.ipWan.isEmpty || r.ipWan == "0.0.0.0" { return "" }
        if !ehPublico(r.ipWan) { return t("O IP de saída é privado: há outro roteador antes deste ou o provedor usa CGNAT.") }
        if app.provedor.ip == "--" { return "" }
        if app.provedor.ip == r.ipWan { return t("O IP de saída é igual ao IP público visto na internet.") }
        return t("O IP de saída difere do IP público (pode ser VPN, CGNAT ou saída por IPv6).")
    }

    private func paginaQualidade() {
        let s = app.qualidade.internet
        let r = app.qualidade.local
        botao("Exportar diagnóstico", 706, 20, 190) { [unowned self] in self.app.exportarDiagnostico() }
        cartao("Ping (1.1.1.1)", formatarMs(s.atual), corVerde, 224, 70, 164)
        cartao("Média", formatarMs(s.media), .white, 394, 70, 164)
        cartao("Jitter", formatarMs(s.jitter), .white, 564, 70, 163)
        let perda = s.perda.map { String(format: "%.0f%%", $0) } ?? "--"
        cartao("Perda", perda, (s.perda ?? 0) > 2 ? corVermelho : .white, 733, 70, 163)
        let topo = grafico(NSRect(x: 224, y: 156, width: 672, height: 170), [s.valores, r.valores], [corVerde, corLaranja], 50, 60)
        texto(t("Últimas 60 medidas  •  verde: internet, laranja: roteador, vermelho: sem resposta  •  topo: ") + formatarMs(topo), 11, corApagado, 236, 164, false, 650)
        let perdaLocal = r.perda.map { String(format: "%.0f%%", $0) } ?? "--"
        let aviso = r.jaRespondeu ? "" : t("   (pode estar bloqueando ping)")
        texto(t("Roteador") + ": \(formatarMs(r.atual))   •   " + (Config.ingles ? "loss to router: " : "perda até o roteador: ") + "\(perdaLocal)\(aviso)", 12, .white, 224, 336)
        let linhas: [[String]] = app.qualidade.quedas.reversed().map { q in
            var duracao = t("sem retorno registrado")
            if let f = q.fim { duracao = Qualidade.duracao(f.timeIntervalSince(q.inicio)) }
            return [formatarData(q.inicio, "dd/MM HH:mm:ss"), duracao, t(q.origem)]
        }
        if linhas.isEmpty { texto("Nenhuma queda registrada.", 13, corApagado, 224, 400) }
        else { lista(366, ["Queda começou", "Duração", "Provável origem"], [140, 160, 360], linhas) }
    }

    private func paginaDns() {
        botao(app.medindoDns ? "Medindo latência..." : "Comparar resolvedores", 676, 20, 220) { [unowned self] in self.app.medirDns() }
        texto("Consulta example.com três vezes em cada resolvedor e mostra a mediana.", 12, corApagado, 224, 62)
        texto("Cache e conexão HTTPS já aberta afetam as amostras. Nenhuma configuração DNS é alterada.", 12, corApagado, 224, 82)
        if app.resultadosDns.isEmpty {
            texto("Clique em \"Comparar resolvedores\" para medir.", 13, corApagado, 224, 130)
            return
        }
        let melhor = app.resultadosDns.filter { $0.mediana != nil }.min { $0.mediana! < $1.mediana! }?.nome
        let linhas: [[String]] = app.resultadosDns.map { r in
            [t(r.nome) + (r.nome == melhor ? " ★" : ""), formatarMs(r.primeira), formatarMs(r.mediana), "\(r.respostas)/3", r.endereco, t(r.erro)]
        }
        lista(116, ["Resolvedor", "1ª consulta", "Mediana", "Respostas", "Endereço", "Erro"], [120, 100, 100, 90, 130, 132], linhas)
        if let m = melhor { texto(t("Mais rápido: ") + t(m), 13, corVerde, 224, 260, true) }
    }

    private func paginaFerramentas() {
        abas(["Traceroute", "Teste de porta", "Monitor de sites"], abaFerramentas, 62) { [unowned self] n in self.abaFerramentas = n }
        switch abaFerramentas {
        case 0:
            texto("Mostra o caminho dos pacotes até um site, salto a salto.", 12, corApagado, 224, 104)
            botao("Novo destino…", 224, 128, 160) { [unowned self] in self.app.novoTraceroute() }
            if app.rota.rodando { botao("Cancelar", 394, 128, 130) { [unowned self] in self.app.rota.cancelar(); self.app.rota.aoMudar?() } }
            if !app.rota.mensagem.isEmpty { texto(app.rota.mensagem, 12, corLaranja, 540, 137, false, 356) }
            let linhas: [[String]] = app.rota.saltos.map { ["\($0.n)", $0.ip, $0.nome, $0.ms.map { formatarMs($0) } ?? "*"] }
            lista(176, ["Salto", "IP", "Nome", "Latência"], [70, 160, 300, 100], linhas)
        case 1:
            texto("Testa se uma porta TCP aceita conexão. Exemplo: example.com:443", 12, corApagado, 224, 104)
            botao("Testar porta…", 224, 128, 160) { [unowned self] in self.app.novoTestePorta() }
            lista(176, ["Quando", "Alvo", "Resultado", "Tempo"], [130, 220, 220, 100], app.testesPorta.reversed().map { $0 })
        default:
            texto("Clique numa linha para remover. Endereços sem http usam ping e, se falhar, as portas 443 e 80.", 12, corApagado, 224, 104)
            botao("Adicionar…", 224, 128, 160) { [unowned self] in self.app.novoSite() }
            if app.monitor.sites.isEmpty { texto("Nenhum site monitorado. Adicione um endereço para ser avisado quando ele sair do ar.", 12, corApagado, 224, 180) }
            var linhas: [[String]] = []
            for s in app.monitor.sites {
                let estado = s.estado == 0 ? "Verificando" : (s.estado == 1 ? "Online" : "Fora do ar")
                let disp = s.total == 0 ? "--" : String(format: "%.0f%%", 100 * Double(s.certos) / Double(s.total))
                let desde = s.desde.map { formatarData($0, "HH:mm:ss") } ?? "--"
                linhas.append([s.alvo, t(estado), formatarMs(s.ms), disp, desde])
            }
            lista(176, ["Alvo", "Estado", "Latência", "Disponibilidade", "Desde"], [230, 110, 100, 130, 102], linhas) { [unowned self] n in self.app.removerSite(n) }
        }
    }

    private func paginaWifi() {
        botao("Escanear", 796, 20, 100) { [unowned self] in self.app.escanearWifi() }
        let w = app.wifi
        if !w.disponivel {
            texto("Este computador não está usando Wi-Fi", 14, corApagado, 224, 80)
            return
        }
        cartao("Rede conectada", w.ssid.isEmpty ? t("(oculta ou sem permissão)") : w.ssid, .white, 224, 62, 220)
        cartao("Sinal", "\(w.rssi) dBm", w.rssi > -67 ? corVerde : (w.rssi > -80 ? corLaranja : corVermelho), 450, 62, 150)
        cartao("Canal", "\(w.canal)  •  \(w.banda)", .white, 606, 62, 150)
        cartao("Velocidade do link", String(format: "%.0f Mbps", w.taxa), corAzul, 762, 62, 134)
        texto(t("Segurança") + ": " + t(w.seguranca) + "   •   " + (Config.ingles ? "Noise" : "Ruído") + ": \(w.ruido) dBm", 12, corApagado, 224, 146, false, 672)
        if w.ssid.isEmpty {
            texto("O macOS só informa o nome das redes Wi-Fi com a permissão de localização (Ajustes > Privacidade e Segurança > Serviços de Localização).", 11, corLaranja, 224, 166, false, 672)
        }
        // barras: redes por canal em 2,4 GHz
        let r = NSRect(x: 224, y: 192, width: 672, height: 150)
        caixa(r, corPainel)
        texto("Redes por canal (2,4 GHz)", 11, corApagado, 236, 198, true)
        var contagem = [Int](repeating: 0, count: 14)
        var outras = 0
        for n in app.redesVizinhas { if n.banda == "2,4 GHz" && n.canal >= 1 && n.canal <= 13 { contagem[n.canal] += 1 } else { outras += 1 } }
        let melhor = WifiLeitor.melhorCanal24(app.redesVizinhas)
        let maximo = max(1, contagem.max() ?? 1)
        for c in 1...13 {
            let x = r.minX + 20 + CGFloat(c - 1) * 49
            let h = CGFloat(contagem[c]) / CGFloat(maximo) * 80
            (c == melhor ? corVerde : (c == w.canal ? corLaranja : corAzul)).setFill()
            NSRect(x: x, y: r.maxY - 28 - h, width: 30, height: max(2, h)).fill()
            texto("\(c)", 10, corApagado, x - 5, r.maxY - 22, false, 40, centro: true)
        }
        texto(t("Canal menos congestionado em 2,4 GHz: ") + "\(melhor)", 12, corVerde, 236, 214, false, 640)
        texto(t("redes em 5/6 GHz: ") + "\(outras)", 11, corApagado, 560, 198, false, 320)
        let linhas: [[String]] = app.redesVizinhas.map { [$0.ssid.isEmpty ? t("(oculta)") : $0.ssid, "\($0.rssi) dBm", "\($0.canal)", $0.banda] }
        if linhas.isEmpty { texto(app.escaneandoWifi ? "Medindo latência..." : "Nenhuma rede vizinha encontrada.", 12, corApagado, 224, 358) }
        else { lista(352, ["Rede", "Sinal", "Canal", "Banda"], [300, 120, 100, 150], linhas) }
    }

    private func paginaAdaptador() {
        botao("Automático (rota padrão)", 656, 20, 240) { [unowned self] in self.app.escolherAdaptador("auto") }
        texto("Clique numa linha para escolher o adaptador monitorado.", 12, corApagado, 224, 62)
        let atual = app.conexao.interface
        var linhas: [[String]] = []
        for a in app.adaptadores {
            linhas.append([(a.bsd == atual ? "★ " : "") + t(a.nome), t(a.tipo), a.ip, a.gateway, a.mac, t(a.fabricante)])
        }
        if linhas.isEmpty { texto("Nenhum adaptador ativo.", 13, corApagado, 224, 100) }
        lista(86, ["Nome", "Tipo", "IPv4", "Gateway", "Endereço MAC", "Fabricante"], [140, 90, 100, 100, 130, 112], linhas, limite: 260) { [unowned self] n in
            if n < self.app.adaptadores.count { self.app.escolherAdaptador(self.app.adaptadores[n].bsd) }
        }
        texto(Config.texto("adaptador", "auto") == "auto" ? "Monitorando o adaptador automático (★). " : "Monitorando o adaptador escolhido (★). ", 12, corLaranja, 224, 268, false, 672)
        if let a = app.adaptadores.first(where: { $0.bsd == atual }) {
            let det = [("Máscara", a.mascara), ("DNS", a.dns), ("DHCP", t(a.dhcp)), ("MTU", a.mtu), ("Velocidade", a.velocidade)]
            for (n, d) in det.enumerated() {
                let x: CGFloat = 224 + CGFloat(n) * 135
                texto(d.0, 11, corApagado, x, 292, false, 130)
                texto(d.1, 12, .white, x, 308, true, 130)
            }
        }
        caixa(NSRect(x: 224, y: 340, width: 672, height: 246), corPainel)
        texto("Otimizar rede", 14, .white, 240, 350, true)
        botao(app.otimizando ? "Otimizando..." : "Otimizar agora", 240, 376, 170) { [unowned self] in self.app.otimizarAgora() }
        botao("Renovar IP (DHCP)", 420, 376, 190) { [unowned self] in self.app.renovarIp() }
        botao("Abrir configurações de rede do sistema", 620, 376, 264) { [unowned self] in self.app.abrirAjustesRede() }
        for (n, l) in app.saidaOtimizar.prefix(6).enumerated() {
            texto(l, 12, l.hasPrefix("✗") ? corVermelho : (l.hasPrefix("✓") ? corVerde : .white), 240, 424 + CGFloat(n) * 20, false, 640)
        }
        texto("Não existe botão que aumente a velocidade contratada; isto limpa caches e ajuda a achar problemas.", 11, corApagado, 240, 556, false, 640)
    }

    private func paginaHistorico() {
        let dia = formatarData(Date(), "yyyy-MM-dd")
        let hoje = app.total(dia)
        let mes = app.total(String(dia.prefix(7)))
        botao("Exportar CSV", 616, 20, 130) { [unowned self] in self.app.exportarHistorico(false) }
        botao("Exportar HTML", 756, 20, 140) { [unowned self] in self.app.exportarHistorico(true) }
        cartao("Hoje (download + upload)", formatarTamanho(hoje.0 + hoje.1), corVerde, 224, 70, 333)
        cartao("Este mês (download + upload)", formatarTamanho(mes.0 + mes.1), corAzul, 563, 70, 333)
        // 30 dias, barras empilhadas
        let r = NSRect(x: 224, y: 156, width: 672, height: 130)
        caixa(r, corPainel)
        var valores: [(Double, Double)] = []
        for i in stride(from: 29, through: 0, by: -1) {
            let d = Calendar.current.date(byAdding: .day, value: -i, to: Date()) ?? Date()
            valores.append(app.dias[formatarData(d, "yyyy-MM-dd")] ?? (0, 0))
        }
        let topo = max(1, valores.map { $0.0 + $0.1 }.max() ?? 1)
        let largura = (r.width - 24) / 30
        for (n, v) in valores.enumerated() {
            let x = r.minX + 12 + CGFloat(n) * largura
            let hd = CGFloat(v.0 / topo) * (r.height - 40)
            let hu = CGFloat(v.1 / topo) * (r.height - 40)
            corVerde.setFill()
            NSRect(x: x + 1, y: r.maxY - 8 - hd, width: largura - 3, height: hd).fill()
            corAzul.setFill()
            NSRect(x: x + 1, y: r.maxY - 8 - hd - hu, width: largura - 3, height: hu).fill()
        }
        texto(t("Últimos 30 dias  •  verde: download, azul: upload  •  topo: ") + formatarTamanho(topo), 11, corApagado, 236, 162, false, 650)
        texto("Histórico local. A contagem ocorre apenas enquanto o Netscope está aberto.", 12, corApagado, 224, 292)
        var linhas: [[String]] = []
        for chave in app.dias.keys.sorted(by: >) {
            let v = app.dias[chave]!
            let data = chave.split(separator: "-").reversed().joined(separator: "/")
            linhas.append([data, formatarTamanho(v.0), formatarTamanho(v.1), formatarTamanho(v.0 + v.1)])
        }
        lista(318, ["Dia", "Download", "Upload", "Total"], [180, 164, 164, 150], linhas)
    }

    private func paginaTeste() {
        let te = app.teste
        cartao("Download", te.down.map { formatarVelocidade($0, false) } ?? "--", corVerde, 224, 70, 220)
        cartao("Upload", te.up.map { formatarVelocidade($0, false) } ?? "--", corAzul, 450, 70, 220)
        cartao("Tempo de resposta HTTP", formatarMs(te.latencia), .white, 676, 70, 220)
        if te.rodando {
            botao("Cancelar", 224, 162, 160) { [unowned self] in self.app.teste.cancelar() }
            texto("\(t(te.fase))  " + t("Download agora") + ": ↓ \(vel(app.down))  ↑ \(vel(app.up))", 13, corLaranja, 400, 171, false, 496)
        } else {
            botao("Iniciar teste", 224, 162, 160) { [unowned self] in self.app.teste.iniciar() }
            if !te.erro.isEmpty { texto(te.erro, 12, corVermelho, 400, 171, false, 496) }
        }
        texto("Usa os servidores da Cloudflare por cerca de 20 s. Em conexões rápidas pode gastar centenas de MB ou mais.", 12, corApagado, 224, 208)
        let linhas: [[String]] = app.testes.reversed().map { $0.split(separator: ";").map(String.init) }
        lista(240, ["Quando", "Download", "Upload", "Resposta"], [200, 170, 170, 120], linhas)
    }

    private func linhaAjuste(_ y: CGFloat, _ nome: String, _ valor: String, _ acao: @escaping () -> Void) {
        let r = NSRect(x: 224, y: y, width: 672, height: 32)
        caixa(r, corPainel)
        texto(nome, 13, .white, 238, y + 8, false, 400)
        texto(valor, 13, corAzul, 640, y + 8, true, 240, centro: false)
        areas.append((r, acao))
    }

    private func paginaAjustes() {
        let sim = t("Sim"), nao = t("Não")
        var y: CGFloat = 62
        func prox() -> CGFloat { let v = y; y += 38; return v }
        linhaAjuste(prox(), "Idioma / Language", Config.ingles ? "English" : "Português (Brasil)") { [unowned self] in self.app.trocarIdioma() }
        linhaAjuste(prox(), "Unidade de velocidade", app.emBytes ? "MB/s" : "Mbps") { [unowned self] in self.app.trocarUnidade() }
        linhaAjuste(prox(), "Avisos de queda de internet", app.avisos ? sim : nao) { [unowned self] in self.app.trocarAvisos() }
        let av = Config.texto("aviso_dispositivo", "")
        linhaAjuste(prox(), "Avisos de aparelho novo", av == "sim" ? sim : (av == "nao" ? nao : t("Perguntar"))) { [unowned self] in self.app.trocarAvisoDispositivo() }
        linhaAjuste(prox(), "Identificar origem das conexões", app.identificar ? sim : nao) { [unowned self] in self.app.trocarIdentificar() }
        linhaAjuste(prox(), "Iniciar com o sistema", Autostart.ativo ? sim : nao) { [unowned self] in self.app.trocarAutostart() }
        linhaAjuste(prox(), "Mostrar overlay", app.overlay.visivel ? sim : nao) { [unowned self] in self.app.alternarOverlay() }
        linhaAjuste(prox(), "Opacidade do overlay", "−  \(Config.inteiro("overlay_opacidade", 85))%  +") { [unowned self] in self.app.mudarOpacidade() }
        linhaAjuste(prox(), "Exportar diagnóstico", "…") { [unowned self] in self.app.exportarDiagnostico() }
        linhaAjuste(prox(), "Abrir pasta de dados", "…") { [unowned self] in self.app.abrirPastaDados() }
        texto("Netscope 1.0", 12, corApagado, 224, y + 6)
        texto(t("Dados em: ") + pastaDados.path, 11, corApagado, 224, y + 26, false, 672)
        if !Arquivos.ultimaFalha.isEmpty { texto(t("Falha ao salvar dados: ") + Arquivos.ultimaFalha, 11, corVermelho, 224, y + 46, false, 672) }
    }
}

// MARK: - App

func confirmar(_ titulo: String, _ info: String = "", _ botao: String = "Confirmar") -> Bool {
    let a = NSAlert()
    a.alertStyle = .warning
    a.messageText = t(titulo)
    a.informativeText = t(info)
    a.addButton(withTitle: t("Cancelar"))
    a.addButton(withTitle: t(botao))
    NSApp.activate(ignoringOtherApps: true)
    return a.runModal() == .alertSecondButtonReturn
}

func pedirTexto(_ titulo: String, _ rotulo: String, _ padrao: String) -> String? {
    let a = NSAlert()
    a.messageText = t(titulo)
    a.informativeText = t(rotulo)
    a.addButton(withTitle: "OK")
    a.addButton(withTitle: t("Cancelar"))
    let campo = NSTextField(frame: NSRect(x: 0, y: 0, width: 300, height: 24))
    campo.stringValue = padrao
    a.accessoryView = campo
    a.window.initialFirstResponder = campo
    NSApp.activate(ignoringOtherApps: true)
    return a.runModal() == .alertFirstButtonReturn ? campo.stringValue : nil
}

func mostrarAviso(_ mensagem: String) {
    let a = NSAlert()
    a.messageText = t(mensagem)
    NSApp.activate(ignoringOtherApps: true)
    a.runModal()
}

final class App: NSObject, NSApplicationDelegate, UNUserNotificationCenterDelegate {
    var ligacoes: [Ligacao] = []
    let origens = Origens()
    var identificar = Config.bool("identificar_origem", Config.bool("identificar", false))
    var avisos = Config.bool("aviso_queda", Config.bool("avisos", true))
    var avisosBloqueados = false
    var roteador = Roteador()
    var lendoRoteador = false
    private var lendoConexoes = false
    var pagina = 0
    var down = 0.0
    var up = 0.0
    var emBytes = Config.texto("unidade", Config.bool("emBytes", false) ? "bytes" : "bits") == "bytes"
    var procurando = false
    var graficoDown: [Double] = []
    var graficoUp: [Double] = []
    var dias: [String: (Double, Double)] = [:]
    var conexao = Conexao()
    var provedor = Provedor()
    var programas: [Programa] = []
    var aparelhos: [Aparelho] = []
    var idRede = ""
    var testes: [String] = []
    var testesPorta: [[String]] = []
    var resultadosDns: [ResultadoDns] = []
    var medindoDns = false
    var wifi = WifiInfo()
    var redesVizinhas: [RedeVizinha] = []
    var escaneandoWifi = false
    var adaptadores: [InfoAdaptador] = []
    var saidaOtimizar: [String] = []
    var otimizando = false
    let qualidade = Qualidade()
    let teste = TesteVelocidade()
    let rota = Rota()
    let monitor = MonitorSites()
    let overlay = Overlay()
    let permissao = PermissaoLocal()

    private let leitor = LeitorProgramas()
    private var lendoProgramas = false
    private var consultando = false
    private var lendoAdaptadores = false
    private var assinatura: String?
    private var anterior: (interface: String, recebido: UInt64, enviado: UInt64, hora: Date)?
    private var ciclo = 0
    private var janela: NSWindow!
    private var tela: Tela!
    private var barraMenu: NSStatusItem!
    private var relogio: Timer?
    private var atividade: NSObjectProtocol?

    func applicationDidFinishLaunching(_ n: Notification) {
        for linha in lerLinhas("historico.csv") {
            let v = linha.split(separator: ";").map(String.init)
            if v.count == 3, let d = Double(v[1]), let u = Double(v[2]) { dias[v[0]] = (d, u) }
        }
        testes = lerLinhas("testes.csv").filter { $0.split(separator: ";").count == 4 }
        teste.terminou = { [unowned self] in self.guardarTeste() }
        qualidade.avisar = { [unowned self] titulo, mensagem in self.notificar(titulo, mensagem) }
        monitor.avisar = { [unowned self] titulo, alvo in self.notificar(t(titulo) + alvo, "") }
        UNUserNotificationCenter.current().delegate = self
        if avisos { pedirPermissaoDeAviso() }

        tela = Tela(self)
        rota.aoMudar = { [unowned self] in self.tela.needsDisplay = true }
        monitor.aoMudar = { [unowned self] in self.tela.needsDisplay = true }
        permissao.aoMudar = { [unowned self] in self.wifi = WifiLeitor.interface(); self.tela.needsDisplay = true }
        janela = NSWindow(contentRect: tela.frame, styleMask: [.titled, .closable, .miniaturizable], backing: .buffered, defer: false)
        janela.title = "Netscope"
        janela.isReleasedWhenClosed = false
        janela.contentView = tela
        janela.center()

        barraMenu = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        barraMenu.button?.title = "Netscope"
        construirMenu()

        if Config.bool("overlay", false) { overlay.mostrar() }
        // Evita que o App Nap atrase as medições com a janela fechada.
        atividade = ProcessInfo.processInfo.beginActivity(options: .userInitiatedAllowingIdleSystemSleep, reason: "Monitorar a rede")
        atualizar()
        let tm = Timer(timeInterval: 1, repeats: true) { [unowned self] _ in self.atualizar() }
        RunLoop.main.add(tm, forMode: .common)
        relogio = tm
        if !CommandLine.arguments.contains("--minimizado") { abrirJanela() }
    }

    func construirMenu() {
        let menu = NSMenu()
        let abrirItem = NSMenuItem(title: t("Abrir o Netscope"), action: #selector(abrirJanela), keyEquivalent: "")
        abrirItem.target = self
        menu.addItem(abrirItem)
        let ov = NSMenuItem(title: t("Mostrar overlay"), action: #selector(alternarOverlay), keyEquivalent: "")
        ov.target = self
        ov.state = overlay.visivel ? .on : .off
        menu.addItem(ov)
        menu.addItem(NSMenuItem.separator())
        let sairItem = NSMenuItem(title: t("Sair"), action: #selector(sair), keyEquivalent: "q")
        sairItem.target = self
        menu.addItem(sairItem)
        barraMenu.menu = menu
    }

    private func atualizar() {
        let visivel = janela != nil && janela.isVisible
        if ciclo % 5 == 0 { atualizarConexao() }
        lerTrafego()
        if ciclo % 2 == 0 {
            qualidade.medir(conexao.roteador)
            if pagina == 1 && visivel { lerProgramas() }
            if pagina == 2 && visivel { atualizarLigacoes() }
        }
        if pagina == 2 && identificar && visivel { origens.consultar(ligacoes) }
        if pagina == 10 && visivel && ciclo % 15 == 0 { atualizarAdaptadores() }
        if pagina == 9 && visivel && ciclo % 5 == 0 { wifi = WifiLeitor.interface() }
        monitor.passo()
        ciclo += 1
        if ciclo % 60 == 0 { salvarHistorico() }
        barraMenu.button?.title = "↓ " + formatarVelocidade(down, emBytes) + "  ↑ " + formatarVelocidade(up, emBytes)
        overlay.atualizar(down, up, qualidade.internet.atual, emBytes)
        if visivel { tela.needsDisplay = true }
    }

    private func atualizarConexao() {
        conexao = Conexao.atual(Config.texto("adaptador", "auto"))
        let agora = conexao.interface + "|" + conexao.ip + "|" + conexao.roteador
        if agora == assinatura { return }
        assinatura = agora
        aparelhos = []
        idRede = ""
        roteador = Roteador()
        consultarProvedor()
        if pagina == 5 { consultarRoteador() }
    }

    private func lerTrafego() {
        down = 0
        up = 0
        if let c = contadores(conexao.interface) {
            let agora = Date()
            if let a = anterior, a.interface == conexao.interface {
                let tempo = agora.timeIntervalSince(a.hora)
                let d = c.recebido >= a.recebido ? Double(c.recebido - a.recebido) : 0
                let u = c.enviado >= a.enviado ? Double(c.enviado - a.enviado) : 0
                let chave = formatarData(agora, "yyyy-MM-dd")
                let tt = dias[chave] ?? (0, 0)
                dias[chave] = (tt.0 + d, tt.1 + u)
                if tempo > 0 && tempo < 10 { down = d / tempo; up = u / tempo }
            }
            anterior = (conexao.interface, c.recebido, c.enviado, agora)
        } else {
            anterior = nil
        }
        graficoDown.append(down)
        graficoUp.append(up)
        if graficoDown.count > 90 { graficoDown.removeFirst(); graficoUp.removeFirst() }
    }

    // prefixo: "2026-12-01" para um dia, "2026-12" para um mês.
    func total(_ prefixo: String) -> (Double, Double) {
        var s = (0.0, 0.0)
        for (chave, v) in dias where chave.hasPrefix(prefixo) { s.0 += v.0; s.1 += v.1 }
        return s
    }

    private func salvarHistorico() {
        gravarLinhas("historico.csv", dias.keys.sorted().map { "\($0);\(dias[$0]!.0);\(dias[$0]!.1)" })
    }

    private func guardarTeste() {
        guard let d = teste.down, let u = teste.up else { return }
        testes.append([formatarData(Date(), "dd/MM/yyyy HH:mm"), formatarVelocidade(d, false),
                       formatarVelocidade(u, false), formatarMs(teste.latencia)].joined(separator: ";"))
        if testes.count > 50 { testes.removeFirst() }
        gravarLinhas("testes.csv", testes)
    }

    func consultarProvedor() {
        if consultando { return }
        consultando = true
        provedor = Provedor()
        let pedida = assinatura
        Provedor.consultar { [unowned self] p in
            self.consultando = false
            if pedida != self.assinatura { self.consultarProvedor() }
            else { self.provedor = p; self.tela?.needsDisplay = true }
        }
    }

    func abrir(_ n: Int) {
        pagina = n
        tela.zerarRolagem()
        if n == 1 { lerProgramas() }
        if n == 2 { atualizarLigacoes() }
        if n == 3 && aparelhos.isEmpty { procurarAparelhos() }
        if n == 5 && roteador.endereco.isEmpty { consultarRoteador() }
        if n == 9 { escanearWifi() }
        if n == 10 { atualizarAdaptadores() }
    }

    private func atualizarLigacoes() {
        if lendoConexoes { return }
        lendoConexoes = true
        DispatchQueue.global(qos: .utility).async {
            let l = lerLigacoes()
            DispatchQueue.main.async {
                self.ligacoes = l
                self.lendoConexoes = false
                self.tela.needsDisplay = true
            }
        }
    }

    private func atualizarAdaptadores() {
        if lendoAdaptadores { return }
        lendoAdaptadores = true
        DispatchQueue.global(qos: .utility).async {
            let l = Adaptadores.listar()
            DispatchQueue.main.async {
                self.adaptadores = l
                self.lendoAdaptadores = false
                self.tela.needsDisplay = true
            }
        }
    }

    func escolherAdaptador(_ bsd: String) {
        Config.definir("adaptador", bsd)
        anterior = nil
        assinatura = nil
        graficoDown = []
        graficoUp = []
        atualizarConexao()
        atualizarAdaptadores()
    }

    func consultarRoteador() {
        if lendoRoteador { return }
        lendoRoteador = true
        let c = conexao
        DispatchQueue.global(qos: .userInitiated).async {
            let r = Roteador.consultar(c)
            DispatchQueue.main.async {
                self.lendoRoteador = false
                if c.roteador == self.conexao.roteador && c.interface == self.conexao.interface { self.roteador = r }
                else if self.pagina == 5 { self.consultarRoteador() }
                self.tela?.needsDisplay = true
            }
        }
    }

    func abrirPainelRoteador() {
        var endereco = in_addr()
        let gateway = conexao.roteador
        var url = "http://\(gateway)/"
        if roteador.endereco == gateway && !roteador.painel.isEmpty { url = roteador.painel }
        if inet_pton(AF_INET, gateway, &endereco) == 1, let u = URL(string: url) {
            NSWorkspace.shared.open(u)
        } else {
            mostrarAviso("Nenhum roteador encontrado nesta conexão.")
        }
    }

    func removerPorta(_ p: Porta) {
        let r = roteador
        if lendoRoteador || r.endereco != conexao.roteador { return }
        let a = NSAlert()
        a.alertStyle = .warning
        a.messageText = (Config.ingles ? "Remove port " : "Remover a porta ") + "\(p.externa) \(p.protocolo)?"
        a.informativeText = "\(p.descricao) → \(p.destino). " + t("O programa ou aparelho que usa essa porta pode parar de receber conexões, ou criá-la de novo.")
        a.addButton(withTitle: t("Cancelar"))
        a.addButton(withTitle: t("Remover"))
        if a.runModal() != .alertSecondButtonReturn { return }
        if lendoRoteador || r.endereco != conexao.roteador { return }
        DispatchQueue.global(qos: .userInitiated).async {
            let ok = r.remover(p)
            DispatchQueue.main.async {
                if !ok { mostrarAviso("O roteador recusou a remoção. Use o painel dele.") }
                self.consultarRoteador()
            }
        }
    }

    // ---- avisos ----
    private func pedirPermissaoDeAviso() {
        UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound]) { permitido, _ in
            DispatchQueue.main.async { self.avisosBloqueados = !permitido }
        }
    }

    func notificar(_ titulo: String, _ mensagem: String, _ sempre: Bool = false) {
        if !avisos && !sempre { return }
        let conteudo = UNMutableNotificationContent()
        conteudo.title = t(titulo)
        conteudo.body = t(mensagem)
        conteudo.sound = .default
        UNUserNotificationCenter.current().add(UNNotificationRequest(identifier: UUID().uuidString, content: conteudo, trigger: nil))
        if avisosBloqueados { NSSound.beep() }
    }

    func userNotificationCenter(_ center: UNUserNotificationCenter, willPresent notification: UNNotification,
                                withCompletionHandler completionHandler: @escaping (UNNotificationPresentationOptions) -> Void) {
        completionHandler([.banner, .sound])
    }

    func userNotificationCenter(_ center: UNUserNotificationCenter, didReceive response: UNNotificationResponse,
                                withCompletionHandler completionHandler: @escaping () -> Void) {
        DispatchQueue.main.async { self.abrirJanela() }
        completionHandler()
    }

    // ---- ajustes ----
    func trocarAvisos() {
        avisos.toggle()
        Config.definir("aviso_queda", avisos)
        if avisos { pedirPermissaoDeAviso() }
    }

    func trocarAvisoDispositivo() {
        let v = Config.texto("aviso_dispositivo", "")
        Config.definir("aviso_dispositivo", v == "" ? "sim" : (v == "sim" ? "nao" : ""))
        if v == "" { pedirPermissaoDeAviso() }
    }

    func trocarIdentificar() {
        identificar.toggle()
        Config.definir("identificar_origem", identificar)
    }

    func trocarUnidade() {
        emBytes.toggle()
        Config.definir("unidade", emBytes ? "bytes" : "bits")
    }

    func trocarIdioma() {
        Config.definirIdioma(!Config.ingles)
        construirMenu()
        tela.needsDisplay = true
    }

    func trocarAutostart() {
        if !Autostart.definir(!Autostart.ativo) { mostrarAviso("Não foi possível abrir: " + Autostart.arquivo.path) }
    }

    @objc func alternarOverlay() {
        if overlay.visivel { overlay.ocultar(); Config.definir("overlay", false) }
        else { overlay.mostrar(); Config.definir("overlay", true) }
        construirMenu()
        tela?.needsDisplay = true
    }

    func mudarOpacidade() {
        // Clique na metade esquerda diminui; na direita aumenta.
        let p = tela.convert(NSApp.currentEvent?.locationInWindow ?? .zero, from: nil)
        var v = Config.inteiro("overlay_opacidade", 85)
        v += p.x < 770 ? -10 : 10
        v = min(100, max(30, v))
        Config.definir("overlay_opacidade", v)
        overlay.opacidade(v)
    }

    func abrirPastaDados() {
        try? FileManager.default.createDirectory(at: pastaDados, withIntermediateDirectories: true)
        NSWorkspace.shared.open(pastaDados)
    }

    // ---- dispositivos ----
    func procurarAparelhos() {
        if procurando { return }
        procurando = true
        let c = conexao
        DispatchQueue.global(qos: .userInitiated).async {
            let v = Dispositivos.procurar(c)
            DispatchQueue.main.async {
                self.procurando = false
                if c.interface == self.conexao.interface && c.ip == self.conexao.ip {
                    self.aparelhos = v.lista
                    self.idRede = v.idRede
                    if v.novos > 0 { self.avisarNovos(v.novos) }
                }
                self.tela.needsDisplay = true
            }
        }
    }

    private func avisarNovos(_ quantidade: Int) {
        let titulo = "Novo dispositivo na rede"
        let msg = quantidade == 1 ? "Um dispositivo novo foi encontrado na última busca."
            : "\(quantidade) " + t("dispositivos novos foram encontrados na última busca.")
        var modo = Config.texto("aviso_dispositivo", "")
        if modo == "" {
            let ativar = confirmar("Novo dispositivo na rede", "Foram encontrados dispositivos novos. Deseja receber avisos depois de cada busca?", "Sim")
            modo = ativar ? "sim" : "nao"
            Config.definir("aviso_dispositivo", modo)
            if ativar { pedirPermissaoDeAviso() }
        }
        if modo == "sim" { notificar(titulo, msg, true) }
    }

    func renomearAparelho(_ n: Int) {
        guard n >= 0, n < aparelhos.count, !idRede.isEmpty else { return }
        let a = aparelhos[n]
        guard let texto = pedirTexto("Apelido do aparelho", "Deixe vazio para apagar o apelido.", a.apelido) else { return }
        let limpo = limparCampo(texto)
        let id = idRede
        aparelhos[n].apelido = limpo
        DispatchQueue.global(qos: .utility).async { Dispositivos.definirApelido(id, a.chave, limpo) }
    }

    func limparInventario() {
        if !confirmar("Apagar o histórico local de dispositivos vistos?", "", "Apagar") { return }
        let id = idRede
        aparelhos = []
        DispatchQueue.global(qos: .utility).async { Dispositivos.limpar(id) }
    }

    // ---- DNS e ferramentas ----
    func medirDns() {
        if medindoDns { return }
        medindoDns = true
        DispatchQueue.global(qos: .userInitiated).async {
            let r = AnalisadorDns.medir()
            DispatchQueue.main.async {
                self.resultadosDns = r
                self.medindoDns = false
                self.tela.needsDisplay = true
            }
        }
    }

    func novoTraceroute() {
        if rota.rodando { mostrarAviso("Já existe um traceroute em andamento. Cancele-o primeiro."); return }
        guard let d = pedirTexto("Traceroute", "Destino (nome ou IP):", "1.1.1.1") else { return }
        rota.iniciar(d.trimmingCharacters(in: .whitespacesAndNewlines))
    }

    func novoTestePorta() {
        guard let entrada = pedirTexto("Teste de porta", "Endereço e porta (exemplo: example.com:443):", "example.com:443") else { return }
        guard let (host, porta) = Entrada.hostEPorta(entrada) else {
            mostrarAviso("Use o formato endereço:porta, com porta de 1 a 65535.")
            return
        }
        DispatchQueue.global(qos: .userInitiated).async {
            let inicio = Date()
            let r = TestePorta.conectar(host, porta, 3000)
            let ms = Date().timeIntervalSince(inicio) * 1000
            DispatchQueue.main.async {
                self.testesPorta.append([formatarData(Date(), "HH:mm:ss"), "\(host):\(porta)", t(TestePorta.texto(r)), formatarMs(ms)])
                if self.testesPorta.count > 20 { self.testesPorta.removeFirst() }
                self.tela.needsDisplay = true
            }
        }
    }

    func novoSite() {
        guard let s = pedirTexto("Monitor de sites", "Endereço (https://exemplo.com ou exemplo.com):", "") else { return }
        if !monitor.adicionar(s) { mostrarAviso("Endereço inválido, repetido ou limite de 20 atingido.") }
    }

    func removerSite(_ n: Int) {
        guard n >= 0, n < monitor.sites.count else { return }
        if confirmar("Remover do monitor: " + monitor.sites[n].alvo, "", "Remover") { monitor.remover(n) }
    }

    // ---- Wi-Fi ----
    func escanearWifi() {
        if permissao.pendente { permissao.pedir() }
        wifi = WifiLeitor.interface()
        if escaneandoWifi || !wifi.disponivel { return }
        escaneandoWifi = true
        DispatchQueue.global(qos: .utility).async {
            let r = WifiLeitor.redes()
            DispatchQueue.main.async {
                self.redesVizinhas = r
                self.escaneandoWifi = false
                self.tela.needsDisplay = true
            }
        }
    }

    // ---- otimizar ----
    func otimizarAgora() {
        if otimizando { return }
        otimizando = true
        saidaOtimizar = ["Otimizando..."]
        DispatchQueue.global(qos: .userInitiated).async {
            let l = Otimizar.agora()
            DispatchQueue.main.async {
                self.saidaOtimizar = l
                self.otimizando = false
                self.tela.needsDisplay = true
            }
        }
    }

    func renovarIp() {
        if otimizando || conexao.interface.isEmpty { return }
        if !confirmar("Renovar IP (DHCP)", "Renovar o IP derruba a conexão por alguns segundos. Continuar?", "Continuar") { return }
        otimizando = true
        let bsd = conexao.interface
        DispatchQueue.global(qos: .userInitiated).async {
            let r = Otimizar.renovarIp(bsd)
            DispatchQueue.main.async {
                self.saidaOtimizar = [r.1]
                self.otimizando = false
                self.tela.needsDisplay = true
            }
        }
    }

    func abrirAjustesRede() {
        if let u = URL(string: "x-apple.systempreferences:com.apple.Network-Settings.extension") { NSWorkspace.shared.open(u) }
    }

    // ---- exportações ----
    private func salvarComo(_ nome: String, _ conteudo: String, _ emHtml: ((String) -> String)? = nil) {
        let painel = NSSavePanel()
        painel.nameFieldStringValue = nome
        NSApp.activate(ignoringOtherApps: true)
        if painel.runModal() != .OK { return }
        guard let url = painel.url else { return }
        do {
            let saida = (url.pathExtension.lowercased() == "html" ? emHtml?(conteudo) : nil) ?? conteudo
            try saida.write(to: url, atomically: true, encoding: .utf8)
            mostrarAviso(t("Exportado em: ") + url.path)
        } catch {
            mostrarAviso(t("Falha ao salvar dados: ") + error.localizedDescription)
        }
    }

    func exportarDiagnostico() {
        mostrarAviso("O diagnóstico faz alguns testes de rede e leva alguns segundos. Clique em OK e aguarde.")
        let c = conexao
        let q = qualidade.quedas
        DispatchQueue.global(qos: .userInitiated).async {
            let texto = Diagnostico.montar(c, q)
            DispatchQueue.main.async {
                self.salvarComo("diagnostico.txt", texto, { Diagnostico.emHtml($0) })
            }
        }
    }

    func exportarHistorico(_ html: Bool) {
        let chaves = dias.keys.sorted()
        var meses: [String: (Double, Double)] = [:]
        for k in chaves { let m = String(k.prefix(7)); let v = dias[k]!; let a = meses[m] ?? (0, 0); meses[m] = (a.0 + v.0, a.1 + v.1) }
        if html {
            func esc(_ s: String) -> String { s.replacingOccurrences(of: "&", with: "&amp;").replacingOccurrences(of: "<", with: "&lt;").replacingOccurrences(of: ">", with: "&gt;") }
            var h = "<!doctype html><meta charset=\"utf-8\"><title>" + esc(t("Relatório de tráfego do Netscope")) + "</title><h1>" + esc(t("Relatório de tráfego do Netscope")) + "</h1>"
            h += "<table border=\"1\" cellpadding=\"4\"><thead><tr><th>" + esc(t("Dia")) + "</th><th>" + esc(t("Bytes baixados")) + "</th><th>" + esc(t("Bytes enviados")) + "</th><th>" + esc(t("Bytes totais")) + "</th></tr></thead><tbody>"
            for k in chaves { let v = dias[k]!; h += "<tr><td>\(esc(k))</td><td>\(Int(v.0))</td><td>\(Int(v.1))</td><td>\(Int(v.0 + v.1))</td></tr>" }
            h += "</tbody></table><p>" + esc(t("Este mês")) + "</p><table border=\"1\" cellpadding=\"4\"><tbody>"
            for k in meses.keys.sorted() { let v = meses[k]!; h += "<tr><td>\(esc(k))</td><td>\(Int(v.0))</td><td>\(Int(v.1))</td><td>\(Int(v.0 + v.1))</td></tr>" }
            h += "</tbody></table>"
            salvarComo("historico.html", h)
        } else {
            var c = "dia;bytes_baixados;bytes_enviados;bytes_totais\n"
            for k in chaves { let v = dias[k]!; c += "\(k);\(Int(v.0));\(Int(v.1));\(Int(v.0 + v.1))\n" }
            c += "\nmes;bytes_baixados;bytes_enviados;bytes_totais\n"
            for k in meses.keys.sorted() { let v = meses[k]!; c += "\(k);\(Int(v.0));\(Int(v.1));\(Int(v.0 + v.1))\n" }
            salvarComo("historico.csv", c)
        }
    }

    private func lerProgramas() {
        if lendoProgramas { return }
        lendoProgramas = true
        let leitor = self.leitor
        leitor.fila.async {
            let l = leitor.ler()
            DispatchQueue.main.async {
                self.programas = l
                self.lendoProgramas = false
                self.tela.needsDisplay = true
            }
        }
    }

    @objc func abrirJanela() {
        NSApp.activate(ignoringOtherApps: true)
        janela.makeKeyAndOrderFront(nil)
        tela.needsDisplay = true
    }
    @objc private func sair() { NSApp.terminate(nil) }

    func applicationShouldHandleReopen(_ a: NSApplication, hasVisibleWindows: Bool) -> Bool {
        abrirJanela()
        return true
    }

    func applicationWillTerminate(_ n: Notification) {
        rota.cancelar()
        teste.cancelar()
        salvarHistorico()
        qualidade.salvar()
    }
}

let aplicativo = NSApplication.shared
let delegado = App()
aplicativo.delegate = delegado
aplicativo.setActivationPolicy(.accessory) // fica na barra de menus, sem ícone no Dock
aplicativo.run()

