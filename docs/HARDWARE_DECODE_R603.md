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

---

# R605 — the rest of the fleet, and the floor underneath it

R604 put two decoders on the board. This section is the other sixteen
and the three things that were missing beneath all of them.

## 13. Three tiers, because the honest answer is not eighteen engines

| tier | count | what it means |
|---|---|---|
| **A — engine on the board** | 10 | SPI · UART · I2C · Parallel bus · PS/2 · Manchester · 1-Wire · I2S · JTAG · NEC-IR |
| **B — layer on a board engine** | 5 | SMBus←I2C · Modbus RTU←UART · Modbus ASCII←UART · LIN←UART · DMX512←UART |
| **C — host only, said out loud** | 3 | CAN · CAN FD · Activity |

Tier B is the interesting one. SMBus is I2C plus a PEC byte; Modbus, LIN
and DMX are UART plus framing rules. A second device engine for each
would cost SRAM and buy nothing, because the expensive part — the
per-sample bit recovery — is already running down there. The host
assembles the layer from the primitive's frames.

Tier C is three refusals, each with its reason on screen. CAN and CAN FD
need destuffing and a 15-bit CRC over a variable-length frame, which is
not something this round can put on the device honestly. Activity needs
no protocol engine at all — the packed lane wire from R604 already
carries everything it reads, so offloading it would save nothing.

`DecoderFleet` is the only place that decides this. The battery
enumerates the Logic Analyzer's real decoder registry and fails if any
decoder is missing from the catalogue or any catalogue entry names a
decoder that does not exist. **The first draft of this file guessed six
names wrong** (`DMX` for `DMX512`, `Parallel` for `Parallel bus`, …) and
every one of them would have made the feature silently do nothing.

## 14. Three defects, in R604's own new code

### D6 · P0 · the integer bit cell CORRUPTS bytes

`samples_per_bit` was a whole number of samples. At 1 MS/s and 115200
baud the true cell is **8.68** samples and the field held **8**. By the
stop bit the sampling instant has walked `9.5 × 0.68 = 6.47` samples —
**0.745 of a cell**. Bit 7 is then read three quarters of a cell early
and returns bit 6's level whenever the two differ.

The worst part is not the wrong byte. It is that the stop bit moves with
it, lands in bit 7's cell, and reads high — so **there is no framing
error to warn anybody**. The C battery proves this directly: the same
wire, decoded twice, returns the wrong byte with clean flags under the
old field and `0x80` under the new one.

The fix is a **16.16 fixed-point cell**. Across a 5×8 rate/baud grid the
Q16 sampling instant never leaves one thousandth of a cell. A zero Q16
field still means "use the whole-sample one", so every R604
configuration keeps meaning exactly what it meant.

### D7 · P2 · a clipped duration said nothing

`duration` is `uint16` and R604 saturated it silently, turning a
300,000-sample transaction into a confident `65535`. It now raises
`FLAG_LONG`, and the row says the number is clipped.

Where this is reachable is derived rather than assumed: a 1-Wire reset
would need a capture rate of **136 MS/s** before it overflowed, which is
far above this board's ceiling — but at 20 MS/s **every UART slower than
3051 baud** overflows, so 2400 baud, a real legacy rate, is clipped.

### D8 · P0 · nothing bounded what could be armed

Four slots at 20 MS/s is **80 million slot dispatches a second** against
a 480 MHz core — **six cycles each**, which is not enough to read one
lane. R604 would simply have dropped samples and said nothing.

A configuration now has a **cost**, in work units: one lane read plus
the branch after it, plus one more for an engine with no clock to lean
on. The cost follows the **wiring**, not the protocol name:

| slot | work units | at 20 MS/s (budget 4.0) |
|---|---|---|
| SPI, clock + MOSI | 3 | fits |
| SPI, + MISO + CS | 5 | **refused** |
| UART | 3 | fits alone |
| SPI thin + UART | 6 | **refused** — 13.33 MS/s would work |

The board refuses before the capture starts, and the app shows the rate
that *would* work.

## 15. The performance infrastructure: feeding runs, not samples

Every engine here is **edge-driven** — it compares incoming levels
against the ones it kept, and does nothing when nothing changed. A run
of identical samples therefore contains **at most one decision**.

The LA's compressor already produces `(word, run)` pairs before anything
else sees the stream, so feeding runs costs nothing extra to produce:

```
ENF_DecodeFeedRun(ctx, word, run, out, cap)
HardwareDecodeTwin.FeedRun(word, run, sink, capacity)
```

A bus that is idle 90% of the time stops costing anything while it is
idle. The fully wired SPI slot that D8 refuses at 20 MS/s needs the runs
to average only **two samples** to fit.

**The contract is the only thing that makes this safe**, and it is the
law the batteries hammer hardest:

> `FeedRun(word, n)` produces exactly the frames that `n` calls to
> `Feed(word)` produce — same values, same **absolute** indices, same
> flags.

Checked over **360 random streams in C** and **840 in Python**, across
every engine, with random run lengths so the pair boundaries land in
every relationship to the protocols' own edges — plus the boundary
nobody tests, a run of zero and a run of one.

## 16. What is still not done

* **The transport glue is still not written.** `0x24/0x25/0x26` are
  specified and the engines exist, but nothing issues them over the
  serial link yet, so on real hardware today the board modes still
  decode on the host. This is now the single remaining step and it is
  the same sentence R604 §12 carried.
* CAN and CAN FD remain host decoders, by the reason printed above.
* No C# in this round has been compiled here — there is still no .NET
  toolchain in this sandbox. The firmware half is compiled under
  `-Werror` and clean under ASan/UBSan.

---

# §17 — R606: the transport glue, and the defect it exposed

§16 of this note ended with one honest sentence: the opcodes exist, the
engines exist, and *nothing issues them over the serial link*. R606 is
that step. Writing it found a protocol defect that three rounds of
green batteries had not.

## §17.1 The defect

`ENF_DecodeEncodeFrame` writes **16 bytes or 2**, and decides which from
the context. Nothing in the emitted bytes records the decision.

That makes the encoder a function, not a bijection. **A reader cannot
parse the stream.** The first two bytes of a FULL frame are the low half
of an absolute sample index; they can hold any value a COMPACT frame's
`[delta][value]` pair can hold. There is no tag, no length prefix, and
no reserved bit pattern to key off.

It survived R604 and R605 because **the batteries only ever compared one
encoder against the other**. The C wrote bytes, the C# wrote bytes, the
mirror wrote bytes, and all three agreed — perfectly, 435 times. Nobody
read any of them back, because until R606 nothing needed to.

The lesson is narrow and worth keeping: *an encoder proved only against
another encoder has not been proved to be decodable.* Round-trip at
least one case, or the agreement is between two copies of the same
assumption.

## §17.2 The fix, and what it costs

The frame encoder is **not changed**. 464 firmware checks and the host
twin rest on its exact bytes, and the shape of a frame is not the thing
that was wrong. The framing goes in the **reply**, where framing belongs:

```
off 0  dropped       u32 LE   frames decoded and thrown away (cumulative)
off 4  count         u16 LE   frames in this reply
off 6  payloadBytes  u16 LE   bytes after the bitmap
off 8  bitmap        ceil(count/8) B — bit i set = frame i is FULL
off 8+bm             the frames, byte for byte as the encoder wrote them
```

**One bit per frame.** On a 63-frame all-FULL reply the envelope costs
1.59 % of the payload; the COMPACT form still saves 87 % over FULL.

Two deliberate redundancies:

* **Bit set means FULL, not COMPACT.** Frame 0 can never be compact —
  there is no base to delta against — so bit 0 is always 1 in a
  well-formed reply. A zeroed or missing bitmap therefore reads as an
  impossible claim and is *refused*. The other polarity would make a
  zeroed buffer look like a valid all-compact reply.
* **`payloadBytes` is carried although it is derivable** from the
  bitmap (`16·full + 2·compact`). Carrying it makes it a checksum *on
  the framing*: if the two disagree the reply is refused by name,
  instead of being parsed into frames that are confident and wrong.

A protocol analyzer may return nothing. It may not return a plausible
wrong answer.

## §17.3 The capacity, derived

With `EnfProtocol.MaxPayload = 1024`:

| Reply shape | Frames | Bytes |
|---|---|---|
| every frame FULL | **63** | 1024 |
| 64 all-FULL | — | 1040 — does not fit |
| only frame 0 FULL | **471** | 1023 |
| 472 mostly-COMPACT | — | 1025 — does not fit |

`HwFrameCodec.MaxFramesAllFull` / `MaxFramesMostlyCompact` compute these;
neither number is typed into the source. The firmware's
`ENF_DecodeBuildReply` reaches the same two ceilings, which is how the
independent Python model and the real C cross-check each other.

The builder is **two-pass** on purpose. Its first version reserved the
bitmap for the number of frames *requested* rather than the number that
finally *fit*, and packed 61 all-FULL frames where 63 fit — it was
paying for a 25-byte bitmap it needed 8 bytes of. Pass one measures with
the real encoder and rewinds the context; pass two writes at the offset
pass one established. Neither pass re-implements the FULL/COMPACT rule.

## §17.4 The fallback law

A board flashed before R606 answers `ST_BAD_CMD` to `0x24`. That is a
**normal answer**, not an error: `QueryDecodeCaps` returns a caps object
whose `Describe()` begins with the words `host decode —` and names the
reason. It never throws, and it never reports a board mode that silently
ran on the PC.

`EnfDevice.Decode.cs` is the whole surface:

| Method | Opcode | On old flash |
|---|---|---|
| `QueryDecodeCaps()` | `0x24` | caps with `Fallback` set, `BoardDecodes == false` |
| `ConfigureDecode(slots, lanes)` | `0x25` | returns the reason as a string |
| `ReadDecodeFrames(max)` | `0x26` | batch with `Refusal` set, no frames |
| `DrainDecodeFrames(max)` | `0x26`× | loops until dry, bounded at 512 iterations |

`ConfigureDecode` re-runs `HwDecodeConfig.Refusal` before the command
goes out, so the UI can never offer a setting the board will reject —
and if the board's own D8 budget check refuses anyway (`ST_ORDER`), the
board wins and the message says so.

---

# §18 — Is SPI the most expensive peripheral to decode?

**No. It is third, and only when you wire all four of its lines.**

