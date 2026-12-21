#!/usr/bin/env python3
"""Create final clean batches from the validated TELA_IA_14500 shape plan."""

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


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("expected_shapes", type=Path)
    parser.add_argument("--output-dir", type=Path, required=True)
    parser.add_argument("--project", type=Path, required=True)
    parser.add_argument("--hmi-device", required=True)
    parser.add_argument("--screen-name", required=True)
    parser.add_argument("--batch-size", type=int, default=75)
    arguments = parser.parse_args()
    if arguments.batch_size <= 0:
        parser.error("--batch-size must be positive")

    shapes = json.loads(arguments.expected_shapes.read_text(encoding="utf-8-sig"))
    output_dir = arguments.output_dir.resolve()
    output_dir.mkdir(parents=True, exist_ok=True)
    connection = {
        "name": "ConnectToProject",
        "arguments": {"projectPath": str(arguments.project.resolve())},
    }
    batches: list[dict] = []
    for index, offset in enumerate(range(0, len(shapes), arguments.batch_size), start=1):
        chunk = shapes[offset : offset + arguments.batch_size]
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
                        "screenWidth": 1920,
                        "screenHeight": 1080,
                        "screenBackColor": "#FFFFFF",
                        "shapes": chunk,
                    },
                },
            ],
        )
        batches.append(
            {
                "file": path.name,
                "offset": offset,
                "count": len(chunk),
                "sha256": hashlib.sha256(path.read_bytes()).hexdigest(),
            }
        )

    write_json(output_dir / "final_expected_shapes.json", shapes)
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
        "screenWidth": 1920,
        "screenHeight": 1080,
        "shapeCount": len(shapes),
        "typeCounts": dict(Counter(shape["type"] for shape in shapes)),
        "batchCount": len(batches),
        "batches": batches,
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
