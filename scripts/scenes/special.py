"""Drawings for questions that fit no other scene kind (scene key "special", from version 0.5.0-pre10).

- hand               hand signals of п. 48: a motorcyclist seen from BEHIND (so his left is the viewer's left), riding
                     away along the right half of a road; one figure or four (2 x 2). Poses: out = the arm straight to
                     the side; bent_up = the upper arm to the side, the forearm up at a right angle; up = the arm
                     straight up; indicator = no arm signal, the turn indicators of that side are on;
- oversize_load      the identification plate «Ірі көлемді жүк» (basic rules, 9): 400 x 400 mm, slanting red and white
                     stripes 50 mm wide; small on the load behind a lorry and large beside it;
- four_lanes, reversible, lane_ban, middle_lane_start, extra_lane_end
                     what the signs 5.8.4, 5.8.5, 5.8.7, 5.8.8 speak of, as a ROAD seen from above. The signs themselves
                     are not drawn: which official picture belongs to which code is not confirmed (docs/SIGNS_OFFICIAL.md);
- beacon_roadside    п. 42: a vehicle with a blue and red beacon stands on the shoulder, the driver comes up to it;
- slope              п. 83: a slope seen from the side, an obstacle, one vehicle going up and one going down;
- narrow             п. 83, sign 2.7: an obstacle on the driver's side, an oncoming vehicle.

Top views: north up, right-hand traffic, eastbound lanes south of the centre; 10 px per metre, 44 x 27.5 m.
"""
from __future__ import annotations

import math

import render
from marking import W2, WHITE, _car, _dashed, _ground, _hline, _lane_arrow, _road_ew, m_1_9
from render import BODY, C, LANE, Svg, draw_vehicle_at, f

OUT = C["outline"]
JACKET = "#1565C0"
HELMET = "#ECEFF1"
GLOVE = "#E0B48A"
RED = "#D52B1E"


# ---------------------------------------------------------------- hand signals (px, one figure in a 440 x 275 box)

def _limb(pts, width, color) -> str:
    d = "M" + " L".join(f"{f(x)} {f(y)}" for x, y in pts)
    return (f'<path d="{d}" fill="none" stroke="{OUT}" stroke-width="{f(width + 3)}" stroke-linecap="round" stroke-linejoin="round"/>'
            f'<path d="{d}" fill="none" stroke="{color}" stroke-width="{f(width)}" stroke-linecap="round" stroke-linejoin="round"/>')


def _arm(sd: int, pose: str) -> str:
    """sd: -1 the left arm (viewer's left: seen from behind), 1 the right one."""
    sx, sy = sd * 25, 98
    if pose == "out":
        pts = [(sx, sy), (sx + sd * 78, sy)]
    elif pose == "bent_up":
        pts = [(sx, sy), (sx + sd * 42, sy), (sx + sd * 42, sy - 44)]
    elif pose == "up":
        pts = [(sx, sy), (sx + sd * 3, sy - 76)]
    else:                       # on the handlebar
        pts = [(sx, sy), (sx + sd * 20, sy + 30), (sx + sd * 23, sy + 50)]
    hx, hy = pts[-1]
    return _limb(pts, 14, JACKET) + f'<circle cx="{f(hx)}" cy="{f(hy)}" r="8" fill="{GLOVE}" stroke="{OUT}" stroke-width="1.5"/>'


