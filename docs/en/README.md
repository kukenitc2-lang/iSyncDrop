# iSyncDrop — English quick guide

A portable Windows app (single EXE, no installer, works fully offline) to **send and receive videos/files between your PC and your iPhone** (or any device running [LocalSend](https://localsend.org)) over LAN or Tailscale — no cloud, no account.

![Library](../../docs/screenshots/main.png)

## Download & run (2 minutes)

1. Download `iSyncDrop.exe` from [Releases](https://github.com/kukenitc2-lang/iSyncDrop/releases/latest) (verify it against `SHA256SUMS.txt`).
2. Copy it anywhere on Windows 10/11 x64 and run it — no .NET install needed. Microsoft Edge WebView2 Runtime is required (already on Windows 11; the app links you to the download if missing).
3. The EXE is not code-signed yet, so SmartScreen may warn on first run: **More info → Run anyway**.
4. Open LocalSend on your phone on the same Wi-Fi, then press **Find devices** in iSyncDrop and pick your phone. Tip: also read the [Troubleshooting FAQ](../FAQ.md).

Optional: put `ffmpeg.exe`/`ffprobe.exe` next to the EXE (or in PATH) only if you want video conversion/thumbnails.

## What it does

- **Send to phone** via LocalSend (discovery + fingerprint-verified HTTPS, or HTTP on trusted LANs); remembered devices reconnect automatically even when DHCP changes the phone's IP. Since v2.3.0 the PC can also **receive** LocalSend transfers (approval prompt, trusted-device mode, PIN lockout).
- **Video library** (SQLite): thumbnails, durations, search, per-send history, re-send without re-encoding.
- **iOS-ready conversion**: remux or transcode to H.264/AAC MP4 with faststart, presets for iOS/9:16/16:9/4:5/1:1, NVENC or x264. JPEGs broken by FFmpeg are normalized for iPhone Photos.
- **Receive from iPhone**: built-in HTTP server with a secret key, instant QR connect (no key, LAN only, auto-off), iOS Shortcuts flow straight into Photos, and a companion iOS app in [`iOS/`](../../iOS/).
- **Windows touches**: *Send to → iSyncDrop*, Explorer context menu (MSIX, see `ShellExtension/`), Hot Folder auto-conversion, tray operation, startup with Windows.
- **10 UI languages**: Vietnamese (default), English, Simplified Chinese, Spanish, French, German, Portuguese, Russian, Japanese, Korean.

## Build from source

Needs the .NET 8 SDK on Windows x64. No Node.js — the web UI is plain HTML/CSS/JS embedded into the EXE.

```powershell
dotnet build -c Release
dotnet run -c Release --project Tests/Smoke.csproj
dotnet publish iSyncDrop.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o dist/_single
```

Full Vietnamese user guide: [main README](../../README.md) · Contributing: [`CONTRIBUTING.md`](../../CONTRIBUTING.md) · License: MIT ([`LICENSE`](../../LICENSE), third-party notes in [`NOTICE`](../../NOTICE)).

> Security note: iSyncDrop is a LAN/Tailscale tool. The HTTP server and secret key are not encrypted — use it only on trusted networks and never port-forward it to the Internet. See [`SECURITY.md`](../../SECURITY.md).
