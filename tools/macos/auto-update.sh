#!/bin/bash
# Keeps ~/Applications/ren4.app up to date with origin/main, from its own clone of the repository.
#
#   tools/macos/auto-update.sh enable    clone, install the LaunchAgent and do a first check
#   tools/macos/auto-update.sh disable   remove the LaunchAgent; reN4 stays as it is
#   tools/macos/auto-update.sh status    what is installed and how the last update went
#   tools/macos/auto-update.sh now       update without waiting, also after a failed attempt
#   tools/macos/auto-update.sh check     build and test main without installing it
#
# The agent runs `auto` every few minutes. It only acts when main moves, so a version installed by hand stays until
# the next merge and a broken main is tried once. See docs/app-macos.md.
set -uo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
. "$here/signing.sh"

bundle_id="io.github.alvarezelias.ren4"
label="$bundle_id.actualizador"
base="${REN4_UPDATE_HOME:-$HOME/Library/Application Support/reN4-actualizador}"
target="$HOME/Applications/ren4.app"
plist="$HOME/Library/LaunchAgents/$label.plist"
repo="$base/repo"
ready="$base/lista/ren4.app"
handled="$base/revisado"
result="$base/ultimo-resultado"
offline="$base/sin-conexion"
history="$base/actualizaciones.log"
details="$base/ultima-compilacion.log"
idle_needed="${REN4_UPDATE_IDLE_SECONDS:-120}"
interval=300
mode=""

export GIT_TERMINAL_PROMPT=0 DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
# No build process may outlive the update.
export MSBUILDDISABLENODEREUSE=1 UseSharedCompilation=false
# This choice belongs to a person installing by hand, never to an unattended update.
unset REN4_ACCEPT_NEW_SIGNATURE

die() {
  echo "$*" >&2
  exit 1
}

# The agent repeats itself every few minutes: the same message is written only once.
report() {
  if [ "$(cut -f2- "$result" 2>/dev/null)" != "$1" ]; then
    printf '%s  %s\n' "$(date '+%Y-%m-%d %H:%M:%S')" "$1" >> "$history"
    printf '%s\t%s\n' "$(date '+%Y-%m-%d %H:%M')" "$1" > "$result"
  fi
  [ "$mode" = auto ] || echo "$1"
}

notify() {
  [ "$mode" != check ] || return 0
  osascript -e 'on run argv' -e 'display notification (item 1 of argv) with title "reN4"' -e 'end run' "$1" >/dev/null 2>&1 || true
}

mark_handled() {
  [ "$mode" = check ] || echo "$main" > "$handled"
}

fail() {
  mark_handled
  report "$1"
  notify "$1"
  return 1
}

short() { echo "${1:0:7}"; }

in_repo() { git -C "$repo" "$@"; }

# True when installing main would not change the app: it is already in, or only documents and tests changed.
already_installed() {
  local installed
  installed="$(commit_of "$target")"
  [ -n "$installed" ] && in_repo cat-file -e "$installed^{commit}" 2>/dev/null || return 1
  in_repo merge-base --is-ancestor "$main" "$installed" ||
    in_repo diff --quiet "$installed" "$main" -- . ':(exclude)docs' ':(exclude)tests' ':(exclude).claude' ':(exclude,glob)*.md'
}

step() {
  local name="$1"
  shift
  printf '\n== %s\n' "$name" >> "$details"
  timeout 1200 "$@" >> "$details" 2>&1 9>&- && return 0
  fail "La versión $(short "$main") no pasó este paso: $name. Sigue instalada la anterior. Detalle: $details"
}

# Runs the new app with an empty data folder, another port and without the device.
starts_up() {
  local folder port pid attempt ok=1
  folder="$(mktemp -d)"
  port=$((40000 + RANDOM % 7000))
  REN4_HOME="$folder/datos" "$1/Contents/MacOS/ren4" run --offline --no-browser --port "$port" &
  pid=$!
  for ((attempt = 0; attempt < 120; attempt++)); do
    kill -0 "$pid" 2>/dev/null || break
    if curl -fs -o /dev/null --max-time 5 "http://127.0.0.1:$port/"; then
      kill -0 "$pid" 2>/dev/null && ok=0
      break
    fi
    sleep 0.25
  done
  kill "$pid" 2>/dev/null
  wait "$pid" 2>/dev/null
  rm -rf "$folder"
  return "$ok"
}

