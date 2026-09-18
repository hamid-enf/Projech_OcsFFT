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
# 1) THE SCOPE WINDOW (OscilloscopeWindow, R68: dockable options panel
#    (4 sides) + the chart ALWAYS centred + V/div & position sliders)
# =====================================================================
def render_scope():
    W, H = 1380, 860
    img = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(img, "RGBA")
    BTN = 'Background="{DynamicResource Brush.Surface}"'

    # ---- R67 command strip + R68 dock buttons ----
    y = 16
    button(d, (10, y, 126, y + 34), "\u2630 Options", FONTB(11))
    button(d, (134, y, 250, y + 34), "\u2699 Horizontal \u25BE", FONTB(11), highlight=True)
    text(d, (264, y + 17), "Dock:", FONT(11), fill=TEXT_DIM, anchor="lm")
    bx = 302
    for label, hot in [("\u25C0", False), ("\u25B6", True), ("\u25B2", False), ("\u25BC", False)]:
        button(d, (bx, y, bx + 38, y + 34), label, FONTB(12), highlight=hot)
        bx += 41
    text(d, (bx + 10, y + 17), "panel docks to any side; splitter resizes it", FONT(10),
         fill=TEXT_DIM, anchor="lm")
    y += 42

    # ---- acquisition deck (collapsible; knob docked LEFT, 72 px) ----
    deck = groupbox(d, (10, y, W - 10, y + 150), "HORIZONTAL / ACQUISITION")
    dx0, dy0, dx1, dy1 = deck
    # R69: s/div SLIDER panel (index 7 = 200 us on the 19-rung 1-2-5 ladder)
    sp_x0, sp_y0, sp_w, sp_h = dx0, dy0 - 4, 168, 64
    rr(d, (sp_x0, sp_y0, sp_x0 + sp_w, sp_y0 + sp_h), 6, fill=(35, 35, 41, 170), outline=BORDER)
    text(d, (sp_x0 + 10, sp_y0 + 8), "s/div", FONT(11), fill=TEXT_DIM)
    text(d, (sp_x0 + sp_w - 10, sp_y0 + 8), "200 \u00b5s/div", FONT(11), fill=TEXT, anchor="ra")
    trk_y = sp_y0 + 38
    rr(d, (sp_x0 + 12, trk_y, sp_x0 + sp_w - 12, trk_y + 4), 2, fill=SURFACE_ALT)
    for i in range(19):
        x = sp_x0 + 12 + (sp_w - 24) * i / 18
        d.line((x, trk_y - 4, x, trk_y), fill=TEXT_DIM, width=1)
        d.line((x, trk_y + 4, x, trk_y + 9), fill=(90, 90, 100), width=1)
    px = sp_x0 + 12 + (sp_w - 24) * 7 / 18
    d.ellipse((px - 7, trk_y - 5, px + 7, trk_y + 9), fill=ACCENT, outline=TEXT)
    rx, ry = dx0 + 118, dy0 - 2
    text(d, (rx, ry + 10), "Mode:", FONT(11), fill=TEXT_DIM); rx += 44
    button(d, (rx, ry, rx + 140, ry + 26), "Rolling (free run)", FONT(10)); rx += 144
    text(d, (rx, ry + 10), "Rate:", FONT(11), fill=TEXT_DIM); rx += 36
    button(d, (rx, ry, rx + 96, ry + 26), "2.5 MS/s", FONT(10)); rx += 100
    text(d, (rx, ry + 10), "ladder 1 M..10 GS/s", FONT(10), fill=TEXT_DIM); rx += 118
    text(d, (rx, ry + 10), "\u2610 Auto-scale Y", FONT(11), fill=TEXT_DIM); rx += 96
    button(d, (rx, ry, rx + 78, ry + 26), "Auto-set", FONT(10)); rx += 82
    button(d, (rx, ry, rx + 88, ry + 26), "Stop", FONTB(11), highlight=True); rx += 92
    button(d, (rx, ry, rx + 70, ry + 26), "Single", FONT(10)); rx += 74
    button(d, (rx, ry, rx + 70, ry + 26), "Clear", FONT(10))
    ry += 34
    button(d, (dx0 + 118, ry, dx0 + 118 + 108, ry + 26), "Open .enfcap\u2026", FONT(10))
    button(d, (dx0 + 118 + 112, ry, dx0 + 118 + 112 + 82, ry + 26), "Export\u2026", FONT(10))
    button(d, (dx0 + 118 + 112 + 86, ry, dx0 + 118 + 112 + 86 + 64, ry + 26), "Ref\u2026", FONT(10))
    text(d, (dx0 + 118 + 112 + 86 + 74, ry + 13), "Cursors A/B \u00b7 C/D    Display: Y-T",
         FONT(10), fill=TEXT_DIM, anchor="lm")
    y = dy1 + 8

    # ---- status bar (FPS honest: idle when idle) ----
    status_y = H - 10 - 16
    text(d, (12, status_y), "profile Balanced  |  fs 2.5 MS/s (ladder to 10 GS/s)  |  achieved 1.2 MS/s per channel  |  idle",
         MONO(11), fill=TEXT_DIM)

    # ---- R68 fill: chart centre + options panel docked RIGHT (MEASURE) ----
    fill_y0, fill_y1 = y, status_y - 8
    panel_w = 330
    cx0, cx1 = 10, W - 10 - panel_w - 8
    overview_h = 72
    cy0, cy1 = fill_y0, fill_y1
    d.rectangle((cx0, cy0, cx1, cy1 - overview_h), fill=CHART_BG)
    gx0, gy0, gx1, gy1 = cx0 + 40, cy0 + 8, cx1 - 8, cy1 - overview_h - 8
    for i in range(11):
        x = gx0 + (gx1 - gx0) * i / 10
        d.line((x, gy0, x, gy1), fill=GRID, width=1)
    for i in range(9):
        yy = gy0 + (gy1 - gy0) * i / 8
        d.line((gx0, yy, gx1, yy), fill=GRID, width=1)
    mid = (gy0 + gy1) / 2
    d.line(sine(mid, (gy1 - gy0) * 0.30, 0.0, gx0, gx1), fill=ACCENT, width=2)
    d.line(sine(mid - (gy1 - gy0) * 0.22, (gy1 - gy0) * 0.16, 1.7, gx0, gx1), fill=CYAN, width=2)
    d.line(sine(mid + (gy1 - gy0) * 0.26, (gy1 - gy0) * 0.10, 3.4, gx0, gx1), fill=GREEN, width=2)
    text(d, (gx0 + 6, gy0 + 4), "CH1 1.234 kHz   Vpp 1.62 V", MONO(10), fill=TEXT)
    draw_toolbar(d, cx1 - 480, cy0 + 8, vertical=True)
    rr(d, (cx0 + 8, cy0 + 8, cx0 + 8 + 140, cy0 + 8 + 32), 4, fill=SURFACE, outline=BORDER)
    text(d, (cx0 + 16, cy0 + 24), "\u25cf LIVE", FONTB(11), fill=OK_GREEN, anchor="lm")
    oy0 = cy1 - overview_h + 4
    rr(d, (cx0, oy0, cx1, oy0 + 68), 3, fill=(35, 35, 41), outline=BORDER)
    text(d, (cx0 + 8, oy0 + 3), "CAPTURE OVERVIEW", FONTB(9), fill=(122, 122, 133))
    env_top, env_bottom = oy0 + 14, oy0 + 62
    pts_top, pts_bot = [], []
    for x in range(int(cx0) + 4, int(cx1) - 4, 2):
        k = (x - cx0) / (cx1 - cx0)
        env = 0.36 * math.sin(k * 40) * (0.6 + 0.4 * math.sin(k * 3))
        pts_top.append((x, (env_top + env_bottom) / 2 - env * (env_bottom - env_top) / 2))
        pts_bot.append((x, (env_top + env_bottom) / 2 + env * (env_bottom - env_top) / 2))
    d.line(pts_top, fill=ACCENT, width=1)
    d.line(pts_bot, fill=ACCENT, width=1)
    vw0 = cx0 + (cx1 - cx0) * 0.72
    vw1 = cx0 + (cx1 - cx0) * 0.99
    d.rectangle((vw0, oy0 + 10, vw1, oy0 + 66), fill=(255, 122, 0, 40), outline=ACCENT, width=1)
    for hx in (vw0, vw1):
        d.rectangle((hx - 3, oy0 + 10, hx + 3, oy0 + 66), fill=ACCENT)

    # splitter + the docked-right options panel with the MEASURE tab
    d.rectangle((cx1 + 2, fill_y0, cx1 + 6, fill_y1), fill=BORDER)
    ox0, ox1 = W - 10 - panel_w, W - 10
    rr(d, (ox0, fill_y0, ox1, fill_y1), 3, fill=(35, 35, 41), outline=BORDER)
    tab_w = (panel_w - 12 - 8) / 3.0
    for i, label in enumerate(["CH 1-4", "TRIGGER", "MEASURE"]):
        bx0 = ox0 + 6 + i * (tab_w + 4)
        button(d, (bx0, fill_y0 + 6, bx0 + tab_w, fill_y0 + 6 + 30), label, FONTB(10),
               highlight=(i == 2))
    # measurement grid (per-channel metrics — back on screen)
    cols = ["", "freq", "Vpp", "mean", "min", "max"]
    colx = [ox0 + 8, ox0 + 54, ox0 + 116, ox0 + 176, ox0 + 232, ox0 + 268]
    ty = fill_y0 + 46
    for j, c in enumerate(cols):
        text(d, (colx[j], ty), c, FONTB(9), fill=TEXT_DIM)
    ty += 16
    metrics = [("CH1", ACCENT, "1.234k", "1.62", "0.01", "-0.81", "0.81"),
               ("CH2", CYAN, "50.00k", "0.88", "-0.02", "-0.45", "0.43"),
               ("CH3", GREEN, "25.00k", "0.51", "0.00", "-0.26", "0.25"),
               ("CH4", PINK, "\u2014", "\u2014", "\u2014", "\u2014", "\u2014")]
    for name, color, freq, vpp, mean, mn, mx in metrics:
        d.rectangle((colx[0], ty + 1, colx[0] + 8, ty + 9), fill=color)
        text(d, (colx[0] + 14, ty), name, FONTB(10), fill=color)
        text(d, (colx[1], ty), freq, MONO(10))
        text(d, (colx[2], ty), vpp, MONO(10))
        text(d, (colx[3], ty), mean, MONO(10))
        text(d, (colx[4], ty), mn, MONO(10))
        text(d, (colx[5], ty), mx, MONO(10))
        ty += 15
    ty += 6
    text(d, (ox0 + 8, ty), "DeepMeasure: CH1 [Analyze]", FONT(10), fill=TEXT_DIM)
    ty += 16
    rr(d, (ox0 + 6, ty, ox1 - 6, ty + 60), 3, fill=WINDOW, outline=BORDER)
    text(d, (ox0 + 12, ty + 6), "3 cycles: f 1.233k-1.235k  duty 50.1%", FONT(9), fill=TEXT_DIM)
    text(d, (ox0 + 12, ty + 22), "rise 214 ns  fall 198 ns", FONT(9), fill=TEXT_DIM)
    text(d, (ox0 + 12, ty + 38), "(tab scrolls for the full table)", FONT(9), fill=(110, 110, 120))

    img.save(os.path.join(OUT, "R70_scope.png"))
    print("wrote R70_scope.png")


