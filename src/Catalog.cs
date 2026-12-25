using System;
using System.Collections.Generic;
using System.Linq;

namespace IRacingBackup
{
    /// <summary>
    /// Alle bekannten Programme und ihre Speicherorte. Bei Programm-Updates wird nur diese Datei angepasst.
    ///
    /// Regeln:
    ///  - IDs von Teilen und Orten nie ändern, löschen oder neu vergeben (alte Backups verweisen darauf).
    ///  - Include-Muster nur erweitern: Beim Wiederherstellen werden Dateien abgelehnt, die nicht dazu passen.
    ///  - Neuer Speicherort = neuer Ort mit neuer ID, der alte bleibt stehen.
    ///  - Verified erst auf true, wenn die Ordner an einer echten Installation geprüft wurden.
    ///  - Date bei jeder Änderung anpassen.
    /// </summary>
    public static class Catalog
    {
        public const string Date = "25.12.2026";
        public const string LiveriesId = "iracing.liveries";

        private static readonly string[] SimHubSettings =
        {
            @"PluginsData\**", @"DashTemplates\**", @"Settings\**", @"LEDsProfiles\**", @"ShakeIt*\**",
            @"ImageLibrary\**", @"JavascriptExtensions\**", @"NCalcScripts\**", @"DashFonts\**"
        };

        /// <summary>Zwischenspeicher von Programmen mit eingebautem Browser (Electron, CEF).</summary>
        private static readonly string[] BrowserCache =
        {
            @"**\Cache", @"**\Code Cache", @"**\GPUCache", @"**\GPUPersistentCache", @"**\Dawn*Cache", @"**\GrShaderCache", @"**\ShaderCache",
            @"**\Service Worker", @"**\Crashpad", @"**\blob_storage", @"**\VideoDecodeStats", @"**\sentry", @"**\logs", @"**\*.log", @"**\*.tmp",
            @"**\lockfile", @"**\LOCK"
        };

