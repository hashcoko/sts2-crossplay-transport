#!/usr/bin/env bash
set -euo pipefail

# Build libdatachannel.dylib for macOS arm64.
# Builds mbedtls (static) first, then libdatachannel pointing at that install
# prefix so libdatachannel's find_package(MbedTLS 3) succeeds without any
# Homebrew / system package.

SRC_DIR="$(cd "$(dirname "$0")" && pwd)"
BUILD_DIR="$SRC_DIR/build/macos-arm64"
OUT_DIR="$SRC_DIR/out/macos-arm64"
MBEDTLS_BUILD="$BUILD_DIR/mbedtls"
MBEDTLS_INSTALL="$BUILD_DIR/mbedtls-install"
DC_BUILD="$BUILD_DIR/libdatachannel"

mkdir -p "$BUILD_DIR" "$OUT_DIR" "$MBEDTLS_BUILD" "$MBEDTLS_INSTALL" "$DC_BUILD"

# --- 1. mbedtls (static) ---
# MBEDTLS_USER_CONFIG_FILE layers DTLS-SRTP support on top of the default
# config; libdatachannel's dtlssrtptransport.cpp requires those symbols.
cmake -S "$SRC_DIR/mbedtls" -B "$MBEDTLS_BUILD" \
  -DCMAKE_OSX_ARCHITECTURES=arm64 \
  -DCMAKE_BUILD_TYPE=Release \
  -DCMAKE_INSTALL_PREFIX="$MBEDTLS_INSTALL" \
  -DCMAKE_C_FLAGS="-DMBEDTLS_USER_CONFIG_FILE='\"$SRC_DIR/mbedtls-user-config.h\"'" \
  -DENABLE_TESTING=OFF \
  -DENABLE_PROGRAMS=OFF \
  -DMBEDTLS_FATAL_WARNINGS=OFF \
  -DUSE_SHARED_MBEDTLS_LIBRARY=OFF \
  -DUSE_STATIC_MBEDTLS_LIBRARY=ON

cmake --build "$MBEDTLS_BUILD" --parallel
cmake --install "$MBEDTLS_BUILD"

# --- 2. libdatachannel (shared) pointing at our mbedtls install prefix ---
# Re-pass MBEDTLS_USER_CONFIG_FILE so libdatachannel's compile sees the
# DTLS-SRTP define when it includes mbedtls headers.
cmake -S "$SRC_DIR/libdatachannel" -B "$DC_BUILD" \
  -DCMAKE_OSX_ARCHITECTURES=arm64 \
  -DCMAKE_BUILD_TYPE=Release \
  -DCMAKE_PREFIX_PATH="$MBEDTLS_INSTALL" \
  -DCMAKE_CXX_FLAGS="-DMBEDTLS_USER_CONFIG_FILE='\"$SRC_DIR/mbedtls-user-config.h\"'" \
  -DCMAKE_C_FLAGS="-DMBEDTLS_USER_CONFIG_FILE='\"$SRC_DIR/mbedtls-user-config.h\"'" \
  -DUSE_MBEDTLS=ON \
  -DNO_EXAMPLES=ON \
  -DNO_TESTS=ON \
  -DBUILD_SHARED_LIBS=ON

cmake --build "$DC_BUILD" --parallel

# --- 3. copy + normalize output ---
cp "$DC_BUILD/libdatachannel."*.dylib "$OUT_DIR/" 2>/dev/null || \
  cp "$DC_BUILD/libdatachannel.dylib" "$OUT_DIR/"

# Normalize the filename to libdatachannel.dylib (strip version suffix if any).
mv "$OUT_DIR/libdatachannel."*.dylib "$OUT_DIR/libdatachannel.dylib" 2>/dev/null || true

install_name_tool -id '@rpath/libdatachannel.dylib' "$OUT_DIR/libdatachannel.dylib"

echo "macOS arm64 build OK: $OUT_DIR/libdatachannel.dylib"
ls -la "$OUT_DIR/libdatachannel.dylib"
file "$OUT_DIR/libdatachannel.dylib"
