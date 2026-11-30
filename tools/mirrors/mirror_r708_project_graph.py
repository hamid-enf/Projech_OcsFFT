# -*- coding: utf-8 -*-
"""R708 mirror -- the project graph is generated, deterministic, and true.

HIS ORDER: one complete, clean, standard graph of the project -- software
AND hardware -- kept continuously up to date, so another agent can start
working without a conversation, and so we ourselves know what the project
has and does not have.

"Kept up to date" is the whole requirement, and it is the one a document
cannot satisfy by being well written. docs/REPO_MAP.md was accurate the
day it was written and is quoted as though it still is: it claims 269
.cs files and 260 mirrors; the tree holds 546 and 431. Nobody did
anything wrong. A hand-written map of a repository this size has a
half-life of about a month.

So the map is GENERATED, and this mirror is the executable spec for the
generator. It holds five laws:

  A. DETERMINISM. Two runs on the same tree produce byte-identical
     output. Without this, --check is noise, --check gets switched off,
     and the map drifts again -- which is the failure being repaired.

  B. TRUTH. Every constant the graph publishes is re-read here by a
     DIFFERENT method and compared. Two transliterations can share one
     misreading, so this section deliberately does not import the
     generator's regexes.

  C. STALENESS IS DETECTED. --check must exit 1 on a mutated output and
     0 on a clean one. A freshness gate that cannot fail is a fabricated
     pass.

  D. THE GRAPH IS WELL FORMED. Unique node ids, every edge endpoint
     resolves, the assembly DAG is acyclic, Core depends on nothing.

  E. THE CROSS-CHECKS CAN FAIL. The positive control feeds the
     cross-checker a host constant that DISAGREES with the hardware and
     asserts it says so. A cross-check table that only ever prints "ok"
     proves nothing.

  F. THE CURATED HALF IS NEVER OVERWRITTEN. MEMORY.md and
     GAPS_AND_DEBT.md hold judgement a generator cannot have; the
     generator must not list them among its outputs.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r708_project_graph.py
"""

import importlib.util
import io
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
GEN = os.path.join(ROOT, "tools", "build_project_graph.py")
OUT = os.path.join(ROOT, "docs", "project_graph")

PASS = 0
FAIL = 0


def check(cond, label):
    global PASS, FAIL
    if cond:
        PASS += 1
        print("  PASS  %s" % label)
    else:
        FAIL += 1
        print("  FAIL  %s" % label)


def read(path):
    with io.open(path, "rb") as fh:
        raw = fh.read()
    for enc in ("utf-8-sig", "utf-8", "latin-1"):
        try:
            return raw.decode(enc)
        except UnicodeDecodeError:
            continue
    return raw.decode("latin-1", "replace")


# --------------------------------------------------------------------------
# pre-flight: a crashing mirror reports nothing
# --------------------------------------------------------------------------
_MISSING = [p for p in (GEN, OUT) if not os.path.exists(p)]
if _MISSING:
    print("MIRROR CANNOT RUN -- missing:")
    for p in _MISSING:
        print("   " + os.path.relpath(p, ROOT))
    sys.exit(1)

spec = importlib.util.spec_from_file_location("bpg", GEN)
bpg = importlib.util.module_from_spec(spec)
spec.loader.exec_module(bpg)

print("=" * 70)
print("R708 -- the project graph")
print("=" * 70)

# ==========================================================================
print("\n[A] determinism -- two runs, byte for byte")
# ==========================================================================
data1 = bpg.collect()
data2 = bpg.collect()
r1 = bpg.render_all(data1)
r2 = bpg.render_all(data2)

check(sorted(r1) == sorted(r2), "both runs produce the same file set")
differing = [k for k in r1 if r1[k] != r2.get(k)]
check(not differing,
      "every generated file is byte-identical across two runs"
      + ("" if not differing else " -- DIFFER: %s" % ", ".join(differing)))

for forbidden, why in (
        (r"\b20\d\d-\d\d-\d\d\b", "a date"),
        (r"\b[0-9a-f]{40}\b", "a git sha"),
        (r"/home/|C:\\\\", "an absolute path")):
    hits = sorted(k for k, v in r1.items()
                  if k.endswith(".md") and re.search(forbidden, v))
    check(not hits,
          "no generated markdown embeds %s (would churn every run) %s"
          % (why, "" if not hits else "-- found in " + ", ".join(hits)))

check(bpg.GENERATED_FILES and set(bpg.GENERATED_FILES) == set(r1),
      "GENERATED_FILES lists exactly what render_all() produces")

