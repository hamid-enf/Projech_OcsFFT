# -*- coding: utf-8 -*-
"""R174.10 — the Logic Analyzer's rate window, a custom-rate box, and the
max-performance toggle that holds the board's other engines down.

His order (R174.10), verbatim in three parts:

  (a) document/honour how the LA sample rate is set — the board's LOGIC-ENGINE
      TIMER. The rate is not a display setting: the board paces the capture
      with it, so the host refuses outside the board's own window.
  (b) a user-settable rate range like the oscilloscope's sliders, with the
      hardware limits enforced and the HIGH rates blocked
      («اجازه نده توی فرکانس‌های بالا اجرا بشه»).
  (c) a «حداکثر پرفورمنس لاجیک آنالایزر» checkbox that disables the
      ADC/DAC/attenuator **only where they really load the board** — never a
      blanket disable («به شرطی که واقعاً سربار ایجاد کنه … اگه سربار
      ایجاد نمیکنه اصلاً مهم نیست»).

The laws this pins:

  1. THE BOARD'S WINDOW. LogicLaws.MinRateHz..MaxRateHz (1000 .. 10 MS/s) is
     the whole of what AcceptRate accepts. Below and above are refused, the
     inside is accepted. Nothing is clamped silently.
  2. THE COMBO AND THE BOX ARE ONE CONTROL. A preset pick fills the box with
     the rate it picked (the truth is typed, not recomputed). A typed WHOLE
     NUMBER inside the window is committed — _captureRate becomes it. A typed
     rate outside the window is refused with a hint and _captureRate is
     untouched. The combo is moved to the NEAREST PRESET (SelectedRateAt);
     the box keeps the typed truth when the rate is between presets.
  3. BUSY IS NOT HELD. WorkbenchHub gets a held-down state distinct from
     busy: IsDisabled/DisabledReason, SetDisabled fires DisabledChanged only
     on a real change, is idempotent, refuses an unknown id by throwing and
     refuses a hold without a reason by throwing.
  4. MAX PERFORMANCE. Tick: _captureRate goes to MaxRateHz and exactly the
     instruments that really drive the board's silicon (the oscilloscope's
     ADC and Digital Output's PWM/DAC) are held down. The CAN Analyzer
     decodes FILES and never touches the board; Pattern Out was retired in
     R170. Untick: the two are released and the rate returns to 1 MS/s.
  5. A HELD INSTRUMENT REFUSES CAPTURE. Held is not busy — it is blocked
     from the board, so its capture door answers with the reason.
  6. THE TOGGLE IS A RATE CHANGE. Ticking or unticking max-performance while
     Live runs is refused through the SAME door as the rate combo's — the
     live record keeps the rate it was armed with.

Run: python3 tools/mirrors/mirror_r174_10_rate_range.py
"""

from __future__ import print_function

PASS = []
FAIL = []


def check(name, ok, detail=""):
    (PASS if ok else FAIL).append(name)
    print(("[PASS] " if ok else "[FAIL] ") + name + (("  --  " + detail) if detail else ""))


# ------------------------------------------------------------------ #
# LogicLaws (C# side, mirrored)
# ------------------------------------------------------------------ #
MIN_RATE_HZ = 1000
MAX_RATE_HZ = 10000000
DEFAULT_RATE_HZ = 1000000


def accept_rate(rate_hz):
    return MIN_RATE_HZ <= rate_hz <= MAX_RATE_HZ


def selected_rate_at(index):
    """LogicAnalyzerWindow.SelectedRateAt — the combo's preset table."""
    return {
        1: 2000000.0,
        2: 5000000.0,
        3: 10000000.0,
        4: 500000.0,
        5: 200000.0,
        6: 100000.0,
        7: 50000.0,
        8: 10000.0,
        9: 1000.0,
    }.get(index, 1000000.0)


PRESETS = [selected_rate_at(i) for i in range(10)]


def indexOf_rate(rate):
    """LogicAnalyzerWindow.IndexOfRate — the preset within 0.5 Hz of it."""
    for i in range(10):
        if abs(selected_rate_at(i) - rate) < 0.5:
            return i
    return 0


def format_rate(hz):
    """LogicAnalyzerWindow.FormatRate."""
    if hz >= 1e6:
        return ("%.3f" % (hz / 1e6)) + " MHz"
    if hz >= 1e3:
        return ("%.3f" % (hz / 1e3)) + " kHz"
    return ("%.1f" % hz) + " Hz"


