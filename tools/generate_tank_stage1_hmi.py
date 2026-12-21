#!/usr/bin/env python3
"""Generate the native WinCC Unified HMI model for Tanque do Vitin, stage 1."""

from __future__ import annotations

import argparse
import html
import json
import sys
import unicodedata
from pathlib import Path
from typing import Any


ROOT = Path(__file__).resolve().parents[1]
SCREEN_NAME = "TQ0001_Etapa1"
SCREEN_WIDTH = 1280
SCREEN_HEIGHT = 800

BACKGROUND = "#E7EAEC"
HEADER = "#263746"
PANEL = "#F5F7F8"
INK = "#263238"
MUTED = "#60717C"
PIPE_OFF = "#63747E"
PIPE_ON = "#2A9D8F"
NORMAL = "#4FA86B"
WARNING = "#E6A23C"
ALARM = "#D64545"
WATER = "#4F9FC4"
OFF = "#A9B2B8"

Shape = dict[str, Any]


def rectangle(name: str, left: int, top: int, width: int, height: int, **style: Any) -> Shape:
    return {"type": "Rectangle", "name": name, "left": left, "top": top, "width": width, "height": height, **style}


def line(name: str, x1: int, y1: int, x2: int, y2: int, **style: Any) -> Shape:
    return {"type": "Line", "name": name, "x1": x1, "y1": y1, "x2": x2, "y2": y2, **style}


def polygon(name: str, points: list[tuple[int, int]], **style: Any) -> Shape:
    return {"type": "Polygon", "name": name, "points": [{"x": x, "y": y} for x, y in points], **style}


def polyline(name: str, points: list[tuple[int, int]], **style: Any) -> Shape:
    return {"type": "Polyline", "name": name, "points": [{"x": x, "y": y} for x, y in points], **style}


def circle(name: str, x: int, y: int, radius: int, **style: Any) -> Shape:
    return {"type": "Circle", "name": name, "centerX": x, "centerY": y, "radius": radius, **style}


def ellipse(name: str, x: int, y: int, radius_x: int, radius_y: int, **style: Any) -> Shape:
    return {"type": "Ellipse", "name": name, "centerX": x, "centerY": y, "radiusX": radius_x, "radiusY": radius_y, **style}


def text(name: str, value: str, left: int, top: int, width: int, height: int, size: float = 14.0, **style: Any) -> Shape:
    return {
        "type": "VectorText",
        "name": name,
        "text": value,
        "left": left,
        "top": top,
        "width": width,
        "height": height,
        "fontSize": size,
        **style,
    }


