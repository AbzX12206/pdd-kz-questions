"""Close-up of traffic lights (front view), for questions about the signals themselves (п. 23-32 of the Rules).

A scene with "closeup" draws one or more traffic lights side by side, large, as a driver sees them. Every lamp is
drawn whether it is lit or not, so that the arrangement can be seen: a lit lamp is bright with a white ring
round it, a lamp that is off is a dark tint of its colour. A flashing lamp has short rays on both sides (the same
mark as in the junction scenes). Only the SvgLite subset of SVG is written (rect, circle, polygon, path, text, g).

Kinds of light (closeup.lights[].kind), all from the Rules:
  vehicle     round signals red, yellow, green (п. 23-26), vertical or horizontal; a lamp may be an arrow
              (п. 25) or a round signal with black contour arrows (п. 25 Сілтеме, п. 26); one or two additional
              sections with green arrows at the level of the green signal (п. 23); a green "+" signal (п. 32)
  pedestrian  red (standing figure) above green (walking figure) (п. 27)
  bicycle     red, yellow, green with a bicycle (п. 27)
  bicycle_small  small round signals with a white 300x200 plate with a black bicycle below (п. 27)
  reversible  red "X", green arrow pointing down, optionally a yellow arrow down to the left or right (п. 29)
  tram        four moon-white round signals in the form of the letter "T" (п. 30)
"""
from __future__ import annotations

import math

H = 300.0                      # picture height, px (like the panels)
BG = "#E4ECF2"                 # sky
POLE = "#78848C"
HOUSING = "#212121"
EDGE = "#000000"
LIT = {"red": "#FF1744", "yellow": "#FFD600", "green": "#00E676", "white": "#FFF8E1"}
OFF = {"red": "#5A2A2E", "yellow": "#5A5024", "green": "#24503A", "white": "#5C5A52"}
R = 21.0                       # lamp radius, px
STEP = 50.0                    # distance between lamp centres
PAD = 8.0                      # housing margin round a lamp
GAP = 34.0                     # between two lights

ARROW_DEG = {"up": 0, "right": 90, "down": 180, "left": 270, "down_right": 135, "down_left": 225,
             "up_right": 45, "up_left": 315}

# Close-up elements and the points of the Rules they are drawn after (docs/SCENE_FORMAT.md).
REFS = {"vehicle": "п. 23; п. 24; п. 25; п. 26", "plus": "п. 32", "pedestrian": "п. 27", "bicycle": "п. 27",
        "bicycle_small": "п. 27", "reversible": "п. 29", "tram": "п. 30"}


def f(v: float) -> str:
    return f"{v:.1f}".rstrip("0").rstrip(".")


def _arrow(cx, cy, deg, size, color, outline=None):
    """An arrow (shaft and head) pointing at deg (0 = up), size = its length."""
    s = size / 2
    w, hw, hl = size * 0.16, size * 0.36, size * 0.42
    pts = [(-w, s), (-w, -s + hl), (-hw, -s + hl), (0, -s), (hw, -s + hl), (w, -s + hl), (w, s)]
    p = " ".join(f"{f(x)},{f(y)}" for x, y in pts)
    st = f' stroke="{outline}" stroke-width="2" stroke-linejoin="round"' if outline else ""
    return f'<polygon transform="translate({f(cx)} {f(cy)}) rotate({deg})" points="{p}" fill="{color}"{st}/>'


def _contour_arrow(cx, cy, deg, size):
    """A black contour arrow drawn on a round lamp (п. 25 Сілтеме, п. 26): a black outline of an arrow."""
    s = size / 2
    w, hw, hl = size * 0.16, size * 0.36, size * 0.42
    pts = [(-w, s), (-w, -s + hl), (-hw, -s + hl), (0, -s), (hw, -s + hl), (w, -s + hl), (w, s)]
    d = "M" + " L".join(f"{f(x)} {f(y)}" for x, y in pts) + " Z"
    return (f'<path transform="translate({f(cx)} {f(cy)}) rotate({deg})" d="{d}" fill="none" stroke="#111111" '
            f'stroke-width="2.6" stroke-linejoin="round"/>')


def _x(cx, cy, size, color):
    s, w = size / 2, size * 0.13
    bar = f"{f(-w)},{f(-s)} {f(w)},{f(-s)} {f(w)},{f(s)} {f(-w)},{f(s)}"
    return "".join(f'<polygon transform="translate({f(cx)} {f(cy)}) rotate({a})" points="{bar}" fill="{color}"/>' for a in (45, -45))


