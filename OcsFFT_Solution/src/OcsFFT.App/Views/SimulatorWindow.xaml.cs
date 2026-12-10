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
using System.Windows.Controls;

namespace Enf.OcsFFT.App.Views
{
    public partial class SimulatorWindow : Window
    {
        // The rates the instrument offers, in samples per second per channel.
        // 10 M is the last rate the bench can check against a real board, which
        // is why it is marked; everything above it exists because of this window.
        // R286t: HIS ORDERED RANGE. Rates are now LONG-based because the range
        // is 10 MS/s .. 100 GS/s and a uint array could not hold the top of it
        // in one place with the bottom. What each rung COSTS is printed beside
        // it, and what the system can actually DELIVER is measured, not
        // promised -- see DescribeDialCost.
        private static readonly long[] Rates =
        {
            1000000L, 2500000L,
            10000000L,                       // the real bench's top
            12500000L, 16000000L, 20000000L, 25000000L, 30000000L,
            50000000L, 100000000L,           // beyond any current link
            200000000L, 500000000L,          // 0.2 / 0.5 GS/s
            1000000000L,                     // 1 GS/s  -- the old "forget this" rung
            2500000000L,                     // 2.5 GS/s -- the protocol field's edge
            10000000000L,                    // 10 GS/s
            40000000000L,                    // 40 GS/s
            100000000000L                    // 100 GS/s -- the order's top
        };

        public SimulatorWindow()
        {
            InitializeComponent();
            foreach (long rate in Rates)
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
            // R286u: the tone choices. The first is what he asked for -- a
            // frequency that belongs to the DEVICE, so the dial decides how well
            // it is seen. The last is the old dial-relative law, kept because it
            // is the right choice when sweeping for Nyquist behaviour and because
            // removing it would change every existing test's numbers.
            ToneBox.Items.Add(ToneOption(320000.0,
                "320 kHz fixed  — the dial decides how well it is sampled"));
            ToneBox.Items.Add(ToneOption(1000000.0,
                "1 MHz fixed  — aliases below 2 MS/s"));
            ToneBox.Items.Add(ToneOption(0.0,
                "tracks the dial (16 periods per screen)  — Nyquist sweeps"));
            ToneBox.SelectedIndex = 0;
            // The cost line must follow the dial, not the last run: a stale
            // "wire ~0.74 Gbit/s" next to a 100 MS/s selection would be a lie the
            // user has no way to notice.
            RateBox.SelectionChanged += delegate
            {
                if (IsLoaded) UpdateLiveNumbers();
                // R286u: samples-per-period is the number that decides whether a
                // chosen tone is visible at a chosen rate, so it follows the dial
                // immediately rather than after the run.
                UpdateToneHint();
            };
            ChannelsBox.SelectionChanged += delegate { if (IsLoaded) UpdateLiveNumbers(); };
            WidthBox.SelectionChanged += delegate { if (IsLoaded) UpdateLiveNumbers(); };
            RefreshState("idle");
            UpdateToneHint();
        }

        private static string RateLabel(long rate)
        {
            string text = (rate / 1000000.0).ToString(rate % 1000000u == 0u ? "0" : "0.###",
                CultureInfo.InvariantCulture) + " MS/s";
            if (rate == 10000000L) text += "  — the fastest rate with real hardware";
            else if (rate == 1000000000L) text += "  — 1 GS/s (an ordinary PCIe-class stream, not exotic)";
            return text;
        }

