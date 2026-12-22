# WinCC Unified Screen Generation

## Status

The repository has two distinct Unified generation paths. Do not mix their safety
claims.

| Path | Status on TIA Portal V21 | Intended use |
|---|---|---|
| Typed native shapes (`CreateUnifiedShapes`) | Compiles against the installed modular V21 API; mutation validation requires a disposable V21 project | Lines, polygons and basic editable screen objects |
| Plan orchestration (`CreateUnifiedScreenFromPlan`) | Not exposed as a tool | Use `ValidateUnifiedScreenPlan` for pure validation only |

A run on 31 July 2026 produced a 1920x1080 screen of 1,074 objects and 7,799 points
and was reported here as matching the generated model with zero geometry differences.
**Do not rely on that claim.** Later measurement showed `CreateUnifiedShapes` writes
multi-vertex geometry incorrectly and, at the time, reported success without checking,
so a clean report from that era is not evidence. It also predates the finding that
write reliability collapses as the target screen fills, which means a result obtained
on a near-empty screen does not carry over to a full one.

Read this document from the defect sections onward before planning any generation:
the vertex-order defect and its 3-4 vertex ceiling, the screen-fill degradation, and
the unverified `HmiLine` write path.

## Safety contract

- Use only an explicitly authorized disposable `.ap21` copy.
- Match the exact path returned by `ConnectToProject` with the authorized path.
- Keep one Openness writer per project. Concurrent writers can produce uncertain
  partial state.
- A batch result is successful only when `failedCount == 0` and
  `succeededCount == requestedCount`.
- An interrupted call is uncertain even when its client process disappeared. Inspect
  the screen or delete the disposable target before retrying.
- Save only after structural, point-level and visual verification.
- Do not compile Unified software or start Runtime unless separately authorized and
  supported by the installed V21 public API/license.

## Typed native-shape tools

- `CreateUnifiedShapes`: creates ordered native objects; does not save or compile.
- `DeleteUnifiedShapes`: deletes exact object names.
- `DeleteUnifiedScreen`: strict delete; absence is an error.
- `DeleteUnifiedScreenIfExists`: idempotent cleanup; absence returns `false`.
- `CreateUnifiedTags` / `DeleteUnifiedTags`: internal HMI tags.
- `CreateUnifiedDynamizations`: tag-based property mapping.
- `ListUnifiedScreens` / `InspectUnifiedReferenceScreen`: read-only verification.

Before any object is created, `CreateUnifiedShapes` rejects blank names, duplicate
names within the request, and names already present on the target screen. During
long calls it logs progress every ten objects to stderr.

## Shape schema

Colors use `#RRGGBB`. Names must be unique on the screen.

| `type` | Required fields | Optional style |
|---|---|---|
| `Line` | `x1`, `y1`, `x2`, `y2` | `lineColor`, `lineWidth` |
| `Rectangle` | `left`, `top`, `width`, `height` | `borderColor`, `backColor`, `alternateBackColor`, `borderWidth`, `showFillLevel`, `fillLevel`, `fillDirection` |
| `Ellipse` | `centerX`, `centerY`, `radiusX`, `radiusY` | `borderColor`, `backColor`, `borderWidth` |
| `Circle` | `centerX`, `centerY`, `radius` | `borderColor`, `backColor`, `borderWidth` |
| `Polyline` | at least two `{x,y}` points | `lineColor`, `lineWidth` |
| `Polygon` | at least three `{x,y}` points | `borderColor`, `backColor`, `borderWidth` |
| `Text` | `left`, `top`, `width`, `height` | `text`, `foreColor`, `fontSize`, `fontWeight`, `textAlignment` (see limitation) |
| `IOField` | `left`, `top`, `width`, `height` | `text`, colors, border and font properties |

Polygons do not require the first point to be repeated. WinCC closes the polygon.

## Point-based geometry rule

The V21 implementation replaces mandatory default points in `HmiPolyline` and `HmiPolygon`. Appending
requested points without replacing those defaults produces diagonal lines from the
screen origin. Setting a final bounding box is also insufficient when the real
minimum point occurs late in the sequence.

The intended algorithm is:

1. Compute global `Left`, `Top`, `Width`, and `Height` from all requested points.
2. Convert every requested point to local coordinates relative to `Left`/`Top`.
3. Reuse the mandatory points and create a temporary `(0,0)` origin anchor.
4. Create all requested local points in their original order.
5. Delete the temporary anchor.
6. Apply the final bounding box.

