using Microsoft.Win32;
using System;
using System.IO;
using System.Reflection;

namespace TiaMcpServer.Siemens
{
    // Manual fallback for the modular Siemens.Engineering V21 assemblies.
    public class Engineering
    {
        public static int TiaMajorVersion { get; set; } = TiaPortalVersion.Major;

        public static Assembly? Resolver(object sender, ResolveEventArgs args)
        {
            var assemblyName = new AssemblyName(args.Name);
            if (!assemblyName.Name.StartsWith("Siemens.Engineering"))
            {
                return null;
            }

            var publicApiDirectory = GetPublicApiDirectory();
            if (string.IsNullOrEmpty(publicApiDirectory))
            {
                throw new InvalidOperationException($"Could not find the TIA Portal Openness V{TiaMajorVersion} net48 PublicAPI directory.");
            }

            var portalDirectory = Directory.GetParent(publicApiDirectory)?.Parent?.Parent?.FullName;
            var searchDirectories = new[]
            {
                publicApiDirectory,
                portalDirectory == null ? null : Path.Combine(portalDirectory, "Bin", "PublicAPI")
            };

            foreach (var dir in searchDirectories)
            {
                if (string.IsNullOrEmpty(dir))
                {
                    continue;
                }

                var assemblyPath = Path.Combine(dir, assemblyName.Name + ".dll");
                if (File.Exists(assemblyPath))
                {
                    return Assembly.LoadFrom(assemblyPath);
                }
            }

            throw new FileNotFoundException($"Could not find DLL '{assemblyName.Name}' for TIA Portal version {TiaMajorVersion} in the installation directories.");
        }

        private static string? GetPublicApiDirectory()
        {
            var configuredInstallPath = Environment.GetEnvironmentVariable("TiaPortalLocation");
            if (!string.IsNullOrWhiteSpace(configuredInstallPath))
            {
                var configuredApiDirectory = TiaPortalVersion.GetPublicApiDirectory(configuredInstallPath);
                if (File.Exists(Path.Combine(configuredApiDirectory, "Siemens.Engineering.Base.dll")))
                {
                    return configuredApiDirectory;
                }
            }

            foreach (var registryView in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using (var regBaseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, registryView))
                using (var opennessKey = regBaseKey.OpenSubKey(TiaPortalVersion.PublicApiRegistryKey))
                {
                    var baseAssemblyPath = opennessKey?.GetValue("Siemens.Engineering.Base")?.ToString();
                    if (!string.IsNullOrWhiteSpace(baseAssemblyPath) && File.Exists(baseAssemblyPath))
                    {
                        return Path.GetDirectoryName(baseAssemblyPath);
                    }
                }
            }

            var defaultApiDirectory = TiaPortalVersion.GetPublicApiDirectory(TiaPortalVersion.DefaultInstallPath);
            if (File.Exists(Path.Combine(defaultApiDirectory, "Siemens.Engineering.Base.dll")))
            {
                return defaultApiDirectory;
            }

            return null;
        }
    }
}
