# Project Intercept

Ammo filler for the Roblox game *Project Intercept* (Rocket Works). It keeps building missiles until each total in `list.json` is reached, recovers from disconnects on its own, and reports to Discord.

**Safe by design:** it only sends mouse/keyboard input and reads screenshots (Windows OCR + digit shape matching). No injection, no game memory, no game files. Use it on your own account and private server.

## Build and run

Windows 10/11, .NET 9 SDK.

```
dotnet build src/ProjectIntercept -c Release
src/ProjectIntercept/bin/Release/net9.0-windows10.0.19041.0/ProjectIntercept.exe
```

First start opens **Setup**: your private server name, or a private server link for a server you do not own (rejoin then opens the link instead of using the Servers tab), record a walk (F6 start/stop), Claude Code watcher on/off, Discord (token, server ID, channel name), then **Save and launch**. Roblox must be maximized (profile `1440x1009`; add other sizes to `Assets/profiles.json`).

## Controls

F7 pause/resume, hold End to abort. `/add` and `/ammo` in Discord (owner only).

## Layout

| Folder | What |
|---|---|
| `Native` | Win32 P/Invoke |
| `Config` | paths, settings (token encrypted with DPAPI), `list.json` goals |
| `Vision` | screenshots, Windows OCR, glyph shape matching |
| `Game` | profiles, catalog, inventory reader, Assembly Control UI, the fill loop |
| `Supervisor` | rejoin / walk to the building / restart the fill |
| `Discord` | status embed, `/add`, `/ammo`, setup test |
| `Watcher` | optional Claude Code watcher (`ProjectIntercept watch`) |
| `Tools` | `ProjectIntercept tool shot|ocr|key|click|scroll` |
| `UI` | setup wizard, status strip, walk recorder |

Data lives in `%APPDATA%\ProjectIntercept` (override with `PROJECTINTERCEPT_HOME`). `ProjectIntercept selftest` checks assets without touching the game.

## Status

Ported from a PowerShell prototype. Builds and passes `selftest`; live gameplay and Discord paths are not yet tested in this port.
