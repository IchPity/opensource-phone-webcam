#!/bin/bash
# Signs the Android app with the key of this project, instead of the one for tests that the build uses.
# Usage: KEYSTORE=<key store in base64> PASSWORD=<its password> sign-apk.sh <input.apk> <output.apk>
set -euo pipefail

tools=$(find "$ANDROID_HOME/build-tools" -mindepth 1 -maxdepth 1 | sort -V | tail -n 1)
keystore=$(mktemp)
trap 'rm -f "$keystore"' EXIT
base64 --decode <<< "$KEYSTORE" > "$keystore"

"$tools/apksigner" sign --ks "$keystore" --ks-pass env:PASSWORD --out "$2" "$1"
rm -f "$2.idsig"

"$tools/zipalign" -c -P 16 4 "$2"
certificates=$("$tools/apksigner" verify --print-certs "$2")
echo "$certificates"
if grep -q 'CN=Android Debug' <<< "$certificates"; then
  echo '::error::The app is signed with the key for tests.'
  exit 1
fi
