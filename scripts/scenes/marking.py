"""Road markings of appendix 2 to the Rules, each in a small picture (scene key "marking", from version 0.5.0-pre8):
horizontal markings in a top view, vertical markings 2.1-2.7 in a front view (see the second part of the file).

North is up; the road runs west-east unless said otherwise; right-hand traffic: eastbound lanes are south of the
centre. The shapes follow figure 3 «Жол таңбасы» of the Rules (the official scheme of horizontal markings):

- 1.9   two parallel dashed lines (long dashes, short gaps) bounding the reversible lanes;
- 1.10  yellow dashed line on the kerb / at the edge of the carriageway;
- 1.14.2 zebra with small arrows showing the pedestrians' direction;
- 1.15  two lines of white squares across the carriageway where a cycle track crosses it;
- 1.16.1 / 1.16.2 / 1.16.3  island of slanted stripes bounded by solid lines: between opposite flows / where a flow
        of one direction divides / where flows merge;
- 1.17  yellow zigzag at the kerb;
- 1.18  lane arrows before a junction (with a dead-end variant: the turn arrow ends with a bar across it);
- 1.19  curved arrows before a narrowing (the lane ends, traffic moves over);
- 1.20  triangle on the lane (apex towards the driver) before the give-way line 1.13;
- 1.22  road (route) number painted in the lane;
- 1.23  letter «А» in a lane reserved for route vehicles;
- 1.28  yellow box with crossing diagonal lines over the junction.

Drawn in metres with render.Svg (10 px per metre, picture 44 x 27.5 m).
"""
from __future__ import annotations

import render
from render import Svg, C, LANE, draw_vehicle_at, f

YELLOW = "#FFD600"
WHITE = C["mark"]
W2 = 22.0                    # half width of the picture, m
H2 = 13.75                   # half height


def _ground(svg: Svg):
    svg.rect_world(-W2 - 1, -H2 - 1, W2 + 1, H2 + 1, C["grass"])


def _road_ew(svg: Svg, south: int, north: int, y0: float = 0.0, x0: float = -W2 - 1, x1: float = W2 + 1,
             walk: bool = True):
    """A west-east carriageway: `south` eastbound lanes below y0, `north` westbound lanes above. Returns the y of
    lane centres: (eastbound from the centre out, westbound from the centre out)."""
    ys, yn = y0 - south * LANE, y0 + north * LANE
    if walk:
        svg.rect_world(x0, ys - 3.2, x1, ys, C["walk"])
        svg.rect_world(x0, yn, x1, yn + 3.2, C["walk"])
        svg.rect_world(x0, ys - 0.3, x1, ys, C["kerb"])
        svg.rect_world(x0, yn, x1, yn + 0.3, C["kerb"])
    svg.rect_world(x0, ys, x1, yn, C["asphalt"])
    east = [y0 - (k + 0.5) * LANE for k in range(south)]
    west = [y0 + (k + 0.5) * LANE for k in range(north)]
    return east, west


def _hline(svg, y, x0, x1, w=0.15, col=WHITE):
    svg.rect_world(x0, y - w / 2, x1, y + w / 2, col)


def _dashed(svg, y, x0, x1, dash, gap, w=0.15, col=WHITE, phase=0.0):
    x = x0 + phase
    while x < x1:
        _hline(svg, y, max(x, x0), min(x + dash, x1), w, col)
        x += dash + gap


def _arrow_shape(kind: str):
    """Lane arrow 1.18 pointing east, in metres relative to its tail at (0, 0). kind: straight, right, left,
    straight_right, straight_left, left_deadend, right_deadend."""
    shaft = [("M", 0, 0), ("L", 3.2, 0)]
    paths = []
    heads = []
    if "straight" in kind or kind in ("straight",):
        paths.append([(0, 0), (4.2, 0)])
        heads.append(((5.0, 0), (1, 0)))
    for side, sgn in (("left", 1), ("right", -1)):
        if side in kind:
            if kind.endswith("deadend"):
                paths.append([(0, 0), (3.0, 0), (3.0, sgn * 1.6)])
                heads.append(("bar", (3.0, sgn * 1.6)))
            else:
                start = 1.4 if "straight" in kind else 3.0
                if "straight" not in kind:
                    paths.append([(0, 0), (start, 0)])
                paths.append([(start, 0), (start, sgn * 1.4)])
                heads.append(((start, sgn * 2.1), (0, sgn)))
    return paths, heads


def _lane_arrow(svg: Svg, x: float, y: float, kind: str):
    paths, heads = _arrow_shape(kind)
    for pts in paths:
        for a, b in zip(pts, pts[1:]):
            svg.line((x + a[0], y + a[1]), (x + b[0], y + b[1]), WHITE, 0.3, "butt")
    for h in heads:
        if h[0] == "bar":
            (bx, by) = h[1]
            svg.rect_world(x + bx - 0.75, y + by - 0.15, x + bx + 0.75, y + by + 0.15, WHITE)
            continue
        (tx, ty), (dx, dy) = h
        px, py = -dy, dx
        svg.poly([(x + tx, y + ty), (x + tx - dx * 1.0 + px * 0.55, y + ty - dy * 1.0 + py * 0.55),
                  (x + tx - dx * 1.0 - px * 0.55, y + ty - dy * 1.0 - py * 0.55)], WHITE)


def _car(svg, x, y, heading="E", kind="car", you=True, color="blue"):
    v = {"kind": kind}
    if you:
        v["role"] = "you"
    draw_vehicle_at(svg, (x, y), heading, v, color)


