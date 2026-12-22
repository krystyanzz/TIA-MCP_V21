using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using System;
using System.Collections.Generic;

namespace TiaMcpServer.Siemens
{
    public partial class Portal
    {
        // Resolving a path walks the project with one Openness round trip per object, so hits are kept.
        private readonly Dictionary<string, Tuple<SoftwareContainer, string>> _containers =
            new Dictionary<string, Tuple<SoftwareContainer, string>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Tuple<DeviceItem, string, object>> _unified =
            new Dictionary<string, Tuple<DeviceItem, string, object>>(StringComparer.OrdinalIgnoreCase);
        private object? _cachedProject;

        public void ClearLookupCache()
        {
            _containers.Clear();
            _unified.Clear();
        }

        private void DropCacheOfOtherProject()
        {
            if (!ReferenceEquals(_cachedProject, _project))
            {
                ClearLookupCache();
                _cachedProject = _project;
            }
        }

        private SoftwareContainer? GetSoftwareContainer(string softwarePath)
        {
            if (_project == null) return null;
            DropCacheOfOtherProject();
            if (_containers.TryGetValue(softwarePath, out var hit))
            {
                // Objects renamed or deleted in the TIA Portal window must not be served from the cache.
                if (NameOrNull(() => hit.Item1.Software?.GetAttribute("Name")?.ToString()) == hit.Item2) return hit.Item1;
                _containers.Remove(softwarePath);
            }

            var found = FindSoftwareContainer(softwarePath);
            var name = NameOrNull(() => found?.Software?.GetAttribute("Name")?.ToString());
            if (found != null && name != null) _containers[softwarePath] = Tuple.Create(found, name);
            return found;
        }

        public object? GetUnifiedSoftware(string hmiDeviceName)
        {
            if (_project == null || string.IsNullOrWhiteSpace(hmiDeviceName)) return null;
            DropCacheOfOtherProject();
            if (_unified.TryGetValue(hmiDeviceName, out var hit))
            {
                if (NameOrNull(() => hit.Item1.Name) == hit.Item2) return hit.Item3;
                _unified.Remove(hmiDeviceName);
            }

            var found = FindUnifiedSoftware(hmiDeviceName);
            if (found == null) return null;
            _unified[hmiDeviceName] = Tuple.Create(found.Item1, found.Item1.Name, found.Item2);
            return found.Item2;
        }

        private static string? NameOrNull(Func<string?> read)
        {
            try { return read(); }
            catch (Exception) { return null; }
        }
    }
}
