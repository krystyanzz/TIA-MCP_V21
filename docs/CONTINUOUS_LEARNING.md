# Continuous Learning Log

## Purpose

This file turns successful and failed TIA Portal experiments into reusable operating
rules. Record evidence, not impressions. A future agent should be able to identify
what was observed, what changed, how it was verified and what remains uncertain.

Use this lifecycle:

1. **Observation** — exact symptom, tool, project copy and timestamp.
2. **Hypothesis** — a falsifiable explanation.
3. **Minimal experiment** — isolated disposable object/screen.
4. **Change** — smallest code or procedure correction.
5. **Verification** — structured API comparison plus visual confirmation when useful.
6. **Promotion** — update the authoritative guide and mark remaining limitations.

Never promote a GUI impression, an MCP success envelope, or a zero exit code alone as
proof. For batch tools, success also requires `failedCount == 0` and
`succeededCount == requestedCount`.

## Validated lessons

### 2026-07-30 — Absolute `HmiLine` coordinates were wrong

- Observation: created lines rendered as fans from an unrelated corner.
- Cause: `X1/Y1/X2/Y2` are local to the object's `Left/Top` bounding box.
- Change: compute the box first and assign local endpoints.
- Verification: inspected geometry and refreshed editor view agreed.
- Status: promoted to `UnifiedShapeService` and the Unified generation guide.

### 2026-07-31 — Default points corrupted polylines and polygons

- Observation: late-minimum paths gained diagonal segments even with apparently
  correct input coordinates.
- Cause: V20 creates mandatory default points and normalizes point-based shapes.
- Change: temporary origin anchor, ordered local points, anchor deletion, then final
  bounding box. Applied identically to `HmiPolyline` and `HmiPolygon`.
- Verification: isolated late-minimum polygon test; final Tiago screen comparison had
  zero box and point differences.
- Status: promoted.

### 2026-07-31 — Painted SVG was not a vector color source

- Observation: `DESENHO TIAGO PINTADO - 1.svg` contained one embedded PNG rather than
  editable vector color regions.
- Change: decode the embedded PNG, trace only its four flat blue-gray regions into
  native polygons, then overlay the exact 766 vector paths from the unpainted SVG.
- Verification: 308 polygons + 766 polylines; 1,074 objects and 7,799 points matched
  the generated model exactly.
- Status: promoted to generators and validator. The PNG remains a generation-time
  reference and is not embedded in the WinCC screen.

### 2026-07-31 — Large calls need explicit uncertain-state handling

- Observation: aborting a long client left its server child active and the batch
  partially applied. A PowerShell wrapper also stopped because server stderr was
  interpreted as a native-command error.
- Change: use one Python MCP session, atomic checkpoints, an `inFlight` marker, strict
  batch-result validation and no automatic replay.
- Verification: the final 11-batch reconstruction completed with zero failed items;
  process inspection confirmed no helper remained.
- Status: promoted to `tia_mcp_batch_runner.py`.

### 2026-08-01 — Cleanup and retries must be idempotent

- Observation: a strict delete of a missing temporary screen stopped a cleanup file
  before it could delete the actual target.
- Change: add `DeleteUnifiedScreenIfExists` and generate cleanup calls with it.
- Verification: server build passed with zero errors/warnings; live mutation
  validation remains pending a future authorized disposable-project task.
- Status: implemented; live validation pending.

### 2026-08-01 — MCP batch envelopes can hide item failures

- Observation: `CreateUnifiedShapes` may return a normal MCP response containing a
  non-zero `failedCount`.
- Change: the Python client now treats partial counts as failure, and the C# service
  rejects duplicate/existing names before mutation.
- Verification: Python syntax/CLI and server build passed; an induced live failure
  should be attempted only in a disposable screen when specifically useful.
- Status: implemented; induced live-failure validation pending.

### 2026-08-01 — The full test suite can start TIA Portal