def _reversible_gantry(svg: Svg, x: float, ys: list, states: list):
    """A gantry across the road at x with a reversible light over each lane centre in ys. states: off | x | down."""
    svg.rect_world(x - 0.25, min(ys) - 2.6, x + 0.25, max(ys) + 2.6, "#90A4AE")
    for y, st in zip(ys, states):
        svg.rect_world(x - 0.9, y - 0.9, x + 0.9, y + 0.9, C["housing"])
        X, Y = svg.p((x, y))
        if st == "x":
            col = C["red"]
            svg.add(f'<path d="M{f(X - 5)} {f(Y - 5)} L{f(X + 5)} {f(Y + 5)} M{f(X + 5)} {f(Y - 5)} L{f(X - 5)} {f(Y + 5)}" '
                    f'fill="none" stroke="{col}" stroke-width="2.4" stroke-linecap="round"/>')
        elif st == "down":
            # seen by an eastbound driver: "down" on the face points along the lane, drawn as an arrow to the east
            svg.add(f'<polygon points="{f(X + 6)},{f(Y)} {f(X - 1)},{f(Y - 5)} {f(X - 1)},{f(Y - 2)} {f(X - 6)},{f(Y - 2)} '
                    f'{f(X - 6)},{f(Y + 2)} {f(X - 1)},{f(Y + 2)} {f(X - 1)},{f(Y + 5)}" fill="{C["green"]}"/>')
        else:
            svg.add(f'<path d="M{f(X - 4)} {f(Y - 4)} L{f(X + 4)} {f(Y + 4)} M{f(X + 4)} {f(Y - 4)} L{f(X - 4)} {f(Y + 4)}" '
                    f'fill="none" stroke="#4A4A4A" stroke-width="1.6"/>')


# ---------------------------------------------------------------- the markings

def m_1_9(svg: Svg, m: dict):
    # five lanes as in the official scheme: 1.5 | 1.9 | 1.9 | 1.5; the middle lane is reversible
    _ground(svg)
    y0 = -8.75
    svg.rect_world(-W2 - 1, y0 - 2.5, W2 + 1, y0, C["walk"])
    svg.rect_world(-W2 - 1, -y0, W2 + 1, -y0 + 2.5, C["walk"])
    svg.rect_world(-W2 - 1, y0, W2 + 1, -y0, C["asphalt"])
    b = [y0 + k * LANE for k in range(1, 5)]          # four boundaries south to north
    _dashed(svg, b[0], -W2, W2, 1.5, 4.5)
    _dashed(svg, b[3], -W2, W2, 1.5, 4.5, phase=2.0)
    for yy in (b[1], b[2]):
        for d in (-0.2, 0.2):
            _dashed(svg, yy + d, -W2, W2, 3.0, 1.5, w=0.13)
    lanes = [y0 + (k + 0.5) * LANE for k in range(5)]
    lights = m.get("lights", "none")
    if lights != "none":
        st = {"off": ["off", "off", "off"], "on": ["x", "down", "down"]}[lights]
        # over lanes 2, 3, 4 (south to north) as an eastbound driver sees them: lane 2 and the reversible lane 3
        # open to him, lane 4 closed
        if lights == "on":
            st = ["down", "down", "x"]
        _reversible_gantry(svg, 8.0, lanes[1:4], st)
    you = m.get("you_lane")
    if you:
        _car(svg, -6.0, lanes[you - 1], "E")


def m_1_10(svg: Svg, m: dict):
    _ground(svg)
    east, west = _road_ew(svg, 1, 1, 0.0)
    _dashed(svg, 0, -W2, W2, 3.0, 3.0)
    ye = -LANE
    _dashed(svg, ye - 0.15, -12, W2, 1.0, 1.0, w=0.25, col=YELLOW)       # on the kerb edge
    if m.get("variant") == "taxi":
        _car(svg, 4.0, ye + 1.2, "E", you=True, color="yellow")


def m_1_14_2(svg: Svg, m: dict):
    _ground(svg)
    _road_ew(svg, 2, 2, 0.0)
    _dashed(svg, -LANE, -W2, W2, 3.0, 3.0)
    _dashed(svg, LANE, -W2, W2, 3.0, 3.0)
    _hline(svg, 0, -W2, -3.5, 0.15)
    _hline(svg, 0, 3.5, W2, 0.15)
    # zebra across all four lanes: bars along the road, 0.5 m wide, 4 m long
    y = -2 * LANE + 0.35
    while y < 2 * LANE - 0.3:
        svg.rect_world(-2.0, y, 2.0, y + 0.5, WHITE)
        y += 1.0
    # direction arrows of the pedestrians (1.14.2): small white arrows on the carriageway at both ends of the
    # zebra, beside it, pointing across the road both ways
    for yy in (-2 * LANE + 0.9, 2 * LANE - 0.9):
        for x, sgn in ((-3.6, 1), (-2.9, -1)):
            tip = yy + sgn * 0.55
            svg.poly([(x, tip), (x - 0.3, tip - sgn * 0.45), (x + 0.3, tip - sgn * 0.45)], WHITE)
            svg.rect_world(x - 0.08, min(yy - sgn * 0.55, tip - sgn * 0.45), x + 0.08, max(yy - sgn * 0.55, tip - sgn * 0.45), WHITE)


def m_1_15(svg: Svg, m: dict):
    _ground(svg)
    _road_ew(svg, 1, 1, 0.0)
    _dashed(svg, 0, -W2, -3.0, 3.0, 3.0)
    _dashed(svg, 0, 3.0, W2, 3.0, 3.0)
    # the cycle track crossing north-south, 2.5 m wide, reddish
    for ys, ye in ((LANE + 0.3, H2 + 1), (-H2 - 1, -LANE - 0.3)):
        svg.rect_world(-1.25, ys, 1.25, ye, "#C9826B")
    for x in (-1.25, 1.25):
        y = -LANE + 0.1
        while y < LANE - 0.3:
            svg.rect_world(x - 0.25, y, x + 0.25, y + 0.5, WHITE)
            y += 1.0
    draw_vehicle_at(svg, (0.0, LANE + 4.5), "S", {"kind": "bicycle"}, "green")


