# Sourced by build-app.sh, install-app.sh and auto-update.sh.
# macOS remembers a permission together with the designated requirement of the app that got it. A new version
# keeps the permission only if it meets that same requirement, so that is what these functions compare.

# Prints the requirement of a signed app. Prints nothing for ad hoc signatures: theirs is tied to one exact build.
designated_requirement() {
  codesign -d --requirements - "$1" 2>/dev/null | sed -n 's/^designated => //p'
}

# keeps_permissions <installed.app> <new.app>
# An ad hoc installed app has no permissions worth keeping, so anything may replace it.
keeps_permissions() {
  local installed
  installed="$(designated_requirement "$1")"
  [ -n "$installed" ] || return 0
  [ "$(designated_requirement "$2")" = "$installed" ] && codesign --verify --strict -R="$installed" "$2" 2>/dev/null
}

# Prints the fingerprint of the valid keychain identity that signs like this app: its own certificate or, once that
# one expires, a renewed one with the same name. Prints nothing when there is none.
signing_identity_of() {
  local folder leaf name
  [ -n "$(designated_requirement "$1")" ] || return 0
  folder="$(mktemp -d)"
  codesign -d --extract-certificates="$folder/cert" "$1" 2>/dev/null
  leaf="$(shasum "$folder/cert0" 2>/dev/null | awk '{ print toupper($1) }')"
  rm -rf "$folder"
  name="$(codesign -dvv "$1" 2>&1 | awk '/^Authority=/ && !found { sub(/^Authority=/, ""); print; found = 1 }')"
  [ -n "$name" ] || return 0
  security find-identity -v -p codesigning | awk -v leaf="$leaf" -v name="\"$name\"" '
    $2 == leaf { exact = $2 }
    index($0, name) && !renewed { renewed = $2 }
    END { if (exact) print exact; else if (renewed) print renewed }'
}

# Prints the commit an app was built from, with "-dirty" when there were uncommitted changes.
commit_of() {
  /usr/libexec/PlistBuddy -c 'Print :ReN4Commit' "$1/Contents/Info.plist" 2>/dev/null || true
}
