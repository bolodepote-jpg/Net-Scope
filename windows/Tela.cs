using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

class Area
{
    public RectangleF R;
    public Action Clicar;
}

// Todo o painel é desenhado aqui, em coordenadas lógicas de 920 x 620.
partial class Tela : Control
{
    public static readonly Color Fundo = Color.FromArgb(18, 20, 28), Painel = Color.FromArgb(30, 33, 45), Apagado = Color.FromArgb(150, 156, 175);
    static readonly Color Verde = Color.FromArgb(90, 230, 140), Azul = Color.FromArgb(70, 190, 255), Laranja = Color.FromArgb(255, 165, 60), Vermelho = Color.FromArgb(255, 90, 110), Botoes = Color.FromArgb(70, 100, 240);
    public static readonly string[] Paginas = { "Visão geral", "Programas", "Conexões", "Dispositivos", "Mapa de rede", "Roteador", "Qualidade", "DNS", "Ferramentas", "Wi-Fi", "Adaptador", "Histórico", "Teste de velocidade", "Ajustes" };

    readonly Principal app;
    readonly List<Area> areas = new List<Area>();
    int rolagem;
    int abaFerramentas;

    public Tela(Principal principal)
    {
        app = principal;
        DoubleBuffered = true;
        BackColor = Fundo;
        SetStyle(ControlStyles.ResizeRedraw, true);
    }

    float Fator { get { return ClientSize.Width / 920f; } }

    static string T(string s) { return Idioma.T(s); }

    public void ZerarRolagem() { rolagem = 0; }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;
        PointF p = new PointF(e.X / Fator, e.Y / Fator);
        foreach (Area a in areas.ToArray())
            if (a.R.Contains(p)) { a.Clicar(); Invalidate(); return; }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        PointF p = new PointF(e.X / Fator, e.Y / Fator);
        bool mao = false;
        foreach (Area a in areas) if (a.R.Contains(p)) mao = true;
        Cursor = mao ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        rolagem = Math.Max(0, rolagem - Math.Sign(e.Delta) * 3);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.ScaleTransform(Fator, Fator);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        areas.Clear();

        using (Brush b = new SolidBrush(Painel)) g.FillRectangle(b, 0, 0, 200, 620);
        Texto(g, "Netscope", 22, Color.White, 20, 16, true);
        for (int n = 0; n < Paginas.Length; n++)
        {
            int indice = n;
            RectangleF r = new RectangleF(10, 58 + n * 32, 180, 30);
            if (app.Pagina == n) Caixa(g, r, Botoes);
            Cortado(g, T(Paginas[n]), 13, app.Pagina == n ? Color.White : Apagado, 22, r.Y + 7, 160, app.Pagina == n);
            Clicavel(r, delegate { rolagem = 0; app.Abrir(indice); });
        }
        Texto(g, "↓ " + Vel(app.Down), 14, Verde, 20, 548, true);
        Texto(g, "↑ " + Vel(app.Up), 14, Azul, 20, 574, true);

