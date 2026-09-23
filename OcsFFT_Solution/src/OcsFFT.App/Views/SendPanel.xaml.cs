// =====================================================================
// ENF OcsFFT — App / Views / SendPanel.xaml.cs
// ---------------------------------------------------------------------------
// Single-line send input with HEX mode, line-ending selector and history
// navigation. Ported from serial_console/ui/widgets/send_panel.py.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Signals.Decoders;

namespace Enf.OcsFFT.App.Views
{
    public partial class SendPanel : UserControl
    {
        /// <summary>Fired with (text, hexMode, lineEnding, checksum) —
        /// the owner builds and sends the payload (R161: the checksum
        /// kind the owner appends before the terminator).</summary>
        public event Action<string, bool, LineEnding, CommandChecksumKind> SendRequested;

        private IReadOnlyList<string> _entries = new string[0];
        private int _cursor = -1;
        private string _draft = "";

        public SendPanel()
        {
            InitializeComponent();

            EndingCombo.Items.Add(LineEnding.None.Label());
            EndingCombo.Items.Add(LineEnding.Lf.Label());
            EndingCombo.Items.Add(LineEnding.Cr.Label());
            EndingCombo.Items.Add(LineEnding.CrLf.Label());
            EndingCombo.SelectedIndex = 1;

            ChecksumCombo.Items.Add("None");
            ChecksumCombo.Items.Add("Sum-8");
            ChecksumCombo.Items.Add("XOR-8");
            ChecksumCombo.Items.Add("CRC-16");
            ChecksumCombo.SelectedIndex = 0;
        }

        public void SetHistoryEntries(IReadOnlyList<string> entries)
        {
            _entries = entries ?? new string[0];
            _cursor = -1;
        }

        public LineEnding SelectedLineEnding
        {
            get
            {
                string label = Convert.ToString(EndingCombo.SelectedItem ?? "");
                foreach (LineEnding ending in new[] { LineEnding.None, LineEnding.Lf, LineEnding.Cr, LineEnding.CrLf })
                {
                    if (ending.Label() == label) return ending;
                }
                return LineEnding.Lf;
            }
        }

        /// <summary>R161: the selected console checksum kind.</summary>
        public CommandChecksumKind SelectedChecksumKind
        {
            get
            {
                string label = Convert.ToString(ChecksumCombo.SelectedItem ?? "");
                if (label == "Sum-8") return CommandChecksumKind.Sum8;
                if (label == "XOR-8") return CommandChecksumKind.Xor8;
                if (label == "CRC-16") return CommandChecksumKind.Crc16;
                return CommandChecksumKind.None;
            }
        }

        public void SetLineEnding(LineEnding ending)
        {
            for (int i = 0; i < EndingCombo.Items.Count; i++)
            {
                if (Convert.ToString(EndingCombo.Items[i]) == ending.Label())
                {
                    EndingCombo.SelectedIndex = i;
                    return;
                }
            }
        }

        /// <summary>Brief visual confirmation that a send went out.</summary>
        public void FlashSent()
        {
            Brush original = SendButton.Background;
            SendButton.Background = (Brush)FindResource("Brush.Success");
            var timer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(160)
            };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                SendButton.Background = original;
                SendButton.Style = (Style)FindResource("PrimaryButton");
                SendButton.InvalidateVisual();
            };
            timer.Start();
        }

        // ------------------------------------------------------------------
        private void OnSendClick(object sender, RoutedEventArgs e)
        {
            FireSend();
        }

        private void OnInputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                {
                    Input.AppendText(Environment.NewLine);
                    Input.CaretIndex = Input.Text.Length;
                }
                else
                {
                    FireSend();
                }
            }
            else if (e.Key == Key.Up)
            {
                e.Handled = true;
                NavigateHistory(-1);
            }
            else if (e.Key == Key.Down)
            {
                e.Handled = true;
                NavigateHistory(1);
            }
        }

        private void FireSend()
        {
            string text = Input.Text;
            if (text.Length == 0 && SelectedLineEnding == LineEnding.None) return;

            Action<string, bool, LineEnding, CommandChecksumKind> handler = SendRequested;
            if (handler != null)
            {
                handler(text, HexCheck.IsChecked == true, SelectedLineEnding, SelectedChecksumKind);
            }
            // Clear on send; history keeps the content.
            _draft = "";
            _cursor = -1;
            Input.Text = "";
        }

        private void NavigateHistory(int direction)
        {
            if (_entries == null || _entries.Count == 0) return;

            if (direction < 0)
            {
                if (_cursor < 0)
                {
                    _draft = Input.Text;
                    _cursor = 0;
                }
                else if (_cursor < _entries.Count - 1)
                {
                    _cursor++;
                }
                Input.Text = _entries[_cursor];
            }
            else
            {
                if (_cursor < 0) return;
                _cursor--;
                Input.Text = _cursor < 0 ? _draft : _entries[_cursor];
            }
            Input.CaretIndex = Input.Text.Length;
        }

        // ------------------------------------------------------------------
        private void OnHistoryClick(object sender, RoutedEventArgs e)
        {
            var menu = new ContextMenu();
            if (_entries == null || _entries.Count == 0)
            {
                var empty = new MenuItem { Header = "(no history yet)", IsEnabled = false };
                menu.Items.Add(empty);
            }
            else
            {
                int shown = 0;
                foreach (string entry in _entries)
                {
                    if (shown >= 25) break;
                    string text = entry;
                    var item = new MenuItem
                    {
                        Header = text.Length > 60 ? text.Substring(0, 60) + "…" : text,
                        Tag = text
                    };
                    item.Click += OnHistoryItemClick;
                    menu.Items.Add(item);
                    shown++;
                }
            }
            menu.PlacementTarget = HistoryButton;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
            menu.IsOpen = true;
        }

        private void OnHistoryItemClick(object sender, RoutedEventArgs e)
        {
            var item = (MenuItem)sender;
            Input.Text = item.Tag as string ?? "";
            Input.CaretIndex = Input.Text.Length;
            Input.Focus();
        }
    }
}
