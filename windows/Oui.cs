using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

// Fabricante pelo endereço MAC (tabela IEEE embutida no programa).
static class Oui
{
    static Dictionary<string, string> tabela;
    static readonly object trava = new object();

    static void Carregar()
    {
        tabela = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("oui.txt"))
            {
                if (s == null) return;
                using (StreamReader r = new StreamReader(s, Encoding.UTF8))
                {
                    string linha;
                    while ((linha = r.ReadLine()) != null)
                        if (linha.Length > 7 && linha[6] == ' ') tabela[linha.Substring(0, 6)] = linha.Substring(7);
                }
            }
        }
        catch (IOException) { }
    }

    // O segundo dígito do primeiro byte 2, 6, A ou E indica endereço administrado localmente (aleatório).
    public static bool Privado(string mac)
    {
        return mac != null && mac.Length > 1 && "26AEae".IndexOf(mac[1]) >= 0;
    }

    // Vazio quando desconhecido ou privado.
    public static string Nome(string mac)
    {
        if (mac == null || mac.Length < 8 || Privado(mac)) return "";
        string chave = (mac.Substring(0, 2) + mac.Substring(3, 2) + mac.Substring(6, 2)).ToUpperInvariant();
        lock (trava)
        {
            if (tabela == null) Carregar();
            string v;
            return tabela.TryGetValue(chave, out v) ? v : "";
        }
    }
}