def render_scope_chtab():
    """The CH 1-4 tab: the V/div + Position SLIDERS (R68)."""
    W, H = 460, 560
    img = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(img, "RGBA")
    rr(d, (10, 10, W - 10, H - 10), 3, fill=(35, 35, 41), outline=BORDER)
    tab_w = (W - 20 - 12 - 8) / 3.0
    for i, label in enumerate(["CH 1-4", "TRIGGER", "MEASURE"]):
        bx0 = 16 + i * (tab_w + 4)
        button(d, (bx0, 16, bx0 + tab_w, 46), label, FONTB(10), highlight=(i == 0))
    y = 60
    for ch, color in enumerate([ACCENT, CYAN, GREEN, PINK]):
        rr(d, (16, y, W - 16, y + 118), 4, fill=SURFACE, outline=BORDER)
        d.rectangle((24, y + 8, 36, y + 20), fill=color)
        text(d, (44, y + 8), "CH%d" % (ch + 1), FONTB(12))
        text(d, (110, y + 10), "\u2611 Enabled   1.0 kHz sine", FONT(10), fill=TEXT_DIM)
        # V/div slider row
        sy = y + 36
        text(d, (24, sy + 4), "V/div", FONT(10), fill=TEXT_DIM)
        sx0, sx1 = 90, W - 96
        rr(d, (sx0, sy + 8, sx1, sy + 12), 2, fill=SURFACE_ALT)
        for i in range(21):
            x = sx0 + (sx1 - sx0) * i / 20
            d.line((x, sy + 2, x, sy + 8), fill=TEXT_DIM, width=1)
            d.line((x, sy + 12, x, sy + 18), fill=(90, 90, 100), width=1)
        px = sx0 + (sx1 - sx0) * 8 / 20
        d.ellipse((px - 7, sy + 3, px + 7, sy + 17), fill=ACCENT, outline=TEXT)
        text(d, (W - 92, sy + 4), "500 mV", MONO(11))
        # Position slider row
        sy = y + 72
        text(d, (24, sy + 4), "Position", FONT(10), fill=TEXT_DIM)
        rr(d, (sx0, sy + 8, sx1, sy + 12), 2, fill=SURFACE_ALT)
        for i in range(11):
            x = sx0 + (sx1 - sx0) * i / 10
            d.line((x, sy + 2, x, sy + 8), fill=TEXT_DIM, width=1)
            d.line((x, sy + 12, x, sy + 18), fill=(90, 90, 100), width=1)
        d.ellipse((sx0 + (sx1 - sx0) * 0.5 - 7, sy + 3, sx0 + (sx1 - sx0) * 0.5 + 7, sy + 17),
                  fill=ACCENT, outline=TEXT)
        text(d, (W - 92, sy + 4), "0.00 V", MONO(11))
        y += 126
    img.save(os.path.join(OUT, "R70_scope_chtab.png"))
    print("wrote R70_scope_chtab.png")


