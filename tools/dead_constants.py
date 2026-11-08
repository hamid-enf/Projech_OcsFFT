# -*- coding: utf-8 -*-
"""R641 — a constant that outlives its own fix.

C40 was the P0 where the Logic Analyzer decoded only the newest 250,000
samples of a record that can hold 26.9 billion. R603 fixed it: the cap
was replaced by a planned span menu, and verify_checkout.py has pinned
the old call as MUST-BE-ABSENT ever since.

The call went. The constant did not.

    private const int LiveDecodeMaxSamples = 250000;

It sat in LogicAnalyzerWindow.xaml.cs for 38 rounds, referenced by
nothing, still reading exactly like the bug it was named for. Anyone
grepping the source to check whether C40 was really fixed found the
number sitting there and could reasonably conclude it was not. That is
the cost of a dead constant: not bytes, but a false answer to a question
someone was right to ask.

WHY THIS NEEDS A MEASUREMENT AND NOT A GREP. Run "which private consts
has nobody referenced" over the App and three names come back. One is
the C40 leftover. The other two are SrcScopeCh2 and SrcScopeCh3, and
they are NOT dead:

    private const int SrcScopeCh1 = 0;
    private const int SrcScopeCh2 = 1;      <- "unreferenced"
    private const int SrcScopeCh3 = 2;      <- "unreferenced"
    private const int SrcScopeCh4 = 3;
    ...
    if (src >= SrcScopeCh1 && src <= SrcScopeCh4)

The code consumes that family as a RANGE, so the interior members are
load-bearing exactly by existing: they are what makes 1 and 2 named
indices instead of an unexplained gap between 0 and 3. A reference count
cannot see this, and a tool that obeyed the reference count would delete
them and make the code worse - the same error R639 refused when a
reference count called the native engine's uniform record dead.

So the interior rule is DERIVED, not declared. A constant is exempt when
its own family proves it: same prefix, consecutive values, and one line
of source that tests the family's endpoints against each other.

AND ONE EXEMPTION THE SOURCE CANNOT DERIVE. WhdrPrepared = 0x2 in
WaveOutSpeaker.cs is referenced by no code and must stay. R217 caught a
total-silence-no-error bug there: WHDR_PREPARED is set by
waveOutPrepareHeader and must survive, because wiping Flags destroyed it
and every waveOutWrite came back "not prepared". The constant names the
bit the code must NEVER assign. Its value is that it is written down,
which is the one kind of usefulness a reference count is blind to by
construction.

That is why RECORDED exists, and why it is not a courtesy: an entry
needs a reason here AND a real explanation standing next to the
declaration in the source, so the exemption cannot become a bare name on
a list that outlives whatever justified it.
"""

import collections
import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")

DECL = re.compile(
    r"^\s*private\s+(?:static\s+)?(?:readonly\s+)?const\s+"
    r"[A-Za-z0-9_<>\[\]\.]+\s+([A-Za-z_][A-Za-z0-9_]*)\s*=\s*([^;]+);")

# An exemption belongs here only when the source cannot prove it
# structurally, and each one must still be explained AT the declaration -
# enforced below, not trusted.
RECORDED = {
    "WhdrPrepared":
        "R217: WHDR_PREPARED is set by waveOutPrepareHeader and must "
        "survive every refill; wiping Flags destroyed it and every "
        "waveOutWrite returned 'not prepared' - total silence with no "
        "error. The constant names the bit the code must never assign, "
        "so being unreferenced is exactly its job.",
}
MIN_COMMENT = 120   # characters of explanation required at the declaration


def _int(text):
    text = text.strip()
    try:
        return int(text, 0)
    except ValueError:
        return None


def explained(text, index, window=10):
    """A RECORDED constant must carry its reason where a reader will meet
    it: a comment block immediately above the declaration, long enough to
    be an argument."""
    lines = text.split("\n")
    body = []
    j = index - 1
    while j >= 0 and j >= index - window:
        stripped = lines[j].strip()
        if stripped.startswith("//") or stripped.startswith("///"):
            body.append(stripped.lstrip("/").strip())
            j -= 1
            continue
        break
    return sum(len(b) for b in body) >= MIN_COMMENT


