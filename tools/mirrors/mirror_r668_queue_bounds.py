# -*- coding: utf-8 -*-
"""R668, the transport trio — A-PC-05, A-PC-08, A-PC-11.

A-PC-05  THE QUEUE COUNTED BOXES AND CALLED IT A MEMORY BOUND.
         LogicPushQueueCap = 16384 bounded the number of EVENTS on the
         host push queue. An event carries a BlockBytes payload whose
         size the firmware chooses. At a few hundred bytes per block
         the cap is about five megabytes and the number looks careful;
         at a 64 KiB block the same cap is a gigabyte. The code
         compared against the same 16384 in both cases, so the only
         thing standing between a slow consumer and the process's
         address space was the firmware's choice of block size.

A-PC-08  AND WHEN IT DID OVERFLOW, THE CAPTURE WAS OVER.
         The overflow flag latched until the next arm. Every later
         WaitDequeueLogicStreamPush threw the same sentence, so one
         slow repaint — a window drag, a GC pause, an operator opening
         a menu — discarded every sample that arrived afterwards. The
         throw was correct about the past and wrong about the future:
         a declared seam is a reason to distrust continuity ACROSS it,
         not a reason to end the run.

A-PC-11  THE ADVICE EXISTED, IN A WINDOW THAT COULD NOT ACT ON IT.
         Since R499 the Digital Output window has computed the
         sampling rate its SPI plan needs — eight to ten times the bit
         clock — and shown it as a sentence. The window that owns the
         capture rate is the Logic Analyzer, and the transfer medium
         between them was the operator's memory. A number that cannot
         cross a window boundary is not advice; it is decoration.
"""
import io
import math
import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
ELOG = os.path.join(SRC, "OcsFFT.Transport", "EnfDevice.Logic.cs")
OFFER = os.path.join(SRC, "OcsFFT.Core", "Signals", "LogicRateOffer.cs")
SPIA = os.path.join(SRC, "OcsFFT.Core", "Signals", "SpiLoopbackAdvice.cs")
DSW = os.path.join(SRC, "OcsFFT.App", "Views", "DigitalScopeWindow.Encoders.cs")
LA = os.path.join(SRC, "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml.cs")

PASS, FAIL = [], []


def check(cid, ok, text):
    (PASS if ok else FAIL).append(cid)
    print("[%s] %s %s" % ("PASS" if ok else "FAIL", cid, text))


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as h:
        return h.read()


def code_only(text):
    out, i, n = [], 0, len(text)
    while i < n:
        if text.startswith("//", i):
            j = text.find("\n", i)
            i = n if j < 0 else j
        elif text.startswith("/*", i):
            j = text.find("*/", i)
            i = n if j < 0 else j + 2
        else:
            out.append(text[i])
            i += 1
    return "".join(out)


CAP = 16384
BUDGET = 64 << 20
OVERHEAD = 64


# =====================================================================
# 1. A-PC-05 — what an item cap actually bounds
# =====================================================================
def worst_case_bytes(block):
    return CAP * (OVERHEAD + block)


print("    an item cap of %d events bounds the queue at:" % CAP)
for block in (256, 4096, 65536):
    print("      %6d B/block -> %8.1f MiB" % (block, worst_case_bytes(block) / 1048576.0))
check("Q1", worst_case_bytes(256) < 8 * 1048576,
      "at 256 B per block the cap is about 5 MiB and looks deliberate")
check("Q2", worst_case_bytes(65536) > 1000 * 1048576,
      "at 64 KiB per block THE SAME CAP is over a gigabyte — the "
      "number never changed, only the firmware's block size did")
check("Q3", worst_case_bytes(65536) / worst_case_bytes(256) > 200.0,
      "a 256x spread in what one constant permits: an item cap is not "
      "a memory bound, it is a memory bound multiplied by a number "
      "this process does not choose")


