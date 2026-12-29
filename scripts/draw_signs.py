#!/usr/bin/env python3
"""Draw road signs and markings as small SVG files: data/signs/svg/<code>.svg (markings: m<code>.svg).

Also the pictures drawn for single questions (data/signs/drawn/<code>-<id>.svg): a sign whose official picture shows
another value than the question (a speed limit with another number, a lane sign with other arrows). Which questions
show them: data/signs/variants.json ("drawn": true).

Every picture is built here from primitives; no third-party images are used.
Only a restricted SVG subset is written (see scripts/validate_signs.py), so that the app
can turn the files into WPF geometry without an SVG library.

Usage: python scripts/draw_signs.py
"""
from __future__ import annotations

import math
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from signs_common import DRAWN_DIR, SVG_DIR  # noqa: E402

RED = "#D52B1E"
BLUE = "#1F5AA6"
YEL = "#FFCC00"
BLK = "#1A1A1A"
WHT = "#FFFFFF"
GRAY = "#8A8A8A"
ROAD = "#5E6166"
FONT = 'font-family="Noto Sans" font-weight="700" text-anchor="middle"'


def svg(w, h, body):
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} {h}" width="{w}" height="{h}">'
            + "".join(body) + "</svg>\n")


def text(x, y, s, size, fill=BLK):
    return f'<text x="{x}" y="{y}" font-size="{size}" {FONT} fill="{fill}">{s}</text>'


def poly(points, fill, stroke=None, sw=0, join="round"):
    p = " ".join(f"{x:.2f},{y:.2f}" for x, y in points)
    st = f' stroke="{stroke}" stroke-width="{sw}" stroke-linejoin="{join}"' if stroke else ""
    return f'<polygon points="{p}" fill="{fill}"{st}/>'


def circle(r, fill, stroke=None, sw=0, cx=50, cy=50):
    st = f' stroke="{stroke}" stroke-width="{sw}"' if stroke else ""
    return f'<circle cx="{cx}" cy="{cy}" r="{r}" fill="{fill}"{st}/>'


def rect(x, y, w, h, fill, rx=0, stroke=None, sw=0, transform=None):
    st = f' stroke="{stroke}" stroke-width="{sw}"' if stroke else ""
    tr = f' transform="{transform}"' if transform else ""
    r = f' rx="{rx}"' if rx else ""
    return f'<rect x="{x}" y="{y}" width="{w}" height="{h}"{r} fill="{fill}"{st}{tr}/>'


def path(d, fill="none", stroke=None, sw=0, cap="butt", join="miter"):
    st = (f' stroke="{stroke}" stroke-width="{sw}" stroke-linecap="{cap}" stroke-linejoin="{join}"'
          if stroke else "")
    return f'<path d="{d}" fill="{fill}"{st}/>'


# ---------- sign bases ----------

def prohibit(*inner, fill=WHT):
    return svg(100, 100, [circle(48, WHT), circle(41.5, fill, RED, 11), *inner])


def mandatory(*inner):
    return svg(100, 100, [circle(48, WHT), circle(46, BLUE), *inner])


def warning(*inner):
    tri = [(50, 9), (93, 83), (7, 83)]
    return svg(100, 90, [poly([(50, 2), (99, 87), (1, 87)], WHT, WHT, 2), poly(tri, WHT, RED, 9), *inner])


def square_blue(*inner):
    return svg(100, 100, [rect(1, 1, 98, 98, BLUE, 6, WHT, 2), *inner])


def hatch(n, step, r, angle, width=1.4, color=BLK, cx=50, cy=50, half=None):
    """n parallel lines across a circle of radius r (or a square of half-size `half`), rotated by angle."""
    out = []
    for k in range(n):
        d = (k - (n - 1) / 2) * step
        L = half if half is not None else math.sqrt(max(r * r - d * d, 0))
        out.append(rect(cx + d - width / 2, cy - L, width, 2 * L, color, transform=f"rotate({angle} {cx} {cy})"))
    return out


def slash(color=RED, w=8, rev=False):
    # default: from the upper right to the lower left (3.18.1, 4.8); rev: from the upper left to the lower right (3.28)
    a = 45 if not rev else -45
    return rect(46 - w / 2 + 4, 10, w, 80, color, transform=f"rotate({a} 50 50)")


