# Windows 10 & Windows 11 Compatibility Matrix

## Target & Deployment Configuration

- **TargetFramework**: `net8.0-windows10.0.19041.0`
- **TargetPlatformMinVersion**: `10.0.19041.0` (Windows 10 version 2004)
- **Windows App SDK**: `1.6.250205002` (`WindowsPackageType=None`, `WindowsAppSDKSelfContained=true`)
- **Architecture**: `x64` (primary), `ARM64` (supported in project configuration)

## Verified vs. Platform-Abstracted Behavior

| Feature / API | Windows 11 (Build 22000+) | Windows 10 (Build 19041+) | Graceful Fallback Strategy |
| :--- | :--- | :--- | :--- |
| **Overlay Windowing** (`WS_EX_TOOLWINDOW`, `WS_EX_LAYERED`, `SetWindowRgn`) | Native rounded region & alpha | Native rounded region & alpha | Works identically across Win10 & Win11 |
| **DWM Window Corner Attribute** (`DWMWA_WINDOW_CORNER_PREFERENCE`) | Applied (`DWMWCP_DONOTROUND`) | Not supported prior to Win11 | Guarded by `WindowsVersionInfo.SupportsDwmRoundedCorners` |
| **Settings Backdrop** (`MicaBackdrop`) | Enabled | Not supported on Win10 | Guarded by `WindowsVersionInfo.IsWindows11` with dark surface fallback |
| **Icon Font** | `Segoe Fluent Icons` | `Segoe MDL2 Assets` | Dual font stack `"Segoe Fluent Icons, Segoe MDL2 Assets"` |
| **GSMTC Media (`Windows.Media.Control`)** | Supported | Supported (1809+) | Wrapped in `try/catch`; app continues if unavailable |
| **OS Notification Listener (`UserNotificationListener`)** | Requires package identity / consent | Requires package identity / consent | Opt-in only; unpackaged builds gracefully fall back to in-app adapter |
| **DPI Awareness** | `PerMonitorV2` | `PerMonitorV2` | `GetDpiForWindow` / `GetDpiForMonitor` fallback to 96 DPI |

> **Important Note on Testing**:
> Automated build, xUnit suite (12 tests), and live application launch verification were executed on **Windows 11 (Build 26300 / 26H2, x64)**. Windows 10 runtime behavior uses documented Win32/WinAppSDK 1.6 APIs with minimum build `19041` guards and should be smoke-tested on a physical or VM Windows 10 2004+ image prior to wide distribution.
