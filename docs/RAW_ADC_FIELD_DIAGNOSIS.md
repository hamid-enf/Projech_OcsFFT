# Two-channel board follow-up: capacity stop versus measured phase

Observed board report (2026-11-22, user-supplied; not reproduced here):

- Two channels at 1 MS/s, 8-bit RAW: approximately 187 s, 187,377,722
  codes/channel. Accepted/written match board sent; no reported gaps, replay,
  drops or capacity-stop. EOS/STOP counters agree; physical ADC tail is still
  not independently proved.
- Dial values 3/4/5/6 MS/s all actually ran on the **~2.99 MS/s grid** after
  clamping. At this rate the board reported `board-capacity-stop=True` after
  approximately 1–3 s. `enf_device.c` freezes the ADC when its unsent stage
  reaches **3/4 of retention capacity**, drains the retained prefix and sends
  EOS. This is deliberate safe early termination of an unsustainable RAW
  configuration, not a Scope UI STOP and not proof of an ADC phase problem.
  Do not disable this guard to make the UI continue: the DMA stage would lap.
  The follow-up firmware removes two avoidable CPU/poll ceilings: its legacy
  RAW packet sizing now uses constant-time MTU arithmetic (instead of one
  multiply/compare per sample), and a poll may drain up to four 2048-grid
  batches while its existing 1.5 ms guard permits (formerly only two).
  These changes improve the opportunity to keep up, **not** the measured
  physical link/host goodput. Reflash and retest before claiming a new rate.
- At 2 MS/s the reported run had 2029 wire dseq gaps, 3462/3461/1 UDP
  replay requested/recovered/failed, 181172 host overflow-dropped samples and
  board-SENT/file mismatch. This is a separate, incomplete receiver/archive
  run; a larger chart ring cannot recover an evicted packet. The reported
  `rx` census spikes need the complete per-second rows, receive counters and
  packet capture before attributing them to a particular layer.
- DAC A/B sync ACK means the firmware issued a restart of both **running**
  DAC channels from their first table entry; it does not measure the analog
  pins. The DACs are paced independently (TIM7 and TIM2), restarted
  sequentially, while the ADC channels use one TIM6 trigger in shared mode.
  Before this follow-up, a DMA underrun on one DAC restarted **only that
  channel**, changing relative phase by an arbitrary poll delay. The firmware
  now restarts **both running AWGs together** on either DMA underrun; the
  affected interval remains invalid and the restart still uses sequential
  timer enables. A fixed offset, different load/cable, or the UI's channel
  deskew/X-position can affect observed phase in different ways. At 100 kHz
  and 1 MS/s there are only 10 ADC points/period.
  The user reported 4.8 MS/s DAC with buffer ON; this is above the firmware's
  documented 1 MS/s buffered-path specification. Do not claim a precise
  analog phase from the digital SYNC ACK or from `xdrift`/`xs` in milliseconds.

## What the rate dial can and cannot promise

1 MS/s per channel is the **highest demonstrated sustained RAW+archive** rate
in this report, not a configured maximum of the ADC. At 2 MS/s 2ch/8-bit RAW
the payload demand (including ENFS headers) is about **4.072 MB/s**; at
2.99 MS/s it is **6.088 MB/s**. Both are under the firmware's 10 MB/s
application-level link budget, but UDP packets/s, on-board copy/pack work,
Windows reception, writer and live UI must **all** keep up. In contrast,
2.99 MS/s 2ch/16-bit RAW needs about **12.175 MB/s**, exceeding even that
optimistic budget: use 8-bit, fewer channels, a lower pace, or a lossy XFER
preview if exact original codes are not required. XFER cannot substitute for
a lossless original-code archive. No amount of extra SDRAM makes a sustained
service deficit sustainable; it only postpones the capacity-stop.

## Bounded offline phase check on the next two-channel RAW acquisition

Use the **same run's** sealed `channel-1.enfraw` and `channel-2.enfraw`, with a
known 100 kHz input into both ADCs. On Windows with Python 3 installed, from
repo root (quote paths containing spaces):

```powershell
python tools/raw_adc_phase_probe.py "C:\path\to\run\channel-1.enfraw" "C:\path\to\run\channel-2.enfraw" --hz 100000 --windows 180 --every 1
python tools/test_raw_adc_phase_probe.py
```

The tool streams both complete files, validates block/header CRCs and seals,
selects short windows by **absolute ADC sample index** (rather than aligning
by host arrival time), and reports wrapped channel-2-minus-channel-1 phase.
A gap, estimated index, missing tail, low-amplitude tone or corrupt file is
not a valid phase measurement. A constant nonzero difference points toward
static analog or offset calibration; changing phase **in the archived samples**
with no gaps deserves checking the DAC underrun/rearm counters (`DBG awg: health`
with `udr=` / `rearmFail=`) and independent analog probes. If the files remain aligned
while only the Scope display moves, check CH1/CH2 X-position, deskew and
coverage (`cov`, `xe`, `ep`, `xdrift`, `xs`). This comparison cannot prove
which physical DAC pin changed or that the physical ADC conversions are
complete. Keep large recordings outside Git.

For the throughput experiment, rebuild/flash the matching firmware first.
Repeat at 1 MS/s as control, then 1.5 and 2 MS/s with two channels, 8-bit
RAW archive enabled; attempt ~2.99 MS/s only if the previous rate sustains
without a rising stage backlog, failed replay or writer refusal. Preserve
**full** per-second census, transport/replay stats, EOS/STOP summary and
firmware build ID. Change only one factor at a
time (e.g. chart rendering load) to distinguish board stage saturation from
host receive or disk pressure. `board-capacity-stop=True` is the correct
honest verdict when a configuration outruns the stage/link; it is not cured
by forcing the requested run duration.
