using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

class Aparelho
{
    public string Ip = "", Mac = "--", Nome = "", Apelido = "", Fabricante = "", Nota = "";
    public string Primeira = "", Ultima = "";
    public uint Ordem;
    public bool Online = true, Novo, Roteador, Eu;

    // Chave do inventário: MAC, ou o IP quando não há MAC.
    public string Chave { get { return Mac != "--" && Mac != "" ? Mac.ToUpperInvariant() : Ip; } }

    // O que aparece no mapa e nas listas.
    public string Rotulo { get { return Apelido != "" ? Apelido : Nome != "" ? Nome : Fabricante != "" ? Fabricante : Ip; } }
}

class Varredura
{
    public List<Aparelho> Lista = new List<Aparelho>();
    public string IdRede = "";
    public bool Linha;   // primeira varredura desta rede (ninguém é "Novo")
    public int Novos;
}

static class Dispositivos
{
    public static uint Numero(IPAddress ip)
    {
        byte[] b = ip.GetAddressBytes();
        return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]);
    }

    public static string Texto(uint n)
    {
        return (n >> 24) + "." + ((n >> 16) & 255) + "." + ((n >> 8) & 255) + "." + (n & 255);
    }

    // Procura aparelhos na sub-rede (no máximo 254 endereços: em redes maiores que /24, só a faixa /24 do seu IP).
    // Roda fora da interface.
    public static Varredura Procurar(Conexao c)
    {
        Varredura resultado = new Varredura();
        List<Aparelho> lista = resultado.Lista;
        if (c.Ip == null || c.Mascara == null) return resultado;
        uint meu = Numero(c.Ip), mascara = Numero(c.Mascara) | 0xFFFFFF00u;
        uint rede = meu & mascara, fim = rede | ~mascara;
        List<uint> alvos = new List<uint>();
        for (uint a = rede + 1; a < fim; a++) if (a != meu) alvos.Add(a);

        int proximo = -1;
        List<Thread> threads = new List<Thread>();
        for (int n = 0; n < 32; n++)
        {
            Thread t = new Thread(delegate()
            {
                using (Ping p = new Ping())
                {
                    int i;
                    while ((i = Interlocked.Increment(ref proximo)) < alvos.Count)
                    {
                        try { p.Send(Texto(alvos[i]), 700); }
                        catch (PingException) { }
                        catch (InvalidOperationException) { }
                    }
                }
            });
            t.IsBackground = true; t.Start(); threads.Add(t);
        }
        foreach (Thread t in threads) t.Join();

        // A tabela ARP inclui aparelhos que não respondem ao ping.
        foreach (KeyValuePair<uint, string> par in TabelaArp(c.Indice))
        {
            if (par.Key <= rede || par.Key >= fim || par.Key == meu) continue;
            lista.Add(Novo(par.Key, par.Value, c.Roteador));
        }
        Aparelho eu = Novo(meu, c.Mac, c.Roteador);
        eu.Eu = true; eu.Roteador = false; eu.Nome = Environment.MachineName; eu.Nota = "Este computador";
        lista.Add(eu);
        lista.Sort(delegate(Aparelho x, Aparelho y) { return x.Ordem.CompareTo(y.Ordem); });
        Nomear(lista);

        string idRede = "ip-" + (c.Roteador == "" ? "sem-roteador" : c.Roteador);
        foreach (Aparelho a in lista)
            if (a.Roteador && a.Mac != "--") { idRede = a.Mac.Replace(":", "").ToLowerInvariant(); break; }
        resultado.IdRede = idRede;
        return resultado;
    }

    static Aparelho Novo(uint ip, string mac, string roteador)
    {
        Aparelho a = new Aparelho();
        a.Ordem = ip; a.Ip = Texto(ip); a.Mac = mac;
        a.Roteador = a.Ip == roteador;
        a.Fabricante = Oui.Nome(mac);
        if (a.Roteador) a.Nota = "Roteador";
        else if (Oui.Privado(mac)) a.Nota = "MAC privado (comum em celulares)";
        return a;
    }

    static void Nomear(List<Aparelho> lista)
    {
        object trava = new object();
        Dictionary<string, string> nomes = new Dictionary<string, string>();
        List<Thread> threads = new List<Thread>();
        foreach (Aparelho a in lista)
        {
            if (a.Nome != "") continue;
            string ip = a.Ip;
            Thread t = new Thread(delegate()
            {
                try
                {
                    string nome = Dns.GetHostEntry(IPAddress.Parse(ip)).HostName;
                    if (nome != ip) lock (trava) nomes[ip] = nome;
                }
                catch (SocketException) { }
                catch (ArgumentException) { }
            });
            t.IsBackground = true; t.Start(); threads.Add(t);
        }
        DateTime limite = DateTime.Now.AddSeconds(4);
        foreach (Thread t in threads) t.Join(Math.Max(0, (int)(limite - DateTime.Now).TotalMilliseconds));
        lock (trava)
            foreach (Aparelho a in lista)
            {
                string nome;
                if (nomes.TryGetValue(a.Ip, out nome)) a.Nome = nome;
            }
    }

    static Dictionary<uint, string> TabelaArp(int indice)
    {
        Dictionary<uint, string> d = new Dictionary<uint, string>();
        int tamanho = 0;
        Nativo.GetIpNetTable(IntPtr.Zero, ref tamanho, false);
        if (tamanho <= 0) return d;
        tamanho += 2048;
        IntPtr m = Marshal.AllocHGlobal(tamanho);
        try
        {
            if (Nativo.GetIpNetTable(m, ref tamanho, false) != 0) return d;
            int total = Marshal.ReadInt32(m);
            for (int n = 0; n < total; n++)
            {
                byte[] r = new byte[24];
                Marshal.Copy(new IntPtr(m.ToInt64() + 4 + n * 24), r, 0, 24);
                int placa = BitConverter.ToInt32(r, 0), compr = BitConverter.ToInt32(r, 4), tipo = BitConverter.ToInt32(r, 20);
                // Ignora entradas inválidas, de outra placa, de grupo (multicast) ou vazias.
                if (placa != indice || compr != 6 || tipo == 2 || (r[8] & 1) != 0) continue;
                if ((r[8] | r[9] | r[10] | r[11] | r[12] | r[13]) == 0) continue;
                uint ip = (uint)(r[16] << 24 | r[17] << 16 | r[18] << 8 | r[19]);
                d[ip] = BitConverter.ToString(r, 8, 6).Replace('-', ':');
            }
        }
        finally { Marshal.FreeHGlobal(m); }
        return d;
    }
}

