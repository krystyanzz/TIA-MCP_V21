# TIA-Portal MCP-Server

## Hardware and PROFINET

All AI agents must use this server for supported TIA operations. Follow [AGENTS.md](AGENTS.md) for project selection,
single-writer access and fallback rules. Restart the MCP client after rebuilding. Discover
tools with `tools/list`. With the Release launcher, set `TIA_MCP_PORTAL_PROCESS_ID` to the
authorized main PID and confirm the full path using `GetProjectDetails`.

### Native Codex connection

Open the authorized local project before starting a fresh Codex session in this
repository. Check `codex mcp get tia` for registration, then use the native
`GetProjectDetails` tool to verify connectivity and the exact path. The local
`.codex/config.toml` points to the Release V21 launcher. Its
`TIA_MCP_EXPECTED_PROJECT_PATH` selects exactly one open project by full path
through Openness. If a PID is also supplied, both must match. The launcher
checks the attached local project again before serving requests. This selection
applies at startup. Recheck the project before writes. After changing targets,
update the machine-local path and restart the session.

### Spreadsheet engineering for V21

The Release server exposes 129 tools. Start a fresh MCP session after updating.
Every tool declares whether it is read-only or destructive, tool calls run one at
a time, and `CloseProject` refuses unsaved changes unless `discardChanges` is true.
See the [six spreadsheet tools and validation report](docs/ENGENHARIA_18.md)
and [example workbook](output/engenharia18/Modelo_Engenharia.xlsx).
Preview each section with the full expected project path. Review its plan and
pass its planId as applyPlan only for the approved section. Inspect the results
with ImportEngineeringSpreadsheet and inspectOnly=true before saving.
No automatic save, download or Runtime activation is performed.

Behaviour worth knowing:

- Listings (`GetBlocks`, `GetTypes`, `GetDevices`, `GetBlocksWithHierarchy`) return a summary;
  pass `includeDetails` for every TIA attribute. Block and type lists are paged (`offset`, `limit`).
- Generators apply in one call. Pass `previewOnly=true` (or `apply=false`) to only preview.
- HMI tags, animations, PLC tags and generators apply entirely or not at all. Shape batches keep
  the shapes that succeeded and report the others.
- `GeneratePlcBlocksFromScl` needs `overwrite=true` to replace existing objects, and lists blocks
  left inconsistent by syntax errors.
- Bulk loading: `CreateUnifiedTagsFromFile` (CSV) and `CreateUnifiedShapesFromFile` (JSON).
- Also available: `FindReferences`, `ListSoftwareUnits`, `ListLibraryContent`,
  `CreateFromLibrary`, `SaveToProjectLibrary`, `DeletePlcTagTable`.
- PLC tags by CSV: `ExportPlcTagsToFile` and `ImportPlcTagsFromFile`
  (`Table;Name;DataType;Address;Comment`, or the Portuguese names). Tags missing from the file are kept.
- `ExportPlcSources` writes one file per block, type and tag table, ready for Git.
- `ExportBillOfMaterials` (XLSX, optionally compared with an approved `OrderNumber;Quantity` list).
- Watch tables: `CreateWatchTable` (monitor only), `ListWatchTables`, `DeleteWatchTable`.

### Engineering tools for V21

Use the exact authorized local `.ap21` path as `expectedProjectPath`. The tools
below operate offline. Preview and review every proposed change. No tool in this
table saves, downloads or starts a PLC.

