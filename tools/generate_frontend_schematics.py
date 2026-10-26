#!/usr/bin/env python3
"""Generate clear, editable-source PNG concept schematics for the four ENF front-end stages.

These are engineering design sheets, not fabrication-ready CAD/netlists. Component values,
range switches and protection paths are also specified in docs/ANALOG_DIGITAL_FRONTEND_R190.md.
"""
import os
import textwrap
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.patches import FancyBboxPatch, Rectangle, FancyArrowPatch, Circle
from PIL import Image

OUT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "docs", "schematics"))
NAVY = "#11243A"
BLUE = "#1769AA"
TEAL = "#087E8B"
GREEN = "#13805B"
AMBER = "#B86E00"
PURPLE = "#6741A5"
RED = "#B83B45"
INK = "#172435"
MUTED = "#536579"
PAPER = "#FBFCFE"
PALE_BLUE = "#EAF3FB"
PALE_GREEN = "#E9F6F0"
PALE_AMBER = "#FFF4DF"
PALE_PURPLE = "#F1ECF8"
PALE_RED = "#FCEDEF"
LINE = "#718096"


def sheet(title, subtitle, num):
    fig, ax = plt.subplots(figsize=(16, 10), dpi=180)
    fig.patch.set_facecolor(PAPER)
    ax.set_facecolor(PAPER)
    ax.set_xlim(0, 160)
    ax.set_ylim(0, 100)
    ax.axis("off")
    ax.add_patch(Rectangle((1, 1), 158, 98, fill=False, edgecolor=NAVY, linewidth=1.6))
    ax.add_patch(Rectangle((2, 2), 156, 96, fill=False, edgecolor="#8795A5", linewidth=.55))
    ax.add_patch(Rectangle((2, 91), 156, 7, color=NAVY, zorder=0))
    ax.text(5, 95.3, title, color="white", fontsize=13.0, weight="bold", va="center", family="DejaVu Sans")
    ax.text(5, 92.7, subtitle, color="#C8DDF0", fontsize=8.8, va="center", family="DejaVu Sans")
    ax.text(155, 95, f"ENF H743 • R190 • SHEET {num}/5", ha="right", va="center", color="#A7F3D0", fontsize=8.4, weight="bold", family="DejaVu Sans Mono")
    ax.text(5, 3.4, "DESIGN STUDY — validate with SPICE, datasheets and current-limited bench tests before PCB fabrication.", color=MUTED, fontsize=7.6, va="center")
    return fig, ax


def card(ax, x, y, w, h, title, body, color=BLUE, fill=PALE_BLUE, title_size=9.3, body_size=7.4, align="center"):
    p = FancyBboxPatch((x, y), w, h, boxstyle="round,pad=0.35,rounding_size=1.2", facecolor=fill, edgecolor=color, linewidth=1.5)
    ax.add_patch(p)
    ha = align
    tx = x + w / 2 if ha == "center" else x + 1.8
    ax.text(tx, y + h - 1.8, title, ha=ha, va="top", color=INK, fontsize=title_size, weight="bold", family="DejaVu Sans")
    if isinstance(body, str): body = body.split("\n")
    wrap_chars = max(20, int(w * (0.84 if body_size >= 7.2 else 0.93)))
    wrapped = []
    for item in body:
        chunks = textwrap.wrap(str(item), width=wrap_chars, break_long_words=False, break_on_hyphens=False)
        wrapped.extend(chunks if chunks else [""])
    step = min(2.35, (h - 4.1) / max(1, len(wrapped)))
    ty = y + h - 4.2
    for line in wrapped:
        ax.text(tx, ty, line, ha=ha, va="top", color=MUTED, fontsize=body_size, family="DejaVu Sans")
        ty -= step
    return p


def arrow(ax, a, b, label=None, color=LINE, lw=1.6, style="-|>"):
    ax.add_patch(FancyArrowPatch(a, b, arrowstyle=style, mutation_scale=12, color=color, linewidth=lw))
    if label:
        ax.text((a[0]+b[0])/2, (a[1]+b[1])/2+1.3, label, ha="center", va="bottom", color=color, fontsize=7.1, weight="bold")