- Observation: the first full `dotnet test` run discovered 119 tests; 9 pure tests
  passed and 110 integration tests failed because the test host could not resolve
  `Siemens.Engineering.dll`. After fixing resolution, the suite started a Portal
  process as a child of `testhost.net48` and waited on real integration operations.
- Cause: only `Program.Main` registered `Engineering.Resolver`, while library hosts
  called `Openness.Initialize()` directly. The integration tests also use fixed
  project/session/export paths and are not isolated from Portal processes.
- Change: `Openness.Initialize()` now sets the selected version and registers the
  resolver idempotently. The operating guide now forbids a full-suite run while an
  unrelated project is open and documents the pure-test filter.
- Verification: `TestUnifiedScreenPlanning` passed 9/9 after the change; the Release
  build passed with zero errors/warnings. The incomplete integration run and its
  Portal child were stopped by verified process tree when the user opened a backup;
  the user's Portal processes were preserved.
- Status: bootstrap fix promoted; full integration verification remains pending the
  configured fixtures and an isolated TIA session.

### 2026-08-01 — Select one Portal by PID and verify its advertised project

- Observation: two Portal processes had command lines for the same `.ap20`. Generic
  `ConnectPortal()` attached to the first process, while the newer process accepted an
  Openness connection but returned no open projects and advertised an empty path.
- Cause: `TiaPortal.GetProcesses().First()` is ambiguous, and a command line containing
  a project path does not prove that TIA successfully opened it. The first Portal
  still owned the same project file.
- Change: `ConnectPortal()` honors `TIA_MCP_PORTAL_PROCESS_ID` and refuses a missing or
  invalid target instead of falling back. Added `TestOpenBackup`, which verifies PID,
  advertised path, attached path and project validity without saving or closing.
- Verification: `Test1Portal` passed 3/3 against PID 4560 and logged the selected PID;
  the dedicated project test then failed with the precise evidence that PID 4560 did
  not advertise an open project. Both user Portal processes were preserved.
- Status: PID selection promoted. Project-level tests on PID 4560 remain blocked until
  that window actually exposes the authorized backup through Openness.

### 2026-08-01 — MTP Unified is WinCC Unified, but it is not PC Runtime

- Observation: creating an MTP1000 Unified Basic produced the software target
  `HMI_RT_1`, which was initially interpreted as something different from WinCC
  Unified.
- Cause: “Unified” identifies the HMI technology; MTP identifies a hardware-panel
  target. PC Runtime Unified uses the same technology but requires a PC station and
  its own runtime application.
- Change: expose the generic `CreateDeviceFromCatalog` name in addition to the PLC
  helper and document the target distinction.
- Verification: `ListUnifiedHmiDevices` returned `HmiSoftware` for `HMI_RT_1`; the
  native screen, tags and dynamizations were created and saved on that software.
- Status: promoted.

### 2026-08-01 — Failed HmiText creation can leave a partial object

- Observation: a 115-item tank-screen probe reported only 56 successes, but the live
  screen contained all 115 object names. Non-empty `HmiText.Text` failed after object
  creation and left the partial item behind.
- Change: `CreateUnifiedShapes` now attempts to delete the named screen item inside
  each item-level catch. Static labels for the final screen are generated as native
  technical-font polylines.
- Verification: the incomplete disposable screen and isolated probe were inspected
  and deleted. The final screen contains 1,045 objects, including 983 polylines, with
  zero `HmiText` objects and zero creation failures.
- Status: cleanup implemented; vector-font workaround validated live.

### 2026-08-01 — Resolve interrupted batches from project evidence

- Observation: the foreground monitoring cell timed out after batch 5 and left batch
  6 marked in flight. The writer continued briefly, then exited with uncertain state.
- Minimal experiment: inspect the disposable screen before any retry. It contained
  exactly 600 objects, equal to the four confirmed 150-object shape batches, proving
  that batch 6 had created zero objects.