        Cortado(g, T(Paginas[app.Pagina]), 22, Color.White, 224, 20, 330, true);
        switch (app.Pagina)
        {
            case 0: VisaoGeral(g); break;
            case 1: PaginaProgramas(g); break;
            case 2: PaginaConexoes(g); break;
            case 3: PaginaDispositivos(g); break;
            case 4: PaginaMapa(g); break;
            case 5: PaginaRoteador(g); break;
            case 6: PaginaQualidade(g); break;
            case 7: PaginaDns(g); break;
            case 8: PaginaFerramentas(g); break;
            case 9: PaginaWifi(g); break;
            case 10: PaginaAdaptador(g); break;
            case 11: PaginaHistorico(g); break;
            case 12: PaginaTeste(g); break;
            default: PaginaAjustes(g); break;
        }
    }

    string Vel(double v) { return Formato.Velocidade(v, app.EmBytes); }

    void Clicavel(RectangleF r, Action acao)
    {
        Area a = new Area(); a.R = r; a.Clicar = acao;
        areas.Add(a);
    }

    static void Caixa(Graphics g, RectangleF r, Color cor)
    {
        float d = 16;
        using (GraphicsPath p = new GraphicsPath())
        using (Brush b = new SolidBrush(cor))
        {
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            g.FillPath(b, p);
        }
    }

    // Texto fixo: passa pela tradução.
    static void Texto(Graphics g, string s, float tam, Color cor, float x, float y, bool negrito)
    {
        using (Font f = new Font("Segoe UI", tam, negrito ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
        using (Brush p = new SolidBrush(cor))
            g.DrawString(T(s), f, p, x, y);
    }

    // Texto que termina em "..." quando não cabe na largura. Não traduz (use T() no que for fixo).
    static void Cortado(Graphics g, string s, float tam, Color cor, float x, float y, float largura, bool negrito)
    {
        using (Font f = new Font("Segoe UI", tam, negrito ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
        using (Brush p = new SolidBrush(cor))
        using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
        {
            sf.Trimming = StringTrimming.EllipsisCharacter;
            g.DrawString(s, f, p, new RectangleF(x, y, largura, tam * 1.6f), sf);
        }
    }

    void Botao(Graphics g, string s, float x, float y, float w, Action acao)
    {
        RectangleF r = new RectangleF(x, y, w, 34);
        Caixa(g, r, Botoes);
        using (Font f = new Font("Segoe UI", 13, FontStyle.Bold, GraphicsUnit.Pixel))
        using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
        {
            sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
            sf.Trimming = StringTrimming.EllipsisCharacter;
            g.DrawString(T(s), f, Brushes.White, new RectangleF(r.X + 4, r.Y, r.Width - 8, r.Height), sf);
        }
        Clicavel(r, acao);
    }

    static void Cartao(Graphics g, string titulo, string valor, Color cor, float x, float y, float w)
    {
        Caixa(g, new RectangleF(x, y, w, 76), Painel);
        Cortado(g, T(titulo), 12, Apagado, x + 12, y + 10, w - 18, false);
        Cortado(g, valor, 22, cor, x + 12, y + 33, w - 18, true);
    }

    // Abas horizontais; devolve nada, chama mudar(n) ao clicar.
    void Abas(Graphics g, string[] nomes, int atual, float x, float y, float largura, Action<int> mudar)
    {
        for (int n = 0; n < nomes.Length; n++)
        {
            int i = n;
            RectangleF r = new RectangleF(x + n * (largura + 6), y, largura, 30);
            Caixa(g, r, n == atual ? Botoes : Painel);
            using (Font f = new Font("Segoe UI", 13, n == atual ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
            {
                sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                g.DrawString(T(nomes[n]), f, n == atual ? Brushes.White : Brushes.Silver, r, sf);
            }
            Clicavel(r, delegate { mudar(i); });
        }
    }

    // Linhas do gráfico; valores negativos (sem resposta) viram marcas vermelhas.
    static double Grafico(Graphics g, RectangleF r, IList<double>[] series, Color[] cores, double minimo, int pontos)
    {
        Caixa(g, r, Painel);
        double topo = minimo;
        foreach (IList<double> s in series) foreach (double v in s) topo = Math.Max(topo, v);
        for (int k = 0; k < series.Length; k++)
        {
            IList<double> s = series[k];
            float passo = (r.Width - 24) / (pontos - 1);
            PointF antes = PointF.Empty; bool tem = false;
            using (Pen caneta = new Pen(cores[k], 1.8f))
                for (int n = 0; n < s.Count; n++)
                {
                    float x = r.Right - 12 - (s.Count - 1 - n) * passo;
                    if (s[n] < 0)
                    {
                        using (Brush b = new SolidBrush(Vermelho)) g.FillRectangle(b, x - 1.5f, r.Bottom - 20, 3, 10);
                        tem = false; continue;
                    }
                    PointF p = new PointF(x, (float)(r.Bottom - 10 - (r.Height - 34) * s[n] / topo));
                    if (tem) g.DrawLine(caneta, antes, p);
                    antes = p; tem = true;
                }
        }
        return topo;
    }

    void Lista(Graphics g, float y, string[] titulos, float[] larguras, List<string[]> linhas)
    {
        Lista(g, y, titulos, larguras, linhas, null, null, 586);
    }

    void Lista(Graphics g, float y, string[] titulos, float[] larguras, List<string[]> linhas, Action<int> aoClicar)
    {
        Lista(g, y, titulos, larguras, linhas, aoClicar, null, 586);
    }

    // Tabela com rolagem. aoClicar recebe o número da linha; apagadas deixa linhas esmaecidas; fundo é o limite inferior.
    void Lista(Graphics g, float y, string[] titulos, float[] larguras, List<string[]> linhas, Action<int> aoClicar, IList<bool> apagadas, float fundo)
    {
        float x = 236;
        for (int c = 0; c < titulos.Length; c++) { Cortado(g, T(titulos[c]), 12, Apagado, x, y, larguras[c] - 6, true); x += larguras[c]; }
        int cabem = (int)((fundo - y - 24) / 28);
        if (cabem < 1) return;
        rolagem = Math.Min(rolagem, Math.Max(0, linhas.Count - cabem));
        for (int n = 0; n < cabem && n + rolagem < linhas.Count; n++)
        {
            float ly = y + 24 + n * 28;
            int linha = n + rolagem;
            if (n % 2 == 0) using (Brush b = new SolidBrush(Painel)) g.FillRectangle(b, 224, ly, 672, 28);
            if (aoClicar != null) Clicavel(new RectangleF(224, ly, 672, 28), delegate { aoClicar(linha); });
            bool apagada = apagadas != null && linha < apagadas.Count && apagadas[linha];
            x = 236;
            for (int c = 0; c < titulos.Length && c < linhas[linha].Length; c++)
            {
                Cortado(g, linhas[linha][c], 13, apagada ? Apagado : Color.White, x, ly + 5, larguras[c] - 6, false);
                x += larguras[c];
            }
        }
        if (linhas.Count > cabem) Cortado(g, T("Role o mouse para ver os ") + linhas.Count + T(" itens"), 11, Apagado, 224, fundo + 6, 400, false);
    }

    // ---------- Visão geral ----------
    void VisaoGeral(Graphics g)
    {
        Botao(g, app.EmBytes ? "Unidade: MB/s" : "Unidade: Mbps", 756, 20, 140, delegate { app.TrocarUnidade(); });
        Cartao(g, "Download agora", Vel(app.Down), Verde, 224, 70, 164);
        Cartao(g, "Upload agora", Vel(app.Up), Azul, 394, 70, 164);
        long[] hoje = app.Historico.Total(Historico.Hoje);
        Cartao(g, "Baixado hoje", Formato.Tamanho(hoje[0]), Color.White, 564, 70, 163);
        Cartao(g, "Enviado hoje", Formato.Tamanho(hoje[1]), Color.White, 733, 70, 163);

        double topo = Grafico(g, new RectangleF(224, 156, 672, 190), new IList<double>[] { app.GraficoDown, app.GraficoUp }, new Color[] { Verde, Azul }, 12500, 90);
        Cortado(g, T("Últimos 90 s  •  verde: download, azul: upload  •  topo: ") + Vel(topo), 11, Apagado, 236, 164, 640, false);

        Caixa(g, new RectangleF(224, 358, 672, 108), Painel);
        Texto(g, "SEU PROVEDOR", 11, Apagado, 240, 368, true);
        Cortado(g, T(app.Provedor.Nome), 22, Laranja, 240, 386, 520, true);
        Cortado(g, T("IP público: ") + app.Provedor.IpPublico + (app.Provedor.Asn == "" ? "" : "   •   " + app.Provedor.Asn), 13, Color.White, 240, 420, 640, false);
        Cortado(g, T("Região aproximada do IP: ") + app.Provedor.Local, 13, Apagado, 240, 440, 640, false);
        Botao(g, "Consultar", 786, 370, 98, delegate { app.ConsultarProvedor(); });

        Conexao c = app.Conexao;
        string nome = c.Wifi == "" ? T(c.Nome) : c.Nome + " (" + c.Wifi + ")";
        string[][] itens = {
            new string[] { "Conexão", nome }, new string[] { "Tipo", T(c.Tipo) },
            new string[] { "IP local", c.IpLocal }, new string[] { "Roteador", c.Roteador == "" ? "--" : c.Roteador },
            new string[] { "Velocidade do link", c.Velocidade > 0 && c.Velocidade < 100000000000L ? Formato.Velocidade(c.Velocidade / 8.0, false) : "--" }, new string[] { "DNS", c.Dns } };
        for (int n = 0; n < itens.Length; n++)
        {
            float x = 224 + (n % 2) * 340, y = 484 + (n / 2) * 38;
            Cortado(g, T(itens[n][0]), 11, Apagado, x, y, 320, false);
            Cortado(g, itens[n][1], 13, Color.White, x, y + 15, 320, true);
        }
    }

    // ---------- Programas ----------
    void PaginaProgramas(Graphics g)
    {
        if (app.Admin)
            Texto(g, "Mede conexões TCP. Tráfego UDP/QUIC (parte dos vídeos, jogos e chamadas) não entra aqui.", 12, Apagado, 224, 62, false);
        else
        {
            Texto(g, "Para medir o consumo de cada programa, o Windows exige administrador.", 12, Laranja, 224, 62, false);
            Botao(g, "Reabrir como administrador", 656, 20, 240, delegate { app.ReabrirAdmin(); });
        }
        List<string[]> l = new List<string[]>();
        foreach (Programa p in app.ListaProgramas)
            l.Add(new string[] { p.Nome, p.Conexoes.ToString(),
                app.Admin ? Vel(p.Down) : "--", app.Admin ? Vel(p.Up) : "--",
                app.Admin ? Formato.Tamanho(p.TotalDown + p.TotalUp) : "--" });
        Lista(g, 96, new string[] { "Programa", "Conexões", "Download", "Upload", "Total medido" }, new float[] { 240, 84, 116, 116, 116 }, l);
    }

    // ---------- Conexões ----------
    void PaginaConexoes(Graphics g)
    {
        Botao(g, app.Identificar ? "Origem: ligada" : "Identificar origem", 726, 20, 170, delegate { app.TrocarIdentificar(); });
        string nota = app.Identificar
            ? T("Local aproximado do servidor. Em serviços com CDN pode não ser onde a empresa fica. ") + T(app.Origens.Aviso)
            : T("Ao ativar, os IPs que seu PC acessa são enviados ao serviço ipwho.is para identificar a origem.");
        Cortado(g, nota, 12, app.Identificar ? Apagado : Laranja, 224, 62, 672, false);
        List<string[]> l = new List<string[]>();
        foreach (Ligacao x in app.ListaLigacoes)
        {
            Origem o = app.Origens.Ver(x.Ip);
            string empresa = "--", lugar = "--";
            if (!x.Publica) empresa = T("Rede local / privada");
            else if (o != null) { empresa = o.Empresa; lugar = o.Lugar; }
            else if (app.Identificar) empresa = T("Consultando...");
            string programa = x.Quantidade > 1 ? x.Programa + " (" + x.Quantidade + ")" : x.Programa;
            string ip = x.Ip.IndexOf(':') >= 0 ? "[" + x.Ip + "]" : x.Ip;
            l.Add(new string[] { programa, ip + ":" + x.Porta, empresa, lugar });
        }
        Lista(g, 96, new string[] { "Programa", "Destino", "Empresa / rede", "Local aproximado" }, new float[] { 140, 190, 180, 162 }, l);
    }

    // ---------- Dispositivos ----------
    void PaginaDispositivos(Graphics g)
    {
        Botao(g, app.Procurando ? "Procurando..." : "Procurar aparelhos", 726, 20, 170, delegate { app.ProcurarAparelhos(); });
        Botao(g, "Limpar histórico", 556, 20, 160, delegate { app.LimparInventario(); });
        Cortado(g, T("Mostra quem respondeu na sub-rede (até 254 endereços). Clique numa linha para dar um apelido."), 12, Apagado, 224, 62, 672, false);
        List<string[]> l = new List<string[]>();
        List<bool> apagadas = new List<bool>();
        foreach (Aparelho a in app.ListaAparelhos)
        {
            string obs = a.Nota == "" ? "" : T(a.Nota);
            if (a.Novo) obs = T("Novo") + (obs == "" ? "" : " • " + obs);
            string nome = a.Apelido != "" ? "★ " + a.Apelido : (a.Nome == "" ? T("(sem nome)") : a.Nome);
            string fabricante = a.Fabricante != "" ? a.Fabricante : (Oui.Privado(a.Mac) ? T("MAC privado (celular)") : "--");
            l.Add(new string[] { a.Ip, nome, fabricante, a.Mac, obs });
            apagadas.Add(!a.Online);
        }
        Lista(g, 96, new string[] { "IP", "Nome", "Fabricante", "Endereço MAC", "Observação" }, new float[] { 108, 160, 150, 128, 126 }, l,
            delegate(int n) { if (n < app.ListaAparelhos.Count) app.RenomearAparelho(app.ListaAparelhos[n]); }, apagadas, 586);
    }
}
