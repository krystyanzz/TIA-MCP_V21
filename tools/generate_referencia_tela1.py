#!/usr/bin/env python3
"""Classify Referencia_tela1.svg into the simplest native WinCC shapes.

The SVG XML is the geometry source of truth.  This module keeps source geometry as
floating-point SVG units during classification.  Integer pixel quantization is a
separate, explicit step because the public WinCC Unified V21 geometry properties
are Int32/UInt32.
"""

from __future__ import annotations

import argparse
import html
import json
import math
import re
import xml.etree.ElementTree as ET
from collections import Counter
from dataclasses import dataclass
from pathlib import Path
from typing import Iterable


ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "Referencia_tela1.svg"
SVG_NS = "http://www.w3.org/2000/svg"
SCREEN_BACKGROUND = "#FFFFFF"
BORDER_COLOR = "#000000"
NONE = "none"
CURVE_TOLERANCE = 0.05
GEOMETRY_TOLERANCE = 1e-4

NUMBER = r"[-+]?(?:\d*\.\d+|\d+\.?)(?:[eE][-+]?\d+)?"
TOKEN_RE = re.compile(rf"[AaCcHhLlMmQqSsTtVvZz]|{NUMBER}")

Point = tuple[float, float]


@dataclass(frozen=True)
class LineSegment:
    start: Point
    end: Point


@dataclass(frozen=True)
class CubicSegment:
    start: Point
    control1: Point
    control2: Point
    end: Point


Segment = LineSegment | CubicSegment


@dataclass
class Subpath:
    start: Point
    segments: list[Segment]
    explicitly_closed: bool = False


@dataclass
class SourceGraphic:
    index: int
    xml_type: str
    identifier: str
    style: dict[str, str]
    geometry: object


@dataclass
class NativeShape:
    type: str
    name: str
    source_xml_type: str
    source_id: str
    geometry: dict[str, object]
    fill_color: str | None
    line_color: str | None
    source_stroke_width: float
    reason: str


def close(a: float, b: float, tolerance: float = GEOMETRY_TOLERANCE) -> bool:
    return abs(a - b) <= tolerance


def points_close(a: Point, b: Point, tolerance: float = GEOMETRY_TOLERANCE) -> bool:
    return close(a[0], b[0], tolerance) and close(a[1], b[1], tolerance)


def parse_style(element: ET.Element, inherited: dict[str, str]) -> dict[str, str]:
    result = dict(inherited)
    raw = element.get("style", "")
    for item in raw.split(";"):
        if ":" in item:
            key, value = item.split(":", 1)
            result[key.strip().lower()] = value.strip().lower()
    for key in ("fill", "stroke", "stroke-width", "fill-rule", "display", "visibility"):
        if element.get(key) is not None:
            result[key] = element.get(key, "").strip().lower()
    return result


def parse_points(value: str) -> list[Point]:
    values = [float(item) for item in re.findall(NUMBER, value or "")]
    if len(values) % 2:
        raise ValueError(f"Odd coordinate count in points={value!r}")
    return list(zip(values[::2], values[1::2]))


