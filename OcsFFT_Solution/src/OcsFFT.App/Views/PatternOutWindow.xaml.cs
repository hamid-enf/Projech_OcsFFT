// =====================================================================
// Enf.OcsFFT — App / Views / PatternOutWindow.xaml.cs
// ---------------------------------------------------------------------
// R169 (G12): the pattern-out window. A thin VIEW over the Core
// composers (PatternTable / SerialPattern) and the EXISTING player
// (PatternGenerator — table + loop, chunk-continuous; no second
// playback engine). The 2.6 bridge rehearsal: the serial row frames
// text as the UART wire (start, LSB-first data, stop at N samples per
// bit) — the exact words our own Logic Analyzer + UartDecoder decode
// back, so "type ENF, run, capture, decode" is a full output->acquire
// round trip on our own bench.
// =====================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    public partial class PatternOutWindow : Window
    {
        private const int WordsPerTick = 2048;

        private readonly DispatcherTimer _runTimer;
        private PatternGenerator _player;
        private uint[] _table = new uint[0];
        private bool _running;

        public PatternOutWindow()
        {
            InitializeComponent();
            _runTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(30)
            };
            _runTimer.Tick += OnRunTick;
            Closed += OnWindowClosed;
        }

        // ------------------------------------------------------------------
        // the compose actions
        // ------------------------------------------------------------------
        private void OnSetTable(object sender, RoutedEventArgs e)
        {
            try
            {
                LoadTable(PatternTable.ParseHexWords(HexBox.Text), "the hex table");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Pattern table refused",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnWalkingOne(object sender, RoutedEventArgs e)
        {
            LoadTable(PatternTable.WalkingOne(16), "the walking one (D0..D15, rotating)");
        }

        private void OnCounter(object sender, RoutedEventArgs e)
        {
            LoadTable(PatternTable.Counter(16), "the 16-step binary counter");
        }

        private void OnFrameAsUart(object sender, RoutedEventArgs e)
        {
            int samplesPerBit;
            if (!int.TryParse((SpbBox.Text ?? "").Trim(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out samplesPerBit))
            {
                MessageBox.Show(this, "Samples/bit must be a whole number (>= 2).", "Serial framing",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            try
            {
                uint[] words = SerialPattern.FromText(SerialTextBox.Text ?? "", samplesPerBit, 3, 2);
                LoadTable(words, "the UART framing of '" + (SerialTextBox.Text ?? "").Trim()
                    + "' (" + words.Length + " words, " + samplesPerBit + " samples/bit — decode it back with the Logic Analyzer)");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Serial framing refused",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void LoadTable(uint[] words, string description)
        {
            StopRun();
            _table = words;
            StatusText.Text = "loaded " + description + " — " + words.Length.ToString(CultureInfo.InvariantCulture)
                + " words on the 16-lane bus; set the rate and Run";
        }

        // ------------------------------------------------------------------
        // run / stop — the standard play path, only the source differs
        // ------------------------------------------------------------------
        private void OnRunStop(object sender, RoutedEventArgs e)
        {
            if (_running)
            {
                StopRun();
                StatusText.Text = "stopped";
                return;
            }
            if (_table.Length == 0)
            {
                MessageBox.Show(this, "Load a pattern table first (hex words, a quick fill, or serial text).", "Run",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            double rate;
            if (!double.TryParse((RateBox.Text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out rate) || rate <= 0)
            {
                MessageBox.Show(this, "The word rate must be a positive number.", "Run",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            _player = new PatternGenerator(_table, rate, LoopCheck.IsChecked == true);
            LaneChart.BeginStream(Math.Max(10000, _table.Length * 4));
            _runTimer.Start();
            _running = true;
            RunButton.Content = "Stop";
            StatusText.Text = "running " + _table.Length.ToString(CultureInfo.InvariantCulture)
                + " words @ " + rate.ToString("0.###", CultureInfo.InvariantCulture) + " Hz"
                + (LoopCheck.IsChecked == true ? " (looped)" : " (once)");
        }

        private void OnRunTick(object sender, EventArgs e)
        {
            if (!_running || _player == null) return;
            uint[] chunk = _player.Generate(WordsPerTick);
            if (chunk.Length == 0)
            {
                // non-loop: the table ran out — the honest end, never fabricated levels.
                // R169a (catch #26): read the counter BEFORE StopRun() — StopRun
                // releases the player (nulls the field), and this status line used
                // to dereference it one statement later: a NullReferenceException
                // on EVERY non-loop run's honest end (any table, any rate).
                long emitted = _player.SamplesEmitted;
                StopRun();
                StatusText.Text = "pattern complete — " + emitted.ToString(CultureInfo.InvariantCulture)
                    + " words emitted";
                return;
            }
            LaneChart.AppendStream(chunk, _player.SampleRateHz);
            long fullLoops = _player.SamplesEmitted / _table.Length;
            StatusText.Text = "running — " + _player.SamplesEmitted.ToString(CultureInfo.InvariantCulture)
                + " words emitted" + (LoopCheck.IsChecked == true
                    ? " · " + fullLoops.ToString(CultureInfo.InvariantCulture) + " complete loops"
                    : "");
        }

        private void StopRun()
        {
            _runTimer.Stop();
            _running = false;
            _player = null;
            RunButton.Content = "Run";
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            _runTimer.Stop();
        }
    }
}