# =====================================================================
# 2) THE DIGITAL WINDOW (DigitalScope/LogicAnalyzer, R66)
# =====================================================================


def render_fft():
    """R70: the FFT Analyzer with the scope's dock pattern - the option decks
    live in a dockable RIGHT panel; SPECTRUM + WAVEFORM own the centre."""
    import math as _m
    W, H = 1280, 900
    img = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(img)

    # --- command strip (top): Options toggle + dock buttons ---
    button(d, (10, 10, 122, 44), "\u2630 Options", FONTB(11))
    text(d, (134, 27), "Dock:", FONT(11), fill=TEXT_DIM, anchor="lm")
    bx = 172
    for label, hot in [("\u25C0", False), ("\u25B6", True), ("\u25B2", False), ("\u25BC", False)]:
        button(d, (bx, 10, bx + 38, 44), label, FONTB(12), highlight=hot)
        bx += 41

    # --- bottom: MEASUREMENTS / EDIT DIFF ---
    mh = 132
    mrect = (10, H - 10 - mh, W - 10, H - 10)
    groupbox(d, mrect, "MEASUREMENTS / EDIT DIFF")
    cols = [mrect[0] + 14, 340, 560, 800, 1020]
    heads = ["metric", "original", "edited", "delta", "note"]
    for cx, htxt in zip(cols, heads):
        text(d, (cx, mrect[1] + 26), htxt, FONTB(10), fill=TEXT_DIM)
    rows = [
        ("bins touched", "0", "42", "+42", "mask low-pass 1500 Hz"),
        ("Vpp", "2.00 V", "1.61 V", "-0.39 V", "edit passband ripple"),
        ("THD", "3.1 %", "2.2 %", "-0.9 %", "fundamental kept, harmonics cut"),
        ("IFFT round-trip", "-", "0.4 mV rms", "-", "window-compensated residual"),
    ]
    yy = mrect[1] + 46
    for r in rows:
        for cx, cell in zip(cols, r):
            text(d, (cx, yy), cell, FONT(10), fill=TEXT if cell != "-" else TEXT_DIM)
        yy += 19

    # --- R70: dockable options panel, RIGHT, 340 wide ---
    panel_w = 340
    ox0, ox1 = W - 10 - panel_w, W - 10
    oy0, oy1 = 54, mrect[1] - 10
    rr(d, (ox0, oy0, ox1, oy1), 3, fill=SURFACE, outline=BORDER)

    # deck 1: SOURCE / ANALYSIS (R71: VERTICAL rows \u2014 the panel is ~340 px)
    g1 = (ox0 + 8, oy0 + 8, ox1 - 8, oy0 + 8 + 196)
    groupbox(d, g1, "SOURCE / ANALYSIS")
    rr(d, (g1[0] + 1, g1[1] + 1, g1[2] - 1, g1[3] - 1), 5, fill=SURFACE)
    button(d, (g1[0] + 10, g1[1] + 24, g1[0] + 110, g1[1] + 50), "Demo signal", FONT(10))
    button(d, (g1[0] + 118, g1[1] + 24, g1[0] + 218, g1[1] + 50), "Open .enfcap\u2026", FONT(10))
    for k, (lab, val) in enumerate([("Window:", "Hann"), ("Block N:", "16384")]):
        ry = g1[1] + 58 + k * 32
        text(d, (g1[0] + 10, ry + 8), lab, FONT(10), fill=TEXT_DIM)
        rr(d, (g1[0] + 88, ry, g1[2] - 10, ry + 24), 2, fill=SURFACE_ALT, outline=BORDER)
        text(d, (g1[0] + 96, ry + 5), val, FONT(10))
    button(d, (g1[0] + 10, g1[1] + 124, g1[0] + 92, g1[1] + 150), "Analyze", FONTB(10), highlight=True)
    button(d, (g1[0] + 100, g1[1] + 124, g1[0] + 178, g1[1] + 150), "Export\u2026", FONT(10))
    rr(d, (g1[0] + 10, g1[1] + 158, g1[0] + 160, g1[1] + 178), 2, fill=SURFACE, outline=BORDER)
    text(d, (g1[0] + 18, g1[1] + 162), "\u2713 native FFTA engine", FONT(9), fill=TEXT)
    text(d, (g1[0] + 10, g1[1] + 182), "honest metrology \u2014 measured on real samples", FONT(9), fill=TEXT_DIM)

    # deck 2: SPECTRUM EDITOR (R71: VERTICAL rows)
    g2 = (ox0 + 8, g1[3] + 10, ox1 - 8, oy1 - 10)
    groupbox(d, g2, "SPECTRUM EDITOR \u2014 FFTA-aligned masks \u00b7 bin editing \u00b7 IFFT")
    rr(d, (g2[0] + 1, g2[1] + 1, g2[2] - 1, g2[3] - 1), 5, fill=SURFACE)
    rows = [("Mask:", "low-pass", "combo"), ("cutoff (Hz):", "1500", "box"),
            ("transition:", "0", "box"), ("shape:", "Hann", "combo"),
            ("Bin f (Hz):", "2000", "box"), ("amplitude:", "-12.0", "box"),
            ("phase (\u00b0):", "0", "box")]
    ry = g2[1] + 22
    for lab, val, kind in rows:
        text(d, (g2[0] + 10, ry + 8), lab, FONT(10), fill=TEXT_DIM)
        rr(d, (g2[0] + 88, ry, g2[2] - 10, ry + 24), 2, fill=SURFACE_ALT, outline=BORDER)
        text(d, (g2[0] + 96, ry + 5), val, FONT(10))
        if kind == "combo":
            text(d, (g2[2] - 20, ry + 5), "\u25BE", FONT(9), fill=TEXT_DIM)
        ry += 32
    button(d, (g2[0] + 10, ry + 2, g2[0] + 102, ry + 28), "Apply mask", FONTB(10))
    button(d, (g2[0] + 10, ry + 36, g2[0] + 88, ry + 62), "Set bin", FONT(10))
    button(d, (g2[0] + 96, ry + 36, g2[0] + 174, ry + 62), "Zero bin", FONT(10))
    button(d, (g2[0] + 10, ry + 70, g2[0] + 72, ry + 96), "Undo", FONT(10))
    button(d, (g2[0] + 80, ry + 70, g2[0] + 142, ry + 96), "Redo", FONT(10))
    button(d, (g2[0] + 150, ry + 70, g2[0] + 212, ry + 96), "Reset", FONT(10))
    text(d, (g2[0] + 10, ry + 104), "edited: low-pass 1500 Hz \u00b7 42 bins", FONT(9), fill=TEXT_DIM)

    # splitter between centre and panel
    d.rectangle((ox0 - 8, oy0, ox0 - 4, oy1), fill=(58, 58, 66))

    # --- centre: the two charts own the window now ---
    cx0, cx1 = 10, ox0 - 10
    split_y = oy0 + int((oy1 - oy0) * 0.58)
    sc = (cx0, oy0, cx1, split_y - 4)
    rr(d, sc, 3, fill=CHART_BG, outline=BORDER)
    for gx in range(sc[0] + 40, sc[2], 60):
        d.line((gx, sc[1] + 8, gx, sc[3] - 8), fill=GRID)
    for gy in range(sc[1] + 20, sc[3], 44):
        d.line((sc[0] + 8, gy, sc[2] - 8, gy), fill=GRID)
    for k, db in enumerate([0, -20, -40, -60, -80]):
        text(d, (sc[0] + 10, sc[1] + 18 + k * 44), str(db), FONT(9), fill=TEXT_DIM)
    pts_o, pts_e = [], []
    for i in range(sc[0] + 30, sc[2] - 20, 4):
        t = (i - sc[0]) / (sc[2] - sc[0])
        pts_o.append((i, sc[3] - 30 - 90 * (_m.exp(-((t - 0.18) ** 2) / 0.004) + 0.55 * _m.exp(-((t - 0.54) ** 2) / 0.01) + 0.3 * _m.exp(-((t - 0.9) ** 2) / 0.02))))
        pts_e.append((i, sc[3] - 30 - 90 * (_m.exp(-((t - 0.18) ** 2) / 0.004) + 0.12 * _m.exp(-((t - 0.54) ** 2) / 0.01))))
    d.line(pts_o, fill=(0, 200, 216), width=1)
    d.line(pts_e, fill=ACCENT, width=2)
    text(d, (sc[0] + 12, sc[1] + 4), "SPECTRUM dB \u2014 orange: current (edited) \u00b7 cyan: original", FONTB(10), fill=TEXT)
    button(d, (sc[2] - 128, sc[1] + 10, sc[2] - 12, sc[1] + 36), "\u2315 fit  \u00b1 zoom", FONT(9))

    d.rectangle((cx0, split_y, cx1, split_y + 6), fill=(58, 58, 66))

    wc = (cx0, split_y + 10, cx1, oy1)
    rr(d, wc, 3, fill=CHART_BG, outline=BORDER)
    for gx in range(wc[0] + 40, wc[2], 60):
        d.line((gx, wc[1] + 8, gx, wc[3] - 8), fill=GRID)
    for gy in range(wc[1] + 16, wc[3], 36):
        d.line((wc[0] + 8, gy, wc[2] - 8, gy), fill=GRID)
    mid = (wc[1] + wc[3]) // 2
    pts_w = [(i, mid - 52 * _m.sin((i - wc[0]) * 0.05) * (1 if (i - wc[0]) % 400 < 300 else 0.25)) for i in range(wc[0] + 20, wc[2] - 20, 3)]
    d.line(pts_w, fill=(0, 200, 216), width=1)
    pts_w2 = [(i, mid + 40 - 34 * _m.sin((i - wc[0]) * 0.05)) for i in range(wc[0] + 20, wc[2] - 20, 3)]
    d.line(pts_w2, fill=ACCENT, width=1)
    text(d, (wc[0] + 12, wc[1] + 4), "WAVEFORM \u2014 cyan: analyzed \u00b7 orange: edited reconstruction (IFFT round-trip)", FONTB(10), fill=TEXT)

    img.save(os.path.join(OUT, "R71_fft.png"))
    print("wrote R71_fft.png")




