#!/usr/bin/env python3
"""Extract and scale editable ship polylines for WinCC Unified batches."""

from __future__ import annotations

import argparse
import hashlib
import json
import math
import re
from pathlib import Path


POLYLINE_RE = re.compile(
    r'<polyline\s+id="linha_(\d+)"\s+points="([^"]+)"[^>]*>',
    re.IGNORECASE,
)


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser()
    parser.add_argument("--input", required=True, type=Path)
    parser.add_argument("--start", type=int, default=0, help="Zero-based item offset")
    parser.add_argument("--count", type=int, default=250)
    parser.add_argument("--screen-width", type=int, default=1920)
    parser.add_argument("--screen-height", type=int, default=1080)
    parser.add_argument("--source-width", type=int, default=748)
    parser.add_argument("--source-height", type=int, default=608)
    parser.add_argument("--prefix", default="NAV_L")
    parser.add_argument("--line-color", default="#545454")
    parser.add_argument("--line-width", type=int, default=2)
    parser.add_argument(
        "--compact",
        action="store_true",
        help="Emit [name, [[x,y],...]] records instead of full shape DTOs",
    )
    return parser.parse_args()


def round_pixel(value: float) -> int:
    return int(math.floor(value + 0.5))


def parse_points(raw: str) -> list[tuple[int, int]]:
    points: list[tuple[int, int]] = []
    for token in raw.split():
        x_text, y_text = token.split(",", 1)
        points.append((int(x_text), int(y_text)))
    if len(points) < 2:
        raise ValueError(f"Polyline has fewer than two points: {raw!r}")
    return points


def main() -> None:
    args = parse_args()
    source_bytes = args.input.read_bytes()
    html = source_bytes.decode("utf-8-sig")
    matches = list(POLYLINE_RE.finditer(html))
    if len(matches) != 5532:
        raise ValueError(f"Expected 5532 polylines, found {len(matches)}")

    numeric_ids = [int(match.group(1)) for match in matches]
    expected_ids = list(range(1, len(matches) + 1))
    if numeric_ids != expected_ids:
        raise ValueError("Polyline IDs are not continuous from 00001 to 05532")

    if args.start < 0 or args.count < 0 or args.start > len(matches):
        raise ValueError("Invalid start/count range")

    scale = min(
        args.screen_width / args.source_width,
        args.screen_height / args.source_height,
    )
    offset_x = (args.screen_width - args.source_width * scale) / 2.0
    offset_y = (args.screen_height - args.source_height * scale) / 2.0

    end = min(args.start + args.count, len(matches))
    records = []
    source_point_count = 0
    for match in matches[args.start:end]:
        line_id = int(match.group(1))
        source_points = parse_points(match.group(2))
        source_point_count += len(source_points)
        transformed = [
            [
                round_pixel(offset_x + x * scale),
                round_pixel(offset_y + y * scale),
            ]
            for x, y in source_points
        ]
        name = f"{args.prefix}{line_id:05d}"
        if args.compact:
            records.append([name, transformed])
        else:
            records.append(
                {
                    "type": "Polyline",
                    "name": name,
                    "points": [{"x": x, "y": y} for x, y in transformed],
                    "lineColor": args.line_color,
                    "lineWidth": args.line_width,
                }
            )

    payload = {
        "meta": {
            "source": str(args.input),
            "sourceSha256": hashlib.sha256(source_bytes).hexdigest(),
            "sourceWidth": args.source_width,
            "sourceHeight": args.source_height,
            "screenWidth": args.screen_width,
            "screenHeight": args.screen_height,
            "scale": scale,
            "offsetX": offset_x,
            "offsetY": offset_y,
            "totalPolylineCount": len(matches),
            "start": args.start,
            "count": len(records),
            "sourcePointCountInBatch": source_point_count,
            "lineColor": args.line_color,
            "lineWidth": args.line_width,
        },
        "records": records,
    }
    print(json.dumps(payload, ensure_ascii=False, separators=(",", ":")))


if __name__ == "__main__":
    main()
