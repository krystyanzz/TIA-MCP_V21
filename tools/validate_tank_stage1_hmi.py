#!/usr/bin/env python3
"""Validate the generated native Unified model for Tanque do Vitin stage 1."""

from __future__ import annotations

import json

import generate_tank_stage1_hmi as generator


def main() -> None:
    model = generator.build_model()
    shapes = model["shapes"]
    tags = model["tags"]
    dynamics = model["dynamizations"]
    shape_names = [shape["name"] for shape in shapes]
    tag_names = [tag["name"] for tag in tags]
    failures: list[str] = []

    if len(shape_names) != len(set(shape_names)):
        failures.append("duplicate native shape names")
    if len(tag_names) != len(set(tag_names)):
        failures.append("duplicate HMI tag names")
    if any(shape["type"] in {"Text", "VectorText"} for shape in shapes):
        failures.append("static labels were not fully converted to native polylines")

    required_shapes = {
        "Tank_LevelBody",
        "FV0001_Left",
        "FV0001_Right",
        "BBA0001_Body",
        "BBA0001_Impeller",
        "SV0001_Left",
        "SV0001_Right",
        "Lamp_ZSH0001",
        "Lamp_ZSL0001",
        "Tank_LevelValue",
        "PV_FT1Value",
        "PV_FT2Value",
        "SP_LevelValue",
        "SP_FlowValue",
        "PV_SpeedValue",
    }
    failures.extend(f"missing shape: {name}" for name in sorted(required_shapes - set(shape_names)))

    required_tags = {
        "HMI_Production",
        "HMI_Standby",
        "PumpPermissive",
        "FV0001_Open",
        "BBA0001_Run",
        "SV0001_Open",
        "ZSH0001",
        "ZSL0001",
        "FAH0001",
        "FALL0001",
        "LAHH0001",
        "LAH0001",
        "LAL0001",
        "LALL0001",
        "FC1_Interlock",
        "FC2_ForcedManual",
        "PumpTrip",
        "XSTrip",
        "LevelPercent",
        "FT0001_m3h",
        "FT0002_m3h",
        "LevelSPPercent",
        "FlowSP_m3h",
        "PumpSpeedPercent",
    }
    failures.extend(f"missing tag: {name}" for name in sorted(required_tags - set(tag_names)))

    for dynamic in dynamics:
        if dynamic["shapeName"] not in shape_names:
            failures.append(f'dynamization references missing shape: {dynamic["shapeName"]}')
        if dynamic["tagName"] not in tag_names:
            failures.append(f'dynamization references missing tag: {dynamic["tagName"]}')

    level_bindings = [
        dynamic
        for dynamic in dynamics
        if dynamic["shapeName"] == "Tank_LevelBody"
        and dynamic["propertyName"] == "FillLevel"
        and dynamic["tagName"] == "LevelPercent"
        and dynamic["valueToColor"] == {}
    ]
    if len(level_bindings) != 1:
        failures.append("tank fill-level direct dynamization is missing or duplicated")

    report = {
        "screen": model["screenName"],
        "size": [model["screenWidth"], model["screenHeight"]],
        "shapeCount": len(shapes),
        "polylineCount": sum(shape["type"] == "Polyline" for shape in shapes),
        "tagCount": len(tags),
        "dynamizationCount": len(dynamics),
        "failureCount": len(failures),
        "failures": failures,
    }
    print(json.dumps(report, ensure_ascii=False, indent=2))
    if failures:
        raise SystemExit(1)


if __name__ == "__main__":
    main()
