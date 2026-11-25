using System;
using Enf.OcsFFT.Core.Signals;
class ScopeAutoSetProbe
{
    static int failures;
    static void Check(bool ok, string name) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (!ok) failures++; }
    static AutoSetPlan Plan(double[] x, double rate)
    { return AutoSet.Plan(x, 0, x.Length - 1, rate, new[] {.1,.5,1.0}, new[] {.001,.01,.1}, 10, 8); }
    static void Main()
    {
        var hole = new double[] {0,1,0,double.NaN,1};
        Check(double.IsNaN(MeasurementMath.Frequency(hole, 1000, 0, hole.Length - 1)),
            "static frequency cannot infer a cycle across a NaN");
        hole[3] = double.PositiveInfinity;
        Check(double.IsNaN(MeasurementMath.Frequency(hole, 1000, 0, hole.Length - 1)),
            "static frequency treats infinity as a gap");
        var x = new double[80];
        for (int i=0; i<x.Length; i++) { int k=i%4; x[i]=k==0 || k==2 ? double.NaN : k==1 ? 1 : 0; }
        AutoSetPlan p = Plan(x,1000);
        Check(!p.Periodic && p.TimeDivIndex == -1 && p.Base == 0 && p.Top == 1,
            "AutoSet keeps missing points missing, leaves time/div unchanged, retains finite levels");
        var wave = new double[400];
        for (int i=0; i<wave.Length; i++) wave[i] = i%20 < 10 ? 0 : 1;
        Check(Math.Abs(Plan(wave,1000).MeasuredHz-50) < 1e-9,
            "continuous 50 Hz wave still sets its true frequency on the acquired grid");
        wave[201] = double.NaN;
        Check(Math.Abs(MeasurementMath.Frequency(wave,1000,0,wave.Length-1)-50) < 1e-9,
            "complete periods on either side of a gap remain usable, without spanning it");
        var r127 = new double[170];
        for (int i=0; i<r127.Length; i++) r127[i]=((i+40)%100)<50?1:0;
        Check(Math.Abs(MeasurementMath.Frequency(r127,100000,0,169)-1000)<1e-6
            && double.IsNaN(MeasurementMath.Frequency(r127,100000,0,119)),
            "born-high and one-rise finite-waveform regressions remain unchanged");
        var high = new double[100000];
        for (int i=0; i<high.Length; i++) high[i] = Math.Sin(2*Math.PI*400*i/1000);
        AutoSetPlan reference = AutoSet.Plan(high, high.Length - 65536, high.Length - 1, 1000,
            new[] {.1,.5,1.0}, new[] {.001,.01,.1}, 10,8);
        var ring = new ScopeAcquisition.DeepRing(high.Length); ring.AddRange(high);
        var scan = new ScanStub { _deepBuffer = new[] { ring }, _deepWindow = new[] { high } };
        double[] data; int first, last; double rate;
        bool ok = scan.Read(true, out data, out first, out last, out rate);
        AutoSetPlan real = ok ? AutoSet.Plan(data, first, last, rate, new[] {.1,.5,1.0}, new[] {.001,.01,.1}, 10,8) : null;
        Console.WriteLine("full-rate rolling rate={0}, measured={1} (full-rate estimator, not exact truth)", rate, real == null ? double.NaN : real.MeasuredHz);
        Check(real != null && rate == 1000 && Math.Abs(real.MeasuredHz - reference.MeasuredHz) < 1e-9,
            "rolling long-record AutoSet agrees with a contiguous full-rate reference");
        scan._deepBuffer = null;
        ok = scan.Read(false, out data, out first, out last, out rate);
        real = ok ? AutoSet.Plan(data, first, last, rate, new[] {.1,.5,1.0}, new[] {.001,.01,.1}, 10,8) : null;
        Check(real != null && rate == 1000 && Math.Abs(real.MeasuredHz - reference.MeasuredHz) < 1e-9,
            "retained long-record AutoSet also uses a contiguous full-rate tail");
        scan._deepBuffer = new[] { ring }; scan._deepWindow = null;
        ok = scan.Read(false, out data, out first, out last, out rate);
        real = ok ? AutoSet.Plan(data, first, last, rate, new[] {.1,.5,1.0}, new[] {.001,.01,.1}, 10,8) : null;
        Check(real != null && rate == 1000 && Math.Abs(real.MeasuredHz - reference.MeasuredHz) < 1e-9,
            "fallback ring scan also stays on the full-rate tail");
        Environment.ExitCode = failures == 0 ? 0 : 1;
    }
}
