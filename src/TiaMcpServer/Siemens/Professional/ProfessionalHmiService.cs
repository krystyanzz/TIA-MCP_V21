using Microsoft.Extensions.Logging;
using Siemens.Engineering;
using Siemens.Engineering.Hmi;
using Siemens.Engineering.Hmi.Screen;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using System;
using System.Collections.Generic;
using System.Linq;
using TiaMcpServer.Models.Professional;

namespace TiaMcpServer.Siemens.Professional
{
    public interface IProfessionalHmiService
    {
        IReadOnlyList<SoftwareContainerInfo> ListSoftwareContainers();
        IReadOnlyList<DeviceTopologyInfo> InspectDeviceTopology(string deviceName);
        IReadOnlyList<EngineeringObjectDiagnosticInfo> InspectEngineeringObjectGraph(string deviceName);
        IReadOnlyList<ProfessionalHmiTargetInfo> ListTargets();
        IReadOnlyList<ProfessionalScreenInfo> ListScreens(string hmiTargetName);
        IReadOnlyList<ProfessionalScreenFolderInfo> ListScreenFolders(string hmiTargetName);
        ProfessionalScreenFolderWriteResult CreateScreenFolder(string hmiTargetName, string folderName);
        ProfessionalScreenFolderWriteResult DeleteEmptyScreenFolder(string hmiTargetName, string folderName);
    }

    public sealed class ProfessionalHmiService : IProfessionalHmiService
    {
        private readonly Portal portal;
        private readonly ILogger<ProfessionalHmiService>? logger;

        public ProfessionalHmiService(Portal portal, ILogger<ProfessionalHmiService>? logger = null)
        {
            this.portal = portal;
            this.logger = logger;
        }

