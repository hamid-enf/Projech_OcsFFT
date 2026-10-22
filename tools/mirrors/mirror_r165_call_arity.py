#!/usr/bin/env python3
# =====================================================================
# mirror_r165_call_arity.py — R165: the split view's third shape
# ---------------------------------------------------------------------------
# Three of his last rounds were the same mistake wearing different clothes:
#   R162  CS0136  one local name declared twice in nested scopes
#   R164  CS0111  one member declared twice across partial files
#   R165  ...     a call that no declaration can accept (CS7036/CS1501)
# The first two are guarded. This mirror pins the third guard's DISCRIMINATION,
# not just its silence on today's tree: a guard that never fires is worthless,
# and a guard that fires on legal code is worse.
#
# Every trap below was met on the real tree before it was solved:
#   - a masked string is whitespace -> `Corrupt("why")` read as zero arguments
#   - `Dictionary<string, object>` carries a comma that is not a separator
#   - an optional parameter makes two different calls legal
#   - `params` makes any number legal
#   - the declaration itself looks exactly like a call
# =====================================================================
import importlib.util
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
CHECKS_PY = os.path.join(ROOT, "tools", "static_checks.py")

_pass = 0
_fail = 0


def check(name, got, want):
    global _pass, _fail
    ok = got == want
    if ok:
        _pass += 1
    else:
        _fail += 1
        print("FAIL  %s\n        got  %r\n        want %r" % (name, got, want))


def load_checks():
    spec = importlib.util.spec_from_file_location("static_checks", CHECKS_PY)
    module = importlib.util.module_from_spec(spec)
    sys.dont_write_bytecode = True
    spec.loader.exec_module(module)
    return module


def problems(sc, files):
    return [(name, arity) for name, arity, _path, _line in
            sc.cs_partial_arity_conflicts(files)]


def main():
    sc = load_checks()

    # 1) a legal pair across two files is quiet -------------------------------
    legal = {
        "A.cs": "namespace N { public sealed partial class D { "
                "public int F(int a, string b) { return 0; } } }",
        "B.cs": "namespace N { public sealed partial class D { "
                "void G() { F(1, \"x\"); F(2, \"y\"); } } }",
    }
    check("a legal cross-file call pair is quiet", problems(sc, legal), [])

    # 2) one argument short is the compiler's CS7036 -------------------------
    short = {
        "A.cs": "namespace N { public sealed partial class D { "
                "public int F(int a, string b) { return 0; } } }",
        "B.cs": "namespace N { public sealed partial class D { void G() { F(1); } } }",
    }
    check("an argument count no declaration accepts is caught",
          problems(sc, short), [("F", 1)])

    # 3) a STRING argument counts (the mask turns it into whitespace) --------
    text = {
        "A.cs": "namespace N { public sealed partial class D { "
                "private static System.Exception Corrupt(string why) { return null; } } }",
        "B.cs": "namespace N { public sealed partial class D { "
                "void G() { throw Corrupt(\"gaps must be a list of pairs\"); } } }",
    }
    check("a masked string still counts as an argument", problems(sc, text), [])

    # 4) a generic's comma is not an argument separator ----------------------
    generic = {
        "A.cs": "namespace N { public sealed partial class D { public int F("
                "System.Collections.Generic.Dictionary<string, object> m, out int n) "
                "{ n = 0; return 0; } } }",
        "B.cs": "namespace N { public sealed partial class D { void G() { int k; "
                "F(new System.Collections.Generic.Dictionary<string, object>(), out k); } } }",
    }
    check("a generic type's comma is not a separator", problems(sc, generic), [])

    # 5) an optional parameter makes both calls legal -------------------------
    optional = {
        "A.cs": "namespace N { public sealed partial class D { "
                "public int F(int a, int b = 2) { return 0; } } }",
        "B.cs": "namespace N { public sealed partial class D { void G() { F(1); F(1, 2); } } }",
    }
    check("an optional parameter accepts both arities", problems(sc, optional), [])

    # 6) params accepts any number -------------------------------------------
    variadic = {
        "A.cs": "namespace N { public sealed partial class D { "
                "public int F(params object[] xs) { return xs.Length; } } }",
        "B.cs": "namespace N { public sealed partial class D { void G() { F(); F(1, 2, 3, 4); } } }",
    }
    check("params accepts any arity", problems(sc, variadic), [])

    # 7) the declaration site is not a call ----------------------------------
    decl = {
        "A.cs": "namespace N { public sealed partial class D { "
                "public int F(int a, int b) { if (a > b) { return a; } return b; } } }",
        "B.cs": "namespace N { public sealed partial class D { void G() { F(1, 2); } } }",
    }
    check("the declaration is not counted as a call", problems(sc, decl), [])

    # 8) two types with the same member name do not borrow each other's arity
    two_types = {
        "A.cs": "namespace N { public sealed class X { public int F(int a) { return a; } } }",
        "B.cs": "namespace N { public sealed class Y { public int F(int a, int b) "
                "{ return a + b; } } }",
    }
    check("types that do NOT span files are out of scope", problems(sc, two_types), [])

    # 9) the real tree: 0 -----------------------------------------------------
    files = {}
    root = os.path.join(ROOT, "OcsFFT_Solution", "src")
    for dirpath, _dirnames, filenames in os.walk(root):
        for filename in filenames:
            if filename.endswith(".cs"):
                path = os.path.join(dirpath, filename)
                files[path] = open(path, encoding="utf-8-sig", errors="replace").read()
    check("the solution is read (50+ files)", len(files) >= 50, True)
    check("the solution has no arity conflict today", problems(sc, files), [])

    # 10) the verdict the owner reads ----------------------------------------
    print()
    print("mirror_r165_call_arity: %d/%d" % (_pass, _pass + _fail))
    return 0 if _fail == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
