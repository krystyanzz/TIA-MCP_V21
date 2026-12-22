using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using System;
using System.Threading.Tasks;
using System.Xml;
using TiaMcpServer.ModelContextProtocol;
using TiaMcpServer.Siemens;
using TiaMcpServer.Siemens.Professional;
using TiaMcpServer.Siemens.Unified;
using TiaMcpServer.Validation;

namespace TiaMcpServer
{
    public class Program
    {

        public static async Task Main(string[] args)
        {
            var options = CliOptions.ParseArgs(args);

            Engineering.TiaMajorVersion = options.TiaMajorVersion ?? TiaPortalVersion.Major;

            if (Engineering.TiaMajorVersion != TiaPortalVersion.Major)
            {
                Console.Error.WriteLine($"This build targets the TIA Portal Openness {TiaPortalVersion.Name} API. Use --tia-major-version {TiaPortalVersion.Major}.");
                return;
            }

            AppDomain.CurrentDomain.AssemblyResolve += Engineering.Resolver;
            Openness.Initialize(Engineering.TiaMajorVersion);

            // Openness requires membership in the 'Siemens TIA Openness' Windows group.
            if (await Openness.IsUserInGroup())
            {
                Portal? startupPortal = null;
                var requestedProcessIdText = Environment.GetEnvironmentVariable("TIA_MCP_PORTAL_PROCESS_ID");
                if (!string.IsNullOrWhiteSpace(requestedProcessIdText))
                {
                    if (!int.TryParse(requestedProcessIdText, out var requestedProcessId) || requestedProcessId <= 0)
                    {
                        Console.Error.WriteLine($"TIA_MCP_PORTAL_PROCESS_ID has invalid process id '{requestedProcessIdText}'. Exiting...");
                        return;
                    }

                    try
                    {
                        startupPortal = new Portal(TiaPortalBootstrap.AttachToProcess(requestedProcessId));
                        Console.Error.WriteLine($"Attached to TIA Portal project '{startupPortal.CurrentProjectPath}' before starting the MCP host.");
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine($"Could not attach to TIA Portal process {requestedProcessId}: {ex}");
                        return;
                    }
                }

                await RunStdioHost(options, startupPortal);
            }
            else
            {
                Console.Error.WriteLine("User is not in the required group. Exiting...");
            }
        }

        public static async Task RunWithAttachedPortal(object attachedPortal, string[] args)
        {
            var options = CliOptions.ParseArgs(args);
            Engineering.TiaMajorVersion = options.TiaMajorVersion ?? TiaPortalVersion.Major;

            if (Engineering.TiaMajorVersion != TiaPortalVersion.Major)
            {
                Console.Error.WriteLine($"This build targets the TIA Portal Openness {TiaPortalVersion.Name} API. Use --tia-major-version {TiaPortalVersion.Major}.");
                return;
            }

            AppDomain.CurrentDomain.AssemblyResolve += Engineering.Resolver;
            Openness.Initialize(Engineering.TiaMajorVersion);

            if (!await Openness.IsUserInGroup())
            {
                Console.Error.WriteLine("User is not in the required group. Exiting...");
                return;
            }

            var startupPortal = new Portal(attachedPortal);
            Console.Error.WriteLine($"Using launcher-attached TIA Portal project '{startupPortal.CurrentProjectPath}'.");
            await RunStdioHost(options, startupPortal);
        }

        public static async Task RunStdioHost(CliOptions? options, Portal? startupPortal = null)
        {
            var builder = Host.CreateEmptyApplicationBuilder(settings: null);
            if (builder != null)
            {
                if (options != null && options.Logging != null)
                {
                    switch (options.Logging)
                    {
                        case 1:
                            // stdout carries the JSON-RPC stream, so logs must go to stderr.
                            builder.Logging.AddConsole(options =>
                            {
                                options.LogToStandardErrorThreshold = LogLevel.Trace;
                            });
                            break;

                        case 2:
                            // Visual Studio debug output or Sysinternals DebugView.
                            builder.Logging.AddDebug();
                            builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
                            builder.Logging.AddFilter("ModelContextProtocol", LogLevel.Information);
                            builder.Logging.AddFilter("TiaMcpServer", LogLevel.Debug);

                            builder.Logging.SetMinimumLevel(LogLevel.Debug);
                            break;

                        case 3:
                            // Windows Event Log.
                            builder.Logging.AddEventLog();
                            break;

                        default:
                            // Logging disabled.
                            break;
                    }
                }

                builder.Services
                    .AddMcpServer()
                    .WithStdioServerTransport()
                    .WithToolsFromAssembly()
                    .WithPromptsFromAssembly();

                // Read-only annotations let clients send calls in parallel; Openness takes one at a time.
                var toolGate = new ToolCallGate();
                builder.Services.PostConfigure<McpServerOptions>(server => SerializedTool.WrapAll(server, toolGate));

                if (startupPortal == null)
                {
                    builder.Services.AddSingleton<Portal>();
                }
                else
                {
                    builder.Services.AddSingleton(startupPortal);
                }
                builder.Services.AddSingleton<UnifiedCompatibilityService>();
                builder.Services.AddSingleton<UnifiedScreenPlanValidator>();
                builder.Services.AddSingleton<IUnifiedHmiService, UnifiedHmiService>();
                builder.Services.AddSingleton<IUnifiedShapeService, UnifiedShapeService>();
                builder.Services.AddSingleton<IProfessionalHmiService, ProfessionalHmiService>();

                var host = builder.Build();

                // The static tool methods resolve their services through this provider.
                McpServer.SetServiceProvider(host.Services);

                McpServer.Logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("McpServer");

                if (options != null && options.Logging != null && options.Logging > 0)
                {
                    var logger = host.Services.GetRequiredService<ILogger<Program>>();

                    logger.LogInformation($"=== TIA Portal MCP Server '{DateTime.Now.ToShortTimeString()}' ===");

                    switch (options.Logging)
                    {
                        case 1:
                            logger.LogInformation("Logging to stderr");
                            break;
                        case 2:
                            logger.LogInformation("Logging to debug output");
                            break;
                        case 3:
                            logger.LogInformation("Logging to Windows event log");
                            break;
                    }
                }

                await host.RunAsync();
            }

        }
    }
}
