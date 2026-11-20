# LA acceptance gate — software delivered vs hardware/Windows evidence

This is a test plan, **not a passing test report**. There is no `dotnet` or STM32 board in this workspace. Do not ship a native-main-chart swap or raise the 20 MS/s cap just because the software-only tests below pass.

## Software battery available here

- `sh firmware/enf/tests/run.sh`: host 759/759 native + sanitized; FFTA 205/205 native/sanitized and 208/208 CMSIS; port stubs 349/349 native/sanitized (last run in this branch).
- `python3 tools/NativeChartProbe/test_logic_integration.py`: LA-scoped 3/3 (the repository-wide handler scan still has unrelated partial-file diagnostics).
- `python3 tools/mirrors/mirror_native_la_migration_gate.py`, `python3 tools/mirrors/mirror_la_route_and_rate.py`, `python3 tools/mirrors/mirror_r606_decode_transport.py`, `python3 tools/mirrors/mirror_r655_decode_source_and_views.py`: source-backed contracts, not execution of WPF.
- `python3 tools/test_la_rate_evidence_gate.py`: synthetic input-validation tests only, never hardware measurements.

## Windows build and visual parity (not executed here)

1. Build `OcsFFT_Solution` for its documented Windows framework; run Core, Transport/App self-tests and `tools/NativeChartProbe` pure probe. The new SPI transport fake tests must execute; a tree-sitter parse is not compilation.
2. In the main LA, select BOARD: the route must continue to say **HOST**, while `Capture BOARD SPI decoded-only…` becomes visible immediately under the selector. Selecting Rebuilt clock must explicitly say **not implemented**. The narrower right dock should retain its splitter; with three enabled lanes, Fit should show a small blank margin above and below without shifting bands off their time/lane positions. Pan/zoom/resize with Word spans / Dashed bit grid / 0/1 bit values enabled: pixel guides must never remain detached at old positions; waiting for the next LOD redraw may temporarily hide them.
3. In a **finite** LA capture, open Advanced → Native snapshot. Compare edges, both sides of every seam, visible lane mask, index/fs and no line across a gap against the main chart. For >8192 essential points the preview must open the density overview instead of a fake digital waveform; check transition counts, amber seam bins, keyboard Left/Right/Enter and click into exact ≤2048-sample detail. Resize narrow/wide and verify no clipped warning or inaccessible Stop/close action.
3. Do **not** replace `DigitalLaneChart` yet: decoder bands with track/error/instance metadata, marker/measurement/rail, Live viewport and all gestures still lack validated native parity. A static screenshot is not an acceptance test for those interactions.

## On-board decoded-only SPI (not executed here)

1. Flash the **new** firmware and verify 0x24 capabilities, 0x25 configuration, non-push 0x21 ARM, 0x26 frames and 0x29 integrity stats. An old image without 0x29 must refuse BOARD decoded-only and start a separate HOST raw Live run on a safely released startup refusal. If ARM has no ACK or STOP/disarm fails, it must **not** auto-start HOST.
2. Map real SCLK + one data pin (MOSI **or** MISO), optionally CS, to actual LA inputs (D0=PH8, D1=PH9, D2=PH11; PH10 is an output, not D2). Check three-wire MISO-only (as in the user's screenshot), MOSI-only, four-wire dual-data and two-wire no-CS, CPOL/CPHA, CS polarity, MSB/LSB and 1..16 bits. For MISO-only the firmware primary slot kind is MOSI but the displayed role must be MISO, explicitly derived from the editor pin map; the board still decodes the values. Unmapped/disabled, duplicate, no-data and >16-bit configurations must refuse without truncation. Non-SPI modes stay HOST.
3. While BOARD window owns the reader, raw LOGIC_STREAM_READ must answer ST_ORDER without advancing the cursor. While raw push is active, DECODE_READ and DECODE_STATS must answer ST_ORDER. The window must show board frame indices/rate, cumulative raw gap **deltas** separately from per-reply dropped frames; no raw waveform or measured/reconstructed clock is implied. A sample gap inside a reply has **unknown exact boundary**. A stop tail is **not** proved complete.
4. Inject a controlled gap and a frame burst >48: ensure gap and frame losses are separately reported and multiple 48-frame responses are drained. Compare board frames and HOST decode only on an independently verified identical reference signal; this separate window is a new capture, not a decode of the previous raw record.

## 24 / 26.667 / 30 MS/s: conditional research, no enablement

`python3 tools/la_rate_evidence_gate.py path/to/measurement.json` refuses when measurements are missing and returns only *conditional review* when all submitted numeric gates pass. For each lane width and quiet/dense/interference workload, independently log source and received samples/edges, actual reference rate, DMA/DMAMUX errors, reader latency, raw gaps, frame drops, CPU and wire bytes/s. Confirm memory placement and simultaneous instrument quiescence. The 240 MHz TIM4 divisors 10/9/8 prove only nominal trigger rates; the product cap remains 20 MS/s until hardware evidence and main-chart correctness pass.
