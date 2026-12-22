# TiaMcpServer Guidelines

Follow the [root agent guide](../../AGENTS.md) and the [style guide](../../docs/style.md).

- Place MCP tools under `ModelContextProtocol/` and Siemens API wrappers under `Siemens/`.
- Keep reusable Openness operations in the server so that every client can call them through MCP.
- Prefer typed Siemens V21 APIs. Do not add guessed reflective members without first checking the public
  surface of the installed V21 assemblies.
- Report progress of long operations through `Microsoft.Extensions.Logging` to stderr. stdout is reserved
  for JSON-RPC.
- Batch tools must fail on partial results and reject name conflicts before writing.
