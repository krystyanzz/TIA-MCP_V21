#!/usr/bin/env python3
"""Read-only live checkpoint validator for native TELA_IA_14500 objects."""

from __future__ import annotations

import argparse
from collections import Counter, defaultdict
from contextlib import redirect_stdout
from io import StringIO
import json
from pathlib import Path

from tia_mcp_client import TiaMcpClient


TYPE_MAP = {
    "Rectangle": "HmiRectangle",
    "Circle": "HmiCircle",
    "Ellipse": "HmiEllipse",
    "Polygon": "HmiPolygon",
    "Polyline": "HmiPolyline",
    "Line": "HmiLine",
}
TARGET = {"left": 246, "top": 76, "right": 1756, "bottom": 1080}


def read_json(path: Path) -> object:
    return json.loads(path.read_text(encoding="utf-8-sig"))


def rgb(value: object) -> tuple[int, int, int] | None:
    if not isinstance(value, dict):
        return None
    try:
        return int(value["r"]), int(value["g"]), int(value["b"])
    except (KeyError, TypeError, ValueError):
        return None


def expected_rgb(hex_color: str) -> tuple[int, int, int]:
    value = hex_color.lstrip("#")
    return int(value[0:2], 16), int(value[2:4], 16), int(value[4:6], 16)


def as_int(value: object) -> object:
    try:
        return int(value)  # type: ignore[arg-type]
    except (TypeError, ValueError):
        return value


def add_exact(differences: dict[str, object], actual: dict, expected: dict[str, object]) -> None:
    for key, planned in expected.items():
        observed = actual.get(key)
        if isinstance(planned, int):
            observed = as_int(observed)
        if observed != planned:
            differences[key] = [planned, observed]


def polygon_signature(points: list[tuple[int, int]]) -> tuple[tuple[int, int], ...]:
    candidates: list[tuple[tuple[int, int], ...]] = []
    for sequence in (points, list(reversed(points))):
        for index in range(len(sequence)):
            candidates.append(tuple(sequence[index:] + sequence[:index]))
    return min(candidates)


def expected_geometry(shape: dict) -> tuple[dict[str, object], dict[str, int], tuple[object, ...]]:
    shape_type = shape["type"]
    if shape_type == "Rectangle":
        left, top = int(shape["left"]), int(shape["top"])
        width, height = int(shape["width"]), int(shape["height"])
        exact = {"Left": left, "Top": top, "Width": width, "Height": height}
        signature = (shape_type, left, top, width, height)
    elif shape_type == "Circle":
        cx, cy, radius = int(shape["centerX"]), int(shape["centerY"]), int(shape["radius"])
        left, top, width, height = cx - radius, cy - radius, radius * 2, radius * 2
        exact = {"CenterX": cx, "CenterY": cy, "Radius": radius}
        signature = (shape_type, cx, cy, radius)
    elif shape_type == "Ellipse":
        cx, cy = int(shape["centerX"]), int(shape["centerY"])
        rx, ry = int(shape["radiusX"]), int(shape["radiusY"])
        left, top, width, height = cx - rx, cy - ry, rx * 2, ry * 2
        exact = {"CenterX": cx, "CenterY": cy, "RadiusX": rx, "RadiusY": ry}
        signature = (shape_type, cx, cy, rx, ry)
    elif shape_type in {"Polygon", "Polyline"}:
        points = [(int(point["x"]), int(point["y"])) for point in shape["points"]]
        left, top = min(point[0] for point in points), min(point[1] for point in points)
        width = max(point[0] for point in points) - left
        height = max(point[1] for point in points) - top
        exact = {
            "Left": left,
            "Top": top,
            "Width": max(1, width),
            "Height": max(1, height),
            "Points": [{"X": x - left, "Y": y - top} for x, y in points],
        }
        signature = (
            (shape_type, polygon_signature(points))
            if shape_type == "Polygon"
            else (shape_type, min(tuple(points), tuple(reversed(points))))
        )
    else:
        x1, y1 = int(shape["x1"]), int(shape["y1"])
        x2, y2 = int(shape["x2"]), int(shape["y2"])
        left, top = min(x1, x2), min(y1, y2)
        width, height = max(1, abs(x2 - x1)), max(1, abs(y2 - y1))
        exact = {
            "Left": left,
            "Top": top,
            "Width": width,
            "Height": height,
        }
        signature = (shape_type, tuple(sorted(((x1, y1), (x2, y2)))))
    return exact, {"left": left, "top": top, "right": left + width, "bottom": top + height}, signature