def line(ax, pts, color=LINE, lw=1.5, ls="-"):
    ax.plot([p[0] for p in pts], [p[1] for p in pts], color=color, lw=lw, ls=ls, solid_capstyle="round")


def node(ax, x, y, color=INK):
    ax.add_patch(Circle((x, y), .55, facecolor=color, edgecolor=color))


def note(ax, x, y, w, h, title, lines, color=AMBER, fill=PALE_AMBER, body_size=7.5):
    card(ax, x, y, w, h, title, lines, color, fill, title_size=8.8, body_size=body_size, align="left")


def save(fig, name):
    os.makedirs(OUT, exist_ok=True)
    path = os.path.join(OUT, name)
    fig.savefig(path, dpi=180, bbox_inches="tight", facecolor=PAPER)
    plt.close(fig)
    print(f"Generated {path} ({os.path.getsize(path)//1024} KB)")


def master():
    fig, ax = sheet("STM32H743IIT6 — EXTERNAL ANALOG & DIGITAL FRONT-END", "Four removable interface stages • core board/pins unchanged • Phase-1 bench-use scope, not an industrial safety interface", 1)
    card(ax, 5, 69, 30, 16, "POWER ENTRY", ["isolated/regulated 5 V or 12 V DC", "reverse-polarity + fuse", "quiet analog and digital branches"], RED, PALE_RED)
    card(ax, 43, 69, 34, 16, "ANALOG RAILS", ["±12 V auxiliary DC/DC module", "78L09 / 79L09 → ±9 V op-amp rails", "+3.3 V / +5 V logic rails"], GREEN, PALE_GREEN)
    card(ax, 85, 69, 29, 16, "REFERENCE", ["TL431A 2.495 V reference", "buffered / trimmed as needed", "star return to AGND"], AMBER, PALE_AMBER)
    card(ax, 122, 69, 32, 16, "SAFETY / LAYOUT", ["separate AGND / DGND zones", "one net-tie near board connector", "no mains / no exposed ±100 V"], PURPLE, PALE_PURPLE)
    arrow(ax, (35,77), (43,77), color=RED); arrow(ax,(77,77),(85,77),color=GREEN); arrow(ax,(114,77),(122,77),color=AMBER)

    rows = [
        (54, "1 · DAC OUTPUT", "PA4 / PA5 0–3.3 V", "NE5532P ±9 V • affine level shift", "BNC ±5 V DC / AC-coupled", BLUE, PALE_BLUE),
        (41, "2 · ADC INPUT", "BNC ±24 / ±15 / ±5 V", "~1 MΩ switched divider + buffers", "MCP6022 output constrained to 0–3.3 V", GREEN, PALE_GREEN),
        (28, "3 · DIGITAL OUTPUT", "PA8 / PB8 / PB9 / PH10", "74HCT245 3.3→5 V logic buffer", "separate fused MOSFET load switch", AMBER, PALE_AMBER),
        (15, "4 · DIGITAL INPUT", "D0..D6 • PH8,9,11..15", "low/high range jumpers + clamps", "74HC14 Schmitt conditioning to Port H", PURPLE, PALE_PURPLE),
    ]
    for y, title, a, b, c, col, fill in rows:
        card(ax, 5, y, 27, 10.2, title, [a], col, fill, title_size=8.3, body_size=7.0)
        card(ax, 39, y, 43, 10.2, "CONDITION / PROTECT", [b], col, "#FFFFFF", title_size=8.1, body_size=7.0)
        card(ax, 89, y, 31, 10.2, "FIELD INTERFACE", [c], col, "#FFFFFF", title_size=8.0, body_size=6.8)
        card(ax, 128, y, 26, 10.2, "STM32H743", ["core board stays"], PURPLE, PALE_PURPLE, title_size=8.1, body_size=7.0)
        arrow(ax,(32,y+5.1),(39,y+5.1),color=col); arrow(ax,(82,y+5.1),(89,y+5.1),color=col); arrow(ax,(120,y+5.1),(128,y+5.1),color=col)
    note(ax, 5, 5, 149, 7.5, "PHASE-1 BOUNDARY", ["DAC: ±5 V, target 100 kHz full-scale sine and ≥1 kΩ load. ADC: up to ±24 V with selectable ranges; input bandwidth is set by the actual board ADC/acquisition configuration. Digital field I/O: 3.3/5 V logic and ±24 V fault conditioning only after range selection; never connect mains or unknown energized wiring."], body_size=6.7)
    save(fig,"00_ENF_H743_4Stage_Master_Architecture.png")