def render_spectrogram():
    """R71: the STFT Spectrogram on the dock pattern - the source deck lives
    in a dockable RIGHT panel with VERTICAL rows; the heatmap owns the centre."""
    import math as _m
    W, H = 1200, 760
    img = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(img)

    # command strip
    button(d, (10, 10, 122, 44), "\u2630 Options", FONTB(11))
    text(d, (134, 27), "Dock:", FONT(11), fill=TEXT_DIM, anchor="lm")
    bx = 172
    for label, hot in [("\u25C0", False), ("\u25B6", True), ("\u25B2", False), ("\u25BC", False)]:
        button(d, (bx, 10, bx + 38, 44), label, FONTB(12), highlight=hot)
        bx += 41

    # bottom readout
    rh = 84
    rrect = (10, H - 10 - rh, W - 10, H - 10)
    groupbox(d, rrect, "SPECTROGRAM")
    text(d, (rrect[0] + 12, rrect[1] + 24),
         "chirp 200 Hz \u2192 15 kHz / 1 s @ 48 kS/s  |  N 1024  |  hop N/4  |  Hann  |  floor -110 dB",
         FONT(11), fill=TEXT)
    text(d, (rrect[0] + 12, rrect[1] + 46),
         "markers: t = 0.42 s \u00b7 f = 6.30 kHz \u00b7 level = -18.2 dB",
         FONT(11), fill=TEXT_DIM)

    # dockable options panel (RIGHT, 320)
    panel_w = 320
    ox0, ox1 = W - 10 - panel_w, W - 10
    oy0, oy1 = 54, rrect[1] - 10
    rr(d, (ox0, oy0, ox1, oy1), 3, fill=SURFACE, outline=BORDER)
    g = (ox0 + 8, oy0 + 8, ox1 - 8, oy1 - 10)
    groupbox(d, g, "SOURCE / ANALYSIS")
    rr(d, (g[0] + 1, g[1] + 1, g[2] - 1, g[3] - 1), 5, fill=SURFACE)
    button(d, (g[0] + 10, g[1] + 24, g[0] + 104, g[1] + 48), "Demo chirp", FONT(10))
    button(d, (g[0] + 112, g[1] + 24, g[0] + 206, g[1] + 48), "Open .enfcap\u2026", FONT(10))
    rows = [("Window:", "Hann", "combo"), ("N:", "1024", "combo"),
            ("Hop:", "N/4", "combo"), ("floor (dB):", "-110", "box")]
    ry = g[1] + 56
    for lab, val, kind in rows:
        text(d, (g[0] + 10, ry + 8), lab, FONT(10), fill=TEXT_DIM)
        rr(d, (g[0] + 88, ry, g[2] - 10, ry + 24), 2, fill=SURFACE_ALT, outline=BORDER)
        text(d, (g[0] + 96, ry + 5), val, FONT(10))
        if kind == "combo":
            text(d, (g[2] - 20, ry + 5), "\u25BE", FONT(9), fill=TEXT_DIM)
        ry += 32
    button(d, (g[0] + 10, ry + 2, g[0] + 92, ry + 28), "Analyze", FONTB(10), highlight=True)
    button(d, (g[0] + 100, ry + 2, g[0] + 176, ry + 28), "Export\u2026", FONT(10))
    button(d, (g[0] + 10, ry + 36, g[0] + 128, ry + 62), "Run live demo", FONT(10))
    rr(d, (g[0] + 10, ry + 70, g[0] + 96, ry + 90), 2, fill=SURFACE, outline=BORDER)
    text(d, (g[0] + 18, ry + 74), "\u2713 markers", FONT(9), fill=TEXT)
    text(d, (g[0] + 10, ry + 100), "every cell is a measured amplitude in dB", FONT(9), fill=TEXT_DIM)

    # splitter
    d.rectangle((ox0 - 8, oy0, ox0 - 4, oy1), fill=BORDER)

    # centre: the heatmap (chirp ridge)
    hx0, hx1 = 10, ox0 - 10
    rr(d, (hx0, oy0, hx1, oy1), 3, fill=CHART_BG, outline=BORDER)
    for gy in range(oy0 + 24, oy1 - 10, 36):
        d.line((hx0 + 8, gy, hx1 - 8, gy), fill=GRID)
    for gx in range(hx0 + 40, hx1, 60):
        d.line((gx, oy0 + 8, gx, oy1 - 8), fill=GRID)
    for k, f in enumerate([0, 2, 4, 6, 8, 10, 12, 14]):
        text(d, (hx0 + 8, oy0 + 10 + k * 36), str(f) + "k", FONT(9), fill=TEXT_DIM)
    for px in range(hx0 + 12, hx1 - 12):
        t = (px - hx0) / (hx1 - hx0)
        f = 200 * (15000 / 200) ** t
        fy = oy0 + 10 + (oy1 - oy0 - 20) * (1 - (f - 200) / 14800)
        for wgt, alpha in [(7, 90), (5, 150), (3, 210)]:
            d.ellipse((px - wgt, fy - wgt, px + wgt, fy + wgt),
                      fill=(255, int(122 + 60 * t), 0))
        d.point((px, fy), fill=(255, 240, 180))
    text(d, (hx0 + 12, oy0 + 4), "STFT HEATMAP \u2014 time \u00d7 frequency (dB)", FONTB(10), fill=TEXT)

    img.save(os.path.join(OUT, "R71_spectrogram.png"))
    print("wrote R71_spectrogram.png")


