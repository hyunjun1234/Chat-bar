#!/bin/bash
# Builds ChatBar.dmg: the app next to a shortcut to the Applications folder.
set -euo pipefail
cd "$(dirname "$0")"

./build-app.sh
codesign --verify --strict "Chat Bar.app"

WORK="$(mktemp -d "${TMPDIR:-/tmp}/chatbar-dmg.XXXXXX")"
trap 'rm -rf "${WORK}"' EXIT
mkdir "${WORK}/payload"
mv "Chat Bar.app" "${WORK}/payload/"
ln -s /Applications "${WORK}/payload/Applications"

hdiutil create -quiet -volname "Chat Bar" -srcfolder "${WORK}/payload" -format UDZO "${WORK}/ChatBar.dmg"
hdiutil verify -quiet "${WORK}/ChatBar.dmg"
mv -f "${WORK}/ChatBar.dmg" ChatBar.dmg
echo "Built: $(pwd)/ChatBar.dmg"
