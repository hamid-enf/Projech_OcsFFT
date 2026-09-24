// =====================================================================
// ENF OcsFFT — App / Views / SendPanel.xaml.cs
// ---------------------------------------------------------------------------
// Single-line send input with HEX mode, line-ending selector and history
// navigation. Ported from serial_console/ui/widgets/send_panel.py.
// R179 (C4): the panel is also the console's transfer dock — Send file… /
// Receive file… run the XMODEM engines (Core/Xmodem.cs) over the
// service's exclusive raw tap, on a worker thread (the UI never
// freezes); the input and the buttons disable while a transfer owns the
// wire, TransferStateChanged tells MainWindow to disable the command
// panel too (nobody else may send mid-transfer).
// =====================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Signals.Decoders;
using Microsoft.Win32;

namespace Enf.OcsFFT.App.Views
{
    public partial class SendPanel : UserControl
    {
        /// <summary>Fired with (text, hexMode, lineEnding, checksum) —
        /// the owner builds and sends the payload (R161: the checksum
        /// kind the owner appends before the terminator).</summary>
        public event Action<string, bool, LineEnding, CommandChecksumKind> SendRequested;

        /// <summary>R179 (C4): true = a transfer owns the wire (the
        /// owner disables every other send path).</summary>
        public event Action<bool> TransferStateChanged;

        private IReadOnlyList<string> _entries = new string[0];
        private int _cursor = -1;
        private string _draft = "";

        private Func<SerialService> _serviceAccessor;
        private bool _transferring;
        private volatile bool _cancelTransfer;
        private SerialService _transferService;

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
        // R179 (C4): the XMODEM transfer dock
        // ------------------------------------------------------------------
        /// <summary>Late-bound service accessor (the TerminalView
        /// pattern — MainWindow owns the service).</summary>
        public void SetServiceAccessor(Func<SerialService> accessor)
        {
            _serviceAccessor = accessor;
        }

        private void OnSendFile(object sender, RoutedEventArgs e)
        {
            StartTransfer(true);
        }

        private void OnReceiveFile(object sender, RoutedEventArgs e)
        {
            StartTransfer(false);
        }

        private void OnTransferCancel(object sender, RoutedEventArgs e)
        {
            // cooperative, like the Script Lab's Stop: the engine checks
            // the flag between blocks and writes CAN CAN itself
            _cancelTransfer = true;
            TransferText.Text = "cancelling…";
        }

        private void StartTransfer(bool sending)
        {
            if (_transferring) return;
            SerialService service = _serviceAccessor != null ? _serviceAccessor() : null;
            if (service == null || !service.IsConnected)
            {
                TransferText.Text = "connect the console first";
                return;
            }
            string path;
            if (sending)
            {
                var open = new OpenFileDialog
                {
                    Title = "Send a file (XMODEM)",
                    Filter = "All files (*.*)|*.*"
                };
                if (open.ShowDialog() != true) return;
                path = open.FileName;
            }
            else
            {
                var save = new SaveFileDialog
                {
                    Title = "Receive a file (XMODEM)",
                    Filter = "All files (*.*)|*.*",
                    FileName = "received.bin"
                };
                if (save.ShowDialog() != true) return;
                path = save.FileName;
            }

            _transferring = true;
            _cancelTransfer = false;
            _transferService = service;
            SetTransferUi(true);
            TransferText.Text = sending ? "waiting for the receiver ('C')…" : "polling 'C'…";
            Action<bool> changed = TransferStateChanged;
            if (changed != null) changed(true);

            // the tap owns the RX; no TX echo (binary never renders)
            bool echoWas = service.EchoTx;
            service.EchoTx = false;
            var wire = new XmodemWire(service);
            service.InstallRawTap(wire.Feed);
            service.Announce("— XMODEM " + (sending ? "send" : "receive") + " started: "
                + Path.GetFileName(path) + " —");

            Task<XmodemResult> run = Task.Run(delegate
            {
                if (sending)
                {
                    using (FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read))
                    {
                        return Xmodem.Send(wire, input, TransferCancelled, TransferProgress);
                    }
                }
                using (FileStream output = new FileStream(path, FileMode.Create, FileAccess.Write))
                {
                    return Xmodem.Receive(wire, output, TransferCancelled, TransferProgress);
                }
            });
            run.ContinueWith(OnTransferFinished, TaskScheduler.FromCurrentSynchronizationContext());
            _transferEchoWas = echoWas;
        }

        private bool _transferEchoWas;

        private bool TransferCancelled()
        {
            return _cancelTransfer;
        }

        private void TransferProgress(long bytes, int blocks)
        {
            // the transfer thread — marshal, never touch the UI here
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_transferring)
                {
                    TransferText.Text = "▶ " + blocks + " block(s) · " + bytes + " B";
                }
            }));
        }

        private void OnTransferFinished(Task<XmodemResult> task)
        {
            SerialService service = _transferService;
            if (service != null)
            {
                service.RemoveRawTap();
                service.EchoTx = _transferEchoWas;
            }
            _transferring = false;
            SetTransferUi(false);
            Action<bool> changed = TransferStateChanged;
            if (changed != null) changed(false);
            if (task.IsFaulted)
            {
                // the engines never throw for protocol problems — a fault
                // here is a file/stream problem, reported honestly
                // (a faulted task always carries the real inner fault)
                TransferText.Text = "transfer failed";
                if (service != null)
                {
                    service.Announce("— XMODEM failed: "
                        + task.Exception.InnerException.Message + " —");
                }
                return;
            }
            XmodemResult result = task.Result;
            string mode = result.ChecksumMode ? "checksum" : "CRC";
            if (result.Status == XmodemStatus.Ok)
            {
                TransferText.Text = "XMODEM ✓ " + result.Blocks + " block(s) · "
                    + result.Bytes + " B · " + mode;
                if (service != null)
                {
                    service.Announce("— XMODEM done: " + result.Blocks + " block(s), "
                        + result.Bytes + " bytes, " + mode + " —");
                }
            }
            else if (result.Status == XmodemStatus.Cancelled)
            {
                TransferText.Text = "XMODEM ✕ cancelled";
                if (service != null)
                {
                    service.Announce("— XMODEM cancelled after " + result.Blocks
                        + " block(s) —");
                }
            }
            else
            {
                TransferText.Text = "XMODEM ✕ " + result.Status.ToString().ToLowerInvariant();
                if (service != null)
                {
                    service.Announce("— XMODEM " + result.Status.ToString().ToLowerInvariant()
                        + ": " + (result.Error ?? "") + " —");
                }
            }
        }

        private void SetTransferUi(bool active)
        {
            Input.IsEnabled = !active;
            SendButton.IsEnabled = !active;
            HistoryButton.IsEnabled = !active;
            HexCheck.IsEnabled = !active;
            EndingCombo.IsEnabled = !active;
            ChecksumCombo.IsEnabled = !active;
            SendFileButton.IsEnabled = !active;
            ReceiveFileButton.IsEnabled = !active;
            TransferCancelButton.Visibility = active
                ? Visibility.Visible : Visibility.Collapsed;
            if (!active)
            {
                TransferText.Text = "";
            }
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
