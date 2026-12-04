using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

partial class Tela
{
    static void Centro(Graphics g, string s, float tam, Color cor, float cx, float y, float largura)
    {
        using (Font f = new Font("Segoe UI", tam, FontStyle.Regular, GraphicsUnit.Pixel))
        using (Brush p = new SolidBrush(cor))
        using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
        {
            sf.Alignment = StringAlignment.Center; sf.Trimming = StringTrimming.EllipsisCharacter;
            g.DrawString(s, f, p, new RectangleF(cx - largura / 2, y, largura, tam * 1.6f), sf);
        }
    }

    // ---------- Mapa de rede ----------
    void No(Graphics g, PointF c, float raio, Color cor, string rotulo, string sub, Action clicar)
    {
        using (Brush b = new SolidBrush(cor)) g.FillEllipse(b, c.X - raio, c.Y - raio, raio * 2, raio * 2);
        Centro(g, rotulo, 11, Color.White, c.X, c.Y + raio + 3, 96);
        if (sub != "") Centro(g, sub, 10, Apagado, c.X, c.Y + raio + 17, 96);
        if (clicar != null) Clicavel(new RectangleF(c.X - raio, c.Y - raio, raio * 2, raio * 2), clicar);
    }

    void PaginaMapa(Graphics g)
    {
        Botao(g, app.Procurando ? "Procurando..." : "Procurar aparelhos", 726, 20, 170, delegate { app.ProcurarAparelhos(); });
        Texto(g, "Mapa lógico (não representa cabos ou topologia física)", 12, Apagado, 224, 62, false);
        List<Aparelho> lista = app.ListaAparelhos;
        if (lista.Count == 0)
        {
            Texto(g, "Use \"Procurar aparelhos\" para montar o mapa.", 14, Apagado, 224, 120, false);
            return;
        }
        Aparelho roteador = null;
        List<Aparelho> outros = new List<Aparelho>();
        foreach (Aparelho a in lista) { if (a.Roteador && roteador == null) roteador = a; else outros.Add(a); }
        PointF centro = new PointF(560, 345), internet = new PointF(560, 120);
        int mostrados = Math.Min(outros.Count, 40);
        int anel1 = Math.Min(mostrados, 14), anel2 = mostrados - anel1;
        PointF[] posicoes = new PointF[mostrados];
        for (int i = 0; i < anel1; i++)
        {
            double t = -Math.PI / 2 + (i + 0.5) * 2 * Math.PI / anel1;
            posicoes[i] = new PointF((float)(centro.X + 220 * Math.Cos(t)), (float)(centro.Y + 140 * Math.Sin(t)));
        }
        for (int i = 0; i < anel2; i++)
        {
            double t = -Math.PI / 2 + (i + 0.5) * 2 * Math.PI / anel2;
            posicoes[anel1 + i] = new PointF((float)(centro.X + 300 * Math.Cos(t)), (float)(centro.Y + 190 * Math.Sin(t)));
        }
        using (Pen linha = new Pen(Color.FromArgb(70, 255, 255, 255), 1.5f))
        {
            g.DrawLine(linha, internet, centro);
            foreach (PointF p in posicoes) g.DrawLine(linha, centro, p);
        }
        No(g, internet, 22, Laranja, T("Internet"), app.Provedor.Nome == "Consultando..." ? "" : T(app.Provedor.Nome), null);
        string ipRoteador = roteador != null ? roteador.Ip : app.Conexao.Roteador;
        No(g, centro, 24, Botoes, T("Roteador"), ipRoteador,
            roteador == null ? null : (Action)delegate { app.RenomearAparelho(roteador); });
        for (int i = 0; i < mostrados; i++)
        {
            Aparelho a = outros[i];
            Color cor = a.Eu ? Verde : (a.Online ? Azul : Color.FromArgb(90, 95, 115));
            string rotulo = a.Eu ? T("Este computador") : a.Rotulo;
            Aparelho alvo = a;
            No(g, posicoes[i], 15, cor, rotulo, a.Novo ? T("Novo") : (a.Online ? a.Ip : T("offline")), delegate { app.RenomearAparelho(alvo); });
            if (a.Novo) using (Pen anelNovo = new Pen(Laranja, 2)) g.DrawEllipse(anelNovo, posicoes[i].X - 18, posicoes[i].Y - 18, 36, 36);
        }
        if (outros.Count > mostrados) Cortado(g, "+" + (outros.Count - mostrados), 13, Apagado, 224, 580, 100, true);
    }

