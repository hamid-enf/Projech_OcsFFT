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