def arrow(length, shaft=9, head_w=24, head_l=20, color=WHT):
    """Upward arrow centred on x=0, tip at y=0, total length `length`, as a polygon point list."""
    s, hw = shaft / 2, head_w / 2
    return [(0, 0), (hw, head_l), (s, head_l), (s, length), (-s, length), (-s, head_l), (-hw, head_l)]


def place(points, dx, dy, angle=0):
    a = math.radians(angle)
    c, s = math.cos(a), math.sin(a)
    return [(dx + x * c - y * s, dy + x * s + y * c) for x, y in points]


def turn_arrow(direction, color=WHT, sw=9, y0=80, y1=40, x1=None, head=11):
    """Arrow going up from (50,y0) to (50,y1) then bending to the side; direction +1 right, -1 left."""
    x1 = x1 if x1 is not None else 50 + direction * 24
    d = f"M50 {y0} L50 {y1 + 10} Q50 {y1} {50 + direction * 10} {y1} L{x1 - direction * head:.1f} {y1}"
    tip = [(x1 + direction * 6, y1), (x1 - direction * head, y1 - head), (x1 - direction * head, y1 + head)]
    return [path(d, stroke=color, sw=sw), poly(tip, color)]


def up_arrow(x=50, y_tip=18, y_end=82, color=WHT, shaft=9, head_w=24, head_l=18):
    return poly(place(arrow(y_end - y_tip, shaft, head_w, head_l), x, y_tip), color)


SIGNS = {}


def sign(code):
    def deco(fn):
        SIGNS[code] = fn
        return fn
    return deco


# 1. Warning
@sign("1.30")
def s_1_30():
    return warning(rect(45.5, 30, 9, 30, BLK, 2), circle(5, BLK, cx=50, cy=70))


def crossbuck(double=False):
    body = [rect(0, 0, 100, 1, "none")]
    parts = []
    boards = [(4, 41, 92, 18, f"rotate({a} 50 50)") for a in (35, -35)]
    h = 100
    if double:
        h = 130
        boards += [(28, 101, 44, 18, f"rotate({a} 50 110)") for a in (35, -35)]
    # Red outlines first, white boards on top: where the boards cross there is no outline (review 20.12.2026).
    for x, y, w, hh, tr in boards:
        parts.append(rect(x - 2, y - 2, w + 4, hh + 4, RED, 4, transform=tr))
    for x, y, w, hh, tr in boards:
        parts.append(rect(x + 2, y + 2, w - 4, hh - 4, WHT, 0, transform=tr))
    return svg(100, h, body[1:] + parts)


@sign("1.3.1")
def s_1_3_1():
    return crossbuck()


def approach_board(stripes, mirror):
    body = [rect(1, 1, 38, 128, WHT, 2, BLK, 1)]
    ys = {3: [30, 65, 100], 2: [47, 82], 1: [65]}[stripes]
    for y in ys:
        body.append(rect(-6, y - 7, 52, 14, RED, transform=f"rotate({20 if mirror else -20} 20 {y})"))
    # clip-free: cover overflow with white frame
    body.append(path("M-10 -10 H50 V140 H-10 Z M1 1 V129 H39 V1 Z", fill=WHT))
    body.append(rect(1, 1, 38, 128, "none", 2, BLK, 1))
    return svg(40, 130, body)


for i, (n, m) in enumerate(((3, False), (2, False), (1, False), (3, True), (2, True), (1, True)), 1):
    SIGNS[f"1.4.{i}"] = (lambda n=n, m=m: approach_board(n, m))


def chevrons(dirs):
    body = [rect(1, 1, 158, 58, RED, 3)]
    xs = {"r": [30, 70, 110], "l": [18, 58, 98], "b": [35, 125]}[dirs]
    for x in xs:
        if dirs == "r":
            body.append(poly([(x, 12), (x + 22, 30), (x, 48), (x + 10, 48), (x + 32, 30), (x + 10, 12)], WHT))
        elif dirs == "l":
            body.append(poly([(x + 32, 12), (x + 10, 30), (x + 32, 48), (x + 22, 48), (x, 30), (x + 22, 12)], WHT))
    if dirs == "b":
        for x in (20, 46):
            body.append(poly([(x + 32, 12), (x + 10, 30), (x + 32, 48), (x + 22, 48), (x, 30), (x + 22, 12)], WHT))
        for x in (82, 108):
            body.append(poly([(x, 12), (x + 22, 30), (x, 48), (x + 10, 48), (x + 32, 30), (x + 10, 12)], WHT))
    return svg(160, 60, body)


