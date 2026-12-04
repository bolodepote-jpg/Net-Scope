using System;
using System.Collections.Generic;
using System.Net.NetworkInformation;

// Ações de manutenção da rede. Nada aqui muda o DNS configurado nem a velocidade contratada.
static class Otimizar
{
    // Retorna uma linha de resultado já traduzida.
    static string Rodar(string titulo, string programa, string argumentos, int limiteMs)
    {
        string saida;
        int codigo = Comando.Executar(programa, argumentos, limiteMs, out saida);
        if (codigo == 0) return "✓ " + Idioma.T(titulo);
        string detalhe = "";
        foreach (string l in saida.Split('\n'))
            if (l.Trim().Length > 0) { detalhe = l.Trim(); break; }
        if (detalhe.Length > 90) detalhe = detalhe.Substring(0, 90);
        if (codigo == -1 && detalhe == "") detalhe = Idioma.T("não foi possível executar ou passou do tempo");
        return "✗ " + Idioma.T(titulo) + (detalhe == "" ? "" : " — " + detalhe);
    }

    public static string LimparDns() { return Rodar("Cache DNS limpo", "ipconfig", "/flushdns", 10000); }
    public static string LimparArp() { return Rodar("Cache ARP limpo", "netsh", "interface ip delete arpcache", 10000); }
    public static string RenovarIp() { return Rodar("IP renovado", "ipconfig", "/renew", 40000); }

    public static List<string> Reparar()
    {
        List<string> l = new List<string>();
        l.Add(Rodar("Winsock reiniciado", "netsh", "winsock reset", 20000));
        l.Add(Rodar("TCP/IP reiniciado", "netsh", "int ip reset", 20000));
        return l;
    }

    static double MediaPing(int n)
    {
        double soma = 0; int ok = 0;
        for (int i = 0; i < n; i++)
        {
            double p = Qualidade.Pingar("1.1.1.1", 1000);
            if (p >= 0) { soma += p; ok++; }
        }
        return ok == 0 ? -1 : soma / ok;
    }

    // Limpa os caches, mede antes/depois e aponta o DNS mais rápido. Roda fora da interface.
    public static List<string> Agora()
    {
        List<string> l = new List<string>();
        double antes = MediaPing(4);
        l.Add(LimparDns());
        l.Add(LimparArp());
        double depois = MediaPing(4);
        l.Add(Idioma.T("Ping para a internet: ") + Formato.Ms(antes) + " → " + Formato.Ms(depois));
        List<ResultadoDns> dns = AnalisadorDns.Medir("example.com");
        ResultadoDns melhor = null;
        foreach (ResultadoDns r in dns)
            if (r.Mediana >= 0 && (melhor == null || r.Mediana < melhor.Mediana)) melhor = r;
        if (melhor != null) l.Add(Idioma.T("DNS mais rápido agora: ") + Idioma.T(melhor.Nome) + " (" + Formato.Ms(melhor.Mediana) + ")");
        return l;
    }
}
