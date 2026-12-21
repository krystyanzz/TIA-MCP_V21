#!/usr/bin/env python3
"""Read-only live validation for the regular-shape TELA_IA_14500 build."""

from __future__ import annotations

import argparse
from collections import Counter
from contextlib import redirect_stdout
from io import StringIO
import json
from pathlib import Path

from tia_mcp_client import TiaMcpClient


TYPE_MAP = {
    "Rectangle": "HmiRectangle",
    "Circle": "HmiCircle",
    "Ellipse": "HmiEllipse",
    "Line": "HmiLine",
    "Polyline": "HmiPolyline",
}


def expected_shapes(batch_dir: Path) -> list[dict]:
    final_plan = batch_dir / "final_expected_shapes.json"
    if final_plan.is_file():
        return json.loads(final_plan.read_text(encoding="utf-8-sig"))
    result: list[dict] = []
    for path in sorted(batch_dir.glob("[0-9][0-9]_create.json")):
        calls = json.loads(path.read_text(encoding="utf-8-sig"))
        result.extend(calls[1]["arguments"]["shapes"])
    return result


def rgb(value: object) -> tuple[int, int, int] | None:
    if not isinstance(value, dict):
        return None
    try:
        return int(value["r"]), int(value["g"]), int(value["b"])
    except (KeyError, TypeError, ValueError):
        return None


