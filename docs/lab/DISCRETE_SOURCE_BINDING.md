# Per-instance discrete source binding

Status: implemented source integration, **not build/runtime verified**. No newly
manufacturer-qualified ordering code is bundled. This is not a substitute for
reviewing a primary datasheet, license and supported model physics.

## What the integration changes

The R/C/L/diode/LED picker can open an owner-controlled exact-number source
shelf. A source definition binds commercial identity assertions, separate
electrical/mechanical receipts, an existing supported solver/package family,
explicit numeric coefficients and actual dimensions. Selecting it skips the
generic coefficient editor for initial placement. Editing it later keeps the
source context but labels differing numeric values/laws MODIFIED.

The session shelf groups by family and filters manufacturer, exact ordering
number, technology and package. Imports are atomic and bounded. An identical
canonical definition is idempotent; conflicting definitions of one exact
manufacturer/ordering identity require explicit session removal first. Session
removal does not mutate placed instances. A batch duplicate is rejected even
when its duplicate text is identical.

Each placed instance owns its immutable definition record. Project schema 27
stores this under `values.<owner>.discreteSource`. Legacy documents acquire no
source claim. The source record's base and ordered pin contract are checked on
save/load, including unseated parts. Placement search, overlap checks, seating
validation, board assembly movement, rendered body/lead endpoints, wire/cable
endpoints and accepted electrical glyph paths resolve the same instance-bound
footprint. Geometry does not establish connectivity.

The placed-source audit lists identity and definition hash, changed electrical
models, absent placements, one-pin seating and conflicting same-number source
revisions. Full receipts include per-parameter min/typ/max comparisons and law
presence changes. CSV exports neutralize spreadsheet formula prefixes. Project
assertions may be explicitly adopted into the session shelf without inheriting
any document-authentication claim.

## Evidence boundaries

Every imported coefficient has `UserDefined` provenance. The document URL,
SHA-256, locator and permission are owner assertions. Optional local document
inspection checks actual bytes against that digest, rejects Git LFS pointers
as evidence even if their digest matches, and reports a PDF header only as a
header (not PDF validation). Nothing is fetched or uploaded. Byte-check status
and local file paths are deliberately not saved into project/shelf JSON.
Matching a digest is not proof of authorship, licensing, correct transcription,
model validity, manufacturer endorsement or applicability to an exact suffix.

An explicit logarithmic impedance preview evaluates only the imported nominal
supported R/C/L equivalent, with owner-entered positive bounds and 33 points.
The 1 GHz numerical ceiling is not a physical bandwidth claim. Diodes and
thermal/ambient/nonlinear laws are rejected by this linear preview rather than
silently approximated. Preview tables do not drive current/voltage animation.

## Schema 1 definition shape

All fields are mandatory. Unknown/duplicate fields are rejected. SI numeric
values must be JSON numbers, not suffix strings. The following is **synthetic
format documentation only**, not a real part and not a reviewed source:

```json
{
  "schemaVersion": 1,
  "manufacturer": "SYNTHETIC FORMAT EXAMPLE ONLY",
  "partNumber": "NOT-A-COMMERCIAL-PART",
  "baseDefinition": "resistor.metal-film",
  "technology": "Synthetic axial resistor",
  "conditions": "Example syntax only; no physical validity asserted",
  "limitations": "Not commercial data; do not attribute to a manufacturer",
  "revision": "example-1",
  "permission": "Synthetic text only",
  "electricalSource": {
    "url": "https://example.invalid/electrical",
    "sha256": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
    "locator": "Synthetic placeholder; replace with original document locator"
  },
  "mechanicalSource": {
    "url": "https://example.invalid/mechanical",
    "sha256": "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
    "locator": "Synthetic placeholder; replace with original mechanical drawing locator"
  },
  "geometry": {
    "package": "SYNTHETIC-AXIAL",
    "style": "Axial",
    "bodyLengthMm": 6,
    "bodyWidthMm": 2,
    "bodyHeightMm": 2,
    "placementPitchMm": 10.416,
    "leadDiameterMm": 0.5
  },
  "electrical": {
    "minimum": 1000,
    "nominal": 1000,
    "maximum": 1000,
    "unit": "ohm",
    "emission": 0,
    "seriesResistance": 0,
    "passiveCoefficients": {
      "seriesR": 0,
      "seriesL": 0,
      "parallelC": 0,
      "parallelR": 0,
      "absorptionR": 0,
      "absorptionC": 0,
      "tcr": 0
    },
    "leakageAcrossPrimary": false
  }
}
```

Use an existing base definition with its exact supported style. Primary units
are `ohm`, `F`, `H`, or diode `A`. R/C/L unused junction fields are explicitly
zero. A diode requires positive emission and nonnegative series resistance,
all passive coefficients zero and no inner leakage. Its supported model is
forward Shockley plus Rs, not breakdown, recovery, charge or calibrated light.
A source binding does not add physics that the selected base cannot solve.

Passive coefficients are series R/L, terminal parallel C/R, capacitor-only
series absorption R/C across primary, and resistor-only TCR. Zero shunt R means
absent branch, not a short. `leakageAcrossPrimary` is capacitor-only. Explicit
minimum/nominal/maximum are extraction bounds, not inferred operating ratings.
Dimensions are nominal positive millimetres within the renderer budget. Axial
pitch must clear the body; radial supported shapes have additional declared
renderer constraints. Unknown formed leads, ellipsoids, tolerance envelopes,
markings and rated wattages are not invented. Unsupported physical seating is
refused, not moved to a nearby invented pitch.

A shelf document is `{ "shelfVersion": 1, "definitions": [ ... ] }`. At most
256 exact identities, 64 Ki characters per definition, 4 Mi characters per
shelf, depth limits and bounded original-document byte inspection apply.

## Source-only inspection / remaining acceptance

New self-test cases are registered for owner execution, not run by the agent.
Source parsing/member scans are not compilation or runtime evidence. Exact
manufacturer qualification, full toleranced package graphics, model-condition
coverage, independent-clock fidelity and whole-lab balanced acceptance remain
open. This work is an integration layer and must not be reported as a completed
manufacturer library or as readiness to test the entire lab.
