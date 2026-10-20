# R139 mirror -- the campaign closing census (R125..R138), mechanical:
# (1) every one of the 74 S17 rows of BUG_INVENTORY_V2GAP carries a
# closed verdict, except exactly the owner-parked set; (2) the V3
# campaign's structural claims all stand in the tree (the D-01 decoys
# absent, the ISO CAN FD shape, the MeasurementMath orphan remarks,
# the adjudication's R134/R135/R136-R138 amendments, the campaign
# certification block); (3) the parked set is named once and exactly
# once, so the next session inherits a queue, not a fog. A new open
# row -- or a parked item silently "closed" -- turns this red.
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
fails = []


def check(name, cond, detail=""):
    print(("PASS  " if cond else "FAIL  ") + name + (("  | " + detail) if detail else ""))
    if not cond:
        fails.append(name)


def read(rel):
    with open(os.path.join(ROOT, rel), encoding="utf-8-sig") as f:
        return f.read()


PARKED = {"S17a2-04", "S17a2-05", "S17d-02"}
CLOSED_WORDS = ("نشسته", "بسته", "رد ", "REJECT", "پاسخ", "نامرتبط",
                "تکراری", "NA", "خارج از محدوده", "خنثی")

inv = read("docs/BUG_INVENTORY_V2GAP.md")
rows = re.findall(r"^\| (S17[a-z0-9-]+) \|[^|]*\|[^|]*\| ([^|]*)\|", inv, re.M)
check("the inventory carries 74 S17 rows", len(rows) == 74, "found %d" % len(rows))
open_rows = set()
for rid, verdict in rows:
    if not any(w in verdict for w in CLOSED_WORDS):
        open_rows.add(rid)
check("every S17 row is closed except exactly the owner-parked set %s"
      % sorted(PARKED), open_rows == PARKED, "open: %s" % sorted(open_rows))

src_all = ""
for dirpath, _dirs, files in os.walk(os.path.join(ROOT, "OcsFFT_Solution", "src")):
    for fn in files:
        if fn.endswith(".cs"):
            with open(os.path.join(dirpath, fn), encoding="utf-8-sig") as f:
                src_all += f.read()
check("D-01 stands: PulseWidthTrigger/RuntTrigger exist nowhere in src",
      "PulseWidthTrigger" not in src_all and "RuntTrigger" not in src_all)

canfd = read("OcsFFT_Solution/src/OcsFFT.Core/Signals/Decoders/CanFdWireDecoder.cs")
check("S17b2-02 stands: the ISO initial-FSB walk is in the decoder",
      "the field STARTS with a fixed stuff" in canfd)

mm = read("OcsFFT_Solution/src/OcsFFT.Core/Signals/MeasurementMath.cs")
check("R134 stands: the orphan remarks are on the family (>= 8)",
      mm.count("No production consumer as of R134") >= 8,
      "found %d" % mm.count("No production consumer as of R134"))

adj = read("docs/AUDIT_V3_ADJUDICATION.md")
for marker, what in (("[R134 superseded that step", "the FFT-phase supersession"),
                     ("R135: independently verified", "section B's proof note"),
                     ("closed by proof end-to-end", "the R136-R138 closure note"),
                     ("CAMPAIGN CERTIFICATION", "the closing certification")):
    check("adjudication carries %s" % what, marker in adj)

for mirror in ("mirror_r133_canfd_crcfield.py",
               "mirror_r134_measurementmath_census.py",
               "mirror_r135_sectionb_verify.py",
               "mirror_r136_fftengine_verify.py",
               "mirror_r137_stft_verify.py",
               "mirror_r138_fftmetrics_verify.py"):
    check("mirror present: %s" % mirror,
          os.path.exists(os.path.join(ROOT, "tools", "mirrors", mirror)))

print()
print("R139 MIRROR: " + ("ALL PASS" if not fails else "FAILURES: %s" % fails))
sys.exit(1 if fails else 0)
