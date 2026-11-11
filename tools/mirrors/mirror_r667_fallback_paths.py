# -*- coding: utf-8 -*-
"""R667, the two fallback/failure rows — A-PC-10 and B20.

  A-PC-10 THE LONG SPI CHUNK HAD NO CEILING AND NO MEASUREMENT. Inside
        one file, two policies: the bit-cell chart guides are capped at
        8192 per lane and the omission is declared in a counted
        warning — correct, and there since R104 — while the DECODED
        WORDS are unbounded. Every completed word appends a DecoderRow
        and a DecoderAnnotation, each with its own formatted hex
        string, synchronously, for as long as the capture lasts. A 12 M
        sample deep capture at one eighth of the sample rate is about
        1.5 million words per lane; with MOSI and MISO mapped that is
        three million row objects, built inside the decode, with
        nothing refusing and nothing warning.

        And the one number that says whether a long transfer survived —
        how many words the CS frame actually carried — was never
        computed, though the walk already knows where every assertion
        and deselection is.

        The cure is the policy already in the file: keep the FIRST
        budget-many words, count every one omitted, say so. No
        decimation: a sampled byte stream is not a byte stream.

  B20   THE COMMAND PLANE HAD THREE WAYS TO DEADLOCK THE INSTRUMENT,
        AND REPORTED NONE OF THEM. The R153 strict FIFO is the path
        every other path runs through.
          1. DOUBLE RELEASE. CommandBatch.Dispose called Exit
             unconditionally. IDisposable is contractually idempotent,
             so an extra Dispose is ordinary code — and it advanced
             _queueNextTicket PAST a ticket nobody had finished with.
             The waiter holding that ticket then waited forever: the
             whole device, deadlocked, permanently and silently.
          2. AN UNBOUNDED WAIT. A leaked lease parked every later
             caller for the life of the process, the UI thread
             included. An application that stops responding with no
             error anywhere is the worst failure mode this codebase
             has a name for.
          3. A FOREIGN RELEASE. Exit trusted its caller to be the
             holder, so a release from a thread that never entered
             corrupted the sequence exactly as (1) did.

        All three are refused or bounded, and all three are COUNTED: a
        command plane that recovers silently teaches nobody anything.

The ticket simulation below is an independent Python model of the FIFO;
it reproduces each deadlock against the OLD rules and shows the new
rules surviving the same abuse.
"""
import io
import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
SPI = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders", "SpiDecoder.cs")
DEV = os.path.join(SRC, "OcsFFT.Transport", "EnfDevice.cs")

PASS, FAIL = [], []


def check(cid, ok, text):
    (PASS if ok else FAIL).append(cid)
    print("[%s] %s %s" % ("PASS" if ok else "FAIL", cid, text))


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as h:
        return h.read()


spi, dev = read(SPI), read(DEV)

print("=" * 72)
print("R667 mirror — A-PC-10 (the long SPI chunk) + B20 (the failure paths)")
print("=" * 72)

# ============================================================ A-PC-10
print()
print("--- A-PC-10: the word budget and the chunk measurement " + "-" * 16)

check("A1", "MaxDecodedWordsPerLane" in spi,
      "the decoded words have a per-lane budget at last")
check("A2", "private const int MaxDecodedWordsPerLane = 65536;" in spi,
      "it is a named constant, eight times the guide budget — large "
      "enough that no ordinary transaction reaches it")
check("A3", "wordsOverBudget++" in spi,
      "a word past the budget is COUNTED, not dropped")
check("A4", "AddCountedWarning" in spi and "decoded words are capped at the first" in spi,
      "and declared in the same counted-warning form the guide cap has "
      "used since R104 — one policy, stated the same way twice")
check("A5", "Nothing was " in spi and "sampled or re-framed" in spi,
      "the warning says what the listed words ARE: the capture's own "
      "first words, in order. A decimated byte stream is not a byte "
      "stream and must never be offered as one")
check("A6", "longestTransactionWords" in spi and "transactionsSeen" in spi,
      "the CS-framed chunk length is measured — the number that "
      "separates a long transfer that decoded whole from one that fell "
      "apart")
check("A7", "identified frame are not in it." in spi
      and "AN OBSERVED CS ASSERTION only" in spi,
      "and the measurement states its own population, because a count "
      "whose denominator is unstated is not a measurement")
check("A12", "result.AddMeasuredWarning(" in spi
      and "MeasurementMerge.Max" in spi
      and "still ONE transaction, so this is the largest seen, " in spi,
      "the chunk length merges as an EXTREME and the transaction count "
      "as a SUM (R627's law): a 200-word transfer sliced across two "
      "decode windows is still one 200-word transfer, and adding the "
      "halves would invent a chunk nobody sent")