// Inventário por rede: primeira/última vez visto e apelidos. Fica só neste computador.
static class Inventario
{
    const int Maximo = 500;

    static string Arquivo(string idRede) { return "dispositivos-" + idRede + ".csv"; }

    static string Limpo(string s) { return (s ?? "").Replace(";", " ").Replace("\r", " ").Replace("\n", " ").Trim(); }

    public static Dictionary<string, string[]> Ler(string idRede)
    {
        Dictionary<string, string[]> d = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        foreach (string linha in Arquivos.Ler(Arquivo(idRede)))
        {
            string[] p = linha.Split(';');
            if (p.Length >= 6) d[p[0]] = p;
        }
        return d;
    }

    static void Gravar(string idRede, Dictionary<string, string[]> d)
    {
        List<string> l = new List<string>();
        foreach (string[] r in d.Values) l.Add(string.Join(";", r));
        Arquivos.Gravar(Arquivo(idRede), l);
    }

    // Junta a varredura ao inventário. A primeira varredura de uma rede é só a linha de base.
    public static void Mesclar(Varredura v)
    {
        Dictionary<string, string[]> antigo = Ler(v.IdRede);
        Dictionary<string, string[]> novo = new Dictionary<string, string[]>(antigo, StringComparer.OrdinalIgnoreCase);
        v.Linha = antigo.Count == 0;
        string agora = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        HashSet<string> vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Aparelho a in v.Lista)
        {
            string chave = a.Chave, primeira = agora, apelido = "";
            vistos.Add(chave);
            string[] r;
            if (antigo.TryGetValue(chave, out r)) { primeira = r[1]; apelido = r[5]; }
            else if (!v.Linha && !a.Eu) { a.Novo = true; v.Novos++; }
            a.Primeira = primeira; a.Ultima = agora; a.Apelido = apelido;
            novo[chave] = new string[] { chave, primeira, agora, a.Ip, Limpo(a.Nome), apelido };
        }
        foreach (KeyValuePair<string, string[]> kv in antigo)
        {
            if (vistos.Contains(kv.Key)) continue;
            string[] r = kv.Value;
            Aparelho o = new Aparelho();
            o.Online = false; o.Primeira = r[1]; o.Ultima = r[2]; o.Ip = r[3]; o.Nome = r[4]; o.Apelido = r[5];
            o.Mac = r[0].IndexOf(':') >= 0 ? r[0] : "--";
            o.Fabricante = Oui.Nome(o.Mac);
            o.Nota = "Visto anteriormente (offline)";
            uint n = 0;
            IPAddress ip;
            if (IPAddress.TryParse(o.Ip, out ip) && ip.AddressFamily == AddressFamily.InterNetwork) n = Dispositivos.Numero(ip);
            o.Ordem = n;
            v.Lista.Add(o);
        }
        // Mantém o arquivo pequeno: descarta os mais antigos sem apelido.
        if (novo.Count > Maximo)
        {
            List<string[]> ordenados = new List<string[]>(novo.Values);
            ordenados.Sort(delegate(string[] x, string[] y)
            {
                int c = (x[5] == "").CompareTo(y[5] == "");
                return c != 0 ? c : string.CompareOrdinal(y[2], x[2]);
            });
            novo = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < ordenados.Count && novo.Count < Maximo; i++) novo[ordenados[i][0]] = ordenados[i];
        }
        Gravar(v.IdRede, novo);
    }

    public static void DefinirApelido(string idRede, Aparelho a, string apelido)
    {
        apelido = Limpo(apelido);
        if (apelido.Length > 40) apelido = apelido.Substring(0, 40);
        Dictionary<string, string[]> d = Ler(idRede);
        string[] r;
        if (d.TryGetValue(a.Chave, out r)) r[5] = apelido;
        else
        {
            string agora = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            d[a.Chave] = new string[] { a.Chave, agora, agora, a.Ip, Limpo(a.Nome), apelido };
        }
        a.Apelido = apelido;
        Gravar(idRede, d);
    }

    public static void Limpar(string idRede)
    {
        Arquivos.Gravar(Arquivo(idRede), new string[0]);
    }
}
