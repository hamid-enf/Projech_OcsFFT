# Three audit briefs — the logic-analyser chain, end to end

Hand one file to each agent. They are **self-contained**: each carries
the whole-system picture, the owner's bench measurements, the constants
that matter, and the landmarks already verified — so no agent has to
wander into another's territory to do its job.

| brief | owns | the one question it must answer |
|---|---|---|
| **A** `AGENT_A_BOARD.md` | pins → TIM4 → DMA → SDRAM → RLE → UDP push. C firmware only. | *Does the board lose samples at 5 MS/s, and where?* |
| **B** `AGENT_B_INGEST.md` | socket → block parse → `LiveIngestBuffer` → `LiveRecord`. C# host, ingest only. | *Are the seams real losses, or is the host inventing them?* |
| **C** `AGENT_C_DECODE_DISPLAY.md` | `DeepDecodePlanner` → decoders → table; `DigitalLaneChart` → pixels → zoom. | *Given the record, how much decode loss is this layer's fault?* |

## Why the split falls here

The two seams in the chain are the two places where **information
changes form**, and each is a place a defect can hide on one side while
only being visible from the other:

- **A|B — the wire.** The board knows what it dropped; the host knows
  what arrived. Neither alone can see a datagram the OS discarded.
  Both briefs are asked about that gap from their own side.
- **B|C — the record.** B must prove the seams are true; C must take
  them as true and price what they cost. If B finds false seams and C
  finds they are expensive, that intersection is the whole bug.

Deliberate overlap, so nothing falls between stools:

- **The 18.3 ms period** is asked of A and B independently, with the
  same decisive test: a fixed capacity overflowing must scale inversely
  with sample rate (≈46 ms at 2 MS/s, ≈9 ms at 10 MS/s); a timer or
  scheduler event will not. Two independent answers to one question is
  worth more than one.
- **The regression** ("it was better when the PC did everything") is put
  to all three in the form each can actually test: A prices RLE against
  raw, B tests whether the seam machinery is honest, C tests whether we
  traded silent-wrong for loud-nothing.

## The ground rule, in all three

**Read-only. A report, not a patch.** They must not edit, commit, or
branch. Findings carry `file:line` and a confidence level, and anything
that cannot be settled from the source must be named along with the
instrumentation that would settle it.

## What the owner measured (identical in all three briefs)

- 1 MS/s good · 2 MS/s occasional garbage · 5 MS/s mostly nonsense ·
  10 MS/s worse.
- Seam marks at 5 MS/s every ~18.33 ms, ~18.52 ms, sometimes 8 ms,
  **simultaneously on all three lanes** — so a whole-word gap, not signal.
- Bus: SPI, 3 lanes (SCLK + MOSI + CS), SCLK 250 kHz, ~750k edges/s.
- Cannot zoom out past a limit at higher rates (brief C).
- Hardware ceiling ~11.4 MS/s for 7 packed lanes on a 10 MB/s link.
