using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading;

// Teste de velocidade usando os servidores públicos da Cloudflare.
class TesteVelocidade
{
    const int Segundos = 10, Aquecimento = 2, Fluxos = 4;
    public volatile string Fase = "";
    public volatile bool Rodando;
    public double Down = -1, Up = -1, Latencia = -1;
    public string Erro = "";
    long contados;
    volatile bool parar;
    string ultimoErro = "";

    public void Cancelar() { parar = true; }

    public void Iniciar(Action fim)
    {
        if (Rodando) return;
        Rodando = true; parar = false; Down = Up = Latencia = -1; Erro = "";
        Thread t = new Thread(delegate()
        {
            Fase = "Medindo latência..."; Latencia = MedirLatencia();
            if (!parar) { Fase = "Testando download..."; Down = Medir(false); }
            if (!parar) { Fase = "Testando upload..."; Up = Medir(true); }
            Fase = "";
            if (!parar && (Down < 0 || Up < 0)) Erro = "O teste não foi concluído. Verifique sua conexão e tente novamente.";
            Rodando = false;
            fim();
        });
        t.IsBackground = true; t.Start();
    }

    static HttpWebRequest Pedido(string url)
    {
        HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url);
        r.UserAgent = "Netscope"; r.Timeout = 10000; r.ReadWriteTimeout = 10000;
        return r;
    }

    double MedirLatencia()
    {
        double melhor = -1;
        for (int n = 0; n < 5 && !parar; n++)
        {
            try
            {
                Stopwatch s = Stopwatch.StartNew();
                HttpWebRequest pedido = Pedido("https://speed.cloudflare.com/__down?bytes=0");
                pedido.Timeout = 3000; pedido.ReadWriteTimeout = 3000;
                using (WebResponse r = pedido.GetResponse()) { }
                double ms = s.Elapsed.TotalMilliseconds;
                if (melhor < 0 || ms < melhor) melhor = ms;
            }
            catch (WebException e) { ultimoErro = e.Message; }
        }
        return melhor;
    }

    // Retorna bytes por segundo, ou -1 se nada foi medido.
    double Medir(bool envio)
    {
        Interlocked.Exchange(ref contados, 0);
        Stopwatch tempo = Stopwatch.StartNew();
        List<HttpWebRequest> abertos = new List<HttpWebRequest>();
        List<Thread> threads = new List<Thread>();
        for (int n = 0; n < Fluxos; n++)
        {
            Thread t = new Thread(delegate() { Fluxo(envio, tempo, abertos); });
            t.IsBackground = true; t.Start(); threads.Add(t);
        }
        // Os primeiros segundos não contam: a conexão ainda está acelerando.
        while (!parar && tempo.Elapsed.TotalSeconds < Aquecimento) Thread.Sleep(50);
        long inicio = Interlocked.Read(ref contados);
        double t0 = tempo.Elapsed.TotalSeconds;
        while (!parar && tempo.Elapsed.TotalSeconds < Segundos) Thread.Sleep(50);
        long bytes = Interlocked.Read(ref contados) - inicio;
        double duracao = tempo.Elapsed.TotalSeconds - t0;
        lock (abertos) foreach (HttpWebRequest r in abertos) r.Abort();
        foreach (Thread t in threads) t.Join(3000);
        return !parar && bytes > 0 && duracao > 0 ? bytes / duracao : -1;
    }

    void Fluxo(bool envio, Stopwatch tempo, List<HttpWebRequest> abertos)
    {
        byte[] bloco = new byte[65536];
        new Random().NextBytes(bloco);
        while (!parar && tempo.Elapsed.TotalSeconds < Segundos)
        {
            HttpWebRequest r = Pedido(envio ? "https://speed.cloudflare.com/__up" : "https://speed.cloudflare.com/__down?bytes=25000000");
            lock (abertos) abertos.Add(r);
            try
            {
                if (envio)
                {
                    const int blocos = 64; // 4 MB por pedido
                    r.Method = "POST"; r.ContentType = "application/octet-stream";
                    r.ContentLength = bloco.Length * blocos;
                    r.AllowWriteStreamBuffering = false;
                    using (Stream s = r.GetRequestStream())
                        for (int n = 0; n < blocos && !parar && tempo.Elapsed.TotalSeconds < Segundos; n++)
                        {
                            s.Write(bloco, 0, bloco.Length);
                            Interlocked.Add(ref contados, bloco.Length);
                        }
                    using (WebResponse resposta = r.GetResponse()) { }
                }
                else
                {
                    using (WebResponse resposta = r.GetResponse())
                    using (Stream s = resposta.GetResponseStream())
                    {
                        int lidos;
                        while (!parar && tempo.Elapsed.TotalSeconds < Segundos && (lidos = s.Read(bloco, 0, bloco.Length)) > 0)
                            Interlocked.Add(ref contados, lidos);
                    }
                }
            }
            catch (WebException e) { Falhou(e.Message, tempo); }
            catch (IOException e) { Falhou(e.Message, tempo); }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException e) { Falhou(e.Message, tempo); }
            finally { lock (abertos) abertos.Remove(r); }
        }
    }

    void Falhou(string mensagem, Stopwatch tempo)
    {
        if (tempo.Elapsed.TotalSeconds < Segundos && !parar) ultimoErro = mensagem;
        Thread.Sleep(300);
    }
}
