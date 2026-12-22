using Microsoft.Extensions.Logging;
using Siemens.Engineering;
using Siemens.Engineering.CrossReference;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.ExternalSources;
using Siemens.Engineering.SW.Tags;
using Siemens.Engineering.SW.Types;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TiaMcpServer.Siemens
{
    public partial class Portal
    {
        public object GenerateStructures(string path, string plc, string workbook, string? token, bool previewOnly = false) =>
            ApplyDesign(path, plc, PlcDesign.Structures(EngineeringBook.Read(workbook, true)), token, previewOnly);

        public object GenerateValve(string path, string plc, string name, int openMs, int closeMs, string? token, bool previewOnly = false) =>
            ApplyDesign(path, plc, new List<(string, string, string)> { (name, ".scl", PlcDesign.Valve(name, openMs, closeMs)) }, token, previewOnly);

        private object ApplyDesign(string path, string softwarePath,
            List<(string Name, string Extension, string Source)> items, string? token, bool previewOnly)
        {
            lock (_hardwareLock)
            {
                RequireHardwareProject(path);
                var plc = GetPlcSoftware(softwarePath) ?? throw new ArgumentException("PLC not found.");
                var blocks = new List<PlcBlock>();
                var types = new List<PlcType>();
                GetBlocksRecursive(plc.BlockGroup, blocks);
                GetTypesRecursive(plc.TypeGroup, types);
                var existing = new HashSet<string>(blocks.Select(b => b.Name).Concat(types.Select(t => t.Name)), StringComparer.OrdinalIgnoreCase);
                var sources = plc.ExternalSourceGroup.ExternalSources;
                foreach (var item in items)
                    if (!existing.Add(item.Name) || sources.Find("MCP_" + item.Name) != null)
                        throw new InvalidOperationException("Existing object or source: " + item.Name);
                var plan = items.Select(i => new { i.Name, i.Extension, i.Source }).ToArray();
                using var hash = SHA256.Create();
                var planId = Convert.ToBase64String(hash.ComputeHash(JsonSerializer.SerializeToUtf8Bytes(new { path, softwarePath, plan })));
                if (previewOnly) return new { planId, plan };
                if (token != null && planId != token) throw new InvalidOperationException("Review the current preview first.");
                var verified = new List<string>();
                var result = EditHardware(path, "Create PLC design", () =>
                {
                    foreach (var item in items)
                    {
                        _logger?.LogInformation("Creating {Name} ({Index}/{Total})", item.Name, verified.Count + 1, items.Count);
                        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + item.Extension);
                        try
                        {
                            File.WriteAllText(file, item.Source.Replace("\r\n", "\n").Replace("\n", "\r\n") + "\r\n", new UTF8Encoding(true));
                            var source = sources.CreateFromFile("MCP_" + item.Name, file);
                            var generated = source.GenerateBlocksFromSource(GenerateBlockOption.None);
                            if (!generated.Any(o => o.GetAttribute("Name")?.ToString() == item.Name) ||
                                (item.Extension == ".udt" ? plc.TypeGroup.Types.Find(item.Name) == null : plc.BlockGroup.Blocks.Find(item.Name) == null))
                                throw new InvalidOperationException("Readback failed for " + item.Name);
                            verified.Add(item.Name);
                        }
                        finally { File.Delete(file); }
                    }
                    return true;
                });
                return new { result, verified, saved = false };
            }
        }

        public object AuditReferences(string path, string softwarePath)
        {
            lock (_hardwareLock)
            {
                RequireHardwareProject(path);
                var plc = GetPlcSoftware(softwarePath) ?? throw new ArgumentException("PLC not found.");
                var blocks = new List<PlcBlock>();
                GetBlocksRecursive(plc.BlockGroup, blocks);
                var skipped = new List<string>();
                var tables = plc.TagTableGroup.TagTables.ToList();
                void Gather(PlcTagTableUserGroup group)
                {
                    tables.AddRange(group.TagTables);
                    foreach (var child in group.Groups) Gather(child);
                }
                foreach (var child in plc.TagTableGroup.Groups) Gather(child);
                var findings = new List<object>();
                int scanned = 0;
                void Visit(SourceObject node, string prefix)
                {
                    scanned++;
                    var name = node.Name;
                    var accesses = node.References.SelectMany(r => r.Locations.Where(l => l.ReferenceType == ReferenceType.UsedBy).Select(l =>
                        new { writer = r.Path + "/" + r.Name, access = l.Access.ToString(), location = l.Name })).ToArray();
                    var writers = accesses.Where(a => a.access == "Write" || a.access == "RW").Select(a => a.writer).Distinct().ToArray();
                    var obj = node.UnderlyingObject;
                    var issue = writers.Length > 1 ? "multipleWriters" :
                        accesses.Length != 0 ? null :
                        obj is PlcTag ? "unusedTag" :
                        obj is FC || obj is FB ? "uncalledBlock" :
                        prefix != "" && node.Children.Count == 0 ? "orphanCandidate" : null;
                    if (issue != null) findings.Add(new { name, node.TypeName, issue, writers });
                    foreach (var child in node.Children) Visit(child, name + ".");
                }
                void Scan(IEngineeringServiceProvider owner, string label)
                {
                    var service = owner.GetService<CrossReferenceService>();
                    if (service == null)
                    {
                        skipped.Add(label);
                        return;
                    }
                    var data = service.GetCrossReferences(CrossReferenceFilter.AllObjects);
                    foreach (var node in data.Sources) Visit(node, "");
                }
                foreach (var block in blocks) Scan(block, block.Name);
                foreach (var table in tables)
                    foreach (var tag in table.Tags) Scan(tag, tag.Name);
                return new { scanned, skipped, findings, scope = "Review candidates only. Indirect and external use may be missing." };
            }
        }
    }
}
