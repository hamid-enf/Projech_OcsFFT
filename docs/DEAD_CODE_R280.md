# DEAD_CODE_R280 — the dead-code audit (his «دیباگ اساسی کد مرده و بهینه‌سازی‌هایی که اعمال نمی‌شوند»)

**Round:** R280 · 2026-10-04 · mandate: a fundamental pass over dead code and
"optimizations that never apply", each finding root-caused and either FIXED,
ruled ALIVE, or ruled RESERVED — nothing deleted on suspicion.

The R271 census (docs/BUG_INVENTORY_R271.md) already counted the classes:
**2 methods + 14 fields in ~20 000 lines** — the codebase is clean; the bugs
live in behavior. This round went after the *behavioral* dead: code that runs
but whose work is thrown away, and code that can never run at all.

---

## Finding 1 — FIXED: the C# parser counted the whole 0xFC EVENT family as GARBAGE

**File:** `OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs` (`EnfStreamParser.Feed`)

**Mechanism.** The stream plane's chunk dispatcher had a branch per known
chunk id (`0xFD` CTL_RESPONSE, `0xFE` STATS, `0xFF` END_OF_SESSION, `≤0xFB`
data). `0xFC` — the EVENT chunk — fell into the final `else`:

```csharp
else
{
    Garbage++;                    // 0xFC event / unknown chunk
    return false;
}
```

**Impact (why this is not cosmetic).** The firmware EMITS events:
`ENF_EmitOverflowEvent` (ev `0x01`, the wire's own loss report: the
produced/sent/dropped context TLVs) fires on the first overrun of a session
(enf_stream.c). Every one of those datagrams was counted as garbage and its
payload silently dropped — the board *told* the PC it was losing samples and
the PC threw the report away. The R278 audit smelled it; this round proved it
and fixed it. It is the round's flagship instance of his
«بهینه‌سازی‌هایی که اعمال نمی‌شوند»: parser code existed, ran every datagram,
and its whole event branch was a drop into the dark.

**Fix (R280).** Events are a legal family with a three-way law:

* ev `0x05` + 47 bytes → `EnfFftResults.TryParse` → `FftResults` (the
  hardware-parity panel's own feed — this round's feature);
* ev `0x05` with a wrong length → still `Garbage` (a corrupt FFT event);
* ev `0x01` → `OverflowEvents++` — counted BY NAME, surfaced on
  `EnfDevice.OverflowEvents`, and printed in the scope's stop-path wire log
  (`"N overflow event(s)"`) beside dseq gaps and garbage;
* any other code → `UnknownEvents++` — a FUTURE device speaking forward,
  skipped and counted, never garbage, never a silent drop.

**Tests.** `EnfProtocolSelfTest` 10c–10e (the golden event decodes, the
unknown-code law, the overflow-by-name law); `EnfDeviceSelfTest` R280 (the
event surfaces through `FftResultsReceived`).

## Finding 2 — ruled ALIVE (documented): `DrawMath`'s rolling guard

**File:** `OscilloscopeWindow.xaml.cs`, `private void DrawMath()`

```csharp
if (_running && !_triggerMode) return;   // R104c catch #12
```

**Analysis.** This *looks* like a dead static path (the body never runs while
rolling), but it is the correct DISPATCH, not dead code: while ROLLING is
live, the stream tick owns the math channel (`MathTick` →
`AppendStreamEnvelopeAnchored`, the R272 pair law — drawing a static trace
from possibly-stale windows onto a live stream polluted the nav region,
R104c's own catch); while idle or TRIGGERED, the static path
(`SetLineData` from the captured windows) is the truth, and every knob
handler calls it under exactly `if (!_running || _triggerMode)`. Both sides
are reachable, each owns its regime, and the guard is what keeps them apart.
Ruled ALIVE with the dispatch written down here so the next audit does not
have to re-derive it.

## Finding 3 — ruled RESERVED (kept, named): three event constants with no emitter

**File:** `firmware/enf/enf.h`

`ENF_EV_TRIGGER` (`0x02`), `ENF_EV_RECORD_COMPLETE` (`0x03`) and
`ENF_EV_THERMAL` (`0x04`) are defined in the protocol header and **no
firmware path emits them** — a grep for emitters returns nothing. They are
the documented protocol's reserved codes (future trigger/record/thermal
reports). Kept deliberately: the wire protocol is a contract, the codes are
allocated in HW_PROTOCOLS, and the C# parser's `UnknownEvents` counter is
exactly the honest handling for a code this build does not speak yet. When an
emitter lands, its parser branch lands with it (the FFT results pair in this
round is the template).

## Finding 4 — FIXED (this round's own, found by its own tests): the parity fixture's bipolar wrap

**File:** `firmware/enf/tests/test_ffta_parity.c` (the round's own new file)

The pipeline fixture originally generated a **bipolar** ±0.7 V sine and pushed
it through the i16 wire law — but the R264 wire is **unipolar**
(`-32768 = 0 V`, `+32767 = VREF`): the negative half-cycle wrapped at `int16`
and aliased into large positives (RMS 2.08 V on a 0.7 V tone, A1 ≈ 2× the
truth). The twin batteries caught it (the pipeline-vs-direct pins refused to
pass), which is what they are for. The fixture now rides the 1.65 V rail like
the board does, and `remove_dc=1` lifts the rail back off inside the engine —
the DC-removal law maps the wire domain onto the signal domain exactly
(numpy-verified to 5e-16). Recorded here because it is the honest face of the
audit: the round's own new code shipped a wrap bug for one afternoon and the
twin caught it the same day.

## Finding 5 — removed in self-review: the unused `TryParse` overload

`EnfFftResults.TryParse(byte[], int)` (the 2-argument overload without the
`out` result) was written "for convenience" and called by nothing. Deleted
before ship — the audit applies to this round's own code first.

---

## The standing census (unchanged)

The R271 inventory's class census stands: **2 dead methods + 14 dead fields**
in twenty thousand lines (see docs/BUG_INVENTORY_R271.md for the anchored
list). Nothing in R280's sweep contradicts it; the findings above are
behavioral (code whose OUTPUT is discarded) rather than unreachable symbols,
which is exactly the class his «بهینه‌سازی‌هایی که اعمال نمی‌شوند» named.

**Verdicts:** Finding 1 FIXED · Finding 2 ALIVE (dispatch documented) ·
Finding 3 RESERVED (kept, named) · Finding 4 FIXED (the twin caught it) ·
Finding 5 REMOVED pre-ship.
