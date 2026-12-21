#!/usr/bin/env python3
"""Generate a clean, professional ISA-style 2D ship machinery screen."""

from __future__ import annotations

import json


SCREEN_W = 1920
SCREEN_H = 1080

BG = "#E5E5E5"
DECK = "#ECECEC"
PANEL = "#D2D2D2"
FACE = "#F8F8F8"
NEUTRAL = "#BDBDBD"
STOPPED = "#A6A6A6"
OUTLINE = "#545454"
PIPE = "#6E6E6E"
SECONDARY = "#8F8F8F"

shapes: list[dict] = []
sequence = 0


def shape_name(prefix: str) -> str:
    global sequence
    sequence += 1
    return f"PRO_{sequence:04d}_{prefix}"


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


def valve(prefix: str, x: int, y: int, size: int = 10, vertical: bool = False) -> None:
    if vertical:
        line(prefix + "_NW", x - size, y - size, x, y, 2)
        line(prefix + "_NE", x + size, y - size, x, y, 2)
        line(prefix + "_SW", x - size, y + size, x, y, 2)
        line(prefix + "_SE", x + size, y + size, x, y, 2)
        line(prefix + "_Stem", x, y - size, x, y - size - 12, 2, OUTLINE)
        line(prefix + "_Handle", x - 8, y - size - 12, x + 8, y - size - 12, 2, OUTLINE)
    else:
        line(prefix + "_NW", x - size, y - size, x, y, 2)
        line(prefix + "_SW", x - size, y + size, x, y, 2)
        line(prefix + "_NE", x + size, y - size, x, y, 2)
        line(prefix + "_SE", x + size, y + size, x, y, 2)
        line(prefix + "_Stem", x, y - size, x, y - size - 12, 2, OUTLINE)
        circle(prefix + "_Actuator", x, y - size - 18, 6, FACE, OUTLINE, 1)


def instrument(prefix: str, x: int, y: int, stem_x: int, stem_y: int, needle: str = "up") -> None:
    line(prefix + "_Stem", stem_x, stem_y, x, y, 2, PIPE)
    circle(prefix + "_Outer", x, y, 15, FACE, OUTLINE, 2)
    circle(prefix + "_Inner", x, y, 10, PANEL, OUTLINE, 1)
    if needle == "up":
        line(prefix + "_Needle", x, y, x, y - 8, 2, OUTLINE)
    elif needle == "right":
        line(prefix + "_Needle", x, y, x + 8, y, 2, OUTLINE)
    else:
        line(prefix + "_Needle", x, y, x + 6, y - 6, 2, OUTLINE)
    circle(prefix + "_Pivot", x, y, 2, OUTLINE, OUTLINE, 1)


def motor_pump(prefix: str, x: int, y: int) -> None:
    # Baseplate and motor body.
    rect(prefix + "_Base", x, y + 45, 205, 12, NEUTRAL, OUTLINE, 2)
    rect(prefix + "_Motor", x + 12, y, 92, 48, PANEL, OUTLINE, 2)
    ellipse(prefix + "_MotorRear", x + 12, y + 24, 13, 24, PANEL, OUTLINE, 2)
    for fin in range(1, 6):
        fin_x = x + 22 + fin * 12
        line(prefix + f"_MotorFin{fin}", fin_x, y + 5, fin_x, y + 43, 1, SECONDARY)
    circle(prefix + "_MotorFan", x + 30, y + 24, 13, NEUTRAL, OUTLINE, 1)
    line(prefix + "_MotorFanV", x + 30, y + 13, x + 30, y + 35, 1, OUTLINE)
    line(prefix + "_MotorFanH", x + 19, y + 24, x + 41, y + 24, 1, OUTLINE)

    # Coupling guard and centrifugal pump volute.
    rect(prefix + "_Coupling", x + 104, y + 13, 30, 22, FACE, OUTLINE, 2)
    line(prefix + "_Shaft", x + 101, y + 24, x + 151, y + 24, 3, PIPE)
    circle(prefix + "_PumpBody", x + 160, y + 24, 28, STOPPED, OUTLINE, 2)
    circle(prefix + "_PumpEye", x + 160, y + 24, 12, FACE, OUTLINE, 2)
    line(prefix + "_Suction", x + 188, y + 24, x + 224, y + 24, 5, PIPE)
    polyline(prefix + "_Discharge", [(x + 160, y - 4), (x + 160, y - 34), (x + 205, y - 34)], 5, PIPE)
    valve(prefix + "_DischargeValve", x + 188, y - 34, 9)
    instrument(prefix + "_Gauge", x + 130, y - 45, x + 145, y + 4, "diag")


