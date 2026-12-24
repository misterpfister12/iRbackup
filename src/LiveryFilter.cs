using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace IRacingBackup
{
    /// <summary>
    /// Trennt eigene Liveries von denen anderer Fahrer, die z. B. Trading Paints in denselben Ordner lädt.
    /// Namensschema laut iRacing: [Art]_[ID].tga, bei Teams [Art]_team_[Team-ID].tga, Spec Maps auch als .mip.
    /// </summary>
    public static class LiveryFilter
    {
        /// <summary>Eingabe, mit der bewusst alle Liveries gesichert werden.</summary>
        public const string Everyone = "*";

        private static readonly Regex Named = new Regex(@"^(?:car|helmet|suit|decal)(?:_(?:num|spec|decal|team))*_(\d+)\.(?:tga|mip)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <returns>Die ID im Dateinamen oder null bei frei benannten Dateien, z. B. eigenen Entwürfen.</returns>
        public static string IdOf(string relativePath)
        {
            Match match = Named.Match(relativePath.Substring(relativePath.LastIndexOf('\\') + 1));
            return match.Success ? match.Groups[1].Value.TrimStart('0') : null;
        }

        /// <summary>Ohne IDs zählt alles. Frei benannte Dateien zählen immer, damit keine eigene Arbeit fehlt.</summary>
        public static bool IsOwn(string relativePath, ICollection<string> ids)
        {
            if (ids.Count == 0) return true;
            string id = IdOf(relativePath);
            return id == null || ids.Contains(id);
        }

        /// <summary>
        /// Liest eine oder mehrere IDs, getrennt durch Komma, Semikolon oder Leerzeichen.
        /// «*» ergibt eine leere Liste, also alle Liveries. Ein leeres Feld ist ungültig: Es soll nie unbemerkt alles gesichert werden.
        /// </summary>
        public static bool TryParseIds(string text, out string[] ids)
        {
            ids = new string[0];
            text = (text ?? "").Trim();
            if (text == Everyone) return true;
            string[] parts = text.Split(new[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(i => i.TrimStart('0')).Distinct().ToArray();
            if (parts.Length == 0 || !parts.All(i => i.Length > 0 && i.Length <= 10 && i.All(c => c >= '0' && c <= '9'))) return false;
            ids = parts;
            return true;
        }
    }

    public sealed class LiveryStats
    {
        public int Own;
        public int Foreign;
        /// <summary>Anzahl ausgelassener Team-Liveries; darunter kann das eigene Team sein.</summary>
        public int ForeignTeams;
        public long Size;
        /// <summary>Eingegebene IDs, zu denen es keine einzige Datei gibt – meist ein Tippfehler.</summary>
        public string[] MissingIds;
    }

    /// <summary>Findet die eigene iRacing-ID, damit sie niemand nachschlagen muss.</summary>
    public static class OwnerId
    {
        private static readonly Regex UserId = new Regex(@"^\s*DriverUserID:\s*(\d{1,10})\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant);

        /// <returns>Die ID oder null, wenn sie sich nicht eindeutig bestimmen lässt.</returns>
        public static string Detect(PathResolver resolver)
        {
            return FromTelemetry(resolver.Resolve(@"{Documents}\iRacing\telemetry")) ?? FromPaints(resolver.Resolve(@"{Documents}\iRacing\paint"));
        }

        /// <summary>iRacing schreibt die ID des Aufzeichnenden in den Kopf jeder Telemetriedatei.</summary>
        private static string FromTelemetry(string folder)
        {
            var telemetry = new SourceLocation { Include = new[] { @"**\*.ibt" } };
            return Scanner.Scan(folder, telemetry, new List<Problem>(), CancellationToken.None).OrderByDescending(f => f.ModifiedUtc).Take(5)
                .Select(f => ReadTelemetry(f.Source)).Where(id => id != null)
                .GroupBy(id => id).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
        }

        private static string ReadTelemetry(string file)
        {
            try
            {
                using (var stream = new FileStream(Paths.Long(file), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new BinaryReader(stream))
                {
                    if (stream.Length < 112) return null;
                    stream.Position = 16; // Kopf des iRacing-SDK: Länge und Beginn der Sitzungsdaten (YAML)
                    int length = reader.ReadInt32(), offset = reader.ReadInt32();
                    if (length <= 0 || length > 8 * 1024 * 1024 || offset < 0 || (long)offset + length > stream.Length) return null;
                    stream.Position = offset;
                    Match match = UserId.Match(Encoding.GetEncoding(1252).GetString(reader.ReadBytes(length)).Replace("\r", ""));
                    string id = match.Success ? match.Groups[1].Value.TrimStart('0') : "";
                    return id.Length == 0 ? null : id;
                }
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        /// <summary>Fremde Liveries liegen nur bei den Autos einer Sitzung, die eigenen bei vielen. Im Zweifel lieber keine Antwort.</summary>
        private static string FromPaints(string folder)
        {
            var ids = Scanner.Scan(folder, new SourceLocation(), new List<Problem>(), CancellationToken.None)
                .Where(f => f.Relative.IndexOf("_team_", StringComparison.OrdinalIgnoreCase) < 0)
                .Select(f => new { Id = LiveryFilter.IdOf(f.Relative), Car = Path.GetDirectoryName(f.Relative) }).Where(f => f.Id != null)
                .GroupBy(f => f.Id).Select(g => new { Id = g.Key, Cars = g.Select(f => f.Car).Distinct(StringComparer.OrdinalIgnoreCase).Count() })
                .OrderByDescending(g => g.Cars).ToList();
            if (ids.Count == 1) return ids[0].Id;
            return ids.Count > 1 && ids[0].Cars >= 3 && ids[0].Cars >= ids[1].Cars * 2 ? ids[0].Id : null;
        }
    }
}