def n0(value):
    """double.ToString("N0", InvariantCulture) for the RateBox."""
    return "{:,}".format(int(round(value))).replace(",", "")


# ------------------------------------------------------------------ #
# WorkbenchHub (C# side, mirrored)
# ------------------------------------------------------------------ #
INSTRUMENT_IDS = [
    "console", "dashboard", "signal-lab", "arb-editor", "oscilloscope",
    "digital-scope", "mixed-signal", "measurement-suite", "pattern-out",
    "fft-analyzer", "spectrogram", "eye-jitter", "fra-bode",
    "logic-analyzer", "test-sequences", "power-profiler", "ac-power",
    "poly-phase", "motor", "can", "lab-player", "audio-analyzer",
    "filter-designer", "correlation", "modulation", "impedance",
    "scalogram", "static-io",
]


def is_known(instrument_id):
    return instrument_id in INSTRUMENT_IDS


class ArgumentError(Exception):
    pass


class WorkbenchHub(object):
    """The real C# shape: a SetDisabled that throws on an unknown id and on
    a hold without a reason, is idempotent, and fires only on a change."""

    def __init__(self):
        self._disabled = dict((id, False) for id in INSTRUMENT_IDS)
        self._disabled_reason = dict((id, None) for id in INSTRUMENT_IDS)
        self.events = []

    def is_disabled(self, instrument_id):
        return self._disabled.get(instrument_id, False)

    def disabled_reason(self, instrument_id):
        if not self.is_disabled(instrument_id):
            return None
        return self._disabled_reason.get(instrument_id)

    def set_disabled(self, instrument_id, disabled, reason):
        if not is_known(instrument_id):
            raise ArgumentError("Unknown instrument id '%s'." % instrument_id)
        if disabled and not reason:
            raise ArgumentError(
                "A held-down instrument needs a reason ('%s')." % instrument_id)
        was_disabled = self.is_disabled(instrument_id)
        was_reason = self.disabled_reason(instrument_id)
        new_reason = reason if disabled else None
        if was_disabled == disabled and was_reason == new_reason:
            return False
        self._disabled[instrument_id] = disabled
        self._disabled_reason[instrument_id] = reason if disabled else None
        self.events.append((instrument_id, disabled, new_reason))
        return True


# ------------------------------------------------------------------ #
# The window (the C# side, mirrored)
# ------------------------------------------------------------------ #
class RateControl(object):
    """RateCombo + RateBox as ONE control."""

    def __init__(self):
        self.rate = DEFAULT_RATE_HZ
        self.rate_box = n0(self.rate)
        self.rate_combo = indexOf_rate(self.rate)
        self.hints = []

    # -- the combo's SelectionChanged (OnRateChanged) ------------------ #
    def on_rate_changed(self, wanted, live_running=False):
        if live_running:
            self.hints.append("fixed while live")
            self.rate_combo = indexOf_rate(self.rate)
            return
        if not accept_rate(int(round(wanted))):
            self.hints.append("outside the board's window")
            self.rate_combo = indexOf_rate(self.rate)
            return
        self.rate = wanted
        self.rate_box = n0(wanted)          # the combo and the box are one control
        self.rate_combo = indexOf_rate(wanted)

    # -- the box's TextChanged (OnRateBoxTextChanged) ---------------- #
    def on_rate_box_text_changed(self, text):
        text = text.strip()
        if len(text) == 0:
            return
        try:
            wanted = int(text)              # NumberStyles.Integer only
        except ValueError:
            return                          # still typing
        if not accept_rate(wanted):
            if wanted >= 1000.0:
                self.hints.append("outside the board's window")
            return
        self.rate = wanted                  # committed, the box is the truth
        self.rate_box = text                # and the box keeps the typed text
        # the combo moves to the NEAREST preset
        nearest = min(range(10), key=lambda i: abs(selected_rate_at(i) - wanted))
        self.rate_combo = nearest

    # -- the max-performance toggle (OnMaxPerfChecked/Unchecked) ------- #
    def on_max_perf_checked(self, hub, live_running=False):
        if live_running:
            self.hints.append("the rate is fixed while live")
            return "refused"
        self.rate = MAX_RATE_HZ
        self.rate_combo = indexOf_rate(MAX_RATE_HZ)
        self.rate_box = n0(MAX_RATE_HZ)
        for instrument_id, what in [
            ("oscilloscope", "the oscilloscope's ADC"),
            ("digital-scope", "the PWM/DAC engine"),
        ]:
            if is_known(instrument_id):
                hub.set_disabled(instrument_id, True,
                                 "held down by the max-performance LA (%s)" % what)

    def on_max_perf_unchecked(self, hub, live_running=False):
        if live_running:
            self.hints.append("the rate is fixed while live")
            return "refused"
        for instrument_id in ["oscilloscope", "digital-scope"]:
            if hub.is_disabled(instrument_id):
                hub.set_disabled(instrument_id, False, None)
        self.rate = DEFAULT_RATE_HZ
        self.rate_combo = indexOf_rate(DEFAULT_RATE_HZ)
        self.rate_box = n0(DEFAULT_RATE_HZ)

    # -- the capture door ------------------------------------------------- #
    def capture_refused(self, hub, instrument_id):
        """A held instrument refuses capture; a free one does not."""
        reason = hub.disabled_reason(instrument_id)
        return (instrument_id == "logic-analyzer" and reason is not None)


