using ModelContextProtocol.Server;
using System.ComponentModel;

namespace TiaMcpServer.ModelContextProtocol
{
    [McpServerToolType]
    public static class FileTools
    {
        [McpServerTool(Name = "ExportPlcTagsToFile", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Write all PLC tags to a CSV file (Table;Name;DataType;Address;Comment), ready to edit in Excel and load again.")]
        public static object ExportPlcTagsToFile(
            [Description("Exact PLC software path, e.g. PLC_1")] string softwarePath,
            [Description("Absolute path ending in .csv; replaced if it exists")] string outputPath) =>
            PlcProjectTools.Execute(nameof(ExportPlcTagsToFile), () => McpServer.Portal.ExportPlcTags(softwarePath, outputPath));

        [McpServerTool(Name = "ImportPlcTagsFromFile", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Create or update PLC tags from a CSV file (Table;Name;DataType;Address;Comment or the Portuguese names). Empty cells keep the current value. All or nothing. Tags missing from the file are not deleted. No save.")]
        public static object ImportPlcTagsFromFile(
            [Description("Exact PLC software path, e.g. PLC_1")] string softwarePath,
            [Description("Absolute .csv path")] string filePath,
            [Description("Table for new tags whose Table cell is empty")] string tableName = "",
            [Description("Only report what would change")] bool previewOnly = false,
            [Description("Maximum changes listed, 0 for all")] int limit = 100) =>
            PlcProjectTools.Execute(nameof(ImportPlcTagsFromFile), () => McpServer.Portal.ImportPlcTags(softwarePath, filePath, tableName, previewOnly, limit));

        [McpServerTool(Name = "ExportPlcSources", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Export a whole PLC into a folder for version control: SCL/STL/DB/UDT as text, other blocks as XML without timestamps, tag tables as CSV. Running it again updates the folder and removes files of deleted objects. Edited files are never lost: they are kept, or copied to .bak before being overwritten. A folder that holds another PLC is refused.")]
        public static object ExportPlcSources(
            [Description("Exact PLC software path, e.g. PLC_1")] string softwarePath,
            [Description("Absolute folder, one per PLC")] string targetDirectory) =>
            PlcProjectTools.Execute(nameof(ExportPlcSources), () => McpServer.Portal.ExportPlcSources(softwarePath, targetDirectory));

        [McpServerTool(Name = "ExportBillOfMaterials", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Write a new XLSX bill of materials of the hardware: quantity per article number and firmware, and every item. Optionally compares with an approved list.")]
        public static object ExportBillOfMaterials(
            [Description("New .xlsx file in an existing folder")] string outputPath,
            [Description("Optional CSV with OrderNumber;Quantity to compare against")] string approvedListPath = "") =>
            PlcProjectTools.Execute(nameof(ExportBillOfMaterials), () => McpServer.Portal.ExportBillOfMaterials(outputPath, approvedListPath));

        [McpServerTool(Name = "ListWatchTables", ReadOnly = true, OpenWorld = false), Description("List the watch tables of a PLC with their entries.")]
        public static object ListWatchTables([Description("Exact PLC software path, e.g. PLC_1")] string softwarePath) =>
            PlcProjectTools.Execute(nameof(ListWatchTables), () => McpServer.Portal.ListWatchTables(softwarePath));

        [McpServerTool(Name = "CreateWatchTable", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Create a watch table for commissioning from tag names, DB members or absolute addresses. Monitor only: no modify or force values. No save.")]
        public static object CreateWatchTable(
            [Description("Exact PLC software path, e.g. PLC_1")] string softwarePath,
            [Description("Watch table name")] string tableName,
            [Description("Tag names, \"DB\".member or %M0.0 addresses")] string[] entries,
            [Description("Replace a table with the same name")] bool overwrite = false) =>
            PlcProjectTools.Execute(nameof(CreateWatchTable), () => McpServer.Portal.CreateWatchTable(softwarePath, tableName, entries, overwrite));

        [McpServerTool(Name = "DeleteWatchTable", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Delete one watch table by exact name. No save.")]
        public static object DeleteWatchTable(
            [Description("Exact PLC software path, e.g. PLC_1")] string softwarePath,
            [Description("Watch table name")] string tableName) =>
            PlcProjectTools.Execute(nameof(DeleteWatchTable), () => McpServer.Portal.DeleteWatchTable(softwarePath, tableName));
    }
}
