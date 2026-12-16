# Imported exterior artwork — verification checkpoint

## Requested scope

- Three-stage instrumentation amplifier.
- Analog signal multiplexer and analog track-and-hold.
- Capacitor package artwork, retaining physical bodies and compatible carriers.
- Preserve native and adapter placement options and real terminal identities.
- Cells and Energy artwork was not changed; the request described it as good.

## Implementation

Six vendored KiCad bodies are embedded as offline OBJ resources: moulded IC,
radial can, axial can, ceramic disc, film box and tantalum bead. Source VRML,
source license headers, full license texts, adaptation notice and a hash manifest
are retained under `OcsFFT.App/Resources/Packages`. See `NOTICE.md` there for
individual GPL-with-exception versus CC-BY-SA-with-exception terms.

The deterministic converter strips protruding vendor leads, preserves metal
surfaces inside the body envelope (including the can lid), centres and normalizes
the body, and rotates the DIP notch to the retained pin-one end. Runtime loading
accepts only a bounded embedded OBJ subset, forbids external materials/files,
validates indices/finite coordinates, creates explicit normals and freezes the
source mesh cache. No network or CAD conversion is used by the running app.

Imported bodies are fitted to the existing independent package dimensions, not
vice versa. This is adapted generic artwork, NOT manufacturer-specific package
or terminal data. The mux remains ten-terminal, track/hold six-terminal, and
three-stage amplifier eight-terminal. Their retained model and actual pin rods,
terminal hit targets, routing and seating still use the original domain data.
The three renderers always return a closed exterior, including when an old
cutaway flag is supplied. Obsolete cutaway UI promises were removed; numerical
stage/gate/thermal/storage reports remain available.

Capacitors use footprint-driven body selection and unchanged shell/carrier
sizes. Finish tint does not recolour the metal lid or rubber base. Nonpolarized
can-like bodies do not inherit a negative stripe merely from their CAD shape.
Tantalum gets a positive marking at pin one (-X); electrolytic negative markings
stay at pin two (+X). Internal foil, plates, oxide and layers are not rendered.

The existing detailed moulded artwork for the other ICs is unchanged: the new
`CreateCad` path is used only by the three requested IC renderers. Both library
and whole-board preview paths now wrap retained carrier parts with the same
adapter visualization as the main scene, instead of silently omitting it.

## Evidence actually obtained here

Linux workspace, no .NET SDK and no WPF runtime:

- `python tools/test_package_assets.py`: **13 portable checks pass**. Includes
  deterministic conversion/hash verification, mesh budgets, valid triangles,
  normalized bounds, many transformed envelopes, vendor-lead exclusion,
  embedded resource declarations, native/carrier preview routing, polarity
  source guards, and license preservation.
- `python tools/test_lab_user_access.py`: **8 source regression checks pass**.
- Changed C# files parse using tree-sitter. **Parsing is not compilation.**
- Git whitespace validation preserves the bytes of vendored CAD/license files
  through narrowly scoped whitespace attributes.
- Simulation engine, native placement policies, short-consent guards and
  electrical acceptance tolerances were not edited.

The user's preceding Windows result was **344961 passed / 0 failed**, before
this CAD patch. Seven external cases were skipped in that reported filtered
run; that count alone does not identify which tests ran or were excluded.
It is NOT runtime evidence for the newly added code.

## New Windows/App regression suite (authored; NOT EXECUTED here)

Registered under Circuit Laboratory:
`Embedded body-only CAD envelopes and terminal identity`.

The App suite checks actual embedded-resource loading, mesh/material immutability,
finite face normals, exact scaled dimensions, quarter-turn envelopes, invalid
OBJ refusal, invariant locale parsing, independent instance scale/tint,
closed-exterior policy, native/carrier terminal preservation, and all capacitor
library body dimensions. It also seats the three adapted families through the
real all-terminal seating API using independent actual board strips, checks
aperture/depth validity and existing net preservation, draws the seated package,
and verifies project reopen. It does not execute a new simulation or replace the
existing component-law functional batteries.

## Mandatory acceptance still outstanding

**No completion or full-stability certificate is issued at this checkpoint.**

1. Windows/.NET 10 Release build and App self-test, including the new named suite.
2. Visual inspection of all requested library entries in the actual WPF viewport
   (front/top/isometric, normal and high DPI); check text legibility, notch and
   polarity placement, body/lead joins, light response and picking performance.
3. Native-compatible placement and adapter placement, drag/drop, rotation,
   real pin/hole wiring, invalid placement rollback, deliberate-short review,
   save/reopen and document Undo/Redo in the actual UI.
4. Confirm the existing amplifier, mux, track/hold and capacitor functional
   tests remain green on the rebuilt application. Core numerical success alone
   does not establish graphical acceptance.
5. Independently count useful authored code if this is included in a requested
   3000-line increment. The current patch contains 736 gross additions in code
   and project files before this documentation; that is not 3000 useful lines.
   CAD data, source models, licenses and generated manifest are never code LOC.

Until those checks are complete, these changes are an implementation candidate
awaiting acceptance, not the user's requested unconditional confirmation.
