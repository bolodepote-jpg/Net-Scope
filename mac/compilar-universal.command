#!/bin/bash
# Gera um app para Intel e Apple Silicon. Nao altera o app ja instalado.
cd "$(dirname "$0")" || exit 1
LOG="$PWD/log-universal.txt"

compilar() {
  if ! xcrun --find swiftc; then
    echo "ERRO: compilador Swift nao encontrado."
    return 1
  fi
  xcrun swiftc --version
  rm -rf universal Netscope-Universal.zip
  APP="universal/Netscope.app"
  mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources" || return 1
  cp Info.plist "$APP/Contents/Info.plist" || return 1
  cp Netscope.icns "$APP/Contents/Resources/" || return 1
  cp ../data/oui.txt "$APP/Contents/Resources/" || return 1
  for ARQ in x86_64 arm64; do
    echo "Compilando para $ARQ (pode demorar)..."
    xcrun swiftc -O -target "$ARQ-apple-macos13.0" main.swift -o "universal/bin-$ARQ" || return 1
  done
  xcrun lipo -create universal/bin-x86_64 universal/bin-arm64 -output "$APP/Contents/MacOS/Netscope" || return 1
  echo "Arquiteturas no app:"
  xcrun lipo "$APP/Contents/MacOS/Netscope" -verify_arch x86_64 arm64 || return 1
  xcrun lipo -info "$APP/Contents/MacOS/Netscope"
  codesign --force --sign - "$APP" || return 1
  codesign --verify --strict "$APP" || return 1
  ditto -c -k --keepParent "$APP" Netscope-Universal.zip || return 1
}

compilar 2>&1 | tee "$LOG"
if [ "${PIPESTATUS[0]}" -eq 0 ]; then
  rm -f universal/bin-*
  echo "Pronto! Envie o arquivo Netscope-Universal.zip."
else
  rm -rf universal Netscope-Universal.zip
  echo "A COMPILACAO FALHOU. Envie o arquivo log-universal.txt."
  exit 1
fi