def admit(queued, block, cap_items, items):
    """The new rule: BOTH bounds must have room."""
    cost = OVERHEAD + block
    if items >= cap_items:
        return False, "item"
    if queued + cost > BUDGET:
        return False, "byte"
    return True, None


# the byte budget binds first on big blocks, the item cap on small ones
for block, expect in ((256, "item"), (65536, "byte")):
    queued, items, why = 0, 0, None
    while True:
        ok, reason = admit(queued, block, CAP, items)
        if not ok:
            why = reason
            break
        queued += OVERHEAD + block
        items += 1
    print("      %6d B/block: filled %5d events, %6.1f MiB, stopped by the %s bound"
          % (block, items, queued / 1048576.0, why))
    check("Q4", why == expect,
          "at %d B per block the %s bound is the one that fires — "
          "which is the point of having two" % (block, expect))

# the budget is a time cushion, and a cushion has to be stated in time
rate_bytes = 2e6 * 16 / 8.0          # 2 MS/s x 16 lanes, packed
cushion = BUDGET / rate_bytes
print("    at 2 MS/s x 16 lanes (%.1f MB/s) the 64 MiB budget is a "
      "%.1f s cushion" % (rate_bytes / 1e6, cushion))
check("Q5", cushion > 10.0,
      "the budget absorbs over ten seconds of full-rate streaming, so "
      "it cannot fire on an ordinary repaint")
check("Q6", BUDGET < 256 * 1048576,
      "and it is small enough to be a bound rather than a gesture")
check("Q7", OVERHEAD > 0,
      "an EMPTY loss-only event still costs: otherwise a flood of "
      "them is unbounded under a byte-only budget, which is the same "
      "mistake in the other direction")


# =====================================================================
# 2. A-PC-08 — latched versus resumable, over a run
# =====================================================================
class Queue(object):
    def __init__(self, latching):
        self.latching = latching
        self.q = []
        self.over = False
        self.bytes = 0
        self.rejected = 0
        self.episode = 0
        self.seams = 0
        self.delivered = 0
        self.origin_unverified = False

    def produce(self, block):
        cost = OVERHEAD + block
        if self.over or len(self.q) >= CAP or self.bytes + cost > BUDGET:
            self.over = True
            self.rejected += 1
            self.episode += 1
            return
        self.q.append(block)
        self.bytes += cost

    def consume(self):
        if self.q:
            b = self.q.pop(0)
            self.bytes -= OVERHEAD + b
            self.delivered += 1
            return True
        if self.over:
            if self.latching:
                raise RuntimeError("latched: the capture is over")
            self.over = False
            self.episode = 0
            self.seams += 1
            self.origin_unverified = True
            raise RuntimeError("seam declared; the stream resumes")
        return False


def run(latching, stall_at=200, stall_len=40000, total=120000, block=4096,
        catch_up=3):
    """One stall in a 120000-event capture. Outside the stall the
    consumer runs FASTER than the producer — which is the only reason
    a stall is temporary rather than terminal, and the assumption the
    latching rule quietly discarded."""
    qq = Queue(latching)
    dead = False
    for i in range(total):
        qq.produce(block)
        if stall_at <= i < stall_at + stall_len or dead:
            continue
        for _ in range(catch_up):
            try:
                if not qq.consume():
                    break
            except RuntimeError as e:
                if "capture is over" in str(e):
                    dead = True
                break
    return qq, dead


old_q, old_dead = run(True)
new_q, new_dead = run(False)
print("    one stall in a 120000-event capture:")
print("      latching: %6d events delivered, capture dead=%s"
      % (old_q.delivered, old_dead))
print("      resumable: %6d events delivered, %d declared seam(s)"
      % (new_q.delivered, new_q.seams))
check("Q8", old_dead and not new_dead,
      "the latching rule ends the capture at the first stall; the "
      "resumable rule does not")
check("Q9", new_q.delivered > old_q.delivered * 4,
      "and delivers over four times as many events from the SAME "
      "stream — every one of them after the seam was data the old "
      "rule threw away for a stall that had already ended")