def dac():
    fig, ax = sheet("STAGE 1 — DAC ±5 V OUTPUT DRIVER", "Replicate once per DAC channel • DC output with selectable AC-coupled path • high-impedance instrument output (not a 50 Ω generator)", 2)
    y = 65
    card(ax, 5, y-5, 20, 20, "STM32 DAC", ["PA4 / PA5", "0..3.3 V", "12-bit code"], PURPLE, PALE_PURPLE)
    card(ax, 32, y-5, 20, 20, "R_DAC 1 kΩ", ["series isolator", "C_DAC 1 nF", "optional RF filter"], BLUE, PALE_BLUE)
    card(ax, 59, y-5, 29, 20, "U1A NE5532P", ["non-inverting input = DAC", "− input: Rf=20.0k to OUT", "− input: Rg=9.85k to VREF"], BLUE, PALE_BLUE)
    card(ax, 95, y-5, 25, 20, "OUTPUT PROTECTION", ["Riso 100 Ω", "BAT54S rail clamps", "SMBJ12CA at connector"], GREEN, PALE_GREEN)
    card(ax, 127, y-5, 27, 20, "J1 BNC", ["Vout = −5..+5 V", "load ≥1 kΩ", "shield → chassis/AGND"], RED, PALE_RED)
    arrow(ax,(25,65),(32,65)); arrow(ax,(52,65),(59,65)); arrow(ax,(88,65),(95,65)); arrow(ax,(120,65),(127,65))
    # Feedback / reference path as clear topology strip
    card(ax, 45, 39, 48, 13, "U1A FEEDBACK NETWORK (SET Rf/Rg = 2.030)", ["Rf 20.0 kΩ: OUT → inverting input     |     Rg 9.85 kΩ: inverting input → VREF"], AMBER, PALE_AMBER, title_size=8.0, body_size=7.1)
    arrow(ax,(82,52),(82,60),color=AMBER)
    card(ax, 5, 39, 32, 13, "PRECISION OFFSET", ["TL431A = 2.495 V", "trim / buffer to 2.463 V"], AMBER, PALE_AMBER)
    arrow(ax,(37,45),(45,45),color=AMBER)
    card(ax, 100, 39, 54, 13, "AC COUPLING OPTION", ["Switch selects direct DC or C_AC 10 µF series + R_bleed 1 MΩ to AGND (fc ≈ 0.016 Hz). Use bipolar / film capacitor rated ≥16 V."], BLUE, PALE_BLUE, title_size=8.0, body_size=7.0)
    arrow(ax,(120,45),(127,60),color=BLUE)
    note(ax,5,9,149,24,"TRANSFER FUNCTION / LIMITS",[
        "VOUT = (1 + Rf/Rg)·VDAC − (Rf/Rg)·VREF ≈ 3.030·VDAC − 5.000 V. Thus code endpoints map to −5.00 V and +5.00 V; midpoint code is approximately 0 V.",
        "NE5532P operates from ±9 V and has enough slew rate for the Phase-1 target: full-scale ±5 V sine up to about 100 kHz (required SR ≈3.14 V/µs; nominal NE5532 SR ≈8 V/µs). Small-signal bandwidth is not the same as full-scale bandwidth.",
        "Do not label this a 50 Ω generator: 100 Ω series protection means the output is specified for ≥1 kΩ. A short is current-limited by the amplifier plus series resistor; PTC is secondary fault protection, not a precision element.",
        "Marketable core parts: NE5532P (DIP-8), TL431A, TL072 as lower-current alternative; BAT54S + SMBJ12CA. Verify maker suffix, pinout, rail stability and thermal limits before PCB release."
    ],body_size=7.0)
    save(fig,"01_DAC_Bipolar_pm5V_Output_Stage.png")


