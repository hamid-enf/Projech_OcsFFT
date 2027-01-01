# Build + self-test verdict

- commit: `d0a6f7867a90b6242b1cc04eb961f8219ea753f8`
- branch: `arena/f45dac3d-projech-ocsfft`
- run: #2620
- build: **success**
- self-test: **cancelled**
- focused App planar tests: **skipped**

## Self-test

- build tag: `build R282.700 · 2026-11-28 — Three tests written and all three thr`
- core:         ``
- runner total: ``

## Core self-test failures

```
[FAIL] direct display settings freeze passthrough and detect even reverted value-changing edits
[FAIL] processed MSO unequal buffer capacities return the same suffix in every plane — read=True count=4 first=8.433056696372255/8.433056696372319
[FAIL] MSO equal suffix across Sample D=1 with odd and unequal buffers —
[FAIL] MSO equal suffix across Sample D=2 with odd and unequal buffers —
[FAIL] MSO equal suffix across Sample D=3 with odd and unequal buffers —
[FAIL] MSO equal suffix across PeakDetect D=1 with odd and unequal buffers —
[FAIL] MSO equal suffix across PeakDetect D=2 with odd and unequal buffers —
[FAIL] MSO equal suffix across PeakDetect D=3 with odd and unequal buffers —
[FAIL] MSO equal suffix across HighRes D=1 with odd and unequal buffers —
[FAIL] MSO equal suffix across HighRes D=2 with odd and unequal buffers —
[FAIL] MSO equal suffix across HighRes D=3 with odd and unequal buffers —
[FAIL] MSO equal suffix across Average D=1 with odd and unequal buffers —
[FAIL] MSO equal suffix across Average D=2 with odd and unequal buffers —
[FAIL] MSO equal suffix across Average D=3 with odd and unequal buffers —
[FAIL] MSO equal suffix across Envelope D=1 with odd and unequal buffers —
[FAIL] MSO equal suffix across Envelope D=2 with odd and unequal buffers —
[FAIL] MSO equal suffix across Envelope D=3 with odd and unequal buffers —
[FAIL] FFT concurrent snapshots use whole processing configurations or refuse — good=0 refused=72 bad=2928 error=
[FAIL] STFT channel epoch keeps no-op and rejects frontend ABA
[FAIL] planar FFT, synchronized MSO and STFT keep the pre-HighRes front-end clock while publishing the acquired rate — fft=False mso=False stft=False
[FAIL] PlanarDisplayFrameBuilder per-channel lineSkews align Points/Envelope/Cursor and PlanarFftTap.TrySnapshotAtEnd freezes exact cross-channel endG across later writes
[FAIL] PlanarStftTap.TryReadNewAtEnd bounds all channels to one PublishedG and PlanarFftTap.TrySnapshotSynchronizedTail captures lockstep MSO frames
[FAIL] planar rolling depth edit preserves or resets carry appropriately in Sample
[FAIL] planar rolling depth edit preserves or resets carry appropriately in PeakDetect
[FAIL] planar rolling depth edit preserves or resets carry appropriately in HighRes
[FAIL] planar rolling depth edit preserves or resets carry appropriately in Average
[FAIL] planar rolling depth edit preserves or resets carry appropriately in Envelope
[FAIL] planar block processor resets on geometry changes and refuses backward or mismatched clocks
[FAIL] borrowed decimator buffers overwrite across gap and geometry while owned copies stay stable
[FAIL] planar advanced scan overrun is fatal rather than a silent retry
[FAIL] planar edge and advanced triggers report eviction before the first scan
[FAIL] trigger diagnostics preserve unknown initial lag and report eviction before the first scan
[FAIL] trigger diagnostics distinguish eviction after scan progress from unknown startup lag
[FAIL] GPT-F14: the passthrough verdict — the canon-default chain is a bit-exact identity, yet Applied is true and the summary honestly says 'DC · 1X (a numeric passthrough)': the RAW phrase is reserved for a feed that BYPASSED the stage — identity=False summary='applied · AC · 1X'
[FAIL] Robotics Lab, Chart Lab and the R286 simulated board have LAB provenance (AudioAnalyzer retired into DspLab Tab 9)
[FAIL] LX-01 golden: default Voltage channel remains unchanged
[FAIL] the App assembly is not loaded, so the window's scene cannot be inspected — this run is a Core-only self-test; the scene checks execute in the packaged App. If this appears in the PACKAGED run, the runner's startup changed. [RUN] Circuit Lab 3D/editing, and an inductor at DC
```

_(full untruncated log: report/console-log.txt on this branch)_

## Focused App planar failures

```
No App planar log; the step did not run.
```

