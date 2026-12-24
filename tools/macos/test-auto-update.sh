#!/bin/bash
# Exercise the updater against a temporary repository, without the network, the keychain, launchd or the real reN4.
set -euo pipefail
cd "$(dirname "$0")"
macos="$PWD"
. ./test-support.sh
export REN4_UPDATE_REMOTE="$HOME/remote" DOTNET="$HOME/bin/dotnet"
export GIT_CONFIG_NOSYSTEM=1 GIT_AUTHOR_NAME=Prueba GIT_AUTHOR_EMAIL=prueba@example.com
export GIT_COMMITTER_NAME=Prueba GIT_COMMITTER_EMAIL=prueba@example.com
base="$HOME/Library/Application Support/reN4-actualizador"

cat > "$HOME/bin/dotnet" <<'FAKE'
#!/bin/bash
echo "$1" >> "$HOME/builds"
[ ! -e "$HOME/fail-$1" ]
FAKE
cat > "$HOME/bin/curl" <<'FAKE'
#!/bin/bash
[ -s "$HOME/runs" ] && ! tail -1 "$HOME/runs" | grep -q '^crash'
FAKE
cat > "$HOME/bin/osascript" <<'FAKE'
#!/bin/bash
echo "${!#}" >> "$HOME/notices"
FAKE
cat > "$HOME/bin/ioreg" <<'FAKE'
#!/bin/bash
echo "      \"HIDIdleTime\" = $(cat "$HOME/idle")000000000"
FAKE
cat > "$HOME/bin/launchctl" <<'FAKE'
#!/bin/bash
echo "$1" >> "$HOME/launchctl"
FAKE
chmod +x "$HOME/bin/"*

remote() { git -C "$HOME/remote" "$@"; }
# merge <version> <signature> [file]: a new commit on main, and the app that building it will produce.
merge() {
  local file="${3:-src/app.txt}"
  make_app "$HOME/next.app" "$1" "$2"
  mkdir -p "$(dirname "$HOME/remote/$file")"
  echo "$1" >> "$HOME/remote/$file"
  remote add -A
  remote commit --quiet -m "feat: $1"
}
auto() { /bin/bash "$base/bin/auto-update.sh" "${1:-auto}"; }
fails() { if "$@"; then echo "Debía fallar: $*" >&2; exit 1; fi; }
reset() { for log in builds runs notices calls launchctl; do : > "$HOME/$log"; done; rm -f "$HOME/started"; }
builds() { grep -c '^build$' "$HOME/builds" || true; }
installed_commit() { /usr/libexec/PlistBuddy -c 'Print :ReN4Commit' "$target/Contents/Info.plist"; }
says() { grep -q "$1" "$HOME/notices"; }

echo "Firma A" > "$HOME/identities"
echo 999 > "$HOME/idle"
reset

# main without the updater, then with it. The build script is a stub; everything else is the real thing.
git init --quiet -b main "$HOME/remote"
merge first "Firma A"
fails /bin/bash auto-update.sh enable 2>/dev/null
make_app "$target" old "Firma A"
fails /bin/bash auto-update.sh enable 2>/dev/null
[ ! -s "$HOME/launchctl" ]
mkdir -p "$HOME/remote/tools/macos"
cp signing.sh install-app.sh auto-update.sh "$HOME/remote/tools/macos/"
echo 'exit 0' | tee "$HOME/remote/tools/macos/test-install.sh" > "$HOME/remote/tools/macos/test-auto-update.sh"
cat > "$HOME/remote/tools/macos/build-app.sh" <<'STUB'
root="$(cd "$(dirname "$0")/../.." && pwd)"
[ -n "$REN4_SIGN_IDENTITY" ] || exit 1
mkdir -p "$root/artifacts"
cp -R "$HOME/next.app" "$root/artifacts/ren4.app"
/usr/libexec/PlistBuddy -c "Add :ReN4Commit string $(git -C "$root" rev-parse HEAD)" "$root/artifacts/ren4.app/Contents/Info.plist"
STUB
merge v1 "Firma A"