prepare() {
  local identity built="$repo/artifacts/ren4.app" dotnet="${DOTNET:-/opt/homebrew/bin/dotnet}" scratch
  : > "$details"
  if [ -z "$(designated_requirement "$target")" ]; then
    fail "La app instalada no tiene una firma estable. Instálala una vez a mano con una identidad de firma (docs/app-macos.md)."
    return 1
  fi
  identity="$(signing_identity_of "$target")"
  if [ -z "$identity" ]; then
    fail "No hay un certificado vigente que firme como la app instalada, así que no se actualizó: macOS te pediría los permisos otra vez. Renueva el certificado en Xcode (docs/app-macos.md)."
    return 1
  fi

  rm -rf "$base/lista"
  scratch="$(mktemp -d)"
  export REN4_HOME="$scratch"
  cd "$repo" || return 1
  step "descargar el código" git checkout --quiet --force --detach "$main" &&
    step "limpiar la copia" git clean -ffdxq &&
    step "restaurar paquetes" "$dotnet" restore ReN4.slnx --source "${REN4_NUGET_SOURCE:-$HOME/.nuget/packages}" &&
    step "compilar" "$dotnet" build ReN4.slnx --no-restore &&
    step "pasar los tests" "$dotnet" test ReN4.slnx --no-build &&
    step "probar el instalador" /bin/bash tools/macos/test-install.sh &&
    step "probar el actualizador" /bin/bash tools/macos/test-auto-update.sh &&
    step "armar y firmar la app" env REN4_SIGN_IDENTITY="$identity" /bin/bash tools/macos/build-app.sh
  local built_ok=$?
  unset REN4_HOME
  rm -rf "$scratch"
  [ "$built_ok" = 0 ] || return 1

  if ! keeps_permissions "$target" "$built"; then
    fail "La versión $(short "$main") quedó firmada de otra forma y no se instaló: macOS te pediría los permisos otra vez."
    return 1
  fi
  printf '\n== arrancar la app nueva aislada\n' >> "$details"
  if [ "$(commit_of "$built")" != "$main" ] || ! starts_up "$built" >> "$details" 2>&1; then
    fail "La versión $(short "$main") no arrancó en la prueba aislada. Sigue instalada la anterior. Detalle: $details"
    return 1
  fi
  mkdir -p "$base/lista"
  mv "$built" "$ready"
}

idle_seconds() {
  ioreg -c IOHIDSystem -r -k HIDIdleTime -d 1 | awk '/"HIDIdleTime"/ && !found { print int($NF / 1000000000); found = 1 }'
}

# The agent runs a copy of these scripts, so a checkout never replaces a script that is running.
adopt_scripts() {
  local name
  mkdir -p "$base/bin"
  for name in signing.sh auto-update.sh; do
    in_repo show "refs/remotes/origin/main:tools/macos/$name" > "$base/bin/.$name" 2>/dev/null || return 1
    mv "$base/bin/.$name" "$base/bin/$name"
  done
}

update() {
  local idle
  [ -d "$repo/.git" ] || die "Falta la copia del repositorio. Usa: tools/macos/auto-update.sh enable"
  if [ ! -d "$target" ]; then
    report "reN4 no está instalado en $target; no hay nada que actualizar."
    return 1
  fi
  if ! in_repo fetch --quiet origin '+refs/heads/main:refs/remotes/origin/main' 2>/dev/null; then
    # Expected without a network. `status` tells since when, in case it never recovers.
    [ -f "$offline" ] || date '+%Y-%m-%d %H:%M' > "$offline"
    [ "$mode" = auto ] || echo "No se pudo consultar el repositorio." >&2
    return 1
  fi
  rm -f "$offline"
  main="$(in_repo rev-parse refs/remotes/origin/main)"
  [ "$mode" != auto ] || [ "$(cat "$handled" 2>/dev/null)" != "$main" ] || return 0

  if already_installed; then
    mark_handled
    report "reN4 está al día: main ($(short "$main")) no trae cambios para la app."
    return 0
  fi

  if [ "$(commit_of "$ready")" != "$main" ]; then
    [ "$mode" = auto ] || echo "Compilando y probando la versión $(short "$main"). Tarda unos minutos."
    prepare || return 1
  fi
  if [ "$mode" = check ]; then
    report "La versión $(short "$main") compila, pasa los tests y conserva la firma. No se instaló."
    return 0
  fi

  idle="$(idle_seconds)"
  if [ "$mode" = auto ] && [ "${idle:-0}" -lt "$idle_needed" ]; then
    report "La versión $(short "$main") está lista. Se instala cuando dejes de usar el Mac un momento."
    return 0
  fi

  printf '\n== instalar\n' >> "$details"
  if ! /bin/bash "$repo/tools/macos/install-app.sh" "$ready" "$bundle_id" >> "$details" 2>&1; then
    fail "No se pudo instalar la versión $(short "$main"); se restauró la anterior. Detalle: $details"
    return 1
  fi
  mark_handled
  rm -rf "$base/lista"
  adopt_scripts || true
  report "reN4 se actualizó a la versión $(short "$main"): $(in_repo log -1 --format=%s "$main")"
  notify "reN4 se actualizó a la versión $(short "$main")."
}

