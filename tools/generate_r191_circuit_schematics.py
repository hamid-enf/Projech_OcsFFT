#!/usr/bin/env python3
"""R192 vector redraw of the existing R191 front-end sheets.

The eight existing sheet names are deliberately retained and redrawn as
orthogonal, pin-labelled circuit schematics. The ninth sheet documents the
external isolated bipolar rail needed by the op-amp stages. No AI-generated
circuit graphics are used: every pin, wire and net label is drawn from these
explicit definitions.

Install tools/requirements_r191_schematics.txt, then run this script.
"""
from pathlib import Path
import math
import textwrap
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.patches import Rectangle, Polygon, Circle
from matplotlib.backends.backend_pdf import PdfPages

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "docs" / "schematics" / "R191"
OUT.mkdir(parents=True, exist_ok=True)
TODAY = "2026-10-27"
INK = "#152536"
BLUE = "#145DA0"
GREEN = "#237A57"
RED = "#AD3939"
GOLD = "#A96600"
GREY = "#596979"
LIGHT = "#E9EEF3"
WHITE = "#FFFFFF"


class Sheet:
    def __init__(self, title, subtitle, page, pages=9):
        self.fig = plt.figure(figsize=(16.54, 11.69), facecolor="white")
        self.ax = self.fig.add_axes([0, 0, 1, 1])
        self.ax.set_xlim(0, 100)
        self.ax.set_ylim(0, 70)
        self.ax.set_aspect("auto")
        self.ax.axis("off")
        self.page = page
        self.title = title
        self.box(1.2, 1.2, 97.6, 67.6, color=INK, lw=1.1)
        self.text(3, 66.2, title, 15, INK, bold=True)
        self.text(3, 63.2, subtitle, 8.1, GREY)
        self.wire([(3, 61.5), (97, 61.5)], color=BLUE, lw=1.0)
        self.wire([(3, 5.4), (97, 5.4)], color=LIGHT, lw=0.8)
        self.text(3, 3.4, f"R192 · PIN-LEVEL SCHEMATIC · SHEET {page:02d}/{pages:02d} · {TODAY}", 6.5, GREY)
        self.text(97, 3.4, "DESIGN CANDIDATE — VERIFY DATASHEETS / ERC / SPICE / BENCH BEFORE BUILD", 6.2, RED, ha="right")

    def text(self, x, y, s, size=7, color=INK, ha="left", va="center", bold=False, rotation=0):
        self.ax.text(x, y, s, fontsize=size, color=color, ha=ha, va=va,
                     fontfamily="DejaVu Sans", fontweight="bold" if bold else "normal",
                     rotation=rotation, linespacing=1.25, clip_on=False)

    def wire(self, pts, color=INK, lw=1.05, style="-"):
        xs, ys = zip(*pts)
        self.ax.plot(xs, ys, color=color, lw=lw, linestyle=style,
                     solid_capstyle="round", solid_joinstyle="round", zorder=1)

    def node(self, x, y, color=INK, r=0.27):
        self.ax.add_patch(Circle((x, y), r, color=color, zorder=5))

    def box(self, x, y, w, h, title=None, color=INK, fill=WHITE, lw=0.9, title_size=7.3):
        self.ax.add_patch(Rectangle((x, y), w, h, linewidth=lw, edgecolor=color,
                                    facecolor=fill, zorder=0))
        if title:
            self.text(x + 1.2, y + h - 1.2, title, title_size, color, bold=True, va="top")

    def panel(self, x, y, w, h, title, color=BLUE, fill="#F8FAFC"):
        self.box(x, y, w, h, title, color=color, fill=fill, lw=0.85, title_size=7.1)

    def connector(self, x, y, w, h, ref, rows, side="right", color=BLUE, fs=6.4):
        self.box(x, y, w, h, ref, color=color, fill="#F7FAFC", lw=1.0, title_size=7.2)
        top = y + h - 3.4
        spacing = min(3.0, (h - 5.0) / max(1, len(rows)-1))
        anchors = {}
        for i, row in enumerate(rows):
            yy = top - i * spacing
            self.text(x + 1.1, yy, f"{i+1:02d}  {row}", fs, INK)
            xx = x + w if side == "right" else x
            end = (xx + (1.4 if side == "right" else -1.4), yy)
            self.wire([(xx, yy), end], color=color, lw=0.9)
            anchors[i+1] = end
        return anchors

    def ic(self, x, y, w, h, ref, part, left=(), right=(), top=(), bottom=(), fs=6.0, fill="#F8FAFC"):
        self.box(x, y, w, h, None, color=BLUE, fill=fill, lw=1.15)
        self.text(x+w/2, y+h-1.3, ref, 7.2, BLUE, ha="center", va="top", bold=True)
        self.text(x+w/2, y+h/2+0.1, part, 7.0, INK, ha="center", bold=True)
        anchors = {}
        # Each pin tuple is (number, signal); returned anchors are the actual wire ends.
        for side, rows in (("left", left), ("right", right)):
            if not rows:
                continue
            sp = min(3.0, (h - 4.2) / max(1, len(rows)-1)) if len(rows) > 1 else 0
            for i, row in enumerate(rows):
                num, signal = row[0], row[1]
                yy = y+h-3.1-i*sp if len(rows)>1 else y+h/2
                xedge = x if side == "left" else x+w
                xout = xedge + (-2.3 if side == "left" else 2.3)
                self.wire([(xedge, yy), (xout, yy)], color=INK, lw=0.9)
                self.text(xout + (-0.2 if side == "left" else 0.2), yy,
                          f"{num} {signal}", 5.8, INK,
                          ha="right" if side == "left" else "left")
                anchors[str(num)] = (xout, yy)
        for side, rows in (("top", top), ("bottom", bottom)):
            if not rows:
                continue
            sp = w / (len(rows)+1)
            for i, row in enumerate(rows):
                num, signal = row[0], row[1]
                xx = x+(i+1)*sp
                yedge = y+h if side == "top" else y
                yout = yedge+(2.0 if side == "top" else -2.0)
                self.wire([(xx, yedge), (xx, yout)], color=INK, lw=0.9)
                self.text(xx, yout+(0.25 if side == "top" else -0.25),
                          f"{num} {signal}", 5.4, INK,
                          ha="center", va="bottom" if side == "top" else "top")
                anchors[str(num)] = (xx, yout)
        return anchors

    def resistor_h(self, x1, x2, y, ref, val, color=INK, label_y=1.8):
        span = x2-x1
        lead = min(1.2, span*0.18)
        body_l, body_r = x1+lead, x2-lead
        n = 8
        xs = [body_l + i*(body_r-body_l)/n for i in range(n+1)]
        ys = [y + (0 if i in (0,n) else (0.72 if i%2 else -0.72)) for i in range(n+1)]
        self.wire([(x1,y),(body_l,y)], color=color)
        self.wire(list(zip(xs,ys)), color=color, lw=1.15)
        self.wire([(body_r,y),(x2,y)], color=color)
        self.text((x1+x2)/2, y+label_y, f"{ref}  {val}", 6.1, INK, ha="center")

    def resistor_v(self, x, y1, y2, ref, val, color=INK, side="right"):
        span = y2-y1
        lead = min(1.0, span*0.18)
        body_b, body_t = y1+lead, y2-lead
        n = 8
        ys = [body_b + i*(body_t-body_b)/n for i in range(n+1)]
        xs = [x + (0 if i in (0,n) else (0.68 if i%2 else -0.68)) for i in range(n+1)]
        self.wire([(x,y1),(x,body_b)], color=color)
        self.wire(list(zip(xs,ys)), color=color, lw=1.15)
        self.wire([(x,body_t),(x,y2)], color=color)
        dx = 1.3 if side == "right" else -1.3
        self.text(x+dx, (y1+y2)/2, f"{ref} {val}", 5.9, INK,
                  ha="left" if side == "right" else "right")

    def capacitor_v(self, x, y1, y2, ref, val, color=INK, polarized=False):
        ym=(y1+y2)/2
        self.wire([(x,y1),(x,ym-0.65)],color=color)
        self.wire([(x-1.2,ym-0.65),(x+1.2,ym-0.65)],color=color,lw=1.2)
        self.wire([(x-1.2,ym+0.65),(x+1.2,ym+0.65)],color=color,lw=1.2)
        self.wire([(x,ym+0.65),(x,y2)],color=color)
        if polarized:
            self.text(x+1.6,ym+0.2,"+",5.5,RED,ha="center")
        self.text(x+1.5,ym,f"{ref} {val}",5.8,INK)

    def ground(self, x, y, label="AGND"):
        self.wire([(x,y),(x,y-1.1)])
        self.wire([(x-1.4,y-1.1),(x+1.4,y-1.1)],lw=0.9)
        self.wire([(x-0.9,y-1.6),(x+0.9,y-1.6)],lw=0.9)
        self.wire([(x-0.4,y-2.1),(x+0.4,y-2.1)],lw=0.9)
        self.text(x+2,y-1.4,label,5.8,GREY)

    def rail(self, x, y, name, color=GREEN, direction="up"):
        dy=2.2 if direction == "up" else -2.2
        self.wire([(x,y),(x,y+dy)],color=color,lw=1.1)
        self.text(x,y+dy+(0.5 if dy>0 else -0.5),name,6.4,color,ha="center",bold=True,
                  va="bottom" if dy>0 else "top")

    def opamp(self, x, y, w, h, ref, part, plus_pin, minus_pin, out_pin,
              plus_name="+IN", minus_name="−IN", color=GOLD):
        # x,y is lower-left of triangle; + input is lower left, − input upper left.
        self.ax.add_patch(Polygon([(x,y),(x,y+h),(x+w,y+h/2)],closed=True,
                                  facecolor="#FFFDF6",edgecolor=color,lw=1.25,zorder=2))
        py=y+h*0.27; my=y+h*0.73; oy=y+h/2
        self.wire([(x-3,py),(x,py)],lw=1)
        self.wire([(x-3,my),(x,my)],lw=1)
        self.wire([(x+w,oy),(x+w+3,oy)],lw=1)
        self.text(x-3.3,py,f"{plus_pin} {plus_name}",5.8,INK,ha="right")
        self.text(x-3.3,my,f"{minus_pin} {minus_name}",5.8,INK,ha="right")
        self.text(x+w+3.2,oy,f"{out_pin} OUT",5.8,INK)
        self.text(x+w*0.56,y+h+1.4,f"{ref} · {part}",6.6,INK,ha="center",bold=True)
        self.text(x+w*0.55,oy,"+" if plus_name.startswith("+") else "−",8,GREEN,ha="center")
        self.text(x+w*0.55,my,"−" if minus_name.startswith("−") else "+",8,RED,ha="center")
        return {"plus":(x-3,py),"minus":(x-3,my),"out":(x+w+3,oy),"center":(x+w/2,y+h/2)}

    def note(self, x, y, w, h, title, lines, color=GREY, fs=6.0):
        self.box(x,y,w,h,title,color=color,fill="#FAFBFC",lw=0.75,title_size=6.8)
        max_chars=max(28,int(w*1.75))
        wrapped=[]
        for line in lines:
            wrapped.extend(textwrap.wrap(line,width=max_chars,break_long_words=False,
                                         break_on_hyphens=False) or [""])
        top=y+h-3.6
        available=max(0.8,h-4.6)
        gap=min(2.4,available/max(1,len(wrapped)-1)) if len(wrapped)>1 else 0
        for index,line in enumerate(wrapped):
            self.text(x+1.2,top-index*gap,line,fs,INK,va="top")

    def table(self, x, y, w, h, title, headers, rows, widths=None, fs=5.7):
        self.box(x,y,w,h,title,color=BLUE,fill=WHITE,lw=0.9,title_size=6.7)
        inner_y=y+h-4.2
        if widths is None: widths=[w/len(headers)]*len(headers)
        xx=x+0.7
        for head, cw in zip(headers,widths):
            self.text(xx,inner_y,head,fs,BLUE,bold=True)
            xx += cw
        self.wire([(x+0.6,inner_y-0.8),(x+w-0.6,inner_y-0.8)],color=LIGHT,lw=0.75)
        row_h=(h-5.7)/max(1,len(rows))
        for ri,row in enumerate(rows):
            yy=inner_y-1.8-ri*row_h
            xx=x+0.7
            for val,cw in zip(row,widths):
                self.text(xx,yy,str(val),fs,INK,va="center")
                xx += cw
            if ri<len(rows)-1:
                self.wire([(x+0.6,yy-row_h/2),(x+w-0.6,yy-row_h/2)],color="#E8EDF2",lw=0.45)

    def finish(self, filename, pdf):
        p=OUT/filename
        self.fig.savefig(p.with_suffix(".png"),dpi=220,facecolor="white")
        svg=p.with_suffix(".svg")
        self.fig.savefig(svg,facecolor="white")
        svg.write_text("\\n".join(line.rstrip() for line in svg.read_text().splitlines())+"\\n",encoding="utf-8")
        pdf.savefig(self.fig,facecolor="white")
        plt.close(self.fig)
        return p


