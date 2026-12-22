using System.Collections.Generic;

namespace TiaMcpServer.Models.Unified
{
    public sealed class UnifiedShapePoint
    {
        public int X { get; set; }
        public int Y { get; set; }
    }

    public sealed class UnifiedShapeSpec
    {
        public string Type { get; set; } = string.Empty; // Line, Rectangle, Ellipse, Circle, Polyline, Polygon, Text, IOField
        public string Name { get; set; } = string.Empty;

        // Line
        public int? X1 { get; set; }
        public int? Y1 { get; set; }
        public int? X2 { get; set; }
        public int? Y2 { get; set; }

        // Rectangle / Text (surface shapes)
        public int? Left { get; set; }
        public int? Top { get; set; }
        public uint? Width { get; set; }
        public uint? Height { get; set; }

        // Ellipse / Circle (centric shapes)
        public int? CenterX { get; set; }
        public int? CenterY { get; set; }
        public uint? Radius { get; set; }
        public uint? RadiusX { get; set; }
        public uint? RadiusY { get; set; }

        // Polyline / Polygon
        public List<UnifiedShapePoint>? Points { get; set; }

        // Style (hex colors like "#RRGGBB")
        public string? LineColor { get; set; }
        public string? BorderColor { get; set; }
        public string? BackColor { get; set; }
        public string? AlternateBackColor { get; set; }
        public string? BackFillPattern { get; set; }
        public string? ForeColor { get; set; }
        public byte? LineWidth { get; set; }
        public byte? BorderWidth { get; set; }

        // Rectangle fill-level display
        public bool? ShowFillLevel { get; set; }
        public byte? FillLevel { get; set; }
        public string? FillDirection { get; set; }

        // Text
        public string? Text { get; set; }
        public float? FontSize { get; set; }
        public string? FontWeight { get; set; }
        public string? HorizontalAlignment { get; set; }
    }

    public sealed class UnifiedShapeItemResult
    {
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public bool Success { get; set; }
        public string? Error { get; set; }
    }

    public sealed class UnifiedShapeBatchResult
    {
        public bool ScreenCreated { get; set; }
        public string HmiDeviceName { get; set; } = string.Empty;
        public string ScreenName { get; set; } = string.Empty;
        public int RequestedCount { get; set; }
        public int SucceededCount { get; set; }
        public int FailedCount { get; set; }
        public List<UnifiedShapeItemResult> Items { get; set; } = new List<UnifiedShapeItemResult>();
    }

    public sealed class UnifiedScreenCloneResult
    {
        public string HmiDeviceName { get; set; } = string.Empty;
        public string SourceScreenName { get; set; } = string.Empty;
        public string TargetScreenName { get; set; } = string.Empty;
        public uint Width { get; set; }
        public uint Height { get; set; }
        public int SourceObjectCount { get; set; }
        public int TargetObjectCount { get; set; }
        public int PolygonCount { get; set; }
        public int PolylineCount { get; set; }
        public int CircleCount { get; set; }
        public string BackColor { get; set; } = string.Empty;
        public string AlternateBackColor { get; set; } = string.Empty;
        public string BackFillPattern { get; set; } = string.Empty;
        public int VerificationMismatchCount { get; set; }
        public List<string> VerificationMismatches { get; set; } = new List<string>();
    }

    public sealed class UnifiedPolygonGradientResult
    {
        public string HmiDeviceName { get; set; } = string.Empty;
        public string ScreenName { get; set; } = string.Empty;
        public string PaletteSourceScreenName { get; set; } = string.Empty;
        public string PolygonNamePrefix { get; set; } = string.Empty;
        public int ScreenObjectCount { get; set; }
        public int RestyledPolygonCount { get; set; }
        public int UntouchedObjectCount { get; set; }
        public int GradientStartX { get; set; }
        public int GradientEndX { get; set; }
        public string LightColor { get; set; } = string.Empty;
        public string DarkColor { get; set; } = string.Empty;
        public double EffectStrength { get; set; }
        public string FillPattern { get; set; } = string.Empty;
        public int VerificationMismatchCount { get; set; }
        public List<string> VerificationMismatches { get; set; } = new List<string>();
    }

    public sealed class UnifiedUniformFillResult
    {
        public string HmiDeviceName { get; set; } = string.Empty;
        public string ScreenName { get; set; } = string.Empty;
        public string FillColor { get; set; } = string.Empty;
        public string FillPattern { get; set; } = string.Empty;
        public int ScreenObjectCount { get; set; }
        public int FillCapableObjectCount { get; set; }
        public int MatchingObjectCount { get; set; }
        public int UntouchedObjectCount { get; set; }
        public Dictionary<string, int> FilledTypeCounts { get; set; } = new Dictionary<string, int>();
        public Dictionary<string, int> UntouchedTypeCounts { get; set; } = new Dictionary<string, int>();
        public int VerificationMismatchCount { get; set; }
        public List<string> VerificationMismatches { get; set; } = new List<string>();
    }

