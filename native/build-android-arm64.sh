#!/usr/bin/env bash
set -euo pipefail

# Build libdatachannel.so for Android arm64.
# Builds mbedtls (static) first via the NDK toolchain, then libdatachannel
# (shared) pointing at that install prefix. Same MBEDTLS_USER_CONFIG_FILE
# trick as the macOS build to enable DTLS-SRTP.

if [ -z "${ANDROID_NDK_HOME:-}" ] || [ ! -d "$ANDROID_NDK_HOME" ]; then
  cat >&2 <<'EOF'
ERROR: ANDROID_NDK_HOME is unset or does not point to an existing directory.
       Install NDK 27.1.12297006 (or compatible) and export the path, e.g.

         export ANDROID_NDK_HOME=$ANDROID_SDK/ndk/27.1.12297006

       The NDK ships with Android Studio's SDK Manager (Tools → SDK Manager
       → SDK Tools → NDK) or as a standalone download from
       https://developer.android.com/ndk/downloads
EOF
  exit 1
fi

SRC_DIR="$(cd "$(dirname "$0")" && pwd)"
BUILD_DIR="$SRC_DIR/build/android-arm64"
OUT_DIR="$SRC_DIR/out/android-arm64"
MBEDTLS_BUILD="$BUILD_DIR/mbedtls"
MBEDTLS_INSTALL="$BUILD_DIR/mbedtls-install"
DC_BUILD="$BUILD_DIR/libdatachannel"

mkdir -p "$BUILD_DIR" "$OUT_DIR" "$MBEDTLS_BUILD" "$MBEDTLS_INSTALL" "$DC_BUILD"

TOOLCHAIN="$ANDROID_NDK_HOME/build/cmake/android.toolchain.cmake"
USER_CONFIG_FLAG="-DMBEDTLS_USER_CONFIG_FILE='\"$SRC_DIR/mbedtls-user-config.h\"'"

# --- 1. mbedtls (static) ---
cmake -S "$SRC_DIR/mbedtls" -B "$MBEDTLS_BUILD" \
  -DCMAKE_TOOLCHAIN_FILE="$TOOLCHAIN" \
  -DANDROID_ABI=arm64-v8a \
  -DANDROID_PLATFORM=android-24 \
  -DCMAKE_BUILD_TYPE=Release \
  -DCMAKE_INSTALL_PREFIX="$MBEDTLS_INSTALL" \
  -DCMAKE_C_FLAGS="$USER_CONFIG_FLAG" \
  -DENABLE_TESTING=OFF \
  -DENABLE_PROGRAMS=OFF \
  -DMBEDTLS_FATAL_WARNINGS=OFF \
  -DUSE_SHARED_MBEDTLS_LIBRARY=OFF \
  -DUSE_STATIC_MBEDTLS_LIBRARY=ON

cmake --build "$MBEDTLS_BUILD" --parallel
cmake --install "$MBEDTLS_BUILD"

# --- 2. libdatachannel (shared) ---
# Android toolchain restricts find_package via CMAKE_FIND_ROOT_PATH_MODE_*.
# Pass MbedTLS's exact library + include paths as cache entries so the
# FindMbedTLS module's find_library/find_path short-circuit before the
# root-path filter can reject them.
cmake -S "$SRC_DIR/libdatachannel" -B "$DC_BUILD" \
  -DCMAKE_TOOLCHAIN_FILE="$TOOLCHAIN" \
  -DANDROID_ABI=arm64-v8a \
  -DANDROID_PLATFORM=android-24 \
  -DCMAKE_BUILD_TYPE=Release \
  -DCMAKE_PREFIX_PATH="$MBEDTLS_INSTALL" \
  -DCMAKE_FIND_ROOT_PATH="$MBEDTLS_INSTALL" \
  -DCMAKE_FIND_ROOT_PATH_MODE_PACKAGE=BOTH \
  -DCMAKE_FIND_ROOT_PATH_MODE_INCLUDE=BOTH \
  -DCMAKE_FIND_ROOT_PATH_MODE_LIBRARY=BOTH \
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

# --- 3. copy + strip ---
cp "$DC_BUILD/libdatachannel.so" "$OUT_DIR/"

# NDK 27 ships darwin-arm64 prebuilt tools on Apple Silicon; darwin-x86_64 is
# the fallback label. Pick whichever exists.
STRIP_ARM64="$ANDROID_NDK_HOME/toolchains/llvm/prebuilt/darwin-arm64/bin/llvm-strip"
STRIP_X64="$ANDROID_NDK_HOME/toolchains/llvm/prebuilt/darwin-x86_64/bin/llvm-strip"
if [ -x "$STRIP_ARM64" ]; then
  "$STRIP_ARM64" "$OUT_DIR/libdatachannel.so"
  echo "Stripped with darwin-arm64 llvm-strip"
elif [ -x "$STRIP_X64" ]; then
  "$STRIP_X64" "$OUT_DIR/libdatachannel.so"
  echo "Stripped with darwin-x86_64 llvm-strip"
else
  echo "llvm-strip not found; binary left unstripped (will be larger)"
fi

echo "Android arm64 build OK: $OUT_DIR/libdatachannel.so"
ls -la "$OUT_DIR/libdatachannel.so"
file "$OUT_DIR/libdatachannel.so"
