using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;

class Salto
{
    public int N;
    public string Ip = "*", Nome = "";
    public double Latencia = -1;
}

// Traceroute por ping com TTL crescente (não precisa de administrador).
class Rota
{
    public const int MaxSaltos = 30;
    readonly List<Salto> saltos = new List<Salto>();
    readonly object trava = new object();
    volatile bool parar;
    public volatile bool Rodando;
    public string Destino = "", Erro = "";
    public bool Chegou;

    public List<Salto> Copia()
    {
        lock (trava) return new List<Salto>(saltos);
    }

    public void Cancelar() { parar = true; }

    // avisar roda na thread de fundo a cada mudança.
    public void Iniciar(string destino, Action avisar)
    {
        if (Rodando) return;
        Rodando = true; parar = false; Erro = ""; Chegou = false; Destino = destino;
        lock (trava) saltos.Clear();
        Thread t = new Thread(delegate() { Executar(destino, avisar); });
        t.IsBackground = true; t.Start();
    }

    void Executar(string destino, Action avisar)
    {
        try
        {
            IPAddress alvo;
            if (!IPAddress.TryParse(destino, out alvo))
            {
                alvo = null;
                try
                {
                    foreach (IPAddress a in Dns.GetHostAddresses(destino))
                        if (a.AddressFamily == AddressFamily.InterNetwork) { alvo = a; break; }
                }
                catch (SocketException) { }
                catch (ArgumentException) { }
            }
            if (alvo == null) { Erro = "Não foi possível resolver o endereço."; return; }

            byte[] dados = new byte[32];
            using (Ping ping = new Ping())
                for (int ttl = 1; ttl <= MaxSaltos && !parar; ttl++)
                {
                    Salto s = new Salto();
                    s.N = ttl;
                    bool fim = false;
                    for (int tentativa = 0; tentativa < 2 && !parar; tentativa++)
                    {
                        try
                        {
                            PingOptions opcoes = new PingOptions(ttl, true);
                            PingReply r = ping.Send(alvo, 1000, dados, opcoes);
                            if (r.Status == IPStatus.TtlExpired || r.Status == IPStatus.Success)
                            {
                                if (s.Ip == "*") s.Ip = r.Address.ToString();
                                double ms = Math.Max(1, r.RoundtripTime);
                                if (s.Latencia < 0 || ms < s.Latencia) s.Latencia = ms;
                                if (r.Status == IPStatus.Success) fim = true;
                            }
                        }
                        catch (PingException) { }
                        catch (InvalidOperationException) { }
                        catch (ArgumentException) { }
                    }
                    lock (trava) saltos.Add(s);
                    avisar();
                    if (fim) { Chegou = true; break; }
                }

            // Nomes por DNS reverso, em paralelo e com tempo limite.
            List<Salto> lista = Copia();
            List<Thread> threads = new List<Thread>();
            foreach (Salto s in lista)
            {
                if (s.Ip == "*" || parar) continue;
                Salto atual = s;
                Thread t = new Thread(delegate()
                {
                    try
                    {
                        string nome = Dns.GetHostEntry(IPAddress.Parse(atual.Ip)).HostName;
                        if (nome != atual.Ip) atual.Nome = nome;
                    }
                    catch (SocketException) { }
                    catch (ArgumentException) { }
                });
                t.IsBackground = true; t.Start(); threads.Add(t);
            }
            DateTime limite = DateTime.Now.AddSeconds(3);
            foreach (Thread t in threads) t.Join(Math.Max(0, (int)(limite - DateTime.Now).TotalMilliseconds));
        }
        finally
        {
            Rodando = false;
            avisar();
        }
    }
}

class ResultadoPorta
{
    public string Quando = "", Alvo = "", Resultado = "";
    public double Ms = -1;
}

static class TestePorta
{
    // Textos (em português) que a tela traduz.
    public const string Aberta = "Aberta", Fechada = "Fechada (recusou)", Filtrada = "Sem resposta (filtrada ou host fora)";

    public static ResultadoPorta Testar(string host, int porta)
    {
        ResultadoPorta r = new ResultadoPorta();
        r.Quando = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        r.Alvo = host + ":" + porta;
        System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
        TcpClient c = new TcpClient();
        try
        {
            IAsyncResult ar = c.BeginConnect(host, porta, null, null);
            if (!ar.AsyncWaitHandle.WaitOne(3000)) { r.Resultado = Filtrada; return r; }
            try { c.EndConnect(ar); r.Resultado = Aberta; r.Ms = sw.Elapsed.TotalMilliseconds; }
            catch (SocketException e)
            {
                r.Resultado = e.SocketErrorCode == SocketError.ConnectionRefused ? Fechada : Filtrada;
                if (e.SocketErrorCode == SocketError.ConnectionRefused) r.Ms = sw.Elapsed.TotalMilliseconds;
            }
        }
        catch (SocketException) { r.Resultado = Filtrada; }
        catch (ArgumentException) { r.Resultado = Filtrada; }
        finally { c.Close(); }
        return r;
    }
}

