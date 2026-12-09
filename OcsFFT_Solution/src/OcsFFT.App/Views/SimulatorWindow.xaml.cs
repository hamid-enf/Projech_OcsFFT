// =====================================================================
// ENF OcsFFT — App / Views / SimulatorWindow.xaml.cs
// ---------------------------------------------------------------------------
// R286 — THE DIAL FOR THE SIMULATED BOARD.
//
// His idea: below 10 MS/s the bench has hardware and the log is the truth. Above
// it there is no board, no 30 MS/s ADC and no 100BASE-T link that could carry 740
// Mbit/s —
// so the ENF board and its Ethernet are played by SimulatedEnfBoard, and the
// scope connects to THAT through its ordinary session.
//
// This window is only the dial: pick a rate, a channel count and a width, press
// Start, and the session publishes a simulated board. Everything downstream —
// Oscilloscope, FFT, console, the STOP accounting — behaves exactly as it does
// against the real board, because it is the real session.
//
// WHY THE RATE LIST RUNS TO 100 MS/s:
// He asked for "10 MS/s or 100 MS/s, three channels", and the list now reaches
// it. The board's own ADC ceiling is 6.0 MS/s per channel, so everything above
// 10 MS/s exists only because of this window.
//
// THE COST IS STATED ON SCREEN, NOT BURIED HERE. 100 MS/s x 3 channels x 8 bit
// is 300,000,000 B/s of payload — about 2.4 Gbit/s, i.e. a 10 Gigabit link, not
// a Gigabit one. The number is printed next to the dial every time it is read,
// because a rate that no link could carry is still a legitimate SOFTWARE test
// and is not a legitimate claim about hardware. See SimulatedEnfSignalOptions:
// the announced budget is a named claim, and the STOP line repeats it.
// =====================================================================

using System;
using System.Globalization;
using System.Windows;

namespace Enf.OcsFFT.App.Views
{
    public partial class SimulatorWindow : Window
    {
        // The rates the instrument offers, in samples per second per channel.
        // 10 M is the last rate the bench can check against a real board, which
        // is why it is marked; everything above it exists because of this window.
        private static readonly uint[] Rates =
        {
            1000000u, 2500000u,
            10000000u,
            12500000u, 16000000u, 20000000u, 25000000u, 30000000u,
            50000000u, 100000000u
        };

        public SimulatorWindow()
        {
            InitializeComponent();
            foreach (uint rate in Rates)
            {
                RateBox.Items.Add(RateLabel(rate));
            }
            // Default 30 MS/s, not 100: it is the highest rate a NEXT-generation
            // Gigabit link could still carry (2.46 Gbit/s at 100 is a 10GbE
            // question), so the first number the user sees is one whose cost is
            // a hardware upgrade rather than a fantasy.
            RateBox.SelectedIndex = Rates.Length - 2;
            ChannelsBox.Items.Add("1 channel");
            ChannelsBox.Items.Add("2 channels");
            ChannelsBox.Items.Add("3 channels");
            ChannelsBox.SelectedIndex = 2;
            WidthBox.Items.Add("8-bit RAW (the bench's 3.08 B/sample)");
            WidthBox.Items.Add("16-bit RAW (6.16 B/sample)");
            WidthBox.SelectedIndex = 0;
            // The cost line must follow the dial, not the last run: a stale
            // "wire ~0.74 Gbit/s" next to a 100 MS/s selection would be a lie the
            // user has no way to notice.
            RateBox.SelectionChanged += delegate { if (IsLoaded) UpdateLiveNumbers(); };
            ChannelsBox.SelectionChanged += delegate { if (IsLoaded) UpdateLiveNumbers(); };
            WidthBox.SelectionChanged += delegate { if (IsLoaded) UpdateLiveNumbers(); };
            RefreshState("idle");
        }

        private static string RateLabel(uint rate)
        {
            string text = (rate / 1000000.0).ToString(rate % 1000000u == 0u ? "0" : "0.###",
                CultureInfo.InvariantCulture) + " MS/s";
            if (rate == 10000000u) text += "  — the fastest rate with real hardware";
            return text;
        }

        private uint SelectedRate
        {
            get
            {
                int i = RateBox.SelectedIndex;
                return (i < 0 || i >= Rates.Length) ? 30000000u : Rates[i];
            }
        }

        private int SelectedChannels
        {
            get { return Math.Max(1, ChannelsBox.SelectedIndex + 1); }
        }

        private int SelectedBits
        {
            get { return WidthBox.SelectedIndex == 1 ? 16 : 8; }
        }

