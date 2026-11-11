# -*- coding: utf-8 -*-
"""R669 — B9 and F9: the two halves of an unverifiable STOP.

B9. The tap hub refused a feed whose run had been retired, but the
guard opened with `header != null`. The one path that cannot prove
which run it belongs to - CopyIn(double[]), the unstamped
compatibility feed - was therefore the one path never checked, and a
chunk arriving through it after STOP was appended to whatever run came
next. The refusal was also silent on BOTH paths: `return false`, no
counter, so a teardown that leaked produced a stale trace and no
evidence of where it came from.

F9. SummarizeStreamAccounting returned "" when every counter was zero,
and the caller only logs a non-empty string. So the run that lost
nothing produced NO RECORD, while the run whose summary THREW produced
the sentence "accounting is unavailable". Success was silent and
failure spoke - which means silence could not be read: "no loss" and
"nobody looked" were the same observation. The row's open item is
zero-loss, and zero-loss was the single verdict the function could not
express.
"""
import io
import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
HUB = os.path.join(SRC, "OcsFFT.App", "Services", "ScopeTapHub.cs")
OW = os.path.join(SRC, "OcsFFT.App", "Views", "OscilloscopeWindow.xaml.cs")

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


def block(text, start_needle, end_needle):
    i = text.find(start_needle)
    if i < 0:
        return ""
    j = text.find(end_needle, i + len(start_needle))
    return text[i:j if j > 0 else len(text)]


# =====================================================================
# 1. B9 — the race, modelled
# =====================================================================
class Hub(object):
    """The guard, both shapes, on the same event sequence."""

    def __init__(self, legacy):
        self.legacy = legacy
        self.run_id = 0
        self.running = False
        self.ring = []
        self.refused = 0
        self.refused_samples = 0

    def start(self, run_id):
        self.run_id = run_id
        self.running = True
        self.ring = []

    def stop(self):
        self.running = False

    def feed(self, chunk, header_run_id):
        if self.legacy:
            # pre-R669: only a STAMPED feed was checked
            if header_run_id is not None and (
                    header_run_id != self.run_id or not self.running):
                return False
        else:
            if header_run_id is None:
                if self.run_id != 0 and not self.running:
                    self.refused += 1
                    self.refused_samples += len(chunk)
                    return False
            elif header_run_id != self.run_id or not self.running:
                self.refused += 1
                self.refused_samples += len(chunk)
                return False
        self.ring.extend(chunk)
        return True


LATE = [9.0] * 4096

old = Hub(legacy=True)
old.start(1)
old.feed([1.0] * 10, 1)
old.stop()
old.feed(LATE, None)        # the device thread was mid-read at STOP
old.start(2)                # the next run clears and begins

new = Hub(legacy=False)
new.start(1)
new.feed([1.0] * 10, 1)
new.stop()
new.feed(LATE, None)
new.start(2)

check("L01", len(old.ring) == 0 and old.refused == 0,
      "the old guard let the unstamped late chunk into the ring of the "
      "stopped run and counted nothing")
check("L02", new.refused == 1 and new.refused_samples == 4096,
      "the new guard refuses it and records 1 feed / %d samples"
      % new.refused_samples)

# a STAMPED late feed was already refused - but silently
old2 = Hub(legacy=True)
old2.start(1)
old2.stop()
accepted_old = old2.feed(LATE, 1)
new2 = Hub(legacy=False)
new2.start(1)
new2.stop()
accepted_new = new2.feed(LATE, 1)
check("L03", accepted_old is False and old2.refused == 0,
      "the stamped path already refused, and still left no trace")
check("L04", accepted_new is False and new2.refused == 1,
      "now the same refusal is counted - the leak becomes a number")

# a live feed must be untouched: the guard may not cost a running capture
live = Hub(legacy=False)
live.start(7)
live.feed([2.0] * 64, 7)
live.feed([3.0] * 64, None)
check("L05", len(live.ring) == 128 and live.refused == 0,
      "while a run is live BOTH paths still deliver - the refusal is tied "
      "to retirement, not to the absence of a header")

