#!/usr/bin/env python3
"""Compile actual chart handoff methods with lightweight state stubs, not WPF."""
import argparse
import json
import pathlib
import subprocess

ROOT = pathlib.Path(__file__).resolve().parents[2]

def method(text, signature):
    start = text.index(signature)
    opening = text.index('{', start)
    depth = 0
    for i in range(opening, len(text)):
        if text[i] == '{': depth += 1
        elif text[i] == '}':
            depth -= 1
            if depth == 0: return text[start:i + 1]
    raise ValueError('unclosed method: ' + signature)

def main():
    parser = argparse.ArgumentParser()
    for name in ('dotnet', 'csc', 'runtime-dir', 'core', 'out'):
        parser.add_argument('--' + name, required=True)
    a = parser.parse_args()
    out = pathlib.Path(a.out).resolve(); out.mkdir(parents=True, exist_ok=True)
    runtime = pathlib.Path(a.runtime_dir).resolve()
    chart = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Controls/NativeScopeChart.cs').read_text(encoding='utf-8-sig')
    methods = '\n'.join(method(chart, s) for s in ('public bool TryGetDirectPlanarPass(', 'public bool TryApplyDirectPlanarFrame('))
    draw = method(chart, 'private void DrawEnvelopeLine(')
    legacy = method(chart, 'public void RenderStreamWindow(')
    def chart_guards(draw_text, legacy_text):
        return ('if (!lr.BucketDirectPlanar && !cacheMatchesView' in draw_text
                and '_renderLines[line].BucketDirectPlanar = false;' in legacy_text)
    if not chart_guards(draw, legacy):
        raise ValueError('direct/mirror fallback guard is missing')
    if chart_guards(draw.replace('!lr.BucketDirectPlanar && ', '', 1), legacy):
        raise ValueError('direct-frame fallback mutation survived')
    if chart_guards(draw, legacy.replace('_renderLines[line].BucketDirectPlanar = false;', '', 1)):
        raise ValueError('legacy reset mutation survived')
    fixture = (ROOT / 'tools/PlanarDirectChartProbe/Program.cs').read_text()
    src = out / 'chart_harness.cs'; src.write_text(fixture.replace('// INSERT_PRODUCTION_METHODS', methods))
    scope = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
    rolling = method(scope, 'private void RenderRollingLiveView(')
    start = method(scope, 'private bool TryBuildSources(')
    def wiring_guard(rolling_text, start_text):
        return ("OCSFFT_PLANAR_DIRECT" in start_text
                and start_text.index('var directBuilder =') < start_text.index('board.Start(packedRawRequested)')
                and 'bool planarDrawn = TryRenderDirectPlanarWindow(spanWidth);' in rolling_text
                and 'if (!planarDrawn)' in rolling_text
                and 'ScopeChart.RenderStreamWindow(ch, spanWidth,' in rolling_text
                and '|| directNeedsRefresh' in rolling_text
                and '!directNeedsRefresh && ChartSinkSlow' in rolling_text
                and 'ScopeChart.EndStreamRenderPass()' in rolling_text)
    if not wiring_guard(rolling, start): raise ValueError('direct chart lifecycle/fallback wiring missing')
    if wiring_guard(rolling.replace('if (!planarDrawn)', 'if (planarDrawn)', 1), start):
        raise ValueError('fallback wiring mutation survived')
    if wiring_guard(rolling.replace('!directNeedsRefresh && ChartSinkSlow', 'ChartSinkSlow', 1), start):
        raise ValueError('forced safety refresh mutation survived')
    def vertical_guards(text):
        return ("_vdiv[captured].ValueChanged += delegate\n                {\n" in text
                and "_position[captured].ValueChanged += delegate\n                {\n                    if (_running) _planarDirectSettings = null;" in text
                and text.count("if (_running) _planarDirectSettings = null;") >= 2)
    if not vertical_guards(scope): raise ValueError('vertical edits must retire the frozen direct settings')
    if vertical_guards(scope.replace('if (_running) _planarDirectSettings = null;', '', 2)):
        raise ValueError('vertical-retirement mutation survived')
    print('PASS: opt-in wiring and fallback static guards, with negative controls (not WPF)', flush=True)
    gate_methods = '\n'.join(method(scope, s) for s in ('private bool TryRenderDirectPlanarWindow(', 'private void SetPlanarDirectDisplayState(', 'private bool DirectPlanarStateNeedsRefresh(', 'private bool TrySnapshotDirectPlanarXy(', 'private bool HasDeviceIndexIntegrityAnomaly(', 'private bool TryGetDirectPlanarCursorValue(', 'private bool TryGetLiveCursorValue('))
    gate_source = out / 'scope_gate_harness.cs'
    gate_source.write_text((ROOT / 'tools/PlanarDirectChartProbe/GateTests.cs').read_text().replace('// INSERT_GATE_METHODS', gate_methods))
    xy_source = out / 'xy_harness.cs'
    xy_source.write_text((ROOT / 'tools/PlanarDirectChartProbe/XyTests.cs').read_text().replace(
        '// INSERT_XY_CHART_METHOD', method(chart, 'public bool TryGetDirectPlanarXyWindow(') + '\n' + method(chart, 'public bool TryGetDirectPlanarCursorEndpoints(')))
    cursor_readout = method(scope, 'private void UpdateCursorReadout(')
    if 'TryGetLiveCursorValue(ch, _cursorTimeA' not in cursor_readout or 'TryGetLiveCursorValue(ch, _cursorTimeB' not in cursor_readout:
        raise ValueError('direct cursor readout wiring missing')
    xy_render = method(scope, 'private void RenderXy(')
    def xy_wiring(text):
        return ('bool directXy = TrySnapshotDirectPlanarXy(' in text
                and 'directXy || ScopeChart.TrySnapshotXyPair(' in text
                and text.index('HasDeviceIndexIntegrityAnomaly()') < text.index('TrySnapshotDirectPlanarXy(')
                and 'if (!drew)' in text and 'ScopeChart.ClearLiveXyData(0)' in text)
    if not xy_wiring(xy_render): raise ValueError('direct XY integrity/fallback wiring missing')
    if xy_wiring(xy_render.replace('directXy || ScopeChart.TrySnapshotXyPair(', 'ScopeChart.TrySnapshotXyPair(', 1)):
        raise ValueError('direct XY fallback mutation survived')
    dll = out / 'PlanarDirectChartProbe.dll'
    refs = ['-r:' + str(x) for x in sorted(runtime.glob('*.dll'))] + ['-r:' + str(pathlib.Path(a.core).resolve())]
    subprocess.run([a.dotnet, a.csc, '-nologo', '-langversion:7.3', '-target:exe', '-out:' + str(dll)] + refs + [str(src), str(gate_source), str(xy_source)], check=True)
    (out / 'PlanarDirectChartProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': runtime.name}}}))
    core = pathlib.Path(a.core).resolve()
    if core.parent != out:
        import shutil
        shutil.copy2(core, out / core.name)
    subprocess.run([a.dotnet, str(dll)], check=True)

if __name__ == '__main__': main()