def _plus(cx, cy, size, color):
    s, w = size / 2, size * 0.15
    return (f'<rect x="{f(cx - w)}" y="{f(cy - s)}" width="{f(2 * w)}" height="{f(size)}" fill="{color}"/>'
            f'<rect x="{f(cx - s)}" y="{f(cy - w)}" width="{f(size)}" height="{f(2 * w)}" fill="{color}"/>')


def _person(cx, cy, size, color, walking):
    """Pedestrian figure of a pedestrian light: standing (red) or walking (green)."""
    k = size / 40
    g = f'<g transform="translate({f(cx)} {f(cy)}) scale({f(k)})" fill="{color}">'
    g += '<circle cx="0" cy="-15" r="4.5"/>'
    if walking:
        g += ('<polygon points="-4,-9 4,-9 5,3 -1,3"/>'                    # body leaning forward
              '<polygon points="-1,2 4,2 11,18 6,19"/>'                    # front leg
              '<polygon points="-1,2 3,4 -5,19 -10,17"/>'                  # back leg
              '<polygon points="3,-8 6,-9 12,-1 9,1"/>'                    # front arm
              '<polygon points="-3,-8 -6,-7 -11,1 -8,2"/>')                # back arm
    else:
        g += ('<rect x="-5" y="-9" width="10" height="14" rx="2"/>'
              '<rect x="-5" y="4" width="4" height="15"/><rect x="1" y="4" width="4" height="15"/>'
              '<rect x="-8" y="-8" width="3" height="12"/><rect x="5" y="-8" width="3" height="12"/>')
    return g + "</g>"


def _bicycle(cx, cy, size, color):
    """A bicycle seen from the side (outline), as on a cycle signal or plate."""
    k = size / 22
    return (f'<g transform="translate({f(cx)} {f(cy)}) scale({f(k)})">'
            f'<circle cx="-6" cy="3" r="4.2" fill="none" stroke="{color}" stroke-width="1.8"/>'
            f'<circle cx="6" cy="3" r="4.2" fill="none" stroke="{color}" stroke-width="1.8"/>'
            f'<path d="M-6 3 L-1.5 -4 L4.5 -4 L6 3 M-1.5 -4 L0 3 L4.5 -4 M-3 -6 L0 -6 M4.5 -4 L4 -7.5 L6.5 -7.5" '
            f'fill="none" stroke="{color}" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"/></g>')


def _rays(cx, cy, r, color, vertical=False):
    """Short rays on both sides of a flashing lamp (left and right; above and below in a horizontal light)."""
    d = []
    for sd in (-1, 1):
        for a0, a1 in ((-r * 0.55, -r * 0.95), (0, 0), (r * 0.55, r * 0.95)):
            if vertical:
                d.append(f"M{f(cx + a0)} {f(cy + sd * (r + 6))} L{f(cx + a1)} {f(cy + sd * (r + 15))}")
            else:
                d.append(f"M{f(cx + sd * (r + 6))} {f(cy + a0)} L{f(cx + sd * (r + 15))} {f(cy + a1)}")
    dd = " ".join(d)
    return (f'<path d="{dd}" fill="none" stroke="#111111" stroke-width="6" stroke-linecap="round"/>'
            f'<path d="{dd}" fill="none" stroke="{color}" stroke-width="3" stroke-linecap="round"/>')


def lamp(cx, cy, color, state, symbol="round", r=R, rays_vertical=False):
    """One lamp. state on | off | flash. symbol: round | arrow:<dir> | contour:<dir> | x | plus
    | person | walker | bicycle. For symbols drawn in light on a dark lens (arrow, x, plus, figures, bicycle) the
    lens stays dark and the symbol is lit."""
    on = state in ("on", "flash")
    out = []
    kind, _, arg = symbol.partition(":")
    if kind in ("round", "contour"):
        out.append(f'<circle cx="{f(cx)}" cy="{f(cy)}" r="{f(r)}" fill="{LIT[color] if on else OFF[color]}"/>')
        if kind == "contour":
            out.append(_contour_arrow(cx, cy, ARROW_DEG[arg], r * 1.35))
    else:
        out.append(f'<circle cx="{f(cx)}" cy="{f(cy)}" r="{f(r)}" fill="#151515"/>')
        col = LIT[color] if on else OFF[color]
        if kind == "arrow":
            out.append(_arrow(cx, cy, ARROW_DEG[arg], r * 1.45, col))
        elif kind == "x":
            out.append(_x(cx, cy, r * 1.5, col))
        elif kind == "plus":
            out.append(_plus(cx, cy, r * 1.4, col))
        elif kind in ("person", "walker"):
            out.append(_person(cx, cy + 1, r * 1.75, col, kind == "walker"))
        elif kind == "bicycle":
            out.append(_bicycle(cx, cy + 1, r * 1.6, col))
    if on:
        out.append(f'<circle cx="{f(cx)}" cy="{f(cy)}" r="{f(r + 3)}" fill="none" stroke="#FFFFFF" stroke-width="2.5"/>')
    if state == "flash":
        out.append(_rays(cx, cy, r + 3, LIT[color], rays_vertical))
    return "".join(out)


