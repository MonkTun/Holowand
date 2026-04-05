#!/bin/bash
# Builds the WandBLE native CoreBluetooth plugin for Unity (macOS).
# Run this after modifying WandBLE.m.

set -e
SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"

clang -dynamiclib \
    -fobjc-arc \
    -framework CoreBluetooth \
    -framework Foundation \
    -arch arm64 \
    -mmacosx-version-min=10.15 \
    -o "$SCRIPT_DIR/WandBLE.bundle" \
    "$SCRIPT_DIR/WandBLE.m"

echo "✓ Built WandBLE.bundle ($(file -b "$SCRIPT_DIR/WandBLE.bundle"))"
