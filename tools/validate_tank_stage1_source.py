#!/usr/bin/env python3
"""Static acceptance checks for the Tanque do Vitin stage-1 SCL source."""

from __future__ import annotations

import json
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "examples" / "tanque-do-vitin-etapa1" / "Tanque_do_Vitin_Etapa1.scl"


def main() -> None:
    raw = SOURCE.read_bytes()
    failures: list[str] = []
    if not raw.startswith(b"\xef\xbb\xbf"):
        failures.append("source must be UTF-8 with BOM for TIA external-source import")
    if b"\r\n" not in raw or raw.replace(b"\r\n", b"").find(b"\n") >= 0:
        failures.append("source must use CRLF line endings")

    text = raw.decode("utf-8-sig")
    balanced_pairs = {
        "DATA_BLOCK": (text.count("DATA_BLOCK \""), text.count("END_DATA_BLOCK")),
        "FUNCTION_BLOCK": (text.count("FUNCTION_BLOCK \""), text.count("END_FUNCTION_BLOCK")),
        "ORGANIZATION_BLOCK": (text.count("ORGANIZATION_BLOCK \""), text.count("END_ORGANIZATION_BLOCK")),
    }
    for kind, (opening, closing) in balanced_pairs.items():
        if opening != closing:
            failures.append(f"unbalanced {kind}: opening={opening}, closing={closing}")

    required_fragments = [
        'DATA_BLOCK "DB_TankStage1"',
        'FUNCTION_BLOCK "FB_TankStage1"',
        'DATA_BLOCK "DB_FB_TankStage1"',
        'ORGANIZATION_BLOCK "OB_TankStage1"',
        '"DB_FB_TankStage1"();',
        "#InletFlowPV >= 450.0",
        "#InletFlowPV <= 50.0",
        "#LevelPV >= 95.0",
        "#LevelPV >= 90.0",
        "#LevelPV <= 20.0",
        "#LevelPV <= 10.0",
        "IO.BBA0001C_DO",
        "IO.BBA0001R_DI",
        "IO.BBA0001S_AO",
        "IO.SV0001_DO",
        "IO.ZSH0001_DI",
        "IO.ZSL0001_DI",
        "Status.PumpPermissive",
        "Status.FC2ForcedManual",
        "Bypass.FC1HighHighLevel",
        "Bypass.PumpLowLowLevel",
        "Bypass.XSLowLowLevel",
        "Simulation.TankLevelPercent",
    ]
    missing = [fragment for fragment in required_fragments if fragment not in text]
    failures.extend(f"missing required fragment: {fragment}" for fragment in missing)

    forbidden_fragments = ["TQ0002", "TQ-0002", "TankStage1_Cycle"]
    present_forbidden = [fragment for fragment in forbidden_fragments if fragment in text]
    failures.extend(f"stage-2 or obsolete fragment present: {fragment}" for fragment in present_forbidden)

    report = {
        "source": str(SOURCE),
        "bytes": len(raw),
        "lineCount": len(text.splitlines()),
        "balancedBlocks": balanced_pairs,
        "requiredFragmentCount": len(required_fragments),
        "failureCount": len(failures),
        "failures": failures,
    }
    print(json.dumps(report, ensure_ascii=False, indent=2))
    if failures:
        raise SystemExit(1)


if __name__ == "__main__":
    main()
