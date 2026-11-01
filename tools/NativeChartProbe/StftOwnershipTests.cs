// Independent checks of explicit Lab-versus-product STFT ownership.
using System;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Fft;

internal static partial class Program
{
    private static void StftOwnershipTests()
    {
        var source = ChartLabAnalysis.CalculatedPagedStftFixture(256, false);
        var page = ChartLabAnalysis.StftSnapshotPage(source, 0, 128, 0, 129);
        LabStftOwnershipComparison compare;
        bool ok = ChartLabAnalysis.TryComparePagedStftCell(source, page, 0, 0, 1, 10, out compare);
        Check(ok && compare.LabFrame == 10 && compare.LabBin == 1 && compare.ProductFrame == 10
            && compare.ProductBin == 0 && compare.Frequency == 140.625
            && compare.LabDb == source.Db[10][1] && compare.ProductDb == source.Db[10][0],
            "140.625 Hz correctly exposes Lab bin 1 versus product floor bin 0");
        ok = ChartLabAnalysis.TryComparePagedStftCell(source, page, 0, 0, 0, 10, out compare);
        Check(ok && compare.LabBin == 0 && compare.ProductBin == 0, "DC edge can legitimately share ownership");
        ok = ChartLabAnalysis.TryComparePagedStftCell(source, page, 0, 0, 128, 10, out compare);
        Check(ok && compare.LabBin == 128 && compare.ProductBin == 127 && compare.Frequency < 24000,
            "Nyquist edge compares the disclosed interior point, not an invented bin centre");
        source = ChartLabAnalysis.CalculatedPagedStftFixture(1024, false);
        page = ChartLabAnalysis.StftSnapshotPage(source, 0, source.FrameCount, 129, 129);
        ok = ChartLabAnalysis.TryComparePagedStftCell(source, page, 0, 129, 0, 3, out compare);
        Check(ok && compare.LabFrame == 3 && compare.LabBin == 129 && compare.ProductBin == 128,
            "frequency-page offset maps selected cell to original source bin");
        source = ChartLabAnalysis.CalculatedPagedStftFixture(256, true);
        page = ChartLabAnalysis.StftSnapshotPage(source, 128, 4, 0, 129);
        ok = ChartLabAnalysis.TryComparePagedStftCell(source, page, 128, 0, 1, 0, out compare);
        Check(ok && compare.LabFrame == 128 && compare.ProductFrame == 128
            && double.IsNaN(compare.LabDb) && double.IsNaN(compare.ProductDb),
            "time-page offset and invalid input preserve UNKNOWN in both ownership readings");
        source = ChartLabAnalysis.CalculatedPagedStftFixture(256, false); source.InvalidAmplitudeCells = 1;
        page = ChartLabAnalysis.StftSnapshotPage(source, 0, 128, 0, 129);
        ok = ChartLabAnalysis.TryComparePagedStftCell(source, page, 0, 0, 1, 10, out compare);
        Check(ok && double.IsNaN(compare.LabDb) && double.IsNaN(compare.ProductDb),
            "unlocated invalid-amplitude count masks both readings, including a product floor");
        source.InvalidAmplitudeCells = 0;
        Check(!ChartLabAnalysis.TryComparePagedStftCell(source, page, 0, 0, 1, 10, out compare)
            && !ChartLabAnalysis.TryComparePagedStftCell(null, page, 0, 0, 1, 10, out compare)
            && !ChartLabAnalysis.TryComparePagedStftCell(source, page, 0, 0, -1, 10, out compare),
            "stale, unrelated and out-of-range comparison contexts are refused");
        page = ChartLabAnalysis.StftSnapshotPage(source, 0, 128, 0, 129);
        bool all = true;
        for (int row = 0; row < 129; row++) for (int col = 0; col < 128; col += 17)
        {
            if (!ChartLabAnalysis.TryComparePagedStftCell(source, page, 0, 0, row, col, out compare)) { all = false; continue; }
            int expectedBin = row == 0 ? 0 : row - 1;
            all &= compare.LabFrame == col && compare.LabBin == row && compare.ProductFrame == col
                && compare.ProductBin == expectedBin && compare.ProductDb == source.Db[col][expectedBin];
        }
        Check(all, "1032 representative probes agree with independent bin and frame indices");
    }
}
