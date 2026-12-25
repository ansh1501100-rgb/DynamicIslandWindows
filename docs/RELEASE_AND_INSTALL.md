# Release Build, Installation, and Uninstallation

## 1. Release Build (x64)

Build the entire solution in `Release|x64`:

```powershell
dotnet build DynamicIslandWindows.sln -c Release -p:Platform=x64
```

Publish a self-contained unpackaged x64 distribution directory (includes Windows App SDK runtime dependencies):

```powershell
dotnet publish .\src\DynamicIsland.App\DynamicIsland.App.csproj -c Release -p:Platform=x64 -r win-x64 --self-contained true -o .\dist\win-x64
```

## 2. Installing for Current User

Run the provided installer script after publishing:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\Install-DynamicIsland.ps1
```

Options:
- `-EnableStartup`: Registers `DynamicIslandWindows` in `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.
- `-InstallDir`: Custom installation path (defaults to `%LocalAppData%\Programs\DynamicIslandWindows`).

The installer:
1. Copies the published `win-x64` binaries and assets to `%LocalAppData%\Programs\DynamicIslandWindows`.
2. Creates a Start Menu shortcut (`Dynamic Island`).
3. Optionally registers launch-at-startup.

## 3. Uninstalling

Run the uninstaller script:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\Uninstall-DynamicIsland.ps1
```

Pass `-RemoveUserData` to also remove `%LocalAppData%\DynamicIslandWindows` (`settings.json`, `history.db`, and `logs\`).