def _housing(x0, y0, x1, y1):
    return (f'<rect x="{f(x0)}" y="{f(y0)}" width="{f(x1 - x0)}" height="{f(y1 - y0)}" rx="10" fill="{HOUSING}" '
            f'stroke="{EDGE}" stroke-width="2"/>')


def _section(cx, cy, color, state, symbol):
    h = R + PAD
    return _housing(cx - h, cy - h, cx + h, cy + h) + lamp(cx, cy, color, state, symbol)


# Each light kind: its lamps as (dx, dy, colour, key, default symbol) relative to the centre of the main housing.
def _layout(lt: dict):
    k = lt["kind"]
    if k == "vehicle":
        horiz = lt.get("orient", "vertical") == "horizontal"
        names = ("red", "yellow", "green")
        return [((i - 1) * STEP, 0, n, n, "round") if horiz else (0, (i - 1) * STEP, n, n, "round")
                for i, n in enumerate(names)]
    if k == "pedestrian":
        return [(0, -STEP / 2, "red", "red", "person"), (0, STEP / 2, "green", "green", "walker")]
    if k == "bicycle":
        return [(0, (i - 1) * STEP, n, n, "bicycle") for i, n in enumerate(("red", "yellow", "green"))]
    if k == "bicycle_small":
        return [(0, (i - 1) * STEP * 0.6, n, n, "round") for i, n in enumerate(("red", "yellow", "green"))]
    if k == "reversible":
        out = [(0, -STEP / 2, "red", "x", "x"), (0, STEP / 2, "green", "arrow_down", "arrow:down")]
        if lt.get("yellow"):
            out = [(0, -STEP, "red", "x", "x"), (0, 0, "yellow", "yellow", f"arrow:{lt['yellow']}"),
                   (0, STEP, "green", "arrow_down", "arrow:down")]
        return out
    if k == "tram":
        return [(-STEP, -STEP / 2, "white", "left", "round"), (0, -STEP / 2, "white", "middle", "round"),
                (STEP, -STEP / 2, "white", "right", "round"), (0, STEP / 2, "white", "bottom", "round")]
    raise ValueError(k)


def draw_light(lt: dict, cx: float, cy: float) -> str:
    out = []
    lamps = _layout(lt)
    small = lt["kind"] == "bicycle_small"
    r = R * (0.6 if small else 1)
    xs = [cx + d[0] for d in lamps]
    ys = [cy + d[1] for d in lamps]
    states = lt.get("lamps") or {}
    symbols = lt.get("symbols") or {}
    secs = lt.get("sections") or []
    left = [s for s in secs if s["side"] == "left"]
    right = [s for s in secs if s["side"] == "right"]
    # the pole: from under the housing to the bottom of the picture
    bottom = max(ys) + r + PAD
    out.append(f'<rect x="{f(cx - 6)}" y="{f(bottom)}" width="12" height="{f(H - bottom)}" fill="{POLE}"/>')
    out.append(_housing(min(xs) - r - PAD, min(ys) - r - PAD, max(xs) + r + PAD, max(ys) + r + PAD))
    for (dx, dy, color, key, sym), x, y in zip(lamps, xs, ys):
        out.append(lamp(x, y, color, states.get(key, "off"), symbols.get(key, sym), r,
                        lt.get("orient") == "horizontal"))
    # additional sections at the level of the green signal (п. 23)
    gy = cy + (lamps[2][1] if lt["kind"] == "vehicle" and lt.get("orient", "vertical") != "horizontal" else 0)
    step = 2 * (R + PAD) + 6
    for i, s in enumerate(right):
        sx = max(xs) + r + PAD + 3 + R + PAD + i * step
        out.append(f'<rect x="{f(max(xs) + r + PAD - 2)}" y="{f(gy - 4)}" width="{f(sx - max(xs) - r - PAD + 2)}" height="8" fill="{HOUSING}"/>')
        out.append(_section(sx, gy, "green", s.get("state", "off"), f"arrow:{s.get('arrow', 'right')}"))
    for i, s in enumerate(left):
        sx = min(xs) - r - PAD - 3 - R - PAD - i * step
        out.append(f'<rect x="{f(sx)}" y="{f(gy - 4)}" width="{f(min(xs) - r - PAD + 2 - sx)}" height="8" fill="{HOUSING}"/>')
        out.append(_section(sx, gy, "green", s.get("state", "off"), f"arrow:{s.get('arrow', 'left')}"))
    if lt.get("plus"):
        # the green "+" signal (п. 32): a section of its own next to the light, at the level of the red signal
        n = len(right)
        sx = max(xs) + r + PAD + 3 + R + PAD + n * step
        py = min(ys)
        out.append(f'<rect x="{f(max(xs) + r + PAD - 2)}" y="{f(py - 4)}" width="{f(sx - max(xs) - r - PAD + 2)}" height="8" fill="{HOUSING}"/>')
        out.append(_section(sx, py, "green", lt["plus"], "plus"))
    if small:
        # white rectangular plate 300x200 mm with a black bicycle, under the light (п. 27)
        pw, ph = 66.0, 44.0
        py = max(ys) + r + PAD + 8
        out.append(f'<rect x="{f(cx - pw / 2)}" y="{f(py)}" width="{f(pw)}" height="{f(ph)}" fill="#FFFFFF" stroke="#111111" stroke-width="2"/>')
        out.append(_bicycle(cx, py + ph / 2 + 2, 52, "#111111"))
    return "".join(out)