def _island(svg: Svg, pts, stripe_dir, gap=1.2):
    """Solid outline (0.15 m) and parallel slanted stripes (0.4 m) clipped to a convex polygon `pts`."""
    import math
    xs = [p[0] for p in pts]
    ys = [p[1] for p in pts]
    dx, dy = stripe_dir
    n = math.hypot(dx, dy)
    dx, dy = dx / n, dy / n
    nx, ny = -dy, dx
    proj = [p[0] * nx + p[1] * ny for p in pts]
    s = min(proj) + gap / 2
    while s < max(proj):
        seg = _clip_line(pts, (nx * s, ny * s), (dx, dy))
        if seg:
            a, b = seg
            svg.line(a, b, WHITE, 0.4)
        s += gap
    for a, b in zip(pts, pts[1:] + pts[:1]):
        svg.line(a, b, WHITE, 0.15)


def _clip_line(poly, p, d):
    """Segment of the line p + t d inside a convex polygon (counter-clockwise or clockwise)."""
    t0, t1 = -1e9, 1e9
    n = len(poly)
    area = sum(poly[i][0] * poly[(i + 1) % n][1] - poly[(i + 1) % n][0] * poly[i][1] for i in range(n))
    sgn = 1 if area > 0 else -1
    for i in range(n):
        a, b = poly[i], poly[(i + 1) % n]
        ex, ey = b[0] - a[0], b[1] - a[1]
        # inside: cross(e, q - a) * sgn >= 0
        num = sgn * (ex * (p[1] - a[1]) - ey * (p[0] - a[0]))
        den = sgn * (ex * d[1] - ey * d[0])
        if abs(den) < 1e-12:
            if num < 0:
                return None
            continue
        t = -num / den
        if den > 0:
            t0 = max(t0, t)
        else:
            t1 = min(t1, t)
    if t0 >= t1:
        return None
    return (p[0] + d[0] * t0, p[1] + d[1] * t0), (p[0] + d[0] * t1, p[1] + d[1] * t1)


def m_1_16_1(svg: Svg, m: dict):
    # a two-way road (2 + 2 lanes) widens around the start of a median: the island between the opposite flows
    _ground(svg)
    _road_ew(svg, 2, 2, 0.0)
    _dashed(svg, -LANE, -W2, W2, 3.0, 3.0)
    _dashed(svg, LANE, -W2, W2, 3.0, 3.0)
    _hline(svg, 0, -W2, -14.0, 0.15)
    _island(svg, [(-14.0, 0.0), (-4.0, -1.2), (W2 + 1, -1.2), (W2 + 1, 1.2), (-4.0, 1.2)], (1.0, -1.0), 1.4)
    _car(svg, -12.0, -LANE * 1.5, "E", you=False, color="blue")
    _car(svg, 12.0, LANE * 1.5, "W", you=False, color="red")


def _chevrons(svg: Svg, tri, apex_dir: int, gap=1.6):
    """V-shaped stripes in a triangular island `tri` = (tip, base_a, base_b), each V opening away from the tip."""
    tip, ba, bb = tri
    import math
    for k in range(1, 40):
        t = k * gap + 1.0
        # a point on the island centre line, t metres from the tip
        mx, my = (ba[0] + bb[0]) / 2 - tip[0], (ba[1] + bb[1]) / 2 - tip[1]
        n = math.hypot(mx, my)
        c = (tip[0] + mx / n * t, tip[1] + my / n * t)
        ux, uy = mx / n, my / n
        for sgn in (1, -1):
            d = (ux + sgn * -uy, uy + sgn * ux)          # 45 degrees off the centre line, downstream
            dn = math.hypot(*d)
            seg = _clip_line([tip, ba, bb], c, (d[0] / dn, d[1] / dn))
            if seg:
                a, b = seg
                if (a[0] - c[0]) * d[0] + (a[1] - c[1]) * d[1] < -1e-6:
                    a = c
                svg.line(a, b, WHITE, 0.4)
    for a, b in ((tip, ba), (ba, bb), (bb, tip)):
        svg.line(a, b, WHITE, 0.15)


def m_1_16_2(svg: Svg, m: dict):
    # one direction (eastbound, 2 lanes) divides: an exit lane leaves to the south-east; the island (gore) between
    _ground(svg)
    svg.rect_world(-W2 - 1, 2 * LANE, W2 + 1, 2 * LANE + 2.5, C["walk"])
    svg.rect_world(-W2 - 1, 0.0, W2 + 1, 2 * LANE, C["asphalt"])
    svg.poly([(-14.0, 0.0), (W2 + 1, -12.0), (W2 + 1, 0.0)], C["asphalt"])
    _dashed(svg, LANE, -W2, W2, 3.0, 3.0)
    _hline(svg, 0.075, -W2, -14.0, 0.15)                                 # edge of the carriageway
    _chevrons(svg, ((-6.0, 0.0), (W2 + 1, 0.0), (W2 + 1, -8.5)), 1)
    for y in (LANE * 0.5, LANE * 1.5):
        _car(svg, -17.0, y, "E", you=False, color="blue" if y < LANE else "gray")