def page1(pdf):
    s=Sheet("DAC-01 · STM32H743 INTERNAL DAC → ±5 V OUTPUT AFE",
            "Complete channel wiring, real H743 pins, NE5532 DIP-8 pin assignment, precision-reference divider and the shared ±9 V rails (sheet 09).",1)
    j1=s.connector(3,37.5,13,13,"J1 · H743 SIGNAL",["PA4 / DAC1_OUT1","PA5 / DAC1_OUT2","AGND"],fs=5.7)
    s.wire([j1[1],(22,47.1)])
    s.resistor_h(22,29,47.1,"R1A","1.00 kΩ")
    s.wire([(29,47.1),(34,47.1),(34,41.7)])
    op=s.opamp(37,39,10,10,"U1A","NE5532P DIP-8",3,2,1)
    s.wire([(34,41.7),op["plus"]])
    # R2 feedback and R3 reference leg.
    s.wire([op["out"],(53,44),(53,53),(48,53)])
    s.resistor_h(39,48,53,"R2A","20.0 kΩ · 1%")
    s.wire([(39,53),(34,53),(34,46.3),op["minus"]]); s.node(34,46.3)
    s.wire([(34,46.3),(34,34)])
    s.resistor_v(34,27,34,"R3A","9.85 kΩ · 0.1%",side="left")
    s.wire([(34,27),(34,24)]); s.text(34,22.5,"VREF_A +2.463 V",6.3,GOLD,ha="center",bold=True)
    # Output protection with Schottky orientation and a real external output connector.
    s.wire([op["out"],(57,44)]); s.node(57,44)
    s.resistor_h(57,64,44,"R4A","100 Ω")
    s.wire([(64,44),(69,44)]); s.node(69,44)
    # D1A: anode at OUT, cathode at +9VA. D1B: anode at -9VA, cathode at OUT.
    s.wire([(69,44),(69,50)]); s.ax.add_patch(Polygon([(68.2,48.2),(69.8,48.2),(69,47.1)],closed=True,facecolor=INK,edgecolor=INK))
    s.wire([(68.0,46.9),(70.0,46.9)],lw=1.2); s.text(71,48,"D1A BAT54 → +9VA",5.2,RED)
    s.wire([(69,44),(69,38)]); s.ax.add_patch(Polygon([(68.2,39.8),(69.8,39.8),(69,40.9)],closed=True,facecolor=INK,edgecolor=INK))
    s.wire([(68.0,41.1),(70.0,41.1)],lw=1.2); s.text(71,40,"D1B BAT54 −9VA → OUT",5.2,RED)
    s.text(69,51,"+9VA",5.8,GREEN,ha="center",bold=True); s.text(69,36.5,"−9VA",5.8,GREEN,ha="center",bold=True)
    j2=s.connector(79,36.4,17,11,"J2A · BUFFERED OUT",["OUT_A / BNC center","AGND / BNC shell"],side="left",fs=5.7)
    s.wire([(69,44),j2[1]])
    s.wire([j2[2],(76,41),(76,39)]); s.ground(76,39,"AGND / shield")
    # Shared precision reference. A compact, pin-level divider plus buffer.
    u2=s.ic(39,20,16,11,"U2","REF5025AIDR · SOIC-8",
         left=[("2","VIN +5VA"),("4","GND AGND"),("5","TRIM/NR")],
         right=[("6","VOUT +2.500V")],fs=5.2)
    s.wire([u2["2"],(36, u2["2"][1]),(36,31)]); s.text(36,32.5,"+5VA",5.5,GREEN,ha="center",bold=True)
    s.wire([u2["4"],(36,u2["4"][1]),(36,19)]); s.ground(36,19,"AGND")
    s.wire([u2["5"],(60,u2["5"][1]),(60,18)]); s.capacitor_v(60,16,18,"C2","1 µF")
    s.wire([(60,16),(60,14.5)]); s.ground(60,14.5,"AGND")
    # U2 pin 6 → R5 100 kΩ → VREF_RAW; R6 1.50 kΩ to AGND gives 2.463 V.
    s.wire([u2["6"],(65,u2["6"][1]),(65,31)])
    s.resistor_v(65,24.5,31,"R5","100 kΩ")
    s.wire([(65,24.5),(65,22.5)]); s.node(65,24.5)
    s.resistor_v(65,16.5,22.5,"R6","1.50 kΩ")
    s.wire([(65,16.5),(65,15)]); s.ground(65,15,"AGND")
    s.text(66.5,24.5,"VREF_RAW ≈ 2.463 V",5.2,GOLD)
    u3=s.ic(76,20,16,11,"U3","TLV2372 · SOIC-8",
         left=[("3","+IN A ← VREF_RAW"),("2","−IN A ← OUT1"),("4","V− AGND")],
         right=[("1","OUT A = VREF_A"),("8","V+ +5VA")],fs=5.0)
    s.wire([(65,24.5),(71,u3["3"][1]),u3["3"]])
    s.wire([u3["1"],(94,u3["1"][1]),(94,30),(72,30),(72,u3["2"][1]),u3["2"]])
    s.wire([u3["4"],(72,u3["4"][1]),(72,18.5)]); s.ground(72,18.5,"AGND")
    s.wire([u3["8"],(97,u3["8"][1]),(97,31.5)]); s.text(97,33,"+5VA",5.5,GREEN,ha="center",bold=True)
    s.text(90, u3["1"][1]+1.7,"VREF_A → R3A",5.1,BLUE,ha="center")
    # Pin map is explicit so each dual-amplifier channel can be built consistently.
    s.panel(3,16,29,14,"U1A / U1B · NE5532P DIP-8 PIN MAP",color=GOLD,fill="#FFFCF5")
    s.text(4.2,26,"U1A: 1 OUT · 2 −IN · 3 +IN",5.7)
    s.text(4.2,23.5,"U1B: 7 OUT · 6 −IN · 5 +IN",5.7)
    s.text(4.2,21,"pin 8 = +9VA · pin 4 = −9VA",5.7)
    s.text(4.2,18.5,"C1A/C1B 100nF at pins 8/4→AGND",5.5)
    # Pin/rail and transfer notes.
    s.panel(3,16,29,14,"U1A / U1B · NE5532P DIP-8 PIN MAP",color=GOLD,fill="#FFFCF5")
    s.text(4.2,26,"U1A: 1 OUT · 2 −IN · 3 +IN",5.7)
    s.text(4.2,23.5,"U1B: 7 OUT · 6 −IN · 5 +IN",5.7)
    s.text(4.2,21,"pin 8 = +9VA · pin 4 = −9VA",5.7)
    s.text(4.2,18.5,"C1A/C1B 100nF at pins 8/4→AGND",5.5)
    s.note(3,7,94,7.5,"TRANSFER / LIMITS",[
        "VOUT ≈ 3.030·VDAC − 5.000 V; 0 / 1.65 / 3.3 V → approximately −5 / 0 / +5 V. Load ≥1 kΩ; not a 50 Ω driver.",
        "Channel B repeats with U1B pins 5/6/7 and PA5. Verify clamp part orientation, op-amp headroom/stability and ±9VA rail sag before assembly."
    ],fs=5.6)
    s.finish("01_DAC_Internal_Wired.png",pdf)

