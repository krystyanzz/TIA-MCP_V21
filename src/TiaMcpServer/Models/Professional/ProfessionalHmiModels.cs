using System.Collections.Generic;

namespace TiaMcpServer.Models.Professional
{
    public sealed class SoftwareContainerInfo
    {
        public string DeviceName { get; set; } = string.Empty;
        public string ObjectPath { get; set; } = string.Empty;
        public string ObjectKind { get; set; } = string.Empty;
        public string SoftwareName { get; set; } = string.Empty;
        public string SoftwareType { get; set; } = string.Empty;
        public bool ReadOnly { get; set; } = true;
    }

    public sealed class DeviceTopologyInfo
    {
        public string DeviceName { get; set; } = string.Empty;
        public string ObjectPath { get; set; } = string.Empty;
        public string Relation { get; set; } = string.Empty;
        public string RuntimeType { get; set; } = string.Empty;
        public string TypeIdentifier { get; set; } = string.Empty;
        public string Classification { get; set; } = string.Empty;
        public bool? IsPlugged { get; set; }
        public bool SoftwareContainerAvailable { get; set; }
        public bool SoftwareAvailable { get; set; }
        public string SoftwareName { get; set; } = string.Empty;
        public string SoftwareType { get; set; } = string.Empty;
        public bool ReadOnly { get; set; } = true;
    }

    public sealed class EngineeringObjectDiagnosticInfo
    {
        public string DeviceName { get; set; } = string.Empty;
        public string ObjectPath { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string RuntimeType { get; set; } = string.Empty;
        public IReadOnlyList<string> CompositionNames { get; set; } = new List<string>();
        public IReadOnlyList<string> ServiceTypes { get; set; } = new List<string>();
        public string SoftwareName { get; set; } = string.Empty;
        public string SoftwareType { get; set; } = string.Empty;
        public string DiagnosticError { get; set; } = string.Empty;
        public bool ReadOnly { get; set; } = true;
    }

    public sealed class ProfessionalHmiTargetInfo
    {
        public string Name { get; set; } = string.Empty;
        public string DeviceName { get; set; } = string.Empty;
        public string DeviceItemPath { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public int ScreenCount { get; set; }
        public bool ReadOnly { get; set; } = true;
    }

    public sealed class ProfessionalScreenInfo
    {
        public string HmiTargetName { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Path { get; set; } = string.Empty;
        public string Folder { get; set; } = string.Empty;
        public bool ReadOnly { get; set; } = true;
    }

    public sealed class ProfessionalScreenFolderInfo
    {
        public string HmiTargetName { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Path { get; set; } = string.Empty;
        public string ParentPath { get; set; } = string.Empty;
        public int ScreenCount { get; set; }
        public int ChildFolderCount { get; set; }
        public bool ReadOnly { get; set; } = true;
    }

    public sealed class ProfessionalScreenFolderWriteResult
    {
        public bool Success { get; set; }
        public string Operation { get; set; } = string.Empty;
        public string HmiTargetName { get; set; } = string.Empty;
        public string FolderName { get; set; } = string.Empty;
        public string FolderPath { get; set; } = string.Empty;
        public bool Verified { get; set; }
        public bool Saved { get; set; }
        public string Message { get; set; } = string.Empty;
    }
}
