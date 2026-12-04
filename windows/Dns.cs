using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;

class ResultadoDns
{
    public string Nome = "", Endereco = "", Erro = "";
    public double Primeira = -1, Mediana = -1;
    public int Amostras;
}

// Compara o DNS do sistema com Cloudflare e Google (DNS sobre HTTPS). Não muda nenhuma configuração.
static class AnalisadorDns
{
    public const int Tentativas = 3;

    public static double Mediana(IList<double> amostras)
    {
        if (amostras == null || amostras.Count == 0) return -1;
        List<double> o = new List<double>(amostras);
        o.Sort();
        int n = o.Count;
        return n % 2 == 1 ? o[n / 2] : (o[n / 2 - 1] + o[n / 2]) / 2.0;
    }

    // Primeiro registro A (type 1) da resposta JSON. Vazio se não houver.
    public static string ExtrairEndereco(string json)
    {
        if (json == null) return "";
        Match m = Regex.Match(json, "\"type\"\\s*:\\s*1\\s*,[^}]*?\"data\"\\s*:\\s*\"([0-9.]+)\"");
        return m.Success ? m.Groups[1].Value : "";
    }

    static int StatusDns(string json)
    {
        Match m = Regex.Match(json ?? "", "\"Status\"\\s*:\\s*(\\d+)");
        int n;
        return m.Success && int.TryParse(m.Groups[1].Value, out n) ? n : -1;
    }

    public static List<ResultadoDns> Medir(string host)
    {
        List<ResultadoDns> r = new List<ResultadoDns>();
        r.Add(MedirUm("Sistema", null, host));
        r.Add(MedirUm("Cloudflare", "https://cloudflare-dns.com/dns-query", host));
        r.Add(MedirUm("Google", "https://dns.google/resolve", host));
        return r;
    }

    static ResultadoDns MedirUm(string nome, string endpoint, string host)
    {
        ResultadoDns r = new ResultadoDns();
        r.Nome = nome;
        List<double> tempos = new List<double>();
        for (int i = 0; i < Tentativas; i++)
        {
            Stopwatch sw = Stopwatch.StartNew();
            string erro = "", endereco = "";
            if (endpoint == null) endereco = Sistema(host, out erro);
            else endereco = DoH(endpoint, host, out erro);
            sw.Stop();
            if (erro == "")
            {
                tempos.Add(sw.Elapsed.TotalMilliseconds);
                r.Endereco = endereco;
                if (r.Primeira < 0) r.Primeira = sw.Elapsed.TotalMilliseconds;
            }
            else r.Erro = erro;
        }
        r.Amostras = tempos.Count;
        r.Mediana = Mediana(tempos);
        if (r.Amostras > 0) r.Erro = "";
        return r;
    }

    static string Sistema(string host, out string erro)
    {
        erro = "";
        string achado = "";
        string falha = "Falha de resolução ou timeout";
        Thread t = new Thread(delegate()
        {
            try
            {
                foreach (IPAddress a in Dns.GetHostAddresses(host))
                    if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) { achado = a.ToString(); break; }
                if (achado == "") falha = "Sem resposta DNS válida";
            }
            catch (System.Net.Sockets.SocketException) { }
            catch (ArgumentException) { }
        });
        t.IsBackground = true; t.Start();
        if (!t.Join(2500) || achado == "") erro = falha;
        return achado;
    }

    static string DoH(string endpoint, string host, out string erro)
    {
        erro = "";
        try
        {
            HttpWebRequest q = (HttpWebRequest)WebRequest.Create(endpoint + "?name=" + Uri.EscapeDataString(host) + "&type=A");
            q.Accept = "application/dns-json"; q.UserAgent = "Netscope";
            q.Timeout = 2500; q.ReadWriteTimeout = 2500;
            using (HttpWebResponse resp = (HttpWebResponse)q.GetResponse())
            using (StreamReader leitor = new StreamReader(resp.GetResponseStream()))
            {
                string corpo = leitor.ReadToEnd();
                string ip = ExtrairEndereco(corpo);
                if (ip == "" || StatusDns(corpo) != 0) { erro = "Sem resposta DNS válida"; return ""; }
                return ip;
            }
        }
        catch (WebException) { erro = "Falha de resolução ou timeout"; return ""; }
        catch (IOException) { erro = "Falha de resolução ou timeout"; return ""; }
    }
}