hub = read(HUB)
hub_code = code_only(hub)

check("L06", "if (header != null && (header.RunId != _msoRingRunId\n                    || !ScopeTapHub.IsFeedStillActive(header))) return false;"
      not in hub_code,
      "the header != null opening of the guard is gone")
check("L07", "if (header == null)" in hub_code
      and "if (_msoRingRunId != 0 && !ScopeTapHub.AnyFeedActive())" in hub_code,
      "the unstamped path is checked against whether ANY run is accepting")
check("L08", "internal static bool AnyFeedActive()" in hub_code
      and "return now != null && now.Running;" in hub_code,
      "and that question is answerable without a run id, which is the only "
      "thing an unstamped feed can be asked")
check("L09", "_lateFeedsRefused++;" in hub_code
      and "_lateFeedSamplesRefused += chunk.Length;" in hub_code,
      "both refusal paths count the feed and its samples")
check("L10", hub_code.count("_lateFeedsRefused++;") == 2,
      "exactly two increment sites - the stamped and the unstamped - so "
      "neither path is counted twice nor left out")
check("L11", "public long LateFeedsRefused" in hub_code
      and "public long LateFeedSamplesRefused" in hub_code,
      "the counters are readable")
check("L12", "public readonly long LateFeedsRefused;" in hub_code,
      "and ride the lock report, which is the surface the bench already reads")
check("L13", "late feeds refused " in hub,
      "the report's TEXT prints them, so the number reaches a human")
check("L14", "LateFeedsRefused > 0" in hub_code,
      "only when non-zero - a zero on every line would bury the one that "
      "is not zero")

# =====================================================================
# 2. F9 — the claim that was never made
# =====================================================================
ow = read(OW)
ow_code = code_only(ow)
summary = block(ow, "private static string SummarizeStreamAccounting",
                "private static bool HasDetachedRunBundle")
summary_code = code_only(summary)

check("L15", summary != "", "the accounting function is located")
check("L16", "no gaps, no overflow drops, no duplicate frames" in summary,
      "a clean run now STATES that it was clean")
check("L17", 'return "";' in summary_code,
      "an empty return still exists")
check("L18", summary_code.count('return "";') == 1,
      "but exactly one of them - and it is the genuinely empty case")
check("L19", "if (stages.Length == 0 && taps.Length == 0)" in summary_code,
      "which is guarded on nothing having carried samples: with no stages "
      "and no taps there is no claim to make, and inventing one would be "
      "the same defect pointing the other way")
check("L20", "pumpMoved.ToString" in summary_code
      and "no estimated indices, over" in summary,
      "the clean statement carries its NUMERATOR - a zero beside a zero is "
      "not evidence; a zero beside 48 million samples is")
check("L21", "stages.Length.ToString" in summary_code
      and "taps.Length.ToString" in summary_code,
      "and names how many stages and taps earned it")
check("L22", "HOST-SIDE account taken before the device STOP" in summary,
      "while refusing the stronger claim: this certifies the host path, "
      "not the board's own tail")
check("L23", "The physical tail remains uncertified." in summary,
      "stated in the same breath, so the sentence cannot be quoted as a "
      "losslessness proof")

# the failure path must still speak
check("L24", "Device stream accounting is unavailable" in ow,
      "the exception path still reports unavailability - success and "
      "failure are now DIFFERENT strings, where they used to be '' and a "
      "sentence")
check("L25", "if (streamAccount.Length > 0)" in ow_code,
      "the caller's length test is unchanged, so the new sentence travels "
      "the existing route to the log and the hint")

print()
print("-" * 72)
print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
if FAIL:
    print("FAILED: " + ", ".join(FAIL))
sys.exit(1 if FAIL else 0)