def _rider(hand: dict, lamp_broken: bool) -> str:
    """The motorcyclist from behind, x = 0 in the middle, the wheel on the ground at y = 236."""
    sd = -1 if hand["arm"] == "left" else 1
    p = []
    # handlebar and mirrors (beyond the rider)
    p.append(f'<path d="M-52 146 L52 146" fill="none" stroke="{OUT}" stroke-width="6" stroke-linecap="round"/>')
    for s in (-1, 1):
        p.append(f'<path d="M{s * 40} 146 L{s * 47} 126" fill="none" stroke="{OUT}" stroke-width="2.5"/>')
        p.append(f'<rect x="{s * 48 - 10}" y="113" width="20" height="13" rx="5" fill="#90A4AE" stroke="{OUT}" stroke-width="1.5"/>')
    # rear wheel, mudguard
    p.append(f'<rect x="-9" y="180" width="18" height="56" rx="8" fill="#263238" stroke="{OUT}" stroke-width="1.5"/>')
    # legs on the footrests
    for s in (-1, 1):
        p.append(_limb([(s * 14, 160), (s * 33, 180), (s * 27, 212)], 14, "#37474F"))
        p.append(f'<rect x="{s * 27 - 9}" y="208" width="18" height="11" rx="4" fill="{OUT}"/>')
    # torso: the back of a jacket
    p.append(f'<path d="M-30 92 Q0 82 30 92 L24 164 L-24 164 Z" fill="{JACKET}" stroke="{OUT}" stroke-width="1.8"/>')
    p.append('<rect x="-25" y="126" width="50" height="7" fill="#ECEFF1"/>')
    # seat, tail with the stop lamp, number plate (blank), indicators
    p.append(f'<rect x="-24" y="160" width="48" height="13" rx="5" fill="#212121"/>')
    p.append(f'<path d="M-20 172 L20 172 L14 194 L-14 194 Z" fill="#B71C1C" stroke="{OUT}" stroke-width="1.5"/>')
    p.append(f'<rect x="-9" y="176" width="18" height="8" rx="3" fill="{"#4A4A4A" if lamp_broken else "#7F1D1D"}" stroke="#FFFFFF" stroke-width="1"/>')
    p.append(f'<rect x="-13" y="196" width="26" height="15" fill="#FFFFFF" stroke="{OUT}" stroke-width="1.2"/>')
    for s in (-1, 1):
        on = hand["pose"] == "indicator" and s == sd
        p.append(f'<circle cx="{s * 27}" cy="184" r="{8 if on else 5}" fill="{C["amber"] if on else "#8D6E63"}" stroke="{OUT}" stroke-width="1.5"/>')
        if on:
            d = f"M{s * 39} 178 L{s * 49} 172 M{s * 40} 184 L{s * 52} 184 M{s * 39} 190 L{s * 49} 196"
            p.append(f'<path d="{d}" fill="none" stroke="{OUT}" stroke-width="6" stroke-linecap="round"/>')
            p.append(f'<path d="{d}" fill="none" stroke="{C["amber"]}" stroke-width="3.4" stroke-linecap="round"/>')
    if lamp_broken:
        d = "M-14 170 L14 190 M14 170 L-14 190"
        p.append(f'<path d="{d}" fill="none" stroke="#FFFFFF" stroke-width="5" stroke-linecap="round"/>')
        p.append(f'<path d="{d}" fill="none" stroke="{RED}" stroke-width="2.6" stroke-linecap="round"/>')
    # arms: the signalling one last
    p.append(_arm(-sd, "bar"))
    p.append(_arm(sd, "bar" if hand["pose"] == "indicator" else hand["pose"]))
    # helmet from behind: no visor, no face
    p.append(f'<circle cx="0" cy="66" r="21" fill="{HELMET}" stroke="{OUT}" stroke-width="1.8"/>')
    p.append(f'<path d="M-20 71 Q0 79 20 71" fill="none" stroke="#1565C0" stroke-width="4"/>')
    return "".join(p)


