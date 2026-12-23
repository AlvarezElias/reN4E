#!/bin/bash
# Builds a self-contained ren4.app for Apple Silicon.
#
#   tools/macos/build-app.sh              build into artifacts/ren4.app
#   tools/macos/build-app.sh --install    also copy it to ~/Applications
#
# Signing: REN4_SIGN_IDENTITY, else `git config ren4.signingIdentity`, else ad hoc.
# macOS ties permissions to the signature: with ad hoc signing they are lost on every rebuild.
set -euo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
artifacts="$root/artifacts"
app="$artifacts/ren4.app"
bundle_id="io.github.alvarezelias.ren4"
dotnet="${DOTNET:-/opt/homebrew/bin/dotnet}"
# One source only: publishing fails (NU1507) when the machine configures several.
source="${REN4_NUGET_SOURCE:-$HOME/.nuget/packages}"
[ -d "$source" ] || source="https://api.nuget.org/v3/index.json"

install=false
case "${1:-}" in
  "") ;;
  --install) install=true ;;
  *) echo "Uso: $0 [--install]" >&2; exit 1 ;;
esac

rm -rf "$app" "$artifacts/publish"
"$dotnet" restore "$root/src/ReN4.Host/ReN4.Host.csproj" -r osx-arm64 --source "$source"
"$dotnet" publish "$root/src/ReN4.Host/ReN4.Host.csproj" -c Release -r osx-arm64 --self-contained --no-restore \
  -p:Ren4Bundle=true "-p:RestoreSources=$source" -p:DebugType=none -o "$artifacts/publish"

mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp "$root/tools/macos/Info.plist" "$app/Contents/Info.plist"
cp "$root/tools/macos/ren4.icns" "$app/Contents/Resources/ren4.icns"
cp "$artifacts/publish/ren4" "$artifacts/publish/"*.dylib "$app/Contents/MacOS/"
cp -R "$artifacts/publish/wwwroot" "$app/Contents/Resources/wwwroot"

xcrun clang -arch arm64 -mmacosx-version-min=14.0 -fobjc-arc -Wall -Werror -dynamiclib \
  -framework AppKit "$root/tools/macos/MenuBar.m" -o "$app/Contents/MacOS/libren4menu.dylib" \
  -install_name @loader_path/libren4menu.dylib

identity="${REN4_SIGN_IDENTITY:-$(git -C "$root" config --get ren4.signingIdentity || true)}"
if [ -z "$identity" ]; then
  identity="-"
  echo "AVISO: firma ad hoc. macOS volverá a pedir los permisos después de cada actualización."
fi
for library in "$app/Contents/MacOS/"*.dylib; do
  codesign --force --sign "$identity" "$library"
done
codesign --force --sign "$identity" --identifier "$bundle_id" "$app"
codesign --verify --strict "$app"
echo "Armada: $app"

$install || exit 0

target="$HOME/Applications/ren4.app"
restart=false
if [ -e "$target" ]; then
  found="$(/usr/libexec/PlistBuddy -c 'Print :CFBundleIdentifier' "$target/Contents/Info.plist" 2>/dev/null || true)"
  if [ "$found" != "$bundle_id" ]; then
    echo "Ya existe $target y no es reN4. No se toca." >&2
    exit 2
  fi
  if "$target/Contents/MacOS/ren4" service status | grep -q 'en ejecución'; then
    restart=true
    "$target/Contents/MacOS/ren4" service stop
  fi
  rm -rf "$target"
fi
mkdir -p "$HOME/Applications"
ditto "$app" "$target"
if $restart; then
  "$target/Contents/MacOS/ren4" service start
fi
echo "Instalada: $target. Ábrela desde Spotlight con \"reN4\"."
