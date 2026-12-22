using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using TiaMcpServer.Models.Plc;

namespace TiaMcpServer.ModelContextProtocol
{
    [McpServerToolType]
    public static class PlcProjectTools
    {
        [McpServerTool(Name = "GetProjectDetails", ReadOnly = true, OpenWorld = false), Description("Read the current project path, kind, and project-language settings without mutation.")]
        public static object GetProjectDetails()
        {
            return Execute("read project details", () => McpServer.Portal.ReadCurrentProject());
        }

        [McpServerTool(Name = "SearchHardwareCatalog", ReadOnly = true, OpenWorld = false), Description("Search the installed TIA Portal hardware catalog and return exact type identifiers. Requires an active Portal connection and performs no project mutation.")]
        public static IReadOnlyList<HardwareCatalogEntryInfo> SearchHardwareCatalog(
            [Description("Catalog search text, such as an article number or CPU model")] string query,
            [Description("Maximum number of entries to return")] int maxResults = 25)
        {
            return Execute("search hardware catalog", () => McpServer.Portal.SearchHardwareCatalog(query, maxResults));
        }

        [McpServerTool(Name = "CreateNewProject", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Create a new local TIA Portal project in an empty target folder. Refuses existing target directories and does not save automatically.")]
        public static PlcProjectCreationResult CreateNewProject(
            [Description("Existing parent directory that will contain the new project folder")] string parentDirectory,
            [Description("New project name without path or extension")] string projectName)
        {
            return Execute("create project", () => McpServer.Portal.CreateNewProject(parentDirectory, projectName));
        }

        [McpServerTool(Name = "CreatePlcDevice", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Create one PLC device from an exact type identifier returned by SearchHardwareCatalog. Does not save automatically.")]
        public static PlcDeviceCreationResult CreatePlcDevice(
            [Description("Exact hardware catalog type identifier")] string typeIdentifier,
            [Description("Unique device name in the project")] string deviceName,
            [Description("Unique PLC device-item/software name")] string plcItemName)
        {
            return Execute("create PLC device", () => McpServer.Portal.CreatePlcDevice(typeIdentifier, deviceName, plcItemName));
        }

        [McpServerTool(Name = "CreateDeviceFromCatalog", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Create one catalog device, such as a PLC or Unified panel, from an exact type identifier returned by SearchHardwareCatalog. Does not save automatically.")]
        public static PlcDeviceCreationResult CreateDeviceFromCatalog(
            [Description("Exact hardware catalog type identifier")] string typeIdentifier,
            [Description("Unique device name in the project")] string deviceName,
            [Description("Unique main device-item/software name")] string deviceItemName)
        {
            return Execute("create catalog device", () => McpServer.Portal.CreatePlcDevice(typeIdentifier, deviceName, deviceItemName));
        }

        [McpServerTool(Name = "ShowDeviceInEditor", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Open one exact project device in the visible TIA Portal device editor without changing project data.")]
        public static bool ShowDeviceInEditor(
            [Description("Exact device path or name, e.g. PLC_1 or HMI_1")] string devicePath)
        {
            return Execute("show device in editor", () => McpServer.Portal.ShowDeviceInEditor(devicePath));
        }

        [McpServerTool(Name = "GeneratePlcBlocksFromScl", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Import an external .scl source into a PLC and generate its blocks. Refuses to replace existing blocks, types or sources unless overwrite=true. Blocks with syntax errors are still created and listed in inconsistentObjects; compile to see the errors.")]
        public static PlcSourceGenerationResult GeneratePlcBlocksFromScl(
            [Description("Exact PLC software path, e.g. PLC_1")] string softwarePath,
            [Description("Unique external source name inside the PLC")] string sourceName,
            [Description("Absolute path of the .scl source file")] string sourcePath,
            [Description("Replace blocks, types and the source that already have these names")] bool overwrite = false)
        {
            return Execute("generate PLC blocks from SCL", () => McpServer.Portal.GeneratePlcBlocksFromScl(softwarePath, sourceName, sourcePath, overwrite));
        }

        [McpServerTool(Name = "DeletePlcExternalSource", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Delete one PLC external source by its exact name. Generated blocks are not deleted and the project is not saved automatically.")]
        public static bool DeletePlcExternalSource(
            [Description("Exact PLC software path, e.g. PLC_1")] string softwarePath,
            [Description("Exact external source name inside the PLC software")] string sourceName)
        {
            return Execute("delete PLC external source", () => McpServer.Portal.DeletePlcExternalSource(softwarePath, sourceName));
        }

        [McpServerTool(Name = "DeletePlcBlock", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Delete one PLC block by its exact block path. Does not save automatically.")]
        public static bool DeletePlcBlock(
            [Description("Exact PLC software path, e.g. PLC_1")] string softwarePath,
            [Description("Exact block path inside the PLC software")] string blockPath)
        {
            return Execute("delete PLC block", () => McpServer.Portal.DeletePlcBlock(softwarePath, blockPath));
        }

        [McpServerTool(Name = "ShowPlcBlockInEditor", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Open one exact PLC block in the visible TIA Portal editor without changing project data.")]
        public static bool ShowPlcBlockInEditor(
            [Description("Exact PLC software path, e.g. PLC_1")] string softwarePath,
            [Description("Exact PLC block path, e.g. Main")] string blockPath)
        {
            return Execute("show PLC block in editor", () => McpServer.Portal.ShowPlcBlockInEditor(softwarePath, blockPath));
        }

        [McpServerTool(Name = "ListPlcSystemConstants", ReadOnly = true, OpenWorld = false), Description("Read-only list of every PLC system constant (hardware identifiers such as 'Station~IODevice' and IO-system constants) with data type and value.")]
        public static List<Dictionary<string, object?>> ListPlcSystemConstants(
            [Description("Exact PLC software path, e.g. PLC_1")] string softwarePath)
        {
            return Execute("list PLC system constants", () => McpServer.Portal.ListPlcSystemConstants(softwarePath));
        }

        [McpServerTool(Name = "ListDeviceModules", ReadOnly = true, OpenWorld = false), Description("Read-only list of one device's items (modules) with slot position numbers; also finds ungrouped and grouped devices.")]
        public static List<Dictionary<string, object?>> ListDeviceModules(
            [Description("Exact device name, e.g. 'ET 200SP station_1'")] string deviceName)
        {
            return Execute("list device modules", () => McpServer.Portal.ListDeviceModules(deviceName));
        }

        [McpServerTool(Name = "ReadHardwareNetwork", ReadOnly = true, OpenWorld = false), Description("List exact interface and port paths, subnets, IO systems and physical peers for one station. Use the returned path arrays unchanged for connections.")]
        public static object ReadHardwareNetwork(string deviceName)
        {
            return Execute("read network", () => McpServer.Portal.ReadHardwareNetwork(deviceName));
        }

        [McpServerTool(Name = "AuditProjectIo", ReadOnly = true, OpenWorld = false), Description("Audit registered IO ranges on all station-level address controllers. Keeps each CPU and direction separate. Read only.")]
        public static object AuditProjectIo() =>
            Execute("audit project IO", () => McpServer.Portal.AuditProjectIo());

        [McpServerTool(Name = "ReadUnifiedPolygonPoints", ReadOnly = true, OpenWorld = false), Description("Read native polygon bounds and absolute vertices in stored order, including duplicate points.")]
        public static object ReadUnifiedPolygonPoints(string hmiDeviceName, string screenName, string itemName) =>
            Execute("read polygon points", () => McpServer.Portal.ReadUnifiedPolygonPoints(hmiDeviceName, screenName, itemName));

        [McpServerTool(Name = "ListPlcExternalSources", ReadOnly = true, OpenWorld = false), Description("List external source names in the PLC root source group, including files left after a failed generation.")]
        public static object ListPlcExternalSources(string softwarePath) =>
            Execute("list external sources", () => McpServer.Portal.ListPlcExternalSources(softwarePath));

        [McpServerTool(Name = "AuditPlcIo", ReadOnly = true, OpenWorld = false), Description("Read registered input and output byte ranges for one CPU including distributed IO. Report overlaps within each direction, gaps and unassigned addresses.")]
        public static object AuditPlcIo(
            [Description("Exact path array with station name and CPU name, e.g. [\"S7-1500/ET200MP station_4\", \"PLC_4\"]")] string[] cpuPath)
        {
            return Execute("audit PLC IO", () => McpServer.Portal.AuditPlcIo(cpuPath));
        }

        [McpServerTool(Name = "ReadNetworkSnapshot", ReadOnly = true, OpenWorld = false), Description("Read interfaces and port peers across stations in one call. Defaults to all stations and connected ports only.")]
        public static object ReadNetworkSnapshot(string[]? deviceNames = null, bool includeFreePorts = false)
        {
            return Execute("read network snapshot", () => McpServer.Portal.ReadNetworkSnapshot(deviceNames, includeFreePorts));
        }

        [McpServerTool(Name = "ReadModuleIo", ReadOnly = true, OpenWorld = false), Description("Read one station's module and submodule address ranges. Includes physical output channels for 6ES7526-2BF00-0AB0. Other layouts return raw ranges only.")]
        public static object ReadModuleIo(string deviceName)
        {
            return Execute("read module IO", () => McpServer.Portal.ReadModuleIo(deviceName));
        }

        [McpServerTool(Name = "ReadPlcIoTags", ReadOnly = true, OpenWorld = false), Description("List configured %I and %Q tags and comments in a PLC software path, including nested tag tables.")]
        public static object ReadPlcIoTags(string softwarePath)
        {
            return Execute("read PLC IO tags", () => McpServer.Portal.ReadPlcIoTags(softwarePath));
        }

        [McpServerTool(Name = "PlugHardwareModule", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Plug one exact catalog module into a free rack slot in an authorized local copy. Preserves occupied slots. Does not save.")]
        public static object PlugHardwareModule(string expectedProjectPath,
            [Description("Array of exact names, e.g. station name and Rail_0")] string[] rackPath,
            int slot, string moduleName, string articleNumber, string typeIdentifier)
        {
            return Execute("plug module", () => McpServer.Portal.PlugHardwareModule(
                expectedProjectPath, rackPath, slot, moduleName, articleNumber, typeIdentifier));
        }

        [McpServerTool(Name = "ConnectHardwarePorts", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Connect two free physical ports using exact path arrays from ReadHardwareNetwork. Refuses rewiring. Does not save.")]
        public static object ConnectHardwarePorts(string expectedProjectPath, string[] firstPort, string[] secondPort)
        {
            return Execute("connect ports", () => McpServer.Portal.ConnectHardwarePorts(
                expectedProjectPath, firstPort, secondPort));
        }

        [McpServerTool(Name = "AssignProfinetDevice", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Assign one remote interface to a controller via exact ReadHardwareNetwork paths. Creates missing subnet and IO system. Refuses conflicting assignments. Does not save.")]
        public static object AssignProfinetDevice(string expectedProjectPath, string[] controllerInterface,
            string[] remoteInterface, string subnetName, string ioSystemName,
            [Description("Zero-based position in ReadHardwareNetwork connectors. Required for multi-connector interfaces.")] int? connectorIndex = null,
            [Description("Only confirm the existing assignment. Fail if it would require changes.")] bool verifyOnly = false)
        {
            return Execute("assign PROFINET device", () => McpServer.Portal.AssignProfinetDevice(
                expectedProjectPath, controllerInterface, remoteInterface, subnetName, ioSystemName, connectorIndex, verifyOnly));
        }

        [McpServerTool(Name = "UpsertPlcTags", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Create or update one PLC tag table with exact symbolic names, data types and logical addresses. All tags are applied or none. ExternalAccessible/Visible/Writable are only changed when given. Does not save automatically.")]
        public static PlcTagBatchResult UpsertPlcTags(
            [Description("Exact PLC software path, e.g. PLC_1")] string softwarePath,
            [Description("Exact PLC tag table name")] string tableName,
            [Description("PLC tag names, data types and logical addresses")] List<PlcTagSpec> tags)
        {
            return Execute("upsert PLC tags", () =>
            {
                var result = McpServer.Portal.UpsertPlcTags(softwarePath, tableName, tags);
                return result.FailedCount == 0 ? result
                    : throw new InvalidOperationException("Nothing was changed. " + string.Join(" | ", result.Errors));
            });
        }

        [McpServerTool(Name = "DeletePlcTagTable", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Delete one PLC tag table, with its tags, by exact name. Does not save automatically.")]
        public static bool DeletePlcTagTable(
            [Description("Exact PLC software path, e.g. PLC_1")] string softwarePath,
            [Description("Exact PLC tag table name")] string tableName)
        {
            return Execute("delete PLC tag table", () => McpServer.Portal.DeletePlcTagTable(softwarePath, tableName));
        }

        [McpServerTool(Name = "InspectPlcDownloadTargets", ReadOnly = true, OpenWorld = false), Description("List the online connection modes and target interfaces exposed for one PLC without going online or downloading.")]
        public static IReadOnlyList<PlcDownloadTargetInfo> InspectPlcDownloadTargets(
            [Description("Exact PLC software path, e.g. PLC_1")] string softwarePath)
        {
            return Execute("inspect PLC download targets", () => McpServer.Portal.InspectPlcDownloadTargets(softwarePath));
        }

        [McpServerTool(Name = "DisablePlcMasterSecretProtection", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Disable confidential PLC configuration-data protection only when no master-secret password is currently configured. Does not save automatically.")]
        public static PlcMasterSecretResult DisablePlcMasterSecretProtection(
            [Description("Exact PLC software path, e.g. PLC_1")] string softwarePath)
        {
            return Execute("disable PLC master-secret protection", () => McpServer.Portal.DisablePlcMasterSecretProtection(softwarePath));
        }

        [McpServerTool(Name = "ConfigurePlcFullAccessForSimulation", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Disable PLC runtime access control and select full access without a password on one disposable PLC for PLCSIM. Does not save automatically.")]
        public static PlcAccessControlResult ConfigurePlcFullAccessForSimulation(
            [Description("Exact PLC software path, e.g. PLC_1")] string softwarePath)
        {
            return Execute("configure PLC full access for simulation", () => McpServer.Portal.ConfigurePlcFullAccessForSimulation(softwarePath));
        }

        [McpServerTool(Name = "DownloadPlcToSimulation", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Download complete PLC hardware and software only through an active interface named exactly PLCSIM, handle required callbacks, and start the module after loading. Physical interfaces are refused.")]
        public static PlcDownloadResultInfo DownloadPlcToSimulation(
            [Description("Exact PLC software path, e.g. PLC_1")] string softwarePath)
        {
            return Execute("download PLC to simulation", () => McpServer.Portal.DownloadPlcToSimulation(softwarePath));
        }

        internal static T Execute<T>(string stage, Func<T> operation)
        {
            try { return operation(); }
            catch (McpException) { throw; }
            catch (Exception ex)
            {
                McpServer.Logger?.LogError(ex, "PLC project operation failed at {Stage}", stage);
                throw new McpException($"PLC project {stage} failed: {ex.Message}", ex, McpErrorCode.InternalError);
            }
        }
    }
}
