using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

class Principal : Form
{
    public int Pagina;
    public double Down, Up; // bytes por segundo
    public bool EmBytes, Procurando, LendoRoteador, MedindoDns, TestandoPorta, EscaneandoWifi, WifiTentou, Otimizando, Identificar;
    public readonly bool Admin = Programas.EhAdmin();
    public readonly List<double> GraficoDown = new List<double>(), GraficoUp = new List<double>();
    public readonly Historico Historico = new Historico();
    public readonly Qualidade Qualidade = new Qualidade();
    public readonly TesteVelocidade Teste = new TesteVelocidade();
    public readonly MonitorSites Monitor = new MonitorSites();
    public readonly Rota Rota = new Rota();
    public readonly Origens Origens = new Origens();
    public Conexao Conexao = new Conexao();
    public Provedor Provedor = new Provedor();
    public Roteador Roteador = new Roteador();
    public List<Programa> ListaProgramas = new List<Programa>();
    public List<Ligacao> ListaLigacoes = new List<Ligacao>();
    public List<Aparelho> ListaAparelhos = new List<Aparelho>();
    public List<ResultadoDns> ResultadosDns = new List<ResultadoDns>();
    public readonly List<ResultadoPorta> ResultadosPorta = new List<ResultadoPorta>();
    public WifiInfo WifiAtual;
    public List<RedeVizinha> Vizinhas = new List<RedeVizinha>();
    public List<InfoAdaptador> Adaptadores = new List<InfoAdaptador>();
    public List<string> LinhasOtimizar = new List<string>();
    public readonly List<string> Testes = new List<string>();
    public string IdRede = "";
    public bool OverlayVisivel { get { return overlay != null && overlay.Visible; } }

    readonly Programas programas = new Programas();
    readonly System.Windows.Forms.Timer relogio = new System.Windows.Forms.Timer();
    readonly Stopwatch medidor = new Stopwatch();
    readonly NotifyIcon bandeja = new NotifyIcon();
    readonly OverlayRede overlay = new OverlayRede();
    readonly Tela tela;
    ContextMenuStrip menu;
    string idAntes = "", assinatura = null, textoIcone = "";
    long recebidoAntes, enviadoAntes;
    int ciclo;
    bool lendoProgramas, lendoLigacoes, consultando, iniciaComSistema, iniciarOculto;
    IntPtr iconeAtual = IntPtr.Zero;
    Mutex trava;