    // ---------- Roteador ----------
    static string Periodo(long s)
    {
        if (s >= 86400) return (s / 86400) + " d " + (s % 86400 / 3600) + " h";
        return (s / 3600) + " h " + (s % 3600 / 60) + " min";
    }

    string SituacaoIp(Roteador r)
    {
        System.Net.IPAddress ip;
        if (!System.Net.IPAddress.TryParse(r.IpWan, out ip) || r.IpWan == "0.0.0.0") return "";
        if (!Conexoes.EhPublico(ip)) return T("O IP de saída é privado: há outro roteador antes deste ou o provedor usa CGNAT.");
        if (app.Provedor.IpPublico == "--") return "";
        if (app.Provedor.IpPublico == r.IpWan) return T("O IP de saída é igual ao IP público visto na internet.");
        return T("O IP de saída difere do IP público (pode ser VPN, CGNAT ou saída por IPv6).");
    }

    void PaginaRoteador(Graphics g)
    {
        Roteador r = app.Roteador;
        Botao(g, app.LendoRoteador ? "Consultando..." : "Atualizar", 556, 20, 130, delegate { app.ConsultarRoteador(); });
        Botao(g, "Abrir painel do roteador", 696, 20, 200, delegate { app.AbrirPainelRoteador(); });
        string estado = r.Estado == "Connected" ? T("Conectado") : r.Estado == "" ? "--" : r.Estado;
        Cartao(g, "Internet no roteador", estado, r.Estado == "Connected" ? Verde : Color.White, 224, 70, 220);
        Cartao(g, "Conexão ativa há", r.Ligado < 0 ? "--" : Periodo(r.Ligado), Color.White, 450, 70, 220);
        Cartao(g, "IP na saída (WAN)", r.IpWan == "" ? "--" : r.IpWan, Azul, 676, 70, 220);

        string modelo = r.Modelo != "" ? r.Modelo : (r.TituloWeb != "" ? T("Página: ") + r.TituloWeb : T("Não identificado"));
        Cortado(g, T("Endereço: ") + (app.Conexao.Roteador == "" ? "--" : app.Conexao.Roteador), 13, Color.White, 224, 160, 672, true);
        Cortado(g, T("Modelo informado: ") + modelo, 13, Color.White, 224, 182, 672, false);
        Cortado(g, SituacaoIp(r), 12, Laranja, 224, 206, 672, false);

        if (app.LendoRoteador) { Texto(g, "Consultando o roteador...", 13, Apagado, 224, 250, false); return; }
        if (!r.Upnp)
        {
            Texto(g, "O roteador não respondeu por UPnP (desligado ou sem suporte).", 13, Apagado, 224, 250, false);
            Texto(g, "Use o botão \"Abrir painel do roteador\" para gerenciar. A senha é digitada direto no painel.", 13, Apagado, 224, 272, false);
            return;
        }
        Texto(g, "Portas abertas por UPnP (clique em uma para remover)", 13, Color.White, 224, 238, true);
        if (r.Portas.Count == 0) { Texto(g, "O roteador não informou nenhuma porta aberta por UPnP.", 13, Apagado, 224, 270, false); return; }
        List<string[]> l = new List<string[]>();
        foreach (Porta p in r.Portas)
            l.Add(new string[] { p.Externa + " " + p.Protocolo, p.Destino + ":" + p.Interna, p.Descricao, p.Ativa ? T("Ativa") : T("Inativa") });
        Lista(g, 266, new string[] { "Porta externa", "Vai para", "Descrição", "Estado" }, new float[] { 120, 190, 270, 92 }, l,
            delegate(int n) { if (n < r.Portas.Count) app.RemoverPorta(r.Portas[n]); });
    }