# A map that measures its own output never converges: the JSON's size feeds
# the docs line total, which rewrites the JSON, which changes its size. The
# first run of this generator hit exactly that and --check stayed red. So
# the line counts must exclude the output directory -- recomputed here by
# hand rather than trusted.
tracked = bpg.git_tracked()
self_prefix = bpg.OUT_DIR_DEFAULT + "/"
docs_row = [r for r in data1["scale"] if r["id"] == "docs"][0]
expected = 0
excluded = 0
for rp in tracked:
    if not rp.startswith("docs/") or not bpg.is_text(rp):
        continue
    if rp.startswith(self_prefix):
        excluded += 1
        continue
    expected += bpg.line_count(os.path.join(ROOT, rp))
check(docs_row["lines"] == expected,
      "the docs line total is recomputed independently and matches "
      "(%d vs %d)" % (docs_row["lines"], expected))
check(excluded > 0 and docs_row.get("lines_excluded_self") == excluded,
      "the %d files this generator writes are counted but their lines are "
      "NOT -- otherwise the graph measures itself and --check can never go "
      "green" % excluded)
check(sum(r.get("lines_excluded_self", 0) for r in data1["scale"]) == excluded,
      "...and nothing outside the output directory is excluded from line "
      "counting, which would understate the project silently")

# ==========================================================================
print("\n[B] truth -- every published constant re-read by a second method")
# ==========================================================================
# Deliberately NOT bpg's regexes: a plain line scan, so a shared
# misreading cannot hide in both.
def naive_c_define(relpath, name):
    for line in read(os.path.join(ROOT, relpath)).splitlines():
        s = line.strip()
        if s.startswith("#define") and re.match(r"#define\s+%s\b" % re.escape(name), s):
            rest = s.split(name, 1)[1]
            rest = rest.split("/*")[0].split("//")[0].strip()
            return rest
    return None


def naive_cs_const(relpath, name):
    for line in read(os.path.join(ROOT, relpath)).splitlines():
        s = line.strip()
        if ("const" in s or "readonly" in s) and re.search(
                r"\b%s\s*=" % re.escape(name), s):
            return s.split("=", 1)[1].split("//")[0].strip().rstrip(";").strip()
    return None


published = {r["label"]: r for r in data1["limits"]}
check(all(r["value"] is not None for r in data1["limits"]),
      "every probed constant was actually found (%d/%d)"
      % (sum(1 for r in data1["limits"] if r["value"] is not None),
         len(data1["limits"])))

