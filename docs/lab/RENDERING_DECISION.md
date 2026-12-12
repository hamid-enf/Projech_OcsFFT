# Rendering decision — true 3D, WPF `Viewport3D`, no dependencies

**Status:** binding, 2026-12-06. Supersedes audit D1 and architecture §7.
**Owner order:** *"اون چیزای گرافیکی که قبلا داری، اونا چیزای مزخرفن. اینجا باید تک تک چیزها، قطعات،
بردبورد، هر چیزی واقعا باید سه‌بعدی باشه، یک فضا کاملا سه‌بعدی."*

The laboratory workbench is a **true 3D scene**. Every component, the breadboard, the
wires, the instruments and the probes are 3D objects in one perspective space, with a
camera you orbit, a light rig that moves with the scene, and objects you click.

This file is the specification. It exists so a later agent does not re-open the choice
and so nobody builds a second, incompatible scene.

---

## 1. Why this technology, in one paragraph

WPF ships a complete retained-mode 3D pipeline: `Viewport3D`, `PerspectiveCamera`,
`MeshGeometry3D`, `ModelVisual3D`, `DiffuseMaterial`, `SpecularMaterial`,
`DirectionalLight`, `AmbientLight`, hit-testing through
`VisualTreeHelper.HitTest` with `RayMeshGeometry3DHitTestResult`. It is GPU-accelerated
through Direct3D, it has zero external dependencies, and **it is already in production
in this repository** — `Robotics/WpfRobotRenderers.cs` renders a 6-DOF workcell with a
real perspective camera (line 264) and a real light rig (lines 323-324). A third-party
renderer cannot even be restored from the agent sandbox (nuget.org is unreachable), so
adding one means shipping a dependency nobody verified — unacceptable in a build that
claims 99.99 % fidelity.

`Native3DSceneViewport.cs` (the CPU rasteriser) is **not** used for this laboratory. It
stays where it is, serving the RF radiation-sphere view, and is not extended.

---

## 2. The scene graph

```
LabViewport (UserControl)
 └─ Viewport3D
     ├─ Camera         PerspectiveCamera, FOV 45°, near 0.01 m, far 20 m
     ├─ LightRig       AmbientLight (0.35) + 2× DirectionalLight (key, fill)
     ├─ WorldGroup
     │   ├─ BenchTop        (large slab, wood/ESD material)
     │   ├─ BreadboardGroup (board, rails, tie strips, trench)
     │   ├─ ComponentGroup  (one GeometryModel3D subtree per ComponentInstanceId)
     │   ├─ WireGroup       (one tube or polyline solid per net segment)
     │   ├─ InstrumentGroup (scope face, supply face — 3D bodies)
     │   ├─ ProbeGroup      (probe tips, clips, ground leads)
     │   └─ OverlayGroup    (in-scene labels as billboards, selection outline)
     └─ HUD layer (2D, above the viewport)   readouts, menus, palette
```

**The HUD is 2D on purpose.** Text drawn as 3D geometry is unreadable at oblique angles
and costs geometry. Measurement readouts live in a crisp 2D layer above the viewport.
Everything that *is an object in the room* is 3D; everything that *is information about
the room* is 2D. This is the same split every real instrument makes: the meter is a
physical object, its number is on a screen.

### 2.1 Identity binding — the law that makes this not-a-demo

Every `GeometryModel3D` that represents a component carries the owning
`ComponentInstanceId` in a registry (`Model3D → instanceId`), and every pin that can be
clicked carries `PinId`. Clicking geometry resolves through the registry to a domain id.
**No coordinate is ever used as connectivity.** (Architecture Law 1, handbook §3.3.)

---

## 3. Units and scale

Everything is in **metres**, 1:1 with the real object. This is not cosmetic: a
breadboard is 0.165 m × 0.055 m, a DIP-8 pin pitch is 2.54 mm, a TO-220 tab is 15.9 mm.
Modelling at true scale means a 0603 resistor looks correct next to a 2.54 mm pitch,
which is exactly the judgement a user needs to make before buying the part.

| Object | Dimensions used |
|---|---|
| Breadboard (830 tie points) | 165.1 × 54.0 × 8.5 mm |
| Tie-point pitch | 2.54 mm; gap across the trench 7.62 mm |
| DIP-8 / DIP-14 body | 9.27 × 6.35 × 3.3 mm; lead pitch 2.54 mm |
| TO-220 | 10.16 × 4.57 × 15.9 mm (incl. tab) |
| 0603 / 0805 / 1206 passive | 1.6×0.8 / 2.0×1.25 / 3.2×1.6 mm |
| Through-hole resistor body | Ø2.3 × 6.3 mm, lead Ø0.5 mm |
| Bench top | 1.2 × 0.8 × 0.04 m |

Camera default: orbit target at the board centre, radius 0.35 m, elevation 35°,
azimuth −30°. Near clip 0.01 m so the camera can come close enough to read a 0603.

---

## 4. Camera and interaction