    // ---------- Qualidade ----------
    void PaginaQualidade(Graphics g)
    {
        Serie s = app.Qualidade.Internet, r = app.Qualidade.Local;
        Botao(g, "Exportar diagnóstico", 686, 20, 210, delegate { app.ExportarDiagnostico(); });
        Cartao(g, "Ping (1.1.1.1)", Formato.Ms(s.Atual), Verde, 224, 70, 164);
        Cartao(g, "Média", Formato.Ms(s.Media), Color.White, 394, 70, 164);
        Cartao(g, "Jitter", Formato.Ms(s.Jitter), Color.White, 564, 70, 163);
        Cartao(g, "Perda", s.Perda < 0 ? "--" : s.Perda.ToString("0") + "%", s.Perda > 2 ? Vermelho : Color.White, 733, 70, 163);
        double topo = Grafico(g, new RectangleF(224, 156, 672, 170), new IList<double>[] { s.Valores, r.Valores }, new Color[] { Verde, Laranja }, 50, 60);
        Cortado(g, T("Últimas 60 medidas  •  verde: internet, laranja: roteador, vermelho: sem resposta  •  topo: ") + topo.ToString("0") + " ms", 11, Apagado, 236, 164, 650, false);
        Cortado(g, T("Roteador: ") + Formato.Ms(r.Atual) + T("   •   perda até o roteador: ") + (r.Perda < 0 ? "--" : r.Perda.ToString("0") + "%") + (r.JaRespondeu ? "" : T("   (pode estar bloqueando ping)")), 13, Color.White, 224, 336, 672, false);
        List<string[]> l = new List<string[]>();
        for (int n = app.Qualidade.Quedas.Count - 1; n >= 0; n--)
        {
            Queda q = app.Qualidade.Quedas[n];
            string duracao = q.Fim.HasValue ? Formato.Duracao(q.Fim.Value - q.Inicio) : T("sem retorno registrado");
            l.Add(new string[] { q.Inicio.ToString("dd/MM HH:mm:ss"), duracao, T(q.Origem) });
        }
        if (l.Count == 0) Texto(g, "Nenhuma queda registrada.", 13, Apagado, 224, 400, false);
        else Lista(g, 366, new string[] { "Queda começou", "Duração", "Provável origem" }, new float[] { 140, 160, 372 }, l);
    }

    // ---------- DNS ----------
    void PaginaDns(Graphics g)
    {
        Botao(g, app.MedindoDns ? "Medindo..." : "Comparar resolvedores", 656, 20, 240, delegate { app.MedirDns(); });
        Texto(g, "Consulta example.com três vezes em cada resolvedor e mostra a mediana.", 12, Apagado, 224, 62, false);
        Texto(g, "Cache e conexão HTTPS já aberta afetam as amostras. Nenhuma configuração DNS é alterada.", 12, Apagado, 224, 82, false);
        List<string[]> l = new List<string[]>();
        ResultadoDns melhor = null;
        foreach (ResultadoDns r in app.ResultadosDns)
        {
            l.Add(new string[] { T(r.Nome), Formato.Ms(r.Primeira), Formato.Ms(r.Mediana), r.Amostras + "/" + AnalisadorDns.Tentativas,
                r.Endereco == "" ? "--" : r.Endereco, r.Erro == "" ? "" : T(r.Erro) });
            if (r.Mediana >= 0 && (melhor == null || r.Mediana < melhor.Mediana)) melhor = r;
        }
        Lista(g, 120, new string[] { "Resolvedor", "1ª consulta", "Mediana", "Respostas", "Endereço", "Erro" }, new float[] { 120, 100, 100, 90, 120, 142 }, l);
        if (app.ResultadosDns.Count == 0) Texto(g, "Clique em \"Comparar resolvedores\" para medir.", 13, Apagado, 224, 160, false);
        else if (melhor != null) Cortado(g, T("Mais rápido: ") + T(melhor.Nome) + " (" + Formato.Ms(melhor.Mediana) + ")", 14, Verde, 224, 270, 672, true);
    }

