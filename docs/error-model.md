# Error Model

How errors are raised in the Siemens portal layer and mapped to MCP responses. `ExportBlock` is the
reference implementation; other methods adopt the pattern as they are revised.

## Mapping

| `PortalErrorCode` | Cause | MCP error |
| --- | --- | --- |
| `InvalidParams` | Invalid input | `InvalidParams` |
| `NotFound` | Missing object | `InvalidParams`, with suggested paths when a bare name was given |
| `InvalidState` | The object or project does not allow the operation, such as an inconsistent block | `InvalidParams`, with guidance |
| `ExportFailed` | Environment, I/O or Openness failure | `InternalError`, with a concise reason from the inner exception |

Full details are written to the log.

## Portal layer

- Throw `PortalException` with a short message and a code where the error is detected.
- Attach context and log in a single `catch` per public method, just before rethrowing. Do not set
  `Exception.Data` at the throw site.
- Use the keys `softwarePath`, `blockPath` or `typePath`, and `exportPath`, as applicable.
- Preserve the original exception as `InnerException`.

```csharp
catch (Exception ex)
{
    var pex = ex as PortalException ?? new PortalException(PortalErrorCode.ExportFailed, "Export failed", null, ex);

    pex.Data["softwarePath"] = softwarePath;
    pex.Data["blockPath"] = blockPath;
    pex.Data["exportPath"] = exportPath;

    _logger?.LogError(pex, "ExportBlock failed for {SoftwarePath} {BlockPath} -> {ExportPath}", softwarePath, blockPath, exportPath);
    throw pex;
}
```

## Bulk exports

TIA Portal does not export inconsistent blocks or types. Single exports fail with `InvalidState`. Bulk
exports skip those objects and return them under `Inconsistent`, next to the exported `Items`. `Meta`
contains the totals.
