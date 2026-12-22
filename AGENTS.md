# Agent Guide

Rules for AI agents working with TIA Portal in this repository.

## TIA Portal access

- Use the repository MCP server for every supported operation, including reads, verification and saving.
  Use the native `tia` connection first and inspect its tools with `tools/list`. A configured server alone
  does not confirm a live connection.
- Verify the full project path with `GetProjectDetails` before project work and again before writing. If it
  differs from the authorized path, stop.
- If the native connection is unavailable, use `tools/tia_mcp_client.py` with the Release launcher and state
  which route was used. A missing native connection never justifies direct Openness access.
- Use direct PowerShell/Openness or desktop automation only for a missing capability or a confirmed server
  limitation. Explain the gap, release the first writer and recheck the project identity. Never use a
  fallback to bypass a conflict, permission or project guard.
- Tool availability does not authorize edits, saves, tests or downloads.

## Mutation safety

- Never change a production project. Connect only to the disposable `.ap21` copy explicitly authorized by
  the user.
- Run only one Openness writer per project. Never start a second batch while a call is active.
- For hardware, follow [Hardware and PROFINET](docs/hardware-profinet.md). Use exact catalog identifiers and
  station names, and read back slots, addresses, assignments and peers before saving.
- Reject duplicate object names before writing. Save only after object and point counts and a visual
  inspection agree with the expected result.
- Use `tools/tia_mcp_batch_runner.py` for long batches. Its checkpoint records completed calls; it does not
  prove the project contents.
- After an interrupted write, inspect the project, or delete the disposable target screen, before resolving
  the checkpoint. Never replay a batch blindly.

## Test execution

- Offer to run tests, stating prerequisites and side effects, and run them only after explicit user
  confirmation. Otherwise, provide the commands.
- The full suite can start TIA Portal and uses the paths in `tests/TiaMcpServer.Test/Settings.cs`. Never run
  it while an unrelated project is open. If one opens during a run, stop only the verified test process tree.
- With several Portal windows open, set `TIA_MCP_PORTAL_PROCESS_ID` to the authorized process and confirm
  that Openness reports the expected project path. A process command line is not proof.
- If the environment prevents a command from running, report the exact failure and do not retry destructively.

Commands and prerequisites are in the [test README](tests/TiaMcpServer.Test/README.md).

## Files

- Follow the [style guide](docs/style.md).
- Preserve the existing indentation, encoding (including the UTF-8 BOM) and CRLF line endings.
- Document relevant limitations in the commit message or the related document.

