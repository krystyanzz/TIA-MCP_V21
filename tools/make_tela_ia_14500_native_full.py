#!/usr/bin/env python3
"""Build a validated native-shape plan for TELA_IA_14500.

The source SVG remains the geometry source of truth.  Graphic type_445 uses
GraphicStretchMode=Fill, so its viewBox is mapped by one global non-uniform affine
transform to the explicitly requested 1510 x 1004 target rectangle.  Classification
is evaluated after that transform: source circles consequently become ellipses.
"""

from __future__ import annotations

import argparse
from collections import Counter
import hashlib
import html
import json
import math
from pathlib import Path
from typing import Iterable

from generate_referencia_tela1 import (
    SOURCE,
    NativeShape,
    classify_graphics,
    collect_graphics,
    style_colors,
)


ROOT = Path(__file__).resolve().parents[1]
DEFAULT_OUTPUT = ROOT / "tmp" / "tela_ia_14500_native_full"
PROJECT = Path(r"C:\Users\AUT-005273\Desktop\SAU_V20_V21_Ana_1\SAU_V20_V21_Ana.ap21")
HMI_DEVICE = "PC-System_1"
SCREEN_NAME = "TELA_IA_14500"
SCREEN_WIDTH = 1920
SCREEN_HEIGHT = 1080
SCREEN_BACKGROUND = "#FFFFFF"
OBJECT_FILL = "#E1E4EB"
VOID_FILL = "#FFFFFF"
LINE_COLOR = "#000000"
TARGET_LEFT = 246
TARGET_TOP = 76
TARGET_WIDTH = 1510
TARGET_HEIGHT = 1004
MAX_VALIDATED_POLYGON_POINTS = 200
DEFAULT_BATCH_SIZE = 100

Point = tuple[float, float]
IntPoint = tuple[int, int]


def write_json(path: Path, value: object, *, pretty: bool = False) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    payload = (
        json.dumps(value, ensure_ascii=False, indent=2)
        if pretty
        else json.dumps(value, ensure_ascii=False, separators=(",", ":"))
    )
    path.write_text(payload + "\n", encoding="utf-8", newline="\r\n")


def half_up(value: float) -> int:
    return math.floor(value + 0.5)


def point_area(points: list[IntPoint]) -> int:
    return sum(
        first[0] * second[1] - second[0] * first[1]
        for first, second in zip(points, points[1:] + points[:1])
    )


def orientation(first: IntPoint, second: IntPoint, third: IntPoint) -> int:
    value = (
        (second[0] - first[0]) * (third[1] - first[1])
        - (second[1] - first[1]) * (third[0] - first[0])
    )
    return 0 if value == 0 else (1 if value > 0 else -1)


def on_segment(first: IntPoint, point: IntPoint, second: IntPoint) -> bool:
    return (
        min(first[0], second[0]) <= point[0] <= max(first[0], second[0])
        and min(first[1], second[1]) <= point[1] <= max(first[1], second[1])
    )


def segments_intersect(
    first: IntPoint,
    second: IntPoint,
    third: IntPoint,
    fourth: IntPoint,
) -> bool:
    values = (
        orientation(first, second, third),
        orientation(first, second, fourth),
        orientation(third, fourth, first),
        orientation(third, fourth, second),
    )
    if values[0] != values[1] and values[2] != values[3]:
        return True
    return any(
        [
            values[0] == 0 and on_segment(first, third, second),
            values[1] == 0 and on_segment(first, fourth, second),
            values[2] == 0 and on_segment(third, first, fourth),
            values[3] == 0 and on_segment(third, second, fourth),
        ]
    )


def polygon_has_self_intersection(points: list[IntPoint]) -> bool:
    count = len(points)
    for first_index in range(count):
        first_edge = (points[first_index], points[(first_index + 1) % count])
        for second_index in range(first_index + 1, count):
            if second_index in {
                first_index,
                (first_index + 1) % count,
                (first_index - 1) % count,
            }:
                continue
            if first_index == 0 and second_index == count - 1:
                continue
            second_edge = (points[second_index], points[(second_index + 1) % count])
            if segments_intersect(*first_edge, *second_edge):
                return True
    return False


