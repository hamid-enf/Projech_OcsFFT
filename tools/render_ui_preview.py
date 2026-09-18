#!/usr/bin/env python3
# render_ui_preview - R66: pixel-accurate PREVIEWS of the new scope /
# digital layouts, drawn from the SAME geometry constants as the XAML
# (knob 96 px, toolbar buttons 42x36, overview strip 68 px, badge 96x32,
# chart background #FF1E1E22, panel #FF232329, border #FF3A3A42, accent
# #FF7A00 ...). Purpose: self-QA — find layout mistakes BEFORE the ENF
# run (the R65 knob-in-a-button-row mistake would have been visible
# here immediately). Output: docs/renders/R66_scope.png + R66_digital.png

import math
import os

from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.join(os.path.dirname(__file__), "..")
OUT = os.path.join(ROOT, "docs", "renders")
os.makedirs(OUT, exist_ok=True)

F = "/usr/share/fonts/truetype/dejavu/"
FONT = lambda s: ImageFont.truetype(F + "DejaVuSans.ttf", s)
FONTB = lambda s: ImageFont.truetype(F + "DejaVuSans-Bold.ttf", s)
MONO = lambda s: ImageFont.truetype(F + "DejaVuSansMono.ttf", s)

# app theme
BG = (18, 18, 21)
WINDOW = (26, 26, 30)
SURFACE = (35, 35, 41)
SURFACE_ALT = (42, 42, 50)
BORDER = (58, 58, 66)
TEXT = (232, 232, 236)
TEXT_DIM = (150, 150, 158)
ACCENT = (255, 122, 0)
CYAN = (0, 200, 216)
GREEN = (122, 200, 32)
PINK = (255, 61, 168)
YELLOW = (255, 210, 90)
BLUE = (110, 155, 255)
PURPLE = (176, 107, 232)
TEAL = (80, 229, 192)
PEACH = (255, 158, 110)
GRAY = (184, 192, 208)
CHART_BG = (30, 30, 34)
GRID = (52, 52, 60)
AMBER = (255, 176, 32)
OK_GREEN = (96, 220, 120)

LANE_COLORS = [ACCENT, CYAN, GREEN, PINK, YELLOW, BLUE, PURPLE, TEAL, PEACH, GRAY]


def rr(d, box, r, fill=None, outline=None, width=1):
    d.rounded_rectangle(box, radius=r, fill=fill, outline=outline, width=width)


def text(d, xy, s, font, fill=TEXT, anchor="la"):
    d.text(xy, s, font=font, fill=fill, anchor=anchor)


def button(d, box, label, font, enabled=True, highlight=False):
    x0, y0, x1, y1 = box
    fill = SURFACE if enabled else (30, 30, 35)
    outline = ACCENT if highlight else BORDER
    rr(d, box, 4, fill=fill, outline=outline, width=1 if not highlight else 2)
    text(d, ((x0 + x1) / 2, (y0 + y1) / 2), label, font,
         fill=TEXT if enabled else (90, 90, 96), anchor="mm")


def groupbox(d, box, title):
    x0, y0, x1, y1 = box
    rr(d, box, 6, fill=WINDOW, outline=BORDER, width=1)
    tw = d.textlength(title, font=FONT(10))
    text(d, (x0 + 12, y0 - 6), title, FONTB(10), fill=TEXT_DIM)
    return (x0 + 10, y0 + 14, x1 - 10, y1 - 8)


def draw_knob(d, cx, cy, size, label, readout, angle_deg):
    """The KnobControl: label / dial(size) / readout, vertically stacked —
    exactly the control's StackPanel layout."""
    half = size / 2
    # panel behind (the scope hosts it in a padded Border)
    rr(d, (cx - half - 10, cy - half - 30, cx + half + 10, cy + half + 32), 6,
       fill=(35, 35, 41, 200), outline=BORDER)
    text(d, (cx, cy - half - 18), label, FONTB(11), fill=TEXT_DIM, anchor="mm")
    # dial
    d.ellipse((cx - half, cy - half, cx + half, cy + half), fill=SURFACE_ALT, outline=BORDER, width=1)
    # ticks (11 across 270°)
    for i in range(11):
        a = math.radians(-135 + 270 * i / 10)
        r1, r2 = half - 3, half - 3 - max(4, size * 0.07)
        d.line((cx + r1 * math.sin(a), cy - r1 * math.cos(a),
                cx + r2 * math.sin(a), cy - r2 * math.cos(a)), fill=BORDER, width=1)
    # needle (angle_deg: -135 = min, +135 = max)
    a = math.radians(angle_deg)
    nx = cx + (half - size * 0.14) * math.sin(a)
    ny = cy - (half - size * 0.14) * math.cos(a)
    d.line((cx, cy, nx, ny), fill=ACCENT, width=3)
    r = max(3, size * 0.055)
    d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=TEXT)
    text(d, (cx, cy + half + 16), readout, FONTB(13), fill=TEXT, anchor="mm")


