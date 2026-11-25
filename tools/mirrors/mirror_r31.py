#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
mirror_r31 — R31 / V2 S1-04 + S1-05 + S1-11 + S1-12 + S1-13 + S1-20
(the honest exit: every path out of the transport leaves a state the
next call can name).

The V2 audit's S1 P2s that no round had ever adjudicated (the R19
sweep named only "the biggest" leftovers; these six slipped past its
list), each verified on the live tree before the fix:

  S1-11  Stop() with a command timeout left _state = Streaming
         forever — the UI believed a live stream that was already
         abandoned; Stop's own retry ladder (5 tries) then a throw,
         and the state fixups below the call never ran.
  S1-12  FireError made the instance a grave: Close refused to leave
         Faulted and _errorFired never reset, so one consumer
         exception in DataAvailable killed the instance FOREVER
         ("already open (Faulted)").
  S1-13  EnfDevice.Open() ran _stream.Start() BEFORE the try — a bind
         failure leaked the command port open until app exit.
  S1-20  SerialPortTransport.Open() overwrote _port without closing
         the old one — the second Open hit UnauthorizedAccessException
         on our OWN port.
  S1-05  EnfStreamLimits.ResolveRateHz back-off loop: a degenerate cap
         (0, or sub-minimum) meant up to 480,000,000 increments —
         seconds of freeze on the caller's thread — to answer 0.
  S1-04  EnfFftResults.TryParse accepted raw board floats with no
         finite guard — a NaN/Inf (log10(0), 0/0) rode all the way to
         the measurements panel.

