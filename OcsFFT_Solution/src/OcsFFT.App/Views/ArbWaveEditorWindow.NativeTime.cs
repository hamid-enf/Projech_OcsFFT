// Optional, read-only native copy of an Arb Editor's stored raw table. It does not
// replace the primary output-transformed chart or write anything back.
using System;
using System.Windows;
using Enf.OcsFFT.Charting.Native;

namespace Enf.OcsFFT.App.Views
{
    public partial class ArbWaveEditorWindow
    {
        private void OnNativeRawTablePreview(object sender, RoutedEventArgs e)
        {
            ChannelState channel = Active;
            if (channel.Table == null || channel.Table.Length < 2 || channel.Table.Length > NativeTrace.MaxSamples)
            {
                MessageBox.Show(this, "The native raw-table preview requires 2..8192 stored samples. "
                    + "Build or select a supported table; no samples are truncated.",
                    "Native raw preview", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            try
            {
                string side = _editingB ? "B" : "A";
                var snapshot = new NativeTimeSnapshot(channel.Fs, new[] { "RAW " + side },
                    new[] { channel.Table }, null);
                var preview = new NativeTimePreviewWindow(snapshot, "ARB EDITOR RAW TABLE",
                    "stored channel " + side + " and stored sample rate; before scale, offset, invert and range fit; "
                    + "not DAC output; no auto-refresh");
                preview.Owner = this;
                preview.Show();
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                MessageBox.Show(this, "Native raw preview unavailable: " + ex.Message
                    + " The editor and its existing charts are unchanged.",
                    "Native raw preview", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}
