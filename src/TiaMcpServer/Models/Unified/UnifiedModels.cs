using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TiaMcpServer.Models.Unified
{
    public enum UnifiedScreenItemType { Faceplate, Line, Polyline, Rectangle, Circle, Text, IoField, Button, Image, ScreenWindow, AlarmControl, TrendControl }
    public enum ReferenceObjectClassification { ReusableStatic, ReferenceOnly, DoNotCopy }

    public sealed class UnifiedTagBinding
    {
        public string InterfaceMember { get; set; } = string.Empty;
        public string Tag { get; set; } = string.Empty;
        [JsonExtensionData] public Dictionary<string, JsonElement>? UnknownFields { get; set; }
    }

    public sealed class UnifiedScreenItemPlan
    {
        public UnifiedScreenItemType Type { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? FaceplateType { get; set; }
        public string? FaceplateVersion { get; set; }
        public string? Text { get; set; }
        public string? StyleSource { get; set; }
        public bool Optional { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public double? X1 { get; set; }
        public double? Y1 { get; set; }
        public double? X2 { get; set; }
        public double? Y2 { get; set; }
        public List<UnifiedTagBinding> Bindings { get; set; } = new List<UnifiedTagBinding>();
        public Dictionary<string, object> Properties { get; set; } = new Dictionary<string, object>();
        [JsonExtensionData] public Dictionary<string, JsonElement>? UnknownFields { get; set; }
    }

    public sealed class UnifiedScreenPlan
    {
        public bool SafeMode { get; set; } = true;
        public bool DryRun { get; set; }
        public string WorkingProjectPath { get; set; } = string.Empty;
        public string HmiDeviceName { get; set; } = string.Empty;
        public string ReferenceScreenName { get; set; } = string.Empty;
        public string NewScreenName { get; set; } = string.Empty;
        public string ScreenGroupPath { get; set; } = string.Empty;
        public double Width { get; set; } = 1920;
        public double Height { get; set; } = 1080;
        public bool CopyReferenceBackground { get; set; }
        public bool CopyReferenceNavigation { get; set; }
        public bool CompileAfterCreation { get; set; } = true;
        public bool SaveAfterCreation { get; set; } = true;
        public bool RollbackOnCompileFailure { get; set; } = true;
        public List<UnifiedScreenItemPlan> Items { get; set; } = new List<UnifiedScreenItemPlan>();
        [JsonExtensionData] public Dictionary<string, JsonElement>? UnknownFields { get; set; }
    }

    public sealed class UnifiedIssue { public string Code { get; set; } = string.Empty; public string Message { get; set; } = string.Empty; public string? ObjectName { get; set; } }
    public sealed class UnifiedValidationResult
    {
        public bool IsValid => Errors.Count == 0;
        public List<UnifiedIssue> Errors { get; } = new List<UnifiedIssue>();
        public List<UnifiedIssue> Warnings { get; } = new List<UnifiedIssue>();
        public List<string> ResolvedFaceplates { get; } = new List<string>();
        public List<string> ResolvedTags { get; } = new List<string>();
        public Dictionary<string, object> ReferenceStyle { get; } = new Dictionary<string, object>();
        public int EstimatedObjectCount { get; set; }
    }

    public sealed class UnifiedDeviceInfo { public string Name { get; set; } = string.Empty; public string Path { get; set; } = string.Empty; public string Type { get; set; } = string.Empty; public string? Version { get; set; } public string SoftwareName { get; set; } = string.Empty; public int ScreenCount { get; set; } public bool AccessAvailable { get; set; } public bool? LicenseAvailable { get; set; } }
    public sealed class UnifiedScreenInfo { public string Name { get; set; } = string.Empty; public string Path { get; set; } = string.Empty; public string Group { get; set; } = string.Empty; public double? Width { get; set; } public double? Height { get; set; } public object? BackColor { get; set; } public int ObjectCount { get; set; } public string? ScreenType { get; set; } public bool? HasScriptsOrEvents { get; set; } public bool ReadOnly { get; set; } = true; }
    public sealed class UnifiedReferenceObject { public string Name { get; set; } = string.Empty; public string Type { get; set; } = string.Empty; public Dictionary<string, object?> Properties { get; set; } = new Dictionary<string, object?>(); public ReferenceObjectClassification Classification { get; set; } }
    public sealed class UnifiedReferenceScreen { public UnifiedScreenInfo Screen { get; set; } = new UnifiedScreenInfo(); public List<UnifiedReferenceObject> Objects { get; set; } = new List<UnifiedReferenceObject>(); public List<string> Warnings { get; set; } = new List<string>(); }
    public sealed class UnifiedFaceplateInfo { public string Name { get; set; } = string.Empty; public string Path { get; set; } = string.Empty; public List<string> Versions { get; set; } = new List<string>(); public string? ReleasedVersion { get; set; } public string? DefaultVersion { get; set; } public List<string> Interfaces { get; set; } = new List<string>(); public string Status { get; set; } = string.Empty; public bool Modified { get; set; } }
    public sealed class UnifiedCompileReport { public bool Executed { get; set; } public bool Success { get; set; } public List<string> Errors { get; set; } = new List<string>(); public List<string> Warnings { get; set; } = new List<string>(); }
    public sealed class UnifiedActionReport { public bool Executed { get; set; } public bool Success { get; set; } = true; public List<string> Messages { get; set; } = new List<string>(); }
    public sealed class UnifiedCreationReport
    {
        public bool Success { get; set; } public bool SafeMode { get; set; } public bool DryRun { get; set; }
        public bool OriginalProjectModified { get; set; } public string WorkingProjectPath { get; set; } = string.Empty;
        public string HmiDevice { get; set; } = string.Empty; public string ReferenceScreen { get; set; } = string.Empty; public string? CreatedScreen { get; set; }
        public int CreatedObjects { get; set; } public int CreatedFaceplates { get; set; } public int CreatedStaticObjects { get; set; } public int ResolvedBindings { get; set; }
        public int ExistingScreenChanges { get; set; } public int ExistingFaceplateChanges { get; set; } public int ExistingTagChanges { get; set; }
        public List<string> Warnings { get; set; } = new List<string>(); public List<string> OperationLog { get; set; } = new List<string>();
        public UnifiedCompileReport Compile { get; set; } = new UnifiedCompileReport(); public UnifiedActionReport Save { get; set; } = new UnifiedActionReport(); public UnifiedActionReport Rollback { get; set; } = new UnifiedActionReport();
        public string SafetySummary => $"Original project modified: {(OriginalProjectModified ? "YES" : "NO")}\nExisting screens modified: {(ExistingScreenChanges > 0 ? "YES" : "NO")}\nExisting faceplates modified: {(ExistingFaceplateChanges > 0 ? "YES" : "NO")}\nExisting tags modified: {(ExistingTagChanges > 0 ? "YES" : "NO")}\nNew screens created: {(CreatedScreen == null ? 0 : 1)}";
    }
}
