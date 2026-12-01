# Changelog

## Netscope 0.2 preview — 2026-12-01

- Added a logical Network Map, a persistent local device inventory, first/last-seen dates, offline rows, and consent-based new-device alerts with an off switch.
- Added a DNS Analyzer for the system resolver, Cloudflare DoH, and Google DoH using three attempts and a median, plus local TXT/HTML network diagnostics.
- Added a native always-on-top traffic/latency overlay on Windows and macOS.
- Added daily and monthly traffic report export in CSV and HTML.
- Added manual language override and system-language detection for English and Brazilian Portuguese; fixed UI-string coverage is checked in CI.
- Shortened the speed-test latency probe timeout and added native Windows median logic checks plus a shared localization audit in GitHub Actions.
- Added FEATURES.md as the shared platform behavior contract.
- Fixed Windows .NET Framework 4 compilation compatibility for the language menu and IPv6 statistics lookup; removed an unused map variable.

### Known limits in this preview

- No manufacturer OUI lookup; discovery remains limited to 254 addresses.
- DNS cache state cannot be consistently identified across the system resolver and public DoH providers.
- Overlay position/opacity/scale/update interval/hotkey controls are not implemented.
- History has daily/monthly summaries only; arbitrary date-range comparison and anonymization controls are not implemented.
- No persistent per-process traffic history. Windows per-app counters omit UDP/QUIC; macOS attribution depends on nettop.
- History write failures are still not reported or logged consistently.
- Native runtime, network permission, and notification behavior still require validation on real Windows and macOS hosts.

## Revisão de estabilidade — 2026-12-01

- Corrigido argumento TTL indevido no ping do macOS.
- Descoberta LAN respeita a máscara real no Windows e macOS e mantém limite de 254 endereços.
- Contadores de tráfego Windows passam a somar IPv4 e IPv6 quando disponíveis.
- Gravação dos dados Windows passa a usar arquivo temporário e substituição.
- Script padrão do macOS gera binário universal Intel + Apple Silicon.
- Adicionados `AUDITORIA.md` e `ROADMAP-0.2.md`.

## Estado da revisão de estabilidade de origem

Na revisão de estabilidade recebida, Network Map visual, DNS Analyzer, NetScope Overlay, notificações e relatórios avançados ainda eram itens de roadmap. O primeiro bloco deste changelog descreve o que entrou nesta prévia 0.2; confira também os limites que ainda permanecem.
