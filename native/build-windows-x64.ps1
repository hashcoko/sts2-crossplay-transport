# Build libdatachannel.dll for Windows x64 with MSVC.
# Prereqs: Visual Studio 2022 (or Build Tools) with C++ workload, cmake 3.20+.
# Run from a "Developer PowerShell for VS 2022" prompt so cl.exe is on PATH.
#
# Builds mbedtls (static) first with MBEDTLS_USER_CONFIG_FILE enabling
# DTLS-SRTP, then libdatachannel (shared) pointing at that install prefix.

$ErrorActionPreference = "Stop"

$SrcDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$BuildDir = Join-Path $SrcDir "build/windows-x64"
$OutDir   = Join-Path $SrcDir "out/windows-x64"
$MbedTLSBuild   = Join-Path $BuildDir "mbedtls"
$MbedTLSInstall = Join-Path $BuildDir "mbedtls-install"
$DcBuild        = Join-Path $BuildDir "libdatachannel"

New-Item -ItemType Directory -Force $BuildDir, $OutDir, $MbedTLSBuild, $MbedTLSInstall, $DcBuild | Out-Null

$UserConfigPath = (Join-Path $SrcDir "mbedtls-user-config.h").Replace("\", "/")
$UserConfigFlag = "/DMBEDTLS_USER_CONFIG_FILE=`"\`"$UserConfigPath\`"`""

# --- 1. mbedtls (static) ---
cmake -S (Join-Path $SrcDir "mbedtls") -B $MbedTLSBuild `
  -G "Visual Studio 17 2022" -A x64 `
  "-DCMAKE_INSTALL_PREFIX=$MbedTLSInstall" `
  "-DCMAKE_C_FLAGS=$UserConfigFlag" `
  -DENABLE_TESTING=OFF `
  -DENABLE_PROGRAMS=OFF `
  -DMBEDTLS_FATAL_WARNINGS=OFF `
  -DUSE_SHARED_MBEDTLS_LIBRARY=OFF `
  -DUSE_STATIC_MBEDTLS_LIBRARY=ON
if ($LASTEXITCODE -ne 0) { throw "mbedtls cmake configure failed" }

cmake --build $MbedTLSBuild --config Release --parallel
if ($LASTEXITCODE -ne 0) { throw "mbedtls build failed" }

cmake --install $MbedTLSBuild --config Release
if ($LASTEXITCODE -ne 0) { throw "mbedtls install failed" }

# --- 2. libdatachannel (shared) ---
cmake -S (Join-Path $SrcDir "libdatachannel") -B $DcBuild `
  -G "Visual Studio 17 2022" -A x64 `
  "-DCMAKE_PREFIX_PATH=$MbedTLSInstall" `
  "-DMbedTLS_INCLUDE_DIR=$MbedTLSInstall/include" `
  "-DMbedTLS_LIBRARY=$MbedTLSInstall/lib/mbedtls.lib" `
  "-DMbedCrypto_LIBRARY=$MbedTLSInstall/lib/mbedcrypto.lib" `
  "-DMbedX509_LIBRARY=$MbedTLSInstall/lib/mbedx509.lib" `
  "-DCMAKE_CXX_FLAGS=$UserConfigFlag" `
  "-DCMAKE_C_FLAGS=$UserConfigFlag" `
  -DUSE_MBEDTLS=ON `
  -DNO_EXAMPLES=ON `
  -DNO_TESTS=ON `
  -DBUILD_SHARED_LIBS=ON
if ($LASTEXITCODE -ne 0) { throw "libdatachannel cmake configure failed" }

cmake --build $DcBuild --config Release --parallel
if ($LASTEXITCODE -ne 0) { throw "libdatachannel build failed" }

# Output location varies by generator; search the Release subtree.
$dll = Get-ChildItem -Path $DcBuild -Recurse -Filter "datachannel.dll" |
  Where-Object { $_.FullName -match "\\Release\\" } |
  Select-Object -First 1
if (-not $dll) { throw "datachannel.dll not found after build" }

Copy-Item $dll.FullName (Join-Path $OutDir "datachannel.dll") -Force
Write-Host "Windows x64 build OK: $OutDir\datachannel.dll"
Get-Item (Join-Path $OutDir "datachannel.dll")
