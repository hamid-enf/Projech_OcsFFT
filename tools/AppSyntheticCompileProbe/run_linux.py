#!/usr/bin/env python3
"""Type-check app, native chart and SciChart wrapper with synthetic XAML fields.

This is NOT a Windows build, real XAML code-generation, separate project
assembly/link, WPF execution or a hardware test. It type-checks C# against the
provided metadata, whose authenticity must be assessed separately. The fake
InitializeComponent methods do nothing. Any duplicate x:Name in nested XAML
name scopes is collapsed to the first; this does not validate XAML name scopes.
All generated sources and assemblies stay in the required scratch directory.
"""
import argparse
import subprocess
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SOURCES = ROOT / 'OcsFFT_Solution/src'
X = '{http://schemas.microsoft.com/winfx/2006/xaml}'
PRESENTATION = 'http://schemas.microsoft.com/winfx/2006/xaml/presentation'
SCICHART = 'http://schemas.abtsoftware.co.uk/scichart'
WPF_SPECIAL = {'UniformGrid': 'System.Windows.Controls.Primitives.UniformGrid',
               'Ellipse': 'System.Windows.Shapes.Ellipse'}
SCI_TYPES = {
    'FastLineRenderableSeries': 'SciChart.Charting.Visuals.RenderableSeries.FastLineRenderableSeries',
    'FastUniformHeatmapRenderableSeries': 'SciChart.Charting.Visuals.RenderableSeries.FastUniformHeatmapRenderableSeries',
    'SciChartSurface': 'SciChart.Charting.Visuals.SciChartSurface',
    'HeatmapColorMap': 'SciChart.Charting.Visuals.HeatmapColorMap',
    'RubberBandXyZoomModifier': 'SciChart.Charting.ChartModifiers.RubberBandXyZoomModifier',
}
PROJECTS = ('OcsFFT.App', 'OcsFFT.Charting', 'OcsFFT.Charting.Native')

def paths(project, extension):
    return sorted(x for x in (SOURCES / project).rglob('*' + extension)
                  if not any(part in ('bin', 'obj', 'build') for part in x.relative_to(SOURCES / project).parts))

def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'refs', 'core-dir', 'out'): p.add_argument('--' + flag, type=Path, required=True)
    a = p.parse_args(); out = a.out.resolve(); refs = a.refs.resolve(); core = a.core_dir.resolve()
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be a new directory outside checkout')
    for n in ('mscorlib', 'System', 'System.Core', 'System.Xaml', 'WindowsBase', 'PresentationCore', 'PresentationFramework'):
        if not (refs / (n + '.dll')).is_file(): p.error('missing .NET 4.7.2 / WPF metadata ' + n)
    products = [core / ('Enf.OcsFFT.' + n + '.dll') for n in ('Core', 'Transport', 'Licensing')]
    if not all(x.is_file() for x in products): p.error('build current Core, Transport and Licensing first')
    lib = ROOT / 'libs/SciChart/SciChart SDK/Lib/net462'
    if not (lib / 'SciChart.Charting.dll').is_file(): p.error('SciChart net462 references missing')
    out.mkdir(parents=True); generated = ['// Synthetic XAML names only; no markup compilation or execution.\n']; classes = fields = 0
    for project in ('OcsFFT.App', 'OcsFFT.Charting'):
        for f in paths(project, '.xaml'):
            root = ET.parse(f).getroot(); cls = root.attrib.get(X + 'Class')
            if not cls: continue
            ns, cls = cls.rsplit('.', 1); names = {}
            for el in root.iter():
                name = el.attrib.get(X + 'Name')
                if not name or name in names: continue
                uri, tag = el.tag[1:].split('}', 1)
                if uri == PRESENTATION: typ = WPF_SPECIAL.get(tag, 'System.Windows.Controls.' + tag)
                elif uri == SCICHART: typ = SCI_TYPES[tag]
                elif uri.startswith('clr-namespace:'): typ = uri[len('clr-namespace:'):].split(';')[0] + '.' + tag
                else: raise ValueError('unknown XAML namespace for ' + str(f) + ': ' + uri)
                names[name] = typ
            generated.append('namespace ' + ns + ' { partial class ' + cls + ' { public void InitializeComponent() {}\n')
            generated.extend('internal ' + typ + ' ' + name + ';\n' for name, typ in names.items())
            generated.append('} }\n'); classes += 1; fields += len(names)
    source = out / 'SyntheticXaml.cs'; source.write_text(''.join(generated), encoding='utf-8')
    reference_files = [x for x in sorted(refs.glob('*.dll')) if x.name not in
                       ('System.EnterpriseServices.Wrapper.dll', 'System.EnterpriseServices.Thunk.dll')]
    reference_files += [x for x in sorted(lib.glob('*.dll')) if not x.name.lower().startswith('sharpdx_direct')]
    reference_files += products
    src = [x for project in PROJECTS for x in paths(project, '.cs')]
    response = out / 'Compiler.rsp'; assembly = out / 'AppSynthetic.dll'
    args = ['-nologo', '-nostdlib+', '-target:library', '-langversion:7.3', '-warnaserror+', '-nowarn:0649',
            '-out:"' + str(assembly) + '"']
    args += ['-r:"' + str(x) + '"' for x in reference_files]
    args += ['"' + str(x) + '"' for x in src] + ['"' + str(source) + '"']
    response.write_text('\n'.join(args), encoding='utf-8')
    print('Type-checking %d product C# files, %d synthetic XAML partials and %d named fields' %
          (len(src), classes, fields), flush=True)
    subprocess.run([str(a.dotnet), str(a.csc), '-noconfig', '@' + str(response)], cwd=ROOT, check=True)
    if not assembly.is_file(): raise RuntimeError('compiler did not create its output')
    print('APP SYNTHETIC C# METADATA: PASS; not MSBuild, real XAML, separate project link, WPF or Windows')

if __name__ == '__main__': main()