def adc():
    fig, ax = sheet("STAGE 2 — ADC INPUT CONDITIONER, 1 MΩ & THREE SELECTABLE RANGES", "Replicate for ADC1/2/3 as wanted • switched DC / AC coupling • bipolar input translated to a safe unipolar ADC range", 3)
    # Top signal chain
    card(ax,5,66,18,16,"J2 BNC",["±24 V max", "shield → chassis"],RED,PALE_RED)
    card(ax,29,66,24,16,"INPUT GUARD",["SMBJ30CA to chassis", "RPROT 1 kΩ / 0.5 W", "range switch DP3T"],GREEN,PALE_GREEN)
    card(ax,59,66,32,16,"1 MΩ DIVIDER",["±24 V: 931 kΩ / 61.9 kΩ", "±15 V: 900 kΩ / 100 kΩ", "±5 V: 700 kΩ / 300 kΩ"],BLUE,PALE_BLUE)
    card(ax,97,66,23,16,"U2A TL072",["unity buffer", "±9 V rails", "high-Z node"],BLUE,PALE_BLUE)
    card(ax,126,66,28,16,"ADCx_INP",["Riso 47 Ω", "Caa 1 nF", "target 0.15..3.15 V"],PURPLE,PALE_PURPLE)
    arrow(ax,(23,74),(29,74));arrow(ax,(53,74),(59,74));arrow(ax,(91,74),(97,74));arrow(ax,(120,74),(126,74))

    # Middle level shifter topology
    card(ax,8,43,35,14,"BIAS REFERENCE",["U3A TLV2372 buffer", "+3.3VA / GND", "VREF = 1.650 V"],AMBER,PALE_AMBER)
    card(ax,52,43,50,14,"U3B TLV2372 LEVEL SHIFT",["V+ = (V_DIV + VREF) / 2 using 10 kΩ + 10 kΩ", "Rf = 10 kΩ from OUT to −; Rg = 10 kΩ from − to GND"],GREEN,PALE_GREEN,body_size=6.9)
    card(ax,111,43,43,14,"EXACT IDEAL LAW",["Gain=2 → VADC = VDIV + 1.650 V", "TLV2372 powered ONLY from 3.3 V & GND"],PURPLE,PALE_PURPLE)
    arrow(ax,(43,50),(52,50),color=AMBER);arrow(ax,(102,50),(111,50),color=GREEN)

    note(ax,5,8,149,29,"RANGE MATH, INPUT PROTECTION & BANDWIDTH",[
        "All three dividers total ≈1.00 MΩ. Ratios are selected so full-scale bipolar inputs produce about ±1.50 V at VDIV; after U3B, VADC is nominally 0.15..3.15 V with 150 mV margin from both rails.",
        "±24 V range: 931 kΩ / 61.9 kΩ gives ratio 0.0624 → ±1.498 V. ±15 V: 900 kΩ / 100 kΩ → ±1.50 V. ±5 V: 700 kΩ / 300 kΩ → ±1.50 V. Use a break-before-make DP3T range switch and 0.1% resistor networks for calibration stability.",
        "BNC TVS is for transient ESD, not sustained overvoltage. The series resistor, high-value divider and upstream clamp protect the buffer for the stated ±24 V limit; add BAV199/BAV99 rails at U2A inputs. Do not exceed the documented range or treat it as CAT-rated.",
        "TLV2372 on 3.3VA/GND is the last active stage: its output cannot be driven beyond its supply rails under normal operation. Riso=47 Ω + Caa=1 nF gives fc≈3.39 MHz; confirm ADC sampling-capacitor settling and desired anti-alias response with the H7 acquisition time.",
        "Full-scale slew-rate target for TLV2372 is about 100 kHz; higher bandwidth may use MCP6022 only after local stock/footprint and settling are confirmed."
        "AC-coupled option: switch C_AC=10 µF in series before divider; a 1 MΩ effective input gives fc≈0.016 Hz. Keep DC mode as the default. Board GND and BNC shield meet at one documented chassis/AGND tie."
    ],body_size=6.8)
    save(fig,"02_ADC_pm24V_Compensated_Input_AFE.png")