def _rear_view(hand: dict, lamp_broken: bool) -> str:
    """Road going away from the viewer; the motorcyclist rides in the right half of it."""
    p = ['<rect x="0" y="0" width="440" height="275" fill="#E3F2FD"/>',
         f'<rect x="0" y="120" width="440" height="155" fill="{C["grass"]}"/>',
         f'<polygon points="176,120 204,120 460,275 -260,275" fill="{C["asphalt"]}"/>']
    # the centre line: dashes growing towards the viewer, left of the motorcyclist
    def cx(y):
        return 190 + (100 - 190) * (y - 120) / 155
    for y0, y1 in ((124, 130), (138, 150), (164, 186), (208, 244)):
        w0, w1 = 0.6 + (y0 - 120) * 0.035, 0.6 + (y1 - 120) * 0.035
        p.append(f'<polygon points="{f(cx(y0) - w0)},{y0} {f(cx(y0) + w0)},{y0} {f(cx(y1) + w1)},{y1} {f(cx(y1) - w1)},{y1}" fill="#FFFFFF"/>')
    p.append(f'<g transform="translate(236 18)">{_rider(hand, lamp_broken)}</g>')
    return "".join(p)


def hand(sp: dict) -> str:
    hands = sp["hands"]
    broken = sp.get("stop_lamp") == "broken"
    if len(hands) == 1:
        w, h, body = 440, 275, _rear_view(hands[0], broken)
    else:
        w, h = 888, 558
        body = '<rect x="0" y="0" width="888" height="558" fill="#FFFFFF"/>' + "".join(
            f'<g transform="translate({(i % 2) * 448} {(i // 2) * 283})">{_clip440(_rear_view(x, broken))}</g>' for i, x in enumerate(hands))
        # white frames hide what reaches beyond a panel (no clipping in the subset)
        body += '<rect x="440" y="0" width="8" height="558" fill="#FFFFFF"/><rect x="0" y="275" width="888" height="8" fill="#FFFFFF"/>'
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} {h}" width="{w}" height="{h}">{body}</svg>\n')


def _clip440(body: str) -> str:
    # the road polygon cut at the panel's edges: the same trapezoid as in the single picture
    return body.replace('points="176,120 204,120 460,275 -260,275"', 'points="176,120 204,120 440,262.89 440,275 0,275 0,182.56"')


# ---------------------------------------------------------------- the plate «Ірі көлемді жүк»

def _plate(x: float, y: float, size: float) -> str:
    """size px = 400 mm; stripes 50 mm wide (measured across the stripe), rising to the right, red and white in turn."""
    out = [f'<rect x="{f(x)}" y="{f(y)}" width="{f(size)}" height="{f(size)}" fill="#FFFFFF"/>']
    step = size / 8 * math.sqrt(2)          # 50 mm across the stripe = this much along an edge
    # stripes x + y = t (screen); red for every other band; the diagonal lies in the middle of a red band
    t = size - step / 2
    while t > 0:
        t -= 2 * step
    while t < 2 * size:
        a, b = max(t, 0.0), min(t + step, 2 * size)
        if b > a:
            pts = []
            def edge(v):
                return ((v, 0.0), (0.0, v)) if v <= size else ((size, v - size), (v - size, size))
            (p1, p2), (p3, p4) = edge(a), edge(b)
            pts = [p1, p3, p4, p2]
            if a < size < b:
                pts = [p1, (size, 0.0), p3, p4, (0.0, size), p2]
            out.append('<polygon points="' + " ".join(f"{f(x + u)},{f(y + v)}" for u, v in pts) + f'" fill="{RED}"/>')
        t += 2 * step
    out.append(f'<rect x="{f(x)}" y="{f(y)}" width="{f(size)}" height="{f(size)}" fill="none" stroke="{OUT}" stroke-width="{f(max(1.0, size / 120))}"/>')
    return "".join(out)


