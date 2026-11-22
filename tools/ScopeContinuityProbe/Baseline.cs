using System;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.App.Views;
internal static class Baseline
{
    static int Main()
    {
        var m = new RunningMeasurements();
        m.Add(new double[] { 0, 1, 0, double.NaN, 1 });
        double hz = m.FrequencyHz(1000);
        Console.WriteLine("meter [0,1,0,NaN,1] at 1 kHz: " + hz + " Hz, count " + m.Count);
        var d = new OscilloscopeWindow.AveragingDecimator();
        d.Process(new double[] {1,1}, 4);
        d.ClearCarry(); // old holeCapped placement: before the pre-hole segment
        d.Process(new double[] {1,1}, 4);
        double[] post = d.Process(new double[] {9,9}, 4);
        Console.WriteLine("decimator mixed output: " + post[0]);
        var avg = new ScopeAcquisition.StreamAverager(4);
        double[] a = avg.Process(new double[] {2,double.NaN,8});
        Console.WriteLine("average NaN: " + a[0] + "," + a[1] + "," + a[2]);
        var env = new ScopeAcquisition.StreamEnvelope(4);
        env.Process(new double[] {2,2});
        double[] e = env.Process(new double[] {double.NaN,double.NaN});
        Console.WriteLine("envelope NaN pair: " + e[0] + "," + e[1]);
        var gapAvg = new ScopeAcquisition.StreamAverager(4);
        gapAvg.Process(new double[] {0,0});
        double blended = gapAvg.Process(new double[] {10})[0];
        Console.WriteLine("average without gap reset: " + blended);
        return Math.Abs(hz - 500) < 1e-8 && m.Count == 4 && post[0] == 5
            && a[1] == 2 && Math.Abs(a[2] - 4.4) < 1e-9
            && e[0] == 2 && e[1] == 2 && blended == 4 ? 0 : 1;
    }
}
