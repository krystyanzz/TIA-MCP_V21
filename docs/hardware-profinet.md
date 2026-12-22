# Hardware and PROFINET

Paths are arrays of names that begin with the station. Keep slashes inside each name, for example
`["S7-1500/ET200MP station_4", "PLC_4"]`.

## Workflow

1. **Identify.** Get station names with `GetProjectTree`, slots with `ListDeviceModules`, and interface
   and port paths with `ReadHardwareNetwork`.
2. **Select parts.** Use `SearchHardwareCatalog` and match the exact article number and version to the
   approved parts list. Create missing stations or switches with `CreateDeviceFromCatalog`. Install
   missing GSDML files in the TIA Portal GSD manager and search again.
3. **Plug modules.** `PlugHardwareModule` takes the rack path, slot, unique module name, and the
   `articleNumber` and `typeIdentifier` copied from the same catalog record.
4. **Assign devices.** `AssignProfinetDevice` takes interface paths, a subnet name and an IO system name.
   Each interface must have one node, and the source one controller. If the remote device has several
   connectors, pass the zero-based `connectorIndex` from the `connectors` array of `ReadHardwareNetwork`,
   counting null entries. `verifyOnly: true` checks an existing assignment without writing.
5. **Connect ports.** `ConnectHardwarePorts` takes the two physical port paths, including the bus adapter
   when present. Check the port map against the drawing.
6. **Read back.** Check the slots, addresses and both sides of each link before `SaveProject`.

`PlugHardwareModule`, `AssignProfinetDevice` and `ConnectHardwarePorts` require `expectedProjectPath`.
Each call has its own transaction and returns `changed` and `saved`. Repeating a completed request returns
`changed: false`. A conflict aborts only that call; earlier calls remain in the open project.

## Diagnostics

These tools are read-only.

| Tool | Notes |
| --- | --- |
| `ReadNetworkSnapshot` | Interfaces and connected ports with peer paths. Omit `deviceNames` for all stations. `includeFreePorts: true` adds unused ports. |
| `ReadModuleIo` | Byte starts and bit lengths, including submodules. |
| `ReadPlcIoTags` | I/O tags of one PLC. |
| `AuditPlcIo` | Byte ranges registered with one CPU, including distributed I/O. Takes `cpuPath`. |
| `AuditProjectIo` | The same check for the address controllers of top-level station items. Audit nested controllers separately. |
| `AuditHardwareNetwork` | Hardware rows, reciprocal links, disconnected stations, missing assignments and CPU addresses. IP comparisons use named subnets. |

Interpreting address audits:

- Inputs and outputs are independent address spaces. Byte endpoints are inclusive.
- Gaps start at byte zero and end at the last registered byte. A gap does not guarantee availability.
- Overlaps mark shared bytes for review.
- Unassigned entries cover only invalid ranges returned by the controller. Use `ReadModuleIo` for modules
  outside it.

## Address assignment

`AutoAssignIoAddresses` takes `cpuPath`, `direction` (`Input` or `Output`) and `startByte`. Without
`applyPlan` it returns a preview. Pass the returned `planId` as `applyPlan`, with identical arguments, to
relocate the ranges. It rejects stale plans, shared addresses, cyclic moves and directions that have PLC
tags. Absolute addresses in code, HMI and external systems must be reviewed separately.

## Example calls

For `tools/tia_mcp_client.py`; replace the names with those of the selected project.

```json
[
  {"name": "GetProjectDetails"},
  {"name": "ReadHardwareNetwork", "arguments": {"deviceName": "S7-1500/ET200MP station_1"}},
  {"name": "ReadModuleIo", "arguments": {"deviceName": "S7-1500/ET200MP station_1"}},
  {"name": "ReadPlcIoTags", "arguments": {"softwarePath": "PLC_1"}}
]
```
