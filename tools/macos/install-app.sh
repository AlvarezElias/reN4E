#!/bin/bash
# Called by build-app.sh after signing. Stage on the destination volume so moves are renames.
set -euo pipefail
. "$(dirname "$0")/signing.sh"

app="${1:?}"
bundle_id="${2:?}"
target="$HOME/Applications/ren4.app"
mkdir -p "$HOME/Applications"
stage="$(mktemp -d "$HOME/Applications/.ren4.XXXXXXXX")"
restart=false
committed=false

# launchctl reports success as soon as the process starts. Ask for the same process several times in a row, so a
# version that dies while starting counts as failed.
stays_running() {
  local pid previous="" steady=0 attempt
  for ((attempt = 0; attempt < 40; attempt++)); do
    sleep "${REN4_POLL_SECONDS:-1}"
    pid="$("$target/Contents/MacOS/ren4" service status | sed -n 's/.*(PID \([0-9]*\)).*/\1/p')"
    if [ -n "$pid" ] && [ "$pid" = "$previous" ]; then
      steady=$((steady + 1))
      [ "$steady" -lt 8 ] || return 0
    else
      steady=0
    fi
    previous="$pid"
  done
  return 1
}

cleanup() {
  local result=$?
  if ! $committed; then
    if [ -d "$stage/previous.app" ]; then
      if [ -e "$target" ]; then
        if $restart; then
          "$target/Contents/MacOS/ren4" service stop || true
        fi
        mv "$target" "$stage/failed.app"
      fi
      mv "$stage/previous.app" "$target"
    fi
    if $restart; then
      "$target/Contents/MacOS/ren4" service start || echo "No se pudo reiniciar reN4." >&2
    fi
  fi
  rm -rf "$stage"
  exit "$result"
}
trap cleanup EXIT

ditto "$app" "$stage/ren4.app"
codesign --verify --strict "$stage/ren4.app"
if [ -e "$target" ] || [ -L "$target" ]; then
  found="$(/usr/libexec/PlistBuddy -c 'Print :CFBundleIdentifier' "$target/Contents/Info.plist" 2>/dev/null || true)"
  if [ -L "$target" ] || [ "$found" != "$bundle_id" ]; then
    echo "No se puede reemplazar $target de forma segura. No se toca." >&2
    exit 2
  fi
  if ! keeps_permissions "$target" "$stage/ren4.app" && [ "${REN4_ACCEPT_NEW_SIGNATURE:-}" != 1 ]; then
    echo "La versión nueva está firmada de otra forma (o sin identidad) y macOS te pediría los permisos otra vez." >&2
    echo "No se instaló: sigue la versión anterior. Para aceptarlo: REN4_ACCEPT_NEW_SIGNATURE=1 tools/macos/build-app.sh --install" >&2
    exit 3
  fi
  status="$("$target/Contents/MacOS/ren4" service status)"
  if [[ "$status" == *"en ejecución"* ]]; then
    "$target/Contents/MacOS/ren4" service stop
    restart=true
  fi
  mv "$target" "$stage/previous.app"
fi
mv "$stage/ren4.app" "$target"
if $restart; then
  "$target/Contents/MacOS/ren4" service start
  if ! stays_running; then
    echo "La versión nueva no se mantiene en marcha. Se restaura la anterior." >&2
    exit 4
  fi
fi
committed=true
echo "Instalada: $target. Ábrela desde Spotlight con \"reN4\"."