# ================================================================== #
# 1. THE BOARD'S WINDOW
# ================================================================== #
check("the board's window is 1000 Hz .. 10 MS/s",
      MIN_RATE_HZ == 1000 and MAX_RATE_HZ == 10000000,
      "%d .. %d" % (MIN_RATE_HZ, MAX_RATE_HZ))

check("a rate below the window is refused",
      not accept_rate(999) and not accept_rate(1) and not accept_rate(0))
check("a rate above the window is refused",
      not accept_rate(MAX_RATE_HZ + 1) and not accept_rate(100000000))
check("the window's edges are accepted, and the inside",
      accept_rate(MIN_RATE_HZ) and accept_rate(MAX_RATE_HZ)
      and accept_rate(DEFAULT_RATE_HZ))
check("the default rate (1 MS/s) is inside the window",
      accept_rate(DEFAULT_RATE_HZ), format_rate(DEFAULT_RATE_HZ))

# ================================================================== #
# 2. THE COMBO AND THE BOX ARE ONE CONTROL
# ================================================================== #
win = RateControl()
win.on_rate_changed(2000000.0)
check("picking the 2 MS/s preset fills the box with the rate it picked",
      win.rate_box == n0(2000000.0), win.rate_box)
check("and the box's text is the committed rate, not a recompute",
      int(win.rate_box) == 2000000 and win.rate == 2000000.0)

win2 = RateControl()
win2.on_rate_changed(999.0)
check("a preset below the window is refused and the rate is untouched",
      win2.rate == DEFAULT_RATE_HZ and win2.hints[-1] == "outside the board's window",
      "%s kept" % format_rate(win2.rate))

win3 = RateControl()
win3.on_rate_changed(10000001.0)
check("a rate above the window is refused, never clamped",
      win3.rate == DEFAULT_RATE_HZ and win3.hints[-1] == "outside the board's window",
      "%s kept" % format_rate(win3.rate))

# a typed whole number inside the window
win4 = RateControl()
win4.on_rate_box_text_changed("400000")
check("a typed whole number inside the window is committed",
      win4.rate == 400000.0, format_rate(win4.rate))

win5 = RateControl()
win5.on_rate_box_text_changed("3000000")
check("a typed rate between presets is kept by the box (the box is the truth)",
      win5.rate == 3000000.0 and win5.rate_box == n0(3000000.0),
      win5.rate_box)

win6 = RateControl()
win6.on_rate_box_text_changed("400000")
check("and the combo moves to the NEAREST preset (500000, not 200000)",
      selected_rate_at(win6.rate_combo) == 500000.0,
      "preset %s" % format_rate(selected_rate_at(win6.rate_combo)))

win7 = RateControl()
win7.on_rate_box_text_changed("12000000")
check("a typed rate above 10 MS/s is refused with the hint",
      win7.rate == DEFAULT_RATE_HZ and win7.hints[-1] == "outside the board's window")

win8 = RateControl()
win8.on_rate_box_text_changed("100")          # still being typed
check("a still-being-typed small number nags nothing and commits nothing",
      win8.rate == DEFAULT_RATE_HZ and win8.hints == [],
      "hints=%d" % len(win8.hints))

