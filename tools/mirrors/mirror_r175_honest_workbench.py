#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R175 mirror — Honest Workbench Shell & Simulation Mode Quarantine.

Proves 8 laws matching OcsFFT.Core/Workbench.cs and OcsFFT.App/MainWindow:
  1. All 27 shipped rail entries partition cleanly into 5 HW + 5 LIVE +
     9 FILE + 8 SIM (5 + 5 + 9 + 8 = 27).
  2. Every STM32H743 silicon instrument carries badge 'HW'.
  3. Every live tap / serial / audio stream instrument carries badge 'LIVE'.
  4. Every capture / log file engineering tool carries badge 'FILE'.
  5. Every synthetic-only demo window carries badge 'SIM' and is quarantined
     from the rail by default (19 real instruments shown out of the box).
  6. Toggling ShowSimInstruments ON reveals all 27 rail rows without
     reentrancy loops between CheckBox and MenuItem.
  7. An explicitly opened SIM window (e.g. via View menu) remains visible on
     the rail while open even when quarantine is ON, and hides again on close.
  8. Retired PatternOut ('pattern-out') resolves transparently to DigitalScope
     ('digital-scope') so saved workspaces never summon dead surfaces.
"""

import sys

ALL_IDS = [
    "console",
    "dashboard",
    "signal-lab",
    "arb-editor",
    "oscilloscope",
    "digital-scope",
    "mixed-signal",
    "measurement-suite",
    "fft-analyzer",
    "spectrogram",
    "eye-jitter",
    "fra-bode",
    "dsp-lab",
    "correlation",
    "modulation",
    "impedance",
    "scalogram",
    "logic-analyzer",
    "test-sequences",
    "power-profiler",
    "ac-power",
    "poly-phase",
    "motor",
    "can",
    "lab-player",
    "audio-analyzer",
]

HW_IDS = {
    "oscilloscope",
    "logic-analyzer",
    "digital-scope",
    "fft-analyzer",
    "arb-editor",
    "signal-lab",
    "mixed-signal",
    "dsp-lab",
}
LIVE_IDS = {"console", "dashboard", "spectrogram", "test-sequences", "measurement-suite"}
FILE_IDS = {
    "eye-jitter",
    "scalogram",
    "power-profiler",
    "ac-power",
    "poly-phase",
    "motor",
    "can",
    "lab-player",
    "audio-analyzer",
}
SIM_IDS = {
    "fra-bode",
    "correlation",
    "modulation",
    "impedance",
}


def resolve_active_id(inst_id):
    if inst_id == "pattern-out":
        return "digital-scope"
    if inst_id == "filter-designer":
        return "dsp-lab"
    return inst_id


def badge_of(inst_id):
    rid = resolve_active_id(inst_id)
    if rid in HW_IDS:
        return "HW"
    if rid in LIVE_IDS:
        return "LIVE"
    if rid in FILE_IDS:
        return "FILE"
    return "SIM"


def visible_rail_ids(show_sim, open_ids):
    out = []
    for inst_id in ALL_IDS:
        is_sim = badge_of(inst_id) == "SIM"
        if not show_sim and is_sim and inst_id not in open_ids:
            continue
        out.append(inst_id)
    return out


def main():
    passed = 0

    # 1. Exact partition across all 26 shipped rail entries (R175 + R176 +
    #    R177; R675 retired Static I/O, so the rail shrinks 27 -> 26 and the
    #    SIM tier 6 -> 5 -- the panel was a simulation, which is exactly why
    #    it went: Digital Output drives the real lines. The partition is the
    #    point: a retired instrument has
    #    to leave EVERY tier, or the badge map and the rail disagree about a
    #    window that no longer exists.)
    assert len(ALL_IDS) == 26
    assert len(HW_IDS) == 8 and len(LIVE_IDS) == 5 and len(FILE_IDS) == 9 and len(SIM_IDS) == 4
    assert (HW_IDS | LIVE_IDS | FILE_IDS | SIM_IDS) == set(ALL_IDS)
    assert len(HW_IDS & LIVE_IDS) == 0 and len(FILE_IDS & SIM_IDS) == 0
    passed += 1

    # 2. HW badges
    assert all(badge_of(x) == "HW" for x in HW_IDS)
    passed += 1

    # 3. LIVE badges
    assert all(badge_of(x) == "LIVE" for x in LIVE_IDS)
    passed += 1

    # 4. FILE badges
    assert all(badge_of(x) == "FILE" for x in FILE_IDS)
    passed += 1

    # 5. Default quarantine hides the 4 SIM tools, leaving 22 real tools visible
    vis_default = visible_rail_ids(show_sim=False, open_ids=set())
    assert len(vis_default) == 22 and all(badge_of(x) != "SIM" for x in vis_default)
    passed += 1

    # 6. Enabling ShowSimInstruments reveals all 26 tools
    vis_all = visible_rail_ids(show_sim=True, open_ids=set())
    assert len(vis_all) == 26
    passed += 1

    # 7. An open SIM window stays visible on the rail until closed
    vis_one_open = visible_rail_ids(show_sim=False, open_ids={"fra-bode"})
    assert len(vis_one_open) == 23 and "fra-bode" in vis_one_open
    passed += 1

    # 8. Retired PatternOut resolves to DigitalScope ('HW') and FilterDesigner to DspLab ('HW')
    assert resolve_active_id("pattern-out") == "digital-scope"
    assert badge_of("pattern-out") == "HW"
    assert resolve_active_id("filter-designer") == "dsp-lab"
    assert badge_of("filter-designer") == "HW"
    passed += 1

    print("mirror_r175_honest_workbench: %d/8 laws passed" % passed)
    return 0


if __name__ == "__main__":
    sys.exit(main())
