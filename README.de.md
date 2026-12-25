# iRbackup

> [!WARNING]
> **Sehr frühe Vorschau.** Das Projekt ist erst am 24. Dezember 2026 gestartet. Rechne mit Fehlern und behalte von allem Wichtigen ein zweites Backup.

iRbackup sichert die Einstellungen von iRacing und den Programmen darum herum und spielt sie zurück: SimHub, RaceLab, CrewChief, Simucube, Fanatec, Stream Deck und weitere. Eine EXE für Windows 11, jedes Programm einzeln wählbar, auf Wunsch mit Passwort verschlüsselt. SEHR FRÜHE VORSCHAU: Das Projekt ist erst am 24. Dezember 2026 gestartet. Rechne mit Fehlern und behalte ein zweites Backup. Mitarbeit ist sehr erwünscht: testen, Speicherorte melden, Code oder Übersetzung verbessern.

🇬🇧 [English version](README.md) · [Liste der Programme mit Teststand](README.md#supported-programs)

## Herunterladen

**[iRbackup.exe herunterladen](../../releases)** und starten, eine Installation ist nicht nötig. Die EXE ist nicht signiert, deshalb kann Windows SmartScreen beim ersten Start warnen.

Du kannst sie auch selbst erstellen. Ein Befehl genügt, und ausser Windows 11 braucht es nichts, weil der Compiler zum enthaltenen .NET Framework gehört:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

Das Skript führt alle Tests aus und erzeugt `dist\iRbackup.exe`.

## Benutzen

- **Sichern:** Backup-Ordner wählen, Häkchen prüfen, «Backup erstellen». Installierte Programme werden beim Start gesucht und angekreuzt. «Neu erkennen» sucht erneut und setzt die Auswahl zurück.
- **Verschlüsseln:** «Backup mit Passwort verschlüsseln» ankreuzen und ein Passwort mit mindestens 8 Zeichen festlegen. Auf Wunsch merkt sich das Tool das Passwort, geschützt mit deinem Windows-Konto. **Ein vergessenes Passwort lässt sich nicht wiederherstellen.** Verschlüsselte Backups (`.irbackup`) lassen sich nur mit iRbackup öffnen.
- **Wiederherstellen:** Backup wählen, wenn nötig entsperren, Programme ankreuzen, «Ausgewählte wiederherstellen». Das Tool vergleicht die installierten Versionen mit denen im Backup. Der aktuelle Stand wird vorher als eigenes Backup abgelegt.
- **Profile weitergeben:** zeigt einzelne Profile von Lenkradbasis und Pedalen, z. B. Simucube und Fanatec, und kopiert die gewählten in einen Ordner.
- **Programm an einem anderen Ort:** «Ordner …» öffnen und den richtigen Ordner angeben. Er gilt für Sichern und Wiederherstellen.
- **Programmliste:** Neben jedem Backup liegt `…_Programme.txt` mit allen installierten Programmen und Versionen. Bei verschlüsselten Backups stehen Login-Namen nur im Backup selbst; «Programmliste …» zeigt sie an.
- **Keine Sicherung nötig:** Bei Online-Diensten wie Garage 61, VRS One, Coach Dave Delta, Trading Paints und iTelemetry erfasst die Programmliste nur Installation, Version und, wenn lesbar, den Login-Namen. Wer lokale Einstellungen wie VRS-Overlays behalten will, kann sie trotzdem ankreuzen.
- **Sprache:** Deutsch bei deutschem Windows, sonst Englisch. Umschalten unten rechts mit DE / EN.

## iRacing im Detail

| Zeile | Ordner unter `Dokumente\iRacing` | Vorgabe |
|---|---|---|
| Einstellungen | alles Übrige, z. B. `app.ini`, `controls.cfg`, KI-Fahrerfelder | an |
| Setups aller Autos | `setups\<Auto>` | an |
| Eigene Liveries (TGA) | `paint\<Auto>`, dazu Helm und Anzug | an |
| Best- und Optimal-Laps | `lapfiles` (`.blap`, `.olap`) | aus |
| Replays, Telemetrie, Screenshots und Videos, Logs und Absturzberichte | gleichnamige Ordner | aus |

**iRacing-ID:** Das Feld ist aktiv, sobald Liveries angekreuzt sind. Die eigene ID wird wenn möglich erkannt; bitte kurz kontrollieren. Dateien anderer Fahrer werden ausgelassen. Mehrere IDs mit Komma trennen, etwa die eigene und die Team-ID. `*` sichert alle Liveries. Frei benannte Dateien werden immer gesichert.

## Gut zu wissen

- «Ungeprüft» heisst: Die Ordner stammen aus Herstellerangaben, Quellcode oder Foren und wurden noch nie an einer echten Installation kontrolliert.
- Dateien, die nur auf dem PC liegen, bleiben beim Wiederherstellen erhalten.
- NVIDIA: Overlay-Tastenkürzel, Farben und Auflösung liegen in der Registry und fehlen.
- Nicht gesichert werden Registry-Einträge, Strecken, Autos und die Programme selbst.
- Unverschlüsselte Backups können Zugangsdaten enthalten, z. B. den Stream-Schlüssel von OBS. **Backups und Programmlisten nie an ein Issue anhängen.**
- Pfade, Auswahl, Sprache und iRacing-ID liegen in `%APPDATA%\iRbackup\settings.json`.

## Mitmachen

Mitarbeit ist sehr erwünscht, auch auf Deutsch. Der Betreuer kann nur **Simucube** selbst testen, nicht aber Fanatec, MOZA, Asetek, Simagic und andere Hardware. Wie es geht, steht in [CONTRIBUTING.md](CONTRIBUTING.md).

## Lizenz

[GPL-3.0](LICENSE). iRbackup ist ein unabhängiges Hobbyprojekt ohne Verbindung zu iRacing oder den anderen genannten Herstellern. Alle Namen gehören ihren Inhabern.
