#!/bin/bash
# Called by build-app.sh after signing. Stage on the destination volume so moves are renames.
set -euo pipefail

app="${1:?}"
bundle_id="${2:?}"
target="$HOME/Applications/ren4.app"
mkdir -p "$HOME/Applications"
stage="$(mktemp -d "$HOME/Applications/.ren4.XXXXXXXX")"
restart=false
committed=false

cleanup() {
  local result=$?
  if ! $committed; then
    if [ -d "$stage/previous.app" ]; then
      if [ -e "$target" ]; then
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
fi
committed=true
echo "Instalada: $target. Ábrela desde Spotlight con \"reN4\"."
