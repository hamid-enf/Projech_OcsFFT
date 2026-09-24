// R181 (the free-SKU polish): the keyboard-first operation map. One
// honest place listing every shortcut — the scope's Space/S/A set, the
// LA's Space/D/F set, the terminal's menu gestures. Every window-level
// bare-key handler ships with the text-entry focus guard (a focused
// box owns its keys); the map documents what the keys do, the static
// guard #50 keeps the discipline honest.

using System.Windows;
using System.Windows.Controls;

namespace Enf.OcsFFT.App.Dialogs
{
    public partial class KeyboardMapWindow : Window
    {
        // surface, keys, action — the single source for the rows below
        private static readonly string[][] Map =
        {
            new[] { "Console", "Ctrl+D", "Connect / disconnect" },
            new[] { "Console", "Ctrl+R", "Refresh ports" },
            new[] { "Console", "Ctrl+L", "Clear terminal" },
            new[] { "Console", "Ctrl+S", "Save session as TXT" },
            new[] { "Console", "Ctrl+Shift+S", "Stop all auto-repeats" },
            new[] { "Oscilloscope", "Space", "Run / Stop" },
            new[] { "Oscilloscope", "S", "Single (triggered one-shot)" },
            new[] { "Oscilloscope", "A", "Auto-set" },
            new[] { "Oscilloscope", "⤢", "Detach the waveform to a second monitor (close it to redock)" },
            new[] { "Logic Analyzer", "Space", "Capture" },
            new[] { "Logic Analyzer", "D", "Decode" },
            new[] { "Logic Analyzer", "F", "Focus the pattern search (Enter cycles the matches)" },
            new[] { "Logic Analyzer", "⤢", "Detach the lanes to a second monitor (close it to redock)" },
            new[] { "FFT Analyzer", "⤢", "Detach the waveform to a second monitor (close it to redock)" },
            new[] { "Test Sequences", "Ctrl+Enter", "Run the sequence" },
        };

        public KeyboardMapWindow()
        {
            InitializeComponent();
            string lastSurface = null;
            foreach (string[] row in Map)
            {
                if (row[0] != lastSurface)
                {
                    lastSurface = row[0];
                    var header = new TextBlock
                    {
                        Text = row[0],
                        FontWeight = FontWeights.Bold,
                        Margin = new Thickness(0, 12, 0, 4),
                        Foreground = (System.Windows.Media.Brush)FindResource("Brush.Accent")
                    };
                    Rows.Children.Add(header);
                }
                var line = new StackPanel { Orientation = Orientation.Horizontal };
                var keys = new TextBlock
                {
                    Text = row[1],
                    Width = 130,
                    FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                    Foreground = (System.Windows.Media.Brush)FindResource("Brush.TextDim")
                };
                var action = new TextBlock
                {
                    Text = row[2],
                    TextWrapping = TextWrapping.Wrap
                };
                line.Children.Add(keys);
                line.Children.Add(action);
                Rows.Children.Add(line);
            }
        }

        private void OnClose(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
