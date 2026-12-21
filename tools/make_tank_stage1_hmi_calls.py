#!/usr/bin/env python3
"""Build the checked MCP call sequence for the Tanque do Vitin stage-1 HMI."""

from __future__ import annotations

import json
import subprocess
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
PROJECT = Path(r"C:\Users\TIA\Documents\Automation\Tanque_do_Vitin_Etapa1\Tanque_do_Vitin_Etapa1.ap21")
GENERATOR = Path(__file__).with_name("generate_tank_stage1_hmi.py")
OUTPUT_DIRECTORY = ROOT / "tmp" / "tank_stage1_vector_batches"
PREVIEW = ROOT / "tmp" / "tank_stage1_hmi_preview.svg"
HMI_DEVICE = "HMI_RT_1"
SHAPES_PER_BATCH = 150


def main() -> None:
    generated = subprocess.run(
        ["python", str(GENERATOR), "--preview", str(PREVIEW)],
        check=True,
        capture_output=True,
        text=True,
        encoding="utf-8",
    )
    model = json.loads(generated.stdout)
    connect = {"name": "ConnectToProject", "arguments": {"projectPath": str(PROJECT)}}
    batches: list[tuple[str, list[dict[str, object]]]] = [
        (
            "01_tags_create.json",
            [
                connect,
                {"name": "CreateUnifiedTags", "arguments": {"hmiDeviceName": HMI_DEVICE, "tags": model["tags"]}},
            ],
        )
    ]
    shapes = model["shapes"]
    for chunk_index, offset in enumerate(range(0, len(shapes), SHAPES_PER_BATCH)):
        first = chunk_index == 0
        arguments: dict[str, object] = {
            "hmiDeviceName": HMI_DEVICE,
            "screenName": model["screenName"],
            "createScreenIfMissing": first,
            "shapes": shapes[offset : offset + SHAPES_PER_BATCH],
        }
        if first:
            arguments.update(
                {
                    "screenWidth": model["screenWidth"],
                    "screenHeight": model["screenHeight"],
                    "screenBackColor": model["screenBackColor"],
                }
            )
        batches.append(
            (
                f"{chunk_index + 2:02d}_shapes_create.json",
                [connect, {"name": "CreateUnifiedShapes", "arguments": arguments}],
            )
        )

    next_number = len(batches) + 1
    batches.append(
        (
            f"{next_number:02d}_dynamics_create.json",
            [
                connect,
                {
                    "name": "CreateUnifiedDynamizations",
                    "arguments": {
                        "hmiDeviceName": HMI_DEVICE,
                        "screenName": model["screenName"],
                        "dynamizations": model["dynamizations"],
                    },
                },
            ],
        )
    )
    next_number += 1
    batches.append(
        (
            f"{next_number:02d}_verify_create.json",
            [
                connect,
                {"name": "InspectUnifiedReferenceScreen", "arguments": {"hmiDeviceName": HMI_DEVICE, "screenName": model["screenName"]}},
                {"name": "ListUnifiedScreens", "arguments": {"hmiDeviceName": HMI_DEVICE}},
                {"name": "GetProjectTree", "arguments": {}},
                {"name": "SaveProject", "arguments": {}},
            ],
        )
    )

    OUTPUT_DIRECTORY.mkdir(parents=True, exist_ok=True)
    for filename, calls in batches:
        (OUTPUT_DIRECTORY / filename).write_text(
            json.dumps(calls, ensure_ascii=False, separators=(",", ":")),
            encoding="utf-8",
        )
    print(
        json.dumps(
            {
                "batchDirectory": str(OUTPUT_DIRECTORY),
                "batchCount": len(batches),
                "preview": str(PREVIEW),
                "screen": model["screenName"],
                "shapeCount": len(model["shapes"]),
                "tagCount": len(model["tags"]),
                "dynamizationCount": len(model["dynamizations"]),
            },
            ensure_ascii=False,
        )
    )


if __name__ == "__main__":
    main()
