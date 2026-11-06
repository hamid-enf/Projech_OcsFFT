# AUDIT BRIEF A — THE BOARD: from the pin to the wire

## YOUR OUTPUT IS A REPORT. DO NOT MODIFY ANY FILE.
Read-only. No edits, no commits, no branches, no "small fixes". If you
find a bug, describe it with file:line and the reasoning that proves
it. A patch is not wanted; a proof is.

---

## 1. The system you are part of (so you never have to leave your lane)

A logic analyser built on an STM32H743 (480 MHz, Cortex-M7) streaming
to a Windows/.NET WPF host over 100 Mbps Ethernet (UDP push).

```
  pins ──TIM4──► GPIO port read ──DMA──► SDRAM ring ──RLE/packed──► UDP
   D0..D6 on Port H (7 lanes)                                        │
   D7..D12 on Port D (6 lanes)                                       │
                                                      ╔═════════════▼═══════════╗
   YOU OWN EVERYTHING ABOVE THIS LINE                 ║ Agent B owns the host   ║
                                                      ║ ingest; Agent C owns    ║
                                                      ║ decode + display.       ║
                                                      ╚═════════════════════════╝
```

You do **not** need to read the C# host to do your job, and you should
not spend time there. Where the host's behaviour matters to you it is
stated below as a given.

## 2. The complaint, in the owner's own measurements

- At **1 MS/s** decode is good. At **2 MS/s** occasional garbage. At
  **5 MS/s** "mostly nonsense". At **10 MS/s** worse.
- The host draws a mark wherever the stream is **discontinuous** (samples
  on either side are not adjacent in time). At 5 MS/s these marks appear
  with a period of roughly **18.33 ms, 18.52 ms, sometimes 8 ms**, and
  **simultaneously on all three lanes he is watching**.
- Simultaneity across lanes means it is not signal — it is a whole-word
  gap, i.e. the acquisition/transport lost samples.
- His bus: **SPI, 3 lanes (SCLK + MOSI + CS), SCLK 250 kHz.** That is
  ~500k SCLK edges/s; with MOSI and CS, order 750k edges/s **total, and
  this number belongs to the signal — it does not change with the
  sample rate** (except that a faster sample rate resolves more of the
  real edges, including ringing that a slower rate averages away).
- His hardware ceiling is ~11.4 MS/s for 7 packed lanes on a 10 MB/s link.

**The owner's sharpest question, which is really yours:** the decode
used to be *better* when the PC did all the work on raw samples and the
board did nothing clever. Every optimisation since has made the
observed decode worse. Is the board now losing samples it did not use
to lose?

## 3. Your scope, precisely

`firmware/enf/` — in particular `enf_logic.c`, `enf.h`, and the push
path. Build and run the firmware test suite with `firmware/enf/tests/run.sh`
(it currently passes 470/470 twice, 34/34, 217/217).

### The constants you must reason about (all in `enf.h`)

| constant | value | line |
|---|---|---|
| `ENF_LOGIC_MAX_DEPTH` | 262144 samples (512 KB at 2 B/sample) | 541 |
| `ENF_LOGIC_MAX_RATE` | 10,000,000 S/s (TIM4 / 24) | 547 |
| `ENF_LOGIC_MAXPERF_RATE` | 20,000,000 S/s (TIM4 / 12) | 548 |
| `ENF_LOGIC_TIM_CLK_HZ` | 240,000,000 (APB1 TIM4 kernel) | 549 |
| `ENF_LOGIC_BLOCK_HEADER` | 17 B — seq(2) flags(1) first(4) samples(4) … | 550 |
| `ENF_LOGIC_BLOCK_MAX_PAIRS` | 240 → 17 + 240*4 = 977 B < 1024 | 553 |
| `ENF_LOGIC_STREAM_MAX_PAIRS` | 340 → 12+3+7+17 + 340*4 = 1399 B ≤ 1440 MTU | 555 |
| `ENF_LOGIC_BLOCK_SCAN_MAX` | 8192 raw DMA words per block scan | 556 |
| `ENF_LOGIC_PACKED_HEADER` | 20 B | 599 |