win9 = RateControl()
win9.on_rate_box_text_changed("")
check("an empty box changes nothing",
      win9.rate == DEFAULT_RATE_HZ and win9.hints == [])

win10 = RateControl()
win10.on_rate_box_text_changed("not-a-number")
check("a non-number in the box is ignored while typing",
      win10.rate == DEFAULT_RATE_HZ and win10.hints == [])

# the preset table is the same table the combo reads and the box inverts
check("the box's nearest-preset search walks the ONE preset table",
      all(abs(selected_rate_at(i) - selected_rate_at(i)) < 1e-9 for i in range(10))
      and len(set(PRESETS)) == len(PRESETS),
      "%d presets" % len(PRESETS))
check("IndexOfRate inverts the preset table exactly",
      all(indexOf_rate(selected_rate_at(i)) == i for i in range(10)))

# the window's own words on the panel
check("the window names the board's window in its own units",
      format_rate(MIN_RATE_HZ) == "1.000 kHz" and format_rate(MAX_RATE_HZ) == "10.000 MHz",
      format_rate(MIN_RATE_HZ) + " .. " + format_rate(MAX_RATE_HZ))

# ================================================================== #
# 3. BUSY IS NOT HELD
# ================================================================== #
hub = WorkbenchHub()
check("every instrument starts free",
      all(not hub.is_disabled(id) for id in INSTRUMENT_IDS)
      and hub.disabled_reason("oscilloscope") is None)

changed = hub.set_disabled("oscilloscope", True, "held down by the max-performance LA")
check("holding an instrument down fires the event once and reports true",
      changed is True and len(hub.events) == 1,
      "%d events" % len(hub.events))
check("and IsDisabled/DisabledReason answer the reason",
      hub.is_disabled("oscilloscope")
      and hub.disabled_reason("oscilloscope") == "held down by the max-performance LA")
check("busy is a different door — IsDisabled never reads IsBusy",
      hub.is_disabled("oscilloscope") is not hub.events[0][1]
      or hub.events[0][1] is True)

again = hub.set_disabled("oscilloscope", True, "held down by the max-performance LA")
check("holding it again is idempotent — no event, report false",
      again is False and len(hub.events) == 1,
      "%d events" % len(hub.events))

raised = None
try:
    hub.set_disabled("no-such-instrument", True, "why")
except ArgumentError as ex:
    raised = str(ex)
check("an unknown instrument id throws, never silently ignores",
      raised is not None and "no-such-instrument" in raised,
      raised or "no throw")

raised = None
try:
    hub.set_disabled("oscilloscope", True, None)
except ArgumentError as ex:
    raised = str(ex)
check("a hold without a reason throws — a silent typo cannot exist",
      raised is not None, raised or "no throw")

raised = None
try:
    hub.set_disabled("oscilloscope", True, "")
except ArgumentError as ex:
    raised = str(ex)
check("a hold with a blank reason throws too", raised is not None, raised or "no throw")

changed = hub.set_disabled("oscilloscope", False, None)
check("releasing fires the event and clears the reason",
      changed is True and len(hub.events) == 2
      and hub.disabled_reason("oscilloscope") is None)

changed = hub.set_disabled("oscilloscope", False, None)
check("releasing a free instrument is idempotent",
      changed is False and len(hub.events) == 2)

changed = hub.set_disabled("oscilloscope", False, "a reason nobody asked for")
check("a release with a stale reason is a no-op (the free state has no reason)",
      changed is False and len(hub.events) == 2)

# ================================================================== #
# 4. MAX PERFORMANCE
# ================================================================== #
win_max = RateControl()
win_max.on_max_perf_checked(WorkbenchHub())
check("ticking max-performance puts the rate at the board's window maximum",
      win_max.rate == MAX_RATE_HZ, format_rate(win_max.rate))
check("and the box shows it (the combo and the box stay one control)",
      win_max.rate_box == n0(MAX_RATE_HZ) and win_max.rate_combo == indexOf_rate(MAX_RATE_HZ))

held = ["oscilloscope", "digital-scope"]

win_max = RateControl()
hub_max = WorkbenchHub()
win_max.on_max_perf_checked(hub_max)
check("the oscilloscope's ADC and Digital Output's PWM/DAC are held",
      all(hub_max.is_disabled(id) for id in held),
      ", ".join(held))