SECOND_OPINION = [
    ("LA_DIRECT_MAX_RATE", "c", "firmware/enf/enf_stm32_port.c", "LA_DIRECT_MAX_RATE"),
    ("ENF_MTU_PAYLOAD", "c", "firmware/enf/enf.h", "ENF_MTU_PAYLOAD"),
    ("ENF_LOGIC_STREAM_MAX_PAIRS", "c", "firmware/enf/enf.h",
     "ENF_LOGIC_STREAM_MAX_PAIRS"),
    ("LogicLaws.TimerClockHz", "cs",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs", "TimerClockHz"),
    ("LogicLaws.MaxDepth", "cs",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs", "MaxDepth"),
    ("AutoResumeMaxSamples", "cs",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "AutoResumeMaxSamples"),
]
for label, lang, path, sym in SECOND_OPINION:
    mine = (naive_c_define(path, sym) if lang == "c" else naive_cs_const(path, sym))
    theirs = published.get(label, {}).get("value")
    check(mine is not None and theirs is not None
          and mine.replace(" ", "") == theirs.replace(" ", ""),
          "%s: graph says %r, a second reader says %r" % (label, theirs, mine))

# the site a constant is published at must really contain it
for label, lang, path, sym in SECOND_OPINION:
    site = published.get(label, {}).get("site", "")
    if ":" not in site:
        check(False, "%s publishes a file:line site" % label)
        continue
    f, _, ln = site.rpartition(":")
    try:
        line = read(os.path.join(ROOT, f)).splitlines()[int(ln) - 1]
    except (ValueError, IndexError, IOError):
        line = ""
    check(sym in line, "%s's published site %s really contains it" % (label, site))

# the two 2,000,000s must both still be present -- the whole point of the
# HAZARD row is that they are equal and mean different things
rate = bpg._num(published["LA_DIRECT_MAX_RATE"]["value"])
count = bpg._num(published["AutoResumeMaxSamples"]["value"])
check(rate == 2000000 and count == 2000000,
      "both 2,000,000 constants are present and equal (rate=%r, count=%r)"
      % (rate, count))
check("samples/second" in published["LA_DIRECT_MAX_RATE"]["unit"]
      and published["AutoResumeMaxSamples"]["unit"] == "samples",
      "...and the graph records them in DIFFERENT units, which is the "
      "entire reason the row exists")

# hardware facts, re-read from the .ioc by hand
ioc = data1["hardware"]["cube_project"]
ioc_text = read(os.path.join(ROOT, ioc))
check("Mcu.Name=" + data1["hardware"]["mcu"]["part"] in ioc_text.replace("\r", ""),
      "the published part number is the one in %s" % ioc)
check(len(data1["hardware"]["pins"]) > 50,
      "the pin map is populated (%d pins)" % len(data1["hardware"]["pins"]))
check(any(r["region"] == "SDRAM" for r in data1["hardware"]["memory_regions"]),
      "the memory map includes the external SDRAM region")

# ==========================================================================
print("\n[C] staleness is detected -- the gate can fail")
# ==========================================================================
tmp = tempfile.mkdtemp(prefix="r708_")
try:
    rc_clean = bpg.main(["--out", tmp])
    check(rc_clean == 0, "a fresh generation into a scratch dir succeeds")
    rc_ok = bpg.main(["--out", tmp, "--check"])
    check(rc_ok == 0, "--check passes against output it just wrote")

    # mutate ONE character of ONE file
    victim = os.path.join(tmp, "01_SYSTEM_MAP.md")
    body = read(victim)
    with io.open(victim, "w", encoding="utf-8", newline="\n") as fh:
        fh.write(body.replace("System Map", "System Mop", 1))
    rc_bad = bpg.main(["--out", tmp, "--check"])
    check(rc_bad == 1, "--check FAILS when a generated file is hand-edited")

    # a missing file must also fail, not pass silently
    os.remove(victim)
    rc_missing = bpg.main(["--out", tmp, "--check"])
    check(rc_missing == 1, "--check FAILS when a generated file is deleted")
finally:
    shutil.rmtree(tmp, ignore_errors=True)

rc_repo = bpg.main(["--check"])
check(rc_repo == 0, "the graph committed under docs/project_graph is CURRENT")

# ==========================================================================
print("\n[D] the graph is well formed")
# ==========================================================================
nodes = data1["graph"]["nodes"]
edges = data1["graph"]["edges"]
ids = [n["id"] for n in nodes]
check(len(ids) == len(set(ids)), "node ids are unique (%d nodes)" % len(ids))

idset = set(ids)
dangling = sorted({e["from"] for e in edges if e["from"] not in idset}
                  | {e["to"] for e in edges if e["to"] not in idset})
check(not dangling,
      "every edge endpoint resolves to a node (%d edges)%s"
      % (len(edges), "" if not dangling else " -- dangling: %s" % dangling[:5]))

check(all(n.get("kind") for n in nodes), "every node carries a kind")
check(all(e.get("kind") for e in edges), "every edge carries a kind")

projects = data1["solution"]["projects"]
check("OcsFFT.Core" in projects and not projects["OcsFFT.Core"]["project_references"],
      "OcsFFT.Core depends on nothing in the solution -- the layering law")
check(projects.get("OcsFFT.Transport", {}).get("project_references") == ["OcsFFT.Core"],
      "OcsFFT.Transport depends on Core alone")

# the DAG must be acyclic
graph = {n: set(p["project_references"]) & set(projects) for n, p in projects.items()}
state = {}


def cyclic(n):
    if state.get(n) == 1:
        return True
    if state.get(n) == 2:
        return False
    state[n] = 1
    for m in sorted(graph.get(n, ())):
        if cyclic(m):
            return True
    state[n] = 2
    return False


check(not any(cyclic(n) for n in sorted(graph)),
      "the assembly dependency graph is acyclic")

check(data1["totals"]["tracked_files"] > 1000,
      "the scan saw the whole tree (%d tracked files)"
      % data1["totals"]["tracked_files"])
scale_files = sum(r["files"] for r in data1["scale"])
check(scale_files == data1["totals"]["tracked_files"],
      "the per-area breakdown accounts for EVERY tracked file "
      "(%d counted vs %d tracked)"
      % (scale_files, data1["totals"]["tracked_files"]))
# The sum alone CANNOT fail -- scan_scale ends with a catch-all bucket, so a
# broken area predicate still balances. The law that can fail is that the
# catch-all must stay EMPTY: every tracked file belongs to a named area.
unclassified = [r for r in data1["scale"] if r["id"] == "other"]
check(not unclassified,
      "no tracked file lands in the catch-all bucket -- an area predicate "
      "that silently drops files would understate the project%s"
      % ("" if not unclassified
         else " (%d unclassified)" % unclassified[0]["files"]))

# the FFT library owns its own graph; this one must not re-derive its internals
fft = data1["libraries"]["fft_lib"]
check(fft.get("headers") == 44 and fft.get("sources") == 41,
      "FFTA is reported as 44 headers / 41 sources (vendored CMSIS excluded) "
      "-- got %s / %s" % (fft.get("headers"), fft.get("sources")))
check(fft.get("functions_indexed", 0) > 200,
      "the FFTA function count is taken from the library's OWN graph "
      "(%s functions), not re-derived here" % fft.get("functions_indexed"))

# ==========================================================================
print("\n[E] positive control -- the cross-checks can actually fail")
# ==========================================================================
good = {r["check"]: r for r in data1["cross_checks"]}
check(len(good) >= 6, "the shipped tree produces %d cross-checks" % len(good))
check(good.get("host TimerClockHz == Cube timer clock", {}).get("verdict") == "ok",
      "on the shipped tree the host timer clock AGREES with Cube")

# now feed it a host that disagrees with the hardware
fake_limits = [dict(r) for r in data1["limits"]]
for r in fake_limits:
    if r["label"] == "LogicLaws.TimerClockHz":
        r["value"] = "216000000"
mutated = {r["check"]: r for r in
           bpg.scan_crosschecks(data1["hardware"], fake_limits)}
check(mutated.get("host TimerClockHz == Cube timer clock", {}).get("verdict")
      == "MISMATCH",
      "a host timer clock of 216 MHz against Cube's 240 MHz is reported as "
      "MISMATCH -- this is the defect class that breaks every decoder's "
      "timing at once, protocol-agnostically")

# and a rate that no longer divides the clock exactly
fake2 = [dict(r) for r in data1["limits"]]
for r in fake2:
    if r["label"] == "LogicLaws.TimerClockHz":
        r["value"] = "250000000"
m2 = {r["check"]: r for r in bpg.scan_crosschecks(data1["hardware"], fake2)}
check(m2.get("preset LA rates divide the timer clock exactly", {}).get("verdict")
      == "INEXACT",
      "a 250 MHz timer clock makes 3 MS/s-class divisors inexact and is "
      "reported as INEXACT")

# and a stream slice that no longer fits one datagram
fake3 = [dict(r) for r in data1["limits"]]
for r in fake3:
    if r["label"] == "ENF_LOGIC_STREAM_MAX_PAIRS":
        r["value"] = "400u"
m3 = {r["check"]: r for r in bpg.scan_crosschecks(data1["hardware"], fake3)}
check(m3.get("one LA stream slice fits one datagram", {}).get("verdict") == "OVERFLOW",
      "raising STREAM_MAX_PAIRS to 400 overflows the 1472-byte payload "
      "ceiling and is reported as OVERFLOW")

# the HAZARD row must disappear when the ambiguity does
fake4 = [dict(r) for r in data1["limits"]]
for r in fake4:
    if r["label"] == "AutoResumeMaxSamples":
        r["value"] = "3000000"
m4 = {r["check"]: r for r in bpg.scan_crosschecks(data1["hardware"], fake4)}
check(m4.get("LA_DIRECT_MAX_RATE vs AutoResumeMaxSamples", {}).get("verdict") == "ok",
      "the HAZARD row is a real comparison, not a hard-coded warning: it "
      "goes quiet when the two numbers stop being equal")

# ==========================================================================
print("\n[F] the curated half is never overwritten")
# ==========================================================================
CURATED = ["README.md", "MEMORY.md", "GAPS_AND_DEBT.md"]
for name in CURATED:
    p = os.path.join(OUT, name)
    check(os.path.exists(p), "curated file %s exists" % name)
    check(name not in bpg.GENERATED_FILES,
          "...and the generator does NOT list %s as an output" % name)

mem = read(os.path.join(OUT, "MEMORY.md"))
check("source samples" in mem and "pyramid" in mem.lower(),
      "MEMORY.md states the display boundary (the law a renderer change "
      "is most likely to break)")
check("net10.0" in mem and ("LangVersion" in mem or "7.3" in mem),
      "MEMORY.md states the platform ceiling a proposal must respect")
check("2.7" in mem,
      "MEMORY.md carries the measured rejections, so an agent does not "
      "re-propose the 2.7x-slower fusion")

gaps = read(os.path.join(OUT, "GAPS_AND_DEBT.md"))
check("2 MS/s" in gaps or "2 MS" in gaps,
      "GAPS_AND_DEBT.md names the open >2 MS/s decode defect")
check("REPO_MAP" in gaps,
      "...and records that the older hand-written map is stale")

for name in bpg.GENERATED_FILES:
    if not name.endswith(".md"):
        continue
    body = read(os.path.join(OUT, name))
    check(body.startswith("<!-- GENERATED FILE"),
          "%s carries the do-not-edit banner" % name)

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
