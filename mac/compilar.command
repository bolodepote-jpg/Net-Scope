#!/bin/bash
cd "$(dirname "$0")" || exit 1
LOG="$PWD/log-compilacao.txt"

compilar() {
  echo "macOS $(sw_vers -productVersion) - processador $(uname -m)"
  if ! xcrun --find swiftc; then
    echo "ERRO: compilador Swift nao encontrado. Instale as Command Line Tools e rode de novo."
    xcode-select --install
    return 1
  fi
  xcrun swiftc --version
  # Remove o app incompleto de uma tentativa anterior.
  rm -rf Netscope.app montagem
  mkdir -p montagem/Netscope.app/Contents/MacOS || return 1
  cp Info.plist montagem/Netscope.app/Contents/Info.plist || return 1
  mkdir -p montagem/Netscope.app/Contents/Resources || return 1
  cp Netscope.icns montagem/Netscope.app/Contents/Resources/ || return 1
  echo "Compilando versão universal (Intel + Apple Silicon), aguarde..."
  xcrun swiftc -O -target x86_64-apple-macos13.0 main.swift -o montagem/bin-x86_64 || return 1
  xcrun swiftc -O -target arm64-apple-macos13.0 main.swift -o montagem/bin-arm64 || return 1
  xcrun lipo -create montagem/bin-x86_64 montagem/bin-arm64 -output montagem/Netscope.app/Contents/MacOS/Netscope || return 1
  xcrun lipo montagem/Netscope.app/Contents/MacOS/Netscope -verify_arch x86_64 arm64 || return 1
  codesign --force --sign - montagem/Netscope.app || return 1
  # So instala se tudo deu certo. Sem permissao em /Applications, usa a pasta do usuario.
  DESTINO="/Applications"
  [ -w "$DESTINO" ] || DESTINO="$HOME/Applications"
  mkdir -p "$DESTINO" || return 1
  pkill -x Netscope; sleep 1
  rm -rf "$DESTINO/Netscope.app" || return 1
  mv montagem/Netscope.app "$DESTINO/" || return 1
  rm -f montagem/bin-x86_64 montagem/bin-arm64
  rmdir montagem
  echo "$DESTINO" > destino.txt
}

compilar 2>&1 | tee "$LOG"
if [ "${PIPESTATUS[0]}" -eq 0 ]; then
  DESTINO="$(cat destino.txt)"; rm -f destino.txt
  echo "Pronto! Instalado em $DESTINO. Procure as setas de velocidade na barra de menus."
  open "$DESTINO/Netscope.app"
else
  rm -rf montagem
  echo
  echo "A COMPILACAO FALHOU. Envie o arquivo log-compilacao.txt que esta nesta pasta."
  exit 1
fi