def page2(pdf):
    s=Sheet("DAC-02 · MCP4922 EXTERNAL DUAL 12-BIT DAC + BIPOLAR AFE",
            "Pin-level MCP4922 path, two NE5532 output channels and a shared +5 V bias buffer. External-DAC firmware support is not claimed.",2)
    j1=s.connector(3,42,18,14,"J1 · EXTERNAL SPI ADAPTER",["SCK / 3V3 logic","SDI / MOSI","/CS","LDAC (LOW = update)","DGND"],fs=5.7)
    u1=s.ic(35,35,24,22,"U1","MCP4922-E/P · PDIP-14",
         left=[("1","VDD +5VD"),("2","NC"),("3","/CS"),("4","SCK"),("5","SDI"),("6","NC"),("7","NC")],
         right=[("14","VOUTA"),("13","VREFA"),("12","VSS AGND"),("11","VREFB"),("10","VOUTB"),("9","SHDN"),("8","LDAC")],fs=5.5)
    # External SPI pins land on the exact PDIP pin anchors.
    for jp,ip,label in ((1,"4","SCK"),(2,"5","SDI"),(3,"3","/CS"),(4,"8","LDAC")):
        end=u1[ip]; src=j1[jp]; xmid=27+((jp-1)%2)*2
        s.wire([src,(xmid,src[1]),(xmid,end[1]),end])
        s.text(xmid,end[1]+0.8,label,5.2,BLUE,ha="center")
    s.wire([u1["1"],(31, u1["1"][1]),(31,57)]); s.text(31,58,"+5VD",5.6,GREEN,ha="center",bold=True)
    s.wire([u1["9"],(65,u1["9"][1]),(65,57)]); s.text(65,58,"+5VD",5.6,GREEN,ha="center",bold=True)
    s.wire([u1["12"],(65,u1["12"][1]),(65,37)]); s.ground(65,37,"AGND")
    s.wire([u1["13"],(68,u1["13"][1]),(68,53)]); s.text(68,54,"+2.500V_REF",5.4,GOLD,ha="center")
    s.wire([u1["11"],(68,u1["11"][1]),(68,31)]); s.text(68,32,"+2.500V_REF",5.4,GOLD,ha="center")
    s.wire([u1["8"],(72,u1["8"][1]),(72,24)]); s.ground(72,24,"AGND · LDAC low")
    s.wire([u1["2"],(32,u1["2"][1])]); s.wire([u1["6"],(64,u1["6"][1])]); s.wire([u1["7"],(64,u1["7"][1])])
    s.text(29,32.3,"pins 2, 6, 7 = NC",5.0,GREY,ha="center")
    # +5 V bias derived from the same precision 2.500 V reference, U3B TLV2372.
    opb=s.opamp(53,12,8,8,"U3B","TLV2372",5,6,7)
    s.wire([(49,16.5),opb["plus"]]); s.text(49,17.8,"+2.500V_REF",5.2,GOLD,ha="right")
    s.wire([opb["out"],(66,16),(69,16)]); s.node(66,16)
    s.resistor_h(58,64,20,"R5B","10 kΩ feedback")
    s.wire([opb["out"],(66,16),(66,20),(64,20)])
    s.wire([(58,20),(55,20),(55,19.4),opb["minus"]]); s.node(55,19.4)
    s.resistor_v(55,13,19.4,"R6B","10 kΩ to AGND",side="left")
    s.wire([(55,13),(55,11)]); s.ground(55,11,"AGND")
    s.text(69,16,"+5.000V_BIAS",5.7,GREEN,bold=True)
    s.text(56,8,"U3B pins 5/6/7; pins 8/4 = +5VA/AGND",5.3,GREY,ha="center")
    # Two non-inverting level-shift/output channels. Vout = 2*Vdac - 5 V.
    opa=s.opamp(77,43,8,8,"U2A","NE5532P",3,2,1)
    s.wire([u1["14"],(64,u1["14"][1]),(64,47),(66,47)])
    s.resistor_h(66,73,47,"R1A","1 kΩ")
    s.wire([(73,47),opa["plus"]])
    s.wire([opa["out"],(86,opa["out"][1]),(86,46.5),(84,46.5)])
    s.resistor_h(82,89,52,"R2A","10 kΩ")
    s.wire([opa["out"],(91,46.5),(91,52),(89,52)])
    s.wire([(82,52),(77,52),(77,44.6),opa["minus"]]); s.node(77,44.6)
    s.resistor_v(77,37,44.6,"R3A","10 kΩ")
    s.wire([(77,37),(77,35)]); s.text(77,33.5,"+5.000V_BIAS",5.2,GREEN,ha="center")
    s.resistor_h(84,90.6,46.5,"R4A","100 Ω")
    j3a=s.connector(92,40.9,6,9,"J3A",["OUT_A / BNC center"],side="left",fs=5.2)
    s.wire([(90.6,46.5),j3a[1]])
    # Channel B is fully wired with the second amplifier half and DAC output pin 10.
    opb2=s.opamp(77,25,8,8,"U2B","NE5532P",5,6,7)
    s.wire([u1["10"],(70,u1["10"][1]),(70,29.5),(66,29.5)])
    s.resistor_h(66,73,29.5,"R1B","1 kΩ")
    s.wire([(73,29.5),opb2["plus"]])
    s.wire([opb2["out"],(86,opb2["out"][1]),(86,28.5),(84,28.5)])
    s.resistor_h(82,89,34,"R2B","10 kΩ")
    s.wire([opb2["out"],(91,28.5),(91,34),(89,34)])
    s.wire([(82,34),(77,34),(77,26.6),opb2["minus"]]); s.node(77,26.6)
    s.resistor_v(77,19,26.6,"R3B","10 kΩ")
    s.wire([(77,19),(77,17)]); s.text(77,15.5,"+5.000V_BIAS",5.2,GREEN,ha="center")
    s.resistor_h(84,90.6,28.5,"R4B","100 Ω")
    j3b=s.connector(92,22.9,6,9,"J3B",["OUT_B / BNC center"],side="left",fs=5.2)
    s.wire([(90.6,28.5),j3b[1]])
    s.note(3,7,46,16,"REFERENCE / SUPPLY / DECOUPLING",[
        "Use U2 REF5025 pin 6 (+2.500 V) from sheet 01. DAC pins 13 and 11 receive separate local 100 nF capacitors to AGND. MCP4922 pin 1=+5VD; pin 12=AGND; pin 9 SHDN pulled high; pin 8 LDAC held low.",
        "NE5532 U2A: pins 1/2/3=OUT/−/+; U2B: pins 7/6/5=OUT/−/+; pin 8=+9VA, pin 4=−9VA. Add 100 nF at each supply pair. U3B creates the +5 V bias; verify TLV2372 common-mode/output headroom on +5VA.",
        "This is a hardware design only: current firmware does not support an external DAC. J1 is an external adapter, not an MCU pin assignment; verify SPI mode/timing and hardware before connecting."
    ],fs=5.4)
    s.finish("02_DAC_External_MCP4922_Wired.png",pdf)