def _ladder(svg: Svg, tri, gap=1.6, step=2.4):
    """1.16.3 fill as in figure 3: lines along the road (0.3 m) joined by short diagonals, clipped to `tri`."""
    ys = [p[1] for p in tri]
    lo, hi = min(ys), max(ys)
    levels = []
    y = hi - gap
    while y > lo + 0.3:
        levels.append(y)
        y -= gap
    for y in levels:
        seg = _clip_line(tri, (0.0, y), (1.0, 0.0))
        if seg:
            svg.line(seg[0], seg[1], WHITE, 0.3)
    bands = [hi] + levels
    for top, bot in zip(bands, bands[1:]):
        xs = [p[0] for p in tri]
        x = min(xs) + 0.4
        while x < max(xs):
            a = (x, bot)
            b = (x + (top - bot), top)
            seg = _clip_line(tri, a, (0.70710678, 0.70710678))
            if seg:
                (ax, ay), (bx, by) = seg
                ax, ay = max(ax, a[0]), max(ay, a[1])
                bx, by = min(bx, b[0]), min(by, b[1])
                if bx - ax > 0.3:
                    svg.line((ax, ay), (bx, by), WHITE, 0.3)
            x += step
    for a, b in zip(tri, tri[1:] + tri[:1]):
        svg.line(a, b, WHITE, 0.15)


def m_1_16_3(svg: Svg, m: dict):
    # an on-ramp from the south-west joins the eastbound road (2 lanes): the island where the flows merge,
    # drawn whole inside the picture; west of it the ramp and the road are parted by a verge
    _ground(svg)
    svg.rect_world(-W2 - 1, 2 * LANE, W2 + 1, 2 * LANE + 2.5, C["walk"])
    svg.rect_world(-W2 - 1, 0.0, W2 + 1, 2 * LANE, C["asphalt"])
    svg.poly([(-W2 - 1, -12.0), (-W2 - 1, 0.0), (14.0, 0.0)], C["asphalt"])
    x0 = -16.0
    y0 = -8.5 + 8.5 * (x0 + W2 + 1) / (6.0 + W2 + 1)
    svg.poly([(-W2 - 1, -8.5), (-W2 - 1, -0.15), (x0, -0.15), (x0, y0)], C["grass"])
    svg.line((-W2 - 1, -8.5), (x0, y0), C["kerb"], 0.2)
    svg.line((-W2 - 1, -0.15), (x0, -0.15), C["kerb"], 0.2)
    _dashed(svg, LANE, -W2, W2, 3.0, 3.0)
    _hline(svg, 0.075, 14.0, W2, 0.15)
    _ladder(svg, [(x0, y0), (x0, 0.0), (6.0, 0.0)])
    _car(svg, -18.0, -10.6, "E", you=False, color="red")
    _car(svg, -12.0, LANE * 0.5, "E", you=False, color="blue")


def m_1_17(svg: Svg, m: dict):
    _ground(svg)
    _road_ew(svg, 1, 1, 0.0)
    _dashed(svg, 0, -W2, W2, 3.0, 3.0)
    y = -LANE + 0.15
    pts = []
    x = -9.0
    k = 0
    while x <= 9.01:
        pts.append((x, y if k % 2 == 0 else y + 1.4))
        x += 1.5
        k += 1
    for a, b in zip(pts, pts[1:]):
        svg.line(a, b, YELLOW, 0.2, "round")
    draw_vehicle_at(svg, (0.0, -LANE / 2), "E", {"kind": "bus"}, "orange")


def m_1_18(svg: Svg, m: dict):
    # eastbound approach (3 lanes) to a junction at the east edge; lane arrows in each lane
    _ground(svg)
    _road_ew(svg, 3, 2, 2.0, x1=14.0)
    svg.rect_world(14.0, -H2 - 1, W2 + 1, H2 + 1, C["asphalt"])          # the junction / crossing road
    y0 = 2.0
    _dashed(svg, y0 - LANE, -W2, 10.0, 3.0, 3.0)
    _dashed(svg, y0 - 2 * LANE, -W2, 10.0, 3.0, 3.0)
    _hline(svg, y0, -W2, 13.0, 0.3)
    _dashed(svg, y0 + LANE, -W2, 13.0, 3.0, 3.0)
    _hline(svg, y0 - 3 * LANE + 0.05, 13.0, 13.4, 0.0)
    svg.rect_world(13.2, y0 - 3 * LANE, 13.6, y0, WHITE)                  # stop line 1.12
    kinds = m.get("arrows") or ["left", "straight", "right"]           # from the left (north) lane to the right
    for k, kind in enumerate(kinds):
        y = y0 - (k + 0.5) * LANE
        for x in (-10.0, 3.0):
            _lane_arrow(svg, x, y, kind)
    you = m.get("you_lane")
    if you:
        _car(svg, -17.0, y0 - (you - 0.5) * LANE, "E")


def m_1_19(svg: Svg, m: dict):
    # eastbound: two lanes become one (the right lane ends); curved arrows 1.19 before the narrowing
    _ground(svg)
    svg.rect_world(-W2 - 1, -2 * LANE - 3.0, W2 + 1, LANE + 3.0, C["walk"])
    svg.poly([(-W2 - 1, -2 * LANE), (2.0, -2 * LANE), (12.0, -LANE), (W2 + 1, -LANE),
              (W2 + 1, LANE), (-W2 - 1, LANE)], C["asphalt"])
    _hline(svg, 0, -W2, W2, 0.15)                                        # 1.1 between the directions
    _dashed(svg, -LANE, -W2, 0.0, 3.0, 3.0)
    for x in (-14.0, -6.0):
        y = -1.5 * LANE
        pts = [(x, y), (x + 1.6, y + 0.15), (x + 3.0, y + 0.9), (x + 3.8, y + 1.5)]
        for a, b in zip(pts, pts[1:]):
            svg.line(a, b, WHITE, 0.3, "round")
        svg.poly([(x + 4.6, y + 2.2), (x + 3.2, y + 1.9), (x + 4.1, y + 0.9)], WHITE)
    # kerbs along both edges, the south one following the narrowing
    svg.rect_world(-W2 - 1, LANE, W2 + 1, LANE + 0.3, C["kerb"])
    for a, b in (((-W2 - 1, -2 * LANE), (2.0, -2 * LANE)), ((2.0, -2 * LANE), (12.0, -LANE)), ((12.0, -LANE), (W2 + 1, -LANE))):
        svg.line((a[0], a[1] - 0.15), (b[0], b[1] - 0.15), C["kerb"], 0.3)
    _car(svg, -19.0, -1.5 * LANE, "E", you=False, color="blue")
    _car(svg, 14.0, LANE / 2, "W", you=False, color="red")


