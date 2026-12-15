# Circuit Lab: temporary analog focus

## Scope

`CircuitLabScope` retains implementations and serialized models, but defers Circuit Lab converter/protocol/digital-pot/differential-link execution. Deferred whole self-test cases remain registered and increment skip counters, not pass counters. Mixed functional/general-IC/assembly/track-hold cases filter the deferred portions and retain analog portions. Mixed switched-power and whole package-coverage cases are conservatively deferred for now. This is not removal of digital acquisition, oscilloscope trigger, decoder, or instrument infrastructure tests elsewhere in OcsFFT.

Analog-only filtering applies to functional design choices, physical recipe choices, the physical construction catalog, physical assembly solves, and main-project physical-analysis entry. Existing model implementations and saved records remain in the repository. No digital readiness claim follows from analog checks.

## Selection and workflow

- Fixed source templates are omitted from the normal palette and supported-library snapshot; source definitions remain intact for saved circuits and internal use. Bench instruments remain the normal source workflow.
- The detailed browser has family/subgroup navigation; resistor technologies stay under Resistors and LED variants under LEDs. Taxonomy does not alter model identity or physics.
- Plain searches require all whitespace-separated words, in any order; structured discovery syntax remains separate. Search exports include the family/subgroup filter.
- The main palette has a family selector and multiword search. The advanced physical construction editor is moved into Advanced and labelled as optional, not the ordinary placement route.
- Physical editor and viewport text/backgrounds use application theme resources. This is a source-level contrast correction, not rendered visual certification.

## Diode and mesh correction

Junction parameters are validated as fields change and revalidated on acceptance. Numeric I(V) sampling is optional and cannot become a prerequisite because a preview range fails. Existing model constructors and parameter provenance remain in use.

The concrete frozen-collection mutation found in source is `LedCathodeFlange`: `CylinderZ` freezes its mesh before returning, while the cathode-flat deformation subsequently assigns Positions. The flange now deep-clones that mesh before deformation. Existing shared/frozen geometry is not globally unfrozen or made mutable.

## Verification boundary

Source-only C# grammar inspection: 24 changed/new C# files, no grammar errors. Changed XAML parsed as XML. `git diff --check` clean at inspection time. Referenced enum/property names inspected in source. These checks are not a compilation or semantic guarantee.

Build, tests, CI, runtime, and tools/static_checks.py: **NotRun**, per owner restriction. Placement, theme rendering, solver behavior, and saved-project round trips still require owner execution. No measured performance improvement or release qualification is claimed.
