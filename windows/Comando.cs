using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

// Executa um programa do sistema com lista fixa de argumentos (nunca com texto do usuário no shell).
static class Comando
{
    // Retorna o código de saída, ou -1 se não conseguiu executar / passou do tempo.
    public static int Executar(string programa, string argumentos, int limiteMs, out string saida)
    {
        saida = "";
        try
        {
            ProcessStartInfo i = new ProcessStartInfo(programa, argumentos);
            i.UseShellExecute = false; i.CreateNoWindow = true;
            i.RedirectStandardOutput = true; i.RedirectStandardError = true;
            try { i.StandardOutputEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage); }
            catch (ArgumentException) { }
            using (Process p = Process.Start(i))
            {
                StringBuilder texto = new StringBuilder();
                object trava = new object();
                p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (trava) texto.AppendLine(e.Data); };
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (trava) texto.AppendLine(e.Data); };
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                if (!p.WaitForExit(limiteMs))
                {
                    try { p.Kill(); } catch (InvalidOperationException) { }
                    lock (trava) saida = texto.ToString();
                    return -1;
                }
                p.WaitForExit(); // espera a saída terminar de chegar
                lock (trava) saida = texto.ToString();
                return p.ExitCode;
            }
        }
        catch (System.ComponentModel.Win32Exception) { return -1; }
        catch (InvalidOperationException) { return -1; }
        catch (IOException) { return -1; }
    }
}