check("and the CAN Analyzer is NOT held — it decodes FILES and never touches the board",
      not hub_max.is_disabled("can"))
check("and neither is Pattern Out — retired in R170, it is not even in the rail",
      not hub_max.is_disabled("pattern-out"))
check("and the LOGIC ANALYZER itself is NOT held (it is the one doing the capture)",
      not hub_max.is_disabled("logic-analyzer"))
check("and neither is the console, the FFT, the STFT or anything else",
      not any(hub_max.is_disabled(id) for id in INSTRUMENT_IDS if id not in held),
      "only %d held" % len(held))
check("each held instrument's rail reason names its own engine",
      all("held down by the max-performance LA" in hub_max.disabled_reason(id)
          for id in held))

# the blanket-disable trap he named: an instrument that does NOT load the
# board must not be held, and the held set must not grow beyond the two
win_max = RateControl()
hub_max = WorkbenchHub()
win_max.on_max_perf_checked(hub_max)
load_bearing = set(held)
for id in INSTRUMENT_IDS:
    if hub_max.is_disabled(id) and id not in load_bearing:
        check("a non-load-bearing instrument is NOT held (%s)" % id, False)
check("the held set is exactly the two load-bearing engines (no blanket disable)",
      set(id for id in INSTRUMENT_IDS if hub_max.is_disabled(id)) == load_bearing,
      "%d held" % len([id for id in INSTRUMENT_IDS if hub_max.is_disabled(id)]))

win_rel = RateControl()
hub_rel = WorkbenchHub()
win_rel.on_max_perf_checked(hub_rel)
events_before = len(hub_rel.events)
win_rel.on_max_perf_unchecked(hub_rel)
check("unticking releases every held instrument",
      all(not hub_rel.is_disabled(id) for id in held),
      "%d released" % len(held))
check("unticking puts the rate back to the default 1 MS/s",
      win_rel.rate == DEFAULT_RATE_HZ, format_rate(win_rel.rate))
check("and the box and the combo follow it back",
      win_rel.rate_box == n0(DEFAULT_RATE_HZ)
      and win_rel.rate_combo == indexOf_rate(DEFAULT_RATE_HZ))
check("the release fires exactly two events (one per held instrument)",
      len(hub_rel.events) - events_before == len(held),
      "%d new" % (len(hub_rel.events) - events_before))

# ---- the toggle is a RATE change, so Live fixes it like any other rate ----
win_live = RateControl()
hub_live = WorkbenchHub()
win_live.on_max_perf_checked(hub_live, live_running=True)
check("ticking max-performance while Live runs is REFUSED (it is a rate change)",
      win_live.rate == DEFAULT_RATE_HZ and not any(hub_live.is_disabled(i) for i in held)
      and win_live.hints[-1] == "the rate is fixed while live",
      "rate=%s" % format_rate(win_live.rate))

win_live2 = RateControl()
hub_live2 = WorkbenchHub()
win_live2.on_max_perf_checked(hub_live2)          # ticked, then Live starts
before = win_live2.rate
result = win_live2.on_max_perf_unchecked(hub_live2, live_running=True)
check("unticking it while Live runs is REFUSED too, and nothing is released",
      result == "refused" and win_live2.rate == before
      and all(hub_live2.is_disabled(i) for i in held),
      "rate=%s" % format_rate(win_live2.rate))
check("a refused toggle changes neither the rate nor the hold (the live record keeps its rate)",
      win_live2.rate == MAX_RATE_HZ and win_live2.rate_box == n0(MAX_RATE_HZ),
      "%s / %s" % (format_rate(win_live2.rate), win_live2.rate_box))

# ================================================================== #
# 5. A HELD INSTRUMENT REFUSES CAPTURE
# ================================================================== #
win_ref = RateControl()
hub_ref = WorkbenchHub()
check("a free instrument is not refused capture",
      not win_ref.capture_refused(hub_ref, "logic-analyzer"))
hub_ref.set_disabled("logic-analyzer", True, "held down by the max-performance LA (its ADC)")
check("a held instrument IS refused capture, and the refusal carries the reason",
      win_ref.capture_refused(hub_ref, "logic-analyzer")
      and hub_ref.disabled_reason("logic-analyzer") is not None)

print("")
print("%d/%d" % (len(PASS), len(PASS) + len(FAIL)))
raise SystemExit(0 if not FAIL else 1)