The authority is `ENF_DecodeWorkUnits`, one line: `wu = lanes + 1 + timed`.
The core affords `480 MHz / 6 cycles = 80 000 000 work units a second`.

| Protocol | wu | max sample rate |
|---|---|---|
| **Parallel, 8 data lanes** | **10** | **8 000 000 S/s** |
| Parallel, 4 data lanes | 6 | 13 333 333 |
| SPI — clk+MOSI+MISO+CS | 5 | 16 000 000 |
| JTAG — TCK+TMS+TDI+TDO | 5 | 16 000 000 |
| SPI — clk+MOSI+MISO | 4 | 20 000 000 |
| I2S | 4 | 20 000 000 |
| **SPI — clk+MOSI** | **3** | **26 666 666** |
| UART, I2C, PS/2, Manchester, 1-Wire, NEC-IR | 3 | 26 666 666 |

Two things fall out of that table.

**An 8-bit parallel bus costs twice what full SPI costs.** It is the
expensive one, by a wide margin, and it is the only decoder in the fleet
that cannot reach 10 MS/s at all.

**SPI is not one cost.** Fully wired it is 5 wu; clock-and-MOSI only, it
is 3 — exactly as cheap as I2C or UART. The budget refusal names the
**wiring**, not the protocol. If SPI feels expensive, it is because SPI
is the protocol people habitually probe with all four wires attached.

## §18.1 Your 10–12 MS/s — the number is right, the reason is not

You said you assume roughly 10–12 MS/s of usable debug bandwidth. **That
figure is real and it is 11.43 MS/s**, but it has nothing to do with
decode cost:

```
link payload ceiling        10 000 000 B/s
packed, 7 lanes (Port H)     7 bits = 0.875 B per sample
                            ------------------------------
10 000 000 / 0.875        =  11 428 571 S/s
```

It is a **link** number, not a CPU number. The decode budget allows
26.7 MS/s for a thin SPI and 16 MS/s for a fat one; neither is anywhere
near 11.4. What stops you at 11.4 MS/s is that **7 packed lanes at
20 MS/s need 17.5 MB/s and the Ethernet carries 10.**

| What crosses the wire at 20 MS/s | Bytes/s | vs the 10 MB/s link |
|---|---|---|
| raw 16-bit words | 40 000 000 | 4.0× over |
| packed, 7 lanes | 17 500 000 | 1.75× over |
| packed, 2 lanes (thin SPI) | 5 000 000 | fits |
| **decoded 1 MHz SPI, COMPACT frames** | **250 000** | **2.5 % of the link** |

That last row is the entire argument for R604–R606. Decoding a 1 MHz SPI
bus on the board costs **20× less wire** than shipping even the
two-lane packed stream — because decoded frames cost bytes per
*transaction*, and packed samples cost bytes per *sample*, and the
sample rate is 20× the byte rate of the bus you are watching.

**So: your bandwidth problem is not SPI and it is not the decoder. It is
that you are shipping samples when you could be shipping bytes.** The
glue in §17 is what finally lets you stop.

---

# §19 — Performance: the three switches

All three are in `enf.h`, all three default to safe, and **all five
combinations of them produce an identical 464/464**. That last fact is
the only reason it is responsible to offer them.

| Switch | Default | What it trades |
|---|---|---|
| `ENF_DECODE_HINTS` | **1** | nothing — free, and cannot misplace code |
| `ENF_DECODE_O3` | 0 | flash size, scoped to this one translation unit |
| `ENF_DECODE_IN_ITCM` | 0 | **requires a linker change, or the board HardFaults** |

`ENF_DECODE_HINTS` is on by default because `__builtin_expect` cannot
move code or change a value; it only tells the compiler which way the
fall-through should lie. Every engine is overwhelmingly "no edge this
sample, return", and a capture that alternates between buses retrains
the M7's predictor constantly.

`ENF_DECODE_O3` is scoped with `#pragma GCC push_options` / `pop_options`
so no other translation unit inherits an optimisation level it was not
validated at.

`ENF_DECODE_IN_ITCM` places `slot_step`, `ENF_DecodeFeed` and
`ENF_DecodeFeedRun` in a `.itcm` section. **Read `firmware/enf/enf_itcm.ld`
before enabling it.** Unlike `.sdram`, ITCM is not a NOLOAD scratch
region: the code must be copied from flash before anything calls it, and
a section declared without the copy jumps into uninitialised RAM on the
first decoded edge. The fragment carries the section, the symbols and
the copy loop; the default stays 0 so that nothing here can brick a
board by being merged.

**What to expect.** The decode path is a switch over small engines; its
cost is instruction fetch, not arithmetic. ITCM should show up as a
**lower worst case**, not a higher average — the average was already
fine because the I-cache was warm. A capture does not fail because the
mean was too slow; it fails because one sample landed badly while the
cache was cold and the ring overran.

**The honest ceiling on all of this**: the biggest decode win in the tree
is still `FeedRun`, which divides an edge-driven engine's per-sample cost
by the mean run length. A bus that is idle 90 % of the time stops costing
anything while it is idle. No compiler flag competes with that.

---

# §20 — R607: what his self-test run found

He ran the battery. **6863 passed, 2 failed.** Both were R604 checks, and
both were real — R604's and R605's C# batteries had never been executed
on a machine with a .NET toolchain, so they had been shipping unrun since
`ec39885`.

## §20.1 The MISO wire had never been published

```
[FAIL] R604: a full-duplex SPI slot returns BOTH directions,
       each labelled with the line it came off — 1
```

One frame where two were expected. The test was right and **both engines
were wrong, in the same way, for three rounds**:

* `spi_feed` in `enf_logic_decode.c` shifted eight bits into
  `s->shift_miso` and then only ever wrote `scratch[0]` — the MOSI
  frame. The dispatcher had always handed it a two-frame scratch.
* `FeedSpi` in `HardwareDecode.cs` had the signature
  `bool FeedSpi(..., out HwDecodeFrame frame)` — **singular**. The twin
  could not express two frames from one sample even in principle.

**Why nothing caught it.** Every SPI fixture in the firmware battery sets
`miso_lane = LANE_NONE`. The only fixture anywhere that wired a real
MISO lane is the C# check that failed. A direction nobody reads back
looks exactly like a direction nobody uses — the same shape of blindness
as §17.1, where an encoder was only ever checked against another
encoder.

**The fix, in both languages identically:** a word boundary on a slot
with a MISO lane publishes **two** frames, MOSI then MISO, sharing the
same start, duration and slot. A slot without a MISO lane publishes one,
exactly as before, so every pre-existing fixture keeps its meaning. The
firmware battery gained a full-duplex fixture and went 464 → **470**.

**A consequence worth stating:** a full-duplex bus now emits twice the
frames, so its wire cost doubles. The §18 figure for a 1 MHz SPI bus —
250 kB/s as COMPACT frames, 2.5 % of the link — becomes **500 kB/s, 5 %
of the link, for both directions**. Still 10× cheaper than the two-lane
packed stream, and now it is actually carrying both halves of the
conversation.

## §20.2 An anti-vacuity check earning its keep

```
[FAIL] R604: anti-vacuity - a regular frame really does compact
```

`CanCompact` was asked for a frame that *should* compact and said no.
The frame was built with `Kind` left at its default (`Data`) while the
base kind passed in was `Mosi` — so it was refused on the kind
mismatch.

The interesting part is the three checks immediately above it. They pass
`HwFrameKind.Mosi` as the base and also leave `Kind` at its default, and
they each assert a refusal:

* a gap past 255 samples
* a value wider than a byte
* a framing flag

**All three were returning `false` for the kind mismatch, not for the
reason in their name.** Three false passes, sitting next to each other,
invisible — because a check that asserts "this is refused" cannot tell
you *which* refusal fired.

The anti-vacuity check is the only reason they surfaced. That is
precisely the job it exists to do, and it could only do it once someone
ran the battery. All four fixtures now carry `Kind = HwFrameKind.Mosi`,
and a fifth check was added that asserts the kind mismatch **on
purpose**, so the thing that was masking the others is now itself a law.

---

# §21 — DTCM and ITCM: what may live there

He asked whether the fast memories are being used, and noted that DTCM
should be faster. Both are true, and there is one rule that decides
everything.

| Memory | Size | Address | Who can reach it |
|---|---|---|---|
| ITCM | 64 KB | `0x00000000` | the core's instruction fetch |
| DTCM | 128 KB | `0x20000000` | **the core only** — and the MDMA |
| AXI SRAM (RAM_D1) | 512 KB | `0x24000000` | everything |

**DMA1 and DMA2 cannot access DTCM.** They are on the AHB matrix in
domain D2; the TCMs hang off the Cortex-M7 itself. A DMA pointed at a
DTCM address does not fault — it transfers nothing useful, and you get
zeroes or stale bytes. That failure looks exactly like a dead sensor.

So, for this design specifically:

| Must NOT go in DTCM | Why |
|---|---|
| the ADC circular buffers | DMA1 Streams 1/4/5 fill them |
| the LA logic record pool | DMA2 fills it from TIM4 |
| the DAC pattern tables | DMA1 Stream 2 drains them |

| Should go in DTCM | Why |
|---|---|
| **`ENF_DecodeCtx` — 512 B** | CPU-only, read and written every sample |
| FFT scratch and twiddles | CPU-only, random access |
| the main stack | usually there already in the Cube template |

`ENF_SECTION_DTCM` and `firmware/enf/enf_dtcm.ld` supply the placement.
The fragment is NOLOAD and therefore safe in a way `enf_itcm.ld` is not:
it holds scratch data, so there is no startup copy to forget.

**The connection to the MDMA note:** the master DMA *can* reach the TCMs,
through the Cortex-M7's AHBS slave port. It is the only controller on
the part that can fill a DTCM buffer. If a DMA-fed buffer ever has to
live in the fastest memory, the MDMA is the one that puts it there.

---

# §22 — R611: why the decode got worse as the rate went up

His report, and it is the most useful shape a bug report can have —
a defect that **scales with a knob**:

| sample rate | nonsense |
|---|---|
| 2 MS/s | 10–15 % |
| 5 MS/s | 50–60 % |
| 10 MS/s | nearly all of it |

A decoder that is simply *wrong* is wrong at every rate. A decoder
whose output degrades smoothly with rate is not the thing that is
broken — something upstream is failing **more often** as the rate
climbs, and the decoder is faithfully reporting the damage.

