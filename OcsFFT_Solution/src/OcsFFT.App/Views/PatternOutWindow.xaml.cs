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
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    public partial class PatternOutWindow : Window
    {
        // R169b (ENF's catch): the word-rate knob must be VISIBLE. The old
        // view pushed a FIXED 2048 words every 30 ms regardless of the rate,
        // so turning the knob changed nothing observable — a knob that does
        // nothing is a lie. The pacing is now RATE-LOCKED: the chunk size
        // follows the rate (wordsPerTick / interval == rate, within the
        // DispatcherTimer floor), so 10 Hz visibly steps one word per 100 ms
        // and 1 MHz sweeps 30,000 words per 30 ms. The status line spells
        // the semantics out: the word period, the loop period, and the baud
        // when the table is UART-framed (baud = word rate / samples per bit).
        private const double TargetTickSeconds = 0.03;
        private const int MaxWordsPerTick = 60000;
        private const int PreviewWordCap = 20000;

        private readonly DispatcherTimer _runTimer;
        private PatternGenerator _player;
        private uint[] _table = new uint[0];
        private bool _running;
        private int _wordsPerTick = 2048;
        private int _serialSamplesPerBit;   // > 0 when the loaded table is UART-framed

        public PatternOutWindow()
        {
            InitializeComponent();
            _runTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(30)
            };
            _runTimer.Tick += OnRunTick;
            // R169b: Enter commits — the hex box and the serial box apply on
            // Enter (the buttons stay), and a rate typed mid-run restarts the
            // run with the new pacing (the knob was invisible before: a fixed
            // 2048 words / 30 ms regardless of the rate).
            HexBox.KeyDown += OnHexBoxKeyDown;
            SerialTextBox.KeyDown += OnSerialBoxKeyDown;
            RateBox.KeyDown += OnRateBoxKeyDown;
            Closed += OnWindowClosed;
        }

        private void OnHexBoxKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                OnSetTable(null, null);
                e.Handled = true;
            }
        }

        private void OnSerialBoxKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                OnFrameAsUart(null, null);
                e.Handled = true;
            }
        }

        private void OnRateBoxKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                RestartIfRunning();
                e.Handled = true;
            }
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
                _serialSamplesPerBit = samplesPerBit;   // R169b: the baud readout rides on this
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Serial framing refused",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // ------------------------------------------------------------------
        // R196 (B7): the I2C/SPI packet builders — the bytes turn into the
        // bus wire (the lane map in the tooltips; the ACK slot driven low
        // — an acknowledging slave). The same decoders the Logic Analyzer
        // runs decode the words back (pinned in the self-tests).
        // ------------------------------------------------------------------
        private void OnFrameAsI2c(object sender, RoutedEventArgs e)
        {
            int spb;
            if (!int.TryParse((SpbBox.Text ?? "").Trim(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out spb))
            {
                MessageBox.Show(this, "Samples/bit must be a whole number (>= 2).", "I2C framing",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            byte[] bytes;
            string error;
            if (!TryParseHexBytes(I2cBytesBox.Text, out bytes, out error))
            {
                MessageBox.Show(this, error, "I2C framing",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (bytes.Length < 1)
            {
                MessageBox.Show(this, "The I2C framing needs the address byte first (hex, e.g. 'A0 12 34').", "I2C framing",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            try
            {
                byte address = bytes[0];
                var data = new byte[bytes.Length - 1];
                Array.Copy(bytes, 1, data, 0, data.Length);
                uint[] words = I2cPattern.ToWords(address, data, spb);
                LoadTable(words, "the I2C framing of '"
                    + (I2cBytesBox.Text ?? "").Trim()
                    + "' (" + words.Length.ToString(CultureInfo.InvariantCulture)
                    + " words, SCL = D0 · SDA = D1, ACK slots driven low — decode it back with the Logic Analyzer)");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "I2C framing refused",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnFrameAsSpi(object sender, RoutedEventArgs e)
        {
            int spb;
            if (!int.TryParse((SpbBox.Text ?? "").Trim(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out spb))
            {
                MessageBox.Show(this, "Samples/bit must be a whole number (>= 2).", "SPI framing",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            byte[] bytes;
            string error;
            if (!TryParseHexBytes(SpiBytesBox.Text, out bytes, out error))
            {
                MessageBox.Show(this, error, "SPI framing",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            try
            {
                uint[] words = SpiPattern.ToWords(bytes, spb, 0, 0);
                LoadTable(words, "the SPI framing of '"
                    + (SpiBytesBox.Text ?? "").Trim()
                    + "' (" + words.Length.ToString(CultureInfo.InvariantCulture)
                    + " words, SCLK = D0 · MOSI = D1 · CS = D2, mode 0 — decode it back with the Logic Analyzer)");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "SPI framing refused",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static bool TryParseHexBytes(string text, out byte[] bytes,
            out string error)
        {
            bytes = new byte[0];
            error = null;
            var tokens = (text ?? "").Trim().Split(new[] { ' ', ',', ';' },
                StringSplitOptions.RemoveEmptyEntries);
            var list = new List<byte>();
            for (int i = 0; i < tokens.Length; i++)
            {
                string token = tokens[i];
                if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    token = token.Substring(2);
                }
                int value;
                if (token.Length == 0 || token.Length > 2
                    || !int.TryParse(token, NumberStyles.HexNumber,
                        CultureInfo.InvariantCulture, out value))
                {
                    error = "'" + tokens[i] + "' is not a hex byte (00..FF).";
                    return false;
                }
                list.Add((byte)value);
            }
            bytes = list.ToArray();
            return true;
        }

        private void LoadTable(uint[] words, string description)
        {
            StopRun();
            _table = words;
            _serialSamplesPerBit = 0;   // only the UART framing sets it
            PreviewTable();
            StatusText.Text = "loaded " + description + " — " + words.Length.ToString(CultureInfo.InvariantCulture)
                + " words; the chart shows one full pass (bit k of each word = lane Dk)"
                + (words.Length > PreviewWordCap
                    ? " (preview capped at the first " + PreviewWordCap.ToString(CultureInfo.InvariantCulture) + " words)"
                    : "")
                + " — Run streams it at the word rate";
        }

        /// <summary>
        /// R169c (ENF's catch): the instant reaction — loading a table DRAWS
        /// it. One static pass through the streaming chart (BeginStream
        /// resets, a single AppendStream paints the whole table; no timer),
        /// so the hex words answer immediately, before Run. The time axis
        /// uses the rate box (1 MHz fallback) so the preview scale matches
        /// the run. Huge tables preview their first PreviewWordCap words —
        /// an honest, stated cap, never a silent decimation.
        /// </summary>
        private void PreviewTable()
        {
            if (_table.Length == 0) return;
            double rate;
            if (!double.TryParse((RateBox.Text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out rate) || rate <= 0)
            {
                rate = 1000000.0;
            }
            int count = Math.Min(_table.Length, PreviewWordCap);
            uint[] preview = _table;
            if (count != _table.Length)
            {
                preview = new uint[count];
                Array.Copy(_table, preview, count);
            }
            LaneChart.BeginStream(Math.Max(10000, count * 4));
            LaneChart.AppendStream(preview, rate);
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
            StartRun();
        }

        /// <summary>R169b: a rate typed mid-run applies on Enter (Stop + Start
        /// with the new rate — the player owns its rate, so the honest live
        /// change is a restart, never a silent mismatch).</summary>
        private void RestartIfRunning()
        {
            if (!_running) return;
            StopRun();
            StartRun();
        }

        private void StartRun()
        {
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
            // R169b: rate-locked pacing — the chunk follows the rate so the
            // knob is visible (wordsPerTick / interval == rate). Below ~33 Hz
            // the tick stretches to the word period (one word per interval);
            // above 15 MHz the 4 ms DispatcherTimer floor is the honest cap.
            _wordsPerTick = (int)Math.Round(rate * TargetTickSeconds);
            if (_wordsPerTick < 1) _wordsPerTick = 1;
            if (_wordsPerTick > MaxWordsPerTick) _wordsPerTick = MaxWordsPerTick;
            double intervalSeconds = _wordsPerTick / rate;
            if (intervalSeconds < 0.004) intervalSeconds = 0.004;
            _runTimer.Interval = TimeSpan.FromSeconds(intervalSeconds);
            LaneChart.BeginStream(Math.Max(10000, _table.Length * 4));
            _runTimer.Start();
            _running = true;
            RunButton.Content = "Stop";
            StatusText.Text = "running " + _table.Length.ToString(CultureInfo.InvariantCulture)
                + " words @ " + rate.ToString("0.###", CultureInfo.InvariantCulture) + " Hz"
                + " · " + FormatSeconds(1.0 / rate) + " per word"
                + (LoopCheck.IsChecked == true
                    ? " · loop " + FormatSeconds(_table.Length / rate)
                    : " (once)")
                + SerialSuffix(rate);
        }

        private string SerialSuffix(double rate)
        {
            if (_serialSamplesPerBit < 2) return "";
            double baud = rate / _serialSamplesPerBit;
            return " · " + FormatBaud(baud) + " baud (" + _serialSamplesPerBit.ToString(CultureInfo.InvariantCulture)
                + " samples/bit)";
        }

        private void OnRunTick(object sender, EventArgs e)
        {
            if (!_running || _player == null) return;
            uint[] chunk = _player.Generate(_wordsPerTick);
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
                    ? " · " + fullLoops.ToString(CultureInfo.InvariantCulture)
                        + " loops · loop " + FormatSeconds(_table.Length / _player.SampleRateHz)
                    : "")
                + SerialSuffix(_player.SampleRateHz);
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

        // ------------------------------------------------------------------
        // formatting helpers (the rate's visible semantics)
        // ------------------------------------------------------------------
        private static string FormatSeconds(double seconds)
        {
            if (double.IsNaN(seconds)) return "—";
            if (seconds >= 1.0) return seconds.ToString("0.###", CultureInfo.InvariantCulture) + " s";
            if (seconds >= 1e-3) return (seconds * 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " ms";
            if (seconds >= 1e-6) return (seconds * 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " µs";
            return (seconds * 1e9).ToString("0.###", CultureInfo.InvariantCulture) + " ns";
        }

        private static string FormatBaud(double baud)
        {
            if (baud >= 1e6) return (baud / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " M";
            if (baud >= 1e3) return (baud / 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " k";
            return baud.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private void OnLoadPatternAc1Counter(object sender, RoutedEventArgs e)
        {
            // 74HC163 synchronous 4-bit counter + Moore 101 detector bit (bit 4)
            HexBox.Text = "0000 0001 0002 0003 0004 0015 0006 0007 0008 0019 000A 000B 000C 001D 000E 000F";
            LoadTable(PatternTable.ParseHexWords(HexBox.Text), "AC1 IEEE 91 74HC163 + Moore 101 Sequence");
        }
    }
}
