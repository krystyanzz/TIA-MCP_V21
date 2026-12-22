using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using System;
using System.Collections.Generic;
using System.Linq;

namespace TiaMcpServer.Siemens
{
    public partial class Portal
    {
        // Devices, device groups and device items in one tree. Station names of hardware PLCs are
        // hidden in TIA Portal, so a path may also start at a first-level device item.
        private List<IEngineeringObject> ResolvePath(string path)
        {
            if (_project == null || string.IsNullOrWhiteSpace(path)) return new List<IEngineeringObject>();
            var devices = _project.Devices.ToList();
            var roots = devices.Cast<IEngineeringObject>().Concat(_project.DeviceGroups.Cast<IEngineeringObject>()).ToList();
            var ungrouped = _project.UngroupedDevicesGroup;
            if (ungrouped != null) roots.AddRange(ungrouped.Devices);

            var trimmed = path.Trim('/');
            var found = PathMatcher.Find(trimmed, roots, NameOf, ChildrenOf);
            if (found.Count == 0)
            {
                var items = GetDevices().SelectMany(d => d.DeviceItems).Cast<IEngineeringObject>().ToList();
                found = PathMatcher.Find(trimmed, items, NameOf, ChildrenOf);
            }
            return found;
        }

        private static string NameOf(IEngineeringObject node) => node switch
        {
            Device device => device.Name,
            DeviceItem item => item.Name,
            DeviceUserGroup group => group.Name,
            _ => ""
        };

        private static IEnumerable<IEngineeringObject> ChildrenOf(IEngineeringObject node) => node switch
        {
            Device device => device.DeviceItems.Cast<IEngineeringObject>(),
            DeviceItem item => item.DeviceItems.Cast<IEngineeringObject>().Concat(item.Items.Cast<IEngineeringObject>()),
            // Items of the group's stations are listed too, because hardware station names are hidden.
            DeviceUserGroup group => group.Devices.Cast<IEngineeringObject>().Concat(group.Groups.Cast<IEngineeringObject>())
                .Concat(group.Devices.SelectMany(device => device.DeviceItems).Cast<IEngineeringObject>()),
            _ => Enumerable.Empty<IEngineeringObject>()
        };

        private T? SingleAt<T>(string path) where T : class
        {
            var matches = ResolvePath(path).OfType<T>().ToList();
            if (matches.Count > 1)
                throw new PortalException(PortalErrorCode.InvalidParams, $"Path '{path}' matches {matches.Count} objects. Start it with the group and station names.");
            return matches.Count == 1 ? matches[0] : null;
        }

        private Device? GetDeviceByPath(string devicePath) => SingleAt<Device>(devicePath);

        private DeviceItem? GetDeviceItemByPath(string deviceItemPath) => SingleAt<DeviceItem>(deviceItemPath);

        private SoftwareContainer? FindSoftwareContainer(string softwarePath)
        {
            var found = new List<SoftwareContainer>();
            foreach (var node in ResolvePath(softwarePath))
            {
                // A station path is accepted when only one of its items holds software.
                var items = node is DeviceItem item ? new[] { item } : (node as Device)?.DeviceItems.ToArray();
                if (items != null) found.AddRange(items.Select(i => i.GetService<SoftwareContainer>()).Where(c => c?.Software != null)!);
            }
            var distinct = found.Distinct().ToList();
            if (distinct.Count > 1)
                throw new PortalException(PortalErrorCode.InvalidParams, $"Path '{softwarePath}' matches {distinct.Count} PLC or HMI programs. Use a longer path.");
            return distinct.Count == 1 ? distinct[0] : null;
        }
    }
}
