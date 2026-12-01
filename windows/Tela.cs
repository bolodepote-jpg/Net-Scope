using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using System.Linq;

class Area
{
    public RectangleF R;
    public Action Clicar;
}

// Todo o painel é desenhado aqui, em coordenadas lógicas de 920 x 620.
class Tela : Control
{
    public static readonly Color Fundo = Color.FromArgb(18, 20, 28), Painel = Color.FromArgb(30, 33, 45), Apagado = Color.FromArgb(150, 156, 175);
    static readonly Color Verde = Color.FromArgb(90, 230, 140), Azul = Color.FromArgb(70, 190, 255), Laranja = Color.FromArgb(255, 165, 60), Vermelho = Color.FromArgb(255, 90, 110), Botoes = Color.FromArgb(70, 100, 240);
    static readonly string[] Paginas = { "Visão geral", "Programas", "Mapa de rede", "Qualidade", "Histórico", "Teste de velocidade", "Analisador DNS" };

    readonly Principal app;
    readonly List<Area> areas = new List<Area>();
    int rolagem;

    public Tela(Principal principal)
    {
        app = principal;
        DoubleBuffered = true;
        BackColor = Fundo;
    }

    float Fator { get { return ClientSize.Width / 920f; } }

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
        Texto(g, "Netscope", 22, Color.White, 20, 20, true);
        for (int n = 0; n < Paginas.Length; n++)
        {
            int indice = n;
            RectangleF r = new RectangleF(10, 76 + n * 44, 180, 38);
            if (app.Pagina == n) Caixa(g, r, Botoes);
            Texto(g, Paginas[n], 14, app.Pagina == n ? Color.White : Apagado, 22, r.Y + 9, app.Pagina == n);
            Clicavel(r, delegate { rolagem = 0; app.Abrir(indice); });
        }
        Texto(g, "↓ " + Vel(app.Down), 14, Verde, 20, 548, true);
        Texto(g, "↑ " + Vel(app.Up), 14, Azul, 20, 574, true);