| Tool | Use and boundaries |
| --- | --- |
| `ReconnectProject` | After an explicit disconnect, select an already open local file by full path. The launcher PID remains pinned. `GetProjectDetails` can reattach a stale project handle only for the configured file. |
| `AuditHardwareNetwork` | Returns hardware rows, station interfaces, reciprocal links, disconnected stations, missing assignments and CPU address audits. IP comparisons use named subnets. Verify findings against the intended installation. |
| `GenerateIoListExcel` | Pass a new absolute `outputPath` ending in `.xlsx`. Creates one sheet per PLC, with local and remote slots and exact tag matches. Only 6ES7526-2BF00-0AB0 and the eight-bit 6ES7522-1BF00-0AB0 have individual output mapping. Other ranges keep the recorded byte and bit length. |
| `GenerateProjectDocumentation` | Pass a new `.html` path. Includes hardware, network findings, PLC block inventory and the same I/O tables. Neither export overwrites a file. |
| `AutoAssignIoAddresses` | Supply `cpuPath` as an array, `direction` as Input or Output, and `startByte`. Omit `applyPlan` for preview. Pass the returned `planId` as `applyPlan` with identical arguments to relocate. The transaction reserves each complete range, including status bytes. It rejects stale plans, shared addresses, cyclic moves and changes in directions with PLC tags. Review absolute code, HMI and external references separately. Read back and compile before saving. |
| `GenerateBooleanFc` | Supply `softwarePath`, a fresh `blockName`, `language` LAD, FBD or SCL and `conditions` such as `["ReadySignal","!FaultSignal"]`. The FC computes ResultOk by ANDing conditions. FBD accepts 2 to 32 unique Boolean inputs. Use `\|` within a condition for OR, e.g. `["Automatico\|Manual","!Falha"]` generates `(Automatico OR Manual) AND NOT Falha`. Only local parameters are used. Preview by default. Use `apply: true` for creation. Compile separately. No automatic OB call. |
| `CreateUnifiedStatusScreen` | Preview an 800 x 480 root screen with one to eight existing Boolean `tagNames`. Pass `hmiDeviceName`, a new `screenName` and `apply: true` for creation. Inspect the screen after a partial failure. |
| `SetUnifiedStartScreen` | Select a root screen. Omit `expectedCurrent` for preview, then supply the returned `current` to change the startup screen. |
| `AuditUnifiedLayout` | Checks off-screen bounds and rectangle intersections. Intentional overlays may appear. Unsupported geometries are listed separately. |

`CompileSoftware` accepts nested PLC paths and compiles the owning panel for
Unified software. Panel-wide password errors can prevent a successful compile
even when all screen bindings exist. The server leaves credentials unchanged.

### Hardware workflow

1. Get station names with `GetProjectTree`. Use `ListDeviceModules` for slots and
   `ReadHardwareNetwork` for interface and port paths. A path is an array of names
   beginning with the station. Keep slashes inside each name.
2. Use `SearchHardwareCatalog` and match the exact article and version to the approved
   parts list. Use `CreateDeviceFromCatalog` for a missing remote station or switch.
   Install missing GSDML files in the TIA GSD manager and search again.
3. `PlugHardwareModule` takes the rack path, slot, unique module name and both
   `articleNumber` and `typeIdentifier` copied verbatim from the same catalog record.
4. `AssignProfinetDevice` uses interface paths, a subnet name and an IO system name.
   Select a single node on each interface and one controller on the source.
   If the remote has multiple connectors, pass the zero-based `connectorIndex`
   from the `connectors` array in `ReadHardwareNetwork`. Keep null entries when
   counting positions. Set `verifyOnly: true` to check an existing assignment
   without starting a transaction. Missing or conflicting assignments fail.
   `ConnectHardwarePorts` uses the two physical port paths, including a bus adapter
   when present. Verify the port map against the drawing.
5. Read back the slots and both sides of each link. `ReadModuleIo` reports byte starts
   and lengths in bits, including submodules. Its channel mapping covers the eight
   outputs of 6ES7526-2BF00-0AB0 in the first output byte. Match addresses to
   `ReadPlcIoTags` for the owning PLC. Keep missing signal names blank.
6. Hardware writes through these three tools require `expectedProjectPath` for the authorized local
   .ap21 copy. Each call has its own transaction and returns `changed` and `saved`.
   A matching repeated request returns `changed: false`. A conflict aborts that call.
   Previous calls remain in the open project. Inspect results before `SaveProject`.

### Read-only diagnostics

- `AuditProjectIo` checks address controllers on top-level station items in one
  request. It uses the same byte-range rules as `AuditPlcIo`. Inspect nested
  controllers separately using their exact item path.
- `ListPlcExternalSources` takes `softwarePath` and returns root source names.
  Inspect this list after a generation error before retrying with the same name.
- `ReadUnifiedPolygonPoints` takes `hmiDeviceName`, `screenName` and `itemName`.
  It returns absolute coordinates in native order. V21 may store extra copies of
  the last vertex. Check the ordered vertices and any trailing copies on readback.
- `ListUnifiedFaceplateTypes` can prove absence when the local project type
  library is empty. If the panel lacks enumeration and the library contains
  entries, the tool reports the limitation.
- Device creation passes the main item name first and the station name second
  to Openness. Inspect names on older projects before reusing scripts that
  compensated for the previous argument order. `OpenProject` requires closing
  the current project explicitly.


- `ReadNetworkSnapshot` returns station interfaces and connected physical ports
  with peer paths. Omit `deviceNames` for all stations or pass a nonempty array
  of unique station names. Use `includeFreePorts: true` to list unused ports.
  The server reads stations sequentially. Avoid concurrent engineering changes.
