using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Tags;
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
        public object ReadCurrentProject()
        {
            lock (_hardwareLock)
            {
                if (_portal != null && _project != null && CurrentProjectPath == null)
                {
                    var expected = Environment.GetEnvironmentVariable("TIA_MCP_EXPECTED_PROJECT_PATH");
                    if (string.IsNullOrEmpty(expected) || !ConnectPortal(expected))
                        throw new InvalidOperationException("Project closed or changed. ListTiaPortalProcesses and reconnect by authorized path.");
                }
                return GetProjectInfo() ?? throw new InvalidOperationException("No project is open. Use ReconnectProject.");
            }
        }

        public object ReconnectProject(string expectedProjectPath)
        {
            lock (_hardwareLock)
            {
                if (string.IsNullOrWhiteSpace(expectedProjectPath) || !expectedProjectPath.EndsWith(".ap21", StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(expectedProjectPath, Path.GetFullPath(expectedProjectPath), StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Supply an absolute .ap21 path.");
                if (!ConnectPortal(expectedProjectPath)) throw new InvalidOperationException("No unique matching project on the selected Portal.");
                RequireHardwareProject(expectedProjectPath);
                return ReadCurrentProject();
            }
        }

        private sealed class IoSegment
        {
            public Address Source = null!;
            public DeviceItem Owner = null!;
            public string[] Path = null!;
            public string Order = "";
            public int Slot, Start, Bits, Target;
            public AddressIoType Direction;
            public int Bytes => checked((Bits + 7) / 8);
        }

        private static List<IoSegment> Segments(DeviceItem cpu, string station)
        {
            var controller = cpu.GetService<AddressController>() ?? throw new ArgumentException("Select a CPU.");
            var segments = new List<IoSegment>();
            foreach (var address in controller.RegisteredAddresses)
            {
                var direction = address.IoType;
                if (direction != AddressIoType.Input && direction != AddressIoType.Output) continue;
                var owner = ((IEngineeringInstance)address).Parent as DeviceItem
                    ?? throw new InvalidOperationException("Missing module owner.");
                while (owner.Parent is DeviceItem parent) owner = parent;
                segments.Add(new IoSegment
                {
                    Source = address, Owner = (DeviceItem)((IEngineeringInstance)address).Parent, Path = HardwareOwnerPath(address), Slot = owner.PositionNumber,
                    Order = TryAttribute(owner, "OrderNumber")?.ToString() ?? "",
                    Start = address.StartAddress, Bits = address.Length, Direction = direction
                });
            }
            return segments.OrderBy(s => s.Direction).ThenBy(s => s.Path[0] == station ? 0 : 1)
                .ThenBy(s => s.Path[0], StringComparer.Ordinal).ThenBy(s => s.Slot)
                .ThenBy(s => string.Join("\0", s.Path), StringComparer.Ordinal).ThenBy(s => s.Start).ToList();
        }

        // Channel layout of one address range: offsets in bits from its start, in channel order.
        private static List<(int Number, int Offset, int Bits)> Channels(DeviceItem owner, AddressIoType type, int bits)
        {
            var result = new List<(int, int, int)>();
            var direction = type == AddressIoType.Input ? ChannelIoType.Input : ChannelIoType.Output;
            var offset = 0;
            foreach (var channel in owner.Channels.Where(c => c.IoType == direction).OrderBy(c => c.Number))
            {
                var width = 0;
                try { width = Convert.ToInt32(channel.GetAttribute("ChannelWidth")); }
                catch (Exception) { /* not every card publishes it */ }
                if (width <= 0) width = channel.Type == ChannelType.Digital ? 1 : channel.Type == ChannelType.Analog ? 16 : 0;
                if (width <= 0 || offset + width > bits) break;
                result.Add((channel.Number, offset, width));
                offset += width;
            }
            return result;
        }

        private static IEnumerable<PlcTag> Tags(IEnumerable<PlcTagTable> tables, IEnumerable<PlcTagTableUserGroup> groups)
        {
            foreach (var table in tables)
                foreach (var tag in table.Tags) yield return tag;
            foreach (var group in groups)
                foreach (var tag in Tags(group.TagTables, group.Groups)) yield return tag;
        }

        private static PlcSoftware SoftwareOf(DeviceItem cpu) =>
            cpu.GetService<SoftwareContainer>()?.Software as PlcSoftware ?? throw new ArgumentException("Missing PLC software.");

        public object OrganizeIo(string expectedProjectPath, string[] cpuPath, string direction, int startByte, string? applyPlan)
        {
            lock (_hardwareLock)
            {
                RequireHardwareProject(expectedProjectPath);
                if (startByte < 0 || (direction != "Input" && direction != "Output"))
                    throw new ArgumentException("Select Input or Output and a nonnegative startByte.");
                var cpu = HardwareItem(cpuPath);
                var rows = Segments(cpu, cpuPath[0]).Where(x => x.Direction.ToString() == direction).ToList();
                if (rows.Count == 0 || rows.Any(x => x.Bits <= 0 || x.Start < 0))
                    throw new ArgumentException("Need assigned IO ranges in the selected direction.");
                var next = startByte;
                foreach (var row in rows)
                {
                    row.Target = next;
                    next = checked(next + row.Bytes);
                }
                var moves = rows.Select(x => new { x.Path, x.Order, x.Slot, x.Bits, x.Start, x.Target }).ToArray();
                var changed = rows.Where(x => x.Start != x.Target).ToArray();
                var group = SoftwareOf(cpu).TagTableGroup;
                string prefix = direction == "Input" ? "I" : "Q";
                var blockers = Tags(group.TagTables, group.Groups)
                    .Where(t => (t.LogicalAddress ?? "").TrimStart('%').StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    .Select(t => t.Name).ToArray();
                var failsafe = rows.Where(x => TryAttribute(x.Owner, "Failsafe_FDestinationAddress") != null ||
                    TryAttribute(x.Owner, "Failsafe_FSourceAddress") != null).Select(x => string.Join("/", x.Path)).Distinct().ToArray();
                using var hash = SHA256.Create();
                var signature = JsonSerializer.SerializeToUtf8Bytes(new { expectedProjectPath, cpuPath, direction, moves });
                var planId = Convert.ToBase64String(hash.ComputeHash(signature));
                if (applyPlan == null)
                    return new { planId, cpuPath, direction, moves, blockers, failsafeModules = failsafe, changeCount = changed.Length,
                        warning = "Absolute code and external consumers require separate review. Tags are not rewritten.", saved = false };
                if (applyPlan != planId) throw new InvalidOperationException("Stale plan. Preview again.");
                if (changed.Any(r => r.Source.AddressControllers.Count != 1))
                    throw new InvalidOperationException("Cannot relocate a shared or unowned range.");
                if (changed.Length > 0 && blockers.Length > 0)
                    throw new InvalidOperationException("PLC tags exist in this direction. Review references before remapping.");
                return EditHardware(expectedProjectPath, "Organize IO ranges", () =>
                {
                    if (changed.Length == 0) return false;
                    if (rows.Any(x => x.Source.StartAddress != x.Start || x.Source.Length != x.Bits) ||
                        Tags(group.TagTables, group.Groups).Any(t => (t.LogicalAddress ?? "").TrimStart('%').StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidOperationException("Project changed after preview.");
                    // Move into vacant ranges only. Do not use temporary addresses.
                    var pending = changed.ToList();
                    var current = rows.ToDictionary(x => x, x => x.Start);
                    while (pending.Count > 0)
                    {
                        var r = pending.FirstOrDefault(a => !rows.Any(b => a != b &&
                            current[b] < a.Target + a.Bytes && a.Target < current[b] + b.Bytes));
                        if (r == null) throw new InvalidOperationException("Cyclic relocation requires a separate free range.");
                        r.Source.StartAddress = r.Target;
                        current[r] = r.Target;
                        pending.Remove(r);
                    }
                    if (rows.Any(x => x.Source.StartAddress != x.Target || x.Source.Length != x.Bits))
                        throw new InvalidOperationException("Address readback mismatch.");
                    return true;
                });
            }
        }
    }
}
