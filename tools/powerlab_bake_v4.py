#!/usr/bin/env python3
"""Power Lab mesh bake v4 (round-24).

Round-21/23 baked ChilaBoard STEP glTFs into the embedded PLM1 bin but
DROPPED the resistor colour-band meshes for THT parts — the app then
painted value bands as protruding little boxes, which the owner
rejected («رنگاش مکعبی هستن … جای خودشون نیست»).

v4 keeps EVERY material mesh (bands included) and appends a per-model
band-order trailer (range indices sorted left→right along +X) so the
renderer can recolor the model's OWN band surfaces with the live value.
Bodies are re-centred on the BODY bbox so the camera frames the part.

Output: OcsFFT_Solution/src/OcsFFT.App/Views/powerlab_meshes.bin
Format (matches PowerLabCubeMeshes.Load exactly, + band trailer):
  "PLM1" | i32 count
  per model:
    i32 keyLen, utf8 key
    f32 cx,cy,cz          center (mm, body bbox centre)
    f32 qscale            p_mm = center + q / qscale
    f32[4] body_bb        (minX,maxX,minY,maxY) mm — informational
    i32 nverts
    i16[3] pos, i8[3] nrm  x nverts
    i32 ntris, u16[3] idx  x ntris   (global, per-material blocks)
    i32 nmats, u8[4] rgba  x nmats   (ALL original materials)
    i32 nranges, (i32 matIdx, u16 startTri, u16 nTris) x nranges
    u32 nBands, u32 rangeIdx x nBands   <- L→R band ranges (v4)
"""
import json
import math
import os
import struct
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
STEP_DIRS = [
    os.path.join(ROOT, "external", "step"),
    os.path.join(ROOT, "external", "step_smd"),
    os.path.join(ROOT, "external", "step_to"),
    os.path.join(ROOT, "external", "step_caps"),
    os.path.join(ROOT, "external", "step_ind"),
]

# Round-24: capacitor models extracted from PASSIVE_THD.PCBLIB
# (MODEL.NAME records -> zlib STEP -> cascadio glb). Keys are the
# UI's cap model names; SMD chip caps reuse the resistor chip keys.
CAP_MODELS = {
    "D5": "D5.glb",
    "D6": "D6.glb",
    "D8": "D8.glb",
    "EL5x7": "EL5x7.glb",
    "EL6x7": "EL6x7.glb",
    "EL10x16": "EL10x16.glb",
    "EL10x25": "EL10x25.glb",
}
# Round-25: inductor models extracted from PASSIVE_THD.PCBLIB
# (zlib STEP streams matched by FILE_NAME). SMD chip inductors
# reuse the resistor chip keys (a chip is a chip).
IND_MODELS = {
    # --- THT (PASSIVE_THD: the whole through-hole inductor set) ---
    "L6-8-3": "L6-8-3.glb",
    "IND10x12": "Inductor 10x12.glb",
    "IND7x3": "Inductor.glb",
    # --- SMD chips (dedicated chip-inductor STEPs, one per package) ---
    "IND0402": "032_User_Library-Chip_Inductor0402.step.glb",
    "IND0603": "033_User_Library-Chip_Inductor0603.step.glb",
    "IND0805": "User_Library-ind_0805.glb",
    "IND1206": "User_Library-ind_1206.glb",
    "IND1210": "036_User_Library-Chip_Inductor1210.step.glb",
    "IND4532": "INDC4532X175N.glb",
    # --- SMD power inductors (PASSIVE_SMD, round-28 extraction) ---
    "DR0608": "DR0608.glb",
    "DR73": "Cooper_Bussman_DR73_Series_Inductor.glb",
    "PulseRR": "Pulse_Inductor_RR.glb",
    "IND10x10": "User_Library-10x10_SMT_Power_Inductor.glb",
    "LPD3015": "Coilcraft-LPD3015.glb",
    "LPD5030": "Coilcraft-LPD5030.glb",
    "LPS4018": "Coilcraft-LPS4018.glb",
    "SLC1175": "Coilcraft-SLC1175.glb",
    "XAL1010": "Coilcraft-XAL1010.glb",
    "XAL1030": "Coilcraft-XAL1030.glb",
    "XAL1060": "Coilcraft-XAL1060.glb",
    "XAL1350": "Coilcraft-XAL1350.glb",
    "XAL1510-153": "Coilcraft-XAL1510-153.glb",
    "XAL1513-153": "Coilcraft-XAL1513-153.glb",
    "XAL1580-102": "Coilcraft-XAL1580-102.glb",
    "XAL4014": "Coilcraft-XAL4014.glb",
    "XAL4020": "Coilcraft-XAL4020.glb",
    "XAL4030": "Coilcraft-XAL4030.glb",
    "XAL4040": "Coilcraft-XAL4040.glb",
    "XAL5020": "Coilcraft-XAL5020.glb",
    "XAL5030": "Coilcraft-XAL5030.glb",
    "XAL5050": "Coilcraft-XAL5050.glb",
    "XAL6020": "Coilcraft-XAL6020.glb",
    "XAL6030": "Coilcraft-XAL6030.glb",
    "XAL6060": "Coilcraft-XAL6060.glb",
    "XAL7020": "Coilcraft-XAL7020-331.glb",
    "XAL7030": "Coilcraft-XAL7030-472.glb",
    "XAL7070": "Coilcraft-XAL7070.glb",
    "XAL8080": "Coilcraft-XAL8080.glb",
}

