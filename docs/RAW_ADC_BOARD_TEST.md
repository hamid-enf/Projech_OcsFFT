# RAW ADC archive — Windows + board acceptance run

This is a **test procedure**, not a certification. Use the current App, firmware,
port and linker script from the same revision. Do not mix an old board flash with
a new desktop build. The optional RAW archive requires replay setup v1; an old
flash must refuse **before START**, not silently fall back to best-effort UDP.
The source ADC cannot be guaranteed continuous at a rate above physical
board/link/disk capacity: firmware ends the acquisition early at staging high
water and records `board-capacity-stop=True` rather than pretending a complete
requested-duration Run. The final physical ADC conversion remains unproved by
the DMA cursor; matched counters do **not** certify physical losslessness.

## Before any acquisition

1. On Windows, build the **whole solution** and run the console suite; save
   both outputs and the final `Failed: 0` line. From the repository root in
   PowerShell:

   ```powershell
   dotnet build OcsFFT_Solution/OcsFFT.sln -c Debug -p:ContinuousIntegrationBuild=true
   dotnet run --project OcsFFT_Solution/tests/OcsFFT.Core.Tests -c Debug
   ```

   If the build fails, **do not run the board experiment** with a stale exe.
   Capture the first compiler error with its file/line; a previous self-test
   count (7830/0) predates this change and is not a pass for this build.
2. Rebuild and flash the ENF firmware against the matching `enf.h`,
   `enf_stream.c`, `enf_ctl.c`, `enf_device.c` and `enf_stm32_port.c`. The port
   vtable grew a physical-freeze and a stage-capacity hook: **recompile** it;
   never reuse an older object file. Use the ready linker script
   `firmware/enf/STM32H743IITX_FLASH_ENF_READY.ld`, or transfer its `.sdram`
   section and correct SDRAM origin to the active Cube linker script. Inspect
   the generated map: `adc_stage` (6 MiB) and `replay_slots` (6,062,080 B)
   must both be inside the 32 MiB SDRAM region `0xC0000000..0xC2000000`.
   Watch the boot `DBG mem:` SDRAM probe; do not run if it fails or if START
   rejects firmware replay setup.
3. Ensure the Windows Ethernet interface/serial setup follows
   `firmware/enf/README.md`. Use an existing local directory on a fast disk
   with plenty of free space: at 3 MS/s I16, each channel can produce about
   3.6 GB per 10 minutes. In Scope select RAW transfer, choose the archive
   directory, and enable **Archive original ADC codes on the next ENF Run**.
   Avoid any MINMAX/AVG/SKIP run as evidence for original codes.

## Run order (save the complete log and run directory for each)

| Test | Procedure | Required observations |
| --- | --- | --- |
| A. Brief baseline | One channel, I8 RAW, conservative rate; Stop after several seconds. Repeat I16 and a two-channel RAW run. | Exactly one sealed `.enfraw` per requested channel; `stop-ACK=True`, `eos-observed=True`, `eos-vs-stop=True`, `board-finals-wide=True`, `board-SENT-vs-file-u64=match`. Equal per-channel grid counts for multi-channel. `refused-all-ch=0`, `wire-dseq-gaps=0`, `udp-replay-.../failures=.../0`, board dropped/dma=0, `board-capacity-stop=False`. `first-index=0`, `index-estimated=False`, `verified-files=True`. The verdict still says `PHYSICAL TAIL STILL UNPROVEN`. |
| B. Sustained stress | Reproduce the previous two-channel 16-bit RAW configuration (effective ~1.80 MS/s), with Scope visibly drawing; run longer than the earlier 9 s and 82 s failures if possible. | Same counters and per-channel file checks. If board cannot sustain it, `board-capacity-stop=True` and `INCOMPLETE` are **expected safe failures**. Silent continuation with a nonzero board drop, unverified EOS, or missing file sample is not a pass. |
| C. UI/disk interference | Repeat with redraw pressure; temporarily stall UI without blocking the receiver, then stress disk/GC under controlled conditions. Stop/restart while backlog is present. | No index relabeling between two ADC channels. A delay within finite staging/replay coverage may be recovered (`udp-replay-requests/recovered` can rise while final `wire-dseq-gaps=0`). If the cache or staging is exceeded, the Run must be explicitly `INCOMPLETE` or capacity-stopped; it must not silently report success. |
| D. Resolution/format | For each supported 8..16-bit resolution, capture edge and random signed codes with an independently known input when available; also test two- and three-channel configurations. | Compare archived integer codes/index/order to that known input, not to the plotted voltages. A clean file CRC/count alone proves only the received prefix, not every conversion. |

