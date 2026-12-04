using System;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Threading;

// Últimas respostas de um destino. -1 significa que não houve resposta.
class Serie
{
    public readonly List<double> Valores = new List<double>();
    public bool JaRespondeu;

    public void Adicionar(double ms)
    {
        if (ms >= 0) JaRespondeu = true;
        Valores.Add(ms);
        if (Valores.Count > 60) Valores.RemoveAt(0);
    }

    public void Limpar() { Valores.Clear(); JaRespondeu = false; }

    public double Atual { get { return Valores.Count == 0 ? -1 : Valores[Valores.Count - 1]; } }

    public double Media
    {
        get
        {
            double s = 0; int n = 0;
            foreach (double v in Valores) if (v >= 0) { s += v; n++; }
            return n == 0 ? -1 : s / n;
        }
    }

    // Variação média entre respostas seguidas.
    public double Jitter
    {
        get
        {
            double s = 0, antes = -1; int n = 0;
            foreach (double v in Valores)
            {
                if (v >= 0 && antes >= 0) { s += Math.Abs(v - antes); n++; }
                antes = v;
            }
            return n == 0 ? -1 : s / n;
        }
    }

    public double Perda
    {
        get
        {
            int f = 0;
            foreach (double v in Valores) if (v < 0) f++;
            return Valores.Count == 0 ? -1 : 100.0 * f / Valores.Count;
        }
    }
}

class Queda
{
    public DateTime Inicio;
    public DateTime? Fim;
    public string Origem = "";
}

class Qualidade
{
    public readonly Serie Internet = new Serie(), Local = new Serie();
    public readonly List<Queda> Quedas = new List<Queda>();
    public Action<string, string> Avisar; // título e mensagem
    int falhas;
    DateTime primeiraFalha;
    Queda aberta;
    bool ocupado, internetJaVista;
    DateTime ultimaMedida = DateTime.Now;
    string roteadorAtual = "";

    // As quedas ficam salvas entre uma abertura e outra.
    public Qualidade()
    {
        foreach (string linha in Arquivos.Ler("quedas.csv"))
        {
            string[] v = linha.Split(';');
            long i, f;
            if (v.Length == 3 && long.TryParse(v[0], out i) && long.TryParse(v[1], out f))
            {
                try
                {
                    Queda q = new Queda();
                    q.Inicio = new DateTime(i); q.Origem = v[2];
                    if (f > 0) q.Fim = new DateTime(f);
                    Quedas.Add(q);
                }
                catch (ArgumentOutOfRangeException) { }
            }
        }
    }

    public void Salvar()
    {
        List<string> l = new List<string>();
        foreach (Queda q in Quedas) l.Add(q.Inicio.Ticks + ";" + (q.Fim.HasValue ? q.Fim.Value.Ticks : 0) + ";" + q.Origem);
        Arquivos.Gravar("quedas.csv", l);
    }

    public static double Pingar(string destino, int limite)
    {
        if (string.IsNullOrEmpty(destino)) return -1;
        try
        {
            using (Ping p = new Ping())
            {
                PingReply r = p.Send(destino, limite);
                return r.Status == IPStatus.Success ? Math.Max(1, r.RoundtripTime) : -1;
            }
        }
        catch (PingException) { return -1; }
        catch (InvalidOperationException) { return -1; }
        catch (ArgumentException) { return -1; }
    }

    // naTela executa o resultado na thread da interface.
    public void Medir(string roteador, Action<Action> naTela)
    {
        if (ocupado) return;
        ocupado = true;
        ThreadPool.QueueUserWorkItem(delegate
        {
            double local = -1;
            ManualResetEvent pronto = new ManualResetEvent(false);
            Thread t = new Thread(delegate() { local = Pingar(roteador, 1000); pronto.Set(); });
            t.IsBackground = true; t.Start();
            double net = Pingar("1.1.1.1", 1000);
            // Segundo destino apenas para confirmar se a internet caiu mesmo.
            bool online = net >= 0 || Pingar("8.8.8.8", 1000) >= 0;
            pronto.WaitOne(2000);
            double doRoteador = local;
            naTela(delegate { Registrar(roteador, net, doRoteador, online); ocupado = false; });
        });
    }

    void Registrar(string roteador, double net, double local, bool online)
    {
        DateTime agora = DateTime.Now;
        if (roteador != roteadorAtual) { roteadorAtual = roteador; Local.Limpar(); }
        // Depois de o PC dormir, não conta as falhas antigas.
        if ((agora - ultimaMedida).TotalSeconds > 20) falhas = 0;
        ultimaMedida = agora;
        Internet.Adicionar(net);
        Local.Adicionar(local);

        if (online)
        {
            internetJaVista = true;
            falhas = 0;
            if (aberta != null)
            {
                aberta.Fim = agora;
                string tempo = Formato.Duracao(agora - aberta.Inicio);
                aberta = null; Salvar();
                if (Avisar != null) Avisar(Idioma.T("A internet voltou"), Idioma.T("Ficou fora por cerca de ") + tempo + ".");
            }
            return;
        }
        if (falhas == 0) primeiraFalha = agora;
        falhas++;
        if (falhas >= 3 && aberta == null && internetJaVista)
        {
            aberta = new Queda();
            aberta.Inicio = primeiraFalha;
            if (roteador == "") aberta.Origem = "Sem rede local";
            else if (local >= 0) aberta.Origem = "Provedor / internet (roteador respondia)";
            else if (Local.JaRespondeu) aberta.Origem = "Rede local (roteador sem resposta)";
            else aberta.Origem = "Origem não identificada";
            Quedas.Add(aberta);
            if (Quedas.Count > 100) Quedas.RemoveAt(0);
            Salvar();
            if (Avisar != null) Avisar(Idioma.T("A internet caiu"), Idioma.T("Provável origem: ") + Idioma.T(aberta.Origem));
        }
    }
}
