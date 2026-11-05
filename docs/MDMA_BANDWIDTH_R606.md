# MDMA / stream bandwidth — R606

**You will make this change yourself.** Nothing in this round touches the MDMA
in code. This note is the analysis, the ceiling, and the recommended settings.

Every number below is derived from **your own `firmware/cube/projeh_ocs_fft.ioc`**
or from arithmetic on it. Where something rests on the reference manual rather
than on your project file, it is marked **[RM]** so you can check it before you
trust it.

---

## 1. What you actually have right now

Read straight out of the `.ioc`:

```
Mdma.MDMA_Channel0.Request0           = SW            (software-triggered)
Mdma.MDMA_Channel0.SW.0.BufferTransferLength = 32
Mdma.MDMA_Channel0.SW.0.SourceDataSize = MDMA_SRC_DATASIZE_WORD
Mdma.MDMA_Channel0.SW.0.DestDataSize   = MDMA_DEST_DATASIZE_WORD
Mdma.MDMA_Channel0.SW.0.SourceBurst    = MDMA_SOURCE_BURST_SINGLE     <-- (!)
Mdma.MDMA_Channel0.SW.0.DestBurst      = MDMA_DEST_BURST_SINGLE       <-- (!)
Mdma.MDMA_Channel0.SW.0.Priority       = MDMA_PRIORITY_LOW            <-- (!)
Mdma.MDMA_Channel0.SW.0.TransferTriggerMode = MDMA_BLOCK_TRANSFER
Mdma.MDMA_Channel0.SW.0.DataAlignment  = MDMA_DATAALIGN_PACKENABLE
Mdma.MDMA_Channel0.SW.0.CircularMode   = MDMA_LINEAR_LIST
```

Three things in there matter more than the number you asked about.

### 1.1 Your burst size is SINGLE

This is the finding. You asked what the interaction between data width and
burst size is — and your burst is currently set to the **minimum possible
value**: one beat.

`BufferTransferLength` and `SBURST`/`DBURST` are not two knobs that do the same
thing. TLEN says how many bytes the channel moves before it re-arbitrates.
BURST says how many beats go out in **one AXI transaction**. With
`BURST = SINGLE`, every single 32-bit word is its own AXI access with its own
address phase, no matter how large you make TLEN.

**Raising TLEN from 32 to 128 while the burst stays SINGLE will gain you very
little.** That is the main thing I want you to take away from this note.

### 1.2 `BufferTransferLength = 32` is in BYTES, not words

**[RM]** `MDMA_CxTCR.TLEN[6:0]` holds *(length − 1)* **in bytes**, and the HAL
asserts `1 ≤ BufferTransferLength ≤ 128`.

So your current setting is **32 bytes = 8 words**, not 32 words. Worth knowing
before you reason about it.

### 1.3 Priority is LOW

The MDMA is arbitrating against every other master at the lowest priority.

---

## 2. The ceiling you asked for

**128 bytes. That is the hard maximum, and it is not negotiable.**

TLEN is a 7-bit field holding *length − 1*, so the largest value it can express
is 127 → 128 bytes. **[RM]**

So of your two candidates:

| You proposed | Legal? | Notes |
|---|---|---|
| 64  | yes | 2× your current setting |
| 128 | yes | **exactly the ceiling** — you cannot go past it |

You guessed the ceiling correctly without knowing it. 128 is the top.

---

## 3. The interaction you wanted certainty about

**The rule is one line: a burst may not be longer than the buffer.** **[RM]**

```
burst_beats × data_size_bytes  ≤  BufferTransferLength
```

Which gives you this table. Read it as "the largest burst each combination
allows":

| BufferTransferLength | WORD (4 B) | DOUBLEWORD (8 B) |
|---|---|---|
| 32 B *(yours today)* | 8 beats | 4 beats |
| 64 B | 16 beats | 8 beats |
| **128 B** *(ceiling)* | **32 beats** | **16 beats** |

Note what this means: **widening the data to double-word HALVES the burst
depth you are allowed** at any given TLEN. The two settings fight each other.
Both combinations top out at the same 128 bytes in flight — because 128 bytes
is the buffer, and the buffer is the limit.

### Should you use DOUBLEWORD?

**No — not on this board.** Two reasons, both from your own `.ioc`:

1. Your SDRAM is **16 bits wide** (`FMC_D0..FMC_D15`, `NBL0`/`NBL1` only). The
   FMC splits every access down to 16-bit beats on the external bus regardless
   of what the AXI side asked for. A double-word request buys you nothing at
   the memory and costs you burst depth at the bus.
2. Double-word requires both source and destination to be **8-byte aligned**.
   A misaligned buffer silently degrades or faults.

**Keep `SourceDataSize` and `DestDataSize` at WORD.**

---

## 4. The real ceiling is not the MDMA

Before you change anything, this is the arithmetic that decides whether the
change is worth making at all.

**Your SDRAM, derived from the `.ioc`:**

