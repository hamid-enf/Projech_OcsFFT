// =====================================================================
// ENF OcsFFT — App / Views / ConnectionBar.xaml.cs
// ---------------------------------------------------------------------------
// Port/baud/format picker + Connect button. Port descriptions are filled by
// the owner (WMI enumeration happens on a background thread).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Transport;

namespace Enf.OcsFFT.App.Views
{
    public partial class ConnectionBar : UserControl
    {
        /// <summary>Fired with true to connect, false to disconnect.</summary>
        public event Action<bool> ConnectRequested;

        public event Action RefreshRequested;

        private readonly List<PortInfo> _ports = new List<PortInfo>();
        private bool _connected;

        public ConnectionBar()
        {
            InitializeComponent();

            foreach (int baud in BaudRates.Common)
            {
                BaudCombo.Items.Add(baud.ToString(CultureInfo.InvariantCulture));
            }
            /* R695 (LA audit M-2): default to the baud this project's board
             * is actually built for, not to the generic 115200. The .ioc
             * sets USART1 to 1000000; defaulting below it quietly capped
             * the logic analyzer's poll leg at ~7.9 MS/s, under two of the
             * sample-rate presets the UI itself offers. */
            BaudCombo.SelectedItem =
                BaudRates.DeviceDefault.ToString(CultureInfo.InvariantCulture);

            DataBitsCombo.Items.Add("5");
            DataBitsCombo.Items.Add("6");
            DataBitsCombo.Items.Add("7");
            DataBitsCombo.Items.Add("8");
            DataBitsCombo.SelectedItem = "8";

            foreach (string label in new[]
            {
                ParityMode.None.Label(), ParityMode.Even.Label(), ParityMode.Odd.Label(),
                ParityMode.Mark.Label(), ParityMode.Space.Label()
            })
            {
                ParityCombo.Items.Add(label);
            }
            ParityCombo.SelectedIndex = 0;

            StopBitsCombo.Items.Add(StopBitsMode.One.Label());
            StopBitsCombo.Items.Add(StopBitsMode.OnePointFive.Label());
            StopBitsCombo.Items.Add(StopBitsMode.Two.Label());
            StopBitsCombo.SelectedIndex = 0;

            foreach (string label in new[]
            {
                FlowControlMode.None.Label(), FlowControlMode.RtsCts.Label(),
                FlowControlMode.XonXoff.Label()
            })
            {
                FlowCombo.Items.Add(label);
            }
            FlowCombo.SelectedIndex = 0;
        }

        // ------------------------------------------------------------------
        public void Initialize(SerialSettings settings)
        {
            if (settings == null) return;

            BaudCombo.Text = settings.BaudRate.ToString(CultureInfo.InvariantCulture);
            DataBitsCombo.SelectedItem = settings.DataBits.Numeric().ToString(CultureInfo.InvariantCulture);
            SelectByLabel(ParityCombo, settings.Parity.Label());
            SelectByLabel(StopBitsCombo, settings.StopBits.Label());
            SelectByLabel(FlowCombo, settings.FlowControl.Label());
            DtrCheck.IsChecked = settings.Dtr;
            RtsCheck.IsChecked = settings.Rts;
        }

        /// <summary>Populate the port combo preserving/restore the selection.</summary>
        public void PopulatePorts(List<PortInfo> ports)
        {
            _ports.Clear();
            if (ports != null) _ports.AddRange(ports);

            string previous = SelectedPort;
            string previousText = PortCombo.Text;

            PortCombo.Items.Clear();
            foreach (PortInfo port in _ports)
            {
                PortCombo.Items.Add(port.DisplayName);
            }

            // Re-select the same port when it survived the refresh.
            int index = -1;
            if (previous != null)
            {
                index = FindPortIndex(previous);
            }
            if (index < 0 && previousText != null)
            {
                index = FindPortIndex(previousText);
            }
            if (index >= 0)
            {
                PortCombo.SelectedIndex = index;
            }
            else if (PortCombo.Items.Count > 0)
            {
                PortCombo.SelectedIndex = 0;
            }
        }

