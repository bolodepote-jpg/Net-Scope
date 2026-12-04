using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

class Porta
{
    public string Remoto = "", Externa = "", Protocolo = "", Interna = "", Destino = "", Descricao = "";
    public bool Ativa;
}

// Informações do roteador pela página web dele e por UPnP (IGD).
// Nenhuma senha é pedida, adivinhada ou guardada.
class Roteador
{
    public string Endereco = "", Painel = "", TituloWeb = "", Modelo = "";
    public string Estado = "", IpWan = "";
    public long Ligado = -1; // segundos
    public bool Upnp;
    public readonly List<Porta> Portas = new List<Porta>();
    string controle = "", servico = "";

    public static Roteador Consultar(Conexao c)
    {
        Roteador r = new Roteador();
        r.Endereco = c.Roteador;
        if (r.Endereco == "") return r;
        r.VerPagina();
        if (c.Ip != null) r.ProcurarUpnp(c.Ip);
        return r;
    }

    // Pedido apenas ao próprio roteador, sem proxy e sem seguir redirecionamentos.
    static HttpWebRequest Pedido(string url)
    {
        HttpWebRequest p = (HttpWebRequest)WebRequest.Create(url);
        p.Proxy = null; p.AllowAutoRedirect = false; p.UserAgent = "Netscope";
        p.Timeout = 4000; p.ReadWriteTimeout = 4000;
        return p;
    }

    static string LerTexto(WebResponse resposta)
    {
        using (StreamReader leitor = new StreamReader(resposta.GetResponseStream(), Encoding.UTF8))
        {
            char[] buffer = new char[262144];
            int total = 0, n;
            while (total < buffer.Length && (n = leitor.Read(buffer, total, buffer.Length - total)) > 0) total += n;
            return new string(buffer, 0, total);
        }
    }

    void VerPagina()
    {
        Painel = "http://" + Endereco + "/";
        foreach (string esquema in new string[] { "http://", "https://" })
        {
            try
            {
                using (WebResponse resposta = Pedido(esquema + Endereco + "/").GetResponse())
                {
                    Painel = esquema + Endereco + "/";
                    Match m = Regex.Match(LerTexto(resposta), @"<title[^>]*>\s*([^<]{1,80})", RegexOptions.IgnoreCase);
                    if (m.Success) TituloWeb = WebUtility.HtmlDecode(m.Groups[1].Value.Trim());
                    return;
                }
            }
            catch (WebException e)
            {
                // Um erro como "401" também mostra que existe um painel nesse endereço.
                if (e.Response != null) { Painel = esquema + Endereco + "/"; e.Response.Close(); return; }
                if (esquema == "https://" && e.Status == WebExceptionStatus.TrustFailure) { Painel = esquema + Endereco + "/"; return; }
            }
            catch (IOException) { }
        }
    }

    // Só aceita endereços que apontem para o próprio roteador.
    bool DoRoteador(Uri u) { return u.Scheme == "http" && u.Host == Endereco; }

