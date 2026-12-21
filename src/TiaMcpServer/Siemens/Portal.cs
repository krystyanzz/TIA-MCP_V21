using Microsoft.Extensions.Logging;
using Siemens.Engineering;
using Siemens.Engineering.Compiler;
using Siemens.Engineering.Connection;
using Siemens.Engineering.Download;
using Siemens.Engineering.Download.Configurations;
using Siemens.Engineering.Hmi;
using Siemens.Engineering.HmiUnified;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using Siemens.Engineering.Multiuser;
using Siemens.Engineering.Safety;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.ExternalSources;
using Siemens.Engineering.SW.Tags;
using Siemens.Engineering.SW.Types;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using TiaMcpServer.Models.Plc;

namespace TiaMcpServer.Siemens
{
    public partial class Portal
    {
        private const string PortalProcessIdEnvironmentVariable = "TIA_MCP_PORTAL_PROCESS_ID";

        // closing parantheses for regex characters ommitted, because they are not relevant for regex detection
        private readonly char[] _regexChars = ['.', '^', '$', '*', '+', '?', '(', '[', '{', '\\', '|'];

        private TiaPortal? _portal;
        private ProjectBase? _project;
        private LocalSession? _session;
        private readonly ILogger<Portal>? _logger;

        #region ctor

        public Portal(ILogger<Portal>? logger = null)
        {
            _logger = logger;
        }

        public Portal(object attachedPortal, ILogger<Portal>? logger = null)
        {
            _portal = attachedPortal as TiaPortal
                ?? throw new ArgumentException("The attached portal must be a Siemens.Engineering.TiaPortal instance.", nameof(attachedPortal));
            _logger = logger;

            if (_portal.LocalSessions.Any())
            {
                _session = _portal.LocalSessions.First();
                _project = _session.Project;
            }
            else if (_portal.Projects.Any())
            {
                _project = _portal.Projects.First();
            }
        }

        #endregion

        #region helper for mcp server

        public bool ProjectIsValid
        {
            get
            {
                if (_project == null)
                {
                    return false;
                }

                // Check if the project is a valid Project instance
                if ((_session == null) && (_project is Project))
                {
                    return true;
                }

                // If it's a MultiuserProject, we can also check its validity
                if ((_session != null) && (_project is MultiuserProject))
                {
                    return true;
                }

                return false;
            }
        }

        public bool IsLocalSession
        {
            get
            {
                return _session != null;
            }
        }

        public bool IsLocalProject
        {
            get
            {
                return _session == null;
            }
        }

        public string? CurrentProjectPath
        {
            get
            {
                try
                {
                    var path = _project?.GetType().GetProperty("Path")?.GetValue(_project);
                    return path is FileInfo file ? file.FullName : path?.ToString();
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "Could not read current project path.");
                    return null;
                }
            }
        }

        public object? GetUnifiedSoftware(string hmiDeviceName)
        {
            if (_project == null || string.IsNullOrWhiteSpace(hmiDeviceName)) return null;
            foreach (var device in GetDevices())
            {
                foreach (var item in EnumerateUnifiedDeviceItems(device.DeviceItems))
                {
                    if (!item.Name.Equals(hmiDeviceName, StringComparison.OrdinalIgnoreCase) && !device.Name.Equals(hmiDeviceName, StringComparison.OrdinalIgnoreCase)) continue;
                    var container = item.GetService<SoftwareContainer>();
                    if (container?.Software != null && container.Software.GetType().FullName?.IndexOf("HmiUnified", StringComparison.OrdinalIgnoreCase) >= 0) return container.Software;
                }
            }
            return null;
        }

        public CompilerResult CompileUnifiedSoftware(object software)
        {
            if (!(software is HmiSoftware)) throw new InvalidOperationException("The selected software is not WinCC Unified HmiSoftware.");
            var owner = GetDevices().SingleOrDefault(device => EnumerateUnifiedDeviceItems(device.DeviceItems)
                .Any(item => software.Equals(item.GetService<SoftwareContainer>()?.Software)))
                ?? throw new InvalidOperationException("Cannot resolve the Unified panel for compilation.");
            var compiler = owner.GetService<ICompilable>()
                ?? throw new NotSupportedException($"Panel '{owner.Name}' has no device compiler.");
            return compiler.Compile();
        }

        private static IEnumerable<DeviceItem> EnumerateUnifiedDeviceItems(DeviceItemComposition items)
        {
            foreach (var item in items)
            {
                yield return item;
                foreach (var child in EnumerateUnifiedDeviceItems(item.DeviceItems)) yield return child;
            }
        }

        #endregion

        #region helper for unit tests

        public static bool IsLocalSessionFile(string sessionPath)
        {
            // Check if the path ends with '.als\d+' using regex
            var regex = new Regex(@"\.als\d+$", RegexOptions.IgnoreCase);
            return regex.IsMatch(sessionPath);
        }

        public static bool IsLocalProjectFile(string projectPath)
        {
            // Check if the path ends with '.ap\d+' using regex
            var regex = new Regex(@"\.ap\d+$", RegexOptions.IgnoreCase);
            return regex.IsMatch(projectPath);
        }

        public void Dispose()
        {
            try
            {
                (_project as Project)?.Close();
            }
            catch (Exception)
            {
                // Console.WriteLine($"Error closing the project: {ex.Message}");
            }

            try
            {
                _portal?.Dispose();
            }
            catch (Exception)
            {
                // Console.WriteLine($"Error closing the portal: {ex.Message}");
            }
        }

        #endregion

        #region portal

