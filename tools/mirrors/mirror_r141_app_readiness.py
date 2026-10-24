# R141 mirror -- App compile-readiness, anticipated sandbox-side.
# After R140's CS0246 (Core now binds per the bench's own log), the
# next surface his compiler reaches is OcsFFT.App (+ Charting/
# Licensing/Transport/tests as Core consumers). This census checks,
# mechanically, everything grep CAN know before that build:
#   (1) the R140 scope law generalized to EVERY .cs under src -- a
#       private nested type may be used only inside an owner class
#       that declares a type of that name (both namespace layouts);
#   (2) the campaign's removed public surface is exactly the deleted
#       decoys and nothing in the whole repo names them any more;
#   (3) every identifier the campaign's App hunks introduced or
#       re-pointed resolves to a real declaration (the table below
#       was adjudicated against the tree line-by-line);
#   (4) the campaign touched no .xaml and only three App files.
# What grep still cannot know (overload resolution, generics) stays
# the bench compiler's word -- this only shortens his next log.
import os
import re
import subprocess
import sys
from collections import defaultdict

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
fails = []
skipped = []


def check(name, cond, detail=""):
    print(("PASS  " if cond else "FAIL  ") + name + (("  | " + detail) if detail else ""))
    if not cond:
        fails.append(name)


def read(rel):
    with open(os.path.join(ROOT, rel), encoding="utf-8-sig") as f:
        return f.read()


# ---- (1) the scope census over all of src -----------------------------------
def census_file(path):
    with open(path, encoding="utf-8-sig") as f:
        lines = f.read().split("\n")
    file_scoped = any(re.match(r"^\s*namespace\s+[\w.]+;\s*$", ln) for ln in lines[:60])
    top_indent = "" if file_scoped else "    "
    nested_indent = "    " if file_scoped else "        "
    top_re = re.compile(r"^" + top_indent +
                        r"(?:internal|public|private)?\s*(?:static\s+|sealed\s+|abstract\s+|partial\s+)*class\s+(\w+)")
    nested_re = re.compile(r"^" + nested_indent +
                            r"private\s+(?:sealed\s+|static\s+|abstract\s+)*class\s+(\w+)")
    owners = [(i, m.group(1)) for i, ln in enumerate(lines, 1) if (m := top_re.match(ln))]
    helpers = [(m.group(1), i) for i, ln in enumerate(lines, 1) if (m := nested_re.match(ln))]
    if not helpers:
        return []
    if not owners:
        return ["LAYOUT: %s has private nested helpers but no owner map (adjudicate)" % path]
    regions = [(s, owners[j + 1][0] - 1 if j + 1 < len(owners) else len(lines), n)
               for j, (s, n) in enumerate(owners)]

    def owner_of(line):
        for s, e, n in regions:
            if s <= line <= e:
                return n
        return None

    declaring = defaultdict(set)
    for hname, decl in helpers:
        declaring[hname].add(owner_of(decl))
    code = [ln[:ln.find("//")] if "//" in ln else ln for ln in lines]
    problems = []
    for hname, decl in helpers:
        pat = re.compile(r"\b" + re.escape(hname) + r"\b")
        for i, ln in enumerate(code, 1):
            if pat.search(ln) and owner_of(i) not in declaring[hname]:
                problems.append("%s: private helper %s (declared in %s, line %d) "
                                "used at line %d (owner: %s)"
                                % (os.path.relpath(path, ROOT), hname,
                                   owner_of(decl), decl, i, owner_of(i)))
    return problems


src = os.path.join(ROOT, "OcsFFT_Solution", "src")
all_problems = []
file_count = 0
for dirpath, _dirs, files in os.walk(src):
    if os.sep + "obj" + os.sep in dirpath or dirpath.endswith("obj"):
        continue
    for fn in files:
        if fn.endswith(".cs") and not fn.endswith(".g.cs"):
            file_count += 1
            all_problems.extend(census_file(os.path.join(dirpath, fn)))
check("scope census over %d src .cs files: no private nested helper escapes its owner"
      % file_count, not all_problems, "; ".join(all_problems[:8]))