SIGNS["1.31.1"] = lambda: chevrons("r")
SIGNS["1.31.2"] = lambda: chevrons("l")
SIGNS["1.31.3"] = lambda: chevrons("b")


# 2. Priority
def diamond(*inner):
    return svg(100, 100, [poly([(50, 1), (99, 50), (50, 99), (1, 50)], WHT, BLK, 1),
                          poly([(50, 14), (86, 50), (50, 86), (14, 50)], YEL), *inner])


@sign("2.1")
def s_2_1():
    return diamond()


@sign("2.2")
def s_2_2():
    # lines from lower left to upper right inside the yellow square (half-diagonal 36)
    return diamond(*hatch(5, 4.5, 0, 45, 1.6, half=24))


def secondary(branch):
    body = [rect(46, 30, 8, 50, BLK)]
    if branch == "cross":
        body.append(rect(30, 52, 40, 5, BLK))
    elif branch == "right":
        body.append(rect(50, 55, 20, 5, BLK))
    elif branch == "left":
        body.append(rect(30, 55, 20, 5, BLK))
    return warning(*body)


SIGNS["2.3.1"] = lambda: secondary("cross")
SIGNS["2.3.2"] = lambda: secondary("right")
SIGNS["2.3.3"] = lambda: secondary("left")


@sign("2.4")
def s_2_4():
    return svg(100, 90, [poly([(1, 3), (99, 3), (50, 88)], WHT, WHT, 2),
                         poly([(7, 7), (93, 7), (50, 81)], WHT, RED, 9)])


@sign("2.5")
def s_2_5():
    pts = [(50 + 48 * math.cos(math.radians(22.5 + 45 * k)), 50 + 48 * math.sin(math.radians(22.5 + 45 * k)))
           for k in range(8)]
    inner = [(50 + 44 * math.cos(math.radians(22.5 + 45 * k)), 50 + 44 * math.sin(math.radians(22.5 + 45 * k)))
             for k in range(8)]
    return svg(100, 100, [poly(pts, WHT), poly(inner, RED), text(50, 60, "STOP", 27, WHT)])


@sign("2.6")
def s_2_6():
    # Wide heads: the inner corner of each head almost reaches the other arrow (review 20.12.2026).
    return prohibit(poly(place(arrow(56, 8, 34, 17), 38, 78, 180), BLK),
                    poly(place(arrow(56, 8, 34, 17), 62, 22), RED))


@sign("2.7")
def s_2_7():
    return square_blue(poly(place(arrow(56, 8, 34, 17), 38, 78, 180), RED),
                       poly(place(arrow(56, 8, 34, 17), 62, 22), WHT))


# 3. Prohibitory
@sign("3.1")
def s_3_1():
    return svg(100, 100, [circle(48, WHT), circle(46, RED), rect(17, 42, 66, 16, WHT)])


@sign("3.2")
def s_3_2():
    return prohibit()


@sign("3.18.1")
def s_3_18_1():
    return prohibit(*turn_arrow(1, BLK, y0=82, y1=42), slash())


@sign("3.18.2")
def s_3_18_2():
    return prohibit(*turn_arrow(-1, BLK, y0=82, y1=42), slash())


@sign("3.19")
def s_3_19():
    d = "M62 82 L62 42 Q62 26 48 26 Q34 26 34 42 L34 58"
    return prohibit(path(d, stroke=BLK, sw=8), poly([(34, 70), (23, 54), (45, 54)], BLK), slash())


def number_sign(n, fill=WHT, color=BLK, size=40):
    return text(50, 50 + size * 0.36, n, size, color)


def car_rear(x, color):
    """A car seen from behind (3.20): x = its left edge; proportions measured on the official picture."""
    return [path(f"M{x + 3:.1f} 48.4 L{x + 6.2:.1f} 39.4 Q{x + 6.6:.1f} 38.3 {x + 7.8:.1f} 38.3 L{x + 22.4:.1f} 38.3 "
                 f"Q{x + 23.6:.1f} 38.3 {x + 24:.1f} 39.4 L{x + 27.2:.1f} 48.4", stroke=color, sw=1.8),
            rect(f"{x:.1f}", 47.4, 30.2, 10.7, color, rx=1.6),
            *[e for w in (1.9, 23) for e in (rect(f"{x + w:.1f}", 58.9, 5.4, 3.7, color),
                                              circle(2.7, color, cx=f"{x + w + 2.7:.1f}", cy=62.6))]]


