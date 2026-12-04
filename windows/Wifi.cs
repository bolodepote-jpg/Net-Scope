using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

class WifiInfo
{
    public string Ssid = "", Bssid = "", Radio = "", Seguranca = "";
    public int Sinal = -1, Canal;       // sinal em %, 0..100
    public double Rx = -1, Tx = -1;     // Mbps
    public bool Conectado;
}

class RedeVizinha
{
    public string Ssid = "", Bssid = "", Radio = "";
    public int Sinal = -1, Canal;
}

// Lê o Wi-Fi pelo netsh (saída em inglês ou português).
static class WifiLeitor
{
    static readonly Regex Linha = new Regex(@"^\s*([^:]+?)\s*:\s*(.*?)\s*$", RegexOptions.Compiled);

    static int Numero(string s)
    {
        Match m = Regex.Match(s, @"\d+");
        int n;
        return m.Success && int.TryParse(m.Value, out n) ? n : -1;
    }

    // Retorna null se não houver adaptador Wi-Fi ou o serviço estiver parado.
    public static WifiInfo Interface()
    {
        string saida;
        if (Comando.Executar("netsh", "wlan show interfaces", 6000, out saida) != 0) return null;
        WifiInfo w = new WifiInfo();
        bool achou = false;
        foreach (string l in saida.Split('\n'))
        {
            Match m = Linha.Match(l.TrimEnd('\r'));
            if (!m.Success) continue;
            string k = m.Groups[1].Value.ToLowerInvariant(), v = m.Groups[2].Value;
            if (k == "ssid") { w.Ssid = v; achou = true; }
            else if (k == "bssid") w.Bssid = v;
            else if (k.IndexOf("signal") >= 0 || k.IndexOf("sinal") >= 0) w.Sinal = Math.Min(100, Numero(v));
            else if (k.IndexOf("channel") >= 0 || k.IndexOf("canal") >= 0) w.Canal = Math.Max(0, Numero(v));
            else if (k.IndexOf("transmit") >= 0 || k.IndexOf("transmiss") >= 0) w.Tx = Numero(v);
            else if (k.IndexOf("receive") >= 0 || k.IndexOf("recep") >= 0) w.Rx = Numero(v);
            else if (k.StartsWith("radio") || k.IndexOf("dio") >= 0) w.Radio = v;
            else if (k.StartsWith("authentication") || k.StartsWith("autentica")) w.Seguranca = v;
            else if (k == "state" || k == "estado") w.Conectado = v.Equals("connected", StringComparison.OrdinalIgnoreCase) || v.Equals("conectado", StringComparison.OrdinalIgnoreCase);
        }
        return achou ? w : null;
    }

    public static List<RedeVizinha> Redes()
    {
        List<RedeVizinha> lista = new List<RedeVizinha>();
        string saida;
        if (Comando.Executar("netsh", "wlan show networks mode=bssid", 10000, out saida) != 0) return lista;
        string ssid = "";
        RedeVizinha atual = null;
        foreach (string l in saida.Split('\n'))
        {
            Match m = Linha.Match(l.TrimEnd('\r'));
            if (!m.Success) continue;
            string k = m.Groups[1].Value.ToLowerInvariant(), v = m.Groups[2].Value;
            if (Regex.IsMatch(k, @"^ssid\s+\d+$")) { ssid = v; atual = null; }
            else if (Regex.IsMatch(k, @"^bssid\s+\d+$")) { atual = new RedeVizinha(); atual.Ssid = ssid; atual.Bssid = v; lista.Add(atual); }
            else if (atual == null) continue;
            else if (k.IndexOf("signal") >= 0 || k.IndexOf("sinal") >= 0) atual.Sinal = Math.Min(100, Numero(v));
            else if (k.IndexOf("channel") >= 0 || k.IndexOf("canal") >= 0) atual.Canal = Math.Max(0, Numero(v));
            else if (k.StartsWith("radio") || k.IndexOf("dio") >= 0) atual.Radio = v;
        }
        return lista;
    }

    public static string Banda(int canal)
    {
        if (canal <= 0) return "--";
        return canal <= 14 ? "2,4 GHz" : "5/6 GHz";
    }

    // 2,4 GHz: canais vizinhos (a menos de 5) se atrapalham. Escolhe entre 1, 6 e 11 o menos congestionado.
    public static int MelhorCanal24(List<RedeVizinha> redes, out double[] carga)
    {
        carga = new double[3];
        int[] candidatos = { 1, 6, 11 };
        for (int i = 0; i < 3; i++)
            foreach (RedeVizinha r in redes)
            {
                if (r.Canal < 1 || r.Canal > 14) continue;
                int d = Math.Abs(r.Canal - candidatos[i]);
                if (d < 5) carga[i] += Math.Max(5, r.Sinal) / 100.0 * (1.0 - d / 5.0);
            }
        int melhor = 0;
        for (int i = 1; i < 3; i++) if (carga[i] < carga[melhor]) melhor = i;
        return candidatos[melhor];
    }
}
