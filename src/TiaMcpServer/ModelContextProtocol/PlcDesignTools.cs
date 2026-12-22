using ModelContextProtocol.Server;
using System.ComponentModel;

namespace TiaMcpServer.ModelContextProtocol
{
    [McpServerToolType]
    public static class PlcDesignTools
    {
        [McpServerTool(Name = "GeneratePlcDataBlocks", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Create the workbook UDTs (Nome,Campo,Tipo) and DBs (Nome,Campo,Tipo,ValorInicial) in one call. previewOnly=true only shows the sources. Never replaces. No save.")]
        public static object GeneratePlcDataBlocks(string expectedProjectPath, string softwarePath, string workbookPath, string? applyPlan = null, bool previewOnly = false) =>
            PlcProjectTools.Execute(nameof(GeneratePlcDataBlocks), () => McpServer.Portal.GenerateStructures(expectedProjectPath, softwarePath, workbookPath, applyPlan, previewOnly));

        [McpServerTool(Name = "GenerateValveControl", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Create an isolated non-safety two-direction laboratory FB in one call. Caller supplies elapsed CycleMs. previewOnly=true only shows the source. No OB calls, wiring or save.")]
        public static object GenerateValveControl(string expectedProjectPath, string softwarePath, string blockName, int openMs, int closeMs, string? applyPlan = null, bool previewOnly = false) =>
            PlcProjectTools.Execute(nameof(GenerateValveControl), () => McpServer.Portal.GenerateValve(expectedProjectPath, softwarePath, blockName, openMs, closeMs, applyPlan, previewOnly));

        [McpServerTool(Name = "AuditCrossReferences", ReadOnly = true, OpenWorld = false), Description("Read native V21 PLC cross references. Review unused candidates, uncalled FC/FB, orphan variables and multiple writers. No edits.")]
        public static object AuditCrossReferences(string expectedProjectPath, string softwarePath) =>
            PlcProjectTools.Execute(nameof(AuditCrossReferences), () => McpServer.Portal.AuditReferences(expectedProjectPath, softwarePath));
    }
}