- Change: resume with `--resolve-inflight retry`, skip confirmed files and redirect
  long-run logs to disk. The runner now removes stale `lastError` after successful
  resolution/completion.
- Verification: batches 6 and 7 returned 150/150, batch 8 returned 145/145,
  dynamizations returned 27/27, final inspection returned 1,045 objects, and
  `SaveProject` succeeded.
- Status: promoted.

### 2026-08-01 — Licensing can block hardware while allowing Unified engineering

- Observation: catalog lookup succeeded, but creating an S7-1511-1 PN failed for
  missing STEP 7 Professional and creating an S7-1200 CPU 1212C failed for missing
  STEP 7 Basic. MTP1000 Unified Basic creation succeeded.
- Change: keep PLC delivery as a validated UTF-8 BOM external SCL source when no
  licensed CPU can be materialized; never claim compile or simulation in that state.
- Verification: the Etapa 1 SCL has balanced DB/FB/OB boundaries and all 23 required
  control fragments; HMI project save succeeded independently.
- Status: documented environment limitation.

### 2026-08-03 — Generate SCL-to-FBD replacements as native FlgNet

- Observation: TIA's “Switch programming language” covers the compatible LAD/FBD
  path; it does not provide a reliable direct conversion from an existing SCL block
  to FBD. Visual editor automation was also too slow for a complete control FB.
- Change: generate V20 SimaticML with native `FlgNet` networks and import it through
  the Openness DLL. Validate the full logic first under a disposable FB name, then
  override the active FB only after that validation compiles.
- Important format rules validated live:
  - a global DB member is a `GlobalVariable` whose `Symbol` contains one `Component`
    per path segment; a single dotted `Component` compiles as an undefined PLC tag;
  - an FBD output pin may belong to only one cable; duplicate the enable expression
    or place all sinks on one wire instead of emitting multiple wires from the pin;
  - chained numeric operations are safer as ordered networks with a temporary value;
    direct arithmetic-output-to-arithmetic-input wiring was rejected as an invalid
    power-rail/current-flow arrangement;
  - `Limit` with the validated FC template was rejected inside the FB, so clamps use
    typed comparisons plus conditionally enabled assignments;
  - independent circuits must be emitted in current-flow order or split into separate
    networks.
- Verification: the 44-network `FB_TankStage1` and FBD `Main` compiled with 0 errors
  and 0 warnings. `DB_TankStage1` and `DB_FB_TankStage1` remained consistent. The SCL
  OB/source and every probe were removed before saving.
- Status: promoted to `tools/generate_tank_stage1_fbd.py` and the handoff documents.

### 2026-08-03 — Compiler envelopes need recursive diagnostics

- Observation: `CompilerResult.ToString()` exposed only the type name, hiding the
  exact network and tag errors needed for deterministic XML correction.
- Change: `CompileSoftware` now reports state, error/warning counts and recursively
  flattens `CompilerResult.Messages` with state, path and description.
- Verification: an invalid dotted DB symbol produced all 182 exact tag errors; after
  correcting the symbol structure, the same full FB compiled with zero errors.
- Status: promoted to the MCP compile response.

### 2026-09-21 — An audit only checks the fields it reads

`Screen_1` passed a full audit reporting "0 colour differences" while 64 circles on
it carried `AlternateBackColor = #00FF00`, TIA's default green, blended into every
gradient. The audit compared `BackColor` and nothing else.

Two separate faults met here. The writer's `CreateUnifiedShapes` set
`AlternateBackColor` for `Rectangle` and `Polygon` but omitted it for `Circle` and
`Ellipse`, so the plan's requested `#FFFFFF` was silently dropped. And the audit
never looked, so it certified the result.