OUT_BIN = os.path.join(
    ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
    "powerlab_meshes.bin")

# ---------------------------------------------------------------- glb


def load_glb(path):
    data = open(path, "rb").read()
    if data[:4] != b"glTF":
        raise ValueError("not a glb: " + path)
    off = 12
    js = None
    bin_ = None
    while off + 8 <= len(data):
        clen, ctype = struct.unpack_from("<II", data, off)
        off += 8
        chunk = data[off:off + clen]
        off += clen
        if ctype == 0x4E4F534A:
            js = json.loads(chunk.decode("utf-8"))
        elif ctype == 0x004E4942:
            bin_ = chunk
    if js is None:
        raise ValueError("no json chunk: " + path)
    return js, bin_ or b""


def accessor_read(js, buf, acc_idx):
    acc = js["accessors"][acc_idx]
    bv = js["bufferViews"][acc["bufferView"]]
    base = bv.get("byteOffset", 0) + acc.get("byteOffset", 0)
    ctype = acc["componentType"]
    typ = acc["type"]
    ncomp = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}[typ]
    count = acc["count"]
    fmt = {5126: "f", 5123: "H", 5125: "I", 5121: "B",
           5122: "h", 5120: "b"}[ctype]
    size = struct.calcsize(fmt)
    stride = bv.get("byteStride") or size * ncomp
    out = []
    for i in range(count):
        o = base + i * stride
        vals = struct.unpack_from("<" + fmt * ncomp, buf, o)
        out.append(vals if ncomp > 1 else vals[0])
    return out


def mat_identity():
    return [1.0, 0.0, 0.0, 0.0,
            0.0, 1.0, 0.0, 0.0,
            0.0, 0.0, 1.0, 0.0,
            0.0, 0.0, 0.0, 1.0]


def mat_mul(a, b):
    r = [0.0] * 16
    for c in range(4):
        for row in range(4):
            r[c * 4 + row] = sum(a[k * 4 + row] * b[c * 4 + k]
                                 for k in range(4))
    return r


def node_local(node):
    if "matrix" in node:
        return list(node["matrix"])          # column-major already
    t = node.get("translation", [0, 0, 0])
    q = node.get("rotation", [0, 0, 0, 1])  # x,y,z,w
    s = node.get("scale", [1, 1, 1])
    x, y, z, w = q
    # rotation matrix (column-major glTF layout)
    r = [
        1 - 2 * (y * y + z * z), 2 * (x * y + z * w), 2 * (x * z - y * w), 0,
        2 * (x * y - z * w), 1 - 2 * (x * x + z * z), 2 * (y * z + x * w), 0,
        2 * (x * z + y * w), 2 * (y * z - x * w), 1 - 2 * (x * x + y * y), 0,
        t[0], t[1], t[2], 1.0,
    ]
    sc = [s[0], 0, 0, 0, 0, s[1], 0, 0, 0, 0, s[2], 0, 0, 0, 0, 1.0]
    return mat_mul(r, sc)


