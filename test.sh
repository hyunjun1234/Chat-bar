#!/bin/bash
# Runs the state and icon tests with Command Line Tools only.
# Usage: ./test.sh [folder to write enlarged icons into]
set -euo pipefail
cd "$(dirname "$0")"

TEST_DIR="$(mktemp -d "${TMPDIR:-/tmp}/chatbar-tests.XXXXXX")"
trap 'rm -rf "$TEST_DIR"' EXIT

swiftc \
    Sources/ChatBar/ChatState.swift \
    Sources/ChatBar/StatusIcon.swift \
    Tests/ChatStateTests.swift \
    -o "$TEST_DIR/ChatStateTests"
"$TEST_DIR/ChatStateTests" "$@"
