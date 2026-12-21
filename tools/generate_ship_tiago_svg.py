#!/usr/bin/env python3
"""Convert DESENHO TIAGO - 1.svg into native WinCC Unified polylines."""

from __future__ import annotations

import argparse
import html
import json
import math
import re
import xml.etree.ElementTree as ET
from dataclasses import dataclass
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "DESENHO TIAGO - 1.svg"

SCREEN_NAME = "Planta_Navio_ISA_SVG_Tiago"
SCREEN_W = 1920
SCREEN_H = 1080
MARGIN_X = 72
MARGIN_Y = 56

BACKGROUND = "#E5E5E5"
PROCESS_LINE = "#545454"
LINE_WIDTH = 2
ARC_STEP_DEGREES = 7.5

SVG_NS = "http://www.w3.org/2000/svg"
XLINK_NS = "http://www.w3.org/1999/xlink"
NUMBER = r"[-+]?(?:\d*\.\d+|\d+\.?)(?:[eE][-+]?\d+)?"
TOKEN_RE = re.compile(rf"[A-Za-z]|{NUMBER}")
TRANSFORM_RE = re.compile(r"([A-Za-z]+)\s*\(([^)]*)\)")

Point = tuple[float, float]
Matrix = tuple[float, float, float, float, float, float]


@dataclass(frozen=True)
class SourcePath:
    name: str
    points: tuple[Point, ...]


def multiply(left: Matrix, right: Matrix) -> Matrix:
    a1, b1, c1, d1, e1, f1 = left
    a2, b2, c2, d2, e2, f2 = right
    return (
        a1 * a2 + c1 * b2,
        b1 * a2 + d1 * b2,
        a1 * c2 + c1 * d2,
        b1 * c2 + d1 * d2,
        a1 * e2 + c1 * f2 + e1,
        b1 * e2 + d1 * f2 + f1,
    )


def parse_transform(value: str) -> Matrix:
    matrix: Matrix = (1.0, 0.0, 0.0, 1.0, 0.0, 0.0)
    for name, arguments in TRANSFORM_RE.findall(value or ""):
        values = [float(item) for item in re.findall(NUMBER, arguments)]
        lowered = name.lower()
        if lowered == "matrix" and len(values) == 6:
            operation = tuple(values)  # type: ignore[assignment]
        elif lowered == "translate" and values:
            operation = (1.0, 0.0, 0.0, 1.0, values[0], values[1] if len(values) > 1 else 0.0)
        elif lowered == "scale" and values:
            operation = (values[0], 0.0, 0.0, values[1] if len(values) > 1 else values[0], 0.0, 0.0)
        elif lowered == "rotate" and values:
            angle = math.radians(values[0])
            rotation = (math.cos(angle), math.sin(angle), -math.sin(angle), math.cos(angle), 0.0, 0.0)
            if len(values) >= 3:
                cx, cy = values[1], values[2]
                operation = multiply(
                    multiply((1.0, 0.0, 0.0, 1.0, cx, cy), rotation),
                    (1.0, 0.0, 0.0, 1.0, -cx, -cy),
                )
            else:
                operation = rotation
        else:
            raise ValueError(f"Unsupported SVG transform: {name}({arguments})")
        matrix = multiply(matrix, operation)
    return matrix


def apply_matrix(point: Point, matrix: Matrix) -> Point:
    x, y = point
    a, b, c, d, e, f = matrix
    return a * x + c * y + e, b * x + d * y + f


def vector_angle(ux: float, uy: float, vx: float, vy: float) -> float:
    dot = ux * vx + uy * vy
    length = math.hypot(ux, uy) * math.hypot(vx, vy)
    if length == 0:
        return 0.0
    angle = math.acos(max(-1.0, min(1.0, dot / length)))
    return -angle if ux * vy - uy * vx < 0 else angle


