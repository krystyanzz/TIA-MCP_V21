# TIA Portal

Follow the [repository agent rules](AGENTS.md) before working with TIA Portal.
Use the native `tia` MCP server first for all supported operations. Check the
tool inventory and verify the authorized project path with `GetProjectDetails`.
If native access is unavailable, use the repository MCP stdio client.
Respect the fallback, single-writer, test and project safety rules in AGENTS.md.

