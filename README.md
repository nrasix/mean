# mean

[![CI](https://github.com/nrasix/mean/actions/workflows/ci.yml/badge.svg)](https://github.com/nrasix/mean/actions/workflows/ci.yml)

A minimalistic background translator launcher for Windows, macOS and Linux, inspired by Spotlight and Command Palette. It lives in the system tray, opens over any window with a global shortcut and translates as you type — no API keys, sign-ups or subscriptions.

<p align="center">
  <strong>C# · .NET 10 · MewUI · NativeAOT</strong>
</p>

🇷🇺 Русская версия: [README.ru.md](README.ru.md)

## Features

- **Instant access** — the `Shift+Alt+T` global shortcut opens the window above all applications.
- **No "Translate" button** — 150–800 ms debounce, results appear while you type.
- **Google and Bing** — public web endpoints without API keys. Google automatically falls back to Bing when unavailable.
- **Dictionary and phonetics** — translation, transcription and dictionary entries by part of speech (Google).
- **Copy any part** — select a fragment of the translation with the mouse and copy just it (`Ctrl+C`, copy button or context menu).
- **Text-to-speech** — `Ctrl+Enter` starts and stops playback; audio stops when the window closes.
- **One Enter** — copies the selected fragment, selected dictionary word or the whole translation and hides the window.
- **Fully keyboard-driven** — dictionary navigation, provider switching, input clearing.
- **Monochrome UI** — dark graphite theme, `Inter` + `Geist Mono`, no visual noise.
- **Cross-platform** — Windows, macOS, Linux (X11; native Wayland is not supported).
- **Lightweight** — native C# application on MewUI, NativeAOT build, no Electron and no WebView.

## Installation

Ready-to-use builds: **[latest release](https://github.com/nrasix/mean/releases/latest)**.

### Windows

- **Portable build**: `*-windows-x64-portable.zip` — extract and run `mean.exe`. No installation required.

### macOS

- Extract `*-osx-arm64.tar.gz` (Apple Silicon) or `*-osx-x64.tar.gz` (Intel) and run `mean`.
- The build is not signed or notarized by Apple. On first launch use right-click → **Open**, or run:
  ```bash
  xattr -dr com.apple.quarantine ./mean
  ```

### Linux

- Extract `*-linux-x64.tar.gz`, make `mean` executable and run it:
  ```bash
  chmod +x mean
  ./mean
  ```
- Global shortcuts use X11; native Wayland sessions are not supported by the hotkey library.

> **Unsigned build notice.** The current Windows builds are not code-signed, so SmartScreen may show a warning about an unknown publisher.

## Hotkeys

| Shortcut | Action |
| --- | --- |
| `Shift+Alt+T` | Open / hide the window (configurable) |
| `Enter` | Copy the selected fragment, selected word or translation and close |
| `Ctrl+C` | Copy the selected fragment or translation without closing |
| `Ctrl+A` | Select the whole translation when the result area is focused |
| `Ctrl+Enter` | Play / stop text-to-speech |
| `Ctrl+U` | Clear the input |
| `Tab` | Switch between Google and Bing |
| `↑` / `↓` | Navigate dictionary entries |
| `Esc` | Hide the window |

The global shortcut can be changed in Settings (gear icon), along with the provider, languages, debounce delay, autostart and the full hotkey list. The default is `Shift+Alt+T`; if it is already taken, the app falls back to `Ctrl+Shift+Space` (`Cmd+Shift+Space` on macOS). The native context menu is replaced with a custom one for cut / copy / paste / select all.

## How it works

```
Global shortcut
        │
        ▼
MewUI window (C#) ──▶ TranslationService
                           │
                           ├─▶ Google (HttpClient)
                           │        └─ fallback: Google extension endpoint
                           └─▶ Bing (fallback when Google is unavailable)
```

- All network requests run inside the C# application; the UI only consumes the shared `TranslationResponse` contract.
- No API keys are used: the app relies on public Google Translate and Bing Translator web endpoints.
- Settings are stored locally in JSON (`settings.json`).

**Privacy:** the app collects no telemetry and sends data nowhere except the selected translation service. The text is sent directly to Google or Bing.

## Building from source

### Requirements

- [.NET SDK](https://dotnet.microsoft.com/download) 10
- NativeAOT toolchain for your platform (C compiler and linker)

### Development

```bash
dotnet run --project src/Mean.csproj
```

### Release build

```bash
./build.sh
```

The native binary appears in `artifacts/`.

### Checks

```bash
dotnet build src/Mean.csproj -c Release
dotnet run --project src/Mean.csproj -- --self-test
```

The same checks run in CI (`.github/workflows/ci.yml`) for every pull request.

## Release

Releases are built by GitHub Actions when a tag is pushed:

```bash
git tag v1.2.0
git push origin v1.2.0
```

`.github/workflows/release.yml` publishes Windows, macOS (Intel and Apple Silicon) and Linux NativeAOT archives.

## Stack

| Layer | Technologies |
| --- | --- |
| Core | C# / .NET 10, Aprillz.MewUI, NativeAOT |
| Networking | `HttpClient`, Google / Bing public endpoints |
| Fonts | `Inter`, `Geist Mono` (embedded) |

## Known limitations

- Google and Bing are unofficial public endpoints. They may change responses or temporarily rate-limit requests; fallback chains are in place.
- Phonetics and dictionary entries come from Google. The extension fallback and Bing return translations but may omit dictionary entries.
- macOS builds are not notarized, so the first launch requires confirmation.
- Global shortcuts require X11; native Wayland sessions are not supported by the hotkey library.

## License

[MIT](LICENSE) © mean contributors. Free to use, modify and distribute.
