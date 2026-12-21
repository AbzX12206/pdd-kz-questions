"""Road section pictures (format 1, "section" and "panels"): a straight piece of road seen from above.

The road runs up and down the picture (north up). A section is a list of strips across the road, from the
left edge of the picture to the right: carriageways with their lanes, medians, shoulders, sidewalks, lawns,
tram tracks, cycle paths, fences, a railway along the road. Overlays lie across the strips: a crosswalk,
a route-vehicle stop, a railway crossing the road, a refuge island; vehicles and pedestrians stand on strips.

"panels": 2-4 sections in one picture, side by side (four: 2 x 2), all at the same scale, each with its
number 1, 2, 3, 4 in the top left corner. The question asks in which panel something is shown.

Every element is drawn after a definition in the rules (data/sources/pdd_text_kk.md); ELEMENTS below names
the point for each. docs/SCENE_FORMAT.md describes the JSON.
"""
from __future__ import annotations

from render import (ARROW_FREE, BODY, C, DEFAULT_COLORS, HEADING_DEG, LANE, PX, SIZE, draw_path_arrow, draw_person,
                    draw_vehicle_at, f)

# kind -> (rule_ref of the definition or of the marking it is drawn with, default width in metres)
ELEMENTS = {
    "carriageway": ("п. 2 28)", None),          # width = its lanes
    "median": ("п. 2 11)", None),               # by style
    "shoulder": ("п. 2 26)", 2.5),
    "sidewalk": ("п. 2 59)", 3.0),
    "grass": ("п. 2 16)", 2.0),
    "tram": ("п. 2 24)", 7.0),
    "bike_path": ("п. 2 14)", 2.5),
    "fence": ("2-қосымша, 2.6", 0.4),
    "railway": ("п. 2 57)", 5.0),
    "ground": ("п. 2 24)", 2.0),               # land outside the road: no definition is shown with it
}
LANE_REFS = {"": "п. 2 38)", "bus": "2-қосымша, 1.23", "bike": "п. 2 15)"}
OVERLAY_REFS = {"crosswalk": "п. 2 20)", "stop": "2-қосымша, 1.17", "railway_crossing": "п. 2 57)",
                "island": "2-қосымша, 2.7"}
MEDIAN_WIDTH = {"grass": 3.0, "kerb": 1.6, "barrier": 1.6}
LANE_WIDTH = {"": LANE, "bus": LANE, "bike": 1.5}

COL = {
    "ground": "#EFEADF", "gravel": "#C2AE86", "gravel_dot": "#7D6A4A", "paving": "#E2E2DC",
    "kerb_edge": "#8D9189", "barrier": "#9EA7AD", "post": "#455A64", "bike": "#B5594B", "ballast": "#B8ADA4",
    "walk": "#DCDCD5", "walk_grid": "#BFBFB7", "yellow": "#FFD600", "shelter": "#546E7A", "shelter_roof": "#90CAF9", "frame": "#37474F", "gap": "#FFFFFF",
}

PANEL_H = {1: 30.0, 2: 30.0, 3: 30.0, 4: 22.0}   # metres along the road shown in one panel
GAP = 1.0                                         # metres of white between panels
MIN_PANEL_W = 16.0


class FreeSvg:
    """Like render.Svg, but any size: x0, top y, width, height in metres."""

    def __init__(self, x0, y1, wm, hm):
        self.x0, self.y1, self.wm, self.hm = x0, y1, wm, hm
        self.parts: list[str] = []

    def p(self, pt):
        return ((pt[0] - self.x0) * PX, (self.y1 - pt[1]) * PX)

    def add(self, s: str):
        self.parts.append(s)

    def rect(self, xa, ya, xb, yb, fill):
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


# ---------------------------------------------------------------- geometry

def lane_spec(code: str):
    """'N', 'S', 'N:bus', 'S:bike' -> (direction, use)."""
    d, _, use = code.partition(":")
    return d, use


def strip_width(s: dict) -> float:
    k = s["kind"]
    if k == "carriageway":
        w = sum(LANE_WIDTH[lane_spec(c)[1]] for c in s["lanes"])
        if s.get("island"):
            w += 2.0
        return w
    if k == "median":
        return float(s.get("width", MEDIAN_WIDTH[s.get("style", "grass")]))
    return float(s.get("width", ELEMENTS[k][1]))