/bin/bash auto-update.sh enable > /dev/null
[ "$(tail -1 "$HOME/launchctl")" = bootstrap ]
plutil -lint "$HOME/Library/LaunchAgents/"*.actualizador.plist > /dev/null

# `check` prepares it and leaves everything as it was.
auto check > /dev/null
[ "$(installed_version)" = old ]
[ ! -s "$HOME/calls" ] && [ ! -s "$HOME/notices" ]

# While the Mac is in use it waits, and does not build again.
echo 5 > "$HOME/idle"
auto; auto
[ "$(installed_version)" = old ]
[ "$(builds)" = 1 ]
[ "$(grep -c 'está lista' "$base/actualizaciones.log")" = 1 ]
echo 999 > "$HOME/idle"
auto
[ "$(installed_version)" = v1 ]
[ "$(installed_commit)" = "$(remote rev-parse HEAD)" ]
says "se actualizó"
# The trial run used its own data folder.
fails grep -q "Application Support" "$HOME/runs"

# Nothing new: no build and no restart. The same when only documents or tests changed.
reset
auto
merge v1 "Firma A" docs/nota.md
merge v1 "Firma A" tests/Prueba.cs
merge v1 "Firma A" README.md
auto
[ "$(builds)" = 0 ] && [ ! -s "$HOME/calls" ] && [ ! -s "$HOME/notices" ]
[ "$(installed_version)" = v1 ]

# A failed build or test: reported once, not retried until main moves or someone asks.
for stage in build test publish-start; do
  reset
  version=v2
  case "$stage" in build | test) : > "$HOME/fail-$stage" ;; *) version=crash ;; esac
  merge "$version" "Firma A"
  fails auto; auto
  [ "$(installed_version)" = v1 ]
  [ "$(builds)" = 1 ] && [ "$(wc -l < "$HOME/notices")" -eq 1 ] && [ ! -s "$HOME/calls" ]
  rm -f "$HOME/fail-$stage"
done
says "no arrancó"
make_app "$HOME/next.app" v2 "Firma A"
auto now > /dev/null
[ "$(installed_version)" = v2 ]

# Built with another signature, or without one.
for signature in "Firma B" ""; do
  reset
  merge v3 "$signature"
  fails auto
  says "firmada de otra forma"
  [ "$(installed_version)" = v2 ] && [ ! -s "$HOME/calls" ]
done

# The certificate expired: it does not even build. Once renewed under the same name, it goes on.
reset
: > "$HOME/identities"
merge v4 "Firma A"
fails auto
says "certificado vigente"
[ "$(builds)" = 0 ] && [ "$(installed_version)" = v2 ]
echo "Firma A" > "$HOME/identities"
auto now > /dev/null
[ "$(installed_version)" = v4 ]

# The new version does not stay up: the installer puts the old one back.
reset
merge broken "Firma A"
fails auto
says "se restauró la anterior"
[ "$(installed_version)" = v4 ]

# A version installed by hand stays until the next merge.
reset
make_app "$target" by-hand "Firma A"
auto
[ "$(installed_version)" = by-hand ]
merge v5 "Firma A"
auto
[ "$(installed_version)" = v5 ]

# Without a network it stays quiet, and status tells.
reset
mv "$HOME/remote" "$HOME/away"
fails auto; fails auto
[ ! -s "$HOME/notices" ]
[[ "$(auto status)" == *"No se puede consultar"* ]]
mv "$HOME/away" "$HOME/remote"

# Never two at once.
merge v6 "Firma A"
lockf -k "$base/lock" /bin/bash -c '/bin/bash "$1" auto; ! /bin/bash "$1" now 2>/dev/null' - "$base/bin/auto-update.sh"
[ "$(installed_version)" = v5 ]
auto
[ "$(installed_version)" = v6 ]
[[ "$(auto status)" == *"Versión instalada: $(remote rev-parse --short HEAD)"* ]]

auto disable > /dev/null
[ -z "$(ls "$HOME/Library/LaunchAgents")" ]
[ "$(tail -1 "$HOME/launchctl")" = bootout ]
[ "$(installed_version)" = v6 ]
echo "Actualizador: correcto"
