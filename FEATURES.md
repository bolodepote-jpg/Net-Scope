# Netscope — especificação compartilhada de comportamento

Este documento define o contrato funcional que as implementações C# / WinForms e Swift / AppKit devem seguir. Termos em português descrevem o comportamento do produto; nomes de processos, interfaces, DNS reverso e endereços são dados do sistema e não são traduzidos.

## Diagnóstico e descoberta

### Network Map

- A ação de varredura usa a sub-rede ativa e mantém o limite de 254 endereços por execução.
- A visualização é um mapa lógico: computador, roteador e aparelhos descobertos. Linhas ou agrupamentos não alegam representar a topologia física.
- Cada aparelho salvo tem chave MAC (ou IP quando MAC não está disponível), IP atual, nome opcional e primeira/última observação.
- O mapa pode mostrar dispositivos conhecidos que não responderam nesta busca como offline.
- Dispositivos em repouso, filtragem, rede de convidados e sub-redes maiores que a faixa examinada podem não aparecer. Não há identificação OUI nesta versão.

### DNS Analyzer

- A consulta padrão é A para example.com; cada provedor recebe três tentativas com timeout curto.
- Resolvedores comparados: mecanismo DNS do sistema, Cloudflare DNS-over-HTTPS e Google DNS-over-HTTPS.
- Exibir mediana, quantidade de respostas e endereço retornado. Falhas de DNS devem aparecer separadas da verificação HTTPS.
- Cache pode afetar medições. A plataforma não expõe, de forma uniforme, o estado de cache por amostra; a interface informa essa limitação.
- Não alterar configuração de DNS automaticamente.

### Network Diagnostics

- Gerar relatório local sob ação explícita do usuário, em TXT ou HTML.
- Incluir interface, estado de link, IP local, gateway, DNS configurado, tentativa ICMP ao gateway, ICMP externo e HTTPS.
- Falha ICMP não equivale a falha de internet: apresentar o resultado HTTPS separadamente.
- O relatório omite IP público e nomes de aparelhos. Ele pode conter endereço IP local e DNS da rede do usuário.

## Histórico de dispositivos e notificações

- Manter inventário local com primeira e última observação; não enviar nomes, endereços ou inventário a serviços externos.
- Avisar sobre aparelho novo somente depois de o usuário ativar notificações. Permitir desligar avisos e limpar o histórico.
- A comparação ocorre durante uma busca iniciada pelo usuário; não há varredura contínua em segundo plano.

## Overlay

- Mostrar download, upload e latência em janela flutuante sempre no topo.
- Reutilizar as medições principais.
- Estado atual: posição inicial fixa, sem configurações de opacidade/escala/intervalo e sem atalho global. O usuário pode mover ou ocultar a janela conforme os controles do sistema.

## Histórico e relatórios

- Armazenar totais diários de bytes recebidos/enviados enquanto o app está aberto.
- Mostrar totais do dia e do mês atual.
- Exportar CSV ou HTML com linhas diárias e agregados mensais.
- Não incluir IP público ou nomes de aparelhos no relatório de tráfego.
- Estado atual: seleção de períodos arbitrários e opção de anonimização ainda não disponíveis.

## Monitor por aplicativo

- Windows: os contadores desta implementação cobrem TCP quando executada com privilégios adequados. UDP/QUIC não é contabilizado por aplicativo e não deve ser inferido.
- macOS: usar os dados disponíveis no nettop; exibir que a atribuição depende do macOS e pode não separar tráfego UDP/QUIC.
- A versão atual não mantém histórico persistente por processo. Totais dependem do período em que o monitor está ativo.

## Idiomas

- Usar inglês ou português brasileiro conforme o idioma do sistema na primeira execução.
- Persistir substituição manual en ou pt-BR.
- Traduzir rótulos, botões, avisos e mensagens próprias do produto; não traduzir nomes de processos, interfaces, DNS reverso ou valores de rede.
- tests/localization_audit.py verifica strings fixas entregues aos componentes de desenho e chaves repetidas. Mensagens do sistema operacional e nomes de dados dinâmicos ficam a cargo do sistema.

## Equivalência e validação pendente

O fluxo, as opções de consulta e as limitações precisam continuar equivalentes nas duas plataformas. Mudanças futuras devem atualizar este contrato e a matriz no README.

Validar em hosts nativos: permissões de rede local no macOS, dados do nettop, notificações, varredura em sub-redes reais, suspensão/retorno, HTTPS/ICMP, escala/arrasto de overlay e compilação dos dois executáveis. O código-fonte e testes de lógica não substituem esses testes de campo.
