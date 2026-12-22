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
    public static class UnifiedShapeTools
    {
        private static IUnifiedShapeService Service => McpServer.GetRequiredService<IUnifiedShapeService>();

        [McpServerTool(Name = "CreateUnifiedShapes", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Create native vector shapes (Line, Rectangle, Ellipse, Circle, Polyline, Polygon, Text) directly on a WinCC Unified screen via ScreenItems.Create<T>. Creates the screen if it does not exist when createScreenIfMissing is true. Does not save or compile the project.")]
        public static UnifiedShapeBatchResult CreateUnifiedShapes(
            [Description("Exact Unified HMI device name, e.g. HMI_RT_1")] string hmiDeviceName,
            [Description("Exact screen name, e.g. Screen_1")] string screenName,
            [Description("List of shape specifications to create in order")] List<UnifiedShapeSpec> shapes,
            [Description("Create the screen if it does not already exist")] bool createScreenIfMissing = true,
            [Description("Optional screen width to set (pixels)")] uint? screenWidth = null,
            [Description("Optional screen height to set (pixels)")] uint? screenHeight = null,
            [Description("Optional screen background color as hex, e.g. #C0C0C0")] string? screenBackColor = null)
        {
            return Execute("create shapes", () => McpServer.Portal.InTransaction("Create Unified shapes",
                () => Service.CreateShapes(hmiDeviceName, screenName, shapes, createScreenIfMissing, screenWidth, screenHeight, screenBackColor)));
        }

        [McpServerTool(Name = "CreateUnifiedShapesFromFile", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Create many native shapes on one screen from a UTF-8 JSON file holding the same array that CreateUnifiedShapes accepts. Use for large screens.")]
        public static UnifiedShapeBatchResult CreateUnifiedShapesFromFile(
            [Description("Exact Unified HMI device name")] string hmiDeviceName,
            [Description("Exact screen name")] string screenName,
            [Description("Absolute path of the JSON file")] string filePath,
            [Description("Create the screen if it does not already exist")] bool createScreenIfMissing = true,
            [Description("Optional screen width to set (pixels)")] uint? screenWidth = null,
            [Description("Optional screen height to set (pixels)")] uint? screenHeight = null,
            [Description("Optional screen background color as hex")] string? screenBackColor = null)
        {
            return Execute("create shapes from file", () => CreateUnifiedShapes(hmiDeviceName, screenName,
                UnifiedFiles.Shapes(UnifiedFiles.Read(filePath)), createScreenIfMissing, screenWidth, screenHeight, screenBackColor));
        }

        [McpServerTool(Name = "CreateUnifiedProtectedFillPolygons", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Create borderless native fill polygons followed by protective duplicate polylines so existing drawing lines remain visible. No original object is deleted, replaced, or reordered. Optionally removes the borders from all polygons while leaving every original polyline untouched. The exact current object count is required as a mutation guard. Does not save or compile the project.")]
        public static UnifiedShapeBatchResult CreateUnifiedProtectedFillPolygons(
            [Description("Exact Unified HMI device name")] string hmiDeviceName,
            [Description("Exact existing screen name")] string screenName,
            [Description("Fail without mutation unless the screen has exactly this many objects")] int expectedScreenObjectCount,
            [Description("Borderless Polygon specifications to add")] List<UnifiedShapeSpec> polygons,
            [Description("Polyline copies to add after the fills so every potentially overlapped original line remains visible")] List<UnifiedShapeSpec> lineOverlays,
            [Description("Set BorderWidth to zero on all existing and new polygons while preserving every polyline")] bool makeAllPolygonsBorderless = true)
        {
            return Execute(
                "create protected fill polygons",
                () => Service.CreateProtectedFillPolygons(
                    hmiDeviceName,
                    screenName,
                    expectedScreenObjectCount,
                    polygons,
                    lineOverlays,
                    makeAllPolygonsBorderless));
        }

        [McpServerTool(Name = "RepairUnifiedPolygonGeometry", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Set the exact vertices of existing Unified polygons without creating, deleting, renaming, or reordering any screen item. The exact current object count is required as a mutation guard. Every polygon is verified immediately and the operation rolls back on failure. Does not save or compile the project.")]
        public static UnifiedShapeBatchResult RepairUnifiedPolygonGeometry(
            [Description("Exact Unified HMI device name")] string hmiDeviceName,
            [Description("Exact existing screen name")] string screenName,
            [Description("Fail without mutation unless the screen has exactly this many objects")] int expectedScreenObjectCount,
            [Description("Existing Polygon names with their required absolute vertices")] List<UnifiedShapeSpec> polygons)
        {
            return Execute(
                "repair polygon geometry",
                () => Service.RepairPolygonGeometry(
                    hmiDeviceName,
                    screenName,
                    expectedScreenObjectCount,
                    polygons));
        }

        [McpServerTool(Name = "CloneUnifiedNativeScreenWithGradient", ReadOnly = false, Destructive = false, OpenWorld = false), Description("Clone one static native Unified screen containing Polygon, Polyline and Circle objects, verify every copied object, and change only the new screen background to a native gradient. The source screen is never modified and the project is not saved automatically.")]
        public static UnifiedScreenCloneResult CloneUnifiedNativeScreenWithGradient(
            [Description("Exact Unified HMI device name")] string hmiDeviceName,
            [Description("Exact existing source screen name")] string sourceScreenName,
            [Description("Exact new target screen name; it must not exist")] string targetScreenName,
            [Description("Primary background color as #RRGGBB")] string backColor,
            [Description("Alternate background color as #RRGGBB")] string alternateBackColor,
            [Description("Native HmiFillPattern gradient name, e.g. GradientForwardDiagonalTricolor")] string backFillPattern)
        {
            return Execute(
                "clone native screen with gradient",
                () => Service.CloneScreenWithGradient(
                    hmiDeviceName,
                    sourceScreenName,
                    targetScreenName,
                    backColor,
                    alternateBackColor,
                    backFillPattern));
        }

        [McpServerTool(Name = "ApplyUnifiedPolygonSilverGradient", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Apply one continuous left-to-right native horizontal silver gradient to existing polygons selected by an exact name prefix. Palette differences are preserved from a separate source screen. Names, order, geometry, points, non-target objects, borders, lines, circles, dynamics and events are not changed. The project is not saved automatically.")]
        public static UnifiedPolygonGradientResult ApplyUnifiedPolygonSilverGradient(
            [Description("Exact Unified HMI device name")] string hmiDeviceName,
            [Description("Exact existing target screen name to restyle")] string screenName,
            [Description("Exact read-only source screen whose original polygon colors define the palette")] string paletteSourceScreenName,
            [Description("Exact case-sensitive prefix selecting only target polygons, e.g. DTP_FILL_")] string polygonNamePrefix,
            [Description("Fail without mutation unless exactly this many polygons match the prefix")] int expectedPolygonCount,
            [Description("Global silver ramp color at the left edge as #RRGGBB")] string lightColor,
            [Description("Global silver ramp color at the right edge as #RRGGBB")] string darkColor,
            [Description("Blend strength from 0 through 1; original palette differences are preserved")]
            double effectStrength,
            [Description("Native fill pattern; this guarded operation requires GradientHorizontal")]
            string fillPattern = "GradientHorizontal")
        {
            return Execute(
                "apply native polygon silver gradient",
                () => Service.ApplyPolygonGradient(
                    hmiDeviceName,
                    screenName,
                    paletteSourceScreenName,
                    polygonNamePrefix,
                    expectedPolygonCount,
                    lightColor,
                    darkColor,
                    effectStrength,
                    fillPattern));
        }

        [McpServerTool(Name = "VerifyUnifiedPolygonSilverGradient", ReadOnly = true, OpenWorld = false), Description("Read-only verification of a calculated native polygon silver gradient. Compares object count, order, names, types, geometry, points and every calculated polygon fill against a palette source screen. Does not mutate or save the project.")]
        public static UnifiedPolygonGradientResult VerifyUnifiedPolygonSilverGradient(
            [Description("Exact Unified HMI device name")] string hmiDeviceName,
            [Description("Exact existing target screen name to verify")] string screenName,
            [Description("Exact read-only source screen whose original polygon colors define the palette")] string paletteSourceScreenName,
            [Description("Exact case-sensitive prefix selecting only target polygons")]
            string polygonNamePrefix,
            [Description("Expected number of matching polygons")]
            int expectedPolygonCount,
            [Description("Global silver ramp color at the left edge as #RRGGBB")]
            string lightColor,
            [Description("Global silver ramp color at the right edge as #RRGGBB")]
            string darkColor,
            [Description("Blend strength from 0 through 1")]
            double effectStrength,
            [Description("Expected native fill pattern")]
            string fillPattern = "GradientHorizontal")
        {
            return Execute(
                "verify native polygon silver gradient",
                () => Service.VerifyPolygonGradient(
                    hmiDeviceName,
                    screenName,
                    paletteSourceScreenName,
                    polygonNamePrefix,
                    expectedPolygonCount,
                    lightColor,
                    darkColor,
                    effectStrength,
                    fillPattern));
        }

        [McpServerTool(Name = "ApplyUnifiedUniformFill", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Apply one solid BackColor to every fill-capable object on an existing Unified screen. Rectangle, Circle, Ellipse, Polygon and IOField objects are supported; lines and other non-fill objects are left unchanged. The exact total screen object count is required as a mutation guard. The operation verifies the result, rolls back on failure, and does not save the project.")]
        public static UnifiedUniformFillResult ApplyUnifiedUniformFill(
            [Description("Exact Unified HMI device name")] string hmiDeviceName,
            [Description("Exact existing Unified screen name")] string screenName,
            [Description("Fail without mutation unless the screen has exactly this many objects")] int expectedScreenObjectCount,
            [Description("Solid fill color as #RRGGBB")] string fillColor)
        {
            return Execute(
                "apply uniform fill",
                () => Service.ApplyUniformFill(hmiDeviceName, screenName, expectedScreenObjectCount, fillColor));
        }

        [McpServerTool(Name = "VerifyUnifiedUniformFill", ReadOnly = true, OpenWorld = false), Description("Read-only verification that every supported fill-capable object on an existing Unified screen has the requested solid fill. Lines and other non-fill objects are reported as untouched.")]
        public static UnifiedUniformFillResult VerifyUnifiedUniformFill(
            [Description("Exact Unified HMI device name")] string hmiDeviceName,
            [Description("Exact existing Unified screen name")] string screenName,
            [Description("Expected exact total screen object count")] int expectedScreenObjectCount,
            [Description("Expected solid fill color as #RRGGBB")] string fillColor)
        {
            return Execute(
                "verify uniform fill",
                () => Service.VerifyUniformFill(hmiDeviceName, screenName, expectedScreenObjectCount, fillColor));
        }

        [McpServerTool(Name = "RecolourUnifiedShapeFills", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Change BackColor and AlternateBackColor of fill-capable objects on an existing Unified screen, in place. Each object keeps its own BackFillPattern, geometry, name and z-order position, so a screen whose artwork sits in an HmiGraphicView on top stays intact. Optionally restrict to named objects. The exact total screen object count is required as a mutation guard. The operation verifies the result, rolls back on failure, and does not save the project.")]
        public static UnifiedUniformFillResult RecolourUnifiedShapeFills(
            [Description("Exact Unified HMI device name")] string hmiDeviceName,
            [Description("Exact existing Unified screen name")] string screenName,
            [Description("Fail without mutation unless the screen has exactly this many objects")] int expectedScreenObjectCount,
            [Description("New BackColor as #RRGGBB")] string backColor,
            [Description("New AlternateBackColor as #RRGGBB - the far end of every gradient")] string alternateBackColor,
            [Description("Optional BackFillPattern for every changed object, e.g. GradientBackwardDiagonalTricolor; omit to keep each object's own pattern. A Solid pattern ignores the alternate colour, so a gradient pattern is required for a gradient to appear")] string? backFillPattern = null,
            [Description("Optional exact names to restrict the change to; omit to recolour every fill-capable object")] List<string>? onlyNames = null,
            [Description("Optional new background colour for the screen itself as #RRGGBB; this is what shows around and between the objects")] string? screenBackColor = null)
        {
            return Execute(
                "recolour shape fills",
                () => Service.RecolourFills(hmiDeviceName, screenName, expectedScreenObjectCount, backColor, alternateBackColor, backFillPattern, onlyNames, screenBackColor));
        }

        [McpServerTool(Name = "DeleteUnifiedShapes", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Delete named screen items from a WinCC Unified screen by exact name. Does not save or compile the project.")]
        public static UnifiedShapeBatchResult DeleteUnifiedShapes(
            [Description("Exact Unified HMI device name")] string hmiDeviceName,
            [Description("Exact screen name")] string screenName,
            [Description("Exact names of screen items to delete")] List<string> names)
        {
            return Execute("delete shapes", () => Service.DeleteShapes(hmiDeviceName, screenName, names));
        }

        [McpServerTool(Name = "ListUnifiedTags", ReadOnly = true, OpenWorld = false), Description("Read-only listing of WinCC Unified HMI tags, including PLC connection, symbolic PLC tag and data type.")]
        public static IReadOnlyList<UnifiedTagInfo> ListUnifiedTags(
            [Description("Exact Unified HMI device name")] string hmiDeviceName)
        {
            return Execute("list tags", () => Service.ListTags(hmiDeviceName));
        }

        [McpServerTool(Name = "ListUnifiedTagTables", ReadOnly = true, OpenWorld = false), Description("Read-only listing of WinCC Unified HMI tag tables, including tables inside groups.")]
        public static IReadOnlyList<string> ListUnifiedTagTables(
            [Description("Exact Unified HMI device name")] string hmiDeviceName)
        {
            return Execute("list tag tables", () => Service.ListTagTables(hmiDeviceName));
        }

        [McpServerTool(Name = "ListUnifiedConnections", ReadOnly = true, OpenWorld = false), Description("Read-only listing of WinCC Unified communication connections and their configured partner fields.")]
        public static IReadOnlyList<UnifiedConnectionInfo> ListUnifiedConnections(
            [Description("Exact Unified HMI device name")] string hmiDeviceName)
        {
            return Execute("list connections", () => Service.ListConnections(hmiDeviceName));
        }

        [McpServerTool(Name = "UpsertUnifiedConnection", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Create or update one WinCC Unified communication connection, validate it, and roll back automatically if validation reports errors. Does not save the project.")]
        public static UnifiedConnectionWriteResult UpsertUnifiedConnection(
            [Description("Exact Unified HMI device name")] string hmiDeviceName,
            [Description("Connection name, communication driver and initial-address parameters")] UnifiedConnectionSpec connection)
        {
            return Execute("upsert connection", () => Service.UpsertConnection(hmiDeviceName, connection));
        }

        [McpServerTool(Name = "InspectUnifiedScreenDynamics", ReadOnly = true, OpenWorld = false), Description("Read-only compact verification of all dynamizations on one Unified screen, including tag-reference counts and missing tag references.")]
        public static UnifiedScreenDynamicsReport InspectUnifiedScreenDynamics(
            [Description("Exact Unified HMI device name")] string hmiDeviceName,
            [Description("Exact Unified screen name")] string screenName)
        {
            return Execute("inspect screen dynamics", () => Service.InspectScreenDynamics(hmiDeviceName, screenName));
        }

        [McpServerTool(Name = "CreateUnifiedTags", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Create or update internal or PLC-bound WinCC Unified HMI tags. PLC-bound tags accept Connection, PlcTag, AccessMode and AcquisitionCycle and are validated after mutation.")]
        public static UnifiedTagBatchResult CreateUnifiedTags(
            [Description("Exact Unified HMI device name")] string hmiDeviceName,
            [Description("List of tag specifications")] List<UnifiedTagSpec> tags)
        {
            return Execute("create tags", () => Service.CreateTags(hmiDeviceName, tags));
        }

        [McpServerTool(Name = "CreateUnifiedTagsFromFile", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Create or update many HMI tags from a UTF-8 CSV file with columns Name, DataType, Connection, PlcTag, AccessMode, AcquisitionCycle, Address, TagTable (only Name is required). All or nothing.")]
        public static UnifiedTagBatchResult CreateUnifiedTagsFromFile(
            [Description("Exact Unified HMI device name")] string hmiDeviceName,
            [Description("Absolute path of the CSV file")] string filePath)
        {
            return Execute("create tags from file", () => Service.CreateTags(hmiDeviceName, UnifiedFiles.Tags(UnifiedFiles.Read(filePath))));
        }

        [McpServerTool(Name = "DeleteUnifiedTags", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Delete HMI tags by exact name from a WinCC Unified device. All or nothing: if any name is missing, nothing is deleted.")]
        public static UnifiedTagBatchResult DeleteUnifiedTags(
            [Description("Exact Unified HMI device name")] string hmiDeviceName,
            [Description("Exact tag names to delete")] List<string> names)
        {
            return Execute("delete tags", () => Service.DeleteTags(hmiDeviceName, names));
        }

        [McpServerTool(Name = "DeleteUnifiedScreen", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Delete an entire WinCC Unified screen by exact name.")]
        public static bool DeleteUnifiedScreen(
            [Description("Exact Unified HMI device name")] string hmiDeviceName,
            [Description("Exact screen name to delete")] string screenName)
        {
            return Execute("delete screen", () => Service.DeleteScreen(hmiDeviceName, screenName));
        }

        [McpServerTool(Name = "DeleteUnifiedScreenIfExists", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Delete a WinCC Unified screen by exact name when it exists. Returns false instead of failing when the screen is absent.")]
        public static bool DeleteUnifiedScreenIfExists(
            [Description("Exact Unified HMI device name")] string hmiDeviceName,
            [Description("Exact screen name to delete when present")] string screenName)
        {
            return Execute("delete screen if it exists", () => Service.DeleteScreenIfExists(hmiDeviceName, screenName));
        }

        [McpServerTool(Name = "CreateUnifiedDynamizations", ReadOnly = false, Destructive = true, OpenWorld = false), Description("Bind a screen item's property (e.g. BackColor) to an HMI tag via a value->color mapping table (TagDynamization). Does not save or compile the project.")]
        public static UnifiedShapeBatchResult CreateUnifiedDynamizations(
            [Description("Exact Unified HMI device name")] string hmiDeviceName,
            [Description("Exact screen name")] string screenName,
            [Description("List of dynamization specifications")] List<UnifiedDynamizationSpec> dynamizations)
        {
            return Execute("create dynamizations", () => Service.CreateDynamizations(hmiDeviceName, screenName, dynamizations));
        }

        private static T Execute<T>(string stage, Func<T> operation)
        {
            try { return operation(); }
            catch (McpException) { throw; }
            catch (Exception ex) { McpServer.Logger?.LogError(ex, "Unified shape operation failed at {Stage}", stage); throw new McpException($"Unified shape {stage} failed: {ex.Message}", ex, McpErrorCode.InternalError); }
        }
    }
}