def draw_toolbar(d, x, y, vertical=True, zoomed_hint=False):
    """The R66 ZoomToolbar: |< < > >|- + fit (+ up/down). 42x36 buttons."""
    btn_w, btn_h, gap = 42, 36, 3
    labels = ["|<", "<", ">", ">|", None, "-", "+", "fit", None, "^", "v"]
    cx = x
    for lab in labels:
        if lab is None:
            cx += 7  # the margin gaps in the XAML
            continue
        if lab in ("^", "v") and not vertical:
            continue
        button(d, (cx, y, cx + btn_w, y + btn_h), lab, FONTB(13))
        cx += btn_w + gap
    return cx


def sine(y_center, amp, phase, x0, x1, step=2):
    pts = []
    for x in range(x0, x1, step):
        pts.append((x, y_center - amp * math.sin((x - x0) * 0.035 + phase)))
    return pts


def square(y_lo, y_hi, x0, x1, period, phase=0.0, duty=0.5):
    pts = [(x0, y_lo)]
    y = y_lo
    for x in range(x0, x1, 2):
        k = ((x - x0 + phase) % period) / period
        ny = y_hi if k < duty else y_lo
        if ny != y:
            pts.append((x, y))
            pts.append((x, ny))
            y = ny
        pts.append((x, y))
    return pts