def oversize_load(sp: dict) -> str:
    p = ['<rect x="0" y="0" width="440" height="275" fill="#E3F2FD"/>',
         f'<rect x="0" y="205" width="440" height="70" fill="{C["asphalt"]}"/>']
    # a lorry from behind with a load wider than its body; a plate at each edge of the load
    p.append(f'<rect x="62" y="196" width="18" height="34" rx="4" fill="#263238"/><rect x="130" y="196" width="18" height="34" rx="4" fill="#263238"/>')
    p.append(f'<rect x="55" y="168" width="100" height="32" fill="#546E7A" stroke="{OUT}" stroke-width="1.5"/>')
    for x in (60, 138):
        p.append(f'<rect x="{x}" y="184" width="12" height="8" fill="#EF5350" stroke="{OUT}" stroke-width="0.8"/>')
    p.append(f'<rect x="93" y="182" width="24" height="12" fill="#FFFFFF" stroke="{OUT}" stroke-width="0.8"/>')
    p.append(f'<rect x="22" y="78" width="166" height="90" fill="#C49A6C" stroke="{OUT}" stroke-width="1.8"/>')
    for y in (100, 123, 146):
        p.append(f'<path d="M22 {y} L188 {y}" fill="none" stroke="#8D6E4F" stroke-width="1.5"/>')
    p.append(_plate(26, 134, 28) + _plate(156, 134, 28))
    # the same plate large, joined to the small one by thin lines
    p.append('<path d="M184 134 L226 40 M184 162 L226 230" fill="none" stroke="#607D8B" stroke-width="1.5"/>')
    p.append(_plate(226, 40, 190))
    return ('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 440 275" width="440" height="275">' + "".join(p) + "</svg>\n")


# ---------------------------------------------------------------- roads (top view)

def _two_way_arrow(svg: Svg, x0: float, x1: float, y: float):
    """An explanatory (not painted) black arrow with heads at both ends."""
    for col, w, head in ((WHITE, 0.95, 1.25), ("#212121", 0.55, 0.95)):
        svg.line((x0 + 1.2, y), (x1 - 1.2, y), col, w)
        for x, d in ((x0, 1), (x1, -1)):
            ext = 0.25 if col == WHITE else 0.0
            svg.poly([(x - d * ext, y), (x + d * 1.7, y + head), (x + d * 1.7, y - head)], col)


def four_lanes(svg: Svg, sp: dict):
    _ground(svg)
    east, west = _road_ew(svg, 2, 2)
    for d in (-0.2, 0.2):
        _hline(svg, d, -W2, W2)
    _dashed(svg, -LANE, -W2, W2, 3.0, 3.0)
    _dashed(svg, LANE, -W2, W2, 3.0, 3.0)
    for y in east:
        _lane_arrow(svg, 3.0, y, "straight")
    for y in west:
        _west_arrow(svg, -3.0, y)
    _car(svg, -10.0, east[1], "E", you=True, color="blue")
    _car(svg, 14.0, east[0], "E", you=False, color="gray")
    _car(svg, 11.0, west[0], "W", you=False, color="red")
    _car(svg, -14.0, west[1], "W", you=False, color="green")


def _west_arrow(svg: Svg, x: float, y: float):
    svg.line((x, y), (x - 4.2, y), WHITE, 0.3)
    svg.poly([(x - 5.0, y), (x - 4.0, y + 0.55), (x - 4.0, y - 0.55)], WHITE)


def reversible(svg: Svg, sp: dict):
    m_1_9(svg, {})
    y = [-7.0, -3.5, 0.0, 3.5, 7.0]
    _two_way_arrow(svg, -5.0, 9.0, y[2])
    _car(svg, -12.0, y[0], "E", you=True, color="blue")
    _car(svg, 2.0, y[1], "E", you=False, color="gray")
    _car(svg, 14.0, y[4], "W", you=False, color="red")
    _car(svg, -4.0, y[3], "W", you=False, color="green")


