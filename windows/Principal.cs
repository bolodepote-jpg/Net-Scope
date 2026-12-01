using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Net;
using System.Net.NetworkInformation;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

class Principal : Form
{
    public int Pagina;
    public double Down, Up; // bytes por segundo
    public bool EmBytes, Procurando;
    public readonly bool Admin = Programas.EhAdmin();
    public readonly List<double> GraficoDown = new List<double>(), GraficoUp = new List<double>();
    public readonly Historico Historico = new Historico();
    public readonly Qualidade Qualidade = new Qualidade();
    public readonly TesteVelocidade Teste = new TesteVelocidade();
    public Conexao Conexao = new Conexao();
    public Provedor Provedor = new Provedor();
    public List<Programa> ListaProgramas = new List<Programa>();
    public List<Aparelho> ListaAparelhos = new List<Aparelho>();
    public readonly List<string> Testes = new List<string>();
    public List<ResultadoDns> ResultadosDns = new List<ResultadoDns>();
    public bool MedindoDns, OverlayVisivel;
    readonly Form overlay = new Form();

    readonly Programas programas = new Programas();
    readonly System.Windows.Forms.Timer relogio = new System.Windows.Forms.Timer();
    readonly Stopwatch medidor = new Stopwatch();
    readonly NotifyIcon bandeja = new NotifyIcon();
    readonly Tela tela;
    string idAntes = "", assinatura = null;
    long recebidoAntes, enviadoAntes;
    int ciclo;
    bool lendoProgramas, consultando;
    Mutex trava;

    [STAThread]
    static void Main()
    {
        using (Mutex unico = new Mutex(false, "Netscope_unico"))
        {
            // Espera um pouco: a cópia anterior pode estar fechando para reabrir como administrador.
            bool livre;
            try { livre = unico.WaitOne(5000); }
            catch (AbandonedMutexException) { livre = true; }
            if (!livre) { MessageBox.Show(Idioma.T("O Netscope já está aberto. Procure o ícone perto do relógio.")); return; }
            Nativo.SetProcessDPIAware();
            // TLS 1.2 e mais conexões simultâneas para o teste de velocidade.
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            ServicePointManager.DefaultConnectionLimit = 12;
            ServicePointManager.Expect100Continue = false;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Principal janela = new Principal();
            janela.trava = unico;
            Application.Run(janela);
        }
    }