def m_1_20(svg: Svg, m: dict):
    # a minor road from the south joins a west-east road; on the minor road: 1.20 triangles, then 1.13
    _ground(svg)
    _road_ew(svg, 1, 1, 6.0)
    _dashed(svg, 6.0, -W2, W2, 3.0, 3.0)
    svg.rect_world(-LANE, -H2 - 1, LANE, 6.0 - LANE, C["asphalt"])
    _dashed(svg, 0, -H2, 6.0 - LANE - 0.5, 3.0, 3.0) if False else None
    for y in range(-14, int(6.0 - LANE - 1), 4):
        svg.rect_world(-0.075, y, 0.075, y + 2.0, WHITE)
    # 1.13: a row of triangles across the right (northbound) half, apex towards the driver
    yl = 6.0 - LANE - 0.7
    x = 0.15
    while x + 0.6 <= LANE:
        svg.poly([(x, yl), (x + 0.6, yl), (x + 0.3, yl - 0.9)], WHITE)
        x += 0.75
    # 1.20: an outlined triangle in the lane, apex towards the approaching driver (south)
    for ty in (-3.5,):
        cx = LANE / 2
        svg.poly([(cx - 1.0, ty + 1.5), (cx + 1.0, ty + 1.5), (cx, ty - 1.8)], WHITE)
        svg.poly([(cx - 0.62, ty + 1.15), (cx + 0.62, ty + 1.15), (cx, ty - 0.95)], C["asphalt"])
    _car(svg, LANE / 2, -10.5, "N", you=False, color="blue")


def m_1_22(svg: Svg, m: dict):
    _ground(svg)
    _road_ew(svg, 2, 2, 0.0)
    _hline(svg, 0, -W2, W2, 0.15)
    _dashed(svg, -LANE, -W2, W2, 3.0, 3.0)
    _dashed(svg, LANE, -W2, W2, 3.0, 3.0)
    num = str(m.get("number", "26"))
    for x, y, rot in ((-6.0, -1.5 * LANE, 90), (-6.0, -0.5 * LANE, 90), (6.0, 1.5 * LANE, 270), (6.0, 0.5 * LANE, 270)):
        X, Y = svg.p((x, y))
        svg.add(f'<text x="{f(X)}" y="{f(Y + 7)}" font-size="20" font-weight="bold" font-family="Noto Sans" '
                f'text-anchor="middle" fill="{WHITE}" transform="rotate({rot} {f(X)} {f(Y)})">{num}</text>')


def m_1_23(svg: Svg, m: dict):
    _ground(svg)
    _road_ew(svg, 2, 2, 0.0)
    _hline(svg, 0, -W2, W2, 0.15)
    _dashed(svg, LANE, -W2, W2, 3.0, 3.0)
    _hline(svg, -LANE, -W2, W2, 0.15)                                   # the reserved lane is set off by a solid line
    for x in (-8.0, 10.0):
        X, Y = svg.p((x, -1.5 * LANE))
        svg.add(f'<text x="{f(X)}" y="{f(Y + 12)}" font-size="34" font-weight="bold" font-family="Noto Sans" '
                f'text-anchor="middle" fill="{WHITE}" transform="rotate(90 {f(X)} {f(Y)})">А</text>')
    draw_vehicle_at(svg, (1.0, -1.5 * LANE), "E", {"kind": "bus"}, "orange")


def m_1_28(svg: Svg, m: dict):
    _ground(svg)
    half = LANE * 1.0
    for x0, x1, y0, y1 in ((-W2 - 1, W2 + 1, -half, half), (-half, half, -H2 - 1, H2 + 1)):
        svg.rect_world(x0, y0, x1, y1, C["asphalt"])
    for a in ("E", "W"):
        sg = 1 if a == "E" else -1
        _dashed(svg, 0, half + 1 if sg > 0 else -W2, W2 if sg > 0 else -half - 1, 3.0, 3.0)
    for x in (0,):
        y = half + 1
        while y < H2:
            svg.rect_world(-0.075, y, 0.075, y + 3.0, WHITE)
            svg.rect_world(-0.075, -y - 3.0, 0.075, -y, WHITE)
            y += 6.0
    # the yellow box: outline and crossing diagonals
    b = half - 0.3
    for (p, q) in (((-b, -b), (b, -b)), ((b, -b), (b, b)), ((b, b), (-b, b)), ((-b, b), (-b, -b))):
        svg.line(p, q, YELLOW, 0.2)
    step = b / 2
    k = -2 * b
    while k <= 2 * b + 1e-6:
        for d in ((1, 1), (1, -1)):
            seg = _clip_line([(-b, -b), (b, -b), (b, b), (-b, b)], (0, k / 2 * (1 if d[1] > 0 else 1)), (0.7071, 0.7071 * d[1]))
            if seg:
                svg.line(seg[0], seg[1], YELLOW, 0.15)
        k += step
    _car(svg, -8.5, -LANE / 2, "E", you=False, color="blue")


# ---------------------------------------------------------------------------------------------------------------
# Vertical markings 2.1-2.7: front views (elevations), y up, ground at y = 0, after figure 3 (bottom) of the Rules.
# 1.14.3 and 1.11 (with a temporary sign): top views like the horizontal markings above.

BLACK = "#1A1A1A"
SKY = "#E3F2FD"
CONCRETE = "#B0BEC5"
CONCRETE_DARK = "#90A4AE"


