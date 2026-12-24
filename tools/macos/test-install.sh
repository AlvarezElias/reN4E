#!/bin/bash
# Exercise upgrades without running reN4 or contacting launchd.
set -euo pipefail
cd "$(dirname "$0")"
macos="$PWD"
. ./test-support.sh
source_app="$HOME/build/ren4.app"

install_version() {
  make_app "$source_app" "$1" "${2-Firma A}"
  rm -f "$HOME/started"
  : > "$HOME/calls"
  /bin/bash install-app.sh "$source_app" io.github.alvarezelias.ren4
}
calls() { cat "$HOME/calls"; }

install_version original
if /bin/bash install-app.sh "$HOME/missing.app" io.github.alvarezelias.ren4 2>/dev/null; then exit 1; fi
[ "$(installed_version)" = original ]
if VERIFY_EXIT=3 install_version unsigned; then exit 1; fi
[ -z "$(calls)" ]
[ "$(installed_version)" = original ]

# Another signature, or none, never replaces a signed app and never stops the service.
if install_version other-identity "Firma B" 2>/dev/null; then exit 1; fi
[ -z "$(calls)" ]
if install_version ad-hoc "" 2>/dev/null; then exit 1; fi
[ -z "$(calls)" ]
[ "$(installed_version)" = original ]

# launchd refuses to start it.
if install_version stuck; then exit 1; fi
[ "$(installed_version)" = original ]
[ "$(calls)" = $'original status\noriginal stop\nstuck start\nstuck stop\noriginal start' ]

# It starts, but does not stay up.
if install_version broken 2>/dev/null; then exit 1; fi
[ "$(installed_version)" = original ]
[ "$(calls)" = $'original status\noriginal stop\nbroken start\nbroken stop\noriginal start' ]

install_version updated
[ "$(calls)" = $'original status\noriginal stop\nupdated start' ]

STATE=detenido install_version stopped
[ "$(calls)" = 'updated status' ]
[ "$(installed_version)" = stopped ]

# A person can accept the change, and an ad hoc app can always move to a stable signature.
STATE=detenido REN4_ACCEPT_NEW_SIGNATURE=1 install_version accepted ""
[ "$(installed_version)" = accepted ]
STATE=detenido install_version signed-again "Firma B"
[ "$(installed_version)" = signed-again ]
[ -z "$(find "$HOME/Applications" -name '.ren4.*')" ]
echo "Instalador: correcto"