def page3(pdf):
    s=Sheet("ADC-01 · H743 ADC INPUT AFE · ±5 / ±15 / ±24 V SELECTABLE",
            "Complete one-channel analog path into the existing ADC pin; three divider ranges, buffer, 1.65 V level shift, optional clamp footprint, anti-alias capacitor and exact current MCU input.",3)
    j1=s.connector(3,37,12,14,"J1 · ANALOG IN",["1 VIN±","2 AGND / shield"],fs=5.8)
    s.wire([j1[1],(20,47.6)]); s.resistor_h(20,27,47.6,"RIN","1 kΩ / 0.5 W")
    s.wire([j1[2],(19,44.6),(19,42.5)]); s.ground(19,42.5,"AGND / shield")
    s.wire([(27,47.6),(31,47.6)]); s.node(31,47.6); s.text(31,49.2,"S1 common",5.7,BLUE,ha="center")
    # Range-specific precision dividers; all nodes connect to a 1-pole BBM selector.
    rows=[(57,"±24 V",931e3,61.9e3),(48,"±15 V",900e3,100e3),(39,"±5 V",700e3,300e3)]
    for yy,name,rt,rb in rows:
        s.wire([(31,47.6),(31,yy),(36,yy)])
        s.resistor_h(36,45,yy,"RT",f"{rt/1000:g} kΩ · 0.1%")
        s.wire([(45,yy),(49,yy)]); s.node(49,yy)
        s.resistor_v(49,yy-6,yy,"RB",f"{rb/1000:g} kΩ · 0.1%",side="right")
        s.wire([(49,yy-6),(49,yy-7)]); s.ground(49,yy-7,"AGND")
        s.wire([(49,yy),(56,yy)])
        s.text(56.7,yy,name,5.8,GREEN,bold=True)
    # selector common to buffer input. Draw break-before-make symbol and contacts.
    s.box(61,38,8,22,"S1 · 1P3T BBM",color=GOLD,fill="#FFFDF6",lw=1.0,title_size=6.1)
    for yy in (57,48,39):
        s.wire([(56,yy),(61,yy)])
        s.ax.add_patch(Circle((61,yy),.3,color=GOLD))
    s.wire([(61,48),(66,52)],color=RED,lw=1.4)
    s.text(68,53.5,"VDIV",5.8,BLUE,ha="center",bold=True)
    # U2A buffer using TL072 DIP8 exact input/output and supply pins.
    op=s.opamp(76,43,8,9,"U2A","TL072P",3,2,1)
    s.wire([(66,52),(71,52),(71,op["plus"][1]),op["plus"]])
    s.wire([op["out"],(88,47.5)]); s.wire([(88,47.5),(88,49.6),op["minus"]])
    s.node(88,47.5); s.text(88,51.0,"BUF_DIV",5.6,BLUE,ha="center")
    # Precision 1.65 V bias divider and equal 100 kΩ summing resistors.
    s.wire([(9,31),(9,29)]); s.rail(9,31,"+3V3A",GREEN)
    s.resistor_v(9,27,29,"R2B","1.00 kΩ")
    s.wire([(9,27),(9,25)]); s.node(9,27)
    s.resistor_v(9,23.5,27,"R3B","1.00 kΩ")
    s.wire([(9,23.5),(9,21.5)]); s.ground(9,21.5,"AGND")
    s.text(11,27,"VBIAS ≈ 1.65 V",5.2,GOLD)
    s.wire([(9,27),(18,27),(18,34),(70,34),(70,41)])
    # Level shift: mean(VDIV, 1.65 V) into a gain-of-two non-inverting stage.
    s.resistor_h(88,95,52,"R1A","100 kΩ")
    s.wire([(88,47.5),(88,52)])
    s.resistor_h(70,95,41,"R1B","100 kΩ")
    s.wire([(63,25),(67,25),(67,41),(70,41)])
    s.wire([(95,52),(97,52),(97,45),(95,45)])
    s.wire([(95,41),(97,41),(97,45)])
    s.node(97,45); s.text(96,46.3,"V+ ≈ (VDIV+1.65)/2",5.2,GREY,ha="right")
    op2=s.opamp(82,28,8,8,"U3B","TLV2372",5,6,7)
    s.wire([(97,45),(99,45),(99,27),(74,27),(74,op2["plus"][1]),op2["plus"]])
    # Rf 10 kΩ from output to − input; Rg 10 kΩ from − input to AGND gives gain 2.
    s.wire([op2["out"],(93,32),(93,38),(91,38)])
    s.resistor_h(85,91,38,"RFB","10 kΩ")
    s.wire([(85,38),(79,38),op2["minus"]]); s.node(79,38)
    s.wire([(79,op2["minus"][1]),(77,op2["minus"][1]),(77,29)])
    s.resistor_v(77,23,29,"RG","10 kΩ")
    s.wire([(77,23),(77,21)]); s.ground(77,21,"AGND")
    # Output isolation and local anti-alias capacitor at the existing MCU ADC pin.
    s.wire([op2["out"],(94,32)]); s.resistor_h(94,97,32,"RISO","47 Ω")
    s.wire([(97,32),(98,32)]); s.node(98,32)
    s.capacitor_v(98,24,32,"CAA","1 nF")
    s.wire([(98,24),(98,22)]); s.ground(98,22,"AGND")
    j2=s.connector(86,14,12,7,"J2 · H743 EXISTING ADC",["1 PA3 / ADC1_INP15"],side="left",fs=5.5)
    s.wire([(98,32),(98,17.6),j2[1]])
    s.note(3,8,80,11,"RANGE / GAIN / MCU CONSTRAINTS",[
        "S1 is break-before-make and must change only with acquisition stopped. ±24/±15/±5 divider nodes are about ±1.50 V; level shift gives VADC = VDIV + 1.650 V = 0.15..3.15 V nominal. Use precision, voltage-rated resistors and matched divider layouts.",
        "U2A TL072P DIP-8: pins3/2/1 (+/−/OUT), 8=+9VA, 4=−9VA. U3 TLV2372 SOIC-8: A pins3/2/1; B pins5/6/7; pin8=+3V3A, pin4=AGND. Add 100nF at each supply pair. PA6/ADC2_INP3 and PF7/ADC3_INP3 repeat the same front end.",
        "RISO 47Ω + CAA 1nF are local at the MCU pin. Add low-leakage rail clamps only after verifying clamp current and ADC absolute maximum. No new H743 pins, desoldering or core-board rework."
    ],fs=5.6)
    s.finish("03_ADC_Internal_H743_Wired.png",pdf)


