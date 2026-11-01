// Actual Designer code-behind with fake generated controls, dialog and chart.
// This does not execute XAML, SciChart or real Windows/WPF.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Signals;

internal static partial class Program
{
    private static NativeChartSurface PreviewChart(NativeFilterPreviewWindow preview, out List<UIElement> all)
    {
        all = new List<UIElement>(); Collect((UIElement)preview.Content, all);
        return all.Find(e => e is NativeChartSurface) as NativeChartSurface;
    }
    private static bool SameBits(double a, double b)
    {
        return BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b);
    }
    private static void FilterDesignerPreviewUiTests()
    {
        var designer = new FilterDesignerWindow();
        var shownBefore = Window.LastShown; designer.FakePreview();
        Check(ReferenceEquals(shownBefore, Window.LastShown) && designer.HintText.Text.Contains("Compute a successful response"),
            "product preview cannot open before a successful design");
        designer.FakeCompute();
        var sourceX = designer.ResponseChart.X; var sourceY = designer.ResponseChart.Y;
        Check(sourceX != null && sourceX.Length == 257 && designer.ResponseChart.SetCount == 1
            && designer.ResponseChart.FitCount == 1 && designer.ResponseChart.AutoStickyZoom
            && ReferenceEquals(designer.ResponseZoomBar.Target, designer.ResponseChart),
            "existing product response chart, automatic fit and toolbar remain active");
        if (sourceX == null || sourceY == null) return;
        string beforePath = Path.Combine(Path.GetTempPath(), "ocsfft-preview-before-" + Guid.NewGuid().ToString("N") + ".csv");
        string afterPath = Path.Combine(Path.GetTempPath(), "ocsfft-preview-after-" + Guid.NewGuid().ToString("N") + ".csv");
        try
        {
            Microsoft.Win32.SaveFileDialog.NextResult = true; Microsoft.Win32.SaveFileDialog.NextPath = beforePath;
            designer.FakeSaveCsv(); var beforeCsv = File.ReadAllBytes(beforePath);
            designer.FsBox.Text = "1e308"; designer.FakeCompute();
            bool failedCleanly = designer.HintText.Text.Contains("Response failed:")
                && designer.HintText.Text.Contains("Previous response, CSV and native preview remain unchanged")
                && designer.ResponseChart.SetCount == 1 && designer.ResponseChart.FitCount == 1;
            Microsoft.Win32.SaveFileDialog.NextPath = afterPath; designer.FakeSaveCsv();
            var failedCsv = File.ReadAllBytes(afterPath); bool failedBytesEqual = beforeCsv.Length == failedCsv.Length;
            if (failedBytesEqual) for (int i = 0; i < beforeCsv.Length; i++) failedBytesEqual &= beforeCsv[i] == failedCsv[i];
            Check(failedCleanly && failedBytesEqual,
                "overflow in the middle of a new sweep refuses cleanly and keeps the prior chart and CSV bytes");
            designer.FsBox.Text = "48000";
            designer.CutoffBox.Text = "9000"; // editing controls is not a new computation
            designer.FakePreview();
            var first = Window.LastShown as NativeFilterPreviewWindow;
            Check(first != null && first.IsShown && ReferenceEquals(first.Owner, designer)
                && designer.ResponseChart.SetCount == 1 && designer.ResponseChart.FitCount == 1,
                "explicit native preview is a separate owned window and never replaces or refits the existing chart");
            if (first == null) return;
            List<UIElement> all; var chart = PreviewChart(first, out all);
            var refresh = FindButton(all, "Refresh snapshot");
            Check(refresh != null && refresh.IsEnabled && AnyText(all, "Refresh snapshot copies the latest successful design on request"),
                "a product preview offers explicit manual refresh and describes its source");
            if (refresh == null || chart == null) return;
            bool identical = chart != null && chart.SpectrumTrace.Count == 257;
            if (chart != null)
                for (int i = 0; i < sourceX.Length; i++) identical &= SameBits(chart.SpectrumTrace.XAt(i), sourceX[i])
                    && SameBits(chart.SpectrumTrace.YAt(i), sourceY[i]);
            Check(identical && AnyText(all, "SOURCE: FILTER DESIGNER · EXPLICIT SNAPSHOT")
                && AnyText(all, "fc 6000 Hz") && AnyText(all, "Does not update automatically"),
                "all 257 original Hz/dB values and the computed provenance are copied, not the edited controls");
            FindButton(all, "Appearance: SHOW").FakeClick();
            FindButton(all, "Grid: ON").FakeClick(); FindButton(all, "Y axis: RIGHT").FakeClick();
            Check(!chart.ShowGrid && !chart.ValueAxisOnRight && designer.ResponseChart.SetCount == 1,
                "product preview appearance changes leave the existing product chart untouched");
            Microsoft.Win32.SaveFileDialog.NextPath = afterPath; designer.FakeSaveCsv();
            var afterCsv = File.ReadAllBytes(afterPath); bool bytesEqual = beforeCsv.Length == afterCsv.Length;
            if (bytesEqual) for (int i = 0; i < beforeCsv.Length; i++) bytesEqual &= beforeCsv[i] == afterCsv[i];
            string csv = System.Text.Encoding.UTF8.GetString(beforeCsv, 3, beforeCsv.Length - 3);
            string[] rows = csv.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            bool csvMatches = beforeCsv.Length >= 3 && beforeCsv[0] == 0xef && beforeCsv[1] == 0xbb && beforeCsv[2] == 0xbf
                && rows.Length == 258 && rows[0] == "freq_hz,mag_db";
            for (int i = 0; i < sourceX.Length && csvMatches; i++)
            {
                string[] columns = rows[i + 1].Split(','); double x, y;
                csvMatches &= columns.Length == 2 && double.TryParse(columns[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                    && double.TryParse(columns[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y)
                    && SameBits(x, sourceX[i]) && SameBits(y, sourceY[i]);
            }
            Check(bytesEqual && csvMatches, "preview leaves the original BOM CSV bytes and every round-tripped value untouched");
            designer.CutoffBox.Text = "0"; designer.FakeCompute(); designer.FakePreview();
            var afterRefusal = Window.LastShown as NativeFilterPreviewWindow;
            List<UIElement> refusedItems; var refusedChart = PreviewChart(afterRefusal, out refusedItems);
            Check(!ReferenceEquals(afterRefusal, first) && SameBits(refusedChart.SpectrumTrace.YAt(32), sourceY[32])
                && AnyText(refusedItems, "fc 6000 Hz"), "a refused design still previews the last successful snapshot and description");
            designer.CutoffBox.Text = "9000"; designer.FakeCompute(); designer.FakePreview();
            var newer = Window.LastShown as NativeFilterPreviewWindow;
            List<UIElement> newerItems; var newerChart = PreviewChart(newer, out newerItems);
            Check(designer.ResponseChart.SetCount == 2 && !SameBits(newerChart.SpectrumTrace.YAt(32), sourceY[32])
                && SameBits(chart.SpectrumTrace.YAt(32), sourceY[32]) && AnyText(newerItems, "fc 9000 Hz"),
                "a later successful design opens a new snapshot without silently changing an older preview");
            var zoom = FindButton(all, "Zoom +"); zoom.FakeClick(); var retainedView = chart.Viewport;
            designer.CutoffBox.Text = "10000"; // still not computed; refresh must not read edited controls
            Microsoft.Win32.SaveFileDialog.NextPath = beforePath; designer.FakeSaveCsv(); var preRefreshCsv = File.ReadAllBytes(beforePath);
            refresh.FakeClick();
            Microsoft.Win32.SaveFileDialog.NextPath = afterPath; designer.FakeSaveCsv(); var postRefreshCsv = File.ReadAllBytes(afterPath);
            bool refreshedValues = preRefreshCsv.Length == postRefreshCsv.Length;
            if (refreshedValues) for (int i = 0; i < preRefreshCsv.Length; i++) refreshedValues &= preRefreshCsv[i] == postRefreshCsv[i];
            for (int i = 0; i < 257; i++) refreshedValues &= SameBits(chart.SpectrumTrace.XAt(i), designer.ResponseChart.X[i])
                && SameBits(chart.SpectrumTrace.YAt(i), designer.ResponseChart.Y[i]);
            Check(refreshedValues && AnyText(all, "fc 9000 Hz") && !AnyText(all, "fc 10000 Hz")
                && AnyText(all, "Latest successful design copied by request") && AnyText(all, "custom view retained")
                && Near(chart.Viewport.XMin, retainedView.XMin) && Near(chart.Viewport.XMax, retainedView.XMax)
                && Near(chart.Viewport.YMin, retainedView.YMin) && Near(chart.Viewport.YMax, retainedView.YMax)
                && designer.ResponseChart.SetCount == 2 && SameBits(refusedChart.SpectrumTrace.YAt(32), sourceY[32]),
                "manual refresh copies all computed values, preserves a compatible view and leaves CSV and other previews alone");
            designer.FsBox.Text = "4000000000"; designer.FakeCompute(); shownBefore = Window.LastShown; designer.FakePreview();
            Check(ReferenceEquals(shownBefore, Window.LastShown) && designer.HintText.Text.Contains("Native preview unavailable")
                && designer.HintText.Text.Contains("original chart and CSV are unchanged") && designer.ResponseChart.SetCount == 3,
                "unsupported native coordinate limits are refused without changing the product result or CSV path");
            var oldTrace = chart.SpectrumTrace; var oldView = chart.Viewport;
            Microsoft.Win32.SaveFileDialog.NextPath = beforePath; designer.FakeSaveCsv(); preRefreshCsv = File.ReadAllBytes(beforePath);
            refresh.FakeClick();
            Microsoft.Win32.SaveFileDialog.NextPath = afterPath; designer.FakeSaveCsv(); postRefreshCsv = File.ReadAllBytes(afterPath);
            bool failedCsvEqual = preRefreshCsv.Length == postRefreshCsv.Length;
            if (failedCsvEqual) for (int i = 0; i < preRefreshCsv.Length; i++) failedCsvEqual &= preRefreshCsv[i] == postRefreshCsv[i];
            Check(failedCsvEqual && ReferenceEquals(oldTrace, chart.SpectrumTrace) && Near(chart.Viewport.XMin, oldView.XMin)
                && Near(chart.Viewport.XMax, oldView.XMax) && AnyText(all, "fc 9000 Hz")
                && AnyText(all, "Refresh refused; previous snapshot remains"),
                "unsupported refresh keeps old data, view and provenance while preserving product CSV");
            FindButton(all, "Pan ←").FakeClick();
            Check(AnyText(all, "Refresh refused; previous snapshot remains"), "refresh failure remains visible after navigation");
            designer.FsBox.Text = "48000"; designer.FakeCompute(); refresh.FakeClick();
            Check(AnyText(all, "fc 10000 Hz") && !AnyText(all, "Refresh refused")
                && AnyText(all, "Latest successful design copied by request"),
                "successful manual refresh clears a prior refusal and names the latest successful design");
            var secondRefresh = FindButton(refusedItems, "Refresh snapshot"); first.FakeClose();
            Check(!first.IsShown && !refresh.IsEnabled && secondRefresh != null && secondRefresh.IsEnabled,
                "closing one preview disconnects its refresh without disconnecting another window");
            secondRefresh.FakeClick();
            Check(AnyText(refusedItems, "fc 10000 Hz") && SameBits(refusedChart.SpectrumTrace.YAt(32), designer.ResponseChart.Y[32]),
                "a second open preview refreshes independently after the first is closed");
            shownBefore = Window.LastShown;
            Window.RejectNextShow = true; designer.FakePreview();
            Check(ReferenceEquals(shownBefore, Window.LastShown) && designer.HintText.Text.Contains("Native preview unavailable")
                && designer.ResponseChart.SetCount == 4, "window-show refusal is contained without changing the product chart");
        }
        finally
        {
            Microsoft.Win32.SaveFileDialog.NextPath = null; Microsoft.Win32.SaveFileDialog.NextResult = null;
            if (File.Exists(beforePath)) File.Delete(beforePath);
            if (File.Exists(afterPath)) File.Delete(afterPath);
        }
    }
    private static void FilterDesignerAtomicUiTests()
    {
        bool originalValues = true;
        for (int mode = 0; mode < 4; mode++)
        {
            var designer = new FilterDesignerWindow(); designer.ModeCombo.SelectedIndex = mode; designer.FakeCompute();
            double[] taps = mode <= 1 ? (mode == 0
                ? FirDesign.LowPass(101, 6000, 48000, WindowKind.Hamming)
                : FirDesign.HighPass(101, 6000, 48000, WindowKind.Hamming)) : null;
            double[] biquad = mode > 1 ? (mode == 2
                ? BiquadDesign.LowPass(6000, 48000, .7071)
                : BiquadDesign.HighPass(6000, 48000, .7071)) : null;
            originalValues &= designer.ResponseChart.X != null && designer.ResponseChart.Y != null
                && designer.ResponseChart.X.Length == 257 && designer.ResponseChart.Y.Length == 257;
            if (designer.ResponseChart.X == null || designer.ResponseChart.Y == null) continue;
            for (int i = 0; i < 257; i++)
            {
                double hz = 48000.0 / 2.0 * i / 256.0;
                double expected = taps != null ? FirDesign.MagnitudeDb(taps, 48000, hz)
                    : BiquadDesign.MagnitudeDb(biquad, 48000, hz);
                originalValues &= SameBits(designer.ResponseChart.X[i], hz) && SameBits(designer.ResponseChart.Y[i], expected);
            }
        }
        Check(originalValues, "all 1028 original FIR and biquad sweep values match the Core evaluators bit-for-bit");
        var empty = new FilterDesignerWindow(); empty.FsBox.Text = "1e308"; empty.FakeCompute();
        var previous = Window.LastShown; empty.FakePreview();
        Check(empty.ResponseChart.X == null && empty.ResponseChart.SetCount == 0
            && ReferenceEquals(previous, Window.LastShown) && empty.HintText.Text.Contains("Compute a successful response"),
            "a failed first sweep cannot publish a partial chart or a preview");
    }

}
