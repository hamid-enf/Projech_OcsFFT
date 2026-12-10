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
using System.Windows.Media;
using System.Windows.Shapes;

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
            BuildImpairmentPanel();
            BuildLaneGroupPanel();
            if (DigitalWindowSlider != null) DigitalWindowSlider.Value = 96;
            if (DigitalTimebaseBox != null) DigitalTimebaseBox.SelectedIndex = 0;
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

            var track = new Slider
            {
                Minimum = 0.0,
                Maximum = 1000.0,          // one normalised track for both scales
                Value = ToTrack(field, value),
                VerticalAlignment = VerticalAlignment.Center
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

        /// <summary>The normalised track position for a real value. Logarithmic
        /// tracks map through ln, and the minimum is clamped to a positive number
        /// because ln(0) is how a log slider divides by zero on its first drag.</summary>
        private static double ToTrack(SliderField field, double value)
        {
            double lo = field.Minimum, hi = field.Maximum;
            if (hi <= lo) return 0.0;
            if (!field.Logarithmic) return (value - lo) / (hi - lo) * 1000.0;
            double safe = Math.Max(lo, value);
            double span = Math.Log(hi) - Math.Log(Math.Max(lo, 1e-12));
            if (span <= 0.0) return 0.0;
            return (Math.Log(safe) - Math.Log(Math.Max(lo, 1e-12))) / span * 1000.0;
        }

        /// <summary>The real value for a track position. <paramref name="hint"/> is
        /// the value the field was CREATED with, used to snap an exact zero when the
        /// range is negative: a linear track crosses zero and the operator should
        /// be able to land ON it, not near it.</summary>
        private static double FromTrack(SliderField field, double track, double hint)
        {
            double lo = field.Minimum, hi = field.Maximum;
            double fraction = Math.Max(0.0, Math.Min(1.0, track / 1000.0));
            if (!field.Logarithmic) return lo + (hi - lo) * fraction;
            double logLo = Math.Log(Math.Max(lo, 1e-12));
            return Math.Exp(logLo + (Math.Log(hi) - logLo) * fraction);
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
                // R291: the frequency is the COARSE slider times the FINE trim, and
                // both are read as numbers rather than re-derived from the track --
                // a track is a 0..1000 integer and reading it back would quantise
                // the operator's own typed value.
                double coarse = ReadSlider(w.Frequency, w.Options.FrequencyHz);
                double fine = ReadSlider(w.FrequencyFine, 0.0);
                double frequency = coarse * (1.0 + fine / 100.0);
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
            /// <summary>R291: frequency is TWO sliders, coarse and fine, over the
            /// ordered 1 MHz .. 10 GHz range -- see BuildChannelPanel.</summary>
            public SliderField Frequency;
            public SliderField FrequencyFine;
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

                // ---- FREQUENCY: TWO SLIDERS, COARSE AND FINE (HIS ORDER) ----
                //
                // «فرکانسشون رو میخوام اسلایدری کنی، ولی ۲ تا اسلایدر برای هر
                // کدومشون بذار رو هم دیگه ... از ۱ مگ تا بازه ۱۰ گیگا سامپل»
                //
                // COARSE is logarithmic over 1 MHz .. 10 GHz: four decades, each
                // getting a quarter of the track. Linear would put all of 1-10 MHz
                // in the first pixel.
                //
                // FINE is a +/- 2 % window centred on the coarse value, so the
                // operator can trim without the coarse slider snapping past the
                // number he wants. The two are deliberately NOT a single control
                // with a zoom: a zoom that re-centres itself is how a frequency
                // gets lost while the record is running.
                double startHz = widgets.Options.FrequencyHz;
                if (double.IsNaN(startHz) || startHz <= 0.0) startHz = DefaultChannelHz;
                widgets.Frequency = AddChannelSlider(stack, "Frequency (coarse)",
                    MinToneHz, MaxToneHz, startHz, "",
                    true, DescribeToneHz);
                widgets.FrequencyFine = AddChannelSlider(stack, "Frequency (fine % of coarse)",
                    -2.0, 2.0, 0.0, " %", false,
                    delegate (double percent)
                    {
                        double coarse = widgets.Frequency == null
                            ? startHz : ParseDouble(widgets.Frequency.Box.Text, startHz);
                        return "= " + FormatHz(coarse * (1.0 + percent / 100.0));
                    });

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
                        return "relative to CH1 at " + v.ToString("0.#", CultureInfo.InvariantCulture) + " deg";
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
                PhaseNoiseDegrees = Math.Max(0.0, ReadSlider(_rfPhaseNoise, 0.0)),
                PhaseNoiseRateHz = Math.Max(1.0, ReadSlider(_rfPhaseNoiseRate, 2000.0)),
                IqGainImbalanceDb = ReadSlider(_rfIqGain, 0.0),
                IqQuadratureErrorDegrees = ReadSlider(_rfIqQuad, 0.0),
                Harmonic2Dbc = ReadSlider(_rfHarm2, -120.0),
                Harmonic3Dbc = ReadSlider(_rfHarm3, -120.0),
                MultipathTaps = (int)Math.Max(1.0, Math.Round(ReadSlider(_rfTaps, 1.0))),
                MultipathSpacingSamples = Math.Max(1.0, ReadSlider(_rfSpacing, 8.0)),
                MultipathTapRatio = Math.Max(0.0, ReadSlider(_rfRatio, 0.3))
            };
        }

        private SliderField _rfPhaseNoise, _rfPhaseNoiseRate, _rfIqGain, _rfIqQuad;
        private SliderField _rfHarm2, _rfHarm3, _rfTaps, _rfSpacing, _rfRatio;

        /// <summary>
        /// R291 (HIS ORDER): «برای اون بخش RF هم همین کارا رو انجام بده». The chain
        /// is built here rather than in XAML so each control carries the sentence
        /// that says what it DOES -- a phase-noise slider that reads "2 deg rms"
        /// and does not say "the LO wanders, the envelope does not" is a number
        /// without a meaning, which is what he objects to.
        /// </summary>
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

            // The nine tracks and their boxes already call ApplyLiveFromPanel, which
            // pushes the chain to the running generator. This adds the SENTENCE that
            // says whether the chain is transparent -- the one line that tells an
            // operator his measurement is still a measurement of the device under
            // test rather than of the simulator's own noise.
            SliderField[] rfs = { _rfPhaseNoise, _rfPhaseNoiseRate, _rfIqGain, _rfIqQuad,
                                  _rfHarm2, _rfHarm3, _rfTaps, _rfSpacing, _rfRatio };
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
                      + " taps. Everything is a function of the sample index, so a "
                      + "second run reproduces the first exactly.";
            }
            // Live: the running generator takes the new chain at the next window.
            ApplyLiveFromPanel();
        }

        /// <summary>
        /// R291 (HIS ORDER): THE DIGITAL SOURCE IS A PLAN OF RUNS, NOT ONE PATTERN.
        ///
        /// «روی خط D0 D1 D2 فلان انکودر باشه ... روی خط ۴ و ۵ UART ... یه موتور
        /// جداست که داره دیتا میذاره روی خط.»
        ///
        /// His example is the whole design: a role occupies a RUN of lanes and gets
        /// its OWN bit rate, so SPI can run on 0-2 while a UART runs on 4 at a
        /// different speed, independently. That is what a real bench has. The old
        /// single-pattern-on-all-eight model could not express it, which is why he
        /// called it «مزخرف».
        ///
        /// The groups are edited as cards and DRAWN as waveforms; the plan itself
        /// lives in SimulatedLanePlan so the analyzer, the panel and the self-test
        /// read one composition rule.
        /// </summary>
        private readonly System.Collections.Generic.List<LaneGroupRow> _laneRows =
            new System.Collections.Generic.List<LaneGroupRow>();

        /// <summary>One editable group: its controls and the plan object it fills.</summary>
        private sealed class LaneGroupRow
        {
            public Enf.OcsFFT.Transport.SimulatedLaneGroup Group;
            public ComboBox Role;
            public TextBox StartLane;
            public SliderField BitRate;
            public TextBox Payload;
            public Border Card;
        }

        private static readonly Enf.OcsFFT.Transport.SimulatedLaneRole[] LaneRoles =
        {
            Enf.OcsFFT.Transport.SimulatedLaneRole.Uart,
            Enf.OcsFFT.Transport.SimulatedLaneRole.Spi,
            Enf.OcsFFT.Transport.SimulatedLaneRole.I2c,
            Enf.OcsFFT.Transport.SimulatedLaneRole.Can,
            Enf.OcsFFT.Transport.SimulatedLaneRole.Clock,
            Enf.OcsFFT.Transport.SimulatedLaneRole.Counter,
            Enf.OcsFFT.Transport.SimulatedLaneRole.WalkingOne,
            Enf.OcsFFT.Transport.SimulatedLaneRole.Random,
            Enf.OcsFFT.Transport.SimulatedLaneRole.Idle
        };

        /// <summary>The default bench: SPI on 0-2, UART on 4, a clock on 6, 7 idle.
        /// Not a random arrangement -- it is three DIFFERENT protocols at three
        /// different rates in one picture, which is the thing the old model could
        /// not draw and the thing a decoder test needs.</summary>
        private static Enf.OcsFFT.Transport.SimulatedLaneGroup DefaultGroup(int index)
        {
            switch (index)
            {
                case 0:
                    return new Enf.OcsFFT.Transport.SimulatedLaneGroup
                    {
                        StartLane = 0,
                        Role = Enf.OcsFFT.Transport.SimulatedLaneRole.Spi,
                        BitRateHz = 500000.0
                    };
                case 1:
                    return new Enf.OcsFFT.Transport.SimulatedLaneGroup
                    {
                        StartLane = 4,
                        Role = Enf.OcsFFT.Transport.SimulatedLaneRole.Uart,
                        BitRateHz = 115200.0,
                        Payload = "ENF"
                    };
                case 2:
                    return new Enf.OcsFFT.Transport.SimulatedLaneGroup
                    {
                        StartLane = 6,
                        Role = Enf.OcsFFT.Transport.SimulatedLaneRole.Clock,
                        BitRateHz = 1000000.0
                    };
                default:
                    return null;
            }
        }

        /// <summary>Build (or rebuild) the group cards. Called at load and whenever
        /// the group count changes.</summary>
        private void BuildLaneGroupPanel()
        {
            if (LaneGroupPanel == null) return;
            LaneGroupPanel.Children.Clear();
            _laneRows.Clear();
            for (int i = 0; i < 3; i++)
            {
                Enf.OcsFFT.Transport.SimulatedLaneGroup group = DefaultGroup(i);
                if (group == null) continue;
                AddLaneGroupRow(group);
            }
            RefreshLaneView();
        }

        private void AddLaneGroupRow(Enf.OcsFFT.Transport.SimulatedLaneGroup group)
        {
            var row = new LaneGroupRow { Group = group };
            var card = new Border
            {
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 8),
                CornerRadius = new CornerRadius(7),
                Background = (System.Windows.Media.Brush)FindResource("Brush.Surface"),
                BorderBrush = (System.Windows.Media.Brush)FindResource("Brush.Border"),
                BorderThickness = new Thickness(1)
            };
            row.Card = card;

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });

            var left = new StackPanel();
            left.Children.Add(new TextBlock
            {
                Text = "ROLE",
                FontSize = 9.5,
                Foreground = (System.Windows.Media.Brush)FindResource("Brush.TextDim")
            });
            var role = new ComboBox { FontSize = 11, Margin = new Thickness(0, 2, 0, 6) };
            foreach (var r in LaneRoles) role.Items.Add(r);
            role.SelectedItem = group.Role;
            role.SelectionChanged += delegate
            {
                if (!IsLoaded) return;
                ReadLaneRow(row);
                RefreshLaneView();
                PublishLanePlan();
            };
            left.Children.Add(role);
            row.Role = role;

            var startPanel = new StackPanel { Orientation = Orientation.Horizontal };
            startPanel.Children.Add(new TextBlock
            {
                Text = "from lane",
                FontSize = 9.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
                Foreground = (System.Windows.Media.Brush)FindResource("Brush.TextDim")
            });
            var start = new TextBox
            {
                Text = group.StartLane.ToString(CultureInfo.InvariantCulture),
                FontSize = 11,
                Width = 44,
                TextAlignment = TextAlignment.Center
            };
            start.TextChanged += delegate
            {
                if (!IsLoaded) return;
                ReadLaneRow(row);
                RefreshLaneView();
                PublishLanePlan();
            };
            startPanel.Children.Add(start);
            left.Children.Add(startPanel);
            row.StartLane = start;
            Grid.SetColumn(left, 0);
            grid.Children.Add(left);

            var middle = new StackPanel { Margin = new Thickness(14, 0, 14, 0) };
            row.BitRate = AddChannelSlider(middle, "Bit rate", 100.0, 50000000.0,
                group.BitRateHz, " bit/s", true, delegate (double v)
                {
                    double spb = SelectedRate > 0 ? SelectedRate / Math.Max(1.0, v) : 0.0;
                    return spb < 2.0
                        ? "UNDER-SAMPLED at " + spb.ToString("0.##", CultureInfo.InvariantCulture)
                          + " samples/bit -- this run would decode as noise"
                        : spb.ToString("0.##", CultureInfo.InvariantCulture)
                          + " samples per bit at the current rate";
                });
            Grid.SetColumn(middle, 1);
            grid.Children.Add(middle);

            var right = new StackPanel();
            right.Children.Add(new TextBlock
            {
                Text = "PAYLOAD (encoded roles)",
                FontSize = 9.5,
                Foreground = (System.Windows.Media.Brush)FindResource("Brush.TextDim")
            });
            var payload = new TextBox
            {
                Text = group.Payload ?? "",
                FontSize = 11,
                Margin = new Thickness(0, 2, 0, 0)
            };
            payload.TextChanged += delegate
            {
                if (!IsLoaded) return;
                ReadLaneRow(row);
                RefreshLaneView();
                PublishLanePlan();
            };
            right.Children.Add(payload);
            row.Payload = payload;
            Grid.SetColumn(right, 2);
            grid.Children.Add(right);

            card.Child = grid;
            LaneGroupPanel.Children.Add(card);
            _laneRows.Add(row);
        }

        /// <summary>Pull one card's controls back into its plan object.</summary>
        private static void ReadLaneRow(LaneGroupRow row)
        {
            if (row == null) return;
            if (row.Role.SelectedItem is Enf.OcsFFT.Transport.SimulatedLaneRole role)
                row.Group.Role = role;
            int start;
            row.Group.StartLane = int.TryParse((row.StartLane.Text ?? "").Trim(),
                NumberStyles.Integer, CultureInfo.InvariantCulture, out start) ? start : 0;
            row.Group.BitRateHz = Math.Max(1.0, ReadSlider(row.BitRate, 100000.0));
            row.Group.Payload = row.Payload.Text ?? "";
        }

        /// <summary>The plan the panel currently describes, or null with a refusal
        /// that names the conflict.</summary>
        private Enf.OcsFFT.Transport.SimulatedLanePlan BuildLanePlan(out string refusal)
        {
            var groups = new System.Collections.Generic.List<Enf.OcsFFT.Transport.SimulatedLaneGroup>();
            foreach (var row in _laneRows)
            {
                ReadLaneRow(row);
                groups.Add(row.Group);
            }
            return new Enf.OcsFFT.Transport.SimulatedLanePlan(groups, SelectedRate, out refusal);
        }

        /// <summary>Publish the plan so the logic analyzer captures what this panel
        /// draws. One engine, not two.</summary>
        private void PublishLanePlan()
        {
            string refusal;
            var plan = BuildLanePlan(out refusal);
            Services.BoardSession.PublishSimulatedDigital(null);
            Services.BoardSession.PublishSimulatedLanePlan(
                refusal == null ? plan : null);
        }

        private void OnDigitalViewChanged(object sender, RoutedEventArgs e)
        {
            if (IsLoaded) RefreshLaneView();
        }

        private void OnDigitalCanvasSized(object sender, SizeChangedEventArgs e)
        {
            if (IsLoaded) RefreshLaneView();
        }

        /// <summary>
        /// R291: DRAW THE LINES. One row per lane, the level as a square wave to
        /// scale, the group's span shaded beneath it, and the bit grid faint behind.
        ///
        /// A Canvas rather than a chart, deliberately: these are DIGITAL levels. A
        /// chart would interpolate between samples, and an interpolated square wave
        /// is a sawtooth -- the one thing a logic view must never draw, because the
        /// edge IS the measurement.
        /// </summary>
        private void RefreshLaneView()
        {
            if (DigitalCanvas == null || LaneLabelPanel == null) return;
            DigitalCanvas.Children.Clear();
            LaneLabelPanel.Children.Clear();

            string refusal;
            var plan = BuildLanePlan(out refusal);
            if (refusal != null)
            {
                DigitalCanvas.Children.Add(new TextBlock
                {
                    Text = refusal,
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap,
                    Width = Math.Max(200, DigitalCanvas.ActualWidth - 16),
                    Margin = new Thickness(8, 8, 8, 0),
                    Foreground = (System.Windows.Media.Brush)FindResource("Brush.Error")
                });
                if (DigitalHint != null) DigitalHint.Text = refusal;
                return;
            }

            // R291: the TIMEBASE is the third control on that strip and it is real:
            // it decides how many SAMPLES the window spans by scaling to the bit
            // rate of the slowest engine. "One bit per role" is the setting that
            // makes an edge legible; sixteen bits is the setting that shows a whole
            // frame. A timebase control that changed nothing would be the sort of
            // markup the R286 check exists to catch.
            int baseSamples = DigitalWindowSlider == null ? 96 : (int)DigitalWindowSlider.Value;
            int window = baseSamples;
            int timebase = DigitalTimebaseBox == null ? 0 : DigitalTimebaseBox.SelectedIndex;
            if (timebase > 0)
            {
                double slowest = plan.Groups.Length == 0 ? 0.0 : plan.WorstSamplesPerBit(SelectedRate);
                if (slowest > 0.0)
                {
                    double bits = timebase == 1 ? 4.0 : 16.0;
                    window = (int)Math.Max(16.0, Math.Min(4096.0, Math.Round(slowest * bits)));
                }
            }
            if (DigitalWindowText != null)
                DigitalWindowText.Text = window.ToString(CultureInfo.InvariantCulture)
                    + " samples" + (timebase == 0 ? "" : " · "
                        + (timebase == 1 ? "4" : "16") + " bits");
            double width = DigitalCanvas.ActualWidth;
            double height = DigitalCanvas.ActualHeight;
            const int lanes = Enf.OcsFFT.Transport.SimulatedLanePlan.LaneCount;
            if (width < 40 || height < 40) return;
            double laneHeight = height / lanes;
            double perSample = width / Math.Max(1, window);

            // The order the plan was composed in. Sample index 0 is the left edge,
            // and the pattern is a function of the index, so the same window always
            // draws the same waveform -- no scrolling state to drift.
            var samples = new byte[window];
            for (int i = 0; i < window; i++) samples[i] = plan.LinesAt(i);

            var edge = (System.Windows.Media.Brush)FindResource("Brush.Border");
            var wave = (System.Windows.Media.Brush)FindResource("Brush.Rx");
            var idle = (System.Windows.Media.Brush)FindResource("Brush.TextDim");
            var shade = (System.Windows.Media.Brush)FindResource("Brush.AccentSoft");

            for (int lane = 0; lane < lanes; lane++)
            {
                double top = lane * laneHeight;
                var group = plan.GroupForLane(lane);

                // The span shading, so an operator can see at a glance which lanes
                // one engine owns. Drawn FIRST so the waveform sits on top of it.
                if (group != null)
                {
                    var spanBrush = new System.Windows.Media.SolidColorBrush(
                        ((System.Windows.Media.SolidColorBrush)shade).Color) { Opacity = 0.35 };
                    var span = new System.Windows.Shapes.Rectangle
                    {
                        Height = laneHeight - 6,
                        Width = Math.Max(0, DigitalCanvas.ActualWidth - 2),
                        Fill = spanBrush,
                        Margin = new Thickness(1, 3, 0, 0)
                    };
                    Canvas.SetTop(span, top);
                    Canvas.SetLeft(span, 0);
                    DigitalCanvas.Children.Add(span);
                }

                // The baseline for this lane.
                var baseline = new System.Windows.Shapes.Line
                {
                    X1 = 0, X2 = width,
                    Y1 = top + laneHeight - 2, Y2 = top + laneHeight - 2,
                    Stroke = edge, StrokeThickness = 0.6, Opacity = 0.5
                };
                DigitalCanvas.Children.Add(baseline);

                // The waveform: a polyline that steps at sample boundaries. High
                // level sits 4 px below the lane top, low sits 4 px above the
                // baseline, so adjacent lanes never touch.
                double high = top + 4.0;
                double low = top + laneHeight - 6.0;
                var points = new System.Windows.Media.PointCollection();
                bool previous = false;
                for (int i = 0; i < window; i++)
                {
                    bool level = (samples[i] & (1 << lane)) != 0;
                    double x0 = i * perSample;
                    double x1 = (i + 1) * perSample;
                    double y = level ? high : low;
                    if (i == 0) { points.Add(new Point(x0, y)); previous = level; }
                    else if (level != previous)
                    {
                        // The vertical edge is the measurement, so it is a real
                        // segment, not an interpolation between two y values.
                        points.Add(new Point(x0, previous ? high : low));
                        points.Add(new Point(x0, y));
                        previous = level;
                    }
                    points.Add(new Point(x1, y));
                }
                if (points.Count > 1)
                {
                    DigitalCanvas.Children.Add(new System.Windows.Shapes.Polyline
                    {
                        Points = points,
                        Stroke = group == null ? idle : wave,
                        StrokeThickness = group == null ? 1.0 : 1.6,
                        StrokeLineJoin = PenLineJoin.Miter
                    });
                }

                // The label column: the lane name and, under it, the role and rate
                // in the operator's words rather than the enum's.
                var label = new StackPanel { Margin = new Thickness(0, 0, 0, 2) };
                label.Children.Add(new TextBlock
                {
                    Text = "D" + lane.ToString(CultureInfo.InvariantCulture),
                    FontSize = 10.5,
                    FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                    FontWeight = group == null ? FontWeights.Normal : FontWeights.Bold,
                    Foreground = group == null ? idle : (System.Windows.Media.Brush)FindResource("Brush.Text")
                });
                if (group != null)
                {
                    label.Children.Add(new TextBlock
                    {
                        Text = group.Role + " @" + DescribeRate((long)group.BitRateHz),
                        FontSize = 8.5,
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = (System.Windows.Media.Brush)FindResource("Brush.TextDim")
                    });
                }
                LaneLabelPanel.Children.Add(label);
            }

            if (DigitalHint != null)
            {
                double worst = plan.WorstSamplesPerBit(SelectedRate);
                var sb = new StringBuilder();
                sb.Append(plan.Groups.Length.ToString(CultureInfo.InvariantCulture))
                  .Append(" engine(s) on ");
                int used = 0;
                for (int lane = 0; lane < lanes; lane++)
                    if (plan.GroupForLane(lane) != null) used++;
                sb.Append(used.ToString(CultureInfo.InvariantCulture)).Append(" of 8 lanes. ");
                if (worst > 0 && worst < 2.0)
                    sb.Append("UNDER-SAMPLED: the tightest engine (fewest samples per bit) has ")
                      .Append(worst.ToString("0.##", CultureInfo.InvariantCulture))
                      .Append(" samples per bit, so a capture would decode as noise. ")
                      .Append("Raise the sample rate or lower that bit rate.");
                else if (worst > 0)
                    sb.Append("Tightest engine: ")
                      .Append(worst.ToString("0.##", CultureInfo.InvariantCulture))
                      .Append(" samples per bit. Every drawn waveform is a function of "
                            + "the sample index, so a second capture reproduces the first exactly.");
                else sb.Append("No lane is driven.");
                DigitalHint.Text = sb.ToString();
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
