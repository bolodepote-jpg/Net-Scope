using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

class Aparelho
{
    public string Ip, Mac, Nome = "", Nota = "";
    public string PrimeiraObservacao = "", UltimaObservacao = "";
    public uint Ordem;
}

static class Dispositivos
{
    public static uint Numero(IPAddress ip)
    {
        byte[] b = ip.GetAddressBytes();
        return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]);
    }

    static string Texto(uint n)
    {
        return (n >> 24) + "." + ((n >> 16) & 255) + "." + ((n >> 8) & 255) + "." + (n & 255);
    }

    // Procura aparelhos na sub-rede local (no máximo 254 endereços). Roda fora da interface.
    public static List<Aparelho> Procurar(Conexao c)
    {
        List<Aparelho> lista = new List<Aparelho>();
        if (c.Ip == null || c.Mascara == null) return lista;
        uint meu = Numero(c.Ip), mascara = Numero(c.Mascara);
        uint rede = meu & mascara, fim = rede | ~mascara;
        // Respeita a sub-rede real e limita a descoberta a 254 hosts.
        // Em redes maiores, a varredura cobre o início do intervalo; não altera
        // artificialmente a máscara para /24.
        ulong inicio = (ulong)rede + 1UL;
        ulong limite = Math.Min((ulong)fim, inicio + 254UL);
        if (inicio >= limite) return lista;
        List<uint> alvos = new List<uint>();
        for (ulong a = inicio; a < limite; a++) if ((uint)a != meu) alvos.Add((uint)a);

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
        Dictionary<uint, string> arp = TabelaArp(c.Indice);
        foreach (KeyValuePair<uint, string> par in arp)
        {
            if ((ulong)par.Key < inicio || (ulong)par.Key >= limite || par.Key == meu) continue;
            lista.Add(Novo(par.Key, par.Value, c.Roteador));
        }
        string meuMac = "--";
        if (c.Placa != null)
        {
            byte[] b = c.Placa.GetPhysicalAddress().GetAddressBytes();
            if (b.Length == 6) meuMac = BitConverter.ToString(b).Replace('-', ':');
        }
        Aparelho eu = Novo(meu, meuMac, c.Roteador);
        eu.Nota = "Este computador"; eu.Nome = Environment.MachineName;
        lista.Add(eu);
        lista.Sort(delegate(Aparelho x, Aparelho y) { return x.Ordem.CompareTo(y.Ordem); });
        Nomear(lista);
        return lista;
    }

    static Aparelho Novo(uint ip, string mac, string roteador)
    {
        Aparelho a = new Aparelho();
        a.Ordem = ip; a.Ip = Texto(ip); a.Mac = mac;
        if (a.Ip == roteador) a.Nota = "Roteador";
        else if (mac.Length > 1 && "26AE".IndexOf(mac[1]) >= 0) a.Nota = "MAC privado (comum em celulares)";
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