## §22.1 What it was not

Worth recording, because each was plausible and each cost a look:

* **Not sampling density.** Raising the rate gives *more* samples per
  bit cell. If density were the problem, 10 MS/s would be the best
  case, not the worst.
* **Not the timebase.** `_liveRate` already tracks the board's reported
  actual rate through `_liveActualRateLatch`, applied in the drain.
* **Not the u16 offsets in the RLE block.** The pair offset really is
  a u16 against a u32 `samples`, and the firmware framer really does
  write it without validation — but `LogicBlock.ValidateRle` rejects a
  truncated offset, because truncation breaks the strictly-increasing
  rule. That path throws; it does not fabricate.
* **Not the window budget.** `DefaultMaxWindows` is 4096.

## §22.2 What it was

`LiveIngestBuffer.Write` refuses samples when the hard budget is full.
It **counted** them — `_dropped`, `_budgetRefusals`, and a visible
"INGEST BUDGET FULL" line in the UI — and then discarded them.

What it never did was set `_nextIsSeam`.

So the very next accepted samples were appended as a **continuation**.
The record spliced two non-adjacent instants with nothing between them.
Downstream there is no way to tell that from real data: the planner
saw one contiguous run, no window boundary landed on the hole, and a
decoder read a bit cell that was half from before the gap and half from
after. Bit order shifts, a clock edge lands inside a data cell, and the
word that comes out is nonsense — faithfully derived from samples that
were never adjacent.

The rate scaling falls straight out: the budget only refuses when the
consumer cannot keep up. Rare at 2 MS/s. Common at 5. Nearly
continuous at 10. **The ratio of bad frames to good is the ratio of
spliced regions to clean ones**, which is exactly the curve he
measured.

## §22.3 The law, stated once

> **Every path that discards a sample must mark the next accepted
> sample as a seam. Counting a loss is not the same as declaring one.**

This is the third appearance of that same defect in three rounds:

| round | where | what was counted but not declared |
|---|---|---|
| R606 | the frame encoder | 16 bytes or 2, with nothing saying which |
| R610 | the board's push stream | a link overrun, which threw instead |
| R611 | the host's own ingest buffer | a budget refusal, silently spliced |

Each time the machinery to do it honestly already existed and the
losing path simply did not reach it.

## §22.4 The control

`mirror_r588_live_ingest.py` now carries the two scenarios the C#
witnesses assert, **and a control that removes the fix and reproduces
the defect**:

```
64 KB/1024/2: refused            = 1024
64 KB/1024/2: blocks after drain = 1
64 KB/1024/2: that block IsSeam  = True
control (fix removed): IsSeam    = False
```

A regression test that cannot fail against the old code is not evidence
of anything. This one can, on demand.

The first draft of the C# witnesses would have **failed**, and the
mirror is what caught it: they asserted on the *first* drained block,
but after a refusal the fill block still holds samples from before the
hole — and that block is correctly **not** a seam. Drain to empty
first; the single block that follows is the one carrying post-gap data.
That is precisely the discipline the header of `LiveIngestBufferTests`
demands, and it earned its keep again.

---

# §23 — R612: the mark he could not read

> «یک پالس ضربه … یک کمی هم دامنه منفی … از ناحیه چپ و راست سیگنال
> قطع میشه»

He described it precisely, zoomed into it, and could not tell whether
it was noise, a wiring fault or a bug. It is none of those. It is the
chart's **seam mark**, and it is drawn on purpose.

## §23.1 The glyph, and why it is shaped that way

`DigitalLaneChart`, at every discontinuity:

```
x − 0.80   the trace ends and BREAKS (NaN)     "data stops here"
x − 0.45   a vertical tick from −0.14 to +1.14 of the lane amplitude
x          the trace resumes at the post-gap level
```

The overshoot is the whole point. **A digital lane can only ever be 0
or 1**, so anything drawn outside that range is, by construction, not
data. It cannot be mistaken for a level because no level can live
there. He read it as "about 5 % past the line"; it is 14 %.

The two NaN breaks are what he saw as the trace being "cut from the
left and right".

## §23.2 It is the honest consequence of R610 and R611

Before those rounds these holes existed and were **invisible**. The
record spliced straight across them, the planner saw one contiguous
run, and the decoder read a bit cell half from before the gap and half
from after — producing wrong words with no warning at all.

A visible mark is strictly better than a silent lie. But it is only
better **if the user can read it**, and nothing in the UI said what it
meant. That was a real failure, and this round fixes it: whenever
integrity is below 100 % the live line now names the mark in words.

## §23.3 The number that actually answers his question

New in the live status line:

```
INTEGRITY 41.3% — 2,840,112 samples never arrived. Each gap is drawn on
every lane as a vertical tick through the rails with the trace broken
either side: that mark is NOT noise and NOT a glitch on your wire …
Decoders stop at every one, which is why a low integrity reads as
nonsense: there is no continuous stream left to decode.
```

Ring eviction is deliberately **not** counted. The ring rotating means
the rolling window moved; nothing is missing. Only the two real losses
count — the board's link overruns, and this PC's ingest refusals — and
the line distinguishes them, because the fix is different for each.

**"5 MS/s decodes to nonsense" and "integrity is 40 %" are the same
sentence.** A decoder cannot read samples that do not exist.

## §23.4 Where the loss is NOT coming from

Worth stating, because the obvious suspect is innocent. His 3-lane SPI
with a 250 kHz SCLK costs, on the wire:

| rate | RLE | packed | on a ~10 MB/s link |
|---|---|---|---|
| 1 MS/s | 3.0 MB/s | 0.38 MB/s | 4 % |
| 2 MS/s | 3.0 MB/s | 0.75 MB/s | 8 % |
| 5 MS/s | 3.0 MB/s | 1.88 MB/s | 19 % |
| 10 MS/s | 3.0 MB/s | 3.75 MB/s | 30 % |

The RLE form is **flat** in the sample rate — edges belong to the
signal, not to the clock you watch it with. So bandwidth is not the
wall: even 10 MS/s is a third of the link.

## §23.5 The mechanism that does scale

`ENF_LOGIC_STREAM_MAX_PAIRS` is **340**, and `enf_logic.c` takes at
most **4 blocks per poll** (`budget = flush ? 16 : 4`). The board's
edge ceiling is therefore `4 × 340 × polls_per_second`:

| polls/s | edges/s the board can ship |
|---|---|
| 125 | 170,000 |
| 250 | 340,000 |
| 500 | 680,000 |
| 1000 | 1,360,000 |

A 250 kHz SCLK on three lanes needs about 750,000 edges/s — **551
polls/s** at four blocks each.

And here is the part that scales with sample rate even though the
signal does not: **at 1 MS/s, two edges closer than 1 µs merge into
one. At 10 MS/s they are resolved separately — and so is every 100 ns
ring and reflection on the wire.** The edge count the board must ship
climbs toward the signal's true edge count while the pair budget per
poll stays fixed.

That matches his curve, and it is cheap to confirm: the per-lane edge
counts in the live status line should rise **faster than linearly** in
the rate if ringing is being resolved. If they do, the host-side
minimum-pulse filter is the wrong tool (it runs after acquisition) and
the fix belongs on the board — a wider pair budget, a higher poll rate,
or a hardware glitch filter.

**Not yet confirmed. The instrumentation to confirm it now exists.**

---

# §24 — R613: the audit, and the answer to "why did it get worse"

Three read-only audits (`docs/audit/`) ran over the chain: A the board,
B the host ingest, C decode and display. **All three independently
pointed at the board**, and A stated the regression in one sentence:

> the optimisation optimised the one resource that had 3× headroom —
> the wire — and paid for it in the two that had none: single-thread
> CPU and poll cadence.

## §24.1 The mechanism

The push path is a **single-threaded pump** with no RTOS and no timer.
`ENF_Poll` is called from the Cube `while(1)` loop, so the poll rate is
*emergent*: it falls as load rises. That is a saturation spiral, not a
graceful degradation, and it is why the failure is a cliff.

Two budgets set the floor:

- **4 blocks × 340 pairs per poll** ⇒ at ~750k edges/s the board needs
  **≥551 polls/s, at every sample rate**, forever.
- **The pump's work scales with the sample rate** even though the wire
  does not, because RLE must scan *every* sample to know it is quiet.
  It touches each sample three times through SDRAM where the old dumb
  path touched it once.

Raw-ring slack is **13.05 ms at 5 MS/s** (65,504 − 256 samples). Any
poll stall past that discards **the whole span**, not the excess.

| | old "dumb" path | today |
|---|---|---|
| per-sample work | touch once, pack, send | touch 3× through SDRAM |
| failure mode | link saturation | pump saturation |
| fails at | **11.4 MS/s** | **~3–5 MS/s** |

That is the regression, exactly as he described it.

## §24.2 The packed encoder is dead code

`ENF_LogicChooseEncoding` and `ENF_LogicPackedBlock` exist at
`enf_logic.c:831` and `:857`, are unit-tested, and have **no production
caller**. The push loop hard-wires RLE at `:529`.

At 5 MS/s on 3 lanes:

| | bytes/s | datagrams/s | signal per datagram |
|---|---|---|---|
| RLE (shipped) | 3.09 MB/s | **2,206** | 0.45 ms |
| packed (dead) | 1.93 MB/s | **1,311** | **~14 ms** |

The datagram figure is the one that matters, because the 551 polls/s
floor is a *datagram* floor. **Waking the chooser is the single
highest-value change available**, and it is a firmware round.

## §24.3 The 18.3 ms — two mechanisms, one line to settle it

No buffer on either side is 91,650 samples. But a **byte** capacity
lands exactly: the Windows default 64 KiB `SO_RCVBUF` holds ~47 of our
1,412-byte datagrams = **21.4 ms at 3 MB/s, and 18.33 ms at 3.58 MB/s**.
The 18.33/18.52 pair, 1 % apart, is what a fixed byte buffer over a
1 %-jittering payload rate looks like. And **8 ms cannot be buffer
overflow at all** (it would need 8.2 MB/s, above the link) — that is the
board's own 8 ms push cadence, a second independent seam source.

Two mechanisms explain all three of his numbers.