        public bool ConnectPortal()
        {
            _logger?.LogInformation("Connecting to TIA Portal...");

            try
            {
                if (_portal != null && !DisconnectPortal()) return false;

                // Connect to a specifically requested process when one is supplied.
                // This keeps test and automation sessions deterministic if several
                // TIA Portal windows are open at the same time.
                var processes = TiaPortal.GetProcesses().ToList();
                var requestedProcessIdText = Environment.GetEnvironmentVariable(PortalProcessIdEnvironmentVariable);
                var processToAttach = processes.FirstOrDefault();

                if (!string.IsNullOrWhiteSpace(requestedProcessIdText))
                {
                    if (!int.TryParse(requestedProcessIdText, out var requestedProcessId) || requestedProcessId <= 0)
                    {
                        _logger?.LogWarning(
                            "Environment variable {Variable} has invalid process id '{ProcessId}'.",
                            PortalProcessIdEnvironmentVariable,
                            requestedProcessIdText);
                        return false;
                    }

                    processToAttach = processes.FirstOrDefault(process => process.Id == requestedProcessId);
                    if (processToAttach == null)
                    {
                        _logger?.LogWarning(
                            "TIA Portal process {ProcessId}, requested through {Variable}, was not found.",
                            requestedProcessId,
                            PortalProcessIdEnvironmentVariable);
                        return false;
                    }
                }

                if (processToAttach != null)
                {
                    _logger?.LogInformation("Attaching to TIA Portal process {ProcessId}.", processToAttach.Id);
                    _portal = processToAttach.Attach();

                    // check for existing local sessions
                    if (_portal.LocalSessions.Any())
                    {
                        _session = _portal.LocalSessions.First();
                        _project = _session.Project;
                    }
                    // checks for existing projects
                    else if (_portal.Projects.Any())
                    {
                        _project = _portal.Projects.First();
                    }

                    return true;
                }

                // start new TIA Portal
                _portal = new TiaPortal(TiaPortalMode.WithUserInterface);

                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public IReadOnlyList<PortalProcessInfo> GetPortalProcesses()
        {
            return TiaPortal.GetProcesses()
                .Select(process => new PortalProcessInfo
                {
                    Id = process.Id,
                    Mode = process.Mode.ToString(),
                    ExecutablePath = process.Path?.FullName ?? string.Empty,
                    ProjectPath = process.ProjectPath?.FullName ?? string.Empty,
                    AttachedSessions = process.AttachedSessions
                        .Select(session => new PortalSessionInfo
                        {
                            ProcessId = session.ProcessId,
                            ProcessPath = session.ProcessPath?.FullName ?? string.Empty,
                            AttachTime = session.AttachTime,
                            AccessLevel = session.AccessLevel.ToString(),
                            TrustAuthority = session.TrustAuthority.ToString()
                        })
                        .ToList()
                })
                .OrderBy(process => process.Id)
                .ToList();
        }

        public bool ConnectPortal(string expectedProjectPath)
        {
            if (string.IsNullOrWhiteSpace(expectedProjectPath))
            {
                throw new ArgumentException("An expected project path is required.", nameof(expectedProjectPath));
            }

            var expected = Path.GetFullPath(expectedProjectPath);
            _logger?.LogInformation("Connecting to the TIA Portal instance for project {ProjectPath}...", expected);

            if (_portal != null && _project != null && SameCanonicalPath(CurrentProjectPath, expected))
            {
                return true;
            }

            var pinned = Environment.GetEnvironmentVariable(PortalProcessIdEnvironmentVariable);
            var matches = TiaPortal.GetProcesses()
                .Where(process => (string.IsNullOrWhiteSpace(pinned) || process.Id.ToString() == pinned) &&
                    process.ProjectPath != null && SameCanonicalPath(process.ProjectPath.FullName, expected))
                .ToList();

            if (matches.Count != 1)
            {
                _logger?.LogWarning("Expected exactly one TIA Portal process for {ProjectPath}, but found {Count}.", expected, matches.Count);
                return false;
            }

            try
            {
                if (_portal != null && !DisconnectPortal()) return false;
                _portal = matches[0].Attach();

                _session = _portal.LocalSessions
                    .FirstOrDefault(session => SameCanonicalPath(GetProjectPath(session.Project), expected));
                _project = _session?.Project;

                if (_project == null)
                {
                    _project = _portal.Projects
                        .FirstOrDefault(project => SameCanonicalPath(GetProjectPath(project), expected));
                }

                if (_project != null && SameCanonicalPath(CurrentProjectPath, expected))
                {
                    return true;
                }

                _portal.Dispose();
                _portal = null;
                _project = null;
                _session = null;
                return false;
            }
            catch
            {
                _portal?.Dispose();
                _portal = null;
                _project = null;
                _session = null;
                throw;
            }
        }

        private static string? GetProjectPath(object? project)
        {
            if (project == null)
            {
                return null;
            }

            var path = project.GetType().GetProperty("Path")?.GetValue(project);
            return path is FileInfo file ? file.FullName : path?.ToString();
        }

        private static bool SameCanonicalPath(string? first, string second)
        {
            return !string.IsNullOrWhiteSpace(first)
                && string.Equals(Path.GetFullPath(first), Path.GetFullPath(second), StringComparison.OrdinalIgnoreCase);
        }

        public bool IsConnected()
        {
            return _portal != null;
        }

        public bool DisconnectPortal()
        {
            _logger?.LogInformation("Disconnecting from TIA Portal...");

            try
            {
                _project = null;
                _session = null;

                _portal?.Dispose();
                _portal = null;

                return true;
            }
            catch (Exception)
            {
                // Handle exception if needed, e.g., log it
            }

            return false;
        }

        #endregion

        #region status

        public State GetState()
        {
            _logger?.LogInformation("Getting TIA Portal state...");
            if (_portal != null)
            {
                // check for existing local sessions
                if (_portal.LocalSessions.Any())
                {
                    _session = _portal.LocalSessions.First();
                    _project = _session.Project;
                }
                // checks for existing projects
                else if (_portal.Projects.Any())
                {
                    _project = _portal.Projects.First();
                }
            }

            return new State
            {
                IsConnected = IsConnected(),
                Project = _project != null ? _project.Name : "-",
                Session = _session != null ? _session.Project.Name : "-"
            };
        }

        #endregion

        #region project

        public PlcProjectCreationResult CreateNewProject(string parentDirectory, string projectName)
        {
            if (_portal == null)
            {
                throw new InvalidOperationException("Connect to TIA Portal before creating a project.");
            }

            if (_project != null || _portal.Projects.Any() || _portal.LocalSessions.Any())
            {
                throw new InvalidOperationException("The selected TIA Portal instance already has an open project or session.");
            }

            if (string.IsNullOrWhiteSpace(parentDirectory))
            {
                throw new ArgumentException("A parent directory is required.", nameof(parentDirectory));
            }

            if (string.IsNullOrWhiteSpace(projectName)
                || projectName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || !string.Equals(projectName, Path.GetFileName(projectName), StringComparison.Ordinal))
            {
                throw new ArgumentException("The project name must be a valid file name without a path or extension.", nameof(projectName));
            }

            var parentPath = Path.GetFullPath(parentDirectory);
            if (!Directory.Exists(parentPath))
            {
                throw new DirectoryNotFoundException($"Project parent directory not found: {parentPath}");
            }

            var targetDirectory = Path.Combine(parentPath, projectName);
            if (Directory.Exists(targetDirectory) || File.Exists(targetDirectory))
            {
                throw new IOException($"Refusing to overwrite existing project target: {targetDirectory}");
            }

            _logger?.LogInformation("Creating new TIA project {ProjectName} under {ParentDirectory}...", projectName, parentPath);
            var project = _portal.Projects.Create(new DirectoryInfo(parentPath), projectName);
            _project = project;
            _session = null;

            return new PlcProjectCreationResult
            {
                ProjectName = project.Name,
                ProjectPath = project.Path.FullName
            };
        }

        public List<ProjectBase> GetProjects()
        {
            _logger?.LogInformation("Getting open projects...");

            if (_portal == null)
            {
                _logger?.LogWarning("No TIA Portal instance available.");

                return [];
            }

            var projects = new List<ProjectBase>();

            if (_portal.Projects != null)
            {
                foreach (var project in _portal.Projects)
                {
                    projects.Add(project);
                }
            }

            return projects;
        }

        public bool OpenProject(string projectPath)
        {
            _logger?.LogInformation($"Opening project: {projectPath}");

            if (IsPortalNull())
            {
                return false;
            }

            if (_project != null || _session != null || !File.Exists(projectPath))
                return false;

            try
            {
                var target = Path.GetFullPath(projectPath);
                var projects = GetProjects();
                if (projects.Any())
                {
                    _project = projects.SingleOrDefault(p => SameCanonicalPath(p.Path.FullName, target));
                    return _project != null;
                }

                _project = _portal!.Projects.OpenWithUpgrade(new FileInfo(target));
                return _project != null;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public object? GetProjectInfo()
        {
            _logger?.LogInformation("Getting project info...");

            if (IsPortalNull())
            {
                return null;
            }

            if (IsProjectNull())
            {
                return null;
            }

            var project = _project!;

            var info = new
            {
                Name = project.Name,
                Path = project.Path.FullName,
                Type = project.GetType().Name,
                IsMultiuserProject = project is MultiuserProject,
                IsLocalSession = _session != null,
                IsLocalProject = _session == null,
                Languages = project.LanguageSettings.Languages.Select(language => language.Culture.Name).ToArray(),
                ActiveLanguages = project.LanguageSettings.ActiveLanguages.Select(language => language.Culture.Name).ToArray(),
                EditingLanguage = project.LanguageSettings.EditingLanguage?.Culture.Name ?? string.Empty,
                ReferenceLanguage = project.LanguageSettings.ReferenceLanguage?.Culture.Name ?? string.Empty
            };

            return info;
        }

        public bool SaveProject()
        {
            _logger?.LogInformation("Saving project...");

            if (IsProjectNull())
            {
                return false;
            }

            (_project as Project)?.Save();

            return true;
        }

        public bool SaveAsProject(string path)
        {
            _logger?.LogInformation($"Saving project as: {path}");

            if (IsProjectNull())
            {
                return false;
            }

            if (!(_project is Project local) || string.IsNullOrWhiteSpace(path)) return false;
            var target = Path.GetFullPath(path);
            if (target.EndsWith(".ap21", StringComparison.OrdinalIgnoreCase))
            {
                var folder = Path.GetDirectoryName(target)!;
                if (!string.Equals(Path.GetFileName(folder), Path.GetFileNameWithoutExtension(target),
                    StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("The .ap21 file name must match its project folder.");
                target = folder;
            }
            var di = new DirectoryInfo(target);
            if (di.Exists || File.Exists(di.FullName))
                throw new IOException($"Refusing to overwrite existing project target: {di.FullName}");
            local.SaveAs(di);
            return SameCanonicalPath(CurrentProjectPath, Path.Combine(di.FullName, di.Name + ".ap21"));
        }

        public bool CloseProject()
        {
            _logger?.LogInformation("Closing project...");

            if (IsProjectNull())
            {
                return false;
            }

            (_project as Project)?.Close();
            _project = null;

            return true;
        }

        #endregion

        #region session

        public List<ProjectBase> GetSessions()
        {
            _logger?.LogInformation("Getting open local sessions...");

            if (IsPortalNull())
            {
                return [];
            }

            var sessions = new List<ProjectBase>();

            if (_portal?.LocalSessions != null)
            {
                foreach (var session in _portal.LocalSessions)
                {
                    sessions.Add(session.Project as ProjectBase);
                }
            }

            return sessions;
        }

        public bool OpenSession(string localSessionPath)
        {
            _logger?.LogInformation($"Opening session: {localSessionPath}");

            if (IsPortalNull())
            {
                return false;
            }

            if (_session != null)
            {
                _project = null;
                _session?.Close();
                _session = null;
            }

            try
            {
                var sessions = GetSessions();
                var projectName = Path.GetFileNameWithoutExtension(localSessionPath);
                var sessionName = Regex.Replace(projectName, @"_(LS|ES)_\d$", string.Empty, RegexOptions.IgnoreCase);

                if (!string.IsNullOrEmpty(sessionName) && sessions.Any(s => s.Name.Equals(sessionName)))
                {
                    // Session is already open  
                    _session = _portal?.LocalSessions.FirstOrDefault(s => s.Project.Name == sessionName);
                    if (_session != null)
                    {
                        // Correctly cast MultiuserProject to Project  
                        _project = _session.Project;
                        return _project != null;
                    }
                }
                else
                {
                    _session = _portal?.LocalSessions.Open(new FileInfo(localSessionPath));
                    if (_session != null)
                    {
                        // Correctly cast MultiuserProject to Project  
                        _project = _session.Project;
                        return _project != null;
                    }
                }
            }
            catch (Exception)
            {
                return false;
            }

            return false;
        }

        public bool SaveSession()
        {
            _logger?.LogInformation("Saving session...");

            if (IsSessionNull())
            {
                return false;
            }

            // Save session
            _session?.Save();

            return true;
        }

        public bool CloseSession()
        {
            _logger?.LogInformation("Closing session...");

            if (IsSessionNull())
            {
                return false;
            }

            _project = null;
            _session?.Close();
            _session = null;

            return true;
        }

        #endregion

        #region devices

        public IReadOnlyList<HardwareCatalogEntryInfo> SearchHardwareCatalog(string query, int maxResults = 25)
        {
            if (_portal == null)
            {
                throw new InvalidOperationException("Connect to TIA Portal before searching the hardware catalog.");
            }

            if (string.IsNullOrWhiteSpace(query))
            {
                throw new ArgumentException("A hardware catalog search query is required.", nameof(query));
            }

            if (maxResults < 1 || maxResults > 200)
            {
                throw new ArgumentOutOfRangeException(nameof(maxResults), "maxResults must be between 1 and 200.");
            }

            _logger?.LogInformation("Searching the TIA hardware catalog for {Query}...", query);
            return _portal.HardwareCatalog.Find(query)
                .Take(maxResults)
                .Select(entry => new HardwareCatalogEntryInfo
                {
                    ArticleNumber = entry.ArticleNumber ?? string.Empty,
                    CatalogPath = entry.CatalogPath ?? string.Empty,
                    Description = entry.Description ?? string.Empty,
                    TypeIdentifier = entry.TypeIdentifier ?? string.Empty,
                    TypeIdentifierNormalized = entry.TypeIdentifierNormalized ?? string.Empty,
                    TypeName = entry.TypeName ?? string.Empty,
                    Version = entry.Version ?? string.Empty
                })
                .ToList();
        }

        public PlcDeviceCreationResult CreatePlcDevice(string typeIdentifier, string deviceName, string plcItemName)
        {
            if (_project == null)
            {
                throw new InvalidOperationException("Open or create a TIA project before creating a PLC device.");
            }

            if (string.IsNullOrWhiteSpace(typeIdentifier))
            {
                throw new ArgumentException("A hardware type identifier is required.", nameof(typeIdentifier));
            }

            if (string.IsNullOrWhiteSpace(deviceName) || string.IsNullOrWhiteSpace(plcItemName))
            {
                throw new ArgumentException("Device and main device-item names are required.");
            }

            if (GetDevices().Any(device => device.Name.Equals(deviceName, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException($"A device named '{deviceName}' already exists.");
            }

            _logger?.LogInformation("Creating catalog device {DeviceName} with type {TypeIdentifier}...", deviceName, typeIdentifier);
            var created = _project.Devices.CreateWithItem(typeIdentifier, plcItemName, deviceName);
            if (created.Name != deviceName || !created.DeviceItems.Any(i => i.Name == plcItemName))
                throw new InvalidOperationException($"Unexpected device or item name after creation of '{created.Name}'. Inspect the project before retrying.");

            return new PlcDeviceCreationResult
            {
                DeviceName = deviceName,
                PlcItemName = plcItemName,
                TypeIdentifier = typeIdentifier
            };
        }

        public string GetProjectTree()
        {
            _logger?.LogInformation("Getting project tree...");

            if (IsProjectNull())
            {
                return string.Empty;
            }

            StringBuilder sb = new();

            sb.AppendLine($"{_project?.Name}");

            var ancestorStates = new List<bool>();
            var sections = new List<Action>();
            
            if (_project?.Devices != null && _project.Devices.Count > 0)
            {
                sections.Add(() => GetProjectTreeDevices(sb, _project.Devices, ancestorStates));
            }
            
            if (_project?.DeviceGroups != null && _project.DeviceGroups.Count > 0)
            {
                sections.Add(() => GetProjectTreeGroups(sb, _project.DeviceGroups, ancestorStates));
            }
            
            if (_project?.UngroupedDevicesGroup != null)
            {
                sections.Add(() => GetProjectTreeUngroupedDeviceGroup(sb, _project.UngroupedDevicesGroup, ancestorStates));
            }
            
            for (int i = 0; i < sections.Count; i++)
            {
                var isLastSection = i == sections.Count - 1;
                if (i == 0)
                {
                    sections[i]();
                }
                else
                {
                    sections[i]();
                }
            }

            return sb.ToString();
        }

        

        public List<Device> GetDevices(string regexName = "")
        {
            _logger?.LogInformation("Getting devices...");

            if (IsProjectNull())
            {
                return [];
            }

            var list = new List<Device>();

            if (_project?.Devices != null)
            {
                foreach (Device device in _project.Devices)
                {
                    list.Add(device);
                }

                foreach (var group in _project.DeviceGroups)
                {
                    GetDevicesRecursive(group, list, regexName);
                }

                if (_project.UngroupedDevicesGroup?.Devices != null)
                {
                    foreach (Device device in _project.UngroupedDevicesGroup.Devices)
                    {
                        if (!list.Contains(device))
                        {
                            list.Add(device);
                        }
                    }
                }
            }

            return list;
        }

        public Device? GetDevice(string devicePath)
        {
            _logger?.LogInformation($"Getting device by path: {devicePath}");

            if (IsProjectNull())
            {
                return null;
            }

            // Retrieve the device by its path
            return GetDeviceByPath(devicePath);
        }

        public bool ShowDeviceInEditor(string devicePath)
        {
            var device = GetDevice(devicePath)
                ?? throw new InvalidOperationException($"Device '{devicePath}' was not found.");
            device.ShowInEditor(View.Device);
            return true;
        }

        public DeviceItem? GetDeviceItem(string deviceItemPath)
        {
            _logger?.LogInformation($"Getting device item by path: {deviceItemPath}");

            if (IsProjectNull())
            {
                return null;
            }

            // Retrieve the device by its path
            return GetDeviceItemByPath(deviceItemPath);

        }

        #endregion

        #region software

        public PlcSoftware? GetPlcSoftware(string softwarePath)
        {
            _logger?.LogInformation($"Getting software by path: {softwarePath}");

            if (IsProjectNull())
            {
                return null;
            }

            var softwareContainer = GetSoftwareContainer(softwarePath);

            if (softwareContainer?.Software is PlcSoftware plcSoftware)
            {
                return plcSoftware;
            }

            return null;
        }

        private static object? TryAttribute(IEngineeringObject obj, string name)
        {
            try { return obj.GetAttribute(name); }
            catch { return null; }
        }

        /// <summary>Read-only: every system constant (hardware identifiers such as
        /// "Station~IODevice" or IO-system constants) in all PLC tag tables.</summary>
        public List<Dictionary<string, object?>> ListPlcSystemConstants(string softwarePath)
        {
            PlcSoftware plcSoftware = GetPlcSoftware(softwarePath)
                ?? throw new InvalidOperationException($"PLC software '{softwarePath}' was not found.");
            var result = new List<Dictionary<string, object?>>();
            void Walk(PlcTagTableSystemGroup? sys, PlcTagTableUserGroupComposition? users, IEnumerable<PlcTagTable> tables)
            {
                foreach (PlcTagTable table in tables)
                {
                    foreach (PlcSystemConstant constant in table.SystemConstants)
                    {
                        result.Add(new Dictionary<string, object?>
                        {
                            ["table"] = table.Name,
                            ["name"] = constant.Name,
                            ["dataType"] = TryAttribute(constant, "DataTypeName")?.ToString(),
                            ["value"] = TryAttribute(constant, "InternalValue")?.ToString() ?? TryAttribute(constant, "Value")?.ToString()
                        });
                    }
                }
                if (users != null)
                {
                    foreach (PlcTagTableUserGroup group in users)
                    {
                        Walk(null, group.Groups, group.TagTables);
                    }
                }
            }
            Walk(plcSoftware.TagTableGroup, plcSoftware.TagTableGroup.Groups, plcSoftware.TagTableGroup.TagTables);
            return result;
        }

        /// <summary>Read-only: the device items of one device (also found among
        /// ungrouped devices and nested groups), with slot position numbers.</summary>
        public List<Dictionary<string, object?>> ListDeviceModules(string deviceName)
        {
            if (_project == null) throw new InvalidOperationException("No project is open.");
            Device? Find(DeviceComposition devices, DeviceUserGroupComposition? groups)
            {
                var hit = devices.FirstOrDefault(d => d.Name.Equals(deviceName, StringComparison.OrdinalIgnoreCase));
                if (hit != null) return hit;
                if (groups != null)
                {
                    foreach (DeviceUserGroup group in groups)
                    {
                        hit = Find(group.Devices, group.Groups);
                        if (hit != null) return hit;
                    }
                }
                return null;
            }
            Device device = Find(_project.Devices, _project.DeviceGroups)
                ?? (_project.UngroupedDevicesGroup != null
                    ? _project.UngroupedDevicesGroup.Devices.FirstOrDefault(d => d.Name.Equals(deviceName, StringComparison.OrdinalIgnoreCase))
                    : null)
                ?? throw new InvalidOperationException($"Device '{deviceName}' was not found.");
            var result = new List<Dictionary<string, object?>>();
            void Walk(DeviceItemComposition items, string parent, int depth)
            {
                foreach (DeviceItem item in items)
                {
                    string path = parent + "/" + item.Name;
                    result.Add(new Dictionary<string, object?>
                    {
                        ["path"] = path,
                        ["name"] = item.Name,
                        ["depth"] = depth,
                        ["positionNumber"] = TryAttribute(item, "PositionNumber"),
                        ["typeIdentifier"] = TryAttribute(item, "TypeIdentifier")?.ToString(),
                        ["orderNumber"] = TryAttribute(item, "OrderNumber")?.ToString(),
                        ["classification"] = TryAttribute(item, "Classification")?.ToString()
                    });
                    try
                    {
                        var ni = item.GetService<NetworkInterface>();
                        if (ni != null)
                        {
                            foreach (IoConnector con in ni.IoConnectors)
                            {
                                result.Add(new Dictionary<string, object?>
                                {
                                    ["path"] = path + "/<IoConnector>",
                                    ["name"] = "IoConnector",
                                    ["depth"] = depth + 1,
                                    ["pnDeviceNumber"] = TryAttribute(con, "PnDeviceNumber"),
                                    ["ioSystem"] = con.ConnectedToIoSystem?.Name
                                });
                            }
                        }
                    }
                    catch { }
                    if (depth < 3) Walk(item.DeviceItems, path, depth + 1);
                }
            }
            Walk(device.DeviceItems, device.Name, 0);
            return result;
        }

        public PlcTagBatchResult UpsertPlcTags(string softwarePath, string tableName, IReadOnlyList<PlcTagSpec> tags)
        {
            if (string.IsNullOrWhiteSpace(tableName)) throw new ArgumentException("A PLC tag table name is required.", nameof(tableName));
            if (tags == null) throw new ArgumentNullException(nameof(tags));
            PlcSoftware plcSoftware = GetPlcSoftware(softwarePath)
                ?? throw new InvalidOperationException($"PLC software '{softwarePath}' was not found.");

            var duplicateNames = tags.GroupBy(tag => tag.Name, StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() > 1).Select(group => group.Key).ToList();
            var duplicateAddresses = tags.GroupBy(tag => tag.LogicalAddress, StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() > 1).Select(group => group.Key).ToList();
            if (duplicateNames.Count > 0) throw new ArgumentException($"Duplicate PLC tag names: {string.Join(", ", duplicateNames)}", nameof(tags));
            if (duplicateAddresses.Count > 0) throw new ArgumentException($"Duplicate PLC tag addresses: {string.Join(", ", duplicateAddresses)}", nameof(tags));
            if (tags.Any(tag => string.IsNullOrWhiteSpace(tag.Name) || string.IsNullOrWhiteSpace(tag.DataType) || string.IsNullOrWhiteSpace(tag.LogicalAddress)))
            {
                throw new ArgumentException("Every PLC tag requires Name, DataType and LogicalAddress.", nameof(tags));
            }

            PlcTagTable? table = plcSoftware.TagTableGroup.TagTables.Find(tableName);
            bool tableCreated = table == null;
            table ??= plcSoftware.TagTableGroup.TagTables.Create(tableName);
            var createdTags = new List<PlcTag>();
            var errors = new List<string>();

            try
            {
                foreach (var spec in tags)
                {
                    PlcTag? tag = table.Tags.Find(spec.Name);
                    if (tag == null)
                    {
                        tag = table.Tags.Create(spec.Name, spec.DataType, spec.LogicalAddress);
                        createdTags.Add(tag);
                    }
                    else
                    {
                        tag.DataTypeName = spec.DataType;
                        tag.LogicalAddress = spec.LogicalAddress;
                    }
                    tag.ExternalAccessible = spec.ExternalAccessible;
                    tag.ExternalVisible = spec.ExternalVisible;
                    tag.ExternalWritable = spec.ExternalWritable;
                }
            }
            catch (Exception ex)
            {
                errors.Add(ex.Message);
                foreach (var createdTag in createdTags.AsEnumerable().Reverse())
                {
                    try { createdTag.Delete(); }
                    catch (Exception rollbackException) { _logger?.LogError(rollbackException, "Could not roll back PLC tag {TagName}", createdTag.Name); }
                }
                if (tableCreated)
                {
                    try { table.Delete(); }
                    catch (Exception rollbackException) { _logger?.LogError(rollbackException, "Could not roll back PLC tag table {TableName}", tableName); }
                }
            }

            var actual = errors.Count == 0
                ? tags.Select(spec =>
                {
                    PlcTag tag = table.Tags.Find(spec.Name);
                    return new PlcTagSpec
                    {
                        Name = tag.Name,
                        DataType = tag.DataTypeName,
                        LogicalAddress = tag.LogicalAddress,
                        ExternalAccessible = tag.ExternalAccessible,
                        ExternalVisible = tag.ExternalVisible,
                        ExternalWritable = tag.ExternalWritable
                    };
                }).ToList()
                : new List<PlcTagSpec>();

            return new PlcTagBatchResult
            {
                SoftwarePath = softwarePath,
                TableName = tableName,
                TableCreated = tableCreated && errors.Count == 0,
                RequestedCount = tags.Count,
                SucceededCount = actual.Count,
                FailedCount = tags.Count - actual.Count,
                Tags = actual,
                Errors = errors
            };
        }

        public IReadOnlyList<PlcDownloadTargetInfo> InspectPlcDownloadTargets(string softwarePath)
        {
            var softwareContainer = GetSoftwareContainer(softwarePath)
                ?? throw new InvalidOperationException($"PLC software '{softwarePath}' was not found.");
            var deviceItem = softwareContainer.Parent as DeviceItem
                ?? throw new InvalidOperationException($"The device item for PLC software '{softwarePath}' was not found.");
            var downloadProvider = deviceItem.GetService<DownloadProvider>()
                ?? throw new InvalidOperationException($"PLC software '{softwarePath}' does not expose a download provider.");

            var targets = new List<PlcDownloadTargetInfo>();
            foreach (var mode in downloadProvider.Configuration.Modes)
            {
                foreach (var pcInterface in mode.PcInterfaces)
                {
                    foreach (var targetInterface in pcInterface.TargetInterfaces)
                    {
                        targets.Add(new PlcDownloadTargetInfo
                        {
                            ModeName = mode.Name,
                            PcInterfaceName = pcInterface.Name,
                            PcInterfaceNumber = pcInterface.Number,
                            TargetInterfaceName = targetInterface.Name,
                            TargetAddresses = targetInterface.Addresses.Select(address => address.Address).ToList()
                        });
                    }
                }
            }

            return targets;
        }

        public PlcMasterSecretResult DisablePlcMasterSecretProtection(string softwarePath)
        {
            var softwareContainer = GetSoftwareContainer(softwarePath)
                ?? throw new InvalidOperationException($"PLC software '{softwarePath}' was not found.");
            var deviceItem = softwareContainer.Parent as DeviceItem
                ?? throw new InvalidOperationException($"The device item for PLC software '{softwarePath}' was not found.");
            var configurator = deviceItem.GetService<PlcMasterSecretConfigurator>()
                ?? throw new InvalidOperationException($"PLC software '{softwarePath}' does not expose a PLC master-secret configurator.");
            var previous = configurator.MasterSecretConfiguration;
            if (previous == MasterSecretConfiguration.WithPassword)
            {
                throw new InvalidOperationException("PLC master-secret protection has a password and cannot be disabled without that password.");
            }
            if (previous == MasterSecretConfiguration.WithoutPassword)
            {
                configurator.Unprotect();
            }

            return new PlcMasterSecretResult
            {
                SoftwarePath = softwarePath,
                PreviousConfiguration = previous.ToString(),
                CurrentConfiguration = configurator.MasterSecretConfiguration.ToString()
            };
        }

        public PlcAccessControlResult ConfigurePlcFullAccessForSimulation(string softwarePath)
        {
            var softwareContainer = GetSoftwareContainer(softwarePath)
                ?? throw new InvalidOperationException($"PLC software '{softwarePath}' was not found.");
            var deviceItem = softwareContainer.Parent as DeviceItem
                ?? throw new InvalidOperationException($"The device item for PLC software '{softwarePath}' was not found.");
            var configurationProvider = deviceItem.GetService<PlcAccessControlConfigurationProvider>()
                ?? throw new InvalidOperationException($"PLC software '{softwarePath}' does not expose an access-control configuration provider.");
            var previousConfiguration = configurationProvider.PlcAccessControlConfiguration;
            var accessLevelProvider = deviceItem.GetService<PlcAccessLevelProvider>();
            var previousAccessLevel = accessLevelProvider?.PlcProtectionAccessLevel.ToString() ?? "Unavailable";
            configurationProvider.PlcAccessControlConfiguration = PlcAccessControlConfiguration.Disabled;
            accessLevelProvider = deviceItem.GetService<PlcAccessLevelProvider>();
            if (accessLevelProvider != null)
            {
                accessLevelProvider.PlcProtectionAccessLevel = PlcProtectionAccessLevel.FullAccess;
            }

            return new PlcAccessControlResult
            {
                SoftwarePath = softwarePath,
                PreviousConfiguration = previousConfiguration.ToString(),
                CurrentConfiguration = configurationProvider.PlcAccessControlConfiguration.ToString(),
                PreviousAccessLevel = previousAccessLevel,
                CurrentAccessLevel = accessLevelProvider?.PlcProtectionAccessLevel.ToString() ?? "Unavailable"
            };
        }

        public PlcDownloadResultInfo DownloadPlcToSimulation(string softwarePath)
        {
            var softwareContainer = GetSoftwareContainer(softwarePath)
                ?? throw new InvalidOperationException($"PLC software '{softwarePath}' was not found.");
            var deviceItem = softwareContainer.Parent as DeviceItem
                ?? throw new InvalidOperationException($"The device item for PLC software '{softwarePath}' was not found.");
            var downloadProvider = deviceItem.GetService<DownloadProvider>()
                ?? throw new InvalidOperationException($"PLC software '{softwarePath}' does not expose a download provider.");

            var simulationInterface = downloadProvider.Configuration.Modes
                .SelectMany(mode => mode.PcInterfaces.Select(pcInterface => new { Mode = mode, PcInterface = pcInterface }))
                .SingleOrDefault(candidate => candidate.PcInterface.Name.Equals("PLCSIM", StringComparison.OrdinalIgnoreCase));
            if (simulationInterface == null)
            {
                throw new InvalidOperationException("The exact PLCSIM download interface is not active. Physical interfaces are intentionally refused.");
            }

            var targetInterface = simulationInterface.PcInterface.TargetInterfaces.SingleOrDefault();
            if (targetInterface == null)
            {
                throw new InvalidOperationException("The PLCSIM interface does not expose exactly one target interface.");
            }

            var actions = new List<string>();
            DownloadConfigurationDelegate preDownload = configuration => ConfigurePlcSimulationDownload(configuration, false, actions);
            DownloadConfigurationDelegate postDownload = configuration => ConfigurePlcSimulationDownload(configuration, true, actions);
            var result = downloadProvider.Download(
                targetInterface,
                preDownload,
                postDownload,
                DownloadOptions.Hardware | DownloadOptions.Software);

            var messages = new List<string>();
            AppendDownloadMessages(result.Messages, messages, string.Empty);
            return new PlcDownloadResultInfo
            {
                SoftwarePath = softwarePath,
                Target = $"{simulationInterface.Mode.Name}/{simulationInterface.PcInterface.Name}/{targetInterface.Name}",
                State = result.State.ToString(),
                ErrorCount = result.ErrorCount,
                WarningCount = result.WarningCount,
                ConfigurationActions = actions,
                Messages = messages
            };
        }

        private static void ConfigurePlcSimulationDownload(DownloadConfiguration configuration, bool postDownload, ICollection<string> actions)
        {
            var phase = postDownload ? "post" : "pre";
            if (configuration is StopModules stopModules) stopModules.CurrentSelection = StopModulesSelections.StopAll;
            else if (configuration is StartModules startModules) startModules.CurrentSelection = StartModulesSelections.StartModule;
            else if (configuration is DataBlockReinitialization reinitialization) reinitialization.CurrentSelection = DataBlockReinitializationSelections.StopPlcAndReinitialize;
            else if (configuration is ConsistentBlocksDownload consistentBlocks) consistentBlocks.CurrentSelection = ConsistentBlocksDownloadSelections.ConsistentDownload;
            else if (configuration is AllBlocksDownload allBlocks) allBlocks.CurrentSelection = AllBlocksDownloadSelections.DownloadAllBlocks;
            else if (configuration is DifferentTargetConfiguration differentTarget) differentTarget.CurrentSelection = DifferentTargetConfigurationSelections.AcceptAll;
            else if (configuration is InitializeMemory initializeMemory) initializeMemory.CurrentSelection = InitializeMemorySelections.AcceptAll;
            else if (configuration is ProtectionLevelChanged protectionLevel) protectionLevel.CurrentSelection = ProtectionLevelChangedSelections.ContinueDownloading;
            else if (configuration is ResetModule resetModule) resetModule.CurrentSelection = ResetModuleSelections.DeleteAll;
            else if (configuration is OverwriteSystemData overwriteSystemData) overwriteSystemData.CurrentSelection = OverwriteSystemDataSelections.Overwrite;
            else if (configuration is OverwriteOnMemoryCard overwriteMemoryCard) overwriteMemoryCard.CurrentSelection = OverwriteOnMemoryCardSelections.Load;
            else if (configuration is ExpandDownload expandDownload) expandDownload.CurrentSelection = ExpandDownloadSelections.Download;
            else if (configuration is SelectiveDeleteDownload selectiveDelete) selectiveDelete.CurrentSelection = SelectiveDeleteDataSelections.DeleteAll;
            else if (configuration is ActiveTestCanBeAborted abortTest) abortTest.CurrentSelection = ActiveTestCanBeAbortedSelections.AcceptAll;
            else if (configuration is ActiveTestCanPreventDownload preventTest) preventTest.CurrentSelection = ActiveTestCanPreventDownloadSelections.AcceptAll;
            else if (configuration is LoadIdentificationData identificationData) identificationData.CurrentSelection = LoadIdentificationDataSelections.LoadData;
            else if (configuration is TargetForSoftware softwareTarget) softwareTarget.CurrentSelection = TargetForSoftwareSelections.CPU;
            else if (configuration is WaitOnReboot waitOnReboot) waitOnReboot.CurrentSelection = WaitOnRebootSelections.Wait;
            else if (configuration is UserManagementDownload userManagement) userManagement.CurrentSelection = UserManagementPreDownloadSelections.KeepOnlineUserManagementData;
            else if (configuration is AlarmTextLibrariesDownload alarmTexts) alarmTexts.CurrentSelection = AlarmTextLibrariesDownloadSelections.ConsistentDownload;
            else if (configuration is DownloadCheckConfiguration checkConfiguration) checkConfiguration.Checked = true;
            else if (configuration is DownloadPasswordConfiguration)
            {
                throw new InvalidOperationException($"PLCSIM download requested an unexpected password configuration: {configuration.GetType().Name}.");
            }
            else if (configuration is DownloadSelectionConfiguration)
            {
                throw new InvalidOperationException($"PLCSIM download requested an unsupported selection: {configuration.GetType().Name}.");
            }

            actions.Add($"{phase}:{configuration.GetType().Name}:{configuration.Message}");
        }

        private static void AppendDownloadMessages(DownloadResultMessageComposition source, ICollection<string> messages, string indent)
        {
            foreach (var message in source)
            {
                messages.Add($"{indent}[{message.State}] {message.Message}");
                AppendDownloadMessages(message.Messages, messages, indent + "  ");
            }
        }

        public CompilerResult? CompileSoftware(string softwarePath, string password = "")
        {
            _logger?.LogInformation($"Compiling software by path: {softwarePath}");

            if (IsProjectNull())
            {
                return null; // "Error, no project";
            }

            var softwareContainer = GetSoftwareContainer(softwarePath);

            if (!string.IsNullOrEmpty(password))
            {
                var deviceItem = softwareContainer?.Parent as DeviceItem;

                var admin = deviceItem?.GetService<SafetyAdministration>();
                if (admin != null)
                {
                    if (!admin.IsLoggedOnToSafetyOfflineProgram)
                    {
                        SecureString secString = new NetworkCredential("", password).SecurePassword;
                        try
                        {
                            admin.LoginToSafetyOfflineProgram(secString);
                        }
                        catch (Exception)
                        {
                            return null; // "Error, login to safety offline program failed";
                        }
                    }
                }
            }

            if (softwareContainer?.Software is HmiSoftware unified)
                return CompileUnifiedSoftware(unified);
            if (softwareContainer?.Software is PlcSoftware plcSoftware)
            {
                try
                {
                    ICompilable compileService = plcSoftware.GetService<ICompilable>();

                    CompilerResult result = compileService.Compile();

                    return result;
                }
                catch (Exception)
                {
                    return null; // "Error, compiling failed";
                }
            }

            return null; // "Error";
        }

        public CompilerResult CompilePlcDevice(string softwarePath)
        {
            var softwareContainer = GetSoftwareContainer(softwarePath)
                ?? throw new InvalidOperationException($"PLC software '{softwarePath}' was not found.");
            var deviceItem = softwareContainer.Parent as DeviceItem
                ?? throw new InvalidOperationException($"The device item for PLC software '{softwarePath}' was not found.");

            IEngineeringObject? current = deviceItem;
            while (current is DeviceItem currentItem)
            {
                current = currentItem.Parent;
            }

            var device = current as Device
                ?? throw new InvalidOperationException($"The hardware device for PLC software '{softwarePath}' was not found.");
            var compileService = device.GetService<ICompilable>()
                ?? throw new InvalidOperationException($"Device '{device.Name}' does not expose a compile service.");
            return compileService.Compile();
        }

        #endregion

        #region blocks/types

        public PlcSourceGenerationResult GeneratePlcBlocksFromScl(string softwarePath, string sourceName, string sourcePath)
        {
            if (string.IsNullOrWhiteSpace(sourceName))
            {
                throw new ArgumentException("An external source name is required.", nameof(sourceName));
            }

            var fullSourcePath = Path.GetFullPath(sourcePath);
            if (!File.Exists(fullSourcePath) || !string.Equals(Path.GetExtension(fullSourcePath), ".scl", StringComparison.OrdinalIgnoreCase))
            {
                throw new FileNotFoundException("A valid .scl source file is required.", fullSourcePath);
            }

            var plcSoftware = GetPlcSoftware(softwarePath)
                ?? throw new InvalidOperationException($"PLC software not found at '{softwarePath}'.");
            var sources = plcSoftware.ExternalSourceGroup.ExternalSources;

            if (sources.Find(sourceName) != null)
            {
                throw new InvalidOperationException($"An external source named '{sourceName}' already exists.");
            }

            _logger?.LogInformation("Importing SCL source {SourceName} from {SourcePath}...", sourceName, fullSourcePath);
            var source = sources.CreateFromFile(sourceName, fullSourcePath);
            var generated = source.GenerateBlocksFromSource(GenerateBlockOption.None);
            var generatedNames = generated
                .Select(item => item.GetAttribute("Name")?.ToString() ?? item.GetType().Name)
                .ToList();

            return new PlcSourceGenerationResult
            {
                SourceName = source.Name,
                SourcePath = fullSourcePath,
                GeneratedObjects = generatedNames
            };
        }

        public bool DeletePlcExternalSource(string softwarePath, string sourceName)
        {
            if (string.IsNullOrWhiteSpace(sourceName))
            {
                throw new ArgumentException("An exact external source name is required.", nameof(sourceName));
            }

            var plcSoftware = GetPlcSoftware(softwarePath)
                ?? throw new InvalidOperationException($"PLC software not found at '{softwarePath}'.");
            var source = plcSoftware.ExternalSourceGroup.ExternalSources.Find(sourceName)
                ?? throw new InvalidOperationException($"PLC external source '{sourceName}' was not found in '{softwarePath}'.");
            source.Delete();
            return true;
        }

        public bool DeletePlcBlock(string softwarePath, string blockPath)
        {
            if (string.IsNullOrWhiteSpace(blockPath))
            {
                throw new ArgumentException("An exact PLC block path is required.", nameof(blockPath));
            }

            var block = GetBlock(softwarePath, blockPath)
                ?? throw new InvalidOperationException($"PLC block '{blockPath}' was not found in '{softwarePath}'.");
            block.Delete();
            return true;
        }

        public bool ShowPlcBlockInEditor(string softwarePath, string blockPath)
        {
            var block = GetBlock(softwarePath, blockPath)
                ?? throw new InvalidOperationException($"PLC block '{blockPath}' was not found in '{softwarePath}'.");
            block.ShowInEditor();
            return true;
        }

        public PlcBlock? GetBlock(string softwarePath, string blockPath)
        {
            _logger?.LogInformation($"Getting block by path: {blockPath}");

            if (IsProjectNull())
            {
                return null;
            }

            var softwareContainer = GetSoftwareContainer(softwarePath);
            if (softwareContainer?.Software is PlcSoftware plcSoftware)
            {
                var blockGroup = plcSoftware?.BlockGroup;

                if (blockGroup != null)
                {
                    var path = blockPath.Contains("/") ? blockPath.Substring(0, blockPath.LastIndexOf("/")) : string.Empty;
                    var regexName = blockPath.Contains("/") ? blockPath.Substring(blockPath.LastIndexOf("/") + 1) : blockPath;

                    PlcBlock? block = null;

                    var group = GetPlcBlockGroupByPath(softwarePath, path);
                    if (group != null)
                    {
                        if (regexName.IndexOfAny(_regexChars) >= 0)
                        {
                            try
                            {
                                var regex = new Regex(regexName, RegexOptions.IgnoreCase);
                                block = group.Blocks.FirstOrDefault(b => regex.IsMatch(b.Name)) as PlcBlock;
                            }
                            catch (Exception)
                            {
                                // Invalid regex, return null
                                return null;
                            }
                        }
                        else
                        {
                            block = group.Blocks.FirstOrDefault(b => b.Name.Equals(regexName, StringComparison.OrdinalIgnoreCase));
                        }

                        return block;
                    }
                }
            }

            return null;
        }

        public PlcType? GetType(string softwarePath, string typePath)
        {
            _logger?.LogInformation($"Getting type by path: {typePath}");

            if (IsProjectNull())
            {
                return null;
            }

            var softwareContainer = GetSoftwareContainer(softwarePath);
            if (softwareContainer?.Software is PlcSoftware plcSoftware)
            {
                var typeGroup = plcSoftware?.TypeGroup;

                if (typeGroup != null)
                {
                    var path = typePath.Contains("/") ? typePath.Substring(0, typePath.LastIndexOf("/")) : string.Empty;
                    var regexName = typePath.Contains("/") ? typePath.Substring(typePath.LastIndexOf("/") + 1) : typePath;

                    PlcType? type = null;

                    var group = GetPlcTypeGroupByPath(softwarePath, path);
                    if (group != null)
                    {
                        if (regexName.IndexOfAny(_regexChars) >= 0)
                        {
                            try
                            {
                                var regex = new Regex(regexName, RegexOptions.IgnoreCase);
                                type = group.Types.FirstOrDefault(t => regex.IsMatch(t.Name)) as PlcType;
                            }
                            catch (Exception)
                            {
                                // Invalid regex, return null
                                return null;
                            }
                        }
                        else
                        {
                            type = group.Types.FirstOrDefault(t => t.Name.Equals(regexName, StringComparison.OrdinalIgnoreCase));
                        }

                        return type;
                    }
                }
            }

            return null;
        }

        public string GetBlockPath(PlcBlock block)
        {
            if (block == null)
            {
                return string.Empty;
            }

            if (block.Parent is PlcBlockGroup parentGroup)
            {
                var groupPath = GetPlcBlockGroupPath(parentGroup);
                return string.IsNullOrEmpty(groupPath) ? block.Name : $"{groupPath}/{block.Name}";
            }

            return block.Name;
        }

        public List<PlcBlock> GetBlocks(string softwarePath, string regexName = "")
        {
            _logger?.LogInformation("Getting blocks...");

            if (IsProjectNull())
            {
                return [];
            }

            var list = new List<PlcBlock>();

            try
            {
                var softwareContainer = GetSoftwareContainer(softwarePath);
                if (softwareContainer?.Software is PlcSoftware plcSoftware)
                {
                    var group = plcSoftware?.BlockGroup;

                    if (group != null)
                    {
                        GetBlocksRecursive(group, list, regexName);
                    }
                }
            }
            catch (Exception)
            {
                // Console.WriteLine($"Error getting blocks: {ex.Message}");
            }

            return list;
        }

        public PlcBlockGroup? GetBlockRootGroup(string softwarePath)
        {
            _logger?.LogInformation("Getting block root group...");

            if (IsProjectNull())
            {
                return null;
            }

            try
            {
                var softwareContainer = GetSoftwareContainer(softwarePath);
                if (softwareContainer?.Software is PlcSoftware plcSoftware)
                {
                    return plcSoftware.BlockGroup;
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error getting block root group");
            }

            return null;
        }

        public List<PlcType> GetTypes(string softwarePath, string regexName = "")
        {
            _logger?.LogInformation("Getting types...");

            if (IsProjectNull())
            {
                return [];
            }

            var list = new List<PlcType>();

            try
            {
                var softwareContainer = GetSoftwareContainer(softwarePath);
                if (softwareContainer?.Software is PlcSoftware plcSoftware)
                {
                    var group = plcSoftware?.TypeGroup;

                    if (group != null)
                    {
                        GetTypesRecursive(group, list, regexName);
                    }
                }
            }
            catch (Exception)
            {
                // Console.WriteLine($"Error getting user defined types: {ex.Message}");
            }

            return list;
        }

        public PlcBlock? ExportBlock(string softwarePath, string blockPath, string exportPath, bool preservePath = false)
        {
            _logger?.LogInformation($"Exporting block by path: {blockPath}");

            try
            {
                if (IsProjectNull())
                {
                    throw new PortalException(PortalErrorCode.InvalidState, "No project is open in TIA Portal");
                }

                var block = GetBlock(softwarePath, blockPath);

                if (block == null)
                {
                    throw new PortalException(PortalErrorCode.NotFound, "Block not found");
                }

                if (preservePath)
                {
                    var groupPath = "";
                    if (block.Parent is PlcBlockGroup parentGroup)
                    {
                        groupPath = GetPlcBlockGroupPath(parentGroup);
                    }

                    exportPath = Path.Combine(exportPath, groupPath.Replace('/', '\\'), $"{block.Name}.xml");
                }
                else
                {
                    exportPath = Path.Combine(exportPath, $"{block.Name}.xml");
                }

                // TIA Portal never exports inconsistent blocks
                if (!block.IsConsistent)
                {
                    throw new PortalException(PortalErrorCode.InvalidState, "Block is inconsistent; TIA Portal does not export inconsistent blocks.");
                }

                if (File.Exists(exportPath))
                {
                    File.Delete(exportPath);
                }

                block.Export(new FileInfo(exportPath), ExportOptions.None);

                return block;
            }
            catch (Exception ex)
            {
                //If the exception is already a PortalException, use it; otherwise, wrap it in a new PortalException
                var pex = ex as PortalException ?? new PortalException(PortalErrorCode.ExportFailed, "Export failed", null, ex);

                pex.Data["softwarePath"] = softwarePath;
                pex.Data["blockPath"] = blockPath;
                pex.Data["exportPath"] = exportPath;

                _logger?.LogError(pex, "ExportBlock failed for {SoftwarePath} {BlockPath} -> {ExportPath}", softwarePath, blockPath, exportPath);
                throw pex;
            }
        }

        public PlcType? ExportType(string softwarePath, string typePath, string exportPath, bool preservePath = false)
        {
            _logger?.LogInformation($"Exporting type by path: {typePath}");

            try
            {
                if (IsProjectNull())
                {
                    throw new PortalException(PortalErrorCode.InvalidState, "No project is open in TIA Portal");
                }

                var type = GetType(softwarePath, typePath);

                if (type == null)
                {
                    throw new PortalException(PortalErrorCode.NotFound, "Type not found");
                }

                // TIA Portal never exports inconsistent types
                if (!type.IsConsistent)
                {
                    throw new PortalException(PortalErrorCode.InvalidState, "Type is inconsistent; TIA Portal does not export inconsistent types.");
                }

                if (preservePath)
                {
                    var groupPath = "";
                    if (type.Parent is PlcTypeGroup parentGroup)
                    {
                        groupPath = GetPlcTypeGroupPath(parentGroup);
                    }

                    exportPath = Path.Combine(exportPath, groupPath.Replace('/', '\\'), $"{type.Name}.xml");
                }
                else
                {
                    exportPath = Path.Combine(exportPath, $"{type.Name}.xml");
                }

                if (File.Exists(exportPath))
                {
                    File.Delete(exportPath);
                }

                type.Export(new FileInfo(exportPath), ExportOptions.None);

                return type;
            }
            catch (Exception ex)
            {
                var pex = ex as PortalException ?? new PortalException(PortalErrorCode.ExportFailed, "Export failed", null, ex);

                if (!pex.Data.Contains("softwarePath")) pex.Data["softwarePath"] = softwarePath;
                if (!pex.Data.Contains("typePath")) pex.Data["typePath"] = typePath;
                if (!pex.Data.Contains("exportPath")) pex.Data["exportPath"] = exportPath;

                _logger?.LogError(pex, "ExportType failed for {SoftwarePath} {TypePath} -> {ExportPath}", softwarePath, typePath, exportPath);
                throw pex;
            }
        }

        public bool ImportBlock(string softwarePath, string groupPath, string importPath)
        {
            _logger?.LogInformation($"Importing block from path: {importPath}");

            if (IsProjectNull())
            {
                return false;
            }

            var softwareContainer = GetSoftwareContainer(softwarePath);
            if (softwareContainer?.Software is PlcSoftware plcSoftware)
            {
                var blockGroup = plcSoftware?.BlockGroup;

                if (blockGroup != null)
                {

                    var group = GetPlcBlockGroupByPath(softwarePath, groupPath);
                    if (group == null)
                    {
                        return false;
                    }

                    try
                    {
                        // Correct the argument type by using FileInfo instead of FileStream  
                        var fileInfo = new FileInfo(importPath);
                        if (fileInfo.Exists)
                        {
                            var list = group.Blocks.Import(fileInfo, ImportOptions.Override);
                            if (list != null && list.Count > 0)
                            {
                                return true;
                            }
                        }

                    }
                    catch (Exception ex)
                    {
                        _logger?.LogError(ex, "Failed to import PLC block from {ImportPath} into {SoftwarePath}/{GroupPath}", importPath, softwarePath, groupPath);
                        throw new InvalidOperationException($"TIA Portal rejected PLC block import '{importPath}': {ex.Message}", ex);
                    }
                }
            }

            return false;
        }

        public bool ImportType(string softwarePath, string groupPath, string importPath)
        {
            _logger?.LogInformation($"Importing type from path: {importPath}");

            var success = false;

            if (IsProjectNull())
            {
                return success;
            }

            var softwareContainer = GetSoftwareContainer(softwarePath);
            if (softwareContainer?.Software is PlcSoftware plcSoftware)
            {
                var typeGroup = plcSoftware?.TypeGroup;

                if (typeGroup != null)
                {
                    var group = GetPlcTypeGroupByPath(softwarePath, groupPath);
                    if (group == null)
                    {
                        return false;
                    }

                    try
                    {
                        // Correct the argument type by using FileInfo instead of FileStream  
                        var fileInfo = new FileInfo(importPath);
                        if (fileInfo.Exists)
                        {
                            var list = group.Types.Import(fileInfo, ImportOptions.Override);
                            if (list != null && list.Count > 0)
                            {
                                return true;
                            }
                        }
                    }
                    catch (Exception)
                    {
                        return false;
                    }
                }
            }

            return success;
        }

        public IEnumerable<PlcBlock>? ExportBlocks(string softwarePath, string exportPath, string regexName = "", bool preservePath = false)
        {
            _logger?.LogInformation("Exporting blocks...");

            if (IsProjectNull())
            {
                return null;
            }

            var exportList = new List<PlcBlock>();
            var failures = new List<string>();
            
            PlcBlock[] list;

            try
            {
                list = GetBlocks(softwarePath, regexName).ToArray();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to retrieve block list for {SoftwarePath}", softwarePath);
                return exportList;
            }

            for (int k = 0; k < list.Count(); k++)
            {
                var block = list[k];

                _logger?.LogDebug($"- Exporting block {k}/{list.Count()} : {block.Name}");

                string path;
                if (preservePath)
                {
                    var groupPath = "";
                    if (block.Parent is PlcBlockGroup parentGroup)
                    {
                        groupPath = GetPlcBlockGroupPath(parentGroup);
                    }
                    path = Path.Combine(exportPath, groupPath.Replace('/', '\\'), $"{block.Name}.xml");
                }
                else
                {
                    path = Path.Combine(exportPath, $"{block.Name}.xml");
                }

                try
                {
                    if (!block.IsConsistent)
                    {
                        _logger?.LogWarning("Skipping inconsistent block {Name}", block.Name);

                        continue;
                    }

                    var dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    if (File.Exists(path))
                    {
                        try { File.Delete(path); }
                        catch (Exception ioEx)
                        {
                            failures.Add($"{block.Name}: cannot delete existing file ({ioEx.Message})");
                            _logger?.LogError(ioEx, "Delete failed for {File}", path);

                            continue;
                        }
                    }

                    try
                    {
                        block.Export(new FileInfo(path), ExportOptions.None);
                    }
                    catch (LicenseNotFoundException licEx)
                    {
                        failures.Add($"{block.Name}: license not found ({licEx.Message})");
                        _logger?.LogError(licEx, "License issue exporting {Block}", block.Name);

                        continue;
                    }
                    catch (EngineeringTargetInvocationException engEx)
                    {
                        failures.Add($"{block.Name}: target invocation failed ({engEx.Message})");
                        _logger?.LogError(engEx, "TargetInvocationException exporting {Block}", block.Name);

                        continue;
                    }
                    catch (Exception ex)
                    {
                        failures.Add($"{block.Name}: export failed ({ex.Message})");
                        _logger?.LogError(ex, "Export failed for {Block}", block.Name);

                        continue;
                    }

                    exportList.Add(block);
                }
                catch (Exception ex)
                {
                    // Catch only truly unexpected wrapper-level errors
                    failures.Add($"{block.Name}: unexpected exception ({ex.Message})");
                    _logger?.LogError(ex, "Unexpected error at block {Block}", block.Name);
                    // continue with next block
                }
            }

            if (failures.Count > 0)
            {
                _logger?.LogWarning($"ExportBlocks completed with {failures.Count} failures out of {list.Count()}. First failure: {failures[0]}");
                // Optionally: _logger?.LogDebug("All failures: {Failures}", string.Join("; ", failures));
            }
            else
            {
                _logger?.LogInformation($"ExportBlocks completed successfully. Exported {exportList.Count} blocks.");
            }

            return exportList;
        }

        public IEnumerable<PlcType>? ExportTypes(string softwarePath, string exportPath, string regexName = "", bool preservePath = false)
        {
            _logger?.LogInformation("Exporting types...");

            if (IsProjectNull())
            {
                return null;
            }

            var exportList = new List<PlcType>();
            var failures = new List<string>();

            PlcType[] list;

            try
            {
                list = GetTypes(softwarePath, regexName).ToArray();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to retrieve type list for {SoftwarePath}", softwarePath);
                return exportList;
            }

            for (int i = 0; i < list.Count(); i++)
            {
                var type = list[i];

                _logger?.LogDebug("- Exporting type {Index}/{Total} : {Name}", i, list.Count(), type.Name);

                string path;
                if (preservePath)
                {
                    var groupPath = "";
                    if (type.Parent is PlcTypeGroup parentGroup)
                    {
                        groupPath = GetPlcTypeGroupPath(parentGroup);
                    }
                    path = Path.Combine(exportPath, groupPath.Replace('/', '\\'), $"{type.Name}.xml");
                }
                else
                {
                    path = Path.Combine(exportPath, $"{type.Name}.xml");
                }

                try
                {
                    if (!type.IsConsistent)
                    {
                        _logger?.LogWarning("Skipping inconsistent type {Name}", type.Name);
                        continue;
                    }

                    var dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    if (File.Exists(path))
                    {
                        try
                        {
                            File.Delete(path);
                        }
                        catch (Exception ioEx)
                        {
                            failures.Add($"{type.Name}: cannot delete existing file ({ioEx.Message})");
                            _logger?.LogError(ioEx, "Delete failed for {File}", path);
                            continue;
                        }
                    }

                    try
                    {
                        type.Export(new FileInfo(path), ExportOptions.None);
                    }
                    catch (Exception ex)
                    {
                        failures.Add($"{type.Name}: export failed ({ex.Message})");
                        _logger?.LogError(ex, "Export failed for type {Type}", type.Name);
                        continue;
                    }

                    exportList.Add(type);
                }
                catch (Exception ex)
                {
                    failures.Add($"{type.Name}: unexpected exception ({ex.Message})");
                    _logger?.LogError(ex, "Unexpected error at type {Type}", type.Name);
                }
            }

            if (failures.Count > 0)
            {
                _logger?.LogWarning($"ExportTypes completed with {failures.Count} failures out of {list.Count()}. First failure: {failures[0]}");
            }
            else
            {
                _logger?.LogInformation($"ExportTypes completed successfully. Exported {exportList.Count} types.");
            }

            return exportList;
        }
        

        public bool ExportAsDocuments(string softwarePath, string blockPath, string exportPath, bool preservePath = false)
        {
            _logger?.LogInformation($"Exporting block as documents by path: {blockPath}");
            var success = false;
            try
            {
                if (IsProjectNull())
                {
                    throw new PortalException(PortalErrorCode.InvalidState, "No project is open in TIA Portal");
                }

                if (Engineering.TiaMajorVersion < TiaPortalVersion.Major)
                {
                    throw new PortalException(PortalErrorCode.InvalidState, "ExportAsDocuments requires TIA Portal V21");
                }

                
                var softwareContainer = GetSoftwareContainer(softwarePath);
                if (softwareContainer?.Software is PlcSoftware plcSoftware)
                {
                    if (plcSoftware != null)
                    {
                        // Export code blocks as documents
                        // https://docs.tia.siemens.cloud/r/en-us/v21/creating-and-managing-blocks/exporting-and-importing-blocks-in-simatic-sd-format-s7-1200-s7-1500/exporting-and-importing-blocks-in-simatic-sd-format-s7-1200-s7-1500

                        var groupPath = blockPath.Contains("/") ? blockPath.Substring(0, blockPath.LastIndexOf("/")) : string.Empty;
                        var blockName = blockPath.Contains("/") ? blockPath.Substring(blockPath.LastIndexOf("/") + 1) : blockPath;

                        var group = GetPlcBlockGroupByPath(softwarePath, groupPath);

                        //group?.Blocks.ForEach(b => Console.WriteLine($"Block: {b.Name}, Type: {b.GetType().Name}"));

                        // join exportPath and groupPath
                        if (!Directory.Exists(exportPath))
                        {
                            Directory.CreateDirectory(exportPath);
                        }

                        if (preservePath && !string.IsNullOrEmpty(groupPath))
                        {
                            exportPath = Path.Combine(exportPath, groupPath);

                            if (!Directory.Exists(exportPath))
                            {
                                Directory.CreateDirectory(exportPath);
                            }
                        }

                        try
                        {
                            // delete files s7dcl/s7res if already exists
                            var blockFiles7dclPath = Path.Combine(exportPath, $"{blockName}.s7dcl");
                            if (File.Exists(blockFiles7dclPath))
                            {
                                File.Delete(blockFiles7dclPath);
                            }
                            var blockFiles7resPath = Path.Combine(exportPath, $"{blockName}.s7res");
                            if (File.Exists(blockFiles7resPath))
                            {
                                File.Delete(blockFiles7resPath);
                            }

                            var result = group?.Blocks.Find(blockName)?.ExportAsDocuments(new DirectoryInfo(exportPath), blockName);

                            if (result != null && result.State == DocumentResultState.Success)
                            {
                                success = true;
                            }
                        }
                        catch (EngineeringNotSupportedException ex)
                        {
                            // The export or import of blocks with mixed programming languages is not possible
                            throw new PortalException(PortalErrorCode.ExportFailed, $"EngineeringNotSupportedException at block '{blockName}'. {ex.Message}", null, ex);
                        }
                        catch (Exception ex)
                        {
                            throw new PortalException(PortalErrorCode.ExportFailed, $"Exception at block '{blockName}'. {ex.Message}", null, ex);
                        }

                    }

                }


            }
            catch (Exception ex)
            {
                var pex = ex as PortalException ?? new PortalException(PortalErrorCode.ExportFailed, "Export failed", null, ex);

                pex.Data["softwarePath"] = softwarePath;
                pex.Data["blockPath"] = blockPath;
                pex.Data["exportPath"] = exportPath;

                _logger?.LogError(pex, "ExportAsDocuments failed for {SoftwarePath} {BlockPath} -> {ExportPath}", softwarePath, blockPath, exportPath);
                throw pex;
            }
            return success;
        }

        // TIA portal crashes when exporting blocks as documents, :-(
        public IEnumerable<PlcBlock>? ExportBlocksAsDocuments(string softwarePath, string exportPath, string regexName = "", bool preservePath = false)
        {
            _logger?.LogInformation("Exporting blocks as documents...");

            if (IsProjectNull())
            {
                return null;
            }

            if (Engineering.TiaMajorVersion < TiaPortalVersion.Major)
            {
                _logger?.LogWarning("ExportBlocksAsDocuments is only supported on TIA Portal V21");
                return null;
            }

            var exportList = new List<PlcBlock>();
            var failures = new List<string>();

            PlcBlock[] list;
            try
            {
                list = GetBlocks(softwarePath, regexName).ToArray();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, $"Failed to retrieve block list for {softwarePath}");
                return exportList;
            }

            for (int i = 0; i < list.Count(); i++)
            {
                var block = list[i];

                _logger?.LogDebug($"- Exporting block as document {i}/{list.Count()} : {block.Name}");

                // Skip inconsistent blocks (TIA generally won’t export them)
                if (!block.IsConsistent)
                {
                    _logger?.LogWarning($"Skipping inconsistent block {block.Name}");
                    continue;
                }

                // Determine base directory (preserve group path if requested)
                string targetDir = exportPath;
                if (preservePath && block.Parent is PlcBlockGroup parentGroup)
                {
                    var groupPath = GetPlcBlockGroupPath(parentGroup);
                    if (!string.IsNullOrWhiteSpace(groupPath))
                    {
                        targetDir = Path.Combine(exportPath, groupPath.Replace('/', '\\'));
                    }
                }

                try
                {
                    if (!Directory.Exists(targetDir))
                    {
                        Directory.CreateDirectory(targetDir);
                    }
                }
                catch (Exception ex)
                {
                    failures.Add($"{block.Name}: cannot create directory '{targetDir}' ({ex.Message})");
                    _logger?.LogError(ex, $"Directory creation failed for {targetDir}");
                    continue;
                }

                var fileDcl = Path.Combine(targetDir, $"{block.Name}.s7dcl");
                var fileRes = Path.Combine(targetDir, $"{block.Name}.s7res");

                // Clean previous artifacts
                foreach (var f in new[] { fileDcl, fileRes })
                {
                    try
                    {
                        if (File.Exists(f))
                        {
                            File.Delete(f);
                        }
                    }
                    catch (Exception ex)
                    {
                        failures.Add($"{block.Name}: cannot delete existing '{Path.GetFileName(f)}' ({ex.Message})");
                        _logger?.LogError(ex, $"Failed deleting existing file {f}");
                        // Continue anyway; export might overwrite.
                    }
                }

                try
                {
                    DocumentExportResult? result = null;
                    try
                    {
                        result = block.ExportAsDocuments(new DirectoryInfo(targetDir), block.Name);
                    }
                    catch (EngineeringNotSupportedException ex)
                    {
                        failures.Add($"{block.Name}: not supported ({ex.Message})");
                        _logger?.LogWarning(ex, $"EngineeringNotSupported exporting {block.Name}");
                        continue;
                    }
                    catch (LicenseNotFoundException ex)
                    {
                        failures.Add($"{block.Name}: license not found ({ex.Message})");
                        _logger?.LogError(ex, $"License issue exporting {block.Name}");
                        continue;
                    }
                    catch (Exception ex)
                    {
                        failures.Add($"{block.Name}: export threw ({ex.Message})");
                        _logger?.LogError(ex, $"ExportAsDocuments failed for {block.Name}");
                        continue;
                    }

                    if (result == null)
                    {
                        failures.Add($"{block.Name}: no result returned");
                        continue;
                    }

                    if (result.State == DocumentResultState.Success)
                    {
                        exportList.Add(block);
                    }
                    else
                    {
                        failures.Add($"{block.Name}: result state {result.State}");
                    }
                }
                catch (Exception ex)
                {
                    failures.Add($"{block.Name}: unexpected exception ({ex.Message})");
                    _logger?.LogError(ex, $"Unexpected wrapper error for {block.Name}");
                }
            }

            if (failures.Count > 0)
            {
                _logger?.LogWarning($"ExportBlocksAsDocuments completed with {failures.Count} failures out of {list.Count()}. First failure: {failures[0]}");
                // Optional verbose list:
                // _logger?.LogDebug("All failures: {Failures}", string.Join("; ", failures));
            }
            else
            {
                _logger?.LogInformation($"ExportBlocksAsDocuments completed successfully. Exported {exportList.Count} blocks.");
            }

            return exportList;
        }

        public bool ImportFromDocuments(string softwarePath, string groupPath, string importPath, string fileNameWithoutExtension, ImportDocumentOptions option)
        {
            _logger?.LogInformation($"Importing block from documents: {fileNameWithoutExtension} in {importPath}");

            if (IsProjectNull())
            {
                return false;
            }

            if (Engineering.TiaMajorVersion < TiaPortalVersion.Major)
            {
                _logger?.LogWarning("ImportFromDocuments is only supported on TIA Portal V21");
                return false;
            }

            try
            {
                var softwareContainer = GetSoftwareContainer(softwarePath);
                if (softwareContainer?.Software is PlcSoftware plcSoftware)
                {
                    var group = GetPlcBlockGroupByPath(softwarePath, groupPath);
                    var dir = new DirectoryInfo(importPath);
                    if (!dir.Exists)
                    {
                        _logger?.LogWarning($"Import directory does not exist: {importPath}");
                        return false;
                    }

                    DocumentImportResult? result = null;
                    try
                    {
                        result = (group != null)
                            ? group.Blocks.ImportFromDocuments(dir, fileNameWithoutExtension, option)
                            : plcSoftware.BlockGroup.Blocks.ImportFromDocuments(dir, fileNameWithoutExtension, option);
                    }
                    catch (EngineeringNotSupportedException ex)
                    {
                        throw new PortalException(PortalErrorCode.ExportFailed, $"EngineeringNotSupportedException at file '{fileNameWithoutExtension}'. {ex.Message}", null, ex);
                    }

                    if (result != null && result.State == DocumentResultState.Success)
                    {
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error importing block from documents");
            }
            return false;
        }

        public IEnumerable<PlcBlock>? ImportBlocksFromDocuments(string softwarePath, string groupPath, string importPath, string regexName, ImportDocumentOptions option, bool preservePath = false)
        {
            _logger?.LogInformation($"Importing blocks from documents in {importPath} with regex '{regexName}'");

            if (IsProjectNull())
            {
                return null;
            }

            if (Engineering.TiaMajorVersion < TiaPortalVersion.Major)
            {
                _logger?.LogWarning("ImportBlocksFromDocuments is only supported on TIA Portal V21");
                return null;
            }

            var imported = new List<PlcBlock>();

            try
            {
                var softwareContainer = GetSoftwareContainer(softwarePath);
                if (softwareContainer?.Software is PlcSoftware plcSoftware)
                {
                    var group = GetPlcBlockGroupByPath(softwarePath, groupPath);
                    var dir = new DirectoryInfo(importPath);
                    if (!dir.Exists)
                    {
                        _logger?.LogWarning($"Import directory does not exist: {importPath}");
                        return imported;
                    }

                    var rx = string.IsNullOrWhiteSpace(regexName)
                        ? null
                        : new Regex(regexName, RegexOptions.Compiled);

                    // Consider .s7dcl as the primary index; .s7res is optional supplemental
                    var files = dir.GetFiles("*.s7dcl", SearchOption.TopDirectoryOnly);
                    foreach (var file in files)
                    {
                        var name = Path.GetFileNameWithoutExtension(file.Name);
                        if (rx != null && !rx.IsMatch(name))
                        {
                            continue;
                        }

                        try
                        {
                            var result = (group != null)
                                ? group.Blocks.ImportFromDocuments(dir, name, option)
                                : plcSoftware.BlockGroup.Blocks.ImportFromDocuments(dir, name, option);

                            if (result != null && result.State == DocumentResultState.Success && result.ImportedPlcBlocks != null)
                            {
                                foreach (var blk in result.ImportedPlcBlocks)
                                {
                                    if (blk != null)
                                    {
                                        imported.Add(blk);
                                    }
                                }
                            }
                        }
                        catch (EngineeringNotSupportedException)
                        {
                            // mixed languages etc.; skip but continue batch
                        }
                        catch (Exception)
                        {
                            // skip problematic item, continue
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error importing blocks from documents");
            }

            return imported;
        }

        #endregion

        #region private helper

        private bool IsPortalNull()
        {
            if (_portal == null)
            {
                _logger?.LogWarning("No TIA portal available.");

                return true;
            }

            return false;
        }

        private bool IsProjectNull()
        {
            if (_project == null)
            {
                _logger?.LogWarning("No TIA project available.");

                return true;
            }

            return false;
        }

        private bool IsSessionNull()
        {
            if (_session == null)
            {
                _logger?.LogWarning("No TIA session available.");

                return true;
            }

            return false;
        }

        #region  GetTree ...

        private string GetTreePrefix(List<bool> ancestorStates, bool isLast)
        {
            var prefix = new StringBuilder();
            
            // Build prefix based on ancestor states
            for (int i = 0; i < ancestorStates.Count; i++)
            {
                prefix.Append(ancestorStates[i] ? "    " : "│   ");
            }
            
            // Add current level connector
            prefix.Append(isLast ? "└── " : "├── ");
            return prefix.ToString();
        }

        private void GetProjectTreeDevices(StringBuilder sb, DeviceComposition devices, List<bool> ancestorStates)
        {
            if (devices.Count == 0) return;
            
            // Check if this is the last main section
            var hasOtherSections = (_project?.DeviceGroups != null && _project.DeviceGroups.Count > 0) ||
                                  (_project?.UngroupedDevicesGroup != null);
            var isLastMainSection = !hasOtherSections;
            
            sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastMainSection)}Devices [Collection]");

            var deviceList = devices.ToList();
            var newAncestorStates = new List<bool>(ancestorStates) { isLastMainSection };
            
            for (int i = 0; i < deviceList.Count; i++)
            {
                var device = deviceList[i];
                var isLastDevice = i == deviceList.Count - 1;
                
                sb.AppendLine($"{GetTreePrefix(newAncestorStates, isLastDevice)}{device.Name} [Device: {device.TypeIdentifier}]");

                if (device.DeviceItems != null && device.DeviceItems.Count > 0)
                {
                    GetProjectTreeDeviceItemsRecursive(sb, device.DeviceItems, new List<bool>(newAncestorStates) { isLastDevice });
                }
            }
        }

        private void GetProjectTreeGroups(StringBuilder sb, DeviceUserGroupComposition groups, List<bool> ancestorStates)
        {
            if (groups.Count == 0) return;
            
            var isLastMainSection = _project?.UngroupedDevicesGroup == null;
            
            sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastMainSection)}Groups [Collection]");

            var groupList = groups.ToList();
            var newAncestorStates = new List<bool>(ancestorStates) { isLastMainSection };
            
            for (int i = 0; i < groupList.Count; i++)
            {
                var group = groupList[i];
                var isLastGroup = i == groupList.Count - 1;
                
                sb.AppendLine($"{GetTreePrefix(newAncestorStates, isLastGroup)}{group.Name} [Group]");

                var groupAncestorStates = new List<bool>(newAncestorStates) { isLastGroup };
                
                if (group.Devices != null && group.Devices.Count > 0)
                {
                    GetProjectTreeGroupDevices(sb, group.Devices, groupAncestorStates, group.Groups != null && group.Groups.Count > 0);
                }
                
                if (group.Groups != null && group.Groups.Count > 0)
                {
                    GetProjectTreeSubGroups(sb, group.Groups, groupAncestorStates);
                }
            }
        }
        
        private void GetProjectTreeGroupDevices(StringBuilder sb, DeviceComposition devices, List<bool> ancestorStates, bool hasSubGroups)
        {
            var deviceList = devices.ToList();
            
            for (int i = 0; i < deviceList.Count; i++)
            {
                var device = deviceList[i];
                var isLastDevice = i == deviceList.Count - 1 && !hasSubGroups;
                
                sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastDevice)}{device.Name} [Device]");
                
                if (device.DeviceItems != null && device.DeviceItems.Count > 0)
                {
                    GetProjectTreeDeviceItemsRecursive(sb, device.DeviceItems, new List<bool>(ancestorStates) { isLastDevice });
                }
            }
        }
        
        private void GetProjectTreeSubGroups(StringBuilder sb, DeviceUserGroupComposition groups, List<bool> ancestorStates)
        {
            var groupList = groups.ToList();
            
            for (int i = 0; i < groupList.Count; i++)
            {
                var group = groupList[i];
                var isLastGroup = i == groupList.Count - 1;
                
                sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastGroup)}{group.Name} [Subgroup]");
                
                var groupAncestorStates = new List<bool>(ancestorStates) { isLastGroup };
                
                if (group.Devices != null && group.Devices.Count > 0)
                {
                    GetProjectTreeGroupDevices(sb, group.Devices, groupAncestorStates, group.Groups != null && group.Groups.Count > 0);
                }
                
                if (group.Groups != null && group.Groups.Count > 0)
                {
                    GetProjectTreeSubGroups(sb, group.Groups, groupAncestorStates);
                }
            }
        }

        private void GetProjectTreeDeviceItemsRecursive(StringBuilder sb, DeviceItemComposition deviceItems, List<bool> ancestorStates)
        {
            var deviceItemsList = deviceItems.ToList();
            
            for (int i = 0; i < deviceItemsList.Count; i++)
            {
                var deviceItem = deviceItemsList[i];
                var isLastDeviceItem = i == deviceItemsList.Count - 1;
                
                sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastDeviceItem)}{deviceItem.Name} [DeviceItem]");
                
                var itemAncestorStates = new List<bool>(ancestorStates) { isLastDeviceItem };
                
                // Get software first
                GetProjectTreeDeviceItemSoftware(sb, deviceItem, itemAncestorStates);
                
                // Then get items
                if (deviceItem.Items != null && deviceItem.Items.Count > 0)
                {
                    GetProjectTreeItems(sb, deviceItem.Items, itemAncestorStates, deviceItem.DeviceItems != null && deviceItem.DeviceItems.Count > 0);
                }
                
                // Finally get sub-device items
                if (deviceItem.DeviceItems != null && deviceItem.DeviceItems.Count > 0)
                {
                    GetProjectTreeDeviceItemsRecursive(sb, deviceItem.DeviceItems, itemAncestorStates);
                }
            }
        }
        
        private void GetProjectTreeItems(StringBuilder sb, DeviceItemAssociation items, List<bool> ancestorStates, bool hasSubDeviceItems)
        {
            var itemsList = items.ToList();
            
            for (int i = 0; i < itemsList.Count; i++)
            {
                var subItem = itemsList[i];
                var isLastItem = i == itemsList.Count - 1 && !hasSubDeviceItems;
                
                sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastItem)}{subItem.Name} [Hardware Component]");
            }
        }


        private void GetProjectTreeDeviceItemSoftware(StringBuilder sb, DeviceItem deviceItem, List<bool> ancestorStates)
        {
            var softwareContainer = deviceItem.GetService<SoftwareContainer>();
            var hasSoftware = false;
            
            //PLC software
            if (softwareContainer?.Software is PlcSoftware plcSoftware)
            {
                var hasOtherItems = (deviceItem.Items != null && deviceItem.Items.Count > 0) ||
                                   (deviceItem.DeviceItems != null && deviceItem.DeviceItems.Count > 0);
                sb.AppendLine($"{GetTreePrefix(ancestorStates, !hasOtherItems)}PlcSoftware: {plcSoftware.Name} [PLC Program]");
                hasSoftware = true;
            }

            //WinCC HMI software
            if (softwareContainer?.Software is HmiTarget hmiTarget)
            {
                var hasOtherItems = (deviceItem.Items != null && deviceItem.Items.Count > 0) ||
                                   (deviceItem.DeviceItems != null && deviceItem.DeviceItems.Count > 0);
                sb.AppendLine($"{GetTreePrefix(ancestorStates, !hasOtherItems && !hasSoftware)}HmiTarget: {hmiTarget.Name} [HMI Program]");
            }

            //Unified HMI software: dlls will only exist on TIA Portal V19 and newer.
            if (Engineering.TiaMajorVersion >= 19)
                TryGetUnifiedSoftware(sb, deviceItem, ancestorStates, softwareContainer, hasSoftware);
        }

        private bool TryGetUnifiedSoftware(StringBuilder sb, DeviceItem deviceItem, List<bool> ancestorStates, SoftwareContainer? softwareContainer, bool hasSoftware)
        {
            if (softwareContainer?.Software is HmiSoftware hmiSoftware)
            {
                var hasOtherItems = (deviceItem.Items != null && deviceItem.Items.Count > 0) ||
                                    (deviceItem.DeviceItems != null && deviceItem.DeviceItems.Count > 0);
                sb.AppendLine($"{GetTreePrefix(ancestorStates, !hasOtherItems && !hasSoftware)}HmiSoftware: {hmiSoftware.Name} [HMI Program]");
                hasSoftware = true;
            }

            return hasSoftware;
        }

        private void GetProjectTreeUngroupedDeviceGroup(StringBuilder sb, DeviceSystemGroup ungroupedDevicesGroup, List<bool> ancestorStates)
        {
            sb.AppendLine($"{GetTreePrefix(ancestorStates, true)}UngroupedDevicesGroup: {ungroupedDevicesGroup.Name} [System Group]");

            if (ungroupedDevicesGroup.Devices != null && ungroupedDevicesGroup.Devices.Count > 0)
            {
                var deviceList = ungroupedDevicesGroup.Devices.ToList();
                var newAncestorStates = new List<bool>(ancestorStates) { true };
                
                for (int i = 0; i < deviceList.Count; i++)
                {
                    var device = deviceList[i];
                    var isLastDevice = i == deviceList.Count - 1;
                    
                    sb.AppendLine($"{GetTreePrefix(newAncestorStates, isLastDevice)}{device.Name} [{device.TypeIdentifier}]");
                }
            }
        }

        #endregion

        #region GetSoftwareTree ...

        public string GetSoftwareTree(string softwarePath)
        {
            _logger?.LogInformation("Getting software tree for path: {SoftwarePath}", softwarePath);

            if (IsProjectNull())
            {
                return string.Empty;
            }

            try
            {
                var softwareContainer = GetSoftwareContainer(softwarePath);
                if (softwareContainer?.Software is PlcSoftware plcSoftware)
                {
                    StringBuilder sb = new();
                    sb.AppendLine($"{plcSoftware.Name} [PLC Software]");
                    
                    var ancestorStates = new List<bool>();
                    var sections = new List<Action>();
                    
                    var hasBlocks = plcSoftware.BlockGroup != null;
                    var hasTypes = plcSoftware.TypeGroup != null;
                    
                    // Add blocks section
                    if (hasBlocks)
                    {
                        var blockGroup = plcSoftware.BlockGroup;
                        if (blockGroup != null)
                        {
                            sections.Add(() => GetSoftwareTreeBlockGroup(sb, blockGroup, ancestorStates, "Program blocks", !hasTypes));
                        }
                    }
                    
                    // Add types section
                    if (hasTypes)
                    {
                        var typeGroup = plcSoftware.TypeGroup;
                        if (typeGroup != null)
                        {
                            sections.Add(() => GetSoftwareTreeTypeGroup(sb, typeGroup, ancestorStates, "PLC data types", true));
                        }
                    }
                    
                    
                    // Execute sections
                    for (int i = 0; i < sections.Count; i++)
                    {
                        sections[i]();
                    }

                    return sb.ToString();
                }
                else
                {
                    return $"No PLC software found at path: {softwarePath}";
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error getting software tree for {SoftwarePath}", softwarePath);
                return $"Error retrieving software tree: {ex.Message}";
            }
        }
        
        private void GetSoftwareTreeBlockGroup(StringBuilder sb, PlcBlockGroup blockGroup, List<bool> ancestorStates, string groupLabel, bool isLastSection)
        {
            sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastSection)}{groupLabel}"); // [Collection]
            var newAncestorStates = new List<bool>(ancestorStates) { isLastSection };
            
            // Get blocks in this group
            var blocks = blockGroup.Blocks.ToList();
            var subGroups = blockGroup.Groups.ToList();
            
            // First, add all blocks
            for (int i = 0; i < blocks.Count; i++)
            {
                var block = blocks[i];
                // Block is last only if it's the last block AND there are no subgroups following
                var isLastBlock = (i == blocks.Count - 1) && (subGroups.Count == 0);

                var blockTypeName = new[] { "ArrayDB", "GlobalDB", "InstanceDB" }.Contains(block.GetType().Name)
                    ? "DB"
                    : block.GetType().Name;

                sb.AppendLine($"{GetTreePrefix(newAncestorStates, isLastBlock)}{block.Name} [{blockTypeName}{block.Number}, {block.ProgrammingLanguage}]");
            }
            
            // Then, add all subgroups recursively
            for (int i = 0; i < subGroups.Count; i++)
            {
                var subGroup = subGroups[i];
                var isLastGroup = i == subGroups.Count - 1;
                
                sb.AppendLine($"{GetTreePrefix(newAncestorStates, isLastGroup)}{subGroup.Name}"); // [Block Group]

                var groupAncestorStates = new List<bool>(newAncestorStates) { isLastGroup };
                GetSoftwareTreeBlockGroupRecursive(sb, subGroup, groupAncestorStates);
            }
        }
        