        public IReadOnlyList<ProfessionalHmiTargetInfo> ListTargets()
        {
            return DiscoverTargets()
                .Select(reference => new ProfessionalHmiTargetInfo
                {
                    Name = reference.Target.Name,
                    DeviceName = reference.DeviceName,
                    DeviceItemPath = reference.DeviceItemPath,
                    Type = reference.Target.GetType().FullName ?? reference.Target.GetType().Name,
                    ScreenCount = EnumerateScreens(reference.Target).Count,
                    ReadOnly = true
                })
                .OrderBy(target => target.DeviceItemPath, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public IReadOnlyList<SoftwareContainerInfo> ListSoftwareContainers()
        {
            var result = new List<SoftwareContainerInfo>();

            foreach (var device in portal.GetDevices())
            {
                AddSoftwareContainer(device.Name, device.Name, "Device", device.GetService<SoftwareContainer>(), result);

                var seenItems = new HashSet<DeviceItem>();
                foreach (var item in device.DeviceItems)
                {
                    AddSoftwareContainers(device.Name, device.Name + "/" + item.Name, "DeviceItem", item, result, seenItems);
                }

                foreach (var item in device.Items)
                {
                    AddSoftwareContainers(device.Name, device.Name + "/" + item.Name, "AssociatedItem", item, result, seenItems);
                }

                foreach (var item in device.UnpluggedItems)
                {
                    AddSoftwareContainers(device.Name, device.Name + "/[Unplugged]/" + item.Name, "UnpluggedItem", item, result, seenItems);
                }
            }

            return result
                .OrderBy(item => item.ObjectPath, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public IReadOnlyList<DeviceTopologyInfo> InspectDeviceTopology(string deviceName)
        {
            if (string.IsNullOrWhiteSpace(deviceName))
            {
                throw new ArgumentException("An exact device name is required.", nameof(deviceName));
            }

            var matches = portal.GetDevices()
                .Where(device => device.Name.Equals(deviceName, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (matches.Count != 1)
            {
                throw new InvalidOperationException($"Expected one device named '{deviceName}', but found {matches.Count}.");
            }

            var device = matches[0];
            var result = new List<DeviceTopologyInfo>();
            AddTopology(device.Name, device.Name, "Device", device, device.GetService<SoftwareContainer>(), result);

            var seenItems = new HashSet<DeviceItem>();
            foreach (var item in device.DeviceItems)
            {
                AddTopology(device.Name, device.Name + "/" + item.Name, "DeviceItem", item, result, seenItems);
            }

            foreach (var item in device.Items)
            {
                AddTopology(device.Name, device.Name + "/" + item.Name, "AssociatedItem", item, result, seenItems);
            }

            foreach (var item in device.UnpluggedItems)
            {
                AddTopology(device.Name, device.Name + "/[Unplugged]/" + item.Name, "UnpluggedItem", item, result, seenItems);
            }

            return result;
        }

        public IReadOnlyList<EngineeringObjectDiagnosticInfo> InspectEngineeringObjectGraph(string deviceName)
        {
            if (string.IsNullOrWhiteSpace(deviceName))
            {
                throw new ArgumentException("An exact device name is required.", nameof(deviceName));
            }

            var matches = portal.GetDevices()
                .Where(device => device.Name.Equals(deviceName, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (matches.Count != 1)
            {
                throw new InvalidOperationException($"Expected one device named '{deviceName}', but found {matches.Count}.");
            }

            var result = new List<EngineeringObjectDiagnosticInfo>();
            var seenObjects = new HashSet<IEngineeringObject>();
            InspectEngineeringObject(deviceName, deviceName, matches[0], 0, result, seenObjects);
            return result;
        }

        public IReadOnlyList<ProfessionalScreenFolderInfo> ListScreenFolders(string hmiTargetName)
        {
            var selected = RequireTarget(hmiTargetName);
            var folders = new List<ProfessionalScreenFolderInfo>();
            foreach (var folder in selected.Target.ScreenFolder.Folders)
            {
                AddFolders(selected.Target.Name, folder, string.Empty, folders);
            }

            return folders
                .OrderBy(folder => folder.Path, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public IReadOnlyList<ProfessionalScreenInfo> ListScreens(string hmiTargetName)
        {
            var selected = RequireTarget(hmiTargetName);
            return EnumerateScreens(selected.Target)
                .Select(screen => new ProfessionalScreenInfo
                {
                    HmiTargetName = selected.Target.Name,
                    Name = screen.Screen.Name,
                    Path = screen.Path,
                    Folder = screen.Folder,
                    ReadOnly = true
                })
                .OrderBy(screen => screen.Path, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public ProfessionalScreenFolderWriteResult CreateScreenFolder(string hmiTargetName, string folderName)
        {
            ValidateFolderName(folderName);
            var selected = RequireTarget(hmiTargetName);
            var folders = selected.Target.ScreenFolder.Folders;

            if (folders.Find(folderName) != null)
            {
                throw new InvalidOperationException($"Screen folder '{folderName}' already exists; overwrite is forbidden.");
            }

            var created = folders.Create(folderName);
            var verified = created != null && folders.Find(folderName) != null;
            if (!verified)
            {
                try
                {
                    created?.Delete();
                }
                catch (Exception rollbackException)
                {
                    logger?.LogError(rollbackException, "Rollback failed for WinCC Professional screen folder {FolderName}.", folderName);
                }

                throw new InvalidOperationException($"Screen folder '{folderName}' could not be verified after creation.");
            }

            return new ProfessionalScreenFolderWriteResult
            {
                Success = true,
                Operation = "create",
                HmiTargetName = selected.Target.Name,
                FolderName = folderName,
                FolderPath = folderName,
                Verified = true,
                Saved = false,
                Message = "Screen folder created and verified in the open disposable project. The project was not saved."
            };
        }

        public ProfessionalScreenFolderWriteResult DeleteEmptyScreenFolder(string hmiTargetName, string folderName)
        {
            ValidateFolderName(folderName);
            var selected = RequireTarget(hmiTargetName);
            var folders = selected.Target.ScreenFolder.Folders;
            var folder = folders.Find(folderName);

            if (folder == null)
            {
                throw new InvalidOperationException($"Screen folder '{folderName}' was not found.");
            }

            if (folder.Screens.Count != 0 || folder.Folders.Count != 0)
            {
                throw new InvalidOperationException($"Screen folder '{folderName}' is not empty and will not be deleted.");
            }

            folder.Delete();
            var verified = folders.Find(folderName) == null;
            if (!verified)
            {
                throw new InvalidOperationException($"Screen folder '{folderName}' still exists after deletion.");
            }

            return new ProfessionalScreenFolderWriteResult
            {
                Success = true,
                Operation = "delete",
                HmiTargetName = selected.Target.Name,
                FolderName = folderName,
                FolderPath = folderName,
                Verified = true,
                Saved = false,
                Message = "Empty screen folder deleted and absence verified. The project was not saved."
            };
        }

        private TargetReference RequireTarget(string hmiTargetName)
        {
            if (string.IsNullOrWhiteSpace(hmiTargetName))
            {
                throw new ArgumentException("An exact WinCC Professional HMI target name or path is required.", nameof(hmiTargetName));
            }

            var matches = DiscoverTargets()
                .Where(reference => reference.Target.Name.Equals(hmiTargetName, StringComparison.OrdinalIgnoreCase)
                    || reference.DeviceName.Equals(hmiTargetName, StringComparison.OrdinalIgnoreCase)
                    || reference.DeviceItemPath.Equals(hmiTargetName, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (matches.Count == 0)
            {
                throw new InvalidOperationException($"WinCC Professional HMI target '{hmiTargetName}' was not found.");
            }

            if (matches.Count > 1)
            {
                throw new InvalidOperationException($"WinCC Professional HMI target '{hmiTargetName}' is ambiguous: {string.Join(", ", matches.Select(match => match.DeviceItemPath))}.");
            }

            return matches[0];
        }

        private static void ValidateFolderName(string folderName)
        {
            if (string.IsNullOrWhiteSpace(folderName))
            {
                throw new ArgumentException("A non-empty screen folder name is required.", nameof(folderName));
            }

            if (folderName.IndexOfAny(new[] { '/', '\\' }) >= 0)
            {
                throw new ArgumentException("The screen folder name cannot contain path separators.", nameof(folderName));
            }
        }

        private IReadOnlyList<TargetReference> DiscoverTargets()
        {
            var targets = new List<TargetReference>();
            var seenTargets = new HashSet<HmiTarget>();

            foreach (var device in portal.GetDevices())
            {
                AddTarget(device.Name, device.Name, device.GetService<SoftwareContainer>(), targets, seenTargets);

                var seenItems = new HashSet<DeviceItem>();
                foreach (var item in device.DeviceItems)
                {
                    DiscoverTargets(device.Name, device.Name + "/" + item.Name, item, targets, seenTargets, seenItems);
                }

                foreach (var item in device.Items)
                {
                    DiscoverTargets(device.Name, device.Name + "/" + item.Name, item, targets, seenTargets, seenItems);
                }

                foreach (var item in device.UnpluggedItems)
                {
                    DiscoverTargets(device.Name, device.Name + "/[Unplugged]/" + item.Name, item, targets, seenTargets, seenItems);
                }
            }

            logger?.LogInformation("Discovered {Count} WinCC Professional HMI target(s).", targets.Count);
            return targets;
        }

        private static void AddSoftwareContainers(
            string deviceName,
            string path,
            string objectKind,
            DeviceItem item,
            ICollection<SoftwareContainerInfo> result,
            ISet<DeviceItem> seenItems)
        {
            if (!seenItems.Add(item))
            {
                return;
            }

            AddSoftwareContainer(deviceName, path, objectKind, item.GetService<SoftwareContainer>(), result);

            foreach (var child in item.DeviceItems)
            {
                AddSoftwareContainers(deviceName, path + "/" + child.Name, "DeviceItem", child, result, seenItems);
            }

            foreach (var child in item.Items)
            {
                AddSoftwareContainers(deviceName, path + "/" + child.Name, "AssociatedItem", child, result, seenItems);
            }
        }

        private static void InspectEngineeringObject(
            string deviceName,
            string path,
            IEngineeringObject engineeringObject,
            int depth,
            ICollection<EngineeringObjectDiagnosticInfo> result,
            ISet<IEngineeringObject> seenObjects)
        {
            if (depth > 8 || result.Count >= 1000 || !seenObjects.Add(engineeringObject))
            {
                return;
            }

            var compositionNames = new List<string>();
            var serviceTypes = new List<string>();
            var errors = new List<string>();
            SoftwareContainer? softwareContainer = null;

            try
            {
                compositionNames.AddRange(engineeringObject.GetCompositionInfos().Select(info => info.Name));
            }
            catch (Exception ex)
            {
                errors.Add("compositions: " + ex.Message);
            }

            if (engineeringObject is IEngineeringServiceProvider serviceProvider)
            {
                try
                {
                    serviceTypes.AddRange(serviceProvider.GetServiceInfos().Select(info => info.Type.FullName ?? info.Type.Name));
                }
                catch (Exception ex)
                {
                    errors.Add("services: " + ex.Message);
                }

                try
                {
                    softwareContainer = serviceProvider.GetService<SoftwareContainer>();
                }
                catch (Exception ex)
                {
                    errors.Add("software container: " + ex.Message);
                }
            }

            var objectType = engineeringObject.GetType();
            var objectName = objectType.GetProperty("Name")?.GetValue(engineeringObject)?.ToString() ?? string.Empty;
            result.Add(new EngineeringObjectDiagnosticInfo
            {
                DeviceName = deviceName,
                ObjectPath = path,
                Name = objectName,
                RuntimeType = objectType.FullName ?? objectType.Name,
                CompositionNames = compositionNames,
                ServiceTypes = serviceTypes,
                SoftwareName = softwareContainer?.Software?.Name ?? string.Empty,
                SoftwareType = softwareContainer?.Software?.GetType().FullName ?? string.Empty,
                DiagnosticError = string.Join(" | ", errors),
                ReadOnly = true
            });

            foreach (var compositionName in compositionNames)
            {
                try
                {
                    var compositionOrObject = engineeringObject.GetComposition(compositionName);
                    if (compositionOrObject is IEngineeringObject childObject)
                    {
                        InspectEngineeringObject(deviceName, path + "/{" + compositionName + "}/" + GetEngineeringObjectName(childObject), childObject, depth + 1, result, seenObjects);
                    }
                    else if (compositionOrObject is IEngineeringComposition composition)
                    {
                        for (var index = 0; index < composition.Count && result.Count < 1000; index++)
                        {
                            var child = composition[index];
                            InspectEngineeringObject(deviceName, path + "/{" + compositionName + "}/" + GetEngineeringObjectName(child), child, depth + 1, result, seenObjects);
                        }
                    }
                }
                catch (Exception ex)
                {
                    errors.Add(compositionName + ": " + ex.Message);
                }
            }

            if (engineeringObject is Device device)
            {
                foreach (var child in device.DeviceItems)
                {
                    InspectEngineeringObject(deviceName, path + "/[DeviceItem]/" + child.Name, child, depth + 1, result, seenObjects);
                }

                foreach (var child in device.Items)
                {
                    InspectEngineeringObject(deviceName, path + "/[AssociatedItem]/" + child.Name, child, depth + 1, result, seenObjects);
                }

                foreach (var child in device.UnpluggedItems)
                {
                    InspectEngineeringObject(deviceName, path + "/[UnpluggedItem]/" + child.Name, child, depth + 1, result, seenObjects);
                }
            }
            else if (engineeringObject is DeviceItem deviceItem)
            {
                foreach (var child in deviceItem.DeviceItems)
                {
                    InspectEngineeringObject(deviceName, path + "/[DeviceItem]/" + child.Name, child, depth + 1, result, seenObjects);
                }

                foreach (var child in deviceItem.Items)
                {
                    InspectEngineeringObject(deviceName, path + "/[AssociatedItem]/" + child.Name, child, depth + 1, result, seenObjects);
                }
            }
        }

        private static string GetEngineeringObjectName(IEngineeringObject engineeringObject)
        {
            return engineeringObject.GetType().GetProperty("Name")?.GetValue(engineeringObject)?.ToString()
                ?? engineeringObject.GetType().Name;
        }

        private static void AddTopology(
            string deviceName,
            string path,
            string relation,
            DeviceItem item,
            ICollection<DeviceTopologyInfo> result,
            ISet<DeviceItem> seenItems)
        {
            if (!seenItems.Add(item))
            {
                return;
            }

            AddTopology(deviceName, path, relation, item, item.GetService<SoftwareContainer>(), result);

            foreach (var child in item.DeviceItems)
            {
                AddTopology(deviceName, path + "/" + child.Name, "DeviceItem", child, result, seenItems);
            }

            foreach (var child in item.Items)
            {
                AddTopology(deviceName, path + "/" + child.Name, "AssociatedItem", child, result, seenItems);
            }
        }

        private static void AddTopology(
            string deviceName,
            string path,
            string relation,
            object engineeringObject,
            SoftwareContainer? container,
            ICollection<DeviceTopologyInfo> result)
        {
            var software = container?.Software;
            var objectType = engineeringObject.GetType();
            result.Add(new DeviceTopologyInfo
            {
                DeviceName = deviceName,
                ObjectPath = path,
                Relation = relation,
                RuntimeType = objectType.FullName ?? objectType.Name,
                TypeIdentifier = objectType.GetProperty("TypeIdentifier")?.GetValue(engineeringObject)?.ToString() ?? string.Empty,
                Classification = objectType.GetProperty("Classification")?.GetValue(engineeringObject)?.ToString() ?? string.Empty,
                IsPlugged = objectType.GetProperty("IsPlugged")?.GetValue(engineeringObject) as bool?,
                SoftwareContainerAvailable = container != null,
                SoftwareAvailable = software != null,
                SoftwareName = software?.Name ?? string.Empty,
                SoftwareType = software?.GetType().FullName ?? string.Empty,
                ReadOnly = true
            });
        }

        private static void AddSoftwareContainer(
            string deviceName,
            string path,
            string objectKind,
            SoftwareContainer? container,
            ICollection<SoftwareContainerInfo> result)
        {
            if (container?.Software == null)
            {
                return;
            }

            var software = container.Software;
            result.Add(new SoftwareContainerInfo
            {
                DeviceName = deviceName,
                ObjectPath = path,
                ObjectKind = objectKind,
                SoftwareName = software.Name,
                SoftwareType = software.GetType().FullName ?? software.GetType().Name,
                ReadOnly = true
            });
        }

        private static void DiscoverTargets(
            string deviceName,
            string path,
            DeviceItem item,
            ICollection<TargetReference> targets,
            ISet<HmiTarget> seenTargets,
            ISet<DeviceItem> seenItems)
        {
            if (!seenItems.Add(item))
            {
                return;
            }

            AddTarget(deviceName, path, item.GetService<SoftwareContainer>(), targets, seenTargets);

            foreach (var child in item.DeviceItems)
            {
                DiscoverTargets(deviceName, path + "/" + child.Name, child, targets, seenTargets, seenItems);
            }

            foreach (var child in item.Items)
            {
                DiscoverTargets(deviceName, path + "/" + child.Name, child, targets, seenTargets, seenItems);
            }
        }

        private static void AddTarget(
            string deviceName,
            string path,
            SoftwareContainer? container,
            ICollection<TargetReference> targets,
            ISet<HmiTarget> seenTargets)
        {
            if (container?.Software is HmiTarget target && seenTargets.Add(target))
            {
                targets.Add(new TargetReference(deviceName, path, target));
            }
        }

        private static List<ScreenReference> EnumerateScreens(HmiTarget target)
        {
            var screens = new List<ScreenReference>();
            AddScreens(target.ScreenFolder.Screens, string.Empty, screens);
            foreach (var folder in target.ScreenFolder.Folders)
            {
                AddScreens(folder, folder.Name, screens);
            }

            return screens;
        }

        private static void AddScreens(ScreenUserFolder folder, string path, ICollection<ScreenReference> screens)
        {
            AddScreens(folder.Screens, path, screens);
            foreach (var child in folder.Folders)
            {
                AddScreens(child, Combine(path, child.Name), screens);
            }
        }

        private static void AddScreens(ScreenComposition composition, string folder, ICollection<ScreenReference> screens)
        {
            foreach (var screen in composition)
            {
                screens.Add(new ScreenReference(screen, Combine(folder, screen.Name), folder));
            }
        }

        private static void AddFolders(
            string hmiTargetName,
            ScreenUserFolder folder,
            string parentPath,
            ICollection<ProfessionalScreenFolderInfo> folders)
        {
            var path = Combine(parentPath, folder.Name);
            folders.Add(new ProfessionalScreenFolderInfo
            {
                HmiTargetName = hmiTargetName,
                Name = folder.Name,
                Path = path,
                ParentPath = parentPath,
                ScreenCount = folder.Screens.Count,
                ChildFolderCount = folder.Folders.Count,
                ReadOnly = true
            });

            foreach (var child in folder.Folders)
            {
                AddFolders(hmiTargetName, child, path, folders);
            }
        }

        private static string Combine(string parent, string name)
        {
            return string.IsNullOrEmpty(parent) ? name : parent + "/" + name;
        }

        private sealed class TargetReference
        {
            public TargetReference(string deviceName, string deviceItemPath, HmiTarget target)
            {
                DeviceName = deviceName;
                DeviceItemPath = deviceItemPath;
                Target = target;
            }

            public string DeviceName { get; }
            public string DeviceItemPath { get; }
            public HmiTarget Target { get; }
        }

        private sealed class ScreenReference
        {
            public ScreenReference(Screen screen, string path, string folder)
            {
                Screen = screen;
                Path = path;
                Folder = folder;
            }

            public Screen Screen { get; }
            public string Path { get; }
            public string Folder { get; }
        }
    }
}
