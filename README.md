<p align="center"><img src="logo/Netscope.png" width="160" alt="Logo do Netscope"></p>

# Netscope

Monitor de rede nativo para Windows e macOS. Esta é uma prévia da versão 0.2: C# / WinForms no Windows e Swift / AppKit no macOS.

| | Windows 10/11 | macOS 13+ (Intel e Apple Silicon) |
|---|---|---|
| Download e upload em tempo real | Sim | Sim |
| Provedor, IP público e dados da conexão | Sim | Sim |
| Ping, jitter, perda e registro de quedas | Sim | Sim |
| Uso por programa | TCP; exige administrador para contadores completos | Dados fornecidos pelo nettop |
| Mapa lógico e descoberta de aparelhos | Sim, até 254 endereços por busca | Sim, até 254 endereços por busca |
| Histórico de dispositivos e avisos de aparelho novo | Sim; aviso opcional | Sim; aviso opcional |
| Analisador DNS | Sistema, Cloudflare e Google; mediana de 3 amostras | Sistema, Cloudflare e Google; mediana de 3 amostras |
| Diagnóstico da rede | Exportação TXT e HTML | Exportação TXT e HTML |
| Overlay de rede | Janela flutuante com taxas e latência | Janela flutuante com taxas e latência |
| Histórico de tráfego | Totais por dia e mês; exporta CSV e HTML | Totais por dia e mês; exporta CSV e HTML |
| Teste de velocidade | Sim | Sim |
| Idiomas | Inglês e português brasileiro | Inglês e português brasileiro |

## Limitações

- O histórico de tráfego conta só enquanto o Netscope está aberto e inclui tráfego na rede local.
- No Windows, o uso por programa não inclui UDP/QUIC (parte de vídeos, jogos e chamadas). O Netscope não estima nem atribui esse tráfego a processos. Sem administrador, os contadores por conexão não ficam disponíveis.
- No macOS, os dados por processo vêm do nettop. A atribuição depende das informações disponíveis no macOS e pode não separar todo o tráfego UDP/QUIC.
- Totais por programa contam apenas enquanto a tela **Programas** está aberta. Ainda não há histórico persistente por processo.
- A busca de aparelhos olha no máximo 254 endereços e pode não encontrar aparelhos em repouso, filtrados ou em rede de convidados. O mapa mostra relações lógicas; não representa cabos ou topologia física. Esta versão não consulta fabricante por OUI.
- O histórico de dispositivos é local. Ele guarda primeira e última observação e pode mostrar aparelhos vistos antes que não responderam à busca atual. Avisos de aparelho novo só são ativados após confirmação do usuário; podem ser desligados pelo menu.
- O Analisador DNS consulta example.com três vezes pelo resolvedor do sistema, Cloudflare e Google. A tela mostra a mediana, quantidade de respostas e endereço retornado. Cache do sistema, dos resolvedores e da rota pode afetar os tempos; o estado de cache não é identificado de forma consistente. O Netscope não muda a configuração DNS do sistema.
- O diagnóstico separa ICMP de HTTPS: falha de ping, por si só, não significa que a internet esteja indisponível. O relatório TXT/HTML inclui IP local e configuração da rede, mas omite IP público e nomes de aparelhos.
- O overlay fica sempre no topo e pode ser movido. A posição inicial é fixa; opacidade, escala, frequência de atualização e atalho de teclado ainda não são configuráveis.
- Os relatórios CSV/HTML incluem totais por dia e agregados por mês. Ainda não há comparação de intervalos arbitrários nem opção de anonimização.
- Falhas ao salvar o histórico local ainda não são apresentadas de forma consistente nem registradas em log; valide permissões e persistência no sistema nativo.

## Idiomas

O Netscope detecta o idioma do sistema na primeira execução e oferece inglês e português brasileiro. A escolha manual fica salva nas preferências: use o menu do ícone da bandeja no Windows ou o menu da barra de menus no Mac. A auditoria em tests/localization_audit.py verifica as strings fixas da interface e chaves de tradução repetidas. Nomes de processos, interfaces, redes Wi-Fi e dados fornecidos pelo sistema continuam como aparecem no sistema.

## Privacidade e serviços externos

Inventário e históricos ficam no dispositivo; o Netscope não envia nomes de aparelhos ou histórico para serviços externos.

- ipinfo.io (ou ipwho.is): identifica provedor, IP público e região aproximada ao abrir, trocar de rede ou usar **Consultar**. Com VPN, aparece o provedor da VPN.
- 1.1.1.1 e, em caso de falha, 8.8.8.8: ping a cada 2 segundos para as medições de qualidade.
- cloudflare-dns.com e dns.google: consultas DNS sobre HTTPS quando você inicia uma comparação no Analisador DNS.
- example.com: verificação HTTPS ao exportar um diagnóstico.
- speed.cloudflare.com: somente quando você inicia o teste de velocidade.

O teste de velocidade pode consumir centenas de MB ou mais em conexões rápidas.

## Compilar

- Windows: windows/compilar.bat
- Mac (gera e instala o app no seu Mac): bash mac/compilar.command
- Mac universal: bash mac/compilar-universal.command
- GitHub Actions: aba **Actions > Gerar versao > Run workflow** (compila os dois apps e cria um rascunho de release).

O workflow também executa verificações de lógica do DNS no Windows e uma auditoria das strings fixas da interface. No Mac, a compilação universal precisa de um Xcode/toolchain compatível. A validação local desta prévia passou no parser Swift e na auditoria de localização; a compilação completa do Windows e do macOS ainda precisa ser confirmada em Windows e macOS nativos.

## Documentação

- FEATURES.md: comportamento compartilhado entre as duas plataformas.
- AUDITORIA.md: correções, verificações executadas e itens ainda pendentes.
- ROADMAP-0.2.md: recursos entregues e próximos passos.

## Licença

MIT. Veja [LICENSE](LICENSE).

## Revisão de estabilidade

A revisão de estabilidade que serviu de base corrigiu o argumento de ping no macOS, fez a descoberta respeitar a máscara real, adicionou contadores IPv6 no Windows quando disponíveis, melhorou a gravação de dados e fez o script do macOS gerar um app universal. A prévia 0.2 implementa parte das funcionalidades que antes estavam somente no roadmap.

Consulte AUDITORIA.md para os achados e limites de validação, FEATURES.md para o comportamento compartilhado e ROADMAP-0.2.md para o estado dos recursos e próximos passos.
