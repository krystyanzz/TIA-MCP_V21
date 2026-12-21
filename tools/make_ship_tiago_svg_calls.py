#!/usr/bin/env python3
"""Build MCP calls that create a new Unified screen from DESENHO TIAGO - 1.svg."""

from __future__ import annotations

import json
import subprocess
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
PROJECT = (
    ROOT.parent.parent
    / "Documents"
    / "Automation"
    / "Modec_MV24_Alarm_System_V21_1"
    / "Modec_MV24_Alarm_System_V21_1.ap21"
)
GENERATOR = Path(__file__).with_name("generate_ship_tiago_svg.py")
OUTPUT = ROOT / "tmp" / "create_ship_tiago_svg_calls.json"
PREVIEW = ROOT / "tmp" / "ship-tiago-isa-preview.svg"


def main() -> None:
    generated = subprocess.run(
        ["python", str(GENERATOR), "--preview", str(PREVIEW)],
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
    OUTPUT.write_text(
        json.dumps(calls, ensure_ascii=False, separators=(",", ":")),
        encoding="utf-8",
    )
    print(
        json.dumps(
            {
                "output": str(OUTPUT),
                "preview": str(PREVIEW),
                "screenName": payload["screenName"],
                "shapeCount": payload["shapeCount"],
                "sourceAppearancePathCount": payload["sourceAppearancePathCount"],
                "omittedCollapsedPaths": payload["omittedCollapsedPaths"],
                "pointCount": payload["pointCount"],
                "sourceBounds": payload["sourceBounds"],
                "scale": payload["scale"],
            },
            ensure_ascii=False,
        )
    )


if __name__ == "__main__":
    main()
