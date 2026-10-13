#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_gptf14 — the GPT-F14 twin: the front-end provenance law.

The C# law (this round): the FFT's live hint claimed the triggered
windows were "RAW, pre-coupling" while the trigger path has been
coupling every window IN PLACE at capture time since R260 (BUG-020
closed) — the message contradicted the data's own path, and a stale
scope comment ("BUG-020, open") kept the false trail alive. THE LAW:
the provenance is a FIELD — ChannelFrontEndState, snapshotted by the
ScopeChannel itself (the same private fields Process walks) and
latched at the FEED site (the feed NAMES the transformer; the hub
latches the snapshot beside the data; the silent 2-arg FeedChunk is
gone — a feed that does not name its front end does not compile). The
RAW/pre-coupling phrase may only be DISPLAYED for a feed that
genuinely bypassed the front end; otherwise the applied chain is
NAMED (coupling, probe, scale). Remove DC is a SEPARATE notion:
optional analysis preprocessing, never coupling compensation, never
proof of rawness.

Proofs:
  T1  the snapshot law — the state carries exactly the fields Process
      walks, and the summary names them
  T2  the passthrough verdict — the canon-default chain is a bit-exact
      identity, yet Applied stays true (the RAW phrase stays banned)
  T3  the report's own acceptance, by number — one DC-offset known-gain
      input through AC and DC coupling (the data satisfies the
      front-end contract on both sides)
  T4  the RAW verdict + the display-law table — the RAW phrase appears
      iff Applied is false
  T5  the immutability law — a latched snapshot never drifts
      retroactively
  T6  the counterfactual, by the data — the OLD hint's RAW claim vs the
      coupled data's own signature (the message contradicted the data)
"""

import math
import sys

AC_CORNER_HZ = 10.0


class FrontEndState(object):
    """The twin of ChannelFrontEndState (the immutable provenance)."""

    def __init__(self, applied, coupling, probe, scale, offset, bw_limit, invert):
        self.Applied = applied
        self.Coupling = coupling
        self.Probe = probe
        self.Scale = scale
        self.Offset = offset
        self.BwLimit = bw_limit
        self.Invert = invert
        self.Passthrough = (applied and coupling == "DC" and probe == 1.0
                            and scale == 1.0 and offset == 0.0
                            and not bw_limit and not invert)
        if not applied:
            self.Summary = "RAW, pre-coupling"
        elif self.Passthrough:
            self.Summary = "applied · DC · 1X (a numeric passthrough — the volts are the pin volts)"
        else:
            parts = ["applied", coupling, "%gX" % probe]
            if scale != 1.0:
                parts.append("x%g" % scale)
            if offset != 0.0:
                parts.append("offset %g V" % offset)
            if bw_limit:
                parts.append("BW 20 MHz")
            if invert:
                parts.append("inverted")
            self.Summary = " · ".join(parts)

    @staticmethod
    def raw():
        return FrontEndState(False, "DC", 1.0, 1.0, 0.0, False, False)


class ScopeChannelTwin(object):
    """The twin of the vertical channel's Configure/Process/SnapshotFrontEnd."""

    def __init__(self):
        self.probe = 1.0
        self.scale = 1.0
        self.offset = 0.0
        self.coupling = "DC"
        self.bw_limit = False
        self.invert = False
        self.fs = 1.0
        self.hpf_a = 1.0
        self.hpf_y = 0.0
        self.hpf_prev = 0.0

    def set_sample_rate(self, fs):
        self.fs = fs
        self.hpf_a = math.exp(-2.0 * math.pi * AC_CORNER_HZ / fs)

    def configure(self, probe, coupling, bw_limit, invert, scale=1.0, offset=0.0):
        if probe not in (1.0, 10.0, 100.0, 1000.0):
            raise ValueError("probe")
        if not (scale > 0) or scale != scale or math.isinf(scale):
            raise ValueError("scale")
        if offset != offset or math.isinf(offset):
            raise ValueError("offset")
        self.probe = probe
        self.coupling = coupling
        self.bw_limit = bw_limit
        self.invert = invert
        self.scale = scale
        self.offset = offset

    def snapshot_front_end(self):
        """The twin of SnapshotFrontEnd — the SAME fields Process walks."""
        return FrontEndState(True, self.coupling, self.probe, self.scale,
                             self.offset, self.bw_limit, self.invert)

    def process(self, chunk):
        """The twin of Process (in place; the canon's chain order)."""
        if not chunk:
            return chunk
        probe, scale, offset, invert = self.probe, self.scale, self.offset, self.invert
        for i in range(len(chunk)):
            v = chunk[i] * probe * scale + offset
            if self.coupling == "DC":
                coupled = v
            elif self.coupling == "AC":
                self.hpf_y = self.hpf_a * (self.hpf_y + v - self.hpf_prev)
                self.hpf_prev = v
                coupled = self.hpf_y
            else:   # GND
                self.hpf_y = self.hpf_a * (self.hpf_y + 0.0 - self.hpf_prev)
                self.hpf_prev = 0.0
                coupled = 0.0
            chunk[i] = -coupled if invert else coupled
        return chunk


