#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r282q — the twin of the acquisition-honesty round.

His bench (the message's whole middle): «110 کیلو اصلا ران نمیشه ... میگه
set acquisition config echo mismatch value differ from the request» while
100/120/150/200/250 kHz all ran. THE ROOT: the firmware's echo is the
RESOLVED truth (enf_config.c: ENF_ResolveRate — the request lands on the
240 MHz timer ladder and the echo carries the ACTUAL), but the host
demanded echo == request, so every off-ladder rate read as a stale answer
and the run NEVER STARTED.

  A. THE LADDER, re-derived in the twin's own integer law — and checked
     against the C battery's own goldens (test_host.c) + his bench rates.
  B. THE ACCEPTANCE LAW in the sources: the echo verifies against the
     ladder's twin (or the request itself); the effective grid reads the
     ECHO, never the request; the summary names requested -> actual.
  C. THE READOUTS: FormatFreqHz carries three decimals (his «دقت سه
     رقم»), the FFT's live tone publishes to the hub and the scope's
     chip + measurements row carry it beside the edge-counter's number,
     and the census prints lag= (the backlog AS SECONDS — the number a
     65-second stall prints on its own).
"""
import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
CHECKS = []


def check(name, ok, detail=""):
    CHECKS.append((bool(ok), name, detail))


def src(rel):
    path = os.path.join(ROOT, rel)
    with open(path, "rb") as f:
        data = f.read()
    if data.startswith(b"\xef\xbb\xbf"):
        data = data[3:]
    return data.decode("utf-8", errors="replace")


TIM = 240000000


def resolve_rate(requested, cap):
    """The C law, integer for integer: ENF_ResolveRate's twin."""
    if requested < 1:
        return 0
    div = (TIM * 2 + requested) // (2 * requested)
    if div < 1:
        div = 1
    while div < 0xFFFFFFFF:
        actual = (TIM * 2 + div) // (2 * div)
        if actual <= cap:
            break
        div += 1
    return (TIM * 2 + div) // (2 * div)


def law_a_ladder():
    # A1 the C battery's own goldens (test_host.c 503-509)
    goldens = [(1000000, 3600000, 1000000),
               (3600000, 3600000, 3582090),
               (7200000, 7200000, 7058824),
               (10800000, 10800000, 10434783),
               (100, 3600000, 100)]
    ok = all(resolve_rate(r, c) == w for r, c, w in goldens)
    check("A1: the twin reproduces the C battery's five ladder goldens "
          "(1 MHz exact · 3.6 MHz -> 3 582 090 · 7.2 MHz -> 7 058 824 · "
          "10.8 MHz -> 10 434 783 · 100 Hz exact)", ok)

    # A2 his bench rates: the exact set runs, the off-ladder set resolves
    bench = [(100000, 100000), (120000, 120000), (150000, 150000),
             (200000, 200000), (250000, 250000),      # all ran on his bench
             (110000, 109991), (130000, 130011)]      # both REFUSED to run
    ok = all(resolve_rate(r, 3600000) == w for r, w in bench)
    check("A2: his bench's own pattern — 100/120/150/200/250 kHz are "
          "ladder-EXACT (that is why they ran), 110 kHz -> 109 991 "
          "(−9 Hz, −81.8 ppm) and 130 kHz -> 130 011 (+10.8 Hz, "
          "+83.3 ppm) — the honest rungs the old law called stale", ok)

    # A3 the back-off: a request above the mode cap backs the divisor off
    r = resolve_rate(3599999, 3600000)
    check("A3: the cap back-off holds (a 3 599 999 request resolves "
          "under the 3.6 MHz cap)", 0 < r <= 3600000,
          "resolved %d" % r)


def law_b_sources():
    proto = src("OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs")
    dev = src("OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs")
    test = src("OcsFFT_Solution/src/OcsFFT.Transport/EnfDeviceSelfTest.cs")

    check("B1: the twin lives in EnfStreamLimits with the mode-0 cap",
          "public static uint ResolveRateHz(uint requestedHz, uint capHz)" in proto
          and "public const uint AcqMode0CapHz = 24000000;" in proto
          and "(tim * 2ul + requestedHz) / (2ul * requestedHz)" in proto)
    check("B2: the acceptance verifies against the LADDER, not the request",
          "uint resolvedRate = EnfStreamLimits.ResolveRateHz(config.RateHz," in dev
          and "(echoed.RateHz != config.RateHz && echoed.RateHz != resolvedRate)" in dev)
    check("B3: the app's grid reads the ECHO (the meters, the FFT axis, "
          "every frequency), and the request is kept for the delta",
          "_requestedRateHz = config.RateHz;" in dev   # R64: the group rides the gate (backed fields)
          and "EnfStreamLimits.EffectiveSampleRateHz(" in dev
          and "echoed.RateHz, echoed.Transfer, decimKR64" in dev)   # R64: the local twin of the same echo law
    check("B4: the applied-settings summary names requested -> actual",
          '" (req " + (config.RateHz / 1000.0)' in dev
          and '"+ " Hz)"' in dev.replace(" ", "") or '" Hz)"' in dev)
    check("B5: the fake board carries the ladder (ResolveEchoRate) and "
          "the lying-echo override, and the battery pins all three rows",
          "public bool ResolveEchoRate;" in test
          and "public uint RateEchoOverride;" in test
          and "110 kHz resolves on the ladder" in test
          and "requested -> actual" in test
          and "neither request nor rung" in test)


def law_c_readouts():
    fft = src("OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs")
    hub = src("OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs")
    scope = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")

    check("C1: FormatFreqHz carries three decimals above 1 kHz "
          "(10.466k, not 10.47k — his «دقت سه رقم»)",
          'ToString("0.000", CultureInfo.InvariantCulture) + "k"' in fft)
    check("C2: the analyzer publishes its LIVE tone to the hub "
          "(the lobe-fit value, the tapped channel)",
          "ReportSpectrumPeak(_liveChannel, f0Live)" in fft)
    check("C3: the hub carries the report + the fresh read (a stale "
          "report ages out by its timestamp)",
          "public static void ReportSpectrumPeak(int channel, double fundamentalHz)" in hub
          and "public static double SpectrumPeakHz(int channel, double maxAgeSeconds)" in hub)
    check("C4: the scope's quick chip AND the measurements row carry the "
          "FFT's number beside the edge-counter's",
          '"  \\u00b7  FFT " + FormatFrequency(fftHz)' in scope
          and '" \\u00b7 FFT " + FormatFrequency(fftHz)' in scope)
    check("C5: the census prints lag= — the backlog AS SECONDS of signal "
          "(the number a 65-second stall prints on its own)",
          '" lag=" + (_activeSampleRate > 0' in scope
          and '"s"' in scope)


def main():
    law_a_ladder()
    law_b_sources()
    law_c_readouts()

    print()
    for ok, name, detail in CHECKS:
        print("%s  %s" % ("PASS" if ok else "FAIL", name))
        if detail:
            print("      %s" % detail)
    failed = sum(1 for ok, _, _ in CHECKS if not ok)
    print()
    print("=" * 64)
    print("RESULT: %d/%d%s" % (len(CHECKS) - failed, len(CHECKS),
                               ("  (FAILURES: %s)" % ", ".join(
                                   n for ok, n, _ in CHECKS if not ok)) if failed else ""))
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
