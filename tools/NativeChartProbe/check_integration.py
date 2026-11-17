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


def has_single_utf8_bom(data):
    bom = b'\xef\xbb\xbf'
    return data.startswith(bom) and bom not in data[3:] and not data[3:].startswith(b'\xc3\xaf\xc2\xbb\xc2\xbf')


def check(overlay=None, bom_overlay=None):
    overlay = overlay or {}
    bom_overlay = bom_overlay or {}
    problems = []

    def read(path):
        return overlay[path] if path in overlay else (ROOT / path).read_text(encoding='utf-8-sig')

    def want(condition, message):
        if not condition:
            problems.append(message)

    def check_source_bom(path):
        data = bom_overlay[path] if path in bom_overlay else (ROOT / path).read_bytes()
        want(has_single_utf8_bom(data), path + ' must start with exactly one UTF-8 BOM')

    for path in [BASE + 'src/OcsFFT.App/Views/NativeChartLabWindow.cs',
                 BASE + 'src/OcsFFT.App/Views/ChartLabSamples.cs', BASE + 'src/OcsFFT.App/Views/ChartLabAnalysis.cs', BASE + 'src/OcsFFT.App/Views/ChartLabProtocol.cs', BASE + 'src/OcsFFT.App/Views/NativeFilterPreviewWindow.cs',
                 BASE + 'src/OcsFFT.App/Views/NativeTimePreviewWindow.cs', BASE + 'src/OcsFFT.App/Views/ArbWaveEditorWindow.NativeTime.cs', BASE + 'src/OcsFFT.App/Views/SignalLabWindow.NativeTime.cs', BASE + 'src/OcsFFT.App/Views/SignalLabWindow.RecipePreview.cs',
                 BASE + 'src/OcsFFT.Charting.Native/NativeTimeSnapshot.cs', BASE + 'src/OcsFFT.Core/BuildInfo.cs']:
        check_source_bom(path)

    project_path = BASE + 'src/OcsFFT.Charting.Native/OcsFFT.Charting.Native.csproj'
    app_path = BASE + 'src/OcsFFT.App/OcsFFT.App.csproj'
    chart_path = BASE + 'src/OcsFFT.Charting/OcsFFT.Charting.csproj'
    try:
        native = ET.fromstring(read(project_path))
        app = ET.fromstring(read(app_path))
        chart = ET.fromstring(read(chart_path))
        xaml = ET.fromstring(read(BASE + 'src/OcsFFT.App/MainWindow.xaml'))
        designer_xaml = ET.fromstring(read(BASE + 'src/OcsFFT.App/Views/FilterDesignerWindow.xaml'))
        signal_xaml = ET.fromstring(read(BASE + 'src/OcsFFT.App/Views/SignalLabWindow.xaml'))
        pure_probe = ET.fromstring(read('tools/NativeChartProbe/NativeChartProbe.csproj'))
        fake_probe = ET.fromstring(read('tools/NativeChartWpfStubProbe/NativeChartWpfStubProbe.csproj'))
    except (ET.ParseError, OSError) as exc:
        return ['invalid project/XAML: ' + str(exc)]
    want(not native.findall('.//Reference') and not native.findall('.//ProjectReference')
         and not native.findall('.//PackageReference'), 'native project must not reference external chart packages')
    want(any((x.text or '').strip() == 'true' for x in native.findall('.//UseWPF')),
         'native project must enable WPF')
    targets = ' '.join((x.text or '') for x in native.findall('.//TargetFrameworks'))
    want('net472' in targets and 'net10.0-windows' in targets, 'native project targets missing')
    build = read(BASE + 'src/OcsFFT.Core/BuildInfo.cs')
    build_id = re.search(r'public const string Id = "([^"]+)";', build)
    build_tag = re.search(r'public const string Tag = "([^"]+)";', build)
    round_id = re.fullmatch(r'R[0-9]+\.([0-9]+)', build_id.group(1)) if build_id else None
    versions = [(x.text or '').strip() for x in app.findall('.//Version')]
    want(bool(round_id and build_tag and build_tag.group(1).startswith(build_id.group(1) + ' ')
              and versions == ['0.1.' + round_id.group(1)]),
         'build ID, tag first token and App version must name the same round')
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
    want('new Instrument(RoboticsLab, "Robotics Lab (2D/3D/AR)"),\n            new Instrument(NativeChartLab, "ENF Chart Lab"),' in wb,
         'lab rail position must follow Robotics Lab')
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
    pure_links = {x.get('Include', '').replace('\\', '/') for x in pure_probe.findall('.//Compile')}
    fake_links = {x.get('Include', '').replace('\\', '/') for x in fake_probe.findall('.//Compile')}
    want(any(x.endswith('/NativeTimeSnapshot.cs') for x in pure_links)
         and any(x.endswith('/NativeTimePreviewWindow.cs') for x in fake_links)
         and any(x.endswith('/SignalLabWindow.NativeTime.cs') for x in fake_links)
         and any(x.endswith('/SignalLabWindow.RecipePreview.cs') for x in fake_links)
         and any(x.endswith('/OcsFFT.Charting.Native/*.cs') for x in fake_links)
         and not any((x.text or '').strip().lower() == 'false' for x in fake_probe.findall('.//EnableDefaultCompileItems'))
         and not any(x.get('Remove') for x in fake_probe.findall('.//Compile')),
         'Signal Lab probe projects must compile the same actual native and recipe sources')
    signal = read(BASE + 'src/OcsFFT.App/Views/SignalLabWindow.xaml.cs')
    signal_seam = read(BASE + 'src/OcsFFT.App/Views/SignalLabWindow.NativeTime.cs')
    time_window = read(BASE + 'src/OcsFFT.App/Views/NativeTimePreviewWindow.cs')
    recipe_preview = read(BASE + 'src/OcsFFT.App/Views/SignalLabWindow.RecipePreview.cs')
    start = '        private void RenderRecipePreview(object sender, RoutedEventArgs e)\n'
    method = recipe_preview.split(start, 1)[1] if recipe_preview.count(start) == 1 else ''
    native_button = next((e for e in signal_xaml.iter() if e.get('Click') == 'OnNativeTimePreview'), None)
    want(native_button is not None and 'last successful YT recipe preview' in native_button.get('ToolTip', '')
         and 'not current edits' in native_button.get('ToolTip', '')
         and 'private void OnPreview(object sender, RoutedEventArgs e)' in signal
         and 'RenderRecipePreview(sender, e);' in signal
         and 'private void OnNativeTimePreview(object sender, RoutedEventArgs e)' in signal
         and 'ShowNativeRecipePreview();' in signal
         and any(e.get('Click') == 'OnPreview' for e in signal_xaml.iter())
         and any(e.tag.endswith('}SimpleLineChart') and e.get(xname) == 'PreviewChart' for e in signal_xaml.iter()),
         'Signal Lab parallel preview must be opt-in, labelled and keep the existing product chart')
    valid_return = method.find('MessageBox.Show(this, error, "Signal invalid"')
    invalidate = method.find('_nativeRecipeSnapshot = null;')
    stop = method.find('StopPlay();')
    want(valid_return >= 0 and valid_return < invalidate < stop and method.count('_nativeRecipeSnapshot = null;') == 1
         and '_nativeRecipeDescription = null;' in method and method.count('PublishNativeRecipe(') == 2
         and method.find('PublishNativeRecipe(recipe.SampleRateHz, viewMode, recipe.ChannelBSumEnabled,') > method.find('UpdateStatus("preview ("')
         and method.find('PublishNativeRecipe(recipe.SampleRateHz, 0, false, enforceSeamless, mathOp, samples, null, null);') > method.find('UpdateStatus("preview (Signal 1):'),
         'Signal Lab YT must invalidate before a valid attempt and publish only after complete product previews')
    want('if (_xyMode || _playing || _previewShows != "recipe") return;' in signal_seam
         and 'if (_playing || _xyMode || _previewShows != "recipe"' in signal_seam
         and '_nativeRecipeSnapshot == null || _nativeRecipeDescription == null)' in signal_seam
         and 'values = new[] { a };' in signal_seam and 'values = new[] { b };' in signal_seam
         and 'values = new[] { math };' in signal_seam and 'values = new[] { a, b, math };' in signal_seam
         and 'values = new[] { a, b };' in signal_seam
         and 'new NativeTimeSnapshot(sampleRateHz, names, values, null)' in signal_seam
         and '_nativeRecipeSnapshot = next;' in signal_seam and 'catch (ArgumentException)' in signal_seam
         and 'preview.Owner = this;' in signal_seam and 'preview.Show();' in signal_seam,
         'Signal Lab YT snapshot must preserve selected recipe arrays, isolate failures and reject other sources')
    want('last successful YT preview (' in signal_seam and 'not current edits; no auto-refresh' in signal_seam
         and 'shared Y; Math units may differ' in signal_seam
         and 'no acquisition or measurement; no live updates, playback or device commands.' in time_window
         and not re.search(r'\b(BoardSession|ScopeTapHub|EnfDevice|CaptureFile|DllImport)\b', signal_seam),
         'Signal Lab native provenance must disclose snapshot age, mixed units and synthetic-only authority')
    lab = read(BASE + 'src/OcsFFT.App/Views/NativeChartLabWindow.cs')
    want('SYNTHETIC DATA ONLY · NO BOARD INPUT' in lab, 'synthetic-only warning missing')
    want('ChartLabSamples.AnalogWithArtifacts()' in lab and 'ChartLabSamples.DigitalWithGaps()' in lab
         and 'ChartLabSamples.AnalogClean()' in lab and 'ChartLabSamples.DigitalClean()' in lab,
         'clean and test synthetic fixtures must remain separate')
    want('_chart.PointerChanged += OnPointerChanged;\n            LoadAnalog(false);' in lab,
         'clean analog must be the initial fixture')
    want(all(label in lab for label in ['Analog CLEAN: no inserted peak or gaps', 'Digital CLEAN: no inserted gaps',
         'Analog TEST: intentional peak', 'Digital TEST: intentional gaps']),
         'test artifacts must be explicitly labelled')
    want(all(wiring in lab for wiring in ['zoomIn.Click += delegate { _chart.ZoomIn(); };',
         'zoomOut.Click += delegate { _chart.ZoomOut(); };', 'panLeft.Click += delegate { _chart.PanLeft(); };',
         'panRight.Click += delegate { _chart.PanRight(); };', 'fit.Click += delegate { _chart.Fit(); };']),
         'explicit navigation buttons must be wired')
    want('(_chart.IsFullView ? "FULL VIEW" : "CUSTOM VIEW")' in lab,
         'full and zoomed view must be distinguished')
    want(lab.count('position only; not a measurement') == 5, 'pointer must not be presented as a measurement')
    want('spectrum.Click += delegate { LoadSpectrum(); };' in lab
         and '_chart.SetSpectrum(trace, -120.0, 0.0);' in lab
         and 'synthetic frequency bins, not FFT output' in lab and 'not an FFT, instrument input, or measurement' in lab,
         'spectrum demo must be wired and explicitly synthetic')
    preview = read(BASE + 'src/OcsFFT.App/Views/NativeFilterPreviewWindow.cs')
    want('NativeFilterPreviewSource.SyntheticLab' in lab and 'preview.Owner = this; preview.Show();' in lab
         and 'SOURCE: SYNTHETIC LAB TEST' in preview and 'snapshot only, not acquired data or measurement.' in preview
         and '_chart.UpdateFilterResponse(response, dbMin, dbMax, retainView && finite)' in preview
         and 'No finite dB: default empty view, not a data floor.' in preview,
         'filter preview must stay opt-in, source-labelled and preserve special values')
    want('findSample.Click += delegate { FindSample(); };' in preview
         and '_response.TryNearestSample(frequency, out index)' in preview
         and 'previous selection remains.' in preview
         and 'Nearest original, ties lower; no interpolation or measurement.' in preview
         and 'New snapshot: sample selection cleared.' in preview,
         'filter sample inspection must use original in-domain data, preserve refusals and clear on replacement')
    native_surface = read(BASE + 'src/OcsFFT.Charting.Native/NativeChartSurface.cs')
    want('if (!_chart.SelectFilterSample(next))' in preview
         and 'Frequency outside current X view' in preview
         and 'nonfinite value has no fabricated Y point.' in preview
         and 'DrawSelectedFilterSample(dc, plot);' in native_surface
         and 'if (!NativeTrace.IsFinite(level) || level < _view.YMin || level > _view.YMax) return;' in native_surface,
         'filter selection must show original X and only finite in-view Y without fabricating a point')
    want('int current = _chart.SelectedFilterSample;' in preview
         and 'int selected = _chart.SelectedFilterSample;' in preview and 'private int _sampleIndex' not in preview
         and 'Selection refused: the displayed response is unavailable.' in preview,
         'filter preview readout and navigation must follow the actual marker selection')
    want('Display only; original response and CSV are unchanged.' in preview
         and '_axisButton.Click += delegate { _chart.ToggleValueAxisSide(); };' in preview
         and '_gridButton.Click += delegate { _chart.ToggleGrid(); };' in preview
         and '_borderButton.Click += delegate { _chart.ToggleBorder(); };' in preview
         and '_paletteButton.Click += delegate { _chart.CyclePalette(); };' in preview
         and '_modeButton.Click += delegate { _chart.CycleAnalogRenderMode(); };' in preview,
         'filter preview appearance controls must remain display only and independently wired')
    designer = read(BASE + 'src/OcsFFT.App/Views/FilterDesignerWindow.xaml.cs')
    want(any(e.get('Click') == 'OnNativePreview' for e in designer_xaml.iter())
         and any(e.tag.endswith('}SimpleLineChart') and e.get(xname) == 'ResponseChart' for e in designer_xaml.iter())
         and 'ResponseChart.SetParametricData(0, nextFreqs, nextMagDb);' in designer
         and 'ResponseChart.ZoomExtents();' in designer
         and '_previewFreqs = _freqs;' in designer and '_previewMagDb = _magDb;' in designer
         and designer.count('new NativeFilterResponse(_previewFreqs, _previewMagDb)') == 2
         and 'NativeFilterPreviewSource.FilterDesignerSnapshot' in designer and 'preview.Show();' in designer
         and 'builder.Append(_freqs[i].ToString("R",' in designer and 'builder.Append(_magDb[i].ToString("R",' in designer
         and 'Does not update automatically.' in preview,
         'parallel filter preview must keep the existing chart and original CSV source')
    want('var nextFreqs = new double[SweepPoints];' in designer
         and 'var nextMagDb = new double[SweepPoints];' in designer
         and 'Previous response, CSV and native preview remain unchanged.' in designer
         and 'ResponseChart.ZoomExtents();' in designer and '_freqs = nextFreqs; _magDb = nextMagDb;' in designer
         and designer.index('ResponseChart.ZoomExtents();') < designer.index('_freqs = nextFreqs; _magDb = nextMagDb;')
         and 'nextMagDb[i] = firTaps != null' in designer,
         'filter response sweep must publish only after all original points complete')
    want('preview.BindRefresh(delegate' in designer
         and 'preview.Closed += delegate { preview.BindRefresh(null); };' in designer
         and 'preview.ReportRefreshFailure(ex.Message);' in designer
         and '_refreshButton.IsEnabled = refresh != null;' in preview
         and '_refreshAction != null) _refreshAction();' in preview
         and 'Refresh snapshot copies the latest successful design on request.' in preview,
         'parallel filter refresh must be explicit, preserve the old snapshot on refusal and disconnect on close')
    analysis = read(BASE + 'src/OcsFFT.App/Views/ChartLabAnalysis.cs')
    want('fftHann.Click += delegate { LoadCalculatedSpectrum(WindowKind.Hann); };' in lab
         and 'fftRect.Click += delegate { LoadCalculatedSpectrum(WindowKind.Rect); };' in lab
         and 'product analyzer from a synthetic waveform' in lab and 'not board data' in lab,
         'computed FFT fixture must expose both windows and synthetic provenance')
    want('fftHamming.Click += delegate { LoadCalculatedSpectrum(WindowKind.Hamming); };' in lab
         and 'fftBlackman.Click += delegate { LoadCalculatedSpectrum(WindowKind.Blackman); };' in lab
         and 'fftFlatTop.Click += delegate { LoadCalculatedSpectrum(WindowKind.FlatTop); };' in lab
         and '&& window != WindowKind.Blackman && window != WindowKind.FlatTop)' in analysis,
         'additional FFT windows must select actual supported synthetic calculations')
    want('SpectrumAnalyzer.Analyze(SpectrumFixture(), SpectrumSampleRate, window, 1)' in analysis
         and 'result.NonFiniteSamples != 0 || !NativeTrace.IsFinite(value)' in analysis
         and 'hz[k] != k * result.BinWidthHz' in analysis,
         'computed FFT must use actual synthetic analysis, preserve frequency bins and mask invalid data')
    want(not re.search(r'\b(BoardSession|ScopeTapHub|EnfDevice|CaptureFile|DllImport)\b', analysis),
         'computed fixtures must remain disconnected from hardware/acquisition')
    spectrum_model = read(BASE + 'src/OcsFFT.Charting.Native/NativeSpectrumBars.cs')
    spectrum_surface = read(BASE + 'src/OcsFFT.Charting.Native/NativeChartSurface.cs')
    want('public static class NativeSpectrumInspector' in spectrum_model
         and 'if (!NativeTrace.IsFinite(level)) continue;' in spectrum_model
         and 'level > best' in spectrum_model
         and '_spectrumBinIndex += direction;' in spectrum_surface
         and 'No finite source bins in the last searched X view; missing values remain unknown. Re-run after navigation.' in spectrum_surface
         and 'DrawSelectedSpectrumBin(dc, plot);' in spectrum_surface
         and '_spectrumMax.Click += delegate { _chart.SelectSpectrumMaximum(); };' in lab
         and 'unknown bins may be higher. Not a global or calibrated peak.' in lab,
         'spectrum bin inspection must retain explicit finite bins and disclose unknowns')
    want('_spectrumBars.Click += delegate { _chart.ToggleSpectrumBars(); };' in lab
         and 'conservatively masked gap buckets (display only; no peak hold)' in lab,
         'spectrum bars must be display-only and disclose masked gaps')
    adapter = read(BASE + 'src/OcsFFT.App/Views/ChartLabProtocol.cs')
    analysis = read(BASE + 'src/OcsFFT.App/Views/ChartLabAnalysis.cs')
    heat_model = read(BASE + 'src/OcsFFT.Charting.Native/NativeHeatmap.cs')
    want('public const int MaxColumns = 128;' in heat_model and 'public const int MaxRows = 129;' in heat_model,
         'heatmap bounds must remain separately declared for the R167 member model')
    mesh_surface = read(BASE + 'src/OcsFFT.Charting.Native/NativeMeshSurface.cs')
    mesh_model = read(BASE + 'src/OcsFFT.Charting.Native/NativeMesh3D.cs')
    want('public enum NativeMeshHit { None, One, Ambiguous }' in mesh_model
         and 'if (second <= closest + 1.0) return NativeMeshHit.Ambiguous;' in mesh_model
         and 'px < left || px > right || py < top || py > bottom' in mesh_model
         and '_selectedRow = vertex.Row; _selectedColumn = vertex.Column;' in mesh_surface
         and 'if (pick) PickVertex(point, plot);' in mesh_surface
         and 'Screen-space only, not depth or measurement.' in lab,
         '3D vertex picking must preserve finite identity and reject screen ambiguity')
    want('public struct NativeMeshVertex' in mesh_model
         and 'if (double.IsNaN(mesh.HeightAt(row, col))) continue;' in mesh_model
         and 'vertices.Add(new NativeMeshVertex(px[row, col], py[row, col], row, col, mesh.HeightAt(row, col)));' in mesh_model
         and 'public int FiniteVertexCount' in mesh_surface
         and 'NativeMeshVertex vertex = _geometry.VertexAt(i);' in mesh_surface
         and 'points3D.Click += delegate { mesh.ToggleVertices(); };' in lab
         and 'finite source vertices before clipping; points may overlap' in lab,
         '3D points must retain only finite source vertices and disclose pre-clipping counts')
    want('public enum NativeMeshDirections { Both, XRows, YColumns }' in mesh_model
         and 'if (lines[i].AlongRows) _rowCount++;' in mesh_model
         and 'public int FilteredSegmentCount' in mesh_surface
         and 'NativeMeshDirections.XRows && !line.AlongRows' in mesh_surface
         and 'NativeMeshDirections.YColumns && line.AlongRows' in mesh_surface
         and 'wires3D.Click += delegate { mesh.CycleDirections(); };' in lab
         and 'adjacent segments enabled before clipping; gaps are not bridged.' in lab,
         '3D wire directions must filter existing segments only and report filtered versus total before clipping')
    want('axes3D.Click += delegate { mesh.ToggleAxes(); };' in lab
         and 'not calibrated data or a robot coordinate frame' in lab
         and 'if (_showAxes) DrawAxes(dc, plot);' in mesh_surface
         and 'NativeMeshAxes.TryCreate(_view.Yaw, _view.Pitch, out axes)' in mesh_surface
         and 'dc.PushClip(new RectangleGeometry(box));' in mesh_surface
         and '"DIRECTION ONLY"' in mesh_surface and '" · edge-on"' in mesh_surface
         and 'Xx = cy, Xy = sy * sp, Yx = -sy, Yy = cy * sp, Zx = 0, Zy = -cp' in mesh_model,
         '3D orientation must remain camera-aligned, clipped and direction-only')
    want('top3D.Click += delegate { mesh.ApplyPreset(NativeMeshPreset.Top); };' in lab
         and 'front3D.Click += delegate { mesh.ApplyPreset(NativeMeshPreset.Front); };' in lab
         and 'side3D.Click += delegate { mesh.ApplyPreset(NativeMeshPreset.Side); };' in lab
         and 'oblique3D.Click += delegate { mesh.ApplyPreset(NativeMeshPreset.Oblique); };' in lab
         and 'Pan and zoom are preserved; not calibrated or a robot frame.' in lab
         and 'case NativeMeshPreset.Top: yaw = 0; pitch = 90; break;' in mesh_model
         and 'case NativeMeshPreset.Front: yaw = 0; pitch = 0; break;' in mesh_model
         and 'case NativeMeshPreset.Side: yaw = 90; pitch = 0; break;' in mesh_model
         and 'return TryCreate(yaw, pitch, start.Zoom, start.PanX, start.PanY, out next);' in mesh_model
         and 'if (!NativeMeshView.TryPreset(_view, preset, out next)) return false;' in mesh_surface,
         '3D camera presets must preserve pan, zoom, projection and non-calibrated provenance')
    want('meshStft.Click += delegate { LabStftMesh data = ChartLabAnalysis.CalculatedStftMeshFixture(false);' in lab
         and 'meshGap.Click += delegate { LabStftMesh data = ChartLabAnalysis.CalculatedStftMeshFixture(true);' in lab
         and 'Not board data, calibrated voltage, or a measurement' in lab
         and 'independent of 2D selection' in lab,
         '3D STFT controls must disclose independent synthetic display and clipping')
    want('NativeHeatmap map = StftSnapshot(result);' in analysis
         and 'heights[row, col] = double.NaN; unknown++; continue;' in analysis
         and 'result.FrameStartSeconds[result.FrameCount - 1], result.SampleRateHz / 2.0' in analysis
         and 'heights[row, col] = 2.0 * (clipped - floorDb) / (ceilingDb - floorDb) - 1.0;' in analysis,
         '3D STFT mapping must retain gaps, physical extents and normalized clipping')
    neighbor_mesh = read(BASE + 'src/OcsFFT.Charting.Native/NativeMesh3D.cs')
    neighbor_surface = read(BASE + 'src/OcsFFT.Charting.Native/NativeMeshSurface.cs')
    want('double.IsNaN(_heights[r, c]) ? NativeMeshNeighbor.Unknown : NativeMeshNeighbor.Finite' in neighbor_mesh
         and 'if (!cardinal || row < 0 || row >= Rows || column < 0 || column >= Columns' in neighbor_mesh
         and '_mesh != null && _showVertices' in neighbor_surface
         and 'is UNKNOWN; selection unchanged; no gap skipped.' in neighbor_surface
         and 'rowPrev3D.Click += delegate { mesh.MoveSelectedVertex(-1, 0); };' in lab
         and 'colNext3D.Click += delegate { mesh.MoveSelectedVertex(0, 1); };' in lab,
         '3D neighbor navigation must preserve cardinal source indices and unknowns')
    focus_heat = read(BASE + 'src/OcsFFT.Charting.Native/NativeHeatmap.cs')
    focus_heat_surface = read(BASE + 'src/OcsFFT.Charting.Native/NativeHeatmapSurface.cs')
    focus_spectrum = read(BASE + 'src/OcsFFT.Charting.Native/NativeSpectrumBars.cs')
    focus_chart = read(BASE + 'src/OcsFFT.Charting.Native/NativeChartSurface.cs')
    want('cellWidth * 1.24' in focus_heat and 'lower <= start && upper >= end' in focus_heat
         and 'if (_data == null || !_data.TryCellFit(_selectedRow, _selectedColumn, out next)) return false;' in focus_heat_surface
         and 'cellFit.Click += delegate { heatmap.FitSelection(); };' in lab
         and 'NativeSpectrumInspector.TryCenterBin(_document.SeriesAt(0).Trace, _spectrumBinIndex, _view, out view)' in focus_chart
         and 'Selected original bin in X; bounds may limit centering; unknown values remain unknown.' in focus_chart
         and 'next.XMin > frequency || next.XMax < frequency' in focus_spectrum
         and '_spectrumCenter.Click += delegate { _chart.CenterSpectrumBin(); };' in lab,
         'STFT cell fit and spectrum bin center must retain supplied coordinates and unknowns')
    group_protocol = read(BASE + 'src/OcsFFT.Charting.Native/NativeProtocolGuides.cs')
    group_surface = read(BASE + 'src/OcsFFT.Charting.Native/NativeChartSurface.cs')
    want('item.GroupId == frame.GroupId && item.Source == frame.Source && item.Lane == frame.Lane' in group_protocol
         and 'frame.Shape != NativeProtocolShape.Frame || frame.GroupId == 0' in group_protocol
         and 'TryFirstFrameGroupMember(_protocolFrameGuideIndex, shape, out index)' in group_surface
         and 'ordinary next/previous remains global' in lab
         and 'group unspecified; group links unavailable' in lab,
         'protocol group jumps must use explicit nonzero identity, source/lane and visibility')
    want('AddI2cDecoderBands(guides, decoded);' in adapter
         and 'decoded.Rows.Count != decoded.Annotations.Count' in adapter
         and 'row.StartSeconds != a.StartSeconds || row.EndSeconds != a.EndSeconds' in adapter
         and 'isByte ? NativeProtocolShape.Frame : NativeProtocolShape.Cycle' in adapter
         and 'not a transaction or a complete ACK cell' in lab,
         'I2C byte bands must match supplied rows and annotations; conditions are not bytes')
    want('AddDecoderGuide(guides, a, NativeProtocolShape.Frame, 0);' in adapter
         and 'a.Lane != 0 || a.Track != expectedTrack' in adapter
         and 'Decoder word bands copy explicit annotation spans; row errors remain separate.' in lab,
         'UART word frames must use supplied source annotations and preserve row verdicts')
    want('decode.Click += delegate { LoadUartComparison(false, false); };' in lab
         and 'decodeError.Click += delegate { LoadUartComparison(true, false); };' in lab
         and 'decodeGap.Click += delegate { LoadUartComparison(false, true); };' in lab
         and 'no device capture or output' in lab and 'derived from the decoder row' in lab,
         'UART decoder comparison must disclose simulated input and derived marker')
    want('new UartDecoder().Decode(capture, config)' in adapter
         and 'a.StartSeconds, a.EndSeconds, a.Label, 0' in adapter
         and 'LogicFilter.BuildSeamIndexArray(capture.SampleCount' in adapter
         and 'foreach (string warning in decoded.Warnings) summaries.Add(warning);\n            if (guides.Count > NativeProtocolGuides.MaxGuides) throw new ArgumentException("Decoder guide budget exceeded.");\n            return new LabUartComparison(' in adapter,
         'UART decoder comparison must preserve source annotations, seams and warnings')
    want('uart.Click += delegate { LoadUartEncoder(false); };' in lab
         and 'uartParity.Click += delegate { LoadUartEncoder(true); };' in lab
         and 'no device output' in lab and 'bit group is unspecified' in lab,
         'UART preview must disclose synthetic source and explicit bit grouping')
    want('ProtocolEncoderEngine.Compile(EncoderProtocolKind.Uart' in adapter
         and 'bit.StartTick / rate, bit.EndTick / rate, label, 0' in adapter
         and 'span.Label, span.CommandIndex + 1' in adapter
         and 'NativeProtocolShape.Cycle ? 0.27 : 0.39' in read(BASE + 'src/OcsFFT.Charting.Native/NativeChartSurface.cs'),
         'UART preview must retain explicit tick and group metadata on distinct tracks')
    lane_protocol = read(BASE + 'src/OcsFFT.Charting.Native/NativeProtocolGuides.cs')
    lane_surface = read(BASE + 'src/OcsFFT.Charting.Native/NativeChartSurface.cs')
    want('NativeProtocolLaneProvenance laneProvenance = NativeProtocolLaneProvenance.Unspecified' in lane_protocol
         and 'LaneProvenance = laneProvenance;' in lane_protocol
         and 'span.Label, span.CommandIndex + 1,\n                    NativeProtocolLaneProvenance.DisplayConvention' in adapter
         and '"CMD G" + group.ToString(CultureInfo.InvariantCulture), group,\n                    NativeProtocolLaneProvenance.DisplayConvention' in adapter
         and 'bit.EndTick / rate, label, 0, NativeProtocolLaneProvenance.SourceRole' in adapter
         and 'if (row.Lane == -1) return NativeProtocolLaneProvenance.DisplayConvention;' in adapter
         and 'if (row.Lane == expectedSourceLane) return NativeProtocolLaneProvenance.SourceRole;' in adapter
         and 'Decoder row lane conflicts with the expected source role.' in adapter
         and 'command/cycle lane is a display convention (SDA)' in lab
         and 'row markers are assigned to SIM SDA by convention' in lab
         and 'lane is a display convention' in lane_surface,
         'protocol lane provenance must distinguish source roles from display conventions')
    want('i2c.Click += delegate { LoadI2cEncoder(); };' in lab
         and 'not a peripheral acknowledgement' in lab
         and 'ProtocolEncoderEngine.Compile(EncoderProtocolKind.I2c' in adapter
         and 'NativeProtocolShape.Cycle, dataRole,' in adapter
         and 'bit.DataRoleIndex != dataRole' in adapter,
         'I2C preview must map explicit SDA bit roles and disclose synthetic ACK')
    want('i2cDecode.Click += delegate { LoadI2cComparison(false); };' in lab
         and 'i2cGap.Click += delegate { LoadI2cComparison(true); };' in lab
         and 'ACK is generated, not observed' in lab
         and 'new I2cDecoder().Decode(capture, config)' in adapter
         and 'config.MapPin(I2cDecoder.SclPin, 0);' in adapter
         and 'config.MapPin(I2cDecoder.SdaPin, 1);' in adapter
         and 'Unexpected I2C SDA lane or track.' in adapter
         and 'row.Kind == "i2c-start" || row.Kind == "i2c-restart" || row.Kind == "i2c-stop"' in adapter,
         'I2C decoder comparison must preserve simulated role, condition and ACK provenance')
    want(not re.search(r'\b(BoardSession|ScopeTapHub|EnfDevice|CaptureFile|DllImport)\b', adapter),
         'UART preview must remain disconnected from hardware/acquisition')
    want('protocol.Click += delegate { LoadProtocol(); };' in lab
         and 'ChartLabSamples.ProtocolDemoGuides(document)' in lab
         and '_protocolFilter.Click += delegate { _chart.CycleProtocolGuides(); };' in lab
         and 'no product encoder/decoder connection' in lab and 'suppressed by missing coverage (may hide valid data)' in lab,
         'protocol demo must use explicit synthetic guides and disclose suppression')
    protocol = read(BASE + 'src/OcsFFT.Charting.Native/NativeProtocolGuides.cs')
    want('public const int MaxGuides = 128;' in protocol and 'guides.Clone()' in protocol
         and '!trace.BreakBefore(left + 1)' in protocol and 'Membership is never inferred from overlapping time ranges.' in protocol,
         'protocol guide snapshots must be bounded, copied and seam-aware')
    protocol_surface = read(BASE + 'src/OcsFFT.Charting.Native/NativeChartSurface.cs')
    want('_protocolBands.Click += delegate { _chart.ToggleProtocolDetail(NativeProtocolDetails.Bands); };' in lab
         and '_protocolBits.Click += delegate { _chart.ToggleProtocolDetail(NativeProtocolDetails.Bits); };' in lab
         and '_protocolMarkers.Click += delegate { _chart.ToggleProtocolDetail(NativeProtocolDetails.Markers); };' in lab
         and 'if ((_protocolDetails & detail) == 0) continue;' in protocol_surface
         and 'if (!_protocolGuides.KnownAt(i) || (_protocolMask & (int)item.Source) == 0) continue;' in protocol_surface,
         'protocol detail controls must remain independent and gap-aware')
    want('_protocolBitGrid.Click += delegate { _chart.ToggleProtocolBitGrid(); };' in lab
         and '_protocolBitBadges.Click += delegate { _chart.ToggleProtocolBitBadges(); };' in lab
         and 'bool showBand = !bit || _protocolBitBadges;' in protocol_surface
         and 'bool showEdge = !bit || _protocolBitGrid;' in protocol_surface
         and '_protocolBitGrid.IsEnabled = _protocolBitBadges.IsEnabled = hasBits;' in lab,
         'protocol bit grid and badges must remain independent under the master bit filter')
    protocol_bit = protocol.split('public bool TryNearestBitBoundary', 1)[-1].split('public bool TryNearestMarker', 1)[0]
    protocol_marker = protocol.split('public bool TryNearestMarker', 1)[-1].split('private static bool SegmentKnown', 1)[0]
    want('_protocolSnap.Click += delegate { _chart.ToggleProtocolBitSnap(); };' in lab
         and '_protocolSnap.IsEnabled = _chart.CanSnapProtocolBits;' in lab
         and 'if (_edgeSnap) _protocolBitSnap = false;' in protocol_surface
         and 'if (_protocolBitSnap) _edgeSnap = false;' in protocol_surface
         and 'if (!_known[i] || item.Shape != NativeProtocolShape.Bit || item.Lane != lane' in protocol_bit
         and '|| (sourceMask & (int)item.Source) == 0) continue;' in protocol_bit
         and 'candidate < viewMin || candidate > viewMax || distance > best' in protocol_bit
         and 'if (!Covered(trace, left, right, left == right)) continue;' in protocol_bit,
         'bit snap must use visible explicit known endpoints with provenance and no gap crossing')
    want('_markerSnap.Click += delegate { _chart.ToggleProtocolMarkerSnap(); };' in lab
         and '_markerSnap.IsEnabled = _chart.CanSnapProtocolMarkers;' in lab
         and 'if (_edgeSnap) _protocolMarkerSnap = false;' in protocol_surface
         and 'if (_protocolBitSnap) _protocolMarkerSnap = false;' in protocol_surface
         and 'if (_protocolMarkerSnap) { _edgeSnap = false; _protocolBitSnap = false; }' in protocol_surface
         and 'if (!CanSnapProtocolMarkers) _protocolMarkerSnap = false;' in protocol_surface
         and 'if (!_known[i] || item.Shape != NativeProtocolShape.Marker || item.Lane != lane' in protocol_marker
         and '|| (sourceMask & (int)item.Source) == 0) continue;' in protocol_marker
         and 'candidate < viewMin || candidate > viewMax || distance > best' in protocol_marker
         and 'if (!Covered(trace, left, right, left == right)) continue;' in protocol_marker,
         'marker snap must use visible explicit known markers and disarm on hidden sources')
    cursor_math = read(BASE + 'src/OcsFFT.Charting.Native/NativeGestureMath.cs')
    want('if (!_chart.IsSpectrum)\n                {\n                    double reciprocal;' in lab
         and 'NativeCursorMath.TryReciprocalTime(_chart.CursorA, _chart.CursorB, out reciprocal)' in lab
         and 'not signal measurements):' in lab
         and 'if (!NativeTrace.IsFinite(value) || value <= 0.0) return false;' in cursor_math,
         'cursor reciprocal must be finite, time-axis only and not claim a signal measurement')
    marker_navigation = protocol.split('private bool ValidMarkerFilter', 1)[-1].split('private bool ValidCycleFilter', 1)[0]
    want('_markerFirst.Click += delegate { _chart.FocusProtocolMarker(0); };' in lab
         and '_markerPrev.Click += delegate { _chart.FocusProtocolMarker(-1); };' in lab
         and '_markerNext.Click += delegate { _chart.FocusProtocolMarker(1); };' in lab
         and 'Jumps may cross gaps; no continuity or measurement is implied.' in lab
         and '" s · last focus only"' in lab
         and 'if (known[i] && copy[i].Shape == NativeProtocolShape.Marker) markers.Add(i);' in protocol
         and 'return (sourceMask & (int)item.Source) != 0 && (laneMask & (1 << item.Lane)) != 0;' in marker_navigation
         and 'NativeNavigation.TryPanX(current, Document.Fit.XMin, Document.Fit.XMax, shift, out next)' in marker_navigation
         and '!_protocolGuides.TryMarkerView(index, _view, out view)' in protocol_surface
         and '(_protocolDetails & NativeProtocolDetails.Markers) == 0) return 0;' in protocol_surface
         and '_protocolMarkerGuideIndex = index; NotifyViewportChanged(); return true;' in protocol_surface,
         'marker navigation must respect known coverage, filters, scale and source provenance')
    want('_cycleFirst.Click += delegate { _chart.FocusProtocolCycle(0); };' in lab
         and '_cyclePrev.Click += delegate { _chart.FocusProtocolCycle(-1); };' in lab
         and '_cycleNext.Click += delegate { _chart.FocusProtocolCycle(1); };' in lab
         and 'if (known[i] && copy[i].Shape == NativeProtocolShape.Cycle) cycles.Add(i);' in protocol
         and 'return _items[index].Source == source && (laneMask & (1 << _items[index].Lane)) != 0;' in protocol
         and '!_protocolGuides.TryCycleView(index, _view, out view)' in protocol_surface,
         'encoder cycle navigation must use only explicit visible known spans')
    want('heatCalc.Click += delegate { NativeHeatmap map = ChartLabAnalysis.CalculatedStftFixture(false);' in lab
         and 'heatGap.Click += delegate { NativeHeatmap map = ChartLabAnalysis.CalculatedStftFixture(true);' in lab
         and 'Bin-centred bands clipped at Nyquist differ from product floor-cell ownership' in lab,
         'computed STFT controls must disclose synthetic origin and distinct bin ownership')
    want('heatRect.Click += delegate { NativeHeatmap map = ChartLabAnalysis.CalculatedStftFixture(false, WindowKind.Rect);' in lab
         and 'heatHamming.Click += delegate { NativeHeatmap map = ChartLabAnalysis.CalculatedStftFixture(false, WindowKind.Hamming);' in lab
         and 'heatHammingGap.Click += delegate { NativeHeatmap map = ChartLabAnalysis.CalculatedStftFixture(true, WindowKind.Hamming);' in lab
         and 'if (window != WindowKind.Rect && window != WindowKind.Hamming)' in analysis
         and 'StftAnalyzer.Analyze(StftFixture(includeGap), SpectrumSampleRate, window, StftSize, StftHop)' in analysis,
         'STFT window choices must use the advertised product window and preserve invalid frames')
    want('StftAnalyzer.Analyze(StftFixture(includeGap), SpectrumSampleRate, WindowKind.Hann, StftSize, StftHop)' in analysis
         and 'result.InvalidAmplitudeCells != 0 || !NativeTrace.IsFinite(value)' in analysis
         and 'frequencies[result.Bins] = result.SampleRateHz / 2.0;' in analysis,
         'computed STFT must preserve source cells, unknowns and Nyquist boundary')
    want('public static NativeHeatmap StftSnapshotPage(' in analysis
         and 'result.FrameCount < 1 || result.FrameCount > 4800' in analysis
         and 'double value = result.Db[firstFrame + f][firstBin + k];' in analysis
         and 'amplitudesUnknown || !NativeTrace.IsFinite(value) ? double.NaN : value;' in analysis
         and 'result.FrameStartSeconds[next]' in analysis,
         'paged STFT must stay bounded, source-exact and gap-aware')
    want('heat256.Click += delegate { loadPage(256, false); };' in lab
         and 'heat1024.Click += delegate { loadPage(1024, false); };' in lab
         and 'heat4096.Click += delegate { loadPage(4096, false); };' in lab
         and 'heatPageGap.Click += delegate { loadPage(256, true); };' in lab
         and 'other frames and bins are not shown' in lab and 'Not board input or measurement.' in lab,
         'paged STFT controls must disclose partial synthetic source')
    heat_surface = read(BASE + 'src/OcsFFT.Charting.Native/NativeHeatmapSurface.cs')
    want('public struct NativeHeatmapCellProjection' in heat_model
         and 'HasTimeStart = t0 >= view.XMin, HasTimeEnd = t1 <= view.XMax' in heat_model
         and 'HasFrequencyStart = f0 >= view.YMin, HasFrequencyEnd = f1 <= view.YMax' in heat_model
         and 'if (cell.HasTimeStart) dc.DrawLine(Selected' in heat_surface
         and 'if (cell.HasFrequencyEnd) dc.DrawLine(Selected' in heat_surface
         and '_selectedRow += rowDelta; _selectedColumn += columnDelta;' in heat_surface
         and 'cellNext.Click += delegate { heatmap.MoveSelection(0, 1); };' in lab
         and 'unknown cells are not skipped. No wrap, interpolation, page switch or view change.' in lab,
         'heat cell navigation must preserve explicit gaps and true clipped edges')
    want('applyRange.Click += delegate' in lab and 'slice.TrySetLevelRange(heatmap.Floor, heatmap.Ceiling);' in lab
         and 'not product-exact palettes' in lab and 'NativeHeatmap.IsValidLevelRange(floor, ceiling)' in heat_surface
         and 'double.IsNaN(value) ? Gap : PaletteBrush(value)' in heat_surface,
         'heat display options must stay bounded, synchronized and gap-aware')
    want('toStft.Click += delegate { stftSection.BringIntoView(); };' in lab
         and 'heatmap.SetData(ChartLabSamples.HeatmapDemo());' in lab
         and 'not an STFT, live input, or measurement' in lab and 'double.IsNaN(level) ? "UNKNOWN GAP"' in lab,
         'heatmap demo must remain explicit, synthetic and gap-aware')
    slice_code = read(BASE + 'src/OcsFFT.Charting.Native/NativeHeatmapSliceSurface.cs')
    want('slice.SetColumn(new NativeHeatmapColumn(heatmap.Data, col));' in lab
         and 'no FFT/STFT or interpolation' in lab and 'Rose is unknown' in lab
         and 'sliceFit.Click += delegate { slice.FitView(); };' in lab
         and 'if (double.IsNaN(level)) dc.DrawRectangle(Gap' in slice_code
         and 'column.FrequencyEdge(0)' in slice_code and 'bool sameMap = _column != null && ReferenceEquals(_column.Map, column.Map);' in slice_code,
         'heatmap slice must preserve explicit edges and unknown synthetic cells')
    want('VerticalScrollBarVisibility = ScrollBarVisibility.Auto' in lab
         and 'new NativeChartSurface { MinHeight = 220 }' in lab and 'root.MinHeight = Math.Max(720.0' in lab
         and 'to3D.Click += delegate { threeD.BringIntoView(); };' in lab
         and 'mesh.SetMesh(ChartLabSamples.MeshDemo());' in lab
         and 'not STFT, board data, or a measurement' in lab,
         'independent synthetic 3D demo must be scrollable with a usable main chart')
    want('toRobot.Click += delegate { robotSection.BringIntoView(); };' in lab
         and 'page.Children.Add(threeD);' in lab and 'page.Children.Add(robotSection);' in lab
         and lab.index('page.Children.Add(threeD);') < lab.index('page.Children.Add(robotSection);')
         and 'ROBOT TEST · OFFLINE SIMULATED SCHEMATIC' in lab
         and 'No device, telemetry, commands or safety validation.' in lab,
         'robot must remain an independent offline section after the heightfield')
    robot_surface = read(BASE + 'src/OcsFFT.Charting.Native/NativeRobotSurface.cs')
    robot_model = read(BASE + 'src/OcsFFT.Charting.Native/NativeRobotModel.cs')
    want('yawPlus.Click += delegate { robot.StepJoint(0, 1); };' in lab
         and 'wristMinus.Click += delegate { robot.StepJoint(3, -1); };' in lab
         and 'Dots are discrete synthetic TCP snapshots, no path, speed or timing; only changed poses are recorded.' in lab
         and 'public const int MaximumHistory = 16;' in robot_surface
         and 'NativeMeshView.TryPan(_pressView' in robot_surface
         and 'NativeMeshView.TryZoom(_pressView' in robot_surface
         and 'if (!Valid(yaw) || !Valid(shoulder) || !Valid(elbow) || !Valid(wrist)) return false;' in robot_model,
         'robot gesture and pose controls must remain bounded offline display only')
    want('Floor grid is a synthetic visual reference, not a work envelope.' in lab
         and 'robotGrid.Click += delegate { robot.ToggleGrid(); };' in lab
         and 'robotLabels.Click += delegate { robot.ToggleLabels(); };' in lab
         and 'if (_showGrid)' in robot_surface and 'if (_showLabels)' in robot_surface
         and 'for (int i = -4; i <= 4; i++)' in robot_surface
         and 'DrawTag(dc, "TCP (sim)", Project(_scene.Tcp, plot), LabelBrush, dpi, plot);' in robot_surface
         and 'if (!plot.Contains(anchor)) return;' in robot_surface,
         'robot visual references must be optional, anchored and explicitly synthetic')
    want('SIM pose draft in degrees (decimal point)' in lab
         and 'Draft changes nothing until Apply' in lab and 'not a physical limit.' in lab
         and 'NativeRobotPose.TryParseDegrees(yawDraft.Text, shoulderDraft.Text, elbowDraft.Text, wristDraft.Text, out pose)' in lab
         and 'SIM pose refused:' in lab and 'previous pose remains.' in lab
         and 'robot.SetPose(pose);' in lab and 'SIM pose applied locally only' in lab
         and 'Draft loaded from current SIM pose; nothing applied or sent.' in lab,
         'robot pose input must be explicit, validated and synthetic-only')
    analysis = read(BASE + 'src/OcsFFT.App/Views/ChartLabAnalysis.cs')
    want('hz[i] = OriginalFrequencyAt(start + i); double value = OriginalDbAt(start + i);' in analysis
         and 'dc.DrawEllipse(HistoryBrush, null, Project(HistoryAt(i), plot), 2.5, 2.5);' in robot_surface,
         'FFT and robot drawing must use their original snapshot accessors')
    mesh = read(BASE + 'src/OcsFFT.Charting.Native/NativeMeshSurface.cs')
    mesh_model = read(BASE + 'src/OcsFFT.Charting.Native/NativeMesh3D.cs')
    want('drag3D.Click += delegate { mesh.ToggleDragMode(); };' in lab
         and 'left drag pans or rotates; right drag right/up zooms uniformly' in lab.lower()
         and 'NativeMeshView.TryPan(_pressView' in mesh and 'NativeMeshView.TryRotate(_pressView' in mesh
         and 'NativeMeshView.TryZoom(_pressView' in mesh and '_rotateDrag && !_zoomDrag' in mesh
         and 'public const double MinZoom = 0.25, MaxZoom = 8.0, MaxPan = 32.0;' in mesh_model,
         '3D drag controls must remain bounded and synthetic')
    want('if (_chart.Layout == NativeChartLayout.DigitalLanes\n                && _chart.TryGetPointerTime(out x))' in lab,
         'digital pointer must show lane even with a single trace')
    want(': " · no visible lanes")' in lab, 'hidden digital status must not claim a Y axis')
    want(all(x in lab for x in ['pair.Click += delegate { LoadPair(); };',
         'lanes.Click += delegate { LoadLanes(false); };', 'lanesGap.Click += delegate { LoadLanes(true); };',
         'ChartLabSamples.AnalogPair()', 'ChartLabSamples.DigitalLanes(testGap)']),
         'multi-series fixture controls must be wired')
    want('group == 0 ? 0x00FF : (group == 1 ? 0xFF00 : 0xFFFF)' in lab
         and 'group == 0 ? 1 : (group == 1 ? 2 : 3)' in lab,
         'multi-series visibility masks must retain original lane identity')
    want('SetLegend("● A", Solid(0x57, 0xD5, 0xEC), "● B", Solid(0xB7, 0xE8, 0x7B),' in lab
         and 'synthetic display lanes, not board ports' in lab,
         'multi-series legend must distinguish colors and synthetic lanes')
    want('L08 missing 0.37–0.45 s and break near 0.75 s' in lab,
         '16-lane test artifacts must be explicitly labelled')
    samples = read(BASE + 'src/OcsFFT.App/Views/ChartLabSamples.cs')
    want('for (int i = 48; i <= 56; i++) y[i] = double.NaN;' in samples and 'breaks[96] = true;' in samples,
         '16-lane fixture must retain its separate NaN gap and seam')
    want('dense.Click += delegate { LoadDense(); };' in lab and 'ChartLabSamples.DenseAnalogWithArtifacts()' in lab
         and '_chart.SetDenseAnalog(record, -1.3, 1.3);' in lab, 'bounded dense test fixture must be reachable')
    want('not a waveform or measurement' in lab and 'conservative gap mask (may hide samples)' in lab
         and 'DETAIL: adjacent original samples joined and clipped, not a measurement' in lab,
         'dense range and detail semantics must be explicitly labelled')
    want('y[20000] = 1.2; y[42000] = -1.15;' in samples
         and 'for (int i = 29491; i <= 32112; i++) y[i] = double.NaN;' in samples
         and 'breaks[49152] = true;' in samples, 'dense fixture must retain explicit synthetic peak, gap and seam')
    dense = read(BASE + 'src/OcsFFT.Charting.Native/NativeDenseAnalog.cs')
    want('public const int MaxSamples = 262144;' in dense and 'x.Clone()' in dense and 'y.Clone()' in dense
         and 'breakBefore.Clone()' in dense, 'dense snapshot must be bounded and copied')
    envelope = read(BASE + 'src/OcsFFT.Charting.Native/NativeDenseProjection.cs')
    want('public const int MaxBins = 2048;' in envelope and 'public const int MaxDetailSamples = 2048;' in envelope
         and 'record.BreakBefore(i) || !NativeTrace.IsFinite(record.YAt(i - 1))' in envelope
         and 'HasRange = !gap && count > 0;' in envelope and 'gapDiff[start]++;' in envelope,
         'dense display must bound bins and conservatively suppress gap buckets')
    want('NativeProjection.Build(trace, view)' in envelope and 'return new NativeDenseView(envelope, null, candidate);' in envelope,
         'dense detail must use adjacent samples and safe fallback')
    document = read(BASE + 'src/OcsFFT.Charting.Native/NativeChartDocument.cs')
    want('public const int MaxAnalogSeries = 4;' in document and 'public const int MaxDigitalLanes = 16;' in document
         and 'var copy = (NativeChartSeries[])series.Clone();' in document,
         'document must keep explicit series bounds and copied input')
    projection = read(BASE + 'src/OcsFFT.Charting.Native/NativeDocumentProjection.cs')
    want('if ((visibleMask & (1 << i)) == 0) continue;' in projection
         and 'layers.Add(new NativeProjectedSeries(i, segments));' in projection,
         'separate, masked projections must retain series identity')
    want('"ENF Chart Lab — Experimental · " + BuildInfo.Id' in lab, 'lab title must show current build identity')
    gesture = read(BASE + 'src/OcsFFT.Charting.Native/NativeGestureMath.cs')
    want('NativeNavigation.TryPanX(' in gesture and 'NativeNavigation.TryZoomX(' in gesture,
         'one-axis navigation must be shared by two-axis gestures')
    surface = read(BASE + 'src/OcsFFT.Charting.Native/NativeChartSurface.cs')
    want('StartGesture(e, false);' in surface and 'StartGesture(e, true);' in surface
         and '-dx / 240.0' in surface and 'dy / 240.0' in surface
         and 'double shiftX = -dx / _pressPlot.Width' in surface
         and 'double shiftY = dy / _pressPlot.Height' in surface,
         'two-axis left pan and anchored right drag zoom must be wired')
    want(all(x in lab for x in ['_timeCursors.Click += delegate { _chart.ToggleTimeCursors(); };',
         '_valueCursors.Click += delegate { _chart.ToggleValueCursors(); };',
         '_edgeSnap.Click += delegate { _chart.ToggleEdgeSnap(); };',
         'Cursor positions only (not signal measurements): ']),
         'cursor controls and position-only warning must remain explicit')
    edges = read(BASE + 'src/OcsFFT.Charting.Native/NativeDigitalEdges.cs')
    want('trace.BreakBefore(i) || !NativeTrace.IsFinite(a) || !NativeTrace.IsFinite(b)' in edges
         and 'distance <= best && (!found || distance < best)' in edges,
         'edge snap must require real adjacent samples and honor distance')
    want('NativeLaneWindow' in surface and '_pressLanes.TryZoom' in surface
         and '_pressLanes.TryPan' in surface and 'bool hasLanes = HasLaneWindow;' in surface
         and 'private bool IsDigital { get { return _document != null && _document.Layout == NativeChartLayout.DigitalLanes; } }' in surface
         and 'bool digital = IsDigital;' in surface and 'digital ? 1.0 : factorY' in surface
         and 'digital ? 0.0 : shiftY' in surface,
         'digital row window must be separate from lane levels')
    times = read(BASE + 'src/OcsFFT.Charting.Native/NativeTimeTicks.cs')
    want(all(x in times for x in ['unit = "s"; scale = 1.0;', 'unit = "ms"; scale = 1e-3;',
         'unit = "µs"; scale = 1e-6;', 'unit = "ns"; scale = 1e-9;', 'parsed <= previous',
         'Math.Abs(parsed * scale - value) > step * 0.01', 'ticks.LabelAt(i) + " s"']),
         'time ticks must use span units, retain precision and fall back to seconds')
    points = read(BASE + 'src/OcsFFT.Charting.Native/NativePoints.cs')
    want('NativeTraceMode.Analog' in points and '!NativeTrace.IsFinite(y)' in points
         and 'after - first > NativeDenseView.MaxDetailSamples' in points
         and 'SampleIndex = i' in points, 'point geometry must use bounded actual finite analog samples')
    annotations = read(BASE + 'src/OcsFFT.Charting.Native/NativeAnnotations.cs')
    want('public const int MaxAnnotations = 32;' in annotations and 'var copy = (NativeAnnotation[])items.Clone();' in annotations
         and 'Math.Max(view.XMin, annotation.Start)' in annotations
         and 'Math.Min(view.XMax, annotation.End)' in annotations,
         'annotations must be bounded, copied and clipped')
    want('private bool _valueAxisRight = true;' in surface and 'Math.Min(120.0, _axisGutterExtra + steps * 10.0)' in surface
         and 'DrawTimeLabels(dc, TimeTicksFor(_view)' in surface and 'DrawYLabels(dc, YTicksFor(_view)' in surface
         and 'NativeSamplePoint[][] BuildPointLayers(' in surface and 'NativePointProjection.BuildDense(' in surface,
         'display axes and actual-point modes must be wired')
    want('DrawAnnotationRegions(dc, plot);' in surface and 'DrawAnnotationLines(dc, plot, lanes);' in surface
         and surface.index('DrawAnnotationRegions(dc, plot);') < surface.index('DrawDenseGaps(dc, plot, _denseGeometry.BucketSummary);')
         and 'for (int lane = 0; lane < 4; lane++)' in surface and 'crowded labels may be omitted' in lab,
         'annotation overlays must retain dense gap visibility and disclose crowded labels')
    want(all(x in lab for x in ['_axisSide.Click += delegate { _chart.ToggleValueAxisSide(); };',
         '_analogMode.Click += delegate { _chart.CycleAnalogRenderMode(); };',
         '_palette.Click += delegate { _chart.CyclePalette(); };', '_grid.Click += delegate { _chart.ToggleGrid(); };',
         '_border.Click += delegate { _chart.ToggleBorder(); };', '_annotations.Click += delegate { ToggleTestAnnotations(); };',
         'a palette alone does not provide persistence', 'not signal events or measurements']),
         'display controls and phosphor/annotation limitations must remain explicit')
    xy = read(BASE + 'src/OcsFFT.Charting.Native/NativeXy.cs')
    want('public const int MaxSamples = 8192;' in xy and '_x = (double[])x.Clone(); _y = (double[])y.Clone();' in xy
         and 'trace.BreakBefore(i) || !trace.HasPair(i - 1)' in xy and 'NativeProjection.AddClipped(' in xy,
         'XY pairs must be bounded, copied and projected in order without bridging gaps')
    want('xy.Click += delegate { LoadXy(); };' in lab and 'X and Y are arbitrary units' in lab
         and 'not a measurement' in lab and 'if (IsXy) DrawXyLabels(dc, XyTicksFor(_view), plot, dpi);' in surface
         and '|| IsXy || PlotRect().IsEmpty' in surface and '_annotations.IsEnabled = !_chart.IsXy;' in lab,
         'XY UI must use arbitrary-unit axes, disable time-specific controls and preserve provenance')
    want('NativeXyHitTest.TryNearest(_xyGeometry' in surface and '&& !_dragging && _activeCursor == CursorTarget.None' in surface
         and '_selectedXyIndex = -1; // selections never cross snapshots' in surface
         and 'original synthetic pair, not a measurement' in lab and 'double distance = dx * dx + dy * dy;' in xy,
         'XY selection must use nearby original visible pairs and never survive a snapshot')
    want('public const int Columns = 48;' in xy and 'public const int Rows = 32;' in xy
         and 'for (int i = 0; i < geometry.PointCount; i++)' in xy and 'int count = ++counts[row * Columns + column];' in xy
         and '_xyView.Click += delegate { _chart.ToggleXyDensity(); };' in lab
         and 'relative to the maximum cell count. Not a measurement.' in lab
         and 'NativeXyDensity density = _xyDensityEnabled ? NativeXyDensity.Build(latest) : null;' in surface,
         'XY density must count bounded actual visible pairs, update with the view and disclose its relative scale')
    want('public const int MaxFrames = 5;' in xy and '_frames = (NativeXyTrace[])frames.Clone();' in xy
         and 'NativeXyFrameGeometry next = NativeXyFrameGeometry.Build(frames, fit);' in surface
         and '_xy = frames.FrameAt(frames.Count - 1)' in surface and 'XyTrailVisible' in surface
         and 'xyTrailTest.Click += delegate { LoadXyTrail(); };' in lab and '_xyTrail.Click += delegate { _chart.ToggleXyTrail(); };' in lab
         and 'not timed decay or a hardware stream' in lab and 'Only the latest frame is counted' in lab,
         'XY trail must remain bounded, copied, synthetic and latest-frame-only for selection and density')
    want('public const double MinimumPlotSize = 8.0;' in xy
         and 'Math.Min(width / view.XSpan, height / view.YSpan)' in xy
         and 'Rect available = PlotRectBase(view, document);' in surface
         and 'if (!IsXy || !_xyEqualScale || available.IsEmpty) return available;' in surface
         and 'if (!NativeXyAspect.TryFit(view, available.Width, available.Height, out layout)) return Rect.Empty;' in surface
         and 'return new Rect(available.Left + layout.Left, available.Top + layout.Top, layout.Width, layout.Height);' in surface
         and '_xyEqualScale = false;' in surface
         and '_xyScale.Click += delegate { _chart.ToggleXyEqualScale(); };' in lab
         and 'this is not calibration' in lab and 'plot too small: enlarge or turn equal scale OFF' in lab,
         'XY equal scale must use a centered bounded plot, preserve Y–T and disclose calibration limits')
    want('NativeDenseView.Build(record, fit, DenseBinsFor(fit, _timeValueAxisTitle));' in surface
         and 'if (_cachedYGutterDpi == dpi && _cachedYGutterTitle == title) return _cachedYGutter;' in surface
         and 'Rect plot = PlotRectBase(view, null, axisTitle);' in surface,
         'dense time-domain planning must use the incoming axis title and title-aware gutter')
    persistence = read(BASE + 'src/OcsFFT.Charting.Native/NativePersistence.cs')
    want('public const int MaxFrames = 16;' in persistence and 'time < _frames[Count - 1].Time' in persistence
         and 'Array.Copy(_frames, evict ? 1 : 0' in persistence and 'trace.Mode != NativeTraceMode.Analog' in persistence,
         'persistence history must be bounded, ordered and analog-only')
    want('public const int Columns = 64;' in persistence and 'public const int Rows = 48;' in persistence and 'trace.BreakBefore(i)' in persistence
         and 'NativeTrace.IsFinite(trace.YAt(i - 1))' in persistence and 'if (gaps[col]) { masked++; continue; }' in persistence
         and 'Math.Exp(-Math.Log(2.0) * (now - frame.Time) / halfLife)' in persistence,
         'persistence must use absolute timed weights and conservative gaps')
    want('persistenceTest.Click += delegate { LoadPersistence(); };' in lab and 'may hide valid samples' in lab
         and 'not a measurement' in lab and 'NativePersistenceMap.Build(_persistence, view, _persistenceTime, _persistenceHalfLife)' in surface
         and 'if (_persistenceMap != null) DrawPersistence(dc, plot, _persistenceMap);' in surface,
         'persistence lab display must reproject retained synthetic snapshots and disclose masking')
    want('Stopwatch.StartNew()' in lab and 'new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }' in lab
         and '_persistenceTimer.Tick += OnPersistenceTick;' in lab and '_persistenceTimer.Tick -= OnPersistenceTick;' in lab
         and 'Closed += delegate { StopPersistence();' in lab and 'if (!_chart.IsPersistence && _persistenceHistory != null) StopPersistence();' in lab,
         'synthetic playback must use monotonic host time and stop on switch/close')
    want('now >= previous && now <= NativeTrace.CoordinateLimit' in lab and 'if (!_persistenceTimer.IsEnabled || _persistenceHistory == null || !_chart.IsPersistence)' in lab
         and '_chart.UpdatePersistence(next, now, _persistenceHalfLife);' in lab and 'if (now < _persistenceTime) throw' in surface
         and 'not acquisition; not a measurement' in lab,
         'playback must reject reversed/stale updates and disclose host-only time')
    want('_persistenceRun.Click += delegate { TogglePersistenceInput(); };' in lab
         and '_persistenceDecay.Click += delegate { CyclePersistenceDecay(); };' in lab
         and '_persistenceClear.Click += delegate { ClearPersistence(); };' in lab
         and '_persistenceControls.Visibility = activePersistence ? Visibility.Visible : Visibility.Collapsed;' in lab
         and 'HOLD stops new synthetic sweeps but host-time decay continues.' in lab
         and 'NO FADE is still limited to 16 sweeps.' in lab,
         'persistence controls must separate held input from time decay and disclose the history cap')
    want('public static bool TryCell(double xFraction, double yFraction' in persistence
         and '!DistinctEdges(view.XMin, view.XSpan, Columns)' in persistence
         and '!DistinctEdges(view.YMin, view.YSpan, Rows)' in persistence
         and 'gap = _persistenceMap.GapAt(column);' in surface and 'if (!gap) weight = _persistenceMap.WeightAt(column, row);' in surface
         and 'else if (selectPersistence) SelectPersistenceCell(pos);' in surface and 'DrawSelectedPersistenceCell(dc, plot);' in surface
         and 'MASKED GAP (weight unknown)' in lab and 'approximate display bin, not a measurement' in lab,
         'persistence inspection must preserve masked uncertainty, precision and navigation')
    want('NativeTrace latest = _history.FrameAt(_history.Count - 1).Trace;' in persistence
         and 'NativePointProjection.Build(latest, _view)' in persistence
         and 'if (_gaps[Bin(point.X, Columns)]) { masked++; continue; }' in persistence
         and '_persistenceOverlay.Click += delegate { _chart.TogglePersistenceOverlay(); };' in lab
         and 'DrawPersistenceLatestPoints(dc, plot, _persistenceOverlay);' in surface
         and 'DrawPersistenceGapBands(dc, plot, _persistenceMap);' in surface
         and surface.index('DrawPersistenceLatestPoints(dc, plot, _persistenceOverlay);') < surface.index('DrawPersistenceGapBands(dc, plot, _persistenceMap);')
         and 'they do not fade and masked columns stay hidden' in lab,
         'latest persistence points must use the latest retained sweep and preserve gap bands')
    protocol_guides = read(BASE + 'src/OcsFFT.Charting.Native/NativeProtocolGuides.cs')
    want('public NativeProtocolHit HitBit(' in protocol_guides
         and 'if (!Covered(trace, time, time, true)) return NativeProtocolHit.None;' in protocol_guides
         and 'if (index >= 0) { index = -1; return NativeProtocolHit.Ambiguous; }' in protocol_guides
         and 'time < item.Start || time >= item.End' in protocol_guides,
         'bit inspection must reject gaps, overlaps and inferred boundaries')
    want('else if (selectProtocolBit) SelectProtocolBit(pos);' in surface
         and '(_protocolDetails & NativeProtocolDetails.Bits) == 0 || (!_protocolBitGrid && !_protocolBitBadges)' in surface
         and 'supplied metadata only, not acquisition or measurement' in lab,
         'bit inspection must follow visible protocol filters and disclose provenance')
    want('if (known[i] && copy[i].Shape == NativeProtocolShape.Bit) bits.Add(i);' in protocol_guides
         and 'public int KnownBitCount(int sourceMask, int laneMask)' in protocol_guides
         and 'public bool TryBitView(int index, NativeViewport current' in protocol_guides
         and '|| _items[index].Shape != NativeProtocolShape.Bit) return false;' in protocol_guides
         and '_bitFirst.Click += delegate { _chart.FocusProtocolBit(0); };' in lab
         and '_bitPrev.Click += delegate { _chart.FocusProtocolBit(-1); };' in lab
         and '_bitNext.Click += delegate { _chart.FocusProtocolBit(1); };' in lab
         and 'Jumps can cross gaps and do not prove continuity.' in lab,
         'bit navigation must use explicit known spans, filters and disclose discontinuities')
    want('public static NativeHeatmap CalculatedStftHopFixture(bool includeGap, int hop)' in analysis
         and 'if (hop != 16 && hop != 32 && hop != 64)' in analysis
         and 'WindowKind.Hann, StftSize, hop));' in analysis
         and 'heatHop16Gap.Click += delegate { loadHop(16, true); };' in lab
         and 'heatHop64Gap.Click += delegate { loadHop(64, true); };' in lab
         and 'last 32 input samples are outside complete frames' in lab,
         'STFT overlap presets must use their exact hop, preserve gaps and disclose the unused tail')
    want('public NativeProtocolHit HitFrame(int lane, int sourceMask, double hitTime' in protocol_guides
         and 'if (!Covered(signal, hitTime, hitTime, true)) return NativeProtocolHit.None;' in protocol_guides
         and 'candidate.Lane != lane || candidate.Shape != NativeProtocolShape.Frame || !_known[i]' in protocol_guides
         and 'hitTime < candidate.Start || hitTime >= candidate.End' in protocol_guides
         and 'if (_protocolFrameInspect) { SelectProtocolFrame(pos); return; }' in surface
         and '_frameInspect.Click += delegate { _chart.ToggleProtocolFrameInspect(); };' in lab,
         'frame inspection must use supplied known half-open spans and preserve click modes')
    want('public struct NativeProtocolFrameProjection' in protocol_guides
         and 'HasStartBoundary = frame.Start >= view.XMin, HasEndBoundary = frame.End <= view.XMax' in protocol_guides
         and 'NativeProtocolFrameProjection.TryCreate(frame, _view, out p)' in surface
         and 'if (p.HasStartBoundary) dc.DrawLine(ProtocolFrameFocusPen' in surface
         and 'if (p.HasEndBoundary) dc.DrawLine(ProtocolFrameFocusPen' in surface
         and '_frameHighlight.Click += delegate { _chart.ToggleProtocolFrameHighlight(); };' in lab,
         'frame focus accent must retain supplied boundaries and disclose viewport clipping')
    want('public static class NativeProtocolMarkerProjection' in protocol_guides
         and 'marker.Start < view.XMin || marker.Start > view.XMax' in protocol_guides
         and 'NativeProtocolGuide marker = ProtocolMarkerFocus; double fraction;' in surface
         and 'NativeProtocolMarkerProjection.TryCreate(marker, _view, out fraction)' in surface
         and 'if (lanes) DrawSelectedProtocolMarker(dc, plot);' in surface
         and '_markerHighlight.Click += delegate { _chart.ToggleProtocolMarkerHighlight(); };' in lab,
         'selected marker accent must use only visible supplied known marker time')
    want('if (known[i] && copy[i].Shape == NativeProtocolShape.Frame) frames.Add(i);' in protocol_guides
         and 'public bool TryFrameView(int index, NativeViewport current' in protocol_guides
         and 'first > frame.Start || last < frame.End' in protocol_guides
         and '_protocolGuides.TryFrameIndex(_protocolMask, lanes, target, out index)' in surface
         and '_frameFirst.Click += delegate { _chart.FocusProtocolFrame(0); };' in lab
         and '_frameNext.Click += delegate { _chart.FocusProtocolFrame(1); };' in lab
         and 'group unspecified' in lab and 'supplied only, not measurement' in lab,
         'frame navigation must use supplied known spans and preserve group provenance')
    want('public bool TryBitFit(int index, NativeViewport current' in protocol_guides
         and 'leftEdge > bit.Start || rightEdge < bit.End' in protocol_guides
         and 'if (ProtocolBitFocus == null) return false;' in surface
         and '_protocolGuides.TryBitFit(_protocolBitGuideIndex, _view, out view)' in surface
         and '_bitFit.Click += delegate { _chart.FitProtocolBit(); };' in lab
         and '_bitFit.IsEnabled = _chart.ProtocolBitFocus != null;' in lab,
         'bit fit must preserve explicit known endpoints, visible focus and Y')
    want('public struct NativeProtocolBitProjection' in protocol_guides
         and 'HasStartBoundary = bit.Start >= view.XMin, HasEndBoundary = bit.End <= view.XMax' in protocol_guides
         and 'if (p.HasStartBoundary) dc.DrawLine(ProtocolBitFocusPen' in surface
         and 'if (p.HasEndBoundary) dc.DrawLine(ProtocolBitFocusPen' in surface
         and 'if (lanes) DrawSelectedProtocolBit(dc, plot);' in surface
         and '_bitHighlight.Click += delegate { _chart.ToggleProtocolBitHighlight(); };' in lab
         and 'outside X view or too narrow to project' in lab,
         'selected bit highlight must distinguish true endpoints from clipping')
    want('if (!NativeTrace.IsFinite(beta) || beta < 0.0 || beta > 30.0)' in analysis
         and 'var settings = new WindowParams { KaiserBeta = beta };' in analysis
         and 'WindowKind.Kaiser, 1, settings, InterpolationMethod.None, true, false, false' in analysis
         and 'if (!TryHeatLevel(kaiserBeta.Text, out beta) || beta < 0.0 || beta > 30.0)' in lab
         and 'LoadKaiserSpectrum(beta);' in lab and 'previous view unchanged' in lab
         and 'Kaiser β=' in lab and 'symmetric N−1' in lab,
         'synthetic Kaiser FFT must honor the finite beta, product analyzer and source label')
    editor = read(BASE + 'src/OcsFFT.Charting.Native/NativeEditor.cs')
    want('editorTest.Click += delegate { LoadEditor(); };' in lab and 'ChartLabSamples.EditorTable()' in lab
         and 'Synthetic table only; not acquisition or measurement.' in lab
         and 'for (int i = 114; i <= 124; i++) y[i] = double.NaN;' in samples and 'breaks[188] = true;' in samples,
         'editor must use an explicitly synthetic fixture with an actual gap and seam')
    want('public const double MinValue = -1.0;' in editor and 'public const double MaxValue = 1.0;' in editor
         and '!NativeTrace.IsFinite(_trace.YAt(i)) || (i > first && _trace.BreakBefore(i))' in editor
         and 'else if (selectEditor) SelectEditorSample(pos);' in surface
         and '_editorDraw.Click += delegate { _chart.ToggleEditorDraw(); };' in lab,
         'editor selection and opt-in pencil must respect the normalized table, gaps and seams')
    want('public const int MaxUndoSteps = 16;' in editor and 'CheckCompatibilityAndChanges(Current.Trace, next.Trace)' in editor
         and '_baseline = initial; _states = new[] { initial }; _position = 0;' in editor
         and '_editorUndo.Click += delegate { _chart.UndoEditor(); };' in lab
         and '_editorRedo.Click += delegate { _chart.RedoEditor(); };' in lab,
         'editor history must preserve a separate baseline and bounded undo/redo')
    want('return (Inverted ? -Scale : Scale) * raw + Offset;' in editor
         and 'if (shown < Math.Min(a, b) || shown > Math.Max(a, b)) return false;' in editor
         and 'double value = (shown - Offset) / (Inverted ? -Scale : Scale);' in editor
         and '_editorTransform.TryToStored(y, out value)' in surface
         and 'shown = ±scale × stored + offset' in lab,
         'editor transform must be display-only with a bounded inverse pencil')
    want('CountBaselineChanges(baseline.Trace, states[position].Trace)' in editor
         and 'BitConverter.DoubleToInt64Bits(baseline.YAt(i)) != BitConverter.DoubleToInt64Bits(current.YAt(i))' in editor
         and '_editorBaseline.Click += delegate { _chart.ToggleEditorBaseline(); };' in lab
         and 'committed raw bits; draft excluded' in lab
         and 'transform.DisplayTrace(_editorHistory.Baseline)' in surface
         and 'if (_editorBaselineGeometry != null) DrawEditorBaseline(dc, plot);' in surface,
         'editor baseline must compare committed raw samples and reproject the original reference')
    for name in ['NativeTrace.cs', 'NativeViewport.cs', 'NativeGestureMath.cs', 'NativeDigitalEdges.cs', 'NativeProjection.cs', 'NativeChartDocument.cs',
                 'NativeDocumentProjection.cs', 'NativeChartSurface.cs', 'NativeDenseAnalog.cs',
                 'NativeDenseProjection.cs', 'NativeAxisTicks.cs', 'NativeTimeTicks.cs', 'NativePoints.cs', 'NativeAnnotations.cs', 'NativeXy.cs', 'NativePersistence.cs', 'NativeEditor.cs',
                 'NativeFrequencyTicks.cs', 'NativeSpectrumBars.cs', 'NativeHeatmap.cs', 'NativeHeatmapSurface.cs',
                 'NativeMesh3D.cs', 'NativeMeshSurface.cs', 'NativeFilterResponse.cs', 'NativeRobotModel.cs', 'NativeRobotSurface.cs', 'NativeProtocolGuides.cs', 'NativeHeatmapSliceSurface.cs']:
        path = BASE + 'src/OcsFFT.Charting.Native/' + name
        check_source_bom(path)
        code = read(path)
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
