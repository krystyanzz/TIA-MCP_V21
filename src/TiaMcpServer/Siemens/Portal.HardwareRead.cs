using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using Siemens.Engineering.SW.Tags;
using System;
using System.Collections.Generic;
using System.Linq;

namespace TiaMcpServer.Siemens
{
    public partial class Portal
    {
        private static IEnumerable<(DeviceItem Item, string[] Path)> HardwareItems(
            DeviceItemComposition items, string[] parent)
        {
            foreach (var item in items)
            {
                var path = parent.Concat(new[] { item.Name }).ToArray();
                yield return (item, path);
                foreach (var child in HardwareItems(item.DeviceItems, path)) yield return child;
            }
        }

        private static string[] HardwareOwnerPath(IEngineeringInstance member)
        {
            var names = new Stack<string>();
            var parent = member.Parent;
            while (parent is DeviceItem item)
            {
                names.Push(item.Name);
                parent = item.Parent;
            }
            if (!(parent is Device device))
                throw new InvalidOperationException("Unable to resolve the owning station.");
            names.Push(device.Name);
            return names.ToArray();
        }

        public object ReadHardwareNetwork(string deviceName)
        {
            return ReadHardwareNetwork(HardwareDevice(deviceName), true);
        }

        public object ReadNetworkSnapshot(string[]? deviceNames, bool includeFreePorts)
        {
            lock (_hardwareLock)
            {
                if (_project == null) throw new InvalidOperationException("No active project.");
                var devices = GetDevices();
                if (deviceNames != null)
                {
                    if (deviceNames.Length == 0 || deviceNames.Any(string.IsNullOrWhiteSpace) ||
                        deviceNames.Distinct(StringComparer.OrdinalIgnoreCase).Count() != deviceNames.Length)
                        throw new ArgumentException("Supply unique station names or omit deviceNames.");
                    var lookup = devices.ToLookup(d => d.Name, StringComparer.OrdinalIgnoreCase);
                    devices = deviceNames.Select(name => lookup[name].SingleOrDefault()
                        ?? throw new ArgumentException($"Unknown station '{name}'.")).ToList();
                }
                var stations = devices.Select(d => ReadHardwareNetwork(d, includeFreePorts)).ToArray();
                return new { projectPath = CurrentProjectPath, stations };
            }
        }

        private static object ReadHardwareNetwork(Device device, bool includeFreePorts)
        {
            var interfaces = new List<object>();
            var ports = new List<object>();
            foreach (var (item, path) in HardwareItems(device.DeviceItems, new[] { device.Name }))
            {
                var network = item.GetService<NetworkInterface>();
                if (network != null)
                {
                    interfaces.Add(new
                    {
                        path,
                        nodes = network.Nodes.Select(n => new { n.Name, subnet = n.ConnectedSubnet?.Name }).ToArray(),
                        controllers = network.IoControllers.Select(c => c.IoSystem?.Name).ToArray(),
                        connectors = network.IoConnectors.Select(c => c.ConnectedToIoSystem?.Name).ToArray()
                    });
                }
                var port = item.GetService<NetworkPort>();
                if (port != null)
                {
                    var peers = port.ConnectedPorts.Select(p => HardwareOwnerPath(p)).ToArray();
                    if (!includeFreePorts && peers.Length == 0) continue;
                    ports.Add(new
                    {
                        path, label = TryAttribute(item, "Label")?.ToString(),
                        peers
                    });
                }
            }
            return new { deviceName = device.Name, interfaces, ports };
        }

        public object AuditPlcIo(string[] cpuPath)
        {
            lock (_hardwareLock)
            {
                var controller = HardwareItem(cpuPath).GetService<AddressController>()
                    ?? throw new ArgumentException("Select a CPU with an address controller.");
                return AuditController(cpuPath, controller);
            }
        }

        public object AuditProjectIo()
        {
            lock (_hardwareLock)
            {
                if (_project == null) throw new InvalidOperationException("No project open.");
                var controllers = new List<object>();
                foreach (var device in GetDevices())
                {
                    var station = device.Name;
                    foreach (var item in device.DeviceItems)
                    {
                        var controller = item.GetService<AddressController>();
                        if (controller != null)
                            controllers.Add(AuditController(new[] { station, item.Name }, controller));
                    }
                }
                return new { projectPath = CurrentProjectPath, controllerCount = controllers.Count, controllers };
            }
        }

        public object ReadUnifiedPolygonPoints(string hmiDeviceName, string screenName, string itemName)
        {
            var software = GetUnifiedSoftware(hmiDeviceName) as global::Siemens.Engineering.HmiUnified.HmiSoftware
                ?? throw new ArgumentException("Unified panel not found.");
            var polygon = software.Screens.Find(screenName)?.ScreenItems.Find(itemName)
                as global::Siemens.Engineering.HmiUnified.UI.Shapes.HmiPolygon
                ?? throw new ArgumentException("Screen or polygon not found.");
            int left = polygon.Left, top = polygon.Top;
            var points = polygon.Points.Select(p => new { x = left + p.X, y = top + p.Y }).ToArray();
            return new { projectPath = CurrentProjectPath, hmiDeviceName, screenName, itemName,
                left, top, polygon.Width, polygon.Height, pointCount = points.Length, points };
        }