def section_width(sec: dict) -> float:
    return sum(strip_width(s) for s in sec["strips"])


class Geo:
    """Positions of the strips and lanes of one section inside its panel."""

    def __init__(self, sec: dict, x0: float, pw: float, y0: float, ph: float):
        self.sec, self.y0, self.ph = sec, y0, ph
        self.bottom, self.top = y0 - ph / 2, y0 + ph / 2
        self.left, self.right = x0, x0 + pw
        x = x0 + (pw - section_width(sec)) / 2
        self.x = []            # (xa, xb) per strip
        for s in sec["strips"]:
            w = strip_width(s)
            self.x.append((x, x + w))
            x += w

    def lanes(self, i):
        """[(xa, xb, direction, use)] of carriageway strip i, left to right; and the island gap (xa, xb) or None."""
        s = self.sec["strips"][i]
        x = self.x[i][0]
        out, gap = [], None
        prev = None
        for code in s["lanes"]:
            d, use = lane_spec(code)
            if s.get("island") and prev is not None and prev != d and gap is None:
                gap = (x, x + 2.0)
                x += 2.0
            w = LANE_WIDTH[use]
            out.append((x, x + w, d, use))
            x += w
            prev = d
        return out, gap

    def lane_centre(self, i, lane):
        lanes, _ = self.lanes(i)
        xa, xb, d, _ = lanes[lane - 1]
        return (xa + xb) / 2, d


# ---------------------------------------------------------------- strips

def _gaps(g):
    """y ranges where longitudinal lines stop: the crosswalk."""
    cw = g.sec.get("crosswalk")
    if not cw:
        return []
    y, w = g.y0 + float(cw.get("at", 0)), float(cw.get("width", 4.0))
    return [(y - w / 2 - 0.3, y + w / 2 + 0.3)]


def _vline(svg, g, x, color, w):
    """A solid line along the whole panel, broken at the crosswalk."""
    y = g.bottom
    for a, b in _gaps(g) + [(g.top, g.top)]:
        if a > y:
            svg.line((x, y), (x, a), color, w)
        y = max(y, b)


def _dashes(svg, x, ya, yb, w=0.15, dash=3.0, gap=3.0, color=None, g=None):
    holes = _gaps(g) if g else []
    y = ya + 0.5
    while y < yb:
        e = min(y + dash, yb)
        if not any(y < hb and e > ha for ha, hb in holes):
            svg.line((x, y), (x, e), color or C["mark"], w)
        y += dash + gap


def _polyline(svg, g, pts, color, w):
    """A line through pts (y increasing), broken at the crosswalk."""
    holes = _gaps(g)
    for (xa, ya), (xb, yb) in zip(pts, pts[1:]):
        cuts = [ya]
        for ha, hb in holes:
            if hb > ya and ha < yb:
                cuts += [max(ha, ya), min(hb, yb)]
        cuts.append(yb)
        at = lambda y: xa + (xb - xa) * (y - ya) / (yb - ya) if yb != ya else xa
        for k in range(0, len(cuts), 2):
            if cuts[k + 1] > cuts[k]:
                svg.line((at(cuts[k]), cuts[k]), (at(cuts[k + 1]), cuts[k + 1]), color, w)


ISLAND_TAPER = 5.0   # m: the centre line spreads round an island over this length


def _island_lines(svg, g, s, left, right):
    """The centre line (1.1, or 1.3 when center_line is double) in the middle of the carriageway; along the island
    (plus a taper at both ends) it parts and goes round the island at the edges of the island gap."""
    isl = s["island"]
    y, ln = float(isl.get("at", 0)) + g.y0, float(isl.get("length", 10))
    ya, yb = y - ln / 2, y + ln / 2
    cx = (left + right) / 2
    double = s.get("center_line", "solid") == "double"
    for side, edge in ((-1, left), (1, right)):
        off = cx + side * 0.15 if double else cx
        pts = [(off, g.bottom), (off, ya - ISLAND_TAPER), (edge, ya), (edge, yb), (off, yb + ISLAND_TAPER), (off, g.top)]
        _polyline(svg, g, pts, C["mark"], 0.12 if double else 0.15)


