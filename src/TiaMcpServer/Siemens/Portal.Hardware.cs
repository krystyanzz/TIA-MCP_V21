using Microsoft.Extensions.Logging;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TiaMcpServer.Siemens
{
    public partial class Portal
    {
        private readonly object _hardwareLock = new object();

        private Project RequireHardwareProject(string expectedProjectPath)
        {
            if (_portal == null || !(_project is Project project) || _session != null ||
                string.IsNullOrWhiteSpace(expectedProjectPath) ||
                !string.Equals(Path.GetFullPath(expectedProjectPath), expectedProjectPath, StringComparison.OrdinalIgnoreCase) ||
                !expectedProjectPath.EndsWith(".ap21", StringComparison.OrdinalIgnoreCase) ||
                !SameCanonicalPath(project.Path.FullName, expectedProjectPath))
            {
                throw new InvalidOperationException("Expected the exact authorized local .ap21 project path.");
            }
            return project;
        }

        private object EditHardware(string expectedProjectPath, string operation, Func<bool> edit)
        {
            lock (_hardwareLock)
            {
                var project = RequireHardwareProject(expectedProjectPath);
                _logger?.LogInformation("{Operation} on {Project}", operation, project.Path.FullName);
                using var access = _portal!.ExclusiveAccess(operation);
                if (!ReferenceEquals(project, _project) || !SameCanonicalPath(project.Path.FullName, expectedProjectPath))
                    throw new InvalidOperationException("Active project changed.");

                using var transaction = access.Transaction(project, operation);
                bool changed;
                _inTransaction = true;
                try { changed = edit(); }
                finally { _inTransaction = false; }
                if (changed) transaction.CommitOnDispose();
                return new { projectPath = project.Path.FullName, changed, saved = false };
            }
        }

        private Device HardwareDevice(string name)
        {
            return GetDevices().SingleOrDefault(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"Device '{name}' not found.");
        }

        // Preserve slashes in station names such as S7-1500/ET200MP station_1.
        private DeviceItem HardwareItem(string[] path)
        {
            if (path == null || path.Length < 2 || path.Any(string.IsNullOrWhiteSpace))
                throw new ArgumentException("Supply the device name followed by exact item names.");
            var items = HardwareDevice(path[0]).DeviceItems;
            DeviceItem? item = null;
            foreach (var part in path.Skip(1))
            {
                item = items.SingleOrDefault(i => i.Name == part)
                    ?? throw new InvalidOperationException($"Missing item '{part}' in {string.Join(" > ", path)}.");
                items = item.DeviceItems;
            }
            return item!;
        }

        public object PlugHardwareModule(string expectedProjectPath, string[] rackPath, int slot,
            string moduleName, string articleNumber, string typeIdentifier)
        {
            return EditHardware(expectedProjectPath, "Plug hardware module", () =>
            {
                if (slot < 0 || string.IsNullOrWhiteSpace(moduleName) || string.IsNullOrWhiteSpace(articleNumber)
                    || string.IsNullOrWhiteSpace(typeIdentifier))
                    throw new ArgumentException("Supply slot, module name, article and exact catalog type.");
                var rack = HardwareItem(rackPath);
                // Plugged modules belong to the station composition and the rack association.
                var existing = rack.Items.SingleOrDefault(i => i.PositionNumber == slot);
                if (existing != null)
                {
                    if (existing.Name == moduleName && existing.TypeIdentifier == typeIdentifier &&
                        existing.GetAttribute("OrderNumber")?.ToString() == articleNumber) return false;
                    throw new InvalidOperationException($"Slot {slot} occupied by '{existing.Name}'.");
                }

                if (HardwareDevice(rackPath[0]).DeviceItems.Any(i => i.Name.Equals(moduleName, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException($"Duplicate module name '{moduleName}'.");
                if (!_portal!.HardwareCatalog.Find(articleNumber).Any(e =>
                    e.ArticleNumber == articleNumber && e.TypeIdentifier == typeIdentifier))
                    throw new InvalidOperationException("Article and type identifier must match one installed catalog entry.");
                if (!rack.CanPlugNew(typeIdentifier, moduleName, slot))
                    throw new InvalidOperationException($"TIA rejected module '{moduleName}' in slot {slot}.");
                var placed = rack.PlugNew(typeIdentifier, moduleName, slot);
                if (placed.PositionNumber != slot || placed.Name != moduleName || placed.TypeIdentifier != typeIdentifier ||
                    placed.GetAttribute("OrderNumber")?.ToString() != articleNumber)
                    throw new InvalidOperationException("Inserted module differs from request.");
                return true;
            });
        }

        public object ConnectHardwarePorts(string expectedProjectPath, string[] firstPort, string[] secondPort)
        {
            return EditHardware(expectedProjectPath, "Connect Ethernet ports", () =>
            {
                var first = HardwareItem(firstPort).GetService<NetworkPort>()
                    ?? throw new ArgumentException("First item is not a network port.");
                var second = HardwareItem(secondPort).GetService<NetworkPort>()
                    ?? throw new ArgumentException("Second item is not a network port.");
                if (first.Equals(second)) throw new ArgumentException("Select two distinct ports.");
                bool Linked() => first.ConnectedPorts.Count == 1 && second.ConnectedPorts.Count == 1 &&
                    first.ConnectedPorts[0].Equals(second) && second.ConnectedPorts[0].Equals(first);
                if (Linked()) return false;
                if (first.ConnectedPorts.Any() || second.ConnectedPorts.Any())
                    throw new InvalidOperationException("Port already connected to another peer.");
                first.ConnectToPort(second);
                if (!Linked()) throw new InvalidOperationException("Bidirectional port verification failed.");
                return true;
            });
        }

        public object AssignProfinetDevice(string expectedProjectPath, string[] controllerInterface,
            string[] remoteInterface, string subnetName, string ioSystemName, int? connectorIndex = null,
            bool verifyOnly = false)
        {
            bool Assign()
            {
                if (string.IsNullOrWhiteSpace(subnetName) || string.IsNullOrWhiteSpace(ioSystemName))
                    throw new ArgumentException("Provide a subnet and IO system name.");
                var controller = HardwareItem(controllerInterface).GetService<NetworkInterface>()
                    ?? throw new ArgumentException("Select a controller interface.");
                var remote = HardwareItem(remoteInterface).GetService<NetworkInterface>()
                    ?? throw new ArgumentException("Select a remote interface.");
                var source = controller.Nodes.Single();
                var target = remote.Nodes.Single();
                var owner = controller.IoControllers.Single();
                var connectors = remote.IoConnectors;
                if (connectors.Count == 0)
                    throw new InvalidOperationException("Remote interface has no IO connectors.");
                if (!connectorIndex.HasValue && connectors.Count > 1)
                    throw new ArgumentException($"Select connectorIndex from 0 to {connectors.Count - 1} using ReadHardwareNetwork.");
                int index = connectorIndex ?? 0;
                if (index < 0 || index >= connectors.Count)
                    throw new ArgumentOutOfRangeException(nameof(connectorIndex), $"Expected 0 to {connectors.Count - 1}.");
                var connector = connectors[index];
                if (connectors.Where((other, i) => i != index).Any(other =>
                    other.ConnectedToIoSystem != null && other.ConnectedToIoSystem.Equals(owner.IoSystem)))
                    throw new InvalidOperationException("Another connector is already assigned to this IO system.");
                if (source.Equals(target) || source.NodeType != NetType.Ethernet || target.NodeType != NetType.Ethernet)
                    throw new ArgumentException("Select distinct Ethernet interfaces.");
                var subnet = _project!.Subnets.SingleOrDefault(s => s.Name == subnetName);
                if ((source.ConnectedSubnet != null && !source.ConnectedSubnet.Equals(subnet)) ||
                    (target.ConnectedSubnet != null && !target.ConnectedSubnet.Equals(subnet)) ||
                    (owner.IoSystem != null && owner.IoSystem.Name != ioSystemName) ||
                    (connector.ConnectedToIoSystem != null && !connector.ConnectedToIoSystem.Equals(owner.IoSystem)))
                    throw new InvalidOperationException("Existing subnet or IO system conflicts with request.");

                bool Assigned() => subnet != null && subnet.Equals(source.ConnectedSubnet) &&
                    subnet.Equals(target.ConnectedSubnet) && owner.IoSystem?.Name == ioSystemName &&
                    owner.IoSystem.Equals(connector.ConnectedToIoSystem);
                if (Assigned()) return false;
                if (verifyOnly)
                    throw new InvalidOperationException("The requested assignment is missing. Verification only.");
                if (subnet == null) subnet = source.CreateAndConnectToSubnet(subnetName);
                else if (source.ConnectedSubnet == null) source.ConnectToSubnet(subnet);
                if (target.ConnectedSubnet == null) target.ConnectToSubnet(subnet);
                if (owner.IoSystem == null) owner.CreateIoSystem(ioSystemName);
                if (connector.ConnectedToIoSystem == null) connector.ConnectToIoSystem(owner.IoSystem);
                if (subnet.Name != subnetName || !Assigned()) throw new InvalidOperationException("PROFINET assignment verification failed.");
                return true;
            }

            if (!verifyOnly) return EditHardware(expectedProjectPath, "Assign PROFINET IO device", Assign);
            lock (_hardwareLock)
            {
                var project = RequireHardwareProject(expectedProjectPath);
                Assign();
                return new { projectPath = project.Path.FullName, changed = false, saved = false };
            }
        }
    }
}