def remove_adjacent_duplicates(points: Iterable[IntPoint], closed: bool) -> list[IntPoint]:
    result: list[IntPoint] = []
    for point in points:
        if not result or result[-1] != point:
            result.append(point)
    if closed and len(result) > 1 and result[0] == result[-1]:
        result.pop()
    return result


def canonical_polygon(points: list[IntPoint]) -> tuple[IntPoint, ...]:
    sequences: list[tuple[IntPoint, ...]] = []
    for candidate in (points, list(reversed(points))):
        for index in range(len(candidate)):
            sequences.append(tuple(candidate[index:] + candidate[:index]))
    return min(sequences)


class Mapper:
    def __init__(self, viewbox: dict[str, float]) -> None:
        self.viewbox = viewbox
        self.scale_x = TARGET_WIDTH / viewbox["width"]
        self.scale_y = TARGET_HEIGHT / viewbox["height"]
        self.offset_x = TARGET_LEFT - viewbox["minX"] * self.scale_x
        self.offset_y = TARGET_TOP - viewbox["minY"] * self.scale_y

    def exact(self, point: Point) -> Point:
        return (
            self.offset_x + point[0] * self.scale_x,
            self.offset_y + point[1] * self.scale_y,
        )

    def point(self, point: Point) -> IntPoint:
        exact = self.exact(point)
        return half_up(exact[0]), half_up(exact[1])

    def radius_x(self, value: float) -> int:
        return max(1, half_up(value * self.scale_x))

    def radius_y(self, value: float) -> int:
        return max(1, half_up(value * self.scale_y))

    def description(self) -> dict[str, object]:
        return {
            "referenceScreen": "TELA_1234",
            "referenceObject": "Graphic view_1",
            "referenceGraphic": "Graphic type_445 V 0.0.1",
            "referenceGraphicStretchMode": "Fill",
            "referenceObjectObservedByOpenness": {
                "left": 231,
                "top": 38,
                "width": 1510,
                "height": 1004,
            },
            "authoritativeRequestedTargetRectangle": {
                "left": TARGET_LEFT,
                "top": TARGET_TOP,
                "width": TARGET_WIDTH,
                "height": TARGET_HEIGHT,
            },
            "mapping": "one global affine Fill transform, then WinCC integer quantization",
            "matrix": [self.scale_x, 0.0, 0.0, self.scale_y, self.offset_x, self.offset_y],
            "scaleX": self.scale_x,
            "scaleY": self.scale_y,
            "offsetX": self.offset_x,
            "offsetY": self.offset_y,
            "sourceViewBox": self.viewbox,
        }


def source_index(shape: NativeShape) -> int:
    return int(shape.name[4:8])


def target_box(api_shape: dict[str, object]) -> dict[str, int]:
    shape_type = str(api_shape["type"])
    if shape_type == "Rectangle":
        return {
            "x": int(api_shape["left"]),
            "y": int(api_shape["top"]),
            "width": int(api_shape["width"]),
            "height": int(api_shape["height"]),
        }
    if shape_type == "Circle":
        radius = int(api_shape["radius"])
        return {
            "x": int(api_shape["centerX"]) - radius,
            "y": int(api_shape["centerY"]) - radius,
            "width": radius * 2,
            "height": radius * 2,
        }
    if shape_type == "Ellipse":
        radius_x = int(api_shape["radiusX"])
        radius_y = int(api_shape["radiusY"])
        return {
            "x": int(api_shape["centerX"]) - radius_x,
            "y": int(api_shape["centerY"]) - radius_y,
            "width": radius_x * 2,
            "height": radius_y * 2,
        }
    if shape_type == "Polygon":
        points = api_shape["points"]
        xs = [int(point["x"]) for point in points]  # type: ignore[index]
        ys = [int(point["y"]) for point in points]  # type: ignore[index]
        return {
            "x": min(xs),
            "y": min(ys),
            "width": max(xs) - min(xs),
            "height": max(ys) - min(ys),
        }
    x_values = [int(api_shape["x1"]), int(api_shape["x2"])]
    y_values = [int(api_shape["y1"]), int(api_shape["y2"])]
    return {
        "x": min(x_values),
        "y": min(y_values),
        "width": max(1, max(x_values) - min(x_values)),
        "height": max(1, max(y_values) - min(y_values)),
    }