def page4(pdf):
    s=Sheet("ADC-02 · AD7606B 64-LEAD PIN MAP · POWER / DIGITAL / ANALOG",
            "AD7606B Rev.B pin-by-pin host interface. The external FPGA/capture-controller connector is explicit; no unverified H743 GPIO is assigned.",4)
    # central 64-pin package representation
    s.box(40,27,20,29,"U1 · AD7606B\nLQFP-64\n16-bit · 8 simultaneous channels",color=BLUE,fill="#F7FAFC",lw=1.25)
    s.text(50,42,"Analog inputs\npins 49–64",7,INK,ha="center")
    s.text(50,37,"16-bit bus\npins 16–33",7,INK,ha="center")
    s.text(50,32,"REF / power\npins 1–15, 34–48",6.5,INK,ha="center")
    # Input connector and channels.
    s.connector(3,39,15,17,"J1 · 8× ANALOG INPUT",["1 V1","2 V1GND","3 V2","4 V2GND","5 V3","6 V3GND","7 V4","8 V4GND","9..16 V5..V8 / GND"],fs=5.5)
    s.wire([(18,52),(26,52),(26,51),(40,51)]); s.text(26,53.3,"V1..V8",5.8,GREEN,ha="center")
    s.wire([(18,49),(28,49),(28,49.2),(40,49.2)]); s.text(28,50.3,"VxGND → AGND star",5.5,GREY,ha="center")
    # Parallel data and control connectors, controller not H743.
    s.connector(77,39,19,18,"J2 · FPGA / CAPTURE BUS",["1..16 DB0..DB15","17 CONVST","18 BUSY","19 RD","20 CS","21 RESET","22 FRSTDATA","23 WR","24 +3V3IO","25 GND"],side="left",fs=5.5)
    s.wire([(60,48),(70,48),(70,52),(77,52)]); s.text(69,53.3,"16-bit parallel data",5.8,BLUE,ha="center")
    s.wire([(60,43),(72,43),(72,46),(77,46)]); s.text(71,44.5,"CONVST / BUSY / RD / CS",5.5,BLUE,ha="center")
    s.wire([(60,38),(74,38),(74,40),(77,40)]); s.text(73,41.4,"RESET / FRSTDATA / WR",5.5,BLUE,ha="center")
    # Pin assignment table split into readable groups.
    pwr=[("1","AVCC +5VA"),("2","AGND"),("3","OS0 GND"),("4","OS1 GND"),("5","OS2 GND"),("6","PAR/SER GND"),("7","STBY +3V3IO"),("8","RANGE ↔ S1"),("9","CONVST ← TIMER"),("10","WR → +3V3IO"),("11","RESET active HIGH"),("12","RD/SCLK ← HOST"),("13","CS ← HOST"),("14","BUSY → HOST"),("15","FRSTDATA → HOST")]
    data=[("16","DB0"),("17","DB1"),("18","DB2"),("19","DB3"),("20","DB4"),("21","DB5"),("22","DB6"),("23","VDRIVE +3V3IO"),("24","DB7/DOUTA"),("25","DB8/DOUTB"),("26","AGND"),("27","DB9/DOUTC"),("28","DB10/DOUTD"),("29","DB11/SDI"),("30–33","DB12–DB15")]
    ref=[("34","REF SELECT → +3V3IO"),("35","AGND"),("36","REGCAPA 1µF→AGND"),("37–38","AVCC +5VA"),("39","REGCAPB 1µF→AGND"),("40","AGND"),("41","REFIN/REFOUT 100nF→REFGND"),("42,43,46","REFGND→AGND"),("44,45","REFCAPA/B joined + 10µF→AGND"),("47","AGND"),("48","AVCC +5VA"),("49/50","V1 / V1GND"),("51/52","V2 / V2GND"),("53–64","V3..V8 / GND pairs")]
    s.table(3,9,29,25,"PINS 1–15 · POWER / CONTROL",["PIN","NET / CONNECTION"],pwr,widths=[5,22],fs=5.35)
    s.table(35.5,9,29,25,"PINS 16–33 · PARALLEL BUS",["PIN","NET / CONNECTION"],data,widths=[6,21],fs=5.35)
    s.table(68,9,29,25,"PINS 34–64 · REF / INPUTS",["PIN","NET / CONNECTION"],ref,widths=[7,21],fs=5.2)
    s.text(3,7,"Source of pin grouping: AD7606B Rev.B datasheet; verify exact land pattern and package orientation before layout.",5.6,RED)
    s.finish("04_ADC_External_AD7606B_PinMap.png",pdf)


def page5(pdf):
    s=Sheet("ADC-02B · AD7606B INPUT FRONT-END · ±5 / ±15 / ±24 V",
            "One ADC channel shown in full. 1P3T break-before-make selection controls both the attenuator path and hardware RANGE pin; input never relies on the ADC clamp for ±24 V.",5)
    j1=s.connector(3,35,13,14,"J1 · FIELD INPUT",["1 VIN ±24V max design","2 V1GND / AGND"],fs=5.7)
    s.wire([j1[1],(20,45.6)]); s.resistor_h(20,27,45.6,"RIN","1 kΩ / 0.5 W")
    s.wire([j1[2],(18,42.6),(18,40.5)]); s.ground(18,40.5,"AGND")
    s.wire([(27,45.6),(31,45.6)]); s.node(31,45.6); s.text(31,47.3,"RANGE_COMMON",5.4,BLUE,ha="center")
    # Three source-selection branches, preserving actual resistor pairs.
    branches=[(55,"±15 V",300,680,"±9.99 V loaded"),(44,"±24 V",560,432,"±9.97 V loaded"),(33,"±5 V",0,0,"direct ±5 V")]
    for yy,mode,topk,botk,desc in branches:
        s.wire([(31,45.6),(31,yy),(35,yy)])
        if topk:
            s.resistor_h(35,43,yy,"RT",f"{topk} kΩ")
            s.wire([(43,yy),(48,yy)]); s.node(48,yy)
            s.resistor_v(48,yy-5,yy,"RB",f"{botk} kΩ")
            s.wire([(48,yy-5),(48,yy-6)]); s.ground(48,yy-6,"AGND")
        else:
            s.wire([(35,yy),(48,yy)]); s.node(48,yy)
        s.wire([(48,yy),(57,yy)]); s.text(57.5,yy,desc,5.5,GREEN)
    s.box(62,31,9,27,"S1 · BBM\n1P3T\nANALOG RANGE",color=GOLD,fill="#FFFDF6",lw=1.0,title_size=6.0)
    for yy in (55,44,33):
        s.wire([(57,yy),(62,yy)])
        s.ax.add_patch(Circle((62,yy),.28,color=GOLD))
    # AD7606B exact input pins 49 and 50 for channel 1.
    u1=s.ic(77,38,14,18,"U1 · AD7606B","LQFP-64 · CHANNEL 1",
         left=[("49","V1 / ADC_INx"),("50","V1GND / AGND")],
         right=[("8","RANGE ← S1B"),("41","REFIN/REFOUT"),("23","VDRIVE +3V3IO")],fs=5.7)
    # Main selected analog node lands on AD7606B pin 49; pin 50 is analog ground.
    s.wire([(62,44),(68,49),(72,49),(72,u1["49"][1]),u1["49"]],color=RED,lw=1.25)
    s.text(73.5,u1["49"][1]+1.4,"ADC_INx",5.8,BLUE,ha="center",bold=True)
    s.wire([u1["50"],(71,u1["50"][1]),(71,46.5)]); s.ground(71,46.5,"AGND")
    s.wire([u1["41"],(96,u1["41"][1])]); s.capacitor_v(96,46.9,u1["41"][1],"CREF","100 nF")
    s.wire([(96,46.9),(96,45.5)]); s.ground(96,45.5,"REFGND → AGND")
    s.wire([u1["23"],(96,u1["23"][1]),(96,43)]); s.text(96,42,"+3V3IO",5.3,GREEN,ha="center")
    # Ganged switch pole B: high for ±15/±24 V, low for direct ±5 V.
    s.box(77,18,17,12,"S1B · GANGED RANGE",color=GOLD,fill="#FFFDF6",lw=0.9,title_size=5.8)
    s.wire([(78,27),(82,27)]); s.rail(78,27,"+3V3IO",GREEN,direction="up")
    s.wire([(78,24),(82,24)]); s.wire([(78,24),(78,27)])
    s.wire([(78,21),(82,21)]); s.ground(78,21,"AGND")
    s.wire([(86,24),(91,24),(96,24),(96,u1["8"][1]),u1["8"]],color=RED,lw=1.0)
    s.text(85,20,"±15/±24=HIGH · ±5=LOW",5.1,BLUE,ha="center")
    s.note(3,9,67,14,"LOADED DIVIDER CALCULATION / SWITCH SAFETY",[
        "AD7606B input impedance is modeled as 5 MΩ: ±15 V: Rtop 300 kΩ; Rbottom 680 kΩ || 5 MΩ ≈ 598.6 kΩ; resulting input is about ±9.99 V. ±24 V: 560 kΩ / (432 kΩ || 5 MΩ ≈ 397.7 kΩ) → about ±9.97 V.",
        "For ±5 V, use the direct path and RANGE=LOW. For ±15/±24 V, RANGE=HIGH. S1 must be a mechanically break-before-make device and may move only while conversion is stopped; allow settling after range changes.",
        "The divider calculations are design candidates, not validated protection ratings. Confirm resistor voltage rating, leakage, RC settling, clamp current, input common-mode and full datasheet limits. Bring parallel pins only to the future capture controller, never unverified H743 GPIO."
    ],fs=5.7)
    s.finish("05_ADC_External_AD7606B_AFE.png",pdf)