        private void OnStartSimulation(object sender, RoutedEventArgs e)
        {
            uint rate = SelectedRate;
            int channels = SelectedChannels;
            int bits = SelectedBits;
            try
            {
                var signal = new Enf.OcsFFT.Transport.SimulatedEnfSignalOptions
                {
                    RateHz = rate,
                    ChannelCount = channels
                };
                Services.BoardSession.OpenSimulated(signal, bits);

                // State the load in the log in the units that decide it. A rate
                // alone says nothing about whether a link could carry it; bytes
                // per second and bits per second do, and they are what the next
                // hardware round (Gigabit, USB 3) has to answer to.
                double bytesPerSample = channels * (bits == 8 ? 1.0 : 2.0);
                double payloadBytesPerSecond = rate * bytesPerSample;
                double wireBitsPerSecond = payloadBytesPerSecond * 1.04 * 8.0;  // ~4% framing
                Enf.OcsFFT.Core.Log.Info(
                    "SIM: " + (rate / 1000000.0).ToString("0.###", CultureInfo.InvariantCulture)
                    + " MS/s x " + channels + " ch x " + bits + "-bit = "
                    + (payloadBytesPerSecond / 1e6).ToString("0.00", CultureInfo.InvariantCulture)
                    + " MB/s payload, ~"
                    + (wireBitsPerSecond / 1e6).ToString("0.0", CultureInfo.InvariantCulture)
                    + " Mbit/s on the wire (100BASE-T ends at ~95 Mbit/s; this run is a"
                    + " software-architecture test, not a link claim)");
                RefreshState("streaming " + (rate / 1000000.0).ToString("0.###", CultureInfo.InvariantCulture) + " MS/s");
                UpdateLiveNumbers();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "The simulated session could not start:\r\n" + ex.Message,
                    "Simulated ENF board", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnStopSimulation(object sender, RoutedEventArgs e)
        {
            try { Services.BoardSession.CloseSimulated(); }
            catch (Exception ex) { Enf.OcsFFT.Core.Log.Warn("SIM: close failed: " + ex.Message); }
            RefreshState("idle");
        }

        private void OnRefreshNumbers(object sender, RoutedEventArgs e)
        {
            UpdateLiveNumbers();
        }

        /// <summary>The simulator's own counters, printed beside the pipeline's.
        /// Two independent counts of the same traffic is the only way a
        /// simulated run can catch a pipeline that is quietly losing samples:
        /// if the simulator emitted N and the store ingested M &lt; N, the
        /// difference is the pipeline, not the link.</summary>
        private void UpdateLiveNumbers()
        {
            var board = Services.BoardSession.SimulatedBoard;
            if (board == null)
            {
                NumbersText.Text = "no simulated session — press Start";
                // The DIAL's own cost is still readable: it follows the
                // selection, not the run, so the number the user is deciding
                // against is never blank.
                CapacityText.Text = DescribeDialCost();
                return;
            }
            double seconds = board.ElapsedSeconds;
            long samples = board.EmittedSamples;
            long windows = board.WindowsSent;
            long bytes = board.BytesSent;
            double achieved = seconds > 0.0005 ? samples / seconds : 0.0;
            var lines = new System.Text.StringBuilder();
            lines.Append("windows ").Append(windows.ToString("N0", CultureInfo.InvariantCulture));
            lines.Append("   bytes ").Append(bytes.ToString("N0", CultureInfo.InvariantCulture));
            lines.Append("   samples/ch ").Append(samples.ToString("N0", CultureInfo.InvariantCulture));
            lines.Append("\r\nelapsed ").Append(seconds.ToString("0.000", CultureInfo.InvariantCulture));
            lines.Append(" s   achieved ").Append((achieved / 1e6).ToString("0.000", CultureInfo.InvariantCulture));
            lines.Append(" MS/s   last burst ").Append(board.LastEmitBurstMs.ToString("0.00", CultureInfo.InvariantCulture)).Append(" ms");
            NumbersText.Text = lines.ToString();

            CapacityText.Text = DescribeDialCost();
        }

        /// <summary>The datagram geometry and wire load of the CURRENT dial.
        ///
        /// The geometry is the number every bandwidth claim rests on, so it is
        /// shown rather than buried: how many samples ride one datagram at this
        /// width, hence the datagram rate, hence the bits per second a link
        /// would have to carry. Printed as full-MTU worst case on purpose — a
        /// link sized for the average would fail on every full window.</summary>
        private string DescribeDialCost()
        {
            int width = SelectedBits == 8 ? 1 : 2;
            int perWindow = Enf.OcsFFT.Transport.SimulatedEnfWire.MaxSamplesPerDatagram(
                SelectedChannels, width);
            uint rate = SelectedRate;
            double datagramsPerSecond = perWindow > 0 ? (double)rate / perWindow : 0.0;
            double wireBitsPerSecond = datagramsPerSecond
                * Enf.OcsFFT.Transport.SimulatedEnfWire.MtuPayload * 8.0;
            string verdict = wireBitsPerSecond > 1.0e9
                ? "  ·  ABOVE 1 GbE — a software test, not a link claim"
                : "  ·  inside 1 GbE";
            return "geometry: " + perWindow + " samples/channel per "
                + Enf.OcsFFT.Transport.SimulatedEnfWire.MtuPayload + "-byte payload"
                + "  ·  " + datagramsPerSecond.ToString("N0", CultureInfo.InvariantCulture)
                + " datagrams/s  ·  wire ~" + (wireBitsPerSecond / 1e9)
                    .ToString("0.00", CultureInfo.InvariantCulture)
                + " Gbit/s at full MTU" + verdict;
        }

        private void RefreshState(string state)
        {
            bool simulated = Services.BoardSession.IsSimulated;
            StateText.Text = "session: " + state
                + (simulated ? "  ·  SIMULATED ENF board is the published session" : "  ·  no real board is bound");
            StartButton.IsEnabled = !simulated;
            StopButton.IsEnabled = simulated;
        }
    }
}