@sign("3.20")
def s_3_20():
    # the ring is narrower than in the other prohibition signs, as on the official picture: both cars must fit
    return svg(100, 100, [circle(48, WHT), circle(43, WHT, RED, 8), *car_rear(16, RED), *car_rear(53.6, BLK)])


@sign("3.24")
def s_3_24():
    return prohibit(number_sign("40"))


@sign("3.25")
def s_3_25():
    return svg(100, 100, [circle(48, WHT), circle(46, WHT, BLK, 1.5), number_sign("40", color=GRAY),
                          *hatch(5, 4.5, 45, 45)])


@sign("3.27")
def s_3_27():
    return prohibit(slash(), slash(rev=True), fill=BLUE)


@sign("3.28")
def s_3_28():
    return prohibit(slash(rev=True), fill=BLUE)


@sign("3.29")
def s_3_29():
    return prohibit(rect(46, 28, 8, 44, WHT), slash(rev=True), fill=BLUE)


@sign("3.30")
def s_3_30():
    return prohibit(rect(39, 28, 8, 44, WHT), rect(53, 28, 8, 44, WHT), slash(rev=True), fill=BLUE)


@sign("3.31")
def s_3_31():
    return svg(100, 100, [circle(48, WHT), circle(46, WHT, BLK, 1.5), *hatch(5, 4.5, 45, 45)])


# 4. Mandatory
@sign("4.1.1")
def s_4_1_1():
    return mandatory(up_arrow())


@sign("4.1.2")
def s_4_1_2():
    return mandatory(*turn_arrow(1, y0=84, y1=44, x1=78))


@sign("4.1.3")
def s_4_1_3():
    return mandatory(*turn_arrow(-1, y0=84, y1=44, x1=22))


@sign("4.1.4")
def s_4_1_4():
    return mandatory(up_arrow(y_tip=14), *turn_arrow(1, y0=84, y1=54, x1=80))


@sign("4.1.5")
def s_4_1_5():
    return mandatory(up_arrow(y_tip=14), *turn_arrow(-1, y0=84, y1=54, x1=20))


@sign("4.1.6")
def s_4_1_6():
    d = "M50 84 L50 56 Q50 46 40 46 L30 46 M50 56 Q50 46 60 46 L70 46"
    return mandatory(path(d, stroke=WHT, sw=9), poly([(16, 46), (30, 35), (30, 57)], WHT),
                     poly([(84, 46), (70, 35), (70, 57)], WHT))


@sign("4.2.1")
def s_4_2_1():
    return mandatory(poly(place(arrow(60, 9, 24, 18), 72, 72, 135), WHT))


@sign("4.2.2")
def s_4_2_2():
    return mandatory(poly(place(arrow(60, 9, 24, 18), 28, 72, -135), WHT))


@sign("4.2.3")
def s_4_2_3():
    # two arrows from the top centre, down to the right and down to the left
    return mandatory(poly(place(arrow(46, 8, 20, 15), 76, 74, 150), WHT),
                     poly(place(arrow(46, 8, 20, 15), 24, 74, -150), WHT))


@sign("4.7")
def s_4_7():
    return mandatory(number_sign("30", color=WHT))


@sign("4.8")
def s_4_8():
    return mandatory(number_sign("30", color=WHT), slash())


# 5. Information
@sign("5.5")
def s_5_5():
    return square_blue(up_arrow(y_tip=14, y_end=86, shaft=14, head_w=36, head_l=24))


@sign("5.6")
def s_5_6():
    return square_blue(up_arrow(y_tip=14, y_end=86, shaft=14, head_w=36, head_l=24),
                       rect(46, -2, 8, 104, RED, transform="rotate(45 50 50)"))


def side_arrow(direction):
    a = 90 if direction > 0 else -90
    return svg(140, 70, [rect(1, 1, 138, 68, BLUE, 5, WHT, 2),
                         poly(place(arrow(100, 12, 32, 22), 70 + direction * 50, 35, a), WHT)])


SIGNS["5.7.1"] = lambda: side_arrow(1)
SIGNS["5.7.2"] = lambda: side_arrow(-1)


@sign("5.15")
def s_5_15():
    return square_blue(text(50, 77, "P", 72, WHT))


@sign("5.18.1")
def s_5_18_1():
    return square_blue(text(50, 64, "60", 44, WHT))


