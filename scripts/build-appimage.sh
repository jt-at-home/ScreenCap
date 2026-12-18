#!/usr/bin/env bash
# Builds a self-contained AppImage of ScreenCap for x86_64 Linux.
#
# Usage:
#   ./scripts/build-appimage.sh
#   APPIMAGETOOL=/path/to/appimagetool ./scripts/build-appimage.sh
#
# The result is written to dist/ScreenCap-<version>-x86_64.AppImage.
set -euo pipefail

cd "$(dirname "$0")/.."
ROOT=$(pwd)

BUILD_DIR="$ROOT/.build/appimage"
APPDIR="$BUILD_DIR/AppDir"
TOOLS_DIR="$ROOT/.build/tools"
DIST_DIR="$ROOT/dist"
ARCH="x86_64"
APP_NAME="ScreenCap"

VERSION=$(sed -n 's:.*<Version>\([^<]*\)</Version>.*:\1:p' Directory.Build.props | head -n1)
VERSION=${VERSION:-1.0.0}
OUTPUT="$DIST_DIR/$APP_NAME-$VERSION-$ARCH.AppImage"

require_command() {
    command -v "$1" >/dev/null 2>&1 || {
        echo "error: '$1' is required but was not found in PATH" >&2
        exit 1
    }
}

require_command dotnet
require_command mksquashfs
require_command curl

if [ ! -f packaging/screencap.png ] || [ ! -f packaging/screencap.desktop ]; then
    echo "error: packaging/ is missing its desktop entry or icon" >&2
    exit 1
fi

if command -v desktop-file-validate >/dev/null 2>&1; then
    desktop-file-validate packaging/screencap.desktop
fi

echo "==> Publishing ScreenCap $VERSION (self-contained, linux-$ARCH)"
# A stale incremental Release build can retain local PDB paths inside the
# assemblies, so publish from a clean tree.
rm -rf src/*/bin src/*/obj
rm -rf "$APPDIR"
mkdir -p \
    "$APPDIR/usr/bin" \
    "$APPDIR/usr/lib/screencap" \
    "$APPDIR/usr/share/applications" \
    "$APPDIR/usr/share/icons/hicolor/256x256/apps"

DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 dotnet publish \
    src/ScreenCap.App/ScreenCap.App.csproj \
    -c Release \
    -r linux-x64 \
    --self-contained true \
    -p:Version="$VERSION" \
    -p:DebugType=None \
    -p:DebugSymbols=false \
    -p:ContinuousIntegrationBuild=true \
    -o "$APPDIR/usr/lib/screencap"

# Debug symbols are development-only and are not needed at runtime.
find "$APPDIR/usr/lib/screencap" -type f -name '*.pdb' -delete
rm -f "$APPDIR/usr/lib/screencap/createdump"

if [ ! -x "$APPDIR/usr/lib/screencap/ScreenCap" ]; then
    echo "error: publish did not produce an executable ScreenCap" >&2
    exit 1
fi

ln -s ../lib/screencap/ScreenCap "$APPDIR/usr/bin/ScreenCap"

install -m 0755 packaging/AppRun "$APPDIR/AppRun"
install -m 0644 packaging/screencap.desktop "$APPDIR/screencap.desktop"
install -m 0644 packaging/screencap.png "$APPDIR/screencap.png"
install -m 0644 packaging/screencap.desktop "$APPDIR/usr/share/applications/screencap.desktop"
install -m 0644 packaging/screencap.png "$APPDIR/usr/share/icons/hicolor/256x256/apps/screencap.png"

if [ -f LICENSE ]; then
    install -D -m 0644 LICENSE "$APPDIR/usr/share/licenses/screencap/LICENSE"
fi

# NuGet restores some assemblies with restrictive or executable modes. Only the
# apphost and native libraries need to be executable; everything else is data.
find "$APPDIR/usr/lib/screencap" -type f ! -name '*.so' ! -name 'ScreenCap' -exec chmod 0644 {} +
find "$APPDIR/usr/lib/screencap" -type f -name '*.so' -exec chmod 0755 {} +
chmod -R a+rX "$APPDIR"

# Build-time paths must not leak into the distributable.
LEAKS=$(grep -ral --exclude='*.png' -F \
    -e "$ROOT" \
    -e "${HOME:-/nonexistent-home}" \
    "$APPDIR" 2>/dev/null || true)
if [ -n "$LEAKS" ]; then
    echo "error: build directory still contains machine-specific paths or identity data:" >&2
    printf '%s\n' "$LEAKS" >&2
    exit 1
fi

if find "$APPDIR/usr/lib/screencap" -type f -name '*.pdb' | grep -q .; then
    echo "error: debug symbols were left in the AppDir" >&2
    exit 1
fi

appimagetool_path() {
    if [ -n "${APPIMAGETOOL:-}" ]; then
        if [ -x "$APPIMAGETOOL" ]; then
            printf '%s\n' "$APPIMAGETOOL"
        elif [ -f "$APPIMAGETOOL" ]; then
            chmod +x "$APPIMAGETOOL"
            printf '%s\n' "$APPIMAGETOOL"
        else
            echo "error: APPIMAGETOOL='$APPIMAGETOOL' is not an executable file" >&2
            exit 1
        fi
        return
    fi

    if command -v appimagetool >/dev/null 2>&1; then
        command -v appimagetool
        return
    fi

    # appimagetool itself is distributed as an AppImage. FUSE is not available
    # in every build environment (containers, CI), so extract it and run its
    # AppRun script directly.
    local tool_image="$TOOLS_DIR/appimagetool-$ARCH.AppImage"
    local extract_dir="$TOOLS_DIR/appimagetool-$ARCH"
    mkdir -p "$TOOLS_DIR"

    if [ ! -f "$tool_image" ]; then
        echo "==> Downloading appimagetool" >&2
        curl -fL --retry 3 --retry-delay 2 \
            -o "$tool_image.tmp" \
            "https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-$ARCH.AppImage"
        mv "$tool_image.tmp" "$tool_image"
        chmod +x "$tool_image"
    fi

    if [ ! -x "$extract_dir/squashfs-root/AppRun" ]; then
        rm -rf "$extract_dir"
        mkdir -p "$extract_dir"
        ( cd "$extract_dir" && "$tool_image" --appimage-extract >/dev/null )
    fi

    printf '%s\n' "$extract_dir/squashfs-root/AppRun"
}

APPIMAGETOOL_BIN=$(appimagetool_path)

mkdir -p "$DIST_DIR"
rm -f "$OUTPUT"

echo "==> Creating AppImage"
APPIMAGE_ARGS=()
if "$APPIMAGETOOL_BIN" --help 2>&1 | grep -q -- '--no-appstream'; then
    APPIMAGE_ARGS+=(--no-appstream)
fi

ARCH="$ARCH" VERSION="$VERSION" \
    "$APPIMAGETOOL_BIN" "${APPIMAGE_ARGS[@]}" "$APPDIR" "$OUTPUT"

chmod +x "$OUTPUT"

SHA256=$(sha256sum "$OUTPUT" | cut -d' ' -f1)
printf '%s  %s\n' "$SHA256" "$(basename "$OUTPUT")" > "$OUTPUT.sha256"

echo
echo "Built:    $OUTPUT"
echo "Checksum: $OUTPUT.sha256"
echo "Size:     $(du -h "$OUTPUT" | cut -f1)"
echo "SHA256:   $SHA256"
