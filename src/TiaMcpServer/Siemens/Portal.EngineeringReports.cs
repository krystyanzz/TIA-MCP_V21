using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;

namespace TiaMcpServer.Siemens
{
    public partial class Portal
    {
        private sealed class ReportTable
        {
            public string Title { get; }
            public List<string[]> Rows { get; } = new List<string[]>();
            public ReportTable(string title, params string[] headers) { Title = title; Rows.Add(headers); }
            public void Add(params string[] row) => Rows.Add(row);
        }

        private List<ReportTable> IoSheets()
        {
            var sheets = new List<ReportTable>();
            foreach (var d in GetDevices())
            {
                string station = d.Name;
                foreach (var cpu in d.DeviceItems)
                {
                    if (cpu.GetService<AddressController>() == null) continue;
                    var sw = cpu.GetService<SoftwareContainer>()?.Software as PlcSoftware;
                    if (sw == null) continue;
                    string plc = cpu.Name;
                    var sheet = new ReportTable(plc, "PLC", "Estação", "Local / Remota", "Slot", "Cartão", "Código",
                        "Direção", "Canal", "Endereço", "Tag", "Descrição", "Início (byte)", "Tamanho (bits)", "Observação");
                    sheets.Add(sheet);
                    var group = sw.TagTableGroup;
                    var tags = new List<(char Area, int Start, int Bits, global::Siemens.Engineering.SW.Tags.PlcTag Tag)>();
                    foreach (var tag in Tags(group.TagTables, group.Groups))
                        if (IoAddress.TryParse(tag.LogicalAddress, out var area, out var startBit, out var bits))
                            tags.Add((area, startBit, bits, tag));
                    var listed = new HashSet<global::Siemens.Engineering.SW.Tags.PlcTag>();
                    var described = new HashSet<string>();

                    foreach (var r in Segments(cpu, station))
                    {
                        var area = r.Direction == AddressIoType.Output ? 'Q' : 'I';
                        int first = r.Start * 8, end = first + r.Bits;
                        void Row(string channel, string address, IEnumerable<global::Siemens.Engineering.SW.Tags.PlcTag> bound, string note)
                        {
                            var list = bound.ToList();
                            listed.UnionWith(list);
                            sheet.Add(plc, r.Path[0], r.Path[0] == station ? "Local" : "Remota", r.Slot.ToString(), r.Path[1], r.Order,
                                r.Direction == AddressIoType.Output ? "Saída" : "Entrada", channel, address,
                                string.Join(", ", list.Select(t => t.Name)),
                                string.Join(" / ", list.SelectMany(t => t.Comment.Items.Select(x => x.Text)).Where(x => !string.IsNullOrEmpty(x))),
                                r.Start.ToString(), r.Bits.ToString(), note);
                        }

                        var channels = r.Start >= 0 && described.Add(string.Join("\0", r.Path) + r.Direction)
                            ? Channels(r.Owner, r.Direction, r.Bits) : new List<(int Number, int Offset, int Bits)>();
                        var covered = 0;
                        foreach (var (number, offset, width) in channels)
                        {
                            int from = first + offset, to = from + width;
                            covered = offset + width;
                            Row(number.ToString(), IoAddress.Format(area, from, width),
                                tags.Where(t => t.Area == area && t.Start < to && from < t.Start + t.Bits).Select(t => t.Tag), "");
                        }

                        // Tags inside the range that no channel covers (value status, telegrams, unknown cards).
                        var others = r.Start < 0 ? new List<(char Area, int Start, int Bits, global::Siemens.Engineering.SW.Tags.PlcTag Tag)>()
                            : tags.Where(t => t.Area == area && t.Start >= first + covered && t.Start < end).OrderBy(t => t.Start).ToList();
                        foreach (var t in others)
                            Row("", IoAddress.Format(area, t.Start, t.Bits), new[] { t.Tag }, "Sem canal no cartão");
                        if (channels.Count == 0 && others.Count == 0)
                            Row("", "", Array.Empty<global::Siemens.Engineering.SW.Tags.PlcTag>(), "Faixa sem canais e sem tags");
                    }

                    foreach (var t in tags.Where(t => !listed.Contains(t.Tag)))
                        sheet.Add(plc, "", "", "", "", "", t.Area == 'Q' ? "Saída" : "Entrada", "", IoAddress.Format(t.Area, t.Start, t.Bits),
                            t.Tag.Name, "", (t.Start / 8).ToString(), t.Bits.ToString(), "Tag sem faixa no hardware");
                }
            }
            if (!sheets.Any()) throw new InvalidOperationException("No PLC address controllers found.");
            return sheets;
        }

