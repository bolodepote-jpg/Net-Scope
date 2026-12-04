# Netscope 1.0 — contrato entre as duas plataformas

Windows: C# 5 (csc do .NET Framework 4.x, **sem** `?.`, `$""`, `nameof`, `out var`, expression-bodied, async). WinForms, tela desenhada em GDI+.
Mac: Swift 5.8+, AppKit, alvo macOS 13 (x86_64 + arm64), um único `mac/main.swift`, compilado só com `swiftc` (sem Xcode project, sem pacotes).
Tela fixa de 920x620 (coordenadas lógicas), menu lateral à esquerda (200 px), conteúdo à direita (x 224..896).
Cores: Fundo 18,20,28 · Painel 30,33,45 · Apagado 150,156,175 · Verde 90,230,140 · Azul 70,190,255 · Laranja 255,165,60 · Vermelho 255,90,110 · Botão 70,100,240.

## Páginas (ordem do menu, 32 px de espaço, a partir de y=64)
0 Visão geral | 1 Programas | 2 Conexões | 3 Dispositivos | 4 Mapa de rede | 5 Roteador | 6 Qualidade | 7 DNS | 8 Ferramentas | 9 Wi-Fi | 10 Adaptador | 11 Histórico | 12 Teste de velocidade | 13 Ajustes
Abaixo do menu: "↓ vel" verde e "↑ vel" azul (y 548 e 574).

## Já existente na v0.2 (manter o comportamento): Visão geral, Programas, Conexões (origem via ipwho.is, opcional), Roteador (UPnP + painel web + remover porta), Qualidade (ping/jitter/perda/quedas + aviso de queda), Histórico, Teste de velocidade, Dispositivos (varredura 254 endereços).

## Mudanças/novidades

### Idioma (EN e PT-BR)
- Todo texto fixo da interface passa por `T("português")` → inglês quando o idioma ativo é inglês. Chave ausente = devolve a própria chave. O dicionário é carregado/armazenado em memória (nunca ler arquivo a cada chamada).
- Idioma inicial: idioma do sistema (prefixo "en" → inglês, senão português). Config `idioma` ("", "en", "pt-BR") sobrepõe.
- Troca de idioma em Ajustes redesenha na hora.
- Textos de erro/estado montados dinamicamente também devem usar T() nos pedaços fixos.

### Configuração
Chaves: `unidade` (bits|bytes) · `idioma` · `aviso_queda` (1 padrão) · `aviso_dispositivo` ("" = perguntar na primeira vez que aparecer aparelho novo; "sim"; "nao") · `identificar_origem` (0 padrão) · `overlay` (0/1) · `overlay_opacidade` (30..100, padrão 85) · `overlay_x`, `overlay_y` (-1 = não definido) · `adaptador` ("auto" ou id do adaptador/nome BSD).
Windows: `%APPDATA%\Netscope\config.ini` (linhas chave=valor, UTF-8, gravação atômica: arquivo temporário + substituição). Mac: UserDefaults com as mesmas chaves.
Arquivos de dados (mesma pasta; Mac: ~/Library/Application Support/Netscope): `historico.csv` (dia;baixado;enviado), `quedas.csv`, `testes.csv`, `sites.txt` (um alvo por linha), `dispositivos-<idRede>.csv`.
Toda gravação de arquivo deve ser atômica e silenciosa em caso de erro, mas guardar a última falha para o rodapé do Ajustes mostrar "Falha ao salvar dados: …".

### Adaptador de rede (página 10) e escolha do adaptador
- Lista TODOS os adaptadores ativos (Up) exceto loopback/túnel: nome, tipo (Wi-Fi/Cabo/Outro), estado, velocidade do link, endereço MAC, **fabricante do adaptador (pelo MAC, tabela OUI)**, IPv4/máscara, gateway, DNS, DHCP (sim/não quando disponível), MTU quando disponível.
- Clicar numa linha escolhe qual adaptador monitorar (config `adaptador`). Há um botão "Automático" que volta ao adaptador da rota padrão. O adaptador escolhido substitui a escolha automática em toda a app (tráfego, ping do gateway, varredura, roteador). Se o escolhido sumir, volta ao automático sem apagar a escolha.
- A mesma página tem o bloco **Otimizar rede** (abaixo).

