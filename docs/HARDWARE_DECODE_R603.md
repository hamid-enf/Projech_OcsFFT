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
