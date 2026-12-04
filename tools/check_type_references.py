#!/usr/bin/env python3
# =====================================================================
# tools/check_type_references.py
# ---------------------------------------------------------------------
# A compiler catches `new RfVnaMeasurementResult()`; nothing catches the
# same name sitting in a field declaration inside a WPF file that the
# sandbox cannot compile. That is exactly what shipped: VnaBoardRunner
# declared `public RfVnaMeasurementResult Measurement;` from its very
# first commit, and the app failed to build on Windows while every
# sandbox build was green, because the sandbox greps out CS0246 (WPF
# types legitimately cannot resolve here).
#
# This check does not need a compiler. It collects every type the
# solution DECLARES, then looks at the RF/VNA wiring and reports any
# identifier shaped like one of our own types that nothing declares.
#
# It is deliberately narrow: it only inspects names matching our own
# Vna*/Rf* convention, so WPF and BCL names never appear in its output.
# A false positive would be a name that matches our convention and is
# not ours — look at it, it is probably real.
# =====================================================================
import re
import sys
import pathlib

ROOT = pathlib.Path(__file__).resolve().parent.parent
SRC = ROOT / "OcsFFT_Solution" / "src"

# Types the solution declares anywhere (plus namespaces-as-prefixes we allow).
declared = set()
for f in SRC.rglob("*.cs"):
    try:
        text = f.read_text(encoding="utf-8", errors="ignore")
    except OSError:
        continue
    for m in re.finditer(r"\b(?:class|struct|enum|interface|record)\s+(\w+)", text):
        declared.add(m.group(1))

# The files that wire the real measurement path. These are the ones that
# get edited by hand and never compile in CI's Linux job.
TARGETS = [
    SRC / "OcsFFT.App" / "Services" / "VnaBoardRunner.cs",
    SRC / "OcsFFT.App" / "Views" / "RfVnaWindow.xaml.cs",
    SRC / "OcsFFT.Core" / "Rf" / "RfVnaMeasurement.cs",
    SRC / "OcsFFT.Core" / "Rf" / "RfVnaCalibrationSession.cs",
    SRC / "OcsFFT.Core" / "Rf" / "RfVnaProfile.cs",
    SRC / "OcsFFT.Core" / "Rf" / "RfChartGeometry.cs",
    SRC / "OcsFFT.App" / "Views" / "LabExpansionHubWindow.xaml.cs",
    SRC / "OcsFFT.App" / "Views" / "RfLabWindow.xaml.cs",
    SRC / "OcsFFT.App" / "Views" / "RfLabWindow.Advanced.cs",
]

PATTERN = re.compile(r"\b((?:Rf)?Vna\w+|RfChart\w+|SmithMap|RfTrace)\b")

# Types the *platform* provides on the real target but this script cannot see.
# Kept generous on purpose: a false alarm here teaches people to ignore the
# check, which is worse than a miss the compiler will still catch on Windows.
WPF = set("""
Window Application Brush SolidColorBrush Line Ellipse Rectangle Canvas TextBlock StackPanel
ComboBox CheckBox Button TextBox Grid Border Separator Point Thickness RoutedEventArgs
SizeChangedEventArgs Size ChangedEventArgs Clipboard WriteableBitmap BitmapSource
FlowDirection Color DependencyObject FrameworkElement ScrollViewer ColumnDefinition
RowDefinition GridLength Visibility HorizontalAlignment VerticalAlignment Orientation
Style DynamicResource Extension Margin Padding Child Sender Source Key MouseButtonEventArgs
SolidColorBrush LinearGradientBrush RadialGradientBrush Pen Geometry PathGeometry GeometryGroup
RotateTransform TranslateTransform ScaleTransform Matrix TransformGroup MatrixTransform
Dispatcher DispatcherPriority TabItem TabControl GroupBox Expander ListBox ItemsControl
IValueConverter ContentControl Control Panel Shape Polyline Path UserControl WindowStyle
""".split())

# BCL names. Any of these appearing as a declaration is ordinary code.
BCL = set("""
DateTime TimeSpan Guid Uri Version Stream MemoryStream FileStream StreamReader StreamWriter
StringBuilder List Dictionary HashSet Queue Stack Tuple Exception InvalidOperationException
ArgumentException ArgumentNullException InvalidDataException IOException NotSupportedException
Math Array Buffer Encoding CultureInfo Regex Random Thread Task CancellationToken
""".split())

problems = []
for f in TARGETS:
    if not f.exists():
        problems.append((str(f), "file listed here does not exist"))
        continue
    text = f.read_text(encoding="utf-8", errors="ignore")
    for m in PATTERN.finditer(text):
        name = m.group(1)
        if name in declared:
            continue
        # A method call is not a type reference.
        if re.search(re.escape(name) + r"\s*\(", text):
            continue
        # `Something.Method` is a member, not a type.
        if re.search(re.escape(name) + r"\.", text):
            continue
        line = text[: m.start()].count("\n") + 1
        problems.append((f.name, "%s (line %d)" % (name, line)))

    # A DECLARATION of a type nothing declares. This is the shape that failed
    # on Windows as CS0246: `Trace tr = _traces[t];` after the type was renamed
    # RfTrace in Core, and a field declared as RfVnaMeasurementResult. The
    # identifier pattern above only knows our naming convention; this catches
    # a stale name no matter what it is called.
    for m in re.finditer(r"^[ \t]{4,}([A-Z]\w+)\s+\w+\s*[=;]", text, re.M):
        name = m.group(1)
        if name in declared or name in WPF or name in BCL:
            continue
        if name in ("Var", "String", "Double", "Int", "Bool", "Float", "Long", "Byte", "Object", "Complex"):
            continue
        line = text[: m.start()].count("\n") + 1
        problems.append((f.name, "declares type '%s' which nothing declares (line %d)" % (name, line)))

# System.Tuple is Tuple<T1..T7> or Tuple<T1..T7,TRest>. There is no Tuple with
# an eighth element, so .Item8 never compiles and Tuple.Create(a..h) silently
# builds Tuple<...,Tuple<H>>. This shipped once; a compiler on Linux could not
# see it because the file is WPF.
for f in SRC.rglob("*.cs"):
    try:
        text = f.read_text(encoding="utf-8", errors="ignore")
    except OSError:
        continue
    for m in re.finditer(r"\.Item(8|9|\d{2,})\b", text):
        line = text[: m.start()].count("\n") + 1
        problems.append((f.name, "uses %s, which System.Tuple cannot have (line %d)" % (m.group(0), line)))
    for m in re.finditer(r"Tuple\.Create\s*\(", text):
        # count top-level commas to see how many values are being packed
        i = m.end()
        depth = 1
        commas = 0
        while i < len(text) and depth > 0:
            c = text[i]
            if c in "([{":
                depth += 1
            elif c in ")]}":
                depth -= 1
            elif c == "," and depth == 1:
                commas += 1
            i += 1
        if commas >= 7:
            line = text[: m.start()].count("\n") + 1
            problems.append((f.name, "Tuple.Create with %d values nests the last one; use a named type (line %d)" % (commas + 1, line)))

if problems:
    print("FAIL: type names that nothing declares")
    for where, what in problems:
        print("  %s: %s" % (where, what))
    sys.exit(1)

print("OK: every Rf*/Vna* type name in the measurement path is declared (%d types known)" % len(declared))