def shape_signature(api_shape: dict[str, object]) -> tuple[object, ...]:
    shape_type = str(api_shape["type"])
    if shape_type == "Rectangle":
        geometry: object = (
            int(api_shape["left"]),
            int(api_shape["top"]),
            int(api_shape["width"]),
            int(api_shape["height"]),
        )
    elif shape_type == "Circle":
        geometry = (
            int(api_shape["centerX"]),
            int(api_shape["centerY"]),
            int(api_shape["radius"]),
        )
    elif shape_type == "Ellipse":
        geometry = (
            int(api_shape["centerX"]),
            int(api_shape["centerY"]),
            int(api_shape["radiusX"]),
            int(api_shape["radiusY"]),
        )
    elif shape_type == "Polygon":
        geometry = canonical_polygon(
            [(int(point["x"]), int(point["y"])) for point in api_shape["points"]]  # type: ignore[index]
        )
    else:
        endpoints = sorted(
            [
                (int(api_shape["x1"]), int(api_shape["y1"])),
                (int(api_shape["x2"]), int(api_shape["y2"])),
            ]
        )
        geometry = tuple(endpoints)
    style = (
        api_shape.get("backColor"),
        api_shape.get("backFillPattern"),
        api_shape.get("borderColor"),
        api_shape.get("borderWidth"),
        api_shape.get("lineColor"),
        api_shape.get("lineWidth"),
    )
    return shape_type, geometry, style


def line_api(mapper: Mapper, first: Point, second: Point) -> tuple[dict[str, object], bool]:
    mapped_first = mapper.point(first)
    mapped_second = mapper.point(second)
    promoted = False
    if mapped_first == mapped_second:
        exact_first = mapper.exact(first)
        exact_second = mapper.exact(second)
        dx = exact_second[0] - exact_first[0]
        dy = exact_second[1] - exact_first[1]
        if abs(dx) >= abs(dy):
            mapped_second = (mapped_first[0] + (1 if dx >= 0 else -1), mapped_first[1])
        else:
            mapped_second = (mapped_first[0], mapped_first[1] + (1 if dy >= 0 else -1))
        promoted = True
    return (
        {
            "type": "Line",
            "x1": mapped_first[0],
            "y1": mapped_first[1],
            "x2": mapped_second[0],
            "y2": mapped_second[1],
            "lineColor": LINE_COLOR,
            "lineWidth": 1,
        },
        promoted,
    )


def surface_style(api_shape: dict[str, object], is_void: bool) -> None:
    api_shape["backColor"] = VOID_FILL if is_void else OBJECT_FILL
    api_shape["backFillPattern"] = "Solid"
    api_shape["borderColor"] = LINE_COLOR
    api_shape["borderWidth"] = 1


def make_record(
    api_shape: dict[str, object],
    source_shape: NativeShape,
    z_order: int,
    *,
    regularity: str,
    fill_allowed: bool,
    is_void: bool,
    polygon_validated: bool | None,
    polygon_rejected_reason: str | None,
    line_role: str | None = None,
    region_index: int | None = None,
    segment_index: int | None = None,
    one_pixel_promotion: bool = False,
) -> dict[str, object]:
    source_geometry = source_shape.geometry
    return {
        "internalId": f"SRC_{source_index(source_shape):04d}_{z_order:04d}",
        "sourceElementType": source_shape.source_xml_type,
        "sourceElementId": source_shape.source_id,
        "sourceClassification": source_shape.reason,
        "sourcePlannedType": source_shape.type,
        "plannedWinCCType": api_shape["type"],
        "apiShape": api_shape,
        "boundingBox": target_box(api_shape),
        "sourceGeometry": source_geometry,
        "points": api_shape.get("points", []),
        "center": {
            "x": api_shape.get("centerX"),
            "y": api_shape.get("centerY"),
        },
        "radius": api_shape.get("radius"),
        "radiusX": api_shape.get("radiusX"),
        "radiusY": api_shape.get("radiusY"),
        "fill": api_shape.get("backColor"),
        "fillPattern": api_shape.get("backFillPattern"),
        "outline": api_shape.get("borderColor", api_shape.get("lineColor")),
        "lineWidth": api_shape.get("borderWidth", api_shape.get("lineWidth")),
        "zOrder": z_order,
        "regularity": regularity,
        "fillAllowed": fill_allowed,
        "isVoidRestoration": is_void,
        "polygonValidated": polygon_validated,
        "polygonRejectedReason": polygon_rejected_reason,
        "lineRole": line_role,
        "irregularRegionIndex": region_index,
        "segmentIndex": segment_index,
        "onePixelQuantizationPromotion": one_pixel_promotion,
    }


