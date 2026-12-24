# iRbackup

> [!WARNING]
> **Very early preview.** This project only started on 24 December 2026. Expect bugs, and always keep a second backup of anything important.

iRbackup backs up and restores the settings of iRacing and the programs around it: SimHub, RaceLab, CrewChief, Simucube, Fanatec, Stream Deck and more. One EXE for Windows 11, each program can be ticked separately, with optional password encryption. This is a VERY EARLY PREVIEW: the project only started on 24 December 2026, so expect bugs and always keep a second backup. Help is very welcome: test your hardware, report storage locations, improve the code or the translation.

🇩🇪 [Deutsche Anleitung](README.de.md)

![Choosing what to back up](docs/images/backup.png)

## Features

- **Pick each program** separately, for backup and for restore. Installed programs are detected and ticked for you.
- **iRacing in detail:** settings, car setups and your own TGA liveries. Best and optimal laps, replays, telemetry and screenshots are optional.
- **Encryption on request:** AES-256 with a password you choose, file names included. The [file format](docs/encryption.md) is documented.
- **Share profiles:** list single wheelbase and pedal profiles, e.g. Simucube and Fanatec, and export them to a folder.
- **Safe restore:** every file is verified, version differences are shown, and the current state is saved first.
- **Program list:** a text file next to each backup lists all installed programs and their versions.
- English and German. No installer, no telemetry, no network access.

![Sharing wheelbase profiles](docs/images/profiles.png)

## Getting started

**[Download iRbackup.exe](../../releases)** and start it. There is no installer. The EXE is not signed, so Windows SmartScreen may warn on first start.

You can also build it yourself. This takes one command and needs nothing but Windows 11, because the compiler is part of the included .NET Framework:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

The script runs all tests and then creates `dist\iRbackup.exe`.

1. **Back up:** choose the backup folder, check the ticks, click **Create backup**.
2. **Restore:** choose a backup, tick the programs, click **Restore selected**. Install the same program versions first.
3. **Program in another place?** Use **Folders …** to choose its folder.

## Supported programs

⬜ becomes ✅ once somebody has backed up **and** restored a program on a real PC and the program then worked with the restored settings. Nothing has passed this test yet.

The maintainer owns a **Simucube** wheelbase and can test that one. **Fanatec, MOZA, Asetek, Simagic and other hardware cannot be tested by the maintainer**, so your help is needed there. [Report a test result](../../issues/new?template=test_result.yml)

### Simulator

| Tested | Program | Storage location | Who can test |
|:---:|---|---|---|
| ⬜ | iRacing | checked on a real installation | anyone |

### Wheelbases, pedals and rig

| Tested | Program | Storage location | Who can test |
|:---:|---|---|---|
| ⬜ | Simucube Tuner | checked on a real installation | maintainer |
| ⬜ | Simucube 2 True Drive | checked on a real installation | maintainer |
| ⬜ | Fanatec App / FanaLab | from documentation or source code | **testers wanted** |
| ⬜ | MOZA Pit House | from documentation or source code | **testers wanted** |
| ⬜ | Asetek RaceHub | from documentation or source code | **testers wanted** |
| ⬜ | Simagic SimPro Manager | unknown, folder must be chosen | **testers wanted** |
| ⬜ | Logitech G HUB | checked on a real installation | anyone |
| ⬜ | Heusinkveld SmartControl | checked on a real installation | anyone |
| ⬜ | ButtKicker HaptiConnect | unknown, folder must be chosen | **testers wanted** |
| ⬜ | irFFB | from documentation or source code | **testers wanted** |
| ⬜ | Marvin's Awesome iRacing App | from documentation or source code | **testers wanted** |
| ⬜ | SimRacingStudio | from documentation or source code | **testers wanted** |

### Overlays, dashboards and telemetry

| Tested | Program | Storage location | Who can test |
|:---:|---|---|---|
| ⬜ | RaceLab | checked on a real installation | anyone |
| ⬜ | SimHub | checked on a real installation | anyone |
| ⬜ | Z1 Dashboard | checked on a real installation | anyone |
| ⬜ | Garage 61 | checked on a real installation | anyone |
| ⬜ | iTelemetry | unknown, folder must be chosen | **testers wanted** |
| ⬜ | Virtual Racing School (VRS One) | checked on a real installation | anyone |
| ⬜ | iOverlay | from documentation or source code | **testers wanted** |
| ⬜ | Kapps | from documentation or source code | **testers wanted** |
| ⬜ | Joel Real Timing | from documentation or source code | **testers wanted** |
| ⬜ | MoTeC i2 | from documentation or source code | **testers wanted** |
| ⬜ | Track Titan | from documentation or source code | **testers wanted** |
| ⬜ | irDashies | from documentation or source code | **testers wanted** |
| ⬜ | Race Element | from documentation or source code | **testers wanted** |
| ⬜ | OpenKneeboard | from documentation or source code | **testers wanted** |

### Spotter, setups, liveries and helpers

| Tested | Program | Storage location | Who can test |
|:---:|---|---|---|
| ⬜ | CrewChief | checked on a real installation | anyone |
| ⬜ | Coach Dave Delta | checked on a real installation | anyone |
| ⬜ | Digital Race Engineer | checked on a real installation | anyone |
| ⬜ | Trading Paints | checked on a real installation | anyone |
| ⬜ | iRacingManager | checked on a real installation | anyone |
| ⬜ | CarTunes | from documentation or source code | **testers wanted** |

### Streaming, voice, input and graphics

| Tested | Program | Storage location | Who can test |
|:---:|---|---|---|
| ⬜ | OBS Studio | checked on a real installation | anyone |
| ⬜ | Stream Deck | checked on a real installation | anyone |
| ⬜ | SteelSeries GG | checked on a real installation | anyone |
| ⬜ | NVIDIA | checked on a real installation | anyone |
| ⬜ | Voicemeeter | from documentation or source code | **testers wanted** |
| ⬜ | TeamSpeak | from documentation or source code | **testers wanted** |
| ⬜ | JoyToKey | from documentation or source code | **testers wanted** |

"Checked on a real installation" only means that the folders exist where the tool looks for them. The tool shows "unverified" for all others.

## Good to know

- **A forgotten password cannot be recovered.** Without it, an encrypted backup is lost.
- Unencrypted backups can contain credentials, e.g. the OBS stream key. The program list can contain login names. **Never attach backups or program lists to an issue.**
- Next to an encrypted backup, the program list stays readable but contains no login names.
- Files that exist only on the PC are kept when restoring.
- Not included: registry entries, tracks, cars and the programs themselves.

## Contributing

Every kind of help is welcome: testing hardware, reporting storage locations, code, translations, ideas. See [CONTRIBUTING.md](CONTRIBUTING.md). For security problems see [SECURITY.md](SECURITY.md).

## Licence and trademarks

[GPL-3.0](LICENSE). iRbackup is an independent hobby project. It is not affiliated with or endorsed by iRacing.com Motorsport Simulations or any other vendor named here. All names belong to their owners.
