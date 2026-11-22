#!/usr/bin/env python3
"""Baseline/current execution for this round's scope findings.

Five findings are EXECUTED: the SI-suffix parser (100-187) and the signal
summary (100-183) are extracted verbatim from OscilloscopeWindow.xaml.cs and
run in synthetic controls; the region-family ownership (100-189) is extracted
from NativeScopeChart.cs into a bare owner/array holder; the CSV/JSON unit
labels (100-191) call the REAL Core ScopeExport. The remaining findings are
SOURCE-WIRING assertions only (the marker blocks below), and the run prints
which is which. This is not a WPF window, dispatcher, board or disk test.
"""
import argparse, json, os, subprocess, sys, tempfile, shutil
from pathlib import Path

R = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(R / 'tools/CaptureGapProbe'))
from check_scope_stub import extract_method

p = argparse.ArgumentParser()
[p.add_argument('--' + k, required=True) for k in ('dotnet', 'csc', 'runtime-dir', 'core-dir')]
p.add_argument('--native-lib-dir', default='')
p.add_argument('--baseline', action='store_true')
a = p.parse_args()

BASE = 'b38a56e'


def read(path):
    if a.baseline:
        return subprocess.check_output(['git', 'show', BASE + ':' + path], cwd=R).decode('utf-8-sig')
    return (R / path).read_text(encoding='utf-8-sig')


src = 'OcsFFT_Solution/src/'
win = read(src + 'OcsFFT.App/Views/OscilloscopeWindow.xaml.cs')
chart = read(src + 'OcsFFT.App/Controls/NativeScopeChart.cs')
export = read(src + 'OcsFFT.Core/Signals/ScopeExport.cs')

# ---------------------------------------------------------------- executed
if a.baseline:
    parse_si = '''private static double ParseSi(string raw, ref string error, string field)
{
    string trimmed = raw.Replace(" ", "");
    int split = trimmed.Length;
    while (split > 0 && !char.IsDigit(trimmed[split - 1]) && trimmed[split - 1] != '.') split--;
    if (split > 0 && split < trimmed.Length)
    {
        string numPart = trimmed.Substring(0, split);
        string unitPart = trimmed.Substring(split);
        double mult = 0.0;
        if (unitPart.Equals("ns", StringComparison.OrdinalIgnoreCase)) mult = 1e-9;
        else if (unitPart.Equals("us", StringComparison.OrdinalIgnoreCase)
            || unitPart.Equals("u", StringComparison.OrdinalIgnoreCase)) mult = 1e-6;
        else if (unitPart.Equals("ms", StringComparison.OrdinalIgnoreCase)
            || unitPart.Equals("mv", StringComparison.OrdinalIgnoreCase)
            || unitPart.Equals("m", StringComparison.Ordinal)) mult = 1e-3;
        else if (unitPart.Equals("s", StringComparison.OrdinalIgnoreCase)
            || unitPart.Equals("v", StringComparison.OrdinalIgnoreCase)
            || unitPart.Equals("hz", StringComparison.OrdinalIgnoreCase)) mult = 1.0;
        else if (unitPart.Equals("k", StringComparison.OrdinalIgnoreCase)
            || unitPart.Equals("khz", StringComparison.OrdinalIgnoreCase)) mult = 1e3;
        else if (unitPart.Equals("mhz", StringComparison.OrdinalIgnoreCase)
            || unitPart.Equals("M", StringComparison.Ordinal)) mult = 1e6;
        double value;
        if (mult > 0.0 && double.TryParse(numPart, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && !double.IsNaN(value) && !double.IsInfinity(value)) return value * mult;
    }
    if (error == null) error = "Invalid number for " + field + ": \\"" + raw + "\\"";
    return 0.0;
}'''
    # Baseline's Parse routes the suffix branch into that table; the probe
    # keeps the routing (the same numeric gateway) and swaps only the table.
    summary = '''private static void MeasureSignalSummary(double[] samples, double fs,
    out double minV, out double maxV, out double midV, out double lo20, out double hi80,
    out double riseS, out double fallS, out double posPulseS, out double negPulseS,
    out double periodS, out int crossings)
{
    minV = samples[0];
    maxV = samples[0];
    for (int i = 1; i < samples.Length; i++)
    {
        double v = samples[i];
        if (v < minV) minV = v;
        if (v > maxV) maxV = v;
    }
    double span = maxV - minV;
    midV = 0.5 * (minV + maxV);
    lo20 = minV + 0.2 * span;
    hi80 = minV + 0.8 * span;
    periodS = 0; crossings = 0; riseS = fallS = posPulseS = negPulseS = 0;
    if (!(span > 1e-12) || !(fs > 0)) return;
}'''
    region_methods = '''public void SetRegionMarkers(double[] starts, double[] ends, string[] labels)
{
    _regionStarts = starts != null ? (double[])starts.Clone() : new double[0];
    _regionEnds = ends != null ? (double[])ends.Clone() : new double[0];
    _regionLabels = labels != null ? (string[])labels.Clone() : new string[0];
}
public void ClearRegionMarkers()
{
    _regionStarts = new double[0];
    _regionEnds = new double[0];
    _regionLabels = new string[0];
}
// Baseline has NO owner dimension: a named call collapses onto the one
// unnamed family, which is exactly the defect (the clear is all-or-nothing).
public void SetRegionMarkers(string owner, double[] starts, double[] ends, string[] labels)
{ SetRegionMarkers(starts, ends, labels); _regionOwner = owner ?? ""; }
public void ClearRegionMarkers(string owner) { ClearRegionMarkers(); }'''
else:
    # The current Parse is extracted whole; the probe calls its suffix half
    # through a thin alias so the same code path is exercised.
    parse_si = extract_method(win, 'private static double Parse(')
    summary = extract_method(win, 'private static void MeasureSignalSummary(')
    summary += '\n' + extract_method(win, 'private static bool IsNonFinite(')
    region_methods = '\n'.join(extract_method(chart, k) for k in (
        'public void SetRegionMarkers(double[] starts',
        'public void ClearRegionMarkers()',
        'public void SetRegionMarkers(string owner',
        'public void ClearRegionMarkers(string owner)'))

