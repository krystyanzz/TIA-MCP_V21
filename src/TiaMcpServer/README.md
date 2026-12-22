# TiaMcpServer

.NET Framework 4.8 console application that hosts the MCP server. See the [main README](../../README.md)
for installation and use.

## Structure

| Path | Content |
| --- | --- |
| `Program.cs`, `CliOptions.cs` | Startup, logging and dependency injection |
| `ModelContextProtocol/` | Tools, prompts, responses and call serialization |
| `Models/` | Request and response models for PLC, Unified and Professional tools |
| `Siemens/` | Openness access. `Portal` is a partial class split by area (`Portal.*.cs`) |
| `Siemens/Unified/`, `Siemens/Professional/` | HMI services |
| `Validation/` | Unified screen plan validation |

## Request flow

1. The client sends a request over `stdio`. Logs go to stderr.
2. `SerializedTool` validates the arguments, and `ToolCallGate` runs one call at a time because Openness
   operations must not overlap.
3. The tool method calls `Portal` or an HMI service, which uses the Openness API.
4. Errors are mapped to MCP errors as described in the [error model](../../docs/error-model.md).

The Siemens assemblies are resolved at run time and are not copied to the output directory.
