# TiaMcpServer.Test

MSTest project for the portal connection, projects, devices, PLC software and MCP tools.

## Tests that do not need a project

These tests do not connect to TIA Portal:

```powershell
dotnet test --filter "FullyQualifiedName~TestFileTools|FullyQualifiedName~TestImprovements|FullyQualifiedName~TestSafetyFixes|FullyQualifiedName~TestUnifiedScreenPlanning"
```

## Integration tests

> The full suite can start TIA Portal and uses the project, session, export and Save As paths in
> `Settings.cs`. Check those paths first, and never run it while an unrelated project is open.

Prerequisites:

- The [requirements of the server](../../README.md#requirements)
- `TiaPortalLocation` set to the installation directory if the Registry lookup fails
- A V21 project created from `assets/TestProject1.zap20`, a V20 archive that must be migrated manually in
  TIA Portal. Do not rename the archive.
- A multiuser session `TestSession1`, created manually, for the session tests

Run the full suite from the repository root with `dotnet test`.

### Selecting a TIA Portal window

With several windows open, set the process ID of the authorized one. To check that it exposes the expected
project, also set the path and run the read-only test:

```powershell
$env:TIA_MCP_PORTAL_PROCESS_ID = '4560'
$env:TIA_MCP_EXPECTED_PROJECT_PATH = 'C:\path\to\authorized-backup.ap21'
dotnet test --filter "FullyQualifiedName=TiaMcpServer.Test.TestOpenBackup.TargetedPortal_ExposesExpectedOpenProject"
```

The test fails if Openness reports no project, which is common when another TIA Portal instance already
holds the same project file.
