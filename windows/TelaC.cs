using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

partial class Tela
{
    // ---------- Adaptador e otimização ----------
    void PaginaAdaptador(Graphics g)
    {
        string escolhido = Config.Obter("adaptador", "auto");
        Botao(g, "Automático", 746, 20, 150, delegate { app.EscolherAdaptador("auto"); });
        List<string[]> l = new List<string[]>();
        InfoAdaptador monitorado = null;
        foreach (InfoAdaptador a in app.Adaptadores)
        {
            bool usado = a.Id == app.Conexao.Id;
            if (usado) monitorado = a;
            string link = a.Velocidade > 0 && a.Velocidade < 100000000000L ? Formato.Velocidade(a.Velocidade / 8.0, false) : "--";
            l.Add(new string[] { (usado ? "★ " : "") + a.Nome, T(a.Tipo), a.Fabricante == "" ? (Oui.Privado(a.Mac) ? T("MAC privado (celular)") : "--") : a.Fabricante, a.Ip, link, a.Dhcp ? "DHCP" : T("fixo") });
        }
        Cortado(g, (escolhido == "auto" ? T("Monitorando o adaptador automático (★). ") : T("Monitorando o adaptador escolhido (★). ")) + T("Clique numa linha para escolher outro."), 12, Apagado, 224, 62, 672, false);
        Lista(g, 92, new string[] { "Adaptador", "Tipo", "Fabricante", "IP", "Link", "Endereço" }, new float[] { 150, 100, 150, 112, 90, 70 }, l,
            delegate(int n) { if (n < app.Adaptadores.Count) app.EscolherAdaptador(app.Adaptadores[n].Id); }, null, 232);
        if (monitorado != null)
        {
            Cortado(g, T("Descrição: ") + monitorado.Descricao, 12, Color.White, 224, 240, 672, false);
            Cortado(g, T("MAC: ") + monitorado.Mac + (monitorado.Fabricante == "" ? "" : " (" + monitorado.Fabricante + ")"), 12, Color.White, 224, 258, 340, false);
            Cortado(g, T("Gateway: ") + monitorado.Gateway + "   •   " + T("Máscara: ") + monitorado.Mascara, 12, Color.White, 570, 258, 326, false);
            Cortado(g, T("DNS: ") + monitorado.Dns + "   •   MTU: " + monitorado.Mtu, 12, Color.White, 224, 276, 672, false);
        }

        Texto(g, "Otimizar rede", 15, Color.White, 224, 304, true);
        Texto(g, "Não existe botão que aumente a velocidade contratada; isto limpa caches e ajuda a achar problemas.", 12, Apagado, 224, 326, false);
        Botao(g, app.Otimizando ? "Trabalhando..." : "Otimizar agora", 224, 352, 170, delegate { app.OtimizarAgora(); });
        Botao(g, "Renovar IP", 402, 352, 130, delegate { app.RenovarIp(); });
        Botao(g, "Reparar rede", 540, 352, 150, delegate { app.RepararRede(); });
        Botao(g, "Configurações de rede", 698, 352, 198, delegate { app.AbrirConfiguracoesRede(); });
        float y = 398;
        if (!app.Admin)
        {
            Texto(g, "Limpar ARP, renovar IP e reparar exigem administrador.", 12, Laranja, 224, y, false);
            Botao(g, "Reabrir como administrador", 224, y + 22, 260, delegate { app.ReabrirAdmin(); });
            y += 66;
        }
        int n2 = 0;
        foreach (string linha in app.LinhasOtimizar)
        {
            if (n2++ >= 8 || y > 580) break;
            Cortado(g, linha, 13, linha.StartsWith("✗") ? Vermelho : (linha.StartsWith("✓") ? Verde : Color.White), 224, y, 672, false);
            y += 22;
        }
    }

    // ---------- Histórico ----------
    void PaginaHistorico(Graphics g)
    {
        Botao(g, "Exportar CSV/HTML", 686, 20, 210, delegate { app.ExportarHistorico(); });
        long[] hoje = app.Historico.Total(Historico.Hoje);
        long[] mes = app.Historico.Total(Historico.Hoje.Substring(0, 7));
        Cartao(g, "Hoje (download + upload)", Formato.Tamanho(hoje[0] + hoje[1]), Verde, 224, 70, 333);
        Cartao(g, "Este mês (download + upload)", Formato.Tamanho(mes[0] + mes[1]), Azul, 563, 70, 333);

        List<string> datas = new List<string>();
        List<long[]> dias = app.Historico.Ultimos(30, datas);
        long maior = 1;
        foreach (long[] d in dias) maior = Math.Max(maior, d[0] + d[1]);
        RectangleF area = new RectangleF(224, 156, 672, 150);
        Caixa(g, area, Painel);
        Cortado(g, T("Últimos 30 dias  •  verde: download, azul: upload  •  topo: ") + Formato.Tamanho(maior), 11, Apagado, 236, 162, 650, false);
        float larg = (area.Width - 24) / 30f;
        for (int i = 0; i < 30; i++)
        {
            float x = area.X + 12 + i * larg;
            float hDown = (float)(dias[i][0] * 100.0 / maior), hUp = (float)(dias[i][1] * 100.0 / maior);
            using (Brush b = new SolidBrush(Verde)) g.FillRectangle(b, x + 2, area.Bottom - 12 - hDown, larg - 4, hDown);
            using (Brush b = new SolidBrush(Azul)) g.FillRectangle(b, x + 2, area.Bottom - 12 - hDown - hUp, larg - 4, hUp);
        }
        Cortado(g, datas[0].Substring(5), 10, Apagado, area.X + 10, area.Bottom - 12, 60, false);
        Cortado(g, datas[29].Substring(5), 10, Apagado, area.Right - 46, area.Bottom - 12, 60, false);

        Cortado(g, T("Conta apenas enquanto o Netscope está aberto e inclui o tráfego na rede local."), 12, Apagado, 224, 314, 672, false);
        List<string[]> l = new List<string[]>();
        foreach (KeyValuePair<string, long[]> d in app.Historico.Dias)
            l.Insert(0, new string[] { d.Key.Substring(8, 2) + "/" + d.Key.Substring(5, 2) + "/" + d.Key.Substring(0, 4),
                Formato.Tamanho(d.Value[0]), Formato.Tamanho(d.Value[1]), Formato.Tamanho(d.Value[0] + d.Value[1]) });
        Lista(g, 338, new string[] { "Dia", "Download", "Upload", "Total" }, new float[] { 180, 164, 164, 164 }, l);
    }

