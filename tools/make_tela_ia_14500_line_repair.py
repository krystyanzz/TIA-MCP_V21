#!/usr/bin/env python3
"""Generate checkpointed repair batches for TELA_IA_14500 line segments."""

from __future__ import annotations

import argparse
from collections import Counter
import hashlib
import json
from pathlib import Path


def write_json(path: Path, value: object) -> None:
    path.write_text(
        json.dumps(value, ensure_ascii=False, separators=(",", ":")),
        encoding="utf-8",
        newline="\r\n",
    )


def chunks(values: list, size: int) -> list[list]:
    return [values[index : index + size] for index in range(0, len(values), size)]


def load_shapes(batch_dir: Path) -> list[dict]:
    shapes: list[dict] = []
    for path in sorted(batch_dir.glob("[0-9][0-9]_create.json")):
        calls = json.loads(path.read_text(encoding="utf-8-sig"))
        shapes.extend(calls[1]["arguments"]["shapes"])
    return shapes


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("source_batch_dir", type=Path)
    parser.add_argument("--output-dir", type=Path, required=True)
    parser.add_argument("--project", type=Path, required=True)
    parser.add_argument("--hmi-device", required=True)
    parser.add_argument("--screen-name", required=True)
    parser.add_argument("--batch-size", type=int, default=75)
    arguments = parser.parse_args()
    if arguments.batch_size <= 0:
        parser.error("--batch-size must be positive")

    original = load_shapes(arguments.source_batch_dir.resolve())
    original_lines = [shape for shape in original if shape["type"] == "Line"]
    retained = [shape for shape in original if shape["type"] != "Line"]
    replacements: list[dict] = []
    degenerate_names: list[str] = []
    for line in original_lines:
        first = {"x": int(line["x1"]), "y": int(line["y1"])}
        second = {"x": int(line["x2"]), "y": int(line["y2"])}
        if first == second:
            degenerate_names.append(str(line["name"]))
            continue
        replacements.append(
            {
                "type": "Polyline",
                "name": line["name"],
                "points": [first, second],
                "lineColor": "#000000",
                "lineWidth": int(line.get("lineWidth", 1)),
            }
        )

    output_dir = arguments.output_dir.resolve()
    output_dir.mkdir(parents=True, exist_ok=True)
    connection = {
        "name": "ConnectToProject",
        "arguments": {"projectPath": str(arguments.project.resolve())},
    }

    delete_batches: list[dict] = []
    for index, names in enumerate(
        chunks([str(shape["name"]) for shape in original_lines], arguments.batch_size),
        start=1,
    ):
        path = output_dir / f"{index:02d}_delete.json"
        write_json(
            path,
            [
                connection,
                {
                    "name": "DeleteUnifiedShapes",
                    "arguments": {
                        "hmiDeviceName": arguments.hmi_device,
                        "screenName": arguments.screen_name,
                        "names": names,
                    },
                },
            ],
        )
        delete_batches.append(
            {
                "file": path.name,
                "count": len(names),
                "sha256": hashlib.sha256(path.read_bytes()).hexdigest(),
            }
        )

    create_batches: list[dict] = []
    for index, shapes in enumerate(chunks(replacements, arguments.batch_size), start=1):
        path = output_dir / f"{index:02d}_recreate_lines.json"
        write_json(
            path,
            [
                connection,
                {
                    "name": "CreateUnifiedShapes",
                    "arguments": {
                        "hmiDeviceName": arguments.hmi_device,
                        "screenName": arguments.screen_name,
                        "createScreenIfMissing": False,
                        "screenWidth": 1920,
                        "screenHeight": 1080,
                        "screenBackColor": "#FFFFFF",
                        "shapes": shapes,
                    },
                },
            ],
        )
        create_batches.append(
            {
                "file": path.name,
                "count": len(shapes),
                "sha256": hashlib.sha256(path.read_bytes()).hexdigest(),
            }
        )

    final_expected = retained + replacements
    write_json(output_dir / "final_expected_shapes.json", final_expected)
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
        "projectPath": str(arguments.project.resolve()),
        "hmiDeviceName": arguments.hmi_device,
        "screenName": arguments.screen_name,
        "deletedHmiLineCount": len(original_lines),
        "straightPolylineCount": len(replacements),
        "omittedDegenerateLineCount": len(degenerate_names),
        "omittedDegenerateLineNames": degenerate_names,
        "finalObjectCount": len(final_expected),
        "finalTypeCounts": dict(Counter(shape["type"] for shape in final_expected)),
        "deleteBatches": delete_batches,
        "createBatches": create_batches,
        "saveExcluded": True,
    }
    (output_dir / "manifest.json").write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
        newline="\r\n",
    )
    print(json.dumps(manifest, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