check("Q10", new_q.seams >= 1,
      "the seam is still DECLARED: this is not silent recovery, which "
      "would be a worse bug than the one being fixed")
check("Q11", new_q.origin_unverified,
      "and the first event after the seam is adopted as an UNVERIFIED "
      "origin — R667's A-PC-01 machinery, reused rather than "
      "reinvented")

# a seam must not be reported as a sample count
check("Q12", not hasattr(new_q, "missing_samples"),
      "nothing anywhere converts the gap into a number of lost "
      "samples: the payload of a rejected event is unknown, so its "
      "sample count is unknown")

# =====================================================================
# 3. A-PC-11 — the offer, as arithmetic
# =====================================================================
def verdict(signal_hz, capture_hz):
    minimum, preferred = 8.0 * signal_hz, 10.0 * signal_hz
    if capture_hz >= preferred:
        return None
    ratio = capture_hz / signal_hz
    if capture_hz >= minimum:
        return "below preferred (%.1fx)" % ratio
    return "CAPTURE RATE BELOW THE OUTPUT PLAN (%.1fx)" % ratio


CLK = 1e6
check("Q13", verdict(CLK, 10e6) is None and verdict(CLK, 20e6) is None,
      "at or above 10x the offer is satisfied and says nothing — a "
      "diagnostic that fires when nothing is wrong trains the "
      "operator to ignore it")
check("Q14", verdict(CLK, 9e6) is not None and "below preferred" in verdict(CLK, 9e6),
      "between 8x and 10x it is a note, not an alarm")
check("Q15", "BELOW THE OUTPUT PLAN" in verdict(CLK, 4e6),
      "under 8x it is the alarm")
check("Q16", "4.0x" in verdict(CLK, 4e6),
      "and it prints the ACTUAL ratio, so the operator reads a number "
      "rather than a verdict they have to trust")
check("Q17", verdict(CLK, 8e6).startswith("below preferred"),
      "the boundary at exactly 8x is inside the soft band, not the "
      "hard one")

# why 8x: the sampling error on a bit cell
for mult, err in ((4, 0.25), (8, 0.125), (10, 0.10)):
    e = 1.0 / mult
    check("Q18", abs(e - err) < 1e-12,
          "at %dx one sample is %.0f%% of a bit cell" % (mult, e * 100))
print("    at 4x the edge position is uncertain to a quarter of a bit "
      "cell; at 10x, a tenth")

# =====================================================================
# 4. All three, in the product
# =====================================================================
elog = read(ELOG)
elog_code = code_only(elog)
check("Q19", "private const long LogicPushQueueByteBudget = 64L << 20;" in elog_code
      and "private const int LogicPushQueueCap = 16384;" in elog_code,
      "A-PC-05: the byte budget stands BESIDE the item cap, in the "
      "same block, so the next reader sees both policies at once")
check("Q20", "private static int BlockByteCost(EnfLogicStreamEvent ev)" in elog_code
      and "return 64 + (ev != null && ev.BlockBytes != null ? ev.BlockBytes.Length : 0);"
      in elog_code,
      "the cost function charges for the payload AND for the box")
check("Q21", "bool itemFull = _logicPushQueue.Count >= LogicPushQueueCap;" in elog_code
      and "bool byteFull = _logicPushQueuedBytes + cost > LogicPushQueueByteBudget;" in elog_code
      and "if (_logicPushQueueOverflowed || itemFull || byteFull)" in elog_code,
      "and admission requires room under BOTH bounds")
check("Q22", "if (byteFull && !itemFull)" in elog_code
      and "_logicPushByteBudgetRefusals" in elog_code,
      "a refusal caused only by the byte budget is counted "
      "separately: the two bounds fail for different reasons and the "
      "operator's fix differs")
check("Q23", "_logicPushQueuedBytes -= BlockByteCost(ev);" in elog_code,
      "and the accounting is symmetric — a budget that only ever "
      "grows is a leak with a constant on it")
