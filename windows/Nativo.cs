using System;
using System.Runtime.InteropServices;

static class Nativo
{
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr icone);

    [DllImport("iphlpapi.dll")] public static extern int GetBestInterface(uint destino, out uint indice);
    [DllImport("iphlpapi.dll")] public static extern int GetIpNetTable(IntPtr tabela, ref int tamanho, bool ordenar);
    [DllImport("iphlpapi.dll")] public static extern int GetExtendedTcpTable(IntPtr tabela, ref int tamanho, bool ordenar, int familia, int classe, int reservado);

    // Estatísticas por conexão TCP (ativar a coleta exige administrador).
    [DllImport("iphlpapi.dll")] public static extern int SetPerTcpConnectionEStats(byte[] linha, int tipo, byte[] rw, int versao, int tamanho, int deslocamento);
    [DllImport("iphlpapi.dll")] public static extern int SetPerTcp6ConnectionEStats(byte[] linha, int tipo, byte[] rw, int versao, int tamanho, int deslocamento);
    [DllImport("iphlpapi.dll")] public static extern int GetPerTcpConnectionEStats(byte[] linha, int tipo, IntPtr rw, int rwVersao, int rwTamanho, IntPtr ros, int rosVersao, int rosTamanho, byte[] rod, int rodVersao, int rodTamanho);
    [DllImport("iphlpapi.dll")] public static extern int GetPerTcp6ConnectionEStats(byte[] linha, int tipo, IntPtr rw, int rwVersao, int rwTamanho, IntPtr ros, int rosVersao, int rosTamanho, byte[] rod, int rodVersao, int rodTamanho);
}