def compare_properties(expected: dict, actual: dict) -> dict:
    shape_type = expected["type"]
    differences: dict[str, object] = {}
    exact: dict[str, int | str] = {}
    colors: dict[str, tuple[int, int, int]] = {}

    if shape_type == "Rectangle":
        exact = {
            "Left": int(expected["left"]),
            "Top": int(expected["top"]),
            "Width": int(expected["width"]),
            "Height": int(expected["height"]),
            "BackFillPattern": "Solid",
            "BorderWidth": int(expected["borderWidth"]),
        }
        colors = {"BackColor": (225, 228, 235), "BorderColor": (0, 0, 0)}
    elif shape_type == "Circle":
        exact = {
            "CenterX": int(expected["centerX"]),
            "CenterY": int(expected["centerY"]),
            "Radius": int(expected["radius"]),
            "BackFillPattern": "Solid",
            "BorderWidth": int(expected["borderWidth"]),
        }
        colors = {"BackColor": (225, 228, 235), "BorderColor": (0, 0, 0)}
    elif shape_type == "Ellipse":
        exact = {
            "CenterX": int(expected["centerX"]),
            "CenterY": int(expected["centerY"]),
            "RadiusX": int(expected["radiusX"]),
            "RadiusY": int(expected["radiusY"]),
            "BackFillPattern": "Solid",
            "BorderWidth": int(expected["borderWidth"]),
        }
        colors = {"BackColor": (225, 228, 235), "BorderColor": (0, 0, 0)}
    elif shape_type == "Line":
        x1, y1 = int(expected["x1"]), int(expected["y1"])
        x2, y2 = int(expected["x2"]), int(expected["y2"])
        left, top = min(x1, x2), min(y1, y2)
        exact = {
            "Left": left,
            "Top": top,
            "Width": max(1, abs(x2 - x1)),
            "Height": max(1, abs(y2 - y1)),
            "X1": x1 - left,
            "Y1": y1 - top,
            "X2": x2 - left,
            "Y2": y2 - top,
            "LineWidth": int(expected["lineWidth"]),
        }
        colors = {"LineColor": (0, 0, 0)}
    elif shape_type == "Polyline":
        points = expected["points"]
        left = min(int(point["x"]) for point in points)
        top = min(int(point["y"]) for point in points)
        exact = {
            "Left": left,
            "Top": top,
            "Width": max(1, max(int(point["x"]) for point in points) - left),
            "Height": max(1, max(int(point["y"]) for point in points) - top),
            "LineWidth": int(expected["lineWidth"]),
        }
        expected_points = [
            {"X": int(point["x"]) - left, "Y": int(point["y"]) - top}
            for point in points
        ]
        actual_points = [
            {"X": int(point["X"]), "Y": int(point["Y"])}
            for point in actual.get("Points", [])
        ]
        if actual_points != expected_points:
            differences["Points"] = [expected_points, actual_points]
        colors = {"LineColor": (0, 0, 0)}

    for name, value in exact.items():
        observed = actual.get(name)
        if isinstance(value, int) and observed is not None:
            try:
                observed = int(observed)
            except (TypeError, ValueError):
                pass
        if observed != value:
            differences[name] = [value, observed]
    for name, value in colors.items():
        observed = rgb(actual.get(name))
        if observed != value:
            differences[name] = [value, observed]
    return differences


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("batch_dir", type=Path)
    parser.add_argument("--project", type=Path, required=True)
    parser.add_argument("--hmi-device", required=True)
    parser.add_argument("--screen-name", required=True)
    parser.add_argument("--exe", type=Path, required=True)
    arguments = parser.parse_args()

    expected = expected_shapes(arguments.batch_dir)
    muted = StringIO()
    with redirect_stdout(muted), TiaMcpClient(
        exe=arguments.exe,
        client_name="validate-tela-ia-14500",
        max_output_chars=0,
    ) as client:
        client.call_tool(
            "ConnectToProject", {"projectPath": str(arguments.project.resolve())}
        )
        screens = client.call_tool(
            "ListUnifiedScreens", {"hmiDeviceName": arguments.hmi_device}
        )
        inspection = client.call_tool(
            "InspectUnifiedReferenceScreen",
            {
                "hmiDeviceName": arguments.hmi_device,
                "screenName": arguments.screen_name,
            },
        )

    actual = inspection["objects"]
    screen = inspection["screen"]
    expected_names = [shape["name"] for shape in expected]
    actual_names = [item["name"] for item in actual]
    expected_by_name = {shape["name"]: shape for shape in expected}
    actual_by_name = {item["name"]: item for item in actual}
    mismatches: list[dict] = []

    for name in sorted(set(expected_names) & set(actual_names)):
        planned = expected_by_name[name]
        observed = actual_by_name[name]
        difference: dict[str, object] = {}
        expected_type = TYPE_MAP[planned["type"]]
        if observed["type"] != expected_type:
            difference["type"] = [expected_type, observed["type"]]
        properties = compare_properties(planned, observed["properties"])
        if properties:
            difference["properties"] = properties
            if planned["type"] == "Line":
                actual_properties = observed["properties"]
                difference["plannedGlobalEndpoints"] = [
                    [int(planned["x1"]), int(planned["y1"])],
                    [int(planned["x2"]), int(planned["y2"])],
                ]
                difference["actualGlobalEndpoints"] = [
                    [
                        int(actual_properties["Left"]) + int(actual_properties["X1"]),
                        int(actual_properties["Top"]) + int(actual_properties["Y1"]),
                    ],
                    [
                        int(actual_properties["Left"]) + int(actual_properties["X2"]),
                        int(actual_properties["Top"]) + int(actual_properties["Y2"]),
                    ],
                ]
        if difference:
            mismatches.append({"name": name, **difference})

    listed_screen = next(
        (item for item in screens if item["name"] == arguments.screen_name), None
    )
    irregular_actual = [
        item["name"]
        for item in actual
        if item["type"] == "HmiPolygon"
        or (
            item["type"] == "HmiPolyline"
            and len(item["properties"].get("Points", [])) != 2
        )
    ]
    mismatch_property_counts = Counter(
        property_name
        for mismatch in mismatches
        for property_name in mismatch.get("properties", {})
    )
    def line_orientation(shape: dict) -> str:
        x_equal = int(shape["x1"]) == int(shape["x2"])
        y_equal = int(shape["y1"]) == int(shape["y2"])
        if x_equal and y_equal:
            return "Point"
        if y_equal:
            return "Horizontal"
        if x_equal:
            return "Vertical"
        return "Diagonal"

    expected_line_orientation_counts = Counter(
        line_orientation(shape) for shape in expected if shape["type"] == "Line"
    )
    mismatched_line_orientation_counts = Counter(
        line_orientation(expected_by_name[mismatch["name"]])
        for mismatch in mismatches
        if expected_by_name[mismatch["name"]]["type"] == "Line"
    )
    result = {
        "screen": arguments.screen_name,
        "screenWidth": screen["width"],
        "screenHeight": screen["height"],
        "listedObjectCount": None if listed_screen is None else listed_screen["objectCount"],
        "expectedObjectCount": len(expected),
        "actualObjectCount": len(actual),
        "expectedTypeCounts": {
            key: sum(1 for shape in expected if shape["type"] == key)
            for key in TYPE_MAP
        },
        "actualTypeCounts": {
            value: sum(1 for item in actual if item["type"] == value)
            for value in TYPE_MAP.values()
        },
        "missingNames": sorted(set(expected_names) - set(actual_names))[:20],
        "unexpectedNames": sorted(set(actual_names) - set(expected_names))[:20],
        "duplicateActualNames": len(actual_names) - len(set(actual_names)),
        "orderMatches": actual_names == expected_names,
        "irregularObjectCount": len(irregular_actual),
        "irregularObjectExamples": irregular_actual[:20],
        "propertyMismatchCount": len(mismatches),
        "propertyMismatchCounts": dict(mismatch_property_counts),
        "expectedLineOrientationCounts": dict(expected_line_orientation_counts),
        "mismatchedLineOrientationCounts": dict(mismatched_line_orientation_counts),
        "propertyMismatchExamples": mismatches[:20],
        "inspectionWarnings": inspection.get("warnings", []),
    }
    print(json.dumps(result, ensure_ascii=False, indent=2))

    failed = any(
        [
            screen["width"] != 1920,
            screen["height"] != 1080,
            listed_screen is None,
            len(expected) != len(actual),
            bool(result["missingNames"]),
            bool(result["unexpectedNames"]),
            bool(result["duplicateActualNames"]),
            not result["orderMatches"],
            bool(result["irregularObjectCount"]),
            bool(result["propertyMismatchCount"]),
            bool(result["inspectionWarnings"]),
        ]
    )
    raise SystemExit(1 if failed else 0)


if __name__ == "__main__":
    main()