    void ProcurarUpnp(IPAddress local)
    {
        List<string> enderecos = new List<string>();
        try
        {
            using (Socket s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
            {
                s.Bind(new IPEndPoint(local, 0));
                s.ReceiveTimeout = 700;
                IPEndPoint grupo = new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900);
                foreach (string versao in new string[] { "1", "2" })
                {
                    string m = "M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\n" +
                        "ST: urn:schemas-upnp-org:device:InternetGatewayDevice:" + versao + "\r\n\r\n";
                    s.SendTo(Encoding.ASCII.GetBytes(m), grupo);
                }
                DateTime limite = DateTime.Now.AddSeconds(3);
                byte[] b = new byte[4096];
                while (DateTime.Now < limite)
                {
                    EndPoint origem = new IPEndPoint(IPAddress.Any, 0);
                    int n;
                    try { n = s.ReceiveFrom(b, ref origem); }
                    catch (SocketException e) { if (e.SocketErrorCode == SocketError.TimedOut) continue; break; }
                    if (((IPEndPoint)origem).Address.ToString() != Endereco) continue;
                    Match loc = Regex.Match(Encoding.ASCII.GetString(b, 0, n), @"^location:\s*(\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline);
                    if (loc.Success && !enderecos.Contains(loc.Groups[1].Value)) enderecos.Add(loc.Groups[1].Value);
                }
            }
        }
        catch (SocketException) { }
        foreach (string e in enderecos)
            if (LerDescricao(e)) break;
        if (!Upnp) return;
        LerEstado();
        LerPortas();
    }

    static XmlDocument Xml(string texto)
    {
        XmlDocument d = new XmlDocument();
        d.XmlResolver = null;
        d.LoadXml(texto.Trim());
        return d;
    }

    static string Valor(XmlNode no, string nome)
    {
        XmlNode n = no.SelectSingleNode(".//*[local-name()='" + nome + "']");
        return n == null ? "" : n.InnerText.Trim();
    }

    bool LerDescricao(string url)
    {
        try
        {
            Uri u = new Uri(url);
            if (!DoRoteador(u)) return false;
            XmlDocument d;
            using (WebResponse resposta = Pedido(url).GetResponse()) d = Xml(LerTexto(resposta));
            Modelo = (Valor(d, "manufacturer") + " " + Valor(d, "modelName")).Trim();
            foreach (XmlNode s in d.SelectNodes("//*[local-name()='service']"))
            {
                string tipo = Valor(s, "serviceType");
                if (tipo.IndexOf(":WANIPConnection:") < 0 && tipo.IndexOf(":WANPPPConnection:") < 0) continue;
                Uri c = new Uri(u, Valor(s, "controlURL"));
                if (!DoRoteador(c)) continue;
                controle = c.AbsoluteUri; servico = tipo; Upnp = true;
                // Alguns roteadores listam várias conexões: fica com a que está ativa.
                LerEstado();
                if (Estado == "Connected") break;
            }
            return Upnp;
        }
        catch (WebException) { return false; }
        catch (IOException) { return false; }
        catch (XmlException) { return false; }
        catch (UriFormatException) { return false; }
    }

    // Retorna null se o roteador recusar.
    XmlDocument Chamar(string acao, string argumentos)
    {
        try
        {
            string corpo = "<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" " +
                "s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body><u:" + acao + " xmlns:u=\"" +
                SecurityElement.Escape(servico) + "\">" + argumentos + "</u:" + acao + "></s:Body></s:Envelope>";
            byte[] b = Encoding.UTF8.GetBytes(corpo);
            HttpWebRequest p = Pedido(controle);
            p.Method = "POST"; p.ContentType = "text/xml; charset=\"utf-8\"";
            p.Headers.Add("SOAPAction", "\"" + servico + "#" + acao + "\"");
            p.ContentLength = b.Length;
            using (Stream s = p.GetRequestStream()) s.Write(b, 0, b.Length);
            using (HttpWebResponse resposta = (HttpWebResponse)p.GetResponse())
                return resposta.StatusCode == HttpStatusCode.OK ? Xml(LerTexto(resposta)) : null;
        }
        catch (WebException e) { if (e.Response != null) e.Response.Close(); return null; }
        catch (IOException) { return null; }
        catch (XmlException) { return null; }
        catch (ArgumentException) { return null; }
    }

    void LerEstado()
    {
        Estado = ""; IpWan = ""; Ligado = -1;
        XmlDocument d = Chamar("GetStatusInfo", "");
        if (d != null)
        {
            Estado = Valor(d, "NewConnectionStatus");
            long t;
            if (long.TryParse(Valor(d, "NewUptime"), out t)) Ligado = t;
        }
        d = Chamar("GetExternalIPAddress", "");
        if (d != null) IpWan = Valor(d, "NewExternalIPAddress");
    }

    void LerPortas()
    {
        for (int n = 0; n < 100; n++)
        {
            XmlDocument d = Chamar("GetGenericPortMappingEntry", "<NewPortMappingIndex>" + n + "</NewPortMappingIndex>");
            if (d == null) break; // fim da lista
            Porta p = new Porta();
            p.Remoto = Valor(d, "NewRemoteHost"); p.Externa = Valor(d, "NewExternalPort");
            p.Protocolo = Valor(d, "NewProtocol"); p.Interna = Valor(d, "NewInternalPort");
            p.Destino = Valor(d, "NewInternalClient"); p.Descricao = Valor(d, "NewPortMappingDescription");
            p.Ativa = Valor(d, "NewEnabled") != "0";
            Portas.Add(p);
        }
    }

    public bool Remover(Porta p)
    {
        return Chamar("DeletePortMapping",
            "<NewRemoteHost>" + SecurityElement.Escape(p.Remoto) + "</NewRemoteHost>" +
            "<NewExternalPort>" + SecurityElement.Escape(p.Externa) + "</NewExternalPort>" +
            "<NewProtocol>" + SecurityElement.Escape(p.Protocolo) + "</NewProtocol>") != null;
    }
}