def parse_path_data(data: str) -> list[Subpath]:
    tokens = TOKEN_RE.findall(data)
    index = 0
    command = ""
    current: Point = (0.0, 0.0)
    active: Subpath | None = None
    subpaths: list[Subpath] = []
    last_cubic_control: Point | None = None
    last_quadratic_control: Point | None = None

    def has_number() -> bool:
        return index < len(tokens) and not tokens[index].isalpha()

    def number() -> float:
        nonlocal index
        if not has_number():
            raise ValueError(f"Expected path number near token {index}: {data[:180]}")
        value = float(tokens[index])
        index += 1
        return value

    def absolute(x: float, y: float, relative: bool) -> Point:
        return (x + current[0], y + current[1]) if relative else (x, y)

    def require_active() -> Subpath:
        if active is None:
            raise ValueError(f"Path command appears before M: {data[:180]}")
        return active

    while index < len(tokens):
        if tokens[index].isalpha():
            command = tokens[index]
            index += 1
        if not command:
            raise ValueError(f"SVG path starts without a command: {data[:180]}")

        relative = command.islower()
        kind = command.upper()
        if kind == "M":
            x, y = number(), number()
            current = absolute(x, y, relative)
            active = Subpath(current, [])
            subpaths.append(active)
            command = "l" if relative else "L"
            last_cubic_control = None
            last_quadratic_control = None
        elif kind == "L":
            path = require_active()
            while has_number():
                end = absolute(number(), number(), relative)
                path.segments.append(LineSegment(current, end))
                current = end
            last_cubic_control = None
            last_quadratic_control = None
        elif kind == "H":
            path = require_active()
            while has_number():
                x = number() + (current[0] if relative else 0.0)
                end = (x, current[1])
                path.segments.append(LineSegment(current, end))
                current = end
            last_cubic_control = None
            last_quadratic_control = None
        elif kind == "V":
            path = require_active()
            while has_number():
                y = number() + (current[1] if relative else 0.0)
                end = (current[0], y)
                path.segments.append(LineSegment(current, end))
                current = end
            last_cubic_control = None
            last_quadratic_control = None
        elif kind == "C":
            path = require_active()
            while has_number():
                c1 = absolute(number(), number(), relative)
                c2 = absolute(number(), number(), relative)
                end = absolute(number(), number(), relative)
                path.segments.append(CubicSegment(current, c1, c2, end))
                current = end
                last_cubic_control = c2
                last_quadratic_control = None
        elif kind == "S":
            path = require_active()
            while has_number():
                if last_cubic_control is None:
                    c1 = current
                else:
                    c1 = (2 * current[0] - last_cubic_control[0], 2 * current[1] - last_cubic_control[1])
                c2 = absolute(number(), number(), relative)
                end = absolute(number(), number(), relative)
                path.segments.append(CubicSegment(current, c1, c2, end))
                current = end
                last_cubic_control = c2
                last_quadratic_control = None
        elif kind in {"Q", "T"}:
            path = require_active()
            while has_number():
                if kind == "Q":
                    control = absolute(number(), number(), relative)
                    end = absolute(number(), number(), relative)
                else:
                    control = (
                        current
                        if last_quadratic_control is None
                        else (
                            2 * current[0] - last_quadratic_control[0],
                            2 * current[1] - last_quadratic_control[1],
                        )
                    )
                    end = absolute(number(), number(), relative)
                c1 = (
                    current[0] + 2.0 * (control[0] - current[0]) / 3.0,
                    current[1] + 2.0 * (control[1] - current[1]) / 3.0,
                )
                c2 = (
                    end[0] + 2.0 * (control[0] - end[0]) / 3.0,
                    end[1] + 2.0 * (control[1] - end[1]) / 3.0,
                )
                path.segments.append(CubicSegment(current, c1, c2, end))
                current = end
                last_quadratic_control = control
                last_cubic_control = None
        elif kind == "A":
            raise ValueError("Arc path commands are not present in Referencia_tela1.svg and are not supported here")
        elif kind == "Z":
            path = require_active()
            if not points_close(current, path.start):
                path.segments.append(LineSegment(current, path.start))
            current = path.start
            path.explicitly_closed = True
            command = ""
            last_cubic_control = None
            last_quadratic_control = None
        else:
            raise ValueError(f"Unsupported SVG path command: {command}")

    return [item for item in subpaths if item.segments]


def midpoint(a: Point, b: Point) -> Point:
    return ((a[0] + b[0]) / 2.0, (a[1] + b[1]) / 2.0)


def point_line_distance(point: Point, start: Point, end: Point) -> float:
    dx, dy = end[0] - start[0], end[1] - start[1]
    if close(dx, 0.0) and close(dy, 0.0):
        return math.hypot(point[0] - start[0], point[1] - start[1])
    return abs(dy * point[0] - dx * point[1] + end[0] * start[1] - end[1] * start[0]) / math.hypot(dx, dy)


def flatten_cubic(segment: CubicSegment, tolerance: float = CURVE_TOLERANCE) -> list[Point]:
    result: list[Point] = []

    def recurse(p0: Point, p1: Point, p2: Point, p3: Point, depth: int) -> None:
        flatness = max(point_line_distance(p1, p0, p3), point_line_distance(p2, p0, p3))
        if flatness <= tolerance or depth >= 18:
            result.append(p3)
            return
        p01, p12, p23 = midpoint(p0, p1), midpoint(p1, p2), midpoint(p2, p3)
        p012, p123 = midpoint(p01, p12), midpoint(p12, p23)
        center = midpoint(p012, p123)
        recurse(p0, p01, p012, center, depth + 1)
        recurse(center, p123, p23, p3, depth + 1)

    recurse(segment.start, segment.control1, segment.control2, segment.end, 0)
    return result


def flattened_points(subpath: Subpath, close_for_fill: bool) -> list[Point]:
    points = [subpath.start]
    for segment in subpath.segments:
        if isinstance(segment, LineSegment):
            points.append(segment.end)
        else:
            points.extend(flatten_cubic(segment))
    deduplicated: list[Point] = []
    for point in points:
        if not deduplicated or not points_close(point, deduplicated[-1]):
            deduplicated.append(point)
    if close_for_fill and len(deduplicated) >= 2 and not points_close(deduplicated[0], deduplicated[-1]):
        deduplicated.append(deduplicated[0])
    return deduplicated


