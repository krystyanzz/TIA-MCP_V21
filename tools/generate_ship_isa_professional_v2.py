#!/usr/bin/env python3
"""Merge the source screen inventory with the professional ISA visual style."""

from __future__ import annotations

import json
import subprocess
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
BASE_GENERATOR = Path(__file__).with_name("generate_ship_isa_professional.py")

BG = "#E5E5E5"
PANEL = "#D2D2D2"
FACE = "#F8F8F8"
NEUTRAL = "#BDBDBD"
STOPPED = "#A6A6A6"
OUTLINE = "#545454"
PIPE = "#6E6E6E"
SECONDARY = "#8F8F8F"

base_result = subprocess.run(
    ["python", str(BASE_GENERATOR)],
    check=True,
    capture_output=True,
    text=True,
    encoding="utf-8",
)
base = json.loads(base_result.stdout)

# Replace the simplified lower service area with a complete conditioning and
# pump deck. The rest of the professional screen remains unchanged.
replaced_groups = (
    "LubeOilCooler",
    "DayTank",
    "FuelModule",
    "LowerSupplyHeader",
    "LowerReturnHeader",
    "LubeOilPressure",
    "FuelPressure",
)
shapes = [
    shape
    for shape in base["shapes"]
    if not any(group in shape["name"] for group in replaced_groups)
]

sequence = 0


def shape_name(prefix: str) -> str:
    global sequence
    sequence += 1
    return f"PRO2_{sequence:04d}_{prefix}"


def line(prefix: str, x1: int, y1: int, x2: int, y2: int, width: int = 2, color: str = PIPE) -> None:
    shapes.append(
        {
            "type": "Line",
            "name": shape_name(prefix),
            "x1": x1,
            "y1": y1,
            "x2": x2,
            "y2": y2,
            "lineColor": color,
            "lineWidth": width,
        }
    )


def polyline(prefix: str, points: list[tuple[int, int]], width: int = 2, color: str = PIPE) -> None:
    for index, (first, second) in enumerate(zip(points, points[1:]), start=1):
        line(f"{prefix}_{index:02d}", first[0], first[1], second[0], second[1], width, color)


def rect(
    prefix: str,
    left: int,
    top: int,
    width: int,
    height: int,
    fill: str = PANEL,
    border: str = OUTLINE,
    border_width: int = 2,
) -> None:
    shapes.append(
        {
            "type": "Rectangle",
            "name": shape_name(prefix),
            "left": left,
            "top": top,
            "width": width,
            "height": height,
            "backColor": fill,
            "borderColor": border,
            "borderWidth": border_width,
        }
    )


def circle(
    prefix: str,
    center_x: int,
    center_y: int,
    radius: int,
    fill: str = NEUTRAL,
    border: str = OUTLINE,
    border_width: int = 2,
) -> None:
    shapes.append(
        {
            "type": "Circle",
            "name": shape_name(prefix),
            "centerX": center_x,
            "centerY": center_y,
            "radius": radius,
            "backColor": fill,
            "borderColor": border,
            "borderWidth": border_width,
        }
    )


def ellipse(
    prefix: str,
    center_x: int,
    center_y: int,
    radius_x: int,
    radius_y: int,
    fill: str = PANEL,
    border: str = OUTLINE,
    border_width: int = 2,
) -> None:
    shapes.append(
        {
            "type": "Ellipse",
            "name": shape_name(prefix),
            "centerX": center_x,
            "centerY": center_y,
            "radiusX": radius_x,
            "radiusY": radius_y,
            "backColor": fill,
            "borderColor": border,
            "borderWidth": border_width,
        }
    )


def valve(prefix: str, x: int, y: int, size: int = 7) -> None:
    line(prefix + "_NW", x - size, y - size, x, y, 2)
    line(prefix + "_SW", x - size, y + size, x, y, 2)
    line(prefix + "_NE", x + size, y - size, x, y, 2)
    line(prefix + "_SE", x + size, y + size, x, y, 2)
    line(prefix + "_Stem", x, y - size, x, y - size - 9, 1, OUTLINE)
    circle(prefix + "_Actuator", x, y - size - 13, 4, FACE, OUTLINE, 1)


def instrument(prefix: str, x: int, y: int, connection_x: int, connection_y: int) -> None:
    line(prefix + "_Stem", connection_x, connection_y, x, y, 2)
    circle(prefix + "_Outer", x, y, 13, FACE, OUTLINE, 2)
    circle(prefix + "_Inner", x, y, 8, PANEL, OUTLINE, 1)
    line(prefix + "_Needle", x, y, x + 5, y - 5, 2, OUTLINE)
    circle(prefix + "_Pivot", x, y, 2, OUTLINE, OUTLINE, 1)