        public object ListPlcExternalSources(string softwarePath)
        {
            var plc = GetPlcSoftware(softwarePath) ?? throw new ArgumentException("PLC software not found.");
            var names = plc.ExternalSourceGroup.ExternalSources.Select(source => source.Name).OrderBy(n => n).ToArray();
            return new { projectPath = CurrentProjectPath, softwarePath, names };
        }

        internal bool IsProjectTypeLibraryEmpty()
        {
            if (!(_project is Project local)) throw new InvalidOperationException("Expected a local project.");
            var root = local.ProjectLibrary.TypeFolder;
            return !root.Types.Any() && !root.Folders.Any();
        }

        private object AuditController(string[] cpuPath, AddressController controller)
        {
            var ranges = controller.RegisteredAddresses
                .Select(a => new { address = a, type = a.IoType })
                .Where(x => x.type == AddressIoType.Input || x.type == AddressIoType.Output)
                .Select(x =>
                {
                    var start = x.address.StartAddress;
                    var bits = x.address.Length;
                    return new
                    {
                        direction = x.type.ToString(), path = HardwareOwnerPath(x.address),
                        startByte = start, lengthBits = bits,
                        endByte = start < 0 || bits <= 0 ? -1 : checked(start + (bits - 1) / 8)
                    };
                }).OrderBy(r => r.direction).ThenBy(r => r.startByte).ToArray();
            var gaps = new List<object>();
            var overlaps = new List<object>();
            foreach (var group in ranges.Where(r => r.endByte >= 0).GroupBy(r => r.direction))
            {
                var sorted = group.ToArray();
                int next = 0;
                for (int i = 0; i < sorted.Length; i++)
                {
                    var r = sorted[i];
                    if (r.startByte > next)
                        gaps.Add(new { r.direction, startByte = next, endByte = r.startByte - 1 });
                    next = Math.Max(next, r.endByte + 1);
                    for (int j = i + 1; j < sorted.Length && sorted[j].startByte <= r.endByte; j++)
                    {
                        var other = sorted[j];
                        overlaps.Add(new { r.direction, first = r.path, second = other.path,
                            other.startByte, endByte = Math.Min(r.endByte, other.endByte) });
                    }
                }
            }
            return new { projectPath = CurrentProjectPath, cpuPath, ranges, gaps, overlaps,
                unassigned = ranges.Where(r => r.endByte < 0).ToArray() };
        }

        public object ReadModuleIo(string deviceName)
        {
            var device = HardwareDevice(deviceName);
            var ranges = new List<object>();
            foreach (var module in device.DeviceItems)
            {
                string? order = null;
                var root = new[] { deviceName, module.Name };
                var children = HardwareItems(module.DeviceItems, root);
                var items = new[] { (Item: module, Path: root) }.Concat(children);
                foreach (var (item, path) in items)
                {
                    var described = new HashSet<AddressIoType>();
                    foreach (var address in item.Addresses)
                    {
                        order ??= TryAttribute(module, "OrderNumber")?.ToString();
                        var direction = address.IoType;
                        var start = address.StartAddress;
                        var bits = address.Length;
                        var channels = new List<object>();
                        if (start >= 0 && (direction == AddressIoType.Input || direction == AddressIoType.Output) && described.Add(direction))
                        {
                            var area = direction == AddressIoType.Input ? 'I' : 'Q';
                            foreach (var (number, offset, width) in Channels(item, direction, bits))
                                channels.Add(new { channel = number, logicalAddress = IoAddress.Format(area, start * 8 + offset, width) });
                        }
                        ranges.Add(new
                        {
                            path, slot = module.PositionNumber, orderNumber = order,
                            direction = direction.ToString(), startByte = start,
                            lengthBits = bits, channels
                        });
                    }
                }
            }
            return new { deviceName = device.Name, ranges };
        }

        public object ReadPlcIoTags(string softwarePath)
        {
            var plc = GetPlcSoftware(softwarePath) ?? throw new InvalidOperationException("PLC software not found.");
            var tags = new List<object>();
            void ReadTables(IEnumerable<PlcTagTable> tables, IEnumerable<PlcTagTableUserGroup> groups)
            {
                foreach (var table in tables)
                {
                    foreach (var tag in table.Tags)
                    {
                        string address = tag.LogicalAddress ?? string.Empty;
                        if (!address.StartsWith("%I", StringComparison.OrdinalIgnoreCase) &&
                            !address.StartsWith("%Q", StringComparison.OrdinalIgnoreCase)) continue;
                        tags.Add(new
                        {
                            table = table.Name, tag.Name, tag.LogicalAddress, tag.DataTypeName,
                            comments = tag.Comment.Items.Select(c => c.Text).ToArray()
                        });
                    }
                }
                foreach (var group in groups) ReadTables(group.TagTables, group.Groups);
            }
            ReadTables(plc.TagTableGroup.TagTables, plc.TagTableGroup.Groups);
            return new { softwarePath, tags };
        }
    }
}