def _kerb(svg, x, g):
    svg.line((x, g.bottom), (x, g.top), COL["kerb_edge"], 0.25)


def _bicycle(svg, cx, cy, color):
    """Bicycle symbol (outline) seen from the side, about 1.3 m long, as painted on a cycle lane or path."""
    X, Y = svg.p((cx, cy))
    svg.add(f'<g transform="translate({f(X)} {f(Y)})">'
            f'<circle cx="-4.5" cy="2" r="3.2" fill="none" stroke="{color}" stroke-width="1.2"/>'
            f'<circle cx="4.5" cy="2" r="3.2" fill="none" stroke="{color}" stroke-width="1.2"/>'
            f'<path d="M-4.5 2 L-1 -3 L3.5 -3 L4.5 2 M-1 -3 L0 2 L3.5 -3 M-2 -4.5 L0 -4.5 M3.5 -3 L3 -5.5 L5 -5.5" '
            f'fill="none" stroke="{color}" stroke-width="1.2" stroke-linecap="round"/></g>')


def draw_carriageway(svg, g: Geo, i: int):
    s = g.sec["strips"][i]
    xa, xb = g.x[i]
    svg.rect(xa, g.bottom, xb, g.top, C["asphalt"])
    lanes, gap = g.lanes(i)
    # lines between neighbouring lanes
    for (a0, a1, da, ua), (b0, b1, db, ub) in zip(lanes, lanes[1:]):
        x = a1 if a1 == b0 else None
        if x is None:          # the island gap lies between them: the centre line goes round the island
            _island_lines(svg, g, s, a1, b0)
            continue
        if da != db:
            cl = s.get("center_line", "solid")
            if cl == "solid":
                _vline(svg, g, x, C["mark"], 0.15)
            elif cl == "double":
                for d in (-0.15, 0.15):
                    _vline(svg, g, x + d, C["mark"], 0.12)
            elif cl == "dashed":
                _dashes(svg, x, g.bottom, g.top, g=g)
        elif ua or ub:         # a special lane is set off by a solid line (1.1)
            _vline(svg, g, x, C["mark"], 0.15)
        elif s.get("lane_line", "dashed") == "solid":
            _vline(svg, g, x, C["mark"], 0.15)
        elif s.get("lane_line", "dashed") == "dashed":
            _dashes(svg, x, g.bottom, g.top, g=g)
    if s.get("edge_lines"):
        for x in (xa + 0.45, xb - 0.45):
            _vline(svg, g, x, C["mark"], 0.15)
    # special lanes: the letter А of 1.23, the bicycle of a cycle lane; upright for the reader
    for (l0, l1, d, use) in lanes:
        cx = (l0 + l1) / 2
        # below the direction arrows (top - 9 m .. top - 5 m)
        if use == "bus":
            for y in (g.y0 - g.ph * 0.37, g.y0 + g.ph * 0.14):
                X, Y = svg.p((cx, y))
                svg.add(f'<text x="{f(X)}" y="{f(Y + 10)}" font-size="28" font-weight="700" text-anchor="middle" fill="{C["mark"]}">А</text>')
        elif use == "bike":
            for y in (g.y0 - g.ph * 0.37, g.y0 + g.ph * 0.14):
                _bicycle(svg, cx, y, C["mark"])
    if s.get("arrows"):
        # explanatory arrows (not road marking): the direction of traffic in each lane, near the top of the panel
        for (l0, l1, d, use) in lanes:
            cx = (l0 + l1) / 2
            y0 = g.top - 7.0
            a, b = ((cx, y0 - 2.0), (cx, y0 + 2.0)) if d == "N" else ((cx, y0 + 2.0), (cx, y0 - 2.0))
            draw_path_arrow(svg, [("M", [a]), ("L", [b])], ARROW_FREE["black"], "#FFFFFF")
    if gap:
        isl = s["island"]
        y, ln = float(isl.get("at", 0)) + g.y0, float(isl.get("length", 10))
        x0, x1 = gap[0] + 0.15, gap[1] - 0.15
        # a raised island with a kerb; 2.7 (black and white) on its kerb at both ends
        svg.rect(x0, y - ln / 2, x1, y + ln / 2, C["kerb"])
        for yy in (y - ln / 2, y + ln / 2 - 0.5):
            for k in range(4):
                xx = x0 + k * (x1 - x0) / 4
                svg.rect(xx, yy, xx + (x1 - x0) / 4, yy + 0.5, "#212121" if k % 2 == 0 else "#FFFFFF")
        for x in (x0 + 0.1, x1 - 0.1):
            svg.line((x, y - ln / 2), (x, y + ln / 2), COL["kerb_edge"], 0.2)