    // ---------- Ferramentas ----------
    void PaginaFerramentas(Graphics g)
    {
        Abas(g, new string[] { "Traceroute", "Teste de porta", "Monitor de sites" }, abaFerramentas, 224, 62, 160, delegate(int n) { abaFerramentas = n; rolagem = 0; });
        if (abaFerramentas == 0) AbaTraceroute(g);
        else if (abaFerramentas == 1) AbaPorta(g);
        else AbaSites(g);
    }

    void AbaTraceroute(Graphics g)
    {
        Rota rota = app.Rota;
        Botao(g, "Novo destino…", 224, 104, 170, delegate { app.NovoTraceroute(); });
        if (rota.Rodando) Botao(g, "Cancelar", 404, 104, 120, delegate { rota.Cancelar(); });
        if (rota.Destino != "") Cortado(g, T("Destino: ") + rota.Destino + (rota.Chegou ? "   ✓" : "") + (rota.Rodando ? "   ..." : ""), 13, Color.White, 540, 112, 356, true);
        if (rota.Erro != "") Cortado(g, T(rota.Erro), 13, Vermelho, 224, 150, 672, false);
        List<string[]> l = new List<string[]>();
        foreach (Salto s in rota.Copia())
            l.Add(new string[] { s.N.ToString(), s.Ip, s.Nome, s.Latencia < 0 ? "*" : Formato.Ms(s.Latencia) });
        if (l.Count == 0 && rota.Destino == "") Texto(g, "Mostra o caminho dos pacotes até um site, salto a salto.", 13, Apagado, 224, 154, false);
        else Lista(g, 150, new string[] { "Salto", "IP", "Nome", "Latência" }, new float[] { 60, 150, 300, 162 }, l);
    }

    void AbaPorta(Graphics g)
    {
        Botao(g, app.TestandoPorta ? "Testando..." : "Testar porta…", 224, 104, 170, delegate { app.NovoTestePorta(); });
        Texto(g, "Testa se uma porta TCP aceita conexão. Exemplo: example.com:443", 12, Apagado, 410, 113, false);
        List<string[]> l = new List<string[]>();
        for (int n = app.ResultadosPorta.Count - 1; n >= 0; n--)
        {
            ResultadoPorta r = app.ResultadosPorta[n];
            l.Add(new string[] { r.Quando, r.Alvo, T(r.Resultado), Formato.Ms(r.Ms) });
        }
        Lista(g, 150, new string[] { "Hora", "Alvo", "Resultado", "Tempo" }, new float[] { 100, 230, 240, 102 }, l);
    }

    void AbaSites(Graphics g)
    {
        Botao(g, "Adicionar…", 224, 104, 150, delegate { app.AdicionarSite(); });
        Texto(g, "Clique numa linha para remover. Endereços sem http usam ping e, se falhar, as portas 443 e 80.", 12, Apagado, 390, 113, false);
        List<string[]> l = new List<string[]>();
        foreach (SiteMonitorado s in app.Monitor.Sites)
            l.Add(new string[] { s.Alvo, T(s.Estado), Formato.Ms(s.Latencia), s.Disponibilidade < 0 ? "--" : s.Disponibilidade.ToString("0.0") + "%", s.Desde.ToString("dd/MM HH:mm") });
        if (l.Count == 0) Texto(g, "Nenhum site monitorado. Adicione um endereço para ser avisado quando ele sair do ar.", 13, Apagado, 224, 154, false);
        else Lista(g, 150, new string[] { "Alvo", "Estado", "Latência", "Disponibilidade", "Desde" }, new float[] { 250, 100, 90, 120, 112 }, l,
            delegate(int n) { app.RemoverSite(n); });
    }

