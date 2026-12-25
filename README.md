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
- **Program list:** a text file next to each backup lists all installed programs and their versions, and user names where they can be read.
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

⬜ becomes ✅ once somebody has backed up **and** restored a program on a real PC and the program then worked with the restored settings.

**Backup not required** applies to online services such as Garage 61, VRS One, Coach Dave Delta, Trading Paints and iTelemetry, whose data belongs to your account. The program list then records that they were installed, in which version and, where readable, with which user name. After a reinstall you just sign in again. Here ✅ means that this information was correct. If you want to keep local settings such as VRS overlays, you can still tick these programs by hand.

The maintainer owns a **Simucube** wheelbase and can test that one. **Fanatec, MOZA, Asetek, Simagic and other hardware cannot be tested by the maintainer**, so your help is needed there. [Report a test result](../../issues/new?template=test_result.yml)

### Simulator

| Tested | Program | Backup | Storage location | Who can test |
|:---:|---|---|---|---|
| ⬜ | iRacing | yes | checked on a real installation | anyone |

### Wheelbases, pedals and rig

| Tested | Program | Backup | Storage location | Who can test |
|:---:|---|---|---|---|
| ✅ | Simucube Tuner | yes | checked on a real installation | maintainer |
| ⬜ | Simucube 2 True Drive | yes | checked on a real installation | maintainer |
| ⬜ | Fanatec App / FanaLab | yes | from documentation or source code | **testers wanted** |
| ⬜ | MOZA Pit House | yes | from documentation or source code | **testers wanted** |
| ⬜ | Asetek RaceHub | yes | from documentation or source code | **testers wanted** |
| ⬜ | Simagic SimPro Manager | once you have chosen its folder | unknown, folder must be chosen | **testers wanted** |
| ⬜ | Logitech G HUB | yes | checked on a real installation | anyone |
| ⬜ | Heusinkveld SmartControl | yes | checked on a real installation | anyone |
| ⬜ | ButtKicker HaptiConnect | once you have chosen its folder | unknown, folder must be chosen | **testers wanted** |
| ⬜ | irFFB | yes | from documentation or source code | **testers wanted** |
| ⬜ | Marvin's Awesome iRacing App | yes | from documentation or source code | **testers wanted** |
| ⬜ | SimRacingStudio | yes | from documentation or source code | **testers wanted** |

### Overlays, dashboards and telemetry

| Tested | Program | Backup | Storage location | Who can test |
|:---:|---|---|---|---|
| ✅ | RaceLab | yes | checked on a real installation | anyone |
| ✅ | SimHub | yes | checked on a real installation | anyone |
| ⬜ | Z1 Dashboard | yes | checked on a real installation | anyone |
| ⬜ | Garage 61 | **not required**: installation and user name only | checked on a real installation | anyone |
| ⬜ | iTelemetry | **not required**: installation only | unknown | **testers wanted** |
| ⬜ | Virtual Racing School (VRS One) | **not required**: installation and user name only | checked on a real installation | anyone |
| ⬜ | iOverlay | yes | from documentation or source code | **testers wanted** |
| ⬜ | Kapps | yes | from documentation or source code | **testers wanted** |
| ⬜ | Joel Real Timing | yes | from documentation or source code | **testers wanted** |
| ⬜ | MoTeC i2 | yes | from documentation or source code | **testers wanted** |
| ⬜ | Track Titan | yes | from documentation or source code | **testers wanted** |
| ⬜ | irDashies | yes | from documentation or source code | **testers wanted** |
| ⬜ | Race Element | yes | from documentation or source code | **testers wanted** |
| ⬜ | OpenKneeboard | yes | from documentation or source code | **testers wanted** |

### Spotter, setups, liveries and helpers

| Tested | Program | Backup | Storage location | Who can test |
|:---:|---|---|---|---|
| ⬜ | CrewChief | yes | checked on a real installation | anyone |
| ⬜ | Coach Dave Delta | **not required**: installation and user name only | checked on a real installation | anyone |
| ⬜ | Digital Race Engineer | yes | checked on a real installation | anyone |
| ⬜ | Trading Paints | **not required**: installation and user name only | checked on a real installation | anyone |
| ⬜ | iRacingManager | yes | checked on a real installation | anyone |
| ⬜ | CarTunes | yes | from documentation or source code | **testers wanted** |

### Streaming, voice, input and graphics

| Tested | Program | Backup | Storage location | Who can test |
|:---:|---|---|---|---|
| ✅ | OBS Studio | yes | checked on a real installation | anyone |
| ⬜ | Stream Deck | yes | checked on a real installation | anyone |
| ⬜ | SteelSeries GG | yes | checked on a real installation | anyone |
| ⬜ | NVIDIA | yes | checked on a real installation | anyone |
| ⬜ | Voicemeeter | yes | from documentation or source code | **testers wanted** |
| ⬜ | TeamSpeak | yes | from documentation or source code | **testers wanted** |
| ⬜ | JoyToKey | yes | from documentation or source code | **testers wanted** |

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