def xform_point(m, p):
    x, y, z = p
    return (m[0] * x + m[4] * y + m[8] * z + m[12],
            m[1] * x + m[5] * y + m[9] * z + m[13],
            m[2] * x + m[6] * y + m[10] * z + m[14])


def xform_normal(m, n):
    # inverse-transpose of the upper-left 3x3, then normalize
    a, b, c = m[0], m[4], m[8]
    d, e, f = m[1], m[5], m[9]
    g, h, i = m[2], m[6], m[10]
    det = (a * (e * i - f * h) - b * (d * i - f * g)
           + c * (d * h - e * g))
    if abs(det) < 1e-12:
        return n
    inv = 1.0 / det
    # adjugate transpose == inverse of transpose … build inv(M)^T * n
    m00 = (e * i - f * h) * inv
    m01 = (c * h - b * i) * inv
    m02 = (b * f - c * e) * inv
    m10 = (f * g - d * i) * inv
    m11 = (a * i - c * g) * inv
    m12 = (c * d - a * f) * inv
    m20 = (d * h - e * g) * inv
    m21 = (b * g - a * h) * inv
    m22 = (a * e - b * d) * inv
    # rows of inv … times n == columns of inv^T … use direct:
    nx = m00 * n[0] + m10 * n[1] + m20 * n[2]
    ny = m01 * n[0] + m11 * n[1] + m21 * n[2]
    nz = m02 * n[0] + m12 * n[1] + m22 * n[2]
    ln = math.sqrt(nx * nx + ny * ny + nz * nz)
    if ln < 1e-9:
        return (0.0, 1.0, 0.0)
    return (nx / ln, ny / ln, nz / ln)


def glb_scene_meshes(js, buf):
    """Yield (materialIndex, [(pos, nrm) per corner triplets]) — one
    entry per primitive, already world-transformed."""
    meshes = js.get("meshes", [])
    roots = js["scenes"][js.get("scene", 0)]["nodes"]
    out = []

    def walk(ni, world):
        node = js["nodes"][ni]
        w = mat_mul(world, node_local(node))
        if "mesh" in node:
            for prim in meshes[node["mesh"]].get("primitives", []):
                if "POSITION" not in prim.get("attributes", {}):
                    continue
                mat = prim.get("material", 0)
                pos = accessor_read(js, buf, prim["attributes"]["POSITION"])
                nrm_idx = prim["attributes"].get("NORMAL")
                nrm = (accessor_read(js, buf, nrm_idx)
                       if nrm_idx is not None else None)
                idx = (accessor_read(js, buf, prim["indices"])
                       if "indices" in prim
                       else list(range(len(pos))))
                corners = []
                for k in idx:
                    p = xform_point(w, pos[k])
                    if nrm is not None:
                        n = xform_normal(w, nrm[k])
                    else:
                        n = (0.0, 1.0, 0.0)
                    corners.append((p, n))
                out.append((mat, corners))
        for ch in node.get("children", []):
            walk(ch, w)

    for r in roots:
        walk(r, mat_identity())
    return out


# ------------------------------------------------------------- roles


def v3_sub(a, b):
    return (a[0] - b[0], a[1] - b[1], a[2] - b[2])


def v3_cross(a, b):
    return (a[1] * b[2] - a[2] * b[1],
            a[2] * b[0] - a[0] * b[2],
            a[0] * b[1] - a[1] * b[0])


def v3_len(a):
    return math.sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2])


def tri_area(p0, p1, p2):
    return 0.5 * v3_len(v3_cross(v3_sub(p1, p0), v3_sub(p2, p0)))


def classify(rgba_by_mat, area_by_mat):
    """Round-21 rules: gray(sat<0.10 & 0.30<=v<=0.90) = lead;
    biggest non-gray AREA = body; everything else = band."""
    def is_lead(rgba):
        r, g, b = rgba[0], rgba[1], rgba[2]
        mx, mn = max(r, g, b), min(r, g, b)
        sat = 0.0 if mx <= 1e-6 else (mx - mn) / mx
        v = mx
        return sat < 0.10 and 0.30 <= v <= 0.90

    non_gray = [m for m, c in rgba_by_mat.items() if not is_lead(c)]
    if not non_gray:
        return {m: "lead" for m in rgba_by_mat}
    body = max(non_gray, key=lambda m: area_by_mat.get(m, 0.0))
    roles = {}
    for m, c in rgba_by_mat.items():
        if is_lead(c):
            roles[m] = "lead"
        elif m == body:
            roles[m] = "body"
        else:
            roles[m] = "band"
    return roles