def polygon_vertices(points: Iterable[Point]) -> list[Point]:
    result: list[Point] = []
    for point in points:
        if not result or not points_close(result[-1], point):
            result.append(point)
    if len(result) > 1 and points_close(result[0], result[-1]):
        result.pop()
    return result


def signed_area(points: list[Point]) -> float:
    return 0.5 * sum(
        x1 * y2 - x2 * y1
        for (x1, y1), (x2, y2) in zip(points, points[1:] + points[:1])
    )


def point_in_polygon(point: Point, polygon: list[Point]) -> bool:
    x, y = point
    inside = False
    for (x1, y1), (x2, y2) in zip(polygon, polygon[1:] + polygon[:1]):
        if (y1 > y) != (y2 > y):
            crossing = x1 + (y - y1) * (x2 - x1) / (y2 - y1)
            if crossing > x:
                inside = not inside
    return inside


def interior_point(polygon: list[Point]) -> Point:
    min_x = min(point[0] for point in polygon)
    max_x = max(point[0] for point in polygon)
    min_y = min(point[1] for point in polygon)
    max_y = max(point[1] for point in polygon)
    candidates = [
        (sum(point[0] for point in polygon) / len(polygon), sum(point[1] for point in polygon) / len(polygon)),
        ((min_x + max_x) / 2.0, (min_y + max_y) / 2.0),
    ]
    for first, second in zip(polygon, polygon[1:] + polygon[:1]):
        candidates.append(((first[0] + second[0]) / 2.0, (first[1] + second[1]) / 2.0))
    for divisions in (8, 20, 50):
        for row in range(divisions):
            y = min_y + (row + 0.5) * (max_y - min_y) / divisions
            for column in range(divisions):
                x = min_x + (column + 0.5) * (max_x - min_x) / divisions
                candidates.append((x, y))
    for candidate in candidates:
        if point_in_polygon(candidate, polygon):
            return candidate
    return polygon[0]


def boundary_samples(polygon: list[Point]) -> tuple[Point, Point]:
    """Return points immediately inside/outside a simple contour boundary."""
    area = signed_area(polygon)
    edges = sorted(
        zip(polygon, polygon[1:] + polygon[:1]),
        key=lambda pair: math.hypot(pair[1][0] - pair[0][0], pair[1][1] - pair[0][1]),
        reverse=True,
    )
    min_x = min(point[0] for point in polygon)
    max_x = max(point[0] for point in polygon)
    min_y = min(point[1] for point in polygon)
    max_y = max(point[1] for point in polygon)
    epsilon = max(1e-6, min(0.01, max(max_x - min_x, max_y - min_y) * 1e-3))
    for first, second in edges:
        dx, dy = second[0] - first[0], second[1] - first[1]
        length = math.hypot(dx, dy)
        if length <= GEOMETRY_TOLERANCE:
            continue
        midpoint_value = midpoint(first, second)
        left_normal = (-dy / length, dx / length)
        inward = left_normal if area > 0 else (-left_normal[0], -left_normal[1])
        inside = (midpoint_value[0] + inward[0] * epsilon, midpoint_value[1] + inward[1] * epsilon)
        outside = (midpoint_value[0] - inward[0] * epsilon, midpoint_value[1] - inward[1] * epsilon)
        if point_in_polygon(inside, polygon) and not point_in_polygon(outside, polygon):
            return inside, outside
    inside = interior_point(polygon)
    return inside, polygon[0]


def rectangle_geometry(subpath: Subpath) -> dict[str, float] | None:
    if not all(isinstance(item, LineSegment) for item in subpath.segments):
        return None
    vertices = polygon_vertices(flattened_points(subpath, True))
    if len(vertices) != 4:
        return None
    xs = sorted({point[0] for point in vertices})
    ys = sorted({point[1] for point in vertices})
    if len(xs) != 2 or len(ys) != 2:
        return None
    corners = {(xs[0], ys[0]), (xs[0], ys[1]), (xs[1], ys[0]), (xs[1], ys[1])}
    if set(vertices) != corners:
        return None
    return {"left": xs[0], "top": ys[0], "width": xs[1] - xs[0], "height": ys[1] - ys[0]}