def page6(pdf):
    s=Sheet("DIO-01 · SEVEN PROTECTED DIGITAL INPUTS · PORT H ONLY",
            "One lane fully shown with selectable 3.3/5 V or 12/24 V conditioning, two Schmitt inverters, real 74HC14 pin numbers, and the approved PH8/PH9/PH11..PH15 map.",6)
    j1=s.connector(3,39,12,14,"J1 · FIELD INPUT",["1 Dn signal","2 DGND reference"],fs=5.7)
    # Range branches: LOW accepts 3.3/5 V through a limiter; HIGH divides 0..12/24 V.
    s.wire([j1[1],(19,49.6)]); s.node(19,49.6); s.text(19,51.2,"VIN_Dn",5.5,BLUE,ha="center")
    s.wire([j1[2],(18,46.6),(18,44.5)]); s.ground(18,44.5,"DGND")
    s.wire([(19,49.6),(19,53),(22,53)]); s.resistor_h(22,30,53,"R1L","10 kΩ / 0.5 W")
    s.wire([(30,53),(34,53)]); s.node(34,53); s.text(34,55,"LOW_NODE",5.2,GREEN,ha="center")
    s.wire([(19,49.6),(19,34),(22,34)]); s.resistor_h(22,30,34,"R1H","27 kΩ / 0.1%")
    s.wire([(30,34),(34,34)]); s.node(34,34); s.text(34,36,"HIGH_NODE",5.2,GREEN,ha="center")
    s.resistor_v(34,27,34,"R2H","10 kΩ / 0.1%")
    s.wire([(34,27),(34,25)]); s.ground(34,25,"DGND")
    s.wire([(34,34),(39,34)]); s.resistor_h(39,45,34,"R3H","1 kΩ")
    # Schmitt-side clamp and selector.
    s.box(48,31,8,25,"S1 · BBM\nLOW / HIGH",color=GOLD,fill="#FFFDF6",lw=1.0,title_size=6.0)
    s.wire([(34,53),(48,53)]); s.wire([(45,34),(48,34)])
    s.ax.add_patch(Circle((48,53),.27,color=GOLD)); s.ax.add_patch(Circle((48,34),.27,color=GOLD))
    # Selected node goes through dual Schottky clamps to +3V3 and DGND.
    s.wire([(48,43.5),(53,50.9),(59,50.9)],color=RED,lw=1.3)
    s.wire([(59,50.9),(59,54.5)]); s.text(60,54.5,"D2 BAV99 → +3V3/DGND",5.0,RED)
    s.wire([(59,50.9),(59,48.2)]); s.ground(59,48.2,"DGND")
    s.wire([(59,50.9),(61.7,50.9)])
    # Two real HC14 gates, with exact physical signal and supply pins.
    u1a=s.ic(64,38,12,16,"U1A","74HC14 · DIP-14",
         left=[("1","A ← SCHMITT_IN"),("7","GND DGND")],
         right=[("2","Y → gate 2"),("14","VCC +3V3")],fs=5.4)
    u1b=s.ic(80,38,12,16,"U1B","74HC14 · DIP-14",
         left=[("3","A ← U1A pin2"),("7","GND DGND")],
         right=[("4","Y → PHx"),("14","VCC +3V3")],fs=5.4)
    s.wire([(78.3,50.9),u1b["3"]])
    s.wire([u1a["7"],(60.5,u1a["7"][1]),(60.5,45.8)]); s.ground(60.5,45.8,"DGND")
    s.wire([u1b["7"],(77,u1b["7"][1]),(77,45.8)]); s.ground(77,45.8,"DGND")
    s.wire([u1a["14"],(78.3,u1a["14"][1]),(78.3,55.5)]); s.text(78.3,57,"+3V3",5.4,GREEN,ha="center")
    s.wire([u1b["14"],(95,u1b["14"][1]),(95,55.5)]); s.text(95,57,"+3V3",5.4,GREEN,ha="center")
    s.wire([u1b["4"],(94.3,u1b["4"][1])]); s.resistor_h(94.3,97, u1b["4"][1],"R4","100 Ω")
    s.text(97, u1b["4"][1]+1.8,"PHx",5.8,BLUE,ha="center",bold=True)
    # Exact seven-channel map.
    mapping=[("D0","PH8","U1A/B"),("D1","PH9","U1C/D"),("D2","PH11","U1E/F"),("D3","PH12","U2A/B"),("D4","PH13","U2C/D"),("D5","PH14","U2E/F"),("D6","PH15","U3A/B")]
    s.table(3,10,46,16,"APPROVED H743 LOGIC-ANALYZER LANES",["LANE","MCU PIN","HC14 GATES"],mapping,widths=[10,13,21],fs=5.6)
    s.note(52,9,45,16,"FAULT / THERMAL LIMITS",[
        "LOW range is for 3.3/5 V logic only, through 10 kΩ and external rail clamps. Do not leave the 0..24 V input in LOW mode; seven-channel thermal and clamp-current limits require bench verification.",
        "HIGH range is 27 kΩ / 10 kΩ: 12 V gives about 3.24 V; 24 V is limited by the BAV99 clamp to +3V3. R3H=1 kΩ limits clamp current. S1 is break-before-make; never switch live. HC14 at 3.3 V does not guarantee 1.8 V logic thresholds.",
        "Use 3× 74HC14 DIP-14 for seven lanes, 100 nF per IC at pins14/7. PH10 and all Port D pins remain excluded. Not isolated, mains-rated or surge-certified."
    ],fs=5.7)
    s.finish("06_Digital_Input_Wired.png",pdf)