def extent(lt: dict):
    """Horizontal extent of a light round its centre: (left, right), px, with sections and the "+" signal."""
    lamps = _layout(lt)
    r = R * (0.6 if lt["kind"] == "bicycle_small" else 1)
    xs = [d[0] for d in lamps]
    step = 2 * (R + PAD) + 6
    secs = lt.get("sections") or []
    nl = sum(1 for s in secs if s["side"] == "left")
    nr = sum(1 for s in secs if s["side"] == "right") + (1 if lt.get("plus") else 0)
    left = min(xs) - r - PAD - nl * step
    right = max(xs) + r + PAD + nr * step
    if lt["kind"] == "bicycle_small":
        left, right = min(left, -33.0), max(right, 33.0)
    flash = any(v == "flash" for v in (lt.get("lamps") or {}).values())
    if flash and lt.get("orient") != "horizontal":
        left, right = left - 20, right + 20
    return left, right


def render_closeup(scene: dict) -> str:
    lights = scene["closeup"]["lights"]
    ext = [extent(lt) for lt in lights]
    width = sum(b - a for a, b in ext) + GAP * (len(lights) + 1)
    width = max(width, 330.0)    # not narrower than 1.1:1, so the picture keeps a usable size in the app
    total = sum(b - a for a, b in ext) + GAP * (len(lights) - 1)
    x = (width - total) / 2
    body = [f'<rect x="0" y="0" width="{f(width)}" height="{f(H)}" fill="{BG}"/>']
    for lt, (a, b) in zip(lights, ext):
        cx = x - a
        body.append(draw_light(lt, cx, H * 0.42))
        x += (b - a) + GAP
    return (f'<svg xmlns="http://www.w3.org/2000/svg" width="{f(width)}" height="{f(H)}" '
            f'viewBox="0 0 {f(width)} {f(H)}">' + "".join(body) + "</svg>\n")


def crossing_panel(signal: str, height: float = 275.0, width: float = 180.0) -> str:
    """The railway crossing light large, for the left panel of a road scene with railway.panel (п. 24 5), 31, 39):
    two red lamps side by side and one moon-white lamp below them, on a pole. signal: red_flashing (both red lamps
    flash; at the crossing they flash in turn), white_flashing, off (nothing lit). The layout is a convention: the
    Rules name the signals, not where they sit."""
    H0 = 275.0
    cx, cy = width / 2, 70.0
    dx = 40.0
    wy = cy + 2 * R + 2 * PAD + 26                  # the white lamp, apart from the rays of the red ones
    red = "flash" if signal == "red_flashing" else "off"
    white = "flash" if signal == "white_flashing" else "off"
    parts = [f'<rect x="0" y="0" width="{f(width)}" height="{f(H0)}" fill="{BG}"/>',
             f'<rect x="{f(width - 2)}" y="0" width="2" height="{f(H0)}" fill="#90A4AE"/>',
             f'<rect x="{f(cx - 5)}" y="{f(cy)}" width="10" height="{f(H0 - cy)}" fill="{POLE}"/>',
             _housing(cx - dx - R - PAD, cy - R - PAD, cx + dx + R + PAD, cy + R + PAD),
             _housing(cx - R - PAD, wy - R - PAD, cx + R + PAD, wy + R + PAD),
             lamp(cx - dx, cy, "red", red),
             lamp(cx + dx, cy, "red", red),
             lamp(cx, wy, "white", white)]
    return f'<g transform="scale({f(height / H0)})">' + "".join(parts) + "</g>"
