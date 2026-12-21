# TiaMcpServer.Test

MSTest project verifying portal connectivity, project handling, devices, and MCP server behavior.

## Environment Prerequisites

- .NET Framework 4.8 installed
- Siemens TIA Portal V21 installed and running
- User in Windows group "Siemens TIA Openness"
- Env var `TiaPortalLocation` set to `C:\\Program Files\\Siemens\\Automation\\Portal V21` when Registry auto-discovery is unavailable

## Test Assets
- `assets/TestProject1.zap20` – untouched V20 source archive retained for manual migration in TIA Portal V21; do not rename it. Create the V21 project configured in `Settings.cs` before running integration tests.
- `TestSession1.als21` – create this multi-user session manually for session tests.

See `Settings.cs` for configuration options such as project paths and timeouts.

## Integration Safety

The full suite is not isolated. It can start a TIA Portal child process and uses the
project, session, export, and Save As paths hard-coded in `Settings.cs`. Verify those
fixtures and directories first, and never run the full suite while an unrelated user
project is open.

When several Portal windows are running, select the explicitly authorized one:

```powershell
$env:TIA_MCP_PORTAL_PROCESS_ID = '4560'
```

For a read-only proof that this PID really exposes the expected open backup, also set
the exact path and run the dedicated test:

```powershell
$env:TIA_MCP_EXPECTED_PROJECT_PATH = 'C:\path\to\authorized-backup.ap21'
dotnet test --filter "FullyQualifiedName=TiaMcpServer.Test.TestOpenBackup.TargetedPortal_ExposesExpectedOpenProject"
```

The test fails if the Portal process exists but Openness advertises no project. This
commonly occurs when another Portal instance already owns the same project file.

The pure Unified planning tests do not connect to TIA Portal:

```powershell
dotnet test --filter "FullyQualifiedName~TestUnifiedScreenPlanning"
```

## Test Execution Policy

- Offer to run tests, but only execute them after explicit user confirmation. See root `AGENTS.md` for details.