def build_records(
    source_shapes: list[NativeShape],
    source_fill_by_id: dict[str, str | None],
    mapper: Mapper,
) -> tuple[list[dict[str, object]], dict[str, object]]:
    records: list[dict[str, object]] = []
    rejected_regions = 0
    polygon_rejection_counts: Counter[str] = Counter()
    promotions = 0

    for z_order, source_shape in enumerate(source_shapes, start=1):
        geometry = source_shape.geometry
        source_fill = source_fill_by_id.get(source_shape.source_id)
        is_void = (
            source_shape.fill_color is not None
            and source_fill is not None
            and source_shape.fill_color.upper() != source_fill.upper()
        )

        if source_shape.type == "Rectangle":
            first = mapper.point((float(geometry["left"]), float(geometry["top"])))
            second = mapper.point(
                (
                    float(geometry["left"]) + float(geometry["width"]),
                    float(geometry["top"]) + float(geometry["height"]),
                )
            )
            api_shape = {
                "type": "Rectangle",
                "left": min(first[0], second[0]),
                "top": min(first[1], second[1]),
                "width": max(1, abs(second[0] - first[0])),
                "height": max(1, abs(second[1] - first[1])),
            }
            surface_style(api_shape, is_void)
            records.append(
                make_record(
                    api_shape,
                    source_shape,
                    z_order,
                    regularity="regular-rectangle",
                    fill_allowed=True,
                    is_void=is_void,
                    polygon_validated=None,
                    polygon_rejected_reason=None,
                )
            )
            continue

        if source_shape.type in {"Circle", "Ellipse"}:
            center = mapper.point(
                (float(geometry["centerX"]), float(geometry["centerY"]))
            )
            source_radius_x = float(geometry.get("radius", geometry.get("radiusX", 0)))
            source_radius_y = float(geometry.get("radius", geometry.get("radiusY", 0)))
            radius_x = mapper.radius_x(source_radius_x)
            radius_y = mapper.radius_y(source_radius_y)
            if radius_x == radius_y:
                api_shape = {
                    "type": "Circle",
                    "centerX": center[0],
                    "centerY": center[1],
                    "radius": radius_x,
                }
                regularity = "regular-circle-after-fill-transform"
            else:
                api_shape = {
                    "type": "Ellipse",
                    "centerX": center[0],
                    "centerY": center[1],
                    "radiusX": radius_x,
                    "radiusY": radius_y,
                }
                regularity = (
                    "regular-ellipse-from-source-circle-after-reference-fill-transform"
                    if source_shape.type == "Circle"
                    else "regular-ellipse"
                )
            surface_style(api_shape, is_void)
            records.append(
                make_record(
                    api_shape,
                    source_shape,
                    z_order,
                    regularity=regularity,
                    fill_allowed=True,
                    is_void=is_void,
                    polygon_validated=None,
                    polygon_rejected_reason=None,
                )
            )
            continue

        if source_shape.type == "Line":
            api_shape, promoted = line_api(
                mapper,
                (float(geometry["x1"]), float(geometry["y1"])),
                (float(geometry["x2"]), float(geometry["y2"])),
            )
            promotions += int(promoted)
            records.append(
                make_record(
                    api_shape,
                    source_shape,
                    z_order,
                    regularity="open-line",
                    fill_allowed=False,
                    is_void=False,
                    polygon_validated=None,
                    polygon_rejected_reason=None,
                    line_role="source-open-line",
                    one_pixel_promotion=promoted,
                )
            )
            continue

        source_points = [
            (float(point[0]), float(point[1])) for point in geometry["points"]  # type: ignore[index]
        ]
        mapped_points = remove_adjacent_duplicates(
            [mapper.point(point) for point in source_points],
            closed=source_shape.type == "Polygon",
        )

        if source_shape.type == "Polygon":
            rejection: str | None = None
            if len(mapped_points) < 3:
                rejection = "fewer-than-three-distinct-points-after-quantization"
            elif len(mapped_points) > MAX_VALIDATED_POLYGON_POINTS:
                rejection = "excessive-point-count"
            elif len(set(mapped_points)) != len(mapped_points):
                rejection = "repeated-nonadjacent-vertex-after-quantization"
            elif point_area(mapped_points) == 0:
                rejection = "zero-area-after-quantization"
            elif polygon_has_self_intersection(mapped_points):
                rejection = "self-intersection-after-quantization"

            if rejection is None:
                api_shape = {
                    "type": "Polygon",
                    "points": [
                        {"x": point[0], "y": point[1]} for point in mapped_points
                    ],
                }
                surface_style(api_shape, is_void)
                records.append(
                    make_record(
                        api_shape,
                        source_shape,
                        z_order,
                        regularity="simple-irregular-closed",
                        fill_allowed=True,
                        is_void=is_void,
                        polygon_validated=True,
                        polygon_rejected_reason=None,
                    )
                )
                continue

            rejected_regions += 1
            polygon_rejection_counts[rejection] += 1
            closed_points = source_points + [source_points[0]]
            for segment_index, (first, second) in enumerate(
                zip(closed_points, closed_points[1:]),
                start=1,
            ):
                api_shape, promoted = line_api(mapper, first, second)
                promotions += int(promoted)
                records.append(
                    make_record(
                        api_shape,
                        source_shape,
                        z_order,
                        regularity="complex-irregular-closed-outline-only",
                        fill_allowed=False,
                        is_void=False,
                        polygon_validated=False,
                        polygon_rejected_reason=rejection,
                        line_role="irregular-outline",
                        region_index=rejected_regions,
                        segment_index=segment_index,
                        one_pixel_promotion=promoted,
                    )
                )
            continue

        for segment_index, (first, second) in enumerate(
            zip(source_points, source_points[1:]),
            start=1,
        ):
            api_shape, promoted = line_api(mapper, first, second)
            promotions += int(promoted)
            records.append(
                make_record(
                    api_shape,
                    source_shape,
                    z_order,
                    regularity="open-multisegment-contour",
                    fill_allowed=False,
                    is_void=False,
                    polygon_validated=None,
                    polygon_rejected_reason=None,
                    line_role="source-open-contour",
                    segment_index=segment_index,
                    one_pixel_promotion=promoted,
                )
            )

    return records, {
        "polygonRejectedRegionCount": rejected_regions,
        "polygonRejectionCounts": dict(polygon_rejection_counts),
        "onePixelLinePromotionCount": promotions,
    }


