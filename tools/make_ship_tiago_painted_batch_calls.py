#!/usr/bin/env python3
"""Build resource-safe MCP batches for the native colored Tiago screen."""

from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path

from generate_ship_tiago_painted import (
    BACKGROUND,
    SCREEN_H,
    SCREEN_NAME,
    SCREEN_W,
    build_screen,
)


ROOT = Path(__file__).resolve().parents[1]
PROJECT = (
    ROOT.parent.parent
    / "Documents"
    / "Automation"
    / "Modec_MV24_Alarm_System_V21_1"
    / "Modec_MV24_Alarm_System_V21_1.ap21"
)
OUTPUT_DIR = ROOT / "tmp" / "tiago_svg_painted_batches"
TEMP_SCREEN = "TMP_Polygon_Anchor_Test"
FILL_BATCH_SIZE = 50
LINE_BATCH_SIZE = 100


def connect_call(project: Path) -> dict:
    return {
        "name": "ConnectToProject",
        "arguments": {"projectPath": str(project)},
    }


def write_calls(path: Path, calls: list[dict]) -> None:
    path.write_text(
        json.dumps(calls, ensure_ascii=False, separators=(",", ":")),
        encoding="utf-8",
        newline="\r\n",
    )


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", type=Path, default=PROJECT)
    parser.add_argument("--hmi-device", default="RT")
    parser.add_argument("--output-dir", type=Path, default=OUTPUT_DIR)
    parser.add_argument("--fill-batch-size", type=int, default=FILL_BATCH_SIZE)
    parser.add_argument("--line-batch-size", type=int, default=LINE_BATCH_SIZE)
    arguments = parser.parse_args()
    if arguments.fill_batch_size <= 0 or arguments.line_batch_size <= 0:
        parser.error("Batch sizes must be positive integers")

    shapes, metadata = build_screen()
    output_dir = arguments.output_dir.resolve()
    output_dir.mkdir(parents=True, exist_ok=True)
    for stale_batch in output_dir.glob("[0-9][0-9]_create.json"):
        stale_batch.unlink()

    write_calls(
        output_dir / "00_cleanup.json",
        [
            connect_call(arguments.project),
            {
                "name": "DeleteUnifiedScreenIfExists",
                "arguments": {
                    "hmiDeviceName": arguments.hmi_device,
                    "screenName": TEMP_SCREEN,
                },
            },
            {
                "name": "DeleteUnifiedScreenIfExists",
                "arguments": {
                    "hmiDeviceName": arguments.hmi_device,
                    "screenName": SCREEN_NAME,
                },
            },
        ],
    )

    fill_count = metadata["fillShapeCount"]
    fill_shapes = shapes[:fill_count]
    line_shapes = shapes[fill_count:]
    chunks = [
        fill_shapes[start : start + arguments.fill_batch_size]
        for start in range(0, len(fill_shapes), arguments.fill_batch_size)
    ] + [
        line_shapes[start : start + arguments.line_batch_size]
        for start in range(0, len(line_shapes), arguments.line_batch_size)
    ]

    batches: list[dict] = []
    shape_offset = 0
    for batch_index, batch in enumerate(chunks, start=1):
        path = output_dir / f"{batch_index:02d}_create.json"
        write_calls(
            path,
            [
                connect_call(arguments.project),
                {
                    "name": "CreateUnifiedShapes",
                    "arguments": {
                        "hmiDeviceName": arguments.hmi_device,
                        "screenName": SCREEN_NAME,
                        "createScreenIfMissing": batch_index == 1,
                        "screenWidth": SCREEN_W,
                        "screenHeight": SCREEN_H,
                        "screenBackColor": BACKGROUND,
                        "shapes": batch,
                    },
                },
            ],
        )
        batches.append(
            {
                "file": path.name,
                "sha256": hashlib.sha256(path.read_bytes()).hexdigest(),
                "shapeCount": len(batch),
                "pointCount": sum(len(shape.get("points", [])) for shape in batch),
                "firstShape": batch[0]["name"],
                "lastShape": batch[-1]["name"],
                "shapeOffset": shape_offset,
            }
        )
        shape_offset += len(batch)

    write_calls(
        output_dir / "99_verify.json",
        [
            connect_call(arguments.project),
            {
                "name": "ListUnifiedScreens",
                "arguments": {"hmiDeviceName": arguments.hmi_device},
            },
            {
                "name": "InspectUnifiedReferenceScreen",
                "arguments": {
                    "hmiDeviceName": arguments.hmi_device,
                    "screenName": SCREEN_NAME,
                },
            },
        ],
    )

    manifest = {
        "outputDirectory": str(output_dir),
        "projectPath": str(arguments.project),
        "hmiDeviceName": arguments.hmi_device,
        "screenName": SCREEN_NAME,
        "fillBatchSize": arguments.fill_batch_size,
        "lineBatchSize": arguments.line_batch_size,
        "batchCount": len(batches),
        "shapeCount": len(shapes),
        "pointCount": metadata["totalPointCount"],
        "fillShapeCount": metadata["fillShapeCount"],
        "lineShapeCount": metadata["lineShapeCount"],
        "batches": batches,
    }
    (output_dir / "manifest.json").write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
        newline="\r\n",
    )
    print(json.dumps(manifest, ensure_ascii=False))


if __name__ == "__main__":
    main()