def arc_points(
    start: Point,
    rx: float,
    ry: float,
    rotation_degrees: float,
    large_arc: int,
    sweep: int,
    end: Point,
) -> list[Point]:
    x1, y1 = start
    x2, y2 = end
    rx, ry = abs(rx), abs(ry)
    if rx == 0 or ry == 0 or (x1 == x2 and y1 == y2):
        return [end]

    phi = math.radians(rotation_degrees % 360.0)
    cos_phi, sin_phi = math.cos(phi), math.sin(phi)
    dx, dy = (x1 - x2) / 2.0, (y1 - y2) / 2.0
    x1p = cos_phi * dx + sin_phi * dy
    y1p = -sin_phi * dx + cos_phi * dy

    radius_scale = x1p * x1p / (rx * rx) + y1p * y1p / (ry * ry)
    if radius_scale > 1.0:
        factor = math.sqrt(radius_scale)
        rx *= factor
        ry *= factor

    numerator = max(
        0.0,
        rx * rx * ry * ry - rx * rx * y1p * y1p - ry * ry * x1p * x1p,
    )
    denominator = rx * rx * y1p * y1p + ry * ry * x1p * x1p
    coefficient = 0.0 if denominator == 0 else math.sqrt(numerator / denominator)
    if large_arc == sweep:
        coefficient = -coefficient

    cxp = coefficient * (rx * y1p / ry)
    cyp = coefficient * (-ry * x1p / rx)
    cx = cos_phi * cxp - sin_phi * cyp + (x1 + x2) / 2.0
    cy = sin_phi * cxp + cos_phi * cyp + (y1 + y2) / 2.0

    theta1 = vector_angle(1.0, 0.0, (x1p - cxp) / rx, (y1p - cyp) / ry)
    delta = vector_angle(
        (x1p - cxp) / rx,
        (y1p - cyp) / ry,
        (-x1p - cxp) / rx,
        (-y1p - cyp) / ry,
    )
    if not sweep and delta > 0:
        delta -= 2.0 * math.pi
    elif sweep and delta < 0:
        delta += 2.0 * math.pi

    segment_count = max(1, math.ceil(abs(math.degrees(delta)) / ARC_STEP_DEGREES))
    points: list[Point] = []
    for index in range(1, segment_count + 1):
        theta = theta1 + delta * index / segment_count
        cos_theta, sin_theta = math.cos(theta), math.sin(theta)
        points.append(
            (
                cx + cos_phi * rx * cos_theta - sin_phi * ry * sin_theta,
                cy + sin_phi * rx * cos_theta + cos_phi * ry * sin_theta,
            )
        )
    points[-1] = end
    return points


def parse_path_data(data: str) -> list[list[Point]]:
    tokens = TOKEN_RE.findall(data)
    index = 0
    command = ""
    current = (0.0, 0.0)
    start = current
    subpaths: list[list[Point]] = []
    active: list[Point] | None = None

    def number() -> float:
        nonlocal index
        if index >= len(tokens) or tokens[index].isalpha():
            raise ValueError(f"Expected number in SVG path: {data}")
        value = float(tokens[index])
        index += 1
        return value

    while index < len(tokens):
        if tokens[index].isalpha():
            command = tokens[index]
            index += 1
        if not command:
            raise ValueError(f"SVG path starts without command: {data}")

        relative = command.islower()
        kind = command.upper()
        if kind == "M":
            x, y = number(), number()
            if relative:
                x += current[0]
                y += current[1]
            current = (x, y)
            start = current
            active = [current]
            subpaths.append(active)
            command = "l" if relative else "L"
        elif kind == "L":
            x, y = number(), number()
            if relative:
                x += current[0]
                y += current[1]
            current = (x, y)
            assert active is not None
            active.append(current)
        elif kind == "H":
            x = number()
            if relative:
                x += current[0]
            current = (x, current[1])
            assert active is not None
            active.append(current)
        elif kind == "V":
            y = number()
            if relative:
                y += current[1]
            current = (current[0], y)
            assert active is not None
            active.append(current)
        elif kind == "A":
            rx, ry = number(), number()
            rotation = number()
            large_arc, sweep = int(number()), int(number())
            x, y = number(), number()
            if relative:
                x += current[0]
                y += current[1]
            endpoint = (x, y)
            assert active is not None
            active.extend(arc_points(current, rx, ry, rotation, large_arc, sweep, endpoint))
            current = endpoint
        elif kind == "Z":
            assert active is not None
            if active[-1] != start:
                active.append(start)
            current = start
            command = ""
        else:
            raise ValueError(f"Unsupported SVG path command {command!r} in: {data}")

    return subpaths


def collect_paths() -> list[SourcePath]:
    tree = ET.parse(SOURCE)
    root = tree.getroot()
    symbols = {
        item.get("id", ""): item
        for item in root.findall(f"./{{{SVG_NS}}}defs/{{{SVG_NS}}}symbol")
    }
    drawing = root.find(f"./{{{SVG_NS}}}g")
    if drawing is None:
        raise ValueError("SVG drawing group was not found")

    collected: list[SourcePath] = []

    def append_element(path_element: ET.Element, prefix: str, matrix: Matrix) -> None:
        identifier = path_element.get("id", "path")
        for subpath_index, points in enumerate(parse_path_data(path_element.get("d", "")), start=1):
            if len(points) < 2:
                continue
            suffix = f"_s{subpath_index}" if subpath_index > 1 else ""
            collected.append(
                SourcePath(
                    name=f"{prefix}_{identifier}{suffix}",
                    points=tuple(apply_matrix(point, matrix) for point in points),
                )
            )

    identity: Matrix = (1.0, 0.0, 0.0, 1.0, 0.0, 0.0)
    for child in drawing:
        if child.tag == f"{{{SVG_NS}}}path":
            append_element(child, "DTI", identity)
        elif child.tag == f"{{{SVG_NS}}}use":
            href = child.get(f"{{{XLINK_NS}}}href", "").lstrip("#")
            symbol = symbols.get(href)
            if symbol is None:
                raise ValueError(f"Referenced SVG symbol was not found: {href}")
            use_matrix = parse_transform(child.get("transform", ""))
            x = float(child.get("x", "0") or 0)
            y = float(child.get("y", "0") or 0)
            use_matrix = multiply(use_matrix, (1.0, 0.0, 0.0, 1.0, x, y))
            prefix = f"DTI_{child.get('id', 'use')}"
            for path_element in symbol.findall(f"./{{{SVG_NS}}}path"):
                append_element(path_element, prefix, use_matrix)

    return collected


