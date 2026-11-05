# Hardware-assisted protocol decoding — the R603 design note

> **His order (R603):** «دیکد کردن رو ببریم سمت سخت افزار» — move decoding
> toward the hardware.

This note is the *contract*, not an implementation. It is written now so the
firmware work can start from numbers that already exist in this repository
instead of from a sketch. Nothing in it has been built or flashed.

---

## 1. Why the host-side fix came first

R603 fixed the host. That was not a detour: **the host fix is what makes the
hardware work measurable.** Before it, the PC decoded the newest 250,000
samples of a record that can hold 26.9 billion, so "the device is faster"
could never be compared against anything. Now `DeepDecodePlanner` states
exactly how much of a record a pass covered, how many windows it took and
how much duplicated work the guard cost — which is the benchmark a device
offload has to beat.

## 2. What the board already is

Facts from this repository, not from a datasheet summary:

| thing | value | where |
|---|---|---|
| MCU | STM32H743IIT6 + 32 MB SDRAM | `firmware/enf/` |
| LA pins | Port H only — `PH8, PH9, PH11..PH15` | `LogicLaws` / `enf_logic.c` |
| LA rate | 1 kS/s … 10 MS/s (20 MS/s in Max-Performance) | `LogicLaws.MinRateHz/MaxRateHz/MaxPerfRateHz` |
| LA depth on device | `LogicLaws.MaxDepth = 262144` | `ENF_LogicDepthMax` |
| timer clock | 240 MHz | `LogicLaws.TimerClockHz` |
| link | Ethernet/UDP, about 10 MB/s | `EnfProtocol` |
| wire framing | ENF protocol, CRC-16/CCITT-FALSE | `EnfProtocol.cs` |
| LA stream today | `CmdLogicStreamArm 0x21`, `CmdLogicStreamRead 0x22` | `EnfProtocol.cs:209-210` |
| highest command in use | `CmdPwmSyncStart 0x23` | `EnfProtocol.cs:211` |
| existing device-side packing | `ENF_LogicPackWord`, `ENF_LogicCompactMasked`, `ENF_LogicCompact` | `enf_logic.c:576,608,654` |
| existing device-side search | `ENF_LogicFindTrigger` | `enf_logic.c:710` |

Two of those lines matter more than the rest. `ENF_LogicCompactMasked`
already walks the sample array on the device and rewrites it, and
`ENF_LogicFindTrigger` already *searches* it. The device is therefore
already doing per-sample work on the LA buffer; a decoder is the same shape
of loop with a state machine attached.

## 3. The honest cost model — what offload can and cannot buy

At 10 MS/s with 14 lanes the raw stream is **40 MB/s**, and the link carries
about **10 MB/s**. The board already loses that race, which is why
`CmdLogicStreamRead` exists and why `LiveRecord` counts drops.

So the gain from device-side decoding is **not** CPU time on the PC. It is
**bandwidth**: a UART frame at 115200 baud sampled at 10 MS/s costs
~870 samples (3.4 KB of lane words) and decodes to **one byte**. Decoding at
the source replaces a 3,400-fold stream with its meaning.

That gives the rule the whole design follows:

> **Offload a decoder only when its output is much smaller than its input,
> and only when the host can still prove the result.**

Which is why the contract below is a *dual* one — the device sends
annotations AND keeps the samples that produced them available for a host
re-decode on demand. A decode nobody can check is not an instrument reading.

## 4. The proposed wire contract

Three new commands in the free space above `0x23`:

```
CmdDecodeCaps     0x24   ->  [count u8] { [id u8][maxInstances u8][flags u16] } *
CmdDecodeConfig   0x25   <-  [slot u8][id u8][pinMap ...][options ...]
                        ->  [status u8]
CmdDecodeRead     0x26   ->  [dropped u32 LE][firstSample u64 LE][count u16]
                            { annotation } *
```

`CmdDecodeCaps` is the negotiation that keeps old flash working: a board
that answers `ST_BAD_CMD` simply has no hardware decoders, the host logs it
once and uses `DeepDecodePlanner` exactly as it does today. **No capability
is ever assumed** — that is the same law `TagSampleTime 0x23` already
follows in `EnfProtocol.cs`.

One annotation, 16 bytes, fixed:

