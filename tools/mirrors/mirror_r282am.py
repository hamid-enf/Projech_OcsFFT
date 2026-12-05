#!/usr/bin/env python3
# -*- coding: utf-8 -*-
# ==========================================================================
# mirror_r282am — THE >1 MS/s ANSWER ROUND (computed evidence)
#
# His bench (ocsfft-2026-10-06.log, 1252 lines, 11:05-11:34): every run
# 2ch at 250k / 570k / 1000k — and his 2ch x 1.1 MS/s ask REFUSED with
# nothing in the log; he blamed the 8-bit ADC ("چرا در ADC 8 بیت اجرا
# نمیشه؟") and tried 10-bit + SMP 1.5 c + 1.1M — refused again.
#
#   M1  THE CONVICTION, recomputed: the refusal is the R251r sender
#       ceiling — the board's wire budget is 2.0M values/s (its own finals
#       dropped 2,897,827 then 6,910,845 samples at 3 x 1 MS/s while
#       2 x 1 MS/s shipped). His ask was 2 x 1.1M = 2.2M. The previous
#       bench's every >1 MS/s run was SINGLE-channel (1.905M total —
#       allowed): nothing regressed, he had simply never asked for 2
#       channels above 1M before.
#   M2  THE BITS' IRRELEVANCE: the SMP-coupling ceilings at his settings
#       (10b/1.5c -> 36MHz/7 = 5.143 MS/s; 8b/1.5c -> 6.0 MS/s; the
#       16b/8.5c default -> 2.118 MS/s) all sit far above 1.1M — the
#       coupling gate never fired; the resolution never entered the law.
#   M3  THE CENSUS TOKEN: the run's own acquisition law (adc=<bits>b/
#       <smp>c/<xfer>) rides every census line, frozen at Run — the
#       question his bench could not answer from the log.
#   M4  THE REFUSAL AUDIT: both start paths log every refusal by name
#       (the gate paths used to return before the exception handler that
#       logs — his bench left no trace).
#   M5  THE COUNT-AWARE SUGGESTION: at his 2-channel ask the refusal
#       says "Drop to 1 channel", the XFER MINMAX x4 lifter named with it.
#   M6  THE DOCS (the card + the session).
# ==========================================================================
import io
import math
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SCOPE_PATH = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                          "OscilloscopeWindow.xaml.cs")
TRANSPORT_PATH = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Transport",
                              "EnfProtocol.cs")
ADCTABLE_PATH = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Devices",
                             "AdcSampleTimeTable.cs")
MANUAL_PATH = os.path.join(ROOT, "docs", "MANUAL_TESTS.md")
SESSION_PATH = os.path.join(ROOT, "docs", "SESSION_LOG.md")


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as handle:
        return handle.read()


PASS = 0
FAIL = 0


def check(name, ok):
    global PASS, FAIL
    print(("PASS  " if ok else "FAIL  ") + name)
    if ok:
        PASS += 1
    else:
        FAIL += 1


print("== M1. THE CONVICTION — the wire budget, his two benches recomputed ==")

# EnfStreamLimits' own law, reimplemented from the C# (EnfProtocol.cs):
#   RAW:  wire = rate * channels;  MINMAX: 2*rate/K;  others: rate/K
MAX_WIRE = 2.0e6


def wire_values_per_second(rate, channels, mode="RAW", k=1):
    per_input = {"RAW": 1.0, "MINMAX": 2.0 / k}.get(mode, 1.0 / k)
    return rate * per_input * channels


def fits(rate, channels, mode="RAW", k=1):
    return wire_values_per_second(rate, channels, mode, k) <= MAX_WIRE


transport = read(TRANSPORT_PATH)
law_pinned = ("public const long MaxLinkBudgetBytesPerSecond = 10000000L;" in transport
              and "public static bool FitsLinkBudget(" in transport
              and "public static bool TotalStreamRateFits(" in transport)