def _clip_poly(poly, x0, y0, x1, y1):
    """Sutherland-Hodgman: the part of polygon `poly` inside the box."""
    def clip(pts, inside, cut):
        out = []
        for i, cur in enumerate(pts):
            prev = pts[i - 1]
            if inside(cur):
                if not inside(prev):
                    out.append(cut(prev, cur))
                out.append(cur)
            elif inside(prev):
                out.append(cut(prev, cur))
        return out

    def cx(a, b, x):
        t = (x - a[0]) / (b[0] - a[0])
        return (x, a[1] + t * (b[1] - a[1]))

    def cy(a, b, y):
        t = (y - a[1]) / (b[1] - a[1])
        return (a[0] + t * (b[0] - a[0]), y)

    pts = list(poly)
    for inside, cut in ((lambda q: q[0] >= x0, lambda a, b: cx(a, b, x0)), (lambda q: q[0] <= x1, lambda a, b: cx(a, b, x1)),
                        (lambda q: q[1] >= y0, lambda a, b: cy(a, b, y0)), (lambda q: q[1] <= y1, lambda a, b: cy(a, b, y1))):
        if not pts:
            break
        pts = clip(pts, inside, cut)
    return pts


def _diag_stripes(svg: Svg, x0, y0, x1, y1, period=0.4, slope=1.0):
    """White box with black stripes at 45 degrees (slope 1: rising to the right), stripe = gap = period / 2."""
    svg.rect_world(x0, y0, x1, y1, WHITE)
    h = y1 - y0
    w = period / 2 * 2 ** 0.5           # horizontal width of a stripe of normal width period/2
    x = x0 - h - period
    while x < x1 + h:
        if slope > 0:
            poly = [(x, y0), (x + w, y0), (x + w + h, y1), (x + h, y1)]
        else:
            poly = [(x + h, y0), (x + h + w, y0), (x + w, y1), (x, y1)]
        c = _clip_poly(poly, x0, y0, x1, y1)
        if len(c) >= 3:
            svg.poly(c, BLACK)
        x += period * 2 ** 0.5
    svg.poly([(x0, y0), (x1, y0), (x1, y1), (x0, y1)], "none", C["outline"], 0.03)


def _sky(svg: Svg, x0, x1, y0, y1, ground_y=0.0):
    svg.rect_world(x0, ground_y, x1, y1, SKY)
    svg.rect_world(x0, y0, x1, ground_y, C["grass"])


def _overpass(svg: Svg, piers_marked: bool, edge_marked: bool):
    _sky(svg, -9, 9, -2, 10)
    svg.rect_world(-9, -1.2, 9, 0.0, C["asphalt"])                       # the road under the bridge (seen ahead)
    for x in (-4.0, 4.0):
        _hline(svg, -0.6, x - 1.0, x + 1.0, 0.12)
    svg.rect_world(-9, 5.2, 9, 6.6, CONCRETE)                           # span
    svg.rect_world(-9, 6.6, 9, 6.75, CONCRETE_DARK)
    for k in range(-18, 19):                                            # railing
        svg.rect_world(k * 0.5 - 0.03, 6.75, k * 0.5 + 0.03, 7.6, CONCRETE_DARK)
    svg.rect_world(-9, 7.55, 9, 7.7, CONCRETE_DARK)
    for x0, x1 in ((-9.0, -7.0), (7.0, 9.0)):                           # abutments
        svg.rect_world(x0, 0.0, x1, 5.2, CONCRETE)
    for xc in (-3.0, 3.0):                                              # piers between the lanes and the shoulders
        svg.rect_world(xc - 0.45, 0.0, xc + 0.45, 5.2, CONCRETE)
        if piers_marked:
            _diag_stripes(svg, xc - 0.45, 0.0, xc + 0.45, 2.0, 0.4, 1 if xc < 0 else -1)
    if edge_marked:                                                     # lower edge of the span over the carriageway
        x = -7.0
        k = 0
        while x < 7.0 - 1e-6:
            if -3.45 < x + 0.25 < -2.55 or 2.55 < x + 0.25 < 3.45:
                x += 0.5
                k += 1
                continue
            svg.rect_world(x, 5.2, x + 0.5, 5.75, BLACK if k % 2 == 0 else WHITE)
            x += 0.5
            k += 1
        svg.line((-7.0, 5.2), (7.0, 5.2), C["outline"], 0.03)


def m_2_1(svg: Svg, m: dict):
    _overpass(svg, True, False)


def m_2_2(svg: Svg, m: dict):
    _overpass(svg, False, True)


def _bands_v(svg: Svg, x0, x1, y0, y1, n):
    """Horizontal black and white bands (black first from the bottom)."""
    h = (y1 - y0) / n
    for k in range(n):
        svg.rect_world(x0, y0 + k * h, x1, y0 + (k + 1) * h, BLACK if k % 2 == 0 else WHITE)


def m_2_3(svg: Svg, m: dict):
    # a round bollard on a safety island between the carriageways, seen from the approaching driver; sign 4.2.1 on it
    _sky(svg, -5, 5, -2, 5)
    svg.rect_world(-5, -1.0, 5, 0.0, C["asphalt"])
    svg.rect_world(-1.6, 0.0, 1.6, 0.2, C["kerb"])                       # the island (plain kerb)
    svg.rect_world(-1.6, 0.2, 1.6, 0.28, C["grass"])
    _bands_v(svg, -0.3, 0.3, 0.28, 1.18, 6)
    svg.poly([(-0.3, 0.28), (0.3, 0.28), (0.3, 1.18), (-0.3, 1.18)], "none", C["outline"], 0.02)
    svg.rect_world(-0.03, 1.18, 0.03, 1.5, "#607D8B")
    x, y = svg.p((0.0, 1.85))
    svg.add(render.inline_sign("4.2.1", x, y, 7.0))
    for xc in (-2.6, 2.6):
        _hline(svg, -0.5, xc - 0.4, xc + 0.4, 0.06)
    _hline(svg, -0.9, -5, 5, 0.06)
    for xc in (-2.4, -1.2, 1.2, 2.4):                                     # distant trees
        svg.rect_world(xc - 0.03, 0.0, xc + 0.03, 0.5, "#8D6E63")
        svg.circle((xc, 0.6), 0.25, "#A5C49A")


