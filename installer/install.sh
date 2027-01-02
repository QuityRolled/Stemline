#!/usr/bin/env bash
# Stemline Linux installer wrapper: starts the bundled Rust setup binary.
# Usage: ./install.sh [--silent] [--dir <folder>] [--no-shortcuts] [--no-launch] [--lang en|tr]
# © 2027-2028 QuityRolled
set -euo pipefail

DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SETUP="$DIR/stemline-setup"

if [ ! -x "$SETUP" ]; then
    chmod +x "$SETUP" 2>/dev/null || true
fi
if [ ! -x "$SETUP" ]; then
    echo "stemline-setup binary was not found in $DIR" >&2
    exit 1
fi

exec "$SETUP" "$@"
