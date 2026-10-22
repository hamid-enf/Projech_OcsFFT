# R166 — SDRAM through its section, and RAM_D1 made lighter

**Version:** 0.1.268
**From:** his order — «از حافظه sdram به صورت پوینتری استفاده نکن از سکشنش
استفاده کن» + «سعی کن حافظه dram1 رو خلوت تر کنی» — and the build log he sent
with it.

---

## 1. About the log he sent

It is the **same log** as last round: the GitHub blob at `error.txt` has not
changed since commit `028a11bb` (two commits before the current tree), and it
carries the same CS0111 at `EnfDevice.Logic.cs(215,22)`. In this tree line 215
is `return echo;` — the `ReadU32` helper it complains about was R163's and was
deleted in R164. It was built from `D:\Projech_OcsFFT\git4`, a checkout that
predates the fix.

Rather than repeat that by hand every round, this round adds
`tools/triage_log.py`. It dates a log by the log's own evidence:

```
$ python3 tools/triage_log.py error.txt
CS0111   EnfDevice.Logic.cs:215
         STALE (no declaration of 'ReadU32' near that line)
         guard: R164 — one member, one declaration across partial files
VERDICT: STALE (0 of 1 error(s) match this tree -- this log predates it)
```

and it still calls a *live* log LIVE (a fixture pointing at the real
declaration on `EnfDevice.cs:2457` answers `LIVE`), because a triage tool that
always says "stale" would be worse than none. **He should rebuild the current
commit; the CS0111 cannot come back from it.**

The same log's memory card is also the round's starting number: **RAM_D1
478.33 KB / 93.42 %**, 33.67 KB free, link successful.

## 2. The order: a section, not a pointer

`ENF_SECTION_SDRAM` is now the one spelling of "this buffer lives in SDRAM":

```c
#define ENF_SECTION_SDRAM  __attribute__((section(".sdram"), aligned(32)))
```

| buffer | bytes | was | now |
|---|---:|---|---|
| the logic record pool (`la_pool`) | 98,304 | `.bss` / RAM_D1 | `.sdram` |
| the pattern tables (`pat_buf`) | 65,536 | `.bss` / RAM_D1 | `.sdram` |

Why a pointer was the wrong tool — in this project's own terms:

* a pointer to `0xC0…` **bypasses the linker**: nothing in the `.map` says the
  bytes exist, nothing refuses an overflow, and a second buffer written the
  same way can silently overlap the first;
* a pointer knows nothing about **alignment** (32 B, for the D-cache line and
  the DMA burst), so every new buffer repeats the promise and one of them
  eventually forgets;
* a pointer **cannot be checked at boot**. A section can: the buffer's own
  address is the evidence.

His rule is now swept too: `check_r166_sdram_section` fails the build if any
`0xC0…` literal is used as an address anywhere in `firmware/enf/` (comments
and the one named constant excepted).

## 3. The fragment he pastes (once)

`firmware/enf/enf_sdram.ld` — the block goes **inside** the generated
`STM32H743IITX_FLASH.ld`'s `SECTIONS`, after `.bss`:

```ld
  .sdram (NOLOAD) :
  {
    . = ALIGN(32);
    _ssdram = .;
    *(.sdram)
    *(.sdram*);
    . = ALIGN(32);
    _esdram = .;
  } >SDRAM
```

`NOLOAD` matters: RAM_D1 has no room to carry a 160 KB image, and SDRAM is not
initialised that early. Both buffers are scratch by contract (a record is
written before it is read; a pattern table is copied before its DMA starts).

Two notes, both in the fragment's own comments: the template's region origin
is `0xC0100000` when the chip's bank starts at `0xC0000000`
(`docs/HW_TEMPLATE_REVIEW.md` §⑥) — harmless for a buffer at the region's
start, worth fixing when convenient; and the Cube `.ld` stays **his** file —
this repo ships fragments and never edits Cube files.

## 4. The placement is verified, never assumed