def compact_pump(prefix: str, x: int, y: int, scale: int = 1) -> None:
    motor_w = 34 * scale
    motor_h = 22 * scale
    coupling_w = 10 * scale
    pump_radius = 12 * scale
    center_y = y + motor_h // 2
    rect(prefix + "_Base", x, y + motor_h + 5, motor_w + coupling_w + 2 * pump_radius + 18, 6, NEUTRAL, OUTLINE, 1)
    rect(prefix + "_Motor", x, y, motor_w, motor_h, PANEL, OUTLINE, 2)
    for fin in range(1, 4):
        fin_x = x + fin * motor_w // 4
        line(prefix + f"_Fin{fin}", fin_x, y + 3, fin_x, y + motor_h - 3, 1, SECONDARY)
    line(prefix + "_Shaft", x + motor_w, center_y, x + motor_w + coupling_w + 8, center_y, 3, PIPE)
    rect(prefix + "_Coupling", x + motor_w + 2, center_y - 5, coupling_w, 10, FACE, OUTLINE, 1)
    pump_x = x + motor_w + coupling_w + pump_radius + 8
    circle(prefix + "_Pump", pump_x, center_y, pump_radius, STOPPED, OUTLINE, 2)
    circle(prefix + "_Eye", pump_x, center_y, max(4, pump_radius // 2), FACE, OUTLINE, 1)
    line(prefix + "_Suction", pump_x + pump_radius, center_y, pump_x + pump_radius + 15, center_y, 3, PIPE)
    line(prefix + "_Discharge", pump_x, center_y - pump_radius, pump_x, center_y - pump_radius - 14, 3, PIPE)


def horizontal_vessel(prefix: str, x: int, y: int, width: int, height: int) -> None:
    rect(prefix + "_Shell", x, y, width, height, FACE, OUTLINE, 2)
    ellipse(prefix + "_LeftHead", x, y + height // 2, 12, height // 2, PANEL, OUTLINE, 2)
    ellipse(prefix + "_RightHead", x + width, y + height // 2, 12, height // 2, PANEL, OUTLINE, 2)
    line(prefix + "_Centerline", x + 8, y + height // 2, x + width - 8, y + height // 2, 1, SECONDARY)
    line(prefix + "_Inlet", x + 35, y, x + 35, y - 20, 4, PIPE)
    line(prefix + "_Outlet", x + width - 35, y + height, x + width - 35, y + height + 18, 4, PIPE)


def purifier(prefix: str, x: int, y: int) -> None:
    rect(prefix + "_Base", x - 34, y + 31, 88, 8, NEUTRAL, OUTLINE, 1)
    circle(prefix + "_Bowl", x, y, 28, STOPPED, OUTLINE, 2)
    circle(prefix + "_Hub", x, y, 12, FACE, OUTLINE, 2)
    rect(prefix + "_Motor", x + 30, y - 18, 35, 36, PANEL, OUTLINE, 2)
    for fin in range(1, 4):
        fin_x = x + 30 + fin * 8
        line(prefix + f"_Fin{fin}", fin_x, y - 14, fin_x, y + 14, 1, SECONDARY)
    line(prefix + "_Feed", x, y - 28, x, y - 48, 4, PIPE)
    line(prefix + "_Outlet", x - 28, y, x - 46, y, 4, PIPE)


# Upper auxiliary pump bank, matching the source equipment inventory.
compact_pump("UpperAuxPump1", 410, 285)
compact_pump("UpperAuxPump2", 505, 272)
compact_pump("UpperAuxPump3", 600, 260)
polyline("UpperAuxSuctionHeader", [(395, 335), (700, 335), (700, 315)], 4, PIPE)
for pump_x in (468, 563, 658):
    line(f"UpperAuxDrop{pump_x}", pump_x, 307, pump_x, 335, 3, PIPE)
valve("UpperAuxValve1", 455, 335)
valve("UpperAuxValve2", 550, 335)
valve("UpperAuxValve3", 645, 335)
instrument("UpperAuxPressure", 375, 305, 395, 335)

# Two strainers and secondary cabinets visible in the reference screen.
circle("UpperStrainer1", 720, 285, 15, FACE, OUTLINE, 2)
line("UpperStrainer1DiagA", 710, 275, 730, 295, 2, OUTLINE)
line("UpperStrainer1DiagB", 710, 295, 730, 275, 2, OUTLINE)
circle("UpperStrainer2", 755, 285, 15, FACE, OUTLINE, 2)
line("UpperStrainer2DiagA", 745, 275, 765, 295, 2, OUTLINE)
line("UpperStrainer2DiagB", 745, 295, 765, 275, 2, OUTLINE)
rect("AuxPanelUpper", 1360, 175, 78, 54, PANEL, OUTLINE, 2)
circle("AuxPanelUpperLamp1", 1380, 196, 6, FACE, OUTLINE, 1)
circle("AuxPanelUpperLamp2", 1400, 196, 6, NEUTRAL, OUTLINE, 1)
circle("AuxPanelUpperLamp3", 1420, 196, 6, FACE, OUTLINE, 1)
rect("AuxPanelLower", 1368, 242, 68, 45, PANEL, OUTLINE, 2)
circle("AuxPanelLowerSelector1", 1390, 265, 8, STOPPED, OUTLINE, 1)
circle("AuxPanelLowerSelector2", 1415, 265, 8, STOPPED, OUTLINE, 1)

# Complete lower conditioning deck.
rect("LowerConditioningSkid", 690, 755, 565, 165, FACE, OUTLINE, 2)
line("LowerSkidSupplyHeader", 710, 840, 1235, 840, 5, PIPE)
line("LowerSkidReturnHeader", 710, 905, 1235, 905, 4, PIPE)
horizontal_vessel("LowerSeparator", 735, 775, 230, 58)
purifier("Purifier1", 1020, 800)
purifier("Purifier2", 1110, 800)
instrument("SeparatorPressure", 790, 742, 790, 775)
instrument("PurifierPressure", 1170, 770, 1140, 800)

# Six feed/booster pumps along the lower edge, all present in the source.
for index, pump_x in enumerate((720, 805, 890, 975, 1060, 1145), start=1):
    compact_pump(f"LowerBoosterPump{index}", pump_x, 858)
    connection_x = pump_x + 58
    line(f"LowerBoosterSupply{index}", connection_x, 858, connection_x, 840, 3, PIPE)
    valve(f"LowerBoosterValve{index}", connection_x, 840, 6)

# Lower-left transfer, bilge and sludge pumps missing from the first version.
compact_pump("BilgeTransferPump", 430, 735, 2)
compact_pump("SludgeTransferPump", 500, 825)
polyline("BilgeSuction", [(415, 800), (390, 800), (390, 735)], 4, PIPE)
polyline("BilgeDischarge", [(562, 713), (620, 713), (620, 840), (690, 840)], 4, PIPE)
polyline("SludgeSuction", [(485, 872), (450, 872), (450, 900)], 4, PIPE)
polyline("SludgeDischarge", [(570, 803), (650, 803), (650, 905), (690, 905)], 4, PIPE)
instrument("BilgePressure", 405, 700, 430, 748)

# Lower-right polishing pump and pipe loop adjacent to the service manifold.
compact_pump("PolishingPump", 1200, 840)
polyline("PolishingLoop", [(1245, 840), (1245, 815), (1312, 815), (1312, 805)], 4, PIPE)
valve("PolishingIsolation", 1280, 815, 7)
polyline("LowerManifoldReturn", [(1235, 905), (1350, 905), (1350, 780), (1339, 780)], 4, PIPE)
valve("LowerManifoldReturnValve", 1350, 845, 7)

# Access ladders and local gauges around the lower module.
line("LowerLadderLeft", 665, 805, 665, 895, 3, OUTLINE)
line("LowerLadderRight", 678, 805, 678, 895, 3, OUTLINE)
for rung_y in range(815, 896, 14):
    line(f"LowerLadderRung{rung_y}", 665, rung_y, 678, rung_y, 2, OUTLINE)
instrument("LowerHeaderPressure", 1265, 935, 1235, 905)

print(
    json.dumps(
        {
            "screenName": "Planta_Navio_ISA_Profissional_V2",
            "screenWidth": base["screenWidth"],
            "screenHeight": base["screenHeight"],
            "screenBackColor": BG,
            "style": "Complete professional ISA-101 flat 2D machinery overview",
            "shapeCount": len(shapes),
            "baseShapeCount": len(base["shapes"]),
            "addedOrReplacedShapeCount": sequence,
            "shapes": shapes,
        },
        ensure_ascii=False,
        separators=(",", ":"),
    )
)
