using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using TiaMcpServer.Models.Unified;
using TiaMcpServer.Siemens.Unified;

namespace TiaMcpServer.ModelContextProtocol
{
    [McpServerToolType]
    public static class UnifiedHmiTools
    {
        private static IUnifiedHmiService Service => McpServer.GetRequiredService<IUnifiedHmiService>();

        [McpServerTool(Name = "ListUnifiedHmiDevices"), Description("Read-only discovery of WinCC Unified HMI devices in the open project.")]
        public static IReadOnlyList<UnifiedDeviceInfo> ListUnifiedHmiDevices() => Execute("list devices", () => Service.ListDevices());

        [McpServerTool(Name = "ListUnifiedScreens"), Description("Read-only listing of screens for a WinCC Unified HMI device.")]
        public static IReadOnlyList<UnifiedScreenInfo> ListUnifiedScreens([Description("Exact Unified HMI device name")] string hmiDeviceName) => Execute("list screens", () => Service.ListScreens(hmiDeviceName));

        [McpServerTool(Name = "InspectUnifiedReferenceScreen"), Description("Inspect a Unified screen without modifying or reimporting it.")]
        public static UnifiedReferenceScreen InspectUnifiedReferenceScreen(string hmiDeviceName, string screenName) => Execute("inspect reference", () => Service.InspectScreen(hmiDeviceName, screenName));

        [McpServerTool(Name = "InspectUnifiedScreenItemCapabilities"), Description("Read-only inspection of composition and item capabilities exposed by a Unified screen.")]
        public static IReadOnlyList<string> InspectUnifiedScreenItemCapabilities(string hmiDeviceName, string screenName) => Execute("inspect screen-item capabilities", () => Service.InspectScreenItemCapabilities(hmiDeviceName, screenName));

        [McpServerTool(Name = "InspectUnifiedItemAttributes"), Description("Read-only dump of every attribute and composition of one Unified screen item, or of the screen itself when itemName is empty.")]
        public static IReadOnlyList<string> InspectUnifiedItemAttributes(string hmiDeviceName, string screenName, string itemName = "") => Execute("inspect item attributes", () => Service.InspectItemAttributes(hmiDeviceName, screenName, itemName));

        [McpServerTool(Name = "ListUnifiedFaceplateTypes"), Description("Read-only listing of existing Unified faceplate types and released versions.")]
        public static IReadOnlyList<UnifiedFaceplateInfo> ListUnifiedFaceplateTypes(string hmiDeviceName) => Execute("list faceplates", () => Service.ListFaceplates(hmiDeviceName));

        [McpServerTool(Name = "ValidateUnifiedScreenPlan"), Description("Validate a strongly typed Unified screen plan without creating, saving, or compiling anything.")]
        public static UnifiedValidationResult ValidateUnifiedScreenPlan(UnifiedScreenPlan plan) => Execute("validate", () => Service.Validate(plan));

        [McpServerTool(Name = "CreateUnifiedScreenFromPlan"), Description("Safely create one new Unified screen in a verified working copy; supports dryRun.")]
        public static UnifiedCreationReport CreateUnifiedScreenFromPlan(UnifiedScreenPlan plan) => Execute("create", () => Service.Create(plan));

        private static T Execute<T>(string stage, Func<T> operation)
        {
            try { return operation(); }
            catch (McpException) { throw; }
            catch (Exception ex) { McpServer.Logger?.LogError(ex, "Unified HMI operation failed at {Stage}", stage); throw new McpException($"Unified HMI {stage} failed: {ex.Message}", ex, McpErrorCode.InternalError); }
        }
    }
}
