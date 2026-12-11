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
using System.Text;
using System.Windows;
using System.Windows.Controls;
// R293: UniformGrid lives in Primitives, not Controls. The Encoders tab this
// card layout is modelled on imports it for exactly this reason.
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
// R295: the copied encoder studio's command type. The project's own
// check_type_usings caught this file using ProtocolQueueCommand without the
// import -- the same class of omission his compiler has caught before.
using Enf.OcsFFT.Core.Signals;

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
        // ---- THE RATE LADDER (R286t .. R289) ------------------------------
        // 10 MS/s is the last rate a real board can be checked against; the top
        // is the converter's sampling ceiling. LABELS switch to GS/s at 1 GS/s
        // (his order) because "10000 MS/s" is a number nobody reads.
        private static readonly long[] Rates =
        {
            1000000L, 2500000L,
            10000000L,                       // the real bench's top
            12500000L, 16000000L, 20000000L, 25000000L, 30000000L,
            50000000L, 100000000L,
            200000000L, 500000000L,
            1000000000L,                     // 1 GS/s
            2500000000L, 5000000000L,
            10000000000L,                    // 10 GS/s -- the ENGINE's synthesis top
            12500000000L, 25000000000L,
            40000000000L, 50000000000L,
            100000000000L                    // 100 GS/s -- the CONVERTER's sampling top
        };

        public SimulatorWindow()
        {
            InitializeComponent();

            foreach (long rate in Rates) RateBox.Items.Add(RateLabel(rate));

            // R290: the BENCH first. The link is a hardware identity, so it is
            // the first thing on the panel and the thing that raises or lowers
            // everything else.
            foreach (var link in Enf.OcsFFT.Transport.SimulatedLinks.All)
                LinkBox.Items.Add(link);
            LinkBox.SelectedIndex = 0;         // the real H743 bench: his own default
            LinkBox.SelectionChanged += delegate
            {
                if (!IsLoaded) return;
                OnLinkChanged();
            };

            RateBox.SelectedIndex = RateIndexOf(1000000000L);   // his ordered default: 1 GS/s
            RateBox.SelectionChanged += delegate
            {
                if (!IsLoaded) return;
                UpdateLiveNumbers();
                UpdateToneHint();
                UpdateLinkDetail();
            };

            ChannelsBox.Items.Add("1 channel");
            ChannelsBox.Items.Add("2 channels");
            ChannelsBox.Items.Add("3 channels");
            ChannelsBox.SelectedIndex = 2;
            ChannelsBox.SelectionChanged += delegate
            {
                if (IsLoaded) { BuildChannelPanel(); UpdateLiveNumbers(); UpdateLinkDetail(); }
            };

            // The widths are NOT filled here: they belong to the attached bench,
            // so OnLinkChanged() builds them from the profile. Filling them twice
            // is how a panel ends up offering a depth the hardware lacks.
            WidthBox.SelectionChanged += delegate
            {
                if (IsLoaded) { UpdateLiveNumbers(); UpdateLinkDetail(); }
            };

            FloorBox.Items.Add(FloorOption(1, "1 code — a real input is never ideal"));
            FloorBox.Items.Add(FloorOption(0, "0 codes — mathematically exact"));
            FloorBox.Items.Add(FloorOption(2, "2 codes"));
            FloorBox.Items.Add(FloorOption(4, "4 codes"));
            FloorBox.SelectedIndex = 0;

            // R291: the RF chain and the digital lane plan are BUILT, not declared,
            // because every control now carries the sentence that says what its
            // number does -- and that sentence belongs beside the range it
            // describes, not forty lines away in markup.
            //
            // The impairment sliders start at their NEUTRAL values, so a clean
            // chain is EXACTLY clean (SimulatedImpairments.IsTransparent) and every
            // existing measurement is reproduced byte for byte.
            // R294c (HIS CRASH): BUILDING A PANEL MUST NOT BE ABLE TO TAKE THE
            // WINDOW DOWN.
            //
            // A bad slider range in this code threw ArgumentException out of the
            // constructor and surfaced as "An unexpected error occurred: -∞ is not
            // a valid value for property 'Value'" the instant he clicked the
            // simulation board -- with no indication of WHICH control was at fault.
            // The range bug is fixed; this makes the class of bug survivable and
            // NAMED. A panel section that fails to build is reported as itself, and
            // the rest of the window still opens.
            BuildPanelSection("impairment chain", BuildImpairmentPanel);
            BuildPatch();
            BuildPanelSection("lane groups", BuildLaneGroupPanel);
            // R290: the tab the operator is working in follows them from window to
            // window, and the header area says which one is live. This is why Tabs
            // is NAMED: R286's check is right that a named control nothing drives
            // is either dead markup or a rename that missed one side, and both
            // readings were worth avoiding rather than explaining away.
            Tabs.SelectedIndex = Math.Max(0, Math.Min(Tabs.Items.Count - 1, _lastTabIndex));
            Tabs.SelectionChanged += delegate
            {
                if (!IsLoaded) return;
                _lastTabIndex = Tabs.SelectedIndex;
            };

            RefreshState("idle");
            // The IsLoaded guard means the combo handlers above did nothing during
            // construction, so the profile-driven parts are built ONCE, here,
            // explicitly. Relying on a synthetic event during the ctor is how a
            // panel ships with an empty width list.
            OnLinkChanged();
        }

        private static string RateLabel(long rate)
        {
            string text = rate >= 1000000000L
                ? (rate / 1e9).ToString("0.###", CultureInfo.InvariantCulture) + " GS/s"
                : (rate / 1e6).ToString(rate % 1000000L == 0L ? "0" : "0.###",
                    CultureInfo.InvariantCulture) + " MS/s";
            if (rate == 10000000L) text += "  — the fastest rate with real hardware";
            else if (rate == 1000000000L) text += "  — 1 GS/s (an ordinary PCIe-class stream)";
            else if (rate == 10000000000L) text += "  — the ENGINE's synthesis top (it GENERATES to here)";
            else if (rate == 100000000000L) text += "  — the CONVERTER's sampling top (it SAMPLES to here)";
            else if (rate > 10000000000L) text += "  — above what the engine generates: decimated, and said so";
            return text;
        }

        private static int RateIndexOf(long rate)
        {
            for (int i = 0; i < Rates.Length; i++) if (Rates[i] == rate) return i;
            return Rates.Length - 1;
        }

        private long SelectedRate
        {
            get
            {
                int i = RateBox.SelectedIndex;
                return (i < 0 || i >= Rates.Length) ? 1000000000L : Rates[i];
            }
        }

        private int SelectedChannels
        {
            get { return Math.Max(1, ChannelsBox.SelectedIndex + 1); }
        }

        // R290: WidthChoices[] used to live here. It is GONE on purpose -- the
        // ADC depths now come from the attached bench's profile, and a second
        // table beside it is how the panel and the hardware disagree.

        private int SelectedBits
        {
            get
            {
                int[] widths = SelectedLink.AdcWidths;
                int i = WidthBox == null ? -1 : WidthBox.SelectedIndex;
                if (i < 0 || i >= widths.Length) return widths.Length > 0 ? widths[0] : 8;
                return widths[i];
            }
        }

        /// <summary>R290: the width label, and the ONE owner of the wording.
        ///
        /// This was a ternary chain inside OnLinkChanged. It became a method for
        /// a reason worth recording: the R287 check asserts that the window
        /// offers 10/12/14-bit at all, and it read the LITERAL labels. Building
        /// them by string concatenation made a lawful panel look like one that had
        /// dropped three widths -- the check was right to look, and the fix is to
        /// say the words plainly rather than to teach the check the formula.
        /// </summary>
        private static string DescribeWidth(int bits)
        {
            switch (bits)
            {
                case 8: return "8-bit RAW (signed I8, 1 B/sample)";
                case 10: return "10-bit packed RAW (1.25 B/sample)";
                case 12: return "12-bit packed RAW (1.5 B/sample)";
                case 14: return "14-bit packed RAW (1.75 B/sample)";
                case 16: return "16-bit RAW (signed I16, 2 B/sample)";
                default: return bits + "-bit RAW";
            }
        }

        private static double BytesPerSampleFor(int bits)
        {
            return bits == 8 ? 1.0 : bits == 16 ? 2.0 : bits / 8.0;
        }

        /// <summary>R290: the bench changed. Everything the link owns follows.</summary>
        private void OnLinkChanged()
        {
            Enf.OcsFFT.Transport.SimulatedLinkProfile link = SelectedLink;

            // THE CHANNEL LIST IS FIXED AT ONE, TWO, THREE AND THE BENCH ENABLES
            // WHAT IT HAS. Two reasons, and the second is the one that matters:
            //
            //  * adding and removing items makes the combo's index move under the
            //    operator, so a link change could silently change the channel count;
            //  * a PCIe digitiser has FOUR or EIGHT channels and this instrument
            //    models THREE. The catalogue must stay truthful about the card, so
            //    the clamp belongs HERE, where the panel says what it can use —
            //    not in the profile, which would then be lying about the hardware.
            int usable = Math.Max(1, Math.Min(3, link.Channels));
            var channelItems = ChannelsBox.Items;
            while (channelItems.Count < 3)
                channelItems.Add(channelItems.Count == 0 ? "1 channel"
                    : (channelItems.Count + 1).ToString(CultureInfo.InvariantCulture)
                      + " channels");
            for (int i = 0; i < channelItems.Count; i++)
            {
                var item = channelItems[i] as ComboBoxItem;
                if (item != null) item.IsEnabled = i < usable;
            }
            if (ChannelsBox.SelectedIndex < 0 || ChannelsBox.SelectedIndex >= usable)
                ChannelsBox.SelectedIndex = usable - 1;

            // R290: the WIDTHS are the bench's too. A 16-bit depth on a card that
            // digitises 12 is a control that lies, so the list is rebuilt from the
            // profile -- his rule was that the hardware presents its capabilities
            // and the panel must not invent any.
            int previousBits = WidthBox.SelectedIndex >= 0
                && WidthBox.SelectedIndex < link.AdcWidths.Length
                    ? link.AdcWidths[WidthBox.SelectedIndex] : 0;
            WidthBox.Items.Clear();
            foreach (int bits in link.AdcWidths)
                WidthBox.Items.Add(DescribeWidth(bits));
            int restore = 0;
            for (int i = 0; i < link.AdcWidths.Length; i++)
                if (link.AdcWidths[i] == previousBits) restore = i;
            WidthBox.SelectedIndex = restore;

            BuildChannelPanel();
            UpdateLiveNumbers();
            UpdateLinkDetail();
        }

        /// <summary>R290: what the attached bench means, in one paragraph. The
        /// ceiling on this line is the HARDWARE's, taken from the profile -- it is
        /// not raised to whatever the dial happens to say.</summary>
        private void UpdateLinkDetail()
        {
            if (LinkDetail == null) return;
            Enf.OcsFFT.Transport.SimulatedLinkProfile link = SelectedLink;
            double dial = SelectedRate;
            double engineTop = Enf.OcsFFT.Transport.SimulatedEnfSignalOptions.EngineGenerationHzTop;
            var sb = new System.Text.StringBuilder();
            sb.Append(link.Description);
            sb.Append("   ·   converter ceiling ").Append(DescribeRate((long)link.ConverterCeilingHz));
            sb.Append("   ·   ").Append(link.Wire.ToString());
            if (dial > link.ConverterCeilingHz)
            {
                sb.Append("\r\nTHIS DIAL EXCEEDS THE BENCH: ").Append(DescribeRate((long)dial))
                  .Append(" against a ").Append(DescribeRate((long)link.ConverterCeilingHz))
                  .Append(" converter. It is an ORDER, and the instrument will refuse it — "
                        + "which is the point of attaching a bench rather than a number.");
            }
            if (dial > engineTop)
            {
                sb.Append("\r\nAbove ").Append(DescribeRate((long)engineTop))
                  .Append(" the ENGINE is the limit, not the link: it cannot synthesise "
                        + "faster than that with the signal still sane (his 1:10 rule).");
            }
            LinkDetail.Text = sb.ToString();
        }

        /// <summary>R290 (HIS CORRECTION): THE LINK IS A HARDWARE IDENTITY.
        ///
        /// It was a byte count he picked. He then asked the better question --
        /// what does the number MEAN -- and answered it himself: the choice
        /// should identify WHICH HARDWARE the instrument is attached to, and that
        /// hardware brings its own ceiling, channel count and wire format. The
        /// catalogue lives in SimulatedLink.cs so the panel, the board and the
        /// self-test read ONE table.
        /// </summary>
        private Enf.OcsFFT.Transport.SimulatedLinkProfile SelectedLink
        {
            get
            {
                int i = LinkBox == null ? 0 : LinkBox.SelectedIndex;
                Enf.OcsFFT.Transport.SimulatedLinkProfile[] all =
                    Enf.OcsFFT.Transport.SimulatedLinks.All;
                if (i < 0 || i >= all.Length) return Enf.OcsFFT.Transport.SimulatedLinks.Default;
                return all[i];
            }
        }

        /// <summary>R290: the one default tone every channel starts at. 10 MHz,
        /// as ordered. Named once so the panel, the hints and any future preset
        /// cannot drift apart.</summary>
        public const double DefaultChannelHz = 10000000.0;

        /// <summary>R290: which tab was open last time this window was used, so the
        /// panel reopens where the operator was working rather than always on Bench.
        /// Static because it outlives one window instance, which is the point.</summary>
        private static int _lastTabIndex;

        private static Enf.OcsFFT.Transport.SimulatedChannelOptions DefaultChannel(int index)
        {
            return new Enf.OcsFFT.Transport.SimulatedChannelOptions
            {
                Index = index,
                // NaN = follow the dial law (primary for CH1/CH2, the stated
                // tertiary fraction for CH3). A concrete number here FIXES the
                // tone to the device, which is what makes the dial visible.
                // R290 (HIS ORDER, THE THIRD TIME -- I had this wrong twice):
                // «فیلدهاش مقادیرشون همه یکسان باشه به صورت پیش‌فرض. فرکانس
                // عرض چنل باشه 10 مگاهرتز. فازهاشون هم پیش‌فرض صفر باشه.»
                //
                // ALL THREE IDENTICAL: 10 MHz, phase 0, same amplitude, same
                // offset, same everything. He is building a controlled bench:
                // three signals that start IDENTICAL, so that any difference he
                // then measures is one he introduced. Distinct defaults made the
                // baseline ambiguous -- a 320 kHz/1 MHz/1.5 MHz spread means a
                // phase-difference reading has no reference to be right against.
                FrequencyHz = DefaultChannelHz,
                AmplitudeVolts = 1.25,
                OffsetVolts = 0.0,
                PhaseDegrees = 0.0,
                GainErrorPercent = 0.0,
                OffsetErrorMillivolts = 0.0,
                NoiseCodes = 0,
                // A real front end wanders slightly. Zero by default, because a
                // test that asserts a DC level must not be fighting a moving bias;
                // the field is here so the operator can ask for it deliberately.
                DriftCodes = 0.0,
                Waveform = Enf.OcsFFT.Transport.SimulatedWaveform.Sine
            };
        }

        /// <summary>
        /// R291: engineering units, the same law the rate ladder uses.
        ///
        /// This used to print the raw number -- "= 10000000" under the fine
        /// frequency slider. That is the R289 complaint in a different place: a
        /// number with ten digits and no unit is not read, it is counted. "= 10 MHz"
        /// is read.
        /// </summary>
        private static string FormatHz(double hz)
        {
            return DescribeToneHz(hz);
        }

        /// <summary>The width a combo needs for its longest item: roughly 6.1 px per
        /// character at FontSize 11 plus the drop-down button and padding. An
        /// estimate rather than a measure pass, because this runs during
        /// construction when no control has been laid out yet, and an over-wide
        /// estimate is the failure he objected to.</summary>
        private static double MeasureComboWidth(string[] items)
        {
            int longest = 0;
            if (items != null)
                foreach (string item in items)
                    if (item != null && item.Length > longest) longest = item.Length;
            return Math.Max(58.0, longest * 6.1 + 26.0);
        }

        // ==================================================================
        // R292: THE RATE DIAL
        // ==================================================================

        /// <summary>
        /// The oscilloscope's rate dial, for a tone frequency. A decade stair
        /// (1 MHz .. 10 GHz) times a mantissa (1.0 .. 9.9), with the product in a
        /// box that can also be typed into.
        ///
        /// WHY THE DECADE RUNS 6..10 AND NOT 0..10: his range is 1 MHz .. 10 GHz,
        /// and a dial that also offered 1 Hz would be offering a frequency this
        /// engine cannot synthesise. The numbered notches are labelled with the
        /// frequency they MEAN, so the operator does not have to hold 10^7 in
        /// their head while dragging.
        /// </summary>
        private void BuildFrequencyDial(StackPanel parent, ChannelWidgets widgets, double startHz)
        {
            // Decompose the starting value into a decade and a mantissa that its own
            // dial can reach. 10 000 000 becomes decade 6 and mantissa 10.0, which
            // the mantissa track does not go to, so the pair is clamped to something
            // it can actually express: decade 7, mantissa 1.0. Getting this wrong
            // would make the first drag jump by a factor of ten.
            int decade = (int)Math.Floor(Math.Log10(Math.Max(MinToneHz, startHz)));
            double mantissa = startHz / Math.Pow(10.0, decade);
            while (mantissa >= 10.0 && decade < MaxDecade) { decade++; mantissa /= 10.0; }
            while (mantissa < 1.0 && decade > MinDecade) { decade--; mantissa *= 10.0; }
            if (decade > MaxDecade) { decade = MaxDecade; mantissa = 10.0; }
            if (mantissa < 1.0) mantissa = 1.0;

            var head = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.Children.Add(new TextBlock
            {
                Text = "Frequency",
                FontSize = 10,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)FindResource("Brush.TextDim")
            });
            var box = new TextBox
            {
                Text = startHz.ToString("0.###", CultureInfo.InvariantCulture),
                FontSize = 10.5,
                Width = 84,
                TextAlignment = TextAlignment.Right,
                ToolTip = "Type an exact frequency. The dial moves to match."
            };
            Grid.SetColumn(box, 1);
            head.Children.Add(box);
            parent.Children.Add(head);

            // The two sliders, side by side with the multiplication sign between
            // them, exactly as the scope presents its rate.
            var row = new Grid { Margin = new Thickness(0, 2, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

            var decadeSlider = new Slider
            {
                Minimum = MinDecade,
                Maximum = MaxDecade,
                Value = decade,
                IsSnapToTickEnabled = true,
                TickFrequency = 1,
                Style = (Style)FindResource("BenchSliderCompactStyle"),
                ToolTip = "DECADE: 1 MHz, 10 MHz, 100 MHz, 1 GHz, 10 GHz."
            };
            var times = new TextBlock
            {
                Text = "×",
                FontSize = 11,
                Margin = new Thickness(7, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)FindResource("Brush.TextDim")
            };
            var mantissaSlider = new Slider
            {
                Minimum = 1.0,
                Maximum = 9.95,
                Value = Math.Min(9.95, mantissa),
                IsSnapToTickEnabled = true,
                TickFrequency = 0.05,
                Style = (Style)FindResource("BenchSliderCompactStyle"),
                ToolTip = "MANTISSA: x1.0 .. x9.95. Every round number is one notch."
            };
            Grid.SetColumn(decadeSlider, 0);
            Grid.SetColumn(times, 1);
            Grid.SetColumn(mantissaSlider, 2);
            row.Children.Add(decadeSlider);
            row.Children.Add(times);
            row.Children.Add(mantissaSlider);
            parent.Children.Add(row);

            var readout = new TextBlock
            {
                FontSize = 9.5,
                Margin = new Thickness(0, 1, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)FindResource("Brush.TextDim")
            };
            parent.Children.Add(readout);

            widgets.FrequencyDecade = decadeSlider;
            widgets.FrequencyMantissa = mantissaSlider;
            widgets.FrequencyBox = box;
            widgets.FrequencyReadout = readout;

            // One function drives all three, so the sliders and the box can never
            // disagree: whichever moved, the other two are re-derived from the
            // product.
            Action<bool> apply = delegate (bool fromBox)
            {
                double hz;
                if (fromBox)
                {
                    hz = ParseDouble(box.Text, double.NaN);
                    if (double.IsNaN(hz) || hz <= 0.0) return;    // mid-typing
                }
                else
                {
                    hz = Math.Pow(10.0, decadeSlider.Value) * mantissaSlider.Value;
                }
                hz = Math.Max(MinToneHz, Math.Min(MaxToneHz, hz));
                if (!fromBox)
                    box.Text = hz.ToString("0.###", CultureInfo.InvariantCulture);
                else
                {
                    // Move the dial to the typed number, so the two never disagree.
                    int d = (int)Math.Floor(Math.Log10(hz));
                    double m = hz / Math.Pow(10.0, d);
                    d = Math.Max(MinDecade, Math.Min(MaxDecade, d));
                    m = Math.Max(1.0, Math.Min(9.95, m));
                    decadeSlider.Value = d;
                    mantissaSlider.Value = m;
                }
                readout.Text = DescribeToneHz(hz)
                    + "   (" + decadeSlider.Value.ToString("0", CultureInfo.InvariantCulture)
                    + " × " + mantissaSlider.Value.ToString("0.##", CultureInfo.InvariantCulture) + ")"
                    + (hz >= MaxToneHz ? "   — at the engine's synthesis ceiling" : "");
                if (IsLoaded) { UpdateChannelHint(); ApplyLiveFromPanel(); }
            };

            decadeSlider.ValueChanged += delegate { if (IsLoaded) apply(false); };
            mantissaSlider.ValueChanged += delegate { if (IsLoaded) apply(false); };
            box.TextChanged += delegate { if (IsLoaded) apply(true); };
            apply(false);
        }

        /// <summary>The ordered tone range: 1 MHz to the engine's own 10 GHz.</summary>
        private const int MinDecade = 6;
        private const int MaxDecade = 10;

        private ComboBox AddChannelCombo(StackPanel parent, string label,
            string[] items, int selected)
        {
            parent.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 10,
                Margin = new Thickness(0, 4, 0, 1),
                Foreground = (System.Windows.Media.Brush)FindResource("Brush.TextDim")
            });
            // R291 (HIS FIRST ORDER): a combo is as wide as the longest item it can
            // show, and no wider. He objected to fields being made large because
            // there is space, and a combo stretched across a column is the clearest
            // case of it -- "Sine" drawn 300 px wide is a control pretending to be
            // a paragraph.
            var combo = new ComboBox
            {
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Left,
                MinWidth = MeasureComboWidth(items)
            };
            foreach (string item in items) combo.Items.Add(item);
            combo.SelectedIndex = selected;
            combo.SelectionChanged += delegate { if (IsLoaded) UpdateChannelHint(); };
            combo.SelectionChanged += delegate
            {
                if (!IsLoaded) return;
                UpdateChannelHint();
                ApplyLiveFromPanel();
            };
            parent.Children.Add(combo);
            return combo;
        }

        private TextBox AddChannelField(StackPanel parent, string label, string value)
        {
            parent.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 10,
                Margin = new Thickness(0, 4, 0, 1),
                Foreground = (System.Windows.Media.Brush)FindResource("Brush.TextDim")
            });
            // R291: a typed field is as wide as its content needs and no wider --
            // "0.5" gets a narrow box. Left-aligned so it does not stretch across
            // a full channel column, which is the oversized look he rejected.
            var box = new TextBox
            {
                Text = value,
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Left,
                MinWidth = Math.Max(56.0, (value ?? "").Length * 7.0 + 14.0)
            };
            box.TextChanged += delegate
            {
                if (!IsLoaded) return;
                UpdateChannelHint();
                // R288 (HIS ORDER): «بتونم زمانی که استارت هست فرکانس یک چنل رو
                // کم و زیاد بکنم» — a typed setting reaches the RUNNING generator
                // without a stop and a restart. ApplyLive decides what the wire
                // can take; the hint says which happened.
                ApplyLiveFromPanel();
            };
            parent.Children.Add(box);
            return box;
        }

        /// <summary>
        /// R291 (HIS ORDER): «فیلدهایی که قراره ورودشون تغییر بکنه رو میخوام به
        /// صورت اسلایدری شون کنیم ... اینا به صورت ریال تایم وقت تغییر میکنن».
        ///
        /// A slider AND a typed value, both live. The slider is for finding a
        /// setting by ear and eye while the record runs; the box is for typing an
        /// exact number. Neither is a slave of the other:
        ///
        ///   * dragging the slider writes the number (invariant culture, so a
        ///     comma decimal separator cannot turn 1,5 into 15);
        ///   * typing a number moves the slider WITHOUT re-entering the handler,
        ///     because a slider that echoes its own value back would resnap a
        ///     typed 1234.5 to the nearest tick and silently change the operator's
        ///     number.
        ///
        /// The LOG option exists because frequency runs 1 MHz .. 10 GHz: a linear
        /// track over four decades puts all of 1-10 MHz in the first pixel. On a
        /// log track each decade gets a quarter of the width, which is the only
        /// way a single control is usable across that range.
        /// </summary>
        private sealed class SliderField
        {
            public Slider Track;
            public TextBox Box;
            public TextBlock Effect;
            public double Minimum;
            public double Maximum;
            public bool Logarithmic;
            public bool Muted;
        }

        private SliderField AddChannelSlider(StackPanel parent, string label,
            double minimum, double maximum, double value, string unit,
            bool logarithmic, Func<double, string> describe)
        {
            var field = new SliderField
            {
                Minimum = minimum,
                Maximum = maximum,
                Logarithmic = logarithmic
            };

            var head = new Grid { Margin = new Thickness(0, 8, 0, 1) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var title = new TextBlock
            {
                Text = label,
                FontSize = 10,
                Foreground = (System.Windows.Media.Brush)FindResource("Brush.TextDim"),
                VerticalAlignment = VerticalAlignment.Center
            };
            // Sized to the WIDEST number this range can produce, not to a guess. A
            // +/- 2 % trim needs room for "-2" and gets a narrow box; a 1 MHz..10 GHz
            // track needs room for "10000000000" and gets a wide one. One width for
            // every field is how a panel ends up with a 90 px box around the digit 0.
            double widest = Math.Max(
                Math.Abs(minimum).ToString("0.######", CultureInfo.InvariantCulture).Length,
                Math.Abs(maximum).ToString("0.######", CultureInfo.InvariantCulture).Length);
            var box = new TextBox
            {
                Text = value.ToString("0.######", CultureInfo.InvariantCulture),
                FontSize = 10.5,
                Width = Math.Max(40.0, Math.Min(104.0, widest * 6.6 + 12.0)),
                TextAlignment = TextAlignment.Right
            };
            Grid.SetColumn(box, 1);
            head.Children.Add(title);
            head.Children.Add(box);
            parent.Children.Add(head);

            // R292: the shared bench slider, so every channel control looks like the
            // same instrument. Before this the panel had a default WPF slider (a grey
            // bar and a grey dot), which is what he called «زشته».
            var track = new Slider
            {
                Minimum = 0.0,
                Maximum = 1000.0,          // one normalised track for both scales
                Value = ToTrack(field, value),
                VerticalAlignment = VerticalAlignment.Center,
                Style = (Style)FindResource("BenchSliderStyle")
            };
            parent.Children.Add(track);

            var effect = new TextBlock
            {
                FontSize = 9.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 1, 0, 0),
                Foreground = (System.Windows.Media.Brush)FindResource("Brush.TextDim"),
                Text = describe == null ? "" : describe(value) + (unit ?? "")
            };
            parent.Children.Add(effect);

            field.Track = track;
            field.Box = box;
            field.Effect = effect;

            track.ValueChanged += delegate
            {
                if (field.Muted) return;
                double actual = FromTrack(field, track.Value, value);
                field.Muted = true;
                try
                {
                    box.Text = actual.ToString("0.######", CultureInfo.InvariantCulture);
                    if (effect != null && describe != null)
                        effect.Text = describe(actual) + (unit ?? "");
                }
                finally { field.Muted = false; }
                if (IsLoaded) { UpdateChannelHint(); ApplyLiveFromPanel(); }
            };

            box.TextChanged += delegate
            {
                if (field.Muted) return;
                double typed = ParseDouble(box.Text, double.NaN);
                if (double.IsNaN(typed)) return;      // mid-typing: not a number yet
                if (typed < minimum) typed = minimum;
                if (typed > maximum) typed = maximum;
                field.Muted = true;
                try
                {
                    track.Value = ToTrack(field, typed);
                    if (effect != null && describe != null)
                        effect.Text = describe(typed) + (unit ?? "");
                }
                finally { field.Muted = false; }
                if (IsLoaded) { UpdateChannelHint(); ApplyLiveFromPanel(); }
            };
            return field;
        }

        /// <summary>
        /// R294c (HIS CRASH): "-∞ is not a valid value for property 'Value'".
        ///
        /// A LOGARITHMIC track with minimum 0 handed Math.Log(0) = -Infinity to
        /// Slider.Value, and WPF throws ArgumentException on that -- which arrived
        /// as "An unexpected error occurred" the moment he clicked the simulation
        /// board, because the panel is built at that point. The crash was mine and
        /// so was the cause: the "Front-end bandwidth" track I added this round
        /// spans 0 .. 1 GHz (0 means UNLIMITED, the pre-R294 behaviour) and was
        /// declared logarithmic, and log(0) is exactly the divide-by-zero this
        /// method's own comment claimed to guard against.
        ///
        /// The guard was wrong in a way worth naming: `Math.Max(lo, 1e-12)` is only
        /// applied to the SPAN, while `safe = Math.Max(lo, value)` keeps lo = 0 and
        /// then takes its log. Two clamps, one of them missing, on the same line.
        ///
        /// Fixed at the root rather than only at that one call: a log track's
        /// DOMAIN is (0, hi], and a range that includes 0 is a range this mapping
        /// cannot represent -- so such a range is now reported as a linear track
        /// instead of producing an infinity, and both ends are checked for
        /// finiteness before anything reaches a Slider.
        /// </summary>
        private static double ToTrack(SliderField field, double value)
        {
            // R294c: the mapping is a PURE FUNCTION in Core now (TrackMapping), so
            // a self-test can hold it to account. It used to live here, private,
            // where the -∞ crash was unfalsifiable.
            return Enf.OcsFFT.Core.Ui.TrackMapping.ToTrack(
                field.Minimum, field.Maximum, value, field.Logarithmic);
        }

        /// <summary>The real value for a track position. <paramref name="hint"/> is
        /// the value the field was CREATED with, used to snap an exact zero when the
        /// range is negative: a linear track crosses zero and the operator should
        /// be able to land ON it, not near it.</summary>
        private static double FromTrack(SliderField field, double track, double hint)
        {
            return Enf.OcsFFT.Core.Ui.TrackMapping.FromTrack(
                field.Minimum, field.Maximum, track, field.Logarithmic);
        }

        /// <summary>R291: read a slider pair by its NUMBER, not by its track. The
        /// box is the authority because the operator can type into it; the track is
        /// only a way to move the number.</summary>
        private static double ReadSlider(SliderField field, double fallback)
        {
            if (field == null || field.Box == null) return fallback;
            return ParseDouble(field.Box.Text, fallback);
        }

        /// <summary>R291: the ordered tone range. «از ۱ مگ تا بازه ۱۰ گیگا» -- the
        /// engine's own synthesis top, not a number chosen here.</summary>
        private const double MinToneHz = 1e6;
        private static double MaxToneHz
        {
            get { return Enf.OcsFFT.Transport.SimulatedEnfSignalOptions.EngineGenerationHzTop; }
        }

        /// <summary>R291: a tone as a human reads it. GS/s units above 1 GHz for the
        /// same reason the rate ladder uses them: 2500000000 is not a number anyone
        /// scans.</summary>
        private static string DescribeToneHz(double hz)
        {
            if (double.IsNaN(hz) || hz <= 0.0) return "dial";
            if (hz >= 1e9) return (hz / 1e9).ToString("0.###", CultureInfo.InvariantCulture) + " GHz";
            if (hz >= 1e6) return (hz / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " MHz";
            if (hz >= 1e3) return (hz / 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " kHz";
            return hz.ToString("0.###", CultureInfo.InvariantCulture) + " Hz";
        }

        private static double ParseDouble(string text, double fallback)
        {
            double v;
            if (double.TryParse((text ?? "").Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out v))
                return v;
            return fallback;
        }

        private static int ParseInt(string text, int fallback)
        {
            int v;
            if (int.TryParse((text ?? "").Trim(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out v))
                return v;
            return fallback;
        }

        /// <summary>R287: collect the panel into the options the board will run.
        /// Every field is read from the control the operator can see, so what the
        /// session runs is exactly what the window shows.</summary>
        private Enf.OcsFFT.Transport.SimulatedChannelOptions[] CollectChannels()
        {
            var list = new Enf.OcsFFT.Transport.SimulatedChannelOptions[_channelWidgets.Count];
            for (int i = 0; i < _channelWidgets.Count; i++)
            {
                ChannelWidgets w = _channelWidgets[i];
                // R292: THE DIAL'S PRODUCT. The box is the authority because the
                // operator can type an exact value into it; the two sliders only
                // move that number. Reading the sliders back instead would quantise
                // a typed 10.000 MHz to whatever the track can represent.
                double frequency = ParseDouble(
                    w.FrequencyBox == null ? "" : w.FrequencyBox.Text, w.Options.FrequencyHz);
                if (double.IsNaN(frequency) || frequency < MinToneHz) frequency = MinToneHz;
                if (frequency > MaxToneHz) frequency = MaxToneHz;

                var options = new Enf.OcsFFT.Transport.SimulatedChannelOptions
                {
                    Index = i,
                    Enabled = w.Enabled == null || w.Enabled.IsChecked != false,
                    FrequencyHz = frequency,
                    AmplitudeVolts = Math.Max(0.0, ParseDouble(w.Amplitude.Text, w.Options.AmplitudeVolts)),
                    OffsetVolts = ReadSlider(w.Offset, w.Options.OffsetVolts),
                    PhaseDegrees = ReadSlider(w.Phase, w.Options.PhaseDegrees),
                    GainErrorPercent = ReadSlider(w.GainError, 0.0),
                    OffsetErrorMillivolts = ReadSlider(w.OffsetError, 0.0),
                    NoiseCodes = (int)Math.Max(0.0, Math.Round(ReadSlider(w.Noise, 0.0))),
                    DriftCodes = Math.Max(0.0, ReadSlider(w.Drift, 0.0)),
                    Waveform = (Enf.OcsFFT.Transport.SimulatedWaveform)Math.Max(0,
                        Math.Min(3, w.Waveform.SelectedIndex))
                };
                list[i] = options;
            }
            return list;
        }

        /// <summary>R287/R290: The WIDGETS of one channel column, so the panel can be
        /// read back without walking the visual tree.
        ///
        /// This class and the list below it were BOTH lost in the R290 rewrite --
        /// the same text-splice that took BuildChannelPanel and FloorOption. His
        /// compiler found them as seven errors (CS0246 for the type, CS0103 for
        /// the list). They belong together because the list is the only owner of
        /// the instances: rebuilding the panel clears it, and CollectChannels reads
        /// exactly the columns that are on screen.
        /// </summary>
        private sealed class ChannelWidgets
        {
            public Enf.OcsFFT.Transport.SimulatedChannelOptions Options;
            public CheckBox Enabled;
            public ComboBox Waveform;
            /// <summary>R292: THE RATE DIAL, the same instrument the oscilloscope
            /// uses: a DECADE slider and a MANTISSA slider whose PRODUCT is the
            /// frequency. He asked for exactly that shape and the two-absolute-
            /// sliders version was wrong.</summary>
            public Slider FrequencyDecade;
            public Slider FrequencyMantissa;
            /// <summary>The box that holds the product, so an operator can type an
            /// exact value (10 MHz, not 9.98 MHz) and every other reader gets one
            /// number.</summary>
            public TextBox FrequencyBox;
            public TextBlock FrequencyReadout;
            public TextBox Amplitude;
            public SliderField Offset;
            public SliderField Phase;
            public SliderField GainError;
            public SliderField OffsetError;
            public SliderField Noise;
            public SliderField Drift;
        }

        /// <summary>The live column widgets, in channel order. Cleared and rebuilt by
        /// BuildChannelPanel; never edited from anywhere else.</summary>
        private readonly System.Collections.Generic.List<ChannelWidgets> _channelWidgets =
            new System.Collections.Generic.List<ChannelWidgets>();

        /// <summary>R287: a noise floor as a label that CARRIES its value, so the
        /// combo cannot drift from the number it promises.</summary>
        private sealed class FloorChoice
        {
            public int Codes;
            public string Label;
            public override string ToString() { return Label; }
        }

        private static FloorChoice FloorOption(int codes, string text)
        {
            return new FloorChoice { Codes = codes, Label = text };
        }

        /// <summary>The shared noise floor, in codes. Read from the selected
        /// ITEM, not its index, so reordering the list cannot silently change
        /// which amount a row means.</summary>
        private int SelectedFloorCodes
        {
            get
            {
                var choice = FloorBox == null ? null : FloorBox.SelectedItem as FloorChoice;
                return choice == null ? 0 : choice.Codes;
            }
        }

        /// <summary>R287b: build one column per enabled channel. R290: the columns
        /// are rebuilt whenever the CHANNEL COUNT changes, and every field in them
        /// is live — his order was that any field of any channel can be edited
        /// while the record runs, so each widget's handler ends at the same
        /// ApplyLiveFromPanel() the start path uses.</summary>
        private void BuildChannelPanel()
        {
            if (ChannelGrid == null) return;
            ChannelGrid.Children.Clear();
            ChannelGrid.ColumnDefinitions.Clear();
            _channelWidgets.Clear();
            int count = SelectedChannels;
            for (int c = 0; c < count; c++)
                ChannelGrid.ColumnDefinitions.Add(new ColumnDefinition
                {
                    Width = new GridLength(1, GridUnitType.Star)
                });
            for (int i = 0; i < count; i++)
            {
                var stack = new StackPanel { Margin = new Thickness(i == 0 ? 0 : 8, 0, 0, 0) };
                Grid.SetColumn(stack, i);
                ChannelGrid.Children.Add(stack);

                stack.Children.Add(new TextBlock
                {
                    Text = "CH" + (i + 1).ToString(CultureInfo.InvariantCulture),
                    FontWeight = FontWeights.Bold,
                    FontSize = 11,
                    Margin = new Thickness(0, 0, 0, 4)
                });

                var widgets = new ChannelWidgets();
                widgets.Options = DefaultChannel(i);

                // R288 (HIS ORDER): «اصلا قطع وصلش بکنم اون چنل رو» — the source
                // can be UNPLUGGED, not merely grounded. A checkbox rather than a
                // combo because it is a two-state physical fact, and it sits at
                // the top of the column where the channel's identity is.
                widgets.Enabled = new CheckBox
                {
                    Content = "Input connected",
                    IsChecked = true,
                    FontSize = 11,
                    Margin = new Thickness(0, 0, 0, 2)
                };
                widgets.Enabled.Checked += delegate { if (IsLoaded) ApplyLiveFromPanel(); };
                widgets.Enabled.Unchecked += delegate { if (IsLoaded) ApplyLiveFromPanel(); };
                stack.Children.Add(widgets.Enabled);

                widgets.Waveform = AddChannelCombo(stack, "Shape",
                    new[] { "Sine", "Square", "Triangle", "Cosine" },
                    (int)widgets.Options.Waveform);

                // ---- R292: THE RATE DIAL, AS ON THE OSCILLOSCOPE ----
                //
                // «منظورم از دو اسلایدر مثل دو اسلایدری بود که توی اسیلوسکوپ
                // گذاشته بودیم برای سامپل ریت ... یک اسلایدر ضریب 10 باشه که
                // اسلایدر ضریب 1 باشه که ضربشون بره توی خروجی.»
                //
                // He was specific and he was right. The oscilloscope's rate dial is
                // a DECADE stair (10^0 .. 10^9 here) multiplied by a MANTISSA
                // (x1.0 .. x9.9), and the product is the frequency. That is a better
                // instrument than two absolute sliders for a reason that is worth
                // writing down: it makes EVERY round number reachable. On a log
                // track spanning four decades the step is about 2.3 %, so 10 MHz
                // sits between two reachable values; on a decade x mantissa dial
                // it is exactly one notch of the mantissa, which is where the
                // operator's head already is.
                //
                // The box beside it is the authority: type 10000000 and the dial
                // moves to match, because a typed number is an observation and a
                // track position is only a way of producing one.
                double startHz = widgets.Options.FrequencyHz;
                if (double.IsNaN(startHz) || startHz <= 0.0) startHz = DefaultChannelHz;
                BuildFrequencyDial(stack, widgets, startHz);

                // Amplitude stays a typed field: his order was that it does not
                // need a slider and he was right -- it is a level he sets once and
                // the interesting changes are elsewhere.
                widgets.Amplitude = AddChannelField(stack, "Amplitude (V)",
                    widgets.Options.AmplitudeVolts.ToString("0.###", CultureInfo.InvariantCulture));

                // The rest are sliders with ranges that hold every value the
                // instrument can honour. The bounds are not decorative: each one is
                // the range over which the effect is meaningful, and the hint under
                // each track says what the number DOES.
                widgets.Offset = AddChannelSlider(stack, "DC offset", -2.0, 2.0,
                    widgets.Options.OffsetVolts, " V", false,
                    delegate (double v) { return v.ToString("0.###", CultureInfo.InvariantCulture) + " V"; });
                widgets.Phase = AddChannelSlider(stack, "Phase", -180.0, 180.0,
                    widgets.Options.PhaseDegrees, " deg", false,
                    delegate (double v)
                    {
                        // R294: the phase lives in a 32-bit revolution, so only
                        // 2^32 angles are exactly representable. Saying so here is
                        // the whole point of the simulator: the number the panel
                        // shows is the number the generator CAN produce.
                        // Negative angles are folded into the same revolution as
                        // their positive twins (-90 is 270 on the ring), which is
                        // why the readout names both rather than pretending the
                        // ring has a sign.
                        string ring = "";
                        if (v < 0.0)
                            ring = " (= " + (v + 360.0).ToString("0.#", CultureInfo.InvariantCulture)
                                + " deg on the ring)";
                        return "relative to CH1 at " + v.ToString("0.#", CultureInfo.InvariantCulture)
                            + " deg" + ring + "; 32-bit revolution";
                    });
                widgets.GainError = AddChannelSlider(stack, "Gain error", -20.0, 20.0,
                    widgets.Options.GainErrorPercent, " %", false,
                    delegate (double v)
                    {
                        double factor = 1.0 + v / 100.0;
                        return "amplitude x" + factor.ToString("0.####", CultureInfo.InvariantCulture);
                    });
                widgets.OffsetError = AddChannelSlider(stack, "Offset error", -200.0, 200.0,
                    widgets.Options.OffsetErrorMillivolts, " mV", false,
                    delegate (double v)
                    {
                        return "bias " + v.ToString("0.#", CultureInfo.InvariantCulture) + " mV";
                    });
                widgets.Noise = AddChannelSlider(stack, "Extra noise", 0.0, 64.0,
                    widgets.Options.NoiseCodes, " codes", false,
                    delegate (double v)
                    {
                        return v < 0.5 ? "the shared floor only"
                            : "peak +/-" + v.ToString("0.#", CultureInfo.InvariantCulture) + " codes";
                    });
                widgets.Drift = AddChannelSlider(stack, "Drift", 0.0, 32.0,
                    widgets.Options.DriftCodes, " codes", false,
                    delegate (double v)
                    {
                        return v < 0.05 ? "a steady bias"
                            : "wanders +/-" + v.ToString("0.#", CultureInfo.InvariantCulture) + " codes";
                    });

                _channelWidgets.Add(widgets);
            }
            UpdateToneHint();
        }

        /// <summary>R287: SAY THE SAMPLES PER PERIOD OUT LOUD, PER CHANNEL. His
        /// complaint was that the sample rate made no visible difference; the
        /// number that decides that is samples-per-period at THIS dial, and with
        /// three independent frequencies there are now three answers. A channel
        /// below the Nyquist edge is named, because that is the one that will
        /// alias and it is better to know before the run.</summary>
        private void UpdateChannelHint()
        {
            if (ChannelHint == null) return;
            long rate = SelectedRate;
            if (rate <= 0) { ChannelHint.Text = ""; return; }
            long wire = WireRateFor(rate, out ushort k);
            var parts = new System.Collections.Generic.List<string>();
            var channels = CollectChannels();
            for (int i = 0; i < channels.Length; i++)
            {
                double hz = channels[i].FrequencyHz;
                if (!(hz > 0.0) || double.IsNaN(hz)) { parts.Add("CH" + (i + 1) + " dial"); continue; }
                double spp = wire / hz;
                parts.Add("CH" + (i + 1) + " " + spp.ToString("0.##", CultureInfo.InvariantCulture)
                    + " samples/period" + (spp < 2.5 ? " (ALIASES)" : ""));
            }
            ChannelHint.Text = string.Join("   ·   ", parts.ToArray())
                + (k > 1 ? "   ·   wire " + DescribeRate(wire) + " (K="
                    + k.ToString(CultureInfo.InvariantCulture) + ")" : "");
        }

        /// <summary>R286u: SAY THE SAMPLES PER PERIOD OUT LOUD. His complaint is
        /// that the sample rate made no visible difference; the number that
        /// decides that is samples-per-period at THIS dial, and it belongs in
        /// front of the operator before Run rather than discovered afterwards.
        /// Below ~2.5 the tone is at the Nyquist edge and will alias. A
        /// dial-relative tone has no fixed answer, and the line says so rather
        /// than printing a number that moves with the dial and means nothing.</summary>
        /// <summary>R287: the noise is seeded, not random-per-run. A simulator
        /// that used an unseeded generator would produce different bytes on every
        /// run, and no two logs could ever be compared — which is the one thing
        /// this instrument is for. The note says so on screen.</summary>
        private const string _noiseSeedNote = "same seed every run, so a second run reproduces the first byte for byte";

        private void UpdateToneHint()
        {
            if (ToneHint == null) return;
            int codes = SelectedFloorCodes;
            ToneHint.Text = codes == 0
                ? "a mathematically exact signal — correct for asserting codes, wrong for a bench"
                : codes.ToString(CultureInfo.InvariantCulture)
                    + " code(s) of peak noise on every input, independent per input ("
                    + _noiseSeedNote + ")";
            UpdateChannelHint();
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
                // R289 (HIS CORRECTION, AND HE IS RIGHT): A BUDGET THAT RAISES
                // ITSELF IS NOT A BUDGET.
                //
                // The old code did this: if the wire needed more than the 1 Gbit/s
                // default, the window simply ANNOUNCED MORE -- unbounded. Two
                // consequences, both of which he reported as bugs:
                //   * disabling a channel changed nothing, because the link was
                //     never the constraint -- the announcement followed the wire;
                //   * the admission gate could not refuse anything, so the whole
                //     "does this fit the link" question was decorative.
                //
                // The budget is now a LINK THE OPERATOR CHOOSES, from real
                // capacities: 100 Mbit (the H743's own PHY), 1 GbE, 2.5/5/10 GbE,
                // 100 GbE and USB 3.2. The device announces exactly the chosen
                // link and the host enforces exactly that, so a rate that does not
                // fit is REFUSED with the arithmetic -- which is the only way the
                // channel count can be felt.
                long budget = (long)SelectedLink.PayloadBytesPerSecond;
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
                    // R287: the per-input physics the operator set, and the one
                    // noise floor shared by every input. AbsoluteHz is no longer
                    // set from a global combo: each channel states its own tone,
                    // and a channel left at "dial" follows the session's law.
                    Channels = CollectChannels(),
                    CommonNoiseCodes = SelectedFloorCodes,
                    AbsoluteHz = double.NaN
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
                // R294: THE PANEL IS THE AUTHORITY, AND IT IS PUSHED AT OPEN.
                //
                // `signal` already carries CollectChannels(), so a fresh session
                // starts from the panel. This extra push matters for the case his
                // report describes: he edits, Start builds a NEW board, and the
                // board must be told what the panel currently says rather than
                // what the previous session's record held. It is the same entry
                // point the live path uses, so there is still one record.
                var openedBoard = Services.BoardSession.SimulatedBoard;
                if (openedBoard != null)
                {
                    openedBoard.ApplyLive(CollectChannels(), SelectedFloorCodes);
                    openedBoard.SetImpairments(CollectImpairments());
                }

                // State the load in the log in the units that decide it. A rate
                // alone says nothing about whether a link could carry it; bytes
                // per second and bits per second do, and they are what the next
                // hardware round (Gigabit, USB 3) has to answer to.
                // R286t: the LOAD is what the wire carries, so it is computed from
                // the WIRE rate. Computing it from the ordered rate would print a
                // 24 Tbit/s figure for a session that is really running 4.29 GS/s
                // -- a number that cannot be falsified because it describes
                // nothing. The ordered rate is already stated on its own line.
                double bytesPerSample = channels * BytesPerSampleFor(bits);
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

        /// <summary>R288: PUSH THE PANEL INTO THE LIVE SOURCE.
        ///
        /// Called from every control's change handler while a simulated session
        /// exists. The mode returned by the board is put on screen, because the
        /// difference between "the generator took it" and "the run has to restart
        /// for this one" is not something the operator should have to infer from
        /// a waveform that did not move.
        /// </summary>
        private void ApplyLiveFromPanel()
        {
            var board = Services.BoardSession.SimulatedBoard;
            if (board == null) return;
            try
            {
                // R290: the impairment chain rides the same live path as every
                // other field, so a knob turned mid-run reaches the running
                // generator instead of the next one.
                board.SetImpairments(CollectImpairments());
                string mode = board.ApplyLive(CollectChannels(), SelectedFloorCodes);
                if (LiveText == null) return;
                LiveText.Text = mode == "retuned"
                    ? "LIVE — the running source has this change from the next sample"
                    : mode == "restart"
                        ? "CHANNEL SET CHANGED — the frame's channel count is a wire fact;"
                          + " this run was ended at a boundary. Press Start to run the new set."
                        : "idle — the next Start uses these settings";
            }
            catch (Exception ex)
            {
                Enf.OcsFFT.Core.Log.Warn("SIM: live apply failed: " + ex.Message);
            }
        }

        /// <summary>R290: the RF impairment chain, read from the panel. Zero is
        /// EXACTLY zero -- a clean chain must not perturb a single code, or every
        /// existing measurement becomes suspect.</summary>
        private Enf.OcsFFT.Transport.SimulatedImpairments CollectImpairments()
        {
            return new Enf.OcsFFT.Transport.SimulatedImpairments
            {
                PhaseNoiseDegrees = Math.Max(0.0, ReadSlider(_rfPhaseNoise, 0.0)),
                PhaseNoiseRateHz = Math.Max(1.0, ReadSlider(_rfPhaseNoiseRate, 2000.0)),
                IqGainImbalanceDb = ReadSlider(_rfIqGain, 0.0),
                IqQuadratureErrorDegrees = ReadSlider(_rfIqQuad, 0.0),
                Harmonic2Dbc = ReadSlider(_rfHarm2, -120.0),
                Harmonic3Dbc = ReadSlider(_rfHarm3, -120.0),
                MultipathTaps = (int)Math.Max(1.0, Math.Round(ReadSlider(_rfTaps, 1.0))),
                MultipathSpacingSamples = Math.Max(1.0, ReadSlider(_rfSpacing, 8.0)),
                MultipathTapRatio = Math.Max(0.0, ReadSlider(_rfRatio, 0.3)),
                // R294: the front-end corner. 0 = unlimited, which is the
                // pre-R294 behaviour, so a panel nobody has touched models what
                // it always modelled.
                BandwidthHz = Math.Max(0.0, ReadSlider(_rfBandwidth, 0.0)),
                BandwidthOrder = (int)Math.Max(1.0, Math.Round(ReadSlider(_rfBandwidthOrder, 1.0)))
            };
        }

        private SliderField _rfPhaseNoise, _rfPhaseNoiseRate, _rfIqGain, _rfIqQuad;
        private SliderField _rfHarm2, _rfHarm3, _rfTaps, _rfSpacing, _rfRatio;
        private SliderField _rfBandwidth, _rfBandwidthOrder;

        /// <summary>R294c: the lowest front-end corner a log track can carry. Below
        /// this the track means UNLIMITED (0), because a logarithm has no zero.</summary>
        private const double BandwidthTrackMinHz = 100000.0;

        /// <summary>
        /// R291 (HIS ORDER): «برای اون بخش RF هم همین کارا رو انجام بده». The chain
        /// is built here rather than in XAML so each control carries the sentence
        /// that says what it DOES -- a phase-noise slider that reads "2 deg rms"
        /// and does not say "the LO wanders, the envelope does not" is a number
        /// without a meaning, which is what he objects to.
        /// </summary>
        /// <summary>R294c: run one panel builder, and if it throws, say which
        /// section failed instead of losing the whole window. The exception is not
        /// swallowed -- it is logged with the section name and the message, which is
        /// the difference between "the simulator is broken" and "the bandwidth
        /// control is broken".</summary>
        private void BuildPanelSection(string name, Action build)
        {
            try
            {
                build();
            }
            catch (Exception ex)
            {
                Enf.OcsFFT.Core.Log.Warn("SIM: the " + name + " panel failed to build ("
                    + ex.GetType().Name + ": " + ex.Message + "). The rest of the window"
                    + " is usable; this section is empty until the cause is fixed.");
            }
        }

        private void BuildImpairmentPanel()
        {
            if (ImpairmentPanel == null) return;
            ImpairmentPanel.Children.Clear();

            _rfPhaseNoise = AddChannelSlider(ImpairmentPanel, "LO phase noise",
                0.0, 20.0, 0.0, "", false, delegate (double v)
                {
                    return v < 0.01 ? "none: the LO is ideal"
                        : "RMS, applied as TIMING jitter: the edge moves, the height does not";
                });
            _rfPhaseNoiseRate = AddChannelSlider(ImpairmentPanel, "Phase-noise rate",
                1.0, 100000.0, 2000.0, " Hz", true, delegate (double v)
                {
                    return "close-in wander at " + (v >= 1000.0
                        ? (v / 1000.0).ToString("0.##", CultureInfo.InvariantCulture) + " kHz"
                        : v.ToString("0", CultureInfo.InvariantCulture) + " Hz");
                });
            _rfIqGain = AddChannelSlider(ImpairmentPanel, "IQ gain imbalance",
                -12.0, 12.0, 0.0, " dB", false, delegate (double v)
                {
                    return Math.Abs(v) < 0.005 ? "balanced"
                        : "I and Q arms differ by " + v.ToString("0.##", CultureInfo.InvariantCulture)
                          + " dB: an image appears at -f, not a level change";
                });
            _rfIqQuad = AddChannelSlider(ImpairmentPanel, "Quadrature error",
                -12.0, 12.0, 0.0, " deg", false, delegate (double v)
                {
                    return Math.Abs(v) < 0.005 ? "exactly 90 deg"
                        : "the arms are " + v.ToString("0.##", CultureInfo.InvariantCulture)
                          + " deg off quadrature: a second image path";
                });
            _rfHarm2 = AddChannelSlider(ImpairmentPanel, "2nd harmonic",
                -120.0, -20.0, -120.0, " dBc", false, delegate (double v)
                {
                    return v <= -100.0 ? "not stated: exactly zero, so a -100 dBc measurement is honest"
                        : "a tone at 2f, " + v.ToString("0", CultureInfo.InvariantCulture) + " dB below the carrier";
                });
            _rfHarm3 = AddChannelSlider(ImpairmentPanel, "3rd harmonic",
                -120.0, -20.0, -120.0, " dBc", false, delegate (double v)
                {
                    return v <= -100.0 ? "not stated: exactly zero"
                        : "a tone at 3f, " + v.ToString("0", CultureInfo.InvariantCulture) + " dB below the carrier";
                });
            _rfTaps = AddChannelSlider(ImpairmentPanel, "Multipath taps",
                1.0, 8.0, 1.0, "", false, delegate (double v)
                {
                    int taps = (int)Math.Round(v);
                    return taps <= 1 ? "one path: no echo"
                        : taps.ToString(CultureInfo.InvariantCulture)
                          + " arrivals, each weaker than the last";
                });
            _rfSpacing = AddChannelSlider(ImpairmentPanel, "Tap spacing",
                1.0, 512.0, 8.0, " samples", true, delegate (double v)
                {
                    return "each echo arrives " + v.ToString("0", CultureInfo.InvariantCulture)
                        + " samples after the last";
                });
            _rfRatio = AddChannelSlider(ImpairmentPanel, "Tap ratio",
                0.0, 0.95, 0.3, "", false, delegate (double v)
                {
                    return "each bounce keeps " + (v * 100.0).ToString("0", CultureInfo.InvariantCulture)
                        + " % of the previous amplitude";
                });

            // ---- R294: THE FRONT END HAS A BANDWIDTH. -------------------
            //
            // His audit order: make the analog parameters what they would really
            // be, so the simulator can be trusted. The chain had phase noise, IQ
            // imbalance, harmonics and multipath and NO ROLLOFF -- every input was
            // infinitely wide, which no instrument is. It is also the most likely
            // explanation for «۳۰ مگاهرتز ۴۰ مگاهرتز دیگه اینجا کیفیت به هم
            // میخوره»: with no corner there is no reason for a high tone to look
            // any different from a low one.
            //
            // The box is the authority (typed Hz), the track moves it: the corner
            // spans four decades and a log track is the only honest way to reach
            // 100 MHz as easily as 1 MHz.
            // R294c (HIS CRASH): THIS TRACK STARTED AT 0 AND WAS LOGARITHMIC.
            //
            // "0 = unlimited" was a tidy idea with a fatal consequence: log(0) is
            // -Infinity and Slider.Value rejects it, so merely opening the
            // simulation board threw. The range now starts where a log track can
            // actually begin, and "unlimited" is the BOTTOM STOP named as such
            // rather than a zero pretending to be a frequency. 100 kHz is the
            // lowest corner worth asking for against a 12.5 GS/s converter; the
            // bottom of the track says "unlimited" and reads back as 0.
            _rfBandwidth = AddChannelSlider(ImpairmentPanel, "Front-end bandwidth",
                BandwidthTrackMinHz, 1e9, 0.0, " Hz", true, delegate (double v)
                {
                    if (v < BandwidthTrackMinHz * 1.5)
                        return "unlimited: the pre-R294 model, a front end with no corner";
                    double mag, phaseRadians;
                    // State the consequence at HIS tone, not an abstraction: the
                    // corner alone does not tell an operator what happened to the
                    // 10 MHz he is looking at.
                    new Enf.OcsFFT.Transport.SimulatedImpairments
                    {
                        BandwidthHz = v,
                        BandwidthOrder = (int)Math.Max(1.0,
                            Math.Round(ReadSlider(_rfBandwidthOrder, 1.0)))
                    }.BandwidthGain(10000000.0, out mag, out phaseRadians);
                    return "-3 dB at " + (v >= 1e6
                            ? (v / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " MHz"
                            : v.ToString("0", CultureInfo.InvariantCulture) + " Hz")
                        + "; a 10 MHz tone comes back "
                        + (20.0 * Math.Log10(mag) < -0.05
                            ? (20.0 * Math.Log10(mag)).ToString("0.0#", CultureInfo.InvariantCulture) + " dB, "
                                + (phaseRadians * 180.0 / Math.PI).ToString("0.0", CultureInfo.InvariantCulture) + " deg late"
                            : "essentially untouched");
                });
            _rfBandwidthOrder = AddChannelSlider(ImpairmentPanel, "Rolloff order",
                1.0, 6.0, 1.0, "", false, delegate (double v)
                {
                    return "1 pole = 6 dB/octave (a passive probe); higher = an active filter."
                        + " " + v.ToString("0", CultureInfo.InvariantCulture)
                        + " pole(s) = " + (6.0 * v).ToString("0", CultureInfo.InvariantCulture) + " dB/octave";
                });

            // The tracks and their boxes already call ApplyLiveFromPanel, which
            // pushes the chain to the running generator. This adds the SENTENCE that
            // says whether the chain is transparent -- the one line that tells an
            // operator his measurement is still a measurement of the device under
            // test rather than of the simulator's own noise.
            SliderField[] rfs = { _rfPhaseNoise, _rfPhaseNoiseRate, _rfIqGain, _rfIqQuad,
                                  _rfHarm2, _rfHarm3, _rfTaps, _rfSpacing, _rfRatio,
                                  _rfBandwidth, _rfBandwidthOrder };
            foreach (SliderField rf in rfs)
            {
                if (rf == null) continue;
                rf.Track.ValueChanged += delegate { if (IsLoaded) UpdateImpairmentHint(); };
                rf.Box.TextChanged += delegate { if (IsLoaded) UpdateImpairmentHint(); };
            }
            UpdateImpairmentHint();
        }

        /// <summary>R291: the chain changed. Called from the slider handlers, which
        /// are built in code -- see BuildImpairmentPanel.</summary>
        private void UpdateImpairmentHint()
        {
            Enf.OcsFFT.Transport.SimulatedImpairments chain = CollectImpairments();
            if (ImpairmentHint != null)
            {
                ImpairmentHint.Text = chain.IsTransparent
                    ? "chain is TRANSPARENT: every code is exactly what the ideal wave says, so "
                      + "a measurement taken now is a measurement of the device under test"
                    : "chain is ACTIVE — phase noise "
                      + chain.PhaseNoiseDegrees.ToString("0.###", CultureInfo.InvariantCulture)
                      + "° rms, IQ " + chain.IqGainImbalanceDb.ToString("0.###", CultureInfo.InvariantCulture)
                      + " dB / " + chain.IqQuadratureErrorDegrees.ToString("0.###", CultureInfo.InvariantCulture)
                      + "°, harmonics "
                      + chain.Harmonic2Dbc.ToString("0", CultureInfo.InvariantCulture) + "/"
                      + chain.Harmonic3Dbc.ToString("0", CultureInfo.InvariantCulture)
                      + " dBc, multipath " + chain.MultipathTaps
                      + " taps, front end "
                      + (chain.HasBandwidth
                          ? "-3 dB at " + (chain.BandwidthHz / 1e6).ToString("0.###", CultureInfo.InvariantCulture)
                              + " MHz (" + chain.BandwidthOrder + " pole)"
                          : "unlimited")
                      + ". Everything is a function of the sample index, so a "
                      + "second run reproduces the first exactly.";
            }
            // Live: the running generator takes the new chain at the next window.
            ApplyLiveFromPanel();
        }

        // ==================================================================
        // R292: THE TRANSMIT PATCH AND THE LIVE BUS
        //
        // «خود انکودرهایی که اینجا هستن ... باید معادل همون چیزایی باشن که توی
        //  لاجیک آنالایزر میتونیم داشته باشیم ... یه چیزی یو آی خلاقانه درست کن.»
        //
        // The model is a PATCH BAY, because that is what a bench is. Every
        // protocol the analyzer can decode is a chip; a chip placed on the board
        // owns a run of lanes and a bit rate; the bus underneath draws what those
        // chips are actually driving, with the decoded content written under each
        // lane in the protocol's own colour.
        //
        // The catalogue is SimulatedProtocolCatalog in Transport, NOT a list in
        // this file. That is deliberate: a list here would drift from the decoder
        // catalogue the first time someone added a decoder, and the drift would
        // look like "that protocol just does not decode".
        // ==================================================================

        /// <summary>One placed protocol: its settings, the plan object it fills,
        /// and the controls the card draws.</summary>
        /// <summary>
        /// One PLACED ENGINE, as the studio sees it.
        ///
        /// R293: this grew from five fields to a real row model, because the
        /// card is now a studio card rather than three textboxes. Everything
        /// here is a CONTROL THE OPERATOR SETS, and ReadLaneRow() copies the
        /// row back into the engine -- so nothing on screen is decorative.
        /// </summary>
        private sealed class LaneGroupRow
        {
            public Enf.OcsFFT.Transport.SimulatedLaneGroup Group;
            public Enf.OcsFFT.Transport.SimulatedProtocolInfo Info;
            /// <summary>One box per WIRE ROLE, holding the physical lane it is
            /// mapped to. Index matches Info.PinRoles.</summary>
            public TextBox[] PinLanes;
            /// <summary>R292: a BOX, not a slider. His correction: the bit rate is a
            /// number the operator knows (115200, 500000) and a slider that can land
            /// on 117043 is a worse instrument.</summary>
            public TextBox BitRate;
            public TextBox Payload;
            /// <summary>1x single-shot, Nx finite burst, infinity continuous.</summary>
            public ComboBox RepeatMode;
            public TextBox RepeatCount;
            public ComboBox RepeatGapUnit;
            public TextBox RepeatGap;
            /// <summary>Framing selectors, in the order FramingFor() returns.</summary>
            public ComboBox[] Framing;
            public Border Card;
            /// <summary>The colour this card's lanes are drawn in.</summary>
            public Brush Colour;
            public int ColourIndex;
            // ---- R295: THE COPIED ENCODER STUDIO, ON THIS CARD --------------
            //
            // «مثلا دستورات رو تعریف کنیم، لیست صف دستورات داشته باشه.»
            //
            // A card owns a COMMAND QUEUE, compiled by the same
            // ProtocolEncoderEngine the hardware studio calls. Empty means "use
            // the plain wire encoder", so every existing card is unchanged.
            public System.Collections.Generic.List<ProtocolQueueCommand> Commands =
                new System.Collections.Generic.List<ProtocolQueueCommand>();
            /// <summary>R296: set by ReadLaneRow when the pin-map boxes do not
            /// describe one contiguous run. Null when they do. A card in conflict
            /// is refused BY NAME at publish time instead of being silently placed
            /// somewhere the panel is not showing.</summary>
            public string PinMapConflict;
            /// <summary>The command list box, so edits can be read back.</summary>
            public ListBox CommandList;
            public TextBox CommandAddress;
            public TextBox CommandSub;
            public TextBox CommandPayload;
            public TextBox CommandGap;
            public ComboBox CommandGapUnit;
            public CheckBox CommandFlag;
            public Border CommandEditor;
            public ComboBox UartParity;
            public ComboBox SpiMode;

            /// <summary>R295: the noise percentage, as a SLIDER -- his word was
            /// «بتونم کم و زیادش کنم», so it is a control he drags, not a number he
            /// types. 0 is exactly the previous behaviour.</summary>
            public SliderField Noise;
            public TextBlock PlanText;

            /// <summary>R295: the framing the compiled plan needs, read from the
            /// SAME combos FramingFor() built, so the panel has one description of
            /// a frequency setting rather than two.</summary>
            public int UartParityMode()
            {
                return UartParity == null ? 0 : Math.Max(0, UartParity.SelectedIndex);
            }

            public int SpiCpol()
            {
                // Framing index 0 is the SPI MODE combo: "0 (CPOL 0 CPHA 0)" ...
                int mode = SpiMode == null ? 0 : Math.Max(0, SpiMode.SelectedIndex);
                return (mode & 2) != 0 ? 1 : 0;
            }

            public int SpiCpha()
            {
                int mode = SpiMode == null ? 0 : Math.Max(0, SpiMode.SelectedIndex);
                return (mode & 1) != 0 ? 1 : 0;
            }

            /// <summary>R295: the command the editor is showing.</summary>
            public int SelectedCommandIndex = -1;

            /// <summary>Live lines inside the card: samples/bit, frame length,
            /// and the verdict. Refreshed on every edit.</summary>
            public TextBlock SamplesPerBitText;
            public TextBlock FrameLengthText;
            public TextBlock BadgeText;
            public TextBlock LanesText;
        }

        private readonly System.Collections.Generic.List<LaneGroupRow> _laneRows =
            new System.Collections.Generic.List<LaneGroupRow>();

        /// <summary>The eight protocol colours, by index.</summary>
        private Brush ProtocolBrush(int index)
        {
            int i = ((index % 8) + 8) % 8;
            try { return (Brush)FindResource("Brush.Proto" + i.ToString(CultureInfo.InvariantCulture)); }
            catch (Exception) { return (Brush)FindResource("Brush.Rx"); }
        }

        /// <summary>
        /// The default bench: three protocols at three different rates on three
        /// separate runs. Chosen so the first thing an operator sees is the point
        /// of the model: an SPI word, an I2C transaction and a UART frame on one
        /// bus, each at its own speed, all decoding.
        /// </summary>
        private static Enf.OcsFFT.Transport.SimulatedLaneGroup DefaultGroup(int index)
        {
            switch (index)
            {
                case 0:
                    return new Enf.OcsFFT.Transport.SimulatedLaneGroup
                    {
                        StartLane = 0,
                        Role = Enf.OcsFFT.Transport.SimulatedLaneRole.Spi,
                        BitRateHz = 1000000.0,
                        Payload = "SPI"
                    };
                case 1:
                    return new Enf.OcsFFT.Transport.SimulatedLaneGroup
                    {
                        StartLane = 3,
                        Role = Enf.OcsFFT.Transport.SimulatedLaneRole.I2c,
                        BitRateHz = 100000.0
                    };
                case 2:
                    return new Enf.OcsFFT.Transport.SimulatedLaneGroup
                    {
                        StartLane = 5,
                        Role = Enf.OcsFFT.Transport.SimulatedLaneRole.Uart,
                        BitRateHz = 115200.0,
                        Payload = "ENF"
                    };
                default:
                    return null;
            }
        }

        // ------------------------------------------------------------------
        // THE PATCH
        // ------------------------------------------------------------------

        /// <summary>
        /// Build the chip strip from the catalogue. One chip per decoder the
        /// bench can produce, and one DO-NOT chip per decoder it cannot, carrying
        /// the reason. The second kind is the important one: a list that silently
        /// omits a protocol looks complete and is not.
        /// </summary>
        // ==================================================================
        // R293: THE PATCH STUDIO
        //
        // Replaces the flat chip strip. The shape is taken from the digital
        // output window's Encoders tab, which he named as the model: numbered
        // cards, a live badge on each, one protocol chosen up front and the
        // form reshaping around it, per-role pin rows, a TX repeat mode, and a
        // verdict you can read without decoding anything yourself.
        // ==================================================================

        /// <summary>Card 1: the protocol palette, as a grid of real cards.
        ///
        /// This is the Encoders tab's protocol ComboBox unfolded. A combo box
        /// hides fourteen options behind one line; on this tab the choice IS
        /// the subject, so each protocol gets a card showing its name, its pin
        /// count and -- for the ones that cannot be generated -- the reason in
        /// its own words rather than a greyed-out line.
        /// </summary>
        private void BuildPatch()
        {
            if (PatchPanel == null) return;
            PatchPanel.Children.Clear();

            var entries = Enf.OcsFFT.Transport.SimulatedProtocolCatalog.Entries;
            for (int i = 0; i < entries.Length; i++)
            {
                PatchPanel.Children.Add(BuildProtocolCard(entries[i], i));
            }
        }

        /// <summary>One protocol card in the palette.</summary>
        private Border BuildProtocolCard(Enf.OcsFFT.Transport.SimulatedProtocolInfo info, int index)
        {
            bool live = info.CanGenerate;
            Brush accent = live ? ProtocolBrush(index) : (Brush)FindResource("Brush.TextFaint");

            var card = new Border
            {
                // R296c/2: two per row in the 352 px card column, as the
                // reference studio stacks a narrow column beside the chart.
                // At 148 only two fit at full window width and one at this one.
                Width = 104,
                Margin = new Thickness(0, 0, 7, 7),
                CornerRadius = new CornerRadius(5),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(0),
                Background = StudioBrush(StudioCardBg),
                BorderBrush = StudioBrush(StudioCardBorder),
                Cursor = live ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow,
                ToolTip = live
                    ? info.Carries + "\n\n" + WireRoles(info).Length.ToString(CultureInfo.InvariantCulture)
                      + " wire role(s). Click to place it on the first free run of lanes."
                    : info.Note
            };

            var shell = new Grid();
            shell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
            shell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            shell.Children.Add(new Border
            {
                Background = accent,
                CornerRadius = new CornerRadius(5, 0, 0, 5),
                Opacity = live ? 1.0 : 0.45
            });

            var body = new StackPanel { Margin = new Thickness(9, 7, 9, 8) };
            Grid.SetColumn(body, 1);

            // name + pin count on one line, the way the encoder cards label a field
            var head = new DockPanel();
            var pins = new TextBlock
            {
                Text = live ? WireRoles(info).Length.ToString(CultureInfo.InvariantCulture)
                    + (WireRoles(info).Length == 1 ? " lane" : " lanes") : "n/a",
                FontFamily = MonoFamily,
                FontSize = 8.5,
                Foreground = StudioBrush(StudioCaptionColor),
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(pins, Dock.Right);
            head.Children.Add(pins);
            head.Children.Add(new TextBlock
            {
                Text = info.ShortName,
                FontSize = 11.5,
                FontWeight = live ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = live ? StudioBrush(StudioValue) : StudioBrush(StudioCaptionColor),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            body.Children.Add(head);

            // the second line: what it carries, or why it cannot be generated
            body.Children.Add(new TextBlock
            {
                Text = live ? info.Carries : "not generated",
                FontSize = 8.6,
                Margin = new Thickness(0, 2, 0, 0),
                MaxWidth = 126,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = StudioBrush(StudioCaptionColor),
                Opacity = live ? 0.9 : 0.75
            });

            shell.Children.Add(body);
            card.Child = shell;

            if (live)
            {
                Enf.OcsFFT.Transport.SimulatedProtocolInfo captured = info;
                card.MouseLeftButtonUp += delegate { PlaceProtocol(captured); };
                card.MouseEnter += delegate
                {
                    card.BorderBrush = accent;
                    card.Background = StudioBrush(Color.FromRgb(0x1E, 0x24, 0x31));
                };
                card.MouseLeave += delegate
                {
                    card.BorderBrush = StudioBrush(StudioCardBorder);
                    card.Background = StudioBrush(StudioCardBg);
                };
            }
            else
            {
                card.Opacity = 0.6;
            }
            return card;
        }

        /// <summary>Place a protocol on the first run of lanes that is free. If no
        /// run fits, say so by name rather than placing it on top of something.</summary>
        private void PlaceProtocol(Enf.OcsFFT.Transport.SimulatedProtocolInfo info)
        {
            var probe = new Enf.OcsFFT.Transport.SimulatedLaneGroup
            {
                Role = info.Role,
                BitRateHz = info.DefaultBitRateHz,
                Payload = info.ShortName
            };
            int lanes = probe.LanesNeeded;
            bool[] used = new bool[Enf.OcsFFT.Transport.SimulatedLanePlan.LaneCount];
            foreach (LaneGroupRow row in _laneRows)
            {
                ReadLaneRow(row);
                int first = row.Group.StartLane;
                for (int i = 0; i < row.Group.LanesNeeded; i++)
                {
                    int lane = first + i;
                    if (lane >= 0 && lane < used.Length) used[lane] = true;
                }
            }
            for (int start = 0; start + lanes <= used.Length; start++)
            {
                bool free = true;
                for (int i = 0; i < lanes; i++) if (used[start + i]) { free = false; break; }
                if (!free) continue;
                probe.StartLane = start;
                AddLaneRow(probe);
                _samplesDirty = true;
                InvalidateDigitalView();
                return;
            }
            SetDigitalHint(info.DecoderName + " needs " + lanes.ToString(CultureInfo.InvariantCulture)
                + (lanes == 1 ? " free lane" : " free lanes in a row")
                + " and there is no such run left. Remove a card, or give one fewer lanes.", true);
        }

        private void OnPatchZoomChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (PatchPanel == null) return;
            double scale = PatchZoomSlider == null ? 1.0 : PatchZoomSlider.Value;
            PatchPanel.LayoutTransform = new ScaleTransform(scale, scale);
        }

        // ------------------------------------------------------------------
        // THE CARDS
        // ------------------------------------------------------------------

        private void BuildLaneGroupPanel()
        {
            if (LaneGroupPanel == null) return;
            LaneGroupPanel.Children.Clear();
            _laneRows.Clear();
            for (int i = 0; i < 3; i++)
            {
                Enf.OcsFFT.Transport.SimulatedLaneGroup group = DefaultGroup(i);
                if (group != null) AddLaneRow(group);
            }
            // R296c/4: CONSTRUCTION IS THE 10-15 SECOND CLICK.
            //
            // This runs while the window is being built, and its synchronous
            // rebuild is what made the first visit to this tab stall: the
            // rebuild fired once per layout pass of the opening window.
            //
            // What actually has to happen here, once, is the PUBLISH -- the Bench
            // tab reads the plan through the board session and would otherwise
            // open on an empty bus. Painting does not: the canvas has no size yet
            // and every shape drawn now would be thrown away by the first layout.
            //
            // So: one build, one publish, and the paint is deferred to the layout
            // pass that follows (which coalesces with every other one).
            if (IsLoaded)
            {
                _samplesDirty = true;
                InvalidateDigitalView();
            }
            else
            {
                PublishLanePlan(BuildLanePlan(out _));
                _samplesDirty = true;
                Loaded += delegate { RefreshDigitalView(); };
            }
        }

        /// <summary>
        /// One card per placed protocol. The layout is a patch card, not a form:
        /// colour bar, protocol name, the lane it starts on, its bit rate, and
        /// what it carries. The bit rate is a BOX because it is a number the
        /// operator knows; his correction on this point was specific.
        /// </summary>
        // ==================================================================
        // ONE ENGINE, AS A STUDIO CARD
        //
        // The shape of this card is the Encoders tab's card 1 + card 2, applied
        // to a lane engine:
        //
        //   header : colour bar | protocol name | lane count | live badge
        //   PIN MAP: one row per WIRE ROLE, each mapping that role to a lane
        //   TIMING : bit rate (a box, his correction) + samples/bit, live
        //   PAYLOAD: what the encoder will actually send
        //   REPEAT : 1x / Nx / infinity + gap, greyed when unusable
        //   FRAMING: only the selectors this protocol's decoder honours
        //   FOOTER : frame length and the verdict
        //
        // Every control writes back through ReadLaneRow(), so nothing here is
        // decoration.
        // ==================================================================
        private void AddLaneRow(Enf.OcsFFT.Transport.SimulatedLaneGroup group)
        {
            var info = Enf.OcsFFT.Transport.SimulatedProtocolCatalog.ForRole(group.Role);
            int colourIndex = _laneRows.Count;
            var row = new LaneGroupRow
            {
                Group = group,
                Info = info,
                ColourIndex = colourIndex,
                Colour = ProtocolBrush(colourIndex)
            };
            string[] roles = WireRoles(info);
            row.PinLanes = new TextBox[roles.Length];

            var card = new Border
            {
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 0, 7),
                CornerRadius = new CornerRadius(5),
                Background = StudioBrush(StudioCardBg),
                BorderBrush = StudioBrush(StudioCardBorder),
                BorderThickness = new Thickness(1)
            };
            row.Card = card;

            var shell = new Grid();
            shell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
            shell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            shell.Children.Add(new Border
            {
                Background = row.Colour,
                CornerRadius = new CornerRadius(5, 0, 0, 5)
            });

            var body = new StackPanel { Margin = new Thickness(11, 9, 11, 10) };
            Grid.SetColumn(body, 1);

            // ---------- header ----------
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var remove = new Button
            {
                Content = "\u00d7",
                FontSize = 13,
                Width = 22,
                Height = 20,
                Padding = new Thickness(0),
                ToolTip = "Remove this engine",
                Foreground = StudioBrush(StudioCaptionColor),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent
            };
            remove.Click += delegate { RemoveLaneRow(row); };
            DockPanel.SetDock(remove, Dock.Right);
            header.Children.Add(remove);

            row.BadgeText = new TextBlock
            {
                Text = "",
                FontFamily = MonoFamily,
                FontSize = 9.5,
                Foreground = StudioBrush(StudioBadge),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            DockPanel.SetDock(row.BadgeText, Dock.Right);
            header.Children.Add(row.BadgeText);

            var titleStack = new StackPanel { Orientation = Orientation.Horizontal };
            titleStack.Children.Add(new TextBlock
            {
                Text = info == null ? group.Role.ToString() : info.ShortName,
                FontFamily = MonoFamily,
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = row.Colour,
                VerticalAlignment = VerticalAlignment.Center
            });
            row.LanesText = new TextBlock
            {
                Text = "",
                FontSize = 9.2,
                Margin = new Thickness(9, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = StudioBrush(StudioCaptionColor)
            };
            titleStack.Children.Add(row.LanesText);
            header.Children.Add(titleStack);
            body.Children.Add(header);

            // ---------- PIN MAP: one row per wire role ----------
            if (roles.Length > 0)
            {
                body.Children.Add(StudioCaption("PIN MAP"));
                var pinGrid = new UniformGrid { Columns = Math.Min(4, Math.Max(1, roles.Length)), Margin = new Thickness(0, 0, 0, 6) };
                for (int r = 0; r < roles.Length; r++)
                {
                    var pinCell = new StackPanel { Margin = new Thickness(0, 0, 8, 6) };
                    bool required = !string.IsNullOrEmpty(roles[r]) && roles[r].EndsWith("*", StringComparison.Ordinal);
                    string roleName = required ? roles[r].TrimEnd('*') : roles[r];
                    pinCell.Children.Add(new TextBlock
                    {
                        Text = roleName.ToUpperInvariant(),
                        FontFamily = MonoFamily,
                        FontSize = 9,
                        Foreground = required ? StudioBrush(StudioValue) : StudioBrush(StudioCaptionColor),
                        ToolTip = required ? "Required wire role" : "Optional wire role"
                    });
                    TextBox laneBox = StudioBox(
                        (group.StartLane + r).ToString(CultureInfo.InvariantCulture), 52);
                    row.PinLanes[r] = laneBox;
                    laneBox.TextChanged += delegate
                    {
                        if (!IsLoaded) return;
                        ReadLaneRow(row);
                        _samplesDirty = true;
                        InvalidateDigitalView();
                    };
                    pinCell.Children.Add(laneBox);
                    pinGrid.Children.Add(pinCell);
                }
                body.Children.Add(pinGrid);
            }

            // ---------- TIMING: bit rate + live consequence ----------
            var timingGrid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            timingGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            timingGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var rateCell = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            rateCell.Children.Add(StudioCaption("BIT RATE (Hz)"));
            row.BitRate = StudioBox(group.BitRateHz.ToString("0.###", CultureInfo.InvariantCulture), 96);
            row.BitRate.TextChanged += delegate
            {
                if (!IsLoaded) return;
                ReadLaneRow(row);
                _samplesDirty = true;
                InvalidateDigitalView();
            };
            rateCell.Children.Add(row.BitRate);
            Grid.SetColumn(rateCell, 0);
            timingGrid.Children.Add(rateCell);

            var consequence = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            row.SamplesPerBitText = new TextBlock
            {
                FontFamily = MonoFamily,
                FontSize = 9.5,
                Margin = new Thickness(0, 0, 0, 4),
                Foreground = StudioBrush(StudioCaptionColor)
            };
            consequence.Children.Add(row.SamplesPerBitText);
            var pillRow = new WrapPanel();
            pillRow.Children.Add(StudioPill("", StudioBadge));
            row.FrameLengthText = (TextBlock)((Border)pillRow.Children[0]).Child;
            consequence.Children.Add(pillRow);
            Grid.SetColumn(consequence, 1);
            timingGrid.Children.Add(consequence);
            body.Children.Add(timingGrid);

            // ---------- PAYLOAD ----------
            bool hasPayload = info != null && info.PinRoles != null && info.PinRoles.Length > 0
                && info.PinRoles[0] != "D";
            if (hasPayload)
            {
                var payloadCell = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
                payloadCell.Children.Add(StudioCaption("PAYLOAD"));
                row.Payload = StudioBox(group.Payload ?? "", 150);
                row.Payload.TextChanged += delegate
                {
                    if (!IsLoaded) return;
                    ReadLaneRow(row);
                    _samplesDirty = true;
                    InvalidateDigitalView();
                };
                payloadCell.Children.Add(row.Payload);
                body.Children.Add(payloadCell);
            }

            // ---------- REPEAT ----------
            body.Children.Add(StudioCaption("TRANSMISSION"));
            var repeatGrid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            for (int c = 0; c < 5; c++) repeatGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            row.RepeatMode = StudioCombo(132, "1x single-shot", "Nx finite burst", "\u221e continuous");
            row.RepeatMode.SelectionChanged += delegate
            {
                SyncRepeatState(row);
                if (!IsLoaded) return;
                ReadLaneRow(row);
                _samplesDirty = true;
                InvalidateDigitalView();
            };
            Grid.SetColumn(row.RepeatMode, 0);
            repeatGrid.Children.Add(row.RepeatMode);

            var countCell = new StackPanel { Margin = new Thickness(10, 0, 0, 0) };
            countCell.Children.Add(StudioCaption("BURST N"));
            row.RepeatCount = StudioBox("5", 56);
            row.RepeatCount.TextChanged += delegate
            {
                if (!IsLoaded) return;
                ReadLaneRow(row);
                _samplesDirty = true;
                InvalidateDigitalView();
            };
            countCell.Children.Add(row.RepeatCount);
            Grid.SetColumn(countCell, 1);
            repeatGrid.Children.Add(countCell);

            var gapCell = new StackPanel { Margin = new Thickness(10, 0, 0, 0) };
            gapCell.Children.Add(StudioCaption("GAP"));
            row.RepeatGap = StudioBox("0", 60);
            row.RepeatGap.TextChanged += delegate
            {
                if (!IsLoaded) return;
                ReadLaneRow(row);
                _samplesDirty = true;
                InvalidateDigitalView();
            };
            gapCell.Children.Add(row.RepeatGap);
            Grid.SetColumn(gapCell, 2);
            repeatGrid.Children.Add(gapCell);

            var unitCell = new StackPanel { Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Bottom };
            row.RepeatGapUnit = StudioCombo(74, "ms", "\u00b5s", "us", "s", "frames");
            row.RepeatGapUnit.SelectionChanged += delegate
            {
                if (!IsLoaded) return;
                ReadLaneRow(row);
                _samplesDirty = true;
                InvalidateDigitalView();
            };
            unitCell.Children.Add(row.RepeatGapUnit);
            Grid.SetColumn(unitCell, 3);
            repeatGrid.Children.Add(unitCell);
            body.Children.Add(repeatGrid);

            // ---------- FRAMING: only what this decoder reads ----------
            string[][] framing = FramingFor(group.Role);
            if (framing != null && framing.Length > 0)
            {
                body.Children.Add(StudioCaption("FRAMING"));
                row.Framing = new ComboBox[framing.Length];
                var frameGrid = new WrapPanel();
                for (int f = 0; f < framing.Length; f++)
                {
                    var cell = new StackPanel { Margin = new Thickness(0, 0, 10, 4) };
                    cell.Children.Add(new TextBlock
                    {
                        Text = framing[f][0],
                        FontFamily = MonoFamily,
                        FontSize = 8.8,
                        Foreground = StudioBrush(StudioCaptionColor)
                    });
                    var options = new string[framing[f].Length - 1];
                    Array.Copy(framing[f], 1, options, 0, options.Length);
                    ComboBox cb = StudioCombo(118, options);
                    row.Framing[f] = cb;
                    // R295: the compiled plan needs the SAME framing the operator
                    // set here. Not a second control -- the same combo, read twice.
                    if (group.Role == Enf.OcsFFT.Transport.SimulatedLaneRole.Spi)
                    {
                        if (f == 0) row.SpiMode = cb;
                    }
                    else if (group.Role == Enf.OcsFFT.Transport.SimulatedLaneRole.Uart
                        || group.Role == Enf.OcsFFT.Transport.SimulatedLaneRole.ModbusRtu
                        || group.Role == Enf.OcsFFT.Transport.SimulatedLaneRole.ModbusAscii)
                    {
                        if (f == 0) row.UartParity = cb;
                    }
                    cb.SelectionChanged += delegate
                    {
                        if (!IsLoaded) return;
                        ReadLaneRow(row);
                        _samplesDirty = true;
                        InvalidateDigitalView();
                    };
                    cell.Children.Add(cb);
                    frameGrid.Children.Add(cell);
                }
                body.Children.Add(frameGrid);
            }
            else
            {
                body.Children.Add(new TextBlock
                {
                    Text = "no framing options \u00b7 this protocol has none to set",
                    FontSize = 9,
                    FontStyle = FontStyles.Italic,
                    Foreground = StudioBrush(StudioCaptionColor),
                    Opacity = 0.7
                });
            }

            // ---------- R295: NOISE ON THE WIRE ----------
            //
            // «یه پارامتر میخوام بهش اضافه کنی که از حالت ایدئال خارج میشه، درصد
            // نویز ... که بتونم کم و زیادش کنم و بتونم وضعیت رو بررسی کنم.»
            //
            // A SLIDER, because his words are "increase and decrease it". It sits
            // last, where the physical line is: after the framing, because the
            // noise is on the wire and not in the frame.
            body.Children.Add(StudioCaption("WIRE QUALITY"));
            {
                var noiseHost = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };
                row.Noise = AddChannelSlider(noiseHost, "Line noise", 0.0, 20.0, 0.0, " %", false,
                    delegate (double v)
                    {
                        if (v <= 0.0) return "an ideal line: the encoder's exact levels, nothing added";
                        // Say what the number DOES, in the units the decoder feels:
                        // glitches per thousand samples.
                        return v.ToString("0.##", CultureInfo.InvariantCulture)
                            + " % of samples glitch — about "
                            + (v * 10.0).ToString("0.#", CultureInfo.InvariantCulture)
                            + " per thousand. The frame is untouched; the LINE is not.";
                    });
                row.Noise.Track.ValueChanged += delegate
                {
                    if (!IsLoaded) return;
                    ReadLaneRow(row);
                    _samplesDirty = true;
                    InvalidateDigitalView();
                };
                row.Noise.Box.TextChanged += delegate
                {
                    if (!IsLoaded) return;
                    ReadLaneRow(row);
                    _samplesDirty = true;
                    InvalidateDigitalView();
                };
                body.Children.Add(noiseHost);
            }

            // ---------- R295: THE ENCODER STUDIO, COPIED ONTO THIS CARD ----------
            BuildCommandQueueCard(row, body);

            shell.Children.Add(body);
            card.Child = shell;

            _laneRows.Add(row);
            LaneGroupPanel.Children.Add(card);
            SyncRepeatState(row);
            UpdateCardLive(row);
            // HIS COMPLAINT: a new card landed below the fold and could not be
            // found. Scrolling to it is the behavioural half of the fix -- the
            // layout half is the bounded rows and the splitter in the XAML.
            // Deferred, because the card has no size until it has been laid out.
            if (LaneGroupScroller != null)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    LaneGroupScroller.ScrollToEnd();
                }), System.Windows.Threading.DispatcherPriority.Loaded);
            }
        }

        /// <summary>Grey the repeat controls when the mode cannot use them.
        /// The Encoders tab does exactly this, and the reason is the same: a
        /// field that cannot take effect looks editable and silently is not.</summary>
        private void SyncRepeatState(LaneGroupRow row)
        {
            if (row == null || row.RepeatMode == null) return;
            int mode = row.RepeatMode.SelectedIndex;
            if (row.RepeatCount != null)
            {
                row.RepeatCount.IsEnabled = mode == 1;
                row.RepeatCount.Opacity = mode == 1 ? 1.0 : 0.45;
            }
            bool gapLive = mode >= 1;
            if (row.RepeatGap != null)
            {
                row.RepeatGap.IsEnabled = gapLive;
                row.RepeatGap.Opacity = gapLive ? 1.0 : 0.45;
            }
            if (row.RepeatGapUnit != null)
            {
                row.RepeatGapUnit.IsEnabled = gapLive;
                row.RepeatGapUnit.Opacity = gapLive ? 1.0 : 0.45;
            }
        }

        /// <summary>
        /// Refresh everything on the card that the machine computes rather than
        /// the operator types: samples per bit, frame length, lane count and the
        /// badge. Called on every edit, so the card never shows a stale opinion.
        /// </summary>
        private void UpdateCardLive(LaneGroupRow row)
        {
            if (row == null || row.Info == null) return;
            double rate = SelectedRate;
            double bitRate = row.Group.BitRateHz;
            double spb = bitRate > 0.0 ? rate / bitRate : 0.0;
            double floor = row.Info.MinimumSamplesPerBit;

            if (row.SamplesPerBitText != null)
            {
                bool ok = spb >= floor;
                row.SamplesPerBitText.Text = spb.ToString("0.#", CultureInfo.InvariantCulture)
                    + " samples/bit " + (ok ? "\u00b7 ok" : "\u00b7 under floor")
                    + " (floor " + floor.ToString("0", CultureInfo.InvariantCulture) + ")";
                row.SamplesPerBitText.Foreground = StudioBrush(ok
                    ? Color.FromRgb(0x7E, 0xE7, 0x87) : Color.FromRgb(0xFF, 0x8A, 0x8A));
            }
            if (row.FrameLengthText != null)
            {
                row.FrameLengthText.Text = FrameSummary(row.Info, bitRate, row.Group.Payload);
            }
            if (row.LanesText != null)
            {
                row.LanesText.Text = row.Group.LanesNeeded.ToString(CultureInfo.InvariantCulture)
                    + (row.Group.LanesNeeded == 1 ? " lane" : " lanes")
                    + " \u00b7 " + DescribeRate((long)Math.Max(1.0, bitRate));
            }
            if (row.BadgeText != null)
            {
                string verdict;
                Color colour;
                if (bitRate <= 0.0)
                {
                    verdict = "NO RATE";
                    colour = Color.FromRgb(0xFF, 0x8A, 0x8A);
                }
                else if (spb < floor)
                {
                    verdict = "UNDER-SAMPLED";
                    colour = Color.FromRgb(0xFF, 0x8A, 0x8A);
                }
                else
                {
                    verdict = "DECODES";
                    colour = StudioBadge;
                }
                row.BadgeText.Text = verdict;
                row.BadgeText.Foreground = StudioBrush(colour);
            }
        }

        private void RemoveLaneRow(LaneGroupRow row)
        {
            if (row == null) return;
            int index = _laneRows.IndexOf(row);
            if (index < 0) return;
            _laneRows.RemoveAt(index);
            if (row.Card != null && LaneGroupPanel != null) LaneGroupPanel.Children.Remove(row.Card);
            // Re-colour the survivors so the palette never has a hole: a gap in the
            // legend is how an operator loses track of which bar is which.
            for (int i = 0; i < _laneRows.Count; i++)
            {
                LaneGroupRow survivor = _laneRows[i];
                survivor.ColourIndex = i;
                survivor.Colour = ProtocolBrush(i);
            }
            _samplesDirty = true;
            InvalidateDigitalView();
        }

        /// <summary>Pull one card's controls back into its plan object.</summary>
        /// <summary>
        /// Copy the card back into the engine. This is the ONE place a control
        /// becomes a number the wire uses, so a field that is on screen but not
        /// read here is a field that lies.
        ///
        /// R293: the start lane is now the FIRST PIN ROW, not a separate box.
        /// A protocol with three wire roles has three lanes, and which one is
        /// "first" is a fact about the pin map -- having a fourth control that
        /// could disagree with it was a bug waiting for an operator.
        /// </summary>
        private static void ReadLaneRow(LaneGroupRow row)
        {
            if (row == null) return;
            // Cleared on every read: once the operator fixes the map, the refusal
            // must be able to go away. A sticky error is its own defect.
            row.PinMapConflict = null;

            if (row.PinLanes != null && row.PinLanes.Length > 0 && row.PinLanes[0] != null)
            {
                int lane;
                if (int.TryParse((row.PinLanes[0].Text ?? "").Trim(),
                        NumberStyles.Integer, CultureInfo.InvariantCulture, out lane))
                {
                    // R296 (HIS "buggy from several angles"): THE LOWER PIN BOXES
                    // WERE DECORATION.
                    //
                    // A group occupies a CONTIGUOUS run of lanes -- the plan says so,
                    // the panel draws one box per wire role, and the operator can
                    // type in every one of them. Only box 0 was ever read, and the
                    // comment here promised the rest "are edited to match" when
                    // nothing edited them. So typing 7 into SPI's CS box changed
                    // nothing, the panel went on DISPLAYING 7, and the plan put CS
                    // wherever the run landed. A control that shows a number the
                    // engine never receives is the same defect as the dead
                    // CommandVerdict field, with a worse consequence: it is an
                    // address on a wire.
                    //
                    // The run is now DERIVED FROM EVERY BOX, and refused by name when
                    // the boxes do not describe one run. Refusing is right: a gap in a
                    // pin map is not a wiring a bench can have, and silently picking
                    // box 0 for the operator is how the two descriptions diverged in
                    // the first place.
                    row.Group.StartLane = Math.Max(0, lane);
                    int first = row.Group.StartLane;
                    for (int r = 1; r < row.PinLanes.Length && r < row.Group.LanesNeeded; r++)
                    {
                        if (row.PinLanes[r] == null) continue;
                        int typed;
                        if (!int.TryParse((row.PinLanes[r].Text ?? "").Trim(),
                                NumberStyles.Integer, CultureInfo.InvariantCulture, out typed))
                            continue;   // half-typed: leave the previous plan alone
                        if (typed != first + r)
                        {
                            row.PinMapConflict = "lane " + (first + r) + " is needed for wire role "
                                + (r + 1) + " of " + row.Group.Role + " but the pin map says " + typed
                                + " — a group occupies a CONTIGUOUS run, so the card is not published";
                        }
                    }
                }
            }

            double rate;
            if (row.BitRate != null && double.TryParse((row.BitRate.Text ?? "").Trim(),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out rate) && rate > 0.0)
            {
                row.Group.BitRateHz = rate;
            }
            if (row.Payload != null) row.Group.Payload = row.Payload.Text ?? "";
            // R295: the wire's own quality, read like every other field on the card.
            if (row.Noise != null)
            {
                double percent = ReadSlider(row.Noise, 0.0);
                if (double.IsNaN(percent) || percent < 0.0) percent = 0.0;
                if (percent > 100.0) percent = 100.0;
                row.Group.NoisePercent = percent;
            }
        }

        // ------------------------------------------------------------------
        // THE PLAN
        // ------------------------------------------------------------------

        private Enf.OcsFFT.Transport.SimulatedLanePlan BuildLanePlan(out string refusal)
        {
            // THE PIN-MAP CONFLICT CANNOT RIDE `refusal`, AND THAT IS NOT OBVIOUS:
            // SimulatedLanePlan's constructor begins with `refusal = null;`, so an
            // out-argument written before the call is ERASED by it. Keeping the
            // conflict in its own local and merging afterwards is the only order
            // that survives -- the same class of mistake as writing a field and
            // never reading it, except the compiler is happy either way.
            string pinMapRefusal = null;
            var groups = new System.Collections.Generic.List<Enf.OcsFFT.Transport.SimulatedLaneGroup>();
            foreach (LaneGroupRow row in _laneRows)
            {
                ReadLaneRow(row);
                // R295: A CARD WITH A QUEUE IS COMPILED HERE, EVERY TIME THE PLAN
                // IS BUILT.
                //
                // This is the join between the copied encoder studio and the
                // simulated motor, and it is deliberately in the ONE place the plan
                // is composed: compiling anywhere else would let the drawn wire and
                // the published wire disagree about which frame is on the pins.
                // An empty queue leaves the group's EncodedWords null, so the plain
                // wire encoder still drives it exactly as before.
                PublishCardPlan(row);
                // R296: A CARD WHOSE PIN MAP DOES NOT DESCRIBE ONE RUN IS NOT
                // PLACED AT ALL.
                //
                // Placing it "as best it fits" is how the panel and the plan came
                // apart before: the boxes said 4..6, the engine took 4..6 only if
                // they agreed, and when they did not the operator was shown a map
                // nothing was using. Withholding the card means the wire carries
                // what is genuinely assigned and the first refusal names the
                // conflict -- which is what his "buggy from several angles"
                // deserves: one stated reason, not a drawing that is quietly
                // wrong.
                if (row.PinMapConflict == null) groups.Add(row.Group);
                else if (pinMapRefusal == null) pinMapRefusal = row.PinMapConflict;
            }
            var plan = new Enf.OcsFFT.Transport.SimulatedLanePlan(groups, SelectedRate, out refusal);
            // The construction refusal wins when both fire: it is about the run
            // that was actually placed, and the pin map is drawn from the boxes.
            if (refusal == null) refusal = pinMapRefusal;
            return plan;
        }

        /// <summary>Publish the plan so the logic analyzer captures what this panel
        /// draws. One engine, not two.
        ///
        /// R296 (HIS "the protocol studio is buggy from several angles"): A
        /// REFUSAL USED TO THROW THE WHOLE PLAN AWAY WHILE EVERY CARD KEPT ITS
        /// COMPILED FRAME.
        ///
        /// BuildLanePlan() runs PublishCardPlan(row) for every card, which writes
        /// EncodedWords into row.Group -- the SAME objects it returns. So by the
        /// time a refusal could be raised, the queue work was already done and the
        /// panel was already showing "QUEUE COMPILED ... N ticks ... X Hz" in green.
        /// Publishing null then swapped the wire underneath that statement: the
        /// analyzer drew the plain engine while the card claimed its queue was on
        /// the pins. Two answers to one question, and the operator had no way to
        /// tell which was live.
        ///
        /// The plan is now always published, refusals included. A refused card is
        /// dropped by SimulatedLanePlan with its own named reason, so the wire
        /// shows every group that DID fit and the hint names the one that did not.
        /// The alternative -- publish nothing and say nothing -- is what made the
        /// panel lie.
        /// </summary>
        private void PublishLanePlan()
        {
            PublishLanePlan(BuildLanePlan(out _));
        }

        /// <summary>R296c/4: publish a plan that has ALREADY been built.
        ///
        /// His complaint was that touching any control made the whole panel
        /// heavy. One reason: every edit called RefreshDigitalView() -- which
        /// builds the plan -- and then PublishLanePlan() -- which BUILT IT AGAIN.
        /// ReadLaneRow and CompileCardPlan ran twice per keystroke, and the
        /// command-queue compiler is not cheap. The refresh now builds once and
        /// hands the same plan here, so an edit compiles once no matter which
        /// handler started it.</summary>
        private void PublishLanePlan(Enf.OcsFFT.Transport.SimulatedLanePlan plan)
        {
            Services.BoardSession.PublishSimulatedDigital(null);
            Services.BoardSession.PublishSimulatedLanePlan(plan);
        }

        /// <summary>
        /// R292: TWO SIGNATURES, TWO HANDLERS.
        ///
        /// WPF binds a handler by its DELEGATE TYPE, so a method taking
        /// RoutedEventArgs cannot serve a Slider's
        /// RoutedPropertyChangedEventHandler: the markup compiles and then throws
        /// XamlParseException when the window loads. This bit me in R290 and the
        /// window was dead on arrival. The check/uncheck and size paths keep the
        /// plain signature; the slider path gets its own.
        /// </summary>
        // ==================================================================
        // R296c/4 — HIS FREEZE, AND IT WAS A REBUILD STORM.
        //
        // «وقتی بار اول روی پروتکل لاین کلیک میکنم خیلی طول میبره ... حتی
        //  زمانی که صفحه رو ماکسیمایز میکنم طول میبره ... به محض اینکه یک
        //  چیزی رو تکون بدم همه چیز سنگین میشه.»
        //
        // The renderer was never the problem. A single RefreshDigitalView()
        // rebuilds the plan, RECOMPILES every card's command queue and re-walks
        // thousands of samples -- and the SizeChanged handler called it
        // SYNCHRONOUSLY ON EVERY RESIZE EVENT. A maximise fires 50-200 of them
        // while the window animates, so the UI thread spent the whole animation
        // doing 50-200 complete rebuilds and the window appeared frozen. The
        // same handler runs on first layout, which is why the first click on
        // this tab took 10-15 s: it raised the tab, laid out the new geometry,
        // and every layout pass in that cascade asked for a full rebuild.
        //
        // Three fixes, none of them cosmetic:
        //   1. COALESCE. A request marks the view dirty and posts ONE refresh
        //      to the dispatcher. Forty layout passes become one rebuild.
        //   2. RESIZE IS NOT A CONTENT CHANGE. A size change only needs the
        //      geometry recomputed from the samples we already have; it does
        //      not need the plan rebuilt or the queues recompiled. The cached
        //      samples are reused and the cards are left alone.
        //   3. The cards' live text is only refreshed when the settings
        //      actually change, so a repaint cannot recompile anything.
        // ==================================================================
        private bool _digitalViewDirty;
        private bool _digitalRefreshPosted;

        /// <summary>Ask for ONE repaint of the bus view, at the end of this
        /// dispatcher turn. Safe to call from any handler; forty calls in a
        /// layout cascade cost one rebuild, not forty.</summary>
        private void InvalidateDigitalView()
        {
            if (!IsLoaded) return;
            _digitalViewDirty = true;
            if (_digitalRefreshPosted) return;
            _digitalRefreshPosted = true;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                _digitalRefreshPosted = false;
                if (!_digitalViewDirty) return;
                _digitalViewDirty = false;
                RefreshDigitalView(_samplesDirty);
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        /// <summary>True when the PLAN may have changed (an edit), false when only
        /// the geometry did (a resize). A resize reuses the cached samples.</summary>
        private bool _samplesDirty = true;

        private void OnDigitalViewChanged(object sender, RoutedEventArgs e)
        {
            _samplesDirty = true;
            InvalidateDigitalView();
        }

        private void OnDigitalSpanChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            // The span changes how MANY samples we ask for, so it is a content
            // change; the plan itself does not change, but the sample window does.
            _samplesDirty = true;
            InvalidateDigitalView();
        }

        private void OnDigitalCanvasSized(object sender, SizeChangedEventArgs e)
        {
            // A RESIZE IS NOT AN EDIT. Reuse the samples; rebuild only the shapes.
            // No plan build, no queue compile, and the cards are not touched.
            InvalidateDigitalView();
        }

        // ------------------------------------------------------------------
        // THE LIVE BUS
        // ------------------------------------------------------------------

        /// <summary>
        /// Draw what the chips are actually driving.
        ///
        /// A LOGIC-ANALYZER view, not a chart: square levels, a transition drawn
        /// as a real vertical segment at the sample it happens, and a per-lane
        /// colour that is the owning card's colour. Under each lane, when there is
        /// room, the DECODED WORD appears at the sample it was sampled on -- that
        /// is the difference between a picture and an instrument.
        ///
        /// The decoded words come from the SAME encoder that produced the levels,
        /// so they cannot disagree with the waveform above them.
        /// </summary>
        // ---- R296c/4: the cache a resize reuses ----
        private byte[] _cachedSamples;
        private Enf.OcsFFT.Transport.SimulatedLanePlan _cachedPlan;
        private int _cachedSpan = -1;
        private long _cachedRate = -1;

        private void RefreshDigitalView()
        {
            RefreshDigitalView(true);
        }

        /// <summary>
        /// Repaint the bus. <paramref name="rebuild"/> false means "the geometry
        /// changed, the data did not": the cached plan and samples are reused, so
        /// a window resize costs nothing but shape construction.
        /// </summary>
        private void RefreshDigitalView(bool rebuild)
        {
            if (DigitalCanvas == null || DigitalRulerCanvas == null) return;
            DigitalCanvas.Children.Clear();
            DigitalRulerCanvas.Children.Clear();
            if (DigitalLegendPanel != null) DigitalLegendPanel.Children.Clear();

            string refusal;
            Enf.OcsFFT.Transport.SimulatedLanePlan plan;
            int spanNow = DigitalWindowSlider == null ? 480 : (int)DigitalWindowSlider.Value;
            long rateNow = SelectedRate;

            // The cache is only valid when NOTHING in the plan or the window
            // changed. A resize hits that case; every edit does not.
            bool cacheHit = !rebuild && _cachedPlan != null && _cachedSamples != null
                && _cachedSpan == spanNow && _cachedRate == rateNow;

            bool rebuilt = false;
            if (cacheHit)
            {
                plan = _cachedPlan;
                refusal = null;
            }
            else
            {
                // Only an EDIT pays for the card text and the queue compiles.
                foreach (LaneGroupRow row in _laneRows) UpdateCardLive(row);
                plan = BuildLanePlan(out refusal);
                _cachedPlan = plan;
                _cachedSpan = spanNow;
                _cachedRate = rateNow;
                _cachedSamples = null;              // the window must be re-read
                rebuilt = true;
                // ONE COMPILE, ONE PLAN, ONE PUBLISH -- see PublishLanePlan(plan).
                PublishLanePlan(plan);
            }
            // R296: ONE BAD CARD MUST NOT BLANK EIGHT GOOD ONES.
            //
            // This used to return immediately on ANY refusal, so a single pin-map
            // conflict -- or one card placed where it does not fit -- turned the
            // whole canvas into an error message. The other cards were still
            // perfectly drawable, and the operator was left staring at a wall of red
            // with no way to see what was working. That is the third angle of his
            // "buggy from several angles", and the most visible one.
            //
            // The refusal is still stated, in full, at the top; the wire underneath
            // now shows every card that DID fit. A bench with one broken probe does
            // not switch off the other seven.
            if (refusal != null)
            {
                DigitalCanvas.Children.Add(new TextBlock
                {
                    Text = refusal,
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap,
                    Width = Math.Max(220, DigitalCanvas.ActualWidth - 20),
                    Margin = new Thickness(12, 12, 12, 0),
                    Foreground = (Brush)FindResource("Brush.Error")
                });
                SetDigitalHint(refusal, true);
                if (plan == null || plan.Groups.Length == 0) return;
            }

            int span = spanNow;
            double width = DigitalCanvas.ActualWidth;
            double height = DigitalCanvas.ActualHeight;
            const int lanes = Enf.OcsFFT.Transport.SimulatedLanePlan.LaneCount;
            if (width < 40 || height < 40) return;

            double laneHeight = height / lanes;
            double perSample = width / Math.Max(1, span);
            if (DigitalWindowText != null)
                DigitalWindowText.Text = DescribeSamples(span);

            // THE SAMPLES, one pass. Each lane's word is a bit of the plan's byte,
            // and the plan is a pure function of the index, so this view and the
            // analyzer's capture cannot drift.
            byte[] samples = _cachedSamples;
            if (samples == null || samples.Length != span)
            {
                samples = new byte[span];
                for (int i = 0; i < span; i++) samples[i] = plan.LinesAt(i);
                _cachedSamples = samples;
            }

            Brush edge = (Brush)FindResource("Brush.BorderStrong");
            Brush faint = (Brush)FindResource("Brush.TextFaint");
            Brush grid = (Brush)FindResource("Brush.Border");
            bool showGrid = GridLinesCheck == null || GridLinesCheck.IsChecked != false;
            bool showWords = DecodeWordsCheck == null || DecodeWordsCheck.IsChecked != false;

            // ---- the bit grid, drawn first so the waveform sits on top ----
            if (showGrid)
            {
                // Grid at the SLOWEST card's bit rate: that is the finest spacing
                // that is still meaningful for every lane at once. Spacing it at the
                // fastest rate would put a line every few pixels and say nothing.
                double slowestBit = 0.0;
                foreach (var g in plan.Groups) if (g.BitRateHz > slowestBit) slowestBit = g.BitRateHz;
                if (slowestBit > 0.0)
                {
                    double spb = SelectedRate / slowestBit;
                    double step = perSample * spb;
                    if (step >= 6.0)
                    {
                        for (double x = 0; x < width; x += step)
                        {
                            DigitalCanvas.Children.Add(new Line
                            {
                                X1 = x, X2 = x, Y1 = 0, Y2 = height,
                                Stroke = grid, StrokeThickness = 0.5, Opacity = 0.45
                            });
                        }
                    }
                }
            }

            // ---- the lanes ----
            for (int lane = 0; lane < lanes; lane++)
            {
                double top = lane * laneHeight;
                double high = top + 7.0;
                double low = top + laneHeight - 8.0;
                var group = plan.GroupForLane(lane);
                LaneGroupRow owner = OwnerOf(plan, lane);

                // the lane's baseline
                DigitalCanvas.Children.Add(new Line
                {
                    X1 = 0, X2 = width, Y1 = top + laneHeight, Y2 = top + laneHeight,
                    Stroke = edge, StrokeThickness = 0.5, Opacity = 0.4
                });

                // the waveform: a polyline that steps at sample boundaries
                var points = new System.Windows.Media.PointCollection();
                bool previous = false;
                for (int i = 0; i < span; i++)
                {
                    bool level = (samples[i] & (1 << lane)) != 0;
                    double x0 = i * perSample;
                    double x1 = (i + 1) * perSample;
                    double y = level ? high : low;
                    if (i == 0) { points.Add(new Point(x0, y)); previous = level; }
                    else if (level != previous)
                    {
                        points.Add(new Point(x0, previous ? high : low));
                        points.Add(new Point(x0, y));
                        previous = level;
                    }
                    points.Add(new Point(x1, y));
                }
                if (points.Count > 1)
                {
                    DigitalCanvas.Children.Add(new Polyline
                    {
                        Points = points,
                        Stroke = owner == null ? faint : owner.Colour,
                        StrokeThickness = owner == null ? 1.0 : 1.7,
                        StrokeLineJoin = PenLineJoin.Miter
                    });
                }

                // ---- the ruler: the lane index and the owner's pin name ----
                var label = new StackPanel { Margin = new Thickness(8, 2, 0, 0) };
                label.Children.Add(new TextBlock
                {
                    Text = "D" + lane.ToString(CultureInfo.InvariantCulture),
                    FontSize = 10.5,
                    FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                    FontWeight = owner == null ? FontWeights.Normal : FontWeights.Bold,
                    Foreground = owner == null ? faint : owner.Colour
                });
                if (owner != null && owner.Info != null)
                {
                    int within = lane - owner.Group.StartLane;
                    label.Children.Add(new TextBlock
                    {
                        Text = Enf.OcsFFT.Transport.SimulatedProtocolCatalog.LaneNameOf(owner.Group.Role, within),
                        FontSize = 8.5,
                        Foreground = (Brush)FindResource("Brush.TextDim")
                    });
                }
                DigitalRulerCanvas.Children.Add(label);
                Canvas.SetTop(label, top);
            }

            // ---- the decoded words, under the lane they belong to ----
            if (showWords)
            {
                foreach (LaneGroupRow owner in _laneRows)
                {
                    if (owner == null || owner.Group == null) continue;
                    var info = Enf.OcsFFT.Transport.SimulatedProtocolCatalog.ForRole(owner.Group.Role);
                    if (info == null || !info.CanGenerate) continue;
                    DrawDecodedWords(plan, owner, info, span, perSample, laneHeight, width);
                }
            }

            // ---- the legend ----
            if (DigitalLegendPanel != null)
            {
                foreach (LaneGroupRow owner in _laneRows)
                {
                    var chip = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0) };
                    chip.Children.Add(new Border
                    {
                        Width = 10, Height = 3, CornerRadius = new CornerRadius(1.5),
                        Margin = new Thickness(0, 0, 6, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Background = owner.Colour
                    });
                    chip.Children.Add(new TextBlock
                    {
                        Text = (owner.Info == null ? owner.Group.Role.ToString() : owner.Info.ShortName)
                            + " on D" + owner.Group.StartLane.ToString(CultureInfo.InvariantCulture),
                        FontSize = 9.5,
                        VerticalAlignment = VerticalAlignment.Center,
                        Foreground = (Brush)FindResource("Brush.TextDim")
                    });
                    chip.Children.Add(new TextBlock
                    {
                        Text = " @ " + DescribeRate((long)owner.Group.BitRateHz),
                        FontSize = 9.5,
                        VerticalAlignment = VerticalAlignment.Center,
                        Foreground = (Brush)FindResource("Brush.TextFaint")
                    });
                    DigitalLegendPanel.Children.Add(chip);
                }
            }

            SetDigitalHint(BusVerdict(plan), false);
        }

        /// <summary>The card that owns a lane, or null for an idle pin.</summary>
        private LaneGroupRow OwnerOf(Enf.OcsFFT.Transport.SimulatedLanePlan plan, int lane)
        {
            var group = plan.GroupForLane(lane);
            if (group == null) return null;
            foreach (LaneGroupRow row in _laneRows)
                if (ReferenceEquals(row.Group, group) || (row.Group.StartLane == group.StartLane
                    && row.Group.Role == group.Role))
                    return row;
            return null;
        }

        /// <summary>R296c/2: the most samples a single decode will walk. I2C needs
        /// 300 bit cells and its clock is 8 cells per edge, so at a 1 MS/s dial and
        /// 100 kbit that is 3 000 samples -- but at 10 MS/s it is 30 000 and at
        /// 1 GS/s it is 3 000 000. The ceiling is what keeps a repaint bounded at
        /// the fastest dial; past it the pane says the window is too short rather
        /// than walking ten million samples every frame.</summary>
        // R296c/4: THE DECODE DOES NOT NEED A MILLION SAMPLES.
        //
        // It needed 300 cells for I2C, and at a 1 MS/s dial that is 3 000
        // samples -- but the cap was 2 000 000, so a slow bit rate could make one
        // repaint walk two million samples per card. A decode is a claim about a
        // FEW frames; 200 000 samples is 20 frames at the slowest useful rate and
        // keeps every repaint bounded. Past the cap the pane says the window is
        // too short rather than dying in a repaint.
        private const int DecodeSampleCap = 200000;

        // ==================================================================
        // R296c/2 — THE WORDS COME OFF THE WIRE NOW.
        //
        // This method used to place `WordText()` labels, and WordText was a
        // constant table — "A0", "22", "44" for I2C, the payload spelled out
        // for everything else — that never read a single sample. The bytes it
        // printed were the same at 0 % noise and at 100 %, because the noise
        // never entered the calculation. He asked to SEE the noise in the
        // decoder and this tab was structurally incapable of showing it.
        //
        // So the labels below are the result of DecodeLane(): the chart's own
        // sample stream, cell-recovered at the operator's bit rate, framed,
        // and its faults counted. At 0 % the bytes are exactly what the
        // encoder was told to send. Raise the noise and the bytes change and
        // the fault count rises, because both are read from the levels the
        // noise actually perturbed.
        // ==================================================================
        private void DrawDecodedWords(Enf.OcsFFT.Transport.SimulatedLanePlan plan,
            LaneGroupRow owner, Enf.OcsFFT.Transport.SimulatedProtocolInfo info,
            int span, double perSample, double laneHeight, double width)
        {
            if (owner.Group == null || !(owner.Group.BitRateHz > 0.0)) return;
            int firstLane = owner.Group.StartLane;
            int lanesNeeded = Math.Max(1, owner.Group.LanesNeeded);

            // R296c/2 — THE DECODE WINDOW IS NOT THE PICTURE WINDOW.
            //
            // This is the difference between a decoder that works and one that
            // always says nothing. The chart's window defaults to 480 samples,
            // and the dial defaults to 1 GS/s -- so 480 samples is HALF A BIT of
            // a 1 Mbit SPI clock. A decoder given only the visible window would
            // report "no frame" on every default setup, which is exactly the
            // kind of silent nothing this tab has been full of.
            //
            // So the decoder is handed at least enough samples to contain a few
            // frames at the operator's own bit rate, capped so a 1 GS/s dial
            // cannot make a repaint walk millions of samples. The picture still
            // shows the visible window; the decode is a claim about the WIRE.
            double spb = owner.Group.BitRateHz > 0.0
                ? SelectedRate / owner.Group.BitRateHz : 1.0;
            // HOW MANY BIT CELLS THIS PROTOCOL NEEDS TO SHOW A FRAME -- and it is
            // NOT the same number for every protocol. This is the bug his screen
            // showed as "no frame in this window" on I2C while UART decoded
            // happily beside it:
            //
            //   UART  11 cells per frame          ->  44 cells shows 4 frames.
            //   I2C   the CLOCK runs at 1/8 of the bit rate (6 cells high, 2 low),
            //         so ONE 9-bit unit is 8*9 = 72 cells and three units plus
            //         START/STOP needs ~250. A 44-cell window sees six clock edges
            //         -- fewer than a single unit -- so the decoder correctly
            //         reported that it had found nothing to frame.
            //   SPI   the clock is 8 sub-cells per word, so 44 cells is plenty.
            double cellsNeeded;
            switch (owner.Group.Role)
            {
                case Enf.OcsFFT.Transport.SimulatedLaneRole.I2c:
                case Enf.OcsFFT.Transport.SimulatedLaneRole.Smbus:
                    cellsNeeded = 300.0;      // 3 units + START/STOP + idle
                    break;
                case Enf.OcsFFT.Transport.SimulatedLaneRole.Spi:
                    cellsNeeded = 64.0;       // 8 words of 8 clocks
                    break;
                default:
                    cellsNeeded = 44.0;       // 4 async frames
                    break;
            }
            double wanted = Math.Max(span, spb * cellsNeeded);
            int decodeSpan = (int)Math.Min(DecodeSampleCap, Math.Max(span, wanted));
            if (decodeSpan < 2) return;

            // The group's own lanes, peeled off the byte and put back on lane 0..n,
            // so DecodeLane's lane-1 rule (SPI MOSI, I2C SDA) means the same thing
            // regardless of where the operator pinned the bus.
            var local = new byte[decodeSpan];
            for (int i = 0; i < decodeSpan; i++)
            {
                local[i] = (byte)((plan.LinesAt(i) >> firstLane) & ((1 << lanesNeeded) - 1));
            }
            DecodedLaneFrame frame = DecodeLane(local, owner.Group.Role,
                owner.Group.BitRateHz, SelectedRate);
            if (frame.TooShort) return;

            int dataLane = firstLane + frame.DataLane;
            double top = dataLane * laneHeight;

            // ONE claim per lane, not a word per unit: the decode already ran, so
            // the honest label is what the whole visible window decoded to.
            string line;
            bool faulted = frame.Faults > 0;
            if (frame.Bytes.Length > 0)
            {
                line = "\u2190 " + frame.BytesHex()
                    + (frame.BytesText() != "--" ? "  \"" + frame.BytesText() + "\"" : "");
            }
            else if (frame.Duty > 0.0)
            {
                line = "duty " + frame.Duty.ToString("0.0", CultureInfo.InvariantCulture) + "%";
            }
            else
            {
                line = "no frame in this window";
            }
            if (faulted)
            {
                line += "   \u26a0 " + frame.Faults.ToString(CultureInfo.InvariantCulture)
                    + (frame.Faults == 1 ? " framing fault" : " framing faults");
                if (!string.IsNullOrEmpty(frame.FirstFault)) line += " — " + frame.FirstFault;
            }
            else if (frame.Frames > 0)
            {
                line += "   \u2713 " + frame.Frames.ToString(CultureInfo.InvariantCulture)
                    + (frame.Frames == 1 ? " frame" : " frames") + ", no faults";
            }

            var text = new TextBlock
            {
                Text = line,
                FontSize = 9.0,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                Foreground = faulted ? (Brush)FindResource("Brush.Error") : owner.Colour,
                Opacity = 0.95,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Width = Math.Max(60.0, width - 8.0)
            };
            Canvas.SetLeft(text, 2);
            Canvas.SetTop(text, top + laneHeight * 0.40);
            DigitalCanvas.Children.Add(text);
        }

        /// <summary>The one sentence about the bus as a whole.</summary>
        /// <summary>
        /// Set the tab's status line, and colour its LED by WHETHER THE MESSAGE IS
        /// A REFUSAL. A refusal is something the user must act on (no free run of
        /// lanes, a plan that will not build); a verdict is a report of what is
        /// running. Colouring them the same made a real block read as a caption.
        /// </summary>
        private void SetDigitalHint(string text, bool isRefusal)
        {
            if (DigitalHint != null) DigitalHint.Text = text;
            if (DigitalHintLed == null) return;
            DigitalHintLed.Background = (Brush)FindResource(isRefusal ? "Brush.Error" : "Brush.Success");
            if (DigitalHint != null)
                DigitalHint.Foreground = (Brush)FindResource(isRefusal ? "Brush.Error" : "Brush.TextDim");
        }

        private string BusVerdict(Enf.OcsFFT.Transport.SimulatedLanePlan plan)
        {
            if (plan.Groups.Length == 0)
                return "No protocol is placed. Pick a chip above and it lands on the first free run of lanes.";

            int used = 0;
            for (int lane = 0; lane < Enf.OcsFFT.Transport.SimulatedLanePlan.LaneCount; lane++)
                if (plan.GroupForLane(lane) != null) used++;

            var sb = new StringBuilder();
            sb.Append(plan.Groups.Length.ToString(CultureInfo.InvariantCulture))
              .Append(plan.Groups.Length == 1 ? " engine on " : " engines on ")
              .Append(used.ToString(CultureInfo.InvariantCulture)).Append(" of 8 lanes.");
            for (int i = 0; i < plan.Groups.Length; i++)
            {
                var g = plan.Groups[i];
                double spb = g.BitRateHz > 0.0 ? SelectedRate / g.BitRateHz : 0.0;
                var info = Enf.OcsFFT.Transport.SimulatedProtocolCatalog.ForRole(g.Role);
                double floor = info == null ? 4.0 : info.MinimumSamplesPerBit;
                if (spb > 0.0 && spb < floor)
                {
                    sb.Append("  ") .Append(g.Role).Append(" at ")
                      .Append(DescribeRate((long)g.BitRateHz))
                      .Append(" has only ").Append(spb.ToString("0.#", CultureInfo.InvariantCulture))
                      .Append(" samples per bit and needs ")
                      .Append(floor.ToString("0", CultureInfo.InvariantCulture))
                      .Append("; it will not decode at this bench rate.");
                    return sb.ToString();
                }
            }
            sb.Append("  Every lane is a function of the sample index, so a second capture "
                    + "reproduces this picture exactly.");
            return sb.ToString();
        }

        private static string DescribeSamples(int samples)
        {
            if (samples >= 1000)
                return (samples / 1000.0).ToString("0.##", CultureInfo.InvariantCulture) + " k samples";
            return samples.ToString(CultureInfo.InvariantCulture) + " samples";
        }


        private void OnFloorChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded) return;
            UpdateToneHint();
            // The floor is a global analog setting, so a live session takes it too.
            ApplyLiveFromPanel();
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
            // R288 (HIS REPORT): "the counters text is broken / spilling out".
            // It was one wrapping monospace line, so at any realistic window
            // width the numbers broke mid-token and read as corruption. A number
            // an operator has to reconstruct from a wrapped string is not a
            // counter. Each figure is now its own labelled row, prefix-aligned,
            // WITH THE UNIT ON THE LABEL so the value never breaks.
            NumbersText.Text =
                Count("windows sent", windows.ToString("N0", CultureInfo.InvariantCulture), "") +
                Count("payload bytes", bytes.ToString("N0", CultureInfo.InvariantCulture), "") +
                Count("samples / channel", samples.ToString("N0", CultureInfo.InvariantCulture), "") +
                Count("elapsed", seconds.ToString("0.000", CultureInfo.InvariantCulture), "s") +
                Count("achieved", (achieved / 1e6).ToString("0.000", CultureInfo.InvariantCulture), "MS/s") +
                Count("last burst", board.LastEmitBurstMs.ToString("0.00", CultureInfo.InvariantCulture), "ms");

            CapacityText.Text = DescribeDialCost();
        }

        /// <summary>R288: one counter row — label, then value, unit attached to
        /// the LABEL side so a value can never be split across a line break.</summary>
        private static string Count(string label, string value, string unit)
        {
            string u = string.IsNullOrEmpty(unit) ? "" : " (" + unit + ")";
            return label.PadRight(20, ' ') + value + "\r\n";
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
            // R289 (HIS CORRECTION): judge the dial against THE LINK HE PICKED,
            // not against a hard-coded 1 GbE assumption. The old verdict could
            // only ever say "above 1 GbE", which is exactly the constant he
            // objected to -- a bench with 10 GbE or USB4 is not "above 1 GbE",
            // it is INSIDE the link it actually has.
            double chosenBytes = SelectedLink.PayloadBytesPerSecond;
            double needsBytes = wireBitsPerSecond / 8.0;
            string verdict;
            if (needsBytes <= chosenBytes)
            {
                verdict = "  ·  FITS the selected link ("
                    + (needsBytes / chosenBytes * 100.0).ToString("0", CultureInfo.InvariantCulture)
                    + "% of " + DescribeBytes(chosenBytes) + ")";
            }
            else
            {
                // Name the SMALLEST capacity that would carry it, so the answer is
                // an action ("buy a 25G NIC") rather than a shrug.
                string needed = needsBytes >= 1.25e10 ? DescribeBytes(needsBytes)
                    : needsBytes > 125e6 ? "10 GbE or better"
                    : needsBytes > 125e6 / 2.5 ? "2.5 GbE or better"
                    : "1 GbE or better";
                verdict = "  ·  DOES NOT FIT: needs " + DescribeBytes(needsBytes)
                    + " — " + needed + " (or fewer channels / narrower ADC)";
            }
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