def census(sources):
    """sources: {path: text}. Pure, so the laws can mutate copies in
    memory instead of editing the repository - R640 learned that the
    hard way."""
    decls = []                       # (path, line_index, name, value)
    for path in sorted(sources):
        for i, line in enumerate(sources[path].split("\n")):
            m = DECL.match(line)
            if m:
                decls.append((path, i, m.group(1), _int(m.group(2))))

    # One tokenisation of the whole corpus instead of a scan per name:
    # the nested form cost a hundred seconds, which is a hundred seconds
    # the battery pays on every run.
    tokens = collections.Counter()
    for text in sources.values():
        tokens.update(re.findall(r"[A-Za-z_][A-Za-z0-9_]*", text))
    declared_times = collections.Counter(d[2] for d in decls)
    uses = {}
    for path, i, name, _value in decls:
        # Every declaration line spends one occurrence on the name
        # itself; a name declared in two files is credited to both, which
        # can only make this census MORE forgiving, never less.
        uses[(path, name)] = tokens[name] - declared_times[name]

    unused = [d for d in decls if uses[(d[0], d[2])] == 0]

    # --- the interior rule, derived from the family itself.
    interior, dead, recorded, why = [], [], [], {}
    for path, i, name, value in unused:
        prefix = re.match(r"^(.*?)(\d+)$", name)
        if prefix is None or value is None:
            if name in RECORDED and explained(sources[path], i):
                recorded.append((path, i, name))
                continue
            dead.append((path, i, name))
            continue
        stem = prefix.group(1)
        family = [d for d in decls
                  if d[0] == path and d[2].startswith(stem)
                  and re.match(r"^" + re.escape(stem) + r"\d+$", d[2])
                  and d[3] is not None]
        used = [d for d in family if uses[(d[0], d[2])] > 0]
        values = sorted(d[3] for d in family)
        consecutive = (len(values) > 2
                       and values == list(range(values[0], values[0] + len(values))))
        lo = min((d[3] for d in used), default=None)
        hi = max((d[3] for d in used), default=None)
        inside = (lo is not None and hi is not None and lo < value < hi)
        bounded = False
        if used:
            lo_name = [d[2] for d in used if d[3] == lo][0]
            hi_name = [d[2] for d in used if d[3] == hi][0]
            for line in sources[path].split("\n"):
                if lo_name in line and hi_name in line and (
                        ">=" in line or "<=" in line or "<" in line):
                    bounded = True
                    why[name] = line.strip()
                    break
        if consecutive and inside and bounded:
            interior.append((path, i, name))
        elif name in RECORDED and explained(sources[path], i):
            recorded.append((path, i, name))
        else:
            dead.append((path, i, name))

    return {"declarations": decls, "unused": unused, "interior": interior,
            "recorded": recorded, "dead": dead, "why": why}


def read_sources():
    out = {}
    for root, _dirs, files in os.walk(SRC):
        for name in files:
            if name.endswith(".cs") or name.endswith(".xaml"):
                path = os.path.join(root, name)
                out[os.path.relpath(path, ROOT)] = io.open(
                    path, encoding="utf-8-sig", errors="replace").read()
    return out


def main():
    sources = read_sources()
    c = census(sources)
    print("=" * 70)
    print("private constants - declared, and actually reached (R641)")
    print("=" * 70)
    print("  private const declarations        : %d" % len(c["declarations"]))
    print("  referenced by nobody              : %d" % len(c["unused"]))
    print("  of those, interior of a used RANGE: %d" % len(c["interior"]))
    print("  of those, recorded with a reason  : %d" % len(c["recorded"]))
    print("  of those, genuinely DEAD          : %d" % len(c["dead"]))
    if c["interior"]:
        print()
        print("  kept, because the family proves them load-bearing:")
        for path, i, name in c["interior"]:
            print("    %-22s %s:%d" % (name, os.path.basename(path), i + 1))
            if name in c["why"]:
                print("        the range that reads them: %s"
                      % c["why"][name][:70])
    if c["recorded"]:
        print()
        print("  kept, because the source cannot prove it but a round can:")
        for path, i, name in c["recorded"]:
            print("    %-22s %s:%d" % (name, os.path.basename(path), i + 1))
            print("        %s" % RECORDED[name][:66])
    print()
    print("=" * 70)
    if c["dead"]:
        for path, i, name in c["dead"]:
            print("FAIL: %s (%s:%d) is a private const nobody references. "
                  "Delete it, or give it a reason the source can prove."
                  % (name, path, i + 1))
        print("=" * 70)
        return 1
    print("OK: every private constant is reached, is the interior of a "
          "range the source itself tests, or is recorded AND explained "
          "where it stands.")
    print("=" * 70)
    return 0


if __name__ == "__main__":
    sys.exit(main())