# =====================================================================
# 1) THE SCOPE WINDOW (OscilloscopeWindow, R66)
# =====================================================================
def render_scope():
    W, H = 1380, 860
    img = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(img, "RGBA")

    # ---- top toolbar row (restored: buttons/combos only, NO knob) ----
    top = groupbox(d, (10, 16, W - 10, 78), "HORIZONTAL / ACQUISITION")
    x, y = top[0], top[1] + 4
    text(d, (x, y + 10), "Mode:", FONT(11), fill=TEXT_DIM); x += 42
    button(d, (x, y, x + 150, y + 26), "Rolling (free run)", FONT(10)); x += 154
    text(d, (x, y + 10), "Rate:", FONT(11), fill=TEXT_DIM); x += 36
    button(d, (x, y, x + 90, y + 26), "2.5 MS/s", FONT(10)); x += 94
    text(d, (x + 14, y + 10), "☐ Auto-scale Y", FONT(11), fill=TEXT_DIM); x += 110
    button(d, (x + 12, y, x + 90, y + 26), "Auto-set", FONT(10)); x += 98
    button(d, (x + 14, y, x + 102, y + 26), "Stop", FONTB(11), highlight=True); x += 110
    button(d, (x + 6, y, x + 76, y + 26), "Single", FONT(10)); x += 84
    button(d, (x + 6, y, x + 76, y + 26), "Clear", FONT(10)); x += 84
    text(d, (x + 14, y + 10), "Rec: CH1", FONT(11), fill=TEXT_DIM); x += 66
    button(d, (x + 8, y, x + 92, y + 26), "Record…", FONT(10))

    # ---- left options column (simplified representation) ----
    left = groupbox(d, (10, 90, 318, H - 10), "CHANNELS / TRIGGER")
    yy = left[1] + 6
    for ch, color in enumerate([ACCENT, CYAN, GREEN, PINK]):
        rr(d, (left[0], yy, left[2], yy + 44), 4, fill=SURFACE, outline=BORDER)
        d.rectangle((left[0] + 8, yy + 8, left[0] + 20, yy + 20), fill=color)
        text(d, (left[0] + 28, yy + 8), "CH%d" % (ch + 1), FONTB(11))
        text(d, (left[0] + 78, yy + 8), "V/div 200 mV", FONT(10), fill=TEXT_DIM)
        text(d, (left[0] + 78, yy + 24), "Pos 0.00 V", FONT(10), fill=TEXT_DIM)
        yy += 50
    rr(d, (left[0], yy + 4, left[2], yy + 58), 4, fill=SURFACE, outline=BORDER)
    text(d, (left[0] + 10, yy + 12), "Trigger: Edge  CH1  Rising", FONT(10), fill=TEXT_DIM)
    text(d, (left[0] + 10, yy + 30), "Level: 0.50 V", FONT(10), fill=TEXT_DIM)
    yy += 66
    text(d, (left[0] + 10, yy), "(options drawer moves these", FONT(9), fill=(110, 110, 120))
    text(d, (left[0] + 10, yy + 14), "off the chart in stage 7.1)", FONT(9), fill=(110, 110, 120))

    # ---- chart area ----
    cx0, cy0, cx1 = 328, 90, W - 10
    overview_h = 68 + 4
    cy1 = H - 10 - overview_h - 14
    d.rectangle((cx0, cy0, cx1, cy1 - overview_h - 4), fill=CHART_BG)

    # graticule: 10 x 8 divisions
    gx0, gy0, gx1, gy1 = cx0 + 40, cy0 + 8, cx1 - 8, cy1 - overview_h - 4 - 8
    for i in range(11):
        x = gx0 + (gx1 - gx0) * i / 10
        d.line((x, gy0, x, gy1), fill=GRID, width=1)
    for i in range(9):
        y = gy0 + (gy1 - gy0) * i / 8
        d.line((gx0, y, gx1, y), fill=GRID, width=1)
    # axis labels (time/div after zoom state)
    for i in range(6):
        x = gx0 + (gx1 - gx0) * (i + 0.5) / 6
        text(d, (x, gy1 + 3), "-%.1f" % (2.0 - i * 0.8), FONT(9), fill=TEXT_DIM, anchor="ma")

    # traces (the ZOOMED state: a captured buffer, window on part of it)
    mid = (gy0 + gy1) / 2
    d.line(sine(mid, (gy1 - gy0) * 0.28, 0.0, gx0, gx1), fill=ACCENT, width=2)
    d.line(sine(mid - (gy1 - gy0) * 0.22, (gy1 - gy0) * 0.16, 1.7, gx0, gx1), fill=CYAN, width=2)
    d.line(sine(mid + (gy1 - gy0) * 0.25, (gy1 - gy0) * 0.10, 3.4, gx0, gx1), fill=GREEN, width=2)
    # cursor readout (top of chart, like the app)
    text(d, (gx0 + 6, gy0 + 4), "CH1 1.234 kHz   Vpp 1.62 V   Δt 408.2 µs", MONO(10), fill=TEXT)

    # ---- R66 overlays on the chart ----
    # navigation toolbar (top-right)
    draw_toolbar(d, cx1 - 480, cy0 + 8, vertical=True)
    # LIVE/ZOOMED badge (top-left) — the zoomed state after a user zoom
    badge_w, badge_h = 220, 32
    rr(d, (cx0 + 8, cy0 + 8, cx0 + 8 + badge_w, cy0 + 8 + badge_h), 4,
       fill=SURFACE, outline=BORDER)
    text(d, (cx0 + 16, cy0 + 8 + badge_h / 2), "⤢ ZOOMED — resume live", FONTB(11),
         fill=AMBER, anchor="lm")

    # the s/div KNOB (left edge, vertically centred, 96 px dial)
    draw_knob(d, cx0 + 8 + 10 + 48, (cy0 + cy1) / 2 - 6, 96, "s/div", "200 µs", -108)

    # ---- the CAPTURE OVERVIEW strip (multi-view) ----
    oy0 = cy1 - overview_h + 4
    ox0, ox1 = cx0, cx1
    rr(d, (ox0, oy0, ox1, oy0 + 68), 3, fill=(35, 35, 41), outline=BORDER)
    text(d, (ox0 + 8, oy0 + 3), "CAPTURE OVERVIEW", FONTB(9), fill=(122, 122, 133))
    # envelope of the full retained capture (CH1)
    env_top, env_bottom = oy0 + 14, oy0 + 62
    pts_top = []
    pts_bot = []
    for x in range(int(ox0) + 4, int(ox1) - 4, 2):
        k = (x - ox0) / (ox1 - ox0)
        env = 0.36 * math.sin(k * 40) * (0.6 + 0.4 * math.sin(k * 3))
        pts_top.append((x, (env_top + env_bottom) / 2 - env * (env_bottom - env_top) / 2))
        pts_bot.append((x, (env_top + env_bottom) / 2 + env * (env_bottom - env_top) / 2))
    d.line(pts_top, fill=ACCENT, width=1)
    d.line(pts_bot, fill=ACCENT, width=1)
    # the viewport window rect (the zoomed part) + edge handles
    vw0 = ox0 + (ox1 - ox0) * 0.28
    vw1 = ox0 + (ox1 - ox0) * 0.62
    d.rectangle((vw0, oy0 + 10, vw1, oy0 + 66), fill=(255, 122, 0, 40), outline=ACCENT, width=1)
    for hx in (vw0, vw1):
        d.rectangle((hx - 3, oy0 + 10, hx + 3, oy0 + 66), fill=ACCENT)
    text(d, ((vw0 + vw1) / 2, oy0 + 66 + 1), "drag = pan · edges = zoom · 2×click = fit",
         FONT(9), fill=TEXT_DIM, anchor="mm")

    img.save(os.path.join(OUT, "R66_scope.png"))
    print("wrote R66_scope.png")