# A compact single-line technical alphabet. WinCC Unified V21 may reject
# non-empty static HmiText.Text values, so labels are rendered as
# editable native polylines. Coordinates use a 5 x 7 design grid.
STROKE_FONT: dict[str, list[list[tuple[float, float]]]] = {
    "A": [[(0, 7), (2.5, 0), (5, 7)], [(1, 4), (4, 4)]],
    "B": [[(0, 0), (0, 7), (3.4, 7), (5, 6), (5, 4.6), (3.5, 3.5), (0, 3.5), (3.5, 3.5), (5, 2.4), (5, 1), (3.4, 0), (0, 0)]],
    "C": [[(5, 1), (4, 0), (1, 0), (0, 1), (0, 6), (1, 7), (4, 7), (5, 6)]],
    "D": [[(0, 0), (0, 7), (3.2, 7), (5, 5.5), (5, 1.5), (3.2, 0), (0, 0)]],
    "E": [[(5, 0), (0, 0), (0, 7), (5, 7)], [(0, 3.5), (4, 3.5)]],
    "F": [[(5, 0), (0, 0), (0, 7)], [(0, 3.5), (4, 3.5)]],
    "G": [[(5, 1.2), (4, 0), (1, 0), (0, 1), (0, 6), (1, 7), (4, 7), (5, 6), (5, 4), (3, 4)]],
    "H": [[(0, 0), (0, 7)], [(5, 0), (5, 7)], [(0, 3.5), (5, 3.5)]],
    "I": [[(0, 0), (5, 0)], [(2.5, 0), (2.5, 7)], [(0, 7), (5, 7)]],
    "J": [[(0, 0), (5, 0), (5, 6), (4, 7), (1, 7), (0, 6)]],
    "K": [[(0, 0), (0, 7)], [(5, 0), (0, 3.7), (5, 7)]],
    "L": [[(0, 0), (0, 7), (5, 7)]],
    "M": [[(0, 7), (0, 0), (2.5, 3), (5, 0), (5, 7)]],
    "N": [[(0, 7), (0, 0), (5, 7), (5, 0)]],
    "O": [[(1, 0), (4, 0), (5, 1), (5, 6), (4, 7), (1, 7), (0, 6), (0, 1), (1, 0)]],
    "P": [[(0, 7), (0, 0), (3.5, 0), (5, 1.2), (5, 2.5), (3.5, 3.5), (0, 3.5)]],
    "Q": [[(1, 0), (4, 0), (5, 1), (5, 6), (4, 7), (1, 7), (0, 6), (0, 1), (1, 0)], [(3.2, 5.2), (5.5, 7.5)]],
    "R": [[(0, 7), (0, 0), (3.5, 0), (5, 1.2), (5, 2.5), (3.5, 3.5), (0, 3.5)], [(3, 3.5), (5, 7)]],
    "S": [[(5, 1), (4, 0), (1, 0), (0, 1), (0, 3), (1, 3.5), (4, 3.5), (5, 4), (5, 6), (4, 7), (1, 7), (0, 6)]],
    "T": [[(0, 0), (5, 0)], [(2.5, 0), (2.5, 7)]],
    "U": [[(0, 0), (0, 6), (1, 7), (4, 7), (5, 6), (5, 0)]],
    "V": [[(0, 0), (2.5, 7), (5, 0)]],
    "W": [[(0, 0), (1, 7), (2.5, 4), (4, 7), (5, 0)]],
    "X": [[(0, 0), (5, 7)], [(5, 0), (0, 7)]],
    "Y": [[(0, 0), (2.5, 3.5), (5, 0)], [(2.5, 3.5), (2.5, 7)]],
    "Z": [[(0, 0), (5, 0), (0, 7), (5, 7)]],
    "0": [[(1, 0), (4, 0), (5, 1), (5, 6), (4, 7), (1, 7), (0, 6), (0, 1), (1, 0)], [(1, 6), (4, 1)]],
    "1": [[(1, 1), (2.5, 0), (2.5, 7)], [(0.5, 7), (4.5, 7)]],
    "2": [[(0, 1), (1, 0), (4, 0), (5, 1), (5, 3), (0, 7), (5, 7)]],
    "3": [[(0, 0), (5, 0), (3, 3.5), (5, 4.5), (5, 6), (4, 7), (0, 7)]],
    "4": [[(4, 7), (4, 0), (0, 5), (5, 5)]],
    "5": [[(5, 0), (0, 0), (0, 3.5), (4, 3.5), (5, 4.5), (5, 6), (4, 7), (0, 7)]],
    "6": [[(5, 1), (4, 0), (1, 0), (0, 1), (0, 6), (1, 7), (4, 7), (5, 6), (5, 4.5), (4, 3.5), (0, 3.5)]],
    "7": [[(0, 0), (5, 0), (1, 7)]],
    "8": [[(1, 0), (4, 0), (5, 1), (5, 2.5), (4, 3.5), (1, 3.5), (0, 2.5), (0, 1), (1, 0), (4, 3.5), (5, 4.5), (5, 6), (4, 7), (1, 7), (0, 6), (0, 4.5), (1, 3.5)]],
    "9": [[(5, 3.5), (1, 3.5), (0, 2.5), (0, 1), (1, 0), (4, 0), (5, 1), (5, 6), (4, 7), (1, 7), (0, 6)]],
    "-": [[(0, 3.5), (5, 3.5)]],
    "_": [[(0, 7), (5, 7)]],
    "/": [[(0, 7), (5, 0)]],
    "\\": [[(0, 0), (5, 7)]],
    "|": [[(2.5, 0), (2.5, 7)]],
    ".": [[(2.3, 7), (2.8, 7)]],
    ",": [[(3, 6.5), (2, 7.8)]],
    ":": [[(2.3, 2), (2.8, 2)], [(2.3, 6), (2.8, 6)]],
    "(": [[(4, 0), (2, 1), (1, 3.5), (2, 6), (4, 7)]],
    ")": [[(1, 0), (3, 1), (4, 3.5), (3, 6), (1, 7)]],
    "%": [[(0, 7), (5, 0)], [(0, 1), (1, 0), (2, 1), (1, 2), (0, 1)], [(3, 6), (4, 5), (5, 6), (4, 7), (3, 6)]],
    "=": [[(0, 2.5), (5, 2.5)], [(0, 5), (5, 5)]],
    ">": [[(0, 1), (5, 3.5), (0, 6)]],
    "<": [[(5, 1), (0, 3.5), (5, 6)]],
    "+": [[(0, 3.5), (5, 3.5)], [(2.5, 1), (2.5, 6)]],
    "?": [[(0, 1), (1, 0), (4, 0), (5, 1), (5, 2.5), (2.5, 4), (2.5, 5)], [(2.3, 7), (2.8, 7)]],
}


