import Cocoa
import SystemConfiguration
import Darwin

// MARK: - Utilidades

let pastaDados: URL = {
    let base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
    return base.appendingPathComponent("Netscope", isDirectory: true)
}()

func lerLinhas(_ nome: String) -> [String] {
    guard let s = try? String(contentsOf: pastaDados.appendingPathComponent(nome), encoding: .utf8) else { return [] }
    return s.split(separator: "\n").map(String.init)
}

func gravarLinhas(_ nome: String, _ linhas: [String]) {
    try? FileManager.default.createDirectory(at: pastaDados, withIntermediateDirectories: true)
    try? linhas.joined(separator: "\n").write(to: pastaDados.appendingPathComponent(nome), atomically: true, encoding: .utf8)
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

func executarComTimeout(_ caminho: String, _ argumentos: [String], _ milissegundos: Int) -> String {
    let p = Process()
    p.executableURL = URL(fileURLWithPath: caminho)
    p.arguments = argumentos
    let saida = Pipe()
    p.standardOutput = saida
    p.standardError = FileHandle.nullDevice
    let pronto = DispatchSemaphore(value: 0)
    p.terminationHandler = { _ in pronto.signal() }
    do { try p.run() } catch { return "" }
    if pronto.wait(timeout: .now() + .milliseconds(milissegundos)) == .timedOut {
        p.terminate()
        _ = pronto.wait(timeout: .now() + .seconds(1))
        return ""
    }
    let dados = saida.fileHandleForReading.readDataToEndOfFile()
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

enum Idioma {
    static var ingles: Bool {
        if let salvo = UserDefaults.standard.string(forKey: "idioma") {
            if salvo == "en" { return true }
            if salvo == "pt-BR" { return false }
        }
        return Locale.preferredLanguages.first?.lowercased().hasPrefix("en") ?? false
    }
    static func alternar() { UserDefaults.standard.set(ingles ? "pt-BR" : "en", forKey: "idioma") }
    static func t(_ s: String) -> String {
        guard ingles else { return s }
        return [
            "Visão geral":"Overview","Programas":"Applications","Dispositivos":"Devices","Mapa de rede":"Network Map","Qualidade":"Quality","Histórico":"History","Teste de velocidade":"Speed Test","Analisador DNS":"DNS Analyzer",
            "Download agora":"Current download","Upload agora":"Current upload","Baixado hoje":"Downloaded today","Enviado hoje":"Uploaded today","SEU PROVEDOR":"YOUR PROVIDER","Conexão":"Connection","Tipo":"Type","IP local":"Local IP","Roteador":"Router","DNS":"DNS","Endereço MAC":"MAC address",
            "Unidade: MB/s":"Units: MB/s","Unidade: Mbps":"Units: Mbps","Abrir overlay":"Show overlay","Fechar overlay":"Hide overlay","Este computador":"This computer","Mapa lógico da rede local. As ligações mostram papéis e não a topologia física.":"Logical map of the local network. Links show roles, not physical topology.",
            "Procurar aparelhos":"Scan devices","Procurando...":"Scanning...","Nome":"Name","Observação":"Notes","Programa":"Application","Download":"Download","Upload":"Upload","Total medido":"Measured total","Conexões":"Connections",
            "Exportar CSV":"Export CSV","Comparar resolvedores":"Compare resolvers","Medindo...":"Measuring...","Resolvedor":"Resolver","Mediana":"Median","Amostras":"Samples","Resposta":"Answer","Falha/timeout":"Failure/timeout",
            "Cancelar":"Cancel","Iniciar teste":"Start test","Nenhuma queda registrada.":"No outages recorded.","Queda começou":"Outage started","Duração":"Duration","Provável origem":"Likely source","Hoje (download + upload)":"Today (download + upload)","Este mês (download + upload)":"This month (download + upload)",
            "Consulta example.com três vezes e mostra a mediana. Nenhuma configuração DNS do Mac é alterada.":"Queries example.com three times and shows the median. macOS DNS settings are not changed.",
            "Cloudflare e Google usam DNS sobre HTTPS. Latência varia com cache e rota; não escolha com base numa única execução.":"Cloudflare and Google use DNS over HTTPS. Latency varies with cache and route; do not choose based on one run.",
            "IP público: ":"Public IP: ","Região aproximada do IP: ":"Approximate IP region: ","Últimos 90 s  •  verde: download, azul: upload  •  topo: ":"Last 90 s  •  green: download, blue: upload  •  top: ",
            "Este PC":"This computer","Estado":"Status","Primeira / última observação":"First / last seen","Novo":"New","Visto anteriormente (offline)":"Previously seen (offline)",
            "Roteador: ":"Router: ","   •   perda até o roteador: ":"   •   loss to router: ","   (pode estar bloqueando ping)":"   (may be blocking ping)",
            "Últimas 60 medidas  •  verde: internet, laranja: roteador, vermelho: sem resposta  •  topo: ":"Last 60 samples  •  green: internet, orange: router, red: no reply  •  top: ","sem retorno registrado":"no return recorded",
            "Jitter":"Jitter","Média":"Average","Perda":"Loss","Ping (1.1.1.1)":"Ping (1.1.1.1)","Tempo de resposta HTTP":"HTTP response time","Quando":"When","Dia":"Day","Total":"Total",
            "Conta apenas enquanto o Netscope está aberto e inclui o tráfego na rede local.":"Counts while Netscope is open and includes local network traffic.",
            "Usa os servidores da Cloudflare por cerca de 20 s. Em conexões rápidas pode gastar centenas de MB ou mais.":"Uses Cloudflare servers for about 20 seconds. Fast connections may use hundreds of MB or more.",
            "Dados de rede por processo do macOS. A atribuição depende do sistema e pode não separar todo tráfego UDP/QUIC.":"Per-process network data from macOS. Attribution depends on the system and may not separate all UDP/QUIC traffic.",
            "Mapa lógico da rede local. A busca cobre no máximo 254 endereços; não representa a topologia física.":"Logical map of the local network. The scan checks at most 254 addresses; it does not show physical topology.",
            "Medindo latência...":"Measuring latency...","Testando download...":"Testing download...","Testando upload...":"Testing upload...","O teste não foi concluído. Verifique sua conexão e tente novamente.":"The test did not finish. Check your connection and try again.",
            "Consultar":"Refresh","Exportar diagnóstico":"Export diagnostics","Role para ver os ":"Scroll to view ",
            "Ping bloqueado por permissões":"ICMP blocked by permissions","Sem retorno registrado":"No return recorded",
            "Dispositivo novo encontrado":"New device found","Deseja receber notificações quando novas buscas encontrarem dispositivos?":"Would you like notifications when future scans find new devices?",
            "Ativar":"Enable","Agora não":"Not now","Um dispositivo novo foi encontrado na última busca.":"A new device was found during the last scan.",
            "Idioma salvo":"Language saved","Os rótulos da interface foram atualizados.":"Interface labels were refreshed.",
            "Limpar histórico":"Clear history","Apagar o histórico local de dispositivos vistos?":"Delete the local history of discovered devices?",
            "Avisos de novos dispositivos":"New device alerts","Avisos ativados.":"Alerts enabled.","Avisos desativados.":"Alerts disabled.",
            "Exportar relatório":"Export report","Consulta example.com três vezes e mostra a mediana. O cache pode afetar as amostras; nenhuma configuração DNS é alterada.":"Queries example.com three times and shows the median. Cache may affect samples; system DNS settings are not changed.",
            "Período":"Period","Bytes baixados":"Download bytes","Bytes enviados":"Upload bytes","Bytes totais":"Total bytes"," (mês)":" (month)",
            "Relatório de tráfego do Netscope":"Netscope traffic report","Histórico local. A contagem ocorre apenas enquanto o Netscope está aberto.":"Local history. Counts are collected only while Netscope is running.",
            "Indisponível":"Not available","Acessível":"Reachable","Sem resposta ICMP / tempo esgotado":"No ICMP reply / timed out","HTTPS falhou / tempo esgotado":"HTTPS failed / timed out","HTTPS acessível":"HTTPS reachable",
            "Bloqueado por permissões":"Blocked by permissions","Diagnóstico de rede do Netscope":"Netscope network diagnostics","Gerado (horário local): ":"Generated (local time): ",
            "Interface: ":"Interface: ","Estado do link: ":"Link status: ","Ativo":"Active","Endereço local: ":"Local address: ","Gateway: ":"Gateway: ","DNS configurado: ":"Configured DNS: ",
            "ICMP do gateway: ":"Gateway ICMP: ","ICMP externo (1.1.1.1): ":"External ICMP (1.1.1.1): ","HTTPS (example.com): ":"HTTPS (example.com): ",
            "Falha de ICMP isolada não significa que a internet está indisponível. O IP público e nomes dos dispositivos foram omitidos.":"ICMP failure alone does not mean internet is unavailable. Public IP and device names are omitted.",
            " itens":" items","  agora: ":"  now: ",
            "Sem conexão":"No connection","Outra (VPN, celular etc.)":"Other (VPN, mobile, etc.)","Cabo (Ethernet)":"Ethernet","Consultando...":"Checking...","Não foi possível identificar":"Could not identify",
            "Sem rede local":"No local network","Provedor / internet (roteador respondia)":"ISP / internet (router replied)","Rede local (roteador sem resposta)":"Local network (router did not reply)","Origem não identificada":"Cause not identified",
            "MAC privado (comum em celulares)":"Private MAC (common on mobile devices)","(sem nome)":"(unnamed)","Abrir o Netscope":"Open Netscope","Sair":"Quit"
        ][s] ?? s
    }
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

    static func atual() -> Conexao {
        var c = Conexao()
        guard let global = SCDynamicStoreCopyValue(nil, "State:/Network/Global/IPv4" as CFString) as? [String: Any],
              let principal = global["PrimaryInterface"] as? String else { return c }
        c.interface = principal
        c.nome = principal
        c.tipo = "Outra (VPN, celular etc.)"
        c.roteador = global["Router"] as? String ?? ""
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

    private static func textoIP(_ p: UnsafeMutablePointer<sockaddr>) -> String {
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

    private static func pingar(_ destino: String) -> Double? {
        if destino.isEmpty { return nil }
        let s = executar("/sbin/ping", ["-n", "-c", "1", "-W", "1000", destino])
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
        }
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

// MARK: - Dispositivos

struct Aparelho {
    var ordem: UInt32
    var ip: String
    var mac: String
    var nome = ""
    var nota = ""
    var primeiraObservacao = ""
    var ultimaObservacao = ""
}

struct ResultadoDNS {
    var provedor: String
    var mediana: Double?
    var amostras: Int
    var endereco: String
    var erro: String
}

enum AnalisadorDNS {
    static func medir(_ nome: String, concluir: @escaping ([ResultadoDNS]) -> Void) {
        let endpoints: [(String, String?)] = [("Sistema", nil), ("Cloudflare", "https://cloudflare-dns.com/dns-query"), ("Google", "https://dns.google/resolve")]
        let grupo = DispatchGroup()
        let trava = NSLock()
        var resultados: [ResultadoDNS] = []
        for (provedor, base) in endpoints {
            grupo.enter()
            DispatchQueue.global(qos: .utility).async {
                var tempos: [Double] = [], endereco = "", erro = ""
                for _ in 0..<3 {
                    let inicio = Date()
                    do {
                        if let base = base {
                            var componentes = URLComponents(string: base)!
                            componentes.queryItems = [URLQueryItem(name: "name", value: nome), URLQueryItem(name: "type", value: "A")]
                            var pedido = URLRequest(url: componentes.url!)
                            if base.contains("cloudflare") { pedido.setValue("application/dns-json", forHTTPHeaderField: "Accept") }
                            pedido.timeoutInterval = 3
                            let sem = DispatchSemaphore(value: 0)
                            var falha: Error?
                            URLSession.shared.dataTask(with: pedido) { data, _, error in
                                if let error = error { falha = error }
                                else if let data = data, let objeto = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
                                        let respostas = objeto["Answer"] as? [[String: Any]], let primeira = respostas.first,
                                        let valor = primeira["data"] as? String { endereco = valor }
                                sem.signal()
                            }.resume()
                            if sem.wait(timeout: .now() + 3) == .timedOut { throw NSError(domain: "DNS", code: 1) }
                            if let falha = falha { throw falha }
                            if endereco.isEmpty { throw NSError(domain: "DNS", code: 2) }
                        } else {
                            let texto = executarComTimeout("/usr/bin/dscacheutil", ["-q", "host", "-a", "name", nome], 2500)
                            endereco = texto.split(separator: "\n").first(where: { $0.hasPrefix("ip_address: ") }).map { String($0.dropFirst(12)) } ?? ""
                            if endereco.isEmpty { throw NSError(domain: "DNS", code: 2) }
                        }
                        tempos.append(Date().timeIntervalSince(inicio) * 1000)
                    } catch { erro = "Falha de resolução ou timeout" }
                }
                let ordenados = tempos.sorted()
                let mediana = ordenados.isEmpty ? nil : ordenados[ordenados.count / 2]
                trava.lock(); resultados.append(ResultadoDNS(provedor: provedor, mediana: mediana, amostras: tempos.count, endereco: endereco, erro: erro)); trava.unlock()
                grupo.leave()
            }
        }
        grupo.notify(queue: .main) { concluir(resultados.sorted { $0.provedor < $1.provedor }) }
    }
}

enum Dispositivos {
    static func numero(_ ip: String) -> UInt32? {
        let p = ip.split(separator: ".").compactMap { UInt32($0) }
        if p.count != 4 || p.contains(where: { $0 > 255 }) { return nil }
        return (p[0] << 24) | (p[1] << 16) | (p[2] << 8) | p[3]
    }
    static func texto(_ n: UInt32) -> String { "\(n >> 24).\((n >> 16) & 255).\((n >> 8) & 255).\(n & 255)" }

    // No máximo 254 endereços. Não usar na thread principal.
    static func procurar(_ c: Conexao) -> [Aparelho] {
        guard let meu = numero(c.ip), let mascaraReal = numero(c.mascara) else { return [] }
        // Respeita a máscara real da interface. Limita a descoberta a 254
        // endereços para não disparar varreduras enormes em redes corporativas.
        let rede = meu & mascaraReal
        let fim = rede | ~mascaraReal
        let inicio = rede &+ 1
        if fim <= inicio { return [] }
        let limite = min(fim, inicio &+ 254)

        // Um pacote UDP para cada endereço faz o macOS descobrir quem está na rede.
        let s = socket(AF_INET, SOCK_DGRAM, 0)
        if s >= 0 {
            for _ in 0..<2 {
                for a in inicio..<limite where a != meu {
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

        var achados: [UInt32: Aparelho] = [:]
        for linha in executar("/usr/sbin/arp", ["-an", "-i", c.interface]).split(separator: "\n") {
            let partes = linha.split(separator: " ").map(String.init)
            if partes.count < 4 { continue }
            let ip = partes[1].trimmingCharacters(in: CharacterSet(charactersIn: "()"))
            let octetos = partes[3].split(separator: ":").map(String.init)
            guard let n = numero(ip), n >= inicio, n < limite, n != meu, octetos.count == 6 else { continue }
            let mac = octetos.map { $0.count == 1 ? "0" + $0 : $0 }.joined(separator: ":").uppercased()
            guard let primeiro = UInt8(mac.prefix(2), radix: 16), primeiro & 1 == 0, mac != "00:00:00:00:00:00" else { continue }
            achados[n] = novo(n, mac, c.roteador)
        }
        var eu = novo(meu, c.mac, c.roteador)
        eu.nota = "Este computador"
        eu.nome = Host.current().localizedName ?? ""
        achados[meu] = eu
        var lista = achados.values.sorted { $0.ordem < $1.ordem }
        nomear(&lista)
        return lista
    }

    private static func novo(_ n: UInt32, _ mac: String, _ roteador: String) -> Aparelho {
        var a = Aparelho(ordem: n, ip: texto(n), mac: mac)
        if a.ip == roteador { a.nota = "Roteador" }
        else if mac.count > 1 && "26AE".contains(mac[mac.index(after: mac.startIndex)]) { a.nota = "MAC privado (comum em celulares)" }
        return a
    }

    private static func nomear(_ lista: inout [Aparelho]) {
        let trava = NSLock()
        var nomes: [String: String] = [:]
        let grupo = DispatchGroup()
        for a in lista where a.nome.isEmpty {
            let ip = a.ip
            DispatchQueue.global(qos: .utility).async(group: grupo) {
                if let n = nomeDe(ip) {
                    trava.lock()
                    nomes[ip] = n
                    trava.unlock()
                }
            }
        }
        _ = grupo.wait(timeout: .now() + 4)
        trava.lock()
        for i in lista.indices {
            if let n = nomes[lista[i].ip] { lista[i].nome = n }
        }
        trava.unlock()
    }

    private static func nomeDe(_ ip: String) -> String? {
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
    private var rodada = 0
    private let bloco = Data(count: 4_194_304)

    func iniciar() {
        if rodando { return }
        rodando = true
        down = nil; up = nil; latencia = nil
        erro = ""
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
        pedido.timeoutInterval = 3
        let antes = Date()
        URLSession.shared.dataTask(with: pedido) { _, _, falha in
            let ms = Date().timeIntervalSince(antes) * 1000
            DispatchQueue.main.async {
                if minha != self.rodada { return }
                if falha == nil { self.latencia = min(self.latencia ?? ms, ms) }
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
            if down == nil || up == nil { erro = "O teste não foi concluído. Verifique sua conexão e tente novamente." }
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
        if falha != nil {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.3) {
                if s === self.sessao { self.novaTarefa(s) }
            }
        } else {
            novaTarefa(s)
        }
    }
}

// MARK: - Tela (mesmo desenho da versão Windows)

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
let paginas = ["Visão geral", "Programas", "Mapa de rede", "Qualidade", "Histórico", "Teste de velocidade", "Analisador DNS"]

func texto(_ s: String, _ tam: CGFloat, _ cor: NSColor, _ x: CGFloat, _ y: CGFloat,
           _ negrito: Bool = false, _ largura: CGFloat = 700, centro: Bool = false) {
    let s = Idioma.t(s)
    let estilo = NSMutableParagraphStyle()
    estilo.lineBreakMode = .byTruncatingTail
    estilo.alignment = centro ? .center : .left
    let atributos: [NSAttributedString.Key: Any] = [
        .font: NSFont.monospacedDigitSystemFont(ofSize: tam, weight: negrito ? .semibold : .regular),
        .foregroundColor: cor, .paragraphStyle: estilo]
    (s as NSString).draw(in: NSRect(x: x, y: y, width: largura, height: tam * 1.6), withAttributes: atributos)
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
    let passo = (r.width - 24) / CGFloat(pontos - 1)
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

    private func vel(_ v: Double) -> String { formatarVelocidade(v, app.emBytes) }

    private func botao(_ s: String, _ x: CGFloat, _ y: CGFloat, _ w: CGFloat, _ acao: @escaping () -> Void) {
        let s = Idioma.t(s)
        let r = NSRect(x: x, y: y, width: w, height: 34)
        caixa(r, corBotao)
        texto(s, 13, .white, x, y + 8, true, w, centro: true)
        areas.append((r, acao))
    }

    private func lista(_ y: CGFloat, _ titulos: [String], _ larguras: [CGFloat], _ linhas: [[String]]) {
        var x: CGFloat = 236
        for (c, t) in titulos.enumerated() {
            texto(t, 12, corApagado, x, y, true, larguras[c])
            x += larguras[c]
        }
        let cabem = Int((586 - y - 24) / 28)
        rolagem = min(rolagem, max(0, linhas.count - cabem))
        for n in 0..<cabem where n + rolagem < linhas.count {
            let ly = y + 24 + CGFloat(n) * 28
            if n % 2 == 0 {
                corPainel.setFill()
                NSRect(x: 224, y: ly, width: 672, height: 28).fill()
            }
            x = 236
            for (c, s) in linhas[n + rolagem].prefix(titulos.count).enumerated() {
                texto(s, 12, .white, x, ly + 6, false, larguras[c] - 6)
                x += larguras[c]
            }
        }
        if linhas.count > cabem { texto(Idioma.t("Role para ver os ") + String(linhas.count) + Idioma.t(" itens"), 11, corApagado, 224, 594) }
    }

    override func draw(_ sujo: NSRect) {
        areas = []
        corFundo.setFill()
        bounds.fill()
        corPainel.setFill()
        NSRect(x: 0, y: 0, width: 200, height: 620).fill()
        texto("Netscope", 22, .white, 20, 22, true, 170)
        for (n, nome) in paginas.enumerated() {
            let r = NSRect(x: 10, y: 76 + CGFloat(n) * 44, width: 180, height: 38)
            let ativa = app.pagina == n
            if ativa { caixa(r, corBotao) }
            texto(nome, 13, ativa ? .white : corApagado, 22, r.minY + 10, ativa, 164)
            areas.append((r, { [unowned self] in self.rolagem = 0; self.app.abrir(n) }))
        }
        texto("↓ " + vel(app.down), 13, corVerde, 20, 550, true, 170)
        texto("↑ " + vel(app.up), 13, corAzul, 20, 576, true, 170)
        texto(paginas[app.pagina], 22, .white, 224, 22, true, 440)
        switch app.pagina {
        case 0: visaoGeral()
        case 1: paginaProgramas()
        case 2: paginaDispositivos()
        case 3: paginaQualidade()
        case 4: paginaHistorico()
        case 5: paginaTeste()
        default: paginaDNS()
        }
    }

    private func visaoGeral() {
        botao(app.emBytes ? "Unidade: MB/s" : "Unidade: Mbps", 756, 20, 140) { [unowned self] in self.app.trocarUnidade() }
        botao(app.overlayVisivel ? "Fechar overlay" : "Abrir overlay", 592, 20, 152) { [unowned self] in self.app.alternarOverlay() }
        cartao("Download agora", vel(app.down), corVerde, 224, 70, 164)
        cartao("Upload agora", vel(app.up), corAzul, 394, 70, 164)
        let hoje = app.total(formatarData(Date(), "yyyy-MM-dd"))
        cartao("Baixado hoje", formatarTamanho(hoje.0), .white, 564, 70, 163)
        cartao("Enviado hoje", formatarTamanho(hoje.1), .white, 733, 70, 163)

        let d: [Double?] = app.graficoDown.map { $0 }
        let u: [Double?] = app.graficoUp.map { $0 }
        let topo = grafico(NSRect(x: 224, y: 156, width: 672, height: 190), [d, u], [corVerde, corAzul], 12500, 90)
        texto("Últimos 90 s  •  verde: download, azul: upload  •  topo: " + vel(topo), 11, corApagado, 236, 164, false, 650)

        caixa(NSRect(x: 224, y: 358, width: 672, height: 108), corPainel)
        texto("SEU PROVEDOR", 11, corApagado, 240, 368, true)
        texto(app.provedor.nome, 20, corLaranja, 240, 387, true, 520)
        let asn = app.provedor.asn.isEmpty ? "" : "   •   " + app.provedor.asn
        texto("IP público: " + app.provedor.ip + asn, 12, .white, 240, 421, false, 640)
        texto("Região aproximada do IP: " + app.provedor.local, 12, corApagado, 240, 441, false, 640)
        botao("Consultar", 786, 370, 98) { [unowned self] in self.app.consultarProvedor() }

        let c = app.conexao
        let itens: [(String, String)] = [
            ("Conexão", c.interface.isEmpty ? c.nome : "\(c.nome) (\(c.interface))"), ("Tipo", c.tipo),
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
        texto("Dados de rede por processo do macOS. A atribuição depende do sistema e pode não separar todo tráfego UDP/QUIC.", 12, corApagado, 224, 62)
        let linhas: [[String]] = app.programas.map { p in
            [p.nome, vel(p.down), vel(p.up), formatarTamanho(p.totalDown + p.totalUp)]
        }
        lista(96, ["Programa", "Download", "Upload", "Total medido"], [280, 130, 130, 120], linhas)
    }

    private func paginaDispositivos() {
        botao(app.procurando ? "Procurando..." : "Procurar aparelhos", 726, 20, 170) { [unowned self] in self.app.procurarAparelhos() }
        botao("Limpar histórico", 572, 20, 144) { [unowned self] in self.app.limparHistoricoDispositivos() }
        texto("Mapa lógico da rede local. A busca cobre no máximo 254 endereços; não representa a topologia física.", 12, corApagado, 224, 62)
        caixa(NSRect(x: 230, y: 100, width: 138, height: 42), corBotao); texto("Este computador", 12, .white, 236, 113, true, 124, centro: true)
        caixa(NSRect(x: 414, y: 100, width: 138, height: 42), corVerde); texto("Roteador", 12, corFundo, 414, 113, true, 138, centro: true)
        for (i, a) in app.aparelhos.prefix(4).enumerated() {
            let x = CGFloat(590 + i % 2 * 145), y = CGFloat(92 + i / 2 * 52)
            caixa(NSRect(x: x, y: y, width: 136, height: 38), corPainel)
            texto(a.ip, 11, corAzul, x + 5, y + 11, true, 126, centro: true)
        }
        let linhas: [[String]] = app.aparelhos.map { a in
            [a.ip, a.nome.isEmpty ? "(sem nome)" : a.nome, a.mac, a.nota, a.primeiraObservacao + (a.ultimaObservacao.isEmpty ? "" : " → " + a.ultimaObservacao)]
        }
        lista(190, ["IP", "Nome", "Endereço MAC", "Estado", "Primeira / última observação"], [90, 150, 120, 110, 210], linhas)
    }

    private func paginaQualidade() {
        let s = app.qualidade.internet
        let r = app.qualidade.local
        cartao("Ping (1.1.1.1)", formatarMs(s.atual), corVerde, 224, 70, 164)
        cartao("Média", formatarMs(s.media), .white, 394, 70, 164)
        cartao("Jitter", formatarMs(s.jitter), .white, 564, 70, 163)
        let perda = s.perda.map { String(format: "%.0f%%", $0) } ?? "--"
        cartao("Perda", perda, (s.perda ?? 0) > 2 ? corVermelho : .white, 733, 70, 163)
        let topo = grafico(NSRect(x: 224, y: 156, width: 672, height: 170), [s.valores, r.valores], [corVerde, corLaranja], 50, 60)
        texto(Idioma.t("Últimas 60 medidas  •  verde: internet, laranja: roteador, vermelho: sem resposta  •  topo: ") + formatarMs(topo), 11, corApagado, 236, 164, false, 650)
        let perdaLocal = r.perda.map { String(format: "%.0f%%", $0) } ?? "--"
        let aviso = r.jaRespondeu ? "" : "   (pode estar bloqueando ping)"
        texto(Idioma.t("Roteador: ") + formatarMs(r.atual) + Idioma.t("   •   perda até o roteador: ") + perdaLocal + Idioma.t(aviso), 12, .white, 224, 336)
        let linhas: [[String]] = app.qualidade.quedas.reversed().map { q in
            var duracao = "sem retorno registrado"
            if let f = q.fim {
                let t = Int(f.timeIntervalSince(q.inicio))
                duracao = t < 60 ? "\(t) s" : "\(t / 60) min \(t % 60) s"
            }
            return [formatarData(q.inicio, "dd/MM HH:mm:ss"), duracao, q.origem]
        }
        if linhas.isEmpty { texto("Nenhuma queda registrada.", 13, corApagado, 224, 400) }
        else { lista(366, ["Queda começou", "Duração", "Provável origem"], [140, 160, 360], linhas) }
    }

    private func paginaHistorico() {
        let dia = formatarData(Date(), "yyyy-MM-dd")
        let hoje = app.total(dia)
        let mes = app.total(String(dia.prefix(7)))
        cartao("Hoje (download + upload)", formatarTamanho(hoje.0 + hoje.1), corVerde, 224, 70, 333)
        cartao("Este mês (download + upload)", formatarTamanho(mes.0 + mes.1), corAzul, 563, 70, 333)
        texto("Conta apenas enquanto o Netscope está aberto e inclui o tráfego na rede local.", 12, corApagado, 224, 158)
        var linhas: [[String]] = []
        for chave in app.dias.keys.sorted(by: >) {
            let v = app.dias[chave]!
            let data = chave.split(separator: "-").reversed().joined(separator: "/")
            linhas.append([data, formatarTamanho(v.0), formatarTamanho(v.1), formatarTamanho(v.0 + v.1)])
        }
        lista(190, ["Dia", "Download", "Upload", "Total"], [180, 164, 164, 150], linhas)
        botao("Exportar relatório", 756, 20, 140) { [unowned self] in self.app.exportarHistorico() }
    }

    private func paginaDNS() {
        botao(app.medindoDNS ? "Medindo..." : "Comparar resolvedores", 682, 20, 214) { [unowned self] in self.app.medirDNS() }
        botao("Exportar diagnóstico", 464, 20, 202) { [unowned self] in self.app.exportarDiagnostico() }
        texto("Consulta example.com três vezes e mostra a mediana. O cache pode afetar as amostras; nenhuma configuração DNS é alterada.", 12, corApagado, 224, 62)
        let linhas = app.resultadosDNS.map { r in
            [r.provedor, r.mediana.map { String(format: "%.1f ms", $0) } ?? "Falha/timeout", "\(r.amostras)/3", r.endereco.isEmpty ? "--" : r.endereco]
        }
        lista(112, ["Resolvedor", "Mediana", "Amostras", "Resposta"], [150, 130, 110, 230], linhas)
        texto("Cloudflare e Google usam DNS sobre HTTPS. Latência varia com cache e rota; não escolha com base numa única execução.", 11, corApagado, 224, 570)
    }

    private func paginaTeste() {
        let t = app.teste
        cartao("Download", t.down.map { formatarVelocidade($0, false) } ?? "--", corVerde, 224, 70, 220)
        cartao("Upload", t.up.map { formatarVelocidade($0, false) } ?? "--", corAzul, 450, 70, 220)
        cartao("Tempo de resposta HTTP", formatarMs(t.latencia), .white, 676, 70, 220)
        if t.rodando {
            botao("Cancelar", 224, 162, 160) { [unowned self] in self.app.teste.cancelar() }
            texto(Idioma.t(t.fase) + Idioma.t("  agora: ") + "↓ \(vel(app.down))  ↑ \(vel(app.up))", 13, corLaranja, 400, 171, false, 496)
        } else {
            botao("Iniciar teste", 224, 162, 160) { [unowned self] in self.app.teste.iniciar() }
            if !t.erro.isEmpty { texto(t.erro, 12, corVermelho, 400, 171, false, 496) }
        }
        texto("Usa os servidores da Cloudflare por cerca de 20 s. Em conexões rápidas pode gastar centenas de MB ou mais.", 12, corApagado, 224, 208)
        let linhas: [[String]] = app.testes.reversed().map { $0.split(separator: ";").map(String.init) }
        lista(240, ["Quando", "Download", "Upload", "Resposta"], [200, 170, 170, 120], linhas)
    }
}

// MARK: - App

final class App: NSObject, NSApplicationDelegate {
    var pagina = 0
    var down = 0.0
    var up = 0.0
    var emBytes = UserDefaults.standard.bool(forKey: "emBytes")
    var procurando = false
    var graficoDown: [Double] = []
    var graficoUp: [Double] = []
    var dias: [String: (Double, Double)] = [:]
    var conexao = Conexao()
    var provedor = Provedor()
    var programas: [Programa] = []
    var aparelhos: [Aparelho] = []
    var testes: [String] = []
    var resultadosDNS: [ResultadoDNS] = []
    var medindoDNS = false
    var overlayVisivel = false
    let qualidade = Qualidade()
    let teste = TesteVelocidade()

    private let leitor = LeitorProgramas()
    private var lendoProgramas = false
    private var consultando = false
    private var assinatura: String?
    private var anterior: (interface: String, recebido: UInt64, enviado: UInt64, hora: Date)?
    private var ciclo = 0
    private var janela: NSWindow!
    private var tela: Tela!
    private var barraMenu: NSStatusItem!
    private var relogio: Timer?
    private var atividade: NSObjectProtocol?
    private var janelaOverlay: NSPanel!
    private var textoOverlay: NSTextField!

    func applicationDidFinishLaunching(_ n: Notification) {
        for linha in lerLinhas("historico.csv") {
            let v = linha.split(separator: ";").map(String.init)
            if v.count == 3, let d = Double(v[1]), let u = Double(v[2]) { dias[v[0]] = (d, u) }
        }
        testes = lerLinhas("testes.csv").filter { $0.split(separator: ";").count == 4 }
        teste.terminou = { [unowned self] in self.guardarTeste() }

        tela = Tela(self)
        janela = NSWindow(contentRect: tela.frame, styleMask: [.titled, .closable, .miniaturizable], backing: .buffered, defer: false)
        janela.title = "Netscope"
        janela.isReleasedWhenClosed = false
        janela.contentView = tela
        janela.center()

        janelaOverlay = NSPanel(contentRect: NSRect(x: 0, y: 0, width: 250, height: 74), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        janelaOverlay.level = .floating
        janelaOverlay.isOpaque = false
        janelaOverlay.isMovableByWindowBackground = true
        janelaOverlay.backgroundColor = NSColor.windowBackgroundColor.withAlphaComponent(0.86)
        janelaOverlay.hasShadow = true
        textoOverlay = NSTextField(labelWithString: "")
        textoOverlay.frame = NSRect(x: 10, y: 10, width: 230, height: 54)
        textoOverlay.font = .monospacedDigitSystemFont(ofSize: 13, weight: .semibold)
        textoOverlay.alignment = .center
        janelaOverlay.contentView?.addSubview(textoOverlay)

        barraMenu = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        barraMenu.button?.title = "Netscope"
        let menu = NSMenu()
        let abrirItem = NSMenuItem(title: Idioma.t("Abrir o Netscope"), action: #selector(abrirJanela), keyEquivalent: "")
        abrirItem.target = self
        menu.addItem(abrirItem)
        let idiomaItem = NSMenuItem(title: "Language / Idioma: " + (Idioma.ingles ? "English" : "Português (Brasil)"), action: #selector(alternarIdioma), keyEquivalent: "")
        idiomaItem.target = self
        menu.addItem(idiomaItem)
        let avisosItem = NSMenuItem(title: Idioma.t("Avisos de novos dispositivos"), action: #selector(alternarAvisos), keyEquivalent: "")
        avisosItem.target = self
        menu.addItem(avisosItem)
        let sairItem = NSMenuItem(title: Idioma.t("Sair"), action: #selector(sair), keyEquivalent: "q")
        sairItem.target = self
        menu.addItem(sairItem)
        barraMenu.menu = menu

        // Evita que o App Nap atrase as medições com a janela fechada.
        atividade = ProcessInfo.processInfo.beginActivity(options: .userInitiatedAllowingIdleSystemSleep, reason: "Monitorar a rede")
        atualizar()
        let t = Timer(timeInterval: 1, repeats: true) { [unowned self] _ in self.atualizar() }
        RunLoop.main.add(t, forMode: .common)
        relogio = t
        abrirJanela()
    }

    private func atualizar() {
        if ciclo % 5 == 0 { atualizarConexao() }
        lerTrafego()
        if ciclo % 2 == 0 {
            qualidade.medir(conexao.roteador)
            if pagina == 1 && janela != nil && janela.isVisible { lerProgramas() }
        }
        ciclo += 1
        if ciclo % 60 == 0 { salvarHistorico() }
        barraMenu.button?.title = "↓ " + formatarVelocidade(down, emBytes) + "  ↑ " + formatarVelocidade(up, emBytes)
        if overlayVisivel { textoOverlay.stringValue = "↓ " + formatarVelocidade(down, emBytes) + "   ↑ " + formatarVelocidade(up, emBytes) + "\n" + formatarMs(qualidade.internet.atual) }
        if janela != nil && janela.isVisible { tela.needsDisplay = true }
    }

    private func atualizarConexao() {
        conexao = Conexao.atual()
        let agora = conexao.interface + "|" + conexao.ip + "|" + conexao.roteador
        if agora == assinatura { return }
        assinatura = agora
        aparelhos = [] // a rede mudou
        consultarProvedor()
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
                let t = dias[chave] ?? (0, 0)
                dias[chave] = (t.0 + d, t.1 + u)
                // Depois de uma pausa longa, os bytes não viram velocidade.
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
            // Se a rede mudou durante a consulta, consulta de novo.
            if pedida != self.assinatura { self.consultarProvedor() }
            else { self.provedor = p; self.tela?.needsDisplay = true }
        }
    }

    func abrir(_ n: Int) {
        pagina = n
        if n == 1 { lerProgramas() }
        if n == 2 && aparelhos.isEmpty { procurarAparelhos() }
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

    func procurarAparelhos() {
        if procurando { return }
        procurando = true
        let c = conexao
        DispatchQueue.global(qos: .userInitiated).async {
            let l = Dispositivos.procurar(c)
            DispatchQueue.main.async {
                self.procurando = false
                if c.interface == self.conexao.interface && c.ip == self.conexao.ip {
                    let linhasAntigas = lerLinhas("dispositivos.csv")
                    let chaveAntiga = Set(linhasAntigas.compactMap { $0.split(separator: ";").first.map(String.init) })
                    var registros: [String: [String]] = [:]
                    for linha in linhasAntigas {
                        let c = linha.split(separator: ";", omittingEmptySubsequences: false).map(String.init)
                        if let chave = c.first { registros[chave] = c }
                    }
                    let novos = l.filter { !chaveAntiga.contains($0.mac == "--" ? $0.ip : $0.mac) && $0.nota != "Este computador" }
                    let data = formatarData(Date(), "yyyy-MM-dd HH:mm")
                    var atuais: [Aparelho] = l.map { original in
                        var a = original
                        let k = a.mac == "--" ? a.ip : a.mac
                        let existente = registros[k]
                        a.primeiraObservacao = (existente?.count ?? 0) >= 2 ? existente![1] : data
                        a.ultimaObservacao = data
                        registros[k] = [k, a.primeiraObservacao, data, a.ip, a.nome.replacingOccurrences(of: ";", with: " ").replacingOccurrences(of: "\n", with: " ")]
                        return a
                    }
                    for (k, r) in registros {
                        if atuais.contains(where: { ($0.mac == "--" ? $0.ip : $0.mac) == k }) || r.count < 5 { continue }
                        atuais.append(Aparelho(ordem: 0, ip: r[3], mac: k, nome: r[4], nota: "Visto anteriormente (offline)", primeiraObservacao: r[1], ultimaObservacao: r[2]))
                    }
                    gravarLinhas("dispositivos.csv", registros.keys.sorted().compactMap { registros[$0]?.joined(separator: ";") })
                    self.aparelhos = atuais.map { a in
                        var v = a
                        if novos.contains(where: { $0.ip == a.ip }) { v.nota = (v.nota.isEmpty ? "" : v.nota + " • ") + "Novo" }
                        return v
                    }
                    if !novos.isEmpty && UserDefaults.standard.bool(forKey: "notificacoesNovosDispositivos") {
                        let n = NSUserNotification(); n.title = Idioma.t("Novo dispositivo na rede"); n.informativeText = Idioma.t("Um dispositivo novo foi encontrado na última busca."); NSUserNotificationCenter.default.deliver(n)
                    } else if !novos.isEmpty && !UserDefaults.standard.bool(forKey: "perguntouNotificacoesDispositivos") {
                        let alerta = NSAlert(); alerta.messageText = Idioma.t("Dispositivo novo encontrado"); alerta.informativeText = Idioma.t("Deseja receber notificações quando novas buscas encontrarem dispositivos?"); alerta.addButton(withTitle: Idioma.t("Ativar")); alerta.addButton(withTitle: Idioma.t("Agora não"))
                        UserDefaults.standard.set(true, forKey: "perguntouNotificacoesDispositivos")
                        if alerta.runModal() == .alertFirstButtonReturn { UserDefaults.standard.set(true, forKey: "notificacoesNovosDispositivos") }
                    }
                }
                self.tela.needsDisplay = true
            }
        }
    }

    func trocarUnidade() {
        emBytes.toggle()
        UserDefaults.standard.set(emBytes, forKey: "emBytes")
    }

    func alternarOverlay() {
        overlayVisivel.toggle()
        if overlayVisivel {
            let tela = NSScreen.main?.visibleFrame ?? .zero
            janelaOverlay.setFrameOrigin(NSPoint(x: tela.maxX - 270, y: tela.maxY - 94))
            janelaOverlay.orderFrontRegardless()
        } else { janelaOverlay.orderOut(nil) }
        self.tela.needsDisplay = true
    }

    func medirDNS() {
        guard !medindoDNS else { return }
        medindoDNS = true; tela.needsDisplay = true
        AnalisadorDNS.medir("example.com") { [weak self] valores in
            self?.resultadosDNS = valores; self?.medindoDNS = false; self?.tela.needsDisplay = true
        }
    }

    func exportarHistorico() {
        let painel = NSSavePanel(); painel.nameFieldStringValue = "netscope-report.csv"; painel.allowedFileTypes = ["csv", "html"]
        guard painel.runModal() == .OK, let url = painel.url else { return }
        var linhas = [[Idioma.t("Período"), Idioma.t("Bytes baixados"), Idioma.t("Bytes enviados"), Idioma.t("Bytes totais")]]
        var meses: [String: (Double, Double)] = [:]
        for chave in dias.keys.sorted() {
            let v = dias[chave]!
            linhas.append([chave, String(v.0), String(v.1), String(v.0 + v.1)])
            let mes = String(chave.prefix(7)), total = meses[mes] ?? (0, 0)
            meses[mes] = (total.0 + v.0, total.1 + v.1)
        }
        for mes in meses.keys.sorted() {
            let v = meses[mes]!
            linhas.append([mes + Idioma.t(" (mês)"), String(v.0), String(v.1), String(v.0 + v.1)])
        }
        if url.pathExtension.lowercased() == "html" {
            func esc(_ s: String) -> String { s.replacingOccurrences(of: "&", with: "&amp;").replacingOccurrences(of: "<", with: "&lt;").replacingOccurrences(of: ">", with: "&gt;").replacingOccurrences(of: "\"", with: "&quot;") }
            let tabela = linhas.map { "<tr>" + $0.map { "<td>\(esc($0))</td>" }.joined() + "</tr>" }.joined()
            let titulo = Idioma.t("Relatório de tráfego do Netscope")
            let html = "<!doctype html><meta charset=\"utf-8\"><title>\(titulo)</title><h1>\(titulo)</h1><p>\(Idioma.t("Histórico local. A contagem ocorre apenas enquanto o Netscope está aberto."))</p><table><tbody>\(tabela)</tbody></table>"
            try? html.write(to: url, atomically: true, encoding: .utf8)
        } else {
            let csv = linhas.map { linha in
                linha.map { campo in
                    "\"" + campo.replacingOccurrences(of: "\"", with: "\"\"") + "\""
                }.joined(separator: ",")
            }.joined(separator: "\n") + "\n"
            try? csv.write(to: url, atomically: true, encoding: .utf8)
        }
    }

    func exportarDiagnostico() {
        let c = conexao
        DispatchQueue.global(qos: .utility).async {
            func ping(_ host: String) -> String {
                let out = executar("/sbin/ping", ["-n", "-c", "1", "-W", "1000", host])
                if let faixa = out.range(of: "time=") {
                    let valor = out[faixa.upperBound...].prefix(while: { $0.isNumber || $0 == "." })
                    return Idioma.t("Acessível") + " (\(valor) ms)"
                }
                return out.contains("Operation not permitted") ? Idioma.t("Bloqueado por permissões") : Idioma.t("Sem resposta ICMP / tempo esgotado")
            }
            let gateway = c.roteador.isEmpty ? Idioma.t("Indisponível") : ping(c.roteador)
            let externo = ping("1.1.1.1")
            let sem = DispatchSemaphore(value: 0)
            var https = Idioma.t("HTTPS falhou / tempo esgotado")
            var pedido = URLRequest(url: URL(string: "https://example.com/")!)
            pedido.timeoutInterval = 3
            URLSession.shared.dataTask(with: pedido) { _, resposta, erro in
                if let http = resposta as? HTTPURLResponse, erro == nil { https = Idioma.t("HTTPS acessível") + " (\(http.statusCode))" }
                sem.signal()
            }.resume()
            if sem.wait(timeout: .now() + 3) == .timedOut { https = Idioma.t("HTTPS falhou / tempo esgotado") }
            let link = c.ip == "--" ? Idioma.t("Indisponível") : Idioma.t("Ativo")
            let report = "\(Idioma.t("Diagnóstico de rede do Netscope"))\n\(Idioma.t("Gerado (horário local): "))\(formatarData(Date(), "yyyy-MM-dd HH:mm:ss"))\n\(Idioma.t("Interface: "))\(c.nome) (\(c.interface))\n\(Idioma.t("Estado do link: "))\(link)\n\(Idioma.t("Endereço local: "))\(c.ip)\n\(Idioma.t("Gateway: "))\(c.roteador.isEmpty ? Idioma.t("Indisponível") : c.roteador)\n\(Idioma.t("DNS configurado: "))\(c.dns)\n\(Idioma.t("ICMP do gateway: "))\(gateway)\n\(Idioma.t("ICMP externo (1.1.1.1): "))\(externo)\n\(Idioma.t("HTTPS (example.com): "))\(https)\n\n\(Idioma.t("Falha de ICMP isolada não significa que a internet está indisponível. O IP público e nomes dos dispositivos foram omitidos."))"
            DispatchQueue.main.async {
                let painel = NSSavePanel(); painel.nameFieldStringValue = "netscope-diagnostics.txt"; painel.allowedFileTypes = ["txt", "html"]
                guard painel.runModal() == .OK, let url = painel.url else { return }
                let body = url.pathExtension.lowercased() == "html" ? "<!doctype html><meta charset=\"utf-8\"><title>\(Idioma.t("Diagnóstico de rede do Netscope"))</title><pre>\(report.replacingOccurrences(of: "&", with: "&amp;").replacingOccurrences(of: "<", with: "&lt;"))</pre>" : report
                try? body.write(to: url, atomically: true, encoding: .utf8)
            }
        }
    }

    @objc func abrirJanela() {
        NSApp.activate(ignoringOtherApps: true)
        janela.makeKeyAndOrderFront(nil)
        tela.needsDisplay = true
    }
    @objc private func sair() { NSApp.terminate(nil) }

    @objc private func alternarIdioma() {
        Idioma.alternar()
        barraMenu.menu?.item(at: 0)?.title = Idioma.t("Abrir o Netscope")
        barraMenu.menu?.item(at: 1)?.title = "Language / Idioma: " + (Idioma.ingles ? "English" : "Português (Brasil)")
        barraMenu.menu?.item(at: 2)?.title = Idioma.t("Avisos de novos dispositivos")
        barraMenu.menu?.item(at: 3)?.title = Idioma.t("Sair")
        tela.needsDisplay = true
        let alerta = NSAlert(); alerta.messageText = Idioma.ingles ? "Language saved" : "Idioma salvo"
        alerta.informativeText = Idioma.ingles ? "Interface labels were refreshed." : "Os rótulos da interface foram atualizados."
        alerta.runModal()
    }

    @objc private func alternarAvisos() {
        let ativo = !UserDefaults.standard.bool(forKey: "notificacoesNovosDispositivos")
        UserDefaults.standard.set(ativo, forKey: "perguntouNotificacoesDispositivos")
        UserDefaults.standard.set(ativo, forKey: "notificacoesNovosDispositivos")
        let alerta = NSAlert(); alerta.messageText = Idioma.t(ativo ? "Avisos ativados." : "Avisos desativados."); alerta.runModal()
    }

    func limparHistoricoDispositivos() {
        let alerta = NSAlert(); alerta.messageText = Idioma.t("Apagar o histórico local de dispositivos vistos?")
        alerta.addButton(withTitle: Idioma.t("Limpar histórico")); alerta.addButton(withTitle: Idioma.t("Agora não"))
        if alerta.runModal() == .alertFirstButtonReturn {
            gravarLinhas("dispositivos.csv", [])
            aparelhos = []
            tela.needsDisplay = true
        }
    }

    func applicationShouldHandleReopen(_ a: NSApplication, hasVisibleWindows: Bool) -> Bool {
        abrirJanela()
        return true
    }

    func applicationWillTerminate(_ n: Notification) {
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