The code *requests* 16 MiB at `EnfDevice.cs:216` — and a setter that
silently does nothing is the worst kind. **R613 reads it back and prints
it** whenever it is under 1 MiB. That one line confirms or kills the
whole hypothesis at the bench.

## §24.4 The fourth silent splice — fixed

`EnfDevice.Logic.cs:483` collapsed two opposite conditions into one
test. A 16-bit forward delta above `0x8000` is **either** a late
datagram **or** a hole bigger than 32,768 events; the old code assumed
"late" for the whole range. The consequence was not a miscount — it was
**deafness**:

```
lose 40,000 events → next delta is 40,000 → swallowed, and
_logicPushLastSequence is NOT advanced → every later event compares
against the same stale watermark → also swallowed → the host hears
nothing until the sequence wraps, then accepts the stream as a
CONTINUATION, splicing a 65,536-event hole with no seam and no counter.
```

Verbatim the failure R606, R610 and R611 each fixed in their own layer.
**Fourth appearance of the law**, and the first where the loss was
*swallowed* rather than merely uncounted.

The fix costs nothing: the block carries its own 32-bit absolute sample
index. Late repeats ground already covered; a hole presents ground not
yet reached. Serial arithmetic separates them with certainty, and an
*unwitnessed* claim of lateness is now refused rather than assumed.

## §24.5 The integrity number I shipped in R612 was wrong

Three ways, all found by audit B, all fixed:

1. `_livePushGapSamples` covers only the **push** leg — every loss the
   R185 poll leg reported was absent from the one number meant to
   account for loss. Now sums `_liveStreamOverruns`, which both legs feed.
2. A payload the host **refuses** because the board reported a gap
   inside it had its own samples discarded and counted by nobody. The
   board cannot know about them — it sent them intact. Now counted.
3. "stream drops" and the integrity figure were two names for one
   number printed side by side as if they were separate losses.

## §24.6 The zoom limit, answered

`LiveChartMaxTailSamples = 1 << 20` (`LogicAnalyzerWindow.xaml.cs:343`),
applied in `OnLiveTick`. Maximum visible span in live-follow is
1,048,576 ÷ rate:

| rate | max span |
|---|---|
| 1 MS/s | 1.049 s |
| 2 MS/s | 0.524 s |
| 5 MS/s | **0.210 s** |
| 10 MS/s | **0.105 s** |

It halves every time the rate doubles — exactly what he reported. Fit
can show 5 M samples but only by pausing follow.

## §24.7 What is queued, in value order

1. **Wake the packed encoder on the push path** (§24.2) — firmware.
2. `DefaultMaxWindows = 4096` truncates seam-dense records to an
   oldest-first prefix (40.96 % coverage at a 0.1 ms seam period).
3. SPI without CS skips the entire post-seam segment
   (`SpiDecoder.cs:485`, `:496`).
4. The duty gate leaves the table stale for 4× pass cost with no
   "pending" indication.
5. 64–100 MB of LOH per decode pass, the 32 MB tail copy taken **under
   `_liveGate`** — the lock the drain needs.
6. Raise the live chart tail cap, or tell the user why it is there.

---

# §25 — R614: the poll is bounded by time, not by a block count

§24 named the saturation spiral and ranked it first. This is the fix.

## §25.1 What was wrong

```c
uint8_t budget = flush ? 16u : 4u;
```

Four datagrams per `ENF_Poll`. That is not a workload limit — it is a
**granularity** limit. The board still has to ship every datagram the
signal generates, so a small per-poll count does not reduce the work;
it only raises the poll rate needed to get through it.

At ~750k edges/s and 340 pairs per datagram the stream needs ~2,206
datagrams/s, so a budget of 4 **silently required 551 polls/s,
sustained, at every sample rate.**

Nothing guaranteed that rate. There is no RTOS and no timer: `ENF_Poll`
is called from the Cube `while(1)` loop, so the poll rate is *emergent*,
and the pump's work per poll grows with the backlog. A service rate
that falls as load rises is a spiral, and it is why the failure was a
cliff rather than a slope.

## §25.2 A count cannot express the real constraint

The actual requirement is *"do not hold the loop so long that lwIP
starves"*. That is a statement about **time**, and a block count is a
poor proxy for it — one that was chosen when the rates were lower and
then silently became the ceiling.

```c
uint8_t budget = flush ? 16u : ENF_LOGIC_POLL_MAX_BLOCKS;  /* 64 */
...
if (!slice_open) { slice_start_us = now_us; slice_open = 1u; }
else if (!flush && now_us >= slice_start_us
         && (now_us - slice_start_us) >= ENF_LOGIC_POLL_SLICE_US) break;
```

`ENF_LOGIC_POLL_SLICE_US` is 2000 — about 1/8 of a 60 Hz frame, and
comfortably inside the 13.05 ms raw-ring slack at 5 MS/s, so a full
slice can never by itself cost a span.

Three properties, each with a witness in `test_host.c`:

- the loop **drains past the old 4-block ceiling** when backlogged;
- an **expired slice yields the core** after making progress;
- the **first step always runs**, however late the clock is — a slow
  loop must lag, never stall.

Required poll rate at 5 MS/s: **551/s → 35/s.** A 16× relief on the
pivotal constraint, and it costs one constant and six lines.

## §25.3 Correcting a number I gave the owner

Audit A wrote that a packed datagram "carries ~14 ms of 5 MS/s signal",
and I repeated it. **It is wrong,** and the real figures are more
modest. With a 1,418 B block and a 20 B packed header the body holds
11,184 bits:

| | samples/datagram | datagrams/s @5 MS/s | vs RLE |
|---|---|---|---|
| RLE (shipped) | — (340 pairs) | **2,206** | — |
| packed, 3 lanes | 3,728 (0.75 ms) | **1,341** | 1.65× better |
| packed, 7 lanes | 1,597 (0.32 ms) | **3,131** | 1.42× **worse** |

So packed is worth waking, but it is a **1.65× win on his 3-lane mask
and a loss on the full 7-lane mask** — not the transformation I implied.
The crossover is 8.0 MS/s for 3 lanes and 3.43 MS/s for 7. That is
exactly why `ENF_LogicChooseEncoding` exists, and exactly why it must
be *called* rather than hard-wired either way.

R614 does not wake it. The budget was the larger and far safer lever,
and it helps both encodings; the chooser is a wire-format change and
deserves its own round with the host in the loop.

## §25.4 Still queued, in value order

1. Wake `ENF_LogicChooseEncoding` on the push path (§24.2, §25.3).
2. `DefaultMaxWindows = 4096` truncates seam-dense records to a prefix.
3. SPI without CS skips the whole post-seam segment (`SpiDecoder.cs:485`).
4. The duty gate leaves the table stale with no "pending" indication.
5. 64–100 MB of LOH per decode pass, the 32 MB tail copy under `_liveGate`.
6. The live chart tail cap (§24.6).

---

# §26 — R615: the build I broke, and the guard that would have caught it

R613 shipped a helper declared as

```csharp
private bool LooksGenuinelyLate(EnfLogicPushEvent ev)
```

**`EnfLogicPushEvent` has never existed.** The real type is
`EnfLogicStreamEvent` (`EnfProtocol.cs:2347`). I inferred the name from
the surrounding vocabulary instead of reading the declaration, and the
owner found it the only way left open to him — `dotnet build`, two
projects down.

## §26.1 Why nothing caught it

**There is no C# compiler in the agent sandbox.** Every C# check we run
is a Python lint over text: `static_checks.py`, `cs_void_in_value.py`,
`cs_definite_assignment.py`, the mirrors. Not one of them resolves a
type. So a name that is merely *plausible* passes all 543 checks and
fails at the only place that actually compiles — his machine.

That is not a lint gap, it is a **category** gap, and it had already
bitten once in a different costume: R611's patcher asserted on the
escape `\u00b7` where the file holds a literal `·`.

## §26.2 The guard

`tools/cs_type_exists.py`. It does not try to be a compiler. It answers
one narrow question that is cheap and still covers the whole class:

> every `Enf`-prefixed identifier used in a **parameter position** must
> be declared somewhere in the solution.

Scoped deliberately — only `Enf*` names, because those are ours and
cannot come from the BCL or a package; only parameter lists, because
that is where a bad name hides from every other lint and where it broke
the build. **A check that is narrow and true beats one that is broad
and noisy.**

Verified against the real defect: restoring `EnfLogicPushEvent` makes
it report

```
EnfDevice.Logic.cs:917: 'EnfLogicPushEvent' is used as a parameter type
                        but is declared nowhere
```

and exit non-zero. (It needed one correction of its own first: the
closing paren is outside the captured parameter group, so the last
parameter had no terminator and the pattern silently matched nothing —
a check that cannot fail is worth less than no check, because it buys
false confidence.)

**Not yet in CI.** The agent's GitHub App cannot write
`.github/workflows/`, so adding the step is a one-line change the owner
has to make himself:

```yaml
      - name: Project types resolve
        run: python tools/cs_type_exists.py
```

Put it beside the other static checks. Until then the guard is local
and runs with the rest of the battery.

## §26.3 The second one, in the same round

`dotnet build` came back again, with **CS1061**:

> `'EnfDevice' does not contain a definition for 'ReceiveBufferBytes'`

R613 added that property to `UdpDatagramSource` — the right class for a
socket — and then read it off `EnfDevice`, which did not forward it.
Fixed by following the idiom already two lines away
(`DatagramDiagnosticHandlerFaults`, `EnfDevice.cs:838`).

**And there is a guard that should have caught it.** `cs_member_model`
checks exactly this shape — but it only infers a type from
`var x = new T(...)`. I wrote

```csharp
var devNow = BoardSession.UsableDevice;
```

and `var` made the access invisible to the one check built for it. The
line now carries its explicit type. **At a cross-project boundary the
explicit type is not decoration — it is what arms the guard.**

So `cs_type_exists.py` grew a second question: every member read off a
local explicitly typed `EnfDevice` must exist on `EnfDevice`. One type
only, deliberately — it is the main cross-project surface, it is split
across four partials (exactly how a member lands in the wrong class),
and it has no base class, so its surface is knowable.

A first draft checked *every* `Enf*` type and produced **526 false
alarms**; a second, 8. Both are worse than nothing, because a check
that cries wolf trains you to ignore it — the very principle I had
written one section above and then walked straight past. What fixed it
was stripping comments and string literals (the guard was reporting
that `EnfDevice` has no member `The`) and skipping identifiers reused
for another type in the same file.