    public sealed class UnifiedTagSpec
    {
        public string Name { get; set; } = string.Empty;
        // Validated on V21: Bool, Int, DInt, Real, Word. Empty keeps the current type (new tags: Bool).
        public string DataType { get; set; } = string.Empty;
        public bool? BoolValue { get; set; }
        public int? IntValue { get; set; }
        public string Connection { get; set; } = string.Empty;
        public string PlcTag { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public string AccessMode { get; set; } = string.Empty;
        public string AcquisitionCycle { get; set; } = string.Empty;
        public bool MustExist { get; set; }
        // Target tag table; empty keeps the default table (or the tag's current one).
        public string TagTable { get; set; } = string.Empty;
    }

    public sealed class UnifiedTagInfo
    {
        public string Name { get; set; } = string.Empty;
        public string TagTable { get; set; } = string.Empty;
        public string DataType { get; set; } = string.Empty;
        public string HmiDataType { get; set; } = string.Empty;
        public string TagType { get; set; } = string.Empty;
        public string Scope { get; set; } = string.Empty;
        public string Connection { get; set; } = string.Empty;
        public string PlcName { get; set; } = string.Empty;
        public string PlcTag { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public string AccessMode { get; set; } = string.Empty;
        public string AcquisitionMode { get; set; } = string.Empty;
        public string AcquisitionCycle { get; set; } = string.Empty;
        public string InitialValue { get; set; } = string.Empty;
        public List<string> ValidationErrors { get; set; } = new List<string>();
        public List<string> ValidationWarnings { get; set; } = new List<string>();
    }

    public sealed class UnifiedConnectionInfo
    {
        public string Name { get; set; } = string.Empty;
        public string CommunicationDriver { get; set; } = string.Empty;
        public string InitialAddress { get; set; } = string.Empty;
        public string Node { get; set; } = string.Empty;
        public string Partner { get; set; } = string.Empty;
        public string Station { get; set; } = string.Empty;
        public bool DisabledAtStartup { get; set; }
        public List<string> DriverProperties { get; set; } = new List<string>();
        public List<string> ValidationErrors { get; set; } = new List<string>();
        public List<string> ValidationWarnings { get; set; } = new List<string>();
    }

    public sealed class UnifiedConnectionSpec
    {
        public string Name { get; set; } = string.Empty;
        public string CommunicationDriver { get; set; } = string.Empty;
        public string InitialAddress { get; set; } = string.Empty;
        public bool DisabledAtStartup { get; set; }
    }

    public sealed class UnifiedConnectionWriteResult
    {
        public string HmiDeviceName { get; set; } = string.Empty;
        public bool Created { get; set; }
        public bool Success { get; set; }
        public bool RolledBack { get; set; }
        public UnifiedConnectionInfo Connection { get; set; } = new UnifiedConnectionInfo();
    }

    public sealed class UnifiedDynamizationSpec
    {
        public string ShapeName { get; set; } = string.Empty;
        public string PropertyName { get; set; } = "BackColor";
        public string TagName { get; set; } = string.Empty;
        // Mapping: tag value -> result. Keys: "true", "false", a number ("2") or a range ("10..20").
        // Values: a color ("#FF0000"), "true"/"false" or a number, according to the property.
        public Dictionary<string, string> ValueToColor { get; set; } = new Dictionary<string, string>();
        // Custom widget containers: name of the Interface property to dynamize
        // (e.g. "BasicColor"); PropertyName is then ignored.
        public string InterfaceProperty { get; set; } = string.Empty;
        // When set, a ScriptDynamization with this JavaScript body is created
        // instead of a TagDynamization; the trigger is AutomaticTags.
        public string ScriptCode { get; set; } = string.Empty;
    }

    public sealed class UnifiedTagBatchResult
    {
        public string HmiDeviceName { get; set; } = string.Empty;
        public int RequestedCount { get; set; }
        public int SucceededCount { get; set; }
        public int FailedCount { get; set; }
        public List<UnifiedShapeItemResult> Items { get; set; } = new List<UnifiedShapeItemResult>();
    }

    public sealed class UnifiedScreenDynamicsReport
    {
        public string HmiDeviceName { get; set; } = string.Empty;
        public string ScreenName { get; set; } = string.Empty;
        public int ScreenObjectCount { get; set; }
        public int TotalDynamizationCount { get; set; }
        public int TagDynamizationCount { get; set; }
        public Dictionary<string, int> TagReferenceCounts { get; set; } = new Dictionary<string, int>();
        public List<string> MissingTagReferences { get; set; } = new List<string>();
    }
}
