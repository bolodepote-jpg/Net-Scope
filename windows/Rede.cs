using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

// Dados do adaptador que leva o tráfego para a internet (ou do que o usuário escolheu).
class Conexao
{
    public string Id = "", Nome = "Sem conexão", Tipo = "--", IpLocal = "--", Roteador = "", Dns = "--", Wifi = "";
    public string Mac = "--", Fabricante = "", Descricao = "";
    public IPAddress Ip, Mascara;
    public int Indice = -1, Mtu;
    public long Velocidade;
    public bool Dhcp;
    public NetworkInterface Placa;

    static bool Usavel(NetworkInterface n)
    {
        return n.OperationalStatus == OperationalStatus.Up && n.Supports(NetworkInterfaceComponent.IPv4) &&
            n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel;
    }

    public static string TipoDe(NetworkInterface n)
    {
        if (n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) return "Wi-Fi";
        if (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet) return "Cabo (Ethernet)";
        return "Outra (VPN, celular etc.)";
    }

    public static string Formatar(byte[] b)
    {
        return b.Length == 6 ? BitConverter.ToString(b).Replace('-', ':') : "--";
    }

    // preferido: "auto" ou o Id do adaptador. Se o escolhido sumiu, usa o automático.
    public static Conexao Atual(string preferido)
    {
        Conexao c = new Conexao();
        try
        {
            bool automatico = preferido == "auto" || preferido == "";
            uint melhor = 0;
            bool temMelhor = Nativo.GetBestInterface(0x01010101, out melhor) == 0; // 1.1.1.1: os 4 bytes são iguais
            NetworkInterface[] todas = NetworkInterface.GetAllNetworkInterfaces();
            NetworkInterface escolhida = null;
            if (!automatico)
                foreach (NetworkInterface n in todas)
                    if (n.Id == preferido && Usavel(n)) { escolhida = n; break; }
            if (escolhida == null)
                foreach (NetworkInterface n in todas)
                {
                    if (!Usavel(n)) continue;
                    IPv4InterfaceProperties v = n.GetIPProperties().GetIPv4Properties();
                    if (v != null && temMelhor && v.Index == (int)melhor) { escolhida = n; break; }
                }
            if (escolhida == null) return c;

            NetworkInterface placa = escolhida;
            IPInterfaceProperties p = placa.GetIPProperties();
            IPv4InterfaceProperties v4 = p.GetIPv4Properties();
            if (v4 == null) return c;
            c.Placa = placa; c.Id = placa.Id; c.Nome = placa.Name; c.Descricao = placa.Description;
            c.Indice = v4.Index; c.Velocidade = placa.Speed; c.Tipo = TipoDe(placa);
            c.Mtu = v4.Mtu; c.Dhcp = v4.IsDhcpEnabled;
            c.Mac = Formatar(placa.GetPhysicalAddress().GetAddressBytes());
            c.Fabricante = Oui.Nome(c.Mac);
            foreach (UnicastIPAddressInformation u in p.UnicastAddresses)
                if (u.Address.AddressFamily == AddressFamily.InterNetwork)
                {
                    c.Ip = u.Address; c.Mascara = u.IPv4Mask; c.IpLocal = u.Address.ToString(); break;
                }
            foreach (GatewayIPAddressInformation g in p.GatewayAddresses)
                if (g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))
                {
                    c.Roteador = g.Address.ToString(); break;
                }
            List<string> dns = new List<string>();
            foreach (IPAddress d in p.DnsAddresses)
                if (d.AddressFamily == AddressFamily.InterNetwork && dns.Count < 2) dns.Add(d.ToString());
            if (dns.Count > 0) c.Dns = string.Join(", ", dns.ToArray());
        }
        catch (NetworkInformationException) { }
        return c;
    }

    // Nome da rede Wi-Fi. Pode vir vazio sem a permissão de localização do Windows.
    public static string NomeWifi()
    {
        WifiInfo w = WifiLeitor.Interface();
        return w == null ? "" : w.Ssid;
    }
}

// Linha da lista de adaptadores.
class InfoAdaptador
{
    public string Id = "", Nome = "", Descricao = "", Tipo = "", Mac = "--", Fabricante = "", Ip = "--", Mascara = "--", Gateway = "--", Dns = "--";
    public long Velocidade;
    public bool Dhcp;
    public int Mtu;