# ---- (3) the identifier-resolution table (adjudicated line-by-line) ---------
scope_ch = read("OcsFFT_Solution/src/OcsFFT.Core/Signals/ScopeChannel.cs")
app = read("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
xaml = read("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml")
rules = read("OcsFFT_Solution/src/OcsFFT.Core/Signals/WaveformRules.cs")
edge = read("OcsFFT_Solution/src/OcsFFT.Core/Signals/EdgeTrigger.cs")
mm = read("OcsFFT_Solution/src/OcsFFT.Core/Signals/MeasurementMath.cs")

def between(text, start_pat, item_pat, end_pat, label):
    """line(item) must sit below line(start) and above line(end)."""
    ls = text.split("\n")
    si = next((i for i, l in enumerate(ls) if re.search(start_pat, l)), None)
    ii = next((i for i, l in enumerate(ls) if re.search(item_pat, l)), None)
    ei = next((i for i, l in enumerate(ls)
               if si is not None and i > si and re.search(end_pat, l)), len(ls))
    ok = si is not None and ii is not None and si < ii < ei
    check(label, ok, "start=%s item=%s end=%s" % (si, ii, ei))

check("R126/A-03: _sources is ISampleSource[] and SetSampleRate(double) exists",
      "private readonly ISampleSource[] _sources" in app
      and "_chanCfg[ch].SetSampleRate(_sources[ch].SampleRateHz);" in app
      and "public void SetSampleRate(double sampleRateHz)" in scope_ch)
between(scope_ch, r"public sealed class ScopeChannel\b", r"public struct FilterState\b",
        r"^    (public|internal)\s+.*\b(class|struct|enum|interface)\s+\w+",
        "R131: FilterState is nested inside ScopeChannel (ScopeChannel.FilterState resolves)")
check("R131: Capture/Restore/Prime sit on ScopeChannel with the used signatures",
      all(s in scope_ch for s in ("public FilterState CaptureFilterState()",
                                  "public void RestoreFilterState(FilterState state)",
                                  "public void Prime(double firstRawSample)"))
      and "_chanCfg[ch].CaptureFilterState()" in app
      and "_chanCfg[ch].Prime(window[0]);" in app
      and "_chanCfg[ch].RestoreFilterState(saved);" in app)
check("R129/A-13: TriggerEdge.Both exists and BothEdges is WaveformRule's field",
      "Both = 2" in edge and "edge == TriggerEdge.Both" in app)
between(rules, r"public sealed class WaveformRule\b", r"public bool BothEdges;",
        r"^    (public|internal)\s+.*\b(class|struct|enum|interface)\s+\w+",
        "R129: BothEdges is declared inside WaveformRule")
sites = [l for l in app.split("\n") if "NthEdgeRule(" in l and "//" not in l.split("NthEdgeRule(")[0]]
check("R129: NthEdgeRule has exactly definition + 2 calls, all on the new signature",
      len(sites) == 3
      and "private static WaveformRule NthEdgeRule(double level, TriggerEdge edge, int nth)" in app
      and "bool rising" not in app.split("NthEdgeRule")[1][:80],
      "sites=%d" % len(sites))
check("R126/AS-01: TopBase(x, i0, i1, out top, out baseLevel) and the call passes (out max, out min)",
      "public static void TopBase(double[] x, int i0, int i1, out double top, out double baseLevel)" in mm
      and "MeasurementMath.TopBase(scan, scan0, scan1, out max, out min);" in app)
items = re.search(r'x:Name="TrigEdgeCombo".*?</ComboBox>', xaml, re.S)
check("R129/A-12: TrigEdgeCombo's XAML items are ComboBoxItem (the relabel casts are safe)",
      items is not None and items.group(0).count("<ComboBoxItem") == 3
      and '((ComboBoxItem)TrigEdgeCombo.Items[0]).Content' in app)

harness = read("OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTest.cs")
core_csproj = read("OcsFFT_Solution/src/OcsFFT.Core/OcsFFT.Core.csproj")
check("the SelfTest public surface the App binds is intact (RegisterExternal/RunAll); "
      "no InternalsVisibleTo widens it",
      "public static void RegisterExternal(string name, string section, Action run)" in harness
      and "public static SelfTestResult RunAll(" in harness
      and "InternalsVisibleTo" not in core_csproj)

# ---- (2)+(4) the campaign-diff census (git; loud skip without it) -----------
def git(*args):
    return subprocess.run(["git", "-C", ROOT] + list(args),
                          capture_output=True, text=True, timeout=300)

try:
    BASE = "4596bd6"
    # R144: the census is a CLOSED statement about the finished V3
    # campaign + its certification rounds. It used to diff
    # BASE..HEAD open-endedly -- green at R143's battery only
    # because R143 was still uncommitted; R143's own legitimate
    # App/tests touches (SelfTestWindow, the console runner)
    # armed it, and it detonated in R144's battery. Closed at
    # ae0858ae (R142, the campaign's certified end); later rounds
    # touch App/tests under their own laws (R143 #409, R144 #410).
    END = "ae0858ae"
    if (git("cat-file", "-e", BASE + "^{commit}").returncode != 0
            or git("cat-file", "-e", END + "^{commit}").returncode != 0):
        raise RuntimeError("shallow git clone without historical range %s..%s" % (BASE, END))
    app_files = sorted(git("diff", "--name-only", BASE + ".." + END, "--",
                           "OcsFFT_Solution/src/OcsFFT.App/").stdout.split())
    check("campaign touched exactly 3 App files (csproj stamp + 2 code-behind)",
          app_files == ["OcsFFT_Solution/src/OcsFFT.App/OcsFFT.App.csproj",
                        "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
                        "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs"],
          str(app_files))
    xaml_touched = git("diff", "--name-only", BASE + ".." + END, "--", "*.xaml").stdout.strip()
    check("campaign touched zero .xaml", xaml_touched == "", str(xaml_touched))
    others = git("diff", "--name-only", BASE + ".." + END, "--",
                 "OcsFFT_Solution/src/OcsFFT.Charting", "OcsFFT_Solution/src/OcsFFT.Licensing",
                 "OcsFFT_Solution/src/OcsFFT.Transport", "OcsFFT_Solution/tests").stdout.strip()
    check("campaign touched zero Charting/Licensing/Transport/tests files", others == "", str(others))
    diff = git("diff", BASE + ".." + END, "--", "OcsFFT_Solution/src/OcsFFT.Core/Signals/").stdout
    removed = [l for l in diff.split("\n")
               if l.startswith("-") and not l.startswith("---")
               and re.search(r"\b(public|internal)\b", l)
               and ("(" in l or re.search(r"\b(class|struct|enum|interface)\b", l)
                    or re.search(r";\s*$", l))
               and "///" not in l]
    removed_names = [l.strip() for l in removed]
    decoy_only = all(("PulseWidthTrigger" in l or "RuntTrigger" in l
                      or l in ("-        public void Reset()", "-        public long Feed(long index, double sample)"))
                     for l in removed_names)
    check("the only removed public surface is the two deleted decoys (2 classes, 6 members)",
          decoy_only and len(removed_names) == 8, "; ".join(removed_names))
    naming = subprocess.run(["grep", "-rn", "PulseWidthTrigger\\|RuntTrigger",
                             "--include=*.cs", "--include=*.xaml",
                             os.path.join(ROOT, "OcsFFT_Solution")],
                            capture_output=True, text=True).stdout.strip()
    check("nothing in the whole solution names the deleted decoys", naming == "", naming[:200])
except Exception as ex:  # no git (zip export): the tree laws above still ran
    skipped.append("git census: %r" % ex)
    print("SKIP  git census: %r" % ex)

print()
if fails:
    print("R141 MIRROR: FAILURES: %s" % fails)
elif skipped:
    print("R141 MIRROR: ALL PASS (skipped: %s)" % "; ".join(skipped))
else:
    print("R141 MIRROR: ALL PASS")
sys.exit(1 if fails else 0)