        Texto(g, Paginas[app.Pagina], 22, Color.White, 224, 20, true);
        switch (app.Pagina)
        {
            case 0: VisaoGeral(g); break;
            case 1: PaginaProgramas(g); break;
            case 2: PaginaDispositivos(g); break;
            case 3: PaginaQualidade(g); break;
            case 4: PaginaHistorico(g); break;
            case 5: PaginaTeste(g); break;
            default: PaginaDns(g); break;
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

    static void Texto(Graphics g, string s, float tam, Color cor, float x, float y, bool negrito)
    {
        s = Idioma.T(s);
        using (Font f = new Font("Segoe UI", tam, negrito ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
        using (Brush p = new SolidBrush(cor))
            g.DrawString(s, f, p, x, y);
    }

    // Texto que termina em "..." quando não cabe na largura.
    static void Cortado(Graphics g, string s, float tam, Color cor, float x, float y, float largura, bool negrito)
    {
        s = Idioma.T(s);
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
        s = Idioma.T(s);
        RectangleF r = new RectangleF(x, y, w, 34);
        Caixa(g, r, Botoes);
        using (Font f = new Font("Segoe UI", 13, FontStyle.Bold, GraphicsUnit.Pixel))
        using (StringFormat sf = new StringFormat())
        {
            sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
            g.DrawString(s, f, Brushes.White, r, sf);
        }
        Clicavel(r, acao);
    }

    static void Cartao(Graphics g, string titulo, string valor, Color cor, float x, float y, float w)
    {
        Caixa(g, new RectangleF(x, y, w, 76), Painel);
        Texto(g, titulo, 12, Apagado, x + 12, y + 10, false);
        Cortado(g, valor, 22, cor, x + 12, y + 33, w - 18, true);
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

    // Tabela com rolagem. A última linha de texto indica quantos itens há.
    void Lista(Graphics g, float y, string[] titulos, float[] larguras, List<string[]> linhas)
    {
        float x = 236;
        for (int c = 0; c < titulos.Length; c++) { Texto(g, titulos[c], 12, Apagado, x, y, true); x += larguras[c]; }
        int cabem = (int)((586 - y - 24) / 28);
        rolagem = Math.Min(rolagem, Math.Max(0, linhas.Count - cabem));
        for (int n = 0; n < cabem && n + rolagem < linhas.Count; n++)
        {
            float ly = y + 24 + n * 28;
            if (n % 2 == 0) using (Brush b = new SolidBrush(Painel)) g.FillRectangle(b, 224, ly, 672, 28);
            x = 236;
            for (int c = 0; c < titulos.Length; c++)
            {
                Cortado(g, linhas[n + rolagem][c], 13, Color.White, x, ly + 5, larguras[c] - 6, false);
                x += larguras[c];
            }
        }
        if (linhas.Count > cabem) Texto(g, "Role o mouse para ver os " + linhas.Count + " itens", 11, Apagado, 224, 594, false);
    }

    void VisaoGeral(Graphics g)
    {
        Botao(g, app.EmBytes ? "Unidade: MB/s" : "Unidade: Mbps", 756, 20, 140, delegate { app.TrocarUnidade(); });
        Botao(g, app.OverlayVisivel ? "Fechar overlay" : "Abrir overlay", 592, 20, 152, delegate { app.AlternarOverlay(); });
        Cartao(g, "Download agora", Vel(app.Down), Verde, 224, 70, 164);
        Cartao(g, "Upload agora", Vel(app.Up), Azul, 394, 70, 164);
        long[] hoje = app.Historico.Total(Historico.Hoje);
        Cartao(g, "Baixado hoje", Formato.Tamanho(hoje[0]), Color.White, 564, 70, 163);
        Cartao(g, "Enviado hoje", Formato.Tamanho(hoje[1]), Color.White, 733, 70, 163);

        double topo = Grafico(g, new RectangleF(224, 156, 672, 190), new IList<double>[] { app.GraficoDown, app.GraficoUp }, new Color[] { Verde, Azul }, 12500, 90);
        Texto(g, "Últimos 90 s  •  verde: download, azul: upload  •  topo: " + Vel(topo), 11, Apagado, 236, 164, false);

        Caixa(g, new RectangleF(224, 358, 672, 108), Painel);
        Texto(g, "SEU PROVEDOR", 11, Apagado, 240, 368, true);
        Cortado(g, app.Provedor.Nome, 22, Laranja, 240, 386, 520, true);
        Texto(g, "IP público: " + app.Provedor.IpPublico + (app.Provedor.Asn == "" ? "" : "   •   " + app.Provedor.Asn), 13, Color.White, 240, 420, false);
        Cortado(g, "Região aproximada do IP: " + app.Provedor.Local, 13, Apagado, 240, 440, 640, false);
        Botao(g, "Consultar", 786, 370, 98, delegate { app.ConsultarProvedor(); });

        Conexao c = app.Conexao;
        string nome = c.Wifi == "" ? c.Nome : c.Nome + " (" + c.Wifi + ")";
        string[][] itens = {
            new string[] { "Conexão", nome }, new string[] { "Tipo", c.Tipo },
            new string[] { "IP local", c.IpLocal }, new string[] { "Roteador", c.Roteador == "" ? "--" : c.Roteador },
            new string[] { "Velocidade do link", c.Velocidade > 0 ? Formato.Velocidade(c.Velocidade / 8.0, false) : "--" }, new string[] { "DNS", c.Dns } };
        for (int n = 0; n < itens.Length; n++)
        {
            float x = 224 + (n % 2) * 340, y = 484 + (n / 2) * 38;
            Texto(g, itens[n][0], 11, Apagado, x, y, false);
            Cortado(g, itens[n][1], 13, Color.White, x, y + 15, 320, true);
        }
    }

    void PaginaProgramas(Graphics g)
    {
        if (app.Admin)
            Texto(g, "Mede conexões TCP. Tráfego UDP/QUIC (parte dos vídeos, jogos e chamadas) não entra aqui.", 12, Apagado, 224, 62, false);
        else
        {
            Texto(g, "Para medir o consumo de cada programa, o Windows exige administrador.", 12, Laranja, 224, 62, false);
            Botao(g, "Reabrir como administrador", 676, 20, 220, delegate { app.ReabrirAdmin(); });
        }
        List<string[]> l = new List<string[]>();
        foreach (Programa p in app.ListaProgramas)
            l.Add(new string[] { p.Nome, p.Conexoes.ToString(),
                app.Admin ? Vel(p.Down) : "--", app.Admin ? Vel(p.Up) : "--",
                app.Admin ? Formato.Tamanho(p.TotalDown + p.TotalUp) : "--" });
        Lista(g, 96, new string[] { "Programa", "Conexões", "Download", "Upload", "Total medido" }, new float[] { 240, 84, 116, 116, 110 }, l);
    }

    void PaginaDispositivos(Graphics g)
    {
        Botao(g, app.Procurando ? "Procurando..." : "Procurar aparelhos", 726, 20, 170, delegate { app.ProcurarAparelhos(); });
        Botao(g, "Limpar histórico", 572, 20, 144, delegate { app.LimparHistoricoDispositivos(); });
        Texto(g, "Mostra aparelhos que responderam. A busca cobre no máximo 254 endereços; aparelhos em repouso ou em rede de convidados podem não aparecer.", 12, Apagado, 224, 62, false);
        List<string[]> l = new List<string[]>();
        foreach (Aparelho a in app.ListaAparelhos)
            l.Add(new string[] { a.Ip, a.Nome == "" ? "(sem nome)" : a.Nome, a.Mac, a.Nota, a.PrimeiraObservacao + (a.UltimaObservacao == "" ? "" : " → " + a.UltimaObservacao) });
        // Logical topology view: links describe network roles only, not physical wiring.
        foreach (Aparelho a in app.ListaAparelhos.Take(5))
        {
            using (Pen p = new Pen(Apagado, 1)) g.DrawLine(p, 260, 150, 330 + (l.IndexOf(l.FirstOrDefault(x => x[0] == a.Ip)) % 5) * 105, 208);
        }
        Caixa(g, new RectangleF(226, 104, 130, 42), Botoes); Texto(g, "Este PC", 13, Color.White, 262, 116, true);
        Caixa(g, new RectangleF(390, 104, 130, 42), Verde); Texto(g, "Roteador", 13, Color.Black, 422, 116, true);
        Texto(g, "Mapa lógico (não representa cabos ou topologia física)", 11, Apagado, 536, 116, false);
        Lista(g, 174, new string[] { "IP", "Nome", "Endereço MAC", "Estado", "Primeira / última observação" }, new float[] { 90, 150, 120, 110, 210 }, l);
    }

    void PaginaQualidade(Graphics g)
    {
        Serie s = app.Qualidade.Internet, r = app.Qualidade.Local;
        Cartao(g, "Ping (1.1.1.1)", Formato.Ms(s.Atual), Verde, 224, 70, 164);
        Cartao(g, "Média", Formato.Ms(s.Media), Color.White, 394, 70, 164);
        Cartao(g, "Jitter", Formato.Ms(s.Jitter), Color.White, 564, 70, 163);
        Cartao(g, "Perda", s.Perda < 0 ? "--" : s.Perda.ToString("0") + "%", s.Perda > 2 ? Vermelho : Color.White, 733, 70, 163);
        double topo = Grafico(g, new RectangleF(224, 156, 672, 170), new IList<double>[] { s.Valores, r.Valores }, new Color[] { Verde, Laranja }, 50, 60);
        Texto(g, "Últimas 60 medidas  •  verde: internet, laranja: roteador, vermelho: sem resposta  •  topo: " + topo.ToString("0") + " ms", 11, Apagado, 236, 164, false);
        Texto(g, "Roteador: " + Formato.Ms(r.Atual) + "   •   perda até o roteador: " + (r.Perda < 0 ? "--" : r.Perda.ToString("0") + "%") + (r.JaRespondeu ? "" : "   (pode estar bloqueando ping)"), 13, Color.White, 224, 336, false);
        List<string[]> l = new List<string[]>();
        for (int n = app.Qualidade.Quedas.Count - 1; n >= 0; n--)
        {
            Queda q = app.Qualidade.Quedas[n];
            string duracao = q.Fim.HasValue ? Duracao(q.Fim.Value - q.Inicio) : "sem retorno registrado";
            l.Add(new string[] { q.Inicio.ToString("dd/MM HH:mm:ss"), duracao, q.Origem });
        }
        if (l.Count == 0) Texto(g, "Nenhuma queda registrada.", 13, Apagado, 224, 400, false);
        else Lista(g, 366, new string[] { "Queda começou", "Duração", "Provável origem" }, new float[] { 140, 160, 360 }, l);
    }

    static string Duracao(TimeSpan t)
    {
        if (t.TotalMinutes < 1) return t.TotalSeconds.ToString("0") + " s";
        return (int)t.TotalMinutes + " min " + t.Seconds + " s";
    }

    void PaginaHistorico(Graphics g)
    {
        long[] hoje = app.Historico.Total(Historico.Hoje);
        long[] mes = app.Historico.Total(Historico.Hoje.Substring(0, 7));
        Cartao(g, "Hoje (download + upload)", Formato.Tamanho(hoje[0] + hoje[1]), Verde, 224, 70, 333);
        Cartao(g, "Este mês (download + upload)", Formato.Tamanho(mes[0] + mes[1]), Azul, 563, 70, 333);
        Texto(g, "Conta apenas enquanto o Netscope está aberto (minimizado também vale) e inclui o tráfego na rede local.", 12, Apagado, 224, 158, false);
        List<string[]> l = new List<string[]>();
        foreach (KeyValuePair<string, long[]> d in app.Historico.Dias)
            l.Insert(0, new string[] { d.Key.Substring(8, 2) + "/" + d.Key.Substring(5, 2) + "/" + d.Key.Substring(0, 4),
                Formato.Tamanho(d.Value[0]), Formato.Tamanho(d.Value[1]), Formato.Tamanho(d.Value[0] + d.Value[1]) });
        Lista(g, 190, new string[] { "Dia", "Download", "Upload", "Total" }, new float[] { 180, 164, 164, 150 }, l);
        Botao(g, "Exportar CSV", 756, 20, 140, delegate { app.ExportarHistorico(); });
    }

    void PaginaDns(Graphics g)
    {
        Texto(g, "Consulta example.com três vezes; mostra mediana. Sistemas consultados não alteram o DNS configurado.", 12, Apagado, 224, 62, false);
        Botao(g, "Exportar diagnóstico", 464, 20, 202, delegate { app.ExportarDiagnostico(); });
        Botao(g, app.MedindoDns ? "Medindo..." : "Comparar resolvedores", 682, 20, 214, delegate { app.MedirDns(); });
        List<string[]> l = new List<string[]>();
        foreach (ResultadoDns r in app.ResultadosDns)
            l.Add(new string[] { r.Provedor, r.Mediana < 0 ? (r.Erro == "" ? "Falha/timeout" : r.Erro) : r.Mediana.ToString("0.0") + " ms", r.Amostras + "/3", r.Endereco ?? "--" });
        Lista(g, 112, new string[] { "Resolvedor", "Mediana", "Amostras", "Resposta" }, new float[] { 150, 130, 110, 230 }, l);
        Texto(g, "Cloudflare e Google são consultados por HTTPS (DoH). Latência varia por cache e rota; uma medição não indica o melhor DNS.", 11, Apagado, 224, 570, false);
    }

    void PaginaTeste(Graphics g)
    {
        TesteVelocidade t = app.Teste;
        Cartao(g, "Download", t.Down < 0 ? "--" : Formato.Velocidade(t.Down, false), Verde, 224, 70, 220);
        Cartao(g, "Upload", t.Up < 0 ? "--" : Formato.Velocidade(t.Up, false), Azul, 450, 70, 220);
        Cartao(g, "Tempo de resposta HTTP", Formato.Ms(t.Latencia), Color.White, 676, 70, 220);
        if (t.Rodando)
        {
            Botao(g, "Cancelar", 224, 162, 160, delegate { t.Cancelar(); });
            Texto(g, t.Fase + "  agora: ↓ " + Vel(app.Down) + "  ↑ " + Vel(app.Up), 14, Laranja, 400, 170, false);
        }
        else
        {
            Botao(g, "Iniciar teste", 224, 162, 160, delegate { app.IniciarTeste(); });
            if (t.Erro != "") Cortado(g, t.Erro, 13, Vermelho, 400, 170, 496, false);
        }
        Texto(g, "Usa os servidores da Cloudflare por cerca de 20 s. Em conexões rápidas pode gastar centenas de MB ou mais.", 12, Apagado, 224, 208, false);
        List<string[]> l = new List<string[]>();
        for (int n = app.Testes.Count - 1; n >= 0; n--) l.Add(app.Testes[n].Split(';'));
        Lista(g, 240, new string[] { "Quando", "Download", "Upload", "Resposta" }, new float[] { 200, 170, 170, 120 }, l);
    }
}
