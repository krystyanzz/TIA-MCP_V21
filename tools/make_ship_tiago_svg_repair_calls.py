#!/usr/bin/env python3
"""Generate targeted repair batches for Tiago SVG polylines with shifted points."""

from __future__ import annotations

import json
from pathlib import Path

from generate_ship_tiago_svg import SCREEN_NAME, build_shapes, collect_paths


ROOT = Path(__file__).resolve().parents[1]
PROJECT = (
    ROOT.parent.parent
    / "Documents"
    / "Automation"
    / "Modec_MV24_Alarm_System_V21_1"
    / "Modec_MV24_Alarm_System_V21_1.ap21"
)
INSPECTION = ROOT / "tmp" / "tiago_svg_batches" / "inspect_points.stdout.log"
OUTPUT_DIR = ROOT / "tmp" / "tiago_svg_repair"
TEMP_SCREEN = "TMP_Polyline_Anchor_Test"
BATCH_SIZE = 25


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


def read_inspection() -> dict:
    text = INSPECTION.read_text(encoding="utf-16")
    prefix = "CALL InspectUnifiedReferenceScreen: DONE "
    line = next(line for line in text.splitlines() if line.startswith(prefix))
    return json.loads(line[len(prefix) :])


def local_points(shape: dict) -> list[tuple[int, int]]:
    left = min(point["x"] for point in shape["points"])
    top = min(point["y"] for point in shape["points"])
    return [(point["x"] - left, point["y"] - top) for point in shape["points"]]


def main() -> None:
    inspection = read_inspection()
    actual = {
        item["name"]: [(point["X"], point["Y"]) for point in item["properties"]["Points"]]
        for item in inspection["objects"]
    }
    shapes, metadata = build_shapes(collect_paths())
    mismatched = [shape for shape in shapes if actual[shape["name"]] != local_points(shape)]

    OUTPUT_DIR.mkdir(parents=True, exist_ok=True)
    write_calls(
        OUTPUT_DIR / "00_cleanup_test.json",
        [
            connect_call(),
            {
                "name": "DeleteUnifiedScreen",
                "arguments": {"hmiDeviceName": "RT", "screenName": TEMP_SCREEN},
            },
        ],
    )

    batch_paths: list[str] = []
    for batch_index, start in enumerate(range(0, len(mismatched), BATCH_SIZE), start=1):
        batch = mismatched[start : start + BATCH_SIZE]
        names = [shape["name"] for shape in batch]
        calls = [
            connect_call(),
            {
                "name": "DeleteUnifiedShapes",
                "arguments": {
                    "hmiDeviceName": "RT",
                    "screenName": SCREEN_NAME,
                    "names": names,
                },
            },
            {
                "name": "CreateUnifiedShapes",
                "arguments": {
                    "hmiDeviceName": "RT",
                    "screenName": SCREEN_NAME,
                    "createScreenIfMissing": False,
                    "shapes": batch,
                },
            },
        ]
        path = OUTPUT_DIR / f"{batch_index:02d}_repair.json"
        write_calls(path, calls)
        batch_paths.append(str(path))

    print(
        json.dumps(
            {
                "screenName": SCREEN_NAME,
                "sourceShapeCount": len(shapes),
                "sourcePointCount": metadata["pointCount"],
                "mismatchedCount": len(mismatched),
                "batchSize": BATCH_SIZE,
                "batchCount": len(batch_paths),
                "mismatchedNames": [shape["name"] for shape in mismatched],
                "batches": batch_paths,
            },
            ensure_ascii=False,
        )
    )


if __name__ == "__main__":
    main()
