# Decoded-data display and record gate (normal LA, not Trigger)

Status: **core groundwork only**; the Logic Analyzer UI and a complete forward-only live decode scanner are NOT wired yet. Do not describe this as a working display/record feature.

## Decisions

- The existing hardware and host Trigger conditions remain untouched. The decoded gate is a separate normal-LA display/record option over all enabled decoder instances.
- A start condition is required; an end condition is optional. The first start opens the visible range, and the first subsequent end closes it. No match means no waveform is shown. Record is optional; display gating applies even when Record is off.
- Record requires an `.enfla` path selected **before** arming. A successful end saves automatically. For manual Stop before end (or when no end is configured), **ask whether to save the incomplete interval**. Cancel means no file is written.
- Known raw gaps remain explicit seams with their known missing-sample counts (or unknown). Never stitch a byte condition across a known gap. If the retained interval exceeds the live ring or the `.enfla` limit of 50,000,000 words, **stop with a warning**; do not silently save the newest tail in place of the requested first interval.

## Core groundwork

- `DecodedIntervalGate` receives chronologically ordered, absolute-time `CaptureEvent` instances; it uses the existing byte parser/temporal-run matcher, isolates decoder source/lane/frame groups, and resets byte runs when its caller reports a seam. It exposes absolute sample bounds for the requested first interval. It is **not** connected to the UI yet.
- `LiveRecord.SliceAbsolute` copies precisely a retained absolute interval, refuses evicted/oversized intervals, and projects seam indices plus measured/unknown gap lengths. The caller must hold the same external lock used by live ingestion. Self-tests cover wrap refusal and seam projection.

## Remaining implementation / acceptance blockers

1. Add independent UI controls for start/end syntax (text, decimal, hex), enable, Record and preselected `.enfla` path; define numeric matching for decoded values wider than one byte. Do not reuse the Trigger checkbox.
2. Add a **forward-only** decode worker that scans every raw input interval, in acquisition order, for every active decoder. Current live decode periodically scans the newest bounded window and can omit earlier matches. A rolling UI event database is therefore not an authoritative feed. The worker must preserve decoder frame continuity at window boundaries (or report that it cannot prove a match), carry configuration snapshots, and stop on any unscanned evicted interval, decoder failure/row cap or backlog; it must never silently skip a window. Keep heavy decoder work off the UI thread and do not block the ingest lock during decode.
3. Gate the chart and the frozen capture at the exact raw sample bounds, including an open interval; arrange auto-stop and atomic `.enfla` save on end. On manual Stop prompt to save/discard the incomplete interval. Include segment metadata, sample rate, lane count and decoder configuration; do not include pre-match raw samples in Record.
4. Test cross-window byte conditions, interleaved streams, earliest match order, gaps and lost data, both UI modes, Stop choices, file round-trip and maximum capacity; build and run Core self-tests on Windows, then board/throughput integration. The current sandbox has no `dotnet` toolchain or board, so no Windows/build/board result is claimed here.
