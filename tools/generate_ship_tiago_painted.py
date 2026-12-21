#!/usr/bin/env python3
"""Build a native colored WinCC screen from the Tiago vector and painted reference."""

from __future__ import annotations

import argparse
import base64
import html
import json
import re
import struct
import sys
import xml.etree.ElementTree as ET
import zlib
from array import array
from collections import Counter
from pathlib import Path

import generate_ship_tiago_svg as vector


ROOT = Path(__file__).resolve().parents[1]
PAINTED_SOURCE = ROOT / "DESENHO TIAGO PINTADO - 1.svg"

SCREEN_NAME = "Planta_Navio_ISA_SVG_Pintado"
SCREEN_W = 1920
SCREEN_H = 1080
BACKGROUND = "#D0D2D3"
PROCESS_LINE = "#454A52"
LINE_WIDTH = 2

# Exact flat colors found in the embedded painted reference. They are already
# low-saturation blue-grays, so they remain close to the source without using
# alarm colors or highly saturated decorative colors.
PAINT_COLORS = {
    (175, 183, 199, 255): "#AFB7C7",
    (133, 146, 171, 255): "#8592AB",
    (173, 182, 199, 255): "#ADB6C7",
    (167, 176, 193, 255): "#A7B0C1",
}
SOURCE_BACKGROUND = (225, 228, 235, 255)

# The black raster bounds correspond to the exact source-vector bounds that the
# validated unpainted generator maps to these screen coordinates.
RASTER_LINE_BOUNDS = (229, 252, 883, 836)
SCREEN_LINE_BOUNDS = (418, 56, 1502, 1024)
SIMPLIFY_EPSILON = 1.35
MIN_POLYGON_AREA = 12.0


def rgba_code(rgba: tuple[int, int, int, int]) -> int:
    r, g, b, a = rgba
    return r | (g << 8) | (b << 16) | (a << 24)


def embedded_png() -> bytes:
    root = ET.parse(PAINTED_SOURCE).getroot()
    image = next(
        item for item in root.iter() if item.tag.rsplit("}", 1)[-1] == "image"
    )
    href = next(
        value
        for key, value in image.attrib.items()
        if key.rsplit("}", 1)[-1] == "href"
    )
    match = re.fullmatch(r"data:image/png;base64,(.*)", href, re.DOTALL)
    if match is None:
        raise ValueError("The painted SVG does not contain the expected PNG data URI")
    return base64.b64decode(match.group(1))


