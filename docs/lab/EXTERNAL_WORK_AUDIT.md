# External work audit

Reviewed baseline: da0f2ba, branch arena/53376ff1-projech-ocsfft.

## Direction retained

The external work extends the existing Core graph/solver rather than replacing it:
project schema v6 stores routed wires; board instances own immutable geometry
and electrical profiles; seat maps feed contact/copper resistance elements;
the WPF Viewport3D renders the multi-board workspace with appearance controls,
physical parts and routed wires. Earlier editor and AC fixes remain ancestors.

## Confirmed defects corrected

- Single-frequency input was never read. An explicit action now calls Core
  AtFrequency using the chosen measurement/ground nets and probe loading.
- Palette placement enumerated only standard-board coordinates. It now searches
  the selected definition's holes and validates against that definition.
- Drag snapping also used the standard definition; it now uses the target board.
- Placement envelope bounds were hard-coded to the standard board dimensions.
- AC sweep results incorrectly claimed v(mid)/1 V regardless of the chosen net
  and configured source amplitude. Labels now identify actual voltage and nets.
- Positive infinity passed the AC frequency guard; Core now rejects it before
  matrix assembly. Added registered AC regression assertions for resonance,
  a changed frequency against analytic impedance, and invalid inputs.

## Verification boundary

No compilation, CI, or static_checks.py was run. Structural scan: 948 files
balanced. Value/null checker: zero findings (380 known value types).
Individual earlier namespace/type/void/literal/assignment/reachability scans
reported no findings. These are static evidence, not proof of a successful build.
New C# regression assertions are added but not executed here.

WPF visual appearance, pointer hit testing, and interactive behavior still need
Windows execution. No claim of rendered visual acceptance is made. The physics
completeness register remains planned; a resistive breadboard network must not
be described as a complete high-frequency parasitic model.
