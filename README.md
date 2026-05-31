# sts2-crossplay-transport

A PC mod for [Slay the Spire 2](https://store.steampowered.com/app/2868840/)
that adds a libdatachannel-based WebRTC data channel transport alongside
the game's original Steam P2P friend transport. Hosts can simultaneously
accept original Steam P2P friends AND WebRTC peers, so users with the
mod installed can play with anyone reachable over the public internet,
not just direct-connectable Steam friends.

**Status:** composite transport POC. The native libdatachannel build
pipeline, lobby-data signaling core, TURN credential client, Steamworks.NET
lobby adapter, and unit-tested STS2 `NetHost` / `NetClient` adapter are
in this repo. Full live STS2 3-way gameplay smoke still requires local
Steamworks native redistributables, a local Slay the Spire 2 install, and
manual multi-device/account verification.

## Licenses

- Our code: MIT (see `LICENSE`)
- libdatachannel (submodule, v0.24.2): MPL 2.0 (see `LICENSES/libdatachannel-MPL-2.0.txt`)
- mbedtls (submodule, 3.6.6): Apache 2.0 (see `LICENSES/mbedtls-Apache-2.0.txt`)
- Transitive native deps (libjuice, usrsctp, libsrtp, plog) carry their
  own licenses; see each submodule's `LICENSE*` file.

Repository contents do NOT include any copyrighted Slay the Spire 2
assets, any Steamworks SDK binaries, any signing keys, or any TURN
credentials.

## Build

See [`native/README.md`](native/README.md) for per-platform prerequisites,
build commands, and binary-verification tips.

Quickstart from a macOS arm64 dev host:

```bash
git submodule update --init --recursive
./native/build-macos-arm64.sh
./native/build-android-arm64.sh  # needs ANDROID_NDK_HOME set
```

Windows x64 and Linux x64 builds ship as scripts but must run on those
hosts. Each script builds `mbedtls` (static, with DTLS-SRTP enabled)
first and then `libdatachannel` (shared) on top.

## Echo test

Once `libdatachannel.dylib` is present under `native/out/macos-arm64/`:

```bash
cd src
dotnet build
# Fastest verification — single process, both sides wired together:
dotnet run --project . -- inproc
```

Expected: `SUCCESS — pings received on B: 10, pongs received on A: 10`.

The signaling-core POC exercises the Steam-lobby-data key exchange in
memory while still using real libdatachannel peer connections:

```bash
cd src
dotnet run --project . -- signaling-inproc
```

Expected: `SUCCESS - signaling-inproc opened data channel and exchanged 10 ping/pong messages`.

A 2-terminal stdio-paste mode is also available (`... -- offerer` +
`... -- answerer`), documented in [`native/README.md`](native/README.md).

## Steam lobby signaling smoke

The Steam lobby smoke commands require:

- a running Steam client
- a valid app id context
- two Steam accounts or two machines when testing real cross-account
  lobby propagation

The command may create a local `steam_appid.txt` when `--appid` is
supplied. That file is ignored by git and must not be committed.

Steamworks.NET 2024.8.0 does not provide an `osx-arm64` runtime asset
in the NuGet package. On Apple Silicon, either run the live smoke under
an x64 .NET SDK/Rosetta or point the smoke build at the Steamworks.NET
runtime bundled with a local Slay the Spire 2 install.

Steamworks.NET also needs Valve's native Steamworks redistributable next
to the test binary. This repo does not include Steamworks SDK binaries.
Point `STEAMWORKS_SDK_REDIST` at your local Steamworks SDK
`redistributable_bin` directory before building; `EchoTest.csproj` copies
the matching `libsteam_api.dylib`, `libsteam_api.so`, or `steam_api64.dll`
into the output directory when present.

Terminal A:

```bash
cd src
export STEAMWORKS_SDK_REDIST=/path/to/steamworks_sdk/redistributable_bin
dotnet run -- steam-signaling-host --appid 480 --timeout-ms 600000
```

Terminal B:

```bash
cd src
dotnet run -- steam-signaling-client <lobbyId> --appid 480 --timeout-ms 600000
```

Success is `STEAM SIGNALING OK` in both terminals after 10 ping/pong
messages.

For a MacBook-only Apple Silicon smoke using the STS2-bundled runtime:

```bash
STS2_DATA_DIR="$HOME/Library/Application Support/Steam/steamapps/common/Slay the Spire 2/SlayTheSpire2.app/Contents/Resources/data_sts2_macos_arm64"
dotnet build src/EchoTest.csproj \
  -p:UseSts2Steamworks=true \
  -p:Sts2DataDir="$STS2_DATA_DIR"
dotnet run --no-build --project src/EchoTest.csproj -- \
  steam-lobby-host --appid 2868840 --timeout-ms 600000
```

Use the printed `LOBBY` id with `steam-lobby-client` from a different
Steam account or machine for full propagation. A host-only run proves
Steam initialization and lobby creation, then times out while waiting for
the remote client probe. If the client is launched from the same Steam
account as the host, the smoke exits immediately because Steam lobby
membership cannot prove a remote peer.

The default timeout is 5 minutes. Timeout failures report the stage,
lobby id, and a reminder that the real Steam smoke needs a second Steam
account or machine for the remote peer.

## TURN credentials

TURN credentials are fetched from an external credential service operated
by the deployer. This public repo contains only the request signer,
response models, and libdatachannel ICE server formatting code; it does
not contain server code, Cloudflare API tokens, or the client shared
secret.

## STS2 transport project

`src/Sts2Crossplay.Transport` contains the STS2-facing `NetHost` /
`NetClient` adapter. It is not built by default public CI because it
requires local `sts2.dll`, `0Harmony.dll`, and the STS2-bundled
`Steamworks.NET.dll` from a Slay the Spire 2 install.

```bash
dotnet build src/Sts2Crossplay.Transport/Sts2Crossplay.Transport.csproj \
  -p:Sts2DataDir="/path/to/data_sts2_macos_arm64"
```

The transport project currently provides:

- `CompositeNetHost`, which routes original Steam P2P peers and WebRTC
  peers through one STS2 host surface.
- `WebRtcHost` and `WebRtcClient`, backed by `LobbySignalingChannel` and
  `IPeerConnectionFactory`.
- `SteamHostTransport`, a thin adapter over the game's original
  `SteamHost`.
- `CompositeHostPatcher`, a Harmony entry that starts a composite host
  for Steam hosting and switches Steam lobby joins to WebRTC only for
  compatible modded/mobile lobbies.

The default `Sts2Crossplay.Core` build still uses the public
Steamworks.NET package for standalone smoke tools. The STS2 transport
build passes `UseSts2Steamworks=true` so the transport graph uses the
Steamworks.NET assembly identity bundled with the game.

## Repo layout

- `native/libdatachannel/` — pinned submodule (v0.24.2)
- `native/mbedtls/` — pinned submodule (3.6.6)
- `native/mbedtls-user-config.h` — DTLS-SRTP enable flag, included in
  mbedtls + libdatachannel builds via `MBEDTLS_USER_CONFIG_FILE`
- `native/build-*.sh|ps1` — per-platform build scripts
- `src/Sts2Crossplay.Core/` — reusable signaling, Steam lobby, TURN, and native wrapper code
- `src/` — C# CLI smoke commands + 2-role and in-process echo test
- `src/Sts2Crossplay.Transport/` — STS2 transport adapter project requiring local game assemblies
- `LICENSES/` — third-party license copies for attribution
