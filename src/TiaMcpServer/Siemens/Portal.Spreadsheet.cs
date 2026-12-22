using Microsoft.Extensions.Logging;
using Siemens.Engineering.HmiUnified;
using Siemens.Engineering.SW.Blocks;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TiaMcpServer.Models.Plc;
using TiaMcpServer.Models.Unified;
using TiaMcpServer.Siemens.Unified;

namespace TiaMcpServer.Siemens
{
    public partial class Portal
    {
        private static (int start, int end) LabAddress(string address, string type)
        {
            var m = Regex.Match(address, @"\A%?M([WD]?)([0-9]{1,5})(?:\.([0-7]))?\z", RegexOptions.IgnoreCase);
            if (!m.Success) return (-1, -1);
            int offset = int.Parse(m.Groups[2].Value) * 8;
            string size = m.Groups[1].Value.ToUpperInvariant();
            if (type == "Bool" && size == "" && m.Groups[3].Success)
            {
                int bit = offset + int.Parse(m.Groups[3].Value);
                return (bit, bit + 1);
            }
            if (m.Groups[3].Success) return (-1, -1);
            if ((type == "Int" || type == "Word") && size == "W") return (offset, offset + 16);
            if ((type == "DInt" || type == "Real") && size == "D") return (offset, offset + 32);
            return (-1, -1);
        }

        private static (int start, int end) ExistingMemory(string address, string type)
        {
            var known = LabAddress(address, type);
            if (known.start >= 0 || !address.TrimStart('%').StartsWith("M", StringComparison.OrdinalIgnoreCase)) return known;
            var m = Regex.Match(address, @"\A%?M([BWDL])([0-9]{1,5})\z", RegexOptions.IgnoreCase);
            if (!m.Success) throw new InvalidOperationException("Cannot verify existing memory width at " + address);
            int start = int.Parse(m.Groups[2].Value) * 8;
            int width = 8 << "BWDL".IndexOf(m.Groups[1].Value.ToUpperInvariant()[0]);
            return (start, start + width);
        }