```
[startSample u64 LE]   absolute stream index - NOT a timestamp, so it
                       survives a rate change and needs no device clock
[durSamples  u16 LE]   0 = a point event
[slot        u8 ]      which configured decoder produced it
[kind        u8 ]      START / DATA / ACK / NAK / STOP / ERR / ...
[value       u16 LE]   the decoded word (0..65535 covers 8/9/16-bit)
[flags       u16 LE]   parity error, framing error, checksum, truncation
```

`startSample` being an **absolute u64 stream index** is the single most
important field. It is the same quantity R603 just taught the host to carry
(`LiveRecord.OldestAbsoluteSample`), so a device annotation and a host
annotation land on exactly the same axis with no clock to reconcile.

## 5. Staging — three steps, each one shippable alone

**Stage 1 — the device counts, the host decodes (no new decoder on the MCU).**
Add only `CmdDecodeCaps` and a per-burst *activity* summary: edges per lane,
first/last edge index, and a 16-bit "lanes that moved" mask, computed inside
the existing `ENF_LogicStreamPoll` loop. Cost on the device: a few
instructions per word, no state machine, no new buffer. Gain on the host:
the LA can skip entire windows that contain no edges on the mapped pins —
a plan of 175 windows over a mostly-idle bus collapses to the handful that
contain traffic. **This alone makes `DecodeScope.WholeRecord` cheap**, and
it is the lowest-risk firmware change in the whole plan.

**Stage 2 — one decoder on the device: UART.** It is the right first one:
single lane, no clock to recover, a fixed frame, and the largest
output-to-input ratio of any protocol here. Reuse `ENF_LogicFindTrigger`'s
walk shape. The acceptance test is already written in principle — the host
decodes the SAME samples with `UartDecoder` and the two annotation lists
must match exactly, which is only possible because the device reports
absolute sample indices.

**Stage 3 — clocked protocols (SPI, I2C) behind the same contract.** These
need an edge-driven state machine rather than a sample loop, and they are
where `ObservedClockBitGuide.MaxAnnotations = 8192` bites hardest on the
host, so they have the most to gain.

## 6. What must not happen

* **No decoder may become device-only.** Every device decoder must have a
  host twin that produces identical annotations from the same samples, or
  the result cannot be audited. This is the same rule that makes
  `enf_logic.c` and `LogicLaws.cs` twins today.
* **No silent capability.** If the flash is old, say so once and fall back;
  never present a host decode as a hardware decode or the reverse.
* **No invented time.** Device annotations carry sample indices, never
  seconds. Seconds are a host-side projection of the rate the host asked
  for, exactly as `DeepDecodePlan.WindowOffsetSeconds` does now.
* **No dropping samples to make room for annotations.** The annotation ring
  is separate from the sample ring; if annotations overflow, the count is
  reported and the samples survive (the `LiveRecord.DroppedSamples` law
  applied to a second buffer).

## 7. Open questions for the owner

1. Which protocol actually hurts on the bench — UART, SPI or I2C? Stage 2
   should decode whichever one he is waiting on, not whichever is easiest.
2. Is the 32 MB SDRAM available to the LA path at stream time, or is it
   committed to RECORD? That decides whether the annotation ring can be
   generous or has to live in SRAM.
3. Does he want Stage 1 (the activity summary) on its own first? It is small,
   it is safe, and it is the piece that makes whole-record decoding cheap
   even with zero hardware decoders.

---

# R604 — the stage that was built

Everything above was a plan. This section is what the repository now
contains, and what it is worth. Written after the code, so it describes the
code rather than an intention.

## 8. The enabled-lane packed wire — SHIPPED (firmware + host)

His second idea, the cheap one. The device no longer has only the
run-length encoding; it measures both encodings for every block and sends
the smaller, naming which in the block flags.

```
rle_bytes    = 17 + 4 * edges                                  FLAG_RLE    0x01
packed_bytes = 20 + ceil(samples * popcount(lane_mask) / 8)    FLAG_PACKED 0x02
break-even     edges = samples * bits / 32
```

The packed header is the RLE header plus `[lane_mask u16][bits u8]`, and its
`pairs` field is **pinned to zero**. That one decision is what makes this
safe to deploy against field firmware: a pre-R604 host reads a perfectly
well-formed EMPTY block instead of walking the packed body as garbage pairs,
and the unknown flag bit makes it refuse the block *by name*.

Compaction preserves lane order, LSB-first, and an inactive lane expands
back to 0 — never to a guess. A tie keeps RLE. A zero lane mask has no
packed form and falls back to RLE.