def decode_rgba_png(data: bytes) -> tuple[int, int, array]:
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError("Embedded image is not a PNG")

    position = 8
    compressed = bytearray()
    width = height = bit_depth = color_type = interlace = None
    while position < len(data):
        length = struct.unpack(">I", data[position : position + 4])[0]
        kind = data[position + 4 : position + 8]
        payload = data[position + 8 : position + 8 + length]
        position += 12 + length
        if kind == b"IHDR":
            width, height, bit_depth, color_type, _, _, interlace = struct.unpack(
                ">IIBBBBB", payload
            )
        elif kind == b"IDAT":
            compressed.extend(payload)
        elif kind == b"IEND":
            break

    if (
        width is None
        or height is None
        or bit_depth != 8
        or color_type != 6
        or interlace != 0
    ):
        raise ValueError("Only non-interlaced 8-bit RGBA PNG data is supported")

    raw = zlib.decompress(bytes(compressed))
    bytes_per_pixel = 4
    stride = width * bytes_per_pixel
    previous = bytearray(stride)
    pixels = array("I")
    offset = 0

    for _ in range(height):
        filter_type = raw[offset]
        offset += 1
        scanline = raw[offset : offset + stride]
        offset += stride
        reconstructed = bytearray(stride)
        for index, value in enumerate(scanline):
            left = reconstructed[index - bytes_per_pixel] if index >= bytes_per_pixel else 0
            above = previous[index]
            upper_left = previous[index - bytes_per_pixel] if index >= bytes_per_pixel else 0
            if filter_type == 0:
                output = value
            elif filter_type == 1:
                output = (value + left) & 255
            elif filter_type == 2:
                output = (value + above) & 255
            elif filter_type == 3:
                output = (value + (left + above) // 2) & 255
            elif filter_type == 4:
                estimate = left + above - upper_left
                distance_left = abs(estimate - left)
                distance_above = abs(estimate - above)
                distance_corner = abs(estimate - upper_left)
                predictor = (
                    left
                    if distance_left <= distance_above and distance_left <= distance_corner
                    else above
                    if distance_above <= distance_corner
                    else upper_left
                )
                output = (value + predictor) & 255
            else:
                raise ValueError(f"Unsupported PNG filter type: {filter_type}")
            reconstructed[index] = output
        row = array("I")
        row.frombytes(reconstructed)
        if sys.byteorder != "little":
            row.byteswap()
        pixels.extend(row)
        previous = reconstructed

    return width, height, pixels


def color_statistics(
    pixels: array, width: int, height: int
) -> tuple[Counter[int], dict[int, tuple[int, int, int, int]]]:
    counts: Counter[int] = Counter()
    mutable_bounds: dict[int, list[int]] = {}
    for index, color in enumerate(pixels):
        x = index % width
        y = index // width
        counts[color] += 1
        if color not in mutable_bounds:
            mutable_bounds[color] = [x, y, x, y]
        else:
            bounds = mutable_bounds[color]
            bounds[0] = min(bounds[0], x)
            bounds[1] = min(bounds[1], y)
            bounds[2] = max(bounds[2], x)
            bounds[3] = max(bounds[3], y)
    return counts, {color: tuple(bounds) for color, bounds in mutable_bounds.items()}


def direction(start: int, end: int, vertex_width: int) -> int:
    difference = end - start
    if difference == 1:
        return 0  # east
    if difference == vertex_width:
        return 1  # south
    if difference == -1:
        return 2  # west
    if difference == -vertex_width:
        return 3  # north
    raise ValueError("Boundary edge is not axis aligned")


def trace_color_boundaries(
    pixels: array,
    width: int,
    height: int,
    color: int,
    bounds: tuple[int, int, int, int],
) -> list[list[tuple[float, float]]]:
    vertex_width = width + 1
    adjacency: dict[int, list[int]] = {}

    def add(start_x: int, start_y: int, end_x: int, end_y: int) -> None:
        start = start_y * vertex_width + start_x
        end = end_y * vertex_width + end_x
        adjacency.setdefault(start, []).append(end)

    min_x, min_y, max_x, max_y = bounds
    for y in range(min_y, max_y + 1):
        row_start = y * width
        for x in range(min_x, max_x + 1):
            index = row_start + x
            if pixels[index] != color:
                continue
            if y == 0 or pixels[index - width] != color:
                add(x, y, x + 1, y)
            if x == width - 1 or pixels[index + 1] != color:
                add(x + 1, y, x + 1, y + 1)
            if y == height - 1 or pixels[index + width] != color:
                add(x + 1, y + 1, x, y + 1)
            if x == 0 or pixels[index - 1] != color:
                add(x, y + 1, x, y)

    unused = {(start, end) for start, ends in adjacency.items() for end in ends}
    loops: list[list[tuple[float, float]]] = []
    turn_priority = {1: 0, 0: 1, 3: 2, 2: 3}

    while unused:
        start, current = next(iter(unused))
        unused.remove((start, current))
        previous = start
        vertices = [start]
        guard = 0
        while current != start:
            vertices.append(current)
            candidates = [
                endpoint
                for endpoint in adjacency.get(current, [])
                if (current, endpoint) in unused
            ]
            if not candidates:
                raise ValueError("An open contour was found in the painted color mask")
            incoming = direction(previous, current, vertex_width)
            endpoint = min(
                candidates,
                key=lambda item: turn_priority[
                    (direction(current, item, vertex_width) - incoming) % 4
                ],
            )
            unused.remove((current, endpoint))
            previous, current = current, endpoint
            guard += 1
            if guard > 2_000_000:
                raise ValueError("Contour tracing did not converge")
        loops.append(
            [
                (float(vertex % vertex_width), float(vertex // vertex_width))
                for vertex in vertices
            ]
        )
    return loops


def signed_area(points: list[tuple[float, float]]) -> float:
    return 0.5 * sum(
        x1 * y2 - x2 * y1
        for (x1, y1), (x2, y2) in zip(points, points[1:] + points[:1])
    )


def remove_collinear(points: list[tuple[float, float]]) -> list[tuple[float, float]]:
    result: list[tuple[float, float]] = []
    for point in points:
        result.append(point)
        while len(result) >= 3:
            a, b, c = result[-3:]
            if (b[0] - a[0]) * (c[1] - b[1]) == (b[1] - a[1]) * (c[0] - b[0]):
                result.pop(-2)
            else:
                break
    changed = True
    while changed and len(result) >= 3:
        changed = False
        for index in range(len(result)):
            a = result[index - 1]
            b = result[index]
            c = result[(index + 1) % len(result)]
            if (b[0] - a[0]) * (c[1] - b[1]) == (b[1] - a[1]) * (c[0] - b[0]):
                result.pop(index)
                changed = True
                break
    return result


def point_line_distance(
    point: tuple[float, float],
    start: tuple[float, float],
    end: tuple[float, float],
) -> float:
    dx = end[0] - start[0]
    dy = end[1] - start[1]
    if dx == 0 and dy == 0:
        return ((point[0] - start[0]) ** 2 + (point[1] - start[1]) ** 2) ** 0.5
    numerator = abs(dy * point[0] - dx * point[1] + end[0] * start[1] - end[1] * start[0])
    return numerator / (dx * dx + dy * dy) ** 0.5


def rdp(points: list[tuple[float, float]], epsilon: float) -> list[tuple[float, float]]:
    if len(points) <= 2:
        return points
    maximum = 0.0
    split = 0
    for index in range(1, len(points) - 1):
        distance = point_line_distance(points[index], points[0], points[-1])
        if distance > maximum:
            maximum = distance
            split = index
    if maximum <= epsilon:
        return [points[0], points[-1]]
    left = rdp(points[: split + 1], epsilon)
    right = rdp(points[split:], epsilon)
    return left[:-1] + right


def simplify_closed(
    points: list[tuple[float, float]], epsilon: float
) -> list[tuple[float, float]]:
    points = remove_collinear(points)
    if len(points) <= 4:
        return points
    extremes = {
        min(range(len(points)), key=lambda index: points[index][0]),
        max(range(len(points)), key=lambda index: points[index][0]),
        min(range(len(points)), key=lambda index: points[index][1]),
        max(range(len(points)), key=lambda index: points[index][1]),
    }
    first, second = max(
        (
            (a, b)
            for a in extremes
            for b in extremes
            if a != b
        ),
        key=lambda pair: (
            (points[pair[0]][0] - points[pair[1]][0]) ** 2
            + (points[pair[0]][1] - points[pair[1]][1]) ** 2
        ),
    )
    if first > second:
        first, second = second, first
    chain_a = points[first : second + 1]
    chain_b = points[second:] + points[: first + 1]
    simplified = rdp(chain_a, epsilon)[:-1] + rdp(chain_b, epsilon)[:-1]
    return remove_collinear(simplified)


def raster_to_screen(point: tuple[float, float]) -> tuple[int, int]:
    raster_left, raster_top, raster_right, raster_bottom = RASTER_LINE_BOUNDS
    screen_left, screen_top, screen_right, screen_bottom = SCREEN_LINE_BOUNDS
    scale_x = (screen_right - screen_left) / (raster_right - raster_left)
    scale_y = (screen_bottom - screen_top) / (raster_bottom - raster_top)
    x, y = point
    return (
        round(screen_left + ((x - 0.5) - raster_left) * scale_x),
        round(screen_top + ((y - 0.5) - raster_top) * scale_y),
    )


def painted_fill_shapes() -> tuple[list[dict], dict]:
    width, height, pixels = decode_rgba_png(embedded_png())
    counts, bounds = color_statistics(pixels, width, height)
    source_background_code = rgba_code(SOURCE_BACKGROUND)
    requested = [(rgba_code(color), output) for color, output in PAINT_COLORS.items()]
    requested.append((source_background_code, BACKGROUND))

    polygons: list[tuple[float, str, list[tuple[int, int]], int]] = []
    raw_loop_count = 0
    for color_code, output_color in requested:
        loops = trace_color_boundaries(pixels, width, height, color_code, bounds[color_code])
        raw_loop_count += len(loops)
        for loop in loops:
            area = signed_area(loop)
            if area <= MIN_POLYGON_AREA:
                continue
            if color_code == source_background_code:
                xs = [point[0] for point in loop]
                ys = [point[1] for point in loop]
                if min(xs) <= 0 and min(ys) <= 0 and max(xs) >= width and max(ys) >= height:
                    continue
            simplified = simplify_closed(loop, SIMPLIFY_EPSILON)
            screen_points: list[tuple[int, int]] = []
            for point in simplified:
                converted = raster_to_screen(point)
                if not screen_points or converted != screen_points[-1]:
                    screen_points.append(converted)
            screen_points = remove_collinear(screen_points)
            if len(screen_points) < 3:
                continue
            polygons.append((area, output_color, screen_points, color_code))

    # Large regions go first; progressively smaller nested regions restore the
    # exact flat-color topology, including background-colored openings.
    polygons.sort(key=lambda item: item[0], reverse=True)
    shapes: list[dict] = []
    color_shape_counts: Counter[str] = Counter()
    for index, (_, color, points, _) in enumerate(polygons, start=1):
        color_shape_counts[color] += 1
        shapes.append(
            {
                "type": "Polygon",
                "name": f"DTP_FILL_{index:04d}",
                "points": [{"x": x, "y": y} for x, y in points],
                "backColor": color,
                "borderColor": color,
                "borderWidth": 1,
            }
        )

    metadata = {
        "paintedRasterSize": [width, height],
        "paintedRasterUniqueColorCount": len(counts),
        "paintedRasterColorCounts": {
            f"#{code & 255:02X}{(code >> 8) & 255:02X}{(code >> 16) & 255:02X}": count
            for code, count in counts.most_common()
        },
        "rawColorBoundaryLoopCount": raw_loop_count,
        "fillShapeCount": len(shapes),
        "fillPointCount": sum(len(shape["points"]) for shape in shapes),
        "fillShapeCountsByColor": dict(color_shape_counts),
    }
    return shapes, metadata


def build_screen() -> tuple[list[dict], dict]:
    fill_shapes, fill_metadata = painted_fill_shapes()
    paths = vector.collect_paths()
    line_shapes, vector_metadata = vector.build_shapes(paths)
    for index, shape in enumerate(line_shapes, start=1):
        shape["name"] = f"DTP_LINE_{index:04d}"
        shape["lineColor"] = PROCESS_LINE
        shape["lineWidth"] = LINE_WIDTH
    shapes = fill_shapes + line_shapes
    metadata = {
        **fill_metadata,
        "lineShapeCount": len(line_shapes),
        "linePointCount": sum(len(shape["points"]) for shape in line_shapes),
        "totalShapeCount": len(shapes),
        "totalPointCount": sum(len(shape["points"]) for shape in shapes),
        "sourceBounds": vector_metadata["sourceBounds"],
        "scale": vector_metadata["scale"],
        "offset": vector_metadata["offset"],
    }
    return shapes, metadata


def write_preview(path: Path, shapes: list[dict]) -> None:
    elements = [f'<rect width="{SCREEN_W}" height="{SCREEN_H}" fill="{BACKGROUND}" />']
    for shape in shapes:
        points = " ".join(f"{point['x']},{point['y']}" for point in shape["points"])
        if shape["type"] == "Polygon":
            elements.append(
                f'<polygon points="{html.escape(points)}" fill="{shape["backColor"]}" '
                f'stroke="{shape["borderColor"]}" stroke-width="1" />'
            )
        else:
            elements.append(
                f'<polyline points="{html.escape(points)}" fill="none" '
                f'stroke="{PROCESS_LINE}" stroke-width="{LINE_WIDTH}" '
                'stroke-linecap="round" stroke-linejoin="round" />'
            )
    preview = (
        f'<svg xmlns="{vector.SVG_NS}" width="{SCREEN_W}" height="{SCREEN_H}" '
        f'viewBox="0 0 {SCREEN_W} {SCREEN_H}">\n'
        + "\n".join(elements)
        + "\n</svg>\n"
    )
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(preview, encoding="utf-8", newline="\r\n")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--preview", type=Path)
    arguments = parser.parse_args()
    shapes, metadata = build_screen()
    if arguments.preview:
        write_preview(arguments.preview, shapes)
    print(
        json.dumps(
            {
                "screenName": SCREEN_NAME,
                "screenWidth": SCREEN_W,
                "screenHeight": SCREEN_H,
                "screenBackColor": BACKGROUND,
                "vectorSourceReference": vector.SOURCE.name,
                "paintedColorReference": PAINTED_SOURCE.name,
                "style": "ISA-101 muted native colored reconstruction",
                **metadata,
                "shapes": shapes,
            },
            ensure_ascii=False,
            separators=(",", ":"),
        )
    )


if __name__ == "__main__":
    main()
