#!/bin/bash
# Copies the parts of three.js the 3D view uses into the editor. Run it only to change the version:
# the copied files are committed, so building and running reN4 needs neither Node nor the network.
set -euo pipefail

VERSION="0.188.0"
SHA512="GaivmqgAanchd5Jcw3qV2BY6HwWjkJsYDIuG7MHFNAiVFqrJJjgUtZR+wfCNNIfoWb7pFGcI5nywzfeyvCamYg=="

root="$(cd "$(dirname "$0")/../.." && pwd)"
target="$root/src/ReN4.Web/wwwroot/lib/three"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

curl -sSfo "$work/three.tgz" "https://registry.npmjs.org/three/-/three-$VERSION.tgz"
if [[ "$(openssl dgst -sha512 -binary "$work/three.tgz" | base64)" != "$SHA512" ]]; then
  echo "El archivo de three.js $VERSION no coincide con el hash esperado." >&2
  exit 1
fi
tar xzf "$work/three.tgz" -C "$work"
package="$work/package"

mkdir -p "$target"
cp "$package/LICENSE" "$package/build/three.core.js" "$package/build/three.module.js" "$target/"
for file in controls/OrbitControls environments/RoomEnvironment loaders/GLTFLoader utils/BufferGeometryUtils utils/SkeletonUtils; do
  # The page has no import map (the CSP forbids inline scripts), so bare imports become relative paths.
  sed -e "s#from 'three';#from './three.module.js';#" -e "s#from '\.\./utils/#from './#" \
    "$package/examples/jsm/$file.js" > "$target/$(basename "$file").js"
done
echo "three.js $VERSION copiado en ${target#"$root"/}"