What it buys, at the link's real ~10 MB/s:

| rate | lanes | raw 16-bit | packed | fits |
|---|---|---|---|---|
| 20 MS/s | 16 (raw) | 40.0 MB/s | — | **no** |
| 20 MS/s | 3 | — | 7.5 MB/s | yes |
| 20 MS/s | 7 | — | 17.5 MB/s | **no** |
| 10 MS/s | 7 | — | 8.75 MB/s | yes |

So the **20 MS/s Max-Perf line is now partly true and the rest is stated**:
it is reachable with three lanes or fewer, and it is not reachable with
seven. Of the nine rate×lane combinations in the battery, eight fit; the
only failure is 7 lanes at 20 MS/s. The app prints this sentence on the
decode bar instead of leaving it in a datasheet.

## 9. Decoding on the board — SHIPPED (device engine + host twin)

His first idea. `firmware/enf/enf_logic_decode.c` is the device engine:
four slots, SPI (all four CPOL/CPHA modes, CS-aware, MOSI and MISO) and
UART (centre-sampled, framing-checked), dispatched per sample word.

The wire is two frame shapes:

* **FULL, 16 B** — `[start u64][dur u16][slot u8][kind u8][value u16][flags u16]`,
  absolute sample index, always legal.
* **COMPACT, 2 B** — `[delta u8][value u8]`, legal **only** when a base frame
  exists, the gap is ≤255, the value fits a byte, the flags are zero, and the
  slot and kind are unchanged.

The last condition is the important one: **an error is never compacted
away**. A framing fault or a CS break always costs a full frame, because the
two-byte form has nowhere to put the truth.

What it buys: a 1 Mbit/s SPI bus decoded is 250 kB/s — **30× less than the
same bus packed at 20 MS/s**, and exactly 40 such buses fit the link. This
is a *bandwidth* win, not a CPU win; the host twin does the same work on its
own copy.

### The overrun contract (a real bug, found by the battery)

The first implementation passed `NULL` to the per-protocol feeders when
there was no room for a frame, and the feeders' own `if (out != NULL)`
guards meant the frame was never even produced — so a dropped frame left no
trace at all. Two self-tests failed at 370/372 and that is how it was found.

The rule now, in both C and C#: **decode into a local frame first, then
decide whether it fits.** On no room, `dropped++` (a cumulative census) and
`overrun_pending = 1`; the next frame that *does* fit is stamped
`ENF_DEC_FLAG_OVERRUN` and the pending marker clears. A hole in the
annotation stream is therefore always visible at the place it happened.

### Refusals, by name

`clock lane == data lane` · `bits == 0 or > 16` · lane index outside the
board's 7 · `slot >= 4` · UART `samples_per_bit < 3`. SPI **follows the
observed clock**, so an off-frequency bus still decodes; only UART uses the
configured bit cell, and the refusal says so and names the fix.

## 10. The rebuilt clock — SHIPPED, and labelled

His high-performance variant: carry the DATA line only, rebuild the clock on
the host from the configured decode frequency, treat CS as implied by the
presence of data. It is the cheapest wire of the three and it is the one
that can mislead, so the provenance is carried everywhere the data goes:
the decode-source menu says `board + rebuilt clock`, and **every decoded row
is labelled `reconstructed`** in its `src` column. A rebuilt waveform sits
on the frame's own samples and is a *drawing*, not a measurement. The normal
mode that still carries the clock remains the default.

## 11. Fallback

The three opcodes (`0x24/0x25/0x26`) are above everything current firmware
knows, so an un-flashed board answers `ST_BAD_CMD`. The app falls back to
host decoding **and says so** — the source menu records what was requested,
the row labels record what actually happened.

## 12. What is still not done

* The opcodes are specified and the engine exists; **the transport glue that
  actually issues `0x25` over the serial link is not written**, so on a real
  board today the menu's board modes still decode on the host. The engine,
  the wire format, the budget and the labelling are all in place and tested
  — the command plumbing is the remaining step.
* Only SPI and UART have device engines. I2C, CAN, 1-Wire and the rest fall
  back to the host, correctly and visibly, until their engines are written.
* None of the C# in this round has been compiled — there is no .NET
  toolchain in this sandbox. The firmware half is compiled, `-Werror`, and
  clean under ASan/UBSan.