        private void GetSoftwareTreeBlockGroupRecursive(StringBuilder sb, PlcBlockGroup blockGroup, List<bool> ancestorStates)
        {
            // Get blocks in this group
            var blocks = blockGroup.Blocks.ToList();
            var subGroups = blockGroup.Groups.ToList();
            
            // First, add all blocks
            for (int i = 0; i < blocks.Count; i++)
            {
                var block = blocks[i];
                // Block is last only if it's the last block AND there are no subgroups following
                var isLastBlock = (i == blocks.Count - 1) && (subGroups.Count == 0);

                var blockTypeName = new[] { "ArrayDB", "GlobalDB", "InstanceDB" }.Contains(block.GetType().Name)
                    ? "DB"
                    : block.GetType().Name;

                sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastBlock)}{block.Name} [{blockTypeName}{block.Number}, {block.ProgrammingLanguage}]");
            }
            
            // Then, add all subgroups recursively
            for (int i = 0; i < subGroups.Count; i++)
            {
                var subGroup = subGroups[i];
                var isLastGroup = i == subGroups.Count - 1;
                
                sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastGroup)}{subGroup.Name}"); // [Block Group]

                var groupAncestorStates = new List<bool>(ancestorStates) { isLastGroup };
                GetSoftwareTreeBlockGroupRecursive(sb, subGroup, groupAncestorStates);
            }
        }
        
        private void GetSoftwareTreeTypeGroup(StringBuilder sb, PlcTypeGroup typeGroup, List<bool> ancestorStates, string groupLabel, bool isLastSection)
        {
            
            sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastSection)}{groupLabel}"); // [Collection]
            var newAncestorStates = new List<bool>(ancestorStates) { isLastSection };
            
            // Get types in this group
            var types = typeGroup.Types.ToList();
            var subGroups = typeGroup.Groups.ToList();
            
            // First, add all types
            for (int i = 0; i < types.Count; i++)
            {
                var type = types[i];
                // Type is last only if it's the last type AND there are no subgroups following
                var isLastType = (i == types.Count - 1) && (subGroups.Count == 0);

                var typeTypeName = type.GetType().Name;
                typeTypeName = typeTypeName=="PlcStruct" ? "UDT": typeTypeName;

                sb.AppendLine($"{GetTreePrefix(newAncestorStates, isLastType)}{type.Name} [{typeTypeName}]");
            }
            
            // Then, add all subgroups recursively
            for (int i = 0; i < subGroups.Count; i++)
            {
                var subGroup = subGroups[i];
                var isLastGroup = i == subGroups.Count - 1;
                
                sb.AppendLine($"{GetTreePrefix(newAncestorStates, isLastGroup)}{subGroup.Name}"); // [Type Group]

                var groupAncestorStates = new List<bool>(newAncestorStates) { isLastGroup };
                GetSoftwareTreeTypeGroupRecursive(sb, subGroup, groupAncestorStates);
            }
        }
        
        private void GetSoftwareTreeTypeGroupRecursive(StringBuilder sb, PlcTypeGroup typeGroup, List<bool> ancestorStates)
        {
            // Get types in this group
            var types = typeGroup.Types.ToList();
            var subGroups = typeGroup.Groups.ToList();
            
            // First, add all types
            for (int i = 0; i < types.Count; i++)
            {
                var type = types[i];
                // Type is last only if it's the last type AND there are no subgroups following
                var isLastType = (i == types.Count - 1) && (subGroups.Count == 0);

                var typeTypeName = type.GetType().Name;
                typeTypeName = typeTypeName == "PlcStruct" ? "UDT" : typeTypeName;

                sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastType)}{type.Name} [{typeTypeName}]");
            }
            
            // Then, add all subgroups recursively
            for (int i = 0; i < subGroups.Count; i++)
            {
                var subGroup = subGroups[i];
                var isLastGroup = i == subGroups.Count - 1;
                
                sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastGroup)}{subGroup.Name}"); // [Type Group]

                var groupAncestorStates = new List<bool>(ancestorStates) { isLastGroup };
                GetSoftwareTreeTypeGroupRecursive(sb, subGroup, groupAncestorStates);
            }
        }

        #endregion

        #region GetSoftwareContainer ...

        internal Software? ResolveSoftware(string softwarePath) => GetSoftwareContainer(softwarePath)?.Software;

        private SoftwareContainer? GetSoftwareContainer(string softwarePath)
        {
            if (_project == null)
            {
                return null;
            }

            string[] pathSegments = softwarePath.Split('/');
            int index = 0;

            if (index >= pathSegments.Length)
                return null;

            string segment = pathSegments[index];
            SoftwareContainer? softwareContainer = null;

            // in Devices
            if (_project.Devices != null)
            {
                softwareContainer = GetSoftwareContainerInDevices(_project.Devices, pathSegments, index);
                if (softwareContainer != null)
                {
                    return softwareContainer;
                }
            }

            // in Groups
            if (_project.DeviceGroups != null)
            {
                softwareContainer = GetSoftwareContainerInGroups(_project.DeviceGroups, pathSegments, index);
                if (softwareContainer != null)
                {
                    return softwareContainer;
                }
            }

            return null;
        }

        private SoftwareContainer? GetSoftwareContainerInDevices(DeviceComposition devices, string[] pathSegments, int index)
        {

            if (index >= pathSegments.Length)
                return null;

            string segment = pathSegments[index];
            string nextSegment = index + 1 < pathSegments.Length ? pathSegments[index + 1] : string.Empty;

            if (devices != null)
            {
                SoftwareContainer? softwareContainer = null;
                Device? device = null;
                DeviceItem? deviceItem = null;

                // a pc based plc has a Device.Name = 'PC-System_1' or something like that, which is visible in the TIA-Portal IDE
                // use segment to find device
                device = devices.FirstOrDefault(d => d.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));
                if (device != null)
                {
                    // then use next segment to find device item
                    deviceItem = device.DeviceItems.FirstOrDefault(di => di.Name.Equals(nextSegment, StringComparison.OrdinalIgnoreCase));
                    // but here we use next segment to find device item
                    softwareContainer = GetSoftwareContainerInDeviceItem(deviceItem, pathSegments, index + 1);
                    if (softwareContainer != null)
                    {
                        return softwareContainer;
                    }
                }

                // a hardware plc has a Device.Name = 'S7-1500/ET200MP-Station_1' or something like that, which is not visible in the TIA-Portal IDE
                // ignored segment for Device.Name and use it for DeviceItem.Name
                deviceItem = devices
                    .SelectMany(d => d.DeviceItems)
                    .FirstOrDefault(di => di.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));
                if (deviceItem != null)
                {
                    return GetSoftwareContainerInDeviceItem(deviceItem, pathSegments, index);
                }

            }

            return null;
        }

        private SoftwareContainer? GetSoftwareContainerInGroups(DeviceUserGroupComposition groups, string[] pathSegments, int index)
        {
            if (index >= pathSegments.Length)
                return null;

            string segment = pathSegments[index];
            SoftwareContainer? softwareContainer = null;

            if (groups != null)
            {
                var group = groups.FirstOrDefault(g => g.Name.Equals(segment));
                if (group != null)
                {
                    // when segment matched
                    softwareContainer = GetSoftwareContainerInDevices(group.Devices, pathSegments, index + 1);
                    if (softwareContainer != null)
                    {
                        return softwareContainer;
                    }

                    return GetSoftwareContainerInGroups(group.Groups, pathSegments, index + 1);
                }
            }

            return null;
        }

        private SoftwareContainer? GetSoftwareContainerInDeviceItem(DeviceItem deviceItem, string[] pathSegments, int index)
        {
            if (deviceItem != null)
            {
                if (index < pathSegments.Length - 1)
                {
                    string childName = pathSegments[index + 1];
                    var child = deviceItem.DeviceItems.SingleOrDefault(i => i.Name.Equals(childName, StringComparison.OrdinalIgnoreCase))
                        ?? deviceItem.Items.SingleOrDefault(i => i.Name.Equals(childName, StringComparison.OrdinalIgnoreCase));
                    return child == null ? null : GetSoftwareContainerInDeviceItem(child, pathSegments, index + 1);
                }
                if (index == pathSegments.Length - 1)
                {
                    // get from DeviceItem
                    var softwareContainer = deviceItem.GetService<SoftwareContainer>();
                    if (softwareContainer != null)
                    {
                        return softwareContainer;
                    }
                }
            }

            return null;
        }

        #endregion

        #region Get...ByPath

        private Device? GetDeviceByPath(string devicePath)
        {
            if (_project?.Devices == null || string.IsNullOrWhiteSpace(devicePath))
                return null;

            var pathSegments = devicePath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (pathSegments.Length == 0)
            {
                return null;
            }

            // Try top-level device first
            if (pathSegments.Length == 1)
            {
                return _project.Devices.FirstOrDefault(d => d.Name.Equals(pathSegments[0], StringComparison.OrdinalIgnoreCase));
            }

            // Traverse device groups
            DeviceUserGroupComposition? groups = _project.DeviceGroups;
            DeviceUserGroup? group = groups?.FirstOrDefault(g => g.Name.Equals(pathSegments[0], StringComparison.OrdinalIgnoreCase));

            if (group == null)
            {
                return null;
            }

            for (int i = 1; i < pathSegments.Length; i++)
            {
                // Try to find device in current group
                var device = group.Devices.FirstOrDefault(d => d.Name.Equals(pathSegments[i], StringComparison.OrdinalIgnoreCase));
                if (device != null)
                {
                    return device;
                }

                // Try to find subgroup
                group = group.Groups.FirstOrDefault(g => g.Name.Equals(pathSegments[i], StringComparison.OrdinalIgnoreCase));
                if (group == null)
                {
                    break;
                }
            }

            return null;
        }

        private DeviceItem? GetDeviceItemByPath(string deviceItemPath)
        {
            if (_project == null || _project.Devices == null)
            {
                return null;
            }

            // Split the device path by '/' to get each device name  
            var pathSegments = deviceItemPath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);

            DeviceItem? deviceItem = null;

            // initial devices and groups
            var devices = _project.Devices;
            var groups = _project.DeviceGroups;

            for (int index = 0; index < pathSegments.Length; index++)
            {
                deviceItem = GetDeviceItemFromDevice(pathSegments, devices, index);

                if (deviceItem == null)
                {
                    // search in groups
                    var group = groups?.FirstOrDefault(g => g.Name.Equals(pathSegments[index], StringComparison.OrdinalIgnoreCase));
                    if (group != null)
                    {
                        devices = group.Devices;
                        if (devices != null)
                        {
                            deviceItem = GetDeviceItemFromDevice(pathSegments, devices, index + 1);
                        }

                        if (deviceItem != null)
                        {
                            return deviceItem;
                        }

                        // not found, but on the path
                        groups = group.Groups;
                        devices = group.Devices;
                    }
                }
                else
                {
                    return deviceItem;
                }
            }

            return deviceItem;
        }

        private static DeviceItem? GetDeviceItemFromDevice(string[] pathSegments, DeviceComposition? devices, int index)
        {
            string segment = pathSegments[index];
            string nextSegment = index + 1 < pathSegments.Length ? pathSegments[index + 1] : string.Empty;

            DeviceItem? deviceItem = null;

            // a pc based plc has a Device.Name = 'PC-System_1' or something like that, which is visible in the TIA-Portal IDE
            // use segment to find device
            var device = devices.FirstOrDefault(d => d.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));
            if (device != null)
            {
                // then use next segment to find device item
                deviceItem = device.DeviceItems.FirstOrDefault(di => di.Name.Equals(nextSegment, StringComparison.OrdinalIgnoreCase));

            }

            // a hardware plc has a Device.Name = 'S7-1500/ET200MP-Station_1' or something like that, which is not visible in the TIA-Portal IDE
            if (device == null)
            {
                deviceItem = devices
                .SelectMany(d => d.DeviceItems)
                .FirstOrDefault(di => di.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));
            }

            return deviceItem;
        }

        private PlcBlockGroup? GetPlcBlockGroupByPath(string softwarePath, string groupPath)
        {
            if (_project == null)
            {
                return null;
            }

            var softwareContainer = GetSoftwareContainer(softwarePath);
            if (softwareContainer?.Software is PlcSoftware plcSoftware)
            {
                if (plcSoftware?.BlockGroup == null)
                {
                    return null;
                }


                // Split the path by '/' to get each group name
                var groupNames = groupPath.Split(['/'], StringSplitOptions.RemoveEmptyEntries);

                PlcBlockGroup? currentGroup = plcSoftware.BlockGroup;

                foreach (var groupName in groupNames)
                {
                    currentGroup = currentGroup.Groups.FirstOrDefault(g => g.Name.Equals(groupName, StringComparison.OrdinalIgnoreCase));

                    if (currentGroup == null)
                    {
                        return null;
                    }
                }

                return currentGroup;
            }

            return null;
        }

        private PlcTypeGroup? GetPlcTypeGroupByPath(string softwarePath, string groupPath)
        {
            if (_project == null)
            {
                return null;
            }

            var softwareContainer = GetSoftwareContainer(softwarePath);
            if (softwareContainer?.Software is PlcSoftware plcSoftware)
            {
                if (plcSoftware?.TypeGroup == null)
                {
                    return null;
                }

                var groupNames = groupPath.Split(['/'], StringSplitOptions.RemoveEmptyEntries);

                PlcTypeGroup? currentGroup = plcSoftware.TypeGroup;

                foreach (var groupName in groupNames)
                {
                    currentGroup = currentGroup.Groups.FirstOrDefault(g => g.Name.Equals(groupName, StringComparison.OrdinalIgnoreCase));

                    if (currentGroup == null)
                    {
                        return null;
                    }
                }

                return currentGroup;
            }

            return null;
        }

        private string GetPlcBlockGroupPath(PlcBlockGroup group)
        {
            if (group == null)
            {
                return string.Empty;
            }

            PlcBlockGroup? nullableGroup = group;
            var path = group.Name;

            while (nullableGroup != null && nullableGroup.Parent != null)
            {
                try
                {
                    //group = (PlcBlockGroup) group.Parent;
                    if (group is PlcBlockSystemGroup systemGroup)
                    {
                        // do not get parent for system group
                        break;
                    }

                    nullableGroup = nullableGroup.Parent as PlcBlockGroup;
                }
                catch (Exception)
                {
                    // Handle any exceptions that may occur while accessing the parent
                    break;
                }

                if (nullableGroup != null)
                {
                    path = $"{nullableGroup.Name}/{path}";
                }
            }

            return path;
        }

        private string GetPlcTypeGroupPath(PlcTypeGroup group)
        {
            if (group == null)
            {
                return string.Empty;
            }

            PlcTypeGroup? nullableGroup = group;
            var path = group.Name;

            while (nullableGroup != null && nullableGroup.Parent != null)
            {
                try
                {
                    //group = (PlcTypeGroup) group.Parent;
                    if (group is PlcTypeSystemGroup systemGroup)
                    {
                        // do not get parent for system group
                        break;
                    }

                    nullableGroup = nullableGroup.Parent as PlcTypeGroup;
                }
                catch (Exception)
                {
                    // Handle any exceptions that may occur while accessing the parent
                    break;
                }

                if (nullableGroup != null)
                {
                    path = $"{nullableGroup.Name}/{path}";
                }
            }

            return path;
        }

        #endregion

        #region GetRecursive ...

        private bool GetDevicesRecursive(DeviceUserGroup group, List<Device> list, string regexName = "")
        {
            var anySuccess = false;

            foreach (var composition in group.Devices)
            {
                if (composition is Device device)
                {
                    try
                    {
                        if (!string.IsNullOrEmpty(regexName) && !Regex.IsMatch(device.Name, regexName, RegexOptions.IgnoreCase))
                        {
                            continue; // Skip this device if it doesn't match the pattern
                        }
                    }
                    catch (Exception)
                    {
                        // Invalid regex pattern, skip this device
                        continue;
                    }

                    list.Add(device);

                    anySuccess = true;
                }
            }

            foreach (var subgroup in group.Groups)
            {
                anySuccess = GetDevicesRecursive(subgroup, list, regexName);
            }

            return anySuccess;
        }

        private bool GetBlocksRecursive(PlcBlockGroup group, List<PlcBlock> list, string regexName = "")
        {
            var anySuccess = false;

            foreach (var composition in group.Blocks)
            {
                if (composition is PlcBlock block)
                {
                    try
                    {
                        if (!string.IsNullOrEmpty(regexName) && !Regex.IsMatch(block.Name, regexName, RegexOptions.IgnoreCase))
                        {
                            continue; // Skip this block if it doesn't match the pattern
                        }
                    }
                    catch (Exception)
                    {
                        // Invalid regex pattern, skip this block
                        continue;
                    }

                    list.Add(block);

                    anySuccess = true;
                }
            }

            foreach (var subgroup in group.Groups)
            {
                anySuccess = GetBlocksRecursive(subgroup, list, regexName);
            }

            return anySuccess;
        }

        private bool GetTypesRecursive(PlcTypeGroup group, List<PlcType> list, string regexName = "")
        {
            var anySuccess = false;

            foreach (var composition in group.Types)
            {
                if (composition is PlcType type)
                {
                    try
                    {
                        if (!string.IsNullOrEmpty(regexName) && !Regex.IsMatch(type.Name, regexName, RegexOptions.IgnoreCase))
                        {
                            continue; // Skip this block if it doesn't match the pattern
                        }
                    }
                    catch (Exception)
                    {
                        // Invalid regex pattern, skip this block
                        continue;
                    }

                    list.Add(type);

                    anySuccess = true;
                }

            }

            foreach (PlcTypeGroup subgroup in group.Groups)
            {
                anySuccess = GetTypesRecursive(subgroup, list, regexName);
            }

            return anySuccess;
        }

        #endregion

        #endregion

    }


}
