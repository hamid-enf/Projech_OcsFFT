#!/usr/bin/env python3
"""Compile/run the pure chart probe on a supplied .NET Core 3.1 host.

Uses source files from the repo and runtime assemblies supplied by the host.
This is NOT a Windows/WPF build or a test of actual drawing. Only overwrites
its named pure/stub probe DLL and runtimeconfig in the selected scratch dir.
"""
import argparse
import json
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


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument('--dotnet', required=True)
    ap.add_argument('--csc', required=True)
    ap.add_argument('--runtime-dir', required=True, help='Microsoft.NETCore.App/3.1.x directory')
    ap.add_argument('--out', required=True, help='Scratch output directory')
    ap.add_argument('--wpf-stubs', action='store_true', help='Run actual WPF lab code with fake WPF types (not real WPF)')
    args = ap.parse_args()
    rt = Path(args.runtime_dir).resolve()
    if not rt.name.startswith('3.1.') or not (rt / 'System.Private.CoreLib.dll').is_file():
        ap.error('runtime-dir must contain a .NET Core 3.1 runtime')
    out = Path(args.out).resolve()
    if out == ROOT or ROOT in out.parents:
        ap.error('--out must be outside the repository checkout')
    out.mkdir(parents=True, exist_ok=True)
    name = 'NativeChartStubProbe' if args.wpf_stubs else 'NativeChartPureProbe'
    dll = out / (name + '.dll')
    config = out / (name + '.runtimeconfig.json')
    if dll.exists():
        dll.unlink()
    refs = ['-r:' + str(f) for f in sorted(rt.glob('*.dll'))]
    src = [NATIVE / 'NativeTrace.cs', NATIVE / 'NativeViewport.cs', NATIVE / 'NativeGestureMath.cs', NATIVE / 'NativeDigitalEdges.cs', NATIVE / 'NativeProjection.cs',
           NATIVE / 'NativeChartDocument.cs', NATIVE / 'NativeDocumentProjection.cs', NATIVE / 'NativeAxisTicks.cs', NATIVE / 'NativeTimeTicks.cs', NATIVE / 'NativeFrequencyTicks.cs', NATIVE / 'NativeSpectrumBars.cs', NATIVE / 'NativeFilterResponse.cs', NATIVE / 'NativeSpectrumSlice.cs', NATIVE / 'NativeTimeSnapshot.cs', NATIVE / 'NativeMsoSlice.cs', NATIVE / 'NativeLogicSlice.cs', NATIVE / 'NativeHeatmap.cs', NATIVE / 'NativeProtocolGuides.cs', NATIVE / 'NativeMesh3D.cs', NATIVE / 'NativeRobotModel.cs',
           NATIVE / 'NativeAnnotations.cs', NATIVE / 'NativePoints.cs', NATIVE / 'NativeXy.cs', NATIVE / 'NativePersistence.cs', NATIVE / 'NativeEditor.cs',
           NATIVE / 'NativeDenseAnalog.cs', NATIVE / 'NativeDenseProjection.cs', NATIVE / 'NativeChartChrome.cs', NATIVE / 'NativeEncoderChrome.cs', NATIVE / 'NativeDecodeRibbon.cs', NATIVE / 'NativeLaneMarks.cs', NATIVE / 'NativeRenderStats.cs', APP / 'ChartLabSamples.cs', APP / 'ChartLabAnalysis.cs', APP / 'ChartLabProtocol.cs'] + CORE_FFT + CORE_PROTOCOL
    if args.wpf_stubs:
        src += [APP / 'SignalLabWindow.RecipePreview.cs', APP / 'SignalLabWindow.NativeTime.cs', APP / 'ArbWaveEditorWindow.NativeTime.cs', APP / 'MixedSignalWindow.NativeTime.cs', APP / 'LogicAnalyzerWindow.NativePreview.cs',
                ROOT / 'tools/NativeChartWpfStubProbe/FftAnalyzerGenerated.cs', ROOT / 'tools/NativeChartWpfStubProbe/SignalLabFakeCore.cs', ROOT / 'tools/NativeChartWpfStubProbe/SignalLabGenerated.cs', ROOT / 'tools/NativeChartWpfStubProbe/ArbEditorGenerated.cs', ROOT / 'tools/NativeChartWpfStubProbe/MsoGenerated.cs', ROOT / 'tools/NativeChartWpfStubProbe/LogicAnalyzerGenerated.cs']
        src += [NATIVE / 'NativeStrokeSink.cs', NATIVE / 'NativeChartSurface.cs', NATIVE / 'NativeMeshSurface.cs', NATIVE / 'NativeRobotSurface.cs', NATIVE / 'NativeHeatmapSurface.cs', NATIVE / 'NativeHeatmapSliceSurface.cs', APP / 'NativeChartLabWindow.cs', APP / 'NativeFilterPreviewWindow.cs', APP / 'NativeTimePreviewWindow.cs', APP / 'NativeDigitalPreviewWindow.cs', APP / 'NativeSpectrumPreviewWindow.cs', APP / 'FftAnalyzerWindow.NativeSpectrum.cs', APP / 'FilterDesignerWindow.xaml.cs',
                ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/BuildInfo.cs',
                ROOT / 'tools/NativeChartWpfStubProbe/FakeWpf.cs', ROOT / 'tools/NativeChartWpfStubProbe/FakeSaveFileDialog.cs', ROOT / 'tools/NativeChartWpfStubProbe/FilterDesignerGenerated.cs', ROOT / 'tools/NativeChartWpfStubProbe/Program.cs',
                ROOT / 'tools/NativeChartWpfStubProbe/RenderBatchUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/ChromeUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/LaneMarkUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/RibbonUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/DenseUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/GestureUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/CursorUiTests.cs',
                ROOT / 'tools/NativeChartWpfStubProbe/DisplayUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/XyUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/XySelectionUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/XyDensityUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/XyTrailUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/XyAspectUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/PersistenceUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/PersistencePlaybackUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/PersistenceControlUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/PersistenceSelectionUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/PersistenceOverlayUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/EditorUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/EditorDrawUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/EditorHistoryUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/EditorTransformUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/EditorBaselineUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/FrequencyUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/MeshUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/MeshGestureUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/SpectrumBarUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/HeatmapUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/HeatmapSliceUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/ProtocolGuideUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/ComputedSpectrumUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/FilterResponseUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/PagedSpectrumUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/StftOwnershipUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/RobotUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/RobotGestureUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/ManualCard411UiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/ManualCard418UiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/ManualCard424UiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/FilterPreviewUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/TimeAxisTitleUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/TimePreviewUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/ArbEditorNativeUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/MsoNativeUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/LogicNativeUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/SignalLabTimeUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/FilterDesignerPreviewUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/FftSpectrumNativeUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/ComputedStftUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/EncoderPreviewUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/DecoderComparisonUiTests.cs', ROOT / 'tools/NativeChartWpfStubProbe/ComputedStftMeshUiTests.cs']
    else:
        src += [ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Workbench.cs', ROOT / 'tools/NativeChartProbe/Program.cs',
                ROOT / 'tools/NativeChartProbe/RenderStatsTests.cs', ROOT / 'tools/NativeChartProbe/DenseTests.cs', ROOT / 'tools/NativeChartProbe/GestureMathTests.cs', ROOT / 'tools/NativeChartProbe/DisplayFeatureTests.cs', ROOT / 'tools/NativeChartProbe/XyTests.cs', ROOT / 'tools/NativeChartProbe/XyHitTests.cs', ROOT / 'tools/NativeChartProbe/XyDensityTests.cs', ROOT / 'tools/NativeChartProbe/XyTrailTests.cs', ROOT / 'tools/NativeChartProbe/XyAspectTests.cs', ROOT / 'tools/NativeChartProbe/PersistenceTests.cs', ROOT / 'tools/NativeChartProbe/EditorTests.cs', ROOT / 'tools/NativeChartProbe/FrequencyTests.cs', ROOT / 'tools/NativeChartProbe/MeshTests.cs', ROOT / 'tools/NativeChartProbe/MeshViewTests.cs', ROOT / 'tools/NativeChartProbe/SpectrumBarTests.cs', ROOT / 'tools/NativeChartProbe/HeatmapTests.cs', ROOT / 'tools/NativeChartProbe/HeatmapColumnTests.cs', ROOT / 'tools/NativeChartProbe/ProtocolGuideTests.cs', ROOT / 'tools/NativeChartProbe/ComputedSpectrumTests.cs', ROOT / 'tools/NativeChartProbe/FilterResponseTests.cs', ROOT / 'tools/NativeChartProbe/TimeSnapshotTests.cs', ROOT / 'tools/NativeChartProbe/MsoSliceTests.cs', ROOT / 'tools/NativeChartProbe/LogicSliceTests.cs', ROOT / 'tools/NativeChartProbe/SpectrumSliceTests.cs', ROOT / 'tools/NativeChartProbe/PagedSpectrumTests.cs', ROOT / 'tools/NativeChartProbe/StftOwnershipTests.cs', ROOT / 'tools/NativeChartProbe/RobotModelTests.cs', ROOT / 'tools/NativeChartProbe/ComputedStftTests.cs', ROOT / 'tools/NativeChartProbe/EncoderPreviewTests.cs', ROOT / 'tools/NativeChartProbe/DecoderComparisonTests.cs', ROOT / 'tools/NativeChartProbe/ComputedStftMeshTests.cs']
    cmd = [args.dotnet, args.csc, '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
           '-target:exe', '-warnaserror+', '-out:' + str(dll)] + refs + list(map(str, src))
    print('Compiling actual source with Roslyn (' + ('fake WPF types' if args.wpf_stubs else 'pure chart') + ')...', flush=True)
    subprocess.run(cmd, check=True, cwd=str(ROOT))
    if not dll.is_file():
        raise RuntimeError('compiler returned success without a new executable')
    config.write_text(json.dumps({'runtimeOptions': {'tfm': 'netcoreapp3.1',
        'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')
    subprocess.run([args.dotnet, str(dll)], check=True, cwd=str(ROOT))


if __name__ == '__main__':
    try:
        main()
    except (OSError, RuntimeError, subprocess.CalledProcessError) as exc:
        print('Native chart pure probe FAIL:', exc, file=sys.stderr)
        sys.exit(1)
