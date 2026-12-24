# Sourced by the tests in this folder. Replaces HOME with a temporary folder and every tool that would reach the
# keychain, launchd or the screen with a fake one. An app's "signature" is the text in Contents/signature.
unset REN4_UPDATE_HOME REN4_UPDATE_REMOTE REN4_SIGN_IDENTITY REN4_ACCEPT_NEW_SIGNATURE DOTNET
HOME="$(mktemp -d)"
export HOME
trap 'rm -rf "$HOME"' EXIT
set -E
trap 'echo "Falló $0, línea $LINENO" >&2' ERR
export PATH="$HOME/bin:$PATH" REN4_POLL_SECONDS=0
target="$HOME/Applications/ren4.app"
mkdir -p "$HOME/bin"

cat > "$HOME/bin/codesign" <<'FAKE'
#!/bin/bash
app="${!#}"
signature="$(cat "$app/Contents/signature" 2>/dev/null)"
case "$*" in
  *--extract-certificates=*)
    for argument in "$@"; do
      case "$argument" in --extract-certificates=*) echo "$signature" > "${argument#*=}0" ;; esac
    done ;;
  *--requirements*) [ -z "$signature" ] || echo "designated => $signature" ;;
  *-dvv*) echo "Authority=$signature" >&2; echo "Authority=Root" >&2 ;;
  *-R=*) for argument in "$@"; do case "$argument" in -R=*) [ "${argument#-R=}" = "$signature" ]; exit ;; esac; done ;;
  *--verify*) exit "${VERIFY_EXIT:-0}" ;;
esac
FAKE

# The keychain holds one identity per line of ~/identities.
cat > "$HOME/bin/security" <<'FAKE'
#!/bin/bash
while read -r name; do
  echo "  1) $(echo "$name" | shasum | awk '{ print toupper($1) }') \"$name\""
done < "$HOME/identities"
FAKE

# make_app <folder> <version> <signature>: the version "broken" starts and dies; "stuck" cannot be started.
make_app() {
  rm -rf "$1"
  mkdir -p "$1/Contents/MacOS"
  cp "$macos/Info.plist" "$1/Contents/"
  echo "$2" > "$1/Contents/MacOS/version"
  printf '%s' "$3" > "$1/Contents/signature"
  cat > "$1/Contents/MacOS/ren4" <<'FAKE'
#!/bin/bash
version="$(cat "$(dirname "$0")/version")"
if [ "$1" = run ]; then
  echo "$version run $REN4_HOME" >> "$HOME/runs"
  [ "$version" != crash ] || exit 1
  exec sleep 30
fi
[ "$2" = status ] && [ -e "$HOME/started" ] || echo "$version $2" >> "$HOME/calls"
case "$2" in
  status)
    if [ "$version" = broken ]; then echo "cargado, sin proceso"; else echo "${STATE:-en ejecución (PID 42)}"; fi ;;
  start)
    : > "$HOME/started"
    [ "$version" != stuck ] || exit 7 ;;
  stop) rm -f "$HOME/started" ;;
esac
FAKE
  chmod +x "$1/Contents/MacOS/ren4"
}

installed_version() { cat "$target/Contents/MacOS/version"; }
chmod +x "$HOME/bin/"*
