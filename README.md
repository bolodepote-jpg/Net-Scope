<p align="center"><img src="logo/Netscope.png" width="160" alt="Logo do Netscope"></p>

# Netscope

Monitor de rede para Windows e macOS, na mesma linha do LightOverlay. Versão 1.0, **ainda não compilada nem testada em máquina real** (veja "Estado").

| | Windows 10/11 | macOS 13+ (Intel e Apple Silicon) |
|---|---|---|
| Download e upload em tempo real, velocidade na bandeja / barra de menus | Sim (ícone dinâmico) | Sim |
| Overlay pequeno (↓ ↑ e ping) | Sim | Sim |
| Provedor, IP público e dados da conexão | Sim | Sim |
| Ping, jitter, perda, quedas e aviso de queda | Sim | Sim |
| Uso por programa | Só TCP, como administrador | Sim, pelo `nettop` |
| Origem de cada conexão (empresa e local) | Sim | Sim (programas do seu usuário) |
| Aparelhos na rede + **fabricante (OUI)**, apelidos, inventário e aviso de novo | Sim | Sim |
| Mapa de rede lógico | Sim | Sim |
| Roteador: painel web, dados e portas UPnP | Sim | Sim |
| DNS: Sistema x Cloudflare x Google | Sim | Sim |
| Ferramentas: traceroute, teste de porta, monitor de sites | Sim | Sim |
| Qualidade do Wi-Fi, canais e recomendação | Sim (`netsh`) | Sim (CoreWLAN + permissão de localização) |
| Adaptadores de rede (escolha, fabricante) e **Otimizar rede** | Sim (alguns botões pedem administrador) | Sim (o macOS pede a senha) |
| Histórico com gráfico de 30 dias, exportar CSV/HTML | Sim | Sim |
| Teste de velocidade | Sim | Sim |
| Diagnóstico exportável (sem IP público nem nomes de aparelhos) | Sim | Sim |
| Inglês / Português, iniciar com o sistema | Sim | Sim |

## Estado
O ambiente em que o código foi escrito não tem compilador de C# nem de Swift, então ele passou apenas por revisão estática (leitura cruzada, `tests/auditoria.py`). Espere alguns erros de compilação na primeira tentativa: rode o workflow, envie o log e eles são corrigidos. Primeiros testes sugeridos: abrir o app, trocar de página, Procurar aparelhos, Comparar resolvedores, traceroute para 1.1.1.1.

## Limitações
- O histórico conta só enquanto o Netscope está aberto e inclui tráfego na rede local.
- No Windows, o uso por programa não inclui UDP/QUIC (parte de vídeos, jogos e chamadas).
- Totais por programa contam apenas enquanto a tela **Programas** está aberta.
- A busca de aparelhos olha no máximo 254 endereços e pode não achar aparelhos em repouso.
- A região mostrada vem do IP público e é aproximada. Com VPN, aparece o provedor da VPN.
- O nome do Wi-Fi exige a permissão de localização (Windows e Mac). "Otimizar" não aumenta a velocidade contratada: só limpa caches e ajuda a achar problemas.
- O fabricante vem da tabela OUI (`data/oui.txt`); celulares com MAC privado/aleatório aparecem como "MAC privado".

## Roteador
Não existe um padrão único para administrar roteadores. O Netscope mostra o que o aparelho informa por **UPnP** (estado, tempo de conexão, IP de saída e portas abertas, com opção de remover) e abre o **painel web** no navegador para o resto (Wi-Fi, senha, reinício). Ele não pede nem guarda a senha do roteador. Não é preciso ativar o UPnP só para usar o Netscope.

## Serviços externos
- `ipinfo.io` (ou `ipwho.is`): identifica o provedor ao abrir, ao trocar de rede ou no botão **Consultar**.
- `1.1.1.1` e, em caso de falha, `8.8.8.8`: ping a cada 2 segundos.
- `ipwho.is`: origem das conexões, somente se você ativar **Identificar origem** e com a tela **Conexões** aberta. Ele recebe os IPs de destino. Limite gratuito de 1.000 consultas por dia.
- `cloudflare-dns.com`, `dns.google` e `example.com`: página DNS e diagnóstico, só quando você pede.
- `speed.cloudflare.com`: somente quando você inicia o teste de velocidade.

## Compilar
- Windows: `windows/compilar.bat`
- Mac (instala no seu Mac): `bash mac/compilar.command`
- Mac universal: `bash mac/compilar-universal.command`
- Os dois pelo GitHub: aba **Actions > Gerar versao > Run workflow** (cria um rascunho de release).

## Licença
MIT. Veja [LICENSE](LICENSE). A tabela de fabricantes `data/oui.txt` deriva dos dados públicos de prefixos MAC do IEEE via Nmap (`nmap-mac-prefixes`); confira os termos em [data/LICENSE-OUI.txt](data/LICENSE-OUI.txt) antes de redistribuir.
