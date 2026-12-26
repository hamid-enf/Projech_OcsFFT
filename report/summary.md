# Build + self-test verdict

- commit: `7c8941082b446dc09c0503edc5ed4e8d68e19d7c`
- branch: `arena/845cf3a7-projech-ocsfft`
- run: #2460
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
[FAIL] FFT concurrent snapshots use whole processing configurations or refuse — good=0 refused=185 bad=2815 error=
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
[FAIL] RG-D: LM317 divider 240/1.5k sets ~9.1 V from 15 V (Vload 9.775) — 9.774943678515106 burned=False T=25.353 Prated=0.25 |ElReg vin=15.006 vout=9.7828 iout=0.099341 iin=0.10439 p=0.5517 gin=0 trip=False burst=1 hic=0 over=0 march=0 d=0
[FAIL] SW-M: MP1584EN regulates ~3.2 V with no catch diode (LS-FET freewheel) (Vload 5.471) — 5.470526956228023 burned=False T=25.003 Prated=0.25 |ElReg vin=12.003 vsw=10.928 iout=6.6996E-89 iin=0.004 p=0.04801 gin=1.25E-06 duty=0 sw=0 isw=0 fscale=1 trip=False burst=0 hic=0 over=0 march=0 d=0
```

_(full untruncated log: report/console-log.txt on this branch)_

## Focused App planar failures

```
No App planar log; the step did not run.
```