def ellipse_geometry(subpath: Subpath) -> dict[str, float] | None:
    if len(subpath.segments) != 4 or not all(isinstance(item, CubicSegment) for item in subpath.segments):
        return None
    segments = [item for item in subpath.segments if isinstance(item, CubicSegment)]
    if not points_close(segments[-1].end, subpath.start):
        return None
    endpoints = [subpath.start] + [segment.end for segment in segments[:-1]]
    min_x = min(point[0] for point in endpoints)
    max_x = max(point[0] for point in endpoints)
    min_y = min(point[1] for point in endpoints)
    max_y = max(point[1] for point in endpoints)
    center_x, center_y = (min_x + max_x) / 2.0, (min_y + max_y) / 2.0
    radius_x, radius_y = (max_x - min_x) / 2.0, (max_y - min_y) / 2.0
    if radius_x <= 0 or radius_y <= 0:
        return None
    cardinals = [(max_x, center_y), (center_x, max_y), (min_x, center_y), (center_x, min_y)]
    if not all(any(points_close(endpoint, cardinal) for cardinal in cardinals) for endpoint in endpoints):
        return None
    if len({min(range(4), key=lambda index: math.hypot(endpoint[0] - cardinals[index][0], endpoint[1] - cardinals[index][1])) for endpoint in endpoints}) != 4:
        return None
    for segment in segments:
        start, end = segment.start, segment.end
        start_vertical = close(start[0], center_x)
        end_vertical = close(end[0], center_x)
        tangent1_ok = close(segment.control1[0], start[0]) if not start_vertical else close(segment.control1[1], start[1])
        tangent2_ok = close(segment.control2[0], end[0]) if not end_vertical else close(segment.control2[1], end[1])
        if not tangent1_ok or not tangent2_ok:
            return None
    return {"centerX": center_x, "centerY": center_y, "radiusX": radius_x, "radiusY": radius_y}


def collect_graphics(source: Path = SOURCE) -> tuple[list[SourceGraphic], dict[str, float]]:
    root = ET.parse(source).getroot()
    viewbox = [float(item) for item in re.findall(NUMBER, root.get("viewBox", ""))]
    if len(viewbox) != 4:
        raise ValueError("The SVG must define a four-number viewBox")
    graphics: list[SourceGraphic] = []
    graphic_index = 0

    def visit(element: ET.Element, inherited: dict[str, str], parent_id: str) -> None:
        nonlocal graphic_index
        local_name = element.tag.rsplit("}", 1)[-1]
        if local_name in {"defs", "metadata", "clipPath", "style"}:
            return
        style = parse_style(element, inherited)
        if style.get("display") == "none" or style.get("visibility") == "hidden":
            return
        identifier = element.get("id") or parent_id or f"element_{graphic_index + 1}"
        geometry: object | None = None
        if local_name == "path":
            geometry = parse_path_data(element.get("d", ""))
        elif local_name == "rect":
            geometry = {
                "left": float(element.get("x", "0")),
                "top": float(element.get("y", "0")),
                "width": float(element.get("width", "0")),
                "height": float(element.get("height", "0")),
            }
        elif local_name == "circle":
            geometry = {
                "centerX": float(element.get("cx", "0")),
                "centerY": float(element.get("cy", "0")),
                "radius": float(element.get("r", "0")),
            }
        elif local_name == "ellipse":
            geometry = {
                "centerX": float(element.get("cx", "0")),
                "centerY": float(element.get("cy", "0")),
                "radiusX": float(element.get("rx", "0")),
                "radiusY": float(element.get("ry", "0")),
            }
        elif local_name == "line":
            geometry = {
                "x1": float(element.get("x1", "0")),
                "y1": float(element.get("y1", "0")),
                "x2": float(element.get("x2", "0")),
                "y2": float(element.get("y2", "0")),
            }
        elif local_name in {"polygon", "polyline"}:
            geometry = parse_points(element.get("points", ""))
        if geometry is not None:
            graphic_index += 1
            graphics.append(SourceGraphic(graphic_index, local_name, identifier, style, geometry))
        child_parent = element.get("id") or parent_id
        for child in element:
            visit(child, style, child_parent)

    visit(root, {}, "")
    return graphics, {"minX": viewbox[0], "minY": viewbox[1], "width": viewbox[2], "height": viewbox[3]}


def style_colors(style: dict[str, str]) -> tuple[str | None, str | None, float]:
    fill = style.get("fill", "#000000")
    stroke = style.get("stroke", NONE)
    fill_color = None if fill in {NONE, "transparent"} else fill.upper()
    line_color = None if stroke in {NONE, "transparent"} else stroke.upper()
    stroke_width = float(style.get("stroke-width", "1") or 1)
    return fill_color, line_color, stroke_width


