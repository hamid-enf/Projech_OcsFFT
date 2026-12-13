# Exact-name part references: evidence and current limits

The lab palette now has a read-only **Exact part-number references / pin maps**
browser. This is separate from placeable `PartLibrary` solver templates.

## Imported identities

| Claimed manufacturer | Full ordering-code text | Source device/package | Current state |
|---|---|---|---|
| Microchip Technology | MCP6021T-E/OT | MCP6021 / T-E/OT / SOT23-5 | Secondary-CAD reference only |
| Texas Instruments | LM339PWR | LM339 / empty device suffix / TSSOP-14 | Secondary-CAD reference only |

These names are not independently manufacturer-verified orderable identities.
The first complete string is in the source deviceset description; the second is
in both its description and VALUE attribute. No manufacturer performance rating,
operating condition, internal transistor schematic or SPICE model was inferred.
Neither part can be placed or simulated by the current two-terminal contract.

## Actual source accessed

SparkFun Electronics, `SparkFun-IC-Amplifiers.lbr`, pinned revision:

https://github.com/sparkfun/SparkFun-Eagle-Libraries/blob/2354daeed58cd6bcfcb97f2669765dce8ef2aaf0/SparkFun-IC-Amplifiers.lbr

Retrieved source text SHA-256:
`5abb860dde8c2ba38951bf24ac06285062da79a27a23a43a7fbee139205d64b6`.

This is an identity digest of the retrieved native CAD bytes, not a signature,
manufacturer approval or a claim that the CAD itself is error-free. The source
file was retrieved at the pinned revision, XML-read and compared against the
curated manifest's pad coordinates/extents and complete gate/pin-to-pad maps.
This was source/data inspection, not an application or executable test run.

Source licensing states Creative Commons ShareAlike 4.0 International and links
to https://creativecommons.org/licenses/by-sa/4.0/ . Attribution: SparkFun
Electronics. Adaptations: selected numeric CAD geometry, source symbol endpoints,
and connection maps were extracted into a bounded JSON manifest; variable text,
polygons, rectangles on documentation layers and unrepresented CAD styles were
omitted. Derived reference data/drawings retain that attribution and CC BY-SA
4.0 notice. This notice does not change the project's independent code license.
Upstream also requests product-link notification when selling hardware using
its footprints. No email was sent and no user/workspace data was shared.

## What the graphics mean

- Layer-1 rectangles are PCB copper **lands**, not physical leads.
- Layer-21 lines/circles are placement artwork, not mechanical min/max limits.
- Layer-51 lines are documentation artwork, not verified body envelopes.
- Schematic gate wires and pin endpoints come from the same native library.
  Endpoint markers identify mapping; pin length styles/internal circuitry are
  not invented. Screen/SVG text and minimum stroke widths aid readability.
- Coordinates are millimetres; both WPF and SVG use one shared drawing model.
  Physical 3D height stays unavailable/null, never zero or a guessed extrusion.
- The LM339 source has a 0.05 mm Y offset between its left/right pad rows. It is
  preserved, visible in two-pad measurements and listed as requiring review.
  No symmetry/grid correction or mechanical tolerance acceptance was applied.

Selecting a pad highlights its package land and schematic endpoint without
changing circuit selection, connectivity, source settings or physical time.
Measurement A/B compares explicit existing source pads only. Reference A/B
comparison reports source pad/function differences without claiming substitution
or interchangeability, even if both parts have the same source-file digest.

## Required before a real part becomes a supported model

Readable primary manufacturer revision/pages; independently verified complete
ordering suffix; pinout cross-check; electrical tables and their operating
conditions/model coverage; mechanical min/nom/max body/lead dimensions and 3D
height; a supported electrical-model binding; numerical and owner validation.
These are missing, not implied by a precise-looking preview.

Some attempted PDF mirrors returned LFS pointers or a saved HTTP error rather
than a readable datasheet. They were NOT used as numeric/manufacturer evidence.
No such PDF, mirror archive or downloaded package is committed to the repository.

## Data and review exports

`OcsFFT.Core/Lab/Parts/ReferenceParts.json` is an embedded schema-v1 reference
manifest. Parsing is bounded, rejects unknown/duplicate JSON fields and explicit
unsupported rotations, and requires a complete one-to-one pad/symbol map. Loading
never fetches URLs, executes source content or installs a simulation model.

Reference ZIPs pin JSON, pad CSV, source review/release state, package/schematic
SVGs, attribution and optional explicit measurements/reference comparison before
the save picker. The combined bench owner-check bundle includes the library
boundary inventory, separate from its accepted electrical display observations.
No build, executable fixtures, Windows rendering check or owner pass was run.
