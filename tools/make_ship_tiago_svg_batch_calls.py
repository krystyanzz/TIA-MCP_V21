#!/usr/bin/env python3
"""Build resource-safe MCP call batches for the corrected Tiago SVG screen."""

from __future__ import annotations

import json
from pathlib import Path

from generate_ship_tiago_svg import (
    BACKGROUND,
    SCREEN_H,
    SCREEN_NAME,
    SCREEN_W,
    build_shapes,
    collect_paths,
)


ROOT = Path(__file__).resolve().parents[1]
PROJECT = (
    ROOT.parent.parent
    / "Documents"
    / "Automation"
    / "Modec_MV24_Alarm_System_V21_1"
    / "Modec_MV24_Alarm_System_V21_1.ap21"
)
OUTPUT_DIR = ROOT / "tmp" / "tiago_svg_batches"
BATCH_SIZE = 100
TEMP_SCREEN = "TMP_Polyline_Coordinate_Test"


def connect_call() -> dict:
    return {
        "name": "ConnectToProject",
        "arguments": {"projectPath": str(PROJECT)},
    }


def write_calls(path: Path, calls: list[dict]) -> None:
    path.write_text(
        json.dumps(calls, ensure_ascii=False, separators=(",", ":")),
        encoding="utf-8",
    )


def main() -> None:
    shapes, metadata = build_shapes(collect_paths())
    OUTPUT_DIR.mkdir(parents=True, exist_ok=True)

    cleanup = [
        connect_call(),
        {
            "name": "DeleteUnifiedScreen",
            "arguments": {"hmiDeviceName": "RT", "screenName": TEMP_SCREEN},
        },
        {
            "name": "DeleteUnifiedScreen",
            "arguments": {"hmiDeviceName": "RT", "screenName": SCREEN_NAME},
        },
    ]
    write_calls(OUTPUT_DIR / "00_cleanup.json", cleanup)

    batch_paths: list[str] = []
    for batch_index, start in enumerate(range(0, len(shapes), BATCH_SIZE), start=1):
        batch = shapes[start : start + BATCH_SIZE]
        calls = [
            connect_call(),
            {
                "name": "CreateUnifiedShapes",
                "arguments": {
                    "hmiDeviceName": "RT",
                    "screenName": SCREEN_NAME,
                    "createScreenIfMissing": batch_index == 1,
                    "screenWidth": SCREEN_W,
                    "screenHeight": SCREEN_H,
                    "screenBackColor": BACKGROUND,
                    "shapes": batch,
                },
            },
        ]
        path = OUTPUT_DIR / f"{batch_index:02d}_create.json"
        write_calls(path, calls)
        batch_paths.append(str(path))

    write_calls(
        OUTPUT_DIR / "99_verify.json",
        [
            connect_call(),
            {"name": "ListUnifiedScreens", "arguments": {"hmiDeviceName": "RT"}},
        ],
    )

    print(
        json.dumps(
            {
                "outputDirectory": str(OUTPUT_DIR),
                "screenName": SCREEN_NAME,
                "batchSize": BATCH_SIZE,
                "batchCount": len(batch_paths),
                "shapeCount": len(shapes),
                "pointCount": metadata["pointCount"],
                "omittedCollapsedPaths": metadata["omittedCollapsedPaths"],
                "batches": batch_paths,
            },
            ensure_ascii=False,
        )
    )


if __name__ == "__main__":
    main()
