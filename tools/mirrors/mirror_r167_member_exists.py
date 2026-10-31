#!/usr/bin/env python3
# =====================================================================
# mirror_r167_member_exists.py — R167: does that member exist at all?
# ---------------------------------------------------------------------------
# His CS1061, verbatim:
#   EnfDevice.Logic.cs(164,27): error CS1061: 'LogicBlock' does not contain a
#   definition for 'Samples' ...
#
# `LogicBlock` carries `Header` and `Pairs`; `Samples` lives on `Header`. The
# compiler was right. Every guard this repo had (CS0136 scopes, CS0111
# duplicates, CS7036/CS1501 arity) assumed the member EXISTED, so this shape
# walked straight through.
#
# The mirror pins the guard's discrimination on the REAL tree, not on toys:
#   - his exact line, restored, is caught and names LogicBlock.Samples;
#   - the current line (block.Header.Samples) is quiet;
#   - the whole solution is quiet (a 321-file sweep with a wrong sample of
#     rules is a battery of false alarms);
#   - the noisy shapes that forced the design stay quiet: a project base
#     class, a framework base (unknown surface), an extension method, an
#     enum's values, object's own four members, a partial type split across
#     files, and a name reused in two scopes;
#   - a *sibling* type's member is still caught (the guard is not only his
#     bug: it is the one-hop-too-shallow shape).
# =====================================================================
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
sys.path.insert(0, os.path.join(ROOT, "tools"))

import cs_member_model as model  # noqa: E402

_pass = 0
_fail = 0


def check(name, got, want):
    global _pass, _fail
    if got == want:
        _pass += 1
    else:
        _fail += 1
        print("FAIL  %s\n        got  %r\n        want %r" % (name, got, want))


def found(files):
    return sorted((t, mem) for _p, _l, t, mem in model.member_access_problems(files))


def load_solution():
    files = {}
    for sub in ("src", "tests"):
        base = os.path.join(ROOT, "OcsFFT_Solution", sub)
        if not os.path.isdir(base):
            continue
        for dirpath, _dirnames, filenames in os.walk(base):
            for filename in filenames:
                if filename.endswith(".cs"):
                    path = os.path.join(dirpath, filename)
                    files[path] = open(path, encoding="utf-8-sig", errors="replace").read()
    return files