def make_final_fill_resolver(graphics: list[SourceGraphic]):
    """Build a source-order SVG fill evaluator, excluding strokes."""
    layers: list[tuple[str, str, object]] = []
    for graphic in graphics:
        fill_color, _, _ = style_colors(graphic.style)
        if not fill_color:
            continue
        if graphic.xml_type == "path":
            polygons = [
                polygon_vertices(flattened_points(subpath, True))
                for subpath in graphic.geometry  # type: ignore[union-attr]
            ]
            areas = [signed_area(polygon) if len(polygon) >= 3 else 0.0 for polygon in polygons]
            layers.append((fill_color, graphic.style.get("fill-rule", "nonzero"), (polygons, areas)))
        else:
            layers.append((fill_color, graphic.xml_type, graphic.geometry))

    def resolve(point: Point) -> str:
        result = "#FFFFFF"
        for color, kind, geometry in layers:
            filled = False
            if kind in {"nonzero", "evenodd"}:
                polygons, areas = geometry  # type: ignore[misc]
                containing = [index for index, polygon in enumerate(polygons) if len(polygon) >= 3 and point_in_polygon(point, polygon)]
                filled = len(containing) % 2 == 1 if kind == "evenodd" else sum(1 if areas[index] > 0 else -1 for index in containing if not close(areas[index], 0.0)) != 0
            elif kind == "rect":
                filled = (
                    float(geometry["left"]) <= point[0] <= float(geometry["left"]) + float(geometry["width"])
                    and float(geometry["top"]) <= point[1] <= float(geometry["top"]) + float(geometry["height"])
                )
            elif kind in {"circle", "ellipse"}:
                rx = float(geometry.get("radius", geometry.get("radiusX", 0.0)))
                ry = float(geometry.get("radius", geometry.get("radiusY", 0.0)))
                if rx > 0 and ry > 0:
                    filled = ((point[0] - float(geometry["centerX"])) / rx) ** 2 + ((point[1] - float(geometry["centerY"])) / ry) ** 2 <= 1.0
            elif kind == "polygon":
                filled = point_in_polygon(point, geometry)  # type: ignore[arg-type]
            if filled:
                result = color
        return result

    return resolve


def native_region(shape: NativeShape) -> list[Point] | None:
    geometry = shape.geometry
    if shape.type == "Rectangle":
        left, top = float(geometry["left"]), float(geometry["top"])
        right, bottom = left + float(geometry["width"]), top + float(geometry["height"])
        return [(left, top), (right, top), (right, bottom), (left, bottom)]
    if shape.type in {"Circle", "Ellipse"}:
        cx, cy = float(geometry["centerX"]), float(geometry["centerY"])
        rx = float(geometry.get("radius", geometry.get("radiusX", 0.0)))
        ry = float(geometry.get("radius", geometry.get("radiusY", 0.0)))
        return [(cx + rx * math.cos(index * math.tau / 96), cy + ry * math.sin(index * math.tau / 96)) for index in range(96)]
    if shape.type == "Polygon":
        return list(geometry["points"])  # type: ignore[arg-type]
    return None


