#!/usr/bin/env python3
"""Build the deterministic MCP call list for the flat ship screen."""

from __future__ import annotations

import json
import subprocess
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
PROJECT = ROOT.parent.parent / "Documents" / "Automation" / "Modec_MV24_Alarm_System_V21_1" / "Modec_MV24_Alarm_System_V21_1.ap21"
GENERATOR = Path(__file__).with_name("generate_ship_isa_2d.py")
OUTPUT = ROOT / "tmp" / "recreate_ship_isa2d_calls.json"


def main() -> None:
    generated = subprocess.run(
        ["python", str(GENERATOR)],
        check=True,
        capture_output=True,
        text=True,
        encoding="utf-8",
    )
    payload = json.loads(generated.stdout)
    calls = [
        {
            "name": "ConnectToProject",
            "arguments": {"projectPath": str(PROJECT)},
        },
        {
            "name": "DeleteUnifiedScreen",
            "arguments": {
                "hmiDeviceName": "RT",
                "screenName": payload["screenName"],
            },
        },
        {
            "name": "CreateUnifiedShapes",
            "arguments": {
                "hmiDeviceName": "RT",
                "screenName": payload["screenName"],
                "createScreenIfMissing": True,
                "screenWidth": payload["screenWidth"],
                "screenHeight": payload["screenHeight"],
                "screenBackColor": payload["screenBackColor"],
                "shapes": payload["shapes"],
            },
        },
        {
            "name": "ListUnifiedScreens",
            "arguments": {"hmiDeviceName": "RT"},
        },
    ]
    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    OUTPUT.write_text(json.dumps(calls, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
    print(
        json.dumps(
            {
                "output": str(OUTPUT),
                "screenName": payload["screenName"],
                "shapeCount": payload["shapeCount"],
                "pointShapes": sum(shape["type"] in {"Polyline", "Polygon"} for shape in payload["shapes"]),
            },
            ensure_ascii=False,
        )
    )


if __name__ == "__main__":
    main()