    Principal()
    {
        Text = "Netscope";
        BackColor = Tela.Fundo;
        FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        float escala;
        using (Graphics g = CreateGraphics()) escala = g.DpiX / 96f;
        Rectangle util = Screen.PrimaryScreen.WorkingArea;
        escala = Math.Min(escala, Math.Min((util.Width - 20) / 920f, (util.Height - 60) / 620f));
        ClientSize = new Size((int)(920 * escala), (int)(620 * escala));
        tela = new Tela(this);
        tela.Dock = DockStyle.Fill;
        Controls.Add(tela);

        string[] opcoes = Arquivos.Ler("opcoes.txt");
        EmBytes = opcoes.Length > 0 && opcoes[0] == "bytes";
        foreach (string linha in Arquivos.Ler("testes.csv"))
            if (linha.Split(';').Length == 4) Testes.Add(linha);

        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        bandeja.Icon = Icon; bandeja.Text = "Netscope";
        ContextMenuStrip menu = new ContextMenuStrip();
        ToolStripMenuItem abrirItem = new ToolStripMenuItem(Idioma.T("Abrir o Netscope"), null, delegate { Restaurar(); });
        ToolStripMenuItem idiomaItem = new ToolStripMenuItem();
        ToolStripMenuItem avisosItem = new ToolStripMenuItem(Idioma.T("Ativar/desativar avisos de novos dispositivos"), null, delegate
        {
            string[] a = Arquivos.Ler("opcoes.txt"); List<string> itens = new List<string>(a);
            while (itens.Count < 3) itens.Add("");
            itens[1] = itens[1] == "notificar" ? "silenciar" : "notificar"; Arquivos.Gravar("opcoes.txt", itens);
            MessageBox.Show(this, Idioma.T(itens[1] == "notificar" ? "Avisos ativados." : "Avisos desativados."), "Netscope");
        });
        ToolStripMenuItem sairItem = new ToolStripMenuItem(Idioma.T("Sair"), null, delegate { Close(); });
        idiomaItem.Text = "Idioma / Language: " + (Idioma.Ingles ? "English" : "Português (Brasil)");
        idiomaItem.Click += delegate
        {
            Idioma.Alternar();
            abrirItem.Text = Idioma.T("Abrir o Netscope");
            avisosItem.Text = Idioma.T("Ativar/desativar avisos de novos dispositivos");
            sairItem.Text = Idioma.T("Sair");
            idiomaItem.Text = "Idioma / Language: " + (Idioma.Ingles ? "English" : "Português (Brasil)");
            MessageBox.Show(this, Idioma.T("Idioma salvo. Reabra a página para atualizar os rótulos."), "Netscope");
            tela.Invalidate();
        };
        menu.Items.AddRange(new ToolStripItem[] { abrirItem, idiomaItem, avisosItem, sairItem });
        bandeja.ContextMenuStrip = menu;
        bandeja.DoubleClick += delegate { Restaurar(); };
        bandeja.Visible = true;

        relogio.Interval = 1000;
        relogio.Tick += delegate { Atualizar(); };
        overlay.Text = "NetScope";
        overlay.FormBorderStyle = FormBorderStyle.FixedToolWindow;
        overlay.TopMost = true; overlay.ShowInTaskbar = false;
        overlay.BackColor = Tela.Fundo; overlay.Size = new Size(250, 74);
        Label indicador = new Label(); indicador.Dock = DockStyle.Fill;
        indicador.ForeColor = Color.White; indicador.BackColor = Tela.Fundo;
        indicador.Font = new Font("Segoe UI", 11, FontStyle.Bold);
        indicador.TextAlign = ContentAlignment.MiddleCenter;
        overlay.Controls.Add(indicador);
        overlay.FormClosing += delegate(object sender, FormClosingEventArgs e) { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; overlay.Hide(); OverlayVisivel = false; } };
        relogio.Tick += delegate { indicador.Text = "↓ " + Formato.Velocidade(Down, EmBytes) + "   ↑ " + Formato.Velocidade(Up, EmBytes) + Environment.NewLine + Formato.Ms(Qualidade.Internet.Atual); };
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Atualizar();
        relogio.Start();
    }

    // Executa na thread da interface o resultado de um trabalho em segundo plano.
    void NaTela(Action acao)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(acao); }
        catch (InvalidOperationException) { }
    }

    void Atualizar()
    {
        if (ciclo % 5 == 0) AtualizarConexao();
        LerTrafego();
        if (ciclo % 2 == 0)
        {
            Qualidade.Medir(Conexao.Roteador, NaTela);
            if (Pagina == 1) LerProgramas();
        }
        ciclo++;
        if (ciclo % 60 == 0) Historico.Salvar();
        string dica = "↓ " + Formato.Velocidade(Down, EmBytes) + "  ↑ " + Formato.Velocidade(Up, EmBytes);
        bandeja.Text = dica.Length > 63 ? dica.Substring(0, 63) : dica;
        if (Visible && WindowState != FormWindowState.Minimized) tela.Invalidate();
    }

    void AtualizarConexao()
    {
        Conexao nova = Conexao.Atual();
        nova.Wifi = Conexao.Id == nova.Id ? Conexao.Wifi : "";
        Conexao = nova;
        string agora = nova.Id + "|" + nova.IpLocal + "|" + nova.Roteador;
        if (agora == assinatura) return;
        assinatura = agora;
        // A rede mudou: a lista de aparelhos antiga não vale mais.
        ListaAparelhos = new List<Aparelho>();
        ConsultarProvedor();
        if (nova.Tipo == "Wi-Fi")
            ThreadPool.QueueUserWorkItem(delegate
            {
                string nome = Conexao.NomeWifi();
                NaTela(delegate { if (Conexao.Id == nova.Id) Conexao.Wifi = nome; });
            });
    }

    void LerTrafego()
    {
        Down = Up = 0;
        long recebido = 0, enviado = 0;
        bool ok = false;
        if (Conexao.Placa != null)
        {
            try
            {
                IPv4InterfaceStatistics s4 = Conexao.Placa.GetIPv4Statistics();
                recebido = s4.BytesReceived;
                enviado = s4.BytesSent;
                // .NET Framework 4.0 reference assemblies do not expose
                // GetIPv6Statistics. Use it by reflection when the installed
                // runtime provides it, while keeping the app buildable on 4.0.
                try
                {
                    System.Reflection.MethodInfo obterIPv6 = Conexao.Placa.GetType().GetMethod("GetIPv6Statistics", Type.EmptyTypes);
                    if (obterIPv6 != null)
                    {
                        object estatisticas = obterIPv6.Invoke(Conexao.Placa, null);
                        Type tipo = estatisticas.GetType();
                        recebido += Convert.ToInt64(tipo.GetProperty("BytesReceived").GetValue(estatisticas, null));
                        enviado += Convert.ToInt64(tipo.GetProperty("BytesSent").GetValue(estatisticas, null));
                    }
                }
                catch (Exception) { }
                ok = true;
            }
            catch (NetworkInformationException) { }
        }
        double tempo = medidor.Elapsed.TotalSeconds;
        if (ok && idAntes == Conexao.Id && tempo > 0)
        {
            long d = Math.Max(0, recebido - recebidoAntes), u = Math.Max(0, enviado - enviadoAntes);
            Down = d / tempo; Up = u / tempo;
            Historico.Somar(d, u);
        }
        idAntes = ok ? Conexao.Id : "";
        recebidoAntes = recebido; enviadoAntes = enviado;
        medidor.Reset(); medidor.Start();
        GraficoDown.Add(Down); GraficoUp.Add(Up);
        if (GraficoDown.Count > 90) { GraficoDown.RemoveAt(0); GraficoUp.RemoveAt(0); }
    }

    public void ConsultarProvedor()
    {
        if (consultando) return;
        consultando = true;
        Provedor = new Provedor();
        string pedida = assinatura;
        ThreadPool.QueueUserWorkItem(delegate
        {
            Provedor p = Provedor.Consultar();
            NaTela(delegate
            {
                consultando = false;
                // Se a rede mudou durante a consulta, consulta de novo.
                if (pedida != assinatura) ConsultarProvedor();
                else { Provedor = p; tela.Invalidate(); }
            });
        });
    }

    public void Abrir(int pagina)
    {
        Pagina = pagina;
        if (pagina == 1) LerProgramas();
        if (pagina == 2 && ListaAparelhos.Count == 0) ProcurarAparelhos();
    }

    public void AlternarOverlay()
    {
        if (overlay.Visible) { overlay.Hide(); OverlayVisivel = false; }
        else { overlay.Location = new Point(Screen.PrimaryScreen.WorkingArea.Right - overlay.Width - 20, Screen.PrimaryScreen.WorkingArea.Top + 80); overlay.Show(); OverlayVisivel = true; }
    }

    public void MedirDns()
    {
        if (MedindoDns) return;
        MedindoDns = true; tela.Invalidate();
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<ResultadoDns> resultados = AnalisadorDns.Medir("example.com");
            NaTela(delegate { ResultadosDns = resultados; MedindoDns = false; tela.Invalidate(); });
        });
    }

    public void ExportarHistorico()
    {
        using (SaveFileDialog d = new SaveFileDialog())
        {
            d.Filter = Idioma.T("CSV (*.csv)|*.csv|Relatório HTML (*.html)|*.html"); d.FileName = "netscope-report.csv";
            if (d.ShowDialog(this) != DialogResult.OK) return;
            List<string> linhas = new List<string> { Idioma.T("Período;Bytes baixados;Bytes enviados;Bytes totais") };
            SortedDictionary<string, long[]> meses = new SortedDictionary<string, long[]>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, long[]> item in Historico.Dias)
            {
                linhas.Add(item.Key + ";" + item.Value[0] + ";" + item.Value[1] + ";" + (item.Value[0] + item.Value[1]));
                string mes = item.Key.Substring(0, 7); long[] soma;
                if (!meses.TryGetValue(mes, out soma)) { soma = new long[2]; meses[mes] = soma; }
                soma[0] += item.Value[0]; soma[1] += item.Value[1];
            }
            foreach (KeyValuePair<string, long[]> m in meses) linhas.Add(m.Key + Idioma.T(" (mês)") + ";" + m.Value[0] + ";" + m.Value[1] + ";" + (m.Value[0] + m.Value[1]));
            if (d.FileName.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
            {
                string[] cabecalhos = { Idioma.T("Período"), Idioma.T("Bytes baixados"), Idioma.T("Bytes enviados"), Idioma.T("Bytes totais") };
                System.Text.StringBuilder html = new System.Text.StringBuilder("<!doctype html><meta charset=\"utf-8\"><title>" + Idioma.T("Relatório de tráfego do Netscope") + "</title><h1>" + Idioma.T("Relatório de tráfego do Netscope") + "</h1><p>" + Idioma.T("Histórico local. A contagem ocorre apenas enquanto o Netscope está aberto.") + "</p><table><thead><tr>");
                foreach (string titulo in cabecalhos) html.Append("<th>").Append(titulo).Append("</th>");
                html.Append("</tr></thead><tbody>");
                foreach (string linha in linhas.Skip(1)) { string[] c = linha.Split(';'); html.Append("<tr>"); foreach (string campo in c) html.Append("<td>").Append(System.Security.SecurityElement.Escape(campo)).Append("</td>"); html.Append("</tr>"); }
                html.Append("</tbody></table>");
                System.IO.File.WriteAllText(d.FileName, html.ToString(), new System.Text.UTF8Encoding(true));
            }
            else System.IO.File.WriteAllLines(d.FileName, linhas, new System.Text.UTF8Encoding(true));
        }
    }

    public void ExportarDiagnostico()
    {
        Conexao c = Conexao;
        ThreadPool.QueueUserWorkItem(delegate
        {
            string gateway = Idioma.T("Indisponível"), externo = Idioma.T("Indisponível"), https = Idioma.T("Indisponível");
            try { if (c.Roteador != "") { PingReply r = new Ping().Send(c.Roteador, 1000); gateway = r.Status == IPStatus.Success ? Idioma.T("Acessível") + " (" + r.RoundtripTime + " ms)" : Idioma.T("Sem resposta ICMP"); } }
            catch { gateway = Idioma.T("Sem resposta ICMP / tempo esgotado"); }
            try { PingReply r = new Ping().Send("1.1.1.1", 1200); externo = r.Status == IPStatus.Success ? Idioma.T("Acessível") + " (" + r.RoundtripTime + " ms)" : Idioma.T("Sem resposta ICMP"); }
            catch { externo = Idioma.T("Sem resposta ICMP / tempo esgotado"); }
            try { HttpWebRequest q = (HttpWebRequest)WebRequest.Create("https://example.com/"); q.Timeout = 3000; q.ReadWriteTimeout = 3000; using (HttpWebResponse resp = (HttpWebResponse)q.GetResponse()) https = Idioma.T("HTTPS acessível") + " (" + (int)resp.StatusCode + ")"; }
            catch { https = Idioma.T("HTTPS falhou / tempo esgotado"); }
            string report = Idioma.T("Diagnóstico de rede do Netscope") + "\r\n" + Idioma.T("Gerado (horário local): ") + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") +
                "\r\n" + Idioma.T("Interface: ") + c.Nome + "\r\n" + Idioma.T("Estado do link: ") + (c.Placa == null ? Idioma.T("Indisponível") : Idioma.T(c.Placa.OperationalStatus == OperationalStatus.Up ? "Ativo" : "Desconectado")) +
                "\r\n" + Idioma.T("Endereço local: ") + c.IpLocal + "\r\n" + Idioma.T("Gateway: ") + (c.Roteador == "" ? Idioma.T("Indisponível") : c.Roteador) +
                "\r\n" + Idioma.T("DNS configurado: ") + c.Dns + "\r\n" + Idioma.T("ICMP do gateway: ") + gateway + "\r\n" + Idioma.T("ICMP externo (1.1.1.1): ") + externo +
                "\r\n" + Idioma.T("HTTPS (example.com): ") + https + "\r\n\r\n" + Idioma.T("Falha de ICMP isolada não significa que a internet está indisponível. O IP público e nomes dos dispositivos foram omitidos.");
            NaTela(delegate
            {
                using (SaveFileDialog d = new SaveFileDialog())
                {
                    d.Filter = Idioma.T("Relatório de texto (*.txt)|*.txt|Relatório HTML (*.html)|*.html"); d.FileName = "netscope-diagnostics.txt";
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    string body = report;
                    if (d.FileName.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
                        body = "<!doctype html><meta charset=\"utf-8\"><title>" + Idioma.T("Diagnóstico de rede do Netscope") + "</title><pre>" + System.Security.SecurityElement.Escape(report) + "</pre>";
                    System.IO.File.WriteAllText(d.FileName, body, new System.Text.UTF8Encoding(true));
                }
            });
        });
    }

    public void LimparHistoricoDispositivos()
    {
        if (MessageBox.Show(this, Idioma.T("Apagar o histórico local de dispositivos vistos?"), "Netscope", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        Arquivos.Gravar("dispositivos.csv", new string[0]);
        ListaAparelhos.Clear(); tela.Invalidate();
    }

    void LerProgramas()
    {
        if (lendoProgramas) return;
        lendoProgramas = true;
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<Programa> l = programas.Ler();
            NaTela(delegate { ListaProgramas = l; lendoProgramas = false; tela.Invalidate(); });
        });
    }

    public void ProcurarAparelhos()
    {
        if (Procurando) return;
        Procurando = true;
        Conexao c = Conexao;
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<Aparelho> l = Dispositivos.Procurar(c);
            NaTela(delegate
            {
                Procurando = false;
                if (c.Id == Conexao.Id && c.IpLocal == Conexao.IpLocal)
                {
                    Dictionary<string, string[]> anterior = HistoricoDispositivo.Ler();
                    Dictionary<string, string[]> registros = new Dictionary<string, string[]>(anterior, StringComparer.OrdinalIgnoreCase); bool novo = false;
                    foreach (Aparelho a in l)
                    {
                        string chave = a.Mac == "--" ? a.Ip : a.Mac; string[] antigo;
                        string primeira = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                        if (anterior.TryGetValue(chave, out antigo)) primeira = antigo[1];
                        else if (a.Nota != "Este computador") { novo = true; a.Nota = (a.Nota.Length == 0 ? "" : a.Nota + " • ") + "Novo"; }
                        registros[chave] = new string[] { chave, primeira, DateTime.Now.ToString("yyyy-MM-dd HH:mm"), a.Ip, a.Nome.Replace(";", " ").Replace("\r", " ").Replace("\n", " ") };
                        a.PrimeiraObservacao = primeira;
                        a.UltimaObservacao = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                    }
                    string[] opcoes = Arquivos.Ler("opcoes.txt");
                    if (novo && opcoes.Length > 1 && opcoes[1] == "notificar")
                        bandeja.ShowBalloonTip(5000, Idioma.T("Novo dispositivo na rede"), Idioma.T("Um dispositivo novo foi encontrado na última busca."), ToolTipIcon.Info);
                    else if (novo && (opcoes.Length <= 1 || opcoes[1] == ""))
                    {
                        bool ativar = MessageBox.Show(this, Idioma.T("Foram encontrados dispositivos novos. Deseja receber avisos depois de cada busca?"), "Netscope", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
                        List<string> preferencias = new List<string>(opcoes);
                        while (preferencias.Count < 2) preferencias.Add("");
                        preferencias[0] = EmBytes ? "bytes" : "bits"; preferencias[1] = ativar ? "notificar" : "silenciar";
                        Arquivos.Gravar("opcoes.txt", preferencias);
                        if (ativar) bandeja.ShowBalloonTip(5000, Idioma.T("Novo dispositivo na rede"), Idioma.T("Um dispositivo novo foi encontrado na última busca."), ToolTipIcon.Info);
                    }
                    List<string> linhas = new List<string>();
                    foreach (string[] registro in registros.Values) linhas.Add(String.Join(";", registro));
                    Arquivos.Gravar("dispositivos.csv", linhas);
                    foreach (KeyValuePair<string, string[]> registro in anterior)
                    {
                        if (l.Exists(delegate(Aparelho atual) { return String.Equals(atual.Mac == "--" ? atual.Ip : atual.Mac, registro.Key, StringComparison.OrdinalIgnoreCase); })) continue;
                        string[] v = registro.Value; Aparelho offline = new Aparelho();
                        offline.Mac = v[0]; offline.PrimeiraObservacao = v[1]; offline.UltimaObservacao = v[2];
                        offline.Ip = v.Length > 3 ? v[3] : "--"; offline.Nome = v.Length > 4 ? v[4] : "";
                        offline.Nota = "Visto anteriormente (offline)"; l.Add(offline);
                    }
                    ListaAparelhos = l;
                }
                tela.Invalidate();
            });
        });
    }

    public void IniciarTeste()
    {
        Teste.Iniciar(delegate
        {
            NaTela(delegate
            {
                if (Teste.Down >= 0 && Teste.Up >= 0)
                {
                    Testes.Add(DateTime.Now.ToString("dd/MM/yyyy HH:mm") + ";" + Formato.Velocidade(Teste.Down, false) + ";" + Formato.Velocidade(Teste.Up, false) + ";" + Formato.Ms(Teste.Latencia));
                    if (Testes.Count > 50) Testes.RemoveAt(0);
                    Arquivos.Gravar("testes.csv", Testes);
                }
                tela.Invalidate();
            });
        });
    }

    public void TrocarUnidade()
    {
        EmBytes = !EmBytes;
        List<string> itens = new List<string>(Arquivos.Ler("opcoes.txt"));
        if (itens.Count == 0) itens.Add(EmBytes ? "bytes" : "bits");
        else itens[0] = EmBytes ? "bytes" : "bits";
        Arquivos.Gravar("opcoes.txt", itens);
    }

    public void ReabrirAdmin()
    {
        ProcessStartInfo i = new ProcessStartInfo(Application.ExecutablePath);
        i.UseShellExecute = true; i.Verb = "runas";
        Historico.Salvar();
        trava.ReleaseMutex();
        try { Process.Start(i); Close(); }
        catch (Win32Exception) { trava.WaitOne(0); } // pedido recusado: continua aberto
    }

    void Restaurar() { Show(); WindowState = FormWindowState.Normal; Activate(); }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (WindowState == FormWindowState.Minimized) Hide(); // vai para perto do relógio e segue medindo
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        relogio.Stop();
        Teste.Cancelar();
        Historico.Salvar();
        Qualidade.Salvar();
        bandeja.Visible = false; bandeja.Dispose();
        base.OnFormClosed(e);
    }
}
