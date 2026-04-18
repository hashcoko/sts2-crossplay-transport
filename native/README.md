# native/ — libdatachannel cross-platform build

## What's here

| Path | Purpose |
|---|---|
| `libdatachannel/` | Submodule, pinned to v0.24.2 |
| `mbedtls/` | Submodule, pinned to mbedtls-3.6.6 (carried ourselves because v0.24+ dropped its mbedtls bundle) |
| `mbedtls-user-config.h` | Preprocessor include layered on top of mbedtls's default config to enable `MBEDTLS_SSL_DTLS_SRTP` (libdatachannel requires it; mbedtls ships but does not enable it by default) |
| `build-android-arm64.sh` | NDK cmake build → `out/android-arm64/libdatachannel.so` |
| `build-macos-arm64.sh`   | Xcode cmake build → `out/macos-arm64/libdatachannel.dylib` |
| `build-windows-x64.ps1`  | MSVC cmake build → `out/windows-x64/datachannel.dll` |
| `build-linux-x64.sh`     | clang/gcc cmake build → `out/linux-x64/libdatachannel.so` |
| `build/` | cmake configure / build cache (gitignored) |
| `out/` | Final strip-ready artifacts (gitignored) |

Each platform script builds mbedtls first (static, with the user-config
layered in so DTLS-SRTP symbols are available) and then libdatachannel
(shared) pointing at that install prefix. Libjuice, libsrtp, usrsctp,
plog are submodules inside libdatachannel and are statically linked;
mbedtls is static; only libdatachannel itself is shipped as a shared
library.

## Prerequisites by platform

### macOS arm64 (dev host)
- Xcode CLI Tools: `xcode-select --install`
- cmake ≥ 4.0: `brew install cmake`

### Android arm64
- Android NDK 27.1.12297006 installed (e.g., via Android Studio's SDK
  Manager). Set env var:
  ```bash
  export ANDROID_NDK_HOME=$ANDROID_SDK/ndk/27.1.12297006
  ```
- The build script requires `ANDROID_NDK_HOME` and exits with a clear
  error if it isn't set or doesn't point to an existing directory.

### Windows x64
- Visual Studio 2022 (Community is fine) with "Desktop development with
  C++" workload, which installs MSVC + cmake.
- Launch "Developer PowerShell for VS 2022" so `cl.exe` is on PATH before
  running the script.

### Linux x64
- Debian 12 / Ubuntu 22.04 or equivalent.
- Packages: `cmake g++ git` (or `clang` instead of `g++`).
- Alternative: Docker one-liner (see the header comment inside
  `build-linux-x64.sh`).

## Build quickstart

```bash
# From the repo root, with submodules already initialized:
#   git submodule update --init --recursive
./native/build-macos-arm64.sh
./native/build-android-arm64.sh
# On Windows host:
pwsh ./native/build-windows-x64.ps1
# On Linux host:
./native/build-linux-x64.sh
```

Each script writes to `native/out/<platform>/` and prints the absolute
path of the produced binary plus a `file` summary.

Observed sizes (this repo, Phase 0 spike builds):

| Platform | File | Size |
|---|---|---|
| macOS arm64 | `libdatachannel.dylib` | ~3.4 MB (not stripped; macOS keeps symbol info) |
| Android arm64 | `libdatachannel.so` | ~4.4 MB (stripped, NDK `llvm-strip`) |
| Windows x64 | `datachannel.dll` | pending (user runs on Windows host) |
| Linux x64 | `libdatachannel.so` | pending (user runs on Linux host) |

## Echo test (quickstart)

After `build-macos-arm64.sh` succeeds:

```bash
cd src
dotnet build
# Fast inline verification — 2 PeerConnection handles in one process
# with SDP / ICE callbacks wired programmatically:
dotnet run --project . -- inproc
```

Expected output:

```
[A] local offer SDP (...) → B remote
[B] local answer SDP (...) → A remote
[B] data channel OPEN
[A] data channel OPEN; sending 10 pings
[B] recv: ping-1
...
[A] recv: pong-10
SUCCESS — pings received on B: 10, pongs received on A: 10
```