        public static readonly AppDefinition[] Apps =
        {
            // Geprüft am 24.12.2026 an iRacing 2.62.5.22.
            new AppDefinition
            {
                Id = "iracing", Name = "iRacing", Verified = true,
                Processes = new[] { "iRacingUI", "iRacingSim64DX11", "iRacingSim64DX12", "iRacingUpdater" },
                UninstallPattern = @"^iRacing\.com", SearchPattern = "iracing",
                VersionFile = "iRacingSim64DX11.exe",
                RestoreHint = new Text("Nach einem PC- oder Lenkradwechsel in iRacing die Lenkrad- und Pedalkalibrierung kontrollieren.",
                    "After changing PC or wheel, check the wheel and pedal calibration in iRacing."),
                Parts = new[]
                {
                    Part("iracing", "Einstellungen", "Settings", true,
                        Loc("documents", @"{Documents}\iRacing", null, new[]
                        {
                            "setups", "paint", "lapfiles", // eigene Teile; bis Version 1.0 im Hauptteil enthalten
                            "replay", "telemetry", "logs", "screenshots", "videos", "sentry", @"**\*.tmp",
                            "iRacingSim64*.dmp", "iRacingSim64*.log"
                        }),
                        Loc("local", @"{Local}\iRacing", null, new[] { "replay", "paint", "uiResources" }),
                        Loc("ui", @"{Roaming}\iracing-electron", new[] { "config.json" }, null)),
                    Part("iracing.setups", "Setups aller Autos", "Setups for all cars", true,
                        Loc("documents", @"{Documents}\iRacing\setups", null, null)),
                    new BackupPart
                    {
                        Id = Catalog.LiveriesId, Title = new Text("Eigene Liveries (TGA)", "Own liveries (TGA)"), DefaultOn = true, FilterByIRacingId = true,
                        Locations = new[]
                        {
                            Loc("documents", @"{Documents}\iRacing\paint", null, null),
                            Loc("local", @"{Local}\iRacing\paint", null, null)
                        }
                    },
                    Part("iracing.laps", "Best- und Optimal-Laps", "Best and optimal laps", false,
                        Loc("documents", @"{Documents}\iRacing\lapfiles", null, null)),
                    Part("iracing.replays", "Replays", "Replays", false,
                        Loc("documents", @"{Documents}\iRacing\replay", null, null),
                        Loc("local", @"{Local}\iRacing\replay", null, null)),
                    Part("iracing.telemetry", "Telemetrie", "Telemetry", false,
                        Loc("documents", @"{Documents}\iRacing\telemetry", null, null)),
                    Part("iracing.media", "Screenshots und Videos", "Screenshots and videos", false,
                        Loc("screenshots", @"{Documents}\iRacing\screenshots", null, null),
                        Loc("videos", @"{Documents}\iRacing\videos", null, null)),
                    Part("iracing.logs", "Logs und Absturzberichte", "Logs and crash dumps", false,
                        Loc("documents", @"{Documents}\iRacing\logs", null, null),
                        Loc("crash", @"{Documents}\iRacing", new[] { "iRacingSim64*.dmp", "iRacingSim64*.log" }, null))
                }
            },

            // Quelle: docs.racelab.app/docs/faq/backup-my-settings; geprüft am 24.12.2026 an RacelabApps 8.9.0 (Prüfbericht).
            new AppDefinition
            {
                Id = "racelab", Name = "RaceLab", Verified = true,
                Processes = new[] { "RacelabApps", "RaceLab" },
                UninstallPattern = @"^Race ?Lab", SearchPattern = "race ?lab",
                LoginFiles = new[] { Loc("", @"{Roaming}\RacelabApps", new[] { "config.json" }, null) },
                Parts = new[]
                {
                    Part("racelab", "Einstellungen und Layouts", "Settings and layouts", true,
                        Loc("roaming", @"{Roaming}\RacelabApps", new[]
                        {
                            "user-preferences*.json", "config.json", "key_bindings*.json", "vr.json"
                        }, null),
                        Loc("documents", @"{Documents}\RaceLabApps", null, new[] { @"**\logs" }))
                }
            },

            // Quelle: Quellcode github.com/mrbelowski/CrewChiefV4 (UserSettings.cs, Configuration.cs, MacroManager.cs);
            // geprüft am 24.12.2026 an 4.19.6.2 (Prüfbericht).
            new AppDefinition
            {
                Id = "crewchief", Name = "CrewChief", Verified = true,
                Processes = new[] { "CrewChiefV4", "CrewChiefRC" },
                UninstallPattern = @"^Crew ?Chief", SearchPattern = "crew ?chief|britton",
                Parts = new[]
                {
                    Part("crewchief", "Einstellungen, Profile, Makros", "Settings, profiles, macros", true,
                        Loc("settings", @"{Local}\Britton_IT_Ltd", null, null),
                        Loc("local", @"{Local}\CrewChiefV4", null, new[] { "sounds*", @"**\logs" }),
                        Loc("documents", @"{Documents}\CrewChiefV4", null, new[] { "debug", "debugLogs", @"**\logs" }),
                        Loc("rally", @"{Documents}\CrewChiefRC", null, new[] { "DebugLogs", "VoiceRecognitionDebug" })),
                    Part("crewchief.sounds", "Sprachpakete", "Voice packs", false,
                        Loc("local", @"{Local}\CrewChiefV4\sounds", null, null))
                }
            },

            // Quelle: SimHub-Wiki «Copy SimHub configuration to another computer»
            new AppDefinition
            {
                Id = "simhub", Name = "SimHub", Verified = true,
                Processes = new[] { "SimHubWPF" },
                UninstallPattern = @"^SimHub(?! USBD)", SearchPattern = "simhub",
                RestoreHint = new Text("SimHub: Nach einem PC-Wechsel die Lizenzdatei neu einlesen und die Soundkarten-Zuordnung von ShakeIt neu setzen.",
                    "SimHub: after moving to a new PC, load the licence file again and reassign the ShakeIt sound cards."),
                InstallRoot = "SimHub", InstallExe = "SimHubWPF.exe", InstallFolder = "SimHub",
                Parts = new[]
                {
                    Part("simhub", "Einstellungen, Dashboards, Profile", "Settings, dashboards, profiles", true,
                        Loc("program", @"{SimHub}", SimHubSettings, new[] { @"**\Logs", @"PluginsData\Common\_Backups" }),
                        Loc("documents", @"{Documents}\SimHub", null, new[] { @"**\Logs" }),
                        Loc("user", @"{Local}\SimHubWPF", new[] { @"**\user.config" }, null)),
                    Part("simhub.program", "Übriger Programmordner (für PC-Wechsel)", "Rest of program folder (for a new PC)", false,
                        Loc("program", @"{SimHub}", null,
                            SimHubSettings.Concat(new[] { "Logs", "*.log", @"Packages\PackagesInstalled.json" }).ToArray()))
                }
            },

            // Quelle: help.elgato.com, elgato.com «Stream Deck profiles at scale»; geprüft am 24.12.2026 an 8.0.0 (Prüfbericht).
            new AppDefinition
            {
                Id = "streamdeck", Name = "Stream Deck", Verified = true,
                Processes = new[] { "StreamDeck" },
                UninstallPattern = @"^(Elgato )?Stream ?Deck", SearchPattern = "stream ?deck|elgato",
                Parts = new[]
                {
                    Part("streamdeck", "Profile und Einstellungen", "Profiles and settings", true,
                        Loc("roaming", @"{Roaming}\Elgato\StreamDeck", null, new[]
                        {
                            "Plugins", "NodeJS", "Dumps", "Sentry", "Cache.db", @"**\logs", @"**\Cache", @"**\Code Cache", @"**\GPUCache"
                        })),
                    Part("streamdeck.plugins", "Plugins", "Plugins", true,
                        Loc("roaming", @"{Roaming}\Elgato\StreamDeck\Plugins", null, new[] { @"**\logs" }))
                }
            },

            // Quelle: support.steelseries.com (GG-Ordner, PRISM-Backup); geprüft am 24.12.2026 an GG 126.0.0 (Prüfbericht).
            new AppDefinition
            {
                Id = "steelseries", Name = "SteelSeries GG", Verified = true,
                Processes = new[] { "SteelSeriesGG", "SteelSeriesGGClient", "SteelSeriesGGEZ", "SteelSeriesEngine", "SteelSeriesSonar", "SteelSeriesPrism" },
                UninstallPattern = @"^SteelSeries", SearchPattern = "steelseries",
                Parts = new[]
                {
                    Part("steelseries", "Geräteprofile, Sonar, Prism", "Device profiles, Sonar, Prism", true,
                        Loc("gg", @"{ProgramData}\SteelSeries\GG", null, new[]
                        {
                            "guid.json", "coreProps.json", "GGTableMigrations.exe", @"**\logs", @"**\Cache", @"**\Code Cache", @"**\GPUCache", @"**\*.log"
                        }),
                        Loc("engine3", @"{ProgramData}\SteelSeries\SteelSeries Engine 3", null, new[]
                        {
                            "coreProps.json", "discordTokens.json", "sentry-db", @"**\logs", @"**\*.log"
                        }),
                        Loc("prism", @"{Local}\SteelSeries\GG\apps\prism", null, new[] { @"**\logs", @"**\Cache", @"**\*.log" }))
                }
            },

            // ---------------------------------------------------------------- Grafik, Lenkräder, Pedale

            // Ordner geprüft am 24.12.2026 an Treiber 621.47 und NVIDIA App 11.0.9. Drs enthält die 3D-Einstellungen samt Spieleprofilen.
            // Nicht enthalten sind Werte aus der Registrierung: Overlay-Tastenkürzel, Farben, Auflösung.
            new AppDefinition
            {
                Id = "nvidia", Name = "NVIDIA", Verified = true,
                Processes = new[] { "NVIDIA App", "nvcplui", "nvidiaProfileInspector" },
                UninstallPattern = @"^NVIDIA (Grafiktreiber|Graphics Driver|Pilote graphique)", SearchPattern = "^nvidia",
                LoginFiles = new[] { Loc("", @"{Local}\NVIDIA Corporation\NVIDIA app\NvAccount", new[] { "Account.json" }, null) },
                RestoreHint = new Text("NVIDIA: Den PC neu starten, damit der Treiber die 3D-Einstellungen übernimmt. Sie passen am besten zur gleichen Treiberversion.",
                    "NVIDIA: restart the PC so that the driver picks up the 3D settings. They fit best with the same driver version."),
                Parts = new[]
                {
                    Part("nvidia", "3D-Einstellungen und Spieleprofile", "3D settings and game profiles", true,
                        Loc("drs", @"{ProgramData}\NVIDIA Corporation\Drs", new[] { "nvdrsdb0.bin", "nvdrsdb1.bin", "nvdrssel.bin" }, null),
                        Loc("app", @"{Local}\NVIDIA Corporation\NVIDIA app", new[] { "storage.json", "overrides.json" }, null),
                        Loc("overlay", @"{Local}\NVIDIA Corporation\NVIDIA Overlay", new[] { "*Settings.json", "storage.json", "overrides.json", @"AppConfigs\**" }, null),
                        Loc("broadcast", @"{Roaming}\nvidia-broadcast", new[] { "AppSetting.json", "Preferences" }, null))
                }
            },

            // Quelle: docs.simucube.com/TunerSoftware/changelog.html (Tuner.db); Documents\SimucubeTuner nur laut Forum
            new AppDefinition
            {
                Id = "simucubetuner", Name = "Simucube Tuner", Verified = true,
                Processes = new[] { "sc-tuner" },
                UninstallPattern = @"^Simucube(?! 2)", SearchPattern = "simucube|sc-tuner|granite ?devices",
                Profiles = new[] { Loc("", @"{Local}\Simucube\Tuner\profiles", null, null) },
                Parts = new[]
                {
                    Part("simucubetuner", "Profile und Einstellungen", "Profiles and settings", true,
                        Loc("local", @"{Local}\Simucube\Tuner", null, BrowserCache),
                        Loc("documents", @"{Documents}\SimucubeTuner", null, BrowserCache),
                        Loc("roaming", @"{Roaming}\Simucube", new[] { "*.ini" }, null))
                }
            },

            // Quelle: granitedevices.com/wiki/Simucube_2_True_Drive_releases
            new AppDefinition
            {
                Id = "truedrive", Name = "Simucube 2 True Drive", Verified = true,
                Processes = new[] { "Simucube 2 True Drive", "True Drive" },
                UninstallPattern = @"^Simucube 2|True ?Drive", SearchPattern = "simucube 2|true ?drive",
                InstalledAt = new[] { @"{ProgramFiles}\Simucube 2 True Drive" },
                Profiles = new[] { Loc("", @"{Documents}\Simucube 2\cachedprofiles", null, null) },
                Parts = new[]
                {
                    Part("truedrive", "Profile und Lenkradbilder", "Profiles and wheel images", true,
                        Loc("documents", @"{Documents}\Simucube 2", null, new[] { @"**\logs", @"**\*.log" }))
                }
            },

            // Quelle: forum.fanatec.com (Beiträge zu OneFanatec und FanaLab), keine Herstellerangabe
            new AppDefinition
            {
                Id = "fanatec", Name = "Fanatec App / FanaLab",
                Processes = new[] { "Fanatec", "FanatecApp", "FanatecService", "FanaLab" },
                UninstallPattern = @"^(Fanatec|FanaLab)", SearchPattern = "fanatec|fanalab|endor",
                RestoreHint = new Text("Fanatec: Startet die App nach dem Wiederherstellen nicht, die Autolisten im Ordner «xml» löschen; sie werden neu geladen.",
                    "Fanatec: if the app does not start after restoring, delete the car lists in the \"xml\" folder; they are downloaded again."),
                InstalledAt = new[] { @"{ProgramFilesX86}\Fanatec\FanaLab", @"{ProgramFiles}\Fanatec\FanatecUI" },
                Profiles = new[]
                {
                    Loc("", @"{Public}\Fanatec\OneFanatec\Settings", null, new[] { @"**\*.log" }), Loc("", @"{Local}\Fanatec\FanaLab\settings", null, new[] { @"**\*.log" })
                },
                Parts = new[]
                {
                    Part("fanatec", "Profile je Auto", "Profiles per car", true,
                        Loc("app", @"{Public}\Fanatec\OneFanatec", null, new[] { @"**\logs", @"**\*.log", @"**\Cache" }),
                        Loc("fanalab", @"{Local}\Fanatec\FanaLab", null, new[] { @"**\logs", @"**\*.log", @"**\Cache" }),
                        Loc("fanalab-user", @"{Local}\Endor_Fanatec", new[] { @"**\user.config" }, null),
                        Loc("panel-user", @"{Local}\Endor_AG_Fanatec", new[] { @"**\user.config" }, null))
                }
            },

            // Quelle: support.mozaracing.com, Handbuch Pit House
            new AppDefinition
            {
                Id = "moza", Name = "MOZA Pit House",
                Processes = new[] { "MOZA Pit House" },
                UninstallPattern = @"^MOZA", SearchPattern = "moza",
                Profiles = new[] { Loc("", @"{Documents}\MOZA Pit House", new[] { @"**\*.mzpreset", @"PresetLibrary\**" }, null) },
                Parts = new[]
                {
                    Part("moza", "Presets und Einstellungen", "Presets and settings", true,
                        Loc("documents", @"{Documents}\MOZA Pit House", null, new[] { @"**\logs", @"**\*.log" }))
                }
            },

            // Quelle: Asetek SimSports, Release Note RaceHub 4.1
            new AppDefinition
            {
                Id = "asetek", Name = "Asetek RaceHub",
                Processes = new[] { "RaceHub", "Asetek RaceHub" },
                UninstallPattern = @"Asetek|RaceHub", SearchPattern = "asetek|racehub",
                Parts = new[]
                {
                    Part("asetek", "Profile und Einstellungen", "Profiles and settings", true,
                        Loc("roaming", @"{Roaming}\Asetek SimSports\RaceHub", null, BrowserCache))
                }
            },

            // Quelle: support.logi.com/hc/en-us/articles/1500005396981
            new AppDefinition
            {
                Id = "ghub", Name = "Logitech G HUB", Verified = true,
                Processes = new[] { "lghub", "lghub_agent" },
                UninstallPattern = @"^Logitech G ?HUB", SearchPattern = "lghub|logitech g ?hub",
                LoginFiles = new[] { Loc("", @"{Roaming}\LGHUB", new[] { "account.json" }, null) },
                Parts = new[]
                {
                    Part("ghub", "Profile und Einstellungen", "Profiles and settings", true,
                        Loc("local", @"{Local}\LGHUB", new[] { "settings.db", "settings.db-wal", "settings.db-shm", "settings.json", "settings.backup",
                            "privacy_settings.db", "privacy_settings.db-wal", "privacy_settings.db-shm", @"integrations_config\**" }, null))
                }
            },

            // Für diese drei gibt der Hersteller keinen Ordner an. Er wird über «Ordner …» gewählt.
            new AppDefinition
            {
                Id = "simpro", Name = "Simagic SimPro Manager",
                Processes = new[] { "simpro", "simpro2", "simpro3", "AlphaManager" },
                UninstallPattern = @"SimPro ?Manager|^Simagic", SearchPattern = "simpro|simagic|alphamanager",
                Parts = new[] { Part("simpro", "Presets", "Presets", true, Loc("own", @"{Choose}\SimPro Manager", null, BrowserCache)) }
            },
            new AppDefinition
            {
                Id = "heusinkveld", Name = "Heusinkveld SmartControl", Verified = true,
                Processes = new[] { "SmartControl", "Heusinkveld SmartControl" },
                UninstallPattern = @"Heusinkveld|SmartControl", SearchPattern = "heusinkveld|smartcontrol",
                Profiles = new[] { Loc("", @"{Documents}\SmartControl\SmartControl-Presets", null, null) },
                Parts = new[]
                {
                    Part("heusinkveld", "Pedalprofile", "Pedal profiles", true,
                        Loc("data", @"{ProgramData}\Heusinkveld", null, new[] { @"**\Logs", @"**\*.log" }),
                        Loc("documents", @"{Documents}\SmartControl", null, new[] { "*.exe" }),
                        Loc("own", @"{Choose}\SmartControl", null, null)) // eigener Ordner, weil Profile auch frei gespeichert werden
                }
            },
            new AppDefinition
            {
                Id = "hapticonnect", Name = "ButtKicker HaptiConnect",
                Processes = new[] { "bk-connect" },
                UninstallPattern = @"HaptiConnect", SearchPattern = "buttkicker|hapticonnect",
                Parts = new[] { Part("hapticonnect", "Profile", "Profiles", true, Loc("own", @"{Choose}\HaptiConnect", null, null)) }
            },

            // Quelle: Quellcode github.com/nlp80/irFFB. Globale Werte liegen in der Registrierung und fehlen.
            new AppDefinition
            {
                Id = "irffb", Name = "irFFB",
                Processes = new[] { "irFFB" },
                UninstallPattern = @"^irFFB", SearchPattern = "irffb",
                Parts = new[] { Part("irffb", "Einstellungen je Auto", "Settings per car", true, Loc("documents", @"{Documents}", new[] { "irFFB.ini" }, null)) }
            },

            // Quelle: Quellcode github.com/mherbold/MarvinsAIRARefactored
            new AppDefinition
            {
                Id = "maira", Name = "Marvin's Awesome iRacing App",
                Processes = new[] { "MarvinsAIRARefactored", "MarvinsAIRA" },
                UninstallPattern = @"^Marvin.?s (Awesome|AIRA)|^MAIRA", SearchPattern = "maira|marvin.?s ?a",
                Parts = new[]
                {
                    Part("maira", "Einstellungen und Kalibrierung", "Settings and calibration", true,
                        Loc("current", @"{Documents}\MAIRA", null, new[] { "Logs", "Recordings", "*.exe", @"**\*.log" }),
                        Loc("refactored", @"{Documents}\MarvinsAIRA Refactored", null, new[] { "Logs", "Recordings", "*.exe", @"**\*.log" }),
                        Loc("classic", @"{Documents}\MarvinsAIRA", null, new[] { "Logs", "Recordings", "*.exe", @"**\*.log" }))
                }
            },

            // Quelle: simracingstudio.com/post/advanced-hidden-features
            new AppDefinition
            {
                Id = "srs", Name = "SimRacingStudio",
                Processes = new[] { "simracingstudio" },
                UninstallPattern = @"^Sim ?Racing ?Studio", SearchPattern = "simracingstudio",
                Parts = new[]
                {
                    Part("srs", "Einstellungen", "Settings", true,
                        Loc("documents", @"{Documents}\SimRacingStudio 2.0", null, new[] { @"**\logs", @"**\*.log" }))
                }
            },

            // ---------------------------------------------------------------- Streaming, Sprache, Eingabe, VR

            // Quelle: Quellcode github.com/obsproject/obs-studio (OBSApp.cpp). Enthält Stream-Schlüssel.
            new AppDefinition
            {
                Id = "obs", Name = "OBS Studio", Verified = true,
                Processes = new[] { "obs64", "obs32" },
                UninstallPattern = @"^OBS Studio", SearchPattern = "obs-?studio",
                LoginFiles = new[] { Loc("", @"{Roaming}\obs-studio\basic\profiles", new[] { @"*\basic.ini" }, null) },
                RestoreHint = new Text("OBS: Bilder und Videos in Szenen sind nur verknüpft und müssen am selben Ort liegen wie vorher.",
                    "OBS: images and videos used in scenes are only linked and must be in the same place as before."),
                Parts = new[]
                {
                    Part("obs", "Szenen, Profile, Plugin-Einstellungen", "Scenes, profiles, plugin settings", true,
                        Loc("roaming", @"{Roaming}\obs-studio", null, new[]
                        {
                            "logs", "crashes", "profiler_data", "updates", @"plugin_config\obs-browser", @"**\Cache", @"**\Code Cache", @"**\GPUCache"
                        }))
                }
            },

            // Quelle: forum.vb-audio.com/viewtopic.php?p=7250
            new AppDefinition
            {
                Id = "voicemeeter", Name = "Voicemeeter",
                Processes = new[] { "voicemeeter", "voicemeeter_x64", "voicemeeterpro", "voicemeeterpro_x64", "voicemeeter8", "voicemeeter8x64" },
                UninstallPattern = @"^Voicemeeter", SearchPattern = "voicemeeter|vb-audio",
                Parts = new[]
                {
                    Part("voicemeeter", "Einstellungen", "Settings", true,
                        Loc("roaming", @"{Roaming}", new[] { "VoiceMeeter*.xml" }, null),
                        Loc("documents", @"{Documents}\Voicemeeter", null, null))
                }
            },

            // TeamSpeak 5/6: Ordner geprüft am 24.12.2026 an einer echten Installation. TeamSpeak 3: support.teamspeak.com 360002711377
            new AppDefinition
            {
                Id = "teamspeak", Name = "TeamSpeak",
                Processes = new[] { "TeamSpeak", "ts3client_win64", "ts3client_win32" },
                UninstallPattern = @"^TeamSpeak", SearchPattern = "teamspeak|ts3client",
                Parts = new[]
                {
                    Part("teamspeak", "Identitäten, Lesezeichen, Einstellungen", "Identities, bookmarks, settings", true,
                        Loc("roaming", @"{Roaming}\TeamSpeak", null, BrowserCache),
                        Loc("ts3", @"{Roaming}\TS3Client", null, new[] { "cache", "logs", "crashdumps", @"**\*.log" }))
                }
            },

            // Quelle: Änderungsprotokoll von JoyToKey 6.3
            new AppDefinition
            {
                Id = "joytokey", Name = "JoyToKey",
                Processes = new[] { "JoyToKey" },
                UninstallPattern = @"^JoyToKey", SearchPattern = "joytokey",
                Parts = new[] { Part("joytokey", "Tastenprofile", "Key profiles", true, Loc("documents", @"{Documents}\JoyToKey", null, null)) }
            },

            // Quelle: Quellcode OpenKneeboard, ab Version 1.9
            new AppDefinition
            {
                Id = "openkneeboard", Name = "OpenKneeboard",
                Processes = new[] { "OpenKneeboardApp" },
                UninstallPattern = @"^OpenKneeboard", SearchPattern = "openkneeboard",
                Parts = new[] { Part("openkneeboard", "Einstellungen", "Settings", true, Loc("local", @"{Local}\OpenKneeboard\Settings", null, null)) }
            },

            // ---------------------------------------------------------------- Weitere iRacing-Programme

            // Ordner laut Prüfbericht vom 24.12.2026 und paddock.z1racetech.com/manual/files.cfm
            new AppDefinition
            {
                Id = "z1", Name = "Z1 Dashboard", Verified = true,
                Processes = new[] { "Z1Dashboard", "Z1Analyzer", "Z1Server" },
                UninstallPattern = @"^Z1 ?(Dashboard|Analyzer|Server|Racetech)", SearchPattern = "^z1",
                Parts = new[]
                {
                    Part("z1", "Einstellungen, Dashboards, Strecken", "Settings, dashboards, tracks", true,
                        Loc("dashboard", @"{Documents}\Z1Dashboard", null, new[] { @"**\Telemetry", @"**\*.zod", @"**\logs", @"**\*.log" }),
                        Loc("analyzer", @"{Documents}\Z1Analyzer", null, new[] { @"**\Telemetry", @"**\*.zod", @"**\logs", @"**\*.log" }),
                        Loc("server", @"{Documents}\Z1Server", null, new[] { @"**\Telemetry", @"**\*.zod", @"**\logs", @"**\*.log" })),
                    Part("z1.telemetry", "Telemetrie", "Telemetry", false,
                        Loc("dashboard", @"{Documents}\Z1Dashboard", new[] { @"**\Telemetry\**", @"**\*.zod" }, null),
                        Loc("server", @"{Documents}\Z1Server", new[] { @"**\Telemetry\**", @"**\*.zod" }, null))
                }
            },

            // Ordner laut Prüfbericht vom 24.12.2026
            new AppDefinition
            {
                Id = "dre", Name = "Digital Race Engineer", Verified = true,
                Processes = new[] { "DRE Launcher", "DRE" },
                UninstallPattern = @"^Digital Race Engineer", SearchPattern = "iracing-dre|digital race engineer",
                InstalledAt = new[] { @"{Documents}\iRacing-DRE\DRE Launcher.exe" },
                Parts = new[]
                {
                    Part("dre", "Daten und Einstellungen", "Data and settings", true,
                        Loc("documents", @"{Documents}\iRacing-DRE", new[] { @"Data\**", @"Extra\**", "*.ini", "*.config", "*.db", "*.json", "*.xml" }, null))
                }
            },
            new AppDefinition
            {
                Id = "iracingmanager", Name = "iRacingManager", Verified = true,
                Processes = new[] { "iRacingManager" },
                UninstallPattern = @"^iRacing ?Manager", SearchPattern = "iracingmanager",
                Parts = new[] { Part("iracingmanager", "Einstellungen", "Settings", true, Loc("documents", @"{Documents}\iRacingManager", new[] { "*.xml" }, null)) }
            },

            // Ordner geprüft am 24.12.2026 an Version 6.4.2. Setups selbst liegen im Setup-Ordner von iRacing.
            new AppDefinition
            {
                Id = "delta", Name = "Coach Dave Delta", Verified = true, NoBackupNeeded = true,
                Processes = new[] { "Coach Dave Delta" },
                UninstallPattern = @"^Coach Dave", SearchPattern = "coach ?dave",
                LoginFiles = new[] { Loc("", @"{Roaming}\Coach Dave Delta", new[] { "*.json" }, null), Loc("", @"{Profile}", new[] { ".coachdavedelta.settings.json" }, null) },
                Parts = new[]
                {
                    Part("delta", "Einstellungen", "Settings", false,
                        Loc("roaming", @"{Roaming}\Coach Dave Delta", null, BrowserCache.Concat(new[] { @"**\Network" }).ToArray()),
                        // Diese beiden laut coachdaveacademy.com, Help Centre FAQ; ältere Versionen
                        Loc("roaming-old", @"{Roaming}\CoachDaveDelta", null, BrowserCache.Concat(new[] { @"**\Network" }).ToArray()),
                        Loc("profile", @"{Profile}", new[] { ".coachdavedelta.settings.json" }, null))
                }
            },

            // Quelle: help.tradingpaints.com, «Downloader error messages». Die Liveries selbst gehören zu iRacing.
            new AppDefinition
            {
                Id = "tradingpaints", Name = "Trading Paints", Verified = true, NoBackupNeeded = true,
                Processes = new[] { "Trading Paints", "TradingPaints" },
                UninstallPattern = @"^Trading ?Paints", SearchPattern = "trading ?paints|rhinode",
                LoginFiles = new[] { Loc("", @"{Roaming}\TradingPaints Downloader", new[] { "*.xml" }, null) },
                Parts = new[]
                {
                    Part("tradingpaints", "Einstellungen", "Settings", false,
                        Loc("roaming", @"{Roaming}\TradingPaints Downloader", new[] { "*.xml", "*.json", "*.ini" }, null))
                }
            },

            // Ordner laut Prüfbericht vom 24.12.2026. state.db kann die Anmeldung enthalten.
            new AppDefinition
            {
                Id = "garage61", Name = "Garage 61", Verified = true, NoBackupNeeded = true,
                Processes = new[] { "garage61-agent*", "garage61-launcher" },
                UninstallPattern = @"^Garage ?61", SearchPattern = "garage ?-?61",
                VersionNames = Loc("", @"{Roaming}\garage61", new[] { "garage61-agent-*.exe" }, null),
                LoginFiles = new[] { Loc("", @"{Roaming}\garage61-install", new[] { "config" }, null) }, // state.db nicht: kann Tokens enthalten
                Parts = new[]
                {
                    Part("garage61", "Einstellungen des Agents", "Agent settings", false,
                        Loc("roaming", @"{Roaming}\garage61", new[] { "state.db", "state.db-wal", "state.db-shm" }, null),
                        Loc("install", @"{Roaming}\garage61-install", new[] { "config" }, null),
                        Loc("own", @"{Choose}\Garage 61", null, BrowserCache)),
                    Part("garage61.data", "Lokale Daten", "Local data", false, Loc("roaming", @"{Roaming}\garage61\data", null, null))
                }
            },
            new AppDefinition
            {
                Id = "vrs", Name = "Virtual Racing School (VRS One)", Verified = true, NoBackupNeeded = true,
                Processes = new[] { "VrsOne", "VRS-TelemetryLogger" },
                UninstallPattern = @"^VRS\b|^Virtual ?Racing ?School", SearchPattern = "^vrs|virtual ?racing ?school",
                LoginFiles = new[] { Loc("", @"{Documents}\VrsOne", new[] { "settings.json" }, null), Loc("", @"{Documents}\VRS-TelemetryLogger", new[] { "settings.ini" }, null) },
                Parts = new[]
                {
                    Part("vrs", "Einstellungen, Overlays, Tasten", "Settings, overlays, controls", false,
                        Loc("one", @"{Documents}\VrsOne", new[] { "*.json" }, null),
                        Loc("logger", @"{Documents}\VRS-TelemetryLogger", new[] { "settings.ini" }, null),
                        Loc("own", @"{Choose}\VRS", null, BrowserCache))
                }
            },
            // Bekannt aus einem Prüfbericht (iTelemetry 5.0.2), der Speicherort noch nicht.
            new AppDefinition
            {
                Id = "itelemetry", Name = "iTelemetry", NoBackupNeeded = true,
                Processes = new[] { "iTelemetry" },
                UninstallPattern = @"^iTelemetry", SearchPattern = "itelemetry",
                Parts = new[] { Part("itelemetry", "Einstellungen", "Settings", false, Loc("own", @"{Choose}\iTelemetry", null, BrowserCache)) }
            },
            new AppDefinition
            {
                Id = "ioverlay", Name = "iOverlay",
                Processes = new[] { "iOverlay" },
                UninstallPattern = @"^iOverlay", SearchPattern = "ioverlay",
                Parts = new[] { Part("ioverlay", "Einstellungen und Layouts", "Settings and layouts", true, Loc("own", @"{Choose}\iOverlay", null, BrowserCache)) }
            },

            // Quelle: kapps.kutu.ru/faq
            new AppDefinition
            {
                Id = "kapps", Name = "Kapps",
                Processes = new[] { "Kapps" },
                UninstallPattern = @"^Kapps", SearchPattern = "^kapps",
                Parts = new[] { Part("kapps", "Einstellungen und Layouts", "Settings and layouts", true, Loc("roaming", @"{Roaming}\Kapps", null, BrowserCache)) }
            },

            // Quelle: joel-real-timing.com/install_en.html. Die Lizenzdatei liegt woanders und ist an den PC gebunden.
            new AppDefinition
            {
                Id = "jrt", Name = "Joel Real Timing",
                Processes = new[] { "timing" },
                UninstallPattern = @"^Joel Real Timing", SearchPattern = "joel ?real ?timing",
                Parts = new[]
                {
                    Part("jrt", "Einstellungen und Daten", "Settings and data", true,
                        Loc("documents", @"{Documents}\Joel Real Timing", null, new[] { @"**\log_crash_*.txt", @"**\*.log" }))
                }
            },

            // Quelle: forum.motec.com.au, Themen 3332 und 4952
            new AppDefinition
            {
                Id = "motec", Name = "MoTeC i2",
                Processes = new[] { "i2Pro", "i2Std", "i2" },
                UninstallPattern = @"^MoTeC", SearchPattern = "motec",
                Parts = new[]
                {
                    Part("motec", "Projekte und Arbeitsbereiche", "Projects and workspaces", true,
                        Loc("documents", @"{Documents}\MoTeC", null, new[] { @"**\*.ld", @"**\*.ldx", @"**\*.log" }),
                        Loc("projects", @"{Documents}\Motec Projects", null, new[] { @"**\*.ld", @"**\*.ldx", @"**\*.log" }),
                        Loc("roaming", @"{Roaming}\MoTeC", null, new[] { @"**\*.log" }))
                }
            },

            // Quelle: Suchzusammenfassung zu tracktitan.io, nicht im Original bestätigt
            new AppDefinition
            {
                Id = "tracktitan", Name = "Track Titan",
                Processes = new[] { "Track Titan", "Track Titan Ghost", "ghost-desktop-app" },
                UninstallPattern = @"^Track ?Titan", SearchPattern = "track-?_? ?titan|ghost-desktop-app",
                Parts = new[]
                {
                    Part("tracktitan", "Einstellungen", "Settings", true,
                        Loc("ghost", @"{Roaming}\track-titan-ghost-application", null, BrowserCache),
                        Loc("desktop", @"{Roaming}\ghost-desktop-app", null, BrowserCache))
                }
            },

            // Quelle: Quellcode github.com/tariknz/irdashies (storage.ts)
            new AppDefinition
            {
                Id = "irdashies", Name = "irDashies",
                Processes = new[] { "irdashies" },
                UninstallPattern = @"^irdashies", SearchPattern = "irdashies",
                Parts = new[] { Part("irdashies", "Einstellungen und Layouts", "Settings and layouts", true, Loc("roaming", @"{Roaming}\irdashies", null, BrowserCache)) }
            },

            // Quelle: Quellcode github.com/RiddleTime/Race-Element (FileUtil.cs)
            new AppDefinition
            {
                Id = "raceelement", Name = "Race Element",
                Processes = new[] { "RaceElement", "Race Element" },
                UninstallPattern = @"^Race ?Element", SearchPattern = "race ?element",
                Parts = new[]
                {
                    Part("raceelement", "Einstellungen und Layouts", "Settings and layouts", true,
                        Loc("roaming", @"{Roaming}\Race Element", null, new[] { "Log", "DownloadCache", @"**\*.log" }))
                }
            },

            // Quelle: README github.com/parasyte/cartunes
            new AppDefinition
            {
                Id = "cartunes", Name = "CarTunes",
                Processes = new[] { "cartunes" },
                UninstallPattern = @"^CarTunes", SearchPattern = "cartunes|kodewerx",
                Parts = new[] { Part("cartunes", "Einstellungen", "Settings", true, Loc("roaming", @"{Roaming}\KodeWerx\CarTunes\config", null, null)) }
            }
        };

        private static BackupPart Part(string id, string german, string english, bool on, params SourceLocation[] locations)
        {
            return new BackupPart { Id = id, Title = new Text(german, english), DefaultOn = on, Locations = locations };
        }

        private static SourceLocation Loc(string id, string template, string[] include, string[] exclude)
        {
            return new SourceLocation { Id = id, Template = template, Include = include, Exclude = exclude };
        }

        public static BackupPart FindPart(IEnumerable<AppDefinition> apps, string partId)
        {
            return apps.SelectMany(a => a.Parts).FirstOrDefault(p => p.Id == partId);
        }

        public static AppDefinition FindAppOfPart(IEnumerable<AppDefinition> apps, string partId)
        {
            return apps.FirstOrDefault(a => a.Parts.Any(p => p.Id == partId));
        }
    }
}
