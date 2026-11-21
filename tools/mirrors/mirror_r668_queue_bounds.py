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

A-PC-08  OVERFLOW CANNOT BE SILENTLY REBASED.
         The attempted resume reset the sequence ledger but still required
         the next active-push event to start at zero. In real traffic it
         would throw, after falsely promising continuation. The chosen
         policy is fail-closed: drain the verified prefix, declare its
         successor unverified and require STOP plus a new ARM. A future
         explicit resynchronisation protocol needs separate evidence.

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
# 2. A-PC-08 — terminal overflow and explicit new ARM
# =====================================================================
class Queue(object):
    """Model the queue admission order, not a physical board or a rebase.

    The wire has no certified next sequence after a host-side refusal.
    A successor is admissible only when a new ARM establishes a new origin.
    """
    def __init__(self):
        self.q = []
        self.over = False
        self.rejected = 0
        self.delivered = []

    def produce(self, sequence):
        if self.over or len(self.q) >= CAP:
            self.over = True
            self.rejected += 1
            return False
        self.q.append(sequence)
        return True

    def consume(self):
        if self.q:
            item = self.q.pop(0)
            self.delivered.append(item)
            return item
        if self.over:
            raise RuntimeError("verified prefix only: STOP and re-arm required")
        return None

    def rearm(self):
        self.q = []
        self.over = False
        self.rejected = 0
        self.delivered = []

q = Queue()
for i in range(CAP):
    assert q.produce(i)
check("Q8", not q.produce(CAP) and q.over and q.rejected == 1,
      "the first overflow rejects rather than overwriting the oldest event")
check("Q9", not q.produce(CAP + 1) and q.rejected == 2,
      "later traffic cannot be silently adopted in the same ARM")
for i in range(CAP):
    assert q.consume() == i
check("Q10", q.delivered == list(range(CAP)),
      "the entire verified prefix is delivered in original order")
for _ in range(2):
    try:
        q.consume()
        refused = False
    except RuntimeError:
        refused = True
    assert refused
check("Q11", q.over and q.rejected == 2,
      "empty overflow stays terminal across repeated consumer calls")
q.rearm()
check("Q12", q.produce(0) and q.consume() == 0 and not q.over,
      "only explicit re-arm starts a new certified sequence-zero run")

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

overflow_branch = elog_code.split("else if (_logicPushQueueOverflowed)", 1)[-1].split("if (ev == null)", 1)[0]
check("Q25", "_logicPushQueueOverflowed = false;" not in overflow_branch
      and "_logicPushHasSequence = false;" not in overflow_branch,
      "A-PC-08: a failed push run retains its overflow latch and never silently rebases")
check("Q26", "STOP and re-arm are required before a new run" in elog,
      "the exception promises a terminal verified prefix, not a fake resumed run")
check("Q27", "This episode rejected " in elog,
      "with this episode's own count, not only the run total: the "
      "run total cannot distinguish one bad stall from forty small "
      "ones")
check("Q28", "byte budget, not the event cap" in elog,
      "and it attributes the episode to the bound that actually fired")
check("Q29", "_logicPushQueueOverflowed = false;" not in overflow_branch
      and "ResetLogicPushQueue();" not in overflow_branch,
      "the overflow branch cannot make the next push event look like a clean new stream")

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
check("Q39", "LogicPushPeakQueuedBytes" in la and "OVERFLOWING NOW" in la
      and "verified prefix only, STOP and re-arm required" in la
      and "RESUMED ACROSS" not in la,
      "the status names terminal overflow and does not promise a resumed seam")

print()
print("-" * 72)
print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
if FAIL:
    print("FAILED: " + ", ".join(FAIL))
sys.exit(1 if FAIL else 0)