Both controls reproduce the owner's exact errors:

```
EnfDevice.Logic.cs:917: 'EnfLogicPushEvent' is used as a parameter type
                        but is declared nowhere
LogicAnalyzerWindow.xaml.cs:4521: 'EnfDevice' has no member
                        'ReceiveBufferBytes' (read off 'devNow')
```

One more self-inflicted lesson: rewriting the file split the message
literal across two source lines, which silently broke the
`verify_checkout` marker that greps for it. **A marker string must live
on one line.**

## §26.4 The standing rule

**Never infer a type, member, or constant name from context. Read the
declaration.** `grep -n` costs one call; a broken build costs the owner
a round trip and the trust that the thing I handed him builds.


# §27 R617 — the debug line was eating the capture

The owner's report after R614: the strikes are **still there at 2 MS/s,
5 MS/s and above**, and decode at 5 MS/s is worthless.

Two of the three rounds between that report and R614 were me repairing
my own build breakage. They moved nothing for him. This section is
about the one thing in the loop I had logged as a curiosity in D5 and
never costed.

## §27.1 The arithmetic

`port_uart_rx` — called from **every** `ENF_Poll` — does this first:

```c
now = port_now_us(NULL);
if (now - dac_diag_last_us >= 1000000u) {
    dac_diag_last_us = now;
    dac_diag_line();
}
```

`printf` here is Cube's `_write`, a **blocking** `HAL_UART_Transmit`.
At 115200 baud one character costs **86.8 µs**. `dac_diag_line()` emits
115–240 characters depending on branch — the `NOT STARTED` + `pwm: OFF`
pair is ~172, the tones-on + pwm-on pair is ~241.

| line | chars | blocking cost |
|---|---|---|
| NOT STARTED + pwm OFF | ~172 | **14.9 ms** |
| tones on + pwm on | ~241 | **20.9 ms** |

Now the other side. The raw ring may go undrained for
`(depth − 256) / rate` before the port can no longer prove how many laps
the DMA made and must discard the **whole ambiguous span**
(`est_samples >= safe_cap`, `la_stream_queue_rle`). Live arms at
`depthMax`, 65 536 samples:

| rate | ring budget | 14.9 ms line | 20.9 ms line |
|---|---|---|---|
| 2 MS/s | 32.64 ms | survives | survives |
| 5 MS/s | **13.06 ms** | **OVERRUN** | **OVERRUN** |
| 10 MS/s | **6.53 ms** | **OVERRUN** | **OVERRUN** |

**From 5 MS/s up, this diagnostic alone destroys a span once a second,
every second** — and the destroyed span is reported to the host as
`dropped`, which is exactly the seam he sees. A debug line that
destroys the data it exists to help debug.

It is scaffolding; its own comment says so. It now stands down while
`la_running && la_circular_mode`, and resumes within one second of the
stream stopping — which is also when its answer is worth reading.

## §27.2 Why this does not explain 2 MS/s

It does not, and I am not going to pretend it does. 20.9 ms against a
32.64 ms budget survives. Either something else in the `while(1)` adds
the remaining ~12 ms, or 2 MS/s has a different cause. **I have run out
of things I can compute from here**, so R617 also stops guessing.

## §27.3 The measurement

`ENF_LogicStreamPoll` now records the interval since the previous poll
— taken before it does any work, so the number covers everything else
in the loop, not just this function — and keeps the **worst** one:

```
uint32_t ENF_LogicPollGapMaxUs(const ENF_Device *dev);
void     ENF_LogicPollGapReset(ENF_Device *dev);
```

Reset on arm, so one run is never accused of the previous run's stall.
Reported through the diag line that just stood down:

```
DBG la: worst poll gap NNNNN us in the last stream
        (budget = (depth-256)/rate; 13056 us at 5 MS/s, depth 65536)
```

Zero cost during the run; printed within a second of its end.

**Read it against the budget for the rate.** Over budget says the board
was starved and threw the span away — the seam is the board, not the
wire, and the gap size names what to hunt. Under budget at a rate that
still shows seams kills the starvation theory outright and sends the
hunt to the host.

Eight witnesses, including two that corrected me: the first poll of a
stream invents no gap, and a **refused** re-arm (`ENF_LogicStreamArm`
returns `ENF_ST_BUSY` when already armed — I had assumed it re-armed)
must not wipe the evidence. Control-verified: disabling the record
fails exactly four of them, 478/482.

## §27.4 The question that gates everything

`dotnet build` rebuilds the PC app. **R614 was a firmware change.** If
the board has not been re-flashed since, it is still running
`budget = 4` and the 16× relief never reached the bench. The new
`DBG la:` line is also the marker: if it does not appear after a Live
run, the chip is not running this firmware.


# §28 R618 — §27's arithmetic was wrong, and the board now does its own

The owner mentioned, in passing, that he had changed no Cube settings —
the project is exactly what is in GitHub. That is an invitation to
**read** rather than assume, and `firmware/cube/projeh_ocs_fft.ioc` is
in this repository:

```
USART1.BaudRate=1000000
```

**Not 115200.** §27 costed the diagnostic line at the baud rate I
assumed. At the real one:

| line | chars | §27 claimed | truth @1 Mbaud |
|---|---|---|---|
| NOT STARTED + pwm OFF | ~172 | 14.93 ms | **1.72 ms** |
| tones on + pwm on | ~241 | 20.92 ms | **2.41 ms** |

| rate | ring budget | 2.41 ms line |
|---|---|---|
| 2 MS/s | 32.64 ms | 7.4 % |
| 5 MS/s | 13.06 ms | 18.5 % |
| 10 MS/s | 6.53 ms | 36.9 % |

**So the diagnostic is not the cause of the seams at any rate.** §27's
headline claim — "from 5 MS/s up this alone destroys a span once a
second" — is **withdrawn**.

What survives: 2.41 ms of blocking transmit is still 18.5 % of the
budget at 5 MS/s and 37 % at 10 MS/s, spent on scaffolding, inside the
one loop that must not stall. R617's change stands on that ground
instead. It is a contributor, not the culprit.

## §28.1 The third one

This is the **third** time in five rounds that a name or a number came
from context instead of from the declaration: `\u00b7` against a literal
`·` (R611), the invented `EnfLogicPushEvent` (R613), `ReceiveBufferBytes`
on the wrong class (R616) — and now a baud rate that was sitting in a
tracked file the whole time. §26.3 said *read the declaration*. The rule
is right; I keep applying it to C# and forgetting that the Cube
configuration is a declaration too.

## §28.2 The repair: the board states its own budget

The fix is not to recompute the constant correctly. It is to stop
shipping a hand-computed constant inside a diagnostic at all. The
`DBG la:` line now derives the budget from `la_depth` and
`la_actual_rate` — **the very variables the discard branch in
`la_stream_queue_rle` tests** — and states its own verdict:

```
DBG la: worst poll gap 41230 us vs ring budget 13056 us
        (depth 65536, rate 5000000 Hz)
        - OVER BUDGET: the board discarded spans; the seam is the board
```

or

```
        - within budget: the board was NOT starved; hunt elsewhere
```

and, before any stream has run, `DBG la: no logic stream has run yet` —
so an absent number is never read as a good one.

Neither `la_depth` nor `la_actual_rate` is cleared on stop, so the line
describes the run that just ended. There is nothing in it to trust: it
is the board reporting its own geometry against its own measurement.

## §28.3 Where the hunt stands

I no longer have a suspect for the seams. What I have is an instrument
that will produce the first hard number from the board in this entire
investigation, and a verdict that cuts the search space in half
whichever way it falls:

- **over budget** — the board was starved; the gap size says by how
  much, and the hunt is inside the Cube `while(1)`.
- **within budget** — the starvation theory is dead, the board is
  keeping up, and every remaining explanation lives on the host or the
  wire. That would also retire D1/§24's whole saturation-spiral account
  as the cause of *this* symptom.


# §29 R619 — back to the ranked list, from the top

The owner's instruction: park the >2 MS/s seam hunt, work the audit's
ranked defect table top-down, in parallel, because we are behind.

Defect **#1** closed in R613. This round takes **#2** and **#10** — the
two that can corrupt or fabricate what he sees, as opposed to merely
mis-counting it.

## §29.1 Defect #2 (CRITICAL) — two producers on a single-producer buffer

```csharp
_liveWorker.Join(600);     // the result: discarded
_liveWorker = null;        // the reference: dropped regardless
// R588: the producer thread has been joined, so this thread is now
// the sole owner of the ingest buffer and may Flush it.
```

That comment was a **claim, not a fact**. When the join timed out — the
usual cause is a board command in flight — the worker was still running
and still writing, and this thread went on to `Flush()` and drain the
same `LiveIngestBuffer`, which is single-producer by contract. Worse,
`_liveWorker` was now `null`, so the next `StartLive` happily re-armed
`_liveStop = false` and started a **second** worker into it: two runs
spliced inside one unsealed block, with no seam.

The fix is the law the Transport layer has carried since R186 —
`UdpDatagramSource.Start()` refuses to start a second pump before the
old thread exits. The UI layer simply never learned it.

* `Join`'s answer is captured, with one 600 ms wait and one 2400 ms
  retry.
* `Flush()` + blocking drain run **only** if it really exited. If it did
  not, neither runs — a Flush racing a live producer is the corruption
  this defect is about; losing the tail block is the smaller harm.
* The reference is **kept** on failure, so `StartLive` can see it.
* `StartLive` refuses, by name, while it is alive, before a new ingest
  buffer is built.

## §29.2 Defect #10 — one keystroke kills the display

Five rate handlers did this, unguarded:

```csharp
if (_liveRecord != null) _liveRecord = null;
```

`DrainLiveIngest` answers a null record with a silent `return`. So with
Live running, a rate edit orphans the record the worker is feeding: the
producer keeps filling the ingest buffer, nothing ever empties it, and
roughly **26.8 s later** the 512 MiB budget starts refusing. No error,
no seam, no explanation — the display just dies.

**And it was never necessary.** A rate edit does not retune a running
capture: `_liveRate` is latched at `StartLive`, and `LiveLoop` re-sends
`SET_LOGIC` only for a lane-mask change. The record in flight is still
a correct record at its own rate.