- `AuditPlcIo` takes a CPU item path, for example
  `{"cpuPath":["S7-1500/ET200MP station_4","PLC_4"]}`. It compares byte ranges
  registered with this CPU, including distributed I/O. Inputs and outputs have
  independent address spaces. Run once per CPU. Byte endpoints are inclusive.
  Gaps start at byte zero and stop at the last registered byte. A gap does
  not guarantee availability. Overlaps flag shared bytes for review. Unassigned
  entries are limited to invalid ranges returned by the controller. Use
  `ReadModuleIo` separately to inventory modules outside the controller.
- `py tools/tia_mcp_client.py --list-tools --exe src/TiaMcpServer/bin/Release/net48/TiaMcpLauncherV21.exe`
  lists the tools and argument schemas across all pages.

Example read calls for `tools/tia_mcp_client.py` with the V21 launcher. Substitute names
from the selected project.

```json
[
  {"name":"GetProjectDetails"},
  {"name":"ReadHardwareNetwork","arguments":{"deviceName":"S7-1500/ET200MP station_1"}},
  {"name":"ReadModuleIo","arguments":{"deviceName":"S7-1500/ET200MP station_1"}},
  {"name":"ReadPlcIoTags","arguments":{"softwarePath":"PLC_1"}}
]
```

> Never run Unified screen generation against a production project. Use an explicitly
> authorized disposable `.ap21` copy and only one Openness writer at a time.

A MCP server which connects to Siemens TIA Portal.

## WinCC Unified screen generation

There are two separate generation paths:

- The typed native-shape path targets TIA Portal V21 for `Line`,
  `Rectangle`, `Ellipse`, `Circle`, `Polyline`, `Polygon`, `Text` creation attempts,
  `IOField`, internal tags, and tag color dynamizations. The main tools are
  `CreateUnifiedShapes`, `DeleteUnifiedShapes`, `DeleteUnifiedScreenIfExists`,
  `CreateUnifiedTags`, and `CreateUnifiedDynamizations`.
- `CreateUnifiedScreenFromPlan` is no longer exposed as a tool: it could not create
  screen items with the V21 API. `ValidateUnifiedScreenPlan` remains available.

Read-only discovery remains available through `ListUnifiedHmiDevices`,
`ListUnifiedScreens`, `InspectUnifiedReferenceScreen`, and
`ListUnifiedFaceplateTypes`.

Rectangle fill-level properties (`alternateBackColor`, `showFillLevel`, `fillLevel`
and `fillDirection`), IO-field font/border properties and direct tag-property
dynamizations are supported by the typed path. A validated Etapa 1 example is under
`examples/tanque-do-vitin-etapa1`; its generator creates a 1280×800 tank screen with
native vector labels, internal tags and animations.

## Project, catalog and PLC helpers

- `GetProjectDetails` reads the exact project path and project-language settings.
- `SearchHardwareCatalog` returns exact installed catalog type identifiers.
- `CreateNewProject` creates a project only in a new target directory.
- `CreatePlcDevice` and `CreateDeviceFromCatalog` create catalog devices without
  saving automatically.
- `GeneratePlcBlocksFromScl` imports a UTF-8 external SCL source and generates blocks
  when a licensed PLC software target is available.
- `DeletePlcBlock` removes one exact PLC block without saving automatically.
- `DeletePlcExternalSource` removes one exact external source while preserving its
  already generated blocks.

The disposable Etapa 1 tank example generator now emits V21 SimaticML/FlgNet.
`tools/generate_tank_stage1_fbd.py --final` generates the
44-network `FB_TankStage1` and the FBD `Main` call. The validated project compiled
with zero errors and warnings; the original SCL file remains only as an offline
historical reference.

An MTP Unified panel is a WinCC Unified target; it is distinct from PC Runtime
Unified, which requires a PC station/runtime application. Hardware creation can also
be refused by TIA when the corresponding STEP 7 or WinCC engineering license is not
installed.

Prerequisites are Windows, .NET Framework 4.8, TIA Portal/WinCC Unified V21 with a
valid license, and membership in `Siemens TIA Openness`. The build resolves the
installed modular V21 Openness assemblies from the Registry or `TiaPortalLocation`
with `Copy Local` disabled. Version-specific capabilities are checked at runtime and
missing APIs produce explicit errors.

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

For large native drawings, generate call files and execute them through one MCP
session with durable checkpoints:

