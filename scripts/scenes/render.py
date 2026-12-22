"""Scene JSON (format 1, scene.schema.json) -> SVG.

Only the SVG subset read by the app (app/src/PddTest.Core/Signs/SvgLite.cs): svg, g, rect, circle,
polygon, path (M L Q C Z), text; #RRGGBB colours; translate/rotate/scale transforms. No dashes, no
opacity, no gradients: dashed lines are separate segments. The output is deterministic (numbers
rounded to 0.01) so CI can compare it with the committed files.

Top view, metres, origin in the middle of the junction, x east, y north; 10 px per metre.
"""
from __future__ import annotations

import math
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent.parent
SIGN_SVG_DIR = ROOT / "data" / "signs" / "svg"

PX = 10.0            # px per metre
LANE = 3.5           # lane width, m
WALK = 2.5           # sidewalk width, m
FAR = 160.0          # arms are drawn this far, the viewBox clips them
STRAIGHT_END = 8.0   # movement arrows end this far beyond the junction (straight on)
TURN_END = 4.0       # ... and after a turn: shorter, drawn above the straight ones

ARMS = ["N", "E", "S", "W"]
U = {"N": (0.0, 1.0), "E": (1.0, 0.0), "S": (0.0, -1.0), "W": (-1.0, 0.0)}   # outward
OPP = {"N": "S", "S": "N", "E": "W", "W": "E"}
HEADING_DEG = {"N": 0, "E": 90, "S": 180, "W": 270}                         # SVG rotate of "up"

C = {
    "grass": "#DCE8D2", "walk": "#EFEFEA", "kerb": "#B9BDB4", "asphalt": "#6E737A", "mark": "#FFFFFF",
    "rail": "#D5D9DD", "sleeper": "#7B5E4F", "outline": "#1A1A1A", "glass": "#263238", "you": "#FFD600",
    "amber": "#FF9800", "lamp_off": "#4A4A4A", "housing": "#212121", "red": "#FF1744", "yellow": "#FFD600",
    "green": "#00E676", "blue_beacon": "#1565C0", "red_beacon": "#E53935", "person": "#6A1B9A",
    "controller": "#283593", "label_bg": "#FFFFFF", "label_fg": "#111111",
}
BODY = {"red": "#D32F2F", "blue": "#1E63D6", "green": "#2E7D32", "yellow": "#F9C80E", "white": "#FAFAFA",
        "gray": "#90A4AE", "orange": "#EF6C00", "black": "#263238"}
ARROW = {"red": "#E53935", "blue": "#2F80ED", "green": "#43A047", "yellow": "#FDD835", "white": "#FFFFFF",
         "gray": "#CFD8DC", "orange": "#FB8C00", "black": "#212121"}
ARROW_FREE = {"black": "#212121", "white": "#FFFFFF", "red": "#E53935", "blue": "#2F80ED"}
DEFAULT_COLORS = ["blue", "red", "green", "yellow", "gray", "orange", "white", "black"]

SIZE = {  # length, width in metres
    "car": (4.6, 2.0), "truck": (7.5, 2.5), "bus": (11.0, 2.55), "tram": (12.0, 2.6), "motorcycle": (3.4, 1.6),
    "bicycle": (2.6, 1.2), "ambulance": (5.4, 2.1), "police": (4.8, 2.0), "fire_truck": (8.0, 2.5),
}


def f(v: float) -> str:
    s = f"{v:.2f}".rstrip("0").rstrip(".")
    return "0" if s in ("-0", "") else s


def add(a, b):
    return (a[0] + b[0], a[1] + b[1])


def mul(a, k):
    return (a[0] * k, a[1] * k)


def right_of(h):
    return (h[1], -h[0])


class Svg:
    def __init__(self, width_m: float, center):
        self.wm = width_m
        self.hm = width_m * 0.625
        self.x0 = center[0] - self.wm / 2
        self.y1 = center[1] + self.hm / 2
        self.parts: list[str] = []

    def p(self, pt):
        return ((pt[0] - self.x0) * PX, (self.y1 - pt[1]) * PX)

    def add(self, s: str):
        self.parts.append(s)

    def poly(self, pts, fill, stroke=None, sw=0.0, join=None):
        a = " ".join(f"{f(x)},{f(y)}" for x, y in (self.p(q) for q in pts))
        st = f' stroke="{stroke}" stroke-width="{f(sw * PX)}"' if stroke else ""
        j = f' stroke-linejoin="{join}"' if join else ""
        self.add(f'<polygon points="{a}" fill="{fill}"{st}{j}/>')

    def rect_world(self, xa, ya, xb, yb, fill):
        (x1, y1), (x2, y2) = self.p((min(xa, xb), max(ya, yb))), self.p((max(xa, xb), min(ya, yb)))
        self.add(f'<rect x="{f(x1)}" y="{f(y1)}" width="{f(x2 - x1)}" height="{f(y2 - y1)}" fill="{fill}"/>')

    def line(self, a, b, color, w, cap="butt"):
        (x1, y1), (x2, y2) = self.p(a), self.p(b)
        self.add(f'<path d="M{f(x1)} {f(y1)} L{f(x2)} {f(y2)}" fill="none" stroke="{color}" stroke-width="{f(w * PX)}" stroke-linecap="{cap}"/>')

    def circle(self, c, r, fill, stroke=None, sw=0.0):
        x, y = self.p(c)
        st = f' stroke="{stroke}" stroke-width="{f(sw * PX)}"' if stroke else ""
        self.add(f'<circle cx="{f(x)}" cy="{f(y)}" r="{f(r * PX)}" fill="{fill}"{st}/>')

    def render(self) -> str:
        w, h = self.wm * PX, self.hm * PX
        return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {f(w)} {f(h)}" width="{f(w)}" height="{f(h)}">'
                + "".join(self.parts) + "</svg>\n")


