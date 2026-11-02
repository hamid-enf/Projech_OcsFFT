#!/usr/bin/env python3
"""Type-check the NEW WPF library and lab window against supplied net472 refs.

This invokes Roslyn directly, not MSBuild, XAML generation, WPF execution or
Windows. The script only overwrites its two named DLLs under --out.
"""
import argparse
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
NATIVE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Charting.Native'
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core'
CORE_FFT = [CORE / 'NumericGuard.cs'] + [CORE / 'Fft' / name for name in
    ['FftEngine.cs', 'WindowFunctions.cs', 'PeakInterpolation.cs', 'SpectrumPreprocess.cs',
     'SpectrumAnalyzer.cs', 'StftAnalyzer.cs', 'StftStreamer.cs']]
CORE_PROTOCOL = [CORE / 'Channels/ChannelCatalog.cs'] + [CORE / 'Signals' / name for name in
    ['ProtocolEncoderEngine.cs', 'FilterDesign.cs', 'PwmClockSolver.cs', 'PwmPatterns.cs', 'ProtocolPatterns.cs',
     'LogicAnalyzer.cs', 'LogicFilter.cs']] + sorted((CORE / 'Signals/Decoders').glob('*.cs'))
REFERENCES = ['mscorlib', 'System', 'System.Core', 'System.Xaml', 'WindowsBase',
              'PresentationCore', 'PresentationFramework']


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument('--dotnet', required=True, help='Path to compatible dotnet host')
    ap.add_argument('--csc', required=True, help='Path to Roslyn csc.dll')
    ap.add_argument('--refs', required=True, help='net472 reference assemblies including WPF')
    ap.add_argument('--out', required=True, help='Scratch output directory')
    args = ap.parse_args()
    refs = Path(args.refs).resolve()
    out = Path(args.out).resolve()
    if out == ROOT or ROOT in out.parents:
        ap.error('--out must be a scratch directory outside the repository checkout')
    paths = [refs / (name + '.dll') for name in REFERENCES]
    missing = [str(path) for path in paths if not path.is_file()]
    if missing:
        ap.error('Missing reference assemblies: ' + ', '.join(missing))
    out.mkdir(parents=True, exist_ok=True)
    core = out / 'CoreAnalysisWpfProbe.dll'
    native = out / 'NativeChartWpfProbe.dll'
    window = out / 'NativeChartLabWpfProbe.dll'
    for path in (core, native, window):
        if path.exists():
            path.unlink()
    base = [args.dotnet, args.csc, '-nologo', '-noconfig', '-nostdlib+',
            '-langversion:7.3', '-target:library', '-warnaserror+']
    refargs = ['-r:' + str(path) for path in paths]
    commands = [
        base + refargs + ['-out:' + str(core)] + list(map(str, CORE_FFT + CORE_PROTOCOL)),
        base + refargs + ['-out:' + str(native)] + [str(NATIVE / name) for name in
            ['NativeTrace.cs', 'NativeViewport.cs', 'NativeGestureMath.cs', 'NativeDigitalEdges.cs', 'NativeProjection.cs', 'NativeChartDocument.cs',
             'NativeDocumentProjection.cs', 'NativeAxisTicks.cs', 'NativeTimeTicks.cs', 'NativeFrequencyTicks.cs', 'NativeSpectrumBars.cs', 'NativeFilterResponse.cs', 'NativeSpectrumSlice.cs', 'NativeTimeSnapshot.cs', 'NativeMsoSlice.cs', 'NativeLogicSlice.cs', 'NativeHeatmap.cs', 'NativeProtocolGuides.cs', 'NativeMesh3D.cs', 'NativeRobotModel.cs', 'NativeAnnotations.cs', 'NativePoints.cs', 'NativeXy.cs', 'NativePersistence.cs', 'NativeEditor.cs', 'NativeDenseAnalog.cs', 'NativeDenseProjection.cs',
             'NativeChartSurface.cs', 'NativeMeshSurface.cs', 'NativeRobotSurface.cs', 'NativeHeatmapSurface.cs', 'NativeHeatmapSliceSurface.cs']],
        base + refargs + ['-r:' + str(native), '-r:' + str(core), '-out:' + str(window),
            str(APP / 'ChartLabSamples.cs'), str(APP / 'ChartLabAnalysis.cs'), str(APP / 'ChartLabProtocol.cs'), str(APP / 'NativeChartLabWindow.cs'), str(APP / 'NativeFilterPreviewWindow.cs'), str(APP / 'NativeTimePreviewWindow.cs'), str(APP / 'NativeDigitalPreviewWindow.cs'), str(APP / 'NativeSpectrumPreviewWindow.cs'), str(APP / 'FftAnalyzerWindow.NativeSpectrum.cs'), str(APP / 'SignalLabWindow.NativeTime.cs'), str(APP / 'SignalLabWindow.RecipePreview.cs'), str(APP / 'ArbWaveEditorWindow.NativeTime.cs'), str(APP / 'MixedSignalWindow.NativeTime.cs'), str(APP / 'LogicAnalyzerWindow.NativePreview.cs'), str(APP / 'FilterDesignerWindow.xaml.cs'),
            str(ROOT / 'tools/NativeChartWpfStubProbe/FilterDesignerGenerated.cs'),
            str(ROOT / 'tools/NativeChartWpfStubProbe/FftAnalyzerGenerated.cs'),
            str(ROOT / 'tools/NativeChartWpfStubProbe/SignalLabFakeCore.cs'), str(ROOT / 'tools/NativeChartWpfStubProbe/SignalLabGenerated.cs'), str(ROOT / 'tools/NativeChartWpfStubProbe/ArbEditorGenerated.cs'), str(ROOT / 'tools/NativeChartWpfStubProbe/MsoGenerated.cs'), str(ROOT / 'tools/NativeChartWpfStubProbe/LogicAnalyzerGenerated.cs'),
            str(ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs')],
    ]
    for command, result in zip(commands, (core, native, window)):
        print('Type-check:', result.name, flush=True)
        subprocess.run(command, check=True, cwd=str(ROOT))
        if not result.is_file():
            raise RuntimeError('compiler returned success without producing ' + str(result))
    print('WPF reference type-check PASS (not MSBuild or Windows execution).')


if __name__ == '__main__':
    try:
        main()
    except (OSError, RuntimeError, subprocess.CalledProcessError) as exc:
        print('WPF reference type-check FAIL:', exc, file=sys.stderr)
        sys.exit(1)
