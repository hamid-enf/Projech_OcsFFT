#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
generate_r701_frontend_schematics.py — R701: PIN-LEVEL front-end sheets.

His order (verbatim intent): «بلوک دیاگرام نمی‌خوام، شماتیک دقیق می‌خوام،
پین‌اوت‌ها رو می‌خوام، قطعات و پین‌اوت‌ها و سیم‌کشی‌ها، همه چیزم واضحه و
فوق‌العاده گرافیکی با کیفیت بالا.»

Sheet template (every sheet, no exceptions):
    +--------------------------------------------------------------+
    | title block                                                  |
    |  CIRCUIT COLUMN  x = 62..1040   |  KNOWLEDGE COLUMN 1070..1620 |
    |  lane 1 (y = 190)               |  the arithmetic              |
    |  lane 2 (y = 430)               |  protection / power tree     |
    |  lane 3 (y = 680)               |  BOM + part pinout           |
    |  net list (y = 850)             |                              |
    +--------------------------------------------------------------+
Parts are drawn with a left-to-right chain engine; any connection that is
not between neighbours is made by a named net tag, not by a long wire —
that is what keeps a 16-pin part readable.

Pure Python.  Output: docs/schematics/R191/*.svg
Run: python3 tools/generate_r701_frontend_schematics.py
"""

from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "docs" / "schematics" / "R191"

INK = "#101820"
DIM = "#5b6b7c"
GRID = "#e9eef3"
PAPER = "#ffffff"
PANEL = "#f6f9fb"
SIG = "#0e7a4d"
POS = "#c0392b"
NEG = "#1f5fa8"
GNDC = "#46525e"
DIG = "#6f3a9e"
WARN = "#a8790a"
PROT = "#a8410f"

FS = "font-family='DejaVu Sans, Segoe UI, Helvetica, Arial, sans-serif'"
FM = "font-family='DejaVu Sans Mono, Consolas, monospace'"

LP = (62, 1040)
RP = (1070, 1620)


def esc(s):
    return str(s).replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")


class Sheet:
    W, H = 1680, 1050

    def __init__(self, number, title, subtitle, of=5):
        self.number, self.title, self.subtitle, self.of = number, title, subtitle, of
        self.p = []

    def add(self, s):
        self.p.append(s)

    def line(self, pts, colour=SIG, w=2.0, dash=None):
        d = "M " + " L ".join("%.1f %.1f" % (x, y) for x, y in pts)
        st = ("fill='none' stroke='%s' stroke-width='%.1f' stroke-linecap='round' "
              "stroke-linejoin='round'" % (colour, w))
        if dash:
            st += " stroke-dasharray='%s'" % dash
        self.add("<path d='%s' %s/>" % (d, st))

    def dot(self, x, y, r=3.4, colour=INK):
        self.add("<circle cx='%.1f' cy='%.1f' r='%.1f' fill='%s'/>" % (x, y, r, colour))

    def txt(self, x, y, s, size=12, colour=INK, anchor="start", weight="normal",
            mono=False, italic=False):
        self.add("<text x='%.1f' y='%.1f' font-size='%.1f' fill='%s' text-anchor='%s' "
                 "font-weight='%s' %s%s>%s</text>"
                 % (x, y, size, colour, anchor, weight, FM if mono else FS,
                    " font-style='italic'" if italic else "", esc(s)))

    def tag(self, x, y, name, colour=SIG, anchor="middle", size=10.2):
        if not name:
            return
        w = max(26, 6.3 * len(name) + 13)
        x0 = x - w / 2 if anchor == "middle" else (x if anchor == "start" else x - w)
        self.add("<rect x='%.1f' y='%.1f' width='%.1f' height='15.5' rx='3' fill='%s' "
                 "opacity='0.13'/>" % (x0, y - 11.2, w, colour))
        self.add("<text x='%.1f' y='%.1f' font-size='%.1f' fill='%s' text-anchor='middle' "
                 "font-weight='bold' %s>%s</text>" % (x0 + w / 2, y, size, colour, FS, esc(name)))

    def gnd(self, x, y, colour=GNDC, note=None, side=1):
        self.line([(x, y), (x, y + 9)], colour, 2)
        for i, w in enumerate((13, 8, 3)):
            self.add("<path d='M %.1f %.1f L %.1f %.1f' stroke='%s' stroke-width='2.1'/>"
                     % (x - w, y + 9 + i * 4, x + w, y + 9 + i * 4, colour))
        if note:
            self.txt(x + 17 * side, y + 24, note, size=9.3, colour=DIM)

    def panel(self, x, y, w, title, lines, colour=SIG, fill="#f4f9f6", size=10.5):
        h = 38 + len(lines) * (size + 4.2)
        self.add("<rect x='%.1f' y='%.1f' width='%.1f' height='%.1f' rx='7' fill='%s' "
                 "stroke='%s' stroke-width='1.2'/>" % (x, y, w, h, fill, colour))
        self.add("<rect x='%.1f' y='%.1f' width='%.1f' height='3.5' rx='1.5' fill='%s' "
                 "opacity='0.55'/>" % (x + 1, y + 1, w - 2, colour))
        self.txt(x + 12, y + 20, title, size=11.3, colour=colour, weight="bold")
        for i, ln in enumerate(lines):
            self.txt(x + 12, y + 37 + i * (size + 4.2), ln, size=size, colour=INK, mono=True)
        return y + h

    def table(self, x, y, w, ratios, cols, rows, row_h=16.5, size=10.0,
              fill="#e8eef4", title=None):
        if title:
            self.txt(x, y - 9, title, size=11.2, colour=INK, weight="bold")
        tot = float(sum(ratios))
        cw = [r / tot * w for r in ratios]
        h = row_h * (len(rows) + 1)
        self.add("<rect x='%.1f' y='%.1f' width='%.1f' height='%.1f' fill='%s' "
                 "stroke='#c6d2de'/>" % (x, y, w, h, fill))
        cx = x
        for i, c in enumerate(cols):
            self.txt(cx + 6, y + 12, c, size=size - 0.5, colour=INK, weight="bold")
            cx += cw[i]
            if i < len(cols) - 1:
                self.add("<path d='M %.1f %.1f L %.1f %.1f' stroke='#c6d2de'/>"
                         % (cx, y, cx, y + h))
        for r, row in enumerate(rows):
            yy = y + row_h * (r + 1)
            self.add("<path d='M %.1f %.1f L %.1f %.1f' stroke='#c6d2de'/>"
                     % (x, yy, x + w, yy))
            cx = x
            for i, cell in enumerate(row):
                self.txt(cx + 6, yy + 12, cell, size=size, colour=INK, mono=True)
                cx += cw[i]
        return y + h

    def render(self):
        o = ["<?xml version='1.0' encoding='UTF-8'?>",
             "<svg xmlns='http://www.w3.org/2000/svg' width='%d' height='%d' "
             "viewBox='0 0 %d %d'>" % (self.W, self.H, self.W, self.H),
             "<rect width='100%%' height='100%%' fill='%s'/>" % PAPER]
        for gx in range(0, self.W, 40):
            o.append("<path d='M %d 0 L %d %d' stroke='%s' stroke-width='0.5'/>"
                     % (gx, gx, self.H, GRID))
        for gy in range(0, self.H, 40):
            o.append("<path d='M 0 %d L %d %d' stroke='%s' stroke-width='0.5'/>"
                     % (gy, self.W, gy, GRID))
        o.append("<path d='M 1055 108 L 1055 1012' stroke='#d5dee7' stroke-width='1.2' "
                 "stroke-dasharray='6 5'/>")
        o.append("<rect x='26' y='22' width='%d' height='66' rx='8' fill='%s' "
                 "stroke='#c6d2de' stroke-width='1.5'/>" % (self.W - 52, PANEL))
        o.append("<rect x='26' y='22' width='7' height='66' fill='%s' opacity='0.85'/>" % DIG)
        o.append("<text x='50' y='52' font-size='20' fill='%s' font-weight='bold' %s>"
                 "R701 · %s</text>" % (INK, FS, esc(self.title)))
        o.append("<text x='50' y='74' font-size='12' fill='%s' %s>%s</text>"
                 % (DIM, FS, esc(self.subtitle)))
        o.append("<text x='%d' y='52' font-size='14' fill='%s' text-anchor='end' "
                 "font-weight='bold' %s>ENF OcsFFT — analog front-end</text>"
                 % (self.W - 48, DIG, FS))
        o.append("<text x='%d' y='74' font-size='11' fill='%s' text-anchor='end' %s>"
                 "sheet %d of %d · STM32H743IIT6 · rev R701 · 2026-11-20</text>"
                 % (self.W - 48, DIM, FS, self.number, self.of))
        o.extend(self.p)
        o.append("<text x='48' y='%d' font-size='12' fill='#b91c1c' font-weight='bold' %s>"
                 "ENGINEERING REVIEW — NOT A WIRE-READY/FABRICATION RELEASE; verify supply headroom, polarity and protection</text>"
                 % (self.H - 14, FS))
        o.append("<text x='%d' y='%d' font-size='10' fill='%s' text-anchor='end' %s>"
                 "review copy — check each pin against the datasheet and the board "
                 "silkscreen before power-on</text>" % (self.W - 32, self.H - 14, DIM, FS))
        o.append("</svg>")
        return "\n".join(o)

    def save(self, name):
        p = OUT / name
        OUT.mkdir(parents=True, exist_ok=True)
        p.write_text(self.render(), encoding="utf-8")
        return p


class Chain:
    """Left-to-right placer on one baseline."""

    def __init__(self, sheet, y, x0):
        self.s, self.y, self.x = sheet, y, x0

    def wire(self, dx):
        self.s.line([(self.x, self.y), (self.x + dx, self.y)])
        self.x += dx

    def tag(self, name, colour=SIG, above=True):
        self.s.tag(self.x, self.y + (-25 if above else 30), name, colour)

    def into(self, x, y, colour=SIG):
        """Route from the chain end into a pin tip at (x, y), orthogonally."""
        if abs(y - self.y) < 0.6:
            self.s.line([(self.x, self.y), (x, y)], colour)
        else:
            self.s.line([(self.x, self.y), (x - 28, self.y), (x - 28, y), (x, y)], colour)
        self.x = x

    def res(self, ref, val, w=110, colour=SIG, labels=True):
        x0, x1 = self.x, self.x + w
        cx, half = (x0 + x1) / 2, w / 2 - 12
        n, st = 6, 2 * (w / 2 - 12) / 6
        pts = [(x0, self.y)]
        for i in range(n):
            pts.append((cx - half + st * (i + 0.5), self.y + (-8.5 if i % 2 == 0 else 8.5)))
        pts.append((x1, self.y))
        self.s.line(pts, colour, 2.1)
        if labels:
            self.s.txt(cx, self.y - 17, ref, size=10.4, colour=colour, anchor="middle",
                       weight="bold")
            self.s.txt(cx, self.y + 23, val, size=10, colour=DIM, anchor="middle")
        self.x = x1

    def res_v_down(self, ref, val, h=64, colour=SIG, side=1):
        x, y0 = self.x, self.y
        y1 = y0 + h
        cy, half = (y0 + y1) / 2, h / 2 - 10
        n, st = 6, 2 * (h / 2 - 10) / 6
        pts = [(x, y0)]
        for i in range(n):
            pts.append((x + (7.5 if i % 2 == 0 else -7.5), cy - half + st * (i + 0.5)))
        pts.append((x, y1))
        self.s.line(pts, colour, 2.1)
        tx = x + 16 * side
        anc = "start" if side > 0 else "end"
        self.s.txt(tx, y0 + 30, ref, size=10.4, colour=colour, weight="bold", anchor=anc)
        self.s.txt(tx, y0 + 45, val, size=10, colour=DIM, anchor=anc)
        return y1

    def diode_series(self, ref, w=86, colour=PROT):
        x0, x1 = self.x, self.x + w
        m = (x0 + x1) / 2
        self.s.line([(x0, self.y), (m - 11, self.y)], colour, 2)
        self.s.line([(m + 11, self.y), (x1, self.y)], colour, 2)
        self.s.add("<path d='M %.1f %.1f L %.1f %.1f L %.1f %.1f Z' fill='%s' opacity='0.17' "
                   "stroke='%s' stroke-width='2'/>" % (m - 10, self.y - 9, m - 10, self.y + 9,
                                                       m + 8, self.y, colour, colour))
        self.s.line([(m + 9, self.y - 10), (m + 9, self.y + 10)], colour, 2.6)
        self.s.line([(m + 9, self.y - 10), (m + 14, self.y - 3)], colour, 2.6)
        self.s.line([(m + 9, self.y + 10), (m + 14, self.y + 3)], colour, 2.6)
        self.s.txt(m, self.y - 17, ref, size=10.4, colour=colour, anchor="middle",
                   weight="bold")
        self.x = x1

    def opamp(self, ref, part, w=200, h=66, colour=SIG, fb=None, rails=None):
        """Inverting pin fed by the feedback loop; chain enters the + pin."""
        x0, ay = self.x, self.y
        y_inv, y_non = ay - 16, ay + 16
        ax = x0 + 30
        out_x = ax + (w - 60)
        # inputs
        self.s.line([(x0, ay), (x0 + 14, ay)])
        self.s.line([(x0 + 14, ay), (x0 + 14, y_non), (ax, y_non)], colour)
        self.s.line([(x0 + 8, ay), (x0 + 8, y_inv), (ax, y_inv)], colour)
        self.s.dot(x0 + 8, ay)
        # body
        self.s.add("<path d='M %.1f %.1f L %.1f %.1f L %.1f %.1f Z' fill='%s' opacity='0.08' "
                   "stroke='%s' stroke-width='2.2' stroke-linejoin='round'/>"
                   % (ax, ay - h / 2, ax, ay + h / 2, out_x, ay, colour, colour))
        self.s.txt(ax + 11, y_inv + 4.5, "−", size=14, colour=colour, weight="bold")
        self.s.txt(ax + 11, y_non + 5, "+", size=12, colour=colour, weight="bold")
        self.s.line([(out_x, ay), (out_x + 8, ay)], colour)
        self.s.txt(out_x + 14, ay - 9, ref, size=11.3, colour=INK, weight="bold")
        self.s.txt(out_x + 14, ay + 21, part, size=9.4, colour=DIM, mono=True)
        self.s.txt(out_x + 14, ay + 35, "DIP-8", size=9.0, colour=DIM, mono=True)
        if rails:
            rx = ax + 12
            self.s.line([(rx, ay - h / 2), (rx, ay - h / 2 - 22)], POS)
            self.s.tag(rx, ay - h / 2 - 32, rails[0], POS, size=9.6)
            self.s.line([(rx, ay + h / 2), (rx, ay + h / 2 + 22)], NEG)
            self.s.tag(rx, ay + h / 2 + 42, rails[1], NEG, size=9.6)
        if fb and fb[0]:
            fr, fv = fb
            top = ay - 84
            self.s.line([(x0 + 8, ay), (x0 + 8, top)], colour)
            self.s.line([(x0 + 8, top), (out_x, top)], colour)
            self.s.line([(out_x, top), (out_x, ay)], colour)
            self.s.dot(x0 + 8, top)
            cx, half = (x0 + 8 + out_x) / 2, 44
            n, st = 6, 88 / 6
            pts = [(cx - half, top)]
            for i in range(n):
                pts.append((cx - half + st * (i + 0.5), top + (-8 if i % 2 == 0 else 8)))
            pts.append((cx + half, top))
            self.s.line(pts, colour, 2.1)
            self.s.txt(cx, top - 12, fr, size=10.4, colour=colour, anchor="middle",
                       weight="bold")
            self.s.txt(cx, top + 22, fv, size=10, colour=DIM, anchor="middle")
        self.x = out_x + 8
        return self.x


class PinBox:
    """Drawn DIP body: number outside, name inside, net tag at the pin tip."""

    def __init__(self, sheet, x, y, w, h, ref, part, lines=(), colour=DIG,
                 fill="#fbf9fd"):
        self.s = sheet
        sheet.add("<rect x='%.1f' y='%.1f' width='%.1f' height='%.1f' rx='6' fill='%s' "
                  "stroke='%s' stroke-width='2'/>" % (x, y, w, h, fill, colour))
        sheet.add("<path d='M %.1f %.1f a 8 8 0 1 1 0.1 0' fill='%s' opacity='0.22'/>"
                  % (x + 18, y + 16, colour))
        sheet.txt(x + w / 2, y + 24, part, size=11.6, colour=colour, anchor="middle",
                  weight="bold")
        sheet.txt(x + w / 2, y + 40, ref, size=9.6, colour=DIM, anchor="middle", mono=True)
        for i, ln in enumerate(lines):
            sheet.txt(x + w / 2, y + 56 + i * 12, ln, size=9.0, colour=DIM,
                      anchor="middle", mono=True)
        self.x, self.y, self.w, self.h, self.colour = x, y, w, h, colour

    def pin(self, side, dy, num, name, length=22, net=None, net_colour=None):
        s, y = self.s, self.y + dy
        if side == "L":
            s.line([(self.x - length, y), (self.x, y)], self.colour)
            s.txt(self.x - 4, y - 4, str(num), size=8.6, colour=DIM, mono=True, anchor="end")
            s.txt(self.x + 7, y + 3.6, name, size=9.2, colour=INK, mono=True)
            if net:
                s.tag(self.x - length - 3, y - 13, net, net_colour or self.colour,
                      anchor="end")
        else:
            s.line([(self.x + self.w, y), (self.x + self.w + length, y)], self.colour)
            s.txt(self.x + self.w + 4, y - 4, str(num), size=8.6, colour=DIM, mono=True)
            s.txt(self.x + self.w - 7, y + 3.6, name, size=9.2, colour=INK, anchor="end")
            if net:
                s.tag(self.x + self.w + length + 3, y - 13, net,
                      net_colour or self.colour, anchor="start")


def lane_label(s, y, text, n=1):
    """Numbered badge in the margin; the caption goes into the side index."""
    s.add("<rect x='32' y='%.1f' width='17' height='46' rx='4' fill='%s' opacity='0.14'/>"
          % (y - 23, DIG))
    s.txt(40.5, y + 6, str(n), size=12.5, colour=DIG, anchor="middle", weight="bold")
# ===========================================================================
# shared drawing helpers
# ===========================================================================
def clamp_up(s, x, y, tag, colour=PROT, h=38, label=None):
    s.line([(x, y), (x, y - h)], colour)
    s.add("<path d='M %.1f %.1f L %.1f %.1f L %.1f %.1f Z' fill='%s' opacity='0.18' "
          "stroke='%s' stroke-width='2'/>" % (x - 9, y - h, x + 9, y - h, x, y - h - 15,
                                              colour, colour))
    s.line([(x - 10, y - h - 17), (x + 10, y - h - 17)], colour, 2.4)
    if label:
        s.txt(x + 14, y - h - 4, label, size=9.0, colour=colour, mono=True)
    s.line([(x, y - h - 17), (x, y - h - 34)], colour)
    s.tag(x, y - h - 46, tag, POS, size=9.4)


def clamp_dn(s, x, y, tag, colour=PROT, h=38, label=None):
    s.line([(x, y), (x, y + h)], colour)
    s.add("<path d='M %.1f %.1f L %.1f %.1f L %.1f %.1f Z' fill='%s' opacity='0.18' "
          "stroke='%s' stroke-width='2'/>" % (x - 9, y + h + 15, x + 9, y + h + 15, x,
                                              y + h, colour, colour))
    s.line([(x - 10, y + h + 17), (x + 10, y + h + 17)], colour, 2.4)
    if label:
        s.txt(x + 14, y + h + 10, label, size=9.0, colour=colour, mono=True)
    s.line([(x, y + h + 17), (x, y + h + 34)], colour)
    s.tag(x, y + h + 48, tag, NEG, size=9.4)


def tvs_dn(s, x, y, ref, colour=PROT, h=30):
    s.line([(x, y), (x, y + h)], colour)
    s.add("<path d='M %.1f %.1f L %.1f %.1f L %.1f %.1f Z' fill='%s' opacity='0.18' "
          "stroke='%s' stroke-width='2'/>" % (x - 10, y + h + 20, x + 10, y + h + 20, x,
                                              y + h, colour, colour))
    s.line([(x - 11, y + h + 22), (x + 11, y + h + 22)], colour, 2.6)
    s.line([(x - 15, y + h), (x - 20, y + h + 11), (x - 15, y + h + 22)], colour, 2)
    s.line([(x, y + h + 22), (x, y + h + 36)], colour)
    s.gnd(x, y + h + 36)
    s.txt(x + 15, y + h + 18, ref, size=9.2, colour=colour, mono=True)


def netlist(s, x, y, w, rows):
    return s.table(x, y, w, [0.17, 0.24, 0.31, 0.28],
                   ["NET", "FROM", "TO", "NOTE"], rows,
                   title="NET LIST — every connection on this sheet", row_h=15.5)


def bnc(s, x, y, label):
    s.add("<circle cx='%.1f' cy='%.1f' r='22' fill='%s' opacity='0.08' stroke='%s' "
          "stroke-width='2.4'/>" % (x, y, SIG, SIG))
    s.add("<circle cx='%.1f' cy='%.1f' r='6' fill='%s'/>" % (x, y, SIG))
    s.txt(x, y + 42, label, size=10, colour=SIG, anchor="middle", weight="bold")


# ===========================================================================
# SHEET 1 — DAC, EXTERNAL (±5 V / 0..10 V)
# ===========================================================================
def sheet1():
    s = Sheet(1, "DAC — EXTERNAL output (standard ±5 V / 0..10 V)",
              "MCP4822 dual 12-bit SPI DAC → OP07 difference → OP07 span → 49.9 Ω → "
              "BAT54S · SMAJ15CA · PTC   |   ±15 V rails")

    # ---------------- lane 1: the DAC and its SPI wires
    y = 210
    lane_label(s, y, "", 1)
    hdr = PinBox(s, 62, y - 70, 200, 140, "J1", "board header (IDC-10)",
                 lines=("5 V · GND · SPI2", "from the H7 pads"), colour=DIG)
    hdr.pin("R", 66, 5, "SPI_CS")
    hdr.pin("R", 96, 6, "SPI_SCK")
    hdr.pin("R", 126, 7, "SPI_MOSI")

    box = PinBox(s, 470, y - 70, 230, 140, "U1", "MCP4822-E/P  (DIP-8)", colour=DIG,
                 lines=("12-bit dual · 2.048 V ref", "SPI mode 0,0 · 20 MHz"))
    box.pin("L", 36, 1, "VDD", net="+5V", net_colour=POS)
    box.pin("L", 66, 2, "CS̄")
    box.pin("L", 96, 3, "SCK")
    box.pin("L", 126, 4, "SDI")
    box.pin("R", 36, 8, "VSS", net="GND", net_colour=GNDC)
    box.pin("R", 66, 5, "LDAC̄", net="GND (tied)", net_colour=GNDC)
    box.pin("R", 96, 7, "VOUTA", net="VDAC_A", net_colour=SIG)
    box.pin("R", 126, 6, "VOUTB", net="VDAC_B", net_colour=SIG)
    for dy in (66, 96, 126):
        s.line([(62 + 200 + 22, y - 70 + dy), (470 - 22, y - 70 + dy)], DIG)

    # ---------------- lane 2: difference stage
    y = 430
    lane_label(s, y, "", 2)
    c = Chain(s, y, 62)
    c.tag("VDAC_A", SIG)
    c.wire(40)
    c.res("R1", "10.0 k")
    node = c.x
    s.dot(node, y)
    # R2 hangs DOWN to the reference tag, so the feedback loop owns the top
    s.line([(node, y), (node, y + 92)], SIG)
    r2 = Chain(s, y + 92, node)
    r2.res("R2", "10.0 k", w=96)
    s.line([(r2.x, y + 92), (r2.x + 20, y + 92)], SIG)
    s.tag(r2.x + 20, y + 118, "REF 1.024 V", POS, anchor="start")
    c.opamp("U2A", "OP07CP", fb=("R3", "10.0 k"), rails=("+15V", "−15V"))
    c.wire(96)
    c.tag("V_A", SIG)
    s.txt(62, y + 152, "V_A = 2·Vdac − 1.024    →    −2.048 V … +2.048 V   (0 V at mid-scale)",
          size=10, colour=DIM, mono=True)

    # ---------------- lane 3: span + protection
    y = 690
    lane_label(s, y, "", 3)
    c = Chain(s, y, 62)
    c.tag("V_A", SIG)
    c.wire(40)
    c.res("R6", "10.0 k")
    c.opamp("U2B", "OP07CP", fb=("R7", "10 k / 24.4 k"), rails=("+15V", "−15V"))
    c.wire(44)
    c.res("R12", "49.9 Ω 1%", w=100)
    node = c.x
    s.dot(node, y)
    clamp_up(s, node, y, "+15V", label="D3a")
    clamp_dn(s, node + 64, y, "−15V", label="D3b")
    s.line([(node, y), (node + 64, y)], PROT)
    s.dot(node, y)
    c.wire(64)
    tvs_dn(s, c.x + 30, y, "D4 SMAJ15CA")
    c.wire(30)
    c.res("F1", "PTC 0.2 A", w=104, colour=PROT)
    c.wire(70)
    c.tag("OUT A → BNC", SIG)
    s.txt(62, y + 106, "±5.00 V with JP1 open  ·  ±10.0 V with JP1 fitted  ·  0 V at "
                       "mid-scale", size=10, colour=DIM, mono=True)

    # ---------------- knowledge column
    y2 = s.panel(RP[0], 116, 550, "THE ARITHMETIC (nothing hidden)", [
        "lane 1 = the DAC and its SPI · lane 2 = stage A · lane 3 = stage B",
        "Vdac  = 2.048 · D / 4096               D = 0 … 4095",
        "stage A:  V_A   = 2·Vdac − 1.024     → −2.048 … +2.048 V",
        "stage B:  V_OUT = V_A · (1 + R7/R6)",
        "            R7 = 10.0 k → ×2.00  → ±4.10 V   (JP1 open)",
        "            R7 = 24.4 k → ×3.44  → ±7.04 V   (JP1 fitted)",
        "1 LSB (5 V face) = 10.0 V / 4096 = 2.44 mV",
        "OP07 slew 0.6 V/µs → a 13 V step settles in ≈ 22 µs;",
        "the MCP4822 alone settles to 1 LSB in 4.5 µs.",
    ], colour=SIG)
    y3 = s.panel(RP[0], y2 + 16, 550, "THE PROTECTION WALL", [
        "R12 49.9 Ω alone is NOT safe against 30 V back-feed (0.6 A).",
        "D3 BAT54S: clamp; verify rail injection current and pulse rating.",
        "D4 SMAJ15CA: takes 400 W of 10/1000 µs surge the diode cannot.",
        "F1 PTC trip time depends on fault current and temperature.",
        "Rule: no capacitive load above 1 nF — OP07 rings and heats.",
    ], colour=PROT, fill="#fdf6f2")
    y4 = s.table(RP[0], y3 + 30, 550, [0.13, 0.30, 0.32, 0.25],
                 ["REF", "PART", "WHY", "IRAN (2026-11)"],
                 [["U1", "MCP4822-E/P", "dual 12-bit SPI, DIP-8", "skytech 624 k IRR, 7 pcs"],
                  ["U2", "OP07CP ×2", "25 µV offset, ±15 V", "every shop"],
                  ["D3", "BAT54S", "dual Schottky clamp", "common"],
                  ["D4", "SMAJ15CA", "TVS 400 W, bidirectional", "common"],
                  ["F1", "PTC 0.2 A", "self-healing fuse", "common"],
                  ["J1", "IDC-10", "board link", "common"]], title="BILL OF MATERIALS")
    y5 = s.table(RP[0], y4 + 40, 550, [0.13, 0.19, 0.38, 0.30],
                 ["PIN", "NAME", "FUNCTION — U1 MCP4822, DIP-8", "WIRED TO"],
                 [["1", "VDD", "supply, 2.7 … 5.5 V", "+5 V"],
                  ["2", "CS̄", "chip select, active low", "SPI_CS  (PB12)"],
                  ["3", "SCK", "serial clock, 20 MHz max", "SPI_SCK (PB13)"],
                  ["4", "SDI", "serial data in", "SPI_MOSI (PB15)"],
                  ["5", "LDAC̄", "latch, active low", "GND — updates at CS̄"],
                  ["6", "VOUTB", "channel B, 0 … 2.048 V", "VDAC_B"],
                  ["7", "VOUTA", "channel A, 0 … 2.048 V", "VDAC_A"],
                  ["8", "VSS", "ground", "GND"]], title="PINOUT — U1 MCP4822")
    s.table(RP[0], y5 + 40, 550, [0.13, 0.20, 0.37, 0.30],
            ["PIN", "NAME", "FUNCTION — U2 OP07CP, DIP-8", "WIRED TO"],
            [["2", "IN−", "inverting input", "R2 / R3 node"],
             ["3", "IN+", "non-inverting input", "R1 / R6"],
             ["4 / 7", "V− / V+", "±15 V supply", "rails"],
             ["6", "OUT", "output", "R3 / next stage"],
             ["1 / 5", "VOS", "offset trim", "leave open if matched"]],
            title="PINOUT — U2 OP07CP (the pins this sheet uses)")

    netlist(s, 62, 872, 950, [
        ["VDAC_A", "U1 pin 7", "R1 → U2A pin 3", "0 … 2.048 V, 12-bit"],
        ["REF", "R31 / R32 from +5 V", "R2 → U2A pin 2", "1.024 V, 1 % or trimmed"],
        ["V_A", "U2A pin 6", "R6 → U2B pin 3", "±2.048 V"],
        ["FB_B", "U2B pin 6", "R7 → U2B pin 2", "span feedback"],
        ["OUT_A", "R12 → F1 → BNC", "external world", "±5 / ±10 V into ≥ 10 kΩ"],
        ["CLAMP", "D3 pin 3 (centre)", "±15 V rails", "never leave floating"],
    ])

    return s.save("R701_sheet1_DAC_external.svg")


# ===========================================================================
# SHEET 2 — DAC, INTERNAL bench driver
# ===========================================================================
def sheet2():
    s = Sheet(2, "DAC — INTERNAL bench driver (±12 V · 50 mA · protected)",
              "board DAC → OP07 offset+scale → OP07 span → BD139/BD140 class-AB → "
              "47 Ω → clamps · TVS · PTC   |   ±15 V from the board's own 5 V")

    y = 210
    lane_label(s, y, "", 1)
    hdr = PinBox(s, 62, y - 44, 200, 96, "J2", "board analog (2 pads)",
                 lines=("PA4 · PA5", "3.3 V logic level"), colour=SIG)
    hdr.pin("R", 48, 1, "PA4")
    s.line([(62 + 200 + 22, y + 4), (318, y + 4), (318, y)], SIG)

    c = Chain(s, y, 318)
    c.res("R1", "10.0 k")
    node = c.x
    s.dot(node, y)
    s.line([(node, y), (node, y + 92)], SIG)
    r2 = Chain(s, y + 92, node)
    r2.res("R2", "10.0 k", w=96)
    s.line([(r2.x, y + 92), (r2.x + 20, y + 92)], SIG)
    s.tag(r2.x + 20, y + 118, "1.650 V REF", POS, anchor="start")
    c.opamp("U2A", "OP07CP", fb=("R3", "30.0 k"), rails=("+15V", "−15V"))
    c.wire(96)
    c.tag("V1  ±6.60 V", SIG)
    s.txt(62, y + 152, "gain = 1 + R3/R2 = 4.00   ·   0 V → −6.60 V   ·   1.65 V → 0.00 V"
                       "   ·   3.30 V → +6.60 V", size=10, colour=DIM, mono=True)

    # ---------------- lane 2: span and the follower pair
    y = 430
    lane_label(s, y, "", 2)
    c = Chain(s, y, 62)
    c.tag("V1", SIG)
    c.wire(40)
    c.res("R4", "22.0 k")
    c.opamp("U2B", "OP07CP", fb=("R5", "18.0 k"), rails=("+15V", "−15V"))
    c.wire(46)

    bx = 700
    s.line([(c.x, y), (bx + 92, y)], SIG)
    s.tag(c.x - 10, y - 44, "VB  base drive", DIG)
    tt, tb = y - 84, y + 84
    # bases: one vertical bar feeding both transistors
    s.line([(bx + 92, tt), (bx + 92, tb)], SIG)
    s.dot(bx + 92, y)
    for yy, col, kind, ref, part in ((tt, POS, "NPN", "Q1", "BD139"),
                                     (tb, NEG, "PNP", "Q2", "BD140")):
        s.add("<circle cx='%d' cy='%d' r='24' fill='%s' opacity='0.07' stroke='%s' "
              "stroke-width='2.2'/>" % (bx + 130, yy, col, col))
        # base bar inside the device
        s.line([(bx + 116, yy - 14), (bx + 116, yy + 14)], col, 3)
        s.line([(bx + 92, yy), (bx + 116, yy)], col, 2)
        if kind == "NPN":
            # collector up (x = bx+140), emitter down (x = bx+156)
            s.line([(bx + 116, yy - 8), (bx + 140, yy - 22), (bx + 140, yy - 40)], col, 2.2)
            s.add("<path d='M %.1f %.1f L %.1f %.1f L %.1f %.1f Z' fill='%s'/>"
                  % (bx + 134, yy - 14, bx + 141, yy - 21, bx + 132, yy - 23, col))
            s.line([(bx + 116, yy + 8), (bx + 156, yy + 22), (bx + 156, yy + 40)], col, 2.2)
        else:
            s.line([(bx + 116, yy + 8), (bx + 140, yy + 22), (bx + 140, yy + 40)], col, 2.2)
            s.add("<path d='M %.1f %.1f L %.1f %.1f L %.1f %.1f Z' fill='%s'/>"
                  % (bx + 133, yy + 14, bx + 141, yy + 21, bx + 132, yy + 24, col))
            s.line([(bx + 116, yy - 8), (bx + 156, yy - 22), (bx + 156, yy - 40)], col, 2.2)
        s.txt(bx + 186, yy - 3, "%s %s" % (ref, part), size=10.2, colour=col, weight="bold")
        s.txt(bx + 186, yy + 12, "1.5 A · TO-126 · hFE ≈ 40", size=9.2, colour=DIM,
              mono=True)
    # Q1 collector → +15 V, Q2 collector → −15 V
    s.line([(bx + 140, tt - 40), (bx + 140, tt - 96)], POS)
    s.tag(bx + 140, tt - 110, "+15V", POS, size=9.8)
    s.line([(bx + 140, tb + 40), (bx + 140, tb + 96)], NEG)
    s.tag(bx + 140, tb + 118, "−15V", NEG, size=9.8)
    # both emitters join at the output node
    s.line([(bx + 156, tt + 40), (bx + 156, tb - 40)], SIG)
    s.dot(bx + 156, y)
    s.line([(bx + 156, y), (bx + 190, y)], SIG)
    s.tag(bx + 156, y + 26, "OUT node", SIG, size=9.4)

    # ---------------- lane 3: ballast, 47 Ω, clamps, fuse
    y = 690
    lane_label(s, y, "", 3)
    c = Chain(s, y, 62)
    c.tag("OUT node", SIG)
    c.wire(40)
    c.res("R6", "0.47 Ω 1 W", w=110, colour=PROT)
    c.res("R7", "47 Ω", w=100)
    node = c.x
    s.dot(node, y)
    clamp_up(s, node, y, "+15V", label="D1")
    clamp_dn(s, node + 64, y, "−15V", label="D2")
    s.line([(node, y), (node + 64, y)], PROT)
    s.dot(node, y)
    c.wire(64)
    tvs_dn(s, c.x + 30, y, "D3 SMAJ15CA")
    c.wire(30)
    c.res("F2", "PTC 0.1 A", w=104, colour=PROT)
    c.wire(80)
    c.tag("OUT ±12 V / 50 mA", SIG)
    s.txt(62, y + 106, "short circuit: 12 V / 47 Ω = 255 mA → the PTC opens in ≈ 0.2 s; "
                       "the loop stays closed past the ballast", size=10, colour=DIM,
          mono=True)

    # ---------------- knowledge column
    y2 = s.panel(RP[0], 116, 550, "WHY THIS STAGE EXISTS", [
        "the H7's DAC pin is a 3.3 V, ~10 mA source: it cannot",
        "drive a load and it must never leave the board. This",
        "sheet turns it into a real bench driver — ±12 V, 50 mA",
        "continuous, 255 mA short-circuit limited, 47 Ω output.",
        "Offset, gain and boost all sit inside a feedback loop, so",
        "the H7's 12-bit linearity reaches the connector.",
        "lane 1 = offset/scale · lane 2 = span + boost · lane 3 = protection",
    ], colour=SIG)
    y3 = s.panel(RP[0], y2 + 16, 550, "POWER TREE — no bench supply needed", [
        "+5 V (board) → U3 MC34063 inverting → −15 V / 120 mA",
        "+5 V (board) → U4 MC34063 step-up  → +15 V / 150 mA",
        "1N5819 catch diodes · 220 µH 1 A · 220 µF + 100 nF per rail",
        "≈ 1.4 A from the 5 V rail at full output; 3V3 is not enough.",
        "ICL7660 gives 20 mA at −15 V — not an option here.",
    ], colour=WARN, fill="#fdfaf0")
    y4 = s.table(RP[0], y3 + 30, 550, [0.14, 0.30, 0.31, 0.25],
                 ["REF", "PART", "WHY", "IRAN"],
                 [["U2", "OP07CP ×2", "25 µV, ±15 V, 0.6 MHz", "every shop"],
                  ["Q1/Q2", "BD139 / BD140", "1.5 A class-AB pair", "every shop"],
                  ["U3/U4", "MC34063A", "±15 V from 5 V, 1.5 A", "every shop"],
                  ["R6", "0.47 Ω 1 W", "emitter ballast (thermal)", "common"],
                  ["D1-D3", "BAT54S · SMAJ15CA", "clamp + surge", "common"],
                  ["F2", "PTC 0.1 A", "short-circuit fuse", "common"]],
                 title="BILL OF MATERIALS")
    y5 = s.table(RP[0], y4 + 40, 550, [0.13, 0.20, 0.37, 0.30],
                 ["PIN", "NAME", "FUNCTION — U2 OP07CP, DIP-8", "WIRED TO"],
                 [["1", "VOS", "offset trim", "R31 → 3V3"],
                  ["2", "IN−", "inverting input", "R2 / R3 / R5 node"],
                  ["3", "IN+", "non-inverting input", "R1 / R4"],
                  ["4", "V−", "negative supply", "−15 V"],
                  ["5", "VOS", "offset trim", "wiper of R31"],
                  ["6", "OUT", "output", "next stage / boost"],
                  ["7", "V+", "positive supply", "+15 V"],
                  ["8", "NC", "do not connect", "—"]], title="PINOUT — U2 OP07CP")
    s.panel(RP[0], y5 + 40, 550, "BD139 / BD140 — the pair, not a chip", [
        "TO-126 pinout seen from the front, leads down:",
        "  1 = emitter   2 = collector   3 = base   (tab = collector)",
        "Q1 (BD139, NPN): collector → +15 V, emitter → OUT node",
        "Q2 (BD140, PNP): collector → −15 V, emitter → OUT node",
        "both bases go to U2B pin 6 through 47 Ω; R6 0.47 Ω sits",
        "in the shared emitter lead, in the feedback path.",
        "heatsink: 2 °C/W for 50 mA continuous; ±12 V × 50 mA = 0.6 W",
    ], colour=DIG, fill="#f7f4fb")

    netlist(s, 62, 872, 950, [
        ["PA4", "J2 pin 1", "R1 → U2A pin 3", "0 … 3.3 V, 12-bit"],
        ["REF_1V65", "R30/R31 from 3V3", "R2 → U2A pin 2", "trim to 1.650 V"],
        ["V1", "U2A pin 6", "R4 → U2B pin 3", "±6.60 V"],
        ["VB", "U2B pin 6", "Q1/Q2 bases", "±12 V, ~2 mA of base current"],
        ["BOOST", "Q1/Q2 emitters", "R6 → R7 → F2 → BNC", "±12 V into ≥ 240 Ω"],
        ["FB", "after R6", "U2B pin 2", "closes the loop past the ballast"],
    ])

    return s.save("R701_sheet2_DAC_internal.svg")


# ===========================================================================
# SHEET 3 — ADC, EXTERNAL (±10 V)
# ===========================================================================
def sheet3():
    s = Sheet(3, "ADC — EXTERNAL input (standard ±10 V, 16-bit)",
              "BNC → 2×10 kΩ + BAT54S + SMAJ24CA + PTC → AD620 (G = 1) → OP07 ÷4 → "
              "ADS1115 16-bit I²C   |   ±15 V and 3V3")

    y = 200
    lane_label(s, y, "", 1)
    bnc(s, 86, y, "J1 BNC")
    s.line([(108, y), (150, y)], SIG)
    c = Chain(s, y, 150)
    c.res("R1", "10.0 k")
    c.res("R2", "10.0 k")
    n1 = c.x
    s.dot(n1, y)
    clamp_up(s, n1, y, "+15V", label="D1a")
    clamp_dn(s, n1 + 64, y, "−15V", label="D1b")
    s.line([(n1, y), (n1 + 64, y)], PROT)
    s.dot(n1, y)
    c.wire(64)
    tvs_dn(s, c.x + 30, y, "D2 SMAJ24CA")
    c.wire(30)
    c.res("F1", "PTC 50 mA", w=104, colour=PROT)
    c.into(678, y - 6)

    box = PinBox(s, 700, y - 74, 210, 148, "U1", "AD620AN  (DIP-8)",
                 lines=("G = 1 + 49.4k / Rg", "Rg open → G = 1.000"))
    box.pin("L", 34, 2, "−IN", net="AGND", net_colour=GNDC)
    box.pin("L", 68, 3, "+IN")
    box.pin("L", 102, 1, "Rg", net="open", net_colour=DIM)
    box.pin("L", 136, 8, "Rg", net="open", net_colour=DIM)
    box.pin("R", 34, 6, "OUT", net="AIN", net_colour=SIG)
    box.pin("R", 68, 5, "REF", net="AGND", net_colour=GNDC)
    box.pin("R", 102, 7, "+Vs", net="+15V", net_colour=POS)
    box.pin("R", 136, 4, "−Vs", net="−15V", net_colour=NEG)

    y = 430
    lane_label(s, y, "", 2)
    c = Chain(s, y, 62)
    c.tag("AIN", SIG)
    c.wire(40)
    c.res("R7", "30.0 k")
    node = c.x
    s.dot(node, y)
    c.res_v_down("R8", "10.0 k", h=64, side=-1)
    s.gnd(node, y + 64, note="AGND")
    c.opamp("U2A", "OP07CP", fb=("R9", "40.0 k"), rails=("+15V", "−15V"))
    c.wire(96)
    c.tag("VADC ±2.500 V", SIG)
    s.txt(62, y + 152, "±10.0 V in → ±2.500 V out · ADS1115 PGA ±2.560 V · "
                       "LSB = 5.120 V / 65536 = 78.1 µV", size=10, colour=DIM, mono=True)

    y = 690
    lane_label(s, y, "", 3)
    c = Chain(s, y, 62)
    c.tag("VADC", SIG)
    c.wire(70)
    c.into(c.x + 46, y - 46)
    box = PinBox(s, c.x + 24, y - 80, 210, 160, "U3", "ADS1115  (VSSOP-10)",
                 lines=("16-bit ΔΣ · 8 … 860 SPS", "PGA ±0.256 … ±6.144 V"))
    box.pin("L", 34, 4, "AIN0")
    box.pin("L", 68, 5, "AIN1")
    box.pin("L", 102, 6, "AIN2")
    box.pin("L", 136, 3, "GND", net="GND", net_colour=GNDC)
    box.pin("R", 34, 8, "VDD", net="3V3", net_colour=POS)
    box.pin("R", 68, 9, "SDA", net="PB7", net_colour=DIG)
    box.pin("R", 102, 10, "SCL", net="PB6", net_colour=DIG)
    box.pin("R", 136, 1, "ADDR", net="GND = 0x48", net_colour=GNDC)
    s.txt(62, y + 96, "4.7 kΩ pull-ups from SDA/SCL to 3V3 · ALERT/RDY (pin 2) left open · "
                      "ADDR to GND gives 0x48", size=10, colour=DIM, mono=True)

    y2 = s.panel(RP[0], 116, 550, "THE ARITHMETIC", [
        "lane 1 = terminal + barriers + in-amp · lane 2 = ÷4 · lane 3 = ADC",
        "input ±10.0 V (AD620 high-Z; R1+R2 20 k series)",
        "AD620 at G = 1 passes it with a 10 GΩ input",
        "÷4:  R7 = 30 k, R8 = 10 k  →  ±2.500 V",
        "STOP: ADS1115 on 3V3 CANNOT accept negative AIN voltage.",
        "Level-shift into 0..3V3 BEFORE wiring to AIN0; PGA != pin rail.",
        "For 100 kS/s at 12 bits swap U3 for an MCP3208 (SPI).",
    ], colour=SIG)
    y3 = s.panel(RP[0], y2 + 16, 550, "TWO BARRIERS, NOT ONE", [
        "R1+R2=20 kΩ: 60 V → 3 mA; verify clamp/rail budget.",
        "D1 BAT54S at ±15 V; D2 SMAJ24CA; F1 PTC 50 mA.",
        "AD620 inputs are rated to its own ±Vs, so the clamps keep",
        "the pin inside that window even if the probe meets 240 V.",
        "Common-mode range at G = 1: −Vs + 2.3 V … +Vs − 1.9 V.",
    ], colour=PROT, fill="#fdf6f2")
    y4 = s.table(RP[0], y3 + 30, 550, [0.13, 0.31, 0.31, 0.25],
                 ["REF", "PART", "WHY", "IRAN (2026-11)"],
                 [["U1", "AD620AN (DIP-8)", "10 GΩ in-amp, G = 1…1000", "lionelectronic ≈2.25 M"],
                  ["U2", "OP07CP", "÷4 difference stage", "every shop"],
                  ["U3", "ADS1115 module", "16-bit, 860 SPS, I²C", "pteleket: 445 in stock"],
                  ["D1", "BAT54S", "input clamp", "common"],
                  ["D2", "SMAJ24CA", "TVS to earth", "common"],
                  ["F1", "PTC 50 mA", "series fuse", "common"]], title="BILL OF MATERIALS")
    y5 = s.table(RP[0], y4 + 40, 550, [0.13, 0.19, 0.38, 0.30],
                 ["PIN", "NAME", "FUNCTION — U1 AD620AN, DIP-8", "WIRED TO"],
                 [["1", "Rg", "gain resistor", "open → G = 1"],
                  ["2", "−IN", "inverting input", "AGND"],
                  ["3", "+IN", "non-inverting input", "from F1"],
                  ["4", "−Vs", "negative supply", "−15 V"],
                  ["5", "REF", "output reference", "AGND"],
                  ["6", "OUT", "output", "R7 → OP07"],
                  ["7", "+Vs", "positive supply", "+15 V"],
                  ["8", "Rg", "gain resistor", "open → G = 1"]], title="PINOUT — U1 AD620")
    s.table(RP[0], y5 + 40, 550, [0.13, 0.19, 0.38, 0.30],
            ["PIN", "NAME", "FUNCTION — U3 ADS1115, VSSOP-10", "WIRED TO"],
            [["4", "AIN0", "input 0", "VADC"],
             ["5 / 6 / 7", "AIN1-3", "spare inputs", "leave open; disable in config"],
             ["8", "VDD", "supply 2.0 … 5.5 V", "3V3"],
             ["9", "SDA", "data", "PB7 + 4.7 k"],
             ["10", "SCL", "clock", "PB6 + 4.7 k"],
             ["1", "ADDR", "address", "GND = 0x48"],
             ["2", "ALERT/RDY", "conversion ready", "open or PA0"]],
            title="PINOUT — U3 ADS1115")

    netlist(s, 62, 872, 950, [
        ["IN+", "J1 centre", "R1 → R2 → F1 → AD620 pin 3", "±10 V, 1 MΩ at DC"],
        ["IN−", "J1 shell", "AGND at the connector", "one point only"],
        ["CLAMP", "D1 pin 3 (centre)", "±15 V rails", "200 mA rating"],
        ["AIN", "AD620 pin 6", "R7 → U2A pin 3", "±10 V"],
        ["VADC", "U2A pin 6", "ADS1115 pin 4 (AIN0)", "±2.500 V"],
        ["I2C", "ADS1115 pins 9 / 10", "PB7 / PB6", "4.7 k to 3V3"],
    ])

    return s.save("R701_sheet3_ADC_external.svg")


# ===========================================================================
# SHEET 4 — ADC, INTERNAL bench input
# ===========================================================================
def sheet4():
    s = Sheet(4, "ADC — INTERNAL bench input (±3 / ±15 / ±30 / ±150 V, protected)",
              "10 MΩ limiter → clamp → PTC → 1 kΩ → node → CD4051 switches ONE shunt "
              "resistor → OP07 buffer → ADS1115 / MCP3208")

    y = 200
    lane_label(s, y, "", 1)
    bnc(s, 86, y, "J1 in")
    s.line([(108, y), (150, y)], SIG)
    c = Chain(s, y, 150)
    c.res("R1", "10 MΩ", w=120)
    n1 = c.x
    s.dot(n1, y)
    clamp_up(s, n1, y, "+5V", label="D1/D2")
    clamp_dn(s, n1 + 64, y, "−5V")
    s.line([(n1, y), (n1 + 64, y)], PROT)
    s.dot(n1, y)
    c.wire(64)
    tvs_dn(s, c.x + 30, y, "D3 SMAJ33CA")
    c.wire(30)
    c.res("F1", "PTC 50 mA", w=110, colour=PROT)
    c.res("R2", "1.0 k", w=86)
    c.wire(40)
    c.tag("DIV NODE", SIG)
    s.txt(62, y + 110, "R1 is the fault limiter: 300 V across it drives 30 µA — not 30 A",
          size=10, colour=DIM, mono=True)

    # ---------------- lane 2: the mux and the four shunts
    y = 520
    lane_label(s, y, "", 2)
    c = Chain(s, y, 62)
    c.tag("DIV NODE", SIG)
    c.wire(40)
    c.into(518, y - 50)
    box = PinBox(s, 540, y - 84, 200, 168, "U1", "CD4051B  (DIP-16)",
                 lines=("8:1 analog mux · 60 Ω", "supply ±5 V, C = GND"))
    box.pin("L", 34, 3, "COM")
    box.pin("L", 74, 9, "A", net="PB8", net_colour=DIG)
    box.pin("L", 110, 10, "B", net="PB9", net_colour=DIG)
    box.pin("L", 146, 6, "INH", net="GND", net_colour=GNDC)
    box.pin("R", 28, 13, "X0")
    box.pin("R", 62, 14, "X1")
    box.pin("R", 96, 15, "X2")
    box.pin("R", 130, 12, "X3")

    shunts = (("R4", "20.0 MΩ", "÷1.50"), ("R5", "1.00 MΩ", "÷11.0"),
              ("R6", "588 kΩ", "÷18.0"), ("R7", "118 kΩ", "÷85.7"))
    xr0 = box.x + box.w + 22          # pin tips on the right of the mux
    bus = xr0 + 158                   # common AGND bus for the four shunts
    ytop = box.y + 28
    for i, (ref, val, note) in enumerate(shunts):
        yy = ytop + i * 34
        ch = Chain(s, yy, xr0)
        ch.wire(16)
        ch.res(ref, val, w=80, labels=False)
        ch.wire(bus - ch.x)
        s.dot(bus, yy)
        s.txt(bus + 10, yy + 4, "%s %s  %s" % (ref, val, note), size=10, colour=INK,
              mono=True)
    s.line([(bus, ytop), (bus, ytop + 3 * 34)], SIG)
    s.gnd(bus, ytop + 3 * 34, note="AGND")
    s.txt(bus - 150, ytop - 24, "one shunt per channel →", size=9.2, colour=DIM,
          mono=True)

    s.txt(62, y + 108, "the mux never carries the input voltage: it only connects one "
                       "shunt, so a ±150 V probe sees 60 Ω, not a CMOS switch",
          size=10, colour=DIM, mono=True)

    # ---------------- lane 3: buffer + converter
    y = 790
    lane_label(s, y, "", 3)
    c = Chain(s, y, 62)
    c.tag("DIV NODE", SIG)
    c.wire(40)
    c.opamp("U2A", "OP07CP", fb=("R8", "10.0 k"), rails=("+15V", "−15V"))
    c.wire(70)
    c.tag("VADC", SIG)
    c.wire(70)
    c.into(c.x + 46, y - 28)
    box = PinBox(s, c.x + 24, y - 62, 200, 124, "U3", "ADS1115 / MCP3208",
                 lines=("16-bit 860 SPS I²C", "or 12-bit 100 kSPS SPI"))
    box.pin("L", 34, 4, "AIN0")
    box.pin("L", 84, 3, "GND", net="GND", net_colour=GNDC)
    box.pin("R", 34, 9, "SDA/CLK", net="PB6/PB13", net_colour=DIG)
    box.pin("R", 84, 10, "SCL/DOUT", net="PB7/PB14", net_colour=DIG)

    # ---------------- knowledge column
    y2 = s.panel(RP[0], 116, 550, "THE FOUR RANGES — one shunt each", [
        "range  shunt      ratio   at the buffer   16-bit LSB",
        "±3 V   20.0 MΩ    ÷1.50   ±2.00 V         92 µV",
        "±15 V  1.00 MΩ    ÷11.0   ±1.36 V         458 µV",
        "±30 V  588 kΩ     ÷18.0   ±1.67 V         916 µV",
        "±150 V 118 kΩ     ÷85.7   ±1.75 V         4.58 mV",
        "R1 = 10 MΩ series in every range · buffer gain 1.00",
        "mux ON resistance 60 Ω adds 0.006 % (1 MΩ) … 0.05 % (118 kΩ)",
    ], colour=SIG)
    y3 = s.panel(RP[0], y2 + 16, 550, "PROTECTION — why this sheet exists", [
        "R1 10 MΩ: 300 V drives 30 µA, and the clamp eats even that.",
        "D1/D2 BAT54S to ±5 V — the mux's own rails, not ±15 V.",
        "D3 SMAJ33CA at the terminal; F1 PTC 50 mA; R2 1 k second stage.",
        "The mux is OFF while you change range (INH) — set it before probing.",
        "A CMOS switch dies at 5 V; a resistor dies slowly. Use the resistor.",
    ], colour=PROT, fill="#fdf6f2")
    y4 = s.table(RP[0], y3 + 30, 550, [0.13, 0.32, 0.30, 0.25],
                 ["REF", "PART", "WHY", "IRAN"],
                 [["U1", "CD4051BE (DIP-16)", "8:1 mux, 60 Ω, ±5 V", "every shop"],
                  ["U2", "OP07CP", "unity buffer, 25 µV", "every shop"],
                  ["U3", "ADS1115 / MCP3208", "16-bit slow / 12-bit fast", "in stock"],
                  ["R1", "10 MΩ 1 % 1/4 W", "fault limiter", "common"],
                  ["D1-D3", "BAT54S · SMAJ33CA", "clamp + surge", "common"],
                  ["F1", "PTC 50 mA", "series fuse", "common"]],
                 title="BILL OF MATERIALS")
    y5 = s.table(RP[0], y4 + 40, 550, [0.13, 0.22, 0.35, 0.30],
                 ["PIN", "NAME", "FUNCTION — U1 CD4051B, DIP-16", "WIRED TO"],
                 [["3", "COM", "common (to the buffer)", "DIV NODE"],
                  ["13", "X0", "channel 0", "R4 20 MΩ ÷1.5"],
                  ["14", "X1", "channel 1", "R5 1 MΩ ÷11"],
                  ["15", "X2", "channel 2", "R6 588 kΩ ÷18"],
                  ["12", "X3", "channel 3", "R7 118 kΩ ÷86"],
                  ["9 / 10 / 11", "A / B / C", "address, C = GND", "PB8 / PB9 / GND"],
                  ["6", "INH", "inhibit, active high", "GND (or PB10)"],
                  ["16 / 8 / 7", "VDD / VSS / VEE", "supply ±5 V", "+5 / GND / −5 V"]],
                 title="PINOUT — U1 CD4051B")
    s.panel(RP[0], y5 + 40, 550, "WIRING — the ladder in words", [
        "J1 → R1 10 MΩ → [D1/D2 → ±5 V, D3 → earth] → F1 → R2 1 k",
        "  → DIV NODE  (this is the node the buffer reads)",
        "DIV NODE → CD4051 pin 3 (COM).",
        "CD4051 X0..X3 → exactly one resistor to AGND at a time:",
        "  X0 = 20 MΩ, X1 = 1 MΩ, X2 = 588 k, X3 = 118 k.",
        "PB8 → pin 9 (A), PB9 → pin 10 (B), pin 11 (C) → GND.",
        "pin 6 (INH) → GND for normal operation, PB10 for a hard mute.",
    ], colour=DIG, fill="#f7f4fb")

    netlist(s, 62, 916, 950, [
        ["IN", "J1 centre", "R1 → D1/D2/D3 → F1 → R2", "±30 V working, ±150 V range"],
        ["DIV NODE", "R2 → COM & buffer", "U2A pin 3", "0 … ±2.0 V"],
        ["SHUNT 0-3", "X0 … X3", "R4/R5/R6/R7 → AGND", "exactly one at a time"],
        ["VADC", "U2A pin 6", "ADS1115 AIN0", "±2.000 V window"],
        ["RANGE", "PB8 / PB9", "CD4051 A / B", "00 · 01 · 10 · 11"],
        ["INH", "PB10 (optional)", "CD4051 pin 6", "open all channels"],
    ])

    return s.save("R701_sheet4_ADC_internal.svg")


# ===========================================================================
# SHEET 5 — index, rules, availability
# ===========================================================================
def sheet5():
    s = Sheet(5, "PINOUT INDEX · THE RULES · WHAT IS BUYABLE IN IRAN",
              "board pads on the STM32H743IIT6 · every net in both faces · the four "
              "rules · 2026-11 availability")

    y = s.table(62, 130, 950, [0.13, 0.19, 0.20, 0.26, 0.22],
                ["BOARD PAD", "FUNCTION", "SPEED CLASS", "GOES TO", "NOTE"],
                [["PA4", "DAC1_OUT1", "12-bit, TIM7", "sheet 2 lane 1, R1", "0 … 3.3 V"],
                 ["PA5", "DAC1_OUT2", "12-bit, TIM2", "sheet 2 (channel B)", "independent table"],
                 ["PF7", "ADC3_INP3", "fast, 8-bit 6 MS/s", "sheet 3/4 AIN0", "pin-level fast"],
                 ["PA6", "ADC2_INP3", "fast, 8-bit 6 MS/s", "sheet 3/4 AIN1", "pin-level fast"],
                 ["PA3", "ADC1_INP15", "slow, 16-bit 1 MS/s", "sheet 3/4 AIN2", "16-bit only"],
                 ["PB6 / PB7", "I²C1 SCL / SDA", "400 kHz", "ADS1115 pins 10 / 9", "4.7 k to 3V3"],
                 ["PB12", "SPI2 NSS", "software CS", "MCP4822 pin 2", "assert low"],
                 ["PB13 / PB15", "SPI2 SCK / MOSI", "20 MHz", "MCP4822 pins 3 / 4", "mode 0,0"],
                 ["PB8 / PB9", "range select", "static", "CD4051 pins 9 / 10", "set before probing"],
                 ["3V3 / GND", "supply", "—", "references, clamps", "≤ 50 mA available"]],
                title="PAD → PART INDEX (port names are what the firmware uses)")

    y2 = s.panel(62, y + 34, 950, "THE FOUR RULES THAT KEEP THE BOARD ALIVE", [
        "1. THE DAC PIN NEVER SEES THE OUTSIDE. It drives a high-Z op-amp input only;",
        "   anything that leaves the board returns through 47…100 Ω and a clamp.",
        "2. THE ADC PAD IS 3.3 V MAXIMUM (VDDA + 0.3 V absolute). Every external input",
        "   is divided BEFORE the pad and clamped at the pad's own rails.",
        "3. GROUND ONCE. Analog return, digital return and shield meet at one point",
        "   under the connector. A second path turns 1 mΩ into 100 mV of 50 Hz hum.",
        "4. THE RANGE SWITCH MOVES WITH THE PROBE OFF THE NODE. The mux is ±5 V;",
        "   30 V on a CD4051 destroys it faster than any resistor can complain.",
    ], colour=WARN, fill="#fdfaf0")

    y3 = s.table(62, y2 + 30, 950, [0.10, 0.19, 0.40, 0.31],
                 ["REF", "PART", "WHY THIS AND NOT SOMETHING ELSE", "IRAN — 2026-11"],
                 [["U1", "MCP4822-E/P", "the cheap dual 12-bit SPI DAC, DIP-8",
                   "skytech 624 k IRR, 7 pcs"],
                  ["U1'", "MCP4922-E/P", "12-bit, external reference, different footprint", "ICKala, DIP-14"],
                  ["U3", "ADS1115 (module ok)", "16-bit, I²C, PGA — the slow face",
                   "pteleket 211 k, 445 pcs"],
                  ["U3'", "MCP3208", "12-bit 100 kSPS SPI when 860 SPS is too slow",
                   "every shop"],
                  ["U3''", "AD7606BSTZ", "16-bit 8-ch 200 kSPS, built-in ±10 V clamp",
                   "skytech ~5.0 M IRR, stock 0 — order"],
                  ["—", "ADS8688", "ideal on paper, 0 Iranian sellers found",
                   "do NOT design in"],
                  ["U2", "AD620AN / OP07CP", "in-amp + precision op-amp, both stocked",
                   "lionelectronic / every shop"],
                  ["U1m", "CD4051BE", "the range switch", "every shop"],
                  ["Q", "BD139 / BD140", "class-AB boost pair", "every shop"],
                  ["P", "MC34063A", "±15 V from 5 V", "every shop"],
                  ["D", "BAT54S · SMAJxxCA · PTC", "clamp, surge, fuse", "every shop"]],
                 title="WHAT IS ACTUALLY BUYABLE — main ICs only (passives are generic)")

    s.panel(RP[0], 130, 550, "WHICH FACE FOR WHICH JOB", [
        "EXTERNAL (sheets 1 + 3) — the standard instrument face:",
        "  ±5 / 0…10 V out, ±10 V in, BNC, 1 MΩ, industrial",
        "  connectors. Nothing clever: exactly what a bench",
        "  instrument presents to the world.",
        "INTERNAL (sheets 2 + 4) — the bench / experiment face:",
        "  ±12 V at 50 mA of real drive, and ±3 / ±15 / ±30 /",
        "  ±150 V of input behind two protection barriers.",
        "  This is the face for when the thing under test might",
        "  be wrong, might be 300 V, or might be your mistake.",
    ], colour=SIG)
    s.panel(RP[0], 340, 550, "BANDWIDTH — what the board can use", [
        "internal ADC: 16-bit 1.00 MS/s (Rev > Y) · 8-bit 6.00 MS/s",
        "ADS1115 at 860 SPS is 1000× slower — DC and mains work only,",
        "  and useless on the 36 MHz sampling path.",
        "MCP3208 (100 kSPS) is the honest middle.",
        "AD7606 is the only part that matches the board's rate",
        "  (200 kSPS × 8 channels, ±10 V built in).",
        "DAC: MCP4822 is 12-bit, exactly what the H7's own DAC is.",
    ], colour=WARN, fill="#fdfaf0")
    s.panel(RP[0], 560, 550, "IF A NUMBER LOOKS WRONG ON THE BENCH", [
        "0 V at mid-scale but ±0.05 V off → trim R31 (offset).",
        "gain off by exactly 2× → JP1 fitted when it should be open.",
        "clipping at ±13 V → the +15 V rail is sagging; check the",
        "  MC34063 inductor (1 A saturation) and the 220 µF.",
        "16-bit input noisy → the ground loop (rule 3), not the ADC.",
        "ADC AIN below GND destroys ADS1115, even with bipolar PGA.",
        "output dies under load → the boost pair is not in the loop.",
    ], colour=PROT, fill="#fdf6f2")
    s.panel(RP[0], 760, 550, "READ THIS BEFORE YOU POWER IT", [
        "every sheet is a review copy, not a fabrication release:",
        "check each pin against the datasheet you actually hold.",
        "power the ±15 V rails with nothing connected first, and",
        "measure them at the op-amp pins, not at the regulator.",
        "then connect a 1 kΩ load and watch the rail, not the output.",
    ], colour=DIG, fill="#f7f4fb")

    return s.save("R701_sheet5_pinout_wiring_rules.svg")


def main():
    for fn in (sheet1, sheet2, sheet3, sheet4, sheet5):
        p = fn()
        print("wrote %-44s %6.1f KB" % (p.name, p.stat().st_size / 1024))


if __name__ == "__main__":
    main()
