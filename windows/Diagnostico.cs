using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;

// Relatório de rede para exportar. Não inclui o IP público nem nomes de aparelhos.
static class Diagnostico
{
    static string Icmp(string alvo)
    {
        if (alvo == "") return Idioma.T("Indisponível");
        double ms = Qualidade.Pingar(alvo, 1500);
        return ms >= 0 ? Idioma.T("Acessível") + " (" + ms.ToString("0") + " ms)" : Idioma.T("Sem resposta ICMP");
    }

    static string Https()
    {
        try
        {
            HttpWebRequest q = (HttpWebRequest)WebRequest.Create("https://example.com/");
            q.Timeout = 4000; q.ReadWriteTimeout = 4000; q.UserAgent = "Netscope";
            using (HttpWebResponse r = (HttpWebResponse)q.GetResponse()) return Idioma.T("HTTPS acessível") + " (" + (int)r.StatusCode + ")";
        }
        catch (WebException) { return Idioma.T("HTTPS falhou / tempo esgotado"); }
        catch (System.IO.IOException) { return Idioma.T("HTTPS falhou / tempo esgotado"); }
    }

    // Faz testes de rede: rodar fora da interface.
    public static string Montar(Conexao c, List<Queda> quedas)
    {
        StringBuilder s = new StringBuilder();
        s.AppendLine(Idioma.T("Diagnóstico de rede do Netscope"));
        s.AppendLine(Idioma.T("Gerado (horário local): ") + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        s.AppendLine(Idioma.T("Interface: ") + c.Nome + (c.Descricao == "" ? "" : " (" + c.Descricao + ")"));
        s.AppendLine(Idioma.T("Estado do link: ") + (c.Placa == null ? Idioma.T("Indisponível") : Idioma.T("Ativo")));
        s.AppendLine(Idioma.T("Endereço local: ") + c.IpLocal);
        s.AppendLine(Idioma.T("Gateway: ") + (c.Roteador == "" ? Idioma.T("Indisponível") : c.Roteador));
        s.AppendLine(Idioma.T("DNS configurado: ") + c.Dns);
        s.AppendLine(Idioma.T("ICMP do gateway: ") + Icmp(c.Roteador));
        s.AppendLine(Idioma.T("ICMP externo (1.1.1.1): ") + Icmp("1.1.1.1"));
        s.AppendLine(Idioma.T("HTTPS (example.com): ") + Https());
        s.AppendLine();
        s.AppendLine(Idioma.T("Quedas recentes:"));
        int n = 0;
        for (int i = quedas.Count - 1; i >= 0 && n < 10; i--, n++)
        {
            Queda q = quedas[i];
            s.AppendLine("  " + q.Inicio.ToString("yyyy-MM-dd HH:mm:ss") + "  " +
                (q.Fim.HasValue ? Formato.Duracao(q.Fim.Value - q.Inicio) : Idioma.T("sem retorno registrado")) + "  " + Idioma.T(q.Origem));
        }
        if (n == 0) s.AppendLine("  " + Idioma.T("Nenhuma queda registrada."));
        s.AppendLine();
        s.AppendLine(Idioma.T("Falha de ICMP isolada não significa que a internet está indisponível. O IP público e nomes dos dispositivos foram omitidos."));
        return s.ToString();
    }

    public static string EmHtml(string texto)
    {
        return "<!doctype html><meta charset=\"utf-8\"><title>" + Idioma.T("Diagnóstico de rede do Netscope") + "</title><pre>" +
            System.Security.SecurityElement.Escape(texto) + "</pre>";
    }
}
