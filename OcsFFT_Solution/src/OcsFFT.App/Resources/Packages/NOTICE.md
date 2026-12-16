# Body-only CAD artwork attribution and integration boundary

These are adapted meshes from **KiCad/kicad-packages3D**, retrieved through the
GitHub API on 2026-12-06. Upstream revision observed at retrieval:
`b8b3cfdfad88ba66f21002b3de51dc6f7d55ba5a`.

Upstream: https://github.com/KiCad/kicad-packages3D

Source files, their original copyright and license notices, and the repository
library license are retained in `Source/`. The DIP, radial can, disc, film box and tantalum VRML files carry
**GPL version 3 or later with the design-embedding exception printed in their
headers**. The axial can carries **CC-BY-SA 4.0 with KiCad's design exception**.
`Source/COPYING3` contains the GPLv3 text and `Source/CC-BY-SA-4.0.txt` contains
the Creative Commons legal code. KiCad's repository-wide
library notice is additionally retained as `Source/LICENSE-KiCad.md`; do not
strip or silently replace the individual file notices. The adapted OBJ meshes
retain those source license terms and the printed exception. This exception is
extended to our body-only adaptations. No license change to application code is
asserted by this notice. Source copyright statements are preserved verbatim,
including the upstream DIP file's placeholder author text.

| Adapted asset | Original source in upstream |
|---|---|
| axial-resistor.obj | Resistor_THT.3dshapes/R_Axial_DIN0207_L6.3mm_D2.5mm_P10.16mm_Horizontal.wrl |
| axial-glass-diode.obj | Diode_THT.3dshapes/D_DO-35_SOD27_P10.16mm_Horizontal.wrl |
| axial-diode.obj | Diode_THT.3dshapes/D_DO-41_SOD81_P10.16mm_Horizontal.wrl |
| to92-body.obj | Package_TO_SOT_THT.3dshapes/TO-92_Inline.wrl |
| to220-body.obj | Package_TO_SOT_THT.3dshapes/TO-220-3_Vertical.wrl |
| dip-body.obj | Package_DIP.3dshapes/DIP-8_W7.62mm.wrl |
| radial-can.obj | Capacitor_THT.3dshapes/CP_Radial_D5.0mm_P2.50mm.wrl |
| axial-can.obj | Capacitor_THT.3dshapes/CP_Axial_L10.0mm_D4.5mm_P15.00mm_Horizontal.wrl |
| coated-disc.obj | Capacitor_THT.3dshapes/C_Disc_D5.0mm_W2.5mm_P2.50mm.wrl |
| tantalum-bead.obj | Capacitor_THT.3dshapes/CP_Radial_Tantal_D4.5mm_P2.50mm.wrl |
| film-box.obj | Capacitor_THT.3dshapes/C_Rect_L7.0mm_W2.5mm_P5.00mm.wrl |

Adaptations: extract triangulated opaque body face sets; remove protruding
vendor terminals; preserve metal surfaces wholly inside the body envelope;
normalize the cosmetic body to a centred unit envelope; rotate DIP artwork so
the notch is at -X, consistent with the retained educational pin-one corner.
A deterministic converter lives at `tools/build_package_assets.py` and the
manifest records original and adapted SHA-256 hashes and triangle budgets.

## Not a manufacturer CAD or pinout claim

The application fits each body-only mesh to its **existing document envelope**.
The educational 8-, 10- and 6-terminal packages retain their own independent
pin order, dimensions and terminal locations. Sharing a moulded body artwork
does not identify a commercial part, change the number of terminals or assert
that its package is a manufacturer's DIP-8. The source pins are deliberately
not imported. Carrier leads, native leads, terminal picking, connectivity,
short-consent logic and physics remain document-owned.

Assets are embedded at build time, cached frozen and reused offline. The app
does not fetch third-party files, run conversion tools or open network URLs at
runtime. This artwork provides no electrical, clearance or safety certificate.

## Extended-family assets

The axial resistor file carries CC-BY-SA 4.0 with the KiCad design exception.
The DO-35, DO-41, TO-92 and TO-220 source files contain no per-file copyright/license
header; their repository-wide library license (`Source/LICENSE-KiCad.md`,
CC-BY-SA 4.0 with the KiCad design exception) applies. The original absence of
per-file notices has not been replaced with an invented author or GPL grant.
All five are adapted under those source terms, not under the DIP's GPL terms.
The additional source files were retrieved on 2026-12-06 from the same upstream
repository; their individual SHA-256 digests are recorded in `manifest.json`.
The diode artwork is rotated 180 degrees around Z so its cathode band matches
the retained +X / pin-two convention. Its original source terminals are removed.
TO-220 artwork here supplies the body only: the declared tab, terminal mapping
and lead shapes remain owned by the semiconductor package model.