The same algorithm must be used for both polylines and polygons.

### KNOWN DEFECT: step 4 does not preserve vertex order

This section previously called the algorithm "validated" on the strength of one
successful generation. A measured run on 2026-09-16 contradicts that. Do not treat
a past success as evidence that `CreateUnifiedShapes` writes geometry faithfully.

224 objects were created on `REFERENCIA_IA_LEVEL_5500` from a known plan and then
compared vertex by vertex against it:

| Outcome | Count |
|---|---|
| Written exactly as requested | 3 |
| Trailing duplicate vertices only (harmless) | 65 |
| Vertices **dropped** | 46 |
| Vertices **reordered or moved** | 110 |

Placement is not the problem: 218 of 224 objects landed on the exact requested
bounding box. The failure is connectivity. Outline length was off by more than 3%
on 88 of 224 objects, up to +76%, because the points are connected in the wrong
sequence - the shape occupies the right space while zig-zagging inside it. Objects
with many vertices are the most affected; 2-3 point shapes usually survive.

A second, separate defect: creating and deleting objects shifted the `Left` of
three unrelated, untouched `HmiPolygon` objects by 1 pixel. Neighbouring geometry
is not guaranteed stable across a mutation.

Until step 4 is fixed, treat every multi-vertex object produced by
`CreateUnifiedShapes` as unverified until inspected.

The practical ceiling measured on 2026-09-17: shapes of 3 or 4 vertices are written
correctly; **every shape with 5 or more vertices was rejected** by the sequence
check, across 225 attempts. Plan around that limit rather than assuming a larger
shape will survive.

### KNOWN DEFECT: SetLocalPolygonPoints could create points forever

`RepairUnifiedPolygonGeometry` grows a polygon with

```csharp
while (points.ToList().Count < localPoints.Count) points.Create(0, 0);
```

which had no guard against the count failing to advance. Asking for 48 vertices on
an 8-vertex polygon left it with **2056 points**, 2048 of them duplicates of one
corner, and the call never returned - it was still running after 18 minutes and had
to be killed, leaving the object corrupted.

Two things were wrong and are now fixed: the loop has a progress guard that throws
instead of looping, and the write loop materialises the collection once rather than
calling `ToList()` twice per vertex. Each of those calls is an Openness round trip,
which is what made the path unusably slow even when it did terminate.

Treat this tool as expensive. It is suitable for adjusting a handful of polygons,
not for reshaping dozens.

## Large drawings and checkpoints

Generate call files rather than hand-writing large JSON documents. The painted Tiago
generator accepts explicit project/device/output options and emits a manifest:

```powershell
python .\tools\make_ship_tiago_painted_batch_calls.py `
  --project D:\TIA-Work\ProjectCopy\ProjectCopy.ap21 `
  --hmi-device RT `
  --fill-batch-size 50 `
  --line-batch-size 100
```

Review the plan without connecting:

```powershell
python .\tools\tia_mcp_batch_runner.py `
  .\tmp\tiago_svg_painted_batches --plan-only
```

Run the batches through one server process and one project connection:

```powershell
python .\tools\tia_mcp_batch_runner.py .\tmp\tiago_svg_painted_batches
```

The runner writes `batch-runner-state.json` atomically. It marks a file `inFlight`
before sending its mutation and marks it complete only after a fully successful
result. On interruption it stops rather than replaying uncertain work.

After inspecting the actual screen, resolve an interrupted checkpoint explicitly:

```powershell
# The full batch is visibly/structurally present:
python .\tools\tia_mcp_batch_runner.py BATCH_DIR --resolve-inflight complete

