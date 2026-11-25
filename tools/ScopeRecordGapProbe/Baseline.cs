using System;
using Enf.OcsFFT.Core.Signals;
class Baseline
{
    static int Main()
    {
        var m = new RunningMeasurements(); m.SetRecordWindow(4);
        m.Add(new double[] {5,7,9,11});
        m.Add(new double[] {double.NaN,double.NaN,double.PositiveInfinity,double.NaN});
        long count = m.Count; double mean = m.Mean;
        Console.WriteLine("4-slot window after four holes: Count={0}, Mean={1}, Vpp={2}", count, mean, m.Vpp);
        m.Add(new double[] {1});
        Console.WriteLine("then value 1: Count={0}, Mean={1}, Max={2}",m.Count,m.Mean,m.Max);
        var large = new RunningMeasurements(); large.SetRecordWindow(9000);
        var data = new double[10000]; for (int i=0; i<data.Length; i++) data[i]=10;
        large.Add(data); var holes = new double[13000];
        for (int i=0; i<holes.Length; i++) holes[i]=double.NaN;
        large.Add(holes);
        Console.WriteLine("9000-slot window after 13000 holes: Count={0}, Mean={1}",large.Count,large.Mean);
        return count == 4 && mean == 8 && m.Count == 4 && m.Mean == 7
            && large.Count == 10000 && large.Mean == 10 ? 0 : 1;
    }
}