def source_bounds(paths: list[SourcePath]) -> tuple[float, float, float, float]:
    xs = [point[0] for path in paths for point in path.points]
    ys = [point[1] for path in paths for point in path.points]
    return min(xs), min(ys), max(xs), max(ys)


def build_shapes(paths: list[SourcePath]) -> tuple[list[dict], dict]:
    min_x, min_y, max_x, max_y = source_bounds(paths)
    source_width = max_x - min_x
    source_height = max_y - min_y
    scale = min(
        (SCREEN_W - 2 * MARGIN_X) / source_width,
        (SCREEN_H - 2 * MARGIN_Y) / source_height,
    )
    offset_x = (SCREEN_W - source_width * scale) / 2.0 - min_x * scale
    offset_y = (SCREEN_H - source_height * scale) / 2.0 - min_y * scale

    shapes: list[dict] = []
    omitted = 0
    for path in paths:
        points: list[tuple[int, int]] = []
        for x, y in path.points:
            point = (round(offset_x + x * scale), round(offset_y + y * scale))
            if not points or point != points[-1]:
                points.append(point)
        if len(points) < 2:
            first = path.points[0]
            last = path.points[-1]
            dx = last[0] - first[0]
            dy = last[1] - first[1]
            if dx == 0 and dy == 0:
                omitted += 1
                continue
            x, y = points[0]
            if abs(dx) >= abs(dy):
                points.append((x + (1 if dx > 0 else -1), y))
            else:
                points.append((x, y + (1 if dy > 0 else -1)))
        shapes.append(
            {
                "type": "Polyline",
                "name": path.name,
                "points": [{"x": x, "y": y} for x, y in points],
                "lineColor": PROCESS_LINE,
                "lineWidth": LINE_WIDTH,
            }
        )

    metadata = {
        "sourceBounds": [min_x, min_y, max_x, max_y],
        "scale": scale,
        "offset": [offset_x, offset_y],
        "sourceAppearancePathCount": len(paths),
        "shapeCount": len(shapes),
        "omittedCollapsedPaths": omitted,
        "pointCount": sum(len(shape["points"]) for shape in shapes),
    }
    return shapes, metadata


def write_preview(path: Path, shapes: list[dict]) -> None:
    polylines = []
    for shape in shapes:
        points = " ".join(f"{point['x']},{point['y']}" for point in shape["points"])
        polylines.append(
            f'<polyline points="{html.escape(points)}" fill="none" '
            f'stroke="{PROCESS_LINE}" stroke-width="{LINE_WIDTH}" '
            'stroke-linecap="round" stroke-linejoin="round" />'
        )
    preview = (
        f'<svg xmlns="{SVG_NS}" width="{SCREEN_W}" height="{SCREEN_H}" '
        f'viewBox="0 0 {SCREEN_W} {SCREEN_H}">\n'
        f'<rect width="{SCREEN_W}" height="{SCREEN_H}" fill="{BACKGROUND}" />\n'
        + "\n".join(polylines)
        + "\n</svg>\n"
    )
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(preview, encoding="utf-8", newline="\r\n")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--preview", type=Path)
    arguments = parser.parse_args()

    source_paths = collect_paths()
    shapes, metadata = build_shapes(source_paths)
    if arguments.preview:
        write_preview(arguments.preview, shapes)

    print(
        json.dumps(
            {
                "screenName": SCREEN_NAME,
                "screenWidth": SCREEN_W,
                "screenHeight": SCREEN_H,
                "screenBackColor": BACKGROUND,
                "sourceReference": SOURCE.name,
                "style": "ISA-101 neutral native HmiPolyline vector reconstruction",
                **metadata,
                "shapes": shapes,
            },
            ensure_ascii=False,
            separators=(",", ":"),
        )
    )


if __name__ == "__main__":
    main()