```powershell
python .\tools\make_ship_tiago_painted_batch_calls.py --project D:\TIA-Work\Copy\Project.ap21
python .\tools\tia_mcp_batch_runner.py .\tmp\tiago_svg_painted_batches --plan-only
python .\tools\tia_mcp_batch_runner.py .\tmp\tiago_svg_painted_batches
```

If a call is interrupted, the runner records an in-flight batch and refuses to
guess whether it completed. Inspect or clean the target screen before resolving
that checkpoint. See [Unified screen generation](docs/UNIFIED_SCREEN_GENERATION.md)
and [continuous learning](docs/CONTINUOUS_LEARNING.md).

### Building for TIA Portal V21

Use Visual Studio 2022 or a modern .NET SDK. Do not invoke
`C:\Windows\Microsoft.NET\Framework\...\MSBuild.exe`; that legacy MSBuild does not
understand the SDK-style projects used by this solution.

The simplest command is:

```powershell
.\build-v21.cmd
```

Or compile the server manually, without building the environment-dependent tests:

```powershell
$env:TiaPortalLocation = 'C:\Program Files\Siemens\Automation\Portal V21'
dotnet restore .\src\TiaMcpServer\TiaMcpServer.csproj
dotnet build .\src\TiaMcpServer\TiaMcpServer.csproj -c Release --no-restore
```

The executable is generated under
`src\TiaMcpServer\bin\Release\net48\TiaMcpServer.exe`. To build the complete solution
(including the test assembly), use `dotnet build .\TiaMcpServer.sln -c Release` only
after the server project builds successfully.

`run-mcp.cmd` starts the V21 server with logging directed to stderr and forwards any
additional arguments supplied by the caller.

