#!/bin/bash
# Exercise upgrades without running reN4 or contacting launchd.
set -euo pipefail
cd "$(dirname "$0")"
HOME="$(mktemp -d)"
export HOME
trap 'rm -rf "$HOME"' EXIT
export PATH="$HOME/bin:$PATH"
source_app="$HOME/build/ren4.app"
target="$HOME/Applications/ren4.app"
mkdir -p "$HOME/bin" "$source_app/Contents/MacOS"
cp Info.plist "$source_app/Contents/"
cat > "$HOME/bin/codesign" <<'SH'
#!/bin/bash
exit "${VERIFY_EXIT:-0}"
SH
cat > "$source_app/Contents/MacOS/ren4" <<'SH'
#!/bin/bash
version="$(cat "$(dirname "$0")/version")"
echo "$version $2" >> "$HOME/calls"
if [ "$2" = status ]; then
  echo "${STATE:-en ejecución}"
elif [ "$2" = start ] && [ "$version" = broken ]; then
  exit 7
fi
SH
chmod +x "$HOME/bin/codesign" "$source_app/Contents/MacOS/ren4"

install_version() {
  echo "$1" > "$source_app/Contents/MacOS/version"
  /bin/bash install-app.sh "$source_app" io.github.alvarezelias.ren4
}

install_version original
if /bin/bash install-app.sh "$HOME/missing.app" io.github.alvarezelias.ren4 2>/dev/null; then exit 1; fi
[ "$(cat "$target/Contents/MacOS/version")" = original ]
if VERIFY_EXIT=3 install_version unsigned; then exit 1; fi
[ ! -e "$HOME/calls" ]
[ "$(cat "$target/Contents/MacOS/version")" = original ]

if install_version broken; then exit 1; fi
[ "$(cat "$target/Contents/MacOS/version")" = original ]
[ "$(cat "$HOME/calls")" = $'original status\noriginal stop\nbroken start\noriginal start' ]

: > "$HOME/calls"
install_version updated
[ "$(cat "$HOME/calls")" = $'original status\noriginal stop\nupdated start' ]

: > "$HOME/calls"
STATE=detenido install_version stopped
[ "$(cat "$HOME/calls")" = 'updated status' ]
[ "$(cat "$target/Contents/MacOS/version")" = stopped ]
[ -z "$(find "$HOME/Applications" -name '.ren4.*')" ]