write_agent() {
  mkdir -p "$(dirname "$plist")"
  rm -f "$plist"
  plutil -create xml1 "$plist" &&
    plutil -insert Label -string "$label" "$plist" &&
    plutil -insert AssociatedBundleIdentifiers -json "[\"$bundle_id\"]" "$plist" &&
    plutil -insert ProgramArguments -json '["/bin/bash"]' "$plist" &&
    plutil -insert ProgramArguments -string "$base/bin/auto-update.sh" -append "$plist" &&
    plutil -insert ProgramArguments -string auto -append "$plist" &&
    plutil -insert RunAtLoad -bool true "$plist" &&
    plutil -insert StartInterval -integer "$interval" "$plist" &&
    plutil -insert Nice -integer 10 "$plist" &&
    plutil -insert LimitLoadToSessionType -string Aqua "$plist" &&
    plutil -insert StandardErrorPath -string "$base/agente.log" "$plist"
}

enable() {
  local remote
  [ -d "$target" ] || die "Primero instala reN4: tools/macos/build-app.sh --install"
  [ -n "$(signing_identity_of "$target")" ] ||
    die "La app instalada no tiene una firma estable con un certificado vigente. Resuélvelo antes (docs/app-macos.md)."
  if [ ! -d "$repo/.git" ]; then
    remote="${REN4_UPDATE_REMOTE:-$(git -C "$here" config --get remote.origin.url)}"
    # Anonymous HTTPS: the agent needs no key and cannot push.
    case "$remote" in git@github.com:*) remote="https://github.com/${remote#git@github.com:}" ;; esac
    rm -rf "$repo"
    git clone --quiet --no-checkout --branch main "$remote" "$repo" || die "No se pudo clonar $remote"
  fi
  in_repo fetch --quiet origin '+refs/heads/main:refs/remotes/origin/main' || die "No se pudo consultar el repositorio."
  adopt_scripts || die "main todavía no incluye el actualizador. Fusiónalo a main y vuelve a intentarlo."
  write_agent || die "No se pudo escribir $plist"
  launchctl bootout "gui/$UID/$label" 2>/dev/null
  launchctl enable "gui/$UID/$label"
  # The agent checks as soon as it loads, and needs the lock for that.
  exec 9>&-
  local attempt
  for attempt in 1 2 3 4 5 6; do
    if launchctl bootstrap "gui/$UID" "$plist" 2>/dev/null; then
      echo "Actualización automática activada. Revisa main cada $((interval / 60)) minutos."
      return 0
    fi
    sleep "${REN4_POLL_SECONDS:-1}"
  done
  rm -f "$plist"
  die "macOS no pudo iniciar el actualizador."
}

disable() {
  launchctl bootout "gui/$UID/$label" 2>/dev/null
  rm -f "$plist"
  echo "Actualización automática desactivada. reN4 sigue instalado como está."
  echo "Para borrar también la copia del repositorio y el registro, elimina la carpeta: $base"
}

status() {
  local installed folder expires
  installed="$(commit_of "$target")"
  echo "Actualización automática: $([ -f "$plist" ] && echo activada || echo desactivada)"
  if [ -n "$installed" ] && [ -d "$repo/.git" ] && in_repo cat-file -e "$installed^{commit}" 2>/dev/null; then
    echo "Versión instalada: $(in_repo log -1 --date=short --format='%h (%ad) %s' "$installed")"
  else
    echo "Versión instalada: ${installed:-sin commit registrado}"
  fi
  [ ! -d "$repo/.git" ] || echo "Último main visto: $(in_repo log -1 --date=short --format='%h (%ad) %s' refs/remotes/origin/main)"
  [ ! -f "$offline" ] || echo "No se puede consultar el repositorio desde: $(cat "$offline")"
  [ ! -f "$result" ] || echo "Último resultado: $(sed $'s/\t/  /' "$result")"
  folder="$(mktemp -d)"
  if codesign -d --extract-certificates="$folder/cert" "$target" 2>/dev/null; then
    expires="$(openssl x509 -inform der -in "$folder/cert0" -noout -enddate 2>/dev/null | cut -d= -f2)"
    expires="$(LC_ALL=C date -j -f '%b %e %T %Y %Z' "$expires" '+%Y-%m-%d' 2>/dev/null)"
    [ -z "$expires" ] || echo "El certificado de firma vence: $expires"
  fi
  rm -rf "$folder"
  echo "Registro: $history"
}

# One update at a time. The kernel drops the lock if the process dies.
lock() {
  exec 9> "$base/lock"
  lockf -s -t "$1" 9
}

main() {
  case "${1:-}" in
    auto | now | check)
      mode="$1"
      mkdir -p "$base"
      if ! lock 0; then
        [ "$mode" = auto ] || die "Ya hay una actualización en curso."
        exit 0
      fi
      update
      ;;
    enable | disable)
      mkdir -p "$base"
      lock 0 || echo "Hay una actualización en curso; espero a que termine."
      lock 1800 || die "La actualización en curso no termina. Vuelve a intentarlo más tarde."
      "$1"
      ;;
    status) status ;;
    *) die "Uso: $0 <enable|disable|status|now|check>" ;;
  esac
}

main "$@"; exit
