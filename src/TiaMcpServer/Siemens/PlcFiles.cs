using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace TiaMcpServer.Siemens
{
    public sealed class PlcTagRow
    {
        public string Table { get; set; } = "";
        public string Name { get; set; } = "";
        public string DataType { get; set; } = "";
        public string Address { get; set; } = "";
        public string Comment { get; set; } = "";
    }

    // The pure parts of the file based PLC tools; none of them needs TIA Portal.
    public static class PlcFiles
    {
        private static readonly Dictionary<string, string> TagColumns = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Table"] = "Table", ["Tabela"] = "Table", ["Name"] = "Name", ["Nome"] = "Name",
            ["DataType"] = "DataType", ["Tipo"] = "DataType", ["Address"] = "Address", ["Endereco"] = "Address",
            ["Endereço"] = "Address", ["Comment"] = "Comment", ["Comentario"] = "Comment", ["Comentário"] = "Comment"
        };

        public static List<PlcTagRow> ParseTags(string csv)
        {
            var rows = Csv.Parse(csv);
            var unknown = rows.SelectMany(r => r.Keys).Distinct().Where(k => !TagColumns.ContainsKey(k)).ToList();
            if (unknown.Count > 0)
                throw new InvalidDataException($"Unknown column(s): {string.Join(", ", unknown)}. Use Table;Name;DataType;Address;Comment.");

            var tags = rows.Select(row =>
            {
                var values = row.ToDictionary(x => TagColumns[x.Key], x => x.Value, StringComparer.OrdinalIgnoreCase);
                string Get(string name) => values.TryGetValue(name, out var value) ? value : "";
                return new PlcTagRow
                {
                    Table = Get("Table"), Name = Get("Name"), DataType = Get("DataType"),
                    Address = NormalizeAddress(Get("Address")), Comment = Get("Comment")
                };
            }).ToList();

            if (tags.Any(t => t.Name.Length == 0)) throw new InvalidDataException("Every row needs a Name.");
            var repeated = tags.GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            if (repeated.Count > 0) throw new InvalidDataException("Repeated tag name(s): " + string.Join(", ", repeated));
            return tags;
        }

        public static string FormatTags(IEnumerable<PlcTagRow> tags)
        {
            var text = new StringBuilder("Table;Name;DataType;Address;Comment\r\n");
            foreach (var tag in tags)
                text.Append(string.Join(";", new[] { tag.Table, tag.Name, tag.DataType, tag.Address, tag.Comment }.Select(Cell))).Append("\r\n");
            return text.ToString();
        }

        private static string Cell(string value) =>
            value.IndexOfAny(new[] { ';', '"', '\r', '\n' }) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";

        public static string NormalizeAddress(string address)
        {
            var value = address.Trim().ToUpperInvariant();
            return value.Length == 0 || value.StartsWith("%") ? value : "%" + value;
        }

        // "OrderNumber:6ES7 515-2AM01-0AB0/V2.9" gives the article number and the firmware.
        public static (string Article, string Version) SplitTypeIdentifier(string identifier)
        {
            var colon = identifier.IndexOf(':');
            var text = colon < 0 ? identifier : identifier.Substring(colon + 1);
            var slash = text.LastIndexOf('/');
            return identifier.StartsWith("OrderNumber:", StringComparison.OrdinalIgnoreCase) && slash > 0
                ? (text.Substring(0, slash), text.Substring(slash + 1))
                : (text, "");
        }

        // Block, type and group names come from the project and may hold "\", "/" or "..". They are
        // percent encoded, so two different names never share a file.
        public static string SafeFileName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var safe = string.Concat(name.Select(c => invalid.Contains(c) ? Encode(c) : c.ToString()));
            // Windows drops trailing dots and spaces, which also turns "." and ".." into folders.
            var kept = safe.TrimEnd('.', ' ');
            safe = kept + string.Concat(safe.Substring(kept.Length).Select(Encode));
            return safe.Length == 0 ? "_" : safe;
        }

        private static string Encode(char c) => "%" + ((int)c).ToString("X2");

        // The folder for a group path such as "Program blocks/Motors", always inside root.
        public static string ExportDirectory(string root, string groupPath)
        {
            var full = Path.GetFullPath(root);
            var parts = groupPath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries).Select(SafeFileName);
            return parts.Aggregate(full, Path.Combine);
        }

        public static string ExportPath(string root, string groupPath, string name, string extension) =>
            Path.Combine(ExportDirectory(root, groupPath), SafeFileName(name) + extension);

        // Text written from project content must not land in a script or another kind of file.
        public static string RequireExtension(string path, string extension)
        {
            var full = Path.GetFullPath(path);
            if (full.IndexOf(':', 2) >= 0 || !string.Equals(Path.GetExtension(full), extension, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"The file must have the {extension} extension: {path}");
            return full;
        }

        // Files a previous export wrote that no longer correspond to an object of the PLC.
        // Objects that failed this time keep their previous file.
        public static List<string> StaleFiles(IEnumerable<string> previous, ICollection<string> written, ICollection<string> objectStems)
        {
            string Stem(string file) => file.Substring(0, file.Length - Path.GetExtension(file).Length);
            var writtenFiles = new HashSet<string>(written, StringComparer.OrdinalIgnoreCase);
            var writtenStems = new HashSet<string>(written.Select(Stem), StringComparer.OrdinalIgnoreCase);
            var stems = new HashSet<string>(objectStems, StringComparer.OrdinalIgnoreCase);
            return previous.Where(file => !writtenFiles.Contains(file) && (!stems.Contains(Stem(file)) || writtenStems.Contains(Stem(file)))).ToList();
        }

        // Motor1 becomes "Motor1" and DB.Run becomes "DB".Run; %M0.0 stays an absolute address.
        public static string WatchEntry(string entry)
        {
            var value = entry.Trim();
            if (value.StartsWith("%") || value.StartsWith("\"")) return value;
            var dot = value.IndexOf('.');
            return dot < 0 ? $"\"{value}\"" : $"\"{value.Substring(0, dot)}\"{value.Substring(dot)}";
        }

        // TIA only creates watch table entries through XML import. A value starting with % is an
        // absolute address; anything else is a symbolic name.
        public static XDocument WatchTableXml(string tableName, IReadOnlyList<string> entries, int tiaVersion)
        {
            var objects = new XElement("ObjectList", entries.Select((entry, index) =>
            {
                var value = WatchEntry(entry);
                var absolute = value.StartsWith("%");
                return new XElement("SW.WatchAndForceTables.PlcWatchTableEntry",
                    new XAttribute("ID", (index + 1).ToString("X")), new XAttribute("CompositionName", "Entries"),
                    new XElement("AttributeList", new XElement(absolute ? "Address" : "Name", value)));
            }));
            return new XDocument(new XElement("Document",
                new XElement("Engineering", new XAttribute("version", "V" + tiaVersion)),
                new XElement("SW.WatchAndForceTables.PlcWatchTable", new XAttribute("ID", "0"),
                    new XElement("AttributeList", new XElement("Name", tableName)),
                    objects)));
        }
    }
}