def main():
    files = load_solution()
    check("the sweep reads the whole solution (300+ files)", len(files) >= 300, True)
    check("the solution is quiet today", found(files), [])

    # his exact bug, restored in the real file (nothing written to disk)
    target = os.path.join("OcsFFT_Solution", "src", "OcsFFT.Transport",
                          "EnfDevice.Logic.cs")
    key = os.path.join(ROOT, target)
    check("the file that broke is in the sweep", key in files, True)
    broken = dict(files)
    broken[key] = files[key].replace(
        "if (block.Header.Samples == 0) break;",
        "if (block.Samples == 0) break;")
    check("his line really is restorable (the fixture is honest)",
          broken[key] != files[key], True)
    check("HIS BUG is caught, in the real tree", found(broken), [("LogicBlock", "Samples")])

    # ---- the model's own shape laws ------------------------------------
    def two(a, b):
        return {os.path.join(ROOT, "A.cs"): a, os.path.join(ROOT, "B.cs"): b}

    header = ("namespace N {\n"
              " public sealed class Header { public uint Samples; }\n"
              " public sealed class Block { public Header Header; public int Pairs; }\n"
              "}")
    check("the one-hop-too-shallow shape is caught",
          found(two(header, "namespace N { class U { void G() { Block block = null;"
                            " uint s = block.Samples; } } }")),
          [("Block", "Samples")])
    check("the same code one hop deeper is quiet",
          found(two(header, "namespace N { class U { void G() { Block block = null;"
                            " uint s = block.Header.Samples; } } }")), [])

    base = ("namespace N { public class Base { protected void Log() {} public int V; } }")
    check("a project base class supplies members (quiet)",
          found(two(base, "namespace N { class C : Base { void G() { C c = null;"
                          " c.Log(); int v = c.V; } } }")), [])

    fw = "namespace N { class W : System.Windows.Window { void G() { W w = null; w.Show(); } } }"
    check("a framework base leaves the surface unknown (quiet)",
          found({os.path.join(ROOT, "A.cs"): fw}), [])

    ext = ("namespace N {\n public sealed class Box { }\n"
           " public static class Ext { public static int Wide(this Box b) { return 1; } }\n"
           " public class U { void G() { Box box = null; int k = box.Wide(); } }\n}")
    check("an extension method supplies the member (quiet)",
          found({os.path.join(ROOT, "A.cs"): ext}), [])

    enum = ("namespace N {\n public enum E { None, Lf, Cr }\n"
            " public class U { void G() { E e = E.Lf; string s = e.ToString(); } }\n}")
    check("enum values and object's own members (quiet)",
          found({os.path.join(ROOT, "A.cs"): enum}), [])

    flags = ("namespace N { public enum F { None = 0, Bands = 1, Bits = 2, "
             "All = Bands | Bits, Copy = Other.Value, Shift = 1 << 4, Invert = ~Bands } }")
    flags_ok = ("namespace N { public class U { void G() { F a = F.All; F b = F.Copy; "
                "F c = F.Shift; F d = F.Invert; } } }")
    check("enum values from expressions are declared (quiet)",
          found(two(flags, flags_ok)), [])
    flags_bad = ("namespace N { public class U { void G() { "
                 "F a = F.Value; F b = F.Missing; } } }")
    check("enum initializer references are not phantom members (caught)",
          found(two(flags, flags_bad)), [("F", "Missing"), ("F", "Value")])

    partial = ("namespace N { public partial class P { void One() {} } }",
               "namespace N { public partial class P { void Two() { P p = null; p.One(); } } }")
    check("a partial type's member in the other file (quiet)", found(two(*partial)), [])

    shadow = ("namespace N {\n"
              " public sealed class Line { public int Count; }\n"
              " public class U {\n"
              "  void A() { Line line = null; int n = line.Count; }\n"
              "  void B() { string line = \"x\"; int n = line.Length; }\n"
              " }\n}")
    check("a name reused in two scopes is judged per scope (quiet)",
          found({os.path.join(ROOT, "A.cs"): shadow}), [])

    sib = ("namespace N {\n public sealed class Echo { public int Rate; }\n"
           " public sealed class Reply { public Echo Echo; public int Depth; }\n}",
           "namespace N { class U { void G() { Reply r = null; int d = r.Rate; } } }")
    check("a sibling type's member is still caught", found(two(*sib)),
          [("Reply", "Rate")])

    var_new = ("namespace N {\n public sealed class Ring { public void Append(int x) {} }\n}",
               "namespace N { class U { void G() { var r = new Ring(); r.Push(1); } } }")
    check("R182a: var x = new T() missing member is caught", found(two(*var_new)),
          [("Ring", "Push")])

    init_model = ("namespace N {\n"
                  " public sealed class OutInfo {\n"
                  "  public int Timer;\n"
                  "  public int Flags { get; set; }\n"
                  "  public bool PatternCapable { get { return (Flags & 16) != 0; } }\n"
                  "  public System.Collections.Generic.List<int> Tags { get { return null; } }\n"
                  " }\n}")
    check("R183a: object initializer CS0117 + CS0200 caught",
          found(two(init_model, "namespace N { class U { void G() {"
                                " var a = new OutInfo { Pin = \"PA8\", PatternCapable = true }; } } }")),
          [("OutInfo", "PatternCapable"), ("OutInfo", "Pin")])
    check("R183a: object initializer writable field + setter + nested collection quiet",
          found(two(init_model, "namespace N { class U { void G() {"
                                " var a = new OutInfo { Timer = 1, Flags = 16, Tags = { 1, 2 } }; } } }")),
          [])

    nested_tap = ("namespace N {\n"
                  " public static class Hub {\n"
                  "  public sealed class Tap : IDisposable { public void Dispose() {} }\n"
                  " }\n}")
    check("R183b: nested Outer.Inner : IDisposable field CS1061 caught",
          found(two(nested_tap, "namespace N { class U { private Hub.Tap _tap;"
                                " void G() { _tap.Dispose(); int k = _tap.Snapshot(); } } }")),
          [("Tap", "Snapshot")])

    param_scope = ("namespace N {\n"
                   " public sealed class Outer { public sealed class DeepRing { public int Count; } }\n"
                   " public static class Xy {\n"
                   "  public static int Build(double[] xs) { return xs.Length; }\n"
                   "  public static int BuildRing(Outer.DeepRing xs) { return xs.Count; }\n"
                   " }\n}")
    check("R183b: method parameter scope does not leak into sibling overload (quiet)",
          found({os.path.join(ROOT, "A.cs"): param_scope}), [])

    r184a_static = ("namespace N {\n"
                    " public static class Json {\n"
                    "  public static string Write(object v) { return \"\"; }\n"
                    "  public static object Read(string s) { return null; }\n"
                    "  public static void CheckEqual<T>(T a, T b) {}\n"
                    " }\n}")
    check("R184a: nonexistent static TypeName.Member (CS0117) + wrong static arity (CS1501) caught",
          found(two(r184a_static,
                    "namespace N { class U { void G() {"
                    " var d = Json.ReadObject(\"{}\");"
                    " var x = Json.Read(\"a\", \"b\");"
                    " Json.CheckEqual(1, 1); } } }")),
          [("Json", "Read"), ("Json", "ReadObject")])

    r184a_arity = ("namespace N {\n"
                   " public sealed class ArbEditStack {\n"
                   "  public void Push(double[] snapshot, string label) {}\n"
                   " }\n}")
    check("R184a: instance method call missing required argument (CS7036) caught",
          found(two(r184a_arity,
                    "namespace N { class U { private ArbEditStack _undoA;"
                    " void G(double[] t) { _undoA.Push(t); _undoA.Push(t, \"ok\"); } } }")),
          [("ArbEditStack", "Push")])

    r186_ns_model = ("namespace Enf.OcsFFT.Core {\n"
                     " public sealed class Workbench { public int X; }\n"
                     "}\n"
                     "namespace Enf.OcsFFT.Core.Signals {\n"
                     " public static class LogicLaws {}\n"
                     "}\n")
    check("R186: bogus using sub-namespace (CS0234) + using type without static (CS0138) caught",
          found(two(r186_ns_model,
                    "using Enf.OcsFFT.Core;\n"
                    "using Enf.OcsFFT.Core.Signals;\n"
                    "using Enf.OcsFFT.Core.Logic;\n"
                    "using Enf.OcsFFT.Core.Workbench;\n"
                    "namespace Enf.OcsFFT.App { class W {} }\n")),
          [("Enf.OcsFFT.Core", "Logic"), ("Enf.OcsFFT.Core", "Workbench")])
    check("R186: valid project + using static + framework using directives stay quiet",
          found(two(r186_ns_model,
                    "using System;\n"
                    "using Enf.OcsFFT.Core;\n"
                    "using Enf.OcsFFT.Core.Signals;\n"
                    "using static Enf.OcsFFT.Core.Signals.LogicLaws;\n"
                    "namespace Enf.OcsFFT.App { class W {} }\n")),
          [])

    r186a_chain = ("namespace N {\n"
                   " public sealed class LogicBlockHeader { public uint First; public uint Samples; }\n"
                   " public sealed class LogicBlock {\n"
                   "  public readonly LogicBlockHeader Header;\n"
                   "  public static LogicBlock Parse(byte[] b) { return null; }\n"
                   " }\n"
                   " public sealed class Caps { public int LaChannelCount; }\n"
                   " public sealed class Dev { public Caps Capabilities { get { return null; } } }\n"
                   " public sealed class DecoderResult { public string[] Rows; }\n"
                   " public sealed class Decoder { public DecoderResult Decode() { return null; } }\n"
                   "}\n")
    check("R186a: multi-hop blk.Header.FirstIndex + board.Capabilities.IsPortHSinglePortLogic + post-call Parse().Header.FirstIndex caught",
          found(two(r186a_chain,
                    "namespace N { class U { void G(byte[] raw, Dev board) {\n"
                    " var blk = LogicBlock.Parse(raw);\n"
                    " uint a = blk.Header.FirstIndex;\n"
                    " bool b = board.Capabilities.IsPortHSinglePortLogic;\n"
                    " uint c = LogicBlock.Parse(raw).Header.FirstIndex;\n"
                    "} } }\n")),
          [("Caps", "IsPortHSinglePortLogic"),
           ("LogicBlockHeader", "FirstIndex"),
           ("LogicBlockHeader", "FirstIndex")])
    check("R186a: valid multi-hop blk.Header.First + var rows = dec.Decode().Rows stay quiet",
          found(two(r186a_chain,
                    "namespace N { class U { void G(byte[] raw, Dev board, Decoder dec) {\n"
                    " var blk = LogicBlock.Parse(raw);\n"
                    " uint a = blk.Header.First + blk.Header.Samples;\n"
                    " int ch = board.Capabilities.LaChannelCount;\n"
                    " var rows = dec.Decode().Rows;\n"
                    " int len = rows.Length;\n"
                    "} } }\n")),
          [])

    r186b_ui = ("namespace N {\n"
                " public partial class DigitalLaneChart : UserControl {\n"
                "  public void SetViewWindow(double t0, double t1) {}\n"
                " }\n"
                " public partial class MsoUnifiedChart : UserControl {\n"
                "  public const double DefaultYMinDiv = -4.4;\n"
                "  public const double DefaultYMaxDiv = 4.4;\n"
                "  public void SetViewportRange(double x0, double x1, double y0, double y1) {}\n"
                " }\n"
                "}\n")
    check("R186b: per-type UserControl SetViewWindow + wrong-arity SetViewportRange + unqualified StopLiveMso (CS0103) caught",
          found({"m.cs": r186b_ui,
                 "w.xaml.cs": "namespace N { public partial class MixedSignalWindow : Window {\n"
                              " MsoUnifiedChart MsoChart;\n"
                              " void OnDemo() {\n"
                              "  StopLiveMso();\n"
                              "  MsoChart.SetViewWindow(0.0, 0.016);\n"
                              "  MsoChart.SetViewportRange(0.0, 0.016);\n"
                              " }\n"
                              "} }\n"}),
          [("MixedSignalWindow", "StopLiveMso"),
           ("MsoUnifiedChart", "SetViewWindow"),
           ("MsoUnifiedChart", "SetViewportRange")])
    check("R186b: valid MsoUnifiedChart.SetViewportRange(4 args) + Window InitializeComponent + declared helper stay quiet",
          found({"m.cs": r186b_ui,
                 "w.xaml.cs": "namespace N { public partial class MixedSignalWindow : Window {\n"
                              " MsoUnifiedChart MsoChart;\n"
                              " void Helper() {}\n"
                              " void OnDemo() {\n"
                              "  InitializeComponent();\n"
                              "  Helper();\n"
                              "  MsoChart.SetViewportRange(0.0, 0.016, MsoUnifiedChart.DefaultYMinDiv, MsoUnifiedChart.DefaultYMaxDiv);\n"
                              "  MsoChart.InvalidateVisual();\n"
                              " }\n"
                              "} }\n"}),
          [])
    check("R189a: indexed List<T>[i].Member and T[][i].Member CS1061 caught while real field stays quiet",
          found({"m.cs": "namespace N {\n"
                         " public sealed class DecoderAnnotation { public readonly string Label; }\n"
                         " public sealed class DecoderResult {\n"
                         "  public readonly List<DecoderAnnotation> Annotations = new List<DecoderAnnotation>();\n"
                         "  public DecoderAnnotation[] RawArray;\n"
                         " }\n"
                         "}\n",
                 "u.cs": "namespace N { class U { void M(DecoderResult r) {\n"
                         " var a = r.Annotations[0].Label;\n"
                         " var b = r.Annotations[0].Text;\n"
                         " var c = r.RawArray[0].Bad;\n"
                         "} } }\n"}),
          [("DecoderAnnotation", "Bad"),
           ("DecoderAnnotation", "Text")])

    print()
    print("mirror_r167_member_exists: %d/%d" % (_pass, _pass + _fail))
    return 0 if _fail == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
