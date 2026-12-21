# src/TiaMcpServer Guidelines

## TIA operations

Use this MCP server first, including for readback. See the [root agent policy](../../AGENTS.md)
and [hardware workflow](../../README.md#hardware-and-profinet). Keep reusable Openness
operations in the server so future agents can call them via MCP.

- Adhere to repository-wide style rules in [`../../style.md`](../../style.md).
- Place new MCP tools under `ModelContextProtocol/` and Siemens API wrappers under `Siemens/`.
- Prefer typed Siemens V21 APIs for validated Unified shapes. Do not add guessed
  reflective members without first recording the installed V21 public surface.
- Long Openness mutations must emit progress through `Microsoft.Extensions.Logging`
  to stderr; stdout is reserved for MCP JSON-RPC.
- Batch tools must fail on partial results and reject name conflicts before mutation.

## Agent Policy

- Follow the root [`AGENTS.md`](../../AGENTS.md) for general guidance.
- Tests and operations that depend on the user environment (e.g., TIA Portal) should only be run after explicit user confirmation.
