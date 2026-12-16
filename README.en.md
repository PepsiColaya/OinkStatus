<p align="center"><img src="docs/icon.svg" width="88" height="88" alt="OinkStatus icon"></p>

# OinkStatus

**English** | [简体中文](README.md)

A lightweight Windows desktop overlay that shows the real-time link status of [Oink](https://github.com/oinkvm/oink) — right next to your mouse cursor, or pinned anywhere on the desktop. It reads Oink's logs and probes the peer port; it never modifies or injects into Oink.

> Unofficial companion project, not affiliated with Oink. Verified against Oink 0.3.7.

## Preview

> The images below are **mockups with test data**, not real desktop screenshots.

Cursor mode (default): a tiny pill follows the cursor, showing just a green dot and latency while everything is fine.

![Cursor mode preview](docs/preview-cursor.svg)

Fixed mode (switchable from the tray menu): shows status, latency, today's disconnect count and a 60-second latency sparkline; draggable, adjustable opacity and scale.

![Fixed mode preview](docs/preview-fixed.svg)

## States

| State | Cursor overlay | Meaning |
|---|---|---|
| Direct / Online | green dot + `2.5 ms · 断线 2` | Link is healthy; the number is TCP probe latency to the peer's port 47470 |
| Reconnecting | amber pulse + `重连中 3s` | Link dropped and Oink is redialing (within 20 s) |
| Unstable | amber pulse + `链路异常 3s` | Oink still reports online, but 2 consecutive probe rounds failed (early warning) |
| Disconnected | red broken-link icon + `已断开 8s` | Offline for more than 20 s |
| Paused | gray pause bars + `已暂停` | Oink sharing is paused (hotkey or UI) |
| Not running | gray dot + `Oink 未运行` | No `oink` process found |
| Idle | gray dot | No log events yet and peer unreachable |

## Features

- **Cursor-following overlay** (default): borderless top-most pill near the pointer, click-through, never steals focus
- **Fixed overlay**: drag anywhere, restores exact position after restart (multi-monitor and high-DPI aware)
- **Tray menu**: display mode, show/hide latency, show/hide disconnect count, opacity (40%–100%), scale (0.8x / 1.0x / 1.25x), always on top, lock position, click-through, reset position, launch at login, quit
- **Real-time**: incremental log tail every 150 ms; concurrent TCP probe every second (800 ms timeout); UI refresh at 10 Hz
- **Zero-config Oink discovery**: auto-detects `%LOCALAPPDATA%\Oink` (also checks `%APPDATA%\Oink`, `%ProgramData%\Oink`; override with `OINKSTATUS_OINK_DIR`)
- **Config**: `%LOCALAPPDATA%\OinkStatus\config.json`
- **Self-check**: `OinkStatus.exe --dump out.txt` prints the current status snapshot and exits

## How it works

```
Oink log tail ────┐
                  ├─→ status aggregation (state machine / debounce / timers) ─→ desktop overlay
Active TCP probe ─┤                                                         └─→ tray & settings
Process monitor ──┘
```

Read-only data sources:

1. **Oink log** `%LOCALAPPDATA%\Oink\Logs\oink.YYYY-MM-DD.log` (file name uses UTC date)
   - `kind="path_transition"`: `network_path=direct / establishing / offline`, `reason=ready / dial_failed / heartbeat_timeout`
   - `kind="link_lost"`: disconnect counting
   - `hotkey: toggle sharing enabled=false`: sharing paused; `NativeInputLifecycle ... kind: HookInstall`: sharing resumed
2. **`%LOCALAPPDATA%\Oink\addresses.json`**: peer candidates `ipv4:port` for the per-second TCP latency probe
3. **Process `oink`**: whether Oink is running

## Run & build

Requirements: 64-bit Windows 10 (1809+) / Windows 11.

### Option 1: Portable package (end users)

Download `OinkStatus-portable-win-x64.zip` from [Releases](../../releases), extract anywhere, and double-click `OinkStatus.exe`. Self-contained single file — **no .NET runtime required**.

### Option 2: From source (needs .NET 8 SDK)

Install [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (includes the .NET 8 Desktop Runtime), then:

```powershell
git clone https://github.com/PepsiColaya/OinkStatus.git
cd OinkStatus

# Run directly (restores, builds, then shows the overlay; no console window)
dotnet run -c Release

# Or publish a single exe (pick one)
# 1) Framework-dependent: ~200 KB, target machine needs .NET 8 Desktop Runtime
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish-fd

# 2) Self-contained single file: ~66 MB, no runtime required
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

No third-party NuGet dependencies — only the WPF / WinForms parts shipped with .NET 8.

## Config (`%LOCALAPPDATA%\OinkStatus\config.json`)

| Field | Default | Description |
|---|---|---|
| `Mode` | `"cursor"` | `cursor` follow mouse / `fixed` pinned |
| `Left` / `Top` | `null` | Fixed-mode position in DIPs; default top-right |
| `Opacity` | `0.85` | 0.2–1.0 |
| `Scale` | `1.0` | 0.5–3.0 |
| `Locked` | `false` | Lock fixed position |
| `ClickThrough` | `false` | Click-through in fixed mode |
| `Topmost` | `true` | Always on top |
| `ShowLatency` | `true` | Show latency in ms |
| `ShowDisconnects` | `true` | Show today's disconnect count |
| `Autostart` | `true` | Launch at login (HKCU Run) |

## Compatibility & notes

- If an Oink update changes its log wording or `addresses.json` schema, detection degrades gracefully (falls back to probe-only; never crashes). Adjusting the matchers in `LogTailer.cs` / `ProbeService.cs` is usually enough.
- The cursor-following pill is local to this machine; it will not appear on the peer's screen while the cursor is over there.
- Binaries are not code-signed; SmartScreen may show "unknown publisher" on first run — choose More info → Run anyway.
- Run OinkStatus as the same Windows user that runs Oink so both share `%LOCALAPPDATA%`.

## Related

- [oinkvm/oink](https://github.com/oinkvm/oink) — the Oink app this tool accompanies (unofficial, read-only observer).

## License

[MIT](LICENSE)