Maintained by **Paulo Leal Taveira** — fork of [heilingbrunner/tiaportal-mcp](https://github.com/heilingbrunner/tiaportal-mcp) with additional fixes and extensions.

## Features

- Connect to a TIA Portal instance
- Browse and interact with TIA Portal projects
- Perform basic project operations from within VS Code

## Requirements

- __.net Framework 4.8__ installed
- __Siemens TIA Portal V21__ installed and running on your machine
- If auto-discovery through the Openness Registry is unavailable, set `TiaPortalLocation` to `C:\Program Files\Siemens\Automation\Portal V21`
- User must be in Windows User Group `Siemens TIA Openness`

## TIA-Portal Versions

- __V21__ is the default and only supported version of this build. Rebuild against the matching modular Siemens assemblies to target another TIA Portal version.
- Export as documents (.s7dcl/.s7res) via `ExportAsDocuments`/`ExportBlocksAsDocuments` requires TIA Portal V21.
- Import from documents (.s7dcl/.s7res) via `ImportFromDocuments`/`ImportBlocksFromDocuments` also requires TIA Portal V21.

## Known Limitations

- As of 2025-09-02: Importing Ladder (LAD) blocks from SIMATIC SD documents requires the companion `.s7res` file to contain en-US tags for all items; otherwise import may fail. This is a known limitation/bug in TIA Portal Openness.
- `ExportBlock` requires a fully qualified `blockPath` like `Group/Subgroup/Name`. If only a name is provided, the MCP server returns `InvalidParams` and may include suggestions for likely full paths.
- Non-empty static `HmiText.Text` may fail with `invalid format`; revalidate this on
  the target V21 project. Native vector polylines remain the safe workaround for
  static labels; failed item creation attempts to delete its partial object.
- `HmiSoftware` on this installation does not expose a supported `ICompilable`
  service. The server intentionally does not compile Unified software.
- A `CreateUnifiedShapes` call is not a project transaction. Preflight now rejects
  duplicate/existing names, but an unexpected mid-call Siemens failure still requires
  inspection or disposable-screen cleanup before retrying.

## Testing

- See `tests/TiaMcpServer.Test/README.md` for environment prerequisites and test asset setup.
- Standard command: `dotnet test` (run from the repo root).
- The full suite can start/connect to TIA Portal and uses fixed paths from
  `tests/TiaMcpServer.Test/Settings.cs`; never run it while an unrelated project is open.
- With several Portal windows, set `TIA_MCP_PORTAL_PROCESS_ID` to select one exact PID.
- Pure Unified planning tests: `dotnet test --filter "FullyQualifiedName~TestUnifiedScreenPlanning"`.
- Test execution policy: offer to run tests, but only execute after explicit user confirmation. Details in `AGENTS.md`.

## Contributing

- See `AGENTS.md` for guidance on working with agentic assistants and the test execution policy (offer to run tests only with explicit user confirmation).

## Error Handling (ExportBlock)

- The Portal layer throws `PortalException` with a short message and `PortalErrorCode` (e.g., NotFound, ExportFailed), and attaches `softwarePath`, `blockPath`, `exportPath` in `Exception.Data` while preserving `InnerException` on export failures.
- The MCP layer maps these to `McpException` codes. For `ExportFailed`, it includes a concise reason from the underlying error; for `NotFound`, it returns `InvalidParams` and may suggest likely full block paths if a bare name was provided.
- Consistency required: TIA Portal never exports inconsistent blocks/types. Single export returns `InvalidParams` with a message to compile first. Bulk export skips inconsistent items and returns them in an `Inconsistent` list alongside `Items`.
- Standardization: Exception context metadata is attached in a single catch per portal method right before rethrow, not at inline throw sites. See `docs/error-model.md`.
- This standardized pattern currently applies to `ExportBlock` and will expand incrementally.

## Transports

- Supported today: `stdio`
  - Program wires `AddMcpServer().WithStdioServerTransport()`.
  - For stdio, logs must go to stderr to avoid corrupting JSON-RPC.
- Available via SDK: `stream` (custom streams)
  - The SDK exposes `WithStreamServerTransport(Stream input, Stream output)` which can be used to host over TCP sockets or other streams.
  - Not wired in this repo yet.
- HTTP/Streamable HTTP: not implemented yet
  - The current ModelContextProtocol .NET package in use (0.3.0-preview.4) does not provide an HTTP server transport out of the box.
  - Plan (see TODO): add `--transport http`, `--http-prefix`, and `--http-api-key`, host with `HttpListener`, and route POST `/mcp` to the MCP handlers. Later align with MCP Streamable HTTP spec.

## Copilot Chat

- Example mcp.json, when using VS Code extension [TIA-Portal MCP-Server](https://marketplace.visualstudio.com/items?itemName=JHeilingbrunner.vscode-tiaportal-mcp) and TIA Portal V21
  ```json
  {
      "servers": {
          "vscode-tiaportal-mcp": {
          "command": "c:\\Users\\<user>\\.vscode\\extensions\\jheilingbrunner.vscode-tiaportal-mcp-<version>\\srv\\net48\\TiaMcpServer.exe",
          "args": [
              "--tia-major-version",
              "21"
          ],
          "env": {}
          }
      }
  }
  ```

## Claude Desktop

- Create/Edit to add/remove server to `C:\Users\<user>\AppData\Roaming\Claude\claude_desktop_config.json`:

  ```json
  {
    "mcpServers": {
      "vscode-tiaportal-mcp": {
        "command": "<path-to>\\TiaMcpServer.exe",
        "args": ["--tia-major-version", "21", "--logging", "1"],
        "env": {
          "TiaPortalLocation": "C:\\Program Files\\Siemens\\Automation\\Portal V21"
        }
      }
    }
  }
  ```

## PLC design tools for V21

Use the exact expectedProjectPath and softwarePath for each tool. Both generators preview by default.
Review the source and pass the returned planId as applyPlan with the same arguments to create new objects.
They keep MCP_ external sources. Inspect the project after any failure before retrying. Compile and verify before saving separately.

- GeneratePlcDataBlocks reads an absolute workbookPath. Use a dedicated .xlsx with UDTs (Nome, Campo, Tipo)
  and DBs (Nome, Campo, Tipo, ValorInicial). One field per row. Types include Bool, Int, DInt, UInt, UDInt,
  Real and UDTs defined in the workbook. Leave structured initial values blank. Use TRUE or FALSE text for Boolean values.
  Nested dependencies are ordered automatically. Formulas and duplicate fields are rejected.
- GenerateValveControl takes blockName, openMs and closeMs (1 to 3600000). The isolated laboratory FB
  requires CycleMs (1 to 60000) and edge-triggered requests. Loss of Permit or StopMotion stops motion.
  FaultCode values 1 through 6 indicate contradictory feedback, simultaneous commands, invalid cycle,
  reversal, opening timeout and closing timeout respectively. Release both requests before ResetFault.
  Validate startup, timing, restart and interlocks in simulation before use. No safety rating or physical mapping.
- AuditCrossReferences scans native UsedBy references on PLC blocks and tags. Review skipped objects and
  candidate findings. Multiple writers count distinct referencing objects. External and indirect access may
  be absent. An unused candidate is insufficient evidence for deletion.