def m_2_4(svg: Svg, m: dict):
    # guide posts along the shoulder of a road, seen from the side
    _sky(svg, -5, 5, -2, 5)
    svg.rect_world(-5, -0.6, 5, 0.0, C["asphalt"])
    _hline(svg, -0.3, -5, 5, 0.05)
    for k, x in enumerate((-3.75, -2.25, -0.75, 0.75, 2.25, 3.75)):
        svg.rect_world(x - 0.12, 0.0, x + 0.12, 1.0, WHITE)
        svg.circle((x, 1.0), 0.12, WHITE)
        svg.poly([(x - 0.12, 0.62), (x + 0.12, 0.74), (x + 0.12, 0.86), (x - 0.12, 0.74)], BLACK)
        svg.poly([(x - 0.12, 0.0), (x + 0.12, 0.0), (x + 0.12, 1.0), (x - 0.12, 1.0)], "none", C["outline"], 0.02)


def _barrier(svg: Svg, x0, x1, pattern: str):
    """A barrier beam (0.5..0.8 m) on grey posts: pattern blocks (2.5) or stripe (2.6)."""
    x = x0 + 0.4
    while x < x1:
        svg.rect_world(x - 0.06, 0.0, x + 0.06, 0.7, "#78909C")
        x += 2.0
    y0, y1 = 0.5, 0.8
    if pattern == "blocks":
        x = x0
        k = 0
        while x < x1 - 1e-6:
            svg.rect_world(x, y0, min(x + 0.8, x1), y1, BLACK if k % 2 == 0 else WHITE)
            x += 0.8
            k += 1
    else:
        svg.rect_world(x0, y0, x1, y1, WHITE)
        svg.rect_world(x0, 0.62, x1, 0.68, BLACK)
    svg.poly([(x0, y0), (x1, y0), (x1, y1), (x0, y1)], "none", C["outline"], 0.02)


def m_2_5(svg: Svg, m: dict):
    # a sharp bend along a cliff: the road edge, the barrier, a steep drop beyond it; sign 1.31.1 at the bend
    svg.rect_world(-5, -2, 5, 5, SKY)
    svg.poly([(-5, -2), (-5, -0.6), (1.0, -0.6), (4.0, -2.0)], "#A1887F")         # rock face falling away
    svg.poly([(1.0, -0.6), (5, -0.6), (5, -2), (4.0, -2.0)], "#8D6E63")
    svg.poly([(-5, 1.6), (-3.5, 2.6), (-2.0, 1.9), (-0.8, 2.4), (0.5, 1.7), (2.0, 2.2), (3.2, 1.6), (5, 2.0), (5, 1.2), (-5, 1.2)], "#C5D3DD")
    svg.rect_world(-5, -0.6, 5, 0.0, C["asphalt"])
    _barrier(svg, -4.6, 4.6, "blocks")
    svg.rect_world(1.97, 0.8, 2.03, 1.6, "#607D8B")
    x, y = svg.p((2.0, 1.9))
    svg.add(render.inline_sign("1.31.1", x, y, 8.0))


def m_2_6(svg: Svg, m: dict):
    # a straight road through flat fields: the barrier along the shoulder
    _sky(svg, -5, 5, -2, 5)
    for k in range(6):
        svg.rect_world(-5, 0.9 + k * 0.04, 5, 0.92 + k * 0.04, "#C8D9BE")
    svg.rect_world(-5, -0.6, 5, 0.0, C["asphalt"])
    _barrier(svg, -4.6, 4.6, "stripe")
    for xc in (-4.0, -2.0, 0.0, 2.0, 4.0):
        _hline(svg, -0.3, xc - 0.7, xc + 0.7, 0.05)


def m_2_7(svg: Svg, m: dict):
    # a raised safety island between the carriageways, its kerb painted in black and white blocks
    _sky(svg, -5, 5, -2, 5)
    svg.rect_world(-5, -1.0, 5, 0.0, C["asphalt"])
    svg.rect_world(-3.6, 0.3, 3.6, 0.42, C["grass"])
    x = -3.6
    k = 0
    while x < 3.6 - 1e-6:
        svg.rect_world(x, 0.0, x + 0.4, 0.3, BLACK if k % 2 == 0 else WHITE)
        x += 0.4
        k += 1
    svg.poly([(-3.6, 0.0), (3.6, 0.0), (3.6, 0.3), (-3.6, 0.3)], "none", C["outline"], 0.02)
    for xc in (-2.0, 2.0):                                                 # lamp posts on the island
        svg.rect_world(xc - 0.05, 0.42, xc + 0.05, 3.2, "#78909C")
        svg.rect_world(xc - 0.05, 3.1, xc + 0.6, 3.2, "#78909C")
        svg.rect_world(xc + 0.4, 3.0, xc + 0.7, 3.1, "#FFF59D")
    _hline(svg, -0.5, -5, -4.0, 0.06)
    _hline(svg, -0.5, 4.0, 5, 0.06)


def _light(svg: Svg, x: float, y: float, lit: str, kind: str = "car"):
    """A traffic light drawn upright beside the road (top-view pictures use it as a symbol): car = 3 lamps,
    walk = 2 lamps (red above green)."""
    names = ["red", "yellow", "green"] if kind == "car" else ["red", "green"]
    h = 0.75 * len(names) + 0.3
    svg.rect_world(x - 0.5, y - h / 2, x + 0.5, y + h / 2, C["housing"])
    for i, n in enumerate(names):
        cy = y + h / 2 - 0.5 - i * 0.75
        svg.circle((x, cy), 0.3, C[n] if n == lit else C["lamp_off"])


