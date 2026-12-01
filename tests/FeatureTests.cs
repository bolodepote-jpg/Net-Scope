using System;
using System.Collections.Generic;
using System.Net;

// Lightweight regression checks run with the native Windows Framework compiler in CI.
class FeatureTests
{
    static void Igual(double esperado, double atual, string nome)
    {
        if (Math.Abs(esperado - atual) > 0.000001) throw new Exception(nome + " failed: " + atual);
    }
    static void Main()
    {
        Igual(-1, AnalisadorDns.Mediana(new List<double>()), "empty median");
        Igual(4, AnalisadorDns.Mediana(new List<double> { 4 }), "single sample");
        Igual(2, AnalisadorDns.Mediana(new List<double> { 9, 1, 2 }), "odd median");
        Igual(3, AnalisadorDns.Mediana(new List<double> { 9, 1, 5, 1 }), "even median");
        if (Dispositivos.Numero(IPAddress.Parse("192.168.1.2")) != 3232235778U) throw new Exception("IPv4 conversion failed");
        if (Dispositivos.Numero(IPAddress.Parse("255.255.255.255")) != UInt32.MaxValue) throw new Exception("IPv4 broadcast conversion failed");
        List<KeyValuePair<string, long[]>> dias = new List<KeyValuePair<string, long[]>> {
            new KeyValuePair<string, long[]>("2026-06-01", new long[] { 10, 5 }),
            new KeyValuePair<string, long[]>("2026-06-30", new long[] { 20, 7 }),
            new KeyValuePair<string, long[]>("2026-07-01", new long[] { 100, 50 })
        };
        long[] total = Historico.Total(dias, "2026-06");
        if (total[0] != 30 || total[1] != 12) throw new Exception("period aggregation failed");
        Console.WriteLine("Feature logic checks passed.");
    }
}
