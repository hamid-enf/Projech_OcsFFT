#!/usr/bin/env python3
"""Generate test-only copies of the AC cancellation boundaries.

Hooks intentionally run just before selected product checkpoints so tests can
cancel at deterministic iteration/phase boundaries. SpectrumAnalyzer and
Welch validation remain the real Core implementations, not instrumented.
No hook is compiled into the product assembly.
"""
import importlib.util
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def generated_source():
    helper = ROOT / "tools/CaptureGapProbe/check_scope_stub.py"
    spec = importlib.util.spec_from_file_location("ac_power_extract", str(helper))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    extract = module.extract_method
    power = ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Power"
    analysis = (power / "PowerAnalysis.cs").read_text(encoding="utf-8-sig")
    guard = (power / "PowerCaptureGuard.cs").read_text(encoding="utf-8-sig")
    profiler = (power / "PowerProfiler.cs").read_text(encoding="utf-8-sig")

    def once(text, old, new):
        if text.count(old) != 1:
            raise ValueError("AC instrumentation anchor changed: " + old[:110])
        return text.replace(old, new, 1)

    def namespace_body(text):
        anchor = "namespace Enf.OcsFFT.Core.Power"
        if text.count(anchor) != 1:
            raise ValueError("unexpected product namespace")
        return text[text.index(anchor):].replace(anchor, "namespace AcPowerInstrumented", 1)

    analysis = namespace_body(analysis)
    analysis = once(analysis, """            bool hasNonZeroVoltage = false, hasNonZeroCurrent = false;
            for (int i = 0; i < volts.Length; i++)
            {
                if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();""", """            bool hasNonZeroVoltage = false, hasNonZeroCurrent = false;
            for (int i = 0; i < volts.Length; i++)
            {
                ProbeHooks.Finite(i);
                if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();""")
    analysis = once(analysis, """            double vsq = 0.0, isq = 0.0, p = 0.0;
            for (int i = 0; i < volts.Length; i++)
            {
                if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();""", """            double vsq = 0.0, isq = 0.0, p = 0.0;
            for (int i = 0; i < volts.Length; i++)
            {
                ProbeHooks.Accumulate(i);
                if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();""")
    analysis = once(analysis, """            cancellationToken.ThrowIfCancellationRequested();
            SpectrumResult vs = SpectrumAnalyzer.Analyze(volts, sampleRateHz,""", """            ProbeHooks.BeforeVoltageSpectrum();
            cancellationToken.ThrowIfCancellationRequested();
            SpectrumResult vs = SpectrumAnalyzer.Analyze(volts, sampleRateHz,""")
    analysis = once(analysis, """            SpectrumResult vs = SpectrumAnalyzer.Analyze(volts, sampleRateHz,
                WindowKind.Rect, maxOrder, null,
                InterpolationMethod.WindowMatched, true, false, false);
            cancellationToken.ThrowIfCancellationRequested();""", """            SpectrumResult vs = SpectrumAnalyzer.Analyze(volts, sampleRateHz,
                WindowKind.Rect, maxOrder, null,
                InterpolationMethod.WindowMatched, true, false, false);
            ProbeHooks.AfterVoltageSpectrum();
            cancellationToken.ThrowIfCancellationRequested();""")
    analysis = once(analysis, """            SpectrumResult @is = SpectrumAnalyzer.Analyze(amps, sampleRateHz,
                WindowKind.Rect, maxOrder, null,
                InterpolationMethod.WindowMatched, true, false, false);
            cancellationToken.ThrowIfCancellationRequested();""", """            SpectrumResult @is = SpectrumAnalyzer.Analyze(amps, sampleRateHz,
                WindowKind.Rect, maxOrder, null,
                InterpolationMethod.WindowMatched, true, false, false);
            ProbeHooks.AfterCurrentSpectrum();
            cancellationToken.ThrowIfCancellationRequested();""")
    analysis = once(analysis, """            for (int k = 0; k < spectrum.Re.Length; k++)
            {
                if ((k & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();""", """            for (int k = 0; k < spectrum.Re.Length; k++)
            {
                ProbeHooks.SpectrumRe(k);
                if ((k & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();""")
    analysis = once(analysis, """            for (int k = 0; k < spectrum.Amplitudes.Length; k++)
            {
                if ((k & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();""", """            for (int k = 0; k < spectrum.Amplitudes.Length; k++)
            {
                ProbeHooks.SpectrumAmplitude(k);
                if ((k & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();""")
    analysis = once(analysis, """            for (int order = 1; order <= maxOrder; order++)
            {
                if ((order & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();""", """            for (int order = 1; order <= maxOrder; order++)
            {
                ProbeHooks.Harmonic(order);
                if ((order & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();""")
    analysis = once(analysis, """            foreach (PowerHarmonicRow row in m.Harmonics)
            {
                if ((checkedRows++ & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();""", """            foreach (PowerHarmonicRow row in m.Harmonics)
            {
                ProbeHooks.MetricRow(checkedRows);
                if ((checkedRows++ & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();""")
    analysis = once(analysis, """            ValidateFiniteMetrics(metrics, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return metrics;""", """            ValidateFiniteMetrics(metrics, cancellationToken);
            ProbeHooks.BeforePublish();
            cancellationToken.ThrowIfCancellationRequested();
            return metrics;""")

    guard = namespace_body(guard)
    guard = once(guard, """            ValidateCapture(voltage, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            ValidateCapture(current, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();""", """            ValidateCapture(voltage, cancellationToken);
            ProbeHooks.AfterVoltageValidation();
            cancellationToken.ThrowIfCancellationRequested();
            ValidateCapture(current, cancellationToken);
            ProbeHooks.AfterCurrentValidation();
            cancellationToken.ThrowIfCancellationRequested();""")
    shunt = extract(profiler, "public static double[] FromShunt(double[] volts, double shuntOhms, CancellationToken cancellationToken)")
    shunt = once(shunt, """            for (int i = 0; i < volts.Length; i++)
            {
                if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();""", """            for (int i = 0; i < volts.Length; i++)
            {
                ProbeHooks.Shunt(i);
                if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();""")
    shunt = once(shunt, """            cancellationToken.ThrowIfCancellationRequested();
            return amps;""", """            ProbeHooks.AfterShunt();
            cancellationToken.ThrowIfCancellationRequested();
            return amps;""")
    hooks = """
namespace AcPowerInstrumented
{
    internal static class ProbeHooks
    {
        internal static Action<int> OnShunt, OnFinite, OnAccumulate, OnSpectrumRe,
            OnSpectrumAmplitude, OnHarmonic, OnMetricRow;
        internal static Action OnAfterShunt, OnBeforeVoltageSpectrum, OnAfterVoltageSpectrum,
            OnAfterCurrentSpectrum, OnBeforePublish, OnAfterVoltageValidation, OnAfterCurrentValidation;
        internal static void Shunt(int i) { if (OnShunt != null) OnShunt(i); }
        internal static void Finite(int i) { if (OnFinite != null) OnFinite(i); }
        internal static void Accumulate(int i) { if (OnAccumulate != null) OnAccumulate(i); }
        internal static void SpectrumRe(int i) { if (OnSpectrumRe != null) OnSpectrumRe(i); }
        internal static void SpectrumAmplitude(int i) { if (OnSpectrumAmplitude != null) OnSpectrumAmplitude(i); }
        internal static void Harmonic(int i) { if (OnHarmonic != null) OnHarmonic(i); }
        internal static void MetricRow(int i) { if (OnMetricRow != null) OnMetricRow(i); }
        internal static void AfterShunt() { if (OnAfterShunt != null) OnAfterShunt(); }
        internal static void BeforeVoltageSpectrum() { if (OnBeforeVoltageSpectrum != null) OnBeforeVoltageSpectrum(); }
        internal static void AfterVoltageSpectrum() { if (OnAfterVoltageSpectrum != null) OnAfterVoltageSpectrum(); }
        internal static void AfterCurrentSpectrum() { if (OnAfterCurrentSpectrum != null) OnAfterCurrentSpectrum(); }
        internal static void BeforePublish() { if (OnBeforePublish != null) OnBeforePublish(); }
        internal static void AfterVoltageValidation() { if (OnAfterVoltageValidation != null) OnAfterVoltageValidation(); }
        internal static void AfterCurrentValidation() { if (OnAfterCurrentValidation != null) OnAfterCurrentValidation(); }
    }
    internal static class PowerProfiler
    {
%s
    }
}
""" % shunt
    header = """// Generated by generate_instrumented.py; TEST-ONLY, never part of Core.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Fft;

"""
    return header + analysis + "\n" + guard + "\n" + hooks


def main():
    path = HERE / "InstrumentedPower.generated.cs"
    result = generated_source()
    if sys.argv[1:] == ["--verify"]:
        if not path.is_file() or path.read_text(encoding="utf-8") != result:
            print("AC instrumented Core fixture is out of date.")
            return 1
        print("AC instrumented Core matches current extraction and hooks.")
        return 0
    if sys.argv[1:]:
        print("Usage: python generate_instrumented.py [--verify]", file=sys.stderr)
        return 2
    path.write_text(result, encoding="utf-8", newline="\n")
    print("Regenerated", path)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
