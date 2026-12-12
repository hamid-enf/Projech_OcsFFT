# Workbench reference review — evidence, not a 100-product claim

The user requested a deep review of 100 examples. This pass inspected the primary
pages below; the requested 100-example study is not complete. Search-result lists
and third-party comparison claims are not counted as tested applications. No
third-party artwork or trademarks have been copied into the renderer.

| Reference inspected | Observed documented pattern | Decision for this workbench |
|---|---|---|
| [Wokwi editor](https://docs.wokwi.com/guides/diagram-editor) | Direct dragging; click-to-click wires with intermediate points; Esc cancellation; black ground/red supply conventions; 2.54 mm grid | Direct board drag, hole-to-hole jumper drawing, optional bends, role colours, exact definition-driven pitch. User's right-orbit/Ctrl-left-zoom mapping takes precedence over Wokwi shortcuts. |
| [Tinkercad wiring](https://www.tinkercad.com/help-center/wiring) | Visible wire paths, bend nodes and selectable colour conventions | Inspectable coloured wires, not abstract graph lines. Independent jumpers have a selected inspector and real electrical deletion. Saved bend-handle dragging remains a gap. |
| [Fritzing gets the bends](https://blog.fritzing.org/2011/08/18/fritzing-gets-the-bends.html), read through the [official archive](https://blog.fritzing.org/category/fritzing-software/7/) | Bendable wires/legs, explicit control points, retained connections during supported moves | Board-local route anchors and persistent endpoint identities. Do not pretend that rigid-package snapping already implements flexible physical leads. |
| [Falstad directions](https://www.falstad.com/circuit-java/directions.html) | Contextual component information; integrated scope plots; distinct visual voltage/current encodings | Keep instrument displays within the workbench in later tasks. Do not confuse insulation colour with live voltage colour or fabricate instrument traces. |
| [Multisim product overview](https://www.ni.com/en/shop/electronic-test-instrumentation/application-software-for-electronic-test-and-instrumentation-category/what-is-multisim.html) | Interactive schematic environment paired with simulation | A visual edit must change the authoritative circuit model. The originally requested Multisim Live interactive-simulation URL redirected here, so its detailed trigger documentation is not claimed as fetched evidence. |

Physical reference also inspected: [SparkFun — Anatomy of a Breadboard](https://learn.sparkfun.com/tutorials/how-to-use-a-breadboard/anatomy-of-a-breadboard).
Its documented 2.54 mm pitch, separate contact banks, spring contacts, rail markings
and non-authoritative polarity labels informed the hole/contact/trench representation.
This is a hardware reference, not an additional laboratory application.

## Product decisions derived from the user's requirements, not source claims

- True procedural 3D, rather than textured 2D component photographs.
- Apertures, recessed wells and plastic/metal material separation for readable depth.
- One immutable mechanical definition drives rendering, contact lookup and snapping.
- Separate mechanical identity from camera pose and electrical net identity.
- Parameter inspectors always state units; resistance estimates carry provenance.
- Board moves do not invoke camera fit. Camera navigation does not mutate the circuit.
- Eight probe contacts per four-channel instrument must have explicit electrical
  grounding/isolation semantics when those tasks are implemented.

## Remaining research

A larger visual benchmark needs actual inspected screenshots/workflows, source URL,
access outcome, extracted interaction/material/layout observations, and licensing
notes for each candidate. Do not pad this document to 100 entries with unvisited URLs.
Actual WPF screenshots and Windows interaction results are also still required.


## Task4 instrument research — search excerpts only

The following were returned as search-result excerpts during the PSU design pass.
They were not fully downloaded/reviewed manuals and are NOT counted as additional
laboratory applications or completion of the requested 100-example study.

- Keysight, bench supply guide: https://www.keysight.com/blogs/en/tech/educ/2023/bench-power-supply
  — separate setpoints/readbacks, voltage and current settings, output protection.
- Keysight, CV/CC FAQ: https://docs.keysight.com/kkbopen/what-mode-is-my-power-supply-in-and-how-does-it-get-in-that-mode-620693452.html
  — load determines CV/CC crossover, not a decorative forced-mode toggle.
- Keysight, bench supply overview: https://www.keysight.com/fi/en/products/dc-power-supplies/bench-power-supplies.html
  — multiple independently controlled outputs; distinguish current limit from OCP shutdown.
- RIGOL DP900 quick guide: https://download.rigol.com/en/Manual/DC%20Power&Loads/DP900/DP900_QuickGuide_en.pdf
  — per-channel selection/on-off, all-output control, actual voltage/current and CV/CC status.
- RIGOL DP900 guide: https://www.rigol.com/dam/global/downloads/brochures/en/user-manual/dc-powers/DP900_UserGuide_en.pdf
  — isolated outputs, protection and reverse-current cautions. This instrument has
  THREE channels; our four-channel requirement comes from the user, not this reference.

Derived decisions: four independent floating outputs, explicit optional ground
bond, actual solver readbacks, honest CC voltage reduction, distinct latched OCP,
OVP and reset, and all-off. The virtual ranges/body are our design, not a claim of
vendor-equivalent accuracy, ripple, rated power, safety or bandwidth.
