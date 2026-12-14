# <img src="assets/AIquota.png" width="36" alt=""> AIquota

A small Windows desktop widget for tracking remaining quotas and reset times across **Claude Code, Codex, Antigravity, and Cursor**.

[Download for Windows](https://github.com/dnrjke/AIquota/releases) · [한국어 가이드](docs/guide.ko.md) · [MIT license](LICENSE)

| Quiet reset bars | Detailed | Display settings |
| :---: | :---: | :---: |
| ![A desktop setup with the header hidden and paired quota and time bars](docs/images/desktop.png) | ![Quotas and reset countdowns for four providers](docs/images/detailed.png) | ![Right-click menu with separate opacity controls](docs/images/menu.png) |

The first screenshot shows the author's desktop setup. The other previews use sample data.

## Get started

1. Download the Windows x64 exe from [Releases](https://github.com/dnrjke/AIquota/releases) and run it, or extract the ZIP. The portable build includes the .NET runtime.
2. Sign in to the apps you use, then run **AIquota.exe**. Each provider refreshes independently.
3. Right-click the panel to change the layout, theme, language, or opacity. Open **Language** and choose a language by its native name. The current selection is checked and saved automatically.

English is the default. AIquota also supports Korean, Japanese, Simplified Chinese, Traditional Chinese, Spanish, French, German, Brazilian Portuguese, and Russian.

Drag the header to move the panel. With **Hide header** enabled, drag a bar or blank area. The widget stays out of Alt+Tab and the taskbar. Double-click the Q icon in the Windows notification area to show or hide it. To quit, choose **Exit** from either menu.

Enable **Start with Windows** in either right-click menu to launch AIquota when you sign in. The panel menu stays open while you adjust the layout, direction, header, theme, or always-on-top setting. Changing **Start with Windows** keeps either menu open.

## Read the bars

Colored bars show **quota left**. Thin colored bars identify weekly limits and the Cursor monthly total. Hover over a compact bar for the exact percentage and reset time when available.

| Layout | What you see |
| --- | --- |
| Detailed | Named limits, remaining percentages, and countdowns |
| Compact | Up to two bars side by side per model group |
| Stacked | Two bars stacked next to each icon |
| Divider | The longer allowance along the bottom edge of each row |
| Reset bars | A countdown and a gray bar that shrinks as the reset approaches |
| Quiet | No numbers. The gray bar fills as the reset approaches |

![Horizontal stacked layout in light mode](docs/images/stacked-wide.png)

New installations start in **Quiet** with **Hide header** enabled, as in the first screenshot. Right-click for **Quiet** and **Detailed**, or open **More layouts** for the other four views. Existing settings are preserved. Enable **Split** to adjust the background and content opacity independently. The widget remembers its position and settings.

## Connections

Right-click the widget, open **Connections** and select a provider. Each entry shows the latest result. The setup window checks standard installation locations and explains how to sign in. **Official setup guide** opens the provider’s website.

| Provider status | Example recovery steps |
| --- | --- |
| ![Connections submenu with sample results](docs/images/connections.png) | ![Antigravity setup and test window](docs/images/setup.png) |

- After installing a CLI or changing PATH, exit AIquota from the tray and reopen it. Choose **Reconnect and test** to read the current session for just that provider. Sign-in takes place in the provider's own app.
- Clear **Show on panel and refresh automatically** to hide a service and skip it during scheduled refreshes and **Refresh now**. Re-enable it from **Connections**. Testing a hidden provider explicitly still works.
- If you hide every service, the panel shows an **AIquota** header with a **Connections** button. Your header preference takes effect again as soon as you re-enable a service.
- **Copy diagnostics** copies the app version, Windows build, provider ID and status code. It excludes usernames, local paths, raw errors, credentials and quota values.
- If a country, organization or subscription restricts access, verify availability with the provider. Changing the display language does not change eligibility.

## Provider setup

| Provider | Local requirement | Automatic refresh |
| --- | --- | --- |
| Claude Code | [Claude Code](https://code.claude.com/docs/en/setup) OAuth login via `claude auth login` in the default directory or `CLAUDE_CONFIG_DIR` | 5 minutes after a change, then 10, then 15 while the reading stays the same |
| Codex | [Codex CLI](https://developers.openai.com/codex/cli/) with `codex login` using ChatGPT. Verify with `codex login status`. | 1 minute after a change, then 2, then 3 while the reading stays the same |
| Antigravity | [Antigravity CLI](https://antigravity.google/docs/cli-getting-started) 1.5.22 or later. Sign in with Google via `agy` and verify with `agy usage`. Gemini API keys do not support this command. | 1 minute after a change, then 2, then 3 while the reading stays the same |
| Cursor | [Cursor desktop](https://cursor.com/download) signed in with the default local profile | 1 minute after a change, then 2, then 3 while the reading stays the same |

Choose **Refresh now** from the right-click menu or click the refresh arrow to refresh the visible providers other than Claude Code. Claude Code is included once its own interval has elapsed. The ring tracks the next refresh among those faster providers. Provider rate limits still apply, including to **Refresh now** and **Reconnect and test**. A retry wait stays in the local settings and still applies after AIquota starts again. During an outage, the widget can show the last successful reading with its observation time.

Available limits depend on your plan. Compact Cursor views prioritize Cursor and external models. Use **Detailed** to see a separate Grok Bot allowance when available. Unified plans may report one shared weekly limit.

## Privacy and compatibility

AIquota runs locally. It calls the installed Codex and Antigravity CLIs. For Claude Code it reads the local OAuth session and requests usage from `api.anthropic.com`. When that access token is near expiry and the login can still be renewed, AIquota takes Claude Code's credential lock, renews the token, and writes the new tokens back to Claude Code's own credential file before the usage request. For Cursor it opens the app's SQLite state database read-only, unseals an encrypted session on this PC, and requests usage from `cursor.com`. AIquota does not copy those credentials into its settings or quota cache.

Settings and recent readings are stored under `%LOCALAPPDATA%\AIquota`. To renew a login, sign in again through the provider's app. Claude and Cursor usage interfaces are unofficial and may change. This project is independent of the providers.

## Build and test

On Windows x64 with the .NET 9 SDK, run these commands in PowerShell from the repository root.

```powershell
dotnet build -c Release
dotnet .\bin\Release\net9.0-windows\AIquota.dll --ui-check
dotnet .\bin\Release\net9.0-windows\AIquota.dll --dpi-check
.\bin\Release\net9.0-windows\AIquota.exe
```

`--ui-check` uses simulated readings. `--dpi-check` checks panel sizing as it moves between displays, reappears after hiding, and reopens at a saved position. `--preview` writes sample PNGs to the current directory. `--check` tests all four providers independently of the panel visibility settings. To test one, pass `claude`, `codex`, `antigravity` or `cursor`. The exit code is 0 if every requested check succeeds, 1 if any provider fails, or 2 for an invalid provider. The portable executable is a Windows GUI application. Pipe output to read it in PowerShell.

```powershell
.\AIquota.exe --check codex | Out-Host
$LASTEXITCODE
```

See [the release notes](CHANGELOG.md) for the portable build command and known limitations.



