# Netscope 0.2 — status e próximos passos

Este roadmap acompanha a implementação nesta árvore de código. A revisão de estabilidade enviada originalmente não incluía os recursos listados aqui; o estado abaixo descreve a prévia 0.2 preparada a partir dela.

## Entregue nesta prévia

- [x] Network Map lógico com varredura LAN limitada a 254 endereços.
- [x] Inventário local com primeira/última observação e aparelhos vistos anteriormente que não responderam.
- [x] Notificação de aparelho novo com confirmação inicial, opção para desligar e ação para limpar histórico.
- [x] DNS Analyzer para resolvedor do sistema, Cloudflare DoH e Google DoH: três tentativas, mediana, amostras e resposta.
- [x] Diagnóstico local TXT/HTML com link, endereços configurados, gateway ICMP, ICMP externo e HTTPS separado.
- [x] Overlay nativo sempre no topo com taxas de rede e latência.
- [x] Relatórios de histórico com linhas diárias e agregados mensais em CSV e HTML.
- [x] Preferência automática de idioma pelo sistema, substituição manual en / pt-BR e auditoria de strings fixas.
- [x] Teste de mediana DNS para Windows no workflow e verificação de cobertura de idioma.

## Limitações conhecidas e trabalho futuro

### Descoberta e DNS

- [ ] Adicionar base OUI local e regra explícita para MAC aleatório/privado. Hoje não há lookup de fabricante.
- [ ] Identificar cache por amostra onde os resolvedores oferecem informação confiável; a interface atual avisa que o cache afeta os resultados.
- [ ] Testar falhas reais de DNS, timeout, rede trocada e ausência de internet nos dois sistemas.

### Overlay

- [ ] Controles para opacidade, escala, posição persistida e intervalo de atualização.
- [ ] Atalho global opcional e teste com outros apps/jogos.

### Histórico e relatórios

- [ ] Seleção e comparação de intervalos de datas.
- [ ] Controles explícitos de anonimização para exportação.
- [ ] Verificar rotação/limite do histórico longo.

### Monitor por aplicativo

- [ ] Histórico de tráfego por processo onde os dados do sistema forem suficientes.
- [ ] Windows: investigar atribuição UDP por API suportada. Até lá, não contabilizar nem estimar UDP/QUIC.
- [ ] macOS: validar cobertura TCP/UDP e permissões do nettop em versões compatíveis.

### Validação nativa

- [ ] Compilar e executar em Windows 10/11; validar contador IPv4 + IPv6, administrador, alertas, exportação e DPI.
- [ ] Compilar e executar em macOS 13+ Intel e Apple Silicon; validar rede local, notificações, nettop, janela do overlay e suspensão/retorno.
- [ ] Testar sub-redes maiores que /24 e adaptadores múltiplos.
- [ ] Medir consumo de CPU/RAM e responsividade em repouso e durante varredura/testes.

## Regras para manter paridade

O contrato compartilhado fica em FEATURES.md. Mudança de interface ou coleta deve preservar os mesmos significados em C# / WinForms e Swift / AppKit, registrar limitações por sistema e atualizar os testes de CI.
