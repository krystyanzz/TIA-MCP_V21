using System;
using System.IO;

namespace TiaMcpServer.Siemens
{
    internal static class TiaPortalVersion
    {
        public const int Major = 21;
        public const string Name = "V21";
        public const string RegistryVersion = "21.0";
        public const string ApiVersion = "21.0.0.0";
        public const string ApiFramework = "net48";

        public static string DefaultInstallPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "Siemens",
            "Automation",
            $"Portal {Name}");

        public static string GetPublicApiDirectory(string installPath) => Path.Combine(
            installPath,
            "PublicAPI",
            Name,
            ApiFramework);

        public static string PublicApiRegistryKey =>
            $@"SOFTWARE\Siemens\Automation\Openness\{RegistryVersion}\PublicAPI\{ApiVersion}\{ApiFramework}";
    }
}
