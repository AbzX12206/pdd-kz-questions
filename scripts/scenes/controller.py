"""The pose panel of a traffic controller (or railway crossing attendant): a large faceless figure on the left of a
road scene whose `controller` has `"panel": true`. The road scene shows where the controller stands and which way the
chest faces; the panel shows the arm positions of п. 33 (and п. 115 3) for an attendant) at exact angles:

- arms_down:          both arms along the body (front view);
- arms_side:          both arms horizontal, to the sides (front view);
- arm_up:             the right arm vertical, up; the left arm down (front view; the right arm is on the viewer's left);
- right_arm_forward:  side view from the controller's right: the right arm horizontal, forward; the left arm down.

The figure has no face. In the front view the chest is marked by a badge and the belt buckle; in the side view the
cap's visor shows which way the controller looks. `tool`: baton (white with black stripes, in the right hand),
lantern (red light, in the right hand), disc (red disc with a white rim, in the right hand) or none.
"""
from __future__ import annotations

PANEL_W = 180          # px; the road scene behind it should be shifted by view.center = [-PANEL_W / 20, y] metres
H = 275
BG = "#F4F6F8"
EDGE = "#90A4AE"
UNIFORM = "#2E3B4E"
SKIN = "#E0B48A"
OUT = "#1A1A1A"
ARM_W = 11
ARM_L = 50
SHOULDER = 21          # half the shoulder width
DOWN, SIDE_R, SIDE_L, UP = 0, 90, -90, 180   # rotation of an arm drawn pointing down; +90 = to the viewer's left


def f(v: float) -> str:
    return f"{v:.2f}".rstrip("0").rstrip(".")


def _tool(tool: str) -> str:
    """Drawn at the end of an arm pointing down (local coordinates: the hand at y = ARM_L)."""
    y = ARM_L - 4
    if tool == "baton":
        parts = [f'<rect x="-3" y="{f(y)}" width="6" height="30" rx="2" fill="#FFFFFF" stroke="{OUT}" stroke-width="1"/>']
        for k in (1, 3):
            parts.append(f'<rect x="-3" y="{f(y + k * 6.5)}" width="6" height="6" fill="{OUT}"/>')
        return "".join(parts)
    if tool == "lantern":
        return (f'<rect x="-8" y="{f(y + 2)}" width="16" height="20" rx="3" fill="#37474F" stroke="{OUT}" stroke-width="1"/>'
                f'<circle cx="0" cy="{f(y + 12)}" r="6" fill="#E53935" stroke="#FFFFFF" stroke-width="1.2"/>')
    if tool == "disc":
        return (f'<rect x="-2" y="{f(y)}" width="4" height="14" fill="{OUT}"/>'
                f'<circle cx="0" cy="{f(y + 24)}" r="12" fill="#E53935" stroke="#FFFFFF" stroke-width="3"/>'
                f'<circle cx="0" cy="{f(y + 24)}" r="13.5" fill="none" stroke="{OUT}" stroke-width="1"/>')
    return ""


def _arm(x: float, y: float, angle: float, tool: str = "") -> str:
    return (f'<g transform="translate({f(x)} {f(y)}) rotate({f(angle)})">' + _tool(tool) +
            f'<rect x="{f(-ARM_W / 2)}" y="-4" width="{ARM_W}" height="{ARM_L}" rx="5" fill="{UNIFORM}" stroke="{OUT}" stroke-width="1.2"/>'
            f'<circle cx="0" cy="{ARM_L - 2}" r="5.5" fill="{SKIN}" stroke="{OUT}" stroke-width="1"/></g>')