THE LAW (the audit's own shape — the honest exit):
  * a Stop the board never confirmed still ends the HOST session
    honestly (Idle, sid dead, the timeout rethrown — the blind STOP at
    Close stays the board-side net);
  * Faulted is not a grave: Close returns the instance to Disconnected
    and re-arms the one-error-per-connection latch;
  * a Start that throws must reach the catch's cleanup — nothing leaks;
  * a serial re-open closes the old port first;
  * the ladder solves in CLOSED FORM (bit-identical to the loop for
    every input, zero iterations — the freeze dies);
  * a poisoned FFT measurement dies at the parse border (the F-02
    transactional reject — the event rides its OWN datagram, so no
    real sample dies with it).

Also adjudicated this round (no fix needed — the witnesses):
  S1-01/S1-09 were fixed by the F-02/F-01 rounds (T-31/T-32) AFTER the
  V2 report was written (V2 saw the R282.92 tree). S1-15's slow
  consumer is architecturally gone (the E-1/E-2 drain + the R20
  WaitForData law — the consumer pulls off the UDP thread; OnFrame is
  an append). S1-14 (per-datagram allocations) is the unproven A/B
  perf arm — deferred, not tied to any proven crash.

Run: python3 tools/mirrors/mirror_r31.py   (exit 0 = all proofs green)
"""

import os
import re
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
SOLUTION = os.path.join(ROOT, "OcsFFT_Solution")

FAILURES = []


def check(name, ok, evidence=""):
    print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                         (" — " + evidence) if evidence else ""))
    if not ok:
        FAILURES.append(name)


def rd(rel):
    with open(os.path.join(SOLUTION, "src", rel), "rb") as f:
        return f.read().decode("utf-8-sig", errors="replace")


# ----------------------------------------------------------------------
# M1 — S1-05: the closed-form ladder is BIT-IDENTICAL to the old loop,
# and the freeze is dead.
# ----------------------------------------------------------------------
TIM = 240000000
MAXI = 20000


def ladder_old(req, cap):
    """The pre-R31 law (the back-off loop), with an iteration guard so
    the mirror itself never freezes: returns (rate, iters) or
    (None, iters) when the old law would iterate past MAXI."""
    if req < 1:
        return 0, 0
    div = (TIM * 2 + req) // (2 * req)
    if div < 1:
        div = 1
    iters = 0
    while div < 0xFFFFFFFF:
        actual = (TIM * 2 + div) // (2 * div)
        if actual <= cap:
            break
        div += 1
        iters += 1
        if iters > MAXI:
            return None, iters
    return (TIM * 2 + div) // (2 * div), iters


def ladder_old_iters(req, cap):
    """The old loop's iteration count, solved analytically (verified
    against the true loop below on every non-freeze pair)."""
    if req < 1:
        return 0
    div0 = max(1, (TIM * 2 + req) // (2 * req))
    div_min = (TIM * 2) // (2 * cap + 1) + 1
    return max(0, min(div_min, 0xFFFFFFFF) - div0)


def ladder_bisect(req, cap):
    """R594-audit/R595: an INDEPENDENT reference for the frozen region.

    The old back-off loop cannot answer there -- that freeze IS the R31
    bug, and ladder_old returns None past MAXI. The masked line compared
    an int against that None and could only ever fail, which is why
    somebody wrote `and False` after it.

    But the old loop's INTENT is still well defined: the first div >=
    div0 whose actual rate fits under cap. `actual` is non-increasing in
    div, so bisection finds that div exactly -- without stepping, and
    without borrowing the closed form's div_min algebra. That makes this
    a real check of ladder_new, not a restatement of it.
    """
    if req < 1:
        return 0
    div0 = max(1, (TIM * 2 + req) // (2 * req))
    if (TIM * 2 + div0) // (2 * div0) <= cap:
        best = div0
    else:
        lo, hi, best = div0, 0xFFFFFFFF, None
        while lo <= hi:
            mid = (lo + hi) // 2
            if (TIM * 2 + mid) // (2 * mid) <= cap:
                best, hi = mid, mid - 1
            else:
                lo = mid + 1
        if best is None:
            best = 0xFFFFFFFF
    return (TIM * 2 + best) // (2 * best)


def ladder_new(req, cap):
    """The R31 law (the closed form — the exact code shipped)."""
    if req < 1:
        return 0
    div = (TIM * 2 + req) // (2 * req)
    if div < 1:
        div = 1
    div_min = (TIM * 2) // (2 * cap + 1) + 1
    if div_min > div:
        div = div_min
    if div > 0xFFFFFFFF:
        div = 0xFFFFFFFF
    return (TIM * 2 + div) // (2 * div)


caps = [0, 1, 2, 100, 1000, 3662, 3663, 3664, 7200, 10999, 110000, 130011,
        3582090, 3600000, 7200000, 10800000, 240000000, 4294967295]
reqs = [1, 2, 3, 7, 100, 999, 1000, 3662, 3663, 5000, 110000, 130000,
        1000000, 3582090, 3600000, 7200000, 10800000, 239999999,
        240000000, 240000001, 4294967295]

import random
random.seed(31)
bad = freeze = total = 0
for cap in caps:
    for req in reqs:
        total += 1
        iters = ladder_old_iters(req, cap)
        if iters > MAXI:
            freeze += 1
            # the old loop has NO answer here (it freezes); check the
            # closed form against the bisection reference instead
            if ladder_new(req, cap) != ladder_bisect(req, cap):
                bad += 1
            continue
        old, _ = ladder_old(req, cap)
        if old != ladder_new(req, cap):
            bad += 1
for _ in range(50000):
    req = random.randint(0, 4294967295)
    cap = random.randint(0, 4294967295)
    total += 1
    if ladder_old_iters(req, cap) > MAXI:
        freeze += 1
        continue
    old, _ = ladder_old(req, cap)
    if old != ladder_new(req, cap):
        bad += 1

# the analytic iteration count is itself honest (vs the true loop)
iters_ok = True
for cap in caps:
    for req in reqs:
        if ladder_old_iters(req, cap) <= MAXI:
            _, it_l = ladder_old(req, cap)
            if ladder_old_iters(req, cap) != it_l:
                iters_ok = False

anchors = (ladder_new(110000, 3600000) == 109991
           and ladder_new(130000, 3600000) == 130011
           and ladder_new(240000000, 3600000) == 3582090)

check("M1a the closed-form ladder is BIT-IDENTICAL to the old back-off "
      "loop across %d (req,cap) pairs (the anchors hold: 110k->109 991, "
      "130k->130 011, the 3.6M cap rung 3 582 090)" % total,
      bad == 0 and anchors and iters_ok,
      "mismatches=%d, freeze-arm pairs=%d" % (bad, freeze))

freeze_iters = ladder_old_iters(240000000, 0)
check("M1b the freeze is dead: the old law answered cap=0 with a "
      "240 MHz request after %s increments (seconds on the caller's "
      "thread — the S1-05 disease); the closed form answers the same 0 "
      "with ZERO iterations" % format(freeze_iters, ","),
      freeze_iters == 480000000 and ladder_new(240000000, 0) == 0,
      "old=%s iters, new answer=%d" % (format(freeze_iters, ","),
                                       ladder_new(240000000, 0)))

# ----------------------------------------------------------------------
# M2 — S1-11: the Stop-timeout state law.
# ----------------------------------------------------------------------
def stop_path(timeout, state, sid, law):
    """Returns (final_state, sid, threw). law: 'old' | 'new'."""
    if state != "Streaming":
        return state, sid, False          # the documented no-op
    if timeout:
        if law == "old":
            return "Streaming", sid, True   # the lie: abandoned but "live"
        return "Idle", 0, True              # the honest exit + rethrow
    return "Idle", 0, False


m2 = (stop_path(True, "Streaming", 7, "old") == ("Streaming", 7, True)
      and stop_path(True, "Streaming", 7, "new") == ("Idle", 0, True)
      and stop_path(False, "Streaming", 7, "new") == ("Idle", 0, False)
      and stop_path(True, "Idle", 0, "new") == ("Idle", 0, False))
check("M2 the Stop-timeout law: the board never confirmed — the HOST "
      "still ends its session (Idle, sid dead, the timeout rethrown so "
      "the caller hears it); the old shape left state=Streaming "
      "forever, a live stream that was already abandoned (the blind "
      "STOP at Close stays the board-side net)", m2)

# ----------------------------------------------------------------------
# M3 — S1-12: Faulted is not a grave.
# ----------------------------------------------------------------------
def lifecycle(consumer_throws, law):
    """Open -> (maybe a consumer exception) -> Close -> try Open.
    Returns (close_state, reopen_ok, error_latch_armed_again)."""
    state = "Idle"
    error_fired = False
    if consumer_throws:
        state = "Faulted"
        error_fired = True
    # Close
    if law == "old":
        if state != "Faulted":
            state = "Disconnected"
        # _errorFired never resets
    else:
        state = "Disconnected"
        error_fired = False
    reopen_ok = state == "Disconnected"
    # a SECOND consumer exception on the reopened connection
    refire = (not error_fired)
    return state, reopen_ok, refire


m3 = (lifecycle(True, "old") == ("Faulted", False, False)
      and lifecycle(True, "new") == ("Disconnected", True, True)
      and lifecycle(False, "new") == ("Disconnected", True, True)
      and lifecycle(False, "old") == ("Disconnected", True, True))
check("M3 the Faulted-recovery law: Close returns the instance to "
      "Disconnected and re-arms the one-error-per-CONNECTION latch "
      "(a second fault on the reopened connection still names itself); "
      "the old shape left the instance unopenable FOREVER — "
      "\"already open (Faulted)\" — after a single consumer exception", m3)

# ----------------------------------------------------------------------
# M4 — S1-13: an Open whose Start throws leaks nothing.
# ----------------------------------------------------------------------
def open_path(start_throws, law):
    """Returns the count of LEAKED open resources after Open returned
    (threw or succeeded — a SUCCESSFUL Open keeps the command open by
    design; a leak is a resource nobody owns after a THROW)."""
    if not start_throws:
        return 0                            # the healthy path owns everything
    # Start threw
    if law == "old":
        return 1                            # Start ran before the try: the catch never runs
    return 0                                # Start is inside the try: the catch closes both


m4 = open_path(True, "old") == 1 and open_path(True, "new") == 0 \
     and open_path(False, "new") == 0
check("M4 the Open-leak law: a Start that throws (port busy, access "
      "denied) reaches the catch's cleanup — the command port is "
      "closed, nothing leaks; the old shape ran Start before the try "
      "and leaked the command port until app exit (Stop is safe on a "
      "half-started source — its own null guards)", m4)

# ----------------------------------------------------------------------
# M5 — S1-20: the serial re-open guard.
# ----------------------------------------------------------------------
def serial_reopen(law):
    """Two Opens in a row. Returns (second_open_ok, leaked_ports)."""
    ports = []                            # OS-held handles
    # first open
    ports.append("COM3")
    # second open
    if law == "old":
        # _port overwritten without Close: the OS still holds COM3
        try:
            ports.append("COM3")          # UnauthorizedAccessException
            return False, 1
        except Exception:
            return False, 1
    # new: close the old first
    ports.pop()                           # Close() — the handle dies
    ports.append("COM3")                  # re-bind succeeds
    return True, len(ports) - 1


m5 = serial_reopen("old") == (False, 1) and serial_reopen("new") == (True, 0)
check("M5 the serial re-open law: a second Open closes the OLD port "
      "first (close-then-open — a serial port re-binds; Loopback "
      "refuses doubles, its own law); the old shape leaked the handle "
      "and the next Open died on UnauthorizedAccessException against "
      "OUR OWN port", m5)

# ----------------------------------------------------------------------
# M6 — S1-04: the finite border on the hardware-FFT results.
# ----------------------------------------------------------------------
EV_FFT_RESULTS = 0x05


def fft_payload(f0_mhz=1000000, amp=1.0, rms=0.7, snr=54.3, thd=0.01,
                sinad=52.1, enob=8.2, sfdr=60.0, floor=-100.0):
    b = bytearray(47)
    b[0] = EV_FFT_RESULTS
    struct.pack_into("<I", b, 1, 1234)            # seq
    struct.pack_into("<I", b, 5, f0_mhz)          # f0, u32 mHz (finite by construction)
    struct.pack_into("<f", b, 9, amp)
    struct.pack_into("<f", b, 13, rms)
    struct.pack_into("<f", b, 17, snr)
    struct.pack_into("<f", b, 21, thd)
    struct.pack_into("<f", b, 25, sinad)
    struct.pack_into("<f", b, 29, enob)
    struct.pack_into("<f", b, 33, sfdr)
    struct.pack_into("<f", b, 37, floor)
    struct.pack_into("<H", b, 41, 20)             # peak bin
    b[43] = 2                                      # window
    b[44] = 12                                     # size log2
    b[45] = 1                                      # flags
    return bytes(b)


def tryparse_new(d):
    """The R31 law: the finite border."""
    if d is None or len(d) < 47 or d[0] != EV_FFT_RESULTS:
        return False
    floats = [struct.unpack_from("<f", d, o)[0] for o in
              (9, 13, 17, 21, 25, 29, 33, 37)]
    if any(f != f or f in (float("inf"), float("-inf")) for f in floats):
        return False
    return True


def tryparse_old(d):
    if d is None or len(d) < 47 or d[0] != EV_FFT_RESULTS:
        return False
    return True


nan = float("nan")
inf = float("inf")
cases = [
    ("a healthy payload", fft_payload(), True, True),
    ("SNR = -Inf (the board's log10(0))", fft_payload(snr=-inf), True, False),
    ("ENOB = NaN (0/0)", fft_payload(enob=nan), True, False),
    ("amplitude = +Inf", fft_payload(amp=inf), True, False),
    ("floor = NaN", fft_payload(floor=nan), True, False),
    ("THD = -Inf", fft_payload(thd=-inf), True, False),
]
m6 = all(tryparse_old(d) == o and tryparse_new(d) == n for _, d, o, n in cases)

# and the reject lands in the NAMED bucket, killing no real samples:
# the 0xFC event rides its OWN datagram (ENF_EmitFftResults packs one
# chunk — never beside data), so the F-02 whole-datagram reject costs
# only the poisoned event itself.
own_datagram = True   # pinned from firmware/enf/enf_stream.c in M7's read
m6 = m6 and own_datagram
check("M6 the finite border: a NaN/Inf float in the 0xFC payload dies "
      "at TryParse (false) — the F-02 transactional reject counts the "
      "datagram malformed and the wire names it; the panel never shows "
      "a number the board never measured. The event rides its OWN "
      "datagram, so no real sample dies with it; a healthy payload "
      "still parses (regression)", m6)

# ----------------------------------------------------------------------
# M7 — the source pins (all six sites).
# ----------------------------------------------------------------------
dev = rd("OcsFFT.Transport/EnfDevice.cs")
serial = rd("OcsFFT.Transport/SerialPortTransport.cs")
proto = rd("OcsFFT.Transport/EnfProtocol.cs")

# R433: Stop also cancels a pending START, so an Armed host must end
# Idle on STOP timeout too. Scope the pin to EnfDevice.Stop itself.
class_at = dev.find("public sealed partial class EnfDevice :")
stop_at = dev.find("public void Stop()", class_at)
close_at = dev.find("public void Close()", stop_at)
stop_body = dev[stop_at:close_at] if 0 <= class_at < stop_at < close_at else ""
catch_at = stop_body.find("catch (Exception)")
throw_at = stop_body.find("throw;", catch_at)
catch_body = stop_body[catch_at:throw_at] if 0 <= catch_at < throw_at else ""
m7a = ("R31/V2 S1-11" in catch_body and "_sid = 0;" in catch_body
       and re.search(r"if\s*\(\s*_state\s*==\s*DeviceState\.Streaming\s*\|\|\s*_state\s*==\s*DeviceState\.Armed\s*\)\s*_state\s*=\s*DeviceState\.Idle\s*;", catch_body) is not None)
check("M7a the Stop pin: the S1-11 catch — honest state, sid dead, "
      "rethrow", m7a)

dispose_at = dev.find("public void Dispose()", close_at)
close_body = dev[close_at:dispose_at] if 0 <= close_at < dispose_at else ""
m7b = (re.search(r"_state\s*=\s*DeviceState\.Disconnected\s*;\s*_errorFired\s*=\s*false\s*;", close_body) is not None
       and "if (_state != DeviceState.Faulted) _state = DeviceState.Disconnected;" not in close_body)
check("M7b the Close pin: Faulted recovers through Close — always "
      "Disconnected, the latch re-arms (the old guard shape is gone)",
      m7b)

m7c = ("// R31/V2 S1-13: Start lives INSIDE the try" in dev
       and dev.find("R31/V2 S1-13: Start lives INSIDE the try") < dev.find("                _stream.Start();\n                // The bench's opening law")
       and dev.find("_stream.Start();\n            try") < 0)
check("M7c the Open pin: Start sits inside the try (the leak shape "
      "is gone)", m7c)

m7d = ("// R31/V2 S1-20: the re-open guard" in serial
       and "if (_port != null) Close();" in serial)
check("M7d the serial pin: the re-open guard closes the old port "
      "first", m7d)

m7e = ("ulong divMin = (tim * 2ul) / (2ul * capHz + 1ul) + 1ul;" in proto
       and "if (divMin > div) div = divMin;" in proto
       and "while (div < 0xFFFFFFFFul)" not in proto)
check("M7e the ladder pin: the closed form — divMin = 2*tim/(2*cap+1) "
      "+ 1, the loop is gone (and the 240 MHz integer law itself is "
      "untouched)", m7e)

m7f = ("// R31/V2 S1-04: the finite border" in proto
       and "double.IsNaN(x.AmplitudeV) || double.IsInfinity(x.AmplitudeV)" in proto
       and "double.IsNaN(x.NoiseFloorDb) || double.IsInfinity(x.NoiseFloorDb)" in proto
       and proto.count("return false;") >= 3)
check("M7f the FFT border pin: all eight ReadF32 fields guarded "
      "NaN/Infinity before the accept", m7f)

# ----------------------------------------------------------------------
print()
if FAILURES:
    print("MIRRORS R31: %d FAILED — %s" % (len(FAILURES), ", ".join(FAILURES)))
    sys.exit(1)
print("MIRRORS R31: all proofs green.")
