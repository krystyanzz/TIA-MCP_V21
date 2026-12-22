using ModelContextProtocol.Server;
using System.ComponentModel;

namespace TiaMcpServer.ModelContextProtocol
{
    [McpServerToolType]
    public static class InsightTools
    {
        [McpServerTool(Name = "FindReferences", ReadOnly = true, OpenWorld = false), Description("Where a PLC block, data type or tag is used (TIA cross references): caller, access and location.")]
        public static object FindReferences(
            [Description("Exact PLC software path, e.g. PLC_1")] string softwarePath,
            [Description("Block path or name, data type name, or PLC tag name")] string objectName,
            [Description("Maximum uses returned, 0 for all")] int limit = 200) =>
            PlcProjectTools.Execute(nameof(FindReferences), () => McpServer.Portal.FindReferences(softwarePath, objectName, limit));

        [McpServerTool(Name = "ListSoftwareUnits", ReadOnly = true, OpenWorld = false), Description("List the software units and safety units of a PLC with their blocks and data types.")]
        public static object ListSoftwareUnits([Description("Exact PLC software path, e.g. PLC_1")] string softwarePath) =>
            PlcProjectTools.Execute(nameof(ListSoftwareUnits), () => McpServer.Portal.ListSoftwareUnits(softwarePath));

        [McpServerTool(Name = "ListLibraryContent", ReadOnly = true, OpenWorld = false), Description("List master copies and types of the project library or of a global library file.")]
        public static object ListLibraryContent([Description("Global library file (.al21); empty = project library")] string libraryPath = "") =>
            PlcProjectTools.Execute(nameof(ListLibraryContent), () => McpServer.Portal.ListLibraryContent(libraryPath));

        [McpServerTool(Name = "CreateFromLibrary", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Create blocks or data types in a PLC from library master copies or code block types. All or nothing. No save.")]
        public static object CreateFromLibrary(
            [Description("Exact PLC software path, e.g. PLC_1")] string softwarePath,
            [Description("Item paths as returned by ListLibraryContent")] string[] items,
            [Description("Block folder that receives the blocks; empty = root")] string groupPath = "",
            [Description("Global library file (.al21); empty = project library")] string libraryPath = "") =>
            PlcProjectTools.Execute(nameof(CreateFromLibrary), () => McpServer.Portal.CreateFromLibrary(softwarePath, groupPath, items, libraryPath));

        [McpServerTool(Name = "SaveToProjectLibrary", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Add PLC blocks to the project library as master copies. No save.")]
        public static object SaveToProjectLibrary(
            [Description("Exact PLC software path, e.g. PLC_1")] string softwarePath,
            [Description("Block paths")] string[] blockPaths) =>
            PlcProjectTools.Execute(nameof(SaveToProjectLibrary), () => McpServer.Portal.SaveToProjectLibrary(softwarePath, blockPaths));
    }
}