def page7(pdf):
    s=Sheet("DIO-02 · FOUR-CHANNEL DIGITAL OUTPUT · 3.3 V / 5 V SELECTABLE",
            "Separate logic-level buffer paths feed a break-before-make selector; the output cannot parallel two push-pull drivers. Pin-level buffer and board slot map included.",7)
    j1=s.connector(3,42,14,13,"J1 · ENF_PWM BOARD",["1 PWM SLOT 0..3","2 DGND"],fs=5.7)
    s.node(23,51.6); s.wire([j1[1],(23,51.6)])
    s.wire([j1[2],(19,48.6),(19,46.5)]); s.ground(19,46.5,"DGND")
    u1=s.ic(29,47,20,14,"U1","SN74LVC245A · VCC=3V3",
         left=[("2","A1 ← PWM"),("1","DIR=HIGH"),("19","/OE_N"),("10","GND DGND")],
         right=[("18","B1 → S1.1"),("20","VCC +3V3"),("3..5","A2..A4 repeat"),("15..17","B2..B4 repeat")],fs=5.2)
    u2=s.ic(29,29,20,14,"U2","SN74HCT245 · VCC=5V",
         left=[("2","A1 ← PWM"),("1","DIR=HIGH"),("19","/OE_N"),("10","GND DGND")],
         right=[("18","B1 → S1.2"),("20","VCC +5V"),("3..5","A2..A4 repeat"),("15..17","B2..B4 repeat")],fs=5.2)
    # Fanout to each exact A1 signal pin; control/power pins are wired separately.
    s.wire([(23,51.6),(25,51.6),(25,u1["2"][1]),u1["2"]])
    s.wire([(23,51.6),(24,51.6),(24,u2["2"][1]),u2["2"]])
    for ic,rail_name in ((u1,"+3V3"),(u2,"+5V")):
        s.wire([ic["1"],(ic["1"][0]-1,ic["1"][1]),(ic["1"][0]-1,ic["1"][1]+2)])
        s.text(ic["1"][0]-1,ic["1"][1]+3.1,rail_name,5.2,GREEN,ha="center")
        s.wire([ic["20"],(54,ic["20"][1]),(54,ic["20"][1]+2)])
        s.text(54,ic["20"][1]+3.1,rail_name,5.2,GREEN,ha="center")
        s.wire([ic["10"],(ic["10"][0]-1,ic["10"][1]),(ic["10"][0]-1,ic["10"][1]-1)])
        s.ground(ic["10"][0]-1,ic["10"][1]-1,"DGND")
        s.resistor_v(ic["19"][0]-1,ic["19"][1],ic["19"][1]+3,"RPU","10 kΩ")
        s.wire([(ic["19"][0]-1,ic["19"][1]+3),(ic["19"][0]-1,ic["19"][1]+4)])
        s.text(ic["19"][0]-1,ic["19"][1]+5,rail_name,5.0,GREEN,ha="center")
    s.text(25,34,"/OE_N active LOW; add approved enable control",5.0,BLUE,ha="center")
    # A break-before-make selector chooses one buffer output at a time.
    s.box(58,39,9,14,"S1 · 1P2T\nBBM",color=GOLD,fill="#FFFDF6",lw=1.0,title_size=6.0)
    s.wire([u1["18"],(54,u1["18"][1]),(54,54),(58,54)])
    s.wire([u2["18"],(54,u2["18"][1]),(54,39.9),(58,39.9)])
    s.ax.add_patch(Circle((58,54),.27,color=GOLD)); s.ax.add_patch(Circle((58,39.9),.27,color=GOLD))
    s.wire([(63,46.5),(58,53.7)],color=RED,lw=1.3)
    s.wire([(58,46.5),(63,46.5)],color=RED,lw=1.3)
    s.resistor_h(67,75,46.5,"R1","33–68 Ω")
    j2=s.connector(87,37.4,10,12,"J2 · LOGIC",["1 DOUT0","2 DGND"],side="left",fs=5.6)
    s.wire([(63,46.5),(67,46.5)]); s.wire([(75,46.5),(j2[1][0],46.5)])
    s.wire([j2[2],(85,43),(85,41)]); s.ground(85,41,"DGND")
    # 4-line mapping from current firmware, explicitly marked not a new assignment.
    rows=[("0","TIM1_CH1","PA8"),("1","TIM1_CH2N","PB14"),("2","TIM1_CH3N","PB1"),("3","TIM12_CH2","PB15"),("4","TIM16_CH1","PB8"),("5","TIM17_CH1","PB9"),("6","TIM17_CH1N","PB7"),("7","TIM5_CH1 legacy","PH10")]
    s.table(3,9,50,20,"CURRENT ENF_PWM_BOARD SLOT MAP · NOT PIN-REASSIGNMENT APPROVAL",["SLOT","TIMER / CHANNEL","CURRENT PIN"],rows,widths=[8,23,17],fs=5.5)
    s.note(56,9,41,20,"ELECTRICAL LIMITS / RESET STATE",[
        "Four independent lanes are repeated from the shown circuit. U1: pin20=+3V3, pin10=DGND, pin1=HIGH, pin19=/OE pull-up to +3V3, A1 pin2, B1 pin18. U2 same pin numbers with +5V.",
        "S1 is break-before-make: position 1 selects U1 B1 (3.3 V); position 2 selects U2 B1 (5 V). Never tie outputs together. Both /OE lines default HIGH (disabled) at reset.",
        "Target logic load ≤6 mA/line. Verify exact part suffix, VIH/VIL, decoupling, connector grounds, board header ownership and output polarity. This is not a motor/actuator power stage."
    ],fs=5.65)
    s.finish("07_Digital_Output_Wired.png",pdf)


def page8(pdf):
    s=Sheet("DIO-03 · DISARMED LOW-SIDE LOAD DRIVER · TC4427A + IRLZ44N",
            "Current-limited external load stage, separate from logic outputs. Every active pin, MOSFET package pin, fuse and flyback-diode direction is labelled.",8)
    j1=s.connector(3,47,13,12,"J1 · SAFE CONTROL",["1 LOAD_EN (future approved)","2 PGND"],fs=5.5)
    s.wire([j1[1],(20,55.6)]); s.resistor_h(20,27,55.6,"R1","100 Ω")
    s.wire([(27,55.6),(31,55.6)]); s.node(31,55.6); s.text(31,57,"EN_SAFE",5.4,GREEN,ha="center")
    s.wire([j1[2],(18,52.6),(18,50.5)]); s.ground(18,50.5,"PGND")
    s.resistor_v(31,49.5,55.6,"R2","10 kΩ pull-down")
    s.wire([(31,49.5),(31,47.5)]); s.ground(31,47.5,"PGND")
    # Driver IC exact PDIP-8 pinout.
    u1=s.ic(38,40,24,17,"U1","TC4427A · PDIP-8",
         left=[("2","IN_A ← EN_SAFE"),("3","GND → PGND"),("4","IN_B → PGND"),("1","NC")],
         right=[("7","OUT_A → R3"),("6","VDD +12V_DRV"),("5","OUT_B open"),("8","NC")],fs=5.5)
    s.wire([(31,55.6),(35,u1["2"][1]),u1["2"]])
    s.wire([u1["3"],(34.7,u1["3"][1]),(34.7,49)]); s.ground(34.7,49,"PGND")
    s.wire([u1["4"],(34.7,u1["4"][1]),(34.7,45.5)]); s.ground(34.7,45.5,"PGND · unused channel OFF")
    s.wire([u1["6"],(66,u1["6"][1]),(66,54.5)]); s.text(66,56,"+12V_DRV",5.5,GREEN,ha="center",bold=True)
    s.wire([(66,u1["6"][1]),(69,u1["6"][1])]); s.capacitor_v(69,u1["6"][1]-2, u1["6"][1],"C1","100 nF")
    s.wire([(69,u1["6"][1]-2),(69,47.8)]); s.ground(69,47.8,"PGND")
    # OUT_A -> gate resistor -> Q1 gate. Unused OUT_B remains open.
    q1=s.ic(77,39,18,16,"Q1","IRLZ44N · TO-220",
         left=[("1","GATE"),("2","DRAIN / TAB"),("3","SOURCE")],fs=5.6,fill="#FFFDF6")
    s.wire([u1["7"],(66,u1["7"][1]),(66,53.9)])
    s.resistor_h(66,73,53.9,"R3","22 Ω")
    s.wire([(73,53.9),(q1["1"][0],53.9),q1["1"]]); s.node(q1["1"][0],q1["1"][1])
    s.resistor_v(80,q1["3"][1],q1["1"][1],"R4","100 kΩ G-S")
    s.wire([q1["1"],(80,q1["1"][1])]); s.wire([q1["3"],(80,q1["3"][1])])
    s.wire([q1["3"],(q1["3"][0],43.7)]); s.ground(q1["3"][0],43.7,"PGND")
    # Fused load supply, low-side drain path and flyback diode.
    j2=s.connector(3,22,18,14,"J2 · LOAD SUPPLY",["1 +5..24V_FUSED","2 PGND"],fs=5.7)
    s.wire([j2[1],(26,j2[1][1])]); s.resistor_h(26,34,j2[1][1],"F1","≤1 A fuse")
    s.wire([(34,j2[1][1]),(56,j2[1][1])]); s.text(47,j2[1][1]+1.5,"LOAD+",5.7,GREEN,ha="center",bold=True)
    s.box(47,26,18,8,"M1 · EXTERNAL LOAD",color=GREEN,fill="#F8FCF9",lw=1.0,title_size=6.2)
    s.wire([(56,34),(56,j2[1][1])])
    s.wire([(56,26),(70,26),(70,q1["2"][1]),q1["2"]])
    s.wire([j2[2],(22,j2[2][1]),(22,27)]); s.ground(22,27,"PGND")
    # D1 is across the load: cathode to LOAD+, anode to Q1 drain.
    s.wire([(62,j2[1][1]),(62,35.8)])
    s.ax.add_patch(Polygon([(61.1,33.3),(62.9,33.3),(62,34.5)],closed=True,facecolor=INK,edgecolor=INK))
    s.wire([(61,35.8),(63,35.8)],lw=1.2); s.wire([(62,33.3),(62,26),(70,26)])
    s.text(63.5,38,"D1 SS34 · K→LOAD+, A→DRAIN",5.1,RED)
    s.note(3,7,94,10,"SAFETY / POWER SEQUENCING",[
        "LOAD_EN is intentionally not assigned to any MCU pin; approve ownership, arming interlock and safe reset behavior before connection. R2 holds the driver input LOW and R4 holds MOSFET gate at source. U1 pin6 requires +12V_DRV and local 100nF + 1µF bypass to pin3 PGND.",
        "Q1 pin1=G, pin2=D/tab, pin3=S. F1 is selected to the real load and wiring; prototype ceiling ≤1 A with an isolated current-limited supply and dummy load. D1 cathode faces LOAD+, anode faces DRAIN. Verify MOSFET VGS/SOA/thermal and inductive energy; no mains/unknown wiring.",
        "Logic-level buffers on sheet 07 never carry load current. External board only; no core-board rework, desoldering or unapproved pin reassignment."
    ],fs=5.7)
    s.finish("08_Digital_Load_Driver_Wired.png",pdf)


