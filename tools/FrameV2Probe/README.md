# ENF2 frame, session and retained-reducer probe

Run on .NET 10 from the repository root:

```
dotnet run --project tools/FrameV2Probe -c Release
```

The probe exercises the real V2 codec, ledger, native ring, detached consumers,
retained reducer and recording reader, plus TCP/UDP loopback. Its synthetic tests
and loopback are not a physical ADC, deployed board protocol, throughput or
losslessness test. The experimental ENF2-only WPF view is a separate menu item;
the production scope has not been migrated and SciChart has not been removed.

For cross-language C fixtures and the optional older-runtime Linux smoke test,
see `docs/FRAME_V2_CONTRACT.md`. `run_linux.py` accepts `--c-session-fixture`
after the preceding C fixture options to validate the portable negotiated C
session response and frame against the host. Running under CoreCLR 3.1 with
shims does not prove the product's .NET 10/WPF build.

The probe also checks bounded, gap-rejecting raw planar windows and a
multi-frame 16-bit FFT tone using the project's real FFT implementation. The
optional `--c-lwip-fixture` (after the four existing C fixtures) decodes the
wire from the fake-lwIP adapter test. This is host-only interop, not a
firmware, Ethernet DMA or WPF test.

The opt-in recorder can now exchange its detached worker's preallocated buffer
with a bounded output slot. Tests exercise blocked-writer queue pressure, spare
buffer exchanges on drops, raw payload replay, gaps, both widths and the copy
fallback. This avoids a second payload copy in the compatible recorder path;
physical input, Windows, actual disk throughput and sustained lossless recording
remain unverified.

ENFRAW3 playback tests cover an independently blocked sequential consumer,
interruptible sample-grid pacing, explicit file loss metadata, valid footer and
truncation. These are correctness checks, not a disk or device throughput test.


The opt-in independent shadow checker tests sampled raw statistics against
fine and whole-window pyramid queries. Tests deliberately corrupt the pyramid
parent, inject missing/gap data, and check lifecycle and sparse channel masks.
The sampling is not full-run verification or byte-level integrity.


The integer-G history probe includes fixed-anchor expiry without silently
sliding the frozen view. XY projection tests cover independent channel
raw-code divisors and chart offsets for int8 and int16; these are not volts.


Configurable software edge tests cover both polarities and widths, symmetric
hysteresis/glitch cancellation, large G, CH2, gaps and randomized zero-hysteresis
edges. This is a bounded display search, not a physical trigger or event ledger.


Recent probes also cover linear read-only replay from a selected G, a bounded
independent streaming edge monitor, and an optional detached live FFT consumer.
Their tests include gaps, skipped samples, invalidation, bounded history and
nonblocking snapshots; the FFT probe compares signed raw results against an
independent DFT and checks isolation using a paced synthetic source and an
in-memory recorder. These do not establish board input or Windows performance.
See `docs/ACQUISITION_HANDOFF_FA.md` for the current board integration status.
