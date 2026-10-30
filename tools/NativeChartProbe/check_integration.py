#!/usr/bin/env python3
"""Static boundary checks for the experimental, parallel Chart Lab.

No GUI, runtime, render-performance, device, or correctness claim follows from
these checks. The overlay argument is used only by the structural mutants.
"""
import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
BASE = 'OcsFFT_Solution/'


def check(overlay=None):
    overlay = overlay or {}
    problems = []

    def read(path):
        return overlay[path] if path in overlay else (ROOT / path).read_text(encoding='utf-8-sig')

    def want(condition, message):
        if not condition:
            problems.append(message)

    project_path = BASE + 'src/OcsFFT.Charting.Native/OcsFFT.Charting.Native.csproj'
    app_path = BASE + 'src/OcsFFT.App/OcsFFT.App.csproj'
    chart_path = BASE + 'src/OcsFFT.Charting/OcsFFT.Charting.csproj'
    try:
        native = ET.fromstring(read(project_path))
        app = ET.fromstring(read(app_path))
        chart = ET.fromstring(read(chart_path))
        xaml = ET.fromstring(read(BASE + 'src/OcsFFT.App/MainWindow.xaml'))
    except (ET.ParseError, OSError) as exc:
        return ['invalid project/XAML: ' + str(exc)]
    want(not native.findall('.//Reference') and not native.findall('.//ProjectReference')
         and not native.findall('.//PackageReference'), 'native project must not reference external chart packages')
    want(any((x.text or '').strip() == 'true' for x in native.findall('.//UseWPF')),
         'native project must enable WPF')
    targets = ' '.join((x.text or '') for x in native.findall('.//TargetFrameworks'))
    want('net472' in targets and 'net10.0-windows' in targets, 'native project targets missing')
    app_refs = {x.get('Include', '').replace('\\', '/') for x in app.findall('.//ProjectReference')}
    want('../OcsFFT.Charting.Native/OcsFFT.Charting.Native.csproj' in app_refs, 'App must reference native lab project')
    want('../OcsFFT.Charting/OcsFFT.Charting.csproj' in app_refs, 'existing SciChart project reference must remain')
    chart_refs = {x.get('Include', '') for x in chart.findall('.//Reference')}
    want({'SciChart.Core', 'SciChart.Data', 'SciChart.Drawing', 'SciChart.Charting'} <= chart_refs,
         'existing SciChart assembly references must remain')
    want(any('SciChart SDK' in x.get('Include', '') for x in app.findall('.//None')),
         'existing SciChart runtime payload must remain')
    sln = read(BASE + 'OcsFFT.sln')
    want('src\\OcsFFT.Charting.Native\\OcsFFT.Charting.Native.csproj' in sln
         and sln.count('{6F5A4B21-3C8D-4E9A-9B1F-0D2E7A55C107}') == 5,
         'native project must be in solution and both configurations')

    wb = read(BASE + 'src/OcsFFT.Core/Workbench.cs')
    want('DevelopmentLab = 4' in wb and 'return WorkbenchInstrumentTier.DevelopmentLab;' in wb,
         'lab must have distinct non-hardware provenance')
    want('case WorkbenchInstrumentTier.DevelopmentLab: return "LAB";' in wb, 'LAB badge missing')
    want('new Instrument(AudioAnalyzer, "Audio Analyzer"),\n            new Instrument(NativeChartLab, "ENF Chart Lab"),' in wb,
         'lab rail position must follow Audio Analyzer')
    mw = read(BASE + 'src/OcsFFT.App/MainWindow.xaml.cs')
    want('case WorkbenchInstruments.NativeChartLab:\n                    return new Enf.OcsFFT.App.Views.NativeChartLabWindow();' in mw,
         'lab window factory missing')
    want('private void OnNativeChartLab(object sender, RoutedEventArgs e)' in mw
         and 'ShowInstrument(WorkbenchInstruments.NativeChartLab);' in mw, 'lab menu handler missing')
    want('int realCount = totalCount - simCount - labCount;' in mw, 'lab must not inflate real-instrument count')
    want(any(e.attrib.get('Click') == 'OnNativeChartLab' for e in xaml.iter()), 'lab View menu item missing')
    xname = '{http://schemas.microsoft.com/winfx/2006/xaml}Name'
    sim_toggle = next((e for e in xaml.iter() if e.get(xname) == 'ShowSimInstrumentsCheck'), None)
    sim_menu = next((e for e in xaml.iter() if e.get(xname) == 'MenuShowSimInstruments'), None)
    want(sim_toggle is not None and 'ENF Chart Lab remains visible as LAB and uses synthetic data only.' in sim_toggle.get('ToolTip', ''),
         'simulation tooltip must explain that LAB stays visible and is synthetic')
    want(sim_menu is not None and sim_menu.get('Header') == 'Show _SIM demo instruments in rail'
         and sim_toggle is not None and sim_toggle.get('Content', '').startswith('Show SIM demos (')
         and 'ShowSimInstrumentsCheck.Content = "Show SIM demos (" + simCount + ")";' in mw,
         'simulation toggle must not imply it hides LAB')
    lab = read(BASE + 'src/OcsFFT.App/Views/NativeChartLabWindow.cs')
    want('SYNTHETIC DATA ONLY · NO BOARD INPUT' in lab, 'synthetic-only warning missing')
    want('ChartLabSamples.Analog()' in lab and 'ChartLabSamples.Digital()' in lab, 'synthetic fixtures missing')
    for name in ['NativeTrace.cs', 'NativeViewport.cs', 'NativeProjection.cs', 'NativeChartSurface.cs']:
        code = read(BASE + 'src/OcsFFT.Charting.Native/' + name)
        want(not re.search(r'^\s*using\s+SciChart\b|\bSciChart\.[A-Z]', code, re.M),
             name + ' must not depend on SciChart')
        want(not re.search(r'\b(BoardSession|ScopeTapHub|EnfDevice|CaptureFile|DllImport)\b', code),
             name + ' must remain disconnected from hardware/acquisition')
    return problems


def main():
    try:
        problems = check()
    except (OSError, ValueError) as exc:
        problems = [str(exc)]
    if problems:
        for problem in problems:
            print('FAIL:', problem)
        return 1
    print('NATIVE CHART INTEGRATION CONTRACT: PASS (static only)')
    return 0


if __name__ == '__main__':
    sys.exit(main())