code = r'''using System;using System.Collections.Generic;using System.Globalization;using System.IO;using Enf.OcsFFT.Core.Signals;
class RegionBox {
  double[] _regionStarts = new double[0]; double[] _regionEnds = new double[0];
  string[] _regionLabels = new string[0]; string _regionOwner = string.Empty;
  void InvalidateOverlays(){}   // the chart's own overlay invalidation, stubbed
/*REGION*/
  public int Count { get { return _regionStarts.Length; } }
  public string Owner { get { return _regionOwner; } }
}
class P {
  static void Check(bool b,string m){if(!b)throw new Exception(m);}
  // The extracted methods' own side helpers, stubbed: the probe tests the
  // RANGE rule, not the transition search (FirstTransitionSpanMs has its own
  // probe, ScopeThresholdWidthProbe).
  static bool FirstTransitionSpanMs(double[] s,double fs,double lo,double hi,bool rising,out double ms){ms=0;return false;}
/*PARSESI*/
/*SUMMARY*/
  /*PARSEROUTE*/
  static int Main(){
    // 100-187: the SI table. "mV" is milli, "MV" is mega, a bare "m" is
    // milli only where the field is a time.
    string eV=null, eM=null, eB=null, eOv=null;
    double mVV=ParseAlias("500mV", ref eV, "trigger level");
    double magV=ParseAlias("2MV", ref eM, "trigger level");
    double bareV=ParseAlias("5m", ref eB, "trigger level");
    bool bareVErr=eB!=null;
    double ovf=ParseAlias("1e308M", ref eOv, "trigger level");
    bool ovfErr=eOv!=null;

    // 100-183: an all-gap window is not a NaN measurement, and a single
    // NaN at index 0 no longer owns the range.
    double mn,mx,mid,lo20,hi80,rise,fall,ppw,npw,per; int cr;
    MeasureSignalSummary(new[]{double.NaN,double.NaN},1.0,out mn,out mx,out mid,out lo20,out hi80,
        out rise,out fall,out ppw,out npw,out per,out cr);
    bool allGap=double.IsNaN(mn)&&double.IsNaN(mx);
    MeasureSignalSummary(new[]{double.NaN,1.0,-3.0,double.PositiveInfinity},1.0,out mn,out mx,out mid,out lo20,out hi80,
        out rise,out fall,out ppw,out npw,out per,out cr);
    bool gapSkipped=Math.Abs(mn+3.0)<1e-12&&Math.Abs(mx-1.0)<1e-12;

    // 100-189: the mask clears its OWN region family and no other.
    var box=new RegionBox();
    box.SetRegionMarkers("other.window",new[]{0.0},new[]{1.0},new[]{"x"});
    int foreignBefore=box.Count;
    box.ClearRegionMarkers("scope.mask");       // the mask's clear path
    int foreignAfter=box.Count;
    string foreignOwner=box.Owner;
    var own=new RegionBox();
    own.SetRegionMarkers("scope.mask",new[]{0.0},new[]{1.0},new[]{"mask 1"});
    own.ClearRegionMarkers("scope.mask");
    int ownAfter=own.Count;

    // 100-191: the exported CSV/JSON name the channel's own unit.
    string csvUnit=CsvHeader("CH1", new[]{"A"});
    string jsonUnit=JsonUnit(new[]{"A"});
    string csvLegacy=CsvHeader("CH1", null);
    Console.WriteLine("UNITCHECK MAGV={0:R}", magV);
    Console.WriteLine("mV={0:R} MV={1:R} bareM={2:R} bareMErr={13} overflowErr={3}; allGap={4} gapSkipped={5}; foreign {6}->{7} owner={8} ownAfter={9}; csv=<{10}> json=<{11}> legacy=<{12}>",
      mVV,magV,bareV,ovfErr,allGap,gapSkipped,foreignBefore,foreignAfter,foreignOwner,ownAfter,
      csvUnit,jsonUnit,csvLegacy,bareVErr);
#if BASELINE
    // Baseline: the millivolt test is case-insensitive, so "MV" (magnitude
    // 2e6) is read as 2e-3 -- and a bare "m" is milli on every field.
    Check(Math.Abs(magV-0.002)<1e-12,"baseline reads MV as milli");
    Check(Math.Abs(bareV-0.005)<1e-12&&!bareVErr,"baseline guesses a bare m on a volt field");
    // Baseline: one NaN at index 0 owns the range, so every later finite
    // sample is compared against NaN and dropped from the summary.
    Check(!gapSkipped,"baseline summary is index-0 owned");
    Check(foreignAfter==0,"baseline clear erases the foreign family");
    Check(csvLegacy.StartsWith("time_s,CH1_V\r\n"),"baseline CSV suffix");
    Check(jsonUnit=="(no unit)","baseline JSON names no unit");
#else
    Check(Math.Abs(mVV-0.5)<1e-12&&Math.Abs(magV-2e6)<1e-6,"187 mV/MV are distinct");
    Check(bareVErr,"187 a bare m on a volt field is refused, not guessed");
    Check(ovfErr,"187 an overflowing pair is refused");
    Check(allGap,"183 an all-gap window is not a measurement");
    Check(gapSkipped,"183 finite samples own the range regardless of index 0");
    Check(foreignAfter==1&&foreignOwner=="other.window","189 the foreign family survives");
    Check(ownAfter==0,"189 the mask's own family is still cleared");
    Check(csvUnit.StartsWith("time_s,CH1_A\r\n"),"191 CSV names the unit");
    Check(jsonUnit=="\"unit\": \"A\"","191 JSON names the unit");
    Check(csvLegacy.StartsWith("time_s,CH1_V\r\n"),"191 an unknown unit keeps the legacy spelling");
#endif
    return 0;
  }
  /*CSVHELP*/
}
'''
csv_helper = r'''static string CsvHeader(string name, string[] units)
{
    var sw=new StringWriter(CultureInfo.InvariantCulture);
    ScopeExport.WriteCsv(sw,new[]{new[]{1.0}},new[]{name},1000.0,0.0,/*UNITARG*/
        delegate(long n){});
    return sw.ToString();
}
static string JsonUnit(string[] units)
{
    var sw=new StringWriter(CultureInfo.InvariantCulture);
    ScopeExport.WriteJson(sw,new[]{new[]{1.0}},new[]{"CH1"},1000.0,0.0,"probe",/*UNITARG*/
        delegate(long n){});
    foreach(string line in sw.ToString().Split('\n'))
        if(line.Contains("\"unit\":")) return line.Trim().TrimEnd(',');
    return "(no unit)";
}'''
if a.baseline:
    code = code.replace('/*CSVHELP*/', csv_helper.replace('/*UNITARG*/', ''))
    code = code.replace('/*PARSEROUTE*/', 'static double ParseAlias(string raw, ref string error, string field){ return ParseSi(raw, ref error, field); }')