def classify_graphics(graphics: list[SourceGraphic]) -> tuple[list[NativeShape], dict[str, object]]:
    shapes: list[NativeShape] = []
    final_fill_color = make_final_fill_resolver(graphics)
    hole_restore_counts: Counter[str] = Counter()
    skipped_degenerate = 0

    def append_shape(shape: NativeShape) -> None:
        shapes.append(shape)

    for graphic in graphics:
        fill_color, line_color, stroke_width = style_colors(graphic.style)
        base_name = f"REF_{graphic.index:04d}"
        if graphic.xml_type == "rect":
            append_shape(NativeShape("Rectangle", base_name, "rect", graphic.identifier, graphic.geometry, fill_color, BORDER_COLOR, stroke_width, "XML <rect>"))
            continue
        if graphic.xml_type == "circle":
            append_shape(NativeShape("Circle", base_name, "circle", graphic.identifier, graphic.geometry, fill_color, BORDER_COLOR, stroke_width, "XML <circle>"))
            continue
        if graphic.xml_type == "ellipse":
            append_shape(NativeShape("Ellipse", base_name, "ellipse", graphic.identifier, graphic.geometry, fill_color, BORDER_COLOR, stroke_width, "XML <ellipse>"))
            continue
        if graphic.xml_type == "line":
            append_shape(NativeShape("Line", base_name, "line", graphic.identifier, graphic.geometry, None, BORDER_COLOR, stroke_width, "XML <line>"))
            continue
        if graphic.xml_type in {"polygon", "polyline"}:
            shape_type = "Polygon" if graphic.xml_type == "polygon" else "Polyline"
            effective_fill = fill_color if shape_type == "Polygon" else None
            append_shape(NativeShape(shape_type, base_name, graphic.xml_type, graphic.identifier, {"points": graphic.geometry}, effective_fill, BORDER_COLOR, stroke_width, f"XML <{graphic.xml_type}>"))
            continue

        subpaths: list[Subpath] = graphic.geometry  # type: ignore[assignment]
        fill_polygons = [polygon_vertices(flattened_points(item, True)) for item in subpaths]
        roles: list[tuple[bool, str | None]] = []
        if fill_color:
            areas = [signed_area(polygon) if len(polygon) >= 3 else 0.0 for polygon in fill_polygons]
            samples = [boundary_samples(polygon) if len(polygon) >= 3 else (item.start, item.start) for polygon, item in zip(fill_polygons, subpaths)]
            fill_rule = graphic.style.get("fill-rule", "nonzero")

            def is_filled(point: Point) -> bool:
                containing = [index for index, polygon in enumerate(fill_polygons) if len(polygon) >= 3 and point_in_polygon(point, polygon)]
                if fill_rule == "evenodd":
                    return len(containing) % 2 == 1
                winding = sum(1 if areas[index] > 0 else -1 for index in containing if not close(areas[index], 0.0))
                return winding != 0

            for inside_sample, outside_sample in samples:
                inside_filled = is_filled(inside_sample)
                outside_filled = is_filled(outside_sample)
                if not outside_filled and inside_filled:
                    roles.append((True, fill_color))
                elif outside_filled and not inside_filled:
                    # A native Polygon has no holes.  Paint the hole with the
                    # final SVG fill visible at that source coordinate.  This
                    # preserves the composed appearance without raster input.
                    restore = final_fill_color(inside_sample)
                    roles.append((True, restore))
                    hole_restore_counts[restore] += 1
                else:
                    # The contour does not change the compound path's non-zero
                    # fill state.  It is still a closed source contour and is
                    # retained; repainting it with the element fill is neutral.
                    roles.append((True, fill_color))
        else:
            roles = [(False, None) for _ in subpaths]

        for subpath_index, subpath in enumerate(subpaths, start=1):
            name = f"{base_name}_S{subpath_index:03d}" if len(subpaths) > 1 else base_name
            create_fill, subpath_fill = roles[subpath_index - 1]
            has_stroke = line_color is not None
            geometrically_closed = subpath.explicitly_closed or points_close(subpath.segments[-1].end, subpath.start)
            effective_closed = geometrically_closed or fill_color is not None
            effective_line = BORDER_COLOR
            rectangle = rectangle_geometry(subpath) if effective_closed else None
            ellipse = ellipse_geometry(subpath) if effective_closed or has_stroke else None
            if rectangle:
                append_shape(NativeShape("Rectangle", name, "path", graphic.identifier, rectangle, subpath_fill, effective_line, stroke_width, "simple axis-aligned rectangle path"))
                continue
            if ellipse:
                shape_type = "Circle" if close(float(ellipse["radiusX"]), float(ellipse["radiusY"])) else "Ellipse"
                geometry = ({"centerX": ellipse["centerX"], "centerY": ellipse["centerY"], "radius": ellipse["radiusX"]} if shape_type == "Circle" else ellipse)
                append_shape(NativeShape(shape_type, name, "path", graphic.identifier, geometry, subpath_fill, effective_line, stroke_width, "four-cubic axis-aligned ellipse path"))
                continue
            points = flattened_points(subpath, effective_closed)
            vertices = polygon_vertices(points) if effective_closed else points
            if len(vertices) < 2:
                skipped_degenerate += 1
                continue
            if fill_color is None and all(isinstance(item, LineSegment) for item in subpath.segments) and len(vertices) == 2:
                geometry = {"x1": vertices[0][0], "y1": vertices[0][1], "x2": vertices[1][0], "y2": vertices[1][1]}
                append_shape(NativeShape("Line", name, "path", graphic.identifier, geometry, None, effective_line, stroke_width, "single straight open path"))
            elif effective_closed:
                append_shape(NativeShape("Polygon", name, "path", graphic.identifier, {"points": vertices}, subpath_fill, effective_line, stroke_width, "irregular closed path; cubic segments adaptively subdivided without point simplification"))
            else:
                append_shape(NativeShape("Polyline", name, "path", graphic.identifier, {"points": vertices}, None, effective_line, stroke_width, "open multi-segment path; cubic segments adaptively subdivided without point simplification"))

    metadata: dict[str, object] = {
        "sourceGraphicCount": len(graphics),
        "nativeShapeCount": len(shapes),
        "nativeTypeCounts": dict(Counter(shape.type for shape in shapes)),
        "sourceXmlTypeCounts": dict(Counter(shape.source_xml_type for shape in shapes)),
        "pathClassificationReasons": dict(Counter(shape.reason for shape in shapes if shape.source_xml_type == "path")),
        "holeRestoreCounts": dict(hole_restore_counts),
        "skippedDegenerateSubpaths": skipped_degenerate,
        "sourcePointCount": sum(len(shape.geometry.get("points", [])) for shape in shapes),
        "lineAndBorderColorCounts": dict(Counter(shape.line_color for shape in shapes)),
        "surfaceShapesWithoutFillCount": sum(
            1
            for shape in shapes
            if shape.type in {"Rectangle", "Circle", "Ellipse", "Polygon"}
            and shape.fill_color is None
        ),
    }
    return shapes, metadata