Fixed in `UnifiedShapeService.cs` (both cases) and in the audit, which now compares
`BackColor`, `AlternateBackColor`, `BorderColor`, `LineColor` and `BackFillPattern`,
and separately rejects any saturated colour that can actually render. A saturated
colour behind a `Transparent` fill is reported as latent rather than failing the
screen: the rule exists to keep green off the screen, not out of the file.

**Lesson:** a field that is never read is a field that is never verified. When an
audit passes, ask which properties it actually compared.

### 2026-09-21 — Killing a write leaves the screen in an undefined state

A repair script hung on `InspectUnifiedReferenceScreen` for 26 minutes on 2.2 seconds
of CPU. It was killed. What was missed: before hanging it had already deleted 132
strokes in the live session, and the next script's save committed that to disk.
`Screen_1` was left with 132 holes and none of the circles that were meant to replace
them — and the follow-up run reported `deleted 0/40` because those names were already
gone, which is how the damage surfaced.

**Lesson:** terminating a process does not roll back what it did in the TIA session.
Unsaved does not mean undone, because the session outlives the client. After killing
a writer, measure the screen before treating any earlier snapshot as current.

### 2026-09-21 — Do not repair in place a screen that must be rebuilt anyway

The in-place circle swap was the right technique and the wrong call. It fixed the
faceted rings, but the other defect on the same screen — 101 dropped fills — needs
those fills **under** the strokes, and new objects always append on top. That forces
a rebuild regardless. An hour of surgery was being spent on a screen already destined
to be discarded.

**Lesson:** before investing in a targeted in-place fix, check whether anything else
outstanding on that screen forces a full rebuild. If it does, fold the fix into the
rebuild.

### 2026-09-21 — Do not make recovery depend on the flakiest call

`InspectUnifiedReferenceScreen` intermittently fails with "Collection was modified;
enumeration operation may not execute", and sometimes blocks indefinitely. A resume
path was changed to read the screen's real object names through it — more correct,
and it turned one flaky call into a single point of failure: twelve supervisor
attempts each died on the first line and wrote nothing.

Two fixes. Retry it and **fall back** rather than abort. Better still, avoid it: the
swap list was computed offline from an audit snapshot already on disk, since nothing
had been written to that screen since.

**Lesson:** a correctness improvement that adds a dependency on an unreliable call
can be a net regression. Degrade, do not abort.

### 2026-09-21 — Buffered output hides progress from everyone

A long write was launched as `py -3 script.py | tail -20`. `tail` holds everything
until the pipe closes, so the output file sat at 0 bytes for 26 minutes and neither
the user nor the agent could tell whether anything was happening. The user had to
ask twice.

Write progress to a log file with line buffering and read the file. Independent
evidence helps too: the project's own file mtime shows when a save really landed,
and CPU time versus wall time distinguishes "computing" from "blocked" — 2.2 seconds
of CPU in 26 minutes of wall time proved the process was waiting on TIA, not working.

**Lesson:** instrument so that progress is observable from outside the process, and
never explain slowness without measuring it. An early claim that the geometry maths
was the bottleneck was disproved by timing it: 9 seconds, not minutes.

## Known unknowns

- Why non-empty `HmiText.Text` returns `invalid format` on this V20 installation;
  vector polylines are the validated workaround for static labels.
- Runtime behavior of created tag color dynamizations.
- A supported public Unified compile route for this installed V20 API.
- Full transactional rollback for an unexpected Siemens exception mid-batch.
- Safe cloning of complex screens with scripts, events, dynamics and external
  references.

## Documentation precedence

For current operational behavior, read in this order:

1. `AGENTS.md`
2. `ESTADO_ATUAL_APOS_REINICIO.txt`
3. `PROJECT_HANDOFF.md`
4. `docs/UNIFIED_SCREEN_GENERATION.md`
5. `METODO_EDICAO_WINCC_UNIFIED_OPENNESS.md`
6. This evidence log and task-specific state files

Historical statements that conflict with a later validated entry must be updated or
explicitly marked historical; do not silently carry them forward.