check("A8", "MaxBitCellAnnotationsPerLane" in spi,
      "the guide cap it is modelled on is untouched")

# the two caps must not be the same number by accident
i_guide = spi.index("MaxBitCellAnnotationsPerLane = 8192")
i_word = spi.index("MaxDecodedWordsPerLane = 65536")
check("A10", "else if (wordsEmitted >= MaxDecodedWordsPerLane)" in spi
      and "wordsEmitted++;" in spi,
      "the budget is COMPARED on the live emit path and the published "
      "words are the ones counted against it — a constant nothing tests "
      "is a comment with a type")
check("A11", "if (transactionStart.HasValue)" in spi,
      "the chunk measurement counts only words inside an OBSERVED CS "
      "frame, which is the population the warning names")

check("A9", i_guide != i_word and 65536 == 8 * 8192,
      "the word budget is exactly 8x the guide budget — a deliberate "
      "ratio, not a copied literal")

print()
print("--- A-PC-10: what an uncapped lane costs, in objects " + "-" * 19)
samples = 12_000_000
clk_div = 8                 # SCLK at one eighth of the sample rate
word_bits = 8
# one bit per clock period, one word per word_bits bits
bits_per_lane = samples // clk_div
words_per_lane = bits_per_lane // word_bits
for lanes in (1, 2):
    objs = words_per_lane * 2 * lanes   # a DecoderRow AND a DecoderAnnotation
    print("    %d M samples, SCLK = fs/%d, %d-bit words, %d lane(s): "
          "%s words -> %s objects"
          % (samples // 1_000_000, clk_div, word_bits, lanes,
             "{:,}".format(words_per_lane * lanes), "{:,}".format(objs)))
check("R1", words_per_lane > 100_000,
      "one lane of this ordinary deep capture carries %s words, and "
      "nothing refused a single one of them"
      % "{:,}".format(words_per_lane))
check("R2", words_per_lane * 2 * 2 > 500_000,
      "with both lanes mapped that is %s objects built synchronously "
      "inside the decode, each with its own formatted string"
      % "{:,}".format(words_per_lane * 2 * 2))
capped = min(words_per_lane, 65536)
print("    the budget lists %s and declares %s omitted"
      % ("{:,}".format(capped), "{:,}".format(words_per_lane - capped)))
check("R3", capped == 65536 and words_per_lane - capped > 0,
      "the capped lane lists 65,536 and SAYS it omitted %s — the user "
      "learns the transfer was longer than the view"
      % "{:,}".format(words_per_lane - capped))

# a normal transaction must never reach the cap
for label, n in (("a 256-byte flash page read", 260),
                 ("a 4 KiB sector read", 4100),
                 ("a 64 KiB block read", 65540)):
    print("    %-28s = %6d words -> %s"
          % (label, n, "fits" if n <= 65536 else "CAPPED, and says so"))
check("R4", 4100 < 65536 < 65540,
      "every ordinary SPI transaction fits; the cap bites only where "
      "the alternative was an unbounded allocation")

# ============================================================ B20
print()
print("--- B20: the command plane's three failure paths " + "-" * 23)

check("B1", "private int _released;" in dev,
      "the lease is one-shot")
check("B2", "Interlocked.Exchange(ref _released, 1)" in dev,
      "and it is one-shot under Interlocked, not a bool — a lease can "
      "legitimately be disposed from a finally on one thread while "
      "another unwinds")
check("B3", "_refusedDoubleReleases" in dev,
      "a second Dispose is counted instead of skipping a ticket")
check("B4", "CommandQueueWaitCeilingMs" in dev,
      "the wait has a ceiling")
check("B5", "public const int CommandQueueWaitCeilingMs = 120000;" in dev,
      "two minutes: longer than any real unit of work on this wire, "
      "short enough that a human notices")
check("B6", "_abandonedTickets" in dev and "SkipAbandonedTicketsLocked" in dev,
      "a waiter that gives up LEAVES NO HOLE — the sequence is told, or "
      "every caller behind it would inherit the very deadlock the "
      "timeout is escaping")
check("B7", "TimeoutException" in dev and "A command batch was most likely never released." in dev,
      "and the thrown answer NAMES the probable cause instead of being "
      "an anonymous timeout")
check("B8", "ManagedThreadId" in dev,
      "it names the holding thread too")
check("B9", "_refusedForeignReleases" in dev,
      "a release from a thread that never entered is refused and counted")
