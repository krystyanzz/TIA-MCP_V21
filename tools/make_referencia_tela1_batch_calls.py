#!/usr/bin/env python3
"""Generate checkpointed CreateUnifiedShapes batches for Referencia_tela1.svg."""

from __future__ import annotations

import argparse
import html
import hashlib
import json
from pathlib import Path

from generate_referencia_tela1 import (
    SCREEN_BACKGROUND,
    SOURCE,
    classify_graphics,
    collect_graphics,
    quantize_wincc_shapes,
)


ROOT = Path(__file__).resolve().parents[1]
DEFAULT_OUTPUT = ROOT / "tmp" / "referencia_tela1_batches"
DEFAULT_SCREEN_NAME = "Referencia_tela1"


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


def point_count(shape: dict[str, object]) -> int:
    return len(shape.get("points", []))  # type: ignore[arg-type]


def chunk_shapes(
    shapes: list[dict[str, object]], max_shapes: int, max_points: int
) -> list[list[dict[str, object]]]:
    chunks: list[list[dict[str, object]]] = []
    current: list[dict[str, object]] = []
    current_points = 0
    for shape in shapes:
        shape_points = point_count(shape)
        if current and (len(current) >= max_shapes or current_points + shape_points > max_points):
            chunks.append(current)
            current = []
            current_points = 0
        current.append(shape)
        current_points += shape_points
    if current:
        chunks.append(current)
    return chunks


def write_preview(
    path: Path,
    shapes: list[dict[str, object]],
    screen_width: int,
    screen_height: int,
) -> None:
    elements = [
        f'<rect width="{screen_width}" height="{screen_height}" fill="{SCREEN_BACKGROUND}"/>'
    ]
    for shape in shapes:
        shape_type = shape["type"]
        if shape_type == "Rectangle":
            fill = shape.get("backColor", "none")
            elements.append(
                f'<rect x="{shape["left"]}" y="{shape["top"]}" width="{shape["width"]}" height="{shape["height"]}" '
                f'fill="{fill}" stroke="{shape["borderColor"]}" stroke-width="{shape["borderWidth"]}"/>'
            )
        elif shape_type == "Circle":
            fill = shape.get("backColor", "none")
            elements.append(
                f'<circle cx="{shape["centerX"]}" cy="{shape["centerY"]}" r="{shape["radius"]}" '
                f'fill="{fill}" stroke="{shape["borderColor"]}" stroke-width="{shape["borderWidth"]}"/>'
            )
        elif shape_type == "Ellipse":
            fill = shape.get("backColor", "none")
            elements.append(
                f'<ellipse cx="{shape["centerX"]}" cy="{shape["centerY"]}" rx="{shape["radiusX"]}" ry="{shape["radiusY"]}" '
                f'fill="{fill}" stroke="{shape["borderColor"]}" stroke-width="{shape["borderWidth"]}"/>'
            )
        elif shape_type == "Line":
            elements.append(
                f'<line x1="{shape["x1"]}" y1="{shape["y1"]}" x2="{shape["x2"]}" y2="{shape["y2"]}" '
                f'stroke="{shape["lineColor"]}" stroke-width="{shape["lineWidth"]}"/>'
            )
        else:
            points = " ".join(
                f'{point["x"]},{point["y"]}' for point in shape["points"]  # type: ignore[index]
            )
            tag = "polygon" if shape_type == "Polygon" else "polyline"
            fill = shape.get("backColor", "none")
            color = shape.get("borderColor", shape.get("lineColor", "#000000"))
            width = shape.get("borderWidth", shape.get("lineWidth", 1))
            elements.append(
                f'<{tag} points="{html.escape(points)}" fill="{fill}" stroke="{color}" stroke-width="{width}"/>'
            )
    path.write_text(
        f'<svg xmlns="http://www.w3.org/2000/svg" width="{screen_width}" height="{screen_height}" viewBox="0 0 {screen_width} {screen_height}">\n'
        + "\n".join(elements)
        + "\n</svg>\n",
        encoding="utf-8",
        newline="\r\n",
    )


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", type=Path, required=True)
    parser.add_argument("--hmi-device", required=True)
    parser.add_argument("--screen-name", default=DEFAULT_SCREEN_NAME)
    parser.add_argument("--screen-width", type=int, required=True)
    parser.add_argument("--screen-height", type=int, required=True)
    parser.add_argument("--source", type=Path, default=SOURCE)
    parser.add_argument("--output-dir", type=Path, default=DEFAULT_OUTPUT)
    parser.add_argument("--max-shapes-per-batch", type=int, default=60)
    parser.add_argument("--max-points-per-batch", type=int, default=900)
    arguments = parser.parse_args()
    if arguments.screen_width <= 0 or arguments.screen_height <= 0:
        parser.error("Screen dimensions must be positive")
    if arguments.max_shapes_per_batch <= 0 or arguments.max_points_per_batch <= 0:
        parser.error("Batch limits must be positive")

    graphics, viewbox = collect_graphics(arguments.source)
    source_shapes, source_metadata = classify_graphics(graphics)
    shapes, mapping = quantize_wincc_shapes(
        source_shapes, viewbox, arguments.screen_width, arguments.screen_height
    )
    chunks = chunk_shapes(
        shapes, arguments.max_shapes_per_batch, arguments.max_points_per_batch
    )
    if len(chunks) > 98:
        raise ValueError("More than 98 create batches would be required; raise the batch limits")

    output_dir = arguments.output_dir.resolve()
    output_dir.mkdir(parents=True, exist_ok=True)
    for stale in output_dir.glob("[0-9][0-9]_create.json"):
        stale.unlink()

    connection = connect_call(arguments.project)
    write_preview(
        output_dir / "planned_screen.svg",
        shapes,
        arguments.screen_width,
        arguments.screen_height,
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
                        "screenWidth": arguments.screen_width,
                        "screenHeight": arguments.screen_height,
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
        "screenWidth": arguments.screen_width,
        "screenHeight": arguments.screen_height,
        "screenBackColor": SCREEN_BACKGROUND,
        "shapeCount": len(shapes),
        "pointCount": sum(point_count(shape) for shape in shapes),
        "typeCounts": source_metadata["nativeTypeCounts"],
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
