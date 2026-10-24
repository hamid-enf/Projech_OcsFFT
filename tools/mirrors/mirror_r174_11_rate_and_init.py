#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R174.11 mirror — Logic Analyzer startup crash fix (error.txt NRE),
pure non-reentrant rate preset/custom sync, Max-performance hold release on
window close, and version carrier parity.
"""

PRESET_RATES_HZ = [
    1000000,
    2000000,
    5000000,
    10000000,
    20000000,
    500000,
    200000,
    100000,
    50000,
    20000,
    10000,
    1000,
]
MIN_RATE_HZ = 1000
MAX_RATE_HZ = 10000000
DEFAULT_RATE_HZ = 1000000


def preset_rate_at(index):
    if index < 0 or index >= len(PRESET_RATES_HZ):
        return float(DEFAULT_RATE_HZ)
    return float(PRESET_RATES_HZ[index])


def exact_preset_index(rate_hz):
    for i, r in enumerate(PRESET_RATES_HZ):
        if abs(r - rate_hz) < 0.5:
            return i
    return -1


def nearest_preset_index(rate_hz):
    best_i = 0
    best_d = float("inf")
    for i, r in enumerate(PRESET_RATES_HZ):
        d = abs(r - rate_hz)
        if d < best_d:
            best_d = d
            best_i = i
    return best_i


def accept_rate(rate_hz):
    return MIN_RATE_HZ <= rate_hz <= MAX_RATE_HZ


class SimulatedLogicAnalyzerRateModel:
    """Exact behavioral twin of LogicAnalyzerWindow's rate + MaxPerf + close lifecycle."""

    def __init__(self, wire_in_xaml=False):
        self.capture_rate = float(DEFAULT_RATE_HZ)
        self.rate_box_guard = False
        self.rate_combo_guard = False
        self.max_perf_guard = False
        self.live_running = False
        self.held = set()
        self.on_rate_changed_calls = 0

        # Simulate InitializeComponent() parsing order:
        # RateCombo appears at row 2 BEFORE HintText and BEFORE ctor builds LaneChart.
        self.rate_combo_index = 0
        self.rate_box_text = "1000000"
        self.hint_text = None
        self.lane_chart = None
        self._combo_wired = False

        if wire_in_xaml:
            self._combo_wired = True
            # WPF fires SelectionChanged as soon as SelectedIndex="0" is parsed:
            self._fire_combo_changed()

        # Rest of XAML parsed:
        self.hint_text = ""
        # Constructor post-InitializeComponent:
        self.lane_chart = object()
        self._combo_wired = True
        self.hint_text = "build R282.288"

    def set_combo_index(self, idx):
        if self.rate_combo_index != idx:
            self.rate_combo_index = idx
            if self._combo_wired:
                self._fire_combo_changed()

    def set_rate_combo_index_silently(self, idx):
        self.rate_combo_guard = True
        try:
            self.set_combo_index(idx)
        finally:
            self.rate_combo_guard = False

    def _fire_combo_changed(self):
        if self.rate_combo_guard or self.hint_text is None or self.lane_chart is None:
            return
        self.on_rate_changed_calls += 1
        if self.on_rate_changed_calls > 32:
            raise RecursionError("OnRateChanged re-entered infinitely")
        wanted = preset_rate_at(self.rate_combo_index)
        if self.live_running:
            self.hint_text = "The rate is fixed while Live runs"
            self.set_rate_combo_index_silently(nearest_preset_index(self.capture_rate))
            return
        if not accept_rate(int(round(wanted))):
            self.set_rate_combo_index_silently(nearest_preset_index(self.capture_rate))
            return
        self.capture_rate = wanted
        self.rate_box_guard = True
        self.rate_box_text = f"{int(wanted):,}"
        self.rate_box_guard = False
        self.hint_text = f"Capture rate {int(self.capture_rate)}"

    def type_rate_box(self, text):
        self.rate_box_text = text
        if self.rate_box_guard:
            return
        s = text.strip()
        if not s:
            return
        try:
            wanted = float(int(s))
        except ValueError:
            return
        if not accept_rate(int(round(wanted))):
            return
        self.capture_rate = wanted
        self.set_rate_combo_index_silently(nearest_preset_index(wanted))
        self.hint_text = f"Capture rate {int(self.capture_rate)}"

    def set_max_perf(self, checked):
        if self.max_perf_guard:
            return
        if checked:
            if self.live_running:
                return
            self.capture_rate = float(MAX_RATE_HZ)
            self.set_rate_combo_index_silently(nearest_preset_index(MAX_RATE_HZ))
            self.rate_box_guard = True
            self.rate_box_text = f"{MAX_RATE_HZ:,}"
            self.rate_box_guard = False
            self.held.update({"oscilloscope", "digital-scope"})
        else:
            if self.live_running:
                return
            self.held.clear()
            self.capture_rate = float(DEFAULT_RATE_HZ)
            self.set_rate_combo_index_silently(nearest_preset_index(DEFAULT_RATE_HZ))
            self.rate_box_guard = True
            self.rate_box_text = f"{DEFAULT_RATE_HZ:,}"
            self.rate_box_guard = False

    def close_window(self):
        self.live_running = False
        self.held.clear()


