# DynamicIslandWindows

A native **Windows 10 & Windows 11** desktop activity hub inspired by Apple's Dynamic Island and crafted with **WinUI 3**, **Windows App SDK 1.6**, **Windows Composition**, **Win32 overlay hosting**, **SQLite**, and **.NET 8**.

---

## Download (Windows x64)

Self-contained portable build — includes the .NET 8 and Windows App SDK runtimes:

1. Go to the **[Latest Release](https://github.com/ansh1501100-rgb/DynamicIslandWindows/releases/latest)** (or click **[Direct Download: `DynamicIslandWindows-v1.0.0-win-x64.zip`](https://github.com/ansh1501100-rgb/DynamicIslandWindows/releases/latest/download/DynamicIslandWindows-v1.0.0-win-x64.zip)**, ~62 MB).
2. Right-click the ZIP → **Extract All...** to a folder of your choice.
3. Open the folder and run **`DynamicIsland.App.exe`**.
4. If Windows SmartScreen warns about an unrecognized app, click **More info** → **Run anyway**.

---

## Key Capabilities

- **Floating Transparent Overlay (`OverlayWindow` + `OverlayWindowController`)**
  - Borderless, topmost, tool-window overlay (`WS_EX_TOOLWINDOW`, `WS_EX_NOACTIVATE` in passive mode, `WS_EX_LAYERED`, `SetWindowRgn` rounded hit-testing).
  - Non-activating passive updates; interactive mode when expanded or keyboard-focused.
  - Multi-monitor enumeration, PerMonitorV2 DPI awareness, display-disconnect fallback, and `WM_DISPLAYCHANGE` / `WM_DPICHANGED` recovery.
- **Composition Spring Animation Engine (`CompositionAnimationEngine` + `SpringGeometryInterpolator`)**
  - Vsync-locked (`CompositionTarget.Rendering`) coherent morphing of `CapsuleGeometry` (`Width`, `Height`, `PositionX`, `PositionY`, `CornerRadius`, `Opacity`, `ContentOpacity`, `ContentScale`).
  - Supports mid-flight interruption/reversal, reduced-motion accessibility, and Composition-animated audio waveform visualizer.
- **Unified Event-Driven Backend (`DynamicIsland.Engine`)**
  - Bounded `ChannelEventBus` -> `EventProcessor` -> `ActivityManager` (lifecycle: `Created` → `Pending` → `Active` → `Suspended` → `Stale` → `Completed` → `Dismissed`).
  - `PriorityScheduler` prevents low-priority background telemetry from interrupting active/expanded user activities.
  - Formal `PresentationStateMachine` separating Activity, Presentation (`Hidden`, `Compact`, `Minimal`, `Expanded`, `TemporaryNotification`, `Transitioning`), Window, and Interaction states.
- **Real Windows Integrations**
  - **Music (`GsmtcMediaIntegration`)**: Windows GSMTC multi-session detection, Spotify/browser/player support, Play/Pause/Next/Previous, timeline progress, and bounded LRU album artwork caching.
  - **Timers (`TimerService`)**: Monotonic `Stopwatch` timers with start, pause, resume, reset, cancel, and completion alerts.
  - **Downloads (`DownloadService`)**: Streaming `HttpClient` download manager with speed/ETA + adapter API for external integrations.
  - **Notifications (`WindowsNotificationIntegration`)**: Privacy-conscious adapter with grouping, deduplication, expiration, and opt-in OS `UserNotificationListener`.
  - **Battery (`PowerBatteryIntegration`)**: `GetSystemPowerStatus` with charging transitions, low/critical warnings, and desktop no-battery safety.
  - **System Telemetry (`SystemTelemetryIntegration`)**: Low-overhead CPU, RAM, and network throughput sampling.
- **Settings, Persistence & Plugins**
  - Full Fluent **Settings Window** (General, Appearance, Animations, Activities, Behavior, Privacy & History, Demo & Plugins).
  - Atomic JSON configuration (`%LocalAppData%\DynamicIslandWindows\settings.json`) with corrupt-file recovery.
  - SQLite local activity history (`%LocalAppData%\DynamicIslandWindows\history.db`) with retention purge and clear-history controls.
  - Modular `IIslandActivity` plugin host with trust & metadata validation (`FocusSessionPlugin` included).
  - Built-in **System Tray Icon** for quick expand/collapse, show/hide, 5m timer, Demo Mode, Settings, and Exit.

---

## Solution Structure

- `src/DynamicIsland.Core` — Domain models, design tokens, `CapsuleGeometry`, settings schemas, and service interfaces.
- `src/DynamicIsland.Platform` — Win32 P/Invoke, OS version/capability detection, multi-monitor DPI math, tray icon, startup registration.
- `src/DynamicIsland.Storage` — Atomic JSON settings store and SQLite activity history repository.
- `src/DynamicIsland.Engine` — `ChannelEventBus`, `EventProcessor`, `ActivityManager`, `PriorityScheduler`, `PresentationStateMachine`, `SpringGeometryInterpolator`.
- `src/DynamicIsland.Activities` — `TimerService`, `DownloadService`, `DemoActivityService`.
- `src/DynamicIsland.Integrations` — GSMTC media, Power/Battery, System telemetry, Windows notification adapter, artwork cache.
- `src/DynamicIsland.Plugins` — `IIslandActivity` contract, `PluginHost`, and built-in `FocusSessionPlugin`.
- `src/DynamicIsland.UI` — `CompositionAnimationEngine`, MVVM ViewModels, `IslandCapsuleView`, `WaveformVisualizer`, `SettingsWindow`.
- `src/DynamicIsland.App` — WinUI 3 host executable, DI composition root, `OverlayWindow`, structured file logger.
- `tests/DynamicIsland.Tests` — xUnit unit & integration test suite.

---

## Build, Test, and Run

### Prerequisites
- Windows 10 version 2004 (build 19041) or newer, or Windows 11.
- .NET 8 SDK (`8.0.4xx`) or Visual Studio 2022 with **WinUI application development** workload.

### CLI Build & Test
```powershell
dotnet restore DynamicIslandWindows.sln
dotnet build DynamicIslandWindows.sln -c Debug -p:Platform=x64
dotnet test .\tests\DynamicIsland.Tests\DynamicIsland.Tests.csproj -c Debug -p:Platform=x64
```

### Run with Demo Mode or Settings Open
```powershell
.\src\DynamicIsland.App\bin\x64\Debug\net8.0-windows10.0.19041.0\DynamicIsland.App.exe --demo
```

Supported CLI flags:
- `--demo`: Starts simulated music, timer, download, and periodic notifications immediately.
- `--settings`: Opens the Settings window on startup.
- `--minimized`: Passed automatically by Windows startup registration.
- `--smoke-test`: Runs startup sequence, verifies initialization, and exits cleanly.

See [docs/WINDOWS_COMPATIBILITY.md](docs/WINDOWS_COMPATIBILITY.md) and [docs/RELEASE_AND_INSTALL.md](docs/RELEASE_AND_INSTALL.md) for compatibility notes and Release packaging/installation.