def assign_names_and_remove_duplicates(
    records: list[dict[str, object]],
) -> tuple[list[dict[str, object]], list[dict[str, object]]]:
    # All requested styles are opaque.  For exact duplicates, only the last SVG
    # occurrence can contribute to the final pixels: it fully redraws the same
    # geometry/style above every earlier occurrence.  Traverse in reverse and
    # retain that last occurrence so duplicate removal cannot alter final Z-order.
    seen: dict[tuple[object, ...], dict[str, object]] = {}
    unique_reversed: list[dict[str, object]] = []
    duplicates: list[dict[str, object]] = []
    for record in reversed(records):
        api_shape = record["apiShape"]
        signature = shape_signature(api_shape)  # type: ignore[arg-type]
        retained_later = seen.get(signature)
        if retained_later is not None:
            duplicates.append(
                {
                    "sourceElementId": record["sourceElementId"],
                    "sourceZOrder": record["zOrder"],
                    "equivalentToSourceElementId": retained_later["sourceElementId"],
                    "equivalentToSourceZOrder": retained_later["zOrder"],
                    "type": api_shape["type"],  # type: ignore[index]
                    "irregularRegionIndex": record["irregularRegionIndex"],
                    "equivalentToIrregularRegionIndex": retained_later["irregularRegionIndex"],
                }
            )
            continue
        seen[signature] = record
        unique_reversed.append(record)

    unique = list(reversed(unique_reversed))
    duplicates.reverse()

    counters: Counter[str] = Counter()
    for record in unique:
        api_shape = record["apiShape"]
        shape_type = str(api_shape["type"])  # type: ignore[index]
        if shape_type == "Line" and record["lineRole"] == "irregular-outline":
            name = (
                f"IRREGULAR_OUTLINE_{int(record['irregularRegionIndex']):04d}_"
                f"{int(record['segmentIndex']):04d}"
            )
        else:
            counters[shape_type] += 1
            width = 5 if shape_type == "Line" else 4
            prefix = "RECT" if shape_type == "Rectangle" else shape_type.upper()
            name = f"{prefix}_{counters[shape_type]:0{width}d}"
        api_shape["name"] = name  # type: ignore[index]
        record["name"] = name
    return unique, duplicates