def run():
    passed = 0
    total = 8

    # 1. Construction never fires OnRateChanged into null HintText/LaneChart (error.txt NRE)
    m_ctor = SimulatedLogicAnalyzerRateModel(wire_in_xaml=False)
    assert m_ctor.on_rate_changed_calls == 0 and m_ctor.capture_rate == 1000000.0
    passed += 1

    # 2. Defense-in-depth null guard survives even if XAML tried to fire early
    m_early = SimulatedLogicAnalyzerRateModel(wire_in_xaml=True)
    assert m_early.on_rate_changed_calls == 0 and m_early.hint_text == "build R282.288"
    passed += 1

    # 3. Pure preset table lookup covers all 12 presets with zero UI mutation
    assert (
        len(PRESET_RATES_HZ) == 12
        and preset_rate_at(0) == 1000000.0
        and preset_rate_at(3) == 10000000.0
        and preset_rate_at(4) == 20000000.0
        and preset_rate_at(11) == 1000.0
        and exact_preset_index(2000000.0) == 1
        and exact_preset_index(1500000.0) == -1
    )
    passed += 1

    # 4. Selecting preset updates both _captureRate and RateBox cleanly once
    m = SimulatedLogicAnalyzerRateModel()
    m.set_combo_index(1)  # 2 MS/s
    assert m.capture_rate == 2000000.0 and m.rate_box_text == "2,000,000" and m.on_rate_changed_calls == 1
    passed += 1

    # 5. Live refusal from non-zero preset (e.g. 2 MS/s -> user clicks 5 MS/s) reverts cleanly without recursion
    m.live_running = True
    m.set_combo_index(2)  # attempt 5 MS/s while live
    assert m.capture_rate == 2000000.0 and m.rate_combo_index == 1 and m.on_rate_changed_calls == 2
    m.live_running = False
    passed += 1

    # 6. Custom non-preset rate in RateBox (e.g. 1,600,000 Hz) survives without being overwritten by nearest preset
    calls_before = m.on_rate_changed_calls
    m.type_rate_box("1600000")
    assert (
        m.capture_rate == 1600000.0
        and m.rate_box_text == "1600000"
        and m.rate_combo_index == 1  # nearest is 2 MS/s, set silently
        and m.on_rate_changed_calls == calls_before
    )
    passed += 1

    # 7. MaxPerfCheck sets 10 MS/s in one pass without firing OnRateChanged 4x in a loop
    m.set_max_perf(True)
    assert (
        m.capture_rate == 10000000.0
        and m.rate_combo_index == 3
        and m.on_rate_changed_calls == calls_before
        and m.held == {"oscilloscope", "digital-scope"}
    )
    passed += 1

    # 8. Closing window while MaxPerfCheck is ticked releases held instruments on the rail
    m.close_window()
    assert len(m.held) == 0
    passed += 1

    print(f"mirror_r174_11_rate_and_init: {passed}/{total} laws passed")


if __name__ == "__main__":
    run()
