#!/bin/bash
# Builds "Chat Bar.app". Needs only the Swift Command Line Tools.
#   ./build-app.sh            build into this folder
#   ./build-app.sh --install  build, then install to /Applications and start it
set -euo pipefail
cd "$(dirname "$0")"

BUNDLE="Chat Bar.app"
BUNDLE_ID="com.local.chatbar"
INSTALLED="/Applications/${BUNDLE}"

echo "[1/3] Compiling for Apple silicon and Intel"
BINS=()
for ARCH in arm64 x86_64; do
    BUILD=(swift build -c release --triple "${ARCH}-apple-macosx14.0" --scratch-path ".build/${ARCH}")
    "${BUILD[@]}"
    BINS+=("$("${BUILD[@]}" --show-bin-path)/ChatBar")
done

echo "[2/3] Assembling and signing ${BUNDLE}"
rm -rf "${BUNDLE}"
mkdir -p "${BUNDLE}/Contents/MacOS" "${BUNDLE}/Contents/Resources"
lipo -create "${BINS[@]}" -output "${BUNDLE}/Contents/MacOS/ChatBar"
cp Info.plist "${BUNDLE}/Contents/Info.plist"
cp AppIcon.icns "${BUNDLE}/Contents/Resources/AppIcon.icns"
codesign --force --sign - "${BUNDLE}"

if [[ "${1:-}" != "--install" ]]; then
    echo "[3/3] Built: $(pwd)/${BUNDLE}"
    exit 0
fi

echo "[3/3] Installing"
if [[ -d "${INSTALLED}" ]]; then
    # The old grant is tied to the old build's signature: it would still look switched on
    # in System Settings but no longer work. Clear it so macOS asks again. This has to run
    # while the old copy is still installed, because tccutil looks the app up by bundle ID.
    tccutil reset Accessibility "${BUNDLE_ID}" || true
    # Wait for the old copy to quit, or "open" would only bring it to the front.
    pkill -f "${INSTALLED}/Contents/MacOS/ChatBar" || true
    for _ in {1..25}; do
        pgrep -f "${INSTALLED}/Contents/MacOS/ChatBar" >/dev/null || break
        sleep 0.2
    done
    rm -rf "${INSTALLED}"
fi
mv "${BUNDLE}" "${INSTALLED}"
open "${INSTALLED}"
echo "Installed and started: ${INSTALLED}"
