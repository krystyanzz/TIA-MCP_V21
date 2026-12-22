# Tool Guide

This guide covers behavior that the tool schemas do not make obvious. List every tool and its arguments with:

```powershell
py tools/tia_mcp_client.py --list-tools
```

## General behavior

- Every tool declares whether it is read-only or destructive. Calls run one at a time.
- Nothing is saved automatically. `CloseProject` refuses unsaved changes unless `discardChanges` is true.
- `GetBlocks`, `GetTypes`, `GetDevices` and `GetBlocksWithHierarchy` return a summary. Pass
  `includeDetails` for all attributes. Block and type lists are paged with `offset` and `limit`.
- Most generators apply in one call. Use `previewOnly=true`, or `apply=false` where offered, to preview.
  `AutoAssignIoAddresses` and `SetUnifiedStartScreen` preview first and need a value from that preview.
- HMI tags, dynamizations, PLC tags and generators apply entirely or not at all. Shape batches keep the
  shapes that succeeded and report the others.
- After a failed or interrupted write, inspect the project before retrying.

## Projects

- `GetProjectDetails` returns the exact project path and language settings.
- `OpenProject` requires the current project to be closed first.
- `CreateNewProject` creates a project only in a new directory.
- `ReconnectProject` selects a project that is already open, by full path, after a disconnect.

## PLC software

| Tool | Notes |
| --- | --- |
| `ExportBlock` | Needs the full `blockPath`, such as `Group/Subgroup/Name`. A bare name returns an error with suggestions. |
| `ExportBlocks`, `ExportTypes` | Skip inconsistent objects and list them under `Inconsistent`. |
| `ExportAsDocuments`, `ImportFromDocuments` | SIMATIC SD format (`.s7dcl`, `.s7res`), also available in bulk. |
| `ExportPlcSources` | One file per block, type and tag table, suited to Git. Use one folder per PLC. Edited files are kept, or copied to `.bak` before being overwritten. |
| `GeneratePlcBlocksFromScl` | Needs `overwrite=true` to replace existing objects. Lists blocks left inconsistent by syntax errors. |
| `ExportPlcTagsToFile`, `ImportPlcTagsFromFile` | CSV with `Table;Name;DataType;Address;Comment` or the Portuguese names. Tags missing from the file are kept. |
| `CreateWatchTable` | Creates monitoring entries only. |
| `ListPlcExternalSources` | Check it after a generation error, before reusing a source name. |
| `DeletePlcExternalSource` | Keeps the blocks already generated from the source. |
| `CompileSoftware` | Accepts nested PLC paths. For Unified software it compiles the owning panel, so panel-wide errors such as passwords can fail the result. |
| `AuditCrossReferences` | Reports candidates for review. External and indirect access may be missing, so an unused candidate is not proof that it can be deleted. |

## PLC generators

The generated blocks are not called from any OB and have no safety rating. Compile and validate them in
simulation before use.

- **`GenerateBooleanFc`** creates a LAD, FBD or SCL function that computes `ResultOk` as the AND of
  `conditions`. Use `!` to negate and `|` for OR: `["Auto|Manual", "!Fault"]` means
  `(Auto OR Manual) AND NOT Fault`. FBD accepts 2 to 32 unique inputs. Only local parameters are used.
- **`GenerateValveControl`** takes `blockName`, `openMs` and `closeMs` (1 to 3600000). The block needs
  `CycleMs` (1 to 60000) and edge-triggered requests. Loss of `Permit` or `StopMotion` stops the motion.
  Release both requests before `ResetFault`.

  | `FaultCode` | Meaning |
  | --- | --- |
  | 1 | Contradictory feedback |
  | 2 | Simultaneous commands |
  | 3 | Invalid cycle |
  | 4 | Reversal |
  | 5 | Opening timeout |
  | 6 | Closing timeout |

- **`GeneratePlcDataBlocks`** and the other spreadsheet generators are described in
  [planilha-engenharia.md](planilha-engenharia.md).

## Engineering documents

These exports write new files and do not overwrite existing ones.

- `GenerateIoListExcel` creates one `.xlsx` sheet per PLC, with local and remote slots and matching tags.
  Individual outputs are mapped only for 6ES7526-2BF00-0AB0 and the eight-bit 6ES7522-1BF00-0AB0; other
  ranges keep the recorded byte and bit length.
- `GenerateProjectDocumentation` creates an `.html` report with hardware, network findings, PLC blocks and
  I/O tables.
- `ExportBillOfMaterials` creates an `.xlsx` list and can compare it with an approved
  `OrderNumber;Quantity` file.

## WinCC Unified

Shapes, tags and dynamizations are described in [telas-unified.md](telas-unified.md).

- `CreateUnifiedStatusScreen` creates an 800 x 480 root screen with one to eight existing Boolean tags.
- `SetUnifiedStartScreen` changes the start screen. Omit `expectedCurrent` to preview, then pass the
  returned `current` to apply.
- `AuditUnifiedLayout` reports objects outside the screen and overlapping rectangles. Intentional overlays
  may be listed, and unsupported geometries are listed separately.
- `ReadUnifiedPolygonPoints` returns absolute coordinates. V21 may store extra copies of the last vertex.
- `ListUnifiedFaceplateTypes` reports a limitation when faceplates cannot be told apart from other types.

## Libraries

`ListLibraryContent`, `CreateFromLibrary` and `SaveToProjectLibrary` reuse blocks and data types.

## Known limitations

- TIA Portal does not export inconsistent blocks or types. Compile first.
- Importing LAD blocks from SIMATIC SD documents may fail if the `.s7res` file lacks en-US text for any item.
- Data blocks and blocks with mixed programming languages may not be exportable as SIMATIC SD documents.
- TIA Portal can refuse hardware creation when the corresponding STEP 7 or WinCC license is missing.
- MTP Unified panels and PC Runtime Unified are different targets. The latter needs a PC station.