def lane_ban(svg: Svg, sp: dict):
    _ground(svg)
    east, west = _road_ew(svg, 2, 2)
    for d in (-0.2, 0.2):
        _hline(svg, d, -W2, W2)
    _dashed(svg, -LANE, -W2, W2, 3.0, 3.0)
    _dashed(svg, LANE, -W2, W2, 3.0, 3.0)
    # the lane next to the centre is closed to lorries: a schematic mark over that lane, the sign 5.8.7 is not drawn
    x, y = svg.p((6.5, east[0]))
    svg.add(f'<circle cx="{f(x)}" cy="{f(y)}" r="15.5" fill="#FFFFFF" stroke="{OUT}" stroke-width="1"/>'
            f'<circle cx="{f(x)}" cy="{f(y)}" r="13" fill="#FFFFFF" stroke="{RED}" stroke-width="3.6"/>'
            f'<rect x="{f(x - 8.5)}" y="{f(y - 5)}" width="11" height="8" fill="{OUT}"/>'
            f'<path d="M{f(x + 3.2)} {f(y - 2.5)} L{f(x + 6.2)} {f(y - 2.5)} L{f(x + 8.8)} {f(y + 0.3)} L{f(x + 8.8)} {f(y + 3)} L{f(x + 3.2)} {f(y + 3)} Z" fill="{OUT}"/>'
            f'<circle cx="{f(x - 5)}" cy="{f(y + 4)}" r="2" fill="{OUT}"/><circle cx="{f(x + 6)}" cy="{f(y + 4)}" r="2" fill="{OUT}"/>')
    _lane_arrow(svg, 10.0, east[0], "straight")
    _lane_arrow(svg, 10.0, east[1], "straight")
    draw_vehicle_at(svg, (-1.0, east[1]), "E", {"kind": "truck"}, "orange")
    _car(svg, -11.0, east[0], "E", you=False, color="blue")
    _west_arrow(svg, -3.0, west[0])
    _west_arrow(svg, -3.0, west[1])
    _car(svg, 13.0, west[1], "W", you=False, color="red")


def middle_lane_start(svg: Svg, sp: dict):
    # one lane each way, then three lanes: the middle one belongs to the driver's direction (eastbound). It opens on
    # the LEFT of his lane; his own lane goes straight on along the kerb, the oncoming lane is moved aside.
    _ground(svg)
    b, x0, x1 = -LANE, -8.0, 2.0
    edge = [(-W2 - 1, LANE), (x0, LANE), (x1, 2 * LANE), (W2 + 1, 2 * LANE)]
    svg.rect_world(-W2 - 1, b - 3.2, W2 + 1, b, C["walk"])
    svg.poly(edge + [(x, y + 3.2) for x, y in reversed(edge)], C["walk"])
    svg.poly(edge + [(W2 + 1, b), (-W2 - 1, b)], C["asphalt"])
    svg.rect_world(-W2 - 1, b - 0.3, W2 + 1, b, C["kerb"])
    for p, q in zip(edge, edge[1:]):
        svg.line((p[0], p[1] + 0.15), (q[0], q[1] + 0.15), C["kerb"], 0.3)
    _dashed(svg, 0.0, -W2, x0 - 1.0, 3.0, 3.0)
    svg.add('<path d="M' + " L".join(f"{f(x)} {f(y)}" for x, y in map(svg.p, [(x0, 0.0), (x1, LANE), (W2 + 1, LANE)]))
            + f'" fill="none" stroke="{WHITE}" stroke-width="1.5" stroke-linejoin="round"/>')
    _dashed(svg, 0.0, x1, W2, 3.0, 3.0)
    _lane_arrow(svg, 6.0, LANE / 2, "straight")
    _lane_arrow(svg, 6.0, b / 2, "straight")
    _west_arrow(svg, 11.0, LANE * 1.5)
    _car(svg, -14.0, b / 2, "E", you=True, color="blue")
    _car(svg, 17.0, LANE * 1.5, "W", you=False, color="red")


