using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Principal;

class Programa
{
    public string Nome;
    public int Conexoes;
    public double Down, Up;        // bytes por segundo
    public long TotalDown, TotalUp;
}

// Uso por programa. Sem administrador, só conta conexões.
// Com administrador, mede os bytes das conexões TCP (UDP/QUIC fica de fora).
class Programas
{
    class Anterior { public long In, Out; }

    Dictionary<string, Anterior> conexoes = new Dictionary<string, Anterior>();
    readonly Dictionary<string, long[]> totais = new Dictionary<string, long[]>();
    readonly Stopwatch relogio = new Stopwatch();

    public static bool EhAdmin()
    {
        using (WindowsIdentity i = WindowsIdentity.GetCurrent())
            return new WindowsPrincipal(i).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public List<Programa> Ler()
    {
        bool admin = EhAdmin();
        double tempo = relogio.IsRunning ? relogio.Elapsed.TotalSeconds : 0;
        relogio.Reset(); relogio.Start();
        // Depois de uma pausa longa, os bytes acumulados não viram velocidade.
        if (tempo > 10) { tempo = 0; conexoes.Clear(); }

        Dictionary<int, Programa> porPid = new Dictionary<int, Programa>();
        Dictionary<string, Anterior> novas = new Dictionary<string, Anterior>();
        Dictionary<int, long[]> bytes = new Dictionary<int, long[]>();
        Tabela(2, admin, porPid, novas, bytes);
        Tabela(23, admin, porPid, novas, bytes);
        conexoes = novas;

        Dictionary<string, Programa> porNome = new Dictionary<string, Programa>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<int, Programa> par in porPid)
        {
            string nome = NomeDo(par.Key);
            Programa p;
            if (!porNome.TryGetValue(nome, out p)) { p = new Programa(); p.Nome = nome; porNome[nome] = p; }
            p.Conexoes += par.Value.Conexoes;
            long[] b;
            if (bytes.TryGetValue(par.Key, out b))
            {
                long[] t;
                if (!totais.TryGetValue(nome, out t)) { t = new long[2]; totais[nome] = t; }
                t[0] += b[0]; t[1] += b[1];
                if (tempo > 0) { p.Down += b[0] / tempo; p.Up += b[1] / tempo; }
            }
        }
        List<Programa> lista = new List<Programa>(porNome.Values);
        foreach (Programa p in lista)
        {
            long[] t;
            if (totais.TryGetValue(p.Nome, out t)) { p.TotalDown = t[0]; p.TotalUp = t[1]; }
        }
        lista.Sort(delegate(Programa a, Programa b)
        {
            int r = (b.Down + b.Up).CompareTo(a.Down + a.Up);
            if (r == 0) r = (b.TotalDown + b.TotalUp).CompareTo(a.TotalDown + a.TotalUp);
            return r != 0 ? r : b.Conexoes.CompareTo(a.Conexoes);
        });
        return lista;
    }

    public static string NomeDo(int pid)
    {
        if (pid == 4) return "Sistema";
        try { using (Process p = Process.GetProcessById(pid)) return p.ProcessName; }
        catch (ArgumentException) { return "PID " + pid; }
        catch (InvalidOperationException) { return "PID " + pid; }
        catch (Win32Exception) { return "PID " + pid; }
    }

    // familia: 2 = IPv4, 23 = IPv6.
    void Tabela(int familia, bool admin, Dictionary<int, Programa> porPid, Dictionary<string, Anterior> novas, Dictionary<int, long[]> bytes)
    {
        int tamanho = 0;
        Nativo.GetExtendedTcpTable(IntPtr.Zero, ref tamanho, false, familia, 5, 0);
        if (tamanho <= 0) return;
        tamanho += 4096; // folga para conexões que surjam entre as duas chamadas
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
                int estado = BitConverter.ToInt32(r, familia == 2 ? 0 : 48);
                int pid = BitConverter.ToInt32(r, familia == 2 ? 20 : 52);
                if (estado != 5 || EhLocal(r, familia)) continue; // só conexões estabelecidas, fora do próprio PC

                Programa p;
                if (!porPid.TryGetValue(pid, out p)) { p = new Programa(); porPid[pid] = p; }
                p.Conexoes++;
                if (!admin) continue;

                // Monta a linha no formato que as funções de estatística esperam.
                byte[] linha;
                if (familia == 2)
                {
                    linha = new byte[20];
                    Array.Copy(r, 0, linha, 0, 20);
                }
                else
                {
                    linha = new byte[52];
                    Array.Copy(r, 48, linha, 0, 4); // estado
                    Array.Copy(r, 0, linha, 4, 48); // endereços, escopos e portas
                }
                string chave = pid + ":" + Convert.ToBase64String(linha, 4, linha.Length - 4);
                Anterior antes;
                bool conhecida = conexoes.TryGetValue(chave, out antes);
                if (!conhecida)
                {
                    byte[] ligar = new byte[] { 1 };
                    int erro = familia == 2 ? Nativo.SetPerTcpConnectionEStats(linha, 1, ligar, 0, 1, 0)
                                            : Nativo.SetPerTcp6ConnectionEStats(linha, 1, ligar, 0, 1, 0);
                    if (erro != 0) continue;
                }
                byte[] dados = new byte[96]; // TCP_ESTATS_DATA_ROD_v0
                int codigo = familia == 2
                    ? Nativo.GetPerTcpConnectionEStats(linha, 1, IntPtr.Zero, 0, 0, IntPtr.Zero, 0, 0, dados, 0, dados.Length)
                    : Nativo.GetPerTcp6ConnectionEStats(linha, 1, IntPtr.Zero, 0, 0, IntPtr.Zero, 0, 0, dados, 0, dados.Length);
                if (codigo != 0) continue;
                Anterior agora = new Anterior();
                agora.Out = BitConverter.ToInt64(dados, 0);
                agora.In = BitConverter.ToInt64(dados, 16);
                novas[chave] = agora;
                if (conhecida)
                {
                    long[] b;
                    if (!bytes.TryGetValue(pid, out b)) { b = new long[2]; bytes[pid] = b; }
                    b[0] += Math.Max(0, agora.In - antes.In);
                    b[1] += Math.Max(0, agora.Out - antes.Out);
                }
            }
        }
        finally { Marshal.FreeHGlobal(memoria); }
    }

    static bool EhLocal(byte[] r, int familia)
    {
        byte[] ip = new byte[familia == 2 ? 4 : 16];
        Array.Copy(r, familia == 2 ? 12 : 24, ip, 0, ip.Length);
        return IPAddress.IsLoopback(new IPAddress(ip));
    }
}
