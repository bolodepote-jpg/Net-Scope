using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Net;
using System.Diagnostics;

static class Arquivos
{
    public static string Pasta
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Netscope"); }
    }

    public static string[] Ler(string nome)
    {
        try { return File.ReadAllLines(Path.Combine(Pasta, nome), Encoding.UTF8); }
        catch (IOException) { return new string[0]; }
        catch (UnauthorizedAccessException) { return new string[0]; }
    }

    public static void Gravar(string nome, IEnumerable<string> linhas)
    {
        try
        {
            Directory.CreateDirectory(Pasta);
            string destino = Path.Combine(Pasta, nome);
            string temporario = destino + ".tmp";
            File.WriteAllLines(temporario, linhas, new UTF8Encoding(false));
            if (File.Exists(destino))
            {
                string backup = destino + ".bak";
                try { File.Replace(temporario, destino, backup, true); }
                finally { if (File.Exists(backup)) File.Delete(backup); }
            }
            else File.Move(temporario, destino);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

// Consumo por dia: soma só o que passa enquanto o Netscope está aberto.
class Historico
{
    public readonly SortedDictionary<string, long[]> Dias = new SortedDictionary<string, long[]>(StringComparer.Ordinal);

    public Historico()
    {
        foreach (string linha in Arquivos.Ler("historico.csv"))
        {
            string[] v = linha.Split(';');
            long d, u;
            if (v.Length == 3 && long.TryParse(v[1], out d) && long.TryParse(v[2], out u)) Dias[v[0]] = new long[] { d, u };
        }
    }

    public static string Hoje { get { return DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); } }

    public void Somar(long down, long up)
    {
        long[] t;
        if (!Dias.TryGetValue(Hoje, out t)) { t = new long[2]; Dias[Hoje] = t; }
        t[0] += down; t[1] += up;
    }

    // prefixo: "2026-12-01" para um dia, "2026-12" para um mês.
    public long[] Total(string prefixo)
    {
        return Total(Dias, prefixo);
    }

    public static long[] Total(IEnumerable<KeyValuePair<string, long[]>> dias, string prefixo)
    {
        long[] s = new long[2];
        foreach (KeyValuePair<string, long[]> d in dias)
            if (d.Key.StartsWith(prefixo, StringComparison.Ordinal)) { s[0] += d.Value[0]; s[1] += d.Value[1]; }
        return s;
    }

    public void Salvar()
    {
        List<string> l = new List<string>();
        foreach (KeyValuePair<string, long[]> d in Dias) l.Add(d.Key + ";" + d.Value[0] + ";" + d.Value[1]);
        Arquivos.Gravar("historico.csv", l);
    }
}

static class Formato
{
    public static string Velocidade(double bytesPorSegundo, bool emBytes)
    {
        if (emBytes) return Tamanho(bytesPorSegundo) + "/s";
        double bits = bytesPorSegundo * 8;
        if (bits >= 1e9) return (bits / 1e9).ToString("0.00") + " Gbps";
        if (bits >= 1e6) return (bits / 1e6).ToString("0.0") + " Mbps";
        return (bits / 1e3).ToString("0") + " kbps";
    }

    public static string Tamanho(double b)
    {
        if (b >= 1073741824) return (b / 1073741824).ToString("0.00") + " GB";
        if (b >= 1048576) return (b / 1048576).ToString("0.0") + " MB";
        if (b >= 1024) return (b / 1024).ToString("0") + " KB";
        return b.ToString("0") + " B";
    }

    public static string Ms(double v) { return v < 0 ? "--" : v.ToString("0") + " ms"; }
}

// Native DNS-over-HTTPS comparison. Measurements use three samples and report
// the median; no machine DNS settings are changed.
class ResultadoDns
{
    public string Provedor, Endereco;
    public double Mediana = -1;
    public int Amostras;
    public string Erro = "";
}

static class AnalisadorDns
{
    public static double Mediana(IList<double> amostras)
    {
        if (amostras == null || amostras.Count == 0) return -1;
        List<double> ordenados = new List<double>(amostras); ordenados.Sort();
        int n = ordenados.Count;
        return n % 2 == 1 ? ordenados[n / 2] : (ordenados[n / 2 - 1] + ordenados[n / 2]) / 2.0;
    }
    public static List<ResultadoDns> Medir(string nome)
    {
        List<ResultadoDns> saida = new List<ResultadoDns>();
        saida.Add(MedirUm("Sistema", null, nome));
        saida.Add(MedirUm("Cloudflare", "https://cloudflare-dns.com/dns-query", nome));
        saida.Add(MedirUm("Google", "https://dns.google/resolve", nome));
        return saida;
    }

    static ResultadoDns MedirUm(string provedor, string endpoint, string nome)
    {
        ResultadoDns r = new ResultadoDns(); r.Provedor = provedor;
        List<double> tempos = new List<double>();
        for (int i = 0; i < 3; i++)
        {
            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                if (endpoint == null)
                {
                    IAsyncResult consulta = Dns.BeginGetHostAddresses(nome, null, null);
                    if (!consulta.AsyncWaitHandle.WaitOne(2500)) throw new WebException("DNS timeout");
                    IPAddress[] enderecos = Dns.EndGetHostAddresses(consulta);
                    if (enderecos.Length == 0) throw new WebException("No DNS answer");
                    r.Endereco = enderecos[0].ToString();
                }
                else
                {
                    string url = endpoint + (endpoint.Contains("?") ? "&" : "?") + "name=" + Uri.EscapeDataString(nome) + "&type=A";
                    HttpWebRequest q = (HttpWebRequest)WebRequest.Create(url);
                    q.Accept = "application/dns-json, application/json";
                    q.Timeout = 2500; q.ReadWriteTimeout = 2500;
                    using (HttpWebResponse resp = (HttpWebResponse)q.GetResponse())
                    using (System.IO.StreamReader leitor = new System.IO.StreamReader(resp.GetResponseStream()))
                    {
                        string corpo = leitor.ReadToEnd();
                        System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(corpo, "\\\"data\\\"\\s*:\\s*\\\"([^\\\"]+)\\\"");
                        if (!m.Success) throw new WebException("Sem resposta DNS válida");
                        r.Endereco = m.Groups[1].Value;
                    }
                }
                sw.Stop(); tempos.Add(sw.Elapsed.TotalMilliseconds);
            }
            catch (Exception e) { r.Erro = e is WebException && e.Message.Contains("valid") ? e.Message : "Falha de resolução ou timeout"; }
        }
        r.Amostras = tempos.Count;
        r.Mediana = Mediana(tempos);
        return r;
    }
}

class HistoricoDispositivo
{
    public static Dictionary<string, string[]> Ler()
    {
        Dictionary<string, string[]> d = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        foreach (string linha in Arquivos.Ler("dispositivos.csv"))
        {
            string[] p = linha.Split(';');
            if (p.Length >= 4) d[p[0]] = p;
        }
        return d;
    }
}
