using Siemens.Engineering;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace TiaMcpLauncherV21
{
    internal static class Program
    {
        private const string PortalProcessIdEnvironmentVariable = "TIA_MCP_PORTAL_PROCESS_ID";
        private const string PublicApiDirectory = @"C:\Program Files\Siemens\Automation\Portal V21\PublicAPI\V21\net48";
        private const string BinPublicApiDirectory = @"C:\Program Files\Siemens\Automation\Portal V21\Bin\PublicAPI";

        private static int Main(string[] args)
        {
            AppDomain.CurrentDomain.AssemblyResolve += ResolveAssembly;
            return Run(args);
        }

        private static int Run(string[] args)
        {
            var requestedProcessIdText = Environment.GetEnvironmentVariable(PortalProcessIdEnvironmentVariable);
            var expectedPath = Environment.GetEnvironmentVariable("TIA_MCP_EXPECTED_PROJECT_PATH");
            if (!string.IsNullOrWhiteSpace(expectedPath))
            {
                if (!Path.IsPathRooted(expectedPath) ||
                    !expectedPath.EndsWith(".ap21", StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(Path.GetFullPath(expectedPath), expectedPath, StringComparison.OrdinalIgnoreCase))
                {
                    Console.Error.WriteLine("Expected a full local .ap21 path.");
                    return 1;
                }
                var matches = TiaPortal.GetProcesses().Where(p =>
                    string.Equals(p.ProjectPath?.FullName, expectedPath, StringComparison.OrdinalIgnoreCase) &&
                    (string.IsNullOrWhiteSpace(requestedProcessIdText) || p.Id.ToString() == requestedProcessIdText)).ToArray();
                if (matches.Length != 1)
                {
                    Console.Error.WriteLine($"Expected one open Portal project matching '{expectedPath}' and any selected PID. Found {matches.Length}.");
                    return 2;
                }
                requestedProcessIdText = matches[0].Id.ToString();
                Environment.SetEnvironmentVariable(PortalProcessIdEnvironmentVariable, requestedProcessIdText);
            }
            if (!int.TryParse(requestedProcessIdText, out var requestedProcessId) || requestedProcessId <= 0)
            {
                Console.Error.WriteLine($"Set {PortalProcessIdEnvironmentVariable} to the exact authorized TIA Portal process ID before starting the MCP server.");
                return 1;
            }

            var process = TiaPortal.GetProcesses().SingleOrDefault(candidate => candidate.Id == requestedProcessId);
            if (process == null || (!string.IsNullOrWhiteSpace(expectedPath) &&
                !string.Equals(process.ProjectPath?.FullName, expectedPath, StringComparison.OrdinalIgnoreCase)))
            {
                Console.Error.WriteLine($"TIA Portal process {requestedProcessId} was not found by Openness V21.");
                return 2;
            }

            Console.Error.WriteLine($"Attaching launcher to TIA Portal PID {process.Id}, project '{process.ProjectPath?.FullName}'.");
            var portal = process.Attach();

            if (!string.IsNullOrWhiteSpace(expectedPath) && (portal.LocalSessions.Any() ||
                portal.Projects.Count != 1 ||
                !string.Equals(portal.Projects[0].Path.FullName, expectedPath, StringComparison.OrdinalIgnoreCase)))
            {
                portal.Dispose();
                Console.Error.WriteLine("Attached project does not match the requested local project.");
                return 2;
            }

            var serverPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TiaMcpServer.exe");
            var serverAssembly = Assembly.LoadFrom(serverPath);
            var programType = serverAssembly.GetType("TiaMcpServer.Program", throwOnError: true);
            var entryPoint = programType.GetMethod("RunWithAttachedPortal", BindingFlags.Public | BindingFlags.Static);
            if (entryPoint == null)
            {
                throw new MissingMethodException("TiaMcpServer.Program.RunWithAttachedPortal was not found.");
            }

            var task = entryPoint.Invoke(null, new object[] { portal, args }) as Task;
            if (task == null)
            {
                throw new InvalidOperationException("The MCP server entry point did not return a Task.");
            }

            task.GetAwaiter().GetResult();
            return 0;
        }

        private static Assembly ResolveAssembly(object sender, ResolveEventArgs args)
        {
            var name = new AssemblyName(args.Name).Name;
            if (name.StartsWith("Siemens.Engineering", StringComparison.Ordinal))
            {
                foreach (var directory in new[] { PublicApiDirectory, BinPublicApiDirectory })
                {
                    var candidate = Path.Combine(directory, name + ".dll");
                    if (File.Exists(candidate))
                    {
                        return Assembly.LoadFrom(candidate);
                    }
                }
            }

            var localCandidate = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name + ".dll");
            return File.Exists(localCandidate) ? Assembly.LoadFrom(localCandidate) : null;
        }
    }
}