# ---------- markings (on a piece of road surface) ----------

MARKS = {}


def road(w=120, h=120, *body):
    return svg(w, h, [rect(0, 0, w, h, ROAD), *body])


def vline(x, w, color=WHT, dash=None, h=120):
    if not dash:
        return rect(x - w / 2, 0, w, h, color)
    on, off = dash
    out = []
    y = 4
    while y < h:
        out.append(rect(x - w / 2, y, w, min(on, h - y), color))
        y += on + off
    return "".join(out)


def mark(code):
    def deco(fn):
        MARKS[code] = fn
        return fn
    return deco


MARKS["1.1"] = lambda: road(120, 120, vline(60, 5))
MARKS["1.2"] = lambda: road(120, 120, vline(60, 12))
MARKS["1.3"] = lambda: road(120, 120, vline(54, 5), vline(66, 5))
MARKS["1.4"] = lambda: road(120, 120, rect(0, 0, 30, 120, "#B9B9B9"), vline(34, 6, YEL))
MARKS["1.5"] = lambda: road(120, 120, vline(60, 5, dash=(12, 30)))
MARKS["1.6"] = lambda: road(120, 120, vline(60, 5, dash=(24, 8)))
MARKS["1.7"] = lambda: road(120, 120, vline(60, 5, dash=(8, 8)))
MARKS["1.8"] = lambda: road(120, 120, vline(60, 12, dash=(12, 12)))
MARKS["1.11"] = lambda: road(120, 120, vline(54, 5), vline(66, 5, dash=(12, 30)))
MARKS["1.12"] = lambda: road(120, 120, rect(10, 54, 100, 14, WHT))
MARKS["1.13"] = lambda: road(120, 120, *[poly([(8 + 26 * k, 50), (30 + 26 * k, 50), (19 + 26 * k, 74)], WHT)
                                         for k in range(4)])
MARKS["1.14.1"] = lambda: road(120, 120, *[rect(14 + 20 * k, 20, 10, 80, WHT) for k in range(5)])
MARKS["1.21"] = lambda: road(120, 120, text(60, 76, "ТОҚТА", 26, WHT))


# ---------- pictures drawn for single questions (data/signs/variants.json, "drawn": true) ----------

VARIANTS = {}


def variant(code, vid):
    def deco(fn):
        VARIANTS[(code, vid)] = fn
        return fn
    return deco


def speed_limit(n):
    """3.24 with the question's number; three digits are set smaller so that they fit inside the ring."""
    return prohibit(number_sign(n, size=40 if len(n) < 3 else 31))


for _n in ("40", "70", "80", "100", "120"):
    VARIANTS[("3.24", f"speed-{_n}")] = (lambda n: lambda: speed_limit(n))(_n)


@variant("3.4", "no-mass")
def v_3_4_no_mass():
    """3.4 with no mass on the sign: a lorry facing left, as on the official picture, without the "8 т" label."""
    return prohibit(rect(39, 34, 39, 25, BLK, 2),
                    poly([(19, 60), (19, 48), (24, 40), (37, 40), (37, 60)], BLK, join="miter"),
                    poly([(22, 49), (26, 43), (34, 43), (34, 49)], WHT, join="miter"),
                    rect(19, 57, 60, 5, BLK),
                    circle(6, BLK, WHT, 1.6, cx=29, cy=63), circle(6, BLK, WHT, 1.6, cx=69, cy=63))


def lane_dashes(x, y0, y1, w=3, on=7, off=5):
    out, y = [], y0
    while y < y1:
        out.append(rect(x - w / 2, y, w, min(on, y1 - y), WHT))
        y += on + off
    return out


def bend(x, y0, y1, direction, reach, sw=9, head=11):
    """A white arrow going up from (x, y0) to y1 and bending to the side; its tip is `reach` px from the shaft."""
    tip_x = x + direction * reach
    d = (f"M{x} {y0} L{x} {y1 + 10} Q{x} {y1} {x + direction * 10} {y1} "
         f"L{tip_x - direction * head:.1f} {y1}")
    return [path(d, stroke=WHT, sw=sw), poly([(tip_x + direction * 6, y1), (tip_x - direction * head, y1 - head),
                                             (tip_x - direction * head, y1 + head)], WHT)]