| Control | Behaviour |
|---|---|
| Left-drag on empty space | orbit around the current target |
| Middle-drag | pan in the screen plane, moves the target |
| Wheel | dolly toward the cursor, clamped to 0.05 – 3 m |
| Double-click a component | focus it: target moves to it, radius to 0.12 m |
| `F` | fit all: frame the whole board |
| `1`/`2`/`3` | top / front / isometric presets |
| Left-click a component | select; shows its inspector, never moves the camera |
| Left-drag a component | move it on the bench plane (grab, not teleport) |
| `Space` / shift+`Space` | rotate the selected part by +90° / −90° about the bench normal; `R` remains a +90° compatibility alias |

**Camera lock during a gesture.** A component drag or a wire draw must not also orbit the
camera. The rule from handbook §14.3: the gesture that starts on an object owns the
mouse until it ends; only a gesture that starts on empty space orbits.

---

## 5. Lighting and materials

Retained-mode WPF lights are per-vertex on `MeshGeometry3D` normals, so tessellation sets
the lighting quality. Rules:

- **Normals are explicit and frozen.** Never let WPF compute them; a box corner lit by
  averaged normals looks like cloth, not metal.
- Cylinders are tessellated to **24 segments minimum** for lab-scale parts, 48 for the
  probe tips and instrument knobs where a highlight must read.
- Light rig: `AmbientLight 0.35 grey`, `DirectionalLight` key from (−0.4, 0.5, −1.0)
  white 1.0, `DirectionalLight` fill from (0.6, −0.3, −0.5) grey 0.35. The key does not
  move relative to the camera, so the scene reads consistently while orbiting.
- Materials: `DiffuseMaterial` for the base colour; `SpecularMaterial` where a part is
  glossy (ceramic body, metal can, instrument bezel) with `SpecularPower` 40-80.
- All brushes, materials and meshes are **`Freeze()`d** after construction. A frozen
  object is thread-shared and cannot trigger layout invalidation — this is the same
  lesson as `WpfRobotRenderers.cs:412-455` and it is not optional at 60 fps.

### 5.1 The "it must not look like a game" rule

Realism is not bloom and reflections. It is: correct proportions, a plausible bench
surface, believable material colours (brass, tin, black epoxy, beige FR-4, white
silkscreen), and shadows that ground objects. A warm key light with a cool fill on a
matte bench reads as a laboratory. Anything with a lens flare reads as a game and is
banned by handbook §14.1.

---

## 6. Picking — the missing piece in the existing code

There is currently **no** 3D hit-testing anywhere in this repository (verified by search
for `RayMeshGeometry3DHitTestResult` and `VisualTreeHelper.HitTest`: zero hits). The
robotics lab is orbit-only. A workbench needs to know what the cursor is over, so:

```csharp
HitTestResult r = VisualTreeHelper.HitTest(_viewport, pt);
var ray = r as RayMeshGeometry3DHitTestResult;
if (ray != null && ray.ModelHit != null)
{
    ComponentInstanceId id = _registry.InstanceFor(ray.ModelHit);
    int pin = _registry.PinFor(ray.ModelHit, ray.VertexIndex1);
}
```

`VertexIndex1` lets a pin be picked from the geometry that was built for it, so a click on
a lead resolves to `r3.1` and not merely to "a resistor". Hover highlight is a second
`GeometryModel3D` outline whose `EmissiveMaterial` is toggled, never a rebuild of the part.

---

## 7. Performance budget

| Concern | Rule |
|---|---|
| Frozen resources | every mesh/material/brush frozen once, shared |
| Geometry reuse | one `MeshGeometry3D` per **part type**, instanced by `Model3DGroup` + transform. A hundred 1 kΩ resistors share one mesh |
| Rebuild on move | a moved part changes a `Transform3D`, never its geometry |
| Selection | a toggle on an outline model, never a re-mesh |
| Resize | WPF handles it; do not recreate the viewport |
| Target | 60 fps at 1920×1080 with 200 placed parts |

---

## 8. What is deliberately not used

- **No HelixToolkit / Actipro / SharpDX / Vortice / Silk.NET** — third-party, and
  unrestorable in this environment (nuget.org unreachable).
- **No CPU rasteriser for the workbench** — cannot deliver the look, and the look is
  part of the product claim.
- **No Unity / Unreal / separate render process** — handbook §14.6 excludes game engines,
  and a second process would own a second copy of the scene.
- **No `ScreenSpaceLines3D`-style line hacks** — wires that must be opaque and lit are
  tube meshes; decorative guides use the 2D HUD layer.

---

## 9. Relationship to the rest of the document set

- `LAB_ARCHITECTURE.md` §7 describes rendering; this file is authoritative over it.
- `Native3DSceneViewport.cs` remains in service for the RF radiation sphere only. It is
  not deleted, not extended, and not a precedent.
- `Robotics/WpfRobotRenderers.cs` is the **reference implementation** for
  `MeshGeometry3D` construction, frozen materials and camera setup. Reuse its patterns;
  do not copy its file.


---

## 10. Workbench UX v2 interaction update

The interaction contract above is amended by
[`WORKBENCH_UX_AND_MULTI_BOARD_V2.md`](WORKBENCH_UX_AND_MULTI_BOARD_V2.md).

The selected component rotation shortcut is now `Space` (+90°) and
`Shift+Space` (−90°). Middle-drag remains the pan gesture; the old
`Space+left-drag` pan gesture is removed to avoid a conflict with rotation.
The addendum also defines the multiple-board workspace, persistent editable
wire routes and functional instrument requirements.