### Otimizar rede (na página 10)
Botão "Otimizar agora" (seguro, não derruba a conexão): limpa o cache DNS e o cache ARP, depois mede o ping/DNS e mostra um resumo "antes → depois" do ping à internet + qual resolvedor DNS foi o mais rápido (sem alterar a configuração DNS do sistema).
Botões avançados (cada um com confirmação, informando o efeito): "Renovar IP (DHCP)" (derruba a conexão por alguns segundos), "Reparar rede" (Windows: netsh winsock reset + netsh int ip reset, exige reiniciar; Mac: sem equivalente seguro → botão ausente, em vez disso "Abrir Ajustes de Rede"). Botão "Abrir configurações de rede do sistema".
Windows exige administrador: se não for admin, mostrar o aviso e o botão "Reabrir como administrador"; mostrar o resultado real (sucesso/erro) de cada comando. Mac: comandos privilegiados via `osascript -e 'do shell script "..." with administrator privileges'` (o macOS pede a senha). Nunca guardar senha. Mensagem clara quando o usuário cancelar.
Texto fixo na página: "Não existe botão que aumente a velocidade contratada; isto limpa caches e ajuda a achar problemas."

### Dispositivos (página 3) e Mapa de rede (página 4)
- Varredura (botão): até 254 endereços da sub-rede real, ping + tabela ARP, nome por DNS reverso (timeout), **fabricante pelo OUI** (MAC "privado/aleatório" = segundo dígito hexadecimal do primeiro byte ∈ {2,6,A,E} → "MAC privado (celular)" no lugar do fabricante), **apelido** definido pelo usuário (clicar na linha pede o texto; vazio apaga; ';' e quebras de linha removidos).
- Inventário por rede: `idRede` = MAC do gateway sem separadores, minúsculo; se não houver, `ip-<gateway>`. Campos: chave (MAC ou IP quando sem MAC);primeira;última;ip;nome;apelido (todas as datas "yyyy-MM-dd HH:mm").
- Se o inventário estava vazio antes da varredura → é a linha de base: ninguém é "Novo" e não pergunta nada.
- Depois: aparelho cuja chave não existia = "Novo". Se `aviso_dispositivo`=="" pergunta uma vez ("Foram encontrados dispositivos novos. Deseja receber avisos depois de cada busca?") e grava sim/nao. Se "sim" → notificação do sistema.
- Aparelhos do inventário que não responderam aparecem esmaecidos com "Visto anteriormente (offline)".
- Colunas: IP | Nome (apelido tem prioridade; senão DNS) | Fabricante | MAC | Observação. Botão "Limpar histórico" (confirma). Rolagem na lista.
- Mapa de rede (página 4): desenho lógico: nó "Internet" (com nome do provedor) no topo ligado ao nó Roteador; Roteador ao centro; "Este computador" e os aparelhos em volta (círculos, ordenados por IP, até 40, o resto vira "+N"); offline esmaecidos; rótulo = apelido/nome/fabricante/IP (o que existir primeiro). Aviso fixo: "Mapa lógico (não representa cabos ou topologia física)". Clicar num nó pede apelido (como na lista).