def vertical_tank(prefix: str, x: int, y: int, width: int, height: int) -> None:
    rect(prefix + "_Shell", x, y, width, height, PANEL, OUTLINE, 2)
    ellipse(prefix + "_Top", x + width // 2, y, width // 2, 10, FACE, OUTLINE, 2)
    ellipse(prefix + "_Bottom", x + width // 2, y + height, width // 2, 10, PANEL, OUTLINE, 2)
    line(prefix + "_Level", x + width - 10, y + 18, x + width - 10, y + height - 18, 3, SECONDARY)
    line(prefix + "_Nozzle", x + width // 2, y - 10, x + width // 2, y - 28, 4, PIPE)


def heat_exchanger(prefix: str, x: int, y: int, width: int, height: int) -> None:
    rect(prefix + "_Body", x, y, width, height, FACE, OUTLINE, 2)
    ellipse(prefix + "_LeftHead", x, y + height // 2, 12, height // 2, PANEL, OUTLINE, 2)
    ellipse(prefix + "_RightHead", x + width, y + height // 2, 12, height // 2, PANEL, OUTLINE, 2)
    for tube in range(1, 5):
        tube_y = y + tube * height // 5
        line(prefix + f"_Tube{tube}", x + 8, tube_y, x + width - 8, tube_y, 1, SECONDARY)
    line(prefix + "_Inlet", x + 28, y, x + 28, y - 22, 4, PIPE)
    line(prefix + "_Outlet", x + width - 28, y + height, x + width - 28, y + height + 22, 4, PIPE)


# Screen frame and ship/deck geometry.
rect("ScreenField", 40, 40, 1840, 1000, BG, "#C8C8C8", 1)
polyline("HullOutlineTop", [(120, 540), (265, 245), (1710, 95)], 4, OUTLINE)
polyline("HullOutlineBottom", [(120, 540), (265, 835), (1710, 985)], 4, OUTLINE)
line("HullStern", 1710, 95, 1710, 985, 4, OUTLINE)
polyline("InnerDeckTop", [(145, 540), (285, 280), (1645, 138)], 2, SECONDARY)
polyline("InnerDeckBottom", [(145, 540), (285, 800), (1645, 942)], 2, SECONDARY)

def upper_hull_y(x: int) -> int:
    return round(245 + (95 - 245) * (x - 265) / (1710 - 265))


def lower_hull_y(x: int) -> int:
    return round(835 + (985 - 835) * (x - 265) / (1710 - 265))


for index, bulkhead_x in enumerate((330, 470, 620, 790, 970, 1150, 1320, 1490, 1635), start=1):
    line(
        f"Bulkhead{index:02d}",
        bulkhead_x,
        upper_hull_y(bulkhead_x) + 20,
        bulkhead_x,
        lower_hull_y(bulkhead_x) - 20,
        2,
        SECONDARY,
    )

# Propeller shaft line and couplings.
line("Centerline", 125, 540, 1680, 540, 1, "#B5B5B5")
line("ShaftTop", 140, 530, 625, 530, 5, PIPE)
line("ShaftBottom", 140, 550, 625, 550, 5, PIPE)
rect("BowBearing", 185, 512, 42, 56, NEUTRAL, OUTLINE, 2)
circle("PropellerHub", 270, 540, 20, STOPPED, OUTLINE, 2)
polyline("PropellerBladeTop", [(270, 540), (315, 492), (342, 502), (304, 540)], 3, OUTLINE)
polyline("PropellerBladeBottom", [(270, 540), (315, 588), (342, 578), (304, 540)], 3, OUTLINE)
rect("ShaftBearing1", 405, 514, 34, 52, PANEL, OUTLINE, 2)
rect("ShaftBearing2", 520, 510, 40, 60, PANEL, OUTLINE, 2)
circle("FlexibleCouplingOuter", 590, 540, 32, NEUTRAL, OUTLINE, 2)
circle("FlexibleCouplingInner", 590, 540, 17, FACE, OUTLINE, 2)
instrument("ShaftSpeedInstrument", 455, 465, 455, 514, "right")

# Main engine and seven cylinders.
rect("EngineFoundation", 610, 360, 600, 360, PANEL, OUTLINE, 3)
rect("EngineBase", 635, 395, 550, 290, NEUTRAL, OUTLINE, 2)
rect("EngineUpperRail", 650, 375, 520, 38, FACE, OUTLINE, 2)
rect("EngineLowerRail", 650, 670, 520, 38, FACE, OUTLINE, 2)
rect("EngineCasing", 665, 425, 490, 225, PANEL, OUTLINE, 2)
rect("CylinderBank", 690, 480, 440, 115, FACE, OUTLINE, 2)
line("EngineHeaderTop", 680, 445, 1140, 445, 4, PIPE)
line("EngineHeaderBottom", 680, 630, 1140, 630, 4, PIPE)

for index, cylinder_x in enumerate((730, 790, 850, 910, 970, 1030, 1090), start=1):
    circle(f"Cylinder{index}_Flange", cylinder_x, 538, 27, STOPPED, OUTLINE, 2)
    circle(f"Cylinder{index}_Liner", cylinder_x, 538, 18, PANEL, OUTLINE, 2)
    circle(f"Cylinder{index}_Core", cylinder_x, 538, 6, FACE, OUTLINE, 1)
    rect(f"Cylinder{index}_Head", cylinder_x - 24, 335, 48, 45, PANEL, OUTLINE, 2)
    polyline(
        f"Cylinder{index}_Exhaust",
        [(cylinder_x, 335), (cylinder_x, 315), (1195, 315)],
        4,
        PIPE,
    )
    rect(f"Cylinder{index}_Foot", cylinder_x - 22, 705, 44, 25, PANEL, OUTLINE, 2)

# Turbocharger and upper auxiliaries.
circle("TurbochargerOuter", 1185, 255, 48, STOPPED, OUTLINE, 2)
circle("TurbochargerEye", 1185, 255, 20, FACE, OUTLINE, 2)
line("TurbochargerBladeV", 1185, 216, 1185, 294, 2, OUTLINE)
line("TurbochargerBladeH", 1146, 255, 1224, 255, 2, OUTLINE)
polyline("ExhaustCollector", [(1195, 315), (1245, 315), (1245, 255), (1233, 255)], 6, PIPE)
vertical_tank("LubeOilTank", 760, 185, 80, 105)
heat_exchanger("JacketWaterCooler", 875, 195, 180, 75)
vertical_tank("ExpansionTank", 1085, 175, 70, 115)
polyline("UpperCoolingPipe", [(800, 300), (800, 315), (875, 315), (875, 270)], 5, PIPE)
polyline("UpperReturnPipe", [(1027, 270), (1027, 300), (1120, 300), (1120, 290)], 5, PIPE)
valve("UpperCoolingValve", 842, 315, 10)
instrument("UpperPressureGauge", 930, 155, 930, 195, "diag")
instrument("ExpansionLevelGauge", 1150, 140, 1120, 175, "up")

# Lower service equipment.
heat_exchanger("LubeOilCooler", 760, 785, 180, 72)
vertical_tank("DayTank", 985, 765, 90, 125)
rect("FuelModule", 1110, 780, 145, 95, PANEL, OUTLINE, 2)
for module in range(4):
    circle(f"FuelModulePump{module + 1}", 1135 + module * 32, 832, 11, STOPPED, OUTLINE, 2)
    valve(f"FuelModuleValve{module + 1}", 1135 + module * 32, 796, 7)
polyline("LowerSupplyHeader", [(730, 745), (730, 821), (760, 821)], 5, PIPE)
polyline("LowerReturnHeader", [(940, 821), (970, 821), (970, 745)], 5, PIPE)
instrument("LubeOilPressure", 700, 770, 730, 780, "diag")
instrument("FuelPressure", 1275, 810, 1255, 810, "right")

# Starboard service manifold.
rect("ServiceManifoldBody", 1285, 300, 54, 485, PANEL, OUTLINE, 2)
line("ServiceManifoldHeader", 1312, 280, 1312, 805, 7, PIPE)
for index, port_y in enumerate((330, 380, 430, 480, 530, 580, 630, 680, 730, 780), start=1):
    circle(f"ManifoldPort{index}", 1312, port_y, 9, FACE, OUTLINE, 2)
for index, branch_y in enumerate((360, 540, 720), start=1):
    line(f"ManifoldBranch{index}", 1339, branch_y, 1400, branch_y, 5, PIPE)
    valve(f"ManifoldValve{index}", 1370, branch_y, 9)
instrument("ManifoldPressureTop", 1260, 345, 1285, 345, "right")
instrument("ManifoldPressureBottom", 1260, 695, 1285, 695, "right")

# Three realistic motor-pump skids.
motor_pump("CoolingWaterPump1", 1410, 330)
motor_pump("CoolingWaterPump2", 1410, 510)
motor_pump("CoolingWaterPump3", 1410, 690)
line("PumpSuctionHeader", 1634, 354, 1670, 354, 5, PIPE)
line("PumpSuctionHeader2", 1634, 534, 1670, 534, 5, PIPE)
line("PumpSuctionHeader3", 1634, 714, 1670, 714, 5, PIPE)
line("VerticalSuctionHeader", 1670, 310, 1670, 760, 6, PIPE)

# Control panels and local status instruments at the stern.
rect("MainControlPanel", 1480, 170, 165, 105, PANEL, OUTLINE, 2)
for row in range(2):
    for column in range(4):
        circle(
            f"ControlLamp_{row}_{column}",
            1510 + column * 34,
            202 + row * 38,
            8,
            FACE if (row + column) % 2 == 0 else NEUTRAL,
            OUTLINE,
            1,
        )
rect("LocalPanel", 1505, 820, 135, 90, PANEL, OUTLINE, 2)
circle("LocalSelector1", 1540, 855, 13, STOPPED, OUTLINE, 2)
circle("LocalSelector2", 1595, 855, 13, STOPPED, OUTLINE, 2)
line("LocalSelectorNeedle1", 1540, 855, 1548, 847, 2, OUTLINE)
line("LocalSelectorNeedle2", 1595, 855, 1595, 845, 2, OUTLINE)

# Professional walkway and access details.
line("WalkwayUpper", 620, 340, 1340, 340, 2, SECONDARY)
line("WalkwayLower", 620, 740, 1340, 740, 2, SECONDARY)
line("LadderLeft", 575, 390, 575, 475, 3, OUTLINE)
line("LadderRight", 590, 390, 590, 475, 3, OUTLINE)
for rung_y in range(400, 476, 15):
    line(f"LadderRung{rung_y}", 575, rung_y, 590, rung_y, 2, OUTLINE)

print(
    json.dumps(
        {
            "screenName": "Planta_Navio_ISA_Profissional",
            "screenWidth": SCREEN_W,
            "screenHeight": SCREEN_H,
            "screenBackColor": BG,
            "style": "Professional ISA-101 flat 2D machinery overview",
            "shapeCount": len(shapes),
            "shapes": shapes,
        },
        ensure_ascii=False,
        separators=(",", ":"),
    )
)
