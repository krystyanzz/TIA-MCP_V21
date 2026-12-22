# TIA Portal MCP Server

Model Context Protocol (MCP) server that exposes Siemens TIA Portal V21 to AI assistants through the
TIA Portal Openness API. It provides 129 tools for PLC software, hardware and PROFINET, WinCC Unified
and engineering documentation.

Maintained by **Paulo Leal Taveira**. Fork of
[heilingbrunner/tiaportal-mcp](https://github.com/heilingbrunner/tiaportal-mcp) with additional fixes
and extensions.

> **Safety.** Use an authorized, disposable copy of the project, never a production project, and only
> one Openness writer at a time. Changes stay in the open project until `SaveProject` is called.

## Features

- **Projects:** open, inspect, compile, save and close projects and local sessions.
- **PLC software:** export and import blocks, types and SIMATIC SD documents, generate blocks from SCL,
  manage tags and watch tables, find references.
- **Hardware and PROFINET:** search the catalog, plug modules, assign devices, connect ports, audit
  addresses and network links.
- **WinCC Unified:** create shapes, tags, dynamizations, alarms and trends.
- **Engineering:** spreadsheet-driven generation, I/O lists, bills of materials and project reports.

## Requirements

- Windows with .NET Framework 4.8
- TIA Portal V21 with Openness, STEP 7, Safety, WinCC and WinCC Unified, and valid licenses
- Membership in the Windows group `Siemens TIA Openness`
- .NET SDK 8 or 9, or Visual Studio 2022, to build

V21 is the only supported version. Another version requires a rebuild against its Openness assemblies.

## Build

```powershell
.\build-v21.cmd
```

The output is written to `src\TiaMcpServer\bin\Release\net48`. The Siemens assemblies are located through
the Registry. If that fails, set `TiaPortalLocation` to the TIA Portal installation directory.
Restart the MCP client after every build.

## Running

| Executable | Use |
| --- | --- |
| `TiaMcpServer.exe` | Starts without a project. Connect with `Connect` or `ConnectToProject`. |
| `TiaMcpLauncherV21.exe` | Attaches to one authorized project that is already open. Also started by `run-mcp.cmd`. |

The launcher needs at least one of these environment variables:

| Variable | Meaning |
| --- | --- |
| `TIA_MCP_EXPECTED_PROJECT_PATH` | Full path of the authorized `.ap21` file. Recommended. |
| `TIA_MCP_PORTAL_PROCESS_ID` | Process ID of the TIA Portal window. If both are set, both must match. |

Command-line options:

- `--tia-major-version 21`
- `--logging`: `1` stderr, `2` debug output, `3` Windows Event Log. Omit it to disable logging.

The only transport is `stdio`.

## Client configuration

Claude Desktop (`%APPDATA%\Claude\claude_desktop_config.json`):

```json
{
  "mcpServers": {
    "tia": {
      "command": "C:\\TIA-MCP\\src\\TiaMcpServer\\bin\\Release\\net48\\TiaMcpServer.exe",
      "args": ["--tia-major-version", "21", "--logging", "1"]
    }
  }
}
```

Templates for Claude Desktop and VS Code are in [samples](samples/README.md). After connecting, call
`GetProjectDetails` and confirm the full project path before making changes.

## Documentation

| Document | Content |
| --- | --- |
| [Tool guide](docs/tools.md) | Tool behavior, parameters and limitations |
| [Hardware and PROFINET](docs/hardware-profinet.md) | Hardware workflow and network diagnostics |
| [Spreadsheet engineering](docs/planilha-engenharia.md) | Workbooks and generators (Portuguese) |
| [WinCC Unified screens](docs/telas-unified.md) | Shapes, tags and dynamizations (Portuguese) |
| [Error model](docs/error-model.md) | Exceptions and MCP error mapping |
| [Style guide](docs/style.md) | Code and documentation conventions |
| [Tests](tests/TiaMcpServer.Test/README.md) | Prerequisites and test selection |
| [Agent guide](AGENTS.md) | Rules for AI agents working in this repository |
| [Change log](CHANGELOG.md) | Release history |

## Repository layout

| Path | Content |
| --- | --- |
| `src/TiaMcpServer` | MCP server |
| `src/TiaMcpLauncherV21` | Launcher that attaches to an authorized project |
| `tests` | MSTest project |
| `tools` | Python stdio client and batch runner |
| `examples/planilhas` | Workbook templates |
| `samples` | MCP client configuration templates |

## License

See [LICENSE.txt](LICENSE.txt).

