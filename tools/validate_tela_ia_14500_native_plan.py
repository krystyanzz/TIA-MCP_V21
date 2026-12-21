#!/usr/bin/env python3
"""Fail-fast structural validation for the native TELA_IA_14500 plan."""

from __future__ import annotations

from collections import Counter, defaultdict
import json
from pathlib import Path
import re

from make_tela_ia_14500_native_full import (
    LINE_COLOR,
    OBJECT_FILL,
    SCREEN_BACKGROUND,
    SCREEN_HEIGHT,
    SCREEN_WIDTH,
    TARGET_HEIGHT,
    TARGET_LEFT,
    TARGET_TOP,
    TARGET_WIDTH,
    VOID_FILL,
    point_area,
    polygon_has_self_intersection,
    shape_signature,
    target_box,
)


ROOT = Path(__file__).resolve().parents[1]
DEFAULT_PLAN = ROOT / "tmp" / "tela_ia_14500_native_full"


def load(path: Path) -> object:
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main() -> None:
    plan_dir = DEFAULT_PLAN
    expected = load(plan_dir / "expected_shapes.json")
    intermediate = load(plan_dir / "intermediate_model.json")
    manifest = load(plan_dir / "manifest.json")
    if not isinstance(expected, list) or not isinstance(intermediate, dict) or not isinstance(manifest, dict):
        raise TypeError("Invalid generated plan document types")
    records = intermediate["objects"]
    if not isinstance(records, list):
        raise TypeError("intermediate_model.json objects must be a list")

    errors: list[str] = []
    names = [str(shape.get("name", "")) for shape in expected]
    expected_prefix = {
        "Rectangle": re.compile(r"^RECT_\d{4}$"),
        "Circle": re.compile(r"^CIRCLE_\d{4}$"),
        "Ellipse": re.compile(r"^ELLIPSE_\d{4}$"),
        "Polygon": re.compile(r"^POLYGON_\d{4}$"),
        "Line": re.compile(r"^(?:LINE_\d{5}|IRREGULAR_OUTLINE_\d{4}_\d{4})$"),
    }

    if len(expected) != len(records):
        errors.append(f"expected/record count differs: {len(expected)} != {len(records)}")
    if len(names) != len(set(names)):
        errors.append("object names are not unique")
    if names != [str(record.get("name", "")) for record in records]:
        errors.append("expected_shapes and intermediate object order/name differ")
    if int(manifest["screenWidth"]) != SCREEN_WIDTH or int(manifest["screenHeight"]) != SCREEN_HEIGHT:
        errors.append("screen dimensions are not 1920x1080")
    if str(manifest["screenBackColor"]).upper() != SCREEN_BACKGROUND:
        errors.append("screen background is not white")

    type_counts: Counter[str] = Counter()
    orientation_counts: Counter[str] = Counter()
    fill_counts: Counter[str] = Counter()
    boxes: list[dict[str, int]] = []
    global_equivalences: defaultdict[tuple[object, ...], list[str]] = defaultdict(list)
    irregular_regions: set[int] = set()
    invalid_polygon_count = 0
    record_field_failures = 0

    required_record_fields = {
        "internalId", "sourceElementType", "sourceElementId", "sourcePlannedType",
        "plannedWinCCType", "boundingBox", "sourceGeometry", "points", "center",
        "radius", "radiusX", "radiusY", "fill", "fillPattern", "outline", "lineWidth",
        "zOrder", "regularity", "fillAllowed", "polygonValidated",
        "polygonRejectedReason", "apiShape", "name",
    }

    for index, (shape, record) in enumerate(zip(expected, records), start=1):
        shape_type = str(shape.get("type"))
        type_counts[shape_type] += 1
        if shape_type not in expected_prefix:
            errors.append(f"unsupported type at {index}: {shape_type}")
            continue
        if not expected_prefix[shape_type].match(str(shape.get("name", ""))):
            errors.append(f"invalid name at {index}: {shape.get('name')}")
        missing_fields = required_record_fields - set(record)
        if missing_fields:
            record_field_failures += 1
            if record_field_failures <= 10:
                errors.append(f"record {index} missing fields: {sorted(missing_fields)}")
        if record.get("apiShape") != shape:
            errors.append(f"record/api shape differs at {index}: {shape.get('name')}")

        box = target_box(shape)
        boxes.append(box)
        if record.get("boundingBox") != box:
            errors.append(f"stored bounding box differs for {shape.get('name')}")
        if (
            box["x"] < TARGET_LEFT
            or box["y"] < TARGET_TOP
            or box["x"] + box["width"] > TARGET_LEFT + TARGET_WIDTH
            or box["y"] + box["height"] > TARGET_TOP + TARGET_HEIGHT
        ):
            errors.append(f"shape outside target area: {shape.get('name')} {box}")

        global_equivalences[shape_signature(shape)].append(str(shape["name"]))
        if shape_type == "Line":
            if shape.get("lineColor", "").upper() != LINE_COLOR or int(shape.get("lineWidth", -1)) != 1:
                errors.append(f"invalid line style: {shape.get('name')}")
            x1, y1, x2, y2 = (int(shape[key]) for key in ("x1", "y1", "x2", "y2"))
            if x1 == x2 and y1 == y2:
                orientation_counts["Point"] += 1
                errors.append(f"zero-length line: {shape.get('name')}")
            elif y1 == y2:
                orientation_counts["Horizontal"] += 1
            elif x1 == x2:
                orientation_counts["Vertical"] += 1
            else:
                orientation_counts["Diagonal"] += 1
            region = record.get("irregularRegionIndex")
            if region is not None:
                irregular_regions.add(int(region))
                if record.get("lineRole") != "irregular-outline" or record.get("fillAllowed") is not False:
                    errors.append(f"invalid irregular outline metadata: {shape.get('name')}")
        else:
            fill = str(shape.get("backColor", "")).upper()
            fill_counts[fill] += 1
            if fill not in {OBJECT_FILL, VOID_FILL}:
                errors.append(f"invalid surface fill: {shape.get('name')} {fill}")
            if shape.get("backFillPattern") != "Solid":
                errors.append(f"non-solid surface: {shape.get('name')}")
            if shape.get("borderColor", "").upper() != LINE_COLOR or int(shape.get("borderWidth", -1)) != 1:
                errors.append(f"invalid border: {shape.get('name')}")

        if shape_type == "Polygon":
            points = [(int(point["x"]), int(point["y"])) for point in shape["points"]]
            invalid = (
                len(points) < 3
                or len(set(points)) != len(points)
                or point_area(points) == 0
                or polygon_has_self_intersection(points)
            )
            if invalid:
                invalid_polygon_count += 1
                errors.append(f"invalid polygon: {shape.get('name')}")
            if record.get("polygonValidated") is not True:
                errors.append(f"polygon lacks validation flag: {shape.get('name')}")

    if boxes:
        union = {
            "left": min(box["x"] for box in boxes),
            "top": min(box["y"] for box in boxes),
            "right": max(box["x"] + box["width"] for box in boxes),
            "bottom": max(box["y"] + box["height"] for box in boxes),
        }
    else:
        union = {}
    expected_union = {
        "left": TARGET_LEFT,
        "top": TARGET_TOP,
        "right": TARGET_LEFT + TARGET_WIDTH,
        "bottom": TARGET_TOP + TARGET_HEIGHT,
    }
    if union != expected_union:
        errors.append(f"drawing union differs: expected={expected_union}, actual={union}")

    rejected_count = int(manifest["polygonRejectedCount"])
    unique_outline_count = int(manifest["irregularOutlineOnlyRegionCount"])
    if len(irregular_regions) != unique_outline_count:
        errors.append(
            f"unique rejected polygon outline count differs: {len(irregular_regions)} != {unique_outline_count}"
        )
    if int(manifest["validatedPolygonCount"]) != type_counts["Polygon"]:
        errors.append("validated polygon manifest count differs")
    if int(manifest["finalObjectCount"]) != len(expected):
        errors.append("final object manifest count differs")
    if dict(manifest["finalTypeCounts"]) != dict(type_counts):
        errors.append("final type counts differ from manifest")

    duplicate_report = intermediate.get("duplicatesRejected", [])
    duplicate_irregular_regions = {
        int(item["irregularRegionIndex"])
        for item in duplicate_report
        if item.get("irregularRegionIndex") is not None
    }
    accounted_rejected_regions = irregular_regions | duplicate_irregular_regions
    expected_rejected_regions = set(range(1, rejected_count + 1))
    if accounted_rejected_regions != expected_rejected_regions:
        errors.append(
            "rejected polygon source regions are neither outlined nor exactly duplicate-suppressed"
        )
    unsafe_duplicate_suppression = [
        item for item in duplicate_report
        if int(item.get("sourceZOrder", -1)) > int(item.get("equivalentToSourceZOrder", -1))
    ]
    if unsafe_duplicate_suppression:
        errors.append("duplicate suppression retained an earlier rather than the last Z-order occurrence")

    preserved_equivalent_groups = [names for names in global_equivalences.values() if len(names) > 1]
    if preserved_equivalent_groups:
        errors.append("geometrically and stylistically identical final objects remain")
    result = {
        "valid": not errors,
        "errorCount": len(errors),
        "errorExamples": errors[:30],
        "screen": {
            "name": manifest["screenName"],
            "width": SCREEN_WIDTH,
            "height": SCREEN_HEIGHT,
            "background": SCREEN_BACKGROUND,
        },
        "targetArea": expected_union,
        "objectCount": len(expected),
        "typeCounts": dict(type_counts),
        "fillCounts": dict(fill_counts),
        "lineOrientationCounts": dict(orientation_counts),
        "validatedPolygonCount": type_counts["Polygon"],
        "invalidPolygonCount": invalid_polygon_count,
        "rejectedPolygonOutlineRegionCount": len(irregular_regions),
        "rejectedPolygonSourceRegionCount": rejected_count,
        "duplicateSuppressedRejectedRegionCount": len(duplicate_irregular_regions - irregular_regions),
        "conversionDuplicateCountSuppressed": len(duplicate_report),
        "unsafeDuplicateSuppressionCount": len(unsafe_duplicate_suppression),
        "remainingEquivalentObjectGroupCount": len(preserved_equivalent_groups),
        "remainingEquivalentObjectExamples": preserved_equivalent_groups[:10],
        "onePixelLinePromotionCount": manifest["onePixelLinePromotionCount"],
    }
    print(json.dumps(result, ensure_ascii=False, indent=2))
    raise SystemExit(0 if result["valid"] else 1)


if __name__ == "__main__":
    main()