        private int FindPortIndex(string nameOrDisplay)
        {
            if (string.IsNullOrEmpty(nameOrDisplay)) return -1;
            for (int i = 0; i < _ports.Count; i++)
            {
                if (string.Equals(_ports[i].DisplayName, nameOrDisplay, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(_ports[i].Name, nameOrDisplay, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>The selected port name ("COM7"), or the raw text if custom.</summary>
        public string SelectedPort
        {
            get
            {
                int index = PortCombo.SelectedIndex;
                if (index >= 0 && index < _ports.Count)
                {
                    return _ports[index].Name;
                }
                string text = PortCombo.Text ?? "";
                int dash = text.IndexOf(" — ", StringComparison.Ordinal);
                return dash > 0 ? text.Substring(0, dash).Trim() : text.Trim();
            }
        }

        /// <summary>Current UI state as settings (does not mutate the config).</summary>
        public SerialSettings GetSettings()
        {
            var settings = new SerialSettings
            {
                Port = SelectedPort,
                BaudRate = ParseBaud(BaudCombo.Text),
                DataBits = ParseDataBits(),
                Parity = ParityFromSelection(),
                StopBits = StopBitsFromSelection(),
                FlowControl = FlowFromSelection(),
                Dtr = DtrCheck.IsChecked == true,
                Rts = RtsCheck.IsChecked == true
            };
            return settings;
        }

        public void SetRefreshing(bool refreshing)
        {
            RefreshButton.IsEnabled = !refreshing;
            RefreshButton.Content = refreshing ? "…" : "⟳";
        }

        public void SetConnected(bool connected)
        {
            _connected = connected;
            ConnectButton.Content = connected ? "Disconnect" : "Connect";
            ConnectButton.Style = (Style)FindResource(connected ? "DangerButton" : "PrimaryButton");

            // Format settings cannot change while the port is open.
            PortCombo.IsEnabled = !connected;
            BaudCombo.IsEnabled = !connected;
            DataBitsCombo.IsEnabled = !connected;
            ParityCombo.IsEnabled = !connected;
            StopBitsCombo.IsEnabled = !connected;
            FlowCombo.IsEnabled = !connected;
        }

        /// <summary>Programmatic toggle used by the Ctrl+D shortcut.</summary>
        public void RequestToggleConnect()
        {
            OnConnectClick(this, null);
        }

        // ------------------------------------------------------------------
        private void OnConnectClick(object sender, RoutedEventArgs e)
        {
            bool want = !_connected;
            if (want && string.IsNullOrEmpty(SelectedPort))
            {
                MessageBox.Show(Window.GetWindow(this),
                    "No serial port selected. Refresh the list and pick a port first.",
                    "Connect", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            Action<bool> handler = ConnectRequested;
            if (handler != null) handler(want);
        }

        private void OnRefreshClick(object sender, RoutedEventArgs e)
        {
            Action handler = RefreshRequested;
            if (handler != null) handler();
        }

        // ------------------------------------------------------------------
        private static void SelectByLabel(ComboBox combo, string label)
        {
            for (int i = 0; i < combo.Items.Count; i++)
            {
                if (string.Equals(Convert.ToString(combo.Items[i]), label, StringComparison.Ordinal))
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
            combo.SelectedIndex = 0;
        }

        private static int ParseBaud(string text)
        {
            int baud;
            if (int.TryParse((text ?? "").Trim().Replace(",", ""),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out baud))
            {
                return BaudRates.Clamp(baud);
            }
            /* R695: unparseable text falls back to the board's own rate for
             * the same reason the combo does. */
            return BaudRates.DeviceDefault;
        }

        private DataBitsMode ParseDataBits()
        {
            int bits;
            if (int.TryParse(Convert.ToString(DataBitsCombo.SelectedItem ?? "8"), out bits))
            {
                switch (bits)
                {
                    case 5: return DataBitsMode.Five;
                    case 6: return DataBitsMode.Six;
                    case 7: return DataBitsMode.Seven;
                    default: return DataBitsMode.Eight;
                }
            }
            return DataBitsMode.Eight;
        }

        private ParityMode ParityFromSelection()
        {
            string label = Convert.ToString(ParityCombo.SelectedItem ?? "");
            foreach (ParityMode mode in new[] { ParityMode.None, ParityMode.Even, ParityMode.Odd, ParityMode.Mark, ParityMode.Space })
            {
                if (mode.Label() == label) return mode;
            }
            return ParityMode.None;
        }

        private StopBitsMode StopBitsFromSelection()
        {
            string label = Convert.ToString(StopBitsCombo.SelectedItem ?? "");
            foreach (StopBitsMode mode in new[] { StopBitsMode.One, StopBitsMode.OnePointFive, StopBitsMode.Two })
            {
                if (mode.Label() == label) return mode;
            }
            return StopBitsMode.One;
        }

        private FlowControlMode FlowFromSelection()
        {
            string label = Convert.ToString(FlowCombo.SelectedItem ?? "");
            foreach (FlowControlMode mode in new[] { FlowControlMode.None, FlowControlMode.RtsCts, FlowControlMode.XonXoff })
            {
                if (mode.Label() == label) return mode;
            }
            return FlowControlMode.None;
        }
    }
}
