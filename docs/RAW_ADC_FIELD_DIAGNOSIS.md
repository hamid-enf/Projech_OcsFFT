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

For the throughput experiment, repeat at 1 MS/s as control, then 2 MS/s with
archive enabled, and preserve **full** per-second census, transport/replay
stats, EOS/STOP summary and firmware build ID. Change only one factor at a
time (e.g. chart rendering load) to distinguish board stage saturation from
host receive or disk pressure. `board-capacity-stop=True` is the correct
honest verdict when a configuration outruns the stage/link; it is not cured
by forcing the requested run duration.