@variant("5.8.1", "right-two-lanes")
def v_5_8_1_right_two_lanes():
    """5.8.1 for three lanes: straight; straight or right; right. Right turns are allowed from the two right lanes."""
    return svg(180, 100, [rect(1, 1, 178, 98, BLUE, 6, WHT, 2),
                          *lane_dashes(60, 62, 96), *lane_dashes(120, 62, 96),
                          up_arrow(x=30, y_tip=10, y_end=96),
                          up_arrow(x=90, y_tip=10, y_end=96), *bend(90, 66, 46, 1, 20),
                          *bend(150, 96, 44, 1, 17)])


@variant("5.8.2", "left-turn")
def v_5_8_2_left_turn():
    """5.8.2 over one lane with an arrow to the left (the official picture shows an arrow straight ahead)."""
    return square_blue(*lane_dashes(22, 50, 96), *lane_dashes(78, 50, 96), *bend(50, 96, 36, -1, 38))


@variant("5.21.1", "white-panel")
def v_5_21_1_white_panel():
    """5.21.1 with an object on a white panel (1-қосымша, 5-тарау: an object in this settlement)."""
    return svg(200, 80, [poly([(2, 2), (170, 2), (198, 40), (170, 78), (2, 78)], BLUE, WHT, 2, join="miter"),
                         rect(10, 14, 128, 52, WHT, 3),
                         text(74, 49, "ВОКЗАЛ", 24, BLK),
                         text(156, 50, "3", 26, WHT)])


# The symbol of sign 1.21, traced once from the official picture (data/signs/official/1.21.jpg, dark pixels inside
# the triangle, outlines simplified to 1.4 px): polygons in the pixel coordinates of that picture.
CHILDREN_121 = [
    "118,161 121,159 121,132 145,117 145,113 135,97 135,95 144,95 141,87 138,86 124,86 118,94 129,114 128,117 112,126 112,159",
    "71,161 85,138 100,129 99,124 90,110 103,88 101,83 95,84 78,114 84,128 78,131 65,154 65,159",
    "110,152 110,143 104,143 99,133 94,136 92,136 91,139 98,151",
    "150,144 167,134 163,126 150,131 145,122 136,126 145,143",
    "70,131 79,126 80,122 78,118 70,121 68,116 65,112 61,112 59,117 66,130",
    "114,120 122,106 116,98 111,109 108,108 101,103 97,103 94,105 94,109 108,119",
]
# the two heads, as circles (centre x, centre y, radius) in the same coordinates
HEADS_121 = [(77.0, 99.0, 8.5), (116.0, 79.5, 9.8)]


@variant("1.21", "children-transport")
def v_1_21_children_transport():
    """The "Балаларды тасымалдау" identification sign (Негізгі ережелер, 9): a yellow square with a red border one
    tenth of the side wide and the symbol of sign 1.21 in black (the children run to the left, as on sign 1.21)."""
    k, cx, cy = 0.62, 112.5, 115  # scale and the centre of the traced symbol (bbox 59..166 x 69..161)
    figs = []
    for pts in CHILDREN_121:
        xy = [tuple(map(float, p.split(","))) for p in pts.split()]
        figs.append(poly([(50 + (x - cx) * k, 50 + (y - cy) * k) for x, y in xy], BLK, join="miter"))
    for x, y, r in HEADS_121:
        figs.append(circle(round(r * k, 2), BLK, cx=round(50 + (x - cx) * k, 2), cy=round(50 + (y - cy) * k, 2)))
    return svg(100, 100, [rect(0, 0, 100, 100, RED), rect(10, 10, 80, 80, YEL), *figs])


def write_all():
    SVG_DIR.mkdir(parents=True, exist_ok=True)
    for f in SVG_DIR.glob("*.svg"):
        f.unlink()
    for code, fn in SIGNS.items():
        (SVG_DIR / f"{code}.svg").write_text(fn(), encoding="utf-8")
    for code, fn in MARKS.items():
        (SVG_DIR / f"m{code}.svg").write_text(fn(), encoding="utf-8")
    DRAWN_DIR.mkdir(parents=True, exist_ok=True)
    for f in DRAWN_DIR.glob("*.svg"):
        f.unlink()
    for (code, vid), fn in VARIANTS.items():
        (DRAWN_DIR / f"{code}-{vid}.svg").write_text(fn(), encoding="utf-8")
    print(f"signs: {len(SIGNS)}, markings: {len(MARKS)}, drawn for questions: {len(VARIANTS)}")


if __name__ == "__main__":
    write_all()
