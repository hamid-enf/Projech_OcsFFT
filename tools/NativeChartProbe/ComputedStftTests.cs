// Product batch STFT on synthetic waveforms, copied to bounded display cells.
using System;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Fft;

internal static partial class Program
{
    private static void ComputedStftTests()
    {
        double[] samples = ChartLabAnalysis.StftFixture(false);
        StftResult result = StftAnalyzer.Analyze(samples, 48000, WindowKind.Hann, 64, 32);
        NativeHeatmap map = ChartLabAnalysis.StftSnapshot(result);
        Check(result.FrameCount == 48 && result.Bins == 33 && map.Columns == 48 && map.Rows == 33,
            "calculated STFT retains every bounded product frame and bin");
        Check(map.TimeEdge(0) == 16.0 / 48000 && map.TimeEdge(47) == result.FrameStartSeconds[47]
            && map.TimeEdge(48) == result.FrameStartSeconds[47] + result.HopSeconds,
            "time edges retain product centred-frame cell offset and hop");
        Check(map.FrequencyEdge(0) == 0 && map.FrequencyEdge(1) == 375
            && map.FrequencyEdge(32) == 23625 && map.FrequencyEdge(33) == 24000,
            "bin-centred bands clip DC and Nyquist without inventing frequencies beyond Nyquist");
        bool identical = true;
        for (int f = 0; f < map.Columns; f++) for (int k = 0; k < map.Rows; k++)
            if (map.LevelAt(k, f) != result.Db[f][k]) identical = false;
        Check(identical, "all STFT cells are copied from their actual frame and bin without averaging");
        NativeHeatmap fixture = ChartLabAnalysis.CalculatedStftFixture(false); bool fixtureMatches = true;
        for (int f = 0; f < fixture.Columns; f++) for (int k = 0; k < fixture.Rows; k++)
            if (fixture.LevelAt(k, f) != result.Db[f][k]) fixtureMatches = false;
        Check(fixtureMatches, "computed fixture actually uses the advertised Hann product analyzer");
        int row, col; double time = (map.TimeEdge(10) + map.TimeEdge(11)) / 2.0;
        Check(map.TryFindCell(time, 562.5, out row, out col) && row == 1 && col == 10
            && StftAnalyzer.CellDb(result, time, 562.5) == result.Db[10][0],
            "bin-centred display ownership intentionally differs from product floor-cell readout");
        double old = map.LevelAt(8, 10); result.Db[10][8] = 123; result.FrameStartSeconds[10] += 0.0000001;
        Check(map.LevelAt(8, 10) == old && map.TimeEdge(10) != result.FrameStartSeconds[10], "map owns cell values and frame edges after copy");
        Check(Throws(delegate { ChartLabAnalysis.StftSnapshot(null); })
            && Throws(delegate { ChartLabAnalysis.StftSnapshot(result); }), "null or inconsistent time grid is refused");
        samples = ChartLabAnalysis.StftFixture(true);
        result = StftAnalyzer.Analyze(samples, 48000, WindowKind.Hann, 64, 32);
        map = ChartLabAnalysis.StftSnapshot(result); bool gap = result.NonFiniteFrames == 2;
        for (int f = 0; f < 48; f++) for (int k = 0; k < 33; k++)
            gap &= double.IsNaN(map.LevelAt(k, f)) == (f == 20 || f == 21);
        Check(gap, "one invalid sample holes exactly the two overlapping frames, never a low dB floor");
        result = StftAnalyzer.Analyze(ChartLabAnalysis.StftFixture(false), 48000, WindowKind.Hann, 64, 32);
        result.InvalidAmplitudeCells = 1; map = ChartLabAnalysis.StftSnapshot(result); bool allUnknown = true;
        for (int f = 0; f < map.Columns; f++) for (int k = 0; k < map.Rows; k++) allUnknown &= double.IsNaN(map.LevelAt(k, f));
        Check(allUnknown, "unlocated invalid-amplitude count conservatively masks the entire result");
        result.InvalidAmplitudeCells = 0; result.Db[4][3] = double.PositiveInfinity; map = ChartLabAnalysis.StftSnapshot(result);
        Check(double.IsNaN(map.LevelAt(3, 4)) && !double.IsNaN(map.LevelAt(4, 4)), "individual nonfinite cell remains unknown");
        result.NonFiniteFrames = -1;
        Check(Throws(delegate { ChartLabAnalysis.StftSnapshot(result); }), "invalid frame-quality count is refused");
        result = StftAnalyzer.Analyze(ChartLabAnalysis.StftFixture(false), 48000, WindowKind.Hann, 64, 32);
        result.BinWidthHz += 1;
        Check(Throws(delegate { ChartLabAnalysis.StftSnapshot(result); }), "mismatched bin width is refused");
        bool random = true; var rng = new Random(361);
        for (int trial = 0; trial < 160; trial++)
        {
            int n = 8 << rng.Next(4), hop = rng.Next(1, n + 1), frames = rng.Next(1, 31);
            double fs = 8000 + 500 * rng.Next(40); var block = new double[n + (frames - 1) * hop];
            for (int i = 0; i < block.Length; i++) block[i] = 2 * rng.NextDouble() - 1;
            result = StftAnalyzer.Analyze(block, fs, WindowKind.Rect, n, hop);
            map = ChartLabAnalysis.StftSnapshot(result);
            if (map.Columns != frames || map.Rows != n / 2 + 1 || map.FrequencyEdge(map.Rows) != fs / 2) random = false;
            for (int f = 0; f < frames; f++)
            {
                if (map.TimeEdge(f) != result.FrameStartSeconds[f]) random = false;
                for (int k = 0; k < result.Bins; k++) if (map.LevelAt(k, f) != result.Db[f][k]) random = false;
            }
        }
        Check(random, "160 varied sizes and hops preserve exact source cells and time coordinates");
    }
}