def render_signallab():
    """R71: SignalLab on the dock pattern - the editor column (12 decks) is a
    dockable LEFT panel; the preview chart owns the centre."""
    W, H = 1280, 900
    img = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(img)

    # command strip
    button(d, (10, 10, 120, 44), "\u2630 Editor", FONTB(11))
    text(d, (132, 27), "Dock:", FONT(11), fill=TEXT_DIM, anchor="lm")
    bx = 170
    for label, hot in [("\u25C0", True), ("\u25B6", False), ("\u25B2", False), ("\u25BC", False)]:
        button(d, (bx, 10, bx + 38, 44), label, FONTB(12), highlight=hot)
        bx += 41

    # dockable editor panel (LEFT, 400)
    ew = 400
    ex0, ex1 = 10, 10 + ew
    ey0, ey1 = 54, H - 10
    rr(d, (ex0, ey0, ex1, ey1), 3, fill=SURFACE, outline=BORDER)
    g = (ex0 + 8, ey0 + 8, ex1 - 8, ey0 + 8 + 150)
    groupbox(d, g, "SIGNAL DEFINITION")
    rr(d, (g[0] + 1, g[1] + 1, g[2] - 1, g[3] - 1), 5, fill=SURFACE)
    text(d, (g[0] + 10, g[1] + 24 + 8), "Kind:", FONT(10), fill=TEXT_DIM)
    rr(d, (g[0] + 88, g[1] + 24, g[2] - 10, g[1] + 48), 2, fill=SURFACE_ALT, outline=BORDER)
    text(d, (g[0] + 96, g[1] + 29), "sine + tones", FONT(10))
    for k, (lab, val) in enumerate([("fs (S/s):", "48000"), ("amplitude:", "1.0"), ("DC / noise:", "0 / 0.001")]):
        ry = g[1] + 56 + k * 30
        text(d, (g[0] + 10, ry + 8), lab, FONT(10), fill=TEXT_DIM)
        rr(d, (g[0] + 88, ry, g[2] - 10, ry + 24), 2, fill=SURFACE_ALT, outline=BORDER)
        text(d, (g[0] + 96, ry + 5), val, FONT(10))
    g2 = (ex0 + 8, g[3] + 10, ex1 - 8, ey1 - 10)
    groupbox(d, g2, "TONES")
    rr(d, (g2[0] + 1, g2[1] + 1, g2[2] - 1, g2[3] - 1), 5, fill=SURFACE)
    for k, (f, a) in enumerate([("1000", "1.000"), ("2000", "0.020"), ("3000", "0.050")]):
        ry = g2[1] + 22 + k * 34
        text(d, (g2[0] + 10, ry + 6), "f (Hz)", FONT(9), fill=TEXT_DIM)
        rr(d, (g2[0] + 52, ry, g2[0] + 120, ry + 24), 2, fill=SURFACE_ALT, outline=BORDER)
        text(d, (g2[0] + 60, ry + 5), f, FONT(10))
        text(d, (g2[0] + 128, ry + 6), "amp", FONT(9), fill=TEXT_DIM)
        rr(d, (g2[0] + 160, ry, g2[0] + 228, ry + 24), 2, fill=SURFACE_ALT, outline=BORDER)
        text(d, (g2[0] + 168, ry + 5), a, FONT(10))
    text(d, (ex0 + 14, g2[1] + 140), "RECORD \u00b7 OUTPUT ROUTING \u00b7 CAPTURE FILE \u00b7 ANNOTATIONS",
         FONT(9), fill=TEXT_DIM)
    text(d, (ex0 + 14, g2[1] + 158), "(decks below, scrollable)", FONT(9), fill=TEXT_DIM)

    # splitter
    d.rectangle((ex1 + 2, ey0, ex1 + 6, ey1), fill=BORDER)

    # centre: preview chart + status
    cx0, cx1 = ex1 + 10, W - 10
    pb = (cx0, ey0, cx1, ey1 - 40)
    rr(d, pb, 3, fill=CHART_BG, outline=BORDER)
    for gx in range(pb[0] + 40, pb[2], 60):
        d.line((gx, pb[1] + 8, gx, pb[3] - 8), fill=GRID)
    for gy in range(pb[1] + 16, pb[3], 36):
        d.line((pb[0] + 8, gy, pb[2] - 8, gy), fill=GRID)
    mid = (pb[1] + pb[3]) // 2
    import math as _m
    pts = [(x, mid - 60 * _m.sin((x - pb[0]) * 0.05) - 30 * _m.sin((x - pb[0]) * 0.11)) for x in range(pb[0] + 20, pb[2] - 20, 3)]
    d.line(pts, fill=(0, 200, 216), width=1)
    text(d, (pb[0] + 12, pb[1] + 4), "PREVIEW \u2014 the defined signal, measured", FONTB(10), fill=TEXT)
    button(d, (pb[2] - 128, pb[1] + 10, pb[2] - 12, pb[1] + 36), "\u2315 fit  \u00b1 zoom", FONT(9))
    button(d, (cx0, ey1 - 34, cx0 + 92, ey1 - 10), "Preview", FONT(10))
    button(d, (cx0 + 100, ey1 - 34, cx0 + 168, ey1 - 10), "Play", FONT(10))
    button(d, (cx0 + 176, ey1 - 34, cx0 + 240, ey1 - 10), "Clear", FONT(10))
    text(d, (cx0 + 252, ey1 - 28), "1 kHz + 2 kHz + 3 kHz @ 48 kS/s", FONT(10), fill=TEXT_DIM)

    img.save(os.path.join(OUT, "R71_signallab.png"))
    print("wrote R71_signallab.png")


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

    # R69 command strip: lanes toggle + dock buttons
    sy0 = 86
    button(d, (10, sy0, 116, sy0 + 34), "\u2630 Lanes", FONTB(11))
    text(d, (128, sy0 + 17), "Dock:", FONT(11), fill=TEXT_DIM, anchor="lm")
    bx = 166
    for label, hot in [("\u25C0", True), ("\u25B6", False), ("\u25B2", False), ("\u25BC", False)]:
        button(d, (bx, sy0, bx + 38, sy0 + 34), label, FONTB(12), highlight=hot)
        bx += 41

    # lane editors: dockable panel (bordered, default LEFT) in the 5x5 grid
    left_y0 = sy0 + 42
    left = (10, left_y0, 332, H - 10)
    rr(d, left, 3, fill=(35, 35, 41), outline=BORDER)
    text(d, (left[0] + 10, left[1] + 6), "D0..D9", FONTB(10), fill=TEXT_DIM)
    yy = left[1] + 24
    for lane in range(10):
        rr(d, (left[0] + 6, yy, left[2] - 6, yy + 40), 4, fill=SURFACE, outline=BORDER)
        d.rectangle((left[0] + 8, yy + 8, left[0] + 18, yy + 18), fill=LANE_COLORS[lane])
        text(d, (left[0] + 26, yy + 6), "D%d" % lane, FONTB(11))
        text(d, (left[0] + 26, yy + 22), "enabled", FONT(9), fill=TEXT_DIM)
        text(d, (left[2] - 54, yy + 12), "0/1", FONT(10), fill=TEXT_DIM)
        yy += 46

    # chart (centre cell of the 5x5 dock grid)
    cx0, cy0, cx1 = 344, left_y0, W - 10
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

    img.save(os.path.join(OUT, "R70_digital.png"))
    print("wrote R70_digital.png")


if __name__ == "__main__":
    render_scope()
    render_scope_chtab()
    render_digital()
    render_fft()
    render_spectrogram()
    render_signallab()