    public static List<InfoAdaptador> Listar()
    {
        List<InfoAdaptador> l = new List<InfoAdaptador>();
        try
        {
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    n.NetworkInterfaceType == NetworkInterfaceType.Tunnel || !n.Supports(NetworkInterfaceComponent.IPv4)) continue;
                IPInterfaceProperties p = n.GetIPProperties();
                IPv4InterfaceProperties v4 = p.GetIPv4Properties();
                if (v4 == null) continue;
                InfoAdaptador a = new InfoAdaptador();
                a.Id = n.Id; a.Nome = n.Name; a.Descricao = n.Description; a.Tipo = Conexao.TipoDe(n);
                a.Velocidade = n.Speed; a.Dhcp = v4.IsDhcpEnabled; a.Mtu = v4.Mtu;
                a.Mac = Conexao.Formatar(n.GetPhysicalAddress().GetAddressBytes());
                a.Fabricante = Oui.Nome(a.Mac);
                foreach (UnicastIPAddressInformation u in p.UnicastAddresses)
                    if (u.Address.AddressFamily == AddressFamily.InterNetwork) { a.Ip = u.Address.ToString(); a.Mascara = u.IPv4Mask == null ? "--" : u.IPv4Mask.ToString(); break; }
                foreach (GatewayIPAddressInformation g in p.GatewayAddresses)
                    if (g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)) { a.Gateway = g.Address.ToString(); break; }
                List<string> dns = new List<string>();
                foreach (IPAddress d in p.DnsAddresses)
                    if (d.AddressFamily == AddressFamily.InterNetwork && dns.Count < 2) dns.Add(d.ToString());
                if (dns.Count > 0) a.Dns = string.Join(", ", dns.ToArray());
                l.Add(a);
            }
        }
        catch (NetworkInformationException) { }
        return l;
    }
}

// Provedor de internet, visto pelo IP público.
class Provedor
{
    public string Nome = "Consultando...", Asn = "", IpPublico = "--", Local = "--";

    public static Provedor Consultar()
    {
        Provedor p = TentarIpinfo();
        if (p == null) p = TentarIpwho();
        if (p == null) { p = new Provedor(); p.Nome = "Não foi possível identificar"; }
        return p;
    }

    static string Baixar(string url)
    {
        try
        {
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = "Netscope"; r.Timeout = 6000; r.ReadWriteTimeout = 6000;
            using (WebResponse resposta = r.GetResponse())
            using (StreamReader leitor = new StreamReader(resposta.GetResponseStream(), Encoding.UTF8))
                return leitor.ReadToEnd();
        }
        catch (WebException) { return null; }
        catch (IOException) { return null; }
    }

    public static string Campo(string json, string nome)
    {
        Match m = Regex.Match(json, "\"" + nome + "\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
        if (!m.Success) return "";
        try { return Regex.Unescape(m.Groups[1].Value); }
        catch (ArgumentException) { return m.Groups[1].Value; }
    }

    static string Lugar(string cidade, string estado, string pais)
    {
        List<string> l = new List<string>();
        foreach (string s in new string[] { cidade, estado, pais }) if (s != "") l.Add(s);
        return l.Count == 0 ? "--" : string.Join(", ", l.ToArray());
    }

    static Provedor TentarIpinfo()
    {
        string j = Baixar("https://ipinfo.io/json");
        if (j == null || Campo(j, "org") == "") return null;
        Provedor p = new Provedor();
        string org = Campo(j, "org"); // formato: "AS12345 Nome da empresa"
        Match m = Regex.Match(org, @"^(AS\d+)\s+(.*)$");
        p.Nome = m.Success ? m.Groups[2].Value : org;
        p.Asn = m.Success ? m.Groups[1].Value : "";
        p.IpPublico = Campo(j, "ip");
        p.Local = Lugar(Campo(j, "city"), Campo(j, "region"), Campo(j, "country"));
        return p;
    }

    static Provedor TentarIpwho()
    {
        string j = Baixar("https://ipwho.is/");
        if (j == null || Campo(j, "isp") == "") return null;
        Provedor p = new Provedor();
        p.Nome = Campo(j, "isp");
        Match m = Regex.Match(j, "\"asn\"\\s*:\\s*(\\d+)");
        if (m.Success) p.Asn = "AS" + m.Groups[1].Value;
        p.IpPublico = Campo(j, "ip");
        p.Local = Lugar(Campo(j, "city"), Campo(j, "region"), Campo(j, "country"));
        return p;
    }
}
