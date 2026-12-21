#!/usr/bin/env python3
"""Generate regular native WinCC Unified shapes for TELA_IA_14500.

The source geometry is Referencia_tela1.svg, which corresponds to Graphic
type_445.  Its target rectangle is copied from Graphic view_1 on TELA_1234.
Irregular Polygon and Polyline objects are deliberately omitted; only regular
Toolbox primitives (Rectangle, Circle, Ellipse and Line) are emitted.
"""

from __future__ import annotations

import argparse
from collections import Counter
import hashlib
import json
from pathlib import Path

from generate_referencia_tela1 import (
    SOURCE,
    classify_graphics,
    collect_graphics,
    quantize_wincc_shapes,
)
from make_referencia_tela1_batch_calls import chunk_shapes, point_count, write_preview


ROOT = Path(__file__).resolve().parents[1]
DEFAULT_OUTPUT = ROOT / "tmp" / "tela_ia_14500_batches"
DEFAULT_SCREEN_NAME = "TELA_IA_14500"
SCREEN_WIDTH = 1920
SCREEN_HEIGHT = 1080
SCREEN_BACKGROUND = "#FFFFFF"
OBJECT_FILL = "#E1E4EB"
LINE_COLOR = "#000000"
ALLOWED_TYPES = {"Rectangle", "Circle", "Ellipse", "Line"}

# Graphic view_1 / Graphic type_445 on TELA_1234.
REFERENCE_SCREEN = "TELA_1234"
REFERENCE_GRAPHIC = "Graphic type_445"
TARGET_LEFT = 246
TARGET_TOP = 76
TARGET_WIDTH = 1510
TARGET_HEIGHT = 1004


def write_json(path: Path, value: object) -> None:
    path.write_text(
        json.dumps(value, ensure_ascii=False, separators=(",", ":")),
        encoding="utf-8",
        newline="\r\n",
    )


def connect_call(project: Path) -> dict[str, object]:
    return {
        "name": "ConnectToProject",
        "arguments": {"projectPath": str(project.resolve())},
    }


def translate_shape(shape: dict[str, object]) -> None:
    shape_type = shape["type"]
    if shape_type == "Rectangle":
        shape["left"] = int(shape["left"]) + TARGET_LEFT
        shape["top"] = int(shape["top"]) + TARGET_TOP
    elif shape_type in {"Circle", "Ellipse"}:
        shape["centerX"] = int(shape["centerX"]) + TARGET_LEFT
        shape["centerY"] = int(shape["centerY"]) + TARGET_TOP
    elif shape_type == "Line":
        shape["x1"] = int(shape["x1"]) + TARGET_LEFT
        shape["y1"] = int(shape["y1"]) + TARGET_TOP
        shape["x2"] = int(shape["x2"]) + TARGET_LEFT
        shape["y2"] = int(shape["y2"]) + TARGET_TOP
    else:
        for point in shape["points"]:  # type: ignore[index]
            point["x"] = int(point["x"]) + TARGET_LEFT
            point["y"] = int(point["y"]) + TARGET_TOP


