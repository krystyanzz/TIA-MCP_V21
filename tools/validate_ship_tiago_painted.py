#!/usr/bin/env python3
"""Compare an inspected WinCC screen with the generated Tiago painted model."""

from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

import generate_ship_tiago_painted as painted


PREFIX = "CALL InspectUnifiedReferenceScreen: DONE "


def inspected_payload(path: Path) -> dict:
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        if line.startswith(PREFIX):
            return json.loads(line[len(PREFIX) :])
    raise ValueError(f"No InspectUnifiedReferenceScreen result found in {path}")


def expected_geometry(shape: dict) -> tuple[dict, list[dict]]:
    points = shape["points"]
    left = min(point["x"] for point in points)
    top = min(point["y"] for point in points)
    width = max(1, max(point["x"] for point in points) - left)
    height = max(1, max(point["y"] for point in points) - top)
    local_points = [
        {"X": point["x"] - left, "Y": point["y"] - top} for point in points
    ]
    return {
        "Left": left,
        "Top": top,
        "Width": width,
        "Height": height,
    }, local_points


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("inspect_log", type=Path)
    arguments = parser.parse_args()

    actual = inspected_payload(arguments.inspect_log)
    expected_shapes, metadata = painted.build_screen()
    actual_objects = actual["objects"]

    mismatches: list[dict] = []
    actual_point_count = 0
    for index, (expected, observed) in enumerate(
        zip(expected_shapes, actual_objects, strict=False), start=1
    ):
        expected_type = "HmiPolygon" if expected["type"] == "Polygon" else "HmiPolyline"
        expected_box, expected_points = expected_geometry(expected)
        observed_properties = observed["properties"]
        observed_points = [
            {"X": int(point["X"]), "Y": int(point["Y"])}
            for point in observed_properties.get("Points", [])
        ]
        actual_point_count += len(observed_points)

        differences: dict[str, object] = {}
        if observed["name"] != expected["name"]:
            differences["name"] = [expected["name"], observed["name"]]
        if observed["type"] != expected_type:
            differences["type"] = [expected_type, observed["type"]]
        observed_box = {
            key: int(observed_properties[key]) for key in expected_box
        }
        if observed_box != expected_box:
            differences["box"] = [expected_box, observed_box]
        if observed_points != expected_points:
            differences["points"] = {
                "expectedCount": len(expected_points),
                "actualCount": len(observed_points),
                "firstExpected": expected_points[:3],
                "firstActual": observed_points[:3],
            }
        if differences:
            mismatches.append({"index": index, **differences})

    result = {
        "expectedObjectCount": len(expected_shapes),
        "actualObjectCount": len(actual_objects),
        "expectedPointCount": metadata["totalPointCount"],
        "actualPointCount": actual_point_count,
        "duplicateActualNames": len(actual_objects)
        - len({item["name"] for item in actual_objects}),
        "mismatchCount": len(mismatches),
        "mismatchExamples": mismatches[:10],
        "inspectionWarnings": actual.get("warnings", []),
    }
    print(json.dumps(result, ensure_ascii=False, indent=2))
    if (
        result["expectedObjectCount"] != result["actualObjectCount"]
        or result["expectedPointCount"] != result["actualPointCount"]
        or result["duplicateActualNames"]
        or result["mismatchCount"]
    ):
        raise SystemExit(1)


if __name__ == "__main__":
    main()
