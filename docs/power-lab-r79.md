# Power Lab — Round 79: thermistor / opto-physics / scope-popup audit

Branch: arena/f63e114d-projech-ocsfft
Scope: three owner-requested audits before the joint test pass.
Catalog: **196 parts / 33 regulator rows** (unchanged). Suite:
**789/0** expected (owner-run).

## 1. Thermistors — already present and tested (owner was unsure)

PowerLab has **three** thermistor parts, all defaulted and library-
documented, with engine laws shared via `ResEffectiveOhm` (one math
for stamp, commit and readback):

| part | law | defaults |
|------|-----|----------|
| `ntc-ntcle100e3103` | NTC beta: R = R25·exp(B·(1/T − 1/298.15)) | 10 kΩ ±5 %, B25/85 3977 K, Ptot 0.5 W, DO-35 bead |
| `ptc-mf-r050` | polymer knee: flat R25 below Ts, exp knee above | R25 0.79 Ω (Ihold 0.50 A / Itrip 1.00 A), Ts 60 °C, k 0.184/°C |
| `ptc-mf-r110` | same polymer law | R25 0.185 Ω (Ihold 1.10 A / Itrip 2.20 A) |

The beta law reproduces the published 85 °C point exactly (1070 Ω)
and −1.2 % at 50 °C (documented beta-vs-table gap); the R/T table
ance of the NTC is what the self-test pins (25/50/85 °C points,
plus a 100 V cook test, plus the hot-NTC burn-law test). The PTC
knee is calibrated so the MF-R050 holds at its Ihold current
(≈36 °C, below Ts) and limits at a 1 V trip fixture (≈64 °C, above
Ts) — the part current-limits instead of burning, which is how a
PPTC behaves. All three self-heat through the shared resistor
body-law (rating-scaled Rθ, 2…120 s τ), so an in-circuit thermistor
runs at its own temperature, not ambient.

No new parts added — adding a second NTC rank would duplicate, not
extend, what the catalog has. If a specific gap is wanted (e.g. an
NTC **inrush** limiter like the 5D-11/SL32 class, R25 a few ohms),
say so and it lands next round.

Checks that exist and should pass unchanged: NtcPartsBehave()
(defaults, three R/T points, cook test), the hot-NTC burn test
(30 V safe at 25 °C, fatal at 85 °C), the PTC hold/trip tests
(Ihold passes, trip engages ≈64 °C), the catalog asserts.

## 2. Optocoupler physics — two fixes, rest verified

Kept from R77 (verified sound, unchanged): exponential LED
companion (Is 1e-13, n=2, Vf ≈ 1.31 V @ 10 mA, inside the PC817's
1.2–1.4 V window); CTR-controlled output sink with a 0.3 V
saturation knee (soft high-conductance source above, ohmic line
through origin below); 50 mA LED abs-max burn on the sustained-
10 ms law; burned ⇒ 1e-9 leak both pairs; CTR defaults 1.0
(editable for the 50–600 % rank spread); ComponentVoltageV reads
Vce; DeviceDebug prints `vled= if= vce= ic=`.

Two defects found and fixed this round (forward behaviour at the
bench operating points is bit-identical — the RG-T / RG-S fixtures
drive the LED at ≈1.26 V, deep inside the normal region):

- **Unconditioned exponent cap.** The LED clamp used a fixed
  2.5 V cap, giving iled ≈ 1e8 A and g ≈ 2.3e9 S at the clamp.
  The companion now uses the diode-law conditioning: `xcap =
  ln(1e6/Is)`, `vcap = xcap·nv` ≈ 2.26 V, the same
  `exp(ln(1e6/Is)/nv)` class every stamped junction here uses.
- **No reverse breakdown.** The LED now breaks down piecewise-
  linearly past the PC817's 6 V reverse abs-max (5 Ω dynamic,
  same law as StampDiode's bv region). Reverse-abusing the part
  now current-limits and burns on the sustained 50 mA law instead
  of silently leaking 1e-13 — an honest failure, like every
  abs-max in this engine.

Documented simplifications (not fixed, deliberate): CTR is flat
(the datasheet's fall at <0.1 mA Iled and at saturation is not
modelled); Vce abs-max (35 V) is not enforced; switching time
(ton/toff ≈ 3–4 µs) is ideal — the engine models DC regulation,
not the phototransistor's charge storage.

## 3. Oscilloscope popup — verified sound

`PowerLabScopePopupView` (round-29/34/43): floating 3-channel
mirror over the sheet, no settings, per-column min/max extrema
rendering (round-43 fix — no strided-polyline aliasing at high
session rates), ~60 Hz render throttle with a single trailing
Background-priority render, SMART auto window (~4 periods snapped
up the 1-2-5 ladder, 1–50 ms, dwell-guarded), shared 1-2-5
autoscale, AC/DC/GND front ends inherited via the shared latch,
CH1/2/3 palette. The feed appends on the worker thread; a CLONE
crossing BeginInvoke feeds the UI thread, guarded by the
`Visibility == Visible` re-check (safe after close); `_popupVisible`
is volatile; chrome (toggle, ✕, title drag, corner-grip resize with
260×160 floor and canvas clamp) is properly wired in the XAML.

`PowerLabScopeSource`: bench rings with overflow drop counting
(SIMTICK drop=), consumer-count discipline (one drain cursor;
PeekLast for second observers), session-rate apply refused-by-name
outside 1 kHz–100 MS/s, 20 kS/s default grid. Feed clones the hub
chunk into the popup; the main scope keeps its own path —
`PowerLabPlanarFeed.ScopeCitizenActive` suppresses the ring write
in citizen mode so drop= stays truthful.

No code changes to the popup this round — it is consistent,
threaded correctly for WPF, and already carries the round-43
rendering fix. Known honest limits: 2 s ring depth, popup shows
50 ms rolling window, DC-coupled flat traces don't auto-window
(kept at the previous ladder rung by design).

## Test-status

Nothing here was run — no dotnet in this sandbox; the owner's
Windows build + self-test is the gate. Expected **789/0**:
the two engine changes are forward-identical at bench operating
points (RG-T / RG-S keep their windows), the popup is untouched,
and no test was added or modified.