For the original 2-process stdio workflow (paste SDP / candidates
between terminals):

```bash
# Terminal 1:
dotnet run --project . -- offerer
# Copy the "===== LOCAL SDP (offer) =====" block into the other terminal.
# Copy CAND|... lines too (blank line when done).

# Terminal 2:
dotnet run --project . -- answerer
# Paste offer first, then paste candidates, blank lines terminate each.
# Copy answer SDP + candidates back to Terminal 1.
```

## Verifying binaries

| Platform | Command | Expected |
|---|---|---|
| macOS | `otool -L out/macos-arm64/libdatachannel.dylib` | only `@rpath/libdatachannel.dylib`, `libc++`, `libSystem`, Apple frameworks |
| Android | `llvm-readelf -d out/android-arm64/libdatachannel.so` | NEEDED: `liblog.so`, `libm.so`, `libdl.so`, `libc.so` — no host paths |
| Windows | `dumpbin /DEPENDENTS out/windows-x64/datachannel.dll` | system DLLs only (KERNEL32, bcrypt, iphlpapi, ws2_32, ...) |
| Linux | `readelf -d out/linux-x64/libdatachannel.so` | NEEDED: `libstdc++.so`, `libm.so`, `libc.so`, `libpthread.so` |

If `otool`/`ldd` on your system shows a `/opt/homebrew/...` or
`/usr/local/...` dep, the build picked up a host-installed library
instead of the submodule version — delete `native/build/<platform>/`
and re-run.

## Android runtime smoke test (follow-up)

`build-android-arm64.sh` produces the .so. Proving it dlopens on an
actual Android device requires hosting it inside any .NET-on-Android
process — a small Xamarin / .NET 9 Android app, or any existing app
that uses .NET P/Invoke. The smoke test pattern:

1. Drop `native/out/android-arm64/libdatachannel.so` into the host
   app's `jniLibs/arm64-v8a/` directory.
2. Add a `[DllImport("datachannel")] static extern int
   rtcCreatePeerConnection(IntPtr config);` declaration somewhere the
   app exercises early in startup. Call it inside a try/catch and log
   the return value.
3. Build, install, and inspect `adb logcat` for `UnsatisfiedLinkError`
   (load failure) vs a sane integer return (load + symbol resolution
   succeeded).

The .so itself has no Android-specific runtime dependencies beyond the
NDK platform libs (`liblog`, `libm`, `libdl`, `libc`) — anything able
to load arm64 .NET native libs should be able to load it.

## Troubleshooting

- **"unknown type name 'mbedtls_dtls_srtp_info'"** during libdatachannel
  compile: mbedtls was built without DTLS-SRTP. Either the build scripts
  failed to propagate `MBEDTLS_USER_CONFIG_FILE` to both mbedtls and
  libdatachannel, or mbedtls was rebuilt without `-D` flags. Delete
  `native/build/<platform>/` and rerun the script (it passes the flag
  to both cmake invocations).
- **Android `find_package(MbedTLS)` fails** even after installing our
  mbedtls: the NDK toolchain sets `CMAKE_FIND_ROOT_PATH_MODE_*` to
  `ONLY`, which hides the install prefix. The build script forces
  `BOTH` mode and also passes `MbedTLS_INCLUDE_DIR` / `MbedTLS_LIBRARY`
  explicitly. If you edit the script, keep both.
- **Android `llvm-strip` not found**: NDK 27 on Apple Silicon ships
  `darwin-arm64/` binaries; older NDKs only ship `darwin-x86_64/`.
  `build-android-arm64.sh` tries both in order. If neither exists, the
  binary is left unstripped (~2-3x larger but otherwise identical).
- **macOS `Release` config issues** after switching cmake generators:
  delete `native/build/` entirely and re-run the script; single-config
  Ninja and multi-config Xcode caches are incompatible.
