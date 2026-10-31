#!/usr/bin/env python3
"""Keep R282w's external chart-test exceptions narrow and evidence-based.

Fixtures live outside the checkout; this does not compile or run real WPF.
"""
import importlib.util
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MIRROR = ROOT / 'tools/mirrors/mirror_r282w.py'
spec = importlib.util.spec_from_file_location('r282w_census', MIRROR)
mirror = importlib.util.module_from_spec(spec)
spec.loader.exec_module(mirror)

SURFACE = 'OcsFFT_Solution/src/OcsFFT.Charting.Native/NativeChartSurface.cs'
TEST = 'tools/NativeChartWpfStubProbe/EditorDrawUiTests.cs'
RUNNER = 'tools/NativeChartProbe/run_linux.py'
PROGRAM = 'tools/NativeChartWpfStubProbe/Program.cs'
PASS = 0


def expect(label, result):
    global PASS
    if not result:
        raise AssertionError(label)
    PASS += 1


def main():
    with tempfile.TemporaryDirectory(prefix='r282w-chart-witness-') as temp:
        root = Path(temp)

        def put(path, text):
            dest = root / path
            dest.parent.mkdir(parents=True, exist_ok=True)
            dest.write_text(text, encoding='utf-8')

        def has(name, path=SURFACE):
            return mirror.has_chart_test_witness(path, name, root=str(root))

        good_runner = 'src = []\nsrc += [' + repr(TEST) + ']\n'
        good_main = 'class P { public static int Main() { EditorDrawUiTests(); return 0; } }'
        good_test = ('class P { private static void EditorDrawUiTests() '
                     '{ var x = surface.EditorSnapshot; bool y = surface.EditorPreviewVisible; } }')
        expect('missing witnesses fail closed', not has('EditorSnapshot'))
        put(RUNNER, good_runner); put(PROGRAM, good_main); put(TEST, good_test)
        expect('linked and invoked snapshot read', has('EditorSnapshot'))
        expect('linked and invoked preview read', has('EditorPreviewVisible'))
        expect('different production path is not excepted', not has('EditorSnapshot', 'other/Surface.cs'))
        expect('unlisted property is not excepted', not has('DifferentProperty'))
        put(RUNNER, '# src += [' + repr(TEST) + ']\nsrc = []\n')
        expect('runner comments do not count', not has('EditorSnapshot'))
        put(RUNNER, 'src = []\nprint(' + repr(TEST) + ')\n')
        expect('unrelated runner strings do not count', not has('EditorSnapshot'))
        put(RUNNER, good_runner)
        put(PROGRAM, 'class P { public static int Main() { // EditorDrawUiTests();\n return 0; } }')
        expect('commented invocation does not count', not has('EditorSnapshot'))
        put(PROGRAM, 'class P { public static int Main() { return 0; } '
                     'private static void Other() { EditorDrawUiTests(); } }')
        expect('invocation outside Main does not count', not has('EditorSnapshot'))
        put(PROGRAM, good_main)
        put(TEST, 'class P { private static void EditorDrawUiTests() { // surface.EditorSnapshot\n } }')
        expect('commented property access does not count', not has('EditorSnapshot'))
        put(TEST, 'class P { private static void EditorDrawUiTests() '
                  '{ var s = "surface.EditorSnapshot"; } }')
        expect('string literal does not count', not has('EditorSnapshot'))
        put(TEST, 'class P { private static void EditorDrawUiTests() { } '
                  'private static void Other() { var x = surface.EditorSnapshot; } }')
        expect('read outside invoked test does not count', not has('EditorSnapshot'))
    print('R282W CHART TEST WITNESS: {}/12'.format(PASS))


if __name__ == '__main__':
    main()