def lot_records(records: list[dict[str, object]]) -> list[tuple[str, list[dict[str, object]]]]:
    surfaces = [record for record in records if record["apiShape"]["type"] != "Line"]  # type: ignore[index]
    background: list[dict[str, object]] = []
    filled: list[dict[str, object]] = []
    minimum_background_area = TARGET_WIDTH * TARGET_HEIGHT * 0.20
    for record in surfaces:
        box = record["boundingBox"]
        area = int(box["width"]) * int(box["height"])  # type: ignore[index]
        (background if area >= minimum_background_area else filled).append(record)
    irregular = [
        record for record in records if record["lineRole"] == "irregular-outline"
    ]
    details = [
        record
        for record in records
        if record["apiShape"]["type"] == "Line"  # type: ignore[index]
        and record["lineRole"] != "irregular-outline"
    ]
    return [
        ("lot_01_large_surfaces", background),
        ("lot_02_filled_native_shapes", filled),
        ("lot_03_irregular_outlines", irregular),
        ("lot_04_open_lines_and_details", details),
    ]


def connect_call(project: Path) -> dict[str, object]:
    return {
        "name": "ConnectToProject",
        "arguments": {"projectPath": str(project.resolve())},
    }


def chunks(values: list[dict[str, object]], size: int) -> list[list[dict[str, object]]]:
    return [values[index : index + size] for index in range(0, len(values), size)]


def write_preview(
    path: Path,
    ordered_records: list[dict[str, object]],
) -> None:
    elements = [
        f'<rect width="{SCREEN_WIDTH}" height="{SCREEN_HEIGHT}" fill="{SCREEN_BACKGROUND}"/>'
    ]
    for record in ordered_records:
        shape = record["apiShape"]
        shape_type = shape["type"]  # type: ignore[index]
        if shape_type == "Rectangle":
            elements.append(
                f'<rect x="{shape["left"]}" y="{shape["top"]}" width="{shape["width"]}" height="{shape["height"]}" '
                f'fill="{shape["backColor"]}" stroke="{shape["borderColor"]}" stroke-width="1"/>'
            )
        elif shape_type == "Circle":
            elements.append(
                f'<circle cx="{shape["centerX"]}" cy="{shape["centerY"]}" r="{shape["radius"]}" '
                f'fill="{shape["backColor"]}" stroke="{shape["borderColor"]}" stroke-width="1"/>'
            )
        elif shape_type == "Ellipse":
            elements.append(
                f'<ellipse cx="{shape["centerX"]}" cy="{shape["centerY"]}" rx="{shape["radiusX"]}" ry="{shape["radiusY"]}" '
                f'fill="{shape["backColor"]}" stroke="{shape["borderColor"]}" stroke-width="1"/>'
            )
        elif shape_type == "Polygon":
            points = " ".join(
                f'{point["x"]},{point["y"]}' for point in shape["points"]  # type: ignore[index]
            )
            elements.append(
                f'<polygon points="{html.escape(points)}" fill="{shape["backColor"]}" '
                f'stroke="{shape["borderColor"]}" stroke-width="1"/>'
            )
        else:
            elements.append(
                f'<line x1="{shape["x1"]}" y1="{shape["y1"]}" x2="{shape["x2"]}" y2="{shape["y2"]}" '
                f'stroke="{shape["lineColor"]}" stroke-width="1"/>'
            )
    path.write_text(
        f'<svg xmlns="http://www.w3.org/2000/svg" width="{SCREEN_WIDTH}" height="{SCREEN_HEIGHT}" viewBox="0 0 {SCREEN_WIDTH} {SCREEN_HEIGHT}">\n'
        + "\n".join(elements)
        + "\n</svg>\n",
        encoding="utf-8",
        newline="\r\n",
    )