class SiteMonitorado
{
    public string Alvo = "", Estado = "Verificando";
    public double Latencia = -1;
    public int Ok, Total;
    public DateTime Desde = DateTime.Now;
    public bool Online, Verificado;
    public double Disponibilidade { get { return Total == 0 ? -1 : 100.0 * Ok / Total; } }
}

// Verifica sites e hosts a cada 30 s, enquanto o programa está aberto.
class MonitorSites
{
    public const int Maximo = 20;
    public readonly List<SiteMonitorado> Sites = new List<SiteMonitorado>();
    public Action<string, string> Avisar;
    DateTime proxima = DateTime.Now;
    bool ocupado;

    public MonitorSites()
    {
        foreach (string linha in Arquivos.Ler("sites.txt"))
        {
            string alvo = linha.Trim();
            if (alvo != "" && Normalizar(alvo) != "" && Sites.Count < Maximo) { SiteMonitorado s = new SiteMonitorado(); s.Alvo = alvo; Sites.Add(s); }
        }
    }

    void Salvar()
    {
        List<string> l = new List<string>();
        foreach (SiteMonitorado s in Sites) l.Add(s.Alvo);
        Arquivos.Gravar("sites.txt", l);
    }

    // Devolve o alvo limpo, ou "" se for inválido (só http/https ou nome/IP simples).
    public static string Normalizar(string texto)
    {
        texto = (texto ?? "").Trim();
        if (texto.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || texto.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            Uri u;
            if (!Uri.TryCreate(texto, UriKind.Absolute, out u) || u.UserInfo != "" || !Entrada.HostValido(u.Host)) return "";
            return u.AbsoluteUri;
        }
        return Entrada.HostValido(texto) ? texto : "";
    }

    public bool Adicionar(string texto)
    {
        string alvo = Normalizar(texto);
        if (alvo == "" || Sites.Count >= Maximo) return false;
        foreach (SiteMonitorado s in Sites) if (string.Equals(s.Alvo, alvo, StringComparison.OrdinalIgnoreCase)) return false;
        SiteMonitorado n = new SiteMonitorado(); n.Alvo = alvo;
        Sites.Add(n);
        Salvar();
        proxima = DateTime.Now;
        return true;
    }

    public void Remover(int i)
    {
        if (i < 0 || i >= Sites.Count) return;
        Sites.RemoveAt(i);
        Salvar();
    }

    // Chamado a cada segundo pela interface.
    public void Passo(Action<Action> naTela)
    {
        if (ocupado || Sites.Count == 0 || DateTime.Now < proxima) return;
        ocupado = true;
        List<string> alvos = new List<string>();
        foreach (SiteMonitorado s in Sites) alvos.Add(s.Alvo);
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<double> tempos = new List<double>();
            foreach (string alvo in alvos) tempos.Add(Verificar(alvo));
            naTela(delegate
            {
                ocupado = false;
                proxima = DateTime.Now.AddSeconds(30);
                for (int i = 0; i < alvos.Count; i++)
                    foreach (SiteMonitorado s in Sites)
                        if (s.Alvo == alvos[i]) { Aplicar(s, tempos[i]); break; }
            });
        });
    }

    void Aplicar(SiteMonitorado s, double ms)
    {
        bool ok = ms >= 0;
        s.Total++;
        if (ok) s.Ok++;
        s.Latencia = ms;
        if (!s.Verificado) s.Desde = DateTime.Now;
        else if (s.Online != ok)
        {
            s.Desde = DateTime.Now;
            if (Avisar != null) Avisar(ok ? Idioma.T("Site voltou: ") + s.Alvo : Idioma.T("Site fora do ar: ") + s.Alvo, "");
        }
        s.Verificado = true; s.Online = ok;
        s.Estado = ok ? "Online" : "Fora do ar";
    }

    // Retorna a latência em ms, ou -1 se estiver fora do ar.
    public static double Verificar(string alvo)
    {
        System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
        if (alvo.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || alvo.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                HttpWebRequest r = (HttpWebRequest)WebRequest.Create(alvo);
                r.Timeout = 5000; r.ReadWriteTimeout = 5000; r.UserAgent = "Netscope";
                using (WebResponse resposta = r.GetResponse()) { }
                return Math.Max(1, sw.Elapsed.TotalMilliseconds);
            }
            catch (WebException e)
            {
                HttpWebResponse h = e.Response as HttpWebResponse;
                if (h != null)
                {
                    int codigo = (int)h.StatusCode;
                    h.Close();
                    if (codigo < 500) return Math.Max(1, sw.Elapsed.TotalMilliseconds); // o servidor respondeu
                }
                return -1;
            }
            catch (IOException) { return -1; }
            catch (NotSupportedException) { return -1; }
        }
        double p = Qualidade.Pingar(alvo, 1000);
        if (p >= 0) return p;
        // Muitos servidores bloqueiam ping: tenta as portas web.
        foreach (int porta in new int[] { 443, 80 })
        {
            ResultadoPorta r = TestePorta.Testar(alvo, porta);
            if (r.Resultado == TestePorta.Aberta) return Math.Max(1, r.Ms);
        }
        return -1;
    }
}