# --------------------------------------------------------------- main


def find_glb(filename):
    for d in STEP_DIRS:
        p = os.path.join(d, filename)
        if os.path.isfile(p):
            return p
    stem = filename.split(".STEP")[0].split(".stp")[0]
    for d in STEP_DIRS:
        if not os.path.isdir(d):
            continue
        for f in os.listdir(d):
            if f.startswith(stem) and f.endswith(".glb"):
                return os.path.join(d, f)
    return None


def build_model(key, glb_path, scale_hint=1.0):
    js, buf = load_glb(glb_path)
    prims = glb_scene_meshes(js, buf)
    if not prims:
        raise ValueError("no primitives: " + glb_path)

    mats = js.get("materials", [])

    def base_color(mi):
        if mi < len(mats):
            pbr = mats[mi].get("pbrMetallicRoughness", {})
            bc = pbr.get("baseColorFactor", [1, 1, 1, 1])
            return [float(x) for x in bc[:4]]
        return [0.5, 0.5, 0.5, 1.0]

    # merge per material (dedup corners by rounded pos+normal)
    per_mat = {}          # mat -> {"verts": [(p,n)...], "idx": [...]}
    for mat, corners in prims:
        bucket = per_mat.setdefault(mat, {"verts": [], "idx": [],
                                          "map": {}})
        for p, n in corners:
            keyc = (round(p[0], 4), round(p[1], 4), round(p[2], 4),
                    round(n[0], 3), round(n[1], 3), round(n[2], 3))
            vi = bucket["map"].get(keyc)
            if vi is None:
                vi = len(bucket["verts"])
                bucket["map"][keyc] = vi
                bucket["verts"].append((p, n))
            bucket["idx"].append(vi)

    if not per_mat:
        raise ValueError("empty: " + glb_path)

    # world bbox + unit auto-detect (STEP glbs are metres; be safe)
    xs = [p[0] for b in per_mat.values() for p, _ in b["verts"]]
    ys = [p[1] for b in per_mat.values() for p, _ in b["verts"]]
    zs = [p[2] for b in per_mat.values() for p, _ in b["verts"]]
    span = max(max(xs) - min(xs), max(ys) - min(ys), max(zs) - min(zs))
    unit = 1000.0 if span < 1.0 else 1.0
    if scale_hint != 1.0:
        unit *= scale_hint

    # roles need AREA in mm² — scale does not change ratios, compute
    # on raw verts, then scale positions.
    rgba_by_mat = {}
    area_by_mat = {}
    for mat, b in per_mat.items():
        rgba_by_mat[mat] = base_color(mat)
        a = 0.0
        idx = b["idx"]
        for t in range(0, len(idx), 3):
            p0, _ = b["verts"][idx[t]]
            p1, _ = b["verts"][idx[t + 1]]
            p2, _ = b["verts"][idx[t + 2]]
            a += tri_area(p0, p1, p2)
        area_by_mat[mat] = a
    roles = classify(rgba_by_mat, area_by_mat)

    # scale to mm
    for b in per_mat.values():
        b["verts"] = [((p[0] * unit, p[1] * unit, p[2] * unit), n)
                      for p, n in b["verts"]]

    # axis frame: longest -> X, smallest -> Y, right-handed
    def bounds(verts):
        xs = [p[0] for p, _ in verts]
        ys = [p[1] for p, _ in verts]
        zs = [p[2] for p, _ in verts]
        return (min(xs), max(xs)), (min(ys), max(ys)), (min(zs), max(zs))

    allv = [v for b in per_mat.values() for v in b["verts"]]
    (x0, x1), (y0, y1), (z0, z1) = bounds(allv)
    dims = [(x1 - x0, 0), (y1 - y0, 1), (z1 - z0, 2)]
    dims.sort(reverse=True)                    # longest first
    order = [dims[0][1], dims[2][1], dims[1][1]]   # X, Y, Z positions
    # permutation parity: swapping axes flips handedness — negate the
    # NEW z when the permutation is odd so the frame stays right-handed
    def parity(p):
        inv = sum(1 for i in range(3) for j in range(i + 1, 3)
                  if p[i] > p[j])
        return inv % 2
    flip_z = parity(order) == 1

    def frame(p):
        q = [p[order[0]], p[order[1]], p[order[2]]]
        if flip_z:
            q[2] = -q[2]
        return (q[0], q[1], q[2])

    for b in per_mat.values():
        b["verts"] = [(frame(p), n) for p, n in b["verts"]]
    # normals: rotate components with the permutation (flip too)
    def frame_n(n):
        q = [n[order[0]], n[order[1]], n[order[2]]]
        if flip_z:
            q[2] = -q[2]
        return (q[0], q[1], q[2])
    for b in per_mat.values():
        b["verts"] = [(p, frame_n(n)) for p, n in b["verts"]]

    # centre on the BODY bbox (falls back to overall)
    body_mats = [m for m, r in roles.items() if r == "body"]
    pool = [v for m in (body_mats or list(per_mat))
            for v in per_mat[m]["verts"]]
    (bx0, bx1), (by0, by1), (bz0, bz1) = bounds(pool)
    cx, cy, cz = (bx0 + bx1) / 2, (by0 + by1) / 2, (bz0 + bz1) / 2
    body_bb = (bx0, bx1, by0, by1)

    # quantize
    maxdev = 0.0
    for b in per_mat.values():
        for p, _ in b["verts"]:
            maxdev = max(maxdev, abs(p[0] - cx), abs(p[1] - cy),
                         abs(p[2] - cz))
    qscale = 30000.0 / max(maxdev, 1e-6)

    def quant(p):
        def q(v, c):
            n = int(round((v - c) * qscale))
            return max(-32767, min(32767, n))
        return (q(p[0], cx), q(p[1], cy), q(p[2], cz))

    # global arrays: materials ascending, ranges in that order
    mats_used = sorted(per_mat)
    range_of = {}
    verts_all = []
    tris_all = []
    ranges = []
    band_centroids = {}
    for mat in mats_used:
        b = per_mat[mat]
        voff = len(verts_all)
        verts_all.extend(b["verts"])
        # indices remapped to the global vertex list
        t0 = len(tris_all) // 3
        for i in b["idx"]:
            tris_all.append(voff + i)
        ntris = len(b["idx"]) // 3
        ranges.append((mat, t0, ntris))
        range_of[mat] = len(ranges) - 1
        if roles.get(mat) == "band" and ntris > 0:
            # centroid along X (post-frame) for L→R ordering
            sx = 0.0
            cnt = 0
            for t in range(t0, t0 + ntris):
                for k in range(3):
                    sx += verts_all[tris_all[t * 3 + k]][0][0]
                    cnt += 1
            band_centroids[mat] = sx / max(cnt, 1)

    band_ranges = sorted(
        (range_of[m] for m in band_centroids),
        key=lambda ri: band_centroids[
            ranges[ri][0]])

    return {
        "key": key,
        "center": (cx, cy, cz),
        "qscale": qscale,
        "body_bb": body_bb,
        "verts": verts_all,
        "tris": tris_all,
        "rgba": [rgba_by_mat.get(m, [0.5, 0.5, 0.5, 1.0])
                 for m in range(len(mats))],
        "ranges": ranges,
        "band_ranges": band_ranges,
        "roles": roles,
    }


