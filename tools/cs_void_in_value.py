# -*- coding: utf-8 -*-
"""
ENF OcsFFT - tools/cs_void_in_value.py

R606. A guard for ONE compiler error, because this bench keeps paying
for it: a method that returns `void`, used where a value is wanted.

    public void Feed(int word, IList<HwDecodeFrame> into, int cap) { ... }
    ...
    int n = Feed(word, sink, capacity);     // CS0029

That shipped in R605 and cost the owner a build. There is no .NET
toolchain in this sandbox, so the full compiler cannot be the safety
net - but this particular mistake is mechanically findable, and once
found it can never ship again.

WHAT IT FLAGS, and nothing else
-------------------------------
A call `Name(...)` is reported only when ALL of these hold:

  * the call is UNQUALIFIED (or `this.`/`base.`), so it must resolve
    inside the enclosing type's own chain - a name-global model is
    useless here, because `Transform` is void in FftEngine and returns
    double[] in OscilloscopeWindow, and
  * every declaration of `Name` reachable in that chain is `void`, and
  * the call sits in one of three unambiguous value positions:
        <type> <ident> = Name(...)        an initialiser
        <ident> = Name(...)               an assignment
        return Name(...)                  CS0127 in a void method too
        Name(...) == / != / < / > ...     a comparison
  * and the enclosing member is not expression-bodied with `=>`,
    where `void` really is legal.

Conservative by construction: it would rather miss one than invent one.
Run standalone, or through tools/static_checks.py.
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")

# names that are void by contract and whose call sites are never values
RETURN_TYPES = r"(?:void|int|long|uint|ulong|short|ushort|byte|sbyte|bool|float|" \
               r"double|decimal|char|string|object|var|[A-Z][A-Za-z0-9_]*" \
               r"(?:<[^<>()=;{}]*>)?(?:\?|\[\])*)"

DECL = re.compile(
    r"(?:^|[;{}\n])\s*"
    r"(?:\[[^\]\n]*\]\s*)*"
    r"((?:public|private|protected|internal|static|sealed|override|virtual|"
    r"abstract|extern|unsafe|async|new|partial|readonly)\s+)*"
    r"(" + RETURN_TYPES + r")\s+"
    r"([A-Za-z_][A-Za-z0-9_]*)\s*"
    r"(?:<[^<>()]*>\s*)?"
    r"\("
)


def strip_code(text):
    """Blank out comments and string/char literals, keeping offsets."""
    out = []
    i, n, state = 0, len(text), 0
    while i < n:
        c = text[i]
        if state == 0:
            if c == "/" and i + 1 < n and text[i + 1] == "/":
                state = 1
                out.append("  ")
                i += 2
                continue
            if c == "/" and i + 1 < n and text[i + 1] == "*":
                state = 2
                out.append("  ")
                i += 2
                continue
            if c == '"':
                if i >= 1 and text[i - 1] == "@":
                    state = 4
                else:
                    state = 3
                out.append(" ")
                i += 1
                continue
            if c == "'":
                state = 5
                out.append(" ")
                i += 1
                continue
            out.append(c)
        elif state == 1:
            out.append("\n" if c == "\n" else " ")
            if c == "\n":
                state = 0
        elif state == 2:
            if c == "*" and i + 1 < n and text[i + 1] == "/":
                state = 0
                out.append("  ")
                i += 2
                continue
            out.append("\n" if c == "\n" else " ")
        elif state == 3:
            if c == "\\":
                out.append("  ")
                i += 2
                continue
            out.append("\n" if c == "\n" else " ")
            if c == '"':
                state = 0
        elif state == 4:
            out.append("\n" if c == "\n" else " ")
            if c == '"':
                state = 0
        elif state == 5:
            if c == "\\":
                out.append("  ")
                i += 2
                continue
            out.append("\n" if c == "\n" else " ")
            if c == "'":
                state = 0
        i += 1
    return "".join(out)


KEYWORDS = set("""if else for foreach while switch catch lock using return
new typeof sizeof nameof checked unchecked fixed do try finally throw
case default base this get set add remove yield where select from
lock await out ref in is as not and or""".split())

TYPE_DECL = re.compile(
    r"(?:^|[;{}\n])\s*(?:\[[^\]\n]*\]\s*)*"
    r"(?:(?:public|private|protected|internal|static|sealed|abstract|partial|"
    r"unsafe|new|readonly|ref)\s+)*"
    r"(class|struct|interface)\s+([A-Za-z_][A-Za-z0-9_]*)"
    r"(?:<[^<>()]*>)?\s*"
    r"(?::\s*(?P<bases>[^{\n]+))?")


def type_spans(code):
    """[(name, bases, open_brace_index, close_brace_index)] for every type."""
    spans = []
    for m in TYPE_DECL.finditer(code):
        name = m.group(2)
        bases = []
        if m.group("bases"):
            for b in m.group("bases").split(","):
                b = b.strip().split("<")[0].split(".")[-1].strip()
                if b:
                    bases.append(b)
        brace = code.find("{", m.end())
        if brace < 0:
            continue
        depth, i, n = 0, brace, len(code)
        while i < n:
            if code[i] == "{":
                depth += 1
            elif code[i] == "}":
                depth -= 1
                if depth == 0:
                    break
            i += 1
        spans.append((name, bases, brace, i))
    return spans


def innermost(spans, at):
    best, width = None, None
    for name, bases, lo, hi in spans:
        if lo <= at <= hi:
            w = hi - lo
            if width is None or w < width:
                best, width = name, w
    return best


def build_model(files):
    """type name -> (set of bases, {method name -> set of return types})."""
    model = {}
    for path, code in files:
        spans = type_spans(code)
        for name, bases, lo, hi in spans:
            bag = model.setdefault(name, [set(), {}])
            bag[0].update(bases)
        for m in DECL.finditer(code):
            ret, name = m.group(2), m.group(3)
            if name in KEYWORDS or ret == name:
                continue
            owner = innermost(spans, m.start(3))
            if owner is None:
                continue
            model.setdefault(owner, [set(), {}])[1].setdefault(name, set()).add(ret)
    return model


def resolve(model, type_name, method, seen=None):
    """Return the set of return types for `method` across the type chain,
    or None when the chain never declares it (framework base, extension
    method, delegate field - all out of scope)."""
    if seen is None:
        seen = set()
    if type_name in seen or type_name not in model:
        return None
    seen.add(type_name)
    bases, methods = model[type_name]
    found = set(methods.get(method, ()))
    for b in bases:
        sub = resolve(model, b, method, seen)
        if sub:
            found |= sub
    return found or None


VALUE_CALL = re.compile(
    r"(?P<lead>"
    r"(?:[A-Za-z_][A-Za-z0-9_<>,\[\]\.\?]*\s+[A-Za-z_][A-Za-z0-9_]*\s*=(?!=)\s*)"
    r"|(?:[A-Za-z_][A-Za-z0-9_\.\[\]]*\s*=(?!=)\s*)"
    r"|(?:\breturn\s+)"
    r")"
    r"(?P<qual>(?:this|base)\.)?"
    r"(?P<name>[A-Za-z_][A-Za-z0-9_]*)\s*\("
)

COMPARE_CALL = re.compile(
    r"(?:^|[^\w.])(?P<qual>(?:this|base)\.)?"
    r"(?P<name>[A-Za-z_][A-Za-z0-9_]*)\s*\((?P<args>[^()]*)\)\s*(?:==|!=|>=|<=)")


def member_is_expression_bodied(code, at):
    """True when the call sits to the right of a `=>` on the same member,
    where `void` really is legal."""
    line_start = code.rfind("\n", 0, at) + 1
    head = code[max(0, line_start - 240):at]
    arrow = head.rfind("=>")
    if arrow < 0:
        return False
    return ";" not in head[arrow:] and "{" not in head[arrow:]


def scan(paths=None):
    """Return (problems, files scanned, void-only methods modelled)."""
    files = []
    roots = paths if paths else [SRC]
    for root in roots:
        for base, dirs, names in os.walk(root):
            dirs[:] = [d for d in dirs if d not in ("bin", "obj", ".vs")]
            for name in sorted(names):
                if not name.endswith(".cs"):
                    continue
                path = os.path.join(base, name)
                with io.open(path, encoding="utf-8-sig", errors="replace") as fh:
                    files.append((path, strip_code(fh.read())))

    model = build_model(files)
    nvoid = sum(1 for _, (_, ms) in model.items()
                for n, rs in ms.items() if rs == {"void"})

    problems = []
    for path, code in files:
        rel = os.path.relpath(path, ROOT).replace(os.sep, "/")
        spans = type_spans(code)

        def verdict(at, name):
            owner = innermost(spans, at)
            if owner is None:
                return False
            rets = resolve(model, owner, name)
            return rets is not None and rets == {"void"}

        for m in VALUE_CALL.finditer(code):
            name = m.group("name")
            if name in KEYWORDS:
                continue
            if m.group("lead").strip().startswith("new "):
                continue
            if member_is_expression_bodied(code, m.start("name")):
                continue
            if not verdict(m.start("name"), name):
                continue
            line = code.count("\n", 0, m.start("name")) + 1
            problems.append(rel + ":" + str(line) + " uses the result of `"
                            + name + "(...)`, which is declared void "
                            "(CS0029/CS0127)")
        for m in COMPARE_CALL.finditer(code):
            name = m.group("name")
            if name in KEYWORDS:
                continue
            if not verdict(m.start("name"), name):
                continue
            line = code.count("\n", 0, m.start("name")) + 1
            problems.append(rel + ":" + str(line) + " compares `" + name
                            + "(...)`, which is declared void (CS0019)")
    return sorted(set(problems)), len(files), nvoid


def selftest():
    """Anti-vacuity. The detector must find the exact shape that shipped in
    R605, must stay silent on the legal shapes, and must NOT be fooled by
    two different classes sharing a method name."""
    bad = """
    class Twin {
        public void Feed(int w) { }
        public int Run() { int n = Feed(3); return n; }
    }
    """
    good = """
    class Twin {
        public void Feed(int w) { }
        public void Run() { Feed(3); }
        public void Tiny() => Feed(4);
        public int Count(int w) { return w; }
        public int Other() { int n = Count(1); return n; }
    }
    """
    collide = """
    class Engine { private static void Transform(double[] re) { } }
    class Window {
        private double[] Transform(int ch) { return null; }
        void Use() { double[] t = Transform(0); }
    }
    """
    inherit = """
    class Base { protected void Emit(int w) { } }
    class Leaf : Base { int Use() { int n = Emit(1); return n; } }
    """
    def run(src):
        files = [("t.cs", strip_code(src))]
        model = build_model(files)
        spans = type_spans(files[0][1])
        out = []
        for m in VALUE_CALL.finditer(files[0][1]):
            nm = m.group("name")
            if nm in KEYWORDS or member_is_expression_bodied(files[0][1], m.start("name")):
                continue
            owner = innermost(spans, m.start("name"))
            rets = resolve(model, owner, nm) if owner else None
            if rets is not None and rets == {"void"}:
                out.append(nm)
        return out

    assert run(bad) == ["Feed"], run(bad)
    assert run(good) == [], run(good)
    assert run(collide) == [], run(collide)
    assert run(inherit) == ["Emit"], run(inherit)
    return True


if __name__ == "__main__":
    selftest()
    problems, nfiles, nvoid = scan()
    print("cs_void_in_value: scanned " + str(nfiles) + " .cs files, "
          + str(nvoid) + " void methods modelled by declaring type")
    if problems:
        for p in problems:
            print("  " + p)
        print("cs_void_in_value: " + str(len(problems)) + " void-as-value use(s)")
        sys.exit(1)
    print("cs_void_in_value: no void-as-value uses found")
