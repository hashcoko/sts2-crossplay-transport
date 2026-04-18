#!/usr/bin/env bash
# Build libdatachannel.so for Linux x64 with clang (falls back to gcc).
# Prereqs: cmake 3.20+, clang 15+ or gcc 11+; run on an x86_64 Linux host
# (Ubuntu 22.04+ verified) or inside a Docker image such as
#   docker run --rm -v "$PWD":/work -w /work debian:12 bash -c \
#     'apt-get update && apt-get install -y cmake g++ git && ./native/build-linux-x64.sh'
#
# Builds mbedtls (static) first with DTLS-SRTP via MBEDTLS_USER_CONFIG_FILE,
# then libdatachannel (shared) pointing at the install prefix.
set -euo pipefail

SRC_DIR="$(cd "$(dirname "$0")" && pwd)"
BUILD_DIR="$SRC_DIR/build/linux-x64"
OUT_DIR="$SRC_DIR/out/linux-x64"
MBEDTLS_BUILD="$BUILD_DIR/mbedtls"
MBEDTLS_INSTALL="$BUILD_DIR/mbedtls-install"
DC_BUILD="$BUILD_DIR/libdatachannel"

mkdir -p "$BUILD_DIR" "$OUT_DIR" "$MBEDTLS_BUILD" "$MBEDTLS_INSTALL" "$DC_BUILD"

USER_CONFIG_FLAG="-DMBEDTLS_USER_CONFIG_FILE='\"$SRC_DIR/mbedtls-user-config.h\"'"

# --- 1. mbedtls (static) ---
cmake -S "$SRC_DIR/mbedtls" -B "$MBEDTLS_BUILD" \
  -DCMAKE_BUILD_TYPE=Release \
  -DCMAKE_INSTALL_PREFIX="$MBEDTLS_INSTALL" \
  -DCMAKE_C_FLAGS="$USER_CONFIG_FLAG" \
  -DCMAKE_POSITION_INDEPENDENT_CODE=ON \
  -DENABLE_TESTING=OFF \
  -DENABLE_PROGRAMS=OFF \
  -DMBEDTLS_FATAL_WARNINGS=OFF \
  -DUSE_SHARED_MBEDTLS_LIBRARY=OFF \
  -DUSE_STATIC_MBEDTLS_LIBRARY=ON

cmake --build "$MBEDTLS_BUILD" --parallel
cmake --install "$MBEDTLS_BUILD"

# --- 2. libdatachannel (shared) ---
cmake -S "$SRC_DIR/libdatachannel" -B "$DC_BUILD" \
  -DCMAKE_BUILD_TYPE=Release \
  -DCMAKE_PREFIX_PATH="$MBEDTLS_INSTALL" \
  -DMbedTLS_INCLUDE_DIR="$MBEDTLS_INSTALL/include" \
  -DMbedTLS_LIBRARY="$MBEDTLS_INSTALL/lib/libmbedtls.a" \
  -DMbedCrypto_LIBRARY="$MBEDTLS_INSTALL/lib/libmbedcrypto.a" \
  -DMbedX509_LIBRARY="$MBEDTLS_INSTALL/lib/libmbedx509.a" \
  -DCMAKE_CXX_FLAGS="$USER_CONFIG_FLAG" \
  -DCMAKE_C_FLAGS="$USER_CONFIG_FLAG" \
  -DUSE_MBEDTLS=ON \
  -DNO_EXAMPLES=ON \
  -DNO_TESTS=ON \
  -DBUILD_SHARED_LIBS=ON

cmake --build "$DC_BUILD" --parallel

# Normalize versioned .so → libdatachannel.so
cp "$DC_BUILD/libdatachannel.so."* "$OUT_DIR/libdatachannel.so" 2>/dev/null || \
  cp "$DC_BUILD/libdatachannel.so"  "$OUT_DIR/libdatachannel.so"

# Strip if available (reduces ~2-3x).
if command -v llvm-strip >/dev/null 2>&1; then
  llvm-strip "$OUT_DIR/libdatachannel.so"
elif command -v strip >/dev/null 2>&1; then
  strip "$OUT_DIR/libdatachannel.so"
fi

echo "Linux x64 build OK: $OUT_DIR/libdatachannel.so"
ls -la "$OUT_DIR/libdatachannel.so"
file "$OUT_DIR/libdatachannel.so"