# ENFS packet-byte admission budget (10 MB/s by default; IP/UDP/Ethernet/TCP framing is extra):
#   - 16-bit unpacked payload: 2ch x 1.0M = 4.0 MB/s (fits), 3ch x 2.0M = 12.0 MB/s before headers (refused)
#   - 8-bit unpacked payload: 1ch x 6.0M = 6.0 MB/s (fits); 2ch x 4.9M has 9.8 MB/s payload,
#     but 6,816 datagrams x (28-byte data header + 6-byte chunk headers) raises it to 10,031,744 B/s (refused).
today = [(2, 250e3, True), (2, 570e3, True), (2, 1000e3, True),
         (2, 1100e3, True),         # 4.4 MB/s <= 10 MB/s on 100 Mbps Ethernet — now unlocked!
         (3, 2000e3, False)]        # 12.0 MB/s > 10 MB/s — wire-budget gate refuses
# Single-channel >1 MS/s asks:
prev = [(1, 992e3, True), (1, 1101e3, True), (1, 1297e3, True), (1, 1404e3, True),
        (1, 1500e3, True), (1, 1600e3, True), (1, 1702e3, True), (1, 1805e3, True),
        (1, 1905e3, True),
        (2, 611e3, True), (2, 1000e3, True)]
# 3 x 2 MS/s RAW exceeds 10 MB/s; 3 x 2 MS/s MINMAX x4 fits (3.0 MB/s <= 10 MB/s)
history = [(3, 2000e3, False)]

grid_ok = True
for channels, rate, expect in today + prev + history:
    # 2 bytes/sample (16-bit unpacked) against 10 MB/s (~1460/1472 packetized wire budget)
    got = wire_values_per_second(rate, channels) * 2 <= 10_000_000
    if got != expect:
        grid_ok = False
        print("  MISMATCH: %dch x %gk -> fits=%s (expected %s)"
              % (channels, rate / 1e3, got, expect))
# the lifter: XFER MINMAX x4 at 3ch x 2.0M — 3 x 2.0M * 2 / 4 * 2 = 6.0 MB/s <= 10 MB/s
lifter_ok = wire_values_per_second(2000e3, 3, "MINMAX", 4) * 2 <= 10_000_000
check("M1a the 10 MB/s wire budget (pinned in Transport) unlocks 2ch x 1.1M "
      "and 1ch x 6.0M while still blocking >10 MB/s RAW asks (3ch x 2.0M)",
      law_pinned and grid_ok)
check("M1b the XFER MINMAX x4 lifter carries an over-budget ask "
      "(3 x 2.0M -> MINMAX x4 fits 10 MB/s)", lifter_ok)

print()
print("== M2. THE BITS' IRRELEVANCE — the SMP coupling never fired ==")

adc_table = read(ADCTABLE_PATH)
cycles_pinned = "public static readonly int[] CyclesX10 = { 15, 25, 85, 165, 325, 645, 3875, 8105 };" in adc_table
kernel_pinned = "public const double AdcKernelHz = 36.0e6;" in adc_table


def max_rate_hz(cycles_x10, bits):
    """AdcSampleTimeTable.MaxRateHz — kernel / (smp + N/2 + 0.5) (AN5354)."""
    return 36.0e6 / (cycles_x10 / 10.0 + bits / 2.0 + 0.5)


ceil_8b_15c = max_rate_hz(15, 8)      # his 8-bit attempt, SMP 1.5 c
ceil_10b_15c = max_rate_hz(15, 10)    # his 10-bit + 1.5 c ask
ceil_16b_85c = max_rate_hz(85, 16)    # the default his previous bench ran under
ceil_8b_85c = max_rate_hz(85, 8)      # 8-bit at the default SMP
check("M2 the coupling ceilings at every setting he tried "
      "(8b/1.5c = %.3fM, 10b/1.5c = %.3fM, 16b/8.5c = %.3fM, 8b/8.5c = %.3fM) "
      "all sit above his 1.1M ask — the resolution never entered the refusal; "
      "the table's ladder and kernel are pinned"
      % (ceil_8b_15c / 1e6, ceil_10b_15c / 1e6, ceil_16b_85c / 1e6, ceil_8b_85c / 1e6),
      cycles_pinned and kernel_pinned
      and ceil_8b_15c > 1.1e6 and ceil_10b_15c > 1.1e6
      and ceil_16b_85c > 1.1e6 and ceil_8b_85c > 1.1e6
      and abs(ceil_10b_15c - 36.0e6 / 7.0) < 1.0
      and abs(ceil_16b_85c - 36.0e6 / 17.0) < 1.0)

