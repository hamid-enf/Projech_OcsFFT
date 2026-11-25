using System;
using Enf.OcsFFT.Core.Signals;
class Baseline
{
    static int Main()
    {
        var hole = new double[] {0,1,0,double.NaN,1};
        double hz = MeasurementMath.Frequency(hole,1000,0,hole.Length-1);
        var x = new double[80];
        for (int i=0; i<x.Length; i++) { int k=i%4; x[i]=k==0 || k==2 ? double.NaN : k==1 ? 1 : 0; }
        var p = AutoSet.Plan(x,0,x.Length-1,1000,new[] {.1,.5,1.0},new[] {.001,.01,.1},10,8);
        var wave = new double[400];
        for (int i=0; i<wave.Length; i++) wave[i]=i%20<10?0:1;
        var right = AutoSet.Plan(wave,0,wave.Length-1,1000,new[] {.1,.5,1.0},new[] {.001,.01,.1},10,8);
        var wrong = AutoSet.Plan(wave,0,wave.Length-1,2000,new[] {.1,.5,1.0},new[] {.001,.01,.1},10,8);
        Console.WriteLine("static frequency across NaN: {0} Hz", hz);
        Console.WriteLine("AutoSet with 40 holes: periodic={0}, {1} Hz", p.Periodic, p.MeasuredHz);
        Console.WriteLine("same 50 Hz acquired waveform at correct/wrong grid: {0}/{1} Hz",right.MeasuredHz,wrong.MeasuredHz);
        var high = new double[100000];
        for (int i=0; i<high.Length; i++) high[i] = Math.Sin(2*Math.PI*400*i/1000);
        var ring = new ScopeAcquisition.DeepRing(high.Length); ring.AddRange(high);
        var scan = new ScanStub { _deepBuffer = new[] { ring }, _deepWindow = new[] { high } };
        double[] data; int first, last; double rate;
        bool ok = scan.Read(true, out data, out first, out last, out rate);
        var alias = ok ? AutoSet.Plan(data, first, last, rate, new[] {.1,.5,1.0}, new[] {.001,.01,.1}, 10,8) : null;
        Console.WriteLine("AutoSet 400 Hz long record strided to {0} Hz grid: measured {1} Hz",rate,alias.MeasuredHz);
        return Math.Abs(hz-1000.0/3)<1e-8 && p.Periodic && Math.Abs(p.MeasuredHz-250)<1e-8
            && Math.Abs(right.MeasuredHz-50)<1e-8 && Math.Abs(wrong.MeasuredHz-100)<1e-8
            && rate == 500 && Math.Abs(alias.MeasuredHz-100)<1e-5 ? 0 : 1;
    }
}