def m_1_14_3(svg: Svg, m: dict):
    # a pedestrian crossing regulated by traffic lights: two solid lines across the carriageway bound it
    variant = m.get("variant", "plain")
    _ground(svg)
    east, west = _road_ew(svg, 2, 2, 0.0)
    _hline(svg, 0.0, -W2, -3.0, 0.15)
    _hline(svg, 0.0, 3.0, W2, 0.15)
    _dashed(svg, -LANE, -W2, -3.0, 3.0, 3.0)
    _dashed(svg, -LANE, 3.0, W2, 3.0, 3.0)
    _dashed(svg, LANE, -W2, -3.0, 3.0, 3.0, phase=1.0)
    _dashed(svg, LANE, 3.0, W2, 3.0, 3.0, phase=1.0)
    ys, yn = -2 * LANE, 2 * LANE
    for x in (-2.2, 2.2):
        svg.rect_world(x - 0.2, ys, x + 0.2, yn, WHITE)
    cars_go = variant in ("finishing", "jam")
    _light(svg, -4.5, ys - 2.0, "green" if cars_go else "red")
    _light(svg, 4.5, yn + 2.0, "green" if cars_go else "red")
    _light(svg, 2.8, ys - 1.9, "red" if cars_go else "green", "walk")
    _light(svg, -2.8, yn + 1.9, "red" if cars_go else "green", "walk")
    if variant == "plain":
        render.draw_person(svg, (0.0, -2.0), "N", C["person"], 1.0)
        render.draw_person(svg, (0.6, 4.5), "S", "#00897B", 1.0)
        _car(svg, -7.5, east[1], "E", you=False, color="blue")
        _car(svg, 7.5, west[1], "W", you=False, color="red")
    elif variant == "finishing":
        render.draw_person(svg, (0.0, -5.6), "S", C["person"], 1.0)
        _car(svg, -8.0, east[1], "E", you=True, color="blue")
    else:  # jam: queues right behind the crossing in both eastbound lanes
        for lane, cols in ((east[1], ["red", "gray", "green"]), (east[0], ["white", "orange", "red"])):
            for k in range(3):
                _car(svg, 5.2 + k * 5.6, lane, "E", you=False, color=cols[k])
        _car(svg, -8.0, east[1], "E", you=True, color="blue")


def m_1_11(svg: Svg, m: dict):
    # one lane each way; line 1.11 in the centre, solid on the driver's side; a road works zone blocks the driver's
    # lane and a temporary sign 4.2.2 «Кедергіні сол жағынан айналып өту» on a portable stand stands before it
    _ground(svg)
    east, west = _road_ew(svg, 1, 1, 0.0)
    _hline(svg, -0.22, -W2, W2, 0.15)                                  # solid on the eastbound (driver's) side
    _dashed(svg, 0.22, -W2, W2, 3.0, 3.0, phase=0.5)                   # dashed on the westbound side
    svg.rect_world(4.0, -LANE + 0.3, 14.0, -0.6, "#FFE0B2")             # the closed area
    for x in (2.0, 3.0, 4.0):
        svg.circle((x, -LANE + 0.3 + (x - 2.0) * 1.0), 0.35, "#FF6D00")
    for x in range(5, 15, 2):
        svg.circle((float(x), -0.6), 0.3, "#FF6D00")
        svg.circle((float(x), -LANE + 0.3), 0.3, "#FF6D00")
    svg.rect_world(6.0, -2.4, 10.0, -1.2, "#FFB300")                    # works equipment
    sx, sy = -1.0, -LANE - 1.9
    svg.rect_world(sx - 0.6, sy - 0.25, sx + 0.6, sy + 0.25, "#FF6D00")  # portable stand
    x, y = svg.p((sx, sy + 2.2))
    svg.rect_world(sx - 0.05, sy, sx + 0.05, sy + 1.0, "#607D8B")
    svg.add(render.inline_sign("4.2.2", x, y, 36.0))
    _car(svg, -12.0, east[0], "E", you=True, color="blue")
    _car(svg, 12.0, west[0], "W", you=False, color="red")


DRAW = {"1.9": m_1_9, "1.10": m_1_10, "1.14.2": m_1_14_2, "1.15": m_1_15, "1.16.1": m_1_16_1,
        "1.16.2": m_1_16_2, "1.16.3": m_1_16_3, "1.17": m_1_17, "1.18": m_1_18, "1.19": m_1_19, "1.20": m_1_20,
        "1.22": m_1_22, "1.23": m_1_23, "1.28": m_1_28, "1.14.3": m_1_14_3, "1.11": m_1_11,
        "2.1": m_2_1, "2.2": m_2_2, "2.3": m_2_3, "2.4": m_2_4, "2.5": m_2_5, "2.6": m_2_6, "2.7": m_2_7}

# picture width in metres and its centre: vertical markings are small objects seen from the front
VIEW = {"2.1": (18.0, (0.0, 3.6)), "2.2": (18.0, (0.0, 3.6)), "2.3": (6.0, (0.0, 1.0)), "2.4": (8.0, (0.0, 0.6)),
        "2.5": (8.0, (0.0, 0.6)), "2.6": (8.0, (0.0, 0.6)), "2.7": (8.0, (0.0, 1.2))}


def render_marking(scene: dict) -> str:
    m = scene["marking"]
    width, centre = VIEW.get(m["code"], (44.0, (0.0, 0.0)))
    svg = Svg(width, centre)
    DRAW[m["code"]](svg, m)
    return svg.render()
