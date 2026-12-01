# Auditoria técnica — Netscope

Data: 2026-12-01  
Base da revisão: arquivo de estabilidade recebido em Downloads.

## Correções herdadas da revisão de estabilidade

- Corrigido o argumento TTL indevido no ping macOS.
- Descoberta LAN respeita máscara real no Windows e macOS e mantém o limite deliberado de 254 endereços.
- Contadores Windows incluem IPv4 e IPv6 quando a API de interface está disponível.
- Persistência Windows usa arquivo temporário e substituição.
- O script comum do macOS gera binário universal.

## Alterações verificadas nesta prévia 0.2

- Mantida a arquitetura nativa C# / WinForms e Swift / AppKit.
- Adicionados mapa lógico e inventário local com primeira/última observação; alertas de dispositivo novo exigem consentimento.
- Adicionadas comparações DNS com mediana, timeout curto e consultas públicas por HTTPS; nenhuma configuração do sistema é alterada.
- Diagnóstico separa ICMP de HTTPS e exporta TXT/HTML sob ação do usuário, omitindo IP público e nomes de dispositivos.
- Overlay sempre no topo e relatórios CSV/HTML diários e mensais adicionados.
- Teste de latência do speed test foi limitado a 3 segundos por consulta, reduzindo a espera sequencial máxima de cinco amostras.
- O workflow inclui testes de mediana DNS, conversão IPv4 e agregação mensal no compilador .NET Framework, além da auditoria automatizada de strings fixas e chaves duplicadas.
- O script de localização rodou localmente e passou. O parser Swift rodou localmente e passou.

## Itens ainda não validados ou incompletos

- Não foi possível compilar o app macOS completo neste host: só há Command Line Tools ativos e o Swift 5.8.1 instalado não corresponde ao SDK macOS 5.8. É necessário Xcode/toolchain compatível.
- Não há compilador .NET Framework, C# compiler ou dotnet neste host. Build e teste C# estão configurados no workflow Windows e precisam de execução por CI/Windows.
- Não foram executados testes reais de rede, notificações ou interface em Windows/macOS.
- Cache DNS não é identificado de forma consistente.
- O overlay não tem controles de opacidade, escala, posição persistida, taxa ou atalho global.
- Não há comparação de intervalos arbitrários nem opção de anonimização no relatório.
- A atribuição Windows por processo é TCP; UDP/QUIC não é contado. O macOS depende do conteúdo do nettop. Não há histórico persistente por processo.
- Não há identificação de fabricante OUI.
- Falhas de gravação do histórico continuam sem mensagem/log uniforme em Windows e macOS.

## Limite da auditoria

O teste de strings confirma que as strings fixas passadas diretamente aos helpers de desenho têm tradução inglesa e que as chaves não se repetem. Nomes de processos, interfaces, nomes DNS reversos e texto fornecido pelo sistema são valores dinâmicos e não fazem parte desse teste. Isso não substitui uma revisão visual dos dois apps nem validação nativa.