```
FMCFreq_Value      = 180 MHz
SDClockPeriod      = FMC_SDRAM_CLOCK_PERIOD_2   -> SDRAM clock = 90 MHz
data bus           = 16 bit  (D0..D15)
CAS latency        = 3, RCD = 3, RP = 2, RC = 7
geometry           = 13 row bits x 9 column bits x 4 banks x 2 B = 32 MB  (checks out)
```

Peak theoretical: `90 MHz × 2 B = 180 MB/s`.

Sustained, for a burst that stays inside one open row — the row is 512 columns
× 2 B = **1024 bytes**, so a 128-byte burst never crosses a row boundary:

| Burst | SDRAM clocks | Bytes | Effective |
|---|---|---|---|
| 32 B *(yours)* | 16 data + ~6 overhead = 22 | 32 | **131 MB/s** |
| 64 B | 32 + 6 = 38 | 64 | **152 MB/s** |
| **128 B** | 64 + 6 = 70 | 128 | **165 MB/s** |

Refresh costs about **1 %** (8192 rows / 64 ms at 90 MHz), so ignore it.

**And now the number that matters:**

```
your Ethernet is RMII  ->  100 Mbit/s  ->  12.5 MB/s line rate
                                        ->  ~10 MB/s of payload (the figure
                                            this bench has always quoted)
```

**The SDRAM is already 13–16× faster than the link.**

So:

- **If this MDMA channel's job ends at the network**, the bottleneck is the
  10 MB/s Ethernet and **no MDMA setting will change your stream bandwidth at
  all.** Changing TLEN would be optimising the part that is already 16× faster
  than the part that is slow.
- **If this MDMA channel is doing internal block moves** (SDRAM ↔ SRAM staging,
  record assembly), then it is competing with the CPU for the bus, and the
  settings below genuinely matter — not because the stream goes faster, but
  because **the CPU gets its bus back sooner**.

`Request0 = SW` with `TransferTriggerMode = MDMA_BLOCK_TRANSFER` says this is a
software-triggered block move, which points at the second case. **Please
confirm which before you spend a bench session on it.** That is the one thing I
cannot determine from the `.ioc`.

---

## 5. What I recommend you set

Assuming the internal-move case:

```
BufferTransferLength = 128                     (was 32 — the ceiling)
SourceDataSize       = MDMA_SRC_DATASIZE_WORD  (unchanged — do NOT go double-word)
DestDataSize         = MDMA_DEST_DATASIZE_WORD (unchanged)
SourceBurst          = MDMA_SOURCE_BURST_16BEATS   (was SINGLE)   <-- the real change
DestBurst            = MDMA_DEST_BURST_16BEATS     (was SINGLE)   <-- the real change
Priority             = MDMA_PRIORITY_HIGH      (was LOW)
```

**Why 16 beats and not 32**, when the table says 128 B / 4 B = 32 is allowed:
16 beats × 4 B = 64 B per AXI transaction, which is the longest burst an AXI3
master issues and the point where the address-phase overhead has already
amortised to about 6 %. Going to 32 beats halves that overhead again — from 6 %
to 3 % — while doubling the time the MDMA holds the bus against the CPU. If
your profiling says the CPU is not bus-starved, by all means try 32.

**What the change is worth, in transactions per 128 bytes moved:**

| Configuration | AXI transactions | Relative |
|---|---|---|
| TLEN 32 B, SINGLE *(today)* | 8 reads + 8 writes = **64** per 128 B | 1× |
| TLEN 128 B, SINGLE | **64** per 128 B | **1× — no gain** |
| TLEN 128 B, 16 beats | 2 reads + 2 writes = **4** per 128 B | **16×** |

That middle row is the point of this whole note. **The knob you were about to
turn is not the knob that is holding you back.**

---

## 6. What to measure, so you know instead of believing

Set a GPIO high at `HAL_MDMA_Start_IT` and low in the transfer-complete
callback, and put a scope on it. You get the move's real duration in one shot,
and `bytes / duration` is your actual MB/s. Do it **before** you change
anything, so you have the baseline — otherwise the change cannot be evaluated
and you will be back here guessing again.

Watch the **worst case**, not the average. A capture does not fail because the
mean was too slow; it fails because one transfer landed badly and the ring
overran. The same logic is why `ENF_DECODE_IN_ITCM` in R606 is aimed at the
worst case rather than the mean.

---

## 7. On "only the master DMA matters"

You are right that DMA2D is irrelevant — it is a graphics accelerator and there
is no display in this design.

But the `.ioc` shows **DMA1 Streams 1/2/4/5** carrying ADC1, ADC2, ADC3 and
DAC1_CH1, all `DMA_CIRCULAR` with `FIFOMode = DMA_FIFOMODE_DISABLE`. **Those
are on the acquisition path, and their FIFOs are switched off.** A disabled FIFO
means every single ADC sample is its own bus transaction, which is the same
inefficiency as `BURST = SINGLE`, in the place where your real-time deadline
actually lives.

That is not what you asked about and I am not proposing you change it today.
But if the question behind the question is "where is my streaming bandwidth
going", the ADC DMA FIFOs are a more promising place to look than the MDMA's
buffer length.