In the push loop (`enf_logic.c`): `budget = flush ? 16u : 4u` blocks per
call, and the early-break condition

```c
if (!flush && dropped == 0u && pairs < 128u && samples < 32768u
    && (now_us - dev->logic_last_push_us) < 8000ull) break;
```

Note **8000 µs = 8 ms**, which is one of the periods he observes, and
`4 × 8192 = 32768`, which is the other threshold in the same condition.
Treat that coincidence as a lead, not a conclusion.

## 4. The questions you must answer

1. **Draw the real pipeline** from TIM4 trigger to UDP `sendto`, naming
   every buffer, its size in samples and bytes, and who writes and reads
   it. Include the DMA double-buffer halves and the SDRAM arena.

2. **Compute the steady-state budget at 1, 2, 5, 10 and 20 MS/s** for his
   signal (3 active lanes, 7 captured, ~750k edges/s). For each rate give:
   samples/s in, bytes/s out in RLE form, bytes/s out in packed form,
   which form the board actually selects and why, blocks/s required,
   polls/s required, and the headroom or deficit. **State your assumed
   poll rate and then go and find the real one** — the main-loop cadence
   is the single most important unknown in this whole brief.

3. **Find every site where the board discards a sample** and, for each:
   is the loss counted, is it reported to the host in the `dropped`
   field, and can it happen silently? A loss that is not reported is far
   more damaging than one that is.

4. **Is `dropped` accurate?** Does it count samples or blocks? Does it
   saturate? Can it wrap? Does it reset between runs? Does it survive a
   partial push?

5. **Where is the 18.3 ms?** Find a buffer, a timer, or a budget whose
   capacity divided by 5 MS/s is ≈ 91,650 samples, or whose period is
   ≈ 18.3 ms. Candidates worth pricing: a DMA half-buffer, the SDRAM
   arena, the record pool, the 8 ms push timer beating against the poll
   rate, an Ethernet/LwIP buffer or `pbuf` pool, or the main loop being
   blocked by something else (ADC, DAC, USB, display).
   **Decisive test, state whether it holds:** if the period is a fixed
   buffer overflowing, it must scale **inversely with the sample rate**
   (≈46 ms at 2 MS/s, ≈9 ms at 10 MS/s). If it stays near 18 ms at every
   rate, it is a scheduler/timer event, not a capacity event. Say which
   your reading of the code predicts.

6. **The regression question.** Compare today's path with a "dumb" path
   that just streams raw packed samples with no RLE and no board-side
   decode. At each rate, which costs the board more CPU, more memory
   bandwidth, and more latency? **Is there a rate above which RLE is a
   net loss?** (Note RLE costs 4 B/edge and is flat in the sample rate,
   while packed is 3/8 B/sample for 3 lanes and linear in it — so there
   is a crossover; find it and say whether the board picks correctly on
   both sides of it.)

7. **Priorities and preemption.** What else runs on this MCU during a
   logic capture, and can any of it stall the push loop for milliseconds?
   Check DMA stream priorities, interrupt priorities, any `HAL_Delay`,
   any polling wait, any flash/EEPROM write, any `printf`.

8. **The MDMA/DMA settings already identified as suboptimal** (known, do
   not re-derive, but do tell us if they matter here): MDMA Channel0 uses
   TLEN 32, SINGLE bursts both sides, LOW priority; DMA1 streams 1/2/4/5
   are CIRCULAR with FIFO disabled, i.e. single-beat. Sustained SDRAM is
   131 MB/s at 32 B, 152 at 64 B, 165 at 128 B, 180 peak.

## 5. How to report

A single markdown document. Lead with a one-paragraph verdict answering
"does the board lose samples at 5 MS/s, and if so where". Then the
pipeline diagram, then the per-rate budget table, then the numbered
answers, then a ranked list of defects with file:line and a confidence
level for each. Mark clearly anything you could not determine from the
source and would need bench instrumentation to settle — and say exactly
what you would instrument and where.