def apply_requested_style(shape: dict[str, object]) -> None:
    if shape["type"] in {"Line", "Polyline"}:
        shape["lineColor"] = LINE_COLOR
        shape["lineWidth"] = max(1, int(shape.get("lineWidth", 1)))
        return
    shape["backColor"] = OBJECT_FILL
    shape["backFillPattern"] = "Solid"
    shape["borderColor"] = LINE_COLOR
    shape["borderWidth"] = max(1, int(shape.get("borderWidth", 1)))


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", type=Path, required=True)
    parser.add_argument("--hmi-device", required=True)
    parser.add_argument("--screen-name", default=DEFAULT_SCREEN_NAME)
    parser.add_argument("--source", type=Path, default=SOURCE)
    parser.add_argument("--output-dir", type=Path, default=DEFAULT_OUTPUT)
    parser.add_argument("--max-shapes-per-batch", type=int, default=60)
    parser.add_argument("--max-points-per-batch", type=int, default=900)
    arguments = parser.parse_args()
    if arguments.max_shapes_per_batch <= 0 or arguments.max_points_per_batch <= 0:
        parser.error("Batch limits must be positive")

    graphics, viewbox = collect_graphics(arguments.source)
    source_shapes, source_metadata = classify_graphics(graphics)
    all_shapes, mapping = quantize_wincc_shapes(
        source_shapes,
        viewbox,
        TARGET_WIDTH,
        TARGET_HEIGHT,
    )
    excluded_type_counts = Counter(
        str(shape["type"])
        for shape in all_shapes
        if shape["type"] not in ALLOWED_TYPES
    )
    shapes = [shape for shape in all_shapes if shape["type"] in ALLOWED_TYPES]
    for shape in shapes:
        translate_shape(shape)
        apply_requested_style(shape)

    relative_offset = mapping["offset"]
    mapping["offset"] = [
        float(relative_offset[0]) + TARGET_LEFT,  # type: ignore[index]
        float(relative_offset[1]) + TARGET_TOP,  # type: ignore[index]
    ]
    mapping["screenWidth"] = SCREEN_WIDTH
    mapping["screenHeight"] = SCREEN_HEIGHT
    mapping["targetRectangle"] = {
        "left": TARGET_LEFT,
        "top": TARGET_TOP,
        "width": TARGET_WIDTH,
        "height": TARGET_HEIGHT,
    }

    chunks = chunk_shapes(
        shapes,
        arguments.max_shapes_per_batch,
        arguments.max_points_per_batch,
    )
    if len(chunks) > 98:
        raise ValueError("More than 98 create batches would be required")

    output_dir = arguments.output_dir.resolve()
    output_dir.mkdir(parents=True, exist_ok=True)
    for stale in output_dir.glob("[0-9][0-9]_create.json"):
        stale.unlink()

    connection = connect_call(arguments.project)
    write_preview(
        output_dir / "planned_screen.svg",
        shapes,
        SCREEN_WIDTH,
        SCREEN_HEIGHT,
    )
    write_json(
        output_dir / "00_cleanup_target.json",
        [
            connection,
            {
                "name": "DeleteUnifiedScreenIfExists",
                "arguments": {
                    "hmiDeviceName": arguments.hmi_device,
                    "screenName": arguments.screen_name,
                },
            },
        ],
    )
    write_json(
        output_dir / "00_discovery.json",
        [
            connection,
            {"name": "GetProjectDetails", "arguments": {}},
            {"name": "ListUnifiedHmiDevices", "arguments": {}},
            {
                "name": "ListUnifiedScreens",
                "arguments": {"hmiDeviceName": arguments.hmi_device},
            },
            {
                "name": "InspectUnifiedReferenceScreen",
                "arguments": {
                    "hmiDeviceName": arguments.hmi_device,
                    "screenName": REFERENCE_SCREEN,
                },
            },
        ],
    )

    batches: list[dict[str, object]] = []
    shape_offset = 0
    for index, chunk in enumerate(chunks, start=1):
        path = output_dir / f"{index:02d}_create.json"
        write_json(
            path,
            [
                connection,
                {
                    "name": "CreateUnifiedShapes",
                    "arguments": {
                        "hmiDeviceName": arguments.hmi_device,
                        "screenName": arguments.screen_name,
                        "createScreenIfMissing": index == 1,
                        "screenWidth": SCREEN_WIDTH,
                        "screenHeight": SCREEN_HEIGHT,
                        "screenBackColor": SCREEN_BACKGROUND,
                        "shapes": chunk,
                    },
                },
            ],
        )
        batches.append(
            {
                "file": path.name,
                "sha256": hashlib.sha256(path.read_bytes()).hexdigest(),
                "shapeOffset": shape_offset,
                "shapeCount": len(chunk),
                "pointCount": sum(point_count(shape) for shape in chunk),
                "firstShape": chunk[0]["name"],
                "lastShape": chunk[-1]["name"],
            }
        )
        shape_offset += len(chunk)

    write_json(
        output_dir / "99_verify.json",
        [
            connection,
            {
                "name": "ListUnifiedScreens",
                "arguments": {"hmiDeviceName": arguments.hmi_device},
            },
            {
                "name": "InspectUnifiedReferenceScreen",
                "arguments": {
                    "hmiDeviceName": arguments.hmi_device,
                    "screenName": arguments.screen_name,
                },
            },
        ],
    )
    write_json(
        output_dir / "save_after_structural_and_visual_validation.json",
        [connection, {"name": "SaveProject", "arguments": {}}],
    )

    manifest = {
        "source": str(arguments.source.resolve()),
        "projectPath": str(arguments.project.resolve()),
        "hmiDeviceName": arguments.hmi_device,
        "screenName": arguments.screen_name,
        "screenWidth": SCREEN_WIDTH,
        "screenHeight": SCREEN_HEIGHT,
        "screenBackColor": SCREEN_BACKGROUND,
        "objectFill": OBJECT_FILL,
        "lineAndBorderColor": LINE_COLOR,
        "referenceScreen": REFERENCE_SCREEN,
        "referenceGraphic": REFERENCE_GRAPHIC,
        "referenceRectangle": mapping["targetRectangle"],
        "shapeCount": len(shapes),
        "pointCount": sum(point_count(shape) for shape in shapes),
        "strategy": "regular Toolbox primitives only; irregular Polygon and Polyline objects omitted",
        "allowedTypes": sorted(ALLOWED_TYPES),
        "typeCounts": dict(Counter(str(shape["type"]) for shape in shapes)),
        "excludedShapeCount": sum(excluded_type_counts.values()),
        "excludedTypeCounts": dict(excluded_type_counts),
        "sourceMetadata": source_metadata,
        "mapping": mapping,
        "batchCount": len(batches),
        "batches": batches,
        "saveExcludedFromCreateBatches": True,
    }
    (output_dir / "manifest.json").write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
        newline="\r\n",
    )
    print(json.dumps(manifest, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
