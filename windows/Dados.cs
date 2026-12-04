using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

static class Arquivos
{
    static readonly object trava = new object();
    public static string UltimaFalha = "";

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

    // Grava em um arquivo temporário e troca, para não deixar o arquivo pela metade.
    public static void Gravar(string nome, IEnumerable<string> linhas)
    {
        lock (trava)
        {
            try
            {
                Directory.CreateDirectory(Pasta);
                string destino = Path.Combine(Pasta, nome), temporario = destino + ".tmp";
                File.WriteAllLines(temporario, linhas, new UTF8Encoding(false));
                if (File.Exists(destino)) File.Replace(temporario, destino, null);
                else File.Move(temporario, destino);
                UltimaFalha = "";
            }
            catch (IOException e) { UltimaFalha = nome + ": " + e.Message; }
            catch (UnauthorizedAccessException e) { UltimaFalha = nome + ": " + e.Message; }
        }
    }
}

// Configuração em %APPDATA%\Netscope\config.ini (chave=valor).
static class Config
{
    static Dictionary<string, string> valores;
    static readonly object trava = new object();

    static void Carregar()
    {
        valores = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string linha in Arquivos.Ler("config.ini"))
        {
            int i = linha.IndexOf('=');
            if (i > 0) valores[linha.Substring(0, i)] = linha.Substring(i + 1);
        }
    }

    public static string Obter(string chave, string padrao)
    {
        lock (trava)
        {
            if (valores == null) Carregar();
            string v;
            return valores.TryGetValue(chave, out v) ? v : padrao;
        }
    }

    public static bool Bool(string chave, bool padrao)
    {
        string v = Obter(chave, padrao ? "1" : "0");
        return v == "1";
    }

    public static int Inteiro(string chave, int padrao, int minimo, int maximo)
    {
        int n;
        if (!int.TryParse(Obter(chave, ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) n = padrao;
        return Math.Max(minimo, Math.Min(maximo, n));
    }

    public static void Definir(string chave, string valor)
    {
        lock (trava)
        {
            if (valores == null) Carregar();
            valores[chave] = valor.Replace("\r", " ").Replace("\n", " ");
            List<string> linhas = new List<string>();
            foreach (KeyValuePair<string, string> par in valores) linhas.Add(par.Key + "=" + par.Value);
            Arquivos.Gravar("config.ini", linhas);
        }
    }

    public static void Definir(string chave, bool valor) { Definir(chave, valor ? "1" : "0"); }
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
            if (v.Length == 3 && v[0].Length == 10 && long.TryParse(v[1], out d) && long.TryParse(v[2], out u)) Dias[v[0]] = new long[] { d, u };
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
    public long[] Total(string prefixo) { return Total(Dias, prefixo); }

    public static long[] Total(IEnumerable<KeyValuePair<string, long[]>> dias, string prefixo)
    {
        long[] s = new long[2];
        foreach (KeyValuePair<string, long[]> d in dias)
            if (d.Key.StartsWith(prefixo, StringComparison.Ordinal)) { s[0] += d.Value[0]; s[1] += d.Value[1]; }
        return s;
    }

    // Últimos n dias (do mais antigo ao de hoje), com zero nos dias sem dados.
    public List<long[]> Ultimos(int n, List<string> datas)
    {
        List<long[]> r = new List<long[]>();
        for (int i = n - 1; i >= 0; i--)
        {
            string dia = DateTime.Now.Date.AddDays(-i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            long[] t;
            r.Add(Dias.TryGetValue(dia, out t) ? new long[] { t[0], t[1] } : new long[2]);
            if (datas != null) datas.Add(dia);
        }
        return r;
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

    public static string Duracao(TimeSpan t)
    {
        if (t.TotalMinutes < 1) return t.TotalSeconds.ToString("0") + " s";
        if (t.TotalHours < 1) return (int)t.TotalMinutes + " min " + t.Seconds + " s";
        return (int)t.TotalHours + " h " + t.Minutes + " min";
    }
}

// Valida o que o usuário digita antes de usar como destino de rede.
static class Entrada
{
    // Nome de máquina, IPv4 ou IPv6 simples: letras, dígitos, ponto, hífen e dois-pontos.
    public static bool HostValido(string s)
    {
        if (string.IsNullOrEmpty(s) || s.Length > 253 || s[0] == '-' || s[0] == '.') return false;
        foreach (char c in s)
            if (!(c >= 'a' && c <= 'z') && !(c >= 'A' && c <= 'Z') && !(c >= '0' && c <= '9') && c != '.' && c != '-' && c != ':') return false;
        return true;
    }

    public static bool PortaValida(string s, out int porta)
    {
        return int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out porta) && porta >= 1 && porta <= 65535;
    }

    // Aceita "host:porta" ou "host porta". IPv6 puro não é aceito aqui.
    public static bool HostEPorta(string texto, out string host, out int porta)
    {
        host = ""; porta = 0;
        texto = texto.Trim();
        int i = texto.LastIndexOfAny(new char[] { ':', ' ' });
        if (i <= 0 || i >= texto.Length - 1) return false;
        host = texto.Substring(0, i).Trim();
        return host.IndexOf(':') < 0 && HostValido(host) && PortaValida(texto.Substring(i + 1).Trim(), out porta);
    }
}
