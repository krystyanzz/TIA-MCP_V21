# Change Log

## [Unreleased]

### Added

- PLC tags by CSV, source export for Git, bill of materials and watch tables
- Reference search, Software Units, library access and tag table deletion
- Bulk loading of Unified tags (CSV) and shapes (JSON)

### Changed

- Listings are summarized and paged; PLC and HMI lookups are cached; batches run in transactions
- Tools declare read-only or destructive behavior, and calls run one at a time
- `CloseProject` refuses unsaved changes unless `discardChanges` is true
- Documentation reorganized into topic guides under `docs/`

### Fixed

- Exports stay inside the selected folder, and tag exports only write `.csv` files
- `ExportPlcSources` keeps edited files and refuses the folder of another PLC
- SIMATIC SD document export
- `DeleteUnifiedTags` deletes all requested tags or none
- SCL overwrite protection finds names on a separate line

### Removed

- `CreateUnifiedScreenFromPlan`, which could not create screen items through the V21 API

## [0.0.16] - 2025-09-02

- New: ImportFromDocuments and ImportBlocksFromDocuments (V20+)
- Guard: Version checks for export/import as documents (V20+)
- UX: Pre-check .s7res for missing en-US tags; warnings surfaced in responses
- Docs: README updates, prompts note V20+ and known LAD en-US limitation
- Refactor: Updated all McpException throws to SDK signature with McpErrorCode

## [0.0.15] - 2025-08-30

- prompts improved
- long running tasks as async tasks

## [0.0.14] - 2025-08-18

- better structure/tree format
- new GetSoftwareTree()
- bugfixes

## [0.0.13] - 2025-08-14

- logging integrated
- prompts added

## [0.0.12] - 2025-08-07

- export path fixed

## [0.0.11] - 2025-08-07

- project structure formatted as markdown code

## [0.0.10] - 2025-08-07

- tool responses improved

## [0.0.9] - 2025-08-04

- export of blocks and types with 'preservePath' option
- new tools
- some infos with attributes

## [0.0.8] - 2025-08-01

- improved jsonrpc responses
- updated dependencies

## [0.0.7] - 2025-07-18

- new GetState()
- return values fixed

## [0.0.6] - 2025-07-16

- refactored code to use new TIA Portal API
- only blocks (OB/FB/FC/DB) and types (UDT) are now retrieved from the PLC software
- use regex to filter blocks and types
- import of blocks and types to PLC software

## [0.0.5] - 2025-07-11

- locating of plc software by softwarePath. This makes it possible to access plc software in groups/subgroups
- new tool: retrieving of project structure as text
- new tool: compile plc software

## [0.0.4] - 2025-06-30

- opens local session or projects, depending on project file extension

## [0.0.3] - 2025-06-23

- Release on Visual Studio Code Marketplace


