using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using TiaMcpServer.Models.Professional;
using TiaMcpServer.Siemens.Professional;

namespace TiaMcpServer.ModelContextProtocol
{
    [McpServerToolType]
    public static class ProfessionalHmiTools
    {
        private static IProfessionalHmiService Service => McpServer.GetRequiredService<IProfessionalHmiService>();

        [McpServerTool(Name = "ListSoftwareContainers", ReadOnly = true, OpenWorld = false), Description("Read-only diagnostic listing of software containers, object paths, and runtime types in the open project.")]
        public static IReadOnlyList<SoftwareContainerInfo> ListSoftwareContainers()
        {
            return Execute("list software containers", () => Service.ListSoftwareContainers());
        }

        [McpServerTool(Name = "InspectDeviceTopology", ReadOnly = true, OpenWorld = false), Description("Read-only diagnostic of all device and associated-item paths, type identifiers, and software-container availability for one exact device.")]
        public static IReadOnlyList<DeviceTopologyInfo> InspectDeviceTopology(
            [Description("Exact device name returned by the project tree")] string deviceName)
        {
            return Execute("inspect device topology", () => Service.InspectDeviceTopology(deviceName));
        }

        [McpServerTool(Name = "InspectEngineeringObjectGraph", ReadOnly = true, OpenWorld = false), Description("Read-only self-description diagnostic of compositions and services exposed below one exact device.")]
        public static IReadOnlyList<EngineeringObjectDiagnosticInfo> InspectEngineeringObjectGraph(
            [Description("Exact device name returned by the project tree")] string deviceName)
        {
            return Execute("inspect engineering object graph", () => Service.InspectEngineeringObjectGraph(deviceName));
        }

        [McpServerTool(Name = "ListProfessionalHmiTargets", ReadOnly = true, OpenWorld = false), Description("Read-only discovery of WinCC Runtime Professional HMI targets in the open project.")]
        public static IReadOnlyList<ProfessionalHmiTargetInfo> ListProfessionalHmiTargets()
        {
            return Execute("list targets", () => Service.ListTargets());
        }

        [McpServerTool(Name = "ListProfessionalScreens", ReadOnly = true, OpenWorld = false), Description("Read-only listing of standard screens and screen folders for a WinCC Runtime Professional HMI target.")]
        public static IReadOnlyList<ProfessionalScreenInfo> ListProfessionalScreens(
            [Description("Exact HMI target name, device name, or device item path returned by ListProfessionalHmiTargets")] string hmiTargetName)
        {
            return Execute("list screens", () => Service.ListScreens(hmiTargetName));
        }

        [McpServerTool(Name = "ListProfessionalScreenFolders", ReadOnly = true, OpenWorld = false), Description("Read-only listing of screen folders for a WinCC Runtime Professional HMI target.")]
        public static IReadOnlyList<ProfessionalScreenFolderInfo> ListProfessionalScreenFolders(
            [Description("Exact HMI target name, device name, or device item path returned by ListProfessionalHmiTargets")] string hmiTargetName)
        {
            return Execute("list screen folders", () => Service.ListScreenFolders(hmiTargetName));
        }

        [McpServerTool(Name = "CreateProfessionalScreenFolder", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Create one new root screen folder in a WinCC Runtime Professional HMI target. Duplicate names are rejected and the project is not saved automatically.")]
        public static ProfessionalScreenFolderWriteResult CreateProfessionalScreenFolder(
            [Description("Exact HMI target name, device name, or device item path returned by ListProfessionalHmiTargets")] string hmiTargetName,
            [Description("New root screen folder name; path separators are forbidden")] string folderName)
        {
            return Execute("create screen folder", () => Service.CreateScreenFolder(hmiTargetName, folderName));
        }

        [McpServerTool(Name = "DeleteProfessionalScreenFolder", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Delete one existing empty root screen folder from a WinCC Runtime Professional HMI target. Non-empty folders are rejected and the project is not saved automatically.")]
        public static ProfessionalScreenFolderWriteResult DeleteProfessionalScreenFolder(
            [Description("Exact HMI target name, device name, or device item path returned by ListProfessionalHmiTargets")] string hmiTargetName,
            [Description("Exact existing empty root screen folder name")] string folderName)
        {
            return Execute("delete screen folder", () => Service.DeleteEmptyScreenFolder(hmiTargetName, folderName));
        }

        private static T Execute<T>(string stage, Func<T> operation)
        {
            try
            {
                return operation();
            }
            catch (McpException)
            {
                throw;
            }
            catch (Exception ex)
            {
                McpServer.Logger?.LogError(ex, "WinCC Professional HMI operation failed at {Stage}", stage);
                throw new McpException($"WinCC Professional HMI {stage} failed: {ex.Message}", ex, McpErrorCode.InternalError);
            }
        }
    }
}