An `__attribute__((section(...)))` is only a *request*. Without the output
section, GNU ld treats `.sdram` as an orphan and (by its own placement rule)
usually drops it right back into RAM_D1 — same bytes, same budget, and a
buffer that *believes* it moved. That failure mode is worse than never moving,
so the port asks the memory itself at `ENF_STM32_Init`:

```
DBG mem: record pool @C0100000 + pattern tables @C0118000  = SDRAM
         (+160 KB out of RAM_D1)  write/read OK
```

* `_ssdram` is a **weak** reference — no link error when the fragment is
  missing, but the truth is still knowable;
* the buffers' real addresses are compared with the chip's window
  (`ENF_IN_SDRAM`, 0xC0000000…0xC1FFFFFF);
* three words are written and read back at the pool's start, its two-group
  boundary and its last sample — with a clean+invalidate around them, so the
  answer comes from the chip and not from the D-cache. A dead FMC (init
  failed, no refresh) shows up here instead of as a mysterious capture of
  zeros;
* the fallback names the fix:

```
DBG mem: no .sdram in the linker script (paste firmware/enf/enf_sdram.ld)
         - record pool @2406F120 (RAM_D1), pattern tables @2408F120 (RAM_D1)
```

The **pattern tables are never written** by the probe: they may already hold
an applied table, and a diagnostic must not disturb a live output.

## 5. RAM_D1, before and after

From his card, minus the 160 KB that moved:

| | used | of 512 KB | free |
|---|---:|---:|---:|
| before (R163 card) | 478.33 KB | 93.42 % | 33.67 KB |
| after R166 | 318.33 KB | 62.17 % | 193.67 KB |
| after R167 (the AWG's 16 KB joins) | 302.33 KB | **59.05 %** | **209.67 KB** |

`FLASH`, `RAM_D2` (18.59 KB), `RAM_D3`, `DTCM` are untouched by this round.

**The next lever, and it is the owner's call:** the largest remaining D1
consumer is the on-board FFT arena in `enf_fft_engine.c` — at the current
8192-point ceiling it is about **194 KB** (arena 129.6 KB + the CMSIS scratch
64 KB). Its own documented recipe (`ENF_FFT_ARENA_DTCM`, `ENF_FFT_MAX_LOG2=12`)
moves it into the **128 KB DTCM** (0 % used today) and would take RAM_D1 to
about **124 KB / 24 %** — at the price of the FFT ceiling dropping from 8192 to
4096 points. That trade is not taken silently: it changes what the instrument
can measure.

## 6. What did *not* change (deliberately)

* the record's **depth** (49,152 samples for one group, 24,576 per port for
  two) — the host's budget, the `tag 0x57` echo and the clamp all still read
  the same numbers;
* the **cache laws** at both sites: the record invalidates before the CPU
  reads it, the pattern tables clean their used span before their DMA starts;
* the app, the protocol, and `RAM_D2`'s lwIP heap pointer.

## 7. Batteries

| battery | result |
|---|---|
| `tools/static_checks.py` | **432 / 432** |
| `firmware/enf` host tests | **232 / 232** |
| FFTA parity (both backends) | **27 / 27** |
| `firmware/enf` port stub tests | **144 / 144** (was 138: +6 SDRAM-window laws) |
| `mirror_r166_sdram_section.py` | **36 / 36** |
| `triage_log.py` on his log | **STALE**, with the reason and the guard |

The mirror does not read the source for reassurance: it **compiles** a buffer
with `ENF_SECTION_SDRAM` and reads the section back out of the object file
(`objdump -t` → `O .sdram … 0x18000`, alignment `2**5`), and it checks that
the fragment consumes exactly that section name, into `>SDRAM`, exporting the
symbol the port probes. A section whose name drifts from the script's is the
quiet way this design could stop working.

## 8. What is not proven yet

This has **not run on his board**. The placement, the boot line and the
write/read probe are code; the numbers above are arithmetic on his own card.
The first bench evidence is the `DBG mem:` line after a flash, and the second
is the new map's RAM_D1 line. If the probe prints `MISMATCH`, the FMC or its
initialisation is the suspect — not the section.
