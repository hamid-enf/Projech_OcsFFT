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
        Check(typeof(ChartLabAnalysis).GetMethod("CalculatedStftFixture", new[] { typeof(bool), typeof(WindowKind) }) != null,
            "computed STFT exposes an explicit window selection");
        bool allWindows = true, allGapWindows = true, directWindows = true; int differingCells = 0;
        var rectMap = ChartLabAnalysis.CalculatedStftFixture(false, WindowKind.Rect);
        var hammingMap = ChartLabAnalysis.CalculatedStftFixture(false, WindowKind.Hamming);
        foreach (WindowKind window in new[] { WindowKind.Rect, WindowKind.Hann, WindowKind.Hamming })
        {
            var actual = ChartLabAnalysis.CalculatedStftFixture(false, window);
            var expected = StftAnalyzer.Analyze(ChartLabAnalysis.StftFixture(false), 48000, window, 64, 32);
            var invalid = ChartLabAnalysis.CalculatedStftFixture(true, window);
            allWindows &= actual.Columns == 48 && actual.Rows == 33 && expected.Window == window;
            for (int f = 0; f < 48; f++) for (int k = 0; k < 33; k++)
            {
                allWindows &= actual.LevelAt(k, f) == expected.Db[f][k];
                allGapWindows &= double.IsNaN(invalid.LevelAt(k, f)) == (f == 20 || f == 21);
                if (window == WindowKind.Rect && Math.Abs(rectMap.LevelAt(k, f) - hammingMap.LevelAt(k, f)) > 1e-6) differingCells++;
            }
            double[] wave = ChartLabAnalysis.StftFixture(false);
            foreach (int frameIndex in new[] { 0, 5, 21, 47 }) for (int k = 0; k < 33; k++)
            {
                double re = 0, im = 0, sum = 0;
                for (int i = 0; i < 64; i++)
                {
                    double phase = 2 * Math.PI * i / 64.0;
                    double w = window == WindowKind.Rect ? 1 : window == WindowKind.Hann
                        ? .5 - .5 * Math.Cos(phase) : .54 - .46 * Math.Cos(phase);
                    double angle = 2 * Math.PI * k * i / 64.0;
                    re += wave[frameIndex * 32 + i] * w * Math.Cos(angle);
                    im -= wave[frameIndex * 32 + i] * w * Math.Sin(angle); sum += w;
                }
                double amplitude = Math.Sqrt(re * re + im * im) * (k == 0 || k == 32 ? 1 : 2) / sum;
                double db = amplitude > 0 ? Math.Max(-240, 20 * Math.Log10(amplitude)) : -240;
                if (db > -100 && Math.Abs(db - actual.LevelAt(k, frameIndex)) > 1e-8) directWindows = false;
            }
        }
        Check(allWindows && differingCells > 1000,
            "Rect, Hann and Hamming copy their own product analyzer cells without silent substitution");
        Check(allGapWindows, "every STFT window retains both unknown frames from the same invalid synthetic sample");
        Check(directWindows, "independent direct DFT matches four frames and 33 bins for three STFT window laws");
        Check(Throws(delegate { ChartLabAnalysis.CalculatedStftFixture(false, WindowKind.Kaiser); })
            && Throws(delegate { ChartLabAnalysis.CalculatedStftFixture(false, WindowKind.Blackman); })
            && Throws(delegate { ChartLabAnalysis.CalculatedStftFixture(false, (WindowKind)99); }),
            "STFT fixture explicitly refuses unoffered windows");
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
        Check(NativeHeatmap.MaxRows == 129 && NativeHeatmap.MaxColumns == 128,
            "bounded pages admit all 129 bins of a 256-point STFT");
        bool pages = true; int[] fftSizes = { 256, 1024, 4096 };
        foreach (int n in fftSizes)
        {
            int hop = n / 2; var wave = new double[n + 4 * hop];
            for (int i = 0; i < wave.Length; i++) wave[i] = Math.Sin(i * 0.07) + 0.3 * Math.Cos(i * 0.031);
            StftResult source = StftAnalyzer.Analyze(wave, 48000, WindowKind.Hann, n, hop);
            if (n == 256) source.Db[3][17] = double.PositiveInfinity;
            for (int frame = 0; frame < source.FrameCount; frame += 2)
                for (int bin = 0; bin < source.Bins; bin += 129)
                {
                    int frames = Math.Min(2, source.FrameCount - frame), bins = Math.Min(129, source.Bins - bin);
                    NativeHeatmap page = ChartLabAnalysis.StftSnapshotPage(source, frame, frames, bin, bins);
                    if (page == null) { pages = false; continue; }
                    if (page.Columns != frames || page.Rows != bins) pages = false;
                    for (int f0 = 0; f0 < frames; f0++)
                    {
                        if (page.TimeEdge(f0) != source.FrameStartSeconds[frame + f0]) pages = false;
                        for (int k = 0; k < bins; k++)
                        {
                            double expected = source.Db[frame + f0][bin + k];
                            double actual = page.LevelAt(k, f0);
                            if (double.IsNaN(expected) || double.IsInfinity(expected)) { if (!double.IsNaN(actual)) pages = false; }
                            else if (actual != expected) pages = false;
                        }
                    }
                    double endTime = frame + frames < source.FrameCount ? source.FrameStartSeconds[frame + frames]
                        : source.FrameStartSeconds[source.FrameCount - 1] + source.HopSeconds;
                    if (page.TimeEdge(frames) != endTime) pages = false;
                    for (int k = 0; k <= bins; k++)
                    {
                        int edge = bin + k;
                        double hz = edge == 0 ? 0 : edge == source.Bins ? source.SampleRateHz / 2.0
                            : (edge - 0.5) * source.BinWidthHz;
                        if (page.FrequencyEdge(k) != hz) pages = false;
                    }
                }
        }
        Check(pages, "paged product FFT sizes 256/1024/4096 preserve every source cell, gap, bin edge and frame edge");
        var boundarySamples = new double[256 + 128 * 128]; boundarySamples[128 * 128 + 1] = double.NaN;
        var pageSource = StftAnalyzer.Analyze(boundarySamples, 48000, WindowKind.Hann, 256, 128);
        NativeHeatmap firstPage = ChartLabAnalysis.StftSnapshotPage(pageSource, 0, 128, 0, 129);
        NativeHeatmap lastPage = ChartLabAnalysis.StftSnapshotPage(pageSource, 128, 1, 0, 129);
        Check(firstPage != null && lastPage != null && firstPage.Rows == 129 && firstPage.Columns == 128
            && firstPage.TimeEdge(128) == lastPage.TimeEdge(0), "adjacent 128-frame pages share the exact source boundary");
        Check(firstPage != null && lastPage != null && double.IsNaN(firstPage.LevelAt(0, 127))
            && double.IsNaN(lastPage.LevelAt(0, 0)), "invalid sample remains unknown across a frame-page seam");
        double savedValue = pageSource.Db[3][4]; pageSource.Db[3][4] = 123;
        Check(firstPage != null && firstPage.LevelAt(4, 3) == savedValue,
            "paged snapshot owns its values after the source is changed");
        pageSource.Db[3][4] = savedValue;
        Check(Throws(delegate { ChartLabAnalysis.StftSnapshotPage(null, 0, 1, 0, 1); })
            && Throws(delegate { ChartLabAnalysis.StftSnapshotPage(pageSource, -1, 1, 0, 1); })
            && Throws(delegate { ChartLabAnalysis.StftSnapshotPage(pageSource, 0, 129, 0, 1); })
            && Throws(delegate { ChartLabAnalysis.StftSnapshotPage(pageSource, 128, 2, 0, 1); })
            && Throws(delegate { ChartLabAnalysis.StftSnapshotPage(pageSource, 0, 1, 1, 129); }),
            "invalid page limits are rejected rather than wrapped or silently trimmed");
        double[] savedFrame = pageSource.Db[128]; pageSource.Db[128] = null;
        Check(Throws(delegate { ChartLabAnalysis.StftSnapshotPage(pageSource, 0, 1, 0, 1); }),
            "inconsistent source outside selected page is rejected");
        pageSource.Db[128] = savedFrame; pageSource.FrameStartSeconds[128] += 0.01;
        Check(Throws(delegate { ChartLabAnalysis.StftSnapshotPage(pageSource, 0, 1, 0, 1); }),
            "coordinate corruption outside selected page is rejected");
        // Restore exactly, rather than relying on floating-point subtraction.
        pageSource.FrameStartSeconds[128] = (128.0 * pageSource.Hop + (pageSource.FftSize - pageSource.Hop) / 2.0) / pageSource.SampleRateHz;
        pageSource.InvalidAmplitudeCells = 1;
        NativeHeatmap uncertainPage = ChartLabAnalysis.StftSnapshotPage(pageSource, 100, 1, 10, 3);
        Check(uncertainPage != null && double.IsNaN(uncertainPage.LevelAt(0, 0))
            && double.IsNaN(uncertainPage.LevelAt(2, 0)), "unlocated amplitude failures mask every copied page cell");
        pageSource.InvalidAmplitudeCells = (long)pageSource.FrameCount * pageSource.Bins + 1;
        Check(Throws(delegate { ChartLabAnalysis.StftSnapshotPage(pageSource, 0, 1, 0, 1); }),
            "impossible amplitude failure count is rejected");
        var source4800 = StftAnalyzer.Analyze(new double[8 + 4799 * 4], 48000, WindowKind.Rect, 8, 4);
        NativeHeatmap tail4800 = ChartLabAnalysis.StftSnapshotPage(source4800, 4799, 1, 0, 5);
        var source4801 = StftAnalyzer.Analyze(new double[8 + 4800 * 4], 48000, WindowKind.Rect, 8, 4);
        Check(tail4800 != null && tail4800.TimeEdge(0) == source4800.FrameStartSeconds[4799]
            && Throws(delegate { ChartLabAnalysis.StftSnapshotPage(source4801, 0, 1, 0, 5); }),
            "source limit admits 4800 frames and refuses 4801 without silently dropping frames");
        bool fixtures = true;
        foreach (int n in new[] { 256, 1024, 4096 })
        {
            StftResult clean = ChartLabAnalysis.CalculatedPagedStftFixture(n, false);
            StftResult bad = ChartLabAnalysis.CalculatedPagedStftFixture(n, true);
            int frameCount = n == 256 ? 132 : 16, firstBad = n == 256 ? 127 : 7;
            fixtures &= clean.FftSize == n && clean.Hop == n / 2 && clean.FrameCount == frameCount
                && clean.Bins == n / 2 + 1 && clean.Window == WindowKind.Hann && clean.SampleRateHz == 48000
                && clean.NonFiniteFrames == 0 && bad.NonFiniteFrames == 2;
            for (int f = 0; f < frameCount; f++)
                fixtures &= double.IsNaN(bad.Db[f][0]) == (f == firstBad || f == firstBad + 1);
        }
        Check(fixtures && Throws(delegate { ChartLabAnalysis.CalculatedPagedStftFixture(512, false); }),
            "paged synthetic fixtures use advertised product sizes, Hann, sample rate and explicit gap frames");
        var wideSource = StftAnalyzer.Analyze(new double[1024], 48000, WindowKind.Rect, 1024, 512);
        Check(Throws(delegate { ChartLabAnalysis.StftSnapshotPage(wideSource, 0, 1, 0, 130); }),
            "a page wider than 129 source bins is refused even when the bins exist");
    }
    private static void StftHopTests()
    {
        bool copied = true, holes = true, edges = true, direct = true, tails = true;
        int checkedDb = 0;
        foreach (int hop in new[] { 16, 32, 64 })
        {
            double[] clean = ChartLabAnalysis.StftFixture(false);
            var source = StftAnalyzer.Analyze(clean, 48000, WindowKind.Hann, 64, hop);
            var map = ChartLabAnalysis.CalculatedStftHopFixture(false, hop);
            var gap = ChartLabAnalysis.CalculatedStftHopFixture(true, hop);
            int expectedFrames = hop == 16 ? 95 : hop == 32 ? 48 : 24;
            if (map.Columns != expectedFrames || map.Rows != 33 || gap.Columns != expectedFrames || gap.Rows != 33 || source.FrameCount != expectedFrames)
            { copied = false; holes = false; edges = false; direct = false; continue; }
            tails &= clean.Length - (64 + (expectedFrames - 1) * hop) == (hop == 64 ? 32 : 0);
            for (int f = 0; f < expectedFrames; f++)
            {
                edges &= map.TimeEdge(f) == (f * (double)hop + (64 - hop) / 2.0) / 48000.0;
                bool containsGap = f * hop <= 700 && 700 < f * hop + 64;
                for (int k = 0; k < 33; k++)
                {
                    copied &= map.LevelAt(k, f) == source.Db[f][k];
                    holes &= double.IsNaN(gap.LevelAt(k, f)) == containsGap;
                }
            }
            edges &= map.TimeEdge(expectedFrames) == source.FrameStartSeconds[expectedFrames - 1] + source.HopSeconds
                && map.FrequencyEdge(33) == 24000;
            foreach (int frame in new[] { 0, expectedFrames / 2, expectedFrames - 1 })
                foreach (int k in new[] { 0, 1, 4, 8, 16, 32 })
                {
                    double re = 0, im = 0, sum = 0;
                    for (int i = 0; i < 64; i++)
                    {
                        double w = .5 - .5 * Math.Cos(2 * Math.PI * i / 64.0);
                        double phase = 2 * Math.PI * k * i / 64.0;
                        re += clean[frame * hop + i] * w * Math.Cos(phase);
                        im -= clean[frame * hop + i] * w * Math.Sin(phase); sum += w;
                    }
                    double amplitude = Math.Sqrt(re * re + im * im) * (k == 0 || k == 32 ? 1 : 2) / sum;
                    double db = amplitude > 0 ? Math.Max(-240, 20 * Math.Log10(amplitude)) : -240;
                    if (db > -100) { checkedDb++; direct &= Math.Abs(map.LevelAt(k, frame) - db) < 1e-8; }
                }
        }
        Check(copied && edges, "three hop presets copy exact product cells and centred frame edges without pooling");
        Check(holes, "invalid sample marks exactly the overlapping source windows UNKNOWN for every hop");
        Check(tails, "hop 64 intentionally leaves 32 trailing samples outside complete windows");
        Check(direct && checkedDb > 0, "independent periodic-Hann DFT agrees for selected frames and bins above -100 dB");
        Check(Throws(delegate { ChartLabAnalysis.CalculatedStftHopFixture(false, 0); })
            && Throws(delegate { ChartLabAnalysis.CalculatedStftHopFixture(false, 17); })
            && Throws(delegate { ChartLabAnalysis.CalculatedStftHopFixture(false, 65); }),
            "unsupported hop values are refused instead of silently changed");
    }
}