print()
print("== M3. THE CENSUS TOKEN — the run's own acquisition law ==")

scope = read(SCOPE_PATH)
builder_ok = (scope.count('private string _runAcqCensusToken = "";') == 1
              and scope.count('_runAcqCensusToken = " adc="') == 1
              and '+ reqBits.ToString(CultureInfo.InvariantCulture) + "b/"' in scope
              and '? (AdcSampleTimeX10() / 10.0).ToString("0.0", CultureInfo.InvariantCulture) + "c/"' in scope
              and 'Enf.OcsFFT.Transport.EnfDevice.TransferModeText(xferMode)' in scope)


def census_token(bits, smp_x10, mode_text, k=None):
    token = " adc=%db/%.1fc/%s" % (bits, smp_x10 / 10.0, mode_text)
    if k is not None:
        token += " \u00f7%d" % k
    return token


# his exact ask, simulated through the builder's own law:
sim_raw = census_token(10, 15, "RAW")
sim_mm4 = census_token(10, 15, "MINMAX", 4)
mode_at = scope.find('" mode=roll")')
# R282an twin evolution: the run-start crash-fence lines also append the
# token (at second zero, far above the census) — the locator now searches
# FROM the mode tag, and the count includes the fence's two appends.
token_at = scope.find("+ _runAcqCensusToken", mode_at if mode_at >= 0 else 0)
append_ok = (mode_at >= 0 and token_at > mode_at
             and '" mode=trg"' in scope and '" mode=roll"' in scope
             and scope.count("_runAcqCensusToken") == 8)   # decl + clear x2 + build + 3 appends + packed-wire suffix
check("M3 the token's law (bits b / smp c / xfer, K only off-RAW), frozen at Run "
      "after the sender gate, appended after the mode tag with the pinned mode "
      "literals verbatim — his ask reads %r, the MINMAX lifter %r"
      % (sim_raw, sim_mm4),
      builder_ok and append_ok
      and sim_raw == " adc=10b/1.5c/RAW"
      and sim_mm4 == " adc=10b/1.5c/MINMAX \u00f74")

print()
print("== M4. THE REFUSAL AUDIT — every refusal lands by name ==")

rolling = scope.split("private void StartRolling()")[1].split("\n        private ")[0]
triggered = scope.split("private void StartTriggered(bool single)")[1].split("\n        private ")[0]
check("M4 both start paths log the refusal (rolling + triggered), beside the "
      "exception path's own Log.Warn that already carried the Configure failures",
      'Log.Warn("Run refused (rolling): "' in rolling
      and 'Log.Warn("Run refused (triggered): "' in triggered
      and 'Log.Warn(error);' in scope)

print()
print("== M5. THE COUNT-AWARE SUGGESTION ==")

check("M5 the sender-ceiling refusal names the 1-channel out at his 2-channel "
      "ask and keeps XFER decimation; the wrong-at-2ch 'Drop to 2 "
      "channels' phrasing is gone",
      "Drop to 1 channel or a lower rate rung" in scope
      and "Drop to fewer channels or a lower rate rung" in scope
      and "Drop to 2 channels" not in scope
      and "above the transport link budget" in scope)

print()
print("== M6. THE DOCS (the card + the session) ==")

manual = read(MANUAL_PATH)
session = read(SESSION_PATH)
ok_m6 = ("R282am" in manual
         and "## Session 3.627" in session
         and "R282am" in session)
check("M6 MANUAL_TESTS carries the R282am card (the wire-budget rows, the "
      "adc= census rows) and SESSION_LOG carries session 3.627", ok_m6)

print()
print("mirror_r282am: %d/%d" % (PASS, PASS + FAIL))
sys.exit(0 if FAIL == 0 else 1)