# None of the batch names exists, so preflight makes a retry safe:
python .\tools\tia_mcp_batch_runner.py BATCH_DIR --resolve-inflight retry
```

If only part of the batch exists, delete/recreate the disposable target screen or
perform a deliberate reconciliation. Do not use either resolution blindly.

## Verification and save gate

1. Run `ListUnifiedScreens` and require the expected object count.
2. Run `InspectUnifiedReferenceScreen` and preserve its complete JSON result.
3. Compare every object name, runtime type, bounding box and local point list against
   the generator output.
4. Check for duplicate names and inspector warnings.
5. Reopen/refresh the screen in the TIA editor and inspect it visually.
6. Call `SaveProject` only after all checks pass.

## Fidelity gate: verify writes before destroying the originals

This gate is separate from the save gate above and runs earlier. It applies to any
operation that replaces existing objects - consolidating polylines into polygons,
regenerating a region, swapping one shape for another.

`succeededCount == requestedCount` means the API call did not raise. It does **not**
mean the geometry landed correctly; see the known defect under "Point-based geometry
rule". A batch can report a clean result and still write scrambled vertices.

The required order is:

1. Create the replacement objects. Do not delete anything yet.
2. Run `InspectUnifiedReferenceScreen` and compare the created objects against the
   plan: vertex list, vertex order, bounding box, and outline length.
3. Only if every replacement is faithful, delete the originals.

Check outline length explicitly, not just the bounding box. Reordered vertices keep
the bounding box intact while changing the path, so a bounding-box comparison passes
on geometry that is visibly wrong.

Verify on the first batch, before generating the rest. One inspection of 40 objects
is enough to detect the defect and costs one call; discovering it after the originals
are gone costs the screen.

Do not skip this because an earlier run succeeded. The 2026-09-16 failure happened
in a session whose previous stage had been verified rigorously and passed.

## Recovering from a bad run

TIA Portal holds an open project in memory until `SaveProject`. Check the `.ap21`
file's modification time: if it predates the run, nothing reached disk and closing
the project without saving discards every change completely.

This is usually cleaner than repairing in place, because repair tools such as
`RepairUnifiedPolygonGeometry` write points through the same code path that produced
the damage.

`tools/validate_ship_tiago_painted.py` is the reference point-level validator for
the painted Tiago model.

## Performance lessons

- Polygon creation is slower than simple polylines. Separate fill and line batches
  to create shorter, more predictable checkpoints.
- Keeping the screen open shows creation in real time but adds UI rendering cost.
- Repeatedly starting a new MCP server and reconnecting for every batch adds latency
  and complicates process cleanup. The batch runner keeps one session.
- Progress belongs on stderr. Never write logs to MCP stdout.

## Confirmed limitations

- Non-empty static `HmiText.Text` previously returned `invalid format`; revalidate
  this behavior on the target V21 project. For static labels, technical vector glyphs made
  from native `HmiPolyline` objects are validated; the underlying `HmiText` issue is
  not solved.
- `HmiSoftware` did not expose a supported `ICompilable` service. Unified compilation
  remains intentionally unsupported in this environment.
- Runtime/simulation was not validated, so tag color dynamizations are API-confirmed
  but not runtime-confirmed.
- A call is not a project-wide transaction. Preflight prevents common duplicate
  retries, but a Siemens exception during a call still requires inspection/cleanup.
  Item-level failures now attempt to delete their partial named object.

The disposable `TQ0001_Etapa1` reference screen validated the extended schema with
1,045 native objects, 24 internal tags, 27 API-confirmed dynamizations and a direct
tag-driven rectangle fill level. The final project save completed successfully.

## Experimental plan path

`CreateUnifiedScreenFromPlan` is no longer exposed as an MCP tool. The service code
still contains useful pure validation and discovery, but its `SaveAs` identity check, generic item creation, faceplate behavior, screen
groups, compile result, rollback and integrity report must be independently proven
before use. Do not infer guarantees for this path from the successful typed-shape
workflow.

## What actually decides whether a write succeeds: the object type

Measured 2026-09-18 on a 1015-object screen, every object compared against its plan:

| Object type | Written correctly |
|---|---|
| `Rectangle` | 409 of 409 - 100% |
| `Circle` | 64 of 64 - 100% |
| `Polygon` (3-4 vertices) | 38 of 42 - 90% |
| `Polyline`, 2 points | 110 of 282 - 39% |
| `Polyline`, 3 points | 1 of 38 - 3% |
| `Polyline`, 4 points | 0 of 36 - 0% |

Primitives that carry no vertex list are completely reliable. The point-writing path
is the broken one, and it gets worse with every vertex. Complex outlines of 5, 6, 8,
10, 15, 25 and 295 vertices failed 0 of 7 in a batch, and again 0 of 7 submitted one
per call.

The ceiling is not quite absolute, and the exception is worth knowing because it
wastes time otherwise. One 5-vertex outline was written perfectly - correct on all
five vertices - on one attempt out of roughly thirteen of that same shape; ten
consecutive retries of it in a single session then failed 10 of 10. So a shape above
four vertices succeeds at something like 8%, nondeterministically. Retrying is not a
strategy: recovering a few hundred such objects would take thousands of calls and
still leave gaps. Treat five or more vertices as unavailable and change the
representation instead.

**Two hypotheses recorded here earlier were wrong, and cost real work.** A previous
version of this document claimed reliability collapses past roughly 880 objects, and
then that the TIA Portal process degrades with uptime. Both were inferred from
failures clustering late in a run - but polylines were simply always last in the
emission order, so any correlation with position looked convincing. Acting on the
second one (restarting TIA) destroyed an in-progress screen for nothing. Cross the
failures against object type before theorising about screen size or process age.

### The practical consequence: draw with primitives

A straight horizontal or vertical stroke is a thin `Rectangle`, and rectangles never
fail. On the plant drawing reproduced here, 90% of the line work was axis-aligned, so
converting it turned a 64%-complete screen into 1015 of 1015, every object verified
against its plan.

`02-Level_14500_ABL`, the screen in this project that looks best, contains no
polyline at all - only rectangles, circles, ellipses and polygons. That is not a
stylistic accident; it is the only construction the writer handles reliably.

Object count is not the constraint. A screen of 1015 objects wrote perfectly once the
types were right, after a 871-object screen of the same drawing had failed at 64%.

### The exception: a long thin diagonal must stay a two-point polyline

"Draw every stroke as a filled shape" holds for axis-aligned strokes, which become
rectangles, but it breaks for long diagonals. Expressing a 2 px diagonal stroke as the
4-vertex quad around it produces a sliver whose short edges round to near-zero, and the
writer rejects it outright: on 2026-09-18 the twelve longest diagonal strokes of
Screen_1 (up to 299x35 px of bounding box) failed **six consecutive retry passes** as
quads - 0 of 12, not a flaky result but a deterministic one.

The same twelve, re-expressed as two-point polylines with `lineWidth`, wrote **11 of 12
on the first pass and 12 of 12 on the second**.

So the rule is by stroke orientation, not by type alone:

| stroke | emit | observed |
|---|---|---|
| axis-aligned | `Rectangle` | 100% |
| diagonal, thin | `Polyline`, 2 points | 12/12 in two passes |
| diagonal, as a quad | `Polygon`, 4 points | 0/12 in six passes |

This narrows the earlier claim that polylines should be avoided everywhere. Polylines
fail as vertex count grows; at exactly two points they are reliable, and they are the
only workable form for a diagonal too thin to be a real polygon.

## HmiLine is unverified and unreliable; prefer a two-point polyline

`SetLineBoundsAndAnchoredLocalPoints` has no post-write check, so a wrong line is
reported as created. Of 652 lines written on 2026-09-17, 205 were wrong: 94 off by a
pixel, and 111 materially wrong, including five with zero length and one asked for
983 px that came out 272 px. Failures are not confined to axis-aligned lines -
diagonals failed at 20%.

A `Polyline` with two points expresses the same shape through a different write path
and carries the vertex-sequence check added to `SetPolylineBoundsAndAnchoredLocalPoints`.
It was exact 30 of 30 under test. Prefer it, and treat any `Line` on an existing
screen as unverified.

Note when auditing: `HmiLine` reports `X1/Y1/X2/Y2` **relative to its own Left/Top**,
unlike the absolute coordinates used elsewhere. Comparing them directly against an
absolute plan reports every line as wrong.

## Recognise the intended primitive instead of merging vertices

The instinct when facing a screen built from polyline soup is to chain the polylines
into larger polygons. That is the wrong move twice over: it produces exactly the
many-vertex shapes the writer cannot handle, and a 48-segment approximation of a
circle stays visibly faceted after becoming a 48-vertex polygon.

Detect what the shape was meant to be and emit the native primitive. `HmiCircle`,
`HmiEllipse` and `HmiRectangle` carry no vertex list at all, so they are immune to
the sequence defect, cheap to write, and smooth. 33 faceted 48-segment polylines
became 33 circles that render better than the originals and removed 1584 vertices.

When fitting, use the right test for the right shape. Radial variance about the
bounding-box centre identifies a circle but **rejects nothing for an ellipse**, whose
distance to the centre varies by design; using it produced a spurious 240x140
"ellipse" over an irregular outline. Test the ellipse equation itself, plus quadrant
coverage and even angular spacing.

### Scale the roundness tolerance by the radius

A **fixed** error tolerance is wrong, and the earlier advice here to use "maximum
implicit error 0.22, mean 0.07" was wrong with it. The fit error of a circle drawn on
an integer pixel grid is roughly proportional to 1/r, so a fixed limit rejects small
circles **for being small**, not for being the wrong shape.

On 2026-09-21 two identical 16 px rings of the same equipment scored a mean error of
0.060 and 0.071 against a 0.07 limit. One became a clean `HmiCircle`; the other
stayed a heap of 48 tiny strokes. Identical parts rendered differently, and the user
spotted it immediately.

Multiply the mean error by the radius and the quantity is flat across sizes. Measured
over the 96 closed subpaths of `01-Level_5500_ABL`:

| mean error x radius | shapes | what they are |
|---|---|---|
| 0.40 - 0.88 | 91 | circles, every one with a 1.00 aspect ratio |
| 1.68 | 1 | 8x5, ratio 1.60 |
| 5.87 - 220 | 4 | 27x13, 59x26, 889x661, 1084x968 |

There is a 2x gap between the last circle and the first non-circle, so a threshold of
1.2 sits safely inside it. Use `mean(err) * r <= 1.2` and `max(err) * r <= 4.0`, keep
the quadrant and angular-spacing checks, and drop the fixed tolerances.

Recognising 91 circles instead of 51 also **removed 361 stroke objects**: each faceted
ring that becomes one circle deletes around 40 tiny strokes. Better fidelity and a
smaller screen come from the same change.

## Never drop small fills by an area threshold

Skipping fills below an area cut looks like a cheap way to hold the object count down.
It is not, because the cut does not fall on a visual boundary. On `Screen_1` a 1000
px^2 threshold discarded 101 of 182 complex fills, and the survivors were scattered:
three identical equipment assemblies kept one fill each and lost the rest, so three
things that are the same part rendered differently.

    DTP_FILL_0087  1025 px^2  kept        DTP_FILL_0110   708 px^2  dropped
    DTP_FILL_0086  1031 px^2  kept        DTP_FILL_0111   696 px^2  dropped
    DTP_FILL_0076  1260 px^2  kept        DTP_FILL_0112   720 px^2  dropped

The discarded shapes are the equipment detail, which is exactly what a reader looks
at. Keep every fill. If the object count has to come down, take it from stroke
recognition - circles - where the saving is free.

## Gradients across a decomposed surface

A surface too complex to write as one polygon is split into vertical slabs. Giving
each slab its own solid colour sampled from the gradient produces visible banding:
neighbouring slabs differ, and the seam between them reads as a stripe. The user
photographed it.

Instead, make the ramp a function of x over the **whole** surface and give each slab a
plain `GradientHorizontal` between the ramp colour at its own left and right edge.
Consecutive slabs then agree exactly at the seam. Two details matter:

- Slabs are widened by 1 px to close hairline gaps. Sample the ramp at the slab's
  **true** right edge, not the overlapped one. On a wide surface that pixel is
  nothing; on a 10 px surface it is 10% of the ramp, and the worst seam step went
  from 0/255 to 14/255 when this was got wrong.
- Cut slabs only at the polygon's own vertex abscissae. An artificial maximum width
  multiplies seams for no benefit once the gradient is continuous.

Measured result on 1335 slabs: 827 internal seams, worst step **0/255**.

## Deriving fills from a line drawing: exclude the ink

To fill the closed regions of a stroke-only drawing, rasterise the strokes, flood the
outside, and treat what the flood did not reach as interior. This is more robust than
topological face-finding, which depends on a snapping tolerance at every junction.

The trap: **ink pixels are not interior**. Counting them as interior joins every face
to its neighbours through the very lines that separate them. On the 45950 drawing that
turned 759 distinct faces into 27 blobs, and each equipment block got one flat wash
instead of a sheen per piece. Exclude the ink, then label connected components of what
remains - each label is one piece of the drawing, and each deserves its own ramp.

## Placing an SVG: apply the group transform before the viewBox

A graphic placed on a screen gives an exact calibration: its rectangle on the screen
is where the viewBox lands, so the mapping is a plain affine transform and needs no
guessing. But content wrapped in `<g transform="translate(...)">` must be shifted in
**user units first**, before the viewBox maps onto the placement rectangle.

Missing one `translate(0.373479,-570.2669)` put the whole drawing 1124 px off in y
while x was already correct - the giveaway is one axis landing perfectly and the other
being wrong by a constant with the right span.