class Layout:
    """Geometry of the road: arms, lanes, the junction box."""

    def __init__(self, road: dict):
        self.type = road["type"]
        self.arms = {a: self._spec(s) for a, s in road["arms"].items()}
        self.main = list(road.get("main") or [])
        self.tram_turns = [tuple(t) for t in road.get("tram_turns") or []]
        self.island = float(road.get("island_radius", 8))
        self.walk = 0.0 if road.get("rural") else WALK      # no sidewalks outside settlements
        self.through = bool(road.get("solid_through"))
        self.mud = bool(road.get("mud"))
        if self.type == "roundabout":
            self.ring_outer = self.island + 2 * LANE
            self.edge = {a: self.ring_outer - 0.5 for a in ARMS}
            self.box = None
            return
        g = lambda a, k: self.arms[a][k] if a in self.arms else 0  # noqa: E731
        xmin = -max(g("N", "in"), g("S", "out")) * LANE
        xmax = max(g("N", "out"), g("S", "in")) * LANE
        ymin = -max(g("W", "in"), g("E", "out")) * LANE
        ymax = max(g("E", "in"), g("W", "out")) * LANE
        if self.type == "straight":
            if "N" in self.arms:
                ymin = ymax = 0.0
            else:
                xmin = xmax = 0.0
        self.box = (xmin, ymin, xmax, ymax)
        self.edge = {"N": ymax, "S": -ymin, "E": xmax, "W": -xmin}

    @staticmethod
    def _spec(s: dict) -> dict:
        n_in, n_out = int(s.get("lanes_in", 1)), int(s.get("lanes_out", 1))
        return {
            "in": n_in, "out": n_out,
            "center": s.get("center_line", "dashed" if n_out >= 1 else "none"),
            "lane_line": s.get("lane_line", "dashed"),
            "stop": bool(s.get("stop_line")), "give_way": bool(s.get("give_way_line")),
            "crosswalk": bool(s.get("crosswalk")), "tram": bool(s.get("tram")),
            "lane_arrows": list(s.get("lane_arrows") or []),
            "stop_at": s.get("stop_line_dist"),
        }

    def frame(self, arm):
        u = U[arm]
        h = mul(u, -1)
        return u, h, right_of(h)

    def at(self, arm, along, across):
        """World point at `along` metres from the box edge (outwards) and `across` metres to the right of an incoming driver."""
        u, _, r = self.frame(arm)
        return add(mul(u, self.edge[arm] + along), mul(r, across))

    def in_offset(self, arm, lane):
        return (self.arms[arm]["in"] - lane + 0.5) * LANE

    def out_offset(self, arm, lane):
        return -(self.arms[arm]["out"] - lane + 0.5) * LANE

    def stop_dist(self, arm):
        if self.arms[arm]["stop_at"] is not None:
            return float(self.arms[arm]["stop_at"])
        return 6.0 if self.arms[arm]["crosswalk"] else 1.0

    def turn_target(self, arm, move):
        _, h, r = self.frame(arm)
        want = {"straight": h, "right": r, "left": mul(r, -1), "u_turn": U[arm]}[move]
        for a in ARMS:
            if U[a] == want or (move == "straight" and a == OPP[arm]):
                return a if move != "u_turn" else arm
        return None


# ---------------------------------------------------------------- road

def draw_road(svg: Svg, L: Layout):
    svg.add(f'<rect x="0" y="0" width="{f(svg.wm * PX)}" height="{f(svg.hm * PX)}" fill="{C["grass"]}"/>')
    if L.type == "roundabout":
        for a, s in L.arms.items():
            band(svg, L, a, -s["out"] * LANE - WALK, s["in"] * LANE + WALK, L.island - L.edge[a], FAR, C["walk"])
        svg.circle((0, 0), L.ring_outer + WALK, C["walk"])
        for a, s in L.arms.items():
            band(svg, L, a, -s["out"] * LANE, s["in"] * LANE, L.island - L.edge[a], FAR, C["asphalt"])
        svg.circle((0, 0), L.ring_outer, C["asphalt"])
        svg.circle((0, 0), L.island, C["grass"], C["kerb"], 0.4)
        return
    xmin, ymin, xmax, ymax = L.box
    if L.walk:
        svg.rect_world(xmin - WALK, ymin - WALK, xmax + WALK, ymax + WALK, C["walk"])
        for a, s in L.arms.items():
            band(svg, L, a, -s["out"] * LANE - WALK, s["in"] * LANE + WALK, -WALK, FAR, C["walk"])
    for a, s in L.arms.items():
        # arms reach 1 m into the junction box (on a straight road: into each other), so no seam shows where they meet
        band(svg, L, a, -s["out"] * LANE, s["in"] * LANE, -1.0, FAR, C["asphalt"])
    if L.type != "straight":
        svg.rect_world(xmin, ymin, xmax, ymax, C["asphalt"])


def band(svg: Svg, L: Layout, arm, across_a, across_b, along_a, along_b, fill):
    pts = [L.at(arm, along_a, across_a), L.at(arm, along_b, across_a), L.at(arm, along_b, across_b), L.at(arm, along_a, across_b)]
    svg.poly(pts, fill)


def dashed(svg: Svg, L: Layout, arm, across, start, end, w=0.2, dash=3.0, gap=3.0):
    # no dash on a crosswalk of the arm (it lies 1..5 m from the junction, see draw_markings)
    hole = (1.0, 5.0) if L.arms[arm]["crosswalk"] else None
    t = start
    while t < end:
        e = min(t + dash, end)
        if not hole or e <= hole[0] or t >= hole[1]:   # a dash that would touch the zebra is left out
            svg.line(L.at(arm, t, across), L.at(arm, e, across), C["mark"], w)
        t += dash + gap


def draw_tram(svg: Svg, L: Layout):
    done = set()
    for a, s in L.arms.items():
        if not s["tram"] or a in done:
            continue
        b = OPP[a]
        through = b in L.arms and L.arms[b]["tram"] and L.type != "roundabout"
        for track in (-LANE / 2, LANE / 2):
            for rail in (-0.75, 0.75):
                if through:
                    done.add(b)
                    p1, p2 = L.at(a, FAR, track + rail), L.at(b, FAR, -(track + rail))
                else:
                    p1, p2 = L.at(a, FAR, track + rail), L.at(a, 0, track + rail)
                svg.line(p1, p2, C["rail"], 0.18)
        done.add(a)
    # a turning track: the rail at `across` on the incoming track of arm a goes on as the rail at -across on the
    # outgoing track of arm b (each rail stays on the same side of the tram); a quadratic curve with its control
    # point where the two straight rails would meet
    for a, b in L.tram_turns:
        for rail in (-0.75, 0.75):
            off = LANE / 2 + rail
            p1, q1 = L.at(a, 0, off), L.at(a, 1, off)
            p2, q2 = L.at(b, 0, -off), L.at(b, 1, -off)
            u, v = (p1[0] - q1[0], p1[1] - q1[1]), (p2[0] - q2[0], p2[1] - q2[1])
            det = u[0] * v[1] - u[1] * v[0]
            t = ((p2[0] - p1[0]) * v[1] - (p2[1] - p1[1]) * v[0]) / det
            c = (p1[0] + u[0] * t, p1[1] + u[1] * t)
            (x1, y1), (cx, cy), (x2, y2) = svg.p(p1), svg.p(c), svg.p(p2)
            svg.add(f'<path d="M{f(x1)} {f(y1)} Q{f(cx)} {f(cy)} {f(x2)} {f(y2)}" fill="none" stroke="{C["rail"]}" '
                    f'stroke-width="{f(0.18 * PX)}"/>')


