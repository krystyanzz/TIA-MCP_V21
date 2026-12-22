using Microsoft.Extensions.Logging;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.ExternalSources;
using Siemens.Engineering.SW.Tags;
using Siemens.Engineering.SW.Types;
using Siemens.Engineering.SW.WatchAndForceTables;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace TiaMcpServer.Siemens
{
    public partial class Portal
    {
        private const string ExportManifest = "plc-export.json";

        private PlcSoftware RequirePlc(string softwarePath) =>
            GetPlcSoftware(softwarePath) ?? throw new InvalidOperationException($"PLC software '{softwarePath}' was not found.");

        private static List<PlcTagTable> AllTagTables(IEnumerable<PlcTagTable> tables, IEnumerable<PlcTagTableUserGroup> groups)
        {
            var result = tables.ToList();
            foreach (var group in groups) result.AddRange(AllTagTables(group.TagTables, group.Groups));
            return result;
        }

        private static string CommentOf(PlcTag tag, Language? language)
        {
            var items = tag.Comment.Items;
            var text = language == null ? null : items.Find(language)?.Text;
            return !string.IsNullOrEmpty(text) ? text! : items.Select(i => i.Text).FirstOrDefault(t => !string.IsNullOrEmpty(t)) ?? "";
        }

        private List<PlcTagRow> TagRows(PlcTagTable table, Language? language) =>
            table.Tags.Select(tag => new PlcTagRow
            {
                Table = table.Name, Name = tag.Name, DataType = tag.DataTypeName,
                Address = tag.LogicalAddress, Comment = CommentOf(tag, language)
            }).ToList();

        public object ExportPlcTags(string softwarePath, string outputPath)
        {
            var plc = RequirePlc(softwarePath);
            var language = _project!.LanguageSettings.EditingLanguage;
            var rows = AllTagTables(plc.TagTableGroup.TagTables, plc.TagTableGroup.Groups)
                .SelectMany(table => TagRows(table, language)).ToList();
            var full = Path.GetFullPath(outputPath);
            SafeExport.Replace(full, file => File.WriteAllText(file.FullName, PlcFiles.FormatTags(rows), new UTF8Encoding(true)));
            return new { file = full, tags = rows.Count, tables = rows.Select(r => r.Table).Distinct().Count() };
        }

        public object ImportPlcTags(string softwarePath, string filePath, string tableName, bool previewOnly, int limit)
        {
            var plc = RequirePlc(softwarePath);
            var rows = PlcFiles.ParseTags(File.ReadAllText(RequireFile(filePath).FullName));
            var language = _project!.LanguageSettings.EditingLanguage;
            var existing = new Dictionary<string, (PlcTag Tag, PlcTagRow Row)>(StringComparer.OrdinalIgnoreCase);
            foreach (var table in AllTagTables(plc.TagTableGroup.TagTables, plc.TagTableGroup.Groups))
            {
                var name = table.Name;
                foreach (var tag in table.Tags)
                {
                    var row = new PlcTagRow { Table = name, Name = tag.Name, DataType = tag.DataTypeName, Address = tag.LogicalAddress, Comment = CommentOf(tag, language) };
                    existing[row.Name] = (tag, row);
                }
            }

            var warnings = new List<string>();
            var changes = new List<(PlcTagRow Row, PlcTag? Tag, string Table, List<string> Fields)>();
            var unchanged = 0;
            foreach (var row in rows)
            {
                if (existing.TryGetValue(row.Name, out var current))
                {
                    var fields = new List<string>();
                    if (row.DataType.Length > 0 && !string.Equals(row.DataType.Trim('"'), current.Row.DataType.Trim('"'), StringComparison.OrdinalIgnoreCase)) fields.Add("DataType");
                    if (row.Address.Length > 0 && !string.Equals(row.Address, current.Row.Address, StringComparison.OrdinalIgnoreCase)) fields.Add("Address");
                    if (row.Comment.Length > 0 && row.Comment != current.Row.Comment) fields.Add("Comment");
                    if (row.Table.Length > 0 && !string.Equals(row.Table, current.Row.Table, StringComparison.OrdinalIgnoreCase))
                        warnings.Add($"{row.Name}: stays in table '{current.Row.Table}', tags are not moved.");
                    if (fields.Count == 0) unchanged++;
                    else changes.Add((row, current.Tag, current.Row.Table, fields));
                }
                else
                {
                    var table = row.Table.Length > 0 ? row.Table : tableName;
                    if (table.Length == 0 || row.DataType.Length == 0 || row.Address.Length == 0)
                        throw new InvalidDataException($"New tag '{row.Name}' needs a Table (or tableName), DataType and Address.");
                    changes.Add((row, null, table, new List<string>()));
                }
            }

            var touched = new HashSet<string>(changes.Select(c => c.Row.Name), StringComparer.OrdinalIgnoreCase);
            var addresses = existing.Values.Where(e => !touched.Contains(e.Row.Name)).Select(e => (e.Row.Name, e.Row.Address))
                .Concat(changes.Select(c => (c.Row.Name, Address: c.Row.Address.Length > 0 ? c.Row.Address : existing[c.Row.Name].Row.Address)));
            warnings.AddRange(addresses.GroupBy(a => a.Address, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1 && g.Any(a => touched.Contains(a.Name)))
                .Select(g => $"{g.Key} is used by more than one tag: {string.Join(", ", g.Select(a => a.Name))}."));

            if (!previewOnly && changes.Count > 0)
            {
                InTransaction("Import PLC tags", () =>
                {
                    var tables = new Dictionary<string, PlcTagTable>(StringComparer.OrdinalIgnoreCase);
                    foreach (var table in AllTagTables(plc.TagTableGroup.TagTables, plc.TagTableGroup.Groups)) tables[table.Name] = table;
                    foreach (var change in changes)
                    {
                        var row = change.Row;
                        try
                        {
                            var tag = change.Tag;
                            if (tag == null)
                            {
                                if (!tables.TryGetValue(change.Table, out var table))
                                    tables[change.Table] = table = plc.TagTableGroup.TagTables.Create(change.Table);
                                tag = table.Tags.Create(row.Name, row.DataType, row.Address);
                            }
                            else
                            {
                                if (change.Fields.Contains("DataType")) tag.DataTypeName = row.DataType;
                                if (change.Fields.Contains("Address")) tag.LogicalAddress = row.Address;
                            }
                            if (row.Comment.Length > 0 && (change.Tag == null || change.Fields.Contains("Comment")))
                            {
                                var items = tag.Comment.Items;
                                var item = (language == null ? null : items.Find(language)) ?? items.First();
                                item.Text = row.Comment;
                            }
                        }
                        catch (Exception ex)
                        {
                            throw new InvalidOperationException($"Tag '{row.Name}': {ex.Message} Nothing was changed.", ex);
                        }
                    }
                    return true;
                });
            }

            return new
            {
                softwarePath,
                applied = !previewOnly,
                rows = rows.Count,
                created = changes.Count(c => c.Tag == null),
                changed = changes.Count(c => c.Tag != null),
                unchanged,
                warnings = warnings.Take(50).ToList(),
                changes = (limit > 0 ? changes.Take(limit) : changes)
                    .Select(c => new { name = c.Row.Name, table = c.Table, action = c.Tag == null ? "create" : "change", fields = c.Fields }).ToList()
            };
        }

        // Text exports meant for version control: no timestamps, one file per object.
        public object ExportPlcSources(string softwarePath, string targetDirectory)
        {
            var plc = RequirePlc(softwarePath);
            if (!Path.IsPathRooted(targetDirectory)) throw new ArgumentException("targetDirectory must be an absolute path.");
            var root = Path.GetFullPath(targetDirectory).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            var sources = plc.ExternalSourceGroup;
            var written = new List<string>();
            var stems = new List<string>();
            var failures = new List<string>();
            var skipped = new List<string>();
            var batch = new BulkExport<string>();

            string Stem(string kind, string groupPath, string name)
            {
                var parts = groupPath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(PlcFiles.SafeFileName);
                var stem = string.Join("/", new[] { kind }.Concat(parts).Concat(new[] { PlcFiles.SafeFileName(name) }));
                for (var n = 2; stems.Contains(stem, StringComparer.OrdinalIgnoreCase); n++) stem = stem.TrimEnd('~', '0', '1', '2', '3', '4', '5', '6', '7', '8', '9') + "~" + n;
                stems.Add(stem);
                return stem;
            }

            void Write(string stem, string extension, Action<FileInfo> export)
            {
                SafeExport.Replace(root + (stem + extension).Replace('/', Path.DirectorySeparatorChar), export);
                written.Add(stem + extension);
            }

            // Text first; TIA refuses text sources for some objects, which then go out as XML.
            void Export(string name, string stem, string? textExtension, Action<FileInfo> text, Action<FileInfo> xml)
            {
                try
                {
                    if (textExtension != null)
                    {
                        try { Write(stem, textExtension, text); return; }
                        catch (EngineeringException ex) { _logger?.LogDebug(ex, "No text source for {Name}", name); }
                    }
                    Write(stem, ".xml", xml);
                }
                catch (Exception ex) { batch.AddError(name, ex); }
            }

            foreach (var block in GetBlocks(softwarePath))
            {
                var name = block.Name;
                var groupPath = block.Parent is PlcBlockGroup parent ? GetPlcBlockGroupPath(parent) : "";
                var language = block.ProgrammingLanguage;
                var extension = block is DataBlock ? ".db"
                    : language == ProgrammingLanguage.SCL ? ".scl"
                    : language == ProgrammingLanguage.STL ? ".awl" : null;
                Export(name, Stem("Blocks", groupPath, name), extension,
                    file => sources.GenerateSource(new[] { (IGenerateSource)block }, file, GenerateOptions.None),
                    file => block.Export(file, ExportOptions.None, DocumentInfoOptions.None));
            }

            foreach (var type in GetTypes(softwarePath))
            {
                var name = type.Name;
                var groupPath = type.Parent is PlcTypeGroup parent ? GetPlcTypeGroupPath(parent) : "";
                Export(name, Stem("Types", groupPath, name), ".udt",
                    file => sources.GenerateSource(new[] { (IGenerateSource)type }, file, GenerateOptions.None),
                    file => type.Export(file, ExportOptions.None, DocumentInfoOptions.None));
            }

            var editing = _project!.LanguageSettings.EditingLanguage;
            foreach (var table in AllTagTables(plc.TagTableGroup.TagTables, plc.TagTableGroup.Groups))
            {
                var name = table.Name;
                try
                {
                    var rows = TagRows(table, editing).OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
                    Write(Stem("Tags", "", name), ".csv", file => File.WriteAllText(file.FullName, PlcFiles.FormatTags(rows), new UTF8Encoding(true)));
                }
                catch (Exception ex) { batch.AddError(name, ex); }
            }

            var manifest = root + ExportManifest;
            var removed = new List<string>();
            if (File.Exists(manifest))
            {
                var previous = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(manifest)) ?? new List<string>();
                foreach (var stale in PlcFiles.StaleFiles(previous, written, stems))
                {
                    var path = Path.GetFullPath(root + stale);
                    if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) continue;
                    File.Delete(path);
                    removed.Add(stale);
                }
                // Objects that could not be exported this time are still listed, so they are tracked.
                written.AddRange(previous.Where(file => !written.Contains(file, StringComparer.OrdinalIgnoreCase) && File.Exists(root + file)));
            }
            written.Sort(StringComparer.OrdinalIgnoreCase);
            SafeExport.Replace(manifest, file => File.WriteAllText(file.FullName,
                JsonSerializer.Serialize(written, new JsonSerializerOptions { WriteIndented = true })));

            failures.AddRange(batch.Failures);
            skipped.AddRange(batch.Skipped);
            return new { directory = root, files = written.Count, removed, skipped, failures };
        }

        public object ExportBillOfMaterials(string outputPath, string approvedListPath)
        {
            var full = Path.GetFullPath(outputPath);
            if (!full.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) || File.Exists(full))
                throw new IOException("Supply a new .xlsx file in an existing folder.");

            var items = new ReportTable("Itens", "Estação", "Caminho", "Nome", "Código", "Firmware");
            var parts = new List<(string Article, string Version, string Station)>();
            foreach (var device in GetDevices())
            {
                var station = device.Name;
                var identifiers = new Dictionary<string, string>();
                foreach (var (item, path) in HardwareItems(device.DeviceItems, new[] { station }))
                {
                    var identifier = item.TypeIdentifier ?? "";
                    identifiers[string.Join("\n", path)] = identifier;
                    if (!identifier.StartsWith("OrderNumber:", StringComparison.OrdinalIgnoreCase) &&
                        !identifier.StartsWith("GSD:", StringComparison.OrdinalIgnoreCase)) continue;
                    // A head module repeats its article number on its own submodules.
                    if (identifiers.TryGetValue(string.Join("\n", path.Take(path.Length - 1)), out var parent) && parent == identifier) continue;
                    var (article, version) = PlcFiles.SplitTypeIdentifier(identifier);
                    parts.Add((article, version, station));
                    items.Add(station, string.Join(" > ", path.Skip(1)), path[path.Length - 1], article, version);
                }
            }

            var summary = new ReportTable("BOM", "Código", "Firmware", "Quantidade", "Estações");
            foreach (var part in parts.GroupBy(p => (p.Article, p.Version)).OrderBy(g => g.Key.Article, StringComparer.Ordinal))
                summary.Add(part.Key.Article, part.Key.Version, part.Count().ToString(), string.Join(", ", part.Select(p => p.Station).Distinct()));

            var sheets = new List<ReportTable> { summary, items };
            var differences = 0;
            if (!string.IsNullOrWhiteSpace(approvedListPath))
            {
                var approved = Csv.Parse(File.ReadAllText(RequireFile(approvedListPath).FullName))
                    .Select(row => (
                        Article: (row.TryGetValue("OrderNumber", out var order) || row.TryGetValue("Codigo", out order) || row.TryGetValue("Código", out order)) ? order : throw new InvalidDataException("The approved list needs the columns OrderNumber;Quantity."),
                        Quantity: (row.TryGetValue("Quantity", out var quantity) || row.TryGetValue("Quantidade", out quantity)) && int.TryParse(quantity, out var number) ? number : throw new InvalidDataException("The approved list needs a whole Quantity on every row.")))
                    .GroupBy(row => Compact(row.Article)).ToDictionary(g => g.Key, g => (g.First().Article, Quantity: g.Sum(r => r.Quantity)));
                var designed = parts.GroupBy(p => Compact(p.Article)).ToDictionary(g => g.Key, g => (g.First().Article, Quantity: g.Count()));
                var comparison = new ReportTable("Comparação", "Código", "Projeto", "Aprovado", "Diferença");
                foreach (var key in designed.Keys.Union(approved.Keys).OrderBy(k => k, StringComparer.Ordinal))
                {
                    var inProject = designed.TryGetValue(key, out var d) ? d.Quantity : 0;
                    var inList = approved.TryGetValue(key, out var a) ? a.Quantity : 0;
                    if (inProject != inList) differences++;
                    comparison.Add(designed.ContainsKey(key) ? d.Article : a.Article, inProject.ToString(), inList.ToString(), (inProject - inList).ToString());
                }
                sheets.Add(comparison);
            }

            var temp = full + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write)) WriteWorkbook(file, sheets);
                File.Move(temp, full);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            return new { file = full, partNumbers = summary.Rows.Count - 1, items = parts.Count, differences };
        }

        private static string Compact(string article) => article.Replace(" ", "").ToUpperInvariant();

        public object ListWatchTables(string softwarePath)
        {
            var plc = RequirePlc(softwarePath);
            var tables = plc.WatchAndForceTableGroup.WatchTables.Select(table => new
            {
                name = table.Name,
                entries = table.Entries.OfType<PlcWatchTableEntry>()
                    .Select(e => string.IsNullOrEmpty(e.Name) ? e.Address : e.Name).ToList()
            }).ToList();
            return new { softwarePath, tables };
        }

        public object CreateWatchTable(string softwarePath, string tableName, IReadOnlyList<string> entries, bool overwrite)
        {
            var plc = RequirePlc(softwarePath);
            if (string.IsNullOrWhiteSpace(tableName)) throw new ArgumentException("A table name is required.");
            if (entries == null || entries.Count == 0 || entries.Any(string.IsNullOrWhiteSpace))
                throw new ArgumentException("Supply the tags or addresses to watch.");
            var tables = plc.WatchAndForceTableGroup.WatchTables;
            if (!overwrite && tables.Find(tableName) != null)
                throw new InvalidOperationException($"Watch table '{tableName}' already exists. Use overwrite=true to replace it.");

            var file = new FileInfo(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".xml"));
            try
            {
                return InTransaction("Create watch table", () =>
                {
                    int Import(string name, IReadOnlyList<string> values, ImportOptions options)
                    {
                        PlcFiles.WatchTableXml(name, values, Engineering.TiaMajorVersion).Save(file.FullName);
                        file.Refresh();
                        tables.Import(file, options);
                        var table = tables.Find(name) ?? throw new InvalidOperationException("TIA Portal did not create the watch table.");
                        return table.Entries.OfType<PlcWatchTableEntry>().Count();
                    }

                    var count = Import(tableName, entries, overwrite ? ImportOptions.Override : ImportOptions.None);
                    if (count < entries.Count)
                    {
                        // TIA creates no entry at all when one name does not resolve, so try them one by one.
                        // The exception rolls back this table and the probes.
                        var missing = entries.Where(entry => Import("MCP_probe", new[] { entry }, ImportOptions.Override) == 0).ToList();
                        throw new InvalidOperationException($"Not found in the PLC: {string.Join(", ", missing)}. Nothing was changed.");
                    }
                    return (object)new { tableName, entries = count };
                });
            }
            finally
            {
                file.Refresh();
                if (file.Exists) file.Delete();
            }
        }

        public bool DeleteWatchTable(string softwarePath, string tableName)
        {
            var table = RequirePlc(softwarePath).WatchAndForceTableGroup.WatchTables.Find(tableName)
                ?? throw new InvalidOperationException($"Watch table '{tableName}' was not found.");
            table.Delete();
            return true;
        }
    }
}