def compare_shape(planned: dict, observed: dict) -> tuple[dict[str, object], dict[str, int], tuple[object, ...]]:
    differences: dict[str, object] = {}
    properties = observed.get("properties", {})
    expected_type = TYPE_MAP[planned["type"]]
    if observed.get("type") != expected_type:
        differences["Type"] = [expected_type, observed.get("type")]

    exact, box, geometry_signature = expected_geometry(planned)
    points = exact.pop("Points", None)
    add_exact(differences, properties, exact)
    if points is not None:
        actual_points = [
            {"X": int(point["X"]), "Y": int(point["Y"])}
            for point in properties.get("Points", [])
        ]
        if actual_points != points:
            differences["Points"] = [points, actual_points]

    if planned["type"] == "Line":
        actual_left = int(properties.get("Left", 0))
        actual_top = int(properties.get("Top", 0))
        actual_endpoints = sorted(
            [
                (
                    actual_left + int(properties.get("X1", 0)),
                    actual_top + int(properties.get("Y1", 0)),
                ),
                (
                    actual_left + int(properties.get("X2", 0)),
                    actual_top + int(properties.get("Y2", 0)),
                ),
            ]
        )
        expected_endpoints = sorted(
            [
                (int(planned["x1"]), int(planned["y1"])),
                (int(planned["x2"]), int(planned["y2"])),
            ]
        )
        if actual_endpoints != expected_endpoints:
            differences["Endpoints"] = [expected_endpoints, actual_endpoints]

    if planned["type"] in {"Line", "Polyline"}:
        add_exact(differences, properties, {"LineWidth": int(planned["lineWidth"])})
        wanted_color = expected_rgb(planned["lineColor"])
        if rgb(properties.get("LineColor")) != wanted_color:
            differences["LineColor"] = [wanted_color, rgb(properties.get("LineColor"))]
        style_signature: tuple[object, ...] = (wanted_color, int(planned["lineWidth"]))
    else:
        add_exact(
            differences,
            properties,
            {"BackFillPattern": "Solid", "BorderWidth": int(planned["borderWidth"])},
        )
        wanted_back = expected_rgb(planned["backColor"])
        wanted_border = expected_rgb(planned["borderColor"])
        if rgb(properties.get("BackColor")) != wanted_back:
            differences["BackColor"] = [wanted_back, rgb(properties.get("BackColor"))]
        if rgb(properties.get("BorderColor")) != wanted_border:
            differences["BorderColor"] = [wanted_border, rgb(properties.get("BorderColor"))]
        style_signature = (
            wanted_back,
            "Solid",
            wanted_border,
            int(planned["borderWidth"]),
        )

    opacity = properties.get("Opacity")
    if opacity is not None and float(opacity) != 1.0:
        differences["Opacity"] = [1.0, opacity]
    if properties.get("Visible") is not True:
        differences["Visible"] = [True, properties.get("Visible")]
    return differences, box, geometry_signature + style_signature


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("expected", type=Path)
    parser.add_argument("--project", type=Path, required=True)
    parser.add_argument("--hmi-device", required=True)
    parser.add_argument("--screen-name", required=True)
    parser.add_argument("--exe", type=Path, required=True)
    parser.add_argument("--output", type=Path)
    arguments = parser.parse_args()

    expected = read_json(arguments.expected)
    if not isinstance(expected, list):
        raise TypeError("Expected shape document must contain a JSON list")

    muted = StringIO()
    with redirect_stdout(muted), TiaMcpClient(
        exe=arguments.exe,
        client_name="validate-tela-ia-14500-native-live",
        max_output_chars=0,
    ) as client:
        client.call_tool("ConnectToProject", {"projectPath": str(arguments.project.resolve())})
        screens = client.call_tool("ListUnifiedScreens", {"hmiDeviceName": arguments.hmi_device})
        inspection = client.call_tool(
            "InspectUnifiedReferenceScreen",
            {"hmiDeviceName": arguments.hmi_device, "screenName": arguments.screen_name},
        )

    actual = inspection["objects"]
    screen = inspection["screen"]
    expected_names = [shape["name"] for shape in expected]
    actual_names = [item["name"] for item in actual]
    expected_by_name = {shape["name"]: shape for shape in expected}
    actual_by_name = {item["name"]: item for item in actual}
    mismatches: list[dict[str, object]] = []
    boxes: list[dict[str, int]] = []
    signature_names: defaultdict[tuple[object, ...], list[str]] = defaultdict(list)
    orientation_counts: Counter[str] = Counter()

    for name in sorted(set(expected_names) & set(actual_names)):
        planned = expected_by_name[name]
        observed = actual_by_name[name]
        differences, box, signature = compare_shape(planned, observed)
        boxes.append(box)
        signature_names[signature].append(name)
        if planned["type"] == "Line":
            x1, y1, x2, y2 = (int(planned[key]) for key in ("x1", "y1", "x2", "y2"))
            orientation = "Horizontal" if y1 == y2 else "Vertical" if x1 == x2 else "Diagonal"
            orientation_counts[orientation] += 1
        if differences:
            mismatches.append({"name": name, "differences": differences})

    listed = next((item for item in screens if item["name"] == arguments.screen_name), None)
    union = None
    if boxes:
        union = {
            "left": min(box["left"] for box in boxes),
            "top": min(box["top"] for box in boxes),
            "right": max(box["right"] for box in boxes),
            "bottom": max(box["bottom"] for box in boxes),
        }
    equivalent_groups = [names for names in signature_names.values() if len(names) > 1]
    screen_color = rgb(screen.get("backColor"))
    result = {
        "valid": False,
        "screen": arguments.screen_name,
        "screenWidth": as_int(screen.get("width")),
        "screenHeight": as_int(screen.get("height")),
        "screenBackColor": screen_color,
        "listedObjectCount": None if listed is None else listed.get("objectCount"),
        "expectedObjectCount": len(expected),
        "actualObjectCount": len(actual),
        "expectedTypeCounts": dict(Counter(shape["type"] for shape in expected)),
        "actualTypeCounts": dict(Counter(item["type"] for item in actual)),
        "expectedLineOrientationCounts": dict(orientation_counts),
        "missingNameCount": len(set(expected_names) - set(actual_names)),
        "missingNameExamples": sorted(set(expected_names) - set(actual_names))[:20],
        "unexpectedNameCount": len(set(actual_names) - set(expected_names)),
        "unexpectedNameExamples": sorted(set(actual_names) - set(expected_names))[:20],
        "duplicateActualNameCount": len(actual_names) - len(set(actual_names)),
        "orderMatches": actual_names == expected_names,
        "drawingUnion": union,
        "targetArea": TARGET,
        "remainingEquivalentObjectGroupCount": len(equivalent_groups),
        "remainingEquivalentObjectExamples": equivalent_groups[:10],
        "propertyMismatchCount": len(mismatches),
        "propertyMismatchExamples": mismatches[:20],
        "inspectionWarnings": inspection.get("warnings", []),
    }
    result["valid"] = not any(
        [
            result["screenWidth"] != 1920,
            result["screenHeight"] != 1080,
            screen_color != (255, 255, 255),
            listed is None,
            result["listedObjectCount"] != len(expected),
            len(actual) != len(expected),
            result["missingNameCount"],
            result["unexpectedNameCount"],
            result["duplicateActualNameCount"],
            not result["orderMatches"],
            union != TARGET,
            result["remainingEquivalentObjectGroupCount"],
            result["propertyMismatchCount"],
            result["inspectionWarnings"],
        ]
    )
    payload = json.dumps(result, ensure_ascii=False, indent=2)
    if arguments.output:
        arguments.output.parent.mkdir(parents=True, exist_ok=True)
        arguments.output.write_text(payload + "\n", encoding="utf-8", newline="\r\n")
    print(payload)
    raise SystemExit(0 if result["valid"] else 1)


if __name__ == "__main__":
    main()