def draw_median(svg, g: Geo, i: int):
    s = g.sec["strips"][i]
    xa, xb = g.x[i]
    style = s.get("style", "grass")
    if style == "grass":
        svg.rect(xa, g.bottom, xb, g.top, C["grass"])
        _kerb(svg, xa + 0.12, g)
        _kerb(svg, xb - 0.12, g)
    elif style == "kerb":
        svg.rect(xa, g.bottom, xb, g.top, C["kerb"])
        _kerb(svg, xa + 0.12, g)
        _kerb(svg, xb - 0.12, g)
    else:  # barrier: a steel barrier on posts on a narrow strip
        svg.rect(xa, g.bottom, xb, g.top, C["kerb"])
        cx = (xa + xb) / 2
        svg.line((cx, g.bottom), (cx, g.top), COL["barrier"], 0.35)
        svg.line((cx, g.bottom), (cx, g.top), COL["post"], 0.08)
        y = g.bottom + 1.0
        while y < g.top:
            svg.rect(cx - 0.2, y - 0.2, cx + 0.2, y + 0.2, COL["post"])
            y += 2.0


def draw_shoulder(svg, g: Geo, i: int):
    xa, xb = g.x[i]
    svg.rect(xa, g.bottom, xb, g.top, COL["gravel"])
    # gravel: a fixed pattern of small dots
    k = 0
    y = g.bottom + 0.4
    while y < g.top:
        x = xa + (0.35 if k % 2 == 0 else 0.8)
        while x < xb - 0.2:
            svg.circle((x, y), 0.07, COL["gravel_dot"])
            x += 0.9
        y += 0.6
        k += 1


def draw_sidewalk(svg, g: Geo, i: int):
    xa, xb = g.x[i]
    svg.rect(xa, g.bottom, xb, g.top, COL["walk"])
    # paving: a grid of 1 m slabs
    y = g.bottom + 1.0
    while y < g.top:
        svg.line((xa, y), (xb, y), COL["walk_grid"], 0.05)
        y += 1.0
    x = xa + 1.0
    while x < xb - 0.1:
        svg.line((x, g.bottom), (x, g.top), COL["walk_grid"], 0.05)
        x += 1.0
    # kerb stone towards a carriageway or a cycle path next to it
    strips = g.sec["strips"]
    if i > 0 and strips[i - 1]["kind"] in ("carriageway", "bike_path"):
        _kerb(svg, xa + 0.12, g)
    if i + 1 < len(strips) and strips[i + 1]["kind"] in ("carriageway", "bike_path"):
        _kerb(svg, xb - 0.12, g)


def draw_grass(svg, g: Geo, i: int):
    xa, xb = g.x[i]
    svg.rect(xa, g.bottom, xb, g.top, C["grass"])


def draw_ground(svg, g: Geo, i: int):
    xa, xb = g.x[i]
    svg.rect(xa, g.bottom, xb, g.top, COL["ground"])


def _rails(svg, x, g, sleepers=True):
    """One track along the road, centre x."""
    if sleepers:
        y = g.bottom + 0.3
        while y < g.top:
            svg.rect(x - 1.25, y, x + 1.25, y + 0.3, C["sleeper"])
            y += 0.9
    for d in (-0.76, 0.76):
        svg.line((x + d, g.bottom), (x + d, g.top), C["rail"], 0.2)
        svg.line((x + d, g.bottom), (x + d, g.top), "#5D6D7A", 0.08)