All five now go through one `_liveRunning`-guarded helper, and the hint
says *"Live is running: it keeps the rate it started at — the new rate
applies to the next run"* instead of the UI silently doing nothing.

**This one is worth his attention directly**: if his bench habit is to
start Live and then turn the rate up, he has been hitting it, and some
of what he has been reading as "garbage above 2 MS/s" may be this.

## §29.3 The guard

`tools/mirrors/mirror_r619_live_producer_laws.py`, 13 laws, wired into
`static_checks` as a real subprocess run (the R168 pattern — a mirror
that is merely *present* proves nothing). Control-verified on all three
reverts: discarding the join result, removing the StartLive refusal,
and returning one rate handler to a bare null each fail it by name.

## §29.4 Next down the list

| # | defect | severity |
|---|---|---|
| 3 | push-leg refusal discards samples uncounted ⇒ INTEGRITY reads high | high |
| 4 | poll-leg losses never reach `_livePushGapSamples` ⇒ a whole loss category invisible | high |
| 5 | one board `dropped` counted twice in the UI | medium |
| 6 | `Header.Seq` parsed and never checked | medium |
| 14 | no push-sequence witness for `delta ∈ (1, 0x8000)` | medium |
| 11 | 32 MB LOH under `_liveGate` every decode pass | medium |

#3/#4/#5 are one family — the integrity accounting — and are the next
round.


# §30 R620 — further down the ranked list

Working the audit's table top-down. Re-reading it against the tree
first, because several entries had already been closed:

| # | status |
|---|---|
| 1 | closed R613 |
| 2, 10 | closed R619 |
| 3, 4, 5 | **already closed by R613** — the integrity sum is `_liveStreamOverruns + _liveRefusedPayloadSamples + _liveIngestRefused`, and the display was relabelled |
| 12 | **already closed** — `_liveDirty` is `volatile` |
| 14 | **already covered** — the `delta ∈ (1, 0x8000)` witness is *"a missing event is not silently stitched"*, and `mirror_r606_decode_transport` is the transport half |
| **6, 11** | **this round** |

## §30.1 Defect #6 — the signal nobody read

`LogicBlockHeader.Seq` is parsed in `LogicBlock.cs:105` and read by
nobody. On the push leg that was survivable — R613 made `Header.First`
serial arithmetic the witness there, and `PushSeq` guards datagram
order. But the **poll leg** (`LOGIC_STREAM_READ`, 0x22) had **no
continuity check of any kind**. A lost reply was invisible unless the
board happened to report `dropped`.

And a lost reply is not hypothetical: `SendCommand(..., 2)` retries. If
the first reply is lost, the board has already consumed those samples
and the retry returns a **fresh** block. The old code spliced straight
over the hole.

The firmware makes `Seq` trustworthy for exactly this. One counter,
`dev->logic_block_seq`, post-incremented only when a block is really
built — the empty case breaks out at `if (words_read == 0u)` **before**
the increment (`enf_ctl.c:1071-1078`). So consecutive non-empty replies
carry consecutive sequence numbers, and a jump means blocks the board
built that this host never received.

Checked now with **unchecked 16-bit serial arithmetic**, so the
65535 → 0 wrap is an ordinary delta of 1 and never a false
65 535-block hole. Counted into `LogicPollBlockGaps` /
`LogicPollBlockGapEvents`, reset per stream, and printed in the status
line **only when non-zero** — a permanent "block gaps 0" trains the eye
to skip the line.

## §30.2 Defect #11 — 32 MB of LOH inside the live lock

```csharp
lock (_liveGate)
{
    ...
    words = _liveRecord.LatestContiguousWithGapContext((int)wantSpan, out liveSeams);
}
```

That method's first act is `new uint[want]`. At the default
8,000,000-sample span that is **32 MB on the Large Object Heap**,
allocated *and* copied while holding `_liveGate` — the very lock
`DrainLiveIngest(false)` needs, which `TryEnter`s and gives up. So
every decode pass stalled the capture drain for an LOH allocation plus
a possible gen-2 collection, roughly twice a second. That is why
`_liveIngest` grows and why `_budgetRefusals` can be non-zero on a
512 MiB budget.

Now: `PlanLatestContiguousWithGapContext` asks the size under the lock
and allocates nothing; the buffer is grown **outside** the lock and
**reused**; `CopyLatestContiguousWithGapContext` fills it under the
lock. In the steady state — record longer than the span — the planned
size stops changing and the per-pass sample allocation is **zero**.

Two details that matter:

* The consumer honours `wordCount`, never `_liveDecodeScratch.Length`.
  A reused buffer's capacity is a high-water mark; handing the whole
  thing to the filter would decode a tail of **stale words from an
  earlier pass**.
* `CopyLatestContiguousWithGapContext` **throws** on a short
  destination rather than truncating. A quietly short decode window is
  the exact bug class this file keeps fixing.

## §30.3 One caught in flight

Moving that code into a `for` loop made five locals assigned only
inside the loop body, and C# definite-assignment does not look inside a
loop. `int[] liveSeams;` would have been **CS0165 on his machine and
nowhere else** — §26.1's failure mode exactly, since there is no C#
compiler in the agent sandbox. All five are seeded at declaration.

## §30.4 What is left

| # | defect | severity |
|---|---|---|
| 7 | samples discarded when `_liveStop` lands between dequeue and write | low |
| 8 | `Flush()`'s `false` ignored at stop | low |
| 9 | `LiveIngestBuffer.Reset()` discards unseamed (no caller today) | low |
| 13 | two `DroppedSamples` properties with opposite meanings | low (footgun) |

The ranked table is down to four low-severity entries. The remaining
**high-value** work is §25.4's list — the dead packed encoder, the
4096-window prefix truncation, SPI-without-CS, the duty gate, the chart
tail cap — which is where the next rounds go.


# §31 R621 — which samples actually get decoded

Two entries from §25.4. Neither ever raised an error. Both made the
decode table quietly about the **wrong samples**, which at the bench is
indistinguishable from "the decode is garbage".

## §31.1 Item 2 — the live plan decoded the oldest windows

`DecodeScope.NewestWindows` is documented **in the enum itself** as
*"the newest windows the budget allows — the fast live view"*. The live
path never used it. It passed `WholeRecord`, and `SelectFirst`'s
`WholeRecord` branch is `first = 0` — the **oldest** run the budget
allows.

So the chart drew the newest samples at the right edge while the decode
table listed rows from the far end of the same span. The two disagreed,
and the table was not wrong so much as *about something else*.

It only bites when the budget bites, which is why it looked
rate-dependent. Windows are split at every seam, so a seam-dense record
multiplies them:

> 5 MS/s · 8,000,000-sample span · 0.1 ms seam period
> ≈ **16,000 windows** against a **4,096** budget
> → the newest **~74 %** of what he was looking at was never decoded.

A live plan now asks for the newest run. A frozen capture still decodes
oldest-first. The budget itself is untouched — item 2 was always about
*which* windows, not how many.

## §31.2 Item 3 — one seam ended the SPI decode for the whole record

```csharp
if (cs == null) unalignedWithoutCs = true;
...
if (unalignedWithoutCs) continue;
```

That latch was **never cleared**. With no CS mapped, the first capture
gap ended the decode for the entire rest of the record — and a fast
capture is full of gaps.

The reasoning behind it was right: without CS there is no framing
point, so the byte phase after a gap genuinely is unknown. The remedy
was too broad. This decoder already owns the vocabulary for exactly
that doubt — `alignmentUncertain`, which is set for the **whole**
capture whenever `cs == null`, and which **no path can clear while
`cs` is null** (every clearing site is inside a `cs != null` test).
Those post-gap words were always going to carry the uncertainty tag and
the `?` suffix. Discarding them bought no extra honesty; it only threw
the data away.

It now resumes, stays uncertain, counts the gaps, and warns:

> *"N capture gap(s) crossed with no CS mapped. Byte alignment cannot
> be re-established without a deselect/reselect, so every word here is
> marked uncertain — map CS to get framed, trustworthy words."*

## §31.3 Item 4 — the duty gate held the table back in silence

The duty gate (R609) is right: a pass costing more than its own
schedule must not be re-entered, or the window stops responding. But it
refused in silence, for as long as **4× the pass cost**, and the table
left on screen went on looking current.

The trap is sharper than it first appears:

> the only thing that repainted the status line was **a decode** —
> the very thing the gate was withholding.

So even if the text had carried an age, it could never have been
painted *while* the gate was holding. The indicator had to be given its
own cheap repaint or it would be dead code.

Now: a refusal records itself, a completed pass stamps when the table
was built, and the live tick repaints the age at most **twice a
second** while a refresh is held — pure string work over cached fields,
so it does not reopen the cost the gate exists to close.

Two deliberate silences remain, because a warning that is always on is
not a warning:

* the **500 ms floor** is the designed 2 Hz cadence, not staleness, and
  is not flagged;
* the age appears only past **1.5 s** — three normal cadences.

> *"(!) table is 3.4 s old, refresh pending"*

## §31.4 The guard

`mirror_r621_decode_coverage.py`, 23 laws. The interesting one is
structural rather than textual: it finds every
`alignmentUncertain = false;` site and proves each is unreachable when
`cs` is null (inside a `cs != null` test, or inside the `else` of
`if (cs == null)`), and it fails if a **third** site ever appears.
That invariant is *why* resuming is safe, so it is the thing worth
pinning. Control-verified on eight reverts.

## §31.5 §25.4 after this round

| item | status |
|---|---|
| 1 | packed encoder — firmware, open |
| 2, 3, 4 | **this round** |
| 5 | closed R620 |
| 6 | live chart tail cap |


# §32 R621b / R622 — his bench report, and the one measurement that settles it

## §32.1 R621b — the self-test was right and I was not

`SPI decoder (6.4)` failed after R621:

> `LA audit: SPI without CS does not invent word alignment after a
> capture gap — rows 2`

The law is correct. Across a gap an **unknown number of bits** is
missing, so restarting the bit count picks an arbitrary phase and emits
**bit-rotated** bytes — wrong values that merely *looked* hedged
because they carried an uncertainty tag. R621 widened the fix too far.

But the §25.4 complaint stands as well: the old latch skipped every
remaining **sample**, so the whole post-seam segment vanished, bit
guides included.

They are separable, and that is the resolution:

| | survives a gap? |
|---|---|
| **bit cell** — this lane was at this level at this clock edge | **yes**, observed fact |
| **word phase** — where a byte begins | **no**, the gap destroyed it |

So the walk continues and the bit guides keep being drawn; **words**
stop until a framing point exists, which without CS means not again.
The withheld words are counted and reported, never silently dropped.
Two new self-test cases pin both halves.

## §32.2 R622 — why "worse at a higher sample rate" is the whole clue

His numbers:

| rate | result |
|---|---|
| 2 MS/s | decode good, ~90 % accurate, some *uncertain data transition* |
| 5 MS/s | nearly all *uncertain data transition*, more *uncertain alignment* |
| 10 MS/s | worse again |

plus the impulse pulses, still present after five shipped fixes.

`transitionAtSample` — the flag behind "uncertain data transition" —
fires when the data line changes in the **same sample interval** as the
clock's sampling edge. SPI launches data half a bit period before it
samples it, so the two are

> `Fs / (2 · Fsclk)` samples apart

and the flag can only fire when **`Fs < 2 · Fsclk`**. **Raising `Fs`
must make it rarer.** It does the opposite.

A clean capture cannot behave this way. Something is destroying the
sample-to-sample time relationship, and doing it *more often the faster
we ask*. That is a statement about the capture path, not about his
probes or his protocol.

## §32.3 The measurement that names the culprit

`LogicSpikeCensus` does not guess. It measures the two signatures that
separate the candidates:

* **width** — interior runs ≤ 3 samples, far below any bit cell the
  capture could resolve;
* **coincidence** — whether spikes on different lanes start at the
  **same sample**. This is the decisive one.

> An analog fault — ringing, crosstalk, a poor ground return — hits
> **one lane at a time**. A silent splice, a torn buffer or a mis-packed
> word corrupts **every lane in the same sample**, because every lane
> lives in the same 32-bit word.

A third view, spike position **mod 32**, separates a bit-packer fault
(spikes piled on one word position) from a splice (spikes scattered).

Every threshold is derived from the data: a flat 32-bucket histogram
gives `1.0/32.0`, and the pile-up test is four times that. No
hand-computed constant — the standing rule for diagnostics.

Output, on the same samples the decoders just read, printed only when
non-zero:

> `DBG spike: 8,000,000 samples, runs <= 3 samples = 1,204 (150.5/Msample)
> · D0=402 · D1=398 · D2=404 · coincident 97.1% => DIGITAL: most spikes
> hit several lanes in the SAME sample, which no analog fault can do …`

**What to do with it:** run it at 2, at 5 and at 10 MS/s and copy the
three lines back. If `/Msample` is flat across the three, spikes are
proportional to samples — a per-sample fault in the pipeline. If
`coincident` is high, the probes are exonerated and the capture path is
named. Either answer eliminates half the remaining search space, which
is more than the last four rounds managed between them.

## §32.4 R622b — the guard that should have existed already

`LogicSpikeCensus.cs` was first written as `namespace
OcsFFT.Core.Signals`; the whole assembly is `Enf.OcsFFT.Core.Signals`.
Nothing in the tree objected — `cs_type_exists` resolved the type
because the type *did* exist, just not where its callers were looking.
It would have been a **CS0246 on his machine and nowhere else**, which
is the exact failure mode this toolchain exists to prevent.
`tools/cs_namespace_root.py` now checks all **502** declarations
against each project's `RootNamespace`.


# §33 R623 — the audit's ranked table, closed

