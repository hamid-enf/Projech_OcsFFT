// Product synthetic STFT copied to bounded normalized 3D display heights.
using System;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Fft;

internal static partial class Program
{
    private static void ComputedStftMeshTests()
    {
        StftResult source = StftAnalyzer.Analyze(ChartLabAnalysis.StftFixture(false), 48000, WindowKind.Hann, 64, 32);
        LabStftMesh mesh = ChartLabAnalysis.StftMeshSnapshot(source, -110, 0);
        Check(mesh.Mesh.Rows == 33 && mesh.Mesh.Columns == 48 && mesh.Unknown == 0
            && mesh.TimeFirst == source.FrameStartSeconds[0] && mesh.TimeLast == source.FrameStartSeconds[47]
            && mesh.FrequencyFirst == 0 && mesh.FrequencyLast == 24000 && mesh.FloorDb == -110 && mesh.CeilingDb == 0,
            "STFT mesh domains identify product frame-cell starts, actual bins and display dB limits");
        LabStftMesh fixture = ChartLabAnalysis.CalculatedStftMeshFixture(false); bool fixtureMatches = true;
        for (int f = 0; f < source.FrameCount; f++) for (int b = 0; b < source.Bins; b++)
            if (fixture.Mesh.HeightAt(b, f) != mesh.Mesh.HeightAt(b, f)) fixtureMatches = false;
        Check(fixtureMatches, "3D fixture independently uses the advertised product Hann STFT");
        bool values = true; int below = 0, above = 0;
        for (int f = 0; f < source.FrameCount; f++) for (int b = 0; b < source.Bins; b++)
        {
            double db = source.Db[f][b]; if (db < -110) below++; if (db > 0) above++;
            double expected = 2 * (Math.Max(-110, Math.Min(0, db)) + 110) / 110 - 1;
            if (mesh.Mesh.HeightAt(b, f) != expected) values = false;
        }
        Check(values && below == mesh.ClippedBelow && above == mesh.ClippedAbove
            && NativeMeshProjection.Build(mesh.Mesh, -35, 42).Count == 3087,
            "every finite source bin becomes one clipped normalized height; counts and all adjacent edges agree");
        source.Db[0][0] = -200; source.Db[0][1] = -110; source.Db[0][2] = -55; source.Db[0][3] = 10;
        LabStftMesh clipping = ChartLabAnalysis.StftMeshSnapshot(source, -110, 0);
        Check(clipping.Mesh.HeightAt(0, 0) == -1 && clipping.Mesh.HeightAt(1, 0) == -1
            && clipping.Mesh.HeightAt(2, 0) == 0 && clipping.Mesh.HeightAt(3, 0) == 1,
            "out-of-range dB clips only in the normalized display mesh");
        double saved = clipping.Mesh.HeightAt(2, 0); source.Db[0][2] = 0;
        Check(clipping.Mesh.HeightAt(2, 0) == saved && source.Db[0][0] == -200,
            "mesh copies values without rewriting the analyzer result");
        LabStftMesh gap = ChartLabAnalysis.CalculatedStftMeshFixture(true); bool hole = true;
        for (int f = 0; f < gap.Mesh.Columns; f++) for (int b = 0; b < gap.Mesh.Rows; b++)
            if (double.IsNaN(gap.Mesh.HeightAt(b, f)) != (f == 20 || f == 21)) hole = false;
        Check(hole && gap.Unknown == 66 && NativeMeshProjection.Build(gap.Mesh, -35, 42).Count == 2924,
            "two poisoned frames are unknown and no edge bridges either frame");
        source = StftAnalyzer.Analyze(ChartLabAnalysis.StftFixture(false), 48000, WindowKind.Hann, 64, 32);
        source.InvalidAmplitudeCells = 1; var unknown = ChartLabAnalysis.StftMeshSnapshot(source, -110, 0);
        Check(unknown.Unknown == 48 * 33 && NativeMeshProjection.Build(unknown.Mesh, 0, 0).Count == 0,
            "unlocated amplitude errors mask all mesh vertices rather than displaying a floor");
        Check(Throws(delegate { ChartLabAnalysis.StftMeshSnapshot(null, -110, 0); })
            && Throws(delegate { ChartLabAnalysis.StftMeshSnapshot(source, double.NaN, 0); })
            && Throws(delegate { ChartLabAnalysis.StftMeshSnapshot(source, -110, double.PositiveInfinity); })
            && Throws(delegate { ChartLabAnalysis.StftMeshSnapshot(source, 0, 0); })
            && Throws(delegate { ChartLabAnalysis.StftMeshSnapshot(source, -1001, 0); })
            && Throws(delegate { ChartLabAnalysis.StftMeshSnapshot(source, -110, 1001); }),
            "invalid or unsafe display ranges are refused");
        source = StftAnalyzer.Analyze(new double[64 + 64 * 32], 48000, WindowKind.Hann, 64, 32);
        Check(source.FrameCount == 65 && Throws(delegate { ChartLabAnalysis.StftMeshSnapshot(source, -110, 0); }),
            "more than 64 mesh columns is refused rather than pooled or truncated");
        bool random = true; var rng = new Random(364);
        for (int trial = 0; trial < 180; trial++)
        {
            int size = 8 << rng.Next(4), hop = rng.Next(1, size + 1), frames = rng.Next(2, 31);
            double fs = 8000 + rng.Next(30) * 700; var samples = new double[size + (frames - 1) * hop];
            for (int i = 0; i < samples.Length; i++) samples[i] = 2 * rng.NextDouble() - 1;
            if (trial % 3 == 0) samples[rng.Next(samples.Length)] = double.NaN;
            source = StftAnalyzer.Analyze(samples, fs, WindowKind.Rect, size, hop);
            mesh = ChartLabAnalysis.StftMeshSnapshot(source, -120, -10); int missing = 0, low = 0, high = 0;
            if (mesh.Mesh.Rows != source.Bins || mesh.Mesh.Columns != frames || mesh.TimeFirst != source.FrameStartSeconds[0]
                || mesh.TimeLast != source.FrameStartSeconds[frames - 1] || mesh.FrequencyLast != fs / 2) random = false;
            for (int f = 0; f < frames; f++) for (int b = 0; b < source.Bins; b++)
            {
                double db = source.Db[f][b], z = mesh.Mesh.HeightAt(b, f);
                if (double.IsNaN(db)) { missing++; if (!double.IsNaN(z)) random = false; }
                else { if (db < -120) low++; if (db > -10) high++;
                    if (z != 2 * (Math.Max(-120, Math.Min(-10, db)) + 120) / 110 - 1) random = false; }
            }
            if (mesh.Unknown != missing || mesh.ClippedBelow != low || mesh.ClippedAbove != high) random = false;
        }
        Check(random, "180 varied bounded STFT meshes preserve all values, quality, extents and clipping counts");
    }
}