def check(proof, cond, detail=""):
    if cond:
        print("PASS  %s" % proof)
        return True
    print("FAIL  %s  %s" % (proof, detail))
    return False


def main():
    ok = True
    fs = 48000.0
    n = 48000                       # one full second — the AC corner drains completely

    # T1: the snapshot law ---------------------------------------------
    ch = ScopeChannelTwin()
    ch.set_sample_rate(fs)
    ch.configure(10.0, "AC", True, True, 200.0, -330.0)
    snap = ch.snapshot_front_end()
    t1 = (snap.Applied and snap.Coupling == "AC" and snap.Probe == 10.0
          and snap.Scale == 200.0 and snap.Offset == -330.0
          and snap.BwLimit and snap.Invert and not snap.Passthrough
          and "AC" in snap.Summary and "10X" in snap.Summary
          and "inverted" in snap.Summary and "x200" in snap.Summary)
    ok &= check("T1 the snapshot law — SnapshotFrontEnd carries the SAME fields Process walks (coupling, probe, scale, offset, BW limit, invert) and the summary names them: %r" % snap.Summary,
                t1)

    # T2: the passthrough verdict -----------------------------------------
    canon = ScopeChannelTwin()
    canon.set_sample_rate(fs)
    signal = [math.sin(2.0 * math.pi * 1000.0 * i / fs) * 0.37 - 0.11 for i in range(4096)]
    through = list(signal)
    canon.process(through)
    identity = through == signal          # bit-exact (the DC · 1X chain never touches a value)
    cs = canon.snapshot_front_end()
    ok &= check("T2 the passthrough verdict — the canon-default chain (DC · 1X · no scale · no offset · no BW · no invert) is a BIT-EXACT identity, yet Applied is true and the summary honestly names the passthrough: the RAW phrase stays reserved for a feed that BYPASSED the stage ('%s')" % cs.Summary,
                identity and cs.Applied and cs.Passthrough
                and "DC" in cs.Summary and "1X" in cs.Summary)

    # T3: the report's own acceptance, by number ----------------------------
    # tip volts = 1.0 + 0.5*sin(2*pi*1kHz*t); the raw pin sees tip/10 (a 10:1 probe).
    raw_pin = [(1.0 + 0.5 * math.sin(2.0 * math.pi * 1000.0 * i / fs)) / 10.0 for i in range(n)]
    dc_ch = ScopeChannelTwin()
    dc_ch.set_sample_rate(fs)
    dc_ch.configure(10.0, "DC", False, False)
    dc_path = dc_ch.process(list(raw_pin))
    ac_ch = ScopeChannelTwin()
    ac_ch.set_sample_rate(fs)
    ac_ch.configure(10.0, "AC", False, False)
    ac_path = ac_ch.process(list(raw_pin))
    dc_mean = sum(dc_path) / n
    tail = ac_path[n // 2:]
    ac_tail_mean = sum(tail) / len(tail)
    ac_rms = math.sqrt(sum((v - ac_tail_mean) ** 2 for v in tail) / len(tail))
    dc_snap, ac_snap = dc_ch.snapshot_front_end(), ac_ch.snapshot_front_end()
    t3 = (abs(dc_mean - 1.0) < 1e-9
          and abs(ac_tail_mean) < 1e-6
          and abs(ac_rms - 0.5 / math.sqrt(2.0)) < 0.01
          and dc_snap.Coupling == "DC" and ac_snap.Coupling == "AC"
          and dc_snap.Probe == 10.0 and ac_snap.Probe == 10.0)
    ok &= check("T3 the report's own acceptance, by number — the SAME DC-offset known-gain input through DC coupling keeps its %.7f V tip mean while AC coupling drains it to %.2e V (both carrying the same %.4f V-RMS tone), and the two snapshots name their sides (DC vs AC, probe 10X): the data and the label satisfy the same contract"
                % (dc_mean, ac_tail_mean, ac_rms),
                t3)

    # T4: the RAW verdict + the display-law table ------------------------------
    raw_state = FrontEndState.raw()
    rows = [("AC · 10X applied", ac_snap), ("DC · 10X applied", dc_snap),
            ("canon passthrough", cs), ("RAW (a bypassed feed)", raw_state)]
    display_ok = all(("RAW" in st.Summary) == (not st.Applied) for _, st in rows)
    ok &= check("T4 the RAW verdict + the display law — across every state (applied-AC, applied-DC, the passthrough, the RAW bypass) the RAW/pre-coupling phrase appears IF AND ONLY IF Applied is false; every applied state names its chain instead",
                display_ok and not raw_state.Applied
                and raw_state.Summary == "RAW, pre-coupling")

    # T5: the immutability law ----------------------------------------------------
    latched = ac_ch.snapshot_front_end()
    ac_ch.configure(1.0, "DC", False, False)
    fresh = ac_ch.snapshot_front_end()
    ok &= check("T5 the immutability law — the latched snapshot survives a later Configure unchanged (the provenance of data already fed can never be rewritten), while a FRESH snapshot reads the new chain",
                latched.Coupling == "AC" and latched.Probe == 10.0
                and latched.Applied and not latched.Passthrough
                and fresh.Coupling == "DC" and fresh.Passthrough)

    # T6: the counterfactual, by the data ------------------------------------------
    # The OLD hint: mode == "triggered" -> "(triggered windows are RAW,
    # pre-coupling — Remove DC is the honest answer)". The actual path
    # couples IN PLACE at capture time — so the old message contradicted
    # the data itself: an AC-coupled tapped window's own mean has DRAINED
    # (AC's signature is in the data), and a DC-coupled one carries the
    # probe-recovered TIP volts. The data proves the coupling; the message
    # denied it. The NEW label reads the latch and names the chain.
    old_claim_says_raw = True                              # the old logic, mode-gated, data-blind
    the_data_is_coupled = abs(ac_tail_mean) < 1e-6 or abs(dc_mean - 1.0) < 1e-9
    old_message_contradicted_data = old_claim_says_raw and the_data_is_coupled
    ok &= check("T6 the counterfactual, by the data — the OLD hint claimed RAW/pre-coupling for every triggered window while the tapped data itself carries the coupling's signature (AC: the mean drained to %.2e V; DC: the probe recovered the 1.0 V tip mean): the message contradicted the data, and Remove DC (analysis preprocessing) was sold as the coupling answer. The NEW label reads the latched state and names the applied chain"
                % ac_tail_mean,
                old_message_contradicted_data and abs(ac_tail_mean) < 1e-6 and abs(dc_mean - 1.0) < 1e-9)

    print()
    if not ok:
        print("RESULT: mirror_gptf14 FAILED")
        return 1
    print("RESULT: mirror_gptf14 all proofs passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
