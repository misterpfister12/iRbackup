# iRbackup – Entwurf und Umsetzungsplan

Stand: 24.12.2026. Ursprünglicher Entwurf mit den Ergänzungen je Version.

## Zweck

Nach Neuinstallation, PC-Wechsel oder missglücktem Update schnell wieder fahrbereit sein.
Eine einzelne EXE sichert die Einstellungen von iRacing und den Programmen darum herum und spielt sie zurück.

## Muss

- Einzelne EXE für Windows 11, keine Installation, keine Zusatzpakete.
- Programme beim Sichern **und** beim Wiederherstellen einzeln wählbar; die Auswahl wird gemerkt.
- Backup-Pfad frei wählbar (lokal, USB, Netzwerk), wird gemerkt und vor jedem Backup geprüft. Nie stilles Ausweichen auf einen anderen Ort.
- Ein Backup ist eine ZIP-Datei mit Datum, Programmversionen und Prüfsummen.
- Vor dem Wiederherstellen werden alle Dateien gesichert, die überschrieben werden.
- Laufende Programme werden gemeldet, nie beendet.
- Nicht gesicherte Dateien werden aufgelistet.
- Programme, deren Ordner nie an einer echten Installation geprüft wurden, sind als «ungeprüft» markiert.

## Nicht enthalten

Zeitplan, Cloud-Upload, Sicherung der Programme selbst, Strecken und Autos, Registry-Einträge.

## Lösungswege

1. **C#/WinForms auf .NET Framework 4.8 (gewählt):** in Windows 11 enthalten, kleine EXE, mit dem Windows-eigenen Compiler baubar.
2. .NET 8/9 self-contained: moderner, aber EXE um ein Vielfaches grösser und SDK nötig.
3. PowerShell als EXE verpackt: schnell gebaut, wird aber oft von Virenscannern blockiert.

## Entscheidungen

- **Katalog:** Alle Speicherorte stehen in `src/Catalog.cs`. IDs bleiben für immer gleich, damit alte Backups lesbar bleiben.
- **ZIP-Aufbau:** `<Teil-ID>/<Ort-ID>/<relativer Pfad>` plus `manifest.json`.
- **Zielpfade** kommen beim Wiederherstellen nur aus dem Katalog, nie aus der ZIP-Datei.
- **Zusammenführen statt Spiegeln:** Dateien, die nur auf dem PC existieren, bleiben erhalten. Ausnahme: `-wal`/`-shm` neben einer zurückgespielten Datenbank, weil sie diese beschädigen würden.
- **Administratorrechte** nur, wenn ein Zielordner sie verlangt. Bei anderem Windows-Benutzer wird abgebrochen.

## Schritte

1. **Kern** (`Model.cs`, `Catalog.cs`, `FileSystem.cs`, `BackupEngine.cs`, `RestoreEngine.cs`, `AppSettings.cs`) mit Tests in `tests/Tests.cs`.
2. **Oberfläche** (`MainForm.cs`, `Dialogs.cs`, `Program.cs`): Register «Sichern» und «Wiederherstellen».
3. **Build** (`build.ps1`): Tests ausführen, danach `dist/iRbackup.exe` erzeugen.
4. **Prüfung** der EXE mit echten iRacing-Daten; Wiederherstellung nur in einen Testordner.

## Besonders zu testen

- Ordnernamen mit Leerzeichen am Ende und Pfade über 260 Zeichen
- gesperrte und schreibgeschützte Dateien
- beschädigte oder manipulierte ZIP-Datei
- Backup-Ziel innerhalb eines gesicherten Ordners
- Verknüpfte Ordner, auch im Kreis

## Ergänzung Version 1.1 (24.12.2026)

- iRacing: Setups, Liveries sowie Best- und Optimal-Laps sind eigene Zeilen. Backups der Version 1.0 bleiben lesbar.
- Livery-Filter nach iRacing- und Team-ID; das Feld ist nur bei angekreuzten Liveries aktiv. IDs ohne passende Datei werden gemeldet.
- Prüfbericht, um die ungeprüften Programme an einer echten Installation abzugleichen.

## Ergänzung Version 1.2 (24.12.2026)

- Katalog nach zwei Prüfberichten korrigiert und stark erweitert. Es erscheinen nur gefundene Programme, sie sind vorausgewählt.
- Programmordner werden über Registrierung, laufende Prozesse und übliche Orte gefunden. Sonst wählt der Benutzer den Ordner; zu allgemeine Ordner wie `C:\` oder «Dokumente» werden abgelehnt.
- Eigene iRacing-ID wird erkannt. Ein leeres Feld gilt nicht mehr als «alle», dafür steht `*`.
- Programmliste mit Versionen und Login-Hinweisen als Textdatei neben der ZIP-Datei. Gelesen werden nur ausgewählte Einstellungsdateien, nie Kennwörter oder Tokens.
- Versionsvergleich beim Wiederherstellen als Hinweis, nicht als Sperre.
- Deutsch und Englisch; eigene Dialoge, weil Windows seine Knöpfe immer in der Systemsprache beschriftet.

## Ergänzung Version 1.3 (24.12.2026)

- Neuer Name iRbackup. Einstellungen und Backups unter dem alten Namen gelten weiter.
- Verschlüsselung auf Wunsch, eigenes Dateiformat (`docs/encryption.md`). Unverschlüsselte Zwischendateien entstehen nie. Das Passwort steht nie in Startparametern oder Protokollen; gemerkt wird es nur auf Wunsch und mit dem Windows-Konto geschützt.
- Die Sicherheitskopie vor dem Wiederherstellen eines verschlüsselten Backups ist mit demselben Passwort verschlüsselt.
- Register «Profile weitergeben»: einzelne Profile von Lenkradbasis und Pedalen unverändert in einen Ordner kopieren.
- Versionen stammen bevorzugt aus der Windows-Registrierung, weil manche Programmdateien immer «1.0.0.0» melden.
