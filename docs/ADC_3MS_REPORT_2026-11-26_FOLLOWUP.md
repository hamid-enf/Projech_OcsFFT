# Follow-up: 26 November 12:33 two-channel report

The user's `report.txt` (commit `ad96b03`) contains a 15.66 s 1 MS/s and a
roughly 62.7 s 3 MS/s Run, both 2-channel I8 RAW, with the **experimental
planar-backed live path**. Both also opened the separate automatic ENFDEEP2
recorder; the RAW archive checkbox and this recorder are not the same feature.
These two captures are not a controlled comparison with prior Runs.

* 1 MS/s: board `produced=sent=15660097`, `dropped=dma_overrun=0`, wire
  `dseq=0`, UDP queue `qdrop=0`, `rxerr=0`, planar missing/ch=0. There were
  28,750 staged-undrained samples at retirement and the physical tail was
  not certified. This is not proof that no short display blink occurred.
* 3 MS/s: board `produced=188004903`, `sent=151356296`,
  `dropped=dma_overrun=36648607` on the common per-channel grid (~19.5% of
  reported production). `adc_stage_high_water=1047648`, near the 1,048,576
  sample capacity. The host reports 71,012 gaps and 10,353,263 display-ring
  overflow samples across channels; these counters refer to different or
  overlapping domains and must not be added to board drops. UDP reports
  `dseq=0`, `qdrop=0`, `rxerr=0` during this Run. Those counters do not
  certify the physical ADC tail or rule out every possible network failure.
* In both Runs `MDMA_MODE=2` means unavailable. CH1 mask `0x00003FD0` flags
  priority, source/destination increments, source/destination data size,
  alignment, source/destination burst and buffer length/burst validation.
  CH2 and CH3 masks were zero at START. This is a configuration diagnosis,
  not a completed-transfer witness; it is consistent with CH1 settings in
  the tracked `.ioc`, but that file alone does not prove the flashed Cube
  configuration. The user subsequently supplied generated `mdma.c`, `mdma.h`
  and `stm32h7xx_it.c`: their Channel0 has LOW priority, word sizes/increments,
  packing and single bursts, while Channels 1, 2 and 3 have the expected
  HIGH/halfword/right/4-beat/32-byte setup. The IRQ handler dispatches all four
  and sets priority 2 in `MX_MDMA_Init`. The ENF port defaults to Channels
  0/1/2, explaining the observed mask if those supplied files match the flash.
  A possible board-specific mapping is `ENF_ADC_MDMA_HANDLE_CH1` =
  `hmdma_mdma_channel1_sw_0`, CH2 = `hmdma_mdma_channel2_sw_0`, CH3 =
  `hmdma_mdma_channel3_sw_0`. Do not apply it until the complete project proves
  these three handles/channels are not owned by anything else, `MX_MDMA_Init`
  precedes ENF init, the exact flashed code and Cube header/defines match, and
  cache/SDRAM configuration is checked. The available files do not establish
  those facts. This is not a board-tested fix; verify bit-exact data and all
  guards/diagnostics in the rate matrix.
  `ADC_STAGE_MDMA` did not appear. In the 3 MS/s Run CPU
  `ADC_STAGE_COPY` averaged 316.508 µs/call, `ADC_STATUS_POLL` 647.642 µs,
  `STREAM_SEND` 129.933 µs. These ranges may be nested; their averages must
  not be summed as independent CPU load. They support investigating staging,
  but do not by themselves prove that enabling MDMA fixes throughput.
* At 3 MS/s `Planar index estimated` was observed about 0.17 seconds after
  Run start and is session-sticky. The phase and X-Y gates deliberately refuse
  uncertain planar indices; they do not have an intrinsic 1 MS/s cutoff. The
  100 kHz sine fitter was also checked with synthetic paired 3 MS/s inputs,
  including a 1-sample (-12 degree) offset and a gap. This checks only the
  numeric fitter, not the live WPF path, ADC simultaneity or analog front end.
* The report's two DAC outputs were started by the SYNC command and both used
  4.8 MS/s DAC updates with output buffers ON, which the app itself warns is
  above the stated buffered DAC specification. The firmware starts two timer
  handles back-to-back, not with a single simultaneous hardware trigger; DAC
  table restart is not a measured zero physical phase. For an independent
  analog comparison, split **one** stable source to CH1 and CH2 with suitable
  cabling/impedance and safe voltage levels; note front-end/sample-time and
  trigger settings. Do not infer electrical simultaneity from the graph alone.

## Diagnostic controls

RAW archive has its own UI checkbox and must remain off for a display-only
comparison. Deep ENFDEEP2 recording is now **off by default**. To opt in,
select `Record deep history on the next rolling ENF Run` under RECORDING before
starting the acquisition; the setting is sampled at START and applies until
that acquisition stops. Its default destination is shown in the UI as
`%LOCALAPPDATA%\ENF\OcsFFT\records`, and it can consume gigabytes. Changing
the checkbox mid-run affects the next Run, not the current one. The earlier
`OCSFFT_DEEP_RECORD` environment switch no longer enables or disables it; no
environment setting bypasses the checkbox. When unselected, no deep history
file is created for the Run. Existing files are never automatically deleted.
Native session recording, RAW archive, optional lossless disk capture and
explicit mask-fail saves are separate controls; normal diagnostic log files
are also separate. This does not fix board-side throughput.

The user's report also has `OCSFFT_PLANAR_LIVE=1` behavior. A controlled A/B
can remove `OCSFFT_PLANAR_LIVE` and `OCSFFT_PLANAR_DIRECT` from the launched
process to select the existing legacy display path; do not assume a speed or
integrity improvement without measuring it. Keep a separate log per Run and
record the exact effective settings. `cov=100/0%` is a per-fold coverage
witness; alone it neither proves a literal disappearance at that exact moment
nor locates its cause. Do not hide actual gaps to make the display look smooth.

## TCP implementation work still required

The production data **and command response** plane is UDP: responses, START,
STOP, EOS, replay and data share datagram parsing and lifetime rules. There is
currently no production ENF TCP transport, and the loopback smoke is not one.
A safe TCP implementation needs a versioned/negotiated choice (old firmware
must refuse rather than silently switch), bounded explicit message framing,
incremental parsing for fragmented/coalesced reads, peer/session identity,
ordering and separate error/timeout/close semantics. The lwIP raw API must
never block ADC polling: `ERR_MEM` and zero send window need bounded queue,
retry and a clearly reported over-capacity stop or gap. Define exactly when
bytes are copied/owned and how disconnect and truncated frames affect STOP,
EOS and partial runs; do not treat an ACK as proof the ADC generated all
samples. Size memory against the actual linker map, lwIP TCP buffers and
available SDRAM, and preserve access to control responses even if the data
receiver stalls. Test fragmentation, malformed length, blocked receiver,
reconnect, STOP race and compatibility against the real parser and port before
adding a production selection, then validate on Windows and hardware.

TCP provides ordered delivery/retransmission while a connection stays viable,
but head-of-line blocking and finite buffers can still push back onto an
unstoppable ADC. The present report's main counted 3 MS/s loss is **before**
UDP reception, so TCP alone cannot solve it.
