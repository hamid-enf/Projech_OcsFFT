// Test-only stand-in for the Arb Editor XAML and unrelated editor body.
// The native-preview handler itself is the linked product partial, not a copy.
using System.Windows;

namespace Enf.OcsFFT.App.Views
{
    public partial class ArbWaveEditorWindow : Window
    {
        private sealed class ChannelState
        {
            public double[] Table;
            public double Fs;
        }
        private readonly ChannelState _a = new ChannelState();
        private readonly ChannelState _b = new ChannelState();
        private bool _editingB;
        private ChannelState Active { get { return _editingB ? _b : _a; } }
        internal void FakeSet(bool channelB, double[] table, double fs)
        {
            _editingB = channelB;
            Active.Table = table;
            Active.Fs = fs;
        }
        internal void FakeNativeRaw() { OnNativeRawTablePreview(this, new RoutedEventArgs()); }
    }
}