def digital_out():
    fig, ax = sheet("STAGE 3 — DIGITAL OUTPUT BUFFER + SEPARATE LOAD DRIVER", "Timer/DMA logic channels remain 3.3 V on MCU pins • buffered 5 V logic outputs • fused external low-side switch for loads", 4)
    # Logic path
    card(ax,5,65,25,18,"STM32 TIMER / DMA",["PA8 • PB8 • PB9 • PH10", "3.3 V logic", "default pins parked"],PURPLE,PALE_PURPLE)
    card(ax,37,65,33,18,"U4 74HCT245",["VCC=+5 V; A→B", "3.3 V input is valid TTL-HIGH", "/OE pull-up → disabled at reset"],BLUE,PALE_BLUE)
    card(ax,77,65,28,18,"PER-CHANNEL",["Rseries 33..68 Ω", "optional low-cap TVS", "no 5 V back-drive"],GREEN,PALE_GREEN)
    card(ax,112,65,42,18,"J3 LOGIC OUT",["4 outputs + GND", "5 V TTL, light load ≤6 mA", "use scope/logic probe"],RED,PALE_RED)
    arrow(ax,(30,74),(37,74));arrow(ax,(70,74),(77,74));arrow(ax,(105,74),(112,74))

    # Separate load driver (not a 74HCT245 output)
    card(ax,5,37,26,16,"PWM / GPIO SOURCE",["3.3 V logic", "10 kΩ pulldown"],PURPLE,PALE_PURPLE)
    card(ax,39,37,31,16,"U5 TC4427A",["VDD=10..12 V", "dual gate driver", "1 kΩ input stop"],BLUE,PALE_BLUE)
    card(ax,78,37,30,16,"Q1 LOGIC MOSFET",["IRLZ44N (check suffix)", "low-side switch", "common-source return"],AMBER,PALE_AMBER)
    card(ax,116,37,38,16,"J4 LOAD",["external 5..24 V", "fuse ≤1 A Phase-1", "SS34 flyback for coils"],RED,PALE_RED)
    arrow(ax,(31,45),(39,45));arrow(ax,(70,45),(78,45));arrow(ax,(108,45),(116,45))

    note(ax,5,8,149,22,"IMPORTANT DISTINCTION — BUFFERED DATA VS POWER",[
        "74HCT245 provides voltage-level translation and a few milliamps of logic drive; it is NOT a motor/solenoid driver. The load channel is electrically separate, fused, and uses a rated MOSFET plus flyback suppression for inductive loads.",
        "Set /OE high with a 10 kΩ pull-up so all logic outputs are high-impedance during reset. Add a defined safe output pull-down/up per protocol and a 100 nF decoupler at every IC.",
        "Phase-1 target: 3.3 V MCU → 5 V TTL logic at up to ~10 MHz with short leads and 33..68 Ω source damping. Final edge/rate limit depends on cable and load; do not connect mains or unknown field wiring."
    ],body_size=7.0)
    save(fig,"03_Digital_Output_5V_3V3_and_Power_Stage.png")