def normalize_label(value: str) -> str:
    replacements = {"≥": ">=", "≤": "<=", "·": "|", "³": "3", "²": "2"}
    for source, target in replacements.items():
        value = value.replace(source, target)
    return "".join(
        character
        for character in unicodedata.normalize("NFKD", value.upper())
        if not unicodedata.combining(character)
    )


def expand_vector_text(spec: Shape) -> list[Shape]:
    lines = normalize_label(str(spec.get("text", ""))).splitlines() or [""]
    requested_size = float(spec.get("fontSize", 14.0))
    line_height = requested_size * 1.28
    glyph_advance_units = 6.3
    widest = max((len(line_value) for line_value in lines), default=0)
    scale = requested_size / 7.0
    if widest > 0:
        scale = min(scale, float(spec["width"]) / (widest * glyph_advance_units))
    stroke_width = 2 if spec.get("fontWeight") == "Bold" and scale >= 1.5 else 1
    color = spec.get("foreColor", INK)
    horizontal = spec.get("horizontalAlignment", "Left")
    output: list[Shape] = []
    sequence = 0

    for line_index, line_value in enumerate(lines):
        line_width = len(line_value) * glyph_advance_units * scale
        if horizontal == "Center":
            origin_x = float(spec["left"]) + (float(spec["width"]) - line_width) / 2.0
        elif horizontal == "Right":
            origin_x = float(spec["left"]) + float(spec["width"]) - line_width
        else:
            origin_x = float(spec["left"])
        origin_y = float(spec["top"]) + line_index * line_height

        for char_index, character in enumerate(line_value):
            if character == " ":
                continue
            strokes = STROKE_FONT.get(character, STROKE_FONT["?"])
            for stroke_index, stroke in enumerate(strokes):
                points: list[tuple[int, int]] = []
                for x, y in stroke:
                    point = (
                        int(round(origin_x + char_index * glyph_advance_units * scale + x * scale)),
                        int(round(origin_y + y * scale)),
                    )
                    if not points or point != points[-1]:
                        points.append(point)
                if len(points) == 1:
                    points.append((points[0][0] + 1, points[0][1]))
                output.append(
                    polyline(
                        f'{spec["name"]}_V{sequence:03d}',
                        points,
                        lineColor=color,
                        lineWidth=stroke_width,
                    )
                )
                sequence += 1
    return output


def io_field(name: str, tag: str, left: int, top: int, width: int, height: int = 30) -> Shape:
    return {
        "type": "IOField",
        "name": name,
        "text": tag,
        "left": left,
        "top": top,
        "width": width,
        "height": height,
        "fontSize": 14.0,
        "fontWeight": "Normal",
        "foreColor": INK,
        "backColor": "#FFFFFF",
        "borderColor": "#82919A",
        "borderWidth": 1,
    }


def label_pair(shapes: list[Shape], prefix: str, code: str, x: int, y: int) -> None:
    shapes.append(circle(prefix + "_Bubble", x, y, 34, borderColor=INK, backColor="#F9FAFB", borderWidth=2))
    shapes.append(line(prefix + "_Divider", x - 30, y, x + 30, y, lineColor=INK, lineWidth=1))
    shapes.append(text(prefix + "_Top", code[:2], x - 29, y - 26, 58, 24, 13, foreColor=INK, fontWeight="Bold", horizontalAlignment="Center"))
    shapes.append(text(prefix + "_Bottom", code[2:], x - 31, y + 3, 62, 24, 11, foreColor=INK, fontWeight="Normal", horizontalAlignment="Center"))