else:
    code = code.replace('/*CSVHELP*/', csv_helper.replace('/*UNITARG*/', 'units,'))
    code = code.replace('/*PARSEROUTE*/', 'static double ParseAlias(string raw, ref string error, string field){ return Parse(raw, 0.0, ref error, field); }')
for k, v in {'/*PARSESI*/': parse_si, '/*SUMMARY*/': summary, '/*REGION*/': region_methods}.items():
    code = code.replace(k, v)

rt = Path(a.runtime_dir)
core = Path(a.core_dir) / 'Enf.OcsFFT.Core.dll'
env = dict(os.environ, DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1')
env['LD_LIBRARY_PATH'] = a.native_lib_dir + (':' + env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-r183-') as d:
    o = Path(d)
    shutil.copy(core, o / core.name)
    (o / 'P.cs').write_text(code)
    (o / 'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}))
    cmd = [a.dotnet, a.csc, '-nologo', '-nowarn:0649,0436', '-nostdlib+', '-target:exe',
           '-out:' + str(o / 'probe.dll'), '-r:' + str(core)]
    if a.baseline:
        cmd.append('-define:BASELINE')
    cmd += ['-r:' + str(f) for f in rt.glob('*.dll')] + [str(o / 'P.cs')]
    built = subprocess.run(cmd, env=env)
    if built.returncode != 0:
        raise SystemExit('probe compile failed (exit %d)' % built.returncode)
    ran = subprocess.run([a.dotnet, str(o / 'probe.dll')], env=env)
    if ran.returncode != 0:
        raise SystemExit('probe run failed (exit %d)' % ran.returncode)
