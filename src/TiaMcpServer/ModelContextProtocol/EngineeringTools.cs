using ModelContextProtocol.Server;
using System.ComponentModel;
using TiaMcpServer.Siemens;
using TiaMcpServer.Siemens.Unified;

namespace TiaMcpServer.ModelContextProtocol
{
    [McpServerToolType]
    public static class EngineeringTools
    {
        private static Portal Portal => McpServer.Portal;

        [McpServerTool(Name = "ReconnectProject", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Reconnect only to the exact open authorized .ap21 on the pinned Portal. No project open, close or save.")]
        public static object ReconnectProject(string expectedProjectPath) => PlcProjectTools.Execute("ReconnectProject", () => Portal.ReconnectProject(expectedProjectPath));

        [McpServerTool(Name = "AuditHardwareNetwork", ReadOnly = true, OpenWorld = false), Description("Read station hardware, duplicate slots, subnet IP conflicts, unassigned IO, isolated stations, port reciprocity and per-CPU IO.")]
        public static object AuditHardwareNetwork() => PlcProjectTools.Execute("AuditHardwareNetwork", () => Portal.HardwareAudit());

        [McpServerTool(Name = "GenerateIoListExcel", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Write a new XLSX file with one sheet per CPU. Known module channels, remote slots, registered ranges and PLC tag comments.")]
        public static object GenerateIoListExcel(string expectedProjectPath, string outputPath) =>
            PlcProjectTools.Execute("GenerateIoListExcel", () => Portal.ExportEngineering(expectedProjectPath, outputPath, true));

        [McpServerTool(Name = "GenerateProjectDocumentation", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Write a new self-contained HTML manual with equipment, addresses, network, blocks and IO sheets.")]
        public static object GenerateProjectDocumentation(string expectedProjectPath, string outputPath) =>
            PlcProjectTools.Execute("GenerateProjectDocumentation", () => Portal.ExportEngineering(expectedProjectPath, outputPath, false));

        [McpServerTool(Name = "AutoAssignIoAddresses", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Preview packing Input or Output for one CPU, local then remote by slot. Supply returned planId in applyPlan only after review. Refuses PLC tags in that direction. Does not rewrite absolute references or save.")]
        public static object AutoAssignIoAddresses(string expectedProjectPath, string[] cpuPath, string direction,
            int startByte = 0, string? applyPlan = null) => PlcProjectTools.Execute("AutoAssignIoAddresses", () => Portal.OrganizeIo(expectedProjectPath, cpuPath, direction, startByte, applyPlan));

        [McpServerTool(Name = "GenerateBooleanFc", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Create a new LAD, FBD or SCL function in one call (apply=false only previews). AND conditions into ResultOk. FBD accepts 2-32 unique Bool inputs and | for OR inside a condition, e.g. Auto|Manual, !Fault. Prefix a name with ! for negation. Does not call the FC or save.")]
        public static object GenerateBooleanFc(string expectedProjectPath, string softwarePath, string blockName,
            string language, string[] conditions, bool apply = true) =>
            PlcProjectTools.Execute("GenerateBooleanFc", () => Portal.BuildBooleanFunction(expectedProjectPath, softwarePath, blockName, language, conditions, apply));

        [McpServerTool(Name = "CreateUnifiedStatusScreen", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Create in one call (apply=false only previews) an 800x480 Unified status screen using up to eight existing Bool tags. Verify native color dynamics. No automatic save.")]
        public static object CreateUnifiedStatusScreen(string expectedProjectPath, string hmiDeviceName, string screenName,
            string[] tagNames, bool apply = true) => PlcProjectTools.Execute("CreateUnifiedStatusScreen", () => Portal.CreateStatusScreen(McpServer.GetRequiredService<IUnifiedShapeService>(),
                expectedProjectPath, hmiDeviceName, screenName, tagNames, apply));

        [McpServerTool(Name = "SetUnifiedStartScreen", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Preview the current and target Unified startup screens. Pass expectedCurrent from preview to apply. Does not save.")]
        public static object SetUnifiedStartScreen(string expectedProjectPath, string hmiDeviceName, string screenName, string? expectedCurrent = null) =>
            PlcProjectTools.Execute("SetUnifiedStartScreen", () => Portal.SetStartScreen(expectedProjectPath, hmiDeviceName, screenName, expectedCurrent));

        [McpServerTool(Name = "AuditUnifiedLayout", ReadOnly = true, OpenWorld = false), Description("Report off-screen bounds, intersecting bounding boxes and unsupported objects. Overlap can be intentional.")]
        public static object AuditUnifiedLayout(string hmiDeviceName, string screenName) => PlcProjectTools.Execute("AuditUnifiedLayout", () => Portal.CheckLayout(hmiDeviceName, screenName));
    }
}