def digital_in():
    fig, ax = sheet("STAGE 4 — SEVEN-CHANNEL PORT-H DIGITAL INPUT CONDITIONER", "D0..D6 → PH8, PH9, PH11..PH15 • protected low/high range selection • Schmitt cleanup before 20 MS/s capture", 5)
    card(ax,5,65,24,18,"J5 FIELD HEADER",["D0..D6 + dedicated GND", "LOW range: 3.3/5 V", "HIGH range: 12/24 V logic"],RED,PALE_RED)
    card(ax,36,65,29,18,"PER-CHANNEL RANGE",["LOW: Rseries 1 kΩ / 1 W", "HIGH: 18 kΩ / 4.7 kΩ divider", "jumper before conditioner"],BLUE,PALE_BLUE)
    card(ax,72,65,29,18,"FAULT CLAMP",["BAV99 to GND for negative", "3.6 V ZM4729A shunt", "1 kΩ limits fault current"],GREEN,PALE_GREEN)
    card(ax,108,65,24,18,"U6 74HC14",["3.3 V Schmitt input", "two inversions / lane", "3 ICs for 7 channels"],AMBER,PALE_AMBER)
    card(ax,139,65,15,18,"PORT H",["PH8,9,", "PH11..15"],PURPLE,PALE_PURPLE)
    arrow(ax,(29,74),(36,74));arrow(ax,(65,74),(72,74));arrow(ax,(101,74),(108,74));arrow(ax,(132,74),(139,74))

    # Range detail cards
    card(ax,8,40,64,17,"LOW RANGE (PER LANE)",["Jx → 1 kΩ 1 W → node → 74HC14 input", "ZM4729A 3.6 V from node to DGND; BAV99 negative clamp", "3.3/5 V logic; accidental ±24 V fault current is resistor-limited"],BLUE,PALE_BLUE,title_size=8.5,body_size=7.0)
    card(ax,82,40,70,17,"HIGH RANGE (PER LANE)",["Jx → 18 kΩ → node; node → 4.7 kΩ → DGND", "Then 1 kΩ series + Schmitt input / clamp", "12 V HIGH → about 2.48 V; 24 V is clamped safely"],GREEN,PALE_GREEN,title_size=8.5,body_size=7.0)
    note(ax,5,8,149,26,"LIMITS & WHY THIS DOES NOT CLAIM ‘INDUSTRIAL’",[
        "Low range: 1 kΩ 1 W plus a per-channel 3.6 V zener safely limits a continuous +24 V miswire to roughly 20 mA at the clamp; BAV99 handles negative excursions. Use a suitably rated resistor footprint and keep dissipation/spacing in mind.",
        "High range: 18 kΩ / 4.7 kΩ converts 12 V to ≈2.48 V (above 74HC14 VIH at 3.3 V) and 24 V to ≈4.97 V before the 1 kΩ + zener clamp. This is for DC logic signals, not mains, automotive load-dump, EFT or surge certification.",
        "74HC14 adds Schmitt hysteresis and a few-ns-to-tens-of-ns propagation delay; use two gates per channel to restore polarity. Verify real edge timing against LA trigger and DMA capture before enabling the full 20 MS/s path.",
        "1.8 V logic is NOT guaranteed at a 3.3 V 74HC14 input; add a dedicated low-threshold translator if required. Port D remains unused; only the user's approved seven Port-H pins are connected."
    ],body_size=6.8)
    save(fig,"04_Digital_Input_20MSps_7Ch_PortH_Stage.png")


def main():
    master(); dac(); adc(); digital_out(); digital_in()
    pages = [
        "00_ENF_H743_4Stage_Master_Architecture.png",
        "01_DAC_Bipolar_pm5V_Output_Stage.png",
        "02_ADC_pm24V_Compensated_Input_AFE.png",
        "03_Digital_Output_5V_3V3_and_Power_Stage.png",
        "04_Digital_Input_20MSps_7Ch_PortH_Stage.png",
    ]
    images = [Image.open(os.path.join(OUT, name)).convert("RGB") for name in pages]
    pdf_path = os.path.join(OUT, "R190_FourStage_Frontend_Schematics.pdf")
    images[0].save(pdf_path, "PDF", resolution=180.0, save_all=True, append_images=images[1:])
    for image in images:
        image.close()
    print(f"Generated {pdf_path} ({os.path.getsize(pdf_path)//1024} KB; 5 sheets)")

if __name__ == "__main__":
    main()