def bool_tag(name: str, initial: bool) -> dict[str, Any]:
    return {"name": name, "dataType": "Bool", "boolValue": initial}


def int_tag(name: str, initial: int) -> dict[str, Any]:
    return {"name": name, "dataType": "DInt", "intValue": initial}


def color_dyn(shape: str, prop: str, tag: str, off: str, on: str) -> dict[str, Any]:
    return {"shapeName": shape, "propertyName": prop, "tagName": tag, "valueToColor": {"0": off, "1": on}}


def direct_dyn(shape: str, prop: str, tag: str) -> dict[str, Any]:
    return {"shapeName": shape, "propertyName": prop, "tagName": tag, "valueToColor": {}}


def build_model() -> dict[str, Any]:
    shapes: list[Shape] = []
    dynamics: list[dict[str, Any]] = []

    # Screen frame and section panels.
    shapes.extend(
        [
            rectangle("Header", 0, 0, 1280, 64, borderColor=HEADER, backColor=HEADER, borderWidth=1),
            text("Title", "TQ-0001 | CONTROLE DE NÍVEL E TRANSFERÊNCIA", 24, 10, 820, 35, 24, foreColor="#FFFFFF", fontWeight="Bold"),
            text("Subtitle", "TANQUE DO VITIN · ETAPA 1", 910, 18, 340, 28, 15, foreColor="#C8D6DF", fontWeight="Normal", horizontalAlignment="Right"),
            rectangle("LeftPanel", 18, 82, 252, 646, borderColor="#AEB8BE", backColor=PANEL, borderWidth=1),
            rectangle("ProcessPanel", 288, 82, 974, 490, borderColor="#AEB8BE", backColor="#F7F8F8", borderWidth=1),
            rectangle("OperatorPanel", 288, 588, 974, 140, borderColor="#AEB8BE", backColor=PANEL, borderWidth=1),
            rectangle("Footer", 0, 750, 1280, 50, borderColor=HEADER, backColor=HEADER, borderWidth=1),
            text("FooterText", "SIMULAÇÃO INTERNA · CORES DE ALARME RESERVADAS PARA CONDIÇÕES ANORMAIS", 24, 763, 900, 24, 13, foreColor="#D8E1E6", fontWeight="Normal"),
            text("FooterStage", "ESCOPO: ETAPA 1", 1030, 763, 220, 24, 13, foreColor="#8FD3C7", fontWeight="Bold", horizontalAlignment="Right"),
        ]
    )

    # Operating state tiles.
    shapes.append(text("ModeHeading", "ESTADO OPERACIONAL", 34, 96, 220, 28, 16, foreColor=INK, fontWeight="Bold"))
    for name, caption, tag, top, on_color in [
        ("ModeProduction", "PRODUÇÃO", "HMI_Production", 132, NORMAL),
        ("ModeStandby", "STANDBY", "HMI_Standby", 174, WARNING),
        ("PumpPermissive", "PERMISSIVO BOMBA", "PumpPermissive", 216, PIPE_ON),
    ]:
        shapes.append(rectangle(name, 34, top, 220, 32, borderColor="#75858F", backColor=OFF, borderWidth=1))
        shapes.append(text(name + "Text", caption, 44, top + 6, 200, 22, 13, foreColor=INK, fontWeight="Bold", horizontalAlignment="Center"))
        dynamics.append(color_dyn(name, "BackColor", tag, OFF, on_color))

    shapes.append(line("LeftDivider1", 34, 264, 254, 264, lineColor="#C1C9CE", lineWidth=1))
    shapes.append(text("AlarmHeading", "ALARMES", 34, 278, 220, 28, 16, foreColor=INK, fontWeight="Bold"))
    alarm_rows = [
        ("FAH0001", "FAH-0001  ≥ 450 m³/h", ALARM),
        ("FALL0001", "FALL-0001  ≤ 50 m³/h", ALARM),
        ("LAHH0001", "LAHH-0001  ≥ 95%", ALARM),
        ("LAH0001", "LAH-0001  ≥ 90%", WARNING),
        ("LAL0001", "LAL-0001  ≤ 20%", WARNING),
        ("LALL0001", "LALL-0001  ≤ 10%", ALARM),
    ]
    for index, (tag, caption, color) in enumerate(alarm_rows):
        y = 322 + index * 39
        lamp = "Lamp_" + tag
        shapes.append(circle(lamp, 50, y + 12, 9, borderColor="#4D5B63", backColor=OFF, borderWidth=1))
        shapes.append(text("Label_" + tag, caption, 68, y, 178, 26, 12, foreColor=INK, fontWeight="Normal"))
        dynamics.append(color_dyn(lamp, "BackColor", tag, OFF, color))

    shapes.append(line("LeftDivider2", 34, 566, 254, 566, lineColor="#C1C9CE", lineWidth=1))
    shapes.append(text("InterlockHeading", "INTERTRAVAMENTOS", 34, 580, 220, 28, 16, foreColor=INK, fontWeight="Bold"))
    for index, (tag, caption) in enumerate(
        [
            ("FC1_Interlock", "FC-0001 BLOQUEADO"),
            ("FC2_ForcedManual", "FC-0002 MANUAL FORÇADO"),
            ("PumpTrip", "TRIP BBA-0001"),
            ("XSTrip", "TRIP XS/SV-0001"),
        ]
    ):
        y = 618 + index * 25
        lamp = "Lamp_" + tag
        shapes.append(circle(lamp, 46, y + 8, 7, borderColor="#4D5B63", backColor=OFF, borderWidth=1))
        shapes.append(text("Label_" + tag, caption, 62, y, 186, 22, 11, foreColor=INK, fontWeight="Normal"))
        dynamics.append(color_dyn(lamp, "BackColor", tag, OFF, ALARM if "Trip" in tag or tag == "XSTrip" else WARNING))

    # Main process drawing.
    shapes.append(text("ProcessHeading", "FLUXO DE PROCESSO · TQ-0001 (100 m³)", 310, 96, 500, 28, 17, foreColor=INK, fontWeight="Bold"))
    shapes.append(text("FeedLabel", "ALIMENTAÇÃO", 310, 286, 118, 22, 12, foreColor=MUTED, fontWeight="Normal"))
    shapes.append(polygon("FeedArrow", [(304, 320), (322, 310), (322, 330)], borderColor=PIPE_OFF, backColor=PIPE_OFF, borderWidth=1))
    shapes.append(line("PipeIn_A", 322, 320, 486, 320, lineColor=PIPE_OFF, lineWidth=5))
    shapes.append(line("PipeIn_B", 530, 320, 610, 320, lineColor=PIPE_OFF, lineWidth=5))
    dynamics.extend(
        [
            color_dyn("PipeIn_A", "LineColor", "FV0001_Open", PIPE_OFF, PIPE_ON),
            color_dyn("PipeIn_B", "LineColor", "FV0001_Open", PIPE_OFF, PIPE_ON),
        ]
    )

    label_pair(shapes, "FT0001", "FT0001", 386, 222)
    shapes.append(line("FT0001_Stem", 386, 256, 386, 316, lineColor=INK, lineWidth=1))
    label_pair(shapes, "FC0001", "FC0001", 508, 152)
    shapes.append(line("FC0001_Control", 508, 186, 508, 294, lineColor="#667780", lineWidth=1))
    shapes.append(polygon("FV0001_Left", [(486, 302), (508, 320), (486, 338)], borderColor=INK, backColor=OFF, borderWidth=2))
    shapes.append(polygon("FV0001_Right", [(530, 302), (508, 320), (530, 338)], borderColor=INK, backColor=OFF, borderWidth=2))
    shapes.append(line("FV0001_Stem", 508, 294, 508, 302, lineColor=INK, lineWidth=2))
    shapes.append(text("FV0001_Label", "FV-0001", 466, 348, 86, 22, 12, foreColor=INK, fontWeight="Bold", horizontalAlignment="Center"))
    dynamics.extend(
        [
            color_dyn("FV0001_Left", "BackColor", "FV0001_Open", OFF, PIPE_ON),
            color_dyn("FV0001_Right", "BackColor", "FV0001_Open", OFF, PIPE_ON),
        ]
    )

    # Native tank with animated fill level.
    shapes.append(
        rectangle(
            "Tank_LevelBody",
            610,
            192,
            238,
            306,
            borderColor="#455A64",
            backColor="#EDF1F3",
            alternateBackColor=WATER,
            borderWidth=3,
            showFillLevel=True,
            fillLevel=65,
            fillDirection="BottomToTop",
        )
    )
    shapes.append(ellipse("Tank_Top", 729, 192, 119, 20, borderColor="#455A64", backColor="#E7ECEF", borderWidth=3))
    shapes.append(ellipse("Tank_Bottom", 729, 498, 119, 20, borderColor="#455A64", backColor="#DDE4E8", borderWidth=3))
    shapes.append(text("Tank_Tag", "TQ-0001", 648, 255, 162, 34, 22, foreColor=INK, fontWeight="Bold", horizontalAlignment="Center"))
    shapes.append(text("Tank_Capacity", "CAPACIDADE 100 m³", 648, 288, 162, 24, 12, foreColor=MUTED, fontWeight="Normal", horizontalAlignment="Center"))
    shapes.append(text("Tank_LevelCaption", "NÍVEL", 661, 388, 72, 24, 12, foreColor=INK, fontWeight="Bold"))
    shapes.append(io_field("Tank_LevelValue", "LevelPercent", 733, 384, 74, 30))
    shapes.append(text("Tank_LevelUnit", "%", 812, 390, 25, 22, 12, foreColor=INK, fontWeight="Bold"))
    dynamics.append(direct_dyn("Tank_LevelBody", "FillLevel", "LevelPercent"))

    label_pair(shapes, "LT0001", "LT0001", 572, 152)
    shapes.append(line("LT0001_Impulse", 598, 174, 628, 198, lineColor=INK, lineWidth=1))

    # Outlet pump, flow control and shutdown valve.
    shapes.append(line("PipeOut_A", 848, 320, 893, 320, lineColor=PIPE_OFF, lineWidth=5))
    shapes.append(line("PipeOut_B", 963, 320, 1134, 320, lineColor=PIPE_OFF, lineWidth=5))
    shapes.append(line("PipeOut_C", 1178, 320, 1232, 320, lineColor=PIPE_OFF, lineWidth=5))
    for pipe_name in ["PipeOut_A", "PipeOut_B", "PipeOut_C"]:
        dynamics.append(color_dyn(pipe_name, "LineColor", "BBA0001_Run", PIPE_OFF, PIPE_ON))

    shapes.append(circle("BBA0001_Body", 928, 320, 35, borderColor=INK, backColor=OFF, borderWidth=3))
    shapes.append(polygon("BBA0001_Impeller", [(915, 300), (949, 320), (915, 340)], borderColor=INK, backColor="#E5EAED", borderWidth=2))
    shapes.append(line("BBA0001_Base", 895, 360, 961, 360, lineColor=INK, lineWidth=3))
    shapes.append(text("BBA0001_Label", "BBA-0001", 882, 371, 92, 24, 12, foreColor=INK, fontWeight="Bold", horizontalAlignment="Center"))
    dynamics.extend(
        [
            color_dyn("BBA0001_Body", "BackColor", "BBA0001_Run", OFF, NORMAL),
            color_dyn("BBA0001_Impeller", "BackColor", "BBA0001_Run", "#E5EAED", "#BFE3C9"),
        ]
    )

    label_pair(shapes, "FT0002", "FT0002", 1014, 222)
    shapes.append(line("FT0002_Stem", 1014, 256, 1014, 316, lineColor=INK, lineWidth=1))
    label_pair(shapes, "FC0002", "FC0002", 1088, 152)
    shapes.append(line("FC0002_Control", 1088, 186, 928, 278, lineColor="#667780", lineWidth=1))

    shapes.append(polygon("SV0001_Left", [(1134, 302), (1156, 320), (1134, 338)], borderColor=INK, backColor=OFF, borderWidth=2))
    shapes.append(polygon("SV0001_Right", [(1178, 302), (1156, 320), (1178, 338)], borderColor=INK, backColor=OFF, borderWidth=2))
    shapes.append(line("SV0001_Stem", 1156, 288, 1156, 302, lineColor=INK, lineWidth=2))
    shapes.append(text("SV0001_Label", "XS/SV-0001", 1108, 366, 104, 22, 12, foreColor=INK, fontWeight="Bold", horizontalAlignment="Center"))
    dynamics.extend(
        [
            color_dyn("SV0001_Left", "BackColor", "SV0001_Open", OFF, PIPE_ON),
            color_dyn("SV0001_Right", "BackColor", "SV0001_Open", OFF, PIPE_ON),
        ]
    )

    shapes.append(circle("Lamp_ZSH0001", 1136, 276, 8, borderColor=INK, backColor=OFF, borderWidth=1))
    shapes.append(text("Label_ZSH0001", "ZSH", 1100, 267, 30, 20, 10, foreColor=INK, fontWeight="Bold", horizontalAlignment="Right"))
    shapes.append(circle("Lamp_ZSL0001", 1176, 276, 8, borderColor=INK, backColor=OFF, borderWidth=1))
    shapes.append(text("Label_ZSL0001", "ZSL", 1187, 267, 35, 20, 10, foreColor=INK, fontWeight="Bold"))
    dynamics.extend(
        [
            color_dyn("Lamp_ZSH0001", "BackColor", "ZSH0001", OFF, NORMAL),
            color_dyn("Lamp_ZSL0001", "BackColor", "ZSL0001", OFF, NORMAL),
        ]
    )
    shapes.append(polygon("OutletArrow", [(1232, 310), (1250, 320), (1232, 330)], borderColor=PIPE_OFF, backColor=PIPE_OFF, borderWidth=1))
    shapes.append(text("Destination", "PARA TQ-0002\n(LIMITE DA ETAPA 1)", 1090, 405, 156, 45, 11, foreColor=MUTED, fontWeight="Normal", horizontalAlignment="Center"))

    # Live values and setpoints.
    shapes.append(text("OperatorHeading", "VARIÁVEIS E AJUSTES DE OPERAÇÃO", 306, 600, 420, 28, 16, foreColor=INK, fontWeight="Bold"))
    fields = [
        ("PV_FT1", "VAZÃO ENTRADA", "FT0001_m3h", "m³/h", 310),
        ("PV_FT2", "VAZÃO SAÍDA", "FT0002_m3h", "m³/h", 500),
        ("SP_Level", "SP PARTIDA BOMBA", "LevelSPPercent", "%", 690),
        ("SP_Flow", "SP FC-0002", "FlowSP_m3h", "m³/h", 880),
        ("PV_Speed", "VELOCIDADE BOMBA", "PumpSpeedPercent", "%", 1070),
    ]
    for prefix, caption, tag, unit, x in fields:
        shapes.append(text(prefix + "Label", caption, x, 638, 170, 20, 11, foreColor=MUTED, fontWeight="Bold", horizontalAlignment="Center"))
        shapes.append(io_field(prefix + "Value", tag, x + 20, 664, 105, 34))
        shapes.append(text(prefix + "Unit", unit, x + 130, 672, 45, 20, 11, foreColor=INK, fontWeight="Normal"))

    tags = [
        bool_tag("HMI_Production", True),
        bool_tag("HMI_Standby", False),
        bool_tag("PumpPermissive", True),
        bool_tag("FV0001_Open", True),
        bool_tag("BBA0001_Run", True),
        bool_tag("SV0001_Open", True),
        bool_tag("ZSH0001", True),
        bool_tag("ZSL0001", False),
        bool_tag("FAH0001", False),
        bool_tag("FALL0001", False),
        bool_tag("LAHH0001", False),
        bool_tag("LAH0001", False),
        bool_tag("LAL0001", False),
        bool_tag("LALL0001", False),
        bool_tag("FC1_Interlock", False),
        bool_tag("FC2_ForcedManual", False),
        bool_tag("PumpTrip", False),
        bool_tag("XSTrip", False),
        int_tag("LevelPercent", 65),
        int_tag("FT0001_m3h", 260),
        int_tag("FT0002_m3h", 250),
        int_tag("LevelSPPercent", 70),
        int_tag("FlowSP_m3h", 250),
        int_tag("PumpSpeedPercent", 50),
    ]

    expanded_shapes: list[Shape] = []
    for shape in shapes:
        if shape["type"] == "VectorText":
            expanded_shapes.extend(expand_vector_text(shape))
        else:
            expanded_shapes.append(shape)
    shapes = expanded_shapes

    names = [shape["name"] for shape in shapes]
    if len(names) != len(set(names)):
        raise ValueError("Generated duplicate WinCC object names")

    return {
        "screenName": SCREEN_NAME,
        "screenWidth": SCREEN_WIDTH,
        "screenHeight": SCREEN_HEIGHT,
        "screenBackColor": BACKGROUND,
        "shapes": shapes,
        "tags": tags,
        "dynamizations": dynamics,
    }


