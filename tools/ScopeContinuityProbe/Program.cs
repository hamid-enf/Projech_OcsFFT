using System;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.App.Views;

internal static class ScopeContinuityProbe
{
    private static int failures;
    private static void Check(bool ok, string name)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (!ok) failures++;
    }

    private static int Main()
    {
        var nan = new RunningMeasurements();
        nan.Add(new double[] { 0, 1, 0, double.NaN, 1 });
        Check(nan.Count == 4 && nan.Mean == .5 && nan.FrequencyHz(1000) == 0,
            "NaN does not invent a cycle across missing samples; finite moments retained");
        var inf = new RunningMeasurements();
        inf.Add(new double[] { 0, 1, 0, double.PositiveInfinity, 1 });
        Check(inf.FrequencyHz(1000) == 0, "Infinity is also an edge discontinuity");
        var gap = new RunningMeasurements();
        gap.SetRecordWindow(8);
        gap.Add(new double[] { 0, 1, 0 });
        gap.MarkDiscontinuity();
        gap.Add(new double[] { 1 });
        Check(gap.Count == 1 && gap.Mean == 1 && gap.FrequencyHz(1000) == 0,
            "wire seam retires record and edge state");
        gap.Add(new double[] { 0, 1, 0, 1, 0, 1, 0, 1, 0 });
        Check(gap.Count == 8 && gap.FrequencyHz(1000) > 0,
            "window configuration and frequency recover after a seam");
        var continuous = new RunningMeasurements();
        var wave = new double[400];
        for (int i = 0; i < wave.Length; i++) wave[i] = (i % 20 < 10) ? 0 : 1;
        continuous.Add(wave);
        Check(Math.Abs(continuous.FrequencyHz(1000) - 50) < 1e-9
            && Math.Abs(continuous.Duty - .5) < 1e-9,
            "contiguous square wave frequency and duty unchanged");
        continuous.Add(new[] { double.NaN });
        Check(continuous.FrequencyHz(1000) == 0 && continuous.Duty == 0,
            "unknown post-gap edge epoch cannot reuse the old frequency/duty");

        var adapt = new RunningMeasurements();
        adapt.SetRecordWindow(2048);
        var oldEpoch = new double[1023];
        for (int i = 0; i < oldEpoch.Length; i++) oldEpoch[i] = (i % 2 == 0 ? -1000 : 1000);
        adapt.Add(oldEpoch);
        adapt.Add(new double[] { double.NaN, 0 }); // the next finite point hits the adaptation cadence
        var newEpoch = new double[200];
        for (int i = 0; i < newEpoch.Length; i++) newEpoch[i] = i % 20 < 10 ? 0 : 1;
        adapt.Add(newEpoch);
        Check(Math.Abs(adapt.FrequencyHz(1000) - 50) < 1e-9 && adapt.Count == 1224,
            "old record extrema cannot rebuild the post-gap edge reference at the adaptation cadence");

        var dec = new OscilloscopeWindow.AveragingDecimator();
        double[] first = OscilloscopeWindow.ProcessDecimatorSegment(dec, new double[] { 1, 1 }, 4, false, false);
        double[] lastPre = OscilloscopeWindow.ProcessDecimatorSegment(dec, new double[] { 1, 1 }, 4, false, true);
        double[] firstPost = OscilloscopeWindow.ProcessDecimatorSegment(dec, new double[] { 9, 9 }, 4, true, false);
        double[] secondPost = OscilloscopeWindow.ProcessDecimatorSegment(dec, new double[] { 9, 9 }, 4, false, false);
        Check(first.Length == 0 && lastPre.Length == 1 && lastPre[0] == 1
            && firstPost.Length == 0 && secondPost.Length == 1 && secondPost[0] == 9,
            "capped pre-gap pull preserves its complete group but never mixes post-gap samples");
        var dec2 = new OscilloscopeWindow.AveragingDecimator();
        OscilloscopeWindow.ProcessDecimatorSegment(dec2, new double[] { 1, 1 }, 4, false, false);
        double[] jumped = OscilloscopeWindow.ProcessDecimatorSegment(dec2, new double[] { 9, 9, 9, 9 }, 4, true, false);
        Check(jumped.Length == 1 && jumped[0] == 9, "uncapped prior pull also clears carry when next raw index jumps");
        var avg = new ScopeAcquisition.StreamAverager(4);
        double[] averageGap = avg.Process(new double[] { 2, double.NaN, 8 });
        Check(averageGap[0] == 2 && double.IsNaN(averageGap[1]) && averageGap[2] == 8,
            "average mode preserves a NaN gap and restarts its filter");
        var env = new ScopeAcquisition.StreamEnvelope(4);
        double[] envelopeGap = env.Process(new double[] { 2, 2, double.NaN, 4, 9, 9 });
        Check(double.IsNaN(envelopeGap[2]) && double.IsNaN(envelopeGap[3])
            && envelopeGap[4] == 9 && envelopeGap[5] == 9,
            "envelope mode blanks the entire pair containing a gap and retires old extrema");
        var chunkEnv = new ScopeAcquisition.StreamEnvelope(4);
        chunkEnv.Process(new double[] { 2, 2, double.NaN });
        double[] afterCarryGap = chunkEnv.Process(new double[] { 4, 9, 9 });
        Check(afterCarryGap.Length == 4 && double.IsNaN(afterCarryGap[0]) && double.IsNaN(afterCarryGap[1])
            && afterCarryGap[2] == 9 && afterCarryGap[3] == 9,
            "envelope gap handling is the same across an odd chunk boundary");
        var wireAvg = new ScopeAcquisition.StreamAverager(4);
        wireAvg.Process(new double[] { 0, 0 });
        wireAvg.Reset();
        Check(wireAvg.Process(new double[] { 10 })[0] == 10,
            "wire-gap filter reset does not blend a new signal with old data");
        var wireEnv = new ScopeAcquisition.StreamEnvelope(4);
        wireEnv.Process(new double[] { 1, 1, 1 });
        wireEnv.Reset();
        Check(wireEnv.Process(new double[] { 9 }).Length == 0
            && wireEnv.Process(new double[] { 9 })[0] == 9,
            "wire-gap envelope reset discards old extrema and odd carry");
        var triggerWindow = new RunningMeasurements();
        triggerWindow.AddWindow(new double[] { 0, 1, 0, double.NaN, 1 }, 100);
        Check(triggerWindow.FrequencyHz(1000) == 0,
            "triggered AddWindow does not measure a period across NaN");
        bool pending = false;
        bool firstSeam = OscilloscopeWindow.CarryDrainSeam(ref pending, true, false);
        bool carried = OscilloscopeWindow.CarryDrainSeam(ref pending, false, false);
        bool delivered = OscilloscopeWindow.CarryDrainSeam(ref pending, false, true);
        bool following = OscilloscopeWindow.CarryDrainSeam(ref pending, false, true);
        Check(firstSeam && carried && delivered && !following && !pending,
            "seam survives empty outputs and is delivered exactly once with data");
        return failures == 0 ? 0 : 1;
    }
}