def _front(pose: str, tool: str) -> str:
    sy = 64                                         # shoulder line; the figure is centred at x = 0
    right = {"arms_down": DOWN, "arms_side": SIDE_R, "arm_up": UP}[pose]
    left = {"arms_down": DOWN, "arms_side": SIDE_L, "arm_up": DOWN}[pose]
    p = []
    # legs, shoes
    p.append(f'<rect x="-17" y="130" width="15" height="76" rx="3" fill="{UNIFORM}" stroke="{OUT}" stroke-width="1.2"/>')
    p.append(f'<rect x="2" y="130" width="15" height="76" rx="3" fill="{UNIFORM}" stroke="{OUT}" stroke-width="1.2"/>')
    p.append(f'<rect x="-20" y="202" width="18" height="8" rx="3" fill="{OUT}"/>')
    p.append(f'<rect x="2" y="202" width="18" height="8" rx="3" fill="{OUT}"/>')
    # torso with belt, buckle and a badge on the chest
    p.append(f'<path d="M{-SHOULDER} {sy - 6} L{SHOULDER} {sy - 6} L18 136 L-18 136 Z" fill="{UNIFORM}" stroke="{OUT}" stroke-width="1.2"/>')
    p.append(f'<rect x="-19" y="120" width="38" height="6" fill="#ECEFF1" stroke="{OUT}" stroke-width="0.8"/>')
    p.append(f'<rect x="-3" y="119" width="6" height="8" fill="#FBC02D" stroke="{OUT}" stroke-width="0.8"/>')
    p.append(f'<polygon points="6,72 14,72 14,82 10,86 6,82" fill="#FBC02D" stroke="{OUT}" stroke-width="0.8"/>')
    # head without a face, cap
    p.append(f'<rect x="-5" y="{sy - 12}" width="10" height="8" fill="{SKIN}"/>')
    p.append(f'<circle cx="0" cy="{sy - 24}" r="13" fill="{SKIN}" stroke="{OUT}" stroke-width="1.2"/>')
    p.append(f'<path d="M-15 {sy - 32} Q0 {sy - 50} 15 {sy - 32} Z" fill="{UNIFORM}" stroke="{OUT}" stroke-width="1.2"/>')
    p.append(f'<rect x="-15" y="{sy - 33}" width="30" height="5" fill="#ECEFF1" stroke="{OUT}" stroke-width="0.8"/>')
    # arms over the torso; the controller's right arm is on the viewer's left
    p.append(_arm(-SHOULDER + 3, sy, right, tool))
    p.append(_arm(SHOULDER - 3, sy, left))
    return "".join(p)


def _side(tool: str) -> str:
    """Seen from the controller's right side, looking to the right of the picture."""
    sy = 64
    p = []
    p.append(_arm(-2, sy, DOWN))                    # the left arm, behind the body
    p.append(f'<rect x="-9" y="130" width="16" height="76" rx="3" fill="{UNIFORM}" stroke="{OUT}" stroke-width="1.2"/>')
    p.append(f'<rect x="-9" y="202" width="24" height="8" rx="3" fill="{OUT}"/>')
    p.append(f'<path d="M-12 {sy - 6} L12 {sy - 6} L11 136 L-11 136 Z" fill="{UNIFORM}" stroke="{OUT}" stroke-width="1.2"/>')
    p.append(f'<rect x="-12" y="120" width="24" height="6" fill="#ECEFF1" stroke="{OUT}" stroke-width="0.8"/>')
    p.append(f'<rect x="-4" y="{sy - 12}" width="9" height="8" fill="{SKIN}"/>')
    p.append(f'<circle cx="0" cy="{sy - 24}" r="13" fill="{SKIN}" stroke="{OUT}" stroke-width="1.2"/>')
    p.append(f'<path d="M-14 {sy - 32} Q-2 {sy - 50} 13 {sy - 32} Z" fill="{UNIFORM}" stroke="{OUT}" stroke-width="1.2"/>')
    p.append(f'<rect x="-14" y="{sy - 33}" width="27" height="5" fill="#ECEFF1" stroke="{OUT}" stroke-width="0.8"/>')
    p.append(f'<path d="M12 {sy - 31} L25 {sy - 28} L12 {sy - 27} Z" fill="{OUT}"/>')        # visor: looks right
    p.append(_arm(2, sy, -90, tool))                 # the right arm, horizontal, forward (to the right)
    return "".join(p)


def pose_panel(pose: str, tool: str = "none", height: float = H) -> str:
    """The panel for a picture `height` px high (440 x 275 px at the default view width; it scales with the view)."""
    body = _side(tool) if pose == "right_arm_forward" else _front(pose, tool)
    scale = 0.9
    tool_len = {"baton": 26, "lantern": 20, "disc": 36}.get(tool, 0)
    reach = SHOULDER - 3 + ARM_L + 4
    if pose == "arms_side":
        left, right = reach + tool_len, reach
    elif pose == "right_arm_forward":
        left, right = 14, reach + tool_len
    else:
        left, right = SHOULDER + 8, SHOULDER + 8
    cx = (PANEL_W - (left + right) * scale) / 2 + left * scale
    top = (H - 214 * scale) / 2 + (8 if pose != "arm_up" else 22)
    k = height / H
    return (f'<g transform="scale({f(k)})"><rect x="0" y="0" width="{PANEL_W}" height="{H}" fill="{BG}"/>'
            f'<rect x="{PANEL_W - 2}" y="0" width="2" height="{H}" fill="{EDGE}"/>'
            f'<g transform="translate({f(cx)} {f(top)}) scale({f(scale)})">{body}</g></g>')
