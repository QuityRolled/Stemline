#!/usr/bin/env bash
# Packages the Linux app + Rust setup binary as tar.gz (VokalEdit-style installer)
# and as a .deb package. Run from the repository root:
#   bash installer/build-linux-package.sh dist/linux/Stemline installer/target/release/stemline-setup dist
# © 2027-2028 QuityRolled
set -euo pipefail

APP_BINARY="${1:-dist/linux/Stemline}"
SETUP_BINARY="${2:-installer/target/release/stemline-setup}"
DIST_DIR="${3:-dist}"

if [ ! -f "$APP_BINARY" ]; then echo "App binary not found: $APP_BINARY" >&2; exit 1; fi
if [ ! -f "$SETUP_BINARY" ]; then echo "Setup binary not found: $SETUP_BINARY" >&2; exit 1; fi

VERSION="$(awk -F'"' '/^version = / { print $2; exit }' installer/Cargo.toml)"
VERSION="${VERSION:-1.5.0}"
STAGE="$DIST_DIR/Stemline-linux-x64"
rm -rf "$STAGE"
mkdir -p "$STAGE"

cp "$APP_BINARY" "$STAGE/Stemline"
cp "$SETUP_BINARY" "$STAGE/stemline-setup"
cp installer/install.sh "$STAGE/install.sh"
cp src/Stemline.App/Assets/se-256.png "$STAGE/se-256.png"
cp LICENSE "$STAGE/LICENSE"
cp README.md "$STAGE/README.md"
chmod +x "$STAGE/Stemline" "$STAGE/stemline-setup" "$STAGE/install.sh"

TARBALL="$DIST_DIR/Stemline-linux-x64.tar.gz"
tar -C "$DIST_DIR" -czf "$TARBALL" "Stemline-linux-x64"

# .deb package
DEB_ROOT="$DIST_DIR/deb-root"
rm -rf "$DEB_ROOT"
mkdir -p "$DEB_ROOT/DEBIAN" \
         "$DEB_ROOT/usr/lib/stemline" \
         "$DEB_ROOT/usr/bin" \
         "$DEB_ROOT/usr/share/applications" \
         "$DEB_ROOT/usr/share/icons/hicolor/256x256/apps" \
         "$DEB_ROOT/usr/share/doc/stemline"
cp "$APP_BINARY" "$DEB_ROOT/usr/lib/stemline/Stemline"
cp src/Stemline.App/Assets/se-256.png "$DEB_ROOT/usr/lib/stemline/se-256.png"
cp src/Stemline.App/Assets/se-256.png "$DEB_ROOT/usr/share/icons/hicolor/256x256/apps/stemline.png"
cp LICENSE "$DEB_ROOT/usr/share/doc/stemline/copyright"
cp README.md "$DEB_ROOT/usr/share/doc/stemline/README.md"
ln -s /usr/lib/stemline/Stemline "$DEB_ROOT/usr/bin/stemline"

cat > "$DEB_ROOT/usr/share/applications/stemline.desktop" <<'EOF'
[Desktop Entry]
Type=Application
Name=Stemline
Comment=Preset-based vocal separation with the MVSep API
Exec=/usr/lib/stemline/Stemline %f
Icon=stemline
Terminal=false
Categories=AudioVideo;Audio;Music;
EOF

cat > "$DEB_ROOT/DEBIAN/control" <<EOF
Package: stemline
Version: $VERSION
Section: sound
Priority: optional
Architecture: amd64
Maintainer: QuityRolled
Installed-Size: $(du -sk "$DEB_ROOT/usr" | awk '{print $1}')
Depends: libc6, libfontconfig1, libfreetype6, libx11-6, libice6, libsm6, libgl1
Description: Stemline - preset-based vocal separation with the MVSep API
 Dark-themed desktop app for MVSep vocal/instrumental separation with presets and a visual preset graph editor.
EOF

DEB="$DIST_DIR/Stemline-linux-amd64.deb"
dpkg-deb --build --root-owner-group "$DEB_ROOT" "$DEB" >/dev/null
rm -rf "$DEB_ROOT"

echo "Built $TARBALL and $DEB (version $VERSION)"
ls -lh "$TARBALL" "$DEB" | awk '{print $5, $9}'