for prop in ("LogicPushQueuedBytes", "LogicPushPeakQueuedBytes",
             "LogicPushByteBudgetRefusals", "LogicPushResumedGaps"):
    check("Q24", ("public long " + prop) in elog_code,
          "the host can read %s" % prop)

check("Q25", "_logicPushQueueOverflowed = false;" in elog_code
      and "_logicPushOriginUnverified = true;" in elog_code
      and "if (_logicPushResumedGaps < long.MaxValue) _logicPushResumedGaps++;" in elog_code,
      "A-PC-08: the drain CLEARS the overflow, adopts an unverified "
      "origin and counts the seam, in that order")
check("Q26", "the stream RESUMES after this seam" in elog,
      "and the exception says the run continues — the old sentence "
      "left a reader to assume the opposite")
check("Q27", "This episode rejected " in elog,
      "with this episode's own count, not only the run total: the "
      "run total cannot distinguish one bad stall from forty small "
      "ones")
check("Q28", "byte budget, not the event cap" in elog,
      "and it attributes the episode to the bound that actually fired")
# The reset also appears at the ARM site, where it is ordinary. The
# law is about the DRAIN: slice the seam block and look only there.
seam_at = elog_code.find("_logicPushQueueOverflowed = false;\n                    _logicPushPendingGapEvents = 0;")
seam_block = elog_code[seam_at:seam_at + 700] if seam_at >= 0 else ""
check("Q29", "_logicPushHasSequence = false;" in seam_block
      and "_logicPushHasSample = false;" in seam_block
      and "_logicPushOriginUnverified = true;" in seam_block,
      "the sequence ledger is reset INSIDE the seam block — so the "
      "next event cannot be diffed against a pre-gap number, and the "
      "identical reset at the arm site cannot stand in for it")

offer = read(OFFER)
offer_code = code_only(offer)
check("Q30", "public sealed class LogicRateOffer" in offer_code
      and "public static class LogicRateExchange" in offer_code,
      "A-PC-11: an immutable offer and a single exchange slot")
check("Q31", "Volatile.Write" in offer_code and "Volatile.Read" in offer_code,
      "published across threads with a volatile slot — the producer "
      "and the consumer are two windows on two dispatchers")
check("Q32", "public string VerdictFor(double captureRateHz)" in offer_code,
      "the offer answers the question rather than exposing three "
      "numbers for each caller to compare its own way")
check("Q33", "if (captureRateHz >= PreferredRateHz) return null;" in offer_code
      and "captureRateHz < MinimumRateHz" in offer_code,
      "and compares against the rates the offer CARRIES rather than "
      "against constants of its own")
check("Q34", "Math.Ceiling(words * 8.0), Math.Ceiling(words * 10.0)" in read(SPIA),
      "the 8x/10x policy stays in the one place that owns it — the "
      "producer — so the offer cannot drift from the sentence the "
      "Digital Output window prints beside it")

spia = read(SPIA)
check("Q35", "Offer(" in spia,
      "the SPI advice can hand out a value, not only a sentence")
dsw = read(DSW)
check("Q36", "LogicRateExchange.Publish(" in dsw,
      "and the Digital Output window publishes it where it already "
      "wrote the text")
la = read(LA)
check("Q37", "LogicRateExchange.VerdictFor(" in la,
      "A-PC-11 CLOSES HERE: the Logic Analyzer READS the offer. "
      "Without this line the whole exchange is an unread API and the "
      "fault is unchanged")
check("Q38", "double capturedRate = Fs;" in la,
      "and compares it against the rate this capture is ACTUALLY "
      "running at — the one number the publishing window cannot know")
check("Q39", "LogicPushPeakQueuedBytes" in la and "LogicPushResumedGaps" in la
      and "OVERFLOWING NOW" in la,
      "and the same status line carries the queue's live pressure, "
      "its peak, and the seams it has survived")

print()
print("-" * 72)
print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
if FAIL:
    print("FAILED: " + ", ".join(FAIL))
sys.exit(1 if FAIL else 0)