def page9(pdf):
    s=Sheet("PWR-01 · ISOLATED +5 V INPUT → +9VA / −9VA OP-AMP RAILS",
            "Negative and positive analog rails are generated on the removable front-end board. The MCU/USB supply is not used as the power source; a single controlled analog-ground tie is shown.",9)
    j1=s.connector(3,44,15,14,"J1 · EXTERNAL POWER",["1 +5V_ISO","2 ISO_RETURN"],fs=5.8)
    s.text(21,56.5,"+5 V isolated adapter",5.8,GREEN,ha="center")
    # Function-labelled isolated module terminals. Exact package pin numbering is variant-specific.
    u1=s.ic(34,36,30,20,"U1","NMH0509SC · ISOLATED DC/DC · ±9 V",
         left=[("VIN+","+5V_ISO"),("VIN−","ISO_RETURN")],
         right=[("VOUT+","+9VA"),("COM","AGND STAR"),("VOUT−","−9VA")],fs=5.8,fill="#F6FAFF")
    s.wire([j1[1],(26,j1[1][1]),(26,u1["VIN+"][1]),u1["VIN+"]])
    s.wire([j1[2],(26,j1[2][1]),(26,u1["VIN−"][1]),u1["VIN−"]])
    s.capacitor_v(26,u1["VIN−"][1],j1[1][1],"C1","10 µF",polarized=True)
    # Output rails and local bypass: separate +9VA/AGND and −9VA/AGND capacitors.
    pos=u1["VOUT+"]; com=u1["COM"]; neg=u1["VOUT−"]
    s.wire([pos,(70,pos[1]),(81,pos[1])]); s.text(68,54.5,"+9VA",6.1,GREEN,bold=True)
    s.wire([com,(76,com[1]),(76,48.2)]); s.ground(76,48.2,"AGND STAR")
    s.wire([com,(70,com[1])]); s.capacitor_v(70,com[1],pos[1],"C2","100 nF")
    s.wire([neg,(73,neg[1]),(81,neg[1])]); s.text(68,44.8,"−9VA",6.1,GREEN,bold=True)
    s.wire([com,(73,com[1])]); s.capacitor_v(73,neg[1],com[1],"C3","100 nF")
    # Additional differential bypass across the rails.
    s.wire([pos,(77,pos[1])]); s.capacitor_v(77,neg[1],pos[1],"C4","100 nF")
    s.wire([neg,(77,neg[1])])
    # Separate rail feeds terminate at net labels so no wire crosses explanatory text.
    s.text(82,55,"NE5532P DIP-8",5.8,INK,bold=True)
    s.text(82,52.5,"pin 8 ← +9VA",5.7,GREEN)
    s.text(82,50,"pin 4 ← −9VA",5.7,GREEN)
    s.text(82,47.5,"pins 1/2/3 = OUT/−/+ A",5.3,INK)
    s.text(82,45,"pins 7/6/5 = OUT/−/+ B",5.3,INK)
    s.text(82,42.5,"100 nF at each supply pair",5.4,INK)
    s.text(80,53.4,"+9VA →",5.6,GREEN,ha="right")
    s.text(80,47.4,"−9VA →",5.6,GREEN,ha="right")
    # Isolation/star-ground topology; deliberately no ground loop at input.
    s.panel(3,18,44,18,"GROUNDING / CONNECTION TO THE EXISTING H743 ANALOG SIGNAL",color=GOLD,fill="#FFFCF5")
    s.text(4.3,31,"U1 VOUT+ = +9VA; U1 COM = analog star AGND; U1 VOUT− = −9VA.",6.0)
    s.text(4.3,28,"Only the isolated converter output COM is tied to AGND, at this single star point.",5.8)
    s.text(4.3,25,"J1 ISO_RETURN remains isolated from AGND; do not bridge the two sides elsewhere.",5.8)
    s.text(4.3,22,"Tie H743 DAC signal return to analog AGND once at J2 signal connector, if/when approved.",5.6)
    s.text(4.3,19.5,"No power from USB / MCU 3V3. Use certified, current-limited isolated 5V supply.",5.6,RED)
    s.table(51,17,45,19,"MODULE SELECTION / VALIDATION GATE",["ITEM","REQUIREMENT"],[
        ("Module","NMH0509SC function-labelled ±9 V, isolated input/output"),
        ("Power","≤1 W total output rating; derate for temperature / airflow"),
        ("Footprint","Use exact vendor land pattern/pin numbering for suffix; verify before PCB"),
        ("Load","Sum both op-amp rail currents + signal load; do not infer 100 mA/rail"),
        ("Bench","No MCU connection: verify +9VA, AGND, −9VA, ripple, startup and load sag")
    ],widths=[10,34],fs=5.3)
    s.note(3,7,94,8,"IMPORTANT LIMIT",[
        "This drawing provides the missing negative-bias architecture: an isolated ±9 V DC/DC module powered from a separate +5 V source. It does not imply that an external DAC or ADC is supported by current firmware. NMH0509SC is a candidate module only; local stock and exact package-pin numbering were not verified in this round. Check its datasheet, per-rail current derating, ripple, isolation rating, startup and the NE5532/TL072 load before purchase or assembly."
    ],fs=5.7)
    s.finish("09_Analog_Rails_NMH0509SC.png",pdf)


def main():
    pages=[page1,page2,page3,page4,page5,page6,page7,page8,page9]
    pdf_path=OUT/"R191_PinLevel_Circuit_Schematics.pdf"
    with PdfPages(pdf_path) as pdf:
        for draw in pages:
            draw(pdf)
    print(f"Generated {pdf_path} ({pdf_path.stat().st_size} bytes, {len(pages)} pages)")


if __name__ == "__main__":
    main()
