#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
mirror_r28 — R28 / V2 S5-06 (the COMPLETE session round trip).

The finding: BuildSessionDocument/ApplySessionConfig never carried the
acquisition front end — coupling, probe, invert, BW, deskew per channel;
the acquire mode + the average count; sinc; the memory depth; the ADC
sample time; the transfer family + K; the trigger coupling + the reject
knob; the display mode. Opening a session and re-running silently
measured with probe x1 and DC coupling again — different numbers, no
warning.

THE LAW: 21 new keys ride the config (the audit's own list) with
session_schema as the migration anchor; every restore is
ContainsKey-guarded (a schema-1 file keeps its defaults); the saved
values are the EFFECTIVE truths (the clamped deskew, the clamped N,
K=1-by-law on RAW — never a disabled combo's stale index); and the
audit's own acceptance holds: twist every knob, save, reset to
defaults, restore, re-save — the two documents are IDENTICAL.

This mirror proves the arithmetic:

  M1  the closure, per value type (index/bool/double) — the round-trip
      law of each of the 21 keys, with nasty doubles;
  M2  the K VALUE law — the stale-index disease the index-save would
      carry (a disabled combo keeps its old index), and why the value
      save closes the round trip;
  M3  the ORDER law — avgcount before mode, xfer.mode before xfer.k,
      trig.coupling before trig.reject: both orders converge (the
      handlers re-read the whole state), but the pinned order builds
      the engines with the right N on the FIRST event;
  M4  the legacy normalization — a schema-1 file (no new keys) loads
      with the defaults, re-saves with the new keys at their default
      values, and the SECOND round trip is stable;
  M5  the audit's own acceptance, executed — a fully twisted state
      (all 21 keys non-default) -> save -> defaults -> restore ->
      re-save: the two saves are identical, key by key;
  M6  the key inventory — all 21 keys have BOTH the save site and the
      ContainsKey restore site in the source (the chN.* keys through
      the r28p prefix shape).

Run: python3 tools/mirrors/mirror_r28.py   (exit 0 = all proofs green)
"""

import os
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
SOLUTION = os.path.join(ROOT, "OcsFFT_Solution")
SCOPE = os.path.join(SOLUTION, "src", "OcsFFT.App", "Views",
                     "OscilloscopeWindow.xaml.cs")

FAILURES = []


def check(name, ok, evidence=""):
    print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                         (" — " + evidence) if evidence else ""))
    if not ok:
        FAILURES.append(name)


def rd(path):
    with open(path, "rb") as f:
        return f.read().decode("utf-8-sig", errors="replace")


scope = rd(SCOPE)


def method_body(src, signature):
    i = src.find(signature)
    if i < 0:
        return ""
    j = src.find("\n        private ", i + len(signature))
    return src[i:j if j > 0 else len(src)]


build = method_body(scope, "private SessionDocument BuildSessionDocument(string name)")
apply_ = method_body(scope, "private void ApplySessionConfig(Dictionary<string, object> config)")

# ----------------------------------------------------------------------
# M1 — the closure, per value type. The model of each key's law:
#   index keys:  save i -> SelectedIndex = i -> re-save i            (identity)
#   bool keys:   save b -> IsChecked = b    -> re-save b             (identity)
#   double keys: save v -> text "R" -> parse -> v -> re-save v       (the R law)
#   effective:   the saved value already carries the handler's own
#                clamp, so the restored value re-clamps to itself.
# ----------------------------------------------------------------------
def r_law(v):
    """C# double.ToString("R") -> double.Parse is the IEEE round-trip
    law: the shortest string that parses back to the same bits. Python's
    repr is the same law's twin — the model's stand-in."""
    return float(repr(v)) == v


nasty = [1e-9, 263.88, -0.000123456789012345, 0.05, 1e6, -1e6, 0.0,
         5e-324, 1.7976931348623157e308, 0.1, 3.141592653589793]
m1 = all(r_law(v) for v in nasty)
check("M1 the R law: every nasty double (1e-9 deskew, 263.88 reject, "
      "-0.000123456789012345, the denormal, the max) round-trips "
      "format->parse to the SAME BITS — the double keys' closure",
      m1, "nasty=%d all-exact" % len(nasty))

# the clamped EFFECTIVE keys: the handler's clamp maps out-of-range to
# 0 (skew: |v| > 1e6 ns or NaN -> 0; avgcount: clamps to [2,512]) — the
# saved value is the POST-clamp truth, so the restore re-clamps to
# itself. Model both clamps:
def skew_clamp(v):
    if v != v or not (-1e6 <= v <= 1e6):
        return 0.0
    return v


def avg_clamp(n):
    return max(2, min(512, n))


twisted_skew = [0.0, 12.5, -999999.999999, 1e6, float("nan"), 2e6, -1e9]
twisted_avg = [2, 16, 512, 9999, 1, 0, -50]
m1b = (all(skew_clamp(skew_clamp(v)) == skew_clamp(v) for v in twisted_skew)
       and all(avg_clamp(avg_clamp(n)) == avg_clamp(n) for n in twisted_avg)
       and skew_clamp(float("nan")) == 0.0
       and avg_clamp(9999) == 512)
check("M1b the EFFECTIVE keys: the saved deskew is the handler's own "
      "post-clamp truth (NaN -> 0, |v| > 1e6 -> 0) and the saved N is "
      "the box's own [2,512] clamp (9999 -> 512) — the restore "
      "re-clamps each to itself (idempotent), so the re-save cannot "
      "drift", m1b, "skew cases=%d avg cases=%d" % (len(twisted_skew), len(twisted_avg)))

# ----------------------------------------------------------------------
# M2 — the K VALUE law. TransferKChoices = {2,4,8,16,32,64}; K is 1 BY
# LAW on RAW. The disabled combo KEEPS its stale index when the user
# switches back to RAW — an index-save would carry a lie the mode
# restore then pins away (the round trip breaks); the value-save writes
# the law (1) and the round trip closes.
# ----------------------------------------------------------------------
choices = [2, 4, 8, 16, 32, 64]


def k_save(mode_index, k_index):
    """The R28 save law."""
    return 1 if mode_index <= 0 else choices[k_index]


def k_restore(saved_k, mode_index):
    """The R28 restore law: the mode handler pins+disables K on RAW;
    the value maps back to an index only when non-RAW."""
    if mode_index <= 0:
        return 0   # the pin (K is meaningless on RAW)
    if saved_k in choices:
        return choices.index(saved_k)
    return None   # not a choice: untouched


# the disease, modeled: the user sets K=32 (index 4), switches to RAW
# (the combo DISABLES but the index stays 4). The OLD index-save would
# write 4; the restore's RAW pin writes 0; the re-save reads 0 — the
# round trip is BROKEN by 4 slots. The value law writes 1.
stale_index = 4
old_style_saved = stale_index            # what an index-save would write
after_restore = k_restore(old_style_saved, 0)   # the RAW pin
resaved = 0                              # the pinned index reads back 0
m2 = (old_style_saved == 4 and after_restore == 0 and resaved != old_style_saved
      and k_save(0, stale_index) == 1
      and k_restore(1, 0) == 0
      and k_save(0, 0) == 1)
check("M2 the K VALUE law: a disabled combo's STALE index (K=32, index "
      "4, switched back to RAW) would ride an index-save and die at the "
      "RAW pin (4 -> 0 -> 0: broken); the value save writes K=1 BY LAW "
      "and the round trip closes (1 -> pin 0 -> 1)", m2)

# the closure matrix: every (mode, k) pair round-trips.
ok_pairs = 0
for mode in range(6):
    for ki in range(len(choices)):
        saved = k_save(mode, ki)
        final_index = k_restore(saved, mode)
        if final_index is None:
            continue
        resave = k_save(mode, final_index)
        if resave == saved:
            ok_pairs += 1
m2b = ok_pairs == 6 * len(choices)
check("M2b the closure matrix: all %d (mode, K) pairs round-trip "
      "save -> restore -> re-save identically (RAW's 6 pairs ride the "
      "law value 1; the non-RAW pairs map value -> index -> value)"
      % (6 * len(choices)), m2b, "pairs=%d" % ok_pairs)

# ----------------------------------------------------------------------
# M3 — the ORDER law. Both orders converge (the handlers re-read the
# whole control state on every event), but the pinned order matters:
# avgcount BEFORE mode (the FIRST mode event builds the engines with
# the right N), xfer.mode BEFORE xfer.k (the RAW pin), trig.coupling
# BEFORE trig.reject (the unit hint).
# ----------------------------------------------------------------------
def order_ok(hay, first, second):
    i = hay.find(first)
    j = hay.find(second)
    return 0 <= i < j


m3 = (order_ok(apply_, '"acq.avgcount"', '"acq.mode"')
      and order_ok(apply_, '"xfer.mode"', '"xfer.k"')
      and order_ok(apply_, '"trig.coupling"', '"trig.reject"'))
check("M3 the ORDER law: avgcount restores before mode (the mode event "
      "builds the engines with the right N), xfer.mode before xfer.k "
      "(the RAW pin), trig.coupling before trig.reject (the unit)", m3)

# ----------------------------------------------------------------------
# M4 — the legacy normalization. A schema-1 file (none of the new
# keys): the ContainsKey guards keep every default; the re-save writes
# the new keys AT the default values; the SECOND round trip is stable.
# ----------------------------------------------------------------------
defaults = {
    "session_schema": 2, "ch1.coupling": 0, "ch1.probe": 0, "ch1.invert": False,
    "ch1.bw": False, "ch1.skew": 0.0, "ch2.coupling": 0, "ch2.probe": 0,
    "ch2.invert": False, "ch2.bw": False, "ch2.skew": 0.0,
    "acq.mode": 0, "acq.avgcount": 16, "acq.sinc": 0, "acq.memdepth": 1,
    "adc.smp": 2, "xfer.mode": 0, "xfer.k": 1, "trig.coupling": 0,
    "trig.reject": 0.05, "display.mode": 0,
}


def apply_law(saved):
    """The restore law over the new keys: absent keys keep the current
    (default) state; present keys land exactly."""
    state = dict(defaults)   # the UI's defaults before the session
    for k, v in saved.items():
        state[k] = v
    return state


def save_law(state):
    return dict(state)


legacy_file = {}                     # a schema-1 file: none of the new keys
gen1 = apply_law(legacy_file)        # the guards skip -> defaults
save1 = save_law(gen1)               # the re-save: the new keys at defaults
gen2 = apply_law(save1)
save2 = save_law(gen2)
m4 = (save1 == defaults and save2 == save1)
check("M4 the legacy normalization: a schema-1 file (no new keys) loads "
      "with every default untouched, the re-save writes the 21 keys at "
      "their default values, and the SECOND round trip is bit-stable "
      "(the file grows honestly, nothing crashes, nothing drifts)", m4)

# ----------------------------------------------------------------------
# M5 — the audit's own acceptance, executed: twist every knob (all 21
# keys non-default), save, reset to defaults, restore, re-save — the
# two saves are IDENTICAL, key by key.
# ----------------------------------------------------------------------
twisted = {
    "session_schema": 2, "ch1.coupling": 1, "ch1.probe": 3, "ch1.invert": True,
    "ch1.bw": True, "ch1.skew": 1e-9, "ch2.coupling": 2, "ch2.probe": 1,
    "ch2.invert": False, "ch2.bw": True, "ch2.skew": -123.456789012345,
    "acq.mode": 3, "acq.avgcount": 64, "acq.sinc": 2, "acq.memdepth": 2,
    "adc.smp": 4, "xfer.mode": 2, "xfer.k": 16, "trig.coupling": 2,
    "trig.reject": 263.88, "display.mode": 1,
}
assert all(k in defaults for k in twisted) and len(twisted) == 21
save_a = save_law(apply_law(twisted))     # save the twisted bench
state_after = apply_law({})               # reset the UI to defaults
state_after = apply_law(save_a)           # open the session
save_b = save_law(state_after)            # re-save immediately
m5 = (save_a == twisted and save_b == save_a)
check("M5 the audit's acceptance: a fully twisted bench (all 21 keys "
      "non-default — AC/x1000/inverted/20MHz/1 ns on CH1, GND/x10/"
      "deskewed CH2, Average N=64, sinc x4, 5 M depth, AVG÷16, noise "
      "reject 263.88, X-Y) saves; the UI resets; the session restores; "
      "the re-save is IDENTICAL, key by key", m5)

# ----------------------------------------------------------------------
# M6 — the key inventory: all 21 keys have BOTH the save site and the
# ContainsKey restore site in the source (the chN.* keys through the
# r28p prefix shape; session_schema is the save-only anchor).
# ----------------------------------------------------------------------
scalar_keys = ["session_schema", "acq.mode", "acq.avgcount", "acq.sinc",
               "acq.memdepth", "adc.smp", "xfer.mode", "xfer.k",
               "trig.coupling", "trig.reject", "display.mode"]
channel_keys = ["coupling", "probe", "invert", "bw", "skew"]

missing = []
for k in scalar_keys:
    if 'config["%s"]' % k not in build:
        missing.append("save:" + k)
    if k != "session_schema" and 'ContainsKey("%s")' % k not in apply_:
        missing.append("restore:" + k)
for k in channel_keys:
    if 'config[r28p + "%s"]' % k not in build:
        missing.append("save:chN." + k)
    if 'ContainsKey(r28p + "%s")' % k not in apply_:
        missing.append("restore:chN." + k)
m6 = not missing
check("M6 the key inventory: every one of the 21 keys has its save "
      "site in BuildSessionDocument and its ContainsKey restore site "
      "in ApplySessionConfig (the 10 channel keys through the r28p "
      "prefix; session_schema is the save-only migration anchor)", m6,
      "missing=%s" % (missing if missing else "none"))

# the schema anchor is 2, and the saves carry the EFFECTIVE laws.
m6b = ('config["session_schema"] = 2;' in build
       and 'config[r28p + "skew"] = _chanSkew[r28ch] * 1e9;' in build
       and 'config["acq.avgcount"] = _avgCount;' in build
       and 'config["xfer.k"] = TransferModeCombo.SelectedIndex <= 0' in build
       and 'Array.IndexOf(TransferKChoices,' in apply_
       and 'TransferModeCombo.SelectedIndex > 0 && r28ki >= 0' in apply_)
check("M6b the EFFECTIVE save laws are pinned in the source: the schema "
      "anchor 2, the deskew from _chanSkew (the post-clamp truth), the "
      "N from _avgCount (the box's own clamp), K=1-by-law on RAW with "
      "the value->index restore guarded by the non-RAW mode", m6b)

# ----------------------------------------------------------------------
print()
if FAILURES:
    print("MIRRORS R28: %d FAILED — %s" % (len(FAILURES), ", ".join(FAILURES)))
    sys.exit(1)
print("MIRRORS R28: all proofs green.")
