#!/usr/bin/env python3
"""Generate a faithful, resource-safe ISA 2D ship trace for WinCC Unified."""

from __future__ import annotations

import json
import math
import re
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "planta_navio_linhas_editaveis.html"

SCREEN_W = 1920
SCREEN_H = 1080
SCALE = 1.65
OFFSET_X = 365
OFFSET_Y = 10

BG = "#E5E5E5"
PROCESS = "#6E6E6E"

# The source was produced by pixel tracing and contains thousands of one-pixel
# spokes around junctions. They are redundant at the target scale and caused
# TIA V21 to exhaust its screen-item resources. Keep every path with at least
# two source pixels of length and simplify only sub-pixel staircase noise.
MIN_PATH_LENGTH = 2.0
SIMPLIFY_TOLERANCE = 1.0

Point = tuple[float, float]


def transform(point: Point) -> tuple[int, int]:
    x, y = point
    return round(OFFSET_X + x * SCALE), round(OFFSET_Y + y * SCALE)


def path_length(points: list[Point]) -> float:
    return sum(math.dist(first, second) for first, second in zip(points, points[1:]))


def perpendicular_distance(point: Point, start: Point, end: Point) -> float:
    dx = end[0] - start[0]
    dy = end[1] - start[1]
    if dx == 0 and dy == 0:
        return math.dist(point, start)
    return abs(
        dy * point[0]
        - dx * point[1]
        + end[0] * start[1]
        - end[1] * start[0]
    ) / math.hypot(dx, dy)


def simplify(points: list[Point], tolerance: float) -> list[Point]:
    """Ramer-Douglas-Peucker simplification for one traced source path."""
    if len(points) <= 2:
        return points

    distances = [
        perpendicular_distance(point, points[0], points[-1])
        for point in points[1:-1]
    ]
    if not distances:
        return [points[0], points[-1]]

    maximum = max(distances)
    split_index = distances.index(maximum) + 1
    if maximum <= tolerance:
        return [points[0], points[-1]]

    first_half = simplify(points[: split_index + 1], tolerance)
    second_half = simplify(points[split_index:], tolerance)
    return first_half[:-1] + second_half


def read_source_paths() -> list[list[Point]]:
    html = SOURCE.read_text(encoding="utf-8")
    paths: list[list[Point]] = []
    for encoded in re.findall(r'<polyline[^>]*points="([^"]+)"', html):
        points = [
            tuple(float(value) for value in token.split(","))
            for token in encoded.split()
        ]
        if len(points) >= 2 and path_length(points) >= MIN_PATH_LENGTH:
            paths.append(simplify(points, SIMPLIFY_TOLERANCE))
    return paths


def build_shapes(paths: list[list[Point]]) -> list[dict]:
    shapes: list[dict] = []
    seen: set[tuple[tuple[int, int], tuple[int, int]]] = set()

    for points in paths:
        for first, second in zip(points, points[1:]):
            start = transform(first)
            end = transform(second)
            if start == end:
                continue

            canonical = tuple(sorted((start, end)))
            if canonical in seen:
                continue
            seen.add(canonical)

            shapes.append(
                {
                    "type": "Line",
                    "name": f"ISA_TRACE_{len(shapes) + 1:04d}",
                    "x1": start[0],
                    "y1": start[1],
                    "x2": end[0],
                    "y2": end[1],
                    "lineColor": PROCESS,
                    "lineWidth": 2,
                }
            )

    return shapes


def main() -> None:
    paths = read_source_paths()
    shapes = build_shapes(paths)
    print(
        json.dumps(
            {
                "screenName": "Planta_Navio_ISA_2D",
                "screenWidth": SCREEN_W,
                "screenHeight": SCREEN_H,
                "screenBackColor": BG,
                "sourceReference": SOURCE.name,
                "style": "ISA-101 flat 2D native HmiLine trace",
                "sourcePathCount": len(paths),
                "shapeCount": len(shapes),
                "shapes": shapes,
            },
            ensure_ascii=False,
            separators=(",", ":"),
        )
    )


if __name__ == "__main__":
    main()
