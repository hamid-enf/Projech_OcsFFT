# Tone and DAC helper shape contracts — R282.510

The actual `SignalGenerator` zero-phase triangle begins at −1 and rises, whereas the public, historical `DacClock.GenerateShape(Triangle, ...)` helper begins at +1 and falls. Both conventions remain unchanged to avoid silently inverting existing outputs. A direct source census finds no `DacClock.GenerateShape(` call outside `SelfTest` **in this checkout**; it does not exclude reflection or external consumers, and it is not a hardware test. Signal Lab's point-sampled square/triangle/saw are explicitly labelled as not band-limited. The square-duty tooltip warns of DC and sample-grid placement. No anti-aliasing, compensation or physical phase alignment is implemented.

The independent synthetic probe checks 16 sampled points and both triangle phases, the DC of an asymmetric square, and a direct DFT: a 20 Hz square sampled at 64 Hz has a 4 Hz component (~0.318 amplitude in the example), while a bin-centred sine control does not. This demonstrates a discrete-time artifact, not the actual DAC's output, ZOH response or spectrum. XAML/source guard mutations and the direct-call census are structural, not WPF execution.

After compiling Core as described in the [sweep probe](../SignalSweepProbe/README.md):

```bash
R="$HOME/.cache/ocsfft-lab-tools"; O="$HOME/sessionwork/sweep-example"
D="$R/sdk/dotnet"; C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"; RT="$R/sdk/shared/Microsoft.NETCore.App/3.1.2"
python3 tools/SignalShapeContractProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O-core" --out "$O-shape"
python3 tools/SignalShapeContractProbe/test_wiring.py
```