# =====================================================================
# 2) THE DIGITAL WINDOW (DigitalScope/LogicAnalyzer, R66)
# =====================================================================
def render_digital():
    W, H = 1240, 800
    img = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(img, "RGBA")

    top = groupbox(d, (10, 16, W - 10, 74), "DIGITAL / CAPTURE")
    x, y = top[0], top[1] + 4
    button(d, (x, y, x + 92, y + 26), "Capture", FONT(10), highlight=True); x += 98
    button(d, (x, y, x + 92, y + 26), "Stop", FONT(10)); x += 98
    text(d, (x + 8, y + 10), "Rate: 1 MS/s", FONT(11), fill=TEXT_DIM); x += 100
    text(d, (x + 8, y + 10), "Trigger: 0 1 ↑ X …", FONT(11), fill=TEXT_DIM)

    # lane editors (left, 322 px in the app)
    left = groupbox(d, (10, 86, 332, H - 10), "LANES")
    yy = left[1] + 6
    for lane in range(10):
        rr(d, (left[0], yy, left[2], yy + 40), 4, fill=SURFACE, outline=BORDER)
        d.rectangle((left[0] + 8, yy + 8, left[0] + 18, yy + 18), fill=LANE_COLORS[lane])
        text(d, (left[0] + 26, yy + 6), "D%d" % lane, FONTB(11))
        text(d, (left[0] + 26, yy + 22), "enabled", FONT(9), fill=TEXT_DIM)
        text(d, (left[2] - 54, yy + 12), "0/1", FONT(10), fill=TEXT_DIM)
        yy += 46

    # chart
    cx0, cy0, cx1 = 342, 86, W - 10
    overview_h = 72
    cy1 = H - 10 - overview_h - 12
    d.rectangle((cx0, cy0, cx1, cy1 - overview_h - 4), fill=CHART_BG)

    lanes_top, lanes_bot = cy0 + 10, cy1 - overview_h - 4 - 10
    lane_h = (lanes_bot - lanes_top) / 10
    # decoder bands (i2c-ish) on the zoomed view
    band = [(0.10, 0.22, "0x53 ACK", CYAN), (0.30, 0.46, "0x27 W", TEAL), (0.55, 0.70, "0x00 NAK", PINK)]
    for lane in range(10):
        y_lo = lanes_top + lane_h * lane + lane_h * 0.3
        y_hi = lanes_top + lane_h * lane + lane_h * 0.05
        period = 90 + lane * 37
        pts = square(y_lo, y_hi, int(cx0) + 30, int(cx1) - 10, period, phase=lane * 13.0)
        d.line(pts, fill=LANE_COLORS[lane], width=2)
    for (a, b, label, col) in band:
        bx0 = cx0 + 30 + (cx1 - cx0 - 40) * a
        bx1 = cx0 + 30 + (cx1 - cx0 - 40) * b
        d.rectangle((bx0, lanes_top, bx1, lanes_bot), fill=col + (36,))
        d.line((bx0, lanes_top, bx0, lanes_bot), fill=col, width=1)
        d.line((bx1, lanes_top, bx1, lanes_bot), fill=col, width=1)
        text(d, ((bx0 + bx1) / 2, lanes_top + 2), label, FONTB(9), fill=col, anchor="ma")
    # lane names on the left
    for lane in range(10):
        text(d, (cx0 + 6, lanes_top + lane_h * lane + lane_h / 2), "D%d" % lane,
             FONTB(10), fill=LANE_COLORS[lane], anchor="lm")

    draw_toolbar(d, cx1 - 400, cy0 + 8, vertical=False)

    # capture overview strip
    oy0 = cy1 - overview_h + 4
    rr(d, (cx0, oy0, cx1, oy0 + 68), 3, fill=(35, 35, 41), outline=BORDER)
    text(d, (cx0 + 8, oy0 + 3), "CAPTURE OVERVIEW", FONTB(9), fill=(122, 122, 133))
    row_space = 60 / 10
    for lane in range(10):
        ytop = oy0 + 4 + lane * row_space + 1
        yh = row_space - 2
        pts = square(ytop + yh, ytop, int(cx0) + 4, int(cx1) - 4, 26 + lane * 9, phase=lane * 5.0)
        d.line(pts, fill=LANE_COLORS[lane] + (200,), width=1)
    vw0 = cx0 + (cx1 - cx0) * 0.05
    vw1 = cx0 + (cx1 - cx0) * 0.38
    d.rectangle((vw0, oy0 + 8, vw1, oy0 + 66), fill=(255, 122, 0, 40), outline=ACCENT, width=1)
    for hx in (vw0, vw1):
        d.rectangle((hx - 3, oy0 + 8, hx + 3, oy0 + 66), fill=ACCENT)

    img.save(os.path.join(OUT, "R66_digital.png"))
    print("wrote R66_digital.png")


if __name__ == "__main__":
    render_scope()
    render_digital()