def svg_number(value: float) -> str:
    return f"{value:.6f}".rstrip("0").rstrip(".")


def write_preview(path: Path, shapes: list[NativeShape], viewbox: dict[str, float]) -> None:
    elements: list[str] = []
    for shape in shapes:
        geometry = shape.geometry
        fill = shape.fill_color or NONE
        stroke = shape.line_color or NONE
        width = max(0.72, shape.source_stroke_width)
        common = f'fill="{fill}" stroke="{stroke}" stroke-width="{svg_number(width)}"'
        if shape.type == "Rectangle":
            elements.append(f'<rect x="{svg_number(float(geometry["left"]))}" y="{svg_number(float(geometry["top"]))}" width="{svg_number(float(geometry["width"]))}" height="{svg_number(float(geometry["height"]))}" {common}/>')
        elif shape.type == "Circle":
            elements.append(f'<circle cx="{svg_number(float(geometry["centerX"]))}" cy="{svg_number(float(geometry["centerY"]))}" r="{svg_number(float(geometry["radius"]))}" {common}/>')
        elif shape.type == "Ellipse":
            elements.append(f'<ellipse cx="{svg_number(float(geometry["centerX"]))}" cy="{svg_number(float(geometry["centerY"]))}" rx="{svg_number(float(geometry["radiusX"]))}" ry="{svg_number(float(geometry["radiusY"]))}" {common}/>')
        elif shape.type == "Line":
            elements.append(f'<line x1="{svg_number(float(geometry["x1"]))}" y1="{svg_number(float(geometry["y1"]))}" x2="{svg_number(float(geometry["x2"]))}" y2="{svg_number(float(geometry["y2"]))}" {common}/>')
        else:
            points = " ".join(f'{svg_number(point[0])},{svg_number(point[1])}' for point in geometry["points"])  # type: ignore[index]
            tag = "polygon" if shape.type == "Polygon" else "polyline"
            elements.append(f'<{tag} points="{html.escape(points)}" {common}/>')
    preview = (
        f'<svg xmlns="{SVG_NS}" viewBox="{svg_number(viewbox["minX"])} {svg_number(viewbox["minY"])} {svg_number(viewbox["width"])} {svg_number(viewbox["height"])}">\n'
        + "\n".join(elements)
        + "\n</svg>\n"
    )
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(preview, encoding="utf-8", newline="\r\n")


def serializable_shape(shape: NativeShape) -> dict[str, object]:
    return {
        "type": shape.type,
        "name": shape.name,
        "sourceXmlType": shape.source_xml_type,
        "sourceId": shape.source_id,
        "geometry": shape.geometry,
        "fillColor": shape.fill_color,
        "lineColor": shape.line_color,
        "sourceStrokeWidth": shape.source_stroke_width,
        "classificationReason": shape.reason,
    }