The last four entries (#7, #8, #9, #13) are one species: **a sample, or
a name, that goes missing without anyone being told.** None of them
crashes. That is precisely why they outlived twenty rounds.

## §33.1 #7 — a stop flag that discarded answers already received

Three sites in `LiveLoop` wrote through

```csharp
if (!_liveStop && _liveIngest != null) { ... Write(words, ...) ... }
```

The samples in `words` were **already in hand** — the board produced
them, the reply was parsed. If `_liveStop` flipped between the loop
header and that line, they were dropped and **nothing counted them**,
so the integrity figure called a capture complete that was not.

> Stopping is a reason to stop **asking**, not a reason to discard an
> answer already received.

The loop conditions still end the run, and the buffer is alive until
the worker exits — R619 made `StopLive` wait for exactly that.

## §33.2 #8 — the `false` nobody read

`Flush()` returns `false` when publishing the last partial block would
breach the hard budget. The block is not destroyed; it stays in the
fill slot. But at **stop** there is no later `Flush`, so those samples
are gone — and the return value was dropped on the floor.

The stop path now asks `PendingFillSamples` **before** flushing
(asking afterwards reads a buffer that may already have been reset) and
adds a refused flush to `_liveIngestRefused` — the same total the
integrity line already uses. A second private counter would be a second
truth.

## §33.3 #9 — a Reset that could not report

`Reset()` discards every undrained block **and** the fill block.
Correct on arm; silent everywhere else. With no caller today, the first
one to appear would have thrown away a live backlog and never found
out. It now **returns** the sample count it discarded — zero on the
intended path, a reportable number anywhere else.

## §33.4 #13 — one name, two opposite meanings

| property | meaning | belongs in a loss total? |
|---|---|---|
| `LiveRecord.DroppedSamples` | the ring window moved | **never** |
| `LiveIngestBuffer.DroppedSamples` | refused and gone for good | **always** |

One identifier apart. Renamed the second to **`RefusedSamples`** —
13 occurrences, 11 of them in `LiveIngestBufferTests.cs` which a
`head`-truncated grep had hidden and `cs_member_model` caught.
`LiveRecord` keeps the name its real callers use.

## §33.5 §25.4 item 6 — already satisfied, verified not assumed

The live chart tail cap (`1 << 20`) does **not** need raising and does
not need explaining: the status line already prints, and only when the
cap actually bites,

> `CHART CAP: drawing the newest 1,048,576 of the N samples this zoom
> covers (decode is NOT capped — it windows the whole span)`

A chart cannot usefully draw more points than the screen has pixels;
the cap is right, it is stated, and it is explicitly scoped so nobody
reads it as a decode limit. **Item 6 is closed by inspection.**

## §33.6 The ranked table after this round

Every entry is now resolved: #1, #3, #4, #5 (R613) · #2, #10 (R619) ·
#6, #11 (R620) · #12, #14 (already satisfied) · **#7, #8, #9, #13
(R623)**. §25.4 has one open item left, and it is firmware: the packed
encoder on the push path, parked with the seam hunt.


# §34 R624 — the census said two things; only one was earned

His 2 MS/s bench run, 5,000,000 samples:

```
DBG spike: 5,000,000 samples, runs <= 3 samples = 4 (0.8/Msample)
 · D0=1 · D1=1 · D2=2 · coincident 50.0%
 => DIGITAL ... and 50.0% start at word position 30 (flat would be 3.1%)
 => the bit packer/unpacker, not the link
```

**Four spikes.** Two verdicts. They do not stand together.

## §34.1 The coincidence verdict was right, and for a reason worth keeping

Under independence a given pair of spikes shares a sample with
probability `1/N`, and four spikes make `4·3/2 = 6` pairs:

> expected coincidences = `6 / 5,000,000` = **0.0000012**

Observing **two** is a one-in-a-million event. The verdict holds **at
n = 4** — not because four is a large number, but because the null
hypothesis makes coincidence essentially impossible. A *share* alone
could never have told anyone that, so the line now prints the counts
and the expectation beside it, and the test compares observation
against **twenty times luck** rather than an absolute ceiling. (The
ceiling was itself wrong: it answered "MIXED" for 3,800 coincidences
against an expectation of 1.6.)

## §34.2 The word-position verdict was not earned, twice over

**Statistically:** four items in thirty-two buckets collide by luck
about **18 %** of the time — the birthday problem. "The bit packer"
was announced from ordinary noise. A 32-bucket histogram cannot be
read until it holds at least one expected count per bucket, so that is
now the gate (`S ≥ 32`), plus a 3σ excess.

**Semantically, and worse:** in this capture format **one sample *is*
one 32-bit word** and the lanes are bits *inside* it. A sample index
modulo 32 therefore has nothing to do with bit packing. The position
is now reported as a position, with the packing inference stated
conditionally.

## §34.3 The blindness the four spikes actually exposed

0.8 spikes per million is **not** a capture full of impulse pulses. If
he can see pulses, they are **wider than the three-sample bound** —
and the census reported "no narrow pulses" without ever saying what it
had declined to look at.

It now always prints the **narrowest interior run** and a power-of-two
**run-width histogram**, and an empty spike list says so explicitly:

> `narrowest run 6 samples · widths 6-7=1 32-63=98 64-127=4,210
>  -- nothing at or under the 3-sample bound. If the pulses you SEE are
>  wider than that, they are in the width list above, not here`

That single line is what the next bench run needs: the width
distribution shows where the traffic sits and whether a separate
narrow population exists beside it.

## §34.4 What this does and does not say about the 2 MS/s decode

It says the capture path put at least one corrupted **sample** into
that record — two lanes changed in the same sample, which no probe
fault does. It does **not** explain a decode quality drop, because
four corrupted samples cannot move 44 rows by much.

Checked and ruled out as causes of a *frozen, CS-mapped* SPI decode
changing between R620 and R623: the SPI gap path only fires when
`cs == null` (he has CS mapped), the decode-scope change only applies
to a live snapshot, and the ingest changes are capture-side. **No
mechanism in R621–R623 touches that path.** The honest conclusion is
that the variable is the capture, not the decoder — which the new
width histogram is designed to settle.

# §35 R625 — why he saw the same D1 warning four times

From his 2 MS/s bench run, `R603 15 decode windows`:

```
D1: 2 sampling edge(s) share a sample interval with a data transition...
D1: 3 sampling edge(s) share a sample interval with a data transition...
D1: 4 sampling edge(s) share a sample interval with a data transition...
```

One sentence, three times, three numbers. **Not a decoder fault — a
merge fault, and a self-inflicted one.**

## §35.1 The mechanism

`DecodePlanned` decodes each planner window separately and merges the
results. Warnings were de-duplicated with `List.Contains`, i.e. exact
string equality. Each window counts **its own** transitions, so the
rendered sentences differ by the number inside them and nothing folds.

The cost is not noise. **He cannot read a total.** Four bad edges or
nine? The display could not say.

## §35.2 What the fix refuses to do

Parsing the number back out of a rendered sentence would be the
obvious hack and it is wrong, because the parser cannot tell a
**count** from a **constant**. Two warnings in this codebase embed a
cap: JTAG's `MaxShiftBits` and SPI's `MaxBitCellAnnotationsPerLane`.
Summing a cap across fifteen windows would print a ceiling fifteen
times too high — a worse lie than the duplication.

## §35.3 What it does instead

`CountedWarning` keeps the invariant text and the counts apart:

| field | holds |
|---|---|
| `Segments[]` | the sentence, split around each number |
| `Counts[]` | the numbers, one fewer than the segments |
| `Identity` | the segments alone — **the condition's name** |
| `Plus(other)` | adds the counts elementwise |

Two windows reporting the same condition produce the same `Identity`,
so the merge recognises them and **adds**. Constants never become
counts; they stay inside a segment, where no arithmetic reaches them.

`DecoderResult.AddCountedWarning` appends the rendered sentence to
`Warnings` exactly as a plain `Add` would, so every existing reader is
untouched and a single-window decode is byte-identical.

## §35.4 The detail that nearly slipped

The first merge appended the totals at the end. A replay caught it:
counted warnings jumped below the plain ones, silently reordering the
list — and the comment I had written claimed the order was preserved.
Each counted warning now **reserves its slot** on first sight and the
total is written back in place. Merging changes the numbers and
nothing else.

His case now reads, once:

> `SPI D1: 9 sampling edge(s) share a sample interval with a data transition...`

## §35.5 What it does not claim

This changes **reporting**, not decoding. Not one row moves. It does
not explain the quality drop — it makes the evidence legible, so the
next bench run reports a total that can be compared against another
total instead of a scatter of per-window fragments.

# §36 R626 — the window said "I cannot measure" and the UI heard "your capture is bad"

His 2 MS/s run printed, beside a decode holding **44 rows**:

> SPI has no reliable observed clock-period estimate: too few complete
> periods.

Those two facts are incompatible, and his own numbers settle it:

| quantity | value |
|---|---|
| periods `EstimateSamplesPerClock` requires | **4** |
| periods ONE 8-bit word already supplies | **7** |
| periods in 44 words | **~352** |

**The sentence cannot be true of his capture.** It is true of a single
**idle decode window** — the estimator restarts its period walk at
every seam and every CS deassertion, and returns 0 below four periods.
R603's deep decode split his sparse capture into **15 windows**, about
2.9 rows each if evenly spread and far fewer where the traffic bursts.

Each empty window honestly reported that it measured nothing. The
merge folded those identical sentences into one — which then reads as
a verdict on the whole recording. **He was told his capture was
unverifiable when most of it was simply quiet.**

## §36.1 Why silencing it would be the wrong fix

If *nothing* in the capture ever measured the clock, the warning is
real and must stand. The defect is not the sentence; it is that the
sentence cannot be **withdrawn**.

## §36.2 Retractable findings

A negative finding now names the measurement it failed to make, and a
window that succeeds records that name:

```
result.AddRetractableWarning(ObservedClockPeriodEvidence, "...no reliable...");
result.NoteEvidence(ObservedClockPeriodEvidence);
```

Evidence from **any** window withdraws the complaint from **every**
window. `NoteEvidence` is called from **both** success branches —
including the one that still warns about sparse sampling, because a
measurement that merely warns is still a measurement.

Mechanically it shares R625's discipline: the complaint reserves its
slot so withdrawing it cannot reorder the list, the removals run
**after** the counted write-backs, and they walk **backwards** so no
reserved index is invalidated.

Fifteen idle windows now file **one** complaint between them — and if
nothing measured the clock, that one complaint survives.

## §36.3 Scope

`samplesPerClock` feeds **nothing but these two warnings**. Not one
decoded row changes. Like R625 this makes the evidence legible rather
than altering the decode.

## §36.4 Known remaining hazard of the same family

The sparse-sampling warning embeds a **measurement** (`samples per
full clock`), not a count. Two windows observing slightly different
shortest periods render different sentences, so it can duplicate just
as R625's counts did — but the correct merge for a shortest period is
**min**, not sum. It is not yet implemented and no bench evidence
demands it; recorded here so it is not rediscovered as a surprise.

# §37 R627 — the trap R625 dug, and the guard that closes the class

Having taught the merge to **add** counts across decode windows, the
obvious next move was to route every remaining varying warning through
the same channel. **That would have been a fresh lie.**

> SPI sampling is sparse: the shortest observed SCLK period has about
> **N** samples per full clock

That N is a **measurement**, not a count:

| four windows observe | 6 | 4 | 11 | 5 |
|---|---|---|---|---|
| the capture's answer (**min**) | | **4** | | |
| what summing would print | | **26** | | |

Twenty-six samples per clock describes a bus **six and a half times
faster** than the one on his bench — printed with the authority of a
measurement.

## §37.1 The rules

`MeasuredWarning` combines by `Min` or `Max`. The enum has **no
`Sum`**, deliberately: a quantity that adds *is* a count and already
has a home in `CountedWarning`.

The derived rate target moves the opposite way and takes the **max**.
The two cannot drift apart, because every window shares one
`SampleRateHz` — so `max(8·Fs/p)` is exactly `8·Fs/min(p)`. That
shared rate therefore stays **inside the invariant text**: extremising
a constant would be the same error in miniature.

The merge rules are part of the warning's **identity**. The same
sentence combined two different ways is two different claims and must
not fold.

## §37.2 Ordering is now three-deep and load-bearing

1. counted write-backs
2. measured write-backs
3. retraction removals — **last**, and walking **backwards**

A `RemoveAt` shifts every slot index reserved above it, so retraction
must come last. This is asserted structurally in both mirrors.

## §37.3 The class is now guarded, not just the instance

`tools/cs_window_safe_warnings.py` paren-walks **every**
`Warnings.Add` in the tree, flags any that renders a runtime value,
and demands each exception be listed **with the reason** merging
cannot distort it.

```
cs_window_safe_warnings: 44 Warnings.Add sites scanned,
                         7 allowed runtime values, 0 unsafe
```

The seven exceptions are compile-time caps, a lane number that *names*
a condition rather than measuring it, and rack-file parsing — which is
never windowed at all.

A control that introduced a **brand-new** violation into
`JtagDecoder.cs`, a file this round never touched, was caught. That is
the property that matters: **the guard protects the future, not only
the present.**

---

## §19 — R630: the slot record carries what the engines read

R628 finally wired `0x24/0x25/0x26` into `enf_ctl.c` and the firmware
battery answered **494/494**. The feature was still broken for **four of
the ten engines**, and the way it hid is the part worth keeping.

`ENF_DecodeConfig` (firmware) and `HwDecodeConfig` (host) both carry six
fields that the 12-byte wire record had no place for:

| field | who needs it |
|---|---|
| `base_lane` | PARALLEL — the lowest data lane |
| `lanes` | PARALLEL — how many data lanes |
| `ws_lane` | I2S — word select |
| `tms_lane`, `tdo_lane` | JTAG |
| `reset_q16` | 1-WIRE — the reset threshold |

R628's handler recovered them by **overloading the SPI lane bytes**:
`base_lane` from the clock byte, the bus width from the word width,
word-select and TDO from chip-select, TMS from MISO. The host never
agreed to that, and `HwDecodeConfig.Refusal()` says so in as many words:
*the strobe D`n` is inside the data field it latches — it would latch
itself*. Since the host **requires** the strobe to sit outside the data
field, `base_lane = clk_lane` made the firmware's own copy of that same
refusal fire for **every parallel bus that could ever be configured**.

What each engine actually got:

* **PARALLEL** — `ST_PARAM`, always. Unusable.
* **I2S** — `ws_lane` = the CS byte = `0xFF` whenever the bus has no
  chip-select, which an I2S bus never does. `ST_PARAM`, always.
* **JTAG** — `tms_lane`/`tdo_lane` = `0xFF`. Armed, and decoding
  nothing.
* **1-WIRE** — `reset_q16` = 0, so a reset and a write-0 cannot be told
  apart.

**Why the battery did not notice.** Every `0x25` case R628 wrote was
SPI, and SPI is the one protocol the short record describes completely.
A test set that exercises the easy case of a shared format proves the
format works *for the easy case*.

### The record, as of R630

22 bytes, and `ENF_DEC_CFG_RECORD` / `EnfProtocol.DecodeConfigRecordBytes`
are the two names for it:

```
 0 slot            11 cell_q16 >> 24
 1 proto           12 base_lane
 2 clk_lane        13 lanes
 3 data_lane       14 ws_lane
 4 miso_lane       15 tms_lane
 5 cs_lane         16 tdo_lane
 6 bits            17 reserved, must be 0
 7 opts            18 reset_q16 & 0xFF
 8 cell_q16 & 0xFF 19 reset_q16 >> 8
 9 cell_q16 >> 8   20 reset_q16 >> 16
10 cell_q16 >> 16  21 reset_q16 >> 24
```

**22 is not a multiple of 12, on purpose.** A legal v1 body is 12, 24,
36 or 48 bytes (at most `ENF_DEC_SLOTS` records) and none of those
divides by 22, so an old host meeting this flash is refused with
`ST_BAD_LEN` rather than half-parsed into confident, wrong lane
assignments. The reverse holds too — 22, 44, 66 and 88 never divide by
12. `ENF_DEC_WIRE_VERSION` is 2, and the host now **refuses a board
whose version is not its own**, naming which end is behind instead of
blaming the user.

### Evidence

* Firmware **503/503** (+9) under `-Werror`, ASan/UBSan clean, twice.
  The new cases configure PARALLEL, I2S, JTAG and 1-Wire over the wire —
  the four that had never been configured at all.
* Control: restoring R628's inference fails exactly four of them;
  separately dropping `reset_q16` fails the fifth. Every field earns its
  place.
* `tools/mirrors/mirror_r630_decode_record_contract.py` — **22 laws**.
  It does not re-state the layout a third time. It **reads both ends**,
  recovers which offset each field is written to and read from, and
  demands they agree offset by offset; that every `ENF_DecodeConfig`
  field is carried, derived or packed; that the host *sources* each
  value from the config rather than a constant; and that the old
  inference can never return. Five of five mutation controls bite.
