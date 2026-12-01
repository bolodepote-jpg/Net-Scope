using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

// Dados da interface que está levando o tráfego para a internet.
class Conexao
{
    public string Id = "", Nome = "Sem conexão", Tipo = "--", IpLocal = "--", Roteador = "", Dns = "--", Wifi = "";
    public IPAddress Ip, Mascara;
    public int Indice = -1;
    public long Velocidade;
    public NetworkInterface Placa;

    public static Conexao Atual()
    {
        Conexao c = new Conexao();
        try
        {
            uint melhor;
            // 1.1.1.1 tem os quatro bytes iguais, então a ordem não importa.
            if (Nativo.GetBestInterface(0x01010101, out melhor) != 0) return c;
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || !n.Supports(NetworkInterfaceComponent.IPv4)) continue;
                IPInterfaceProperties p = n.GetIPProperties();
                IPv4InterfaceProperties v4 = p.GetIPv4Properties();
                if (v4 == null || v4.Index != (int)melhor) continue;
                c.Placa = n; c.Id = n.Id; c.Nome = n.Name; c.Indice = v4.Index; c.Velocidade = n.Speed;
                if (n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) c.Tipo = "Wi-Fi";
                else if (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet) c.Tipo = "Cabo (Ethernet)";
                else c.Tipo = "Outra (VPN, celular etc.)";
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
                break;
            }
        }
        catch (NetworkInformationException) { }
        return c;
    }

    // Nome da rede Wi-Fi. Pode falhar sem a permissão de localização do Windows.
    public static string NomeWifi()
    {
        try
        {
            ProcessStartInfo i = new ProcessStartInfo("netsh", "wlan show interfaces");
            i.UseShellExecute = false; i.CreateNoWindow = true; i.RedirectStandardOutput = true;
            using (Process p = Process.Start(i))
            {
                string s = p.StandardOutput.ReadToEnd();
                p.WaitForExit(3000);
                Match m = Regex.Match(s, @"^\s*SSID\s*:\s*(.+?)\s*$", RegexOptions.Multiline);
                return m.Success ? m.Groups[1].Value : "";
            }
        }
        catch (Exception) { return ""; }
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

    static string Campo(string json, string nome)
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