        internal object RunBook(IUnifiedShapeService service, string expectedProjectPath, string softwarePath,
            string hmiDeviceName, string workbookPath, string section, string? applyPlan, bool inspectOnly, string? storageDevice, bool previewOnly = false)
        {
            lock (_hardwareLock)
            {
                RequireHardwareProject(expectedProjectPath);
                var rows = EngineeringBook.Read(workbookPath);
                var selected = rows.Where(r => section == "Tags" ? r.Sheet == "TagsPLC" || r.Sheet == "TagsHMI" : r.Sheet == section).ToArray();
                if (selected.Length == 0) throw new InvalidDataException("No records for " + section);
                var plc = GetPlcSoftware(softwarePath) ?? throw new ArgumentException("PLC software not found.");
                var hmi = GetUnifiedSoftware(hmiDeviceName) as HmiSoftware ?? throw new ArgumentException("Panel not found.");
                if (inspectOnly)
                {
                    if (applyPlan != null) throw new ArgumentException("Inspection cannot apply changes.");
                    return ReadBookState(plc, hmi, rows);
                }
                var errors = new List<string>();
                var existing = new List<string>();
                var actions = new List<Action>();
                var truth = new List<object>();
                var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var details = new List<object>();
                var hmiTags = hmi.Tags.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
                var unifiedTypes = hmiTags.ToDictionary(x => x.Key, x => x.Value.HmiDataType, StringComparer.OrdinalIgnoreCase);
                var plcGroup = plc.TagTableGroup;
                var plcTags = section == "Tags" ? Tags(plcGroup.TagTables, plcGroup.Groups).ToArray()
                    : Array.Empty<global::Siemens.Engineering.SW.Tags.PlcTag>();
                var plcTypes = plcTags.ToDictionary(t => t.Name, t => t.DataTypeName, StringComparer.OrdinalIgnoreCase);
                var occupied = section == "Tags"
                    ? plcTags.Select(t => ExistingMemory(t.LogicalAddress ?? "", t.DataTypeName)).Where(x => x.start >= 0).ToList()
                    : new List<(int start, int end)>();
                var plcSpecs = new List<PlcTagSpec>();
                var hmiSpecs = new List<UnifiedTagSpec>();
                var identifiers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var blockNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                void Visit(PlcBlockGroup g)
                {
                    foreach (var block in g.Blocks) blockNames.Add(block.Name);
                    foreach (var child in g.Groups) Visit(child);
                }
                if (section == "Matriz" || section == "Escalas" || section == "Equipamentos") Visit(plc.BlockGroup);
                void AddSource(EngineeringRow r, string text)
                {
                    var name = r.Identifier(0);
                    if (section != "Tags" && (blockNames.Contains(name) || sources.ContainsKey(name) || plc.ExternalSourceGroup.ExternalSources.Find("MCP_" + name) != null))
                        throw r.Error("Existing block or source: " + name);
                    if (sources.ContainsKey(name)) throw r.Error("Duplicate block name: " + name);
                    sources.Add(name, text);
                }
                var input = section == "Tags" ? rows : selected.ToList();
                foreach (var row in input.OrderBy(r => r.Sheet == "TagsPLC" ? 0 : r.Sheet == "TagsHMI" ? 1 : 2))
                {
                    try
                    {
                        string name = row.Identifier(0);
                        if (row.Sheet != "Matriz" && row.Sheet != "Tendencias" && !identifiers.Add(row.Sheet + "/" + name))
                            throw row.Error("Duplicate identifier " + name);
                        switch (row.Sheet)
                        {
                            case "TagsPLC":
                                var interval = LabAddress(row[2], row[1]);
                                if (interval.start < 0 || !row[2].StartsWith("%M", StringComparison.Ordinal))
                                    throw row.Error("Expected a matching internal memory address (%M, %MW, %MD).");
                                var prior = plcTags.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                                if (prior != null)
                                {
                                    if (prior.Name != name || prior.DataTypeName != row[1] || prior.LogicalAddress != row[2])
                                        throw row.Error("Incompatible PLC tag " + name);
                                    existing.Add("PLC/" + name);
                                    break;
                                }
                                if (occupied.Any(x => x.start < interval.end && interval.start < x.end))
                                    throw row.Error("Overlapping PLC address " + row[2]);
                                occupied.Add(interval);
                                plcTypes.Add(name, row[1]);
                                plcSpecs.Add(new PlcTagSpec { Name = name, DataType = row[1], LogicalAddress = row[2], ExternalWritable = false });
                                break;
                            case "TagsHMI":
                                if (!new[] { "Bool", "Int", "DInt", "Real", "Word" }.Contains(row[1]))
                                    throw row.Error("Invalid HMI data type.");
                                if (row[2] != "" || row[3] != "")
                                {
                                    if (!plcTypes.TryGetValue(row[2], out var t) || t != row[1] || row[3] == "" || hmi.Connections.Find(row[3]) == null)
                                        throw row.Error("Connection or PLC tag/type mismatch.");
                                }
                                if (hmiTags.TryGetValue(name, out var tag))
                                {
                                    if (tag.Name != name || tag.HmiDataType != row[1] ||
                                        (row[3] == "" ? !string.IsNullOrEmpty(tag.Connection) && tag.Connection != "<Internal tag>" :
                                        tag.Connection != row[3] || tag.PlcTag != row[2]))
                                        throw row.Error("Incompatible HMI tag " + name);
                                    existing.Add("HMI/" + name);
                                    break;
                                }
                                unifiedTypes.Add(name, row[1]);
                                hmiSpecs.Add(new UnifiedTagSpec { Name = name, DataType = row[1], PlcTag = row[2], Connection = row[3] });
                                break;
                            case "Escalas": AddSource(row, EngineeringLogic.Scaling(row)); break;
                            case "Equipamentos": AddSource(row, EngineeringLogic.Motor(row)); break;
                        }
                    }
                    catch (InvalidDataException ex) { errors.Add(ex.Message); }
                }

                foreach (var group in input.Where(r => r.Sheet == "Matriz").GroupBy(r => r[0]))
                {
                    try
                    {
                        if (truth.Count >= 4096) throw group.First().Error("Truth table limit exceeded.");
                        AddSource(group.First(), EngineeringLogic.Matrix(group.ToArray(), truth));
                    }
                    catch (InvalidDataException ex) { errors.Add(ex.Message); }
                }
                foreach (var r in input.Where(r => r.Sheet == "Alarmes"))
                {
                    try { PrepareAlarm(hmi, r, unifiedTypes, actions, details, section == "Tags"); }
                    catch (InvalidDataException ex) { errors.Add(ex.Message); }
                }
                var logs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var group in input.Where(r => r.Sheet == "Tendencias").GroupBy(r => r[0], StringComparer.OrdinalIgnoreCase))
                {
                    try
                    {
                        if (!logs.Add(group.First()[1])) throw group.First().Error("Duplicate log name.");
                        PrepareTrend(hmi, group.ToArray(), unifiedTypes, actions, details, storageDevice, section == "Tags");
                    }
                    catch (InvalidDataException ex) { errors.Add(ex.Message); }
                }

                // The import previews all sheets but only writes tag records.
                if (section == "Tags")
                {
                    sources.Clear();
                    actions.Clear();
                    if (plcSpecs.Count > 0) actions.Add(() =>
                    {
                        var result = UpsertPlcTags(softwarePath, "Engineering", plcSpecs);
                        if (result.SucceededCount != plcSpecs.Count || !result.Tags.Select(t => (t.Name, t.DataType, t.LogicalAddress))
                            .SequenceEqual(plcSpecs.Select(t => (t.Name, t.DataType, t.LogicalAddress))))
                            throw new InvalidOperationException("PLC tag readback mismatch.");
                    });
                    if (hmiSpecs.Count > 0) actions.Add(() =>
                    {
                        var result = service.CreateTags(hmiDeviceName, hmiSpecs);
                        if (result.FailedCount != 0) throw new InvalidOperationException(string.Join(" | ", result.Items.Where(i => !i.Success).Select(i => i.Error)));
                        foreach (var spec in hmiSpecs)
                        {
                            var tag = hmi.Tags.Find(spec.Name);
                            if (tag == null || tag.HmiDataType != spec.DataType ||
                                (spec.Connection.Length > 0 && (tag.Connection != spec.Connection || tag.PlcTag != spec.PlcTag)))
                                throw new InvalidOperationException("HMI tag readback mismatch: " + spec.Name);
                        }
                    });
                }
                using var sha = SHA256.Create();
                var bytes = JsonSerializer.SerializeToUtf8Bytes(new { expectedProjectPath, softwarePath, hmiDeviceName, section, input, existing, sources, storageDevice, details });
                string planId = Convert.ToBase64String(sha.ComputeHash(bytes));
                if (previewOnly) return new { section, valid = errors.Count == 0, errors,
                    planId = errors.Count == 0 ? planId : null, selected, existing, sources, truth, details,
                    plcSpecs, hmiSpecs, changed = false, saved = false };
                if (errors.Count > 0 || (applyPlan != null && applyPlan != planId))
                    throw new InvalidOperationException("Invalid or stale preview. " + string.Join(" | ", errors));
                var verified = new List<object>();
                _logger?.LogInformation("Applying section {Section} with {Count} rows", section, selected.Length);
                var result = EditHardware(expectedProjectPath, "Apply engineering sheet " + section, () =>
                {
                    foreach (var action in actions) action();
                    foreach (var pair in sources)
                    {
                        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".scl");
                        try
                        {
                            File.WriteAllText(path, pair.Value.Replace("\r\n", "\n").Replace("\n", "\r\n") + "\r\n", new UTF8Encoding(true));
                            var generation = GeneratePlcBlocksFromScl(softwarePath, "MCP_" + pair.Key, path);
                            var block = plc.BlockGroup.Blocks.Find(pair.Key);
                            if (block == null || !generation.GeneratedObjects.Contains(pair.Key)) throw new InvalidOperationException("Block generation mismatch.");
                            verified.Add(new { block.Name, block.Number, language = block.ProgrammingLanguage.ToString() });
                        }
                        finally { if (File.Exists(path)) File.Delete(path); }
                    }
                    return actions.Count > 0 || sources.Count > 0;
                });
                return new { section, result, verified, details, existing, saved = false };
            }
        }
    }
}
