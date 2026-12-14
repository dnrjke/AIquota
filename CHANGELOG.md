# AIquota release notes

## 0.2.6

- Renew a Claude Code access token that is near expiry while the login itself is still valid, using Claude Code's credential lock, and write the new tokens back before requesting usage.
- The 2026-12-14 login check is recorded in [docs/records/2026-12-14-login.md](docs/records/2026-12-14-login.md). Codex and Antigravity keep renewing inside their own CLIs. Cursor's access and refresh sessions expire together.

## 0.2.5

- Read a Cursor session that the desktop app stores encrypted, then request usage with the existing session.
- Keep each provider's retry wait in the local settings, so starting AIquota again does not query that provider before the wait ends.

## 0.2.4

- Step Claude Code from 5 minutes to 10, then 15, after each reading that matches the previous one. Codex, Antigravity, and Cursor step from 1 minute to 2, then 3. A changed reading returns to the shortest interval.

## 0.2.3

- Poll Claude Code every 15 minutes while the reading stays the same, and every 5 minutes after it changes. Codex, Antigravity, and Cursor stay on a 1-minute poll while their readings change and move to 3 minutes when they do not.
- Keep a manual refresh on Claude's own interval. The top button, panel menu, and tray menu still share one command. A server retry wait still blocks Claude, and the next poll stays on the 15-minute interval.

## 0.2.2

- Keep Antigravity's update check from opening a console window. The check still runs about every 15 minutes, on a windowless console.

## 0.2.1

- Keep the panel on its saved screen pixels when signing in. A mixed-DPI desktop could open it away from the position left in 0.2.0.
- Size the panel for the monitor it appears on. A first launch could show it too small until it was dragged.

## 0.2.0

- Add **Start with Windows** to the panel and tray menus for automatic launch at sign-in.
- Keep the panel menu open during layout, direction, header, theme, and always-on-top changes. Keep either menu open when changing **Start with Windows**.
- Show a recovery header with a **Connections** button when every provider is hidden. Restore the previous header preference as soon as a provider is shown.
- Apply per-monitor DPI when running through `dotnet AIquota.dll`. Check sizing across mixed-DPI displays when moving, showing, and reopening the panel.

## 0.1.0

Windows x64 desktop widget with menus in ten languages, six layouts, independent background and content opacity, and an optional header. New installations start in Quiet mode with the header hidden. The menu keeps Quiet and Detailed at the top and groups the other four views under More layouts. The panel stays out of Alt+Tab. Double-click the Q in the notification area to restore a hidden panel.

### Connections

The Connections submenu includes local client detection, setup instructions in ten languages, per-provider tests, visibility controls and a diagnostic summary without account data. The command-line check returns a nonzero exit code when a requested provider fails.

## Portable build

Run in PowerShell on Windows with the .NET 9 SDK.

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -o bin/portable
```

Each GitHub release also attaches `AIquota.exe` on its own, using the same file name it has inside `AIquota-<version>-win-x64.zip`. Publish a SHA256 file for the exe and for the zip. The exe is the same single-file build, so it runs without extracting the zip.

## Limitations

The executable is unsigned. The portable build bundles the runtime. It still needs the provider apps or CLIs described in the [README](README.md). Provider APIs and the available quota windows may change. The automated checks use sample data and do not verify usage against each provider's dashboard.


