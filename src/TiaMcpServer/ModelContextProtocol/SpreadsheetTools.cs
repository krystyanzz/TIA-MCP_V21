using ModelContextProtocol.Server;
using System.ComponentModel;
using TiaMcpServer.Siemens.Unified;

namespace TiaMcpServer.ModelContextProtocol
{
    [McpServerToolType]
    public static class SpreadsheetTools
    {
        private static object Run(string section, string expected, string plc, string panel, string file, string? token, bool inspectOnly = false, string? storageDevice = null) =>
            PlcProjectTools.Execute(section, () => McpServer.Portal.RunBook(McpServer.GetRequiredService<IUnifiedShapeService>(),
                expected, plc, panel, file, section, token, inspectOnly, storageDevice));

        [McpServerTool(Name = "ImportEngineeringSpreadsheet", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Validate all workbook sheets. Use inspectOnly to read back all named items. Apply only new PLC memory tags and HMI tags. DB and UDT tabs are unsupported. Preview by default. Supply reviewed planId in applyPlan to apply. No save.")]
        public static object ImportEngineeringSpreadsheet(string expectedProjectPath, string softwarePath,
            string hmiDeviceName, string workbookPath, string? applyPlan = null, bool inspectOnly = false) =>
            Run("Tags", expectedProjectPath, softwarePath, hmiDeviceName, workbookPath, applyPlan, inspectOnly);

        [McpServerTool(Name = "GenerateAnalogScaling", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Generate isolated SCL scaling FCs from Escalas. Preview by default. Supply reviewed planId in applyPlan to apply. No save.")]
        public static object GenerateAnalogScaling(string expectedProjectPath, string softwarePath,
            string hmiDeviceName, string workbookPath, string? applyPlan = null) =>
            Run("Escalas", expectedProjectPath, softwarePath, hmiDeviceName, workbookPath, applyPlan);

        [McpServerTool(Name = "CreateUnifiedAlarms", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Create discrete and analog HMI alarms from Alarmes. Preview by default. Supply reviewed planId in applyPlan to apply. No save.")]
        public static object CreateUnifiedAlarms(string expectedProjectPath, string softwarePath,
            string hmiDeviceName, string workbookPath, string? applyPlan = null) =>
            Run("Alarmes", expectedProjectPath, softwarePath, hmiDeviceName, workbookPath, applyPlan);

        [McpServerTool(Name = "GenerateUnifiedTrends", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Create cyclic logging and native trend screens from Tendencias. Optional storageDevice also permits changing only the medium of a matching log. Preview by default. Supply reviewed planId in applyPlan to apply. No save.")]
        public static object GenerateUnifiedTrends(string expectedProjectPath, string softwarePath,
            string hmiDeviceName, string workbookPath, string? applyPlan = null, string? storageDevice = null) =>
            Run("Tendencias", expectedProjectPath, softwarePath, hmiDeviceName, workbookPath, applyPlan, false, storageDevice);

        [McpServerTool(Name = "GenerateMotorControl", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Create direct starter motor or pump laboratory FBs. No OB calls or hardware outputs. Preview by default. Supply reviewed planId in applyPlan to apply. No save.")]
        public static object GenerateMotorControl(string expectedProjectPath, string softwarePath,
            string hmiDeviceName, string workbookPath, string? applyPlan = null) =>
            Run("Equipamentos", expectedProjectPath, softwarePath, hmiDeviceName, workbookPath, applyPlan);

        [McpServerTool(Name = "GenerateCauseAndEffect", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Generate truth tables and isolated SCL FCs for active-high OR matrices. Not for safety programs. Preview by default. Supply reviewed planId in applyPlan to apply. No save.")]
        public static object GenerateCauseAndEffect(string expectedProjectPath, string softwarePath,
            string hmiDeviceName, string workbookPath, string? applyPlan = null) =>
            Run("Matriz", expectedProjectPath, softwarePath, hmiDeviceName, workbookPath, applyPlan);
    }
}