def write_preview(path: Path, model: dict[str, Any]) -> None:
    chunks = [
        f'<svg xmlns="http://www.w3.org/2000/svg" width="{SCREEN_WIDTH}" height="{SCREEN_HEIGHT}" viewBox="0 0 {SCREEN_WIDTH} {SCREEN_HEIGHT}">',
        f'<rect width="100%" height="100%" fill="{BACKGROUND}"/>',
    ]
    for shape in model["shapes"]:
        kind = shape["type"]
        stroke = shape.get("borderColor", shape.get("lineColor", "none"))
        fill = shape.get("backColor", "none")
        width = shape.get("borderWidth", shape.get("lineWidth", 1))
        if kind == "Rectangle" or kind == "IOField":
            chunks.append(f'<rect x="{shape["left"]}" y="{shape["top"]}" width="{shape["width"]}" height="{shape["height"]}" fill="{fill}" stroke="{stroke}" stroke-width="{width}"/>')
        elif kind == "Line":
            chunks.append(f'<line x1="{shape["x1"]}" y1="{shape["y1"]}" x2="{shape["x2"]}" y2="{shape["y2"]}" stroke="{stroke}" stroke-width="{width}"/>')
        elif kind == "Circle":
            chunks.append(f'<circle cx="{shape["centerX"]}" cy="{shape["centerY"]}" r="{shape["radius"]}" fill="{fill}" stroke="{stroke}" stroke-width="{width}"/>')
        elif kind == "Ellipse":
            chunks.append(f'<ellipse cx="{shape["centerX"]}" cy="{shape["centerY"]}" rx="{shape["radiusX"]}" ry="{shape["radiusY"]}" fill="{fill}" stroke="{stroke}" stroke-width="{width}"/>')
        elif kind == "Polygon":
            points = " ".join(f'{point["x"]},{point["y"]}' for point in shape["points"])
            chunks.append(f'<polygon points="{points}" fill="{fill}" stroke="{stroke}" stroke-width="{width}"/>')
        elif kind == "Polyline":
            points = " ".join(f'{point["x"]},{point["y"]}' for point in shape["points"])
            chunks.append(f'<polyline points="{points}" fill="none" stroke="{stroke}" stroke-width="{width}" stroke-linecap="round" stroke-linejoin="round"/>')
        elif kind == "Text":
            anchor = {"Center": "middle", "Right": "end"}.get(shape.get("horizontalAlignment"), "start")
            x = shape["left"] + (shape["width"] // 2 if anchor == "middle" else shape["width"] if anchor == "end" else 0)
            y = shape["top"] + float(shape.get("fontSize", 14))
            value = html.escape(shape.get("text", "")).replace("\n", " ")
            chunks.append(f'<text x="{x}" y="{y}" fill="{shape.get("foreColor", INK)}" font-family="Arial" font-size="{shape.get("fontSize", 14)}" font-weight="{shape.get("fontWeight", "Normal")}" text-anchor="{anchor}">{value}</text>')
    chunks.append("</svg>")
    path.write_text("\n".join(chunks), encoding="utf-8")


def main() -> None:
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser()
    parser.add_argument("--preview", type=Path)
    args = parser.parse_args()
    model = build_model()
    if args.preview:
        args.preview.parent.mkdir(parents=True, exist_ok=True)
        write_preview(args.preview, model)
    print(json.dumps(model, ensure_ascii=False, separators=(",", ":")))


if __name__ == "__main__":
    main()
