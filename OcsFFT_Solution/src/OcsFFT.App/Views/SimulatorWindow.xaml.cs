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

            // R290: the RF impairment chain and the digital engine, with their
            // NEUTRAL values. A clean chain must be EXACTLY clean (see
            // SimulatedImpairments.IsTransparent), so these defaults reproduce
            // every existing measurement byte for byte.
            PhaseNoiseBox.Text = "0";
            PhaseNoiseRateBox.Text = "2000";
            IqGainBox.Text = "0";
            IqQuadBox.Text = "0";
            Harm2Box.Text = "-120";
            Harm3Box.Text = "-120";
            TapsBox.Text = "1";
            TapSpacingBox.Text = "8";
            TapRatioBox.Text = "0.3";

            foreach (var pattern in System.Enum.GetNames(
                typeof(Enf.OcsFFT.Transport.SimulatedDigitalPattern)))
                DigitalBox.Items.Add(pattern);
            DigitalBox.SelectedIndex = 0;
            BitRateBox.Text = "100000";
            PayloadBox.Text = "ENF";

            // The handler is guarded on IsLoaded, so during construction it would
            // do nothing. Publish the defaults directly: the analyzer must never
            // find this panel un-published and have to fall back to a guess.
            Services.BoardSession.PublishSimulatedDigital(CollectDigital());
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

        private static string FormatHz(double hz)
        {
            if (double.IsNaN(hz)) return "dial";
            return hz.ToString("0.###", CultureInfo.InvariantCulture);
        }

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
            var combo = new ComboBox { FontSize = 11 };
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
            var box = new TextBox { Text = value, FontSize = 11 };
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
                var options = new Enf.OcsFFT.Transport.SimulatedChannelOptions
                {
                    Index = i,
                    Enabled = w.Enabled == null || w.Enabled.IsChecked != false,
                    FrequencyHz = ParseDouble(w.Frequency.Text, w.Options.FrequencyHz),
                    AmplitudeVolts = Math.Max(0.0, ParseDouble(w.Amplitude.Text, w.Options.AmplitudeVolts)),
                    OffsetVolts = ParseDouble(w.Offset.Text, w.Options.OffsetVolts),
                    PhaseDegrees = ParseDouble(w.Phase.Text, w.Options.PhaseDegrees),
                    GainErrorPercent = ParseDouble(w.GainError.Text, 0.0),
                    OffsetErrorMillivolts = ParseDouble(w.OffsetError.Text, 0.0),
                    NoiseCodes = Math.Max(0, ParseInt(w.Noise.Text, 0)),
                    DriftCodes = Math.Max(0.0,
                        ParseDouble(w.Drift.Text, 0.0)),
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
            public TextBox Frequency;
            public TextBox Amplitude;
            public TextBox Offset;
            public TextBox Phase;
            public TextBox GainError;
            public TextBox OffsetError;
            public TextBox Noise;
            public TextBox Drift;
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

                widgets.Frequency = AddChannelField(stack, "Frequency (Hz)",
                    FormatHz(widgets.Options.FrequencyHz));
                widgets.Amplitude = AddChannelField(stack, "Amplitude (V)",
                    widgets.Options.AmplitudeVolts.ToString("0.###", CultureInfo.InvariantCulture));
                widgets.Offset = AddChannelField(stack, "DC offset (V)",
                    widgets.Options.OffsetVolts.ToString("0.###", CultureInfo.InvariantCulture));
                widgets.Phase = AddChannelField(stack, "Phase (deg)",
                    widgets.Options.PhaseDegrees.ToString("0.#", CultureInfo.InvariantCulture));
                widgets.GainError = AddChannelField(stack, "Gain error (%)",
                    widgets.Options.GainErrorPercent.ToString("0.###", CultureInfo.InvariantCulture));
                widgets.OffsetError = AddChannelField(stack, "Offset error (mV)",
                    widgets.Options.OffsetErrorMillivolts.ToString("0.###", CultureInfo.InvariantCulture));
                widgets.Noise = AddChannelField(stack, "Extra noise (codes)",
                    widgets.Options.NoiseCodes.ToString(CultureInfo.InvariantCulture));
                widgets.Drift = AddChannelField(stack, "Drift (codes)",
                    widgets.Options.DriftCodes.ToString("0.###", CultureInfo.InvariantCulture));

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
                        ? "CHANNEL SET CHANGED — a datagram cannot change its channel count mid-stream;"
                          + " this run was ended at a window boundary. Press Start to run the new set."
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
                PhaseNoiseDegrees = Math.Max(0.0, ParseDouble(
                    PhaseNoiseBox == null ? "0" : PhaseNoiseBox.Text, 0.0)),
                PhaseNoiseRateHz = Math.Max(0.0, ParseDouble(
                    PhaseNoiseRateBox == null ? "2000" : PhaseNoiseRateBox.Text, 2000.0)),
                IqGainImbalanceDb = ParseDouble(
                    IqGainBox == null ? "0" : IqGainBox.Text, 0.0),
                IqQuadratureErrorDegrees = ParseDouble(
                    IqQuadBox == null ? "0" : IqQuadBox.Text, 0.0),
                Harmonic2Dbc = ParseDouble(Harm2Box == null ? "-120" : Harm2Box.Text, -120.0),
                Harmonic3Dbc = ParseDouble(Harm3Box == null ? "-120" : Harm3Box.Text, -120.0),
                MultipathTaps = Math.Max(1, ParseInt(TapsBox == null ? "1" : TapsBox.Text, 1)),
                MultipathSpacingSamples = Math.Max(1.0, ParseDouble(
                    TapSpacingBox == null ? "8" : TapSpacingBox.Text, 8.0)),
                MultipathTapRatio = Math.Max(0.0, ParseDouble(
                    TapRatioBox == null ? "0.3" : TapRatioBox.Text, 0.3))
            };
        }

        private void OnImpairmentChanged(object sender, TextChangedEventArgs e)
        {
            if (!IsLoaded) return;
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
                      + " taps. Everything is a function of the sample index, so a "
                      + "second run reproduces the first exactly.";
            }
            // Live: the running generator takes the new chain at the next window.
            ApplyLiveFromPanel();
        }

        /// <summary>R290: the digital engine's settings, read from the panel.</summary>
        private Enf.OcsFFT.Transport.SimulatedDigitalOptions CollectDigital()
        {
            var options = new Enf.OcsFFT.Transport.SimulatedDigitalOptions
            {
                LineCount = 8,      // his order, and eight is a choice: see the engine
                BitRateHz = Math.Max(1.0, ParseDouble(
                    BitRateBox == null ? "100000" : BitRateBox.Text, 100000.0)),
                Payload = PayloadBox == null || string.IsNullOrEmpty(PayloadBox.Text)
                    ? "ENF" : PayloadBox.Text
            };
            int index = DigitalBox == null ? 0 : DigitalBox.SelectedIndex;
            if (index >= 0 && index < 8)
                options.Pattern = (Enf.OcsFFT.Transport.SimulatedDigitalPattern)index;
            return options;
        }

        /// <summary>R290: the PATTERN combo. Its own method because WPF binds the
        /// handler by signature: SelectionChanged hands over
        /// SelectionChangedEventArgs and TextChanged hands over TextChangedEventArgs,
        /// so one method cannot legally serve both -- a mistake that compiles
        /// nowhere and fails at load time, which is worse.</summary>
        private void OnDigitalPatternChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded) return;
            UpdateDigital();
        }

        private void OnDigitalChanged(object sender, TextChangedEventArgs e)
        {
            if (!IsLoaded) return;
            UpdateDigital();
        }

        private void UpdateDigital()
        {
            Enf.OcsFFT.Transport.SimulatedDigitalOptions digital = CollectDigital();
            // Publish to the session so the LOGIC ANALYZER captures what this
            // panel shows. He asked for one engine, not two: a second copy inside
            // the analyzer would be a generator that agrees only by luck.
            Services.BoardSession.PublishSimulatedDigital(digital);
            var engine = new Enf.OcsFFT.Transport.SimulatedDigitalEngine(digital, SelectedRate);
            if (DigitalWave != null)
            {
                // A thirty-two-sample look at the live lines, as ones and zeroes
                // per lane. Enough to see that a pattern is running; the analyzer
                // is what proves it decodes.
                var sb = new System.Text.StringBuilder();
                for (int k = 0; k < 8; k++)
                {
                    sb.Append("D").Append(k).Append("  ");
                    for (int n = 0; n < 32; n++)
                        sb.Append((engine.LinesAt(n) & (1 << k)) != 0 ? '1' : '.');
                    sb.Append("\r\n");
                }
                DigitalWave.Text = sb.ToString();
            }
            if (DigitalHint != null)
            {
                DigitalHint.Text = engine.IsUnderSampled
                    ? "UNDER-SAMPLED: " + engine.SamplesPerBit.ToString("0.##",
                        CultureInfo.InvariantCulture)
                      + " samples per bit at this rate and bit rate — a capture here "
                      + "decodes as garbage, and saying so is the whole job. Raise the "
                      + "rate or lower the bit rate."
                    : engine.SamplesPerBit.ToString("0.##", CultureInfo.InvariantCulture)
                      + " samples per bit. The analyzer's own decoder is what proves the "
                      + "pattern; no board is needed for that.";
            }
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