def draw_tram(svg, g: Geo, i: int):
    s = g.sec["strips"][i]
    xa, xb = g.x[i]
    if s.get("bed", "separate") == "level":   # tracks in the asphalt, level with the carriageway
        svg.rect(xa, g.bottom, xb, g.top, C["asphalt"])
        for x in ((xa + xb) / 2 - 1.75, (xa + xb) / 2 + 1.75):
            _rails(svg, x, g, sleepers=False)
    else:                                     # own bed with kerbs
        svg.rect(xa, g.bottom, xb, g.top, COL["ballast"])
        _kerb(svg, xa + 0.12, g)
        _kerb(svg, xb - 0.12, g)
        for x in ((xa + xb) / 2 - 1.75, (xa + xb) / 2 + 1.75):
            _rails(svg, x, g)


def draw_bike_path(svg, g: Geo, i: int):
    xa, xb = g.x[i]
    svg.rect(xa, g.bottom, xb, g.top, COL["bike"])
    _kerb(svg, xa + 0.12, g)
    _kerb(svg, xb - 0.12, g)
    for y in (g.y0 - g.ph * 0.25, g.y0 + g.ph * 0.25):
        _bicycle(svg, (xa + xb) / 2, y, "#FFFFFF")


def draw_fence(svg, g: Geo, i: int):
    xa, xb = g.x[i]
    svg.rect(xa, g.bottom, xb, g.top, COL["ground"])
    cx = (xa + xb) / 2
    svg.line((cx, g.bottom), (cx, g.top), COL["post"], 0.12)
    y = g.bottom + 0.75
    while y < g.top:
        svg.rect(cx - 0.17, y - 0.17, cx + 0.17, y + 0.17, COL["post"])
        y += 1.5


def draw_railway_strip(svg, g: Geo, i: int):
    xa, xb = g.x[i]
    svg.rect(xa, g.bottom, xb, g.top, COL["ballast"])
    _rails(svg, (xa + xb) / 2, g)


DRAW = {"carriageway": draw_carriageway, "median": draw_median, "shoulder": draw_shoulder,
        "sidewalk": draw_sidewalk, "grass": draw_grass, "ground": draw_ground, "tram": draw_tram,
        "bike_path": draw_bike_path, "fence": draw_fence, "railway": draw_railway_strip}


# ---------------------------------------------------------------- overlays

def draw_crosswalk(svg, g: Geo, cw: dict):
    """1.14.1 zebra across every carriageway (and level tram tracks) of the section, not across the island."""
    y = g.y0 + float(cw.get("at", 0))
    w = float(cw.get("width", 4.0))
    for i, s in enumerate(g.sec["strips"]):
        if s["kind"] == "carriageway":
            lanes, gap = g.lanes(i)
            spans = [(lanes[0][0], gap[0]), (gap[1], lanes[-1][1])] if gap else [(g.x[i][0], g.x[i][1])]
        elif s["kind"] == "tram" and s.get("bed") == "level":
            spans = [g.x[i]]
        else:
            continue
        for xa, xb in spans:
            x = xa + 0.25
            while x + 0.5 <= xb - 0.1:
                svg.rect(x, y - w / 2, x + 0.5, y + w / 2, C["mark"])
                x += 1.0