    [STAThread]
    static void Main(string[] args)
    {
        Idioma.Recarregar();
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
            Principal janela = new Principal(Array.IndexOf(args, "--minimizado") >= 0);
            janela.trava = unico;
            Application.Run(janela);
        }
    }

    Principal(bool oculto)
    {
        iniciarOculto = oculto;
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

        EmBytes = Config.Obter("unidade", "bits") == "bytes";
        Identificar = Config.Bool("identificar_origem", false);
        iniciaComSistema = LerInicio();
        foreach (string linha in Arquivos.Ler("testes.csv"))
            if (linha.Split(';').Length == 4) Testes.Add(linha);

        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        bandeja.Icon = Icon; bandeja.Text = "Netscope";
        ConstruirMenu();
        bandeja.DoubleClick += delegate { Restaurar(); };
        bandeja.BalloonTipClicked += delegate { Restaurar(); };
        bandeja.Visible = true;

        Qualidade.Avisar = delegate(string titulo, string mensagem) { if (Config.Bool("aviso_queda", true)) Balao(titulo, mensagem); };
        Monitor.Avisar = Qualidade.Avisar;

        if (!IsHandleCreated) CreateHandle(); // NaTela descarta chamadas sem handle: os primeiros resultados das threads se perderiam
        relogio.Interval = 1000;
        relogio.Tick += delegate { Atualizar(); };
        relogio.Start();
        Atualizar();
        if (Config.Bool("overlay", false)) overlay.Show();
    }

    // Com --minimizado o programa abre só na bandeja.
    protected override void SetVisibleCore(bool value)
    {
        if (iniciarOculto)
        {
            iniciarOculto = false;
            value = false;
            if (!IsHandleCreated) CreateHandle();
        }
        base.SetVisibleCore(value);
    }

    void ConstruirMenu()
    {
        ContextMenuStrip novo = new ContextMenuStrip();
        novo.Items.Add(Idioma.T("Abrir o Netscope"), null, delegate { Restaurar(); });
        ToolStripMenuItem itemOverlay = new ToolStripMenuItem(Idioma.T("Mostrar overlay"), null, delegate { AlternarOverlay(); });
        itemOverlay.Checked = OverlayVisivel;
        novo.Items.Add(itemOverlay);
        novo.Items.Add("Idioma / Language: " + (Idioma.Ingles ? "English" : "Português (Brasil)"), null, delegate { TrocarIdioma(); });
        novo.Items.Add(Idioma.T("Sair"), null, delegate { Close(); });
        ContextMenuStrip antigo = menu;
        menu = novo;
        bandeja.ContextMenuStrip = novo;
        if (antigo != null) antigo.Dispose();
    }

    // Executa na thread da interface o resultado de um trabalho em segundo plano.
    void NaTela(Action acao)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(acao); }
        catch (InvalidOperationException) { }
    }

    void Balao(string titulo, string mensagem)
    {
        try { bandeja.ShowBalloonTip(8000, titulo, mensagem == "" ? " " : mensagem, ToolTipIcon.Warning); }
        catch (InvalidOperationException) { }
    }

    // ---------- ciclo de 1 segundo ----------
    void Atualizar()
    {
        if (ciclo % 5 == 0)
        {
            AtualizarConexao();
            if (Pagina == 10) Adaptadores = InfoAdaptador.Listar();
        }
        LerTrafego();
        if (ciclo % 2 == 0)
        {
            Qualidade.Medir(Conexao.Roteador, NaTela);
            if (Pagina == 1) LerProgramas();
            if (Pagina == 2) LerLigacoes();
        }
        if (Pagina == 2 && Identificar && Visible && WindowState != FormWindowState.Minimized)
            Origens.Consultar(ListaLigacoes, NaTela);
        Monitor.Passo(NaTela);
        ciclo++;
        if (ciclo % 60 == 0) Historico.Salvar();

        string velocidade = "↓ " + Formato.Velocidade(Down, EmBytes) + "  ↑ " + Formato.Velocidade(Up, EmBytes);
        string ping = "ping " + Formato.Ms(Qualidade.Internet.Atual);
        string dica = velocidade + "  " + ping;
        bandeja.Text = dica.Length > 63 ? dica.Substring(0, 63) : dica;
        AtualizarIcone();
        if (overlay.Visible) overlay.Atualizar(velocidade, ping);
        if (Visible && WindowState != FormWindowState.Minimized) tela.Invalidate();
    }

    // Ícone da bandeja com o download atual em Mbps.
    void AtualizarIcone()
    {
        double mbps = Down * 8 / 1e6;
        string t = mbps >= 1000 ? (mbps / 1000).ToString("0") + "G" : (mbps >= 10 ? mbps.ToString("0") : mbps.ToString("0.0", CultureInfo.InvariantCulture));
        if (t == textoIcone) return;
        textoIcone = t;
        Size tamanho = SystemInformation.SmallIconSize;
        IntPtr novoHandle = IntPtr.Zero;
        Icon novo = null;
        try
        {
            using (Bitmap b = new Bitmap(tamanho.Width, tamanho.Height))
            {
                using (Graphics g = Graphics.FromImage(b))
                using (Font f = new Font("Segoe UI", tamanho.Height * 0.55f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (StringFormat sf = new StringFormat())
                {
                    g.Clear(Color.FromArgb(18, 20, 28));
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                    using (Brush verde = new SolidBrush(Color.FromArgb(90, 230, 140)))
                        g.DrawString(t, f, verde, new RectangleF(0, 0, tamanho.Width, tamanho.Height), sf);
                }
                novoHandle = b.GetHicon();
            }
            novo = Icon.FromHandle(novoHandle);
            Icon antigo = bandeja.Icon;
            bandeja.Icon = novo;
            if (antigo != null && antigo != Icon) antigo.Dispose();
            if (iconeAtual != IntPtr.Zero) Nativo.DestroyIcon(iconeAtual);
            iconeAtual = novoHandle;
        }
        catch (ArgumentException) { if (novoHandle != IntPtr.Zero && novoHandle != iconeAtual) Nativo.DestroyIcon(novoHandle); }
        catch (System.Runtime.InteropServices.ExternalException) { if (novoHandle != IntPtr.Zero && novoHandle != iconeAtual) Nativo.DestroyIcon(novoHandle); }
    }

    void AtualizarConexao()
    {
        Conexao nova = Conexao.Atual(Config.Obter("adaptador", "auto"));
        nova.Wifi = Conexao.Id == nova.Id ? Conexao.Wifi : "";
        Conexao = nova;
        string agora = nova.Id + "|" + nova.IpLocal + "|" + nova.Roteador;
        if (agora == assinatura) return;
        assinatura = agora;
        // A rede mudou: o que dependia da rede antiga não vale mais.
        ListaAparelhos = new List<Aparelho>();
        IdRede = "";
        Roteador = new Roteador();
        ConsultarProvedor();
        if (Pagina == 5) ConsultarRoteador();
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
                // Contadores de 64 bits (IPv4 + IPv6); se não houver, usa os de IPv4.
                try
                {
                    IPInterfaceStatistics s = Conexao.Placa.GetIPStatistics();
                    recebido = s.BytesReceived; enviado = s.BytesSent;
                }
                catch (NotSupportedException)
                {
                    IPv4InterfaceStatistics s4 = Conexao.Placa.GetIPv4Statistics();
                    recebido = s4.BytesReceived; enviado = s4.BytesSent;
                }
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

    // ---------- páginas ----------
    public void Abrir(int pagina)
    {
        Pagina = pagina;
        tela.ZerarRolagem();
        if (pagina == 1) LerProgramas();
        if (pagina == 2) LerLigacoes();
        if (pagina == 3 || pagina == 4) { if (ListaAparelhos.Count == 0 && !Procurando) ProcurarAparelhos(); }
        if (pagina == 5 && Roteador.Endereco == "") ConsultarRoteador();
        if (pagina == 9 && !WifiTentou) EscanearWifi();
        if (pagina == 10) Adaptadores = InfoAdaptador.Listar();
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

    void LerLigacoes()
    {
        if (lendoLigacoes) return;
        lendoLigacoes = true;
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<Ligacao> l = Conexoes.Ler();
            NaTela(delegate { ListaLigacoes = l; lendoLigacoes = false; tela.Invalidate(); });
        });
    }

    public void TrocarIdentificar()
    {
        Identificar = !Identificar;
        Config.Definir("identificar_origem", Identificar);
    }

    // ---------- dispositivos ----------
    public void ProcurarAparelhos()
    {
        if (Procurando) return;
        Procurando = true;
        Conexao c = Conexao;
        ThreadPool.QueueUserWorkItem(delegate
        {
            Varredura v = Dispositivos.Procurar(c);
            if (v.IdRede != "") Inventario.Mesclar(v);
            NaTela(delegate
            {
                Procurando = false;
                if (c.Id == Conexao.Id && c.IpLocal == Conexao.IpLocal)
                {
                    IdRede = v.IdRede;
                    v.Lista.Sort(delegate(Aparelho x, Aparelho y)
                    {
                        int r = y.Online.CompareTo(x.Online);
                        return r != 0 ? r : x.Ordem.CompareTo(y.Ordem);
                    });
                    ListaAparelhos = v.Lista;
                    if (v.Novos > 0) AvisarNovos(v.Novos);
                }
                tela.Invalidate();
            });
        });
    }

    void AvisarNovos(int quantidade)
    {
        string titulo = Idioma.T("Novo dispositivo na rede");
        string msg = quantidade == 1 ? Idioma.T("Um dispositivo novo foi encontrado na última busca.") : quantidade + " " + Idioma.T("dispositivos novos foram encontrados na última busca.");
        string pref = Config.Obter("aviso_dispositivo", "");
        if (pref == "sim") Balao(titulo, msg);
        else if (pref == "")
        {
            bool ativar = MessageBox.Show(this, Idioma.T("Foram encontrados dispositivos novos. Deseja receber avisos depois de cada busca?"), "Netscope", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
            Config.Definir("aviso_dispositivo", ativar ? "sim" : "nao");
            if (ativar) Balao(titulo, msg);
        }
    }

    public void RenomearAparelho(Aparelho a)
    {
        if (a == null || IdRede == "") return;
        string r = Dialogo.Pedir(this, "Apelido do aparelho", a.Ip + "  " + (a.Nome != "" ? a.Nome : a.Fabricante) + "\n" + Idioma.T("Deixe vazio para apagar o apelido."), a.Apelido);
        if (r == null) return;
        Inventario.DefinirApelido(IdRede, a, r);
        tela.Invalidate();
    }

    public void LimparInventario()
    {
        if (IdRede == "") return;
        if (MessageBox.Show(this, Idioma.T("Apagar o histórico local de dispositivos vistos?"), "Netscope", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        Inventario.Limpar(IdRede);
        List<Aparelho> manter = new List<Aparelho>();
        foreach (Aparelho a in ListaAparelhos)
            if (a.Online) { a.Apelido = ""; a.Novo = false; manter.Add(a); }
        ListaAparelhos = manter;
        tela.Invalidate();
    }

    // ---------- roteador ----------
    public void ConsultarRoteador()
    {
        if (LendoRoteador) return;
        LendoRoteador = true;
        Conexao c = Conexao;
        ThreadPool.QueueUserWorkItem(delegate
        {
            Roteador r = Roteador.Consultar(c);
            NaTela(delegate
            {
                LendoRoteador = false;
                if (c.Roteador == Conexao.Roteador && c.Id == Conexao.Id) Roteador = r;
                else if (Pagina == 5) ConsultarRoteador();
                tela.Invalidate();
            });
        });
    }

    public void AbrirPainelRoteador()
    {
        IPAddress ip;
        if (!IPAddress.TryParse(Conexao.Roteador, out ip)) { MessageBox.Show(this, Idioma.T("Nenhum roteador encontrado nesta conexão."), "Netscope"); return; }
        string url = Roteador.Endereco == Conexao.Roteador && Roteador.Painel != "" ? Roteador.Painel : "http://" + ip + "/";
        Abrir(url);
    }

    // Abre um endereço no navegador. Como administrador, passa pelo Explorer para não herdar a elevação.
    void Abrir(string alvo)
    {
        try
        {
            if (Admin) Process.Start("explorer.exe", alvo);
            else Process.Start(alvo);
        }
        catch (Win32Exception) { MessageBox.Show(this, Idioma.T("Não foi possível abrir: ") + alvo, "Netscope"); }
    }

    public void RemoverPorta(Porta p)
    {
        Roteador r = Roteador;
        if (LendoRoteador || r.Endereco != Conexao.Roteador) return;
        string pergunta = Idioma.T("Remover a porta ") + p.Externa + " " + p.Protocolo + " (" + p.Descricao + ") → " + p.Destino + "?\n\n" +
            Idioma.T("O programa ou aparelho que usa essa porta pode parar de receber conexões, ou criá-la de novo.");
        if (MessageBox.Show(this, pergunta, "Netscope", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        if (LendoRoteador || r != Roteador) return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            bool ok = r.Remover(p);
            NaTela(delegate
            {
                if (!ok) MessageBox.Show(this, Idioma.T("O roteador recusou a remoção. Use o painel dele."), "Netscope");
                ConsultarRoteador();
            });
        });
    }

    // ---------- DNS, ferramentas ----------
    public void MedirDns()
    {
        if (MedindoDns) return;
        MedindoDns = true; tela.Invalidate();
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<ResultadoDns> r = AnalisadorDns.Medir("example.com");
            NaTela(delegate { ResultadosDns = r; MedindoDns = false; tela.Invalidate(); });
        });
    }

    public void NovoTraceroute()
    {
        if (Rota.Rodando) { MessageBox.Show(this, Idioma.T("Já existe um traceroute em andamento. Cancele-o primeiro."), "Netscope"); return; }
        string d = Dialogo.Pedir(this, "Traceroute", "Destino (nome ou IP):", string.IsNullOrEmpty(Rota.Destino) ? "1.1.1.1" : Rota.Destino);
        if (d == null) return;
        d = d.Trim();
        if (!Entrada.HostValido(d)) { MessageBox.Show(this, Idioma.T("Destino inválido."), "Netscope"); return; }
        Rota.Iniciar(d, delegate { NaTela(delegate { tela.Invalidate(); }); });
    }

    public void NovoTestePorta()
    {
        if (TestandoPorta) return;
        string t = Dialogo.Pedir(this, "Teste de porta", "Endereço e porta (exemplo: example.com:443):", "");
        if (t == null) return;
        string host; int porta;
        if (!Entrada.HostEPorta(t, out host, out porta)) { MessageBox.Show(this, Idioma.T("Use o formato endereço:porta, com porta de 1 a 65535."), "Netscope"); return; }
        TestandoPorta = true; tela.Invalidate();
        ThreadPool.QueueUserWorkItem(delegate
        {
            ResultadoPorta r = TestePorta.Testar(host, porta);
            NaTela(delegate
            {
                TestandoPorta = false;
                ResultadosPorta.Add(r);
                if (ResultadosPorta.Count > 20) ResultadosPorta.RemoveAt(0);
                tela.Invalidate();
            });
        });
    }

    public void AdicionarSite()
    {
        string t = Dialogo.Pedir(this, "Monitor de sites", "Endereço (https://exemplo.com ou exemplo.com):", "");
        if (t == null) return;
        if (!Monitor.Adicionar(t)) MessageBox.Show(this, Idioma.T("Endereço inválido, repetido ou limite de 20 atingido."), "Netscope");
        tela.Invalidate();
    }

    public void RemoverSite(int n)
    {
        if (n < 0 || n >= Monitor.Sites.Count) return;
        if (MessageBox.Show(this, Idioma.T("Remover do monitor: ") + Monitor.Sites[n].Alvo + "?", "Netscope", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        Monitor.Remover(n);
        tela.Invalidate();
    }

    public void EscanearWifi()
    {
        if (EscaneandoWifi) return;
        EscaneandoWifi = true;
        ThreadPool.QueueUserWorkItem(delegate
        {
            WifiInfo w = WifiLeitor.Interface();
            List<RedeVizinha> redes = WifiLeitor.Redes();
            NaTela(delegate { WifiAtual = w; Vizinhas = redes; EscaneandoWifi = false; WifiTentou = true; tela.Invalidate(); });
        });
    }

    // ---------- adaptador e otimização ----------
    public void EscolherAdaptador(string id)
    {
        Config.Definir("adaptador", id);
        idAntes = "";
        AtualizarConexao();
        Adaptadores = InfoAdaptador.Listar();
        tela.Invalidate();
    }

    // Comandos que mudam a rede exigem administrador. Retorna false se não puder continuar.
    bool ExigirAdmin()
    {
        if (Admin) return true;
        if (MessageBox.Show(this, Idioma.T("Esta ação exige administrador. Reabrir o Netscope como administrador agora?"), "Netscope", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) ReabrirAdmin();
        return false;
    }

    void RodarOtimizacao(Func<List<string>> trabalho)
    {
        if (Otimizando) return;
        Otimizando = true;
        LinhasOtimizar = new List<string>(new string[] { Idioma.T("Trabalhando...") });
        tela.Invalidate();
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<string> r = trabalho();
            NaTela(delegate { LinhasOtimizar = r; Otimizando = false; tela.Invalidate(); });
        });
    }

    public void OtimizarAgora() { RodarOtimizacao(delegate { return Otimizar.Agora(); }); }

    public void RenovarIp()
    {
        if (!ExigirAdmin()) return;
        if (MessageBox.Show(this, Idioma.T("Renovar o IP derruba a conexão por alguns segundos. Continuar?"), "Netscope", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        RodarOtimizacao(delegate { return new List<string>(new string[] { Otimizar.RenovarIp() }); });
    }

    public void RepararRede()
    {
        if (!ExigirAdmin()) return;
        if (MessageBox.Show(this, Idioma.T("Reparar a rede reinicia o Winsock e o TCP/IP do Windows. Pode derrubar a conexão e exige reiniciar o computador. Continuar?"), "Netscope", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        RodarOtimizacao(delegate
        {
            List<string> r = Otimizar.Reparar();
            r.Add(Idioma.T("Reinicie o computador para concluir."));
            return r;
        });
    }

    public void AbrirConfiguracoesRede() { Abrir("ms-settings:network"); }

    public void AbrirPastaDados()
    {
        try { Directory.CreateDirectory(Arquivos.Pasta); Process.Start("explorer.exe", Arquivos.Pasta); }
        catch (Win32Exception) { }
        catch (IOException) { }
    }

    // ---------- teste de velocidade ----------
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

    // ---------- exportações ----------
    public void ExportarHistorico()
    {
        using (SaveFileDialog d = new SaveFileDialog())
        {
            d.Filter = Idioma.T("CSV (*.csv)|*.csv|Relatório HTML (*.html)|*.html"); d.FileName = "netscope-report.csv";
            if (d.ShowDialog(this) != DialogResult.OK) return;
            List<string[]> linhas = new List<string[]>();
            SortedDictionary<string, long[]> meses = new SortedDictionary<string, long[]>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, long[]> item in Historico.Dias)
            {
                linhas.Add(new string[] { item.Key, item.Value[0].ToString(), item.Value[1].ToString(), (item.Value[0] + item.Value[1]).ToString() });
                string mes = item.Key.Substring(0, 7); long[] soma;
                if (!meses.TryGetValue(mes, out soma)) { soma = new long[2]; meses[mes] = soma; }
                soma[0] += item.Value[0]; soma[1] += item.Value[1];
            }
            foreach (KeyValuePair<string, long[]> m in meses)
                linhas.Add(new string[] { m.Key + Idioma.T(" (mês)"), m.Value[0].ToString(), m.Value[1].ToString(), (m.Value[0] + m.Value[1]).ToString() });
            string[] cab = { Idioma.T("Período"), Idioma.T("Bytes baixados"), Idioma.T("Bytes enviados"), Idioma.T("Bytes totais") };
            try
            {
                if (d.FileName.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
                {
                    StringBuilder html = new StringBuilder("<!doctype html><meta charset=\"utf-8\"><title>" + Idioma.T("Relatório de tráfego do Netscope") + "</title><h1>" +
                        Idioma.T("Relatório de tráfego do Netscope") + "</h1><p>" + Idioma.T("Histórico local. A contagem ocorre apenas enquanto o Netscope está aberto.") + "</p><table border=\"1\" cellpadding=\"4\"><thead><tr>");
                    foreach (string t in cab) html.Append("<th>").Append(System.Security.SecurityElement.Escape(t)).Append("</th>");
                    html.Append("</tr></thead><tbody>");
                    foreach (string[] l in linhas)
                    {
                        html.Append("<tr>");
                        foreach (string campo in l) html.Append("<td>").Append(System.Security.SecurityElement.Escape(campo)).Append("</td>");
                        html.Append("</tr>");
                    }
                    html.Append("</tbody></table>");
                    File.WriteAllText(d.FileName, html.ToString(), new UTF8Encoding(true));
                }
                else
                {
                    List<string> csv = new List<string>();
                    csv.Add(string.Join(";", cab));
                    foreach (string[] l in linhas) csv.Add(string.Join(";", l));
                    File.WriteAllLines(d.FileName, csv, new UTF8Encoding(true));
                }
            }
            catch (IOException e) { MessageBox.Show(this, e.Message, "Netscope"); }
            catch (UnauthorizedAccessException e) { MessageBox.Show(this, e.Message, "Netscope"); }
        }
    }

    public void ExportarDiagnostico()
    {
        Conexao c = Conexao;
        List<Queda> quedas = new List<Queda>(Qualidade.Quedas);
        MessageBox.Show(this, Idioma.T("O diagnóstico faz alguns testes de rede e leva alguns segundos. Clique em OK e aguarde."), "Netscope");
        ThreadPool.QueueUserWorkItem(delegate
        {
            string relatorio = Diagnostico.Montar(c, quedas);
            NaTela(delegate
            {
                using (SaveFileDialog d = new SaveFileDialog())
                {
                    d.Filter = Idioma.T("Relatório de texto (*.txt)|*.txt|Relatório HTML (*.html)|*.html"); d.FileName = "netscope-diagnostics.txt";
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    string corpo = d.FileName.EndsWith(".html", StringComparison.OrdinalIgnoreCase) ? Diagnostico.EmHtml(relatorio) : relatorio;
                    try { File.WriteAllText(d.FileName, corpo, new UTF8Encoding(true)); }
                    catch (IOException e) { MessageBox.Show(this, e.Message, "Netscope"); }
                    catch (UnauthorizedAccessException e) { MessageBox.Show(this, e.Message, "Netscope"); }
                }
            });
        });
    }

    // ---------- ajustes ----------
    public void TrocarUnidade()
    {
        EmBytes = !EmBytes;
        Config.Definir("unidade", EmBytes ? "bytes" : "bits");
    }

    public void TrocarIdioma()
    {
        Idioma.Definir(Idioma.Ingles ? "pt-BR" : "en");
        ConstruirMenu();
        tela.Invalidate();
    }

    public void TrocarAvisoQueda() { Config.Definir("aviso_queda", !Config.Bool("aviso_queda", true)); }

    public void TrocarAvisoDispositivo()
    {
        string a = Config.Obter("aviso_dispositivo", "");
        Config.Definir("aviso_dispositivo", a == "" ? "sim" : (a == "sim" ? "nao" : ""));
    }

    public void AlternarOverlay()
    {
        if (overlay.Visible) overlay.Hide();
        else { overlay.Show(); overlay.Atualizar("↓ " + Formato.Velocidade(Down, EmBytes) + "  ↑ " + Formato.Velocidade(Up, EmBytes), "ping " + Formato.Ms(Qualidade.Internet.Atual)); }
        Config.Definir("overlay", overlay.Visible);
        ConstruirMenu();
        tela.Invalidate();
    }

    public void MudarOpacidade(int delta)
    {
        int v = Math.Max(30, Math.Min(100, Config.Inteiro("overlay_opacidade", 85, 30, 100) + delta));
        Config.Definir("overlay_opacidade", v.ToString());
        overlay.MudarOpacidade(v);
        tela.Invalidate();
    }

    // Início automático com o Windows (somente para o usuário atual).
    const string ChaveInicio = @"Software\Microsoft\Windows\CurrentVersion\Run";

    bool LerInicio()
    {
        try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ChaveInicio)) return k != null && k.GetValue("Netscope") != null; }
        catch (System.Security.SecurityException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public bool IniciaComSistema() { return iniciaComSistema; }

    public void TrocarInicio()
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(ChaveInicio))
            {
                if (iniciaComSistema) k.DeleteValue("Netscope", false);
                else k.SetValue("Netscope", "\"" + Application.ExecutablePath + "\" --minimizado");
            }
        }
        catch (System.Security.SecurityException) { }
        catch (UnauthorizedAccessException) { }
        iniciaComSistema = LerInicio();
        tela.Invalidate();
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
        Rota.Cancelar();
        Historico.Salvar();
        Qualidade.Salvar();
        overlay.Close();
        bandeja.Visible = false; bandeja.Dispose();
        if (iconeAtual != IntPtr.Zero) { Nativo.DestroyIcon(iconeAtual); iconeAtual = IntPtr.Zero; }
        base.OnFormClosed(e);
    }
}