def extra_lane_end(svg: Svg, sp: dict):
    # two eastbound lanes; the right (extra) one tapers away and its traffic moves over to the left
    _ground(svg)
    top, b = LANE, -LANE
    x0, x1 = 2.0, 13.0
    edge = [(-W2 - 1, b - LANE), (x0, b - LANE), (x1, b), (W2 + 1, b)]
    walk = [(x, y - 3.2) for x, y in reversed(edge)]
    svg.rect_world(-W2 - 1, top, W2 + 1, top + 3.2, C["walk"])
    svg.poly(edge + walk, C["walk"])
    svg.poly([(-W2 - 1, top), (W2 + 1, top)] + list(reversed(edge)), C["asphalt"])
    svg.rect_world(-W2 - 1, top, W2 + 1, top + 0.3, C["kerb"])
    for p, q in zip(edge, edge[1:]):
        svg.line((p[0], p[1] - 0.15), (q[0], q[1] - 0.15), C["kerb"], 0.3)
    _hline(svg, 0.0, -W2, W2)
    _dashed(svg, b, -W2, x0 + 1.0, 3.0, 3.0)
    _car(svg, -4.0, b * 1.5, "E", you=True, color="blue")
    draw_vehicle_at(svg, (-14.0, b * 1.5), "E", {"kind": "truck"}, "orange")
    _car(svg, 16.0, b / 2, "E", you=False, color="gray")
    _car(svg, 8.0, LANE / 2, "W", you=False, color="red")
    render.draw_path_arrow(svg, [("M", [(-1.2, b * 1.5)]), ("L", [(1.5, b * 1.5)]), ("C", [(5.0, b * 1.5), (5.0, b / 2), (8.5, b / 2)]),
                                 ("L", [(10.0, b / 2)])], render.ARROW["blue"], WHITE)


def _rural(svg: Svg, shoulder: float = 3.0):
    _ground(svg)
    svg.rect_world(-W2 - 1, -LANE - shoulder, W2 + 1, LANE + shoulder, "#C2AE86")       # gravel shoulders
    svg.rect_world(-W2 - 1, -LANE, W2 + 1, LANE, C["asphalt"])
    k = 0
    for sgn in (-1, 1):
        for i in range(44):
            k += 1
            svg.circle((-W2 + i + 0.3 * (k % 3), sgn * (LANE + 0.5 + (k * 7 % 5) * 0.5)), 0.08, "#7D6A4A")


def beacon_roadside(svg: Svg, sp: dict):
    _rural(svg)
    _dashed(svg, 0.0, -W2, W2, 3.0, 3.0)
    draw_vehicle_at(svg, (9.0, -LANE - 1.5), "E", {"kind": "police", "beacon": "blue_red"}, "white")
    _car(svg, -11.0, -LANE / 2, "E", you=True, color="blue")
    render.draw_path_arrow(svg, [("M", [(-8.0, -LANE / 2)]), ("L", [(-3.0, -LANE / 2)])], render.ARROW["blue"], WHITE)


def narrow(svg: Svg, sp: dict):
    _rural(svg)
    _dashed(svg, 0.0, -W2, W2, 3.0, 3.0)
    # the obstacle: a fenced pit over the driver's lane and shoulder, beyond it the oncoming vehicle
    svg.rect_world(0.0, -LANE - 1.0, 8.0, -0.3, "#5D4037")
    svg.rect_world(0.8, -LANE - 0.4, 7.2, -0.9, "#3E2723")
    for x in range(0, 9):
        svg.rect_world(x - 0.5, -0.45, x + 0.5, -0.05, RED if x % 2 else "#FFFFFF")
    for i in range(5):
        y = -LANE - 1.0 + i * 0.8
        for x in (-0.5, 8.5):
            svg.rect_world(x - 0.2, y, x + 0.2, y + 0.8, RED if i % 2 else "#FFFFFF")
    X, Y = svg.p((-5.0, -LANE - 5.2))
    svg.rect_world(-5.15, -LANE - 8.0, -4.85, -LANE - 5.2, "#607D8B")
    svg.add(render.inline_sign("2.7", X, Y, 40.0))
    _car(svg, -12.0, -LANE / 2, "E", you=True, color="blue")
    _car(svg, 17.0, LANE / 2, "W", you=False, color="red")


# ---------------------------------------------------------------- a slope from the side