def draw_stop(svg, g: Geo, st: dict):
    """1.17: a yellow zigzag along the kerb lane where route vehicles stop; a shelter on the sidewalk."""
    i = st["strip"]
    lanes, _ = g.lanes(i)
    side = st.get("side", "right")
    l0, l1, _, _ = lanes[-1] if side == "right" else lanes[0]
    y = g.y0 + float(st.get("at", 0))
    ln = float(st.get("length", 16))
    # the zigzag stays inside the kerb lane, within about a metre of the kerb
    inner, outer = (l1 - 1.3, l1 - 0.25) if side == "right" else (l0 + 1.3, l0 + 0.25)
    pts = []
    k = 0
    yy = y - ln / 2
    while yy <= y + ln / 2 + 0.01:
        pts.append((outer if k % 2 == 0 else inner, yy))
        yy += 2.0
        k += 1
    d = " ".join(("M" if n == 0 else "L") + f"{f(svg.p(p)[0])} {f(svg.p(p)[1])}" for n, p in enumerate(pts))
    svg.add(f'<path d="{d}" fill="none" stroke="{COL["yellow"]}" stroke-width="2" stroke-linejoin="miter"/>')
    if st.get("shelter", True):
        j = i + 1 if side == "right" else i - 1
        xa, xb = g.x[j]
        x0 = xb - 1.6 if side == "right" else xa + 0.2
        x1 = x0 + 1.4
        svg.rect(x0, y - 2.5, x1, y + 2.5, COL["shelter_roof"])
        (X0, Y0), (X1, Y1) = svg.p((x0, y + 2.5)), svg.p((x1, y - 2.5))
        svg.add(f'<rect x="{f(X0)}" y="{f(Y0)}" width="{f(X1 - X0)}" height="{f(Y1 - Y0)}" fill="none" stroke="{COL["shelter"]}" stroke-width="2"/>')


def draw_railway_crossing(svg, g: Geo, rc: dict):
    """A railway across the whole section (one track); barriers, if any, on the right of each approach."""
    y = g.y0 + float(rc.get("at", 0))
    x = g.left
    while x < g.right:
        svg.rect(x, y - 1.25, min(x + 0.3, g.right), y + 1.25, C["sleeper"])
        x += 0.9
    for d in (-0.76, 0.76):
        svg.line((g.left, y + d), (g.right, y + d), C["rail"], 0.2)
        svg.line((g.left, y + d), (g.right, y + d), "#5D6D7A", 0.08)
    barrier = rc.get("barrier", "none")
    if barrier == "none":
        return
    for i, s in enumerate(g.sec["strips"]):
        if s["kind"] != "carriageway":
            continue
        lanes, _ = g.lanes(i)
        for direction, yb in (("N", y - 6.0), ("S", y + 6.0)):
            ls = [l for l in lanes if l[2] == direction]
            if not ls:
                continue
            xa, xb = min(l[0] for l in ls), max(l[1] for l in ls)
            pivot = xb + 0.6 if direction == "N" else xa - 0.6
            svg.circle((pivot, yb), 0.45, "#37474F")
            n = 6
            if barrier == "closed":
                length = xb - xa + 0.4
                for k in range(n):
                    a0 = pivot - (k * length / n if direction == "N" else -k * length / n)
                    a1 = a0 - (length / n if direction == "N" else -length / n)
                    svg.rect(min(a0, a1), yb - 0.25, max(a0, a1), yb + 0.25, "#D32F2F" if k % 2 == 0 else "#FFFFFF")
            else:
                for k in range(n):
                    b0 = yb - k * 0.55 if direction == "N" else yb + k * 0.55
                    b1 = b0 - 0.55 if direction == "N" else b0 + 0.55
                    svg.rect(pivot - 0.25, min(b0, b1), pivot + 0.25, max(b0, b1), "#D32F2F" if k % 2 == 0 else "#FFFFFF")


def vehicle_place(g: Geo, v: dict):
    """Centre and heading of a vehicle standing on a strip; heading from its lane (cycle path: v['heading'])."""
    i = v["strip"]
    s = g.sec["strips"][i]
    y = g.y0 + float(v.get("at", 0))
    if s["kind"] == "carriageway":
        x, d = g.lane_centre(i, int(v.get("lane", 1)))
    else:
        xa, xb = g.x[i]
        if s["kind"] == "tram":
            x = (xa + xb) / 2 + (1.75 if int(v.get("lane", 1)) == 2 else -1.75)
        else:
            x = (xa + xb) / 2
        d = v.get("heading", "N")
    return (x, y), d


