# Project Intercept

Ammo filler for the Roblox game *Project Intercept* (Rocket Works). It keeps building missiles until each total in `list.json` is reached, recovers from disconnects on its own, and reports to Discord.

**Safe by design:** it only sends mouse/keyboard input and reads screenshots (Windows OCR + digit shape matching). No injection, no game memory, no game files. Use it on your own account and private server.

## Get it

Download `ProjectIntercept.exe` from [Releases](../../releases/latest) and run it: one file, nothing to install (Windows 10/11 x64). The exe is built from this source by [GitHub Actions](.github/workflows/build.yml). It is not code-signed, so SmartScreen may warn the first time.

## Use it

Every time it opens, the **Start** tab checks app files, OCR, internet, private server, Roblox and its window size, walk, targets, Discord, Claude Code and updates. Red items block START, orange ones are only warnings.

- **Targets**: the total of each item you want to have.
- **Settings**: private server name, or a link for a server you do not own; record a walk (F6, wait for the beep, walk, F6; keys and mouse camera turns are recorded); Claude Code watcher on/off; Discord token, server ID and channel name.
- While running, the window sits in the taskbar and a small strip shows PAUSE / RESTART / STOP / CLOSE APP. F7 pauses, holding End stops. Closing the window ends everything.
- Discord: `/add`, `/ammo` and `/clear` (owner only).

Roblox must be maximized (not F11 fullscreen) with Windows scaling at **100%** (Settings > System > Display > Scale). A 1920x1080 screen gives a `1920x1009` game view, a 1440x1080 screen `1440x1009`. START stays blocked if the window matches no profile; add other sizes in `Assets/profiles.json`.

## Build it yourself

.NET 9 SDK: `dotnet run --project src/ProjectIntercept`. Pushing a tag such as `v0.3.0` makes the workflow build and publish a release.

## Layout

| Folder | What |
|---|---|
| `Native` | Win32 P/Invoke |
| `Config` | paths, settings (token encrypted with DPAPI), `list.json` goals |
| `Vision` | screenshots, Windows OCR, glyph shape matching |
| `Game` | profiles, catalog, inventory reader, Assembly Control UI, the fill loop |
| `Supervisor` | rejoin / walk to the building / restart the fill |
| `Discord` | status embed, `/add`, `/ammo`, `/clear`, setup test |
| `Watcher` | optional Claude Code watcher (`ProjectIntercept watch`) |
| `Tools` | `ProjectIntercept tool` (shot, ocr, state, key, click, scroll, read, hold, walk, scan, cash, find, close) |
| `App` | start checklist, update check, start/stop engine |
| `UI` | main window, status strip, walk recorder |


Data lives in `%APPDATA%\ProjectIntercept` (override with `PROJECTINTERCEPT_HOME`). `ProjectIntercept selftest` checks assets without touching the game.

## Status

Ported from a PowerShell prototype. Builds and passes `selftest`; live gameplay and Discord paths are not yet tested in this port.