def clear_generated_files(output_dir: Path) -> None:
    if not output_dir.exists():
        return
    allowed_names = {
        "manifest.json",
        "intermediate_model.json",
        "expected_shapes.json",
        "planned_screen.svg",
        "planned_screen.png",
        "00_cleanup_target.json",
        "00_discovery.json",
        "99_verify.json",
        "save_after_full_validation.json",
    }
    for child in output_dir.iterdir():
        if child.is_file() and child.name in allowed_names:
            child.unlink()
        elif child.is_dir() and child.name.startswith("lot_"):
            for generated in child.iterdir():
                if generated.is_file() and generated.suffix == ".json":
                    generated.unlink()


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--source", type=Path, default=SOURCE)
    parser.add_argument("--project", type=Path, default=PROJECT)
    parser.add_argument("--hmi-device", default=HMI_DEVICE)
    parser.add_argument("--screen-name", default=SCREEN_NAME)
    parser.add_argument("--output-dir", type=Path, default=DEFAULT_OUTPUT)
    parser.add_argument("--batch-size", type=int, default=DEFAULT_BATCH_SIZE)
    arguments = parser.parse_args()
    if arguments.batch_size <= 0:
        parser.error("--batch-size must be positive")

    graphics, viewbox = collect_graphics(arguments.source)
    source_shapes, source_metadata = classify_graphics(graphics)
    source_fill_by_id = {
        graphic.identifier: style_colors(graphic.style)[0] for graphic in graphics
    }
    mapper = Mapper(viewbox)
    provisional, conversion_metadata = build_records(
        source_shapes,
        source_fill_by_id,
        mapper,
    )
    unique_records, duplicates = assign_names_and_remove_duplicates(provisional)
    lots = lot_records(unique_records)
    ordered_records = [record for _, items in lots for record in items]
    expected_shapes = [record["apiShape"] for record in ordered_records]
    expected_names = [str(shape["name"]) for shape in expected_shapes]
    if len(expected_names) != len(set(expected_names)):
        raise ValueError("Generated object names are not unique")

    output_dir = arguments.output_dir.resolve()
    output_dir.mkdir(parents=True, exist_ok=True)
    clear_generated_files(output_dir)
    connection = connect_call(arguments.project)
    write_json(
        output_dir / "00_cleanup_target.json",
        [
            connection,
            {
                "name": "DeleteUnifiedScreenIfExists",
                "arguments": {
                    "hmiDeviceName": arguments.hmi_device,
                    "screenName": arguments.screen_name,
                },
            },
        ],
    )
    write_json(
        output_dir / "00_discovery.json",
        [
            connection,
            {"name": "GetProjectDetails", "arguments": {}},
            {"name": "ListUnifiedHmiDevices", "arguments": {}},
            {
                "name": "InspectUnifiedReferenceScreen",
                "arguments": {
                    "hmiDeviceName": arguments.hmi_device,
                    "screenName": "TELA_1234",
                },
            },
        ],
    )

    cumulative: list[dict[str, object]] = []
    first_batch = True
    lot_manifest: list[dict[str, object]] = []
    for lot_name, lot_items in lots:
        lot_dir = output_dir / lot_name
        lot_dir.mkdir(parents=True, exist_ok=True)
        lot_shapes = [record["apiShape"] for record in lot_items]
        batch_manifest: list[dict[str, object]] = []
        for index, batch in enumerate(chunks(lot_shapes, arguments.batch_size), start=1):
            path = lot_dir / f"{index:02d}_create.json"
            write_json(
                path,
                [
                    connection,
                    {
                        "name": "CreateUnifiedShapes",
                        "arguments": {
                            "hmiDeviceName": arguments.hmi_device,
                            "screenName": arguments.screen_name,
                            "createScreenIfMissing": first_batch,
                            "screenWidth": SCREEN_WIDTH,
                            "screenHeight": SCREEN_HEIGHT,
                            "screenBackColor": SCREEN_BACKGROUND,
                            "shapes": batch,
                        },
                    },
                ],
            )
            first_batch = False
            batch_manifest.append(
                {
                    "file": path.name,
                    "shapeCount": len(batch),
                    "firstName": batch[0]["name"],
                    "lastName": batch[-1]["name"],
                    "sha256": hashlib.sha256(path.read_bytes()).hexdigest(),
                }
            )
        cumulative.extend(lot_shapes)
        write_json(lot_dir / "checkpoint_expected.json", cumulative, pretty=True)
        write_json(
            lot_dir / "99_verify.json",
            [
                connection,
                {
                    "name": "InspectUnifiedReferenceScreen",
                    "arguments": {
                        "hmiDeviceName": arguments.hmi_device,
                        "screenName": arguments.screen_name,
                    },
                },
            ],
        )
        lot_manifest.append(
            {
                "name": lot_name,
                "shapeCount": len(lot_shapes),
                "typeCounts": dict(Counter(str(shape["type"]) for shape in lot_shapes)),
                "cumulativeShapeCount": len(cumulative),
                "batchCount": len(batch_manifest),
                "batches": batch_manifest,
            }
        )

    write_json(output_dir / "expected_shapes.json", expected_shapes, pretty=True)
    write_json(
        output_dir / "intermediate_model.json",
        {
            "source": str(arguments.source.resolve()),
            "screen": arguments.screen_name,
            "screenWidth": SCREEN_WIDTH,
            "screenHeight": SCREEN_HEIGHT,
            "screenBackColor": SCREEN_BACKGROUND,
            "transform": mapper.description(),
            "sourceMetadata": source_metadata,
            "conversionMetadata": conversion_metadata,
            "duplicateCount": len(duplicates),
            "duplicatesRejected": duplicates,
            "objects": ordered_records,
        },
        pretty=True,
    )
    write_preview(output_dir / "planned_screen.svg", ordered_records)
    write_json(
        output_dir / "99_verify.json",
        [
            connection,
            {
                "name": "ListUnifiedScreens",
                "arguments": {"hmiDeviceName": arguments.hmi_device},
            },
            {
                "name": "InspectUnifiedReferenceScreen",
                "arguments": {
                    "hmiDeviceName": arguments.hmi_device,
                    "screenName": arguments.screen_name,
                },
            },
        ],
    )
    write_json(
        output_dir / "save_after_full_validation.json",
        [connection, {"name": "SaveProject", "arguments": {}}],
    )

    final_type_counts = Counter(str(shape["type"]) for shape in expected_shapes)
    irregular_names = {
        int(record["irregularRegionIndex"])
        for record in ordered_records
        if record["irregularRegionIndex"] is not None
    }
    manifest = {
        "source": str(arguments.source.resolve()),
        "projectPath": str(arguments.project.resolve()),
        "hmiDeviceName": arguments.hmi_device,
        "screenName": arguments.screen_name,
        "screenWidth": SCREEN_WIDTH,
        "screenHeight": SCREEN_HEIGHT,
        "screenBackColor": SCREEN_BACKGROUND,
        "objectFill": OBJECT_FILL,
        "lineAndBorderColor": LINE_COLOR,
        "lineAndBorderWidth": 1,
        "transform": mapper.description(),
        "sourceShapeCount": len(source_shapes),
        "provisionalNativeObjectCount": len(provisional),
        "finalObjectCount": len(expected_shapes),
        "finalTypeCounts": dict(final_type_counts),
        "validatedPolygonCount": final_type_counts["Polygon"],
        "irregularOutlineOnlyRegionCount": len(irregular_names),
        "polygonRejectedCount": conversion_metadata["polygonRejectedRegionCount"],
        "polygonRejectionCounts": conversion_metadata["polygonRejectionCounts"],
        "duplicateCount": len(duplicates),
        "duplicateExamples": duplicates[:50],
        "completeDuplicateReport": "intermediate_model.json:duplicatesRejected",
        "onePixelLinePromotionCount": conversion_metadata["onePixelLinePromotionCount"],
        "sourceMetadata": source_metadata,
        "lots": lot_manifest,
        "saveExcludedFromGeneration": True,
        "compileExcluded": True,
        "runtimeExcluded": True,
    }
    write_json(output_dir / "manifest.json", manifest, pretty=True)
    concise_manifest = dict(manifest)
    concise_manifest["lots"] = [
        {
            "name": lot["name"],
            "shapeCount": lot["shapeCount"],
            "typeCounts": lot["typeCounts"],
            "batchCount": lot["batchCount"],
        }
        for lot in lot_manifest
    ]
    print(json.dumps(concise_manifest, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