`accepted-all-ch` and `written-all-ch` are **sums over channels**;
`per-channel` and board `produced/sent/dropped` use the **shared ADC grid**.
Do not compare the sum directly to board `sent` or add estimated index gaps
to dropped samples. An incomplete Run's existing accepted codes should still
be sealed/readable; do not call such a file a complete requested-duration run.
If a test does not reach STOP/EOS, preserve its partial directory and logs.

## Return these minimal diagnostics

- The Windows build output and final self-test `Passed/Failed` line (plus the
  first failure, if any); exact flashed firmware revision and linker map's
  SDRAM addresses, boot `DBG mem:` line.
- The complete `RAW ADC archive — ...` summary for each run; its Stop/Scope
  accounting lines; requested/effective rate, channel mask, resolution,
  duration, PC Ethernet speed and available disk space. If safe, include a
  short raw file or `RawAdcJournal.Inspect` summary; **do not commit multi-GB
  recordings** to Git.
- For a failure, note whether it is board dropped/dma, UDP/replay failure,
  writer refusal, missing EOS, capacity-stop, or inconsistent file counts.
  These are separate fault domains and call for different fixes.

Firmware host/port-stub tests and mirror tests are necessary regression checks,
not substitutions for this Windows/physical-board acceptance run.

## Staging bottleneck / MDMA comparison matrix

This is a controlled follow-up to the 3 MS/s two-channel loss in the 2026-11-26
log, not a claim that MDMA is the cause or the solution. Keep the same input,
rate, resolution, channel mask, UI load, disk and cable within each paired
comparison. Record the effective rate, firmware revision/compile definitions,
Cube-generated MDMA handles, IRQ dispatch and actual linker map. The tracked
`.ioc` is not evidence of what is flashed. First build the existing CPU path;
only prepare the optional MDMA firmware after following and verifying all of
`firmware/cube/ADC_STAGE_MDMA_SETUP.md`. Do not just enable the macro. The
boot diagnostic is conditional on `ENF_DIAG`; retain GET_PROFILE as well.

1. With RAW I8, run two channels at 1.0, 1.3, 1.5, 2.0, 2.5 and 3.0 MS/s
   in ascending order. At each rate record a short run and a sustained run
   (at least 90 seconds if stable and resources permit), first without archive
   and then with archive on the same local disk. Repeat runs; note early STOP,
   manual intervention, resource limits and failure instead of extending an
   already invalid run. A capacity stop is an expected safe failure, not a pass.
2. Repeat the same matrix with the correctly configured MDMA build, including
   a new START after a guard-triggered run, then reset/reinitialize and repeat.
   Do not interpret a timing difference across different effective rates or
   loads as an MDMA improvement. Compare time-to-first-drop/capacity-stop and
   high-water evolution, not only short-run totals.
3. At each STOP save the complete ENF DWT profile (mode, all config masks,
   pending, start/error/guard/rearm events and stage/stream/poll timings),
   board produced/sent/dropped/dma, ADC/DMA errors, STOP/EOS, index quality,
   archive verdict, dseq/replay/writer/display counters and NIC/UDP counter
   snapshots with timestamps. Nested DWT rows are not additive; START-time
   ready does not prove an MDMA transfer actually completed. Missing rows,
   disabled profiling or absent diagnostic output are unknown, not zero.
4. Compare actual sample codes and shared channel indices against a known,
   independently generated/reference signal over the received range whenever
   possible. Counts, CRC, STOP/EOS and no reported gaps alone cannot establish
   every physical conversion or the final tail. Record one-channel and I16
   baselines separately; do not infer them from two-channel I8 numbers.
5. Investigate first failing domain rather than summing distinct counters:
   board drop/high-water indicates source/staging capacity; dseq/NIC delta is
   transport evidence; writer refusal or backlog is host/storage evidence;
   display overflow is display-only. Faults may coexist, and counters are
   neither exhaustive nor proof of root cause. Preserve logs and small
   inspect summaries, not multi-gigabyte recordings in Git.

A candidate is acceptable for further assessment only when the same matrix
shows no unexplained mismatches or reported loss, no incomplete verdict, and
reproducible sustained improvement under the same conditions. Even then state
that physical conversion completeness and tail remain unproven until measured
independently on the actual board. On an unexpected error or unstable hardware
state stop testing; revert to the known configuration and fully reinitialize.
