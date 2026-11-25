// Optional, read-only 2D copy of a successful Signal Lab YT recipe preview.
// No capture, playback, measurement, device, or write-back path is involved.
using System;
using System.Windows;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    public partial class SignalLabWindow
    {
        private NativeTimeSnapshot _nativeRecipeSnapshot;
        private string _nativeRecipeDescription;

        // Called only after the existing product preview has completed. The input
        // arrays are the exact post-processing arrays passed to SetLineData, not
        // the mutable editor, a retained play buffer, or the drawn envelope.
        private void PublishNativeRecipe(double sampleRateHz, int viewMode, bool includeMath,
            bool seamless, SignalLabMathOp mathOp, double[] a, double[] b, double[] math)
        {
            if (_xyMode || _playing || _previewShows != "recipe") return;
            try
            {
                string[] names;
                double[][] values;
                if (b == null || viewMode == 0)
                { names = new[] { "CH A" }; values = new[] { a }; }
                else if (viewMode == 1)
                { names = new[] { "CH B" }; values = new[] { b }; }
                else if (viewMode == 2)
                { names = new[] { "MATH" }; values = new[] { math }; }
                else if (viewMode == 4 || includeMath)
                { names = new[] { "CH A", "CH B", "MATH" }; values = new[] { a, b, math }; }
                else
                { names = new[] { "CH A", "CH B" }; values = new[] { a, b }; }

                var next = new NativeTimeSnapshot(sampleRateHz, names, values, null);
                string description = "last successful YT preview (" + ViewModeLabel(b == null ? 0 : viewMode)
                    + ") · Math " + (b == null ? "n/a" : MathOpShortName(mathOp)) + " · seamless option " + (seamless ? "ON" : "OFF")
                    + " · not current edits; no auto-refresh · shared Y; Math units may differ";
                // The WPF UI thread does not yield between these assignments.
                _nativeRecipeDescription = description;
                _nativeRecipeSnapshot = next;
            }
            catch (ArgumentException)
            {
                // Out-of-range native geometry or malformed input: the existing
                // product preview still succeeds; no stale/partial snapshot.
            }
        }

        private void ShowNativeRecipePreview()
        {
            if (_playing || _xyMode || _previewShows != "recipe"
                || _nativeRecipeSnapshot == null || _nativeRecipeDescription == null)
            {
                MessageBox.Show(this,
                    "Run a successful YT recipe Preview before opening the native copy. "
                    + "It is unavailable for XY, play, recorded or loaded views, or unsupported native limits.",
                    "Native YT preview", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            try
            {
                var preview = new NativeTimePreviewWindow(_nativeRecipeSnapshot, _nativeRecipeDescription);
                preview.Owner = this;
                preview.Show();
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                MessageBox.Show(this, "Native preview unavailable: " + ex.Message
                    + " The existing chart is unchanged.", "Native YT preview", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}