def write_bin(models, path):
    out = bytearray()
    out += b"PLM1"
    out += struct.pack("<i", len(models))
    for m in models:
        kb = m["key"].encode("utf-8")
        out += struct.pack("<i", len(kb)) + kb
        cx, cy, cz = m["center"]
        out += struct.pack("<4f", cx, cy, cz, m["qscale"])
        out += struct.pack("<4f", *m["body_bb"])
        nv = len(m["verts"])
        out += struct.pack("<i", nv)
        for p, n in m["verts"]:
            qx, qy, qz = quant_tuple(p, m)
            out += struct.pack("<3h", qx, qy, qz)
        for p, n in m["verts"]:
            def i8(v):
                return max(-127, min(127, int(round(v * 127))))
            out += struct.pack("<3b", i8(n[0]), i8(n[1]), i8(n[2]))
        nt = len(m["tris"]) // 3
        out += struct.pack("<i", nt)
        for i in m["tris"]:
            out += struct.pack("<H", i)
        out += struct.pack("<i", len(m["rgba"]))
        for r in m["rgba"]:
            out += struct.pack("<4B",
                               int(round(r[0] * 255)),
                               int(round(r[1] * 255)),
                               int(round(r[2] * 255)),
                               int(round(r[3] * 255)))
        out += struct.pack("<i", len(m["ranges"]))
        for mat, t0, ntris in m["ranges"]:
            out += struct.pack("<iHH", mat, t0, ntris)
        # v4 band trailer
        out += struct.pack("<I", len(m["band_ranges"]))
        for ri in m["band_ranges"]:
            out += struct.pack("<I", ri)
    open(path, "wb").write(bytes(out))
    return len(out)