    // ---------- Teste de velocidade ----------
    void PaginaTeste(Graphics g)
    {
        TesteVelocidade t = app.Teste;
        Cartao(g, "Download", t.Down < 0 ? "--" : Formato.Velocidade(t.Down, false), Verde, 224, 70, 220);
        Cartao(g, "Upload", t.Up < 0 ? "--" : Formato.Velocidade(t.Up, false), Azul, 450, 70, 220);
        Cartao(g, "Tempo de resposta HTTP", Formato.Ms(t.Latencia), Color.White, 676, 70, 220);
        if (t.Rodando)
        {
            Botao(g, "Cancelar", 224, 162, 160, delegate { t.Cancelar(); });
            Cortado(g, T(t.Fase) + "  " + T("agora: ") + "↓ " + Vel(app.Down) + "  ↑ " + Vel(app.Up), 14, Laranja, 400, 170, 496, false);
        }
        else
        {
            Botao(g, "Iniciar teste", 224, 162, 160, delegate { app.IniciarTeste(); });
            if (t.Erro != "") Cortado(g, T(t.Erro) + " " + t.Detalhe, 13, Vermelho, 400, 170, 496, false);
        }
        Texto(g, "Usa os servidores da Cloudflare por cerca de 20 s. Em conexões rápidas pode gastar centenas de MB ou mais.", 12, Apagado, 224, 208, false);
        List<string[]> l = new List<string[]>();
        for (int n = app.Testes.Count - 1; n >= 0; n--) l.Add(app.Testes[n].Split(';'));
        Lista(g, 240, new string[] { "Quando", "Download", "Upload", "Resposta" }, new float[] { 200, 170, 170, 132 }, l);
    }

    // ---------- Ajustes ----------
    void Linha(Graphics g, int n, string rotulo, string botao, Action acao)
    {
        float y = 64 + n * 44;
        if (n % 2 == 0) using (Brush b = new SolidBrush(Painel)) g.FillRectangle(b, 224, y - 4, 672, 42);
        Texto(g, rotulo, 14, Color.White, 236, y + 7, false);
        Botao(g, botao, 676, y, 210, acao);
    }

    void PaginaAjustes(Graphics g)
    {
        string aviso = Config.Obter("aviso_dispositivo", "");
        Linha(g, 0, "Idioma / Language", Idioma.Ingles ? "English" : "Português (Brasil)", delegate { app.TrocarIdioma(); });
        Linha(g, 1, "Unidade de velocidade", app.EmBytes ? "MB/s" : "Mbps", delegate { app.TrocarUnidade(); });
        Linha(g, 2, "Avisos de queda de internet", Config.Bool("aviso_queda", true) ? "Sim" : "Não", delegate { app.TrocarAvisoQueda(); });
        Linha(g, 3, "Avisos de aparelho novo", aviso == "sim" ? "Sim" : (aviso == "nao" ? "Não" : "Perguntar"), delegate { app.TrocarAvisoDispositivo(); });
        Linha(g, 4, "Identificar origem das conexões", app.Identificar ? "Sim" : "Não", delegate { app.TrocarIdentificar(); });
        Linha(g, 5, "Iniciar com o sistema", app.IniciaComSistema() ? "Sim" : "Não", delegate { app.TrocarInicio(); });
        Linha(g, 6, "Mostrar overlay", app.OverlayVisivel ? "Sim" : "Não", delegate { app.AlternarOverlay(); });
        float y7 = 64 + 7 * 44;
        Texto(g, "Opacidade do overlay", 14, Color.White, 236, y7 + 7, false);
        Botao(g, "−", 676, y7, 50, delegate { app.MudarOpacidade(-10); });
        Centro(g, Config.Inteiro("overlay_opacidade", 85, 30, 100) + "%", 14, Color.White, 781, y7 + 8, 60);
        Botao(g, "+", 836, y7, 50, delegate { app.MudarOpacidade(10); });
        Linha(g, 8, "Diagnóstico da rede", "Exportar diagnóstico", delegate { app.ExportarDiagnostico(); });
        Linha(g, 9, "Dados do Netscope", "Abrir pasta de dados", delegate { app.AbrirPastaDados(); });
        Cortado(g, "Netscope 1.0", 12, Apagado, 224, 524, 300, true);
        if (Arquivos.UltimaFalha != "") Cortado(g, T("Falha ao salvar dados: ") + Arquivos.UltimaFalha, 12, Vermelho, 224, 546, 672, false);
        Cortado(g, T("Dados em: ") + Arquivos.Pasta, 11, Apagado, 224, 570, 672, false);
    }
}
