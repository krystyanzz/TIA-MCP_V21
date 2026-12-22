# Agents Guide

## Required TIA workflow for all AI agents

- Every AI agent working with TIA Portal in this repository must use the repository
  MCP server for supported operations, including reads, verification and saving.
  Use the native `tia` connection first. Inspect its tool inventory (`tools/list`)
  and verify the full project path with `GetProjectDetails` before project work.
  A configured server alone does not confirm a live connection.
- If native integration is unavailable, use `tools/tia_mcp_client.py` with the Release
  launcher over stdio. State which route was used. A missing native connection alone
  never justifies direct Openness access. If the project path differs, stop.
  Tool availability does not authorize edits, saves, tests or downloads.
- Check `GetProjectDetails` against the authorized full path before writing. For hardware,
  follow [Hardware and PROFINET](README.md#hardware-and-profinet). Use exact installed catalog
  identifiers and station names. Read back slots, addresses, assignments and peers before saving.
- Use direct PowerShell/Openness or desktop automation only for a missing capability or
  a confirmed server limitation. Explain the gap, release the first writer and recheck
  project identity. After an interrupted write inspect the state before any retry.
  Never use a fallback to bypass a conflict, permission or project guard.

This repository can be used with agentic coding assistants. Follow these guidelines to collaborate safely and efficiently.

## Test Execution Policy

- Offer to run tests, but only run them after explicit user confirmation.
- Tests may require user‑specific environment conditions (e.g., installed TIA Portal, licenses, PLC project assets), so do not assume they will pass in your environment.
- When offering to run tests, clearly state prerequisites and potential side effects.
- If the user declines or does not respond, provide concise instructions for the user to run tests locally instead of running them yourself.
- The full suite is integration-heavy: it can start a TIA Portal child process and uses
  the project, session, export, and Save As paths in `tests/TiaMcpServer.Test/Settings.cs`.
  Never run it while an unrelated user project is open. If a project opens while the
  suite is active, stop only the verified test process tree before it can attach.
- When the user explicitly authorizes one of several Portal windows, set
  `TIA_MCP_PORTAL_PROCESS_ID` to that main Portal PID. Confirm that Openness advertises
  the expected non-empty project path; a process command line alone is not proof that
  the project finished opening.

### Standard Commands

```powershell
dotnet test
```

Pure Unified planning tests, which do not connect to TIA Portal, can be selected with:

```powershell
dotnet test --filter "FullyQualifiedName~TestUnifiedScreenPlanning"
```

If tests need to write to temporary locations or access external resources, note these requirements up front.

## How To Ask For Confirmation

Use clear, actionable language. For example:

- "I can run `dotnet test` to validate the changes. Some tests require TIA Portal and project assets on this machine. Do you want me to run them now?"
- If approved: proceed and summarize results. If not approved: provide steps the user can run.

## Environment Considerations

- Respect the user's environment constraints (e.g., offline, restricted permissions, licensed software).
- If a command fails due to environment limitations, do not retry destructively; report the exact failure and suggest alternatives.
- Document any meaningful limitations or deviations in the commit message or relevant README, per the Contributor Guidelines.

## TIA Portal Mutation Safety

- Never mutate a production TIA project. Connect only to the exact disposable `.ap21`
  path explicitly authorized by the user and verify the path returned by the server.
- Run only one Openness writer against a project. Never start a second batch while a
  previous `CreateUnifiedShapes` call is still active.
- Use `tools/tia_mcp_batch_runner.py` for long generated batches. Its checkpoint is
  evidence about completed calls, not proof of project contents.
- An interrupted in-flight batch has uncertain state. Inspect or delete the disposable
  target screen before resolving the checkpoint; never replay it blindly.
- Reject duplicate object names before mutation. Save only after object/point counts
  and a visual inspection agree with the generated model.
- `CreateUnifiedScreenFromPlan` is not exposed as a tool. Use the validated typed
  `CreateUnifiedShapes` path for native Line/Polyline/Polygon/basic-shape work.


## Formatting & Encoding

- Preserve existing indentation style (tabs vs. spaces).
- Do not modify file encodings; keep UTF-8 BOM where present.
- Ensure Windows CRLF line endings are retained when editing files.