### DNS (página 7)
Compara Sistema, Cloudflare (DoH https://cloudflare-dns.com/dns-query?name=..&type=A, header Accept: application/dns-json) e Google (https://dns.google/resolve?name=..&type=A) para example.com: 3 amostras cada, timeout 2,5 s. Mostrar: Resolvedor | 1ª consulta | Mediana | Respostas (n/3) | Endereço | Erro. Destacar o mais rápido (menor mediana). Aviso fixo sobre cache. Extrair o endereço do primeiro item do array "Answer" cujo `"type":1`. Não altera o DNS do sistema.

### Ferramentas (página 8) — três abas no topo da página: Traceroute | Teste de porta | Monitor de sites
- Traceroute: botão "Novo destino…" (pede host/IP; padrão "1.1.1.1"), roda até 30 saltos, tempo limite 1 s por tentativa, 2 tentativas por salto, mostra Salto | IP | Nome (DNS reverso, resolvido no fim) | Latência (menor das 2), "*" quando sem resposta; botão Cancelar; para ao chegar no destino. Windows: Ping com TTL crescente (sem admin). Mac: `/usr/sbin/traceroute -n -q 2 -w 1 -m 30 <destino>`, lendo a saída em tempo real. Validar a entrada: só letras, dígitos, '.', '-', ':' (nada de espaços/opções começando com '-').
- Teste de porta: botão "Testar porta…" (pede "host:porta", aceita "host porta"), conexão TCP com timeout 3 s → "Aberta" / "Fechada (recusou)" / "Sem resposta (filtrada ou host fora)". Lista com os últimos 20 testes (data, alvo, resultado, tempo).
- Monitor de sites: lista de alvos de `sites.txt`; "Adicionar…" pede um alvo (URL http/https → HTTP GET com timeout 5 s, online se código <500 e sem erro; host/IP sem esquema → ping ICMP 1 s); clicar numa linha confirma remover. Verifica todos a cada 30 s (uma verificação por vez, em segundo plano, só enquanto o app roda). Colunas: Alvo | Estado (Online/Fora do ar/Verificando) | Latência | Disponibilidade % (da sessão) | Desde (hora da última mudança). Mudança Online→Fora do ar notifica (se `aviso_queda`) "Site fora do ar: <alvo>"; Fora→Online notifica "Site voltou: <alvo>". Máximo 20 alvos.

### Wi-Fi (página 9)
Windows: `netsh wlan show interfaces` e `netsh wlan show networks mode=bssid` (saída pode estar em português ou inglês: casar por estrutura/chaves nos dois idiomas, usar `chcp`/UTF-8 com cuidado). Mac: CoreWLAN (`CWWiFiClient.shared().interface()`: ssid, bssid, rssiValue, noiseMeasurement, transmitRate, wlanChannel) + `scanForNetworks(withName: nil)` em fila de fundo; pedir localização (CoreLocation) uma vez, com explicação; Info.plist com NSLocationUsageDescription/NSLocationWhenInUseUsageDescription.
Mostrar: rede conectada, sinal (dBm/%), canal e banda (2,4/5/6 GHz), velocidade do link, segurança; gráfico de barras das redes vizinhas por canal (2,4 GHz: canais 1..13; 5 GHz: lista de canais); tabela de vizinhas (SSID, sinal, canal, banda); recomendação: "Canal menos congestionado na banda de 2,4 GHz: N" (conta redes em canais sobrepostos |a-b|<=4 ponderadas pelo sinal) e aviso de 5 GHz. Se não houver Wi-Fi: "Este computador não está usando Wi-Fi". Se não vier SSID/permitido: explicar a permissão de localização. Botão "Escanear".

### Histórico (página 11)
Gráfico de barras dos últimos 30 dias (baixado+enviado; barras empilhadas verde/azul), cartões Hoje/Este mês, tabela diária, botões "Exportar CSV/HTML" (diário + mensal agregado; HTML com tudo escapado). Os botões "Exportar" pedem o arquivo (SaveFileDialog / NSSavePanel).

### Qualidade (página 6)
Como v0.2 + botão "Exportar diagnóstico" (TXT/HTML; interface, estado, IP local, gateway, DNS, ICMP do gateway, ICMP externo 1.1.1.1, HTTPS example.com, e linha de aviso que falha ICMP isolada ≠ internet fora; **omitir IP público e nomes de aparelhos**; incluir quedas recentes).

### Ajustes (página 13)
Idioma (Português/English) · Unidade · "Avisos de queda de internet" · "Avisos de aparelho novo" (sim/nao/perguntar) · "Identificar origem das conexões" · "Iniciar com o sistema" · "Mostrar overlay" · Opacidade do overlay (botões − e +, passo 10) · botão "Exportar diagnóstico" · "Abrir pasta de dados" · rodapé com versão "Netscope 1.0" e última falha de gravação.
Iniciar com o sistema — Windows: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, valor `Netscope` = `"caminho.exe" --minimizado` (com `--minimizado` o app abre só na bandeja). Mac: `~/Library/LaunchAgents/local.netscope.plist` (RunAtLoad true, ProgramArguments = executável do bundle); desativar = apagar o arquivo; o estado exibido vem da existência do registro/arquivo.

### Overlay
Janela pequena, sem borda, sempre no topo, arrastável com o mouse, posição salva, opacidade configurável; mostra "↓ x ↑ y" e "ping z ms". Não rouba foco. Liga/desliga em Ajustes e pelo menu da bandeja/barra de menus. Fecha ao sair.

### Bandeja / barra de menus
Windows: ícone da bandeja dinâmico (pequeno bitmap com o download atual abreviado, ex. "12" em Mbps, cor verde; liberar o HICON anterior com DestroyIcon) + tooltip com ↓/↑/ping; menu: Abrir, Overlay, Idioma, Sair. Mac: título da barra de menus "↓ x ↑ y" (já existe) + menu: Abrir, Overlay, Sair.

## Comum
- Cuidado de concorrência: tudo que toca a interface roda na thread principal; trabalho de rede em segundo plano; resultados voltam via invoke/main queue; sempre conferir se o resultado ainda é da rede/adaptador atual.
- Nenhuma senha de roteador é pedida ou guardada. Nada de comandos montados com texto do usuário passado ao shell: usar listas de argumentos; validar host/porta.
- Serviços externos usados: ipinfo.io/ipwho.is (provedor), ipwho.is (origem, opcional), 1.1.1.1/8.8.8.8 (ping), cloudflare-dns.com/dns.google (DNS), example.com (diagnóstico), speed.cloudflare.com (teste).
- Fabricante: `data/oui.txt` (linhas "AABBCC Nome"), lookup pelos 3 primeiros bytes do MAC em maiúsculas; ausente → "--".
