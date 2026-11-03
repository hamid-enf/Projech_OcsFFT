#!/usr/bin/env python3
"""Execute MSO cursor, labels and Arb handoff methods with fake controls, not WPF."""
import argparse
import json
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / 'tools/CaptureGapProbe'))
from check_scope_stub import extract_method  # noqa: E402


def source_at(path):
    return path.read_text(encoding='utf-8-sig')


def inject(template, marker, text):
    if template.count(marker) != 1: raise RuntimeError('missing marker ' + marker)
    return template.replace(marker, text)


def build_source(app, chart, baseline=False):
    template = source_at(HERE / 'UiFixture.cs')
    chart_methods = {
        '// CHART_SET_LEGACY': 'public void SetCursorReferenceScale(string label, double voltsPerDiv, double yPosDiv)',
        '// CHART_GET_VOLTS': 'public bool TryGetVoltageCursors(',
        '// CHART_UPDATE_HUD': 'private void UpdateCursorHud(',
        '// CHART_MID_VOLTS': 'private static string FormatMidVoltsTag(',
    }
    for marker, sig in chart_methods.items(): template = inject(template, marker, extract_method(chart, sig))
    new_methods = {
        '// CHART_SET_NEW': 'public void SetCursorReferenceScale(string label, double unitsPerDiv, double yPosDiv, bool isVoltage)',
        '// CHART_GET_VALUES': 'public bool TryGetCursorValues(',
        '// CHART_MID_TAG': 'private static string FormatMidlineTag(',
    }
    old_adapters = {
        '// CHART_SET_NEW': 'public void SetCursorReferenceScale(string label, double v, double y, bool isVoltage) { SetCursorReferenceScale(label, v, y); }',
        '// CHART_GET_VALUES': 'public bool TryGetCursorValues(out double a, out double b) { return TryGetVoltageCursors(out a, out b); }',
        # Faithful model of the old inline ternary in RedrawMidlines.
        '// CHART_MID_TAG': 'private static string FormatMidlineTag(int slot,string label,double value) { return slot >= FirstDigitalSlot && slot < FirstMathSlot ? label + " mid" : label + " mid " + FormatMidVoltsTag(value); }',
    }
    for marker, sig in new_methods.items():
        text = extract_method(chart, sig) if sig in chart else (old_adapters[marker] if baseline else None)
        if text is None: raise RuntimeError('missing chart method ' + sig)
        template = inject(template, marker, text)
    prop = 'public bool CursorReferenceIsVoltage { get { return _cursorReferenceIsVoltage; } }'
    if prop not in chart and not baseline: raise RuntimeError('missing voltage cursor property')
    template = inject(template, '// CHART_REFERENCE_PROPERTY', prop)
    app_methods = {
        '// APP_SYNC_CURSOR': 'private void SyncCursorReferenceScale(',
        '// APP_UPDATE_CURSOR': 'private void UpdateCursorDockReadout(',
        '// APP_VOLT_PARSE': 'private static bool TryParseEngineeringVolts(',
        '// APP_VOLT_FORMAT': 'private static string FormatScaleVolts(',
        '// APP_SEND': 'private void SendMathCardToArbEditor(',
    }
    for marker, sig in app_methods.items(): template = inject(template, marker, extract_method(app, sig))
    new_app = {
        '// APP_MATH_FORMAT': ('private static string FormatMathScale(',
                               'private static string FormatMathScale(double value) { return FormatScaleVolts(value); }'),
        '// APP_MATH_PARSE': ('private static bool TryParseMathScale(',
                              'private static bool TryParseMathScale(string raw, out double value) { bool suffix; return TryParseEngineeringVolts(raw, out value, out suffix); }'),
    }
    for marker, (sig, adapter) in new_app.items():
        if sig not in app and not baseline: raise RuntimeError('missing app method ' + sig)
        template = inject(template, marker, extract_method(app, sig) if sig in app else adapter)
    start = app.index('private static readonly string[] MathOpLabels')
    stop = app.index('};', start) + 2
    template = inject(template, '// APP_OP_LABELS', app[start:stop])
    return template


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'out'): p.add_argument('--' + flag, type=Path, required=True)
    p.add_argument('--app-source', type=Path)
    p.add_argument('--chart-source', type=Path)
    p.add_argument('--core-source', type=Path)
    p.add_argument('--baseline-adapters', action='store_true', help='model the old inline UI where methods do not exist')
    a=p.parse_args(); out=a.out.resolve(); rt=a.runtime_dir.resolve()
    if out.exists() or out==ROOT or ROOT in out.parents: p.error('out must be new and outside checkout')
    out.mkdir(parents=True)
    app=source_at(a.app_source or ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs')
    chart=source_at(a.chart_source or ROOT/'OcsFFT_Solution/src/OcsFFT.Charting/Views/MsoUnifiedChart.xaml.cs')
    core=a.core_source or ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals/MsoMathEngine.cs'
    harness=out/'UiFixture.cs'; harness.write_text(build_source(app,chart,a.baseline_adapters))
    refs=['-r:'+str(f) for f in sorted(rt.glob('*.dll'))]
    dll=out/'MsoMathUi.dll'
    subprocess.run([str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+', '-langversion:7.3',
                    '-warnaserror+', '-target:exe','-out:'+str(dll)] + refs + [str(core),str(harness)],cwd=ROOT,check=True)
    (out/'MsoMathUi.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {'tfm':'netcoreapp3.1',
        'framework':{'name':'Microsoft.NETCore.App','version':rt.name}}})+'\n')
    return subprocess.run([str(a.dotnet),str(dll)],cwd=out,timeout=90).returncode


if __name__=='__main__': sys.exit(main())