def quantize_wincc_shapes(
    shapes: list[NativeShape],
    viewbox: dict[str, float],
    screen_width: int,
    screen_height: int,
) -> tuple[list[dict[str, object]], dict[str, object]]:
    """Uniformly fit source geometry and quantize it for the V21 integer API."""
    scale = min(screen_width / viewbox["width"], screen_height / viewbox["height"])
    offset_x = (screen_width - viewbox["width"] * scale) / 2.0 - viewbox["minX"] * scale
    offset_y = (screen_height - viewbox["height"] * scale) / 2.0 - viewbox["minY"] * scale
    errors: list[float] = []
    promoted_sizes = 0

    def qx(value: float) -> int:
        exact = offset_x + value * scale
        rounded = math.floor(exact + 0.5)
        errors.append(abs(exact - rounded))
        return rounded

    def qy(value: float) -> int:
        exact = offset_y + value * scale
        rounded = math.floor(exact + 0.5)
        errors.append(abs(exact - rounded))
        return rounded

    def qsize(value: float) -> int:
        nonlocal promoted_sizes
        exact = value * scale
        rounded = math.floor(exact + 0.5)
        errors.append(abs(exact - rounded))
        if rounded < 1:
            promoted_sizes += 1
            return 1
        return rounded

    result: list[dict[str, object]] = []
    for source_shape in shapes:
        source_geometry = source_shape.geometry
        target: dict[str, object] = {"type": source_shape.type, "name": source_shape.name}
        if source_shape.type == "Rectangle":
            left = qx(float(source_geometry["left"]))
            top = qy(float(source_geometry["top"]))
            right = qx(float(source_geometry["left"]) + float(source_geometry["width"]))
            bottom = qy(float(source_geometry["top"]) + float(source_geometry["height"]))
            target.update(left=left, top=top, width=max(1, right - left), height=max(1, bottom - top))
        elif source_shape.type == "Circle":
            target.update(
                centerX=qx(float(source_geometry["centerX"])),
                centerY=qy(float(source_geometry["centerY"])),
                radius=qsize(float(source_geometry["radius"])),
            )
        elif source_shape.type == "Ellipse":
            target.update(
                centerX=qx(float(source_geometry["centerX"])),
                centerY=qy(float(source_geometry["centerY"])),
                radiusX=qsize(float(source_geometry["radiusX"])),
                radiusY=qsize(float(source_geometry["radiusY"])),
            )
        elif source_shape.type == "Line":
            target.update(
                x1=qx(float(source_geometry["x1"])),
                y1=qy(float(source_geometry["y1"])),
                x2=qx(float(source_geometry["x2"])),
                y2=qy(float(source_geometry["y2"])),
            )
        else:
            target["points"] = [
                {"x": qx(float(point[0])), "y": qy(float(point[1]))}
                for point in source_geometry["points"]  # type: ignore[index]
            ]

        line_width = max(1, min(255, math.floor(source_shape.source_stroke_width * scale + 0.5)))
        if source_shape.type in {"Line", "Polyline"}:
            target["lineColor"] = source_shape.line_color or BORDER_COLOR
            target["lineWidth"] = line_width
        else:
            if source_shape.fill_color is None:
                target["backFillPattern"] = "Transparent"
            else:
                target["backColor"] = source_shape.fill_color
                target["backFillPattern"] = "Solid"
            target["borderColor"] = source_shape.line_color or BORDER_COLOR
            target["borderWidth"] = line_width
        result.append(target)

    return result, {
        "coordinateMapping": "uniform contain fit followed by required WinCC V21 integer quantization",
        "scale": scale,
        "offset": [offset_x, offset_y],
        "maximumPixelQuantizationError": max(errors, default=0.0),
        "meanPixelQuantizationError": sum(errors) / len(errors) if errors else 0.0,
        "minimumOnePixelSizePromotions": promoted_sizes,
        "screenWidth": screen_width,
        "screenHeight": screen_height,
    }


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--source", type=Path, default=SOURCE)
    parser.add_argument("--preview", type=Path)
    parser.add_argument("--model-json", type=Path)
    parser.add_argument("--wincc-json", type=Path)
    parser.add_argument("--screen-width", type=int)
    parser.add_argument("--screen-height", type=int)
    arguments = parser.parse_args()
    graphics, viewbox = collect_graphics(arguments.source)
    shapes, metadata = classify_graphics(graphics)
    report = {
        "source": str(arguments.source.resolve()),
        "viewBox": viewbox,
        "curveToleranceSvgUnits": CURVE_TOLERANCE,
        "fillAbsencePolicy": "Transparent",
        "lineAndBorderOverride": BORDER_COLOR,
        **metadata,
    }
    if arguments.preview:
        write_preview(arguments.preview, shapes, viewbox)
        report["preview"] = str(arguments.preview.resolve())
    if arguments.model_json:
        arguments.model_json.parent.mkdir(parents=True, exist_ok=True)
        arguments.model_json.write_text(
            json.dumps({**report, "shapes": [serializable_shape(shape) for shape in shapes]}, ensure_ascii=False, indent=2) + "\n",
            encoding="utf-8",
            newline="\r\n",
        )
        report["modelJson"] = str(arguments.model_json.resolve())
    if arguments.wincc_json:
        if not arguments.screen_width or not arguments.screen_height:
            parser.error("--wincc-json requires positive --screen-width and --screen-height")
        wincc_shapes, mapping = quantize_wincc_shapes(
            shapes, viewbox, arguments.screen_width, arguments.screen_height
        )
        arguments.wincc_json.parent.mkdir(parents=True, exist_ok=True)
        arguments.wincc_json.write_text(
            json.dumps(
                {
                    "source": str(arguments.source.resolve()),
                    "screenWidth": arguments.screen_width,
                    "screenHeight": arguments.screen_height,
                    "screenBackColor": SCREEN_BACKGROUND,
                    "mapping": mapping,
                    "shapes": wincc_shapes,
                },
                ensure_ascii=False,
                indent=2,
            )
            + "\n",
            encoding="utf-8",
            newline="\r\n",
        )
        report["winccJson"] = str(arguments.wincc_json.resolve())
        report["winccMapping"] = mapping
    print(json.dumps(report, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
