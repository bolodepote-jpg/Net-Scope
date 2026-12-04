using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

class Ligacao
{
    public string Programa = "", Ip = "";
    public int Pid, Porta, Quantidade = 1;
    public bool Publica;
}

class Origem
{
    public string Empresa = "", Lugar = "";
}

// Lista as conexões TCP abertas agora.
static class Conexoes
{
    public static List<Ligacao> Ler()
    {
        Dictionary<string, Ligacao> d = new Dictionary<string, Ligacao>();
        Dictionary<int, string> nomes = new Dictionary<int, string>();
        Tabela(2, d, nomes);
        Tabela(23, d, nomes);
        List<Ligacao> l = new List<Ligacao>(d.Values);
        l.Sort(delegate(Ligacao a, Ligacao b)
        {
            int r = b.Publica.CompareTo(a.Publica);
            if (r == 0) r = string.Compare(a.Programa, b.Programa, StringComparison.OrdinalIgnoreCase);
            return r != 0 ? r : string.CompareOrdinal(a.Ip, b.Ip);
        });
        return l;
    }

    static void Tabela(int familia, Dictionary<string, Ligacao> destino, Dictionary<int, string> nomes)
    {
        int tamanho = 0;
        Nativo.GetExtendedTcpTable(IntPtr.Zero, ref tamanho, false, familia, 5, 0);
        if (tamanho <= 0) return;
        tamanho += 4096;
        IntPtr memoria = Marshal.AllocHGlobal(tamanho);
        try
        {
            if (Nativo.GetExtendedTcpTable(memoria, ref tamanho, false, familia, 5, 0) != 0) return;
            int total = Marshal.ReadInt32(memoria);
            int passo = familia == 2 ? 24 : 56;
            for (int n = 0; n < total; n++)
            {
                byte[] r = new byte[passo];
                Marshal.Copy(new IntPtr(memoria.ToInt64() + 4 + n * passo), r, 0, passo);
                if (BitConverter.ToInt32(r, familia == 2 ? 0 : 48) != 5) continue; // só estabelecidas
                byte[] b = new byte[familia == 2 ? 4 : 16];
                Array.Copy(r, familia == 2 ? 12 : 24, b, 0, b.Length);
                IPAddress ip = new IPAddress(b);
                // IPv4 escrito no formato IPv6 (::ffff:a.b.c.d).
                if (b.Length == 16 && ip.IsIPv4MappedToIPv6) ip = new IPAddress(new byte[] { b[12], b[13], b[14], b[15] });
                if (IPAddress.IsLoopback(ip)) continue;
                int posPorta = familia == 2 ? 16 : 44;
                int porta = r[posPorta] << 8 | r[posPorta + 1];
                int pid = BitConverter.ToInt32(r, familia == 2 ? 20 : 52);
                string nome;
                if (!nomes.TryGetValue(pid, out nome)) { nome = Programas.NomeDo(pid); nomes[pid] = nome; }
                string chave = nome + "|" + ip + "|" + porta;
                Ligacao x;
                if (destino.TryGetValue(chave, out x)) { x.Quantidade++; continue; }
                x = new Ligacao();
                x.Programa = nome; x.Pid = pid; x.Ip = ip.ToString(); x.Porta = porta; x.Publica = EhPublico(ip);
                destino[chave] = x;
            }
        }
        finally { Marshal.FreeHGlobal(memoria); }
    }

    // Falso para endereços de rede local, CGNAT, de grupo ou reservados.
    public static bool EhPublico(IPAddress ip)
    {
        byte[] b = ip.GetAddressBytes();
        if (b.Length == 16) return (b[0] & 0xE0) == 0x20;
        if (b[0] == 0 || b[0] == 10 || b[0] == 127 || b[0] >= 224) return false;
        if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return false;
        if (b[0] == 192 && b[1] == 168) return false;
        if (b[0] == 169 && b[1] == 254) return false;
        return !(b[0] == 100 && b[1] >= 64 && b[1] <= 127);
    }
}

// Consulta de quem é cada IP (ipwho.is). Uma consulta por vez; o resultado fica só na memória.
// Usada somente pela thread da interface.
class Origens
{
    readonly Dictionary<string, Origem> prontas = new Dictionary<string, Origem>();
    bool ocupado;
    DateTime liberado = DateTime.MinValue;
    public string Aviso = "";

    public Origem Ver(string ip)
    {
        Origem o;
        return prontas.TryGetValue(ip, out o) ? o : null;
    }

    public void Consultar(List<Ligacao> lista, Action<Action> naTela)
    {
        if (ocupado || DateTime.Now < liberado) return;
        string alvo = null;
        foreach (Ligacao l in lista)
            if (l.Publica && !prontas.ContainsKey(l.Ip)) { alvo = l.Ip; break; }
        if (alvo == null) return;
        ocupado = true;
        string ip = alvo;
        ThreadPool.QueueUserWorkItem(delegate
        {
            int codigo;
            string json = Baixar("https://ipwho.is/" + ip, out codigo);
            naTela(delegate { Guardar(ip, json, codigo); });
        });
    }

    void Guardar(string ip, string json, int codigo)
    {
        ocupado = false;
        liberado = DateTime.Now.AddSeconds(1);
        if (codigo == 429) { liberado = DateTime.Now.AddHours(1); Aviso = "Limite diário do ipwho.is atingido."; return; }
        if (json == null) { liberado = DateTime.Now.AddSeconds(30); Aviso = "Sem resposta do ipwho.is; tentando de novo."; return; }
        Aviso = "";
        Origem o = new Origem();
        o.Empresa = Provedor.Campo(json, "org");
        if (o.Empresa == "") o.Empresa = Provedor.Campo(json, "isp");
        if (o.Empresa == "") o.Empresa = "Não identificada";
        string cidade = Provedor.Campo(json, "city"), pais = Provedor.Campo(json, "country");
        o.Lugar = cidade != "" && pais != "" ? cidade + ", " + pais : cidade + pais;
        prontas[ip] = o;
    }

    static string Baixar(string url, out int codigo)
    {
        codigo = 0;
        try
        {
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = "Netscope"; r.Timeout = 6000; r.ReadWriteTimeout = 6000;
            using (WebResponse resposta = r.GetResponse())
            using (StreamReader leitor = new StreamReader(resposta.GetResponseStream(), Encoding.UTF8))
                return leitor.ReadToEnd();
        }
        catch (WebException e)
        {
            HttpWebResponse h = e.Response as HttpWebResponse;
            if (h != null) { codigo = (int)h.StatusCode; h.Close(); }
            return null;
        }
        catch (IOException) { return null; }
    }
}
