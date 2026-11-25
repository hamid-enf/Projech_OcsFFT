#!/usr/bin/env python3
"""Exercise actual MSO depth/preview/capture methods with synthetic controls.

Extends the CAP-M6 extraction harness; this is not WPF, a real dispatcher or a
board. --window-source permits an older-source audit; --emit-cs writes to a NEW
file for a separately supplied compatible compiler.
"""

import argparse
import importlib.util
from pathlib import Path
import subprocess
import tempfile
from xml.sax.saxutils import quoteattr

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def module_from(path, name):
    spec = importlib.util.spec_from_file_location(name, str(path))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def replace_once(source, old, new):
    if source.count(old) != 1:
        raise ValueError("expected one harness marker: " + old[:100])
    return source.replace(old, new, 1)


def generated_source(window_source=None):
    prior = module_from(ROOT / "tools/MsoLiveNumericIntegrityProbe/check_window_stubs.py", "mso_m6_extract")
    extract = module_from(ROOT / "tools/CaptureGapProbe/check_scope_stub.py", "depth_extract").extract_method
    window = window_source or ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs"
    window_text = window.read_text(encoding="utf-8-sig")
    source = prior.generated_source(window_source)
    source = replace_once(source, "internal sealed class RoutedEventArgs { }",
                          "internal sealed class RoutedEventArgs { }\ninternal sealed class SelectionChangedEventArgs { }")
    source = replace_once(source, "internal enum MessageBoxImage { Error }",
                          "internal enum MessageBoxImage { Error, Warning }")
    source = replace_once(source,
        "    public static void Show(object owner, string message, string title, MessageBoxButton button, MessageBoxImage image) { }",
        "    public static int Calls; public static string LastText;\n"
        "    public static void Show(object owner, string message, string title, MessageBoxButton button, MessageBoxImage image) { Calls++; LastText = message; }")
    source = replace_once(source, "    private bool TryParseDepth(double fs, out int depth) { depth = 16; return true; }",
                          extract(window_text, "private bool TryParseDepth("))
    source = replace_once(source, "    private double SelectedLaRateHz() { return 1000.0; }",
        "    private double SelectedLaRateHz() { return 1000.0; }\n"
        "    private DeviceCapabilities CurrentBoardCapabilities() { return BoardSession.Device != null ? BoardSession.Device.Capabilities : null; }\n"
        "    private static string DescribeDepthPlan(int samples, int single, DeviceCapabilities caps, int groups) { return \"\"; }")
    source = replace_once(source, "    public readonly Control CaptureButton = new Control();",
        "    public readonly Control DepthBox = new Control { Text = \"16\" };\n"
        "    public readonly Control DepthModeCombo = new Control();\n"
        "    public readonly Control DepthSummaryText = new Control();\n"
        "    private bool _updatingDepthUi; private int _lastDepthModeIndex;\n"
        "    public readonly Control CaptureButton = new Control();")
    methods = "\n".join(extract(window_text, signature) for signature in (
        "private void OnDepthModeChanged(", "private double EffectiveReferenceRateHz()",
        "private void UpdateDepthSummary()"))
    wrappers = """
    public void ChangeDepthMode(int mode) { DepthModeCombo.SelectedIndex = mode; OnDepthModeChanged(null, new SelectionChangedEventArgs()); }
    public void Summary() { UpdateDepthSummary(); }
    public bool ParseDepth(double rate, out int depth) { return TryParseDepth(rate, out depth); }
    public double ReferenceRate() { return EffectiveReferenceRateHz(); }
"""
    source = replace_once(source, "    public void Run(bool live) { RunCapturePass(live); }",
                          methods + wrappers + "    public void Run(bool live) { RunCapturePass(live); }")
    source = replace_once(source, "        ScopeTapHub.SetRows();\n        Workbench.Current.Held = null;",
                          "        ScopeTapHub.SetRows();\n        MessageBox.Calls = 0; MessageBox.LastText = null;\n        Workbench.Current.Held = null;")
    marker = '        Console.WriteLine("CAP-M5/M6 extracted acquisition stub:'
    source = replace_once(source, marker, (HERE / "WindowCases.template").read_text(encoding="utf-8") + marker)
    return source.replace("CAP-M5/M6 extracted acquisition stub:", "CAP-M5/M6/M7 extracted window methods:")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--window-source", type=Path, help="alternate source to extract")
    parser.add_argument("--emit-cs", type=Path, help="write source to this NEW file")
    parser.add_argument("--dotnet", default="dotnet", help=".NET 10 SDK executable")
    args = parser.parse_args()
    source = generated_source(args.window_source)
    if args.emit_cs is not None:
        with args.emit_cs.open("x", encoding="utf-8", newline="\n") as output:
            output.write(source)
        print("Wrote extracted MSO depth stub to", args.emit_cs)
        return 0
    core = ROOT / "OcsFFT_Solution/src/OcsFFT.Core/OcsFFT.Core.csproj"
    project = """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>
    <LangVersion>7.3</LangVersion><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable>
  </PropertyGroup>
  <ItemGroup><ProjectReference Include={core} AdditionalProperties="EnableNet10=true" /></ItemGroup>
</Project>
""".format(core=quoteattr(str(core)))
    with tempfile.TemporaryDirectory(prefix="enf-mso-depth-window-") as temp:
        directory = Path(temp)
        (directory / "Window.cs").write_text(source, encoding="utf-8")
        (directory / "Window.csproj").write_text(project, encoding="utf-8")
        return subprocess.run([args.dotnet, "run", "--project", str(directory / "Window.csproj"),
                               "-p:EnableNet10=true"], cwd=ROOT).returncode


if __name__ == "__main__":
    raise SystemExit(main())