def draw_section(svg, sec: dict, x0, pw, y0, ph):
    g = Geo(sec, x0, pw, y0, ph)
    svg.rect(x0, g.bottom, x0 + pw, g.top, COL["ground"])
    for i, s in enumerate(sec["strips"]):
        DRAW[s["kind"]](svg, g, i)
    if sec.get("railway_crossing"):
        draw_railway_crossing(svg, g, sec["railway_crossing"])
    if sec.get("crosswalk"):
        draw_crosswalk(svg, g, sec["crosswalk"])
    if sec.get("stop"):
        draw_stop(svg, g, sec["stop"])
    vehicles = sec.get("vehicles") or []
    free = [c for c in DEFAULT_COLORS if c not in {v.get("color") for v in vehicles}]
    for v in vehicles:
        col = v.get("color") or ("yellow" if v["kind"] == "tram" else (free.pop(0) if free else "gray"))
        centre, d = vehicle_place(g, v)
        draw_vehicle_at(svg, centre, d, v, col)
    for p in sec.get("pedestrians") or []:
        i = p["strip"]
        xa, xb = g.x[i]
        x = xa + (xb - xa) * float(p.get("pos", 0.5))
        draw_person(svg, (x, g.y0 + float(p.get("at", 0))), p.get("heading", "N"), C["person"], 1.5)
    return g


def panel_frames(n: int, pw: float):
    """[(x0, y0)] of the panel centres' left edge and middle, for n panels of width pw."""
    ph = PANEL_H[n]
    if n == 4:
        return [(0.0, ph / 2 + GAP / 2), (pw + GAP, ph / 2 + GAP / 2),
                (0.0, -ph / 2 - GAP / 2), (pw + GAP, -ph / 2 - GAP / 2)]
    return [(k * (pw + GAP), 0.0) for k in range(n)]


def panel_width(sections) -> float:
    return max(MIN_PANEL_W, max(section_width(s) for s in sections) + 2.0)


def layout(scene: dict):
    """(svg, [(section, x0, pw, y0, ph, label)]) for a scene with "section" or "panels"."""
    if scene.get("panels"):
        panels = scene["panels"]
        secs = [p["section"] for p in panels]
        labels = [p["label"] for p in panels]
    else:
        secs, labels = [scene["section"]], [None]
    n = len(secs)
    pw, ph = panel_width(secs), PANEL_H[n]
    frames = panel_frames(n, pw)
    cols = 2 if n == 4 else n
    rows = 2 if n == 4 else 1
    wm = cols * pw + (cols - 1) * GAP
    hm = rows * ph + (rows - 1) * GAP
    svg = FreeSvg(0.0, hm / 2, wm, hm)
    return svg, [(s, x0, pw, y0, ph, lab) for s, (x0, y0), lab in zip(secs, frames, labels)]


def render_section(scene: dict) -> str:
    svg, items = layout(scene)
    svg.rect(svg.x0, svg.y1 - svg.hm, svg.x0 + svg.wm, svg.y1, COL["gap"])
    for sec, x0, pw, y0, ph, label in items:
        draw_section(svg, sec, x0, pw, y0, ph)
        if label:
            X, Y = svg.p((x0, y0 + ph / 2))
            svg.add(f'<rect x="{f(X + 6)}" y="{f(Y + 6)}" width="30" height="30" rx="6" fill="#FFFFFF" stroke="{COL["frame"]}" stroke-width="2"/>')
            svg.add(f'<text x="{f(X + 21)}" y="{f(Y + 28)}" font-size="22" font-weight="700" text-anchor="middle" fill="#111111">{label}</text>')
    return svg.render()


def vehicle_boxes(scene: dict):
    """[(panel index, vehicle index, (x0, y0, x1, y1), panel box)] for the checks."""
    svg, items = layout(scene)
    out = []
    for pi, (sec, x0, pw, y0, ph, _) in enumerate(items):
        g = Geo(sec, x0, pw, y0, ph)
        for vi, v in enumerate(sec.get("vehicles") or []):
            (cx, cy), d = vehicle_place(g, v)
            length, width = SIZE[v["kind"]]
            hx, hy = (width / 2, length / 2) if d in ("N", "S") else (length / 2, width / 2)
            out.append((pi, vi, (cx - hx, cy - hy, cx + hx, cy + hy), (x0, g.bottom, x0 + pw, g.top)))
    return out


__all__ = ["render_section", "ELEMENTS", "LANE_REFS", "OVERLAY_REFS", "vehicle_boxes", "Geo", "layout",
           "strip_width", "lane_spec", "BODY", "HEADING_DEG"]
