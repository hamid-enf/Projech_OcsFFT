#!/usr/bin/env python3
"""Convert the vendored KiCad VRML subset to bounded, body-only OBJ assets.

Not a general VRML importer. Only explicit IndexedFaceSet/Coordinate/USE
materials are supported. Vendor pins are discarded: terminals, hit targets,
seating, contacts and electrical identity remain owned by the document.
No download or runtime network access is performed by this script.
"""
import hashlib
import json
import pathlib
import re

ROOT = pathlib.Path(__file__).resolve().parents[1]
TARGET = ROOT / "OcsFFT_Solution/src/OcsFFT.App/Resources/Packages"
CASES = {
    "axial-resistor": ("R_Axial_DIN0207_L6.3mm_D2.5mm_P10.16mm_Horizontal.wrl", (0, 1, 2)),
    "axial-glass-diode": ("D_DO-35_SOD27_P10.16mm_Horizontal.wrl", (0, 1, 2)),
    "axial-diode": ("D_DO-41_SOD81_P10.16mm_Horizontal.wrl", (0, 1, 2)),
    "to92-body": ("TO-92_Inline.wrl", (0, 1, 2)),
    "to220-body": ("TO-220-3_Vertical.wrl", (0, 1, 2)),
    "dip-body": ("DIP-8_W7.62mm.wrl", (1, 0, 2)),
    "radial-can": ("CP_Radial_D5.0mm_P2.50mm.wrl", (0, 1, 2)),
    "coated-disc": ("C_Disc_D5.0mm_W2.5mm_P2.50mm.wrl", (0, 1, 2)),
    "tantalum-bead": ("CP_Radial_Tantal_D4.5mm_P2.50mm.wrl", (0, 1, 2)),
    "film-box": ("C_Rect_L7.0mm_W2.5mm_P5.00mm.wrl", (0, 1, 2)),
    "axial-can": ("CP_Axial_L10.0mm_D4.5mm_P15.00mm_Horizontal.wrl", (0, 1, 2)),
}
NUMBER = r"[-+]?(?:\d*\.\d+|\d+\.?\d*)(?:[Ee][-+]?\d+)?"
SHAPE = re.compile(r"Shape\s*\{\s*geometry\s+IndexedFaceSet\s*\{\s*creaseAngle\s+" + NUMBER +
                   r"\s+coordIndex\s*\[(.*?)\]\s*coord\s+Coordinate\s*\{\s*point\s*\[(.*?)\]\s*\}\s*\}\s*appearance\s+Appearance\s*\{material\s+USE\s+([^\s}]+)\s*\}\s*\}", re.S)


def load_source(path, axes):
    text = path.read_text()
    materials = {}
    for name, body in re.findall(r"material\s+DEF\s+(\S+)\s+Material\s*\{([^}]+)\}", text):
        match = re.search(r"diffuseColor\s+(" + NUMBER + r")\s+(" + NUMBER + r")\s+(" + NUMBER + r")", body)
        if not match:
            raise ValueError("Missing diffuse colour: " + name)
        materials[name] = tuple(float(c) for c in match.groups())
    groups = []
    for indices, coordinates, material in SHAPE.findall(text):
        values = [float(n) for n in re.findall(NUMBER, coordinates)]
        if len(values) % 3:
            raise ValueError("Malformed coordinates")
        points = [tuple(values[i + axis] for axis in axes) for i in range(0, len(values), 3)]
        faces, pending = [], []
        for index in map(int, re.findall(r"-?\d+", indices)):
            if index == -1:
                if len(pending) != 3:
                    raise ValueError("Only explicit triangulated vendor faces are supported")
                if any(i < 0 or i >= len(points) for i in pending):
                    raise ValueError("Source index outside shape")
                # DIP swaps X/Y and negates the new X: a proper rotation,
                # placing the source notch at -X and pin-one corner at -Y.
                faces.append(tuple(pending))
                pending = []
            else:
                pending.append(index)
        if pending:
            raise ValueError("Unterminated source face")
        groups.append((material, points, faces))
    # PIN material is also used on the exposed can lid. Keep only metal
    # faces wholly inside the opaque body envelope; reject protruding leads.
    body = [p for material, ps, _ in groups if not material.startswith("PIN-") for p in ps]
    low = [min(p[i] for p in body) for i in range(3)]
    high = [max(p[i] for p in body) for i in range(3)]
    groups = [(m, ps, fs) for m, ps, fs in groups if not m.startswith("PIN-")
              or all(low[i] - 1e-8 <= p[i] <= high[i] + 1e-8 for p in ps for i in range(3))]
    actual = len(re.findall(r"geometry\s+IndexedFaceSet", text))
    parsed = len(SHAPE.findall(text))
    if actual != parsed or not groups:
        raise ValueError(f"Unsupported VRML; parsed {parsed}/{actual} face sets in {path.name}")
    return groups, materials


def build():
    manifest = {"notice": "Cosmetic body-only meshes; normalized to the retained envelope. No vendor pin or circuit data imported.", "assets": []}
    for asset, (filename, axes) in CASES.items():
        source = TARGET / "Source" / filename
        groups, materials = load_source(source, axes)
        points = [p for _, ps, _ in groups for p in ps]
        low = [min(p[i] for p in points) for i in range(3)]
        high = [max(p[i] for p in points) for i in range(3)]
        if any(high[i] <= low[i] for i in range(3)):
            raise ValueError("Degenerate source envelope")
        lines = ["# Derived from KiCad/kicad-packages3D; see NOTICE.md and Source licensing.",
                 "# Body only. Centred unit envelope [-0.5,0.5]; no terminals, no electrical identity."]
        offset = 1
        for material, vertices, faces in groups:
            lines.append("# colour " + " ".join(f"{c:.9g}" for c in materials[material]))
            lines.append("usemtl " + material)
            for p in vertices:
                q = [(p[i] - low[i]) / (high[i] - low[i]) - .5 for i in range(3)]
                if axes == (1, 0, 2):
                    q[0] = -q[0]
                if asset in {"axial-diode", "axial-glass-diode"}:
                    # The native cathode (pin 2) is +X; vendor band is -X.
                    q[0], q[1] = -q[0], -q[1]
                lines.append("v " + " ".join(f"{v:.12g}" for v in q))
            for face in faces:
                lines.append("f " + " ".join(str(i + offset) for i in face))
            offset += len(vertices)
        content = "\n".join(lines) + "\n"
        output = TARGET / (asset + ".obj")
        output.write_text(content)
        manifest["assets"].append({"id": asset, "source": filename, "source_sha256": hashlib.sha256(source.read_bytes()).hexdigest(),
            "obj_sha256": hashlib.sha256(content.encode()).hexdigest(), "vertices": len(points),
            "triangles": sum(len(fs) for _, _, fs in groups), "source_bounds": [low, high], "axes": axes})
    (TARGET / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n")
    return manifest


if __name__ == "__main__":
    print(json.dumps(build(), indent=2))