def draw_markings(svg: Svg, L: Layout):
    if L.type == "roundabout":
        return
    if L.through:
        # tee: the solid centre line (1.1) of the through road goes on across the junction, opposite the side road
        a = next(a for a in L.arms if OPP[a] in L.arms)
        svg.line(L.at(a, 0.6, 0), L.at(OPP[a], 0.6, 0), C["mark"], 0.2)
    for a, s in L.arms.items():
        stop = L.stop_dist(a)
        start = stop + 0.6 if (s["stop"] or s["give_way"]) else 0.5
        # on a straight road the two arms meet at 0: dashes of the second arm start after a gap, so the pattern
        # goes on (dash 3 m, gap 3 m) instead of two dashes joining into one 6 m dash
        phase = 0.0
        if L.type == "straight":
            start = 0.0
            phase = 3.0 if a in ("S", "W") else 0.0
        # centre line
        if s["center"] == "solid":
            svg.line(L.at(a, start, 0), L.at(a, FAR, 0), C["mark"], 0.2)
        elif s["center"] == "double":
            for d in (-0.2, 0.2):
                svg.line(L.at(a, start, d), L.at(a, FAR, d), C["mark"], 0.15)
        elif s["center"] == "dashed":
            dashed(svg, L, a, 0, start + phase, FAR)
        # lane lines
        for k in range(1, s["in"]):
            if s["lane_line"] == "solid":
                svg.line(L.at(a, start, k * LANE), L.at(a, FAR, k * LANE), C["mark"], 0.15)
            else:
                dashed(svg, L, a, k * LANE, start + phase, FAR, 0.15)
        for k in range(1, s["out"]):
            dashed(svg, L, a, -k * LANE, 0.5 if L.type != "straight" else phase, FAR, 0.15)
        if s["crosswalk"]:
            x = -s["out"] * LANE + 0.25
            while x + 0.5 <= s["in"] * LANE - 0.1:
                band(svg, L, a, x, x + 0.5, 1.0, 5.0, C["mark"])
                x += 1.0
        if s["stop"]:
            band(svg, L, a, 0.1, s["in"] * LANE - 0.1, stop, stop + 0.4, C["mark"])
        if s["give_way"]:
            # 1.13: triangles with the point towards the driver, across the whole width of the lanes
            width = s["in"] * LANE - 0.2
            n = max(3, int(width // 0.95))
            step = width / n
            for k in range(n):
                x = 0.1 + k * step + 0.1
                w = step - 0.2
                svg.poly([L.at(a, stop, x), L.at(a, stop, x + w), L.at(a, stop + 1.6, x + w / 2)], C["mark"])
        for i, code in enumerate(s["lane_arrows"][: s["in"]]):
            if code:
                lane_arrow(svg, L, a, L.in_offset(a, i + 1), stop + 7.0, code)


ARROW_SHAPES = {
    # local: x to the right of the driver, y forward; metres; one polygon per part
    "s": [[(-0.15, 0), (0.15, 0), (0.15, 2.4), (0.45, 2.4), (0, 3.4), (-0.45, 2.4), (-0.15, 2.4)]],
    "r": [[(-0.15, 0), (0.15, 0), (0.15, 1.6), (0.8, 1.6), (0.8, 1.3), (1.5, 1.75), (0.8, 2.2), (0.8, 1.9), (-0.15, 1.9)]],
}


def _mirror(poly):
    return [(-x, y) for x, y in reversed(poly)]


def lane_arrow(svg: Svg, L: Layout, arm, across, along, code):
    parts = []
    if "s" in code:
        parts += ARROW_SHAPES["s"]
    if "r" in code:
        parts += ARROW_SHAPES["r"]
    if "l" in code:
        parts += [_mirror(p) for p in ARROW_SHAPES["r"]]
    if "u" in code:
        parts += [[(-0.15, 0), (0.15, 0), (0.15, 2.0), (-0.5, 2.6), (-1.0, 2.0), (-1.0, 1.4), (-1.35, 1.4), (-0.85, 0.7),
                   (-0.35, 1.4), (-0.7, 1.4), (-0.7, 1.9), (-0.45, 2.15), (-0.15, 1.85)]]
    _, h, r = L.frame(arm)
    base = L.at(arm, along, across)
    for poly in parts:
        pts = [add(base, add(mul(r, x), mul(h, y))) for x, y in poly]
        svg.poly(pts, C["mark"])


# ---------------------------------------------------------------- vehicles and arrows

def vehicle_pose(L: Layout, v: dict):
    arm = v["arm"]
    length, _ = SIZE[v["kind"]]
    dist = float(v.get("dist", 3.0))
    lane = int(v.get("lane", 1))
    if v.get("outgoing"):
        across = L.out_offset(arm, lane)
        heading = arm
    else:
        across = L.in_offset(arm, lane)
        heading = OPP[arm]
    if v["kind"] == "tram":
        across = -LANE / 2 if v.get("outgoing") else LANE / 2
    elif v.get("kerb"):          # stopped at the right edge of the carriageway, 0.3 m from it
        edge = L.arms[arm]["out" if v.get("outgoing") else "in"] * LANE - SIZE[v["kind"]][1] / 2 - 0.3
        across = -edge if v.get("outgoing") else edge
    centre = L.at(arm, dist + length / 2, across)
    return centre, heading, across


def draw_vehicle(svg: Svg, L: Layout, v: dict, color: str):
    centre, heading, _ = vehicle_pose(L, v)
    draw_vehicle_at(svg, centre, heading, v, color)


def draw_vehicle_at(svg: Svg, centre, heading: str, v: dict, color: str):
    """A vehicle seen from above, its centre at `centre` (metres), front towards `heading` (N, E, S, W)."""
    length, width = SIZE[v["kind"]]
    X, Y = svg.p(centre)
    lp, wp = length * PX, width * PX
    out = []
    t = f'<g transform="translate({f(X)} {f(Y)}) rotate({HEADING_DEG[heading]})">'
    body = BODY[color]
    if v.get("role") == "you":
        out.append(f'<rect x="{f(-wp / 2 - 6)}" y="{f(-lp / 2 - 6)}" width="{f(wp + 12)}" height="{f(lp + 12)}" rx="9" fill="{C["you"]}" stroke="{C["outline"]}" stroke-width="1.5"/>')
    k = v["kind"]
    if k in ("car", "police", "ambulance"):
        fill = "#FAFAFA" if k in ("police", "ambulance") else body
        out.append(f'<rect x="{f(-wp / 2)}" y="{f(-lp / 2)}" width="{f(wp)}" height="{f(lp)}" rx="5" fill="{fill}" stroke="{C["outline"]}" stroke-width="1.5"/>')
        out.append(f'<rect x="{f(-wp / 2 + 3)}" y="{f(-lp / 2 + 9)}" width="{f(wp - 6)}" height="7" rx="2" fill="{C["glass"]}"/>')
        out.append(f'<rect x="{f(-wp / 2 + 3)}" y="{f(lp / 2 - 11)}" width="{f(wp - 6)}" height="5" rx="2" fill="{C["glass"]}"/>')
        if k == "police":
            out.append(f'<rect x="{f(-wp / 2)}" y="6" width="{f(wp)}" height="5" fill="#1E63D6"/>')
        if k == "ambulance":
            out.append('<rect x="-2" y="-1" width="4" height="14" fill="#D32F2F"/><rect x="-7" y="4" width="14" height="4" fill="#D32F2F"/>')
    elif k == "fire_truck":
        # red body with white stripes along the sides, a ladder on the roof
        red = BODY["red"]
        out.append(f'<rect x="{f(-wp / 2)}" y="{f(-lp / 2)}" width="{f(wp)}" height="{f(lp)}" rx="4" fill="{red}" stroke="{C["outline"]}" stroke-width="1.5"/>')
        out.append(f'<rect x="{f(-wp / 2 + 3)}" y="{f(-lp / 2 + 3)}" width="{f(wp - 6)}" height="6" rx="2" fill="{C["glass"]}"/>')
        for x in (-wp / 2 + 1.2, wp / 2 - 3.7):
            out.append(f'<rect x="{f(x)}" y="{f(-lp / 2 + 14)}" width="2.5" height="{f(lp - 17)}" fill="#FFFFFF"/>')
        top, bot = 7.0, lp / 2 - 4
        for x in (-5.0, 3.0):
            out.append(f'<rect x="{f(x)}" y="{f(top)}" width="2" height="{f(bot - top)}" fill="#ECEFF1" stroke="{C["outline"]}" stroke-width="0.5"/>')
        y = top + 2.5
        while y < bot - 1:
            out.append(f'<rect x="-3" y="{f(y)}" width="6" height="1.6" fill="#ECEFF1"/>')
            y += 4.5
    elif k in ("truck",):
        cargo = body if v.get("color") else "#ECEFF1"   # a truck given a colour is that colour all over
        out.append(f'<rect x="{f(-wp / 2)}" y="{f(-lp / 2 + 20)}" width="{f(wp)}" height="{f(lp - 20)}" rx="2" fill="{cargo}" stroke="{C["outline"]}" stroke-width="1.5"/>')
        out.append(f'<rect x="{f(-wp / 2)}" y="{f(-lp / 2)}" width="{f(wp)}" height="18" rx="4" fill="{body}" stroke="{C["outline"]}" stroke-width="1.5"/>')
        out.append(f'<rect x="{f(-wp / 2 + 3)}" y="{f(-lp / 2 + 3)}" width="{f(wp - 6)}" height="5" rx="2" fill="{C["glass"]}"/>')
    elif k == "bus":
        out.append(f'<rect x="{f(-wp / 2)}" y="{f(-lp / 2)}" width="{f(wp)}" height="{f(lp)}" rx="4" fill="{body}" stroke="{C["outline"]}" stroke-width="1.5"/>')
        out.append(f'<rect x="{f(-wp / 2 + 3)}" y="{f(-lp / 2 + 3)}" width="{f(wp - 6)}" height="6" rx="2" fill="{C["glass"]}"/>')
        out.append(f'<rect x="{f(-wp / 2 + 4)}" y="{f(-lp / 2 + 14)}" width="{f(wp - 8)}" height="{f(lp - 20)}" rx="2" fill="#ECEFF1" stroke="{C["outline"]}" stroke-width="0.8"/>')
    elif k == "tram":
        seg = lp / 2 - 1
        for y0 in (-lp / 2, 1.0):
            out.append(f'<rect x="{f(-wp / 2)}" y="{f(y0)}" width="{f(wp)}" height="{f(seg)}" rx="5" fill="{body}" stroke="{C["outline"]}" stroke-width="1.5"/>')
        out.append(f'<rect x="{f(-wp / 2 + 3)}" y="{f(-lp / 2 + 3)}" width="{f(wp - 6)}" height="6" rx="2" fill="{C["glass"]}"/>')
        out.append(f'<rect x="-6" y="{f(-lp / 4 - 2)}" width="12" height="4" fill="{C["outline"]}"/>')
    elif k == "motorcycle":
        # white casing so a small, dark vehicle stands out on the asphalt; a rider seen from above
        out.append(f'<rect x="{f(-wp / 2 - 2)}" y="{f(-lp / 2 - 2)}" width="{f(wp + 4)}" height="{f(lp + 4)}" rx="7" fill="#FFFFFF"/>')
        out.append(f'<rect x="-3.5" y="{f(-lp / 2)}" width="7" height="{f(lp)}" rx="3.5" fill="{C["outline"]}"/>')
        out.append(f'<rect x="{f(-wp / 2)}" y="{f(-lp / 2 + 5)}" width="{f(wp)}" height="{f(lp - 9)}" rx="6" fill="{body}" stroke="{C["outline"]}" stroke-width="1.5"/>')
        out.append(f'<rect x="{f(-wp / 2 - 1)}" y="{f(-lp / 2 + 5)}" width="{f(wp + 2)}" height="3" rx="1.5" fill="{C["outline"]}"/>')
        out.append(f'<circle cx="0" cy="2" r="5.5" fill="#37474F" stroke="#FFFFFF" stroke-width="1.5"/>')
    elif k == "bicycle":
        out.append(f'<rect x="{f(-wp / 2 - 2)}" y="{f(-lp / 2 - 2)}" width="{f(wp + 4)}" height="{f(lp + 4)}" rx="7" fill="#FFFFFF"/>')
        out.append(f'<rect x="-2" y="{f(-lp / 2)}" width="4" height="{f(lp)}" rx="2" fill="{C["outline"]}"/>')
        out.append(f'<rect x="{f(-wp / 2)}" y="{f(-lp / 2 + 4)}" width="{f(wp)}" height="3" rx="1.5" fill="{C["outline"]}"/>')
        out.append(f'<rect x="-6" y="-2" width="12" height="9" rx="4" fill="{body}" stroke="{C["outline"]}" stroke-width="1.2"/>')
        out.append(f'<circle cx="0" cy="0" r="4.5" fill="#FFCC80" stroke="{C["outline"]}" stroke-width="1.2"/>')
    # beacon on the roof
    beacon = v.get("beacon", "none")
    if beacon != "none":
        cols = {"blue": ["#1565C0", "#1565C0"], "blue_red": ["#1565C0", "#E53935"], "orange": ["#FF9800", "#FF9800"]}[beacon]
        # a light bar across the roof: dark frame, two coloured halves, short rays at both ends (switched on)
        out.append(f'<rect x="-12" y="-6" width="24" height="10" rx="2" fill="{C["outline"]}" stroke="#FFFFFF" stroke-width="1.2"/>')
        out.append(f'<rect x="-10.5" y="-4.5" width="10" height="7" fill="{cols[0]}"/>')
        out.append(f'<rect x="0.5" y="-4.5" width="10" height="7" fill="{cols[1]}"/>')
        for sd, col in ((-1, cols[0]), (1, cols[1])):
            x0 = sd * 14
            d = f"M{f(x0)} -4 L{f(x0 + sd * 5)} -8 M{f(x0)} -1 L{f(x0 + sd * 6.5)} -1 M{f(x0)} 2 L{f(x0 + sd * 5)} 6"
            out.append(f'<path d="{d}" fill="none" stroke="{C["outline"]}" stroke-width="3" stroke-linecap="round"/>')
            out.append(f'<path d="{d}" fill="none" stroke="{col}" stroke-width="1.6" stroke-linecap="round"/>')
    if v.get("siren"):
        # the special sound signal: three arcs in front of the vehicle
        for i in range(3):
            w, y0 = 7 + i * 5, -lp / 2 - 6 - i * 6
            d = f"M{f(-w)} {f(y0)} Q0 {f(y0 - 7 - i * 2)} {f(w)} {f(y0)}"
            out.append(f'<path d="{d}" fill="none" stroke="{C["outline"]}" stroke-width="4.4" stroke-linecap="round"/>')
            out.append(f'<path d="{d}" fill="none" stroke="#FFFFFF" stroke-width="2.4" stroke-linecap="round"/>')
    # turn signals
    sig = v.get("signal", "none")
    sides = {"left": [-1], "right": [1], "hazard": [-1, 1]}.get(sig, [])
    for sd in sides:
        x = sd * (wp / 2)
        for y in (-lp / 2 + 2, lp / 2 - 6):
            out.append(f'<rect x="{f(x - 2.5)}" y="{f(y)}" width="5" height="4" fill="{C["amber"]}" stroke="{C["outline"]}" stroke-width="0.6"/>')
        # rays at the front corner
        x0, y0 = x + sd * 3, -lp / 2 + 1
        out.append(f'<path d="M{f(x0)} {f(y0)} L{f(x0 + sd * 5)} {f(y0 - 3)} M{f(x0)} {f(y0 + 3)} L{f(x0 + sd * 6)} {f(y0 + 3)} M{f(x0)} {f(y0 + 6)} L{f(x0 + sd * 5)} {f(y0 + 9)}" fill="none" stroke="{C["amber"]}" stroke-width="1.6" stroke-linecap="round"/>')
    svg.add(t + "".join(out) + "</g>")


def move_path(L: Layout, v: dict):
    """World points (with Q/C controls) of the movement arrow: list of ("M"|"L"|"Q"|"C", points)."""
    move = v.get("move", "none")
    if move == "none" or v.get("outgoing"):
        return None
    arm = v["arm"]
    _, h, r = L.frame(arm)
    _, _, across = vehicle_pose(L, v)
    dist = float(v.get("dist", 3.0))
    inside = dist < 0.8           # the vehicle already stands in the junction
    start = L.at(arm, dist - 0.8 if inside else max(dist - 0.8, 0.0), across)
    entry = start if inside else L.at(arm, 0.0, across)
    tgt = L.turn_target(arm, move)
    if v["kind"] == "tram" and move in ("left", "right"):
        # along the turning track (road.tram_turns): the centre line between its two rails
        p1, q1, p2, q2 = L.at(arm, 0, LANE / 2), L.at(arm, 1, LANE / 2), L.at(tgt, 0, -LANE / 2), L.at(tgt, 1, -LANE / 2)
        ctrl = (p1[0], p2[1]) if abs(p1[0] - q1[0]) < 1e-6 else (p2[0], p1[1])
        return [("M", [start]), ("L", [p1]), ("Q", [ctrl, p2]), ("L", [L.at(tgt, TURN_END, -LANE / 2)])]
    if v["kind"] == "tram":
        ob = -LANE / 2
        b = OPP[arm]
        return [("M", [start]), ("L", [L.at(b, 0, ob)]), ("L", [L.at(b, 8.0, ob)])]
    if move == "straight":
        # keep to the same side of the road: the out lane closest to the mirrored offset
        ob = min((L.out_offset(tgt, k) for k in range(1, L.arms[tgt]["out"] + 1)), key=lambda o: abs(o + across))
        if v.get("kerb"):
            ob = -across          # along the edge of the carriageway all the way
        return [("M", [start]), ("L", [entry]), ("L", [L.at(tgt, 0, ob)]), ("L", [L.at(tgt, STRAIGHT_END, ob)])]
    if move in ("right", "left"):
        ob = L.out_offset(tgt, 1 if move == "right" else L.arms[tgt]["out"])
        _, _, rb = L.frame(tgt)
        ctrl = add(mul(r, across), mul(rb, ob))
        exit_ = L.at(tgt, 0, ob)
        if v.get("tight"):
            # a left turn before the middle of the junction: oncoming left-turners pass each other on their right (п. 95-1)
            mid1 = add(entry, mul(add(ctrl, mul(entry, -1)), 0.4))
            mid2 = add(exit_, mul(add(ctrl, mul(exit_, -1)), 0.4))
            return [("M", [start]), ("L", [entry]), ("C", [mid1, mid2, exit_]), ("L", [L.at(tgt, TURN_END, ob)])]
        # turning arrows end sooner than straight ones, so in a shared lane both arrowheads stay visible
        return [("M", [start]), ("L", [entry]), ("Q", [ctrl, exit_]), ("L", [L.at(tgt, TURN_END, ob)])]
    # u-turn
    ob = L.out_offset(arm, L.arms[arm]["out"])
    reach = L.edge[OPP[arm]] if OPP[arm] in L.arms else 4.0
    radius = max(5.0, reach + L.edge[arm] - 1.0)
    exit_ = L.at(arm, 0, ob)
    return [("M", [start]), ("L", [entry]), ("C", [add(entry, mul(h, radius)), add(exit_, mul(h, radius)), exit_]),
            ("L", [L.at(arm, TURN_END, ob)])]


def draw_path_arrow(svg: Svg, cmds, color, casing):
    d = []
    for op, pts in cmds:
        d.append(op + " ".join(f"{f(x)} {f(y)}" for x, y in (svg.p(q) for q in pts)))
    dd = " ".join(d)
    last = svg.p(cmds[-1][1][-1])
    prev_pts = cmds[-1][1][-2] if len(cmds[-1][1]) > 1 else cmds[-2][1][-1]
    prev = svg.p(prev_pts)
    ang = math.atan2(last[1] - prev[1], last[0] - prev[0])
    def head(size):
        tip = (last[0] + math.cos(ang) * size * 1.3, last[1] + math.sin(ang) * size * 1.3)
        l = (last[0] + math.cos(ang + math.pi / 2) * size, last[1] + math.sin(ang + math.pi / 2) * size)
        rr = (last[0] + math.cos(ang - math.pi / 2) * size, last[1] + math.sin(ang - math.pi / 2) * size)
        return " ".join(f"{f(x)},{f(y)}" for x, y in (tip, l, rr))
    svg.add(f'<path d="{dd}" fill="none" stroke="{casing}" stroke-width="10" stroke-linecap="round" stroke-linejoin="round"/>')
    svg.add(f'<polygon points="{head(11)}" fill="{casing}" stroke="{casing}" stroke-width="3" stroke-linejoin="round"/>')
    svg.add(f'<path d="{dd}" fill="none" stroke="{color}" stroke-width="6" stroke-linecap="round" stroke-linejoin="round"/>')
    svg.add(f'<polygon points="{head(9)}" fill="{color}"/>')


LABEL_R = 1.1   # m (11 px)


def label_points(L: Layout, v: dict):
    """Candidate places for the label, best first: beside the vehicle on its right (kerb) side, behind it, on its left."""
    centre, heading, _ = vehicle_pose(L, v)
    length, width = SIZE[v["kind"]]
    right = right_of(U[heading])
    return [add(centre, mul(right, width / 2 + 1.7)), add(centre, mul(U[heading], -(length / 2 + 1.5))),
            add(centre, mul(right, -(width / 2 + 1.7)))]


def label_point(L: Layout, v: dict, taken=(), frame=None):
    """The first candidate place inside `frame` that does not touch a box in `taken` (signs, lights, other labels)."""
    cands = label_points(L, v)
    for pt in cands:
        box = (pt[0] - LABEL_R, pt[1] - LABEL_R, pt[0] + LABEL_R, pt[1] + LABEL_R)
        if frame and (box[0] < frame[0] or box[1] < frame[1] or box[2] > frame[2] or box[3] > frame[3]):
            continue
        if not any(box[0] < b[2] and b[0] < box[2] and box[1] < b[3] and b[1] < box[3] for b in taken):
            return pt
    return cands[0]


def picture_boxes(L: Layout, scene: dict) -> list:
    """World boxes of the signs and the traffic lights."""
    out = [picture_box(sign_centre(L, s), sign_extent(s)) for s in scene.get("signs") or [] if s["arm"] in L.arms]
    out += [picture_box(light_centre(L, lt), light_extent(lt)) for lt in scene.get("lights") or [] if lt["arm"] in L.arms]
    return out


def draw_label(svg: Svg, at, text):
    x, y = svg.p(at)
    svg.add(f'<circle cx="{f(x)}" cy="{f(y)}" r="11" fill="{C["label_bg"]}" stroke="{C["label_fg"]}" stroke-width="2"/>')
    svg.add(f'<text x="{f(x)}" y="{f(y + 5.5)}" font-size="16" font-weight="700" text-anchor="middle" fill="{C["label_fg"]}">{text}</text>')


# ---------------------------------------------------------------- signs, lights, others

def inline_sign(code: str, cx: float, cy: float, size: float, number: int | None = None) -> str:
    """The drawn picture of a sign (data/signs/svg/<code>.svg), scaled into a box of `size` px around (cx, cy);
    `number` replaces the number on a speed limit sign."""
    root = ET.parse(SIGN_SVG_DIR / f"{code}.svg").getroot()
    vb = [float(v) for v in root.get("viewBox").split()]
    s = size / max(vb[2], vb[3])
    tx, ty = cx - vb[2] * s / 2 - vb[0] * s, cy - vb[3] * s / 2 - vb[1] * s
    if number is not None:
        for e in root.iter():
            if e.tag.split("}")[-1] == "text":
                e.text = str(number)
    inner = "".join(_emit(e) for e in root)
    return f'<g transform="translate({f(tx)} {f(ty)}) scale({f(s)})">{inner}</g>'


def _emit(e) -> str:
    tag = e.tag.split("}")[-1]
    attrs = "".join(f' {k}="{v}"' for k, v in e.attrib.items())
    inner = (e.text or "") + "".join(_emit(c) for c in e)
    return f"<{tag}{attrs}>{inner}</{tag}>" if inner else f"<{tag}{attrs}/>"


def plate_713(L: Layout, arm: str, cx: float, cy: float, w: float, h: float) -> str:
    """7.13 «Басты жолдың бағыты» drawn from road.main, as seen by a driver coming along `arm` (forward = up)."""
    order = ["N", "E", "S", "W"]
    k = order.index(OPP[arm])  # heading of the driver
    dirs = {"N": (0, -1), "E": (1, 0), "S": (0, 1), "W": (-1, 0)}  # screen
    out = [f'<rect x="{f(cx - w / 2)}" y="{f(cy - h / 2)}" width="{f(w)}" height="{f(h)}" fill="#FFFFFF" stroke="{C["outline"]}" stroke-width="1.5"/>']
    reach = min(w, h) / 2 - 3
    for main in (False, True):
        for a in L.arms:
            if (a in L.main) != main:
                continue
            sd = order[(order.index(a) - k) % 4]
            dx, dy = dirs[sd]
            sw = 4.5 if main else 1.8
            out.append(f'<path d="M{f(cx)} {f(cy)} L{f(cx + dx * reach)} {f(cy + dy * reach)}" fill="none" stroke="{C["outline"]}" stroke-width="{f(sw)}" stroke-linecap="butt"/>')
    return "".join(out)


def sign_extent(s: dict):
    h = 40.0 + (34 if s.get("plates") else 0)
    return -20.0, -h / 2, 20.0, h / 2


def sign_centre(L: Layout, s: dict):
    return L.at(s["arm"], float(s.get("dist", 4.0)), L.arms[s["arm"]]["in"] * LANE + 4.6)


def picture_box(centre, ext):
    """World box (x0, y0, x1, y1) of a picture drawn upright with px extent `ext` around `centre`."""
    return (centre[0] + ext[0] / PX, centre[1] - ext[3] / PX, centre[0] + ext[2] / PX, centre[1] - ext[1] / PX)


def draw_sign(svg: Svg, L: Layout, s: dict):
    arm = s["arm"]
    n_in = L.arms[arm]["in"]
    dist = float(s.get("dist", 4.0))
    centre = sign_centre(L, s)
    x, y = svg.p(centre)
    size = 40.0
    plates = s.get("plates") or []
    total_h = size + (34 if plates else 0)
    top = y - total_h / 2
    svg.add(f'<rect x="{f(x - 1.5)}" y="{f(top + size / 2)}" width="3" height="{f(total_h / 2 + 6)}" fill="#607D8B"/>')
    svg.add(inline_sign(s["code"], x, top + size / 2, size, s.get("number")))
    if "7.13" in plates:
        svg.add(plate_713(L, arm, x, top + size + 17, 40, 30))


LIGHT_W, LIGHT_H, LAMP_R, LAMP_STEP, SECTION = 20.0, 54.0, 7.0, 17.0, 26.0   # px


def light_extent(lt: dict):
    """Box of the traffic light picture around its centre, px: (x0, y0, x1, y1)."""
    x0, x1 = -LIGHT_W / 2, LIGHT_W / 2
    if lt["signal"].endswith("flashing"):
        x0, x1 = -17.0, 17.0
    sec = lt.get("section", "none")
    if sec.startswith("right"):
        x1 = section_x(lt) + SECTION / 2
    if sec.startswith("left"):
        x0 = -section_x(lt) - SECTION / 2
    return x0, -LIGHT_H / 2, x1, LIGHT_H / 2


def section_x(lt: dict) -> float:
    """Distance from the light's centre to the centre of an additional section, px (beyond the rays of a flashing lamp)."""
    return (17.0 if lt["signal"].endswith("flashing") else LIGHT_W / 2) + 2 + SECTION / 2


def _place(L: Layout, arm: str, ext, gap_side: float, gap_along: float, base_along: float):
    """Centre (world) of a picture with px extent `ext`, beside the road on the right of a driver coming along `arm`:
    its nearest edge `gap_side` m beyond the kerb and `gap_along` m upstream of `base_along`."""
    u, h, r = L.frame(arm)
    corners = [(ext[0], ext[1]), (ext[0], ext[3]), (ext[2], ext[1]), (ext[2], ext[3])]
    to_road = (-r[0], r[1])        # screen direction towards the road (y down)
    to_box = (-u[0], u[1])         # screen direction towards the junction
    side = max(cx * to_road[0] + cy * to_road[1] for cx, cy in corners) / PX
    along = max(cx * to_box[0] + cy * to_box[1] for cx, cy in corners) / PX
    return L.at(arm, base_along + gap_along + along, L.arms[arm]["in"] * LANE + gap_side + side)


def light_centre(L: Layout, lt: dict):
    if lt.get("exit"):
        # a light at the exit from a large junction, for drivers leaving along this arm: on their right, just beyond
        # the edge of the crossing carriageway
        return exit_light_centre(L, lt)
    # 1.5 m upstream of the stop line: right at the corner it would look like the light of the crossing road
    return _place(L, lt["arm"], light_extent(lt), 0.4, 1.5, L.stop_dist(lt["arm"]))


def exit_light_centre(L: Layout, lt: dict):
    u, _, r = L.frame(lt["arm"])
    ext = light_extent(lt)
    half = (ext[2] / PX, ext[3] / PX)
    side = half[0] if abs(r[0]) > 0.5 else half[1]
    along = half[1] if abs(u[1]) > 0.5 else half[0]
    return L.at(lt["arm"], 0.6 + along, -L.arms[lt["arm"]]["out"] * LANE - 0.4 - side)


def _arrow_pts(cx, cy, d, size):
    """Arrow pointing right (d=1) or left (d=-1), centred at (cx, cy), `size` px long."""
    a = size / 2
    t = size * 0.13
    pts = [(-a, -t), (a * 0.1, -t), (a * 0.1, -a * 0.7), (a, 0), (a * 0.1, a * 0.7), (a * 0.1, t), (-a, t)]
    return " ".join(f"{f(cx + x * d)},{f(cy + y)}" for x, y in pts)


def draw_light(svg: Svg, L: Layout, lt: dict):
    if lt.get("stop_line"):          # 1.12 inside the junction, before the light at the exit
        band(svg, L, lt["arm"], -L.arms[lt["arm"]]["out"] * LANE + 0.1, -0.1, -1.4, -1.0, C["mark"])
    x, y = svg.p(light_centre(L, lt))
    sig = lt["signal"]
    lit = {"red": ["red"], "yellow": ["yellow"], "green": ["green"], "red_yellow": ["red", "yellow"],
           "green_flashing": ["green"], "yellow_flashing": ["yellow"], "off": []}[sig]
    out = [f'<rect x="{f(x - LIGHT_W / 2)}" y="{f(y - LIGHT_H / 2)}" width="{f(LIGHT_W)}" height="{f(LIGHT_H)}" rx="4" fill="{C["housing"]}" stroke="#FFFFFF" stroke-width="1.5"/>']
    for i, name in enumerate(("red", "yellow", "green")):
        ly = y + (i - 1) * LAMP_STEP
        on = name in lit
        out.append(f'<circle cx="{f(x)}" cy="{f(ly)}" r="{f(LAMP_R)}" fill="{C[name] if on else C["lamp_off"]}"/>')
        if on and sig.endswith("flashing"):
            # rays on both sides of the lamp: the usual mark of a flashing signal; dark casing, lamp colour
            d = []
            for sd in (-1, 1):
                for dy0, dy1 in ((-4.5, -8.5), (0, 0), (4.5, 8.5)):
                    d.append(f"M{f(x + sd * 11.5)} {f(ly + dy0)} L{f(x + sd * 16)} {f(ly + dy1)}")
            dd = " ".join(d)
            out.append(f'<path d="{dd}" fill="none" stroke="{C["outline"]}" stroke-width="4" stroke-linecap="round"/>')
            out.append(f'<path d="{dd}" fill="none" stroke="{C[name]}" stroke-width="2" stroke-linecap="round"/>')
    sec = lt.get("section", "none")
    if sec != "none":
        side, state = sec.split("_")
        d = 1 if side == "right" else -1
        sx = x + d * section_x(lt)
        sy = y + LAMP_STEP          # at the level of the green signal
        out.append(f'<rect x="{f(sx - SECTION / 2)}" y="{f(sy - SECTION / 2)}" width="{f(SECTION)}" height="{f(SECTION)}" rx="3" fill="{C["housing"]}" stroke="#FFFFFF" stroke-width="1.5"/>')
        out.append(f'<circle cx="{f(sx)}" cy="{f(sy)}" r="{f(SECTION / 2 - 2.5)}" fill="{C["lamp_off"]}"/>')
        out.append(f'<polygon points="{_arrow_pts(sx, sy, d, 17)}" fill="{C["green"] if state == "on" else "#8A8A8A"}"/>')
    svg.add("".join(out))


def draw_person(svg: Svg, at, heading, color, scale=1.0):
    X, Y = svg.p(at)
    svg.add(f'<g transform="translate({f(X)} {f(Y)}) rotate({HEADING_DEG[heading]}) scale({f(scale)})">'
            f'<rect x="-8" y="-4" width="16" height="8" rx="4" fill="{color}" stroke="{C["outline"]}" stroke-width="1.2"/>'
            f'<circle cx="0" cy="0" r="4" fill="#FFCC80" stroke="{C["outline"]}" stroke-width="1"/>'
            f'<polygon points="-2.5,-5 2.5,-5 0,-9" fill="{C["outline"]}"/></g>')


def draw_controller(svg: Svg, c: dict):
    X, Y = svg.p((0, 0))
    pose = c["pose"]
    parts = []
    if pose == "arms_side":
        parts.append('<rect x="-22" y="-2.5" width="44" height="5" rx="2.5" fill="#283593" stroke="#1A1A1A" stroke-width="1"/>')
    if pose == "right_arm_forward":
        parts.append('<rect x="7" y="-20" width="5" height="20" rx="2.5" fill="#283593" stroke="#1A1A1A" stroke-width="1"/>')
        parts.append('<rect x="8" y="-30" width="3" height="11" fill="#FFFFFF" stroke="#1A1A1A" stroke-width="0.8"/>')
    parts.append(f'<rect x="-11" y="-5.5" width="22" height="11" rx="5" fill="{C["controller"]}" stroke="#1A1A1A" stroke-width="1.4"/>')
    parts.append('<circle cx="0" cy="0" r="5.5" fill="#FFFFFF" stroke="#1A1A1A" stroke-width="1.4"/>')
    if pose == "arm_up":
        parts.append('<circle cx="8.5" cy="0" r="3.5" fill="#FFFFFF" stroke="#1A1A1A" stroke-width="1.2"/>')
    parts.append('<polygon points="-3,-7 3,-7 0,-12" fill="#1A1A1A"/>')
    svg.add(f'<g transform="translate({f(X)} {f(Y)}) rotate({HEADING_DEG[c["facing"]]}) scale(1.6)">' + "".join(parts) + "</g>")


def draw_houses(svg: Svg, L: Layout, arm: str):
    """Dwelling houses (roofs from above) and trees on both sides of an arm: the arm leads out of a residential zone."""
    s = L.arms[arm]
    for sd, w in ((1, s["in"] * LANE), (-1, s["out"] * LANE)):
        for k, along in enumerate((L.walk + 1.2, L.walk + 10.2)):
            a, b = sd * (w + L.walk + 1.2), sd * (w + L.walk + 9.2)
            mid = (a + b) / 2
            lo, hi = min(a, b), max(a, b)
            band(svg, L, arm, lo, hi, along, along + 3.2, "#B5594B")
            band(svg, L, arm, lo, hi, along + 3.2, along + 6.4, "#8E4438")
            svg.line(L.at(arm, along + 3.2, lo), L.at(arm, along + 3.2, hi), "#5D2E26", 0.15)
            svg.circle(L.at(arm, along + 7.8, mid + sd * 2.5), 1.0, "#66A05B", "#3E7A38", 0.12)
            svg.circle(L.at(arm, along + 7.8, mid - sd * 2.0), 0.9, "#66A05B", "#3E7A38", 0.12)


def draw_mud(svg: Svg, L: Layout):
    """Mud over all the carriageways: neither the pavement nor any marking can be made out."""
    for a, s in L.arms.items():
        band(svg, L, a, -s["out"] * LANE, s["in"] * LANE, -L.edge[a] if L.type != "straight" else 0, FAR, "#8D6E4F")
    spots = [(0.3, 1.2), (0.75, 3.4), (0.2, 6.0), (0.6, 8.3), (0.85, 11.0), (0.35, 13.2), (0.7, 16.0), (0.15, 18.4)]
    for i, (a, s) in enumerate(L.arms.items()):
        w = (s["in"] + s["out"]) * LANE
        for k, (x, y) in enumerate(spots):
            c = L.at(a, y + i * 0.4, -s["out"] * LANE + 0.6 + x * (w - 1.2))
            svg.circle(c, 0.35 + 0.08 * ((k + i) % 4), "#6D5138" if (k + i) % 2 else "#A98A68")
        for x in (0.22, 0.42, 0.62, 0.82):             # wheel ruts
            o = -s["out"] * LANE + x * w
            svg.line(L.at(a, 0.5, o), L.at(a, FAR, o), "#7A5D41", 0.25)


def draw_railway(svg: Svg, L: Layout, rw: dict):
    arm = rw["arm"]
    d = float(rw["dist"])
    s = L.arms[arm]
    span = (-s["out"] * LANE - 14, s["in"] * LANE + 14)
    a = span[0]
    while a < span[1]:
        band(svg, L, arm, a, a + 0.3, d - 1.3, d + 1.3, C["sleeper"])
        a += 0.9
    for rail in (-0.76, 0.76):
        svg.line(L.at(arm, d + rail, span[0]), L.at(arm, d + rail, span[1]), C["rail"], 0.2)
        svg.line(L.at(arm, d + rail, span[0]), L.at(arm, d + rail, span[1]), "#5D6D7A", 0.08)
    barrier = rw.get("barrier", "none")
    sig = rw.get("signal", "none")
    # Both approaches: drivers coming along the arm towards the origin (in lanes, barrier beyond the track)
    # and drivers going away from the origin (out lanes, barrier before the track). Each on its right.
    for side, lanes_w, along in ((1, s["in"] * LANE, d + 4.0), (-1, s["out"] * LANE, d - 4.0)):
        if lanes_w <= 0:
            continue
        edge = side * (lanes_w + 1.0)
        if barrier != "none":
            n = 6
            length = lanes_w + 0.5
            for i in range(n):
                col = "#D32F2F" if i % 2 == 0 else "#FFFFFF"
                if barrier == "closed":
                    a0 = edge - side * i * length / n
                    a1 = a0 - side * length / n
                    band(svg, L, arm, min(a0, a1), max(a0, a1), along - 0.25, along + 0.25, col)
                else:
                    off = side * i * 0.55
                    band(svg, L, arm, edge - 0.25, edge + 0.25, along + off, along + off + side * 0.55, col) if side > 0 else \
                        band(svg, L, arm, edge - 0.25, edge + 0.25, along + off - 0.55, along + off, col)
            svg.circle(L.at(arm, along, edge), 0.45, "#37474F")
        if sig != "none":
            x, y = svg.p(L.at(arm, along + side * 1.8, edge + side * 2.4))
            svg.add(f'<rect x="{f(x - 13)}" y="{f(y - 6)}" width="26" height="12" rx="6" fill="{C["housing"]}" stroke="#FFFFFF" stroke-width="1"/>')
            on = sig == "red_flashing"
            for dx in (-6, 6):
                svg.add(f'<circle cx="{f(x + dx)}" cy="{f(y)}" r="4" fill="{C["red"] if on else C["lamp_off"]}"/>')
            if sig == "white_flashing":
                svg.add(f'<circle cx="{f(x)}" cy="{f(y + 12)}" r="4" fill="#FFFFFF" stroke="{C["housing"]}" stroke-width="1"/>')


# ---------------------------------------------------------------- scene

def render(scene: dict) -> str:
    if "marking" in scene:
        from marking import render_marking   # road markings of appendix 2: scripts/scenes/marking.py
        return render_marking(scene)
    if "special" in scene:
        from special import render_special   # hand signals, plates, road situations: scripts/scenes/special.py
        return render_special(scene)
    if "closeup" in scene:
        from closeup import render_closeup   # traffic lights seen from the front: scripts/scenes/closeup.py
        return render_closeup(scene)
    if "section" in scene or "panels" in scene:
        from section import render_section   # road sections and panels: scripts/scenes/section.py
        return render_section(scene)
    view = scene.get("view") or {}
    svg = Svg(float(view.get("width", 44)), tuple(view.get("center", [0, 0])))
    L = Layout(scene["road"])
    draw_road(svg, L)
    draw_tram(svg, L)
    if scene.get("houses"):
        draw_houses(svg, L, scene["houses"])
    if scene.get("railway"):
        draw_railway(svg, L, scene["railway"])
    draw_markings(svg, L)
    if L.mud:
        draw_mud(svg, L)
    for lt in scene.get("lights") or []:
        draw_light(svg, L, lt)
    for s in scene.get("signs") or []:
        draw_sign(svg, L, s)
    vehicles = scene.get("vehicles") or []
    colors = []
    free = [c for c in DEFAULT_COLORS if c not in {v.get("color") for v in vehicles}]
    for v in vehicles:
        colors.append(v.get("color") or (free.pop(0) if free else "gray"))
    for v, col in zip(vehicles, colors):
        if v["kind"] == "tram" and "color" not in v:
            col = "yellow"
        draw_vehicle(svg, L, v, col)
    # straight arrows first, turns on top
    order = sorted(zip(vehicles, colors), key=lambda vc: 0 if vc[0].get("move", "none") == "straight" else 1)
    for v, col in order:
        cmds = move_path(L, v)
        if cmds:
            colr = ARROW[col if v["kind"] != "tram" or "color" in v else "yellow"]
            draw_path_arrow(svg, cmds, colr, "#000000" if colr == "#FFFFFF" else "#FFFFFF")
    for a in scene.get("arrows") or []:
        col = ARROW_FREE[a.get("color", "black")]
        cmds = [("M", [tuple(a["points"][0])])] + [("L", [tuple(p)]) for p in a["points"][1:]]
        draw_path_arrow(svg, cmds, col, "#000000" if col == "#FFFFFF" else "#FFFFFF")
    for p in scene.get("pedestrians") or []:
        draw_person(svg, tuple(p["at"]), p["heading"], C["person"], 1.5)
    if scene.get("controller"):
        draw_controller(svg, scene["controller"])
    taken = picture_boxes(L, scene)
    for v in vehicles:
        if v.get("label"):
            pt = label_point(L, v, taken, (svg.x0, svg.y1 - svg.hm, svg.x0 + svg.wm, svg.y1))
            taken.append((pt[0] - LABEL_R, pt[1] - LABEL_R, pt[0] + LABEL_R, pt[1] + LABEL_R))
            draw_label(svg, pt, v["label"])
    for p in scene.get("pedestrians") or []:
        if p.get("label"):
            draw_label(svg, (p["at"][0] + 1.8, p["at"][1] + 1.8), p["label"])
    rw = scene.get("railway") or {}
    if rw.get("panel"):
        from closeup import crossing_panel   # the crossing light large: scripts/scenes/closeup.py
        svg.add(crossing_panel(rw.get("signal", "none"), svg.hm * PX))
    c = scene.get("controller") or {}
    if c.get("panel"):
        from controller import pose_panel   # the controller's arms, large: scripts/scenes/controller.py
        svg.add(pose_panel(c["pose"], c.get("tool", "none"), svg.hm * PX))
    return svg.render()
