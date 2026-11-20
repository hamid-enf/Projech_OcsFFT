# R701 — his three load/scale questions, answered against the datasheet

Short answers first, the reasoning after. Nothing here is measured on a bench yet;
the numbers come from ST `DS12110` (STM32H743) Table 89, "DAC electrical
characteristics", and from the R701 sheets.

## 1. Is 10 kΩ on the buffer-ON DAC output enough, with no external supply?

**Yes.** The buffer-ON row of Table 89 is specified for `R_L ≥ 5 kΩ` and
`C_L ≤ 50 pF`, output range `0.2 V … V_REF+ − 0.2 V`, characterised at 1 MSPS.
10 kΩ is twice the guaranteed minimum, and at 3.3 V it draws only 0.33 mA —
far inside what the pin can deliver. No external supply, no follower, no
"voltage raising" is needed.

Two honest caveats:

* the **50 pF** is the real limit, not the resistor. A 1 m coax or a breadboard
  run is already ≈ 100 pF, and that is what makes the buffer ring/slew-slow.
  Keep the wire short or add 100 Ω in series at the pin.
* the output range loses ≈ 0.2 V at each rail, so a "0 … 3.3 V" table is really
  0.2 … 3.1 V at the pin.

## 2. If 50 V is applied to the output, is the pin clamped to the Vpp the DAC can drive?

**No — and this is the important one.** The DAC output is a *source*, not a
clamp. Nothing inside the chip holds the pin at the DAC's own output value when
an external source pushes it. What conducts is the pad's ESD structure:
the upper diode forward-biases at ≈ `VDD + 0.3 V`, the lower at ≈ `VSS − 0.3 V`,
and the current is limited only by the impedance of whatever is driving it — a
50 V supply through a few ohms is tens of amps into a structure rated for a few
milliamps. The pin dies.

So: **any** outside connection to a DAC pin has to come back through a series
resistor and a clamp, sized for the worst voltage that can appear. The R701 external sheet's 49.9 Ω + BAT54S + SMAJ15CA + PTC
**does not protect against a continuous 50 V back-feed**: it initially permits
about 1 A. Do not wire that drawing as a 50 V-rated output. A 50 V-class
*high-impedance sensing* input may use ≥47 kΩ and a clamp rated for its actual
fault duration (about 1 mA at 50 V); that series value cannot drive a 10 kΩ
output load. A continuously back-feed-tolerant *output* requires a separately
engineered, current-limited output stage and verified safe-operating-area,
clamp energy, rail-injection and thermal calculations.

## 3. Do `R_DAC ≈ 13 kΩ` and the buffer impedance count in the RC — and must they be subtracted?

They count. **Add them to the load; never subtract them.**

* **Buffer ON:** the pin is driven by a closed-loop buffer, so its output
  impedance is low (tens to a few hundred ohms, not 13 kΩ). The load divider is
  therefore negligible, but the settling time still grows with the load:
  `τ ≈ (R_out + R_L) · (C_L + C_stray)`. That is why the datasheet quotes the
  settling time *at a stated load* rather than "for all loads".
* **Buffer OFF:** the pin is the R-2R ladder itself, with `R_DAC ≈ 13 kΩ` in
  series and a range of `0 … V_REF+` (no 0.2 V headroom). Then

  ```
  V_pin = V_ladder · R_L / (R_DAC + R_L)
  ```

  With a 10 kΩ load that is `10/(13+10) = 0.435` — a 3.3 V code reads **1.44 V**
  at the pin. That is not a small correction, it is a completely different
  scale, and it is exactly the kind of "the reading is wrong" that looks like a
  firmware bug. Settling is `(R_DAC + R_L) · C`, i.e. 23 kΩ × C, which is why
  the buffer-off path needs 1.7 µs typ / 2 µs max to settle.

Practical rule for this board: **buffer ON for anything that leaves the
connector; buffer OFF only into an op-amp input** (≥ 1 MΩ, no capacitive load),
and then the 13 kΩ is irrelevant because it sees 13 kΩ + 1 MΩ.

## 4. How the "emoji" waveforms (heart, etc.) are actually made

They are **not** a function of time. They are *parametric*: both coordinates are
functions of a shared parameter `t`, and the scope plots one against the other —
`X(t)` on the horizontal axis, `Y(t)` on the vertical, in **XY / Lissajous
mode** instead of the usual time sweep. A heart is the textbook example:

```
x(t) = 16 · sin³t
y(t) = 13·cos t − 5·cos 2t − 2·cos 3t − cos 4t        t = 0 … 2π
```

Sampled at, say, 512 points and played out of **two DAC channels at the same
clock**, channel A carrying `x` and channel B carrying `y`, the beam traces a
closed heart. Nothing about it is "drawn" by the scope: the scope only deflects
X with A and Y with B, and the curve is the path of the beam.

Consequences worth knowing:

* the two tables must share one sample clock and restart together; a phase
  offset between A and B skews the curve (a heart becomes a loop, a circle
  becomes an ellipse — the Lissajous effect).
* sample rate sets smoothness, not shape. 256…1024 points is plenty; the
  editor's table length (4096) is more than enough.
* closed vs open figures: `t` over `2π` closes on itself, so the trigger can sit
  anywhere — XY mode does not need a trigger at all, which is why it is stable.
* any shape works the same way: a set of parametric segments, Bézier paths
  flattened into points, or an imported point list. A logo is just more points.

Where to do it in this app: the Waveform Editor's two channels feed the two DAC
outputs, and Signal Lab already has the XY view (`AO1` on X, `AO2` on Y — the
`_xyMode` path, R218/SL-3). Put `x` in channel A, `y` in channel B, send both,
switch the view to XY, and the heart appears.