        private long SelectedRate
        {
            get
            {
                int i = RateBox.SelectedIndex;
                return (i < 0 || i >= Rates.Length) ? 30000000L : Rates[i];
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

        /// <summary>R286u: a tone as a label that CARRIES its value, so the combo
        /// cannot drift from the number it promises.</summary>
        private sealed class ToneChoice
        {
            public double Hz;
            public string Label;
            public override string ToString() { return Label; }
        }

        private static ToneChoice ToneOption(double hz, string text)
        {
            return new ToneChoice { Hz = hz, Label = text };
        }

        /// <summary>The absolute tone for this run; 0 means "track the dial".
        /// Read from the selected ITEM, not its index, so reordering the list
        /// cannot silently change which frequency an index means.</summary>
        private double SelectedToneHz
        {
            get
            {
                var choice = ToneBox.SelectedItem as ToneChoice;
                return choice == null ? 0.0 : choice.Hz;
            }
        }

        private void OnToneChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateToneHint();
        }

        /// <summary>R286u: SAY THE SAMPLES PER PERIOD OUT LOUD. His complaint is
        /// that the sample rate made no visible difference; the number that
        /// decides that is samples-per-period at THIS dial, and it belongs in
        /// front of the operator before Run rather than discovered afterwards.
        /// Below ~2.5 the tone is at the Nyquist edge and will alias. A
        /// dial-relative tone has no fixed answer, and the line says so rather
        /// than printing a number that moves with the dial and means nothing.</summary>
        private void UpdateToneHint()
        {
            if (ToneHint == null) return;
            double hz = SelectedToneHz;
            long rate = SelectedRate;
            if (hz <= 0.0)
            {
                ToneHint.Text = "16 periods on every screen — the waveform looks the same at "
                    + "every rate by construction";
                return;
            }
            if (rate <= 0) { ToneHint.Text = ""; return; }
            long wire = WireRateFor(rate, out ushort k);
            double spp = wire / hz;
            string alias = spp > 0.0 && spp < 2.5
                ? "  — BELOW THE NYQUIST EDGE, this tone will alias"
                : "";
            ToneHint.Text = DescribeRate((long)hz) + " fixed: "
                + spp.ToString("0.##", CultureInfo.InvariantCulture) + " samples/period"
                + (k > 1 ? " on the " + DescribeRate(wire) + " wire grid (K="
                    + k.ToString(CultureInfo.InvariantCulture) + ")" : "")
                + alias;
        }

        /// <summary>R287: the top of the range the simulated engine can produce.
        /// One number, read by the announcement and by the Open-time refusal, so
        /// they cannot disagree.</summary>
        private static double SimulatedCeilingHzTop()
        {
            return Enf.OcsFFT.Transport.SimulatedEnfSignalOptions.AdvertisedCeilingHzTop;
        }

        /// <summary>R286u: the wire rate for a dial and its decimation, extracted
        /// so the start path and the hint cannot disagree about the number.</summary>
        private static long WireRateFor(long rate, out ushort decim)
        {
            const double fieldMax = Enf.OcsFFT.Transport.EnfStreamLimits.MaxProtocolRateHz;
            decim = 1;
            double wire = rate;
            if (rate > fieldMax)
            {
                double kk = Math.Ceiling(rate / fieldMax);
                decim = (ushort)Math.Min(kk, 64.0);
                wire = rate / decim;
            }
            return (long)Math.Round(wire);
        }

        private void OnStartSimulation(object sender, RoutedEventArgs e)
        {
            long rate = SelectedRate;
            int channels = SelectedChannels;
            int bits = SelectedBits;
            try
            {
                // R286t: THE ORDERED RATE vs THE WIRE RATE.
                //
                // TagRateHz is u32 (4.295 GS/s), so a GS/s-order dial cannot ride
                // the rate field directly. Three wrong answers were available and
                // all three are the defect this project keeps paying for:
                //   - clamp to 4.29 GS/s and let the chart claim 10 GS/s;
                //   - truncate the u32 and say nothing;
                //   - refuse everything above 4.29 GS/s, which abandons his order.
                // The honest answer is the one the real firmware already uses for
                // SKIP/AVG/RMS: send rate/K and let every stage downstream run on
                // the reduced grid, with the decimation stated. So the WIRE rate is
                // ordered/K with the smallest K that fits the field, and the ordered
                // rate is carried on the options where it cannot be confused with
                // a protocol field.
                const double fieldMax = Enf.OcsFFT.Transport.EnfStreamLimits.MaxProtocolRateHz;
                ushort decim = 1;
                double wireRate = rate;
                if (rate > fieldMax)
                {
                    double kk = Math.Ceiling(rate / fieldMax);
                    decim = (ushort)Math.Min(kk, 64.0);
                    wireRate = rate / decim;
                    if (wireRate > fieldMax)
                    {
                        Enf.OcsFFT.Core.Log.Warn("SIM: " + DescribeRate(rate)
                            + " needs more than the firmware's K=64 ceiling to fit the u32 rate"
                            + " field (" + DescribeRate((long)(fieldMax * 64.0))
                            + " is the top at K=64). Refusing rather than lying about the rate.");
                        throw new InvalidOperationException(
                            "A rate of " + DescribeRate(rate) + " cannot be carried by the ENF"
                            + " rate field even at K=64 (top " + DescribeRate((long)(fieldMax * 64.0))
                            + "). Nothing was clamped.");
                    }
                }
                // R286t CORRECTION: THE BUDGET IS SET HERE, NOT INFLATED IN THE
                // DEVICE. The first draft let the simulator raise its own
                // announced budget to fit the wire, and his core self-test went
                // red on both counts -- the operator's 125 MB/s was announced as
                // 126, and a deliberate 10 MB/s budget could no longer refuse
                // anything, so the admission gate proved nothing.
                //
                // The window may still open a session the 1 Gbit/s default could
                // not carry (that is his ordered range), but it says so and it
                // SETS the number: the device then announces exactly what it was
                // given, and the host enforces exactly that. A budget chosen
                // behind the operator's back is the defect; a budget chosen with
                // a logged statement is a claim that can be falsified.
                double wireBytesPerSecond = wireRate * channels * (bits == 8 ? 1.0 : 2.0) * 1.4;
                long budget = Enf.OcsFFT.Transport.SimulatedEnfSignalOptions.DefaultLinkBudgetBytesPerSecond;
                if (wireBytesPerSecond > budget)
                {
                    budget = wireBytesPerSecond >= 9.0e18 ? long.MaxValue : (long)wireBytesPerSecond;
                    Enf.OcsFFT.Core.Log.Info("SIM: link budget ANNOUNCED as "
                        + DescribeBytes(budget) + " for this session (the "
                        + DescribeBytes(Enf.OcsFFT.Transport.SimulatedEnfSignalOptions
                            .DefaultLinkBudgetBytesPerSecond)
                        + " default could not carry " + DescribeRate(rate)
                        + " at " + channels.ToString(CultureInfo.InvariantCulture)
                        + " ch). The host enforces THIS number, not a constant.");
                }
                var signal = new Enf.OcsFFT.Transport.SimulatedEnfSignalOptions
                {
                    RateHz = (uint)Math.Round(wireRate),
                    ChannelCount = channels,
                    WireDecimation = decim,
                    OrderedRateHz = rate,
                    LinkBudgetBytesPerSecond = budget,
                    // R286u (HIS BUG 1: "the scope will not start above 40 MS/s
                    // no matter what I do, even with channels disabled"). THE
                    // CEILING IS THE DIAL.
                    //
                    // This window never set AdvertisedCeilingHz, so it kept the
                    // 40 MS/s bench default. The device therefore announced a
                    // 40 MS/s converter whatever rung the operator picked, and
                    // the host -- correctly, on the device's own claim -- refused
                    // every request above 40. A rung list running to 100 GS/s
                    // behind a 40 MS/s announcement is a wall, not a range.
                    //
                    // His channel observation is explained by the same fact:
                    // disabling channels could not help, because the wall was the
                    // converter ceiling, not the link budget. Channels consume
                    // budget; only the ceiling closes above 40.
                    //
                    // R287: AND A CEILING IS A CAPABILITY, NOT THE DIAL. Tying it
                    // to the selected rung (R286u) fixed the 40 MS/s wall by
                    // creating its mirror image: his log opens a session at
                    // sim://10MS/s and then every 20/30/40 MS/s request is refused,
                    // correctly, on the device's own claim of 10. The announcement
                    // must not depend on where the dial happens to sit at Open.
                    // It states what the engine can produce; the host then gates
                    // each request on its merits.
                    AdvertisedCeilingHz = (uint)Math.Min(
                        SimulatedCeilingHzTop(), (double)uint.MaxValue),
                    AdvertisedCeilingHz64 = SimulatedCeilingHzTop(),
                    // R286u (HIS BUG 3): the tone the instrument is measuring.
                    // 0 = the dial-relative law (16 periods on every screen,
                    // which is exactly why 10 and 40 MS/s looked identical).
                    AbsoluteHz = SelectedToneHz > 0.0 ? SelectedToneHz : double.NaN
                };
                if (decim > 1)
                {
                    Enf.OcsFFT.Core.Log.Info("SIM: ordered " + DescribeRate(rate)
                        + " carried on the wire at " + DescribeRate((long)wireRate)
                        + " (K=" + decim.ToString(CultureInfo.InvariantCulture)
                        + ", 1 sample in " + decim.ToString(CultureInfo.InvariantCulture)
                        + " reaches the analyser) -- the u32 TagRateHz field cannot hold more than "
                        + DescribeRate((long)fieldMax));
                }
                Services.BoardSession.OpenSimulated(signal, bits);

                // State the load in the log in the units that decide it. A rate
                // alone says nothing about whether a link could carry it; bytes
                // per second and bits per second do, and they are what the next
                // hardware round (Gigabit, USB 3) has to answer to.
                // R286t: the LOAD is what the wire carries, so it is computed from
                // the WIRE rate. Computing it from the ordered rate would print a
                // 24 Tbit/s figure for a session that is really running 4.29 GS/s
                // -- a number that cannot be falsified because it describes
                // nothing. The ordered rate is already stated on its own line.
                double bytesPerSample = channels * (bits == 8 ? 1.0 : 2.0);
                double payloadBytesPerSecond = wireRate * bytesPerSample;
                double wireBitsPerSecond = payloadBytesPerSecond * 1.04 * 8.0;  // ~4% framing
                Enf.OcsFFT.Core.Log.Info(
                    "SIM: " + DescribeRate(rate)
                    + " x " + channels.ToString(CultureInfo.InvariantCulture)
                    + " ch x " + bits.ToString(CultureInfo.InvariantCulture) + "-bit = "
                    + DescribeBytes(payloadBytesPerSecond)
                    + " payload, " + DescribeBits(wireBitsPerSecond)
                    + " on the wire (a software-architecture test of the real data path,"
                    + " not a link claim)");
                RefreshState("streaming " + DescribeRate(rate));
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
            long rate = SelectedRate;
            double datagramsPerSecond = perWindow > 0 ? (double)rate / perWindow : 0.0;
            double wireBitsPerSecond = datagramsPerSecond
                * Enf.OcsFFT.Transport.SimulatedEnfWire.MtuPayload * 8.0;
            // R286t: the verdict names the LINK CLASS the dial would need, in
            // units that mean something above 1 GbE. His order set both the
            // Gigabit page and the 1 GSample page aside entirely. A number that
            // only says "above 1 GbE" for every rung from 50 MS/s to 100 GS/s
            // tells him nothing about which of them a machine could ever carry,
            // so the class is named.
            string verdict;
            if (wireBitsPerSecond > 1.0e12)
                verdict = "  ·  needs a "
                    + (wireBitsPerSecond / 1.0e12).ToString("0.00", CultureInfo.InvariantCulture)
                    + " Tbit/s interconnect — NOT a link that exists; a data-path test of the"
                    + " decode/store/metrology stages at this ordered rate";
            else if (wireBitsPerSecond > 400.0e9)
                verdict = "  ·  needs "
                    + (wireBitsPerSecond / 1.0e9).ToString("0", CultureInfo.InvariantCulture)
                    + " Gbit/s (800G/1.6T class)";
            else if (wireBitsPerSecond > 100.0e9)
                verdict = "  ·  needs a 200G/400G-class stream";
            else if (wireBitsPerSecond > 10.0e9)
                verdict = "  ·  needs a 25G/100G-class stream";
            else if (wireBitsPerSecond > 1.0e9)
                verdict = "  ·  ABOVE 1 GbE — a software test, not a link claim";
            else
                verdict = "  ·  inside 1 GbE";
            return "geometry: " + perWindow + " samples/channel per "
                + Enf.OcsFFT.Transport.SimulatedEnfWire.MtuPayload + "-byte payload"
                + "  ·  " + datagramsPerSecond.ToString("N0", CultureInfo.InvariantCulture)
                + " datagrams/s  ·  wire ~" + DescribeBits(wireBitsPerSecond)
                + " at full MTU" + verdict;
        }

        /// <summary>R286t: a rate printed so that 10 MS/s and 100 GS/s are both
        /// readable at a glance. The old formatter divided by 1e6 and printed
        /// "100000.000 MS/s" at the top of the ordered range, which is a number
        /// nobody can check.</summary>
        private static string DescribeRate(long hz)
        {
            double v = hz;
            if (Math.Abs(v) >= 1e9) return (v / 1e9).ToString("0.###", CultureInfo.InvariantCulture) + " GS/s";
            if (Math.Abs(v) >= 1e6) return (v / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " MS/s";
            if (Math.Abs(v) >= 1e3) return (v / 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " kS/s";
            return v.ToString("0", CultureInfo.InvariantCulture) + " S/s";
        }

        private static string DescribeBytes(double bytesPerSecond)
        {
            if (bytesPerSecond >= 1e9) return (bytesPerSecond / 1e9).ToString("0.00", CultureInfo.InvariantCulture) + " GB/s";
            if (bytesPerSecond >= 1e6) return (bytesPerSecond / 1e6).ToString("0.00", CultureInfo.InvariantCulture) + " MB/s";
            if (bytesPerSecond >= 1e3) return (bytesPerSecond / 1e3).ToString("0.00", CultureInfo.InvariantCulture) + " kB/s";
            return bytesPerSecond.ToString("0", CultureInfo.InvariantCulture) + " B/s";
        }

        private static string DescribeBits(double bitsPerSecond)
        {
            if (bitsPerSecond >= 1e12) return (bitsPerSecond / 1e12).ToString("0.00", CultureInfo.InvariantCulture) + " Tbit/s";
            if (bitsPerSecond >= 1e9) return (bitsPerSecond / 1e9).ToString("0.00", CultureInfo.InvariantCulture) + " Gbit/s";
            if (bitsPerSecond >= 1e6) return (bitsPerSecond / 1e6).ToString("0.0", CultureInfo.InvariantCulture) + " Mbit/s";
            return bitsPerSecond.ToString("0", CultureInfo.InvariantCulture) + " bit/s";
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
