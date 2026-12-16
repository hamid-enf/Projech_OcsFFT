# Extended family package work — OPEN acceptance gate

## No unconditional confirmation

The requested all-family appearance and breadboard-functionality condition is
**not yet established**. The previous package patch is not retroactively declared
verified either. This document distinguishes authored code, executed portable
checks and tests that still require Windows. No blanket “standard”, hardware,
manufacturer, safety or full-stability certification is issued.

There are thirteen requested catalog family groups: Connectors, Diodes,
Inductors and magnetics, LEDs, Lamps and transducers, Optical isolation,
Regulators and power, Resistors, Sensors, Switches and relays, Thyristors and
protection, Timers and comparators, and Transistors. Dynamic owner-imported
source identities are not available to the built-in-catalog test process and
must be inspected in the owner's actual application separately.

## Concrete implemented changes

- Additional vendored KiCad body-only meshes: axial resistor, DO-41 diode,
  DO-35 glass diode, TO-92 body and TO-220 body. Individual notices and the
  repository-wide license boundary are preserved; source/hash manifest updated.
- Native axial resistor/diode bodies use imported meshes, while existing value
  bands, terminal builders and lead contact identities remain authoritative.
  The diode assets are rotated to put the cathode artwork at native pin two
  (+X), with a separate glass-body choice rather than a rectifier shell for all.
- Accepted resistor and axial-junction views use the same asset path as their
  initial artwork instead of reverting to a different simplified shape after a
  physical run. Main-scene and board-preview callers propagate actual diode
  definitions so glass selection survives that transition.
- Moulded semiconductor TO-92 / TO-220 body artwork is imported without vendor
  pins. Declared metal tabs, electrical tab identity and original terminal rods
  remain controlled by the original semiconductor package.
- Timer/comparator/general IC, independent optical-coupler and linear-pass
  regulator renderers use closed adapted CAD artwork. Historical cutaway flags
  do not reveal invented dies; numerical state/history reports are unchanged.
  Obsolete optical-coupler cutaway controls and visual claims were removed.
- Fixed missing `Enf.OcsFFT.Core.Lab.Analysis` import in the preceding
  `PackageAssetVisualTests` implementation. Source parsing alone had not detected
  this namespace dependency; that is one reason prior parsing was not a build.

This is **not** a claim that all connector, inductor, LED, lamp, sensor, switch
or thyristor artwork was replaced or visually approved. Those existing renderers
are included in the new per-entry contract battery; remaining visual review and
any resulting refinements stay open. A generic IC body must not masquerade as
any of those distinct package types just to claim family coverage.

## Per-entry executable coverage (authored, not run here)

`LibraryFamilyPackageTests` registers one App external case per requested family.
It enumerates every built-in `AnalogCatalog` row in that family, catches entry
exceptions separately to keep examining later entries, and checks:

- Actual library renderer output, finite mesh coordinates/indices/materials.
- Cardinal rotations, finite bounds and stable body height.
- Unchanged complete retained construction after drawing.
- Real `AnalogLibraryPlacement.Prepare` for retained parts, or native
  `BreadboardPlacementSearch` and `NativeProjectInsertion` for native parts.
- Seated results: all contacts, actual apertures/depth and saved terminal nodes.
- Unseated results: explicit notice and no invented hole contacts or wiring.
- Carrier/native construction and ordered pin identity retention.
- Document reopen preserving owner, pin-to-node and pin-to-hole identities.
- Atomic retained detach preserving authored logical nodes and original source.

**A safely refused or beside-board placement is not a seating pass.** In
particular, a moving mated connector needs a separately defined harness rather
than soldering moving and fixed terminals to an imaginary rigid DIP carrier.
These tests do not certify that every catalog member can physically enter every
breadboard. They do not certify circuit-law correctness, screenshots, picking,
mouse/keyboard workflows, all possible rotations or real hardware operation.
The existing Core Circuit Laboratory functional tests remain independently needed.

## Windows execution path

A standalone STA/WPF runner composes the real App package batteries and runs
the full Core Circuit Laboratory section without starting login/hardware/config:

```powershell
dotnet run --project tools/PackageAcceptanceRunner/PackageAcceptanceRunner.csproj -c Release
```

It writes `package-contract-results.json`, returns a failing process code for
failed tests, and explicitly labels manual visual/mouse/hardware acceptance as
not performed. `.github/workflows/package-contracts.yml` provides a read-only
Windows execution job and artifact upload; it never pushes a report branch.
No change to billing, payment methods or spending limits was made.

## Verified execution blocker

The prior CI run for `3a6c09a2` did not start any Windows build steps:
https://github.com/hamid-enf/Projech_OcsFFT/actions/runs/49844783969

The Windows check annotation reports:

> The job was not started because recent account payments have failed or your
> spending limit needs to be increased. Please check the 'Billing & plans'
> section in your settings

This is evidence of a runner-account blocker, not evidence of build success or
a compiler failure. The local environment remains Linux without a .NET SDK or
WPF runtime. The owner must restore Actions runner availability or execute the
Windows runner locally before execution results can be obtained.

## Executed portable checks

- Package asset data/reproducibility/license tests: 13 pass.
- New family wiring/runner/polarity source tests: 8 pass.
- Existing laboratory access source tests: 8 pass.
- Existing namespace-checker unit tests: 4 pass.
- Changed C# syntax parsing and scoped Git whitespace checks pass.
- Whole-repository heuristic namespace scan reports 16 findings, none in the
  edited files. They were not represented as a successful build or silently
  edited outside this task. The full static battery command exceeded its local
  time budget; no full-static-battery pass is claimed.

CAD assets, license texts, generated manifests and this report do not count as
new authored code toward any 3000-useful-line increment. This checkpoint does
not satisfy that increment or close the user's acceptance condition.