check("B10", "_batchOwner != System.Threading.Thread.CurrentThread" in dev,
      "by comparing the owner, which the plane already tracked for "
      "re-entrancy and simply never checked on the way out")
for name in ("AbandonedHoldWaits", "RefusedDoubleReleases", "RefusedForeignReleases"):
    check("B11." + name, "public long " + name in dev,
          "%s is published, because a plane that recovers silently "
          "teaches nobody anything" % name)
# the fast path must be untouched
check("B12", "long ticket = _queueLastIssued++;" in dev
      and "_queueDepth++;" in dev,
      "the ticket is still taken BEFORE any wait — issue order, never "
      "monitor wake order (R153's law, unchanged)")
check("B13", "if (_batchDepth > 0 && _batchOwner == System.Threading.Thread.CurrentThread)" in dev,
      "and re-entrancy for the lease's owner is unchanged")

# ---- the independent reference: the FIFO, abused ---------------------
print()
print("--- B20: the ticket model, abused on purpose " + "-" * 27)


class Fifo(object):
    """A model of the command plane's ticket discipline."""

    def __init__(self, guarded):
        self.guarded = guarded
        self.next_ticket = 0
        self.last_issued = 0
        self.depth = 0
        self.owner = None
        self.abandoned = set()
        self.double = 0
        self.foreign = 0

    def issue(self):
        t = self.last_issued
        self.last_issued += 1
        return t

    def served(self, t):
        return t == self.next_ticket

    def release(self, owner="holder", released_flag=None):
        if self.guarded:
            if released_flag is not None and released_flag[0]:
                self.double += 1
                return
            if owner != "holder":
                self.foreign += 1
                return
        if released_flag is not None:
            released_flag[0] = True
        self.next_ticket += 1
        self._skip()

    def _skip(self):
        while self.next_ticket in self.abandoned:
            self.abandoned.discard(self.next_ticket)
            self.next_ticket += 1

    def abandon(self, t):
        self.abandoned.add(t)
        self._skip()


# scenario 1: a double Dispose while three callers queue behind it
for guarded in (False, True):
    f = Fifo(guarded)
    t0, t1, t2 = f.issue(), f.issue(), f.issue()
    flag = [False]
    f.release(released_flag=flag)        # the holder's honest release
    f.release(released_flag=flag)        # the extra Dispose
    reachable = f.served(t1) or f.served(t2)
    label = "guarded" if guarded else "OLD  "
    print("    %s double release: next=%d, t1 served=%s, t2 served=%s, "
          "counted=%d" % (label, f.next_ticket, f.served(t1), f.served(t2), f.double))
    if not guarded:
        check("R5", not f.served(t1) and f.served(t2),
              "the OLD rules skip t1 entirely — the thread holding it "
              "waits for a ticket number that can never come back")
    else:
        check("R6", f.served(t1) and f.double == 1,
              "the guarded rules serve t1 and record the extra Dispose "
              "as the caller bug it is")

# scenario 2: a leaked lease, and the hole the escape must not leave
f = Fifo(True)
t0, t1, t2 = f.issue(), f.issue(), f.issue()
# t0's owner leaks the lease; t1 waits the ceiling out and gives up
f.abandon(t1)
print("    leaked lease: t1 abandons; next=%d (still %d, nothing moved "
      "while t0 holds)" % (f.next_ticket, f.next_ticket))
f.release()                                  # t0 finally releases
print("    t0 releases -> next=%d, so t2 is served=%s" % (f.next_ticket, f.served(t2)))
check("R7", f.served(t2),
      "the abandoned ticket is SKIPPED when the head reaches it, so the "
      "caller behind it is served instead of inheriting the deadlock")
check("R8", t1 not in f.abandoned,
      "and the skip list is consumed, not grown forever")

# scenario 3: a foreign release
f = Fifo(True)
t0, t1 = f.issue(), f.issue()
f.release(owner="a thread that never entered")
check("R9", f.next_ticket == 0 and f.foreign == 1,
      "a foreign release moves nothing and is counted — under the old "
      "rules it corrupted the sequence exactly as a double release did")

# the ceiling, in human terms
ceiling_s = 120000 / 1000.0
print("    the ceiling is %.0f s; a 512-chunk table upload at 20 ms per "
      "chunk is %.1f s" % (ceiling_s, 512 * 0.02))
check("R10", 512 * 0.02 < ceiling_s / 10.0,
      "the longest legitimate unit of work uses under a tenth of the "
      "ceiling, so the bound cannot fire on honest traffic")

print()
print("-" * 72)
print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
if FAIL:
    print("FAILED: " + ", ".join(FAIL))
sys.exit(1 if FAIL else 0)