def _side_car(color: str, mirrored: bool) -> str:
    """A car seen from the side, its front to the right (mirrored: to the left); wheels on y = 0, px."""
    k = "scale(-1 1)" if mirrored else "scale(1 1)"
    return (f'<g transform="{k}">'
            f'<path d="M-34 -8 L-34 -20 L-22 -23 L-13 -35 L10 -35 L20 -23 L34 -19 L34 -8 Z" fill="{BODY[color]}" stroke="{OUT}" stroke-width="1.8" stroke-linejoin="round"/>'
            f'<path d="M-17 -24 L-10 -32 L-2 -32 L-2 -24 Z" fill="{C["glass"]}"/><path d="M1 -24 L1 -32 L8 -32 L15 -24 Z" fill="{C["glass"]}"/>'
            f'<rect x="30" y="-18" width="4" height="5" fill="#FFF59D" stroke="{OUT}" stroke-width="0.8"/>'
            f'<rect x="-34" y="-18" width="3" height="5" fill="#E53935"/>'
            f'<circle cx="-20" cy="-7" r="7" fill="#263238" stroke="{OUT}" stroke-width="1"/><circle cx="-20" cy="-7" r="3" fill="#CFD8DC"/>'
            f'<circle cx="21" cy="-7" r="7" fill="#263238" stroke="{OUT}" stroke-width="1"/><circle cx="21" cy="-7" r="3" fill="#CFD8DC"/></g>')


def slope(svg: Svg, sp: dict):
    """The road rises from the left to the right. The blue car goes up, the red one comes down."""
    svg.add('<rect x="0" y="0" width="440" height="275" fill="#E3F2FD"/>')
    ang = 14.0
    k = math.tan(math.radians(ang))
    def y(x):
        return 218 - k * x
    svg.add(f'<polygon points="0,{f(y(0))} 440,{f(y(440))} 440,275 0,275" fill="{C["grass"]}"/>')
    svg.add(f'<polygon points="0,{f(y(0))} 440,{f(y(440))} 440,{f(y(440) + 16)} 0,{f(y(0) + 16)}" fill="{C["asphalt"]}"/>')
    def put(x, body):
        svg.add(f'<g transform="translate({f(x)} {f(y(x))}) rotate({f(-ang)})">{body}</g>')
    at = 220 if sp.get("obstacle", "middle") == "middle" else 190
    # the obstacle: a heap of stones with a red and white barrier before it
    stones = "".join(f'<circle cx="{a}" cy="{b}" r="{r}" fill="#8D8D8D" stroke="{OUT}" stroke-width="1.2"/>'
                     for a, b, r in ((-13, -7, 8), (13, -7, 8), (0, -8, 9), (-6, -19, 7), (7, -19, 7)))
    put(at, stones)
    put(at - 105 if at == 220 else at - 92, _side_car("blue", False))
    put(at + 118 if at == 220 else at + 150, _side_car("red", True))
    # arrows over the cars: the way each of them goes along the slope
    def arrow(x, d, col):
        svg.add(f'<g transform="translate({f(x)} {f(y(x))}) rotate({f(-ang)}) scale({d} 1)">'
                f'<polygon points="-24,-56 8,-56 8,-63 26,-52 8,-41 8,-48 -24,-48" fill="{col}" stroke="#FFFFFF" stroke-width="1.5"/></g>')
    arrow(at - 105 if at == 220 else at - 92, 1, render.ARROW["blue"])
    arrow(at + 118 if at == 220 else at + 150, -1, render.ARROW["red"])


TOP = {"four_lanes": four_lanes, "reversible": reversible, "lane_ban": lane_ban, "middle_lane_start": middle_lane_start,
       "extra_lane_end": extra_lane_end, "beacon_roadside": beacon_roadside, "slope": slope, "narrow": narrow}
OWN = {"hand": hand, "oversize_load": oversize_load}      # draw their own <svg>


def render_special(scene: dict) -> str:
    sp = scene["special"]
    if sp["code"] in OWN:
        return OWN[sp["code"]](sp)
    svg = Svg(44.0, (0.0, 0.0))
    TOP[sp["code"]](svg, sp)
    return svg.render()
