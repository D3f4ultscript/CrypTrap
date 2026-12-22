# CrypTrap

A fast, free Roblox launcher for Windows. One single EXE, no installer. An alternative to Bloxstrap, Fishstrap and Voidstrap.

> CrypTrap is an unofficial third-party tool. It is not affiliated with or endorsed by Roblox Corporation.

## Features

- **Install and update**: downloads the latest Roblox version automatically
- **Versions**: download, pin and delete old versions (downgrade)
- **Accounts**: several Roblox accounts, log in via browser or paste a token. Tokens are encrypted with Windows DPAPI and stay on your PC
- **Groups and multi-instance**: start several accounts at once, same server or separate servers with a delay
- **Home, Servers, Library**: game search, discover lists, server browser (join by Job ID, hide full servers, invite links), favorites and recent games
- **Stats**: playtime for 7 days, 30 days or all time, charts by day and hour, activity calendar, top games, records, recent sessions
- **Update hint**: a button appears in the sidebar when a new CrypTrap version is out
- **Tweaks**: FastFlags, one-click profiles (Default, Performance, Quality, Potato), FPS limit, graphics quality, MSAA, rendering API, custom FastFlags (JSON), CPU boost
- **Mods**: swap cursor, death sound, font or any game file, with automatic backup and restore
- **Import** mods and FastFlags from Bloxstrap, Fishstrap and Voidstrap
- **Discord Rich Presence** with join and view-game buttons
- **Tray icon**, start with Windows, close to tray, break reminder, default launcher for Roblox links
- 26 themes, 20 dark and 6 light, each with its own full color palette, settings backup, log file

## Download

Get CrypTrap from [crypticbio.lol](https://crypticbio.lol/#cryptrap). The download is a small loader: it installs the newest version and keeps it up to date.

Requirements: Windows 10/11 (64-bit). The browser login needs the Microsoft Edge WebView2 runtime (included in Windows 11).

## Build from source

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows.

```powershell
git clone https://github.com/D3f4ultscript/CrypTrap.git
cd CrypTrap
dotnet build -c Debug
```

Single-file release build:

```powershell
dotnet publish -c Release -o publish
```

The result is `publish/CrypTrap.exe`.

## Project layout

| Folder | Content |
| --- | --- |
| `Pages/` | One page per tab (Home, Servers, Library, Stats, Versions, Accounts, Tweaks, Mods, Settings) |
| `Services/` | Logic: Roblox install, launching, accounts, FastFlags, mods, Discord, game info |
| `Controls/` | Custom WPF controls and animations |
| `Themes/` | Theme palettes (`Themes.cs`) and control styles (`Theme.xaml`) |
| `Assets/` | Icons |

Your data is stored in `%LocalAppData%\CrypTrap`.

**User counter (on by default, can be turned off):** the sidebar shows how many people use CrypTrap and how many are online. Unless you turn off "Count me in the user numbers" in Settings, CrypTrap sends a random anonymous ID (no name, account, IP log or PC data) to `cryptrap.crypticbio.lol` every 2 minutes. The server code is in [`server/stats.py`](server/stats.py).

**Update check:** on start and every few hours CrypTrap reads the public file `version.json` from `cryptrap.crypticbio.lol` to see whether a newer version exists. It sends nothing about you.

## Contributing

Pull requests and issues are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md). For security problems, read [SECURITY.md](SECURITY.md) first.

## License

[MIT](LICENSE)