def quant_tuple(p, m):
    cx, cy, cz = m["center"]
    qs = m["qscale"]

    def q(v, c):
        n = int(round((v - c) * qs))
        return max(-32767, min(32767, n))
    return (q(p[0], cx), q(p[1], cy), q(p[2], cz))


def main():
    report = json.load(open(os.path.join(ROOT, "external",
                                         "mesh_report.json")))
    models = []
    for rkey in sorted(report):
        mount, _, name = rkey.partition(":")
        info = report[rkey]
        glb = find_glb(info["file"])
        if glb is None:
            print("MISSING glb for", rkey, info["file"], file=sys.stderr)
            continue
        m = build_model(name, glb)
        models.append(m)
        bands = ",".join(str(ri) for ri in m["band_ranges"]) or "-"
        roles = {}
        for mat, r in m["roles"].items():
            roles.setdefault(r, []).append(mat)
        print(f"{name:10s} nv={len(m['verts']):5d} "
              f"nt={len(m['tris']) // 3:5d} "
              f"bands[{bands}] roles={{{', '.join('%s:%s' % (k, v) for k, v in sorted(roles.items()))}}}")

    # round-24 capacitors
    for name in sorted(CAP_MODELS):
        glb = find_glb(CAP_MODELS[name])
        if glb is None:
            print("MISSING cap glb:", name, file=sys.stderr)
            continue
        m = build_model(name, glb)
        models.append(m)
        bands = ",".join(str(ri) for ri in m["band_ranges"]) or "-"
        print("cap %-9s nv=%5d nt=%5d bands[%s]"
              % (name, len(m["verts"]), len(m["tris"]) // 3, bands))

    # round-25 inductors
    for name in sorted(IND_MODELS):
        glb = find_glb(IND_MODELS[name])
        if glb is None:
            print("MISSING ind glb:", name, IND_MODELS[name],
                  file=sys.stderr)
            continue
        m = build_model(name, glb)
        models.append(m)
        bands = ",".join(str(ri) for ri in m["band_ranges"]) or "-"
        print("ind %-9s nv=%5d nt=%5d bands[%s]"
              % (name, len(m["verts"]), len(m["tris"]) // 3, bands))

    # 2010 chip (UI offers it) = 2512 geometry scaled to the 2010 body
    src = next((m for m in models if m["key"] == "2512"), None)
    if src is not None and not any(m["key"] == "2010" for m in models):
        import copy
        m = copy.deepcopy(src)
        m["key"] = "2010"
        s = 0.794                      # 5.08x2.54 mm vs 6.4x3.2 mm
        cx, cy, cz = m["center"]
        m["center"] = (cx * s, cy * s, cz * s)
        m["qscale"] = m["qscale"] / s
        m["body_bb"] = tuple(v * s for v in m["body_bb"])
        models.append(m)
        print("2010       = 2512 x 0.794 (synthesised)")

    size = write_bin(models, OUT_BIN)
    print("wrote", OUT_BIN, size, "bytes,", len(models), "models")

    # emit the C# band map for PowerLabCubeMeshData.g.cs
    print("\n// Bands (range indices, L->R) for the .g.cs:")
    for m in models:
        if m["band_ranges"]:
            arr = ", ".join(str(ri) for ri in m["band_ranges"])
            print('            { "%s", new[] { %s } },' % (m["key"], arr))


if __name__ == "__main__":
    main()