    // ---------- Wi-Fi ----------
    void PaginaWifi(Graphics g)
    {
        Botao(g, app.EscaneandoWifi ? "Escaneando..." : "Escanear", 726, 20, 170, delegate { app.EscanearWifi(); });
        WifiInfo w = app.WifiAtual;
        if (w == null)
        {
            Texto(g, app.WifiTentou ? "Nenhum Wi-Fi ativo foi encontrado neste computador." : "Escaneando...", 14, Apagado, 224, 70, false);
            Texto(g, "Se você usa Wi-Fi, o Windows pode exigir a permissão de localização para mostrar redes (Configurações > Privacidade > Localização).", 12, Apagado, 224, 96, false);
        }
        else
        {
            string dbm = w.Sinal >= 0 ? " (" + (w.Sinal / 2 - 100) + " dBm)" : "";
            Cartao(g, "Sinal", w.Sinal < 0 ? "--" : w.Sinal + "%" + dbm, w.Sinal >= 60 ? Verde : (w.Sinal >= 35 ? Laranja : Vermelho), 224, 70, 220);
            Cartao(g, "Canal", w.Canal <= 0 ? "--" : w.Canal.ToString(), Color.White, 450, 70, 110);
            Cartao(g, "Banda", T(WifiLeitor.Banda(w.Canal)), Color.White, 566, 70, 130);
            Cartao(g, "Velocidade do link", w.Tx < 0 ? "--" : w.Tx.ToString("0") + " Mbps", Azul, 702, 70, 194);
            Cortado(g, T("Rede: ") + (w.Ssid == "" ? T("(oculta ou sem permissão)") : w.Ssid) + "   •   " + w.Radio + "   •   " + w.Seguranca, 13, Color.White, 224, 154, 672, true);
        }
        // Redes por canal, 2,4 GHz
        Caixa(g, new RectangleF(224, 182, 672, 134), Painel);
        Texto(g, "Redes por canal (2,4 GHz)", 12, Apagado, 236, 188, true);
        int[] contagem = new int[15], maximo = new int[15];
        int fora = 0;
        foreach (RedeVizinha n in app.Vizinhas)
        {
            if (n.Canal >= 1 && n.Canal <= 14) { contagem[n.Canal]++; maximo[n.Canal] = Math.Max(maximo[n.Canal], Math.Max(0, n.Sinal)); }
            else if (n.Canal > 14) fora++;
        }
        for (int c = 1; c <= 13; c++)
        {
            float x = 244 + (c - 1) * 49, altura = maximo[c] * 0.7f;
            bool meu = w != null && w.Canal == c;
            using (Brush b = new SolidBrush(meu ? Verde : Azul)) g.FillRectangle(b, x, 290 - altura, 30, altura);
            Centro(g, c.ToString(), 11, Color.White, x + 15, 294, 30);
            if (contagem[c] > 0) Centro(g, contagem[c].ToString(), 11, Apagado, x + 15, 286 - altura - 14, 30);
        }
        double[] carga;
        int melhor = WifiLeitor.MelhorCanal24(app.Vizinhas, out carga);
        if (app.Vizinhas.Count > 0)
            Cortado(g, T("Canal menos congestionado em 2,4 GHz: ") + melhor + "   •   " + T("redes em 5/6 GHz: ") + fora, 13, Verde, 224, 324, 672, true);
        List<string[]> l = new List<string[]>();
        List<RedeVizinha> ordenadas = new List<RedeVizinha>(app.Vizinhas);
        ordenadas.Sort(delegate(RedeVizinha a, RedeVizinha b) { return b.Sinal.CompareTo(a.Sinal); });
        foreach (RedeVizinha n in ordenadas)
            l.Add(new string[] { n.Ssid == "" ? T("(oculta)") : n.Ssid, n.Sinal < 0 ? "--" : n.Sinal + "%", n.Canal <= 0 ? "--" : n.Canal.ToString(), T(WifiLeitor.Banda(n.Canal)), n.Radio });
        if (l.Count == 0 && app.WifiTentou) Texto(g, "Nenhuma rede vizinha encontrada.", 13, Apagado, 224, 360, false);
        else Lista(g, 350, new string[] { "Rede", "Sinal", "Canal", "Banda", "Rádio" }, new float[] { 250, 90, 80, 120, 132 }, l);
    }
}