        private List<ReportTable> NetworkTables(bool includeSoftware)
        {
            var modules = new ReportTable("Hardware", "Estação", "Slot", "Módulo", "Código", "Identificador do catálogo");
            var nodes = new ReportTable("Interfaces", "Estação", "Interface", "Nó", "Sub-rede", "IP", "Máscara", "Controlador", "Sistema de I/O");
            var links = new ReportTable("Ligações físicas", "Porta A", "Porta B", "Recíproca");
            var issues = new ReportTable("Verificações", "Categoria", "Local", "Detalhe");
            var blocks = new ReportTable("Blocos", "Estação", "PLC", "Grupo", "Nome", "Número", "Linguagem", "Consistente");
            var ips = new Dictionary<string, string>();
            var endpoints = new Dictionary<string, (string name, string node)>();
            var edges = new HashSet<(string a, string b)>();
            var stations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var systems = new HashSet<string>();
            var remotes = new List<(string system, string location)>();
            var tables = new List<ReportTable> { modules, nodes, links, issues };
            if (includeSoftware) tables.Add(blocks);
            foreach (var d in GetDevices())
            {
                string station = d.Name;
                if (!stations.Add(station)) throw new InvalidOperationException("Ambiguous station name: " + station);
                var slots = new HashSet<int>();
                int ports = 0, connected = 0;
                foreach (var m in d.DeviceItems)
                {
                    int slot = m.PositionNumber;
                    string order = TryAttribute(m, "OrderNumber")?.ToString() ?? "";
                    modules.Add(station, slot.ToString(), m.Name, order, m.TypeIdentifier);
                    if (slot > 0 && !slots.Add(slot)) issues.Add("Slot repetido", station, slot.ToString());
                    if (includeSoftware && m.GetService<SoftwareContainer>()?.Software is PlcSoftware plc)
                    {
                        void Visit(PlcBlockGroup g, string path)
                        {
                            foreach (var b in g.Blocks)
                                blocks.Add(station, plc.Name, path, b.Name, b.Number.ToString(), b.ProgrammingLanguage.ToString(), b.IsConsistent ? "Sim" : "Não");
                            foreach (var child in g.Groups) Visit(child, path + "/" + child.Name);
                        }
                        Visit(plc.BlockGroup, plc.BlockGroup.Name);
                    }
                }

                foreach (var (item, path) in HardwareItems(d.DeviceItems, new[] { station }))
                {
                    string location = string.Join(" > ", path);
                    var net = item.GetService<NetworkInterface>();
                    if (net != null)
                    {
                        var controllers = net.IoControllers.Select(c => c.IoSystem?.Name).Where(n => n != null).ToArray();
                        foreach (var name in controllers) systems.Add(name!);
                        var assigned = net.IoConnectors.Select(c => c.ConnectedToIoSystem?.Name).Where(n => n != null).ToArray();
                        foreach (var name in assigned) remotes.Add((name!, location));
                        if (net.IoConnectors.Count > 0 && assigned.Length == 0 && net.IoControllers.Count == 0)
                            issues.Add("Sem controlador", location, "Nenhum conector associado");
                        foreach (var node in net.Nodes)
                        {
                            var subnet = node.ConnectedSubnet?.Name ?? "";
                            var ip = TryAttribute(node, "Address")?.ToString() ?? "";
                            var mask = TryAttribute(node, "SubnetMask")?.ToString() ?? "";
                            nodes.Add(station, item.Name, node.Name, subnet, ip, mask, string.Join(", ", controllers), string.Join(", ", assigned));
                            if (subnet.Length == 0) issues.Add("Sem sub-rede", location, node.Name);
                            else if (IPAddress.TryParse(ip, out var parsed) && !parsed.Equals(IPAddress.Any))
                            {
                                string key = subnet + "\0" + parsed;
                                if (ips.TryGetValue(key, out string first)) issues.Add("IP repetido", location, ip + " / " + first);
                                else ips.Add(key, location);
                            }
                        }
                    }
                    var port = item.GetService<NetworkPort>();
                    if (port == null) continue;
                    ports++;
                    string id = JsonSerializer.Serialize(path);
                    endpoints.Add(id, (location, station));
                    var peers = port.ConnectedPorts.Select(p => JsonSerializer.Serialize(HardwareOwnerPath(p))).ToArray();
                    if (peers.Length > 0) connected++;
                    if (peers.Length > 1) issues.Add("Vários pares", location, peers.Length.ToString());
                    foreach (string peer in peers) edges.Add((id, peer));
                }
                if (ports > 0 && connected == 0) issues.Add("Estação isolada", station, $"{ports} portas sem ligação física");
            }
            foreach (var r in remotes.Where(r => !systems.Contains(r.system))) issues.Add("Sistema sem controlador", r.location, r.system);
            foreach (var (a, b) in edges)
            {
                bool reverse = edges.Contains((b, a));
                if (reverse && string.CompareOrdinal(a, b) > 0) continue;
                string target = endpoints.TryGetValue(b, out var dest) ? dest.name : b;
                links.Add(endpoints[a].name, target, reverse ? "Sim" : "Não");
                if (!reverse || a == b) issues.Add("Rever ligação", endpoints[a].name, target);
            }
            return tables;
        }

        public object HardwareAudit()
        {
            lock (_hardwareLock)
            {
                if (_project == null) throw new InvalidOperationException("No project open.");
                var tables = NetworkTables(false);
                return new { projectPath = CurrentProjectPath, tables, io = AuditProjectIo() };
            }
        }

        public object ExportEngineering(string expectedProjectPath, string outputPath, bool excel)
        {
            lock (_hardwareLock)
            {
                RequireHardwareProject(expectedProjectPath);
                string full = Path.GetFullPath(outputPath);
                if (!full.EndsWith(excel ? ".xlsx" : ".html", StringComparison.OrdinalIgnoreCase) || File.Exists(full))
                    throw new IOException("Supply a new .xlsx or .html file in an existing folder.");
                var sheets = IoSheets();
                if (!excel) sheets.InsertRange(0, NetworkTables(true));
                RequireHardwareProject(expectedProjectPath);
                string temp = full + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                    {
                        if (excel) WriteWorkbook(file, sheets);
                        else WriteManual(file, expectedProjectPath, sheets);
                    }
                    File.Move(temp, full);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
                return new { file = full, tables = sheets.Select(s => new { s.Title, rows = s.Rows.Count - 1 }).ToArray() };
            }
        }
    }
}
