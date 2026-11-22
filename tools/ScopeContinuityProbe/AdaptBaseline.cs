using System;
using Enf.OcsFFT.Core.Signals;
class AdaptBaseline
{
    static int Main()
    {
        var m = new RunningMeasurements(); m.SetRecordWindow(2048);
        var old = new double[1023];
        for (int i=0; i<old.Length; i++) old[i] = i%2 == 0 ? -1000 : 1000;
        m.Add(old); m.Add(new double[] {double.NaN,0});
        var wave = new double[200];
        for (int i=0; i<wave.Length; i++) wave[i] = i%20<10 ? 0 : 1;
        m.Add(wave);
        var hz = m.FrequencyHz(1000);
        Console.WriteLine("post-gap 50 Hz wave with pre-gap +/-1000 record: {0} Hz", hz);
        return hz == 0 ? 0 : 1;
    }
}
