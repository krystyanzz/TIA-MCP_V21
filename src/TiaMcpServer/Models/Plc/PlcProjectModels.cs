using System.Collections.Generic;

namespace TiaMcpServer.Models.Plc
{
    public sealed class HardwareCatalogEntryInfo
    {
        public string ArticleNumber { get; set; } = string.Empty;
        public string CatalogPath { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string TypeIdentifier { get; set; } = string.Empty;
        public string TypeIdentifierNormalized { get; set; } = string.Empty;
        public string TypeName { get; set; } = string.Empty;
        public string Version { get; set; } = string.Empty;
    }

    public sealed class PlcProjectCreationResult
    {
        public string ProjectName { get; set; } = string.Empty;
        public string ProjectPath { get; set; } = string.Empty;
    }

    public sealed class PlcDeviceCreationResult
    {
        public string DeviceName { get; set; } = string.Empty;
        public string PlcItemName { get; set; } = string.Empty;
        public string TypeIdentifier { get; set; } = string.Empty;
    }

    public sealed class PlcSourceGenerationResult
    {
        public string SourceName { get; set; } = string.Empty;
        public string SourcePath { get; set; } = string.Empty;
        public IReadOnlyList<string> GeneratedObjects { get; set; } = new List<string>();
        // TIA keeps blocks from a source with syntax errors; they stay here until compiled.
        public IReadOnlyList<string> InconsistentObjects { get; set; } = new List<string>();
    }

    public sealed class PlcTagSpec
    {
        public string Name { get; set; } = string.Empty;
        public string DataType { get; set; } = string.Empty;
        public string LogicalAddress { get; set; } = string.Empty;
        // Null keeps the current setting of an existing tag (new tags keep the TIA default).
        public bool? ExternalAccessible { get; set; }
        public bool? ExternalVisible { get; set; }
        public bool? ExternalWritable { get; set; }
    }

    public sealed class PlcTagBatchResult
    {
        public string SoftwarePath { get; set; } = string.Empty;
        public string TableName { get; set; } = string.Empty;
        public bool TableCreated { get; set; }
        public int RequestedCount { get; set; }
        public int SucceededCount { get; set; }
        public int FailedCount { get; set; }
        public IReadOnlyList<PlcTagSpec> Tags { get; set; } = new List<PlcTagSpec>();
        public IReadOnlyList<string> Errors { get; set; } = new List<string>();
    }

    public sealed class PlcDownloadTargetInfo
    {
        public string ModeName { get; set; } = string.Empty;
        public string PcInterfaceName { get; set; } = string.Empty;
        public int PcInterfaceNumber { get; set; }
        public string TargetInterfaceName { get; set; } = string.Empty;
        public IReadOnlyList<string> TargetAddresses { get; set; } = new List<string>();
    }

    public sealed class PlcMasterSecretResult
    {
        public string SoftwarePath { get; set; } = string.Empty;
        public string PreviousConfiguration { get; set; } = string.Empty;
        public string CurrentConfiguration { get; set; } = string.Empty;
    }

    public sealed class PlcAccessControlResult
    {
        public string SoftwarePath { get; set; } = string.Empty;
        public string PreviousConfiguration { get; set; } = string.Empty;
        public string CurrentConfiguration { get; set; } = string.Empty;
        public string PreviousAccessLevel { get; set; } = string.Empty;
        public string CurrentAccessLevel { get; set; } = string.Empty;
    }

    public sealed class PlcDownloadResultInfo
    {
        public string SoftwarePath { get; set; } = string.Empty;
        public string Target { get; set; } = string.Empty;
        public string State { get; set; } = string.Empty;
        public int ErrorCount { get; set; }
        public int WarningCount { get; set; }
        public IReadOnlyList<string> ConfigurationActions { get; set; } = new List<string>();
        public IReadOnlyList<string> Messages { get; set; } = new List<string>();
    }
}
