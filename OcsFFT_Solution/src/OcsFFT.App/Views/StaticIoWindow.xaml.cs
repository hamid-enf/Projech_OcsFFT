// =====================================================================
// ENF OcsFFT — App / Views / StaticIoWindow.xaml.cs
// ---------------------------------------------------------------------------
// R150 (D13, the Static I/O pack UI): the virtual GPIO bench — 16 pin
// cards D0..D15 (LED reads · Button momentary · Toggle latch), the
// virtual jumper panel (an output wired to an LED — the lab wire, in
// software), the square-wave generator (one LED blinks — the pattern-gen
// seed), and the RUN clock (a DispatcherTimer; the MODEL stays pure —
// Snapshot(t) is deterministic, the window owns the clock).
// Honest notes kept visible: one source per input (no bus contention);
// a mode change unplugs whatever was connected to the pin (stated in
// the status line, never silent); unwired LEDs read 0 (the virtual
// pull-down); the bench is SIMULATED — the STM32 wire (roadmap 2.6)
// maps the same pins to real hardware later. English-only (R110).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.Core.StaticIo;

namespace Enf.OcsFFT.App.Views
{
    public partial class StaticIoWindow : Window
    {
        private readonly StaticIoBoard _board = new StaticIoBoard();
        private readonly System.Windows.Shapes.Ellipse[] _leds =
            new System.Windows.Shapes.Ellipse[StaticIoBoard.PinCount];
        private readonly List<int> _wireListInputs = new List<int>();
        private readonly List<int> _genListInputs = new List<int>();
        private System.Windows.Threading.DispatcherTimer _timer;
        private long _runStart;
        private bool _running;
        private bool _suppress;

        public StaticIoWindow()
        {
            InitializeComponent();
            _runStart = System.Diagnostics.Stopwatch.GetTimestamp();
            RebuildCards();
            RefreshSources();
            RefreshWireList();
            RefreshGenList();
            RefreshNow();
        }

        // ---- the pin cards ---------------------------------------------------

        private void RebuildCards()
        {
            // the fresh combos' SelectedIndex assignment raises
            // SelectionChanged — suppressed here, or every rebuild would
            // SetMode again and reset the driven state (the toggle bug).
            _suppress = true;
            for (int i = 0; i < _leds.Length; i++) _leds[i] = null;
            PinGrid.Children.Clear();
            for (int pin = 0; pin < StaticIoBoard.PinCount; pin++)
            {
                var name = new TextBlock
                {
                    Text = "D" + pin,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 2, 0, 4)
                };
                var combo = new ComboBox
                {
                    MinWidth = 92,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Tag = pin
                };
                string[] labels = { "LED", "Button", "Toggle" };
                for (int m = 0; m < labels.Length; m++)
                {
                    combo.Items.Add(new ComboBoxItem { Content = labels[m], Tag = m });
                }
                combo.SelectedIndex = (int)_board.ModeOf(pin);
                combo.SelectionChanged += OnPinModeChanged;
                var card = new StackPanel { Margin = new Thickness(4) };
                card.Children.Add(name);
                card.Children.Add(combo);
                card.Children.Add(BuildWidget(pin));
                PinGrid.Children.Add(card);
            }
            _suppress = false;
        }

        private UIElement BuildWidget(int pin)
        {
            StaticIoMode mode = _board.ModeOf(pin);
            if (mode == StaticIoMode.Button)
            {
                var button = new HoldButton
                {
                    Content = "PUSH",
                    MinWidth = 92,
                    MinHeight = 34,
                    Margin = new Thickness(0, 6, 0, 2),
                    Tag = pin
                };
                // R150c (ENF's report): a SUBCLASS does not receive the
                // theme's implicit <Style TargetType="Button"> — implicit
                // styles match the EXACT type and do not walk base
                // classes — so the PUSH button fell to WPF's default
                // light chrome and inherited the window's white
                // foreground: white text on a white-ish button. Re-attach
                // the HOUSE style explicitly (surface background, readable
                // text, a 1px border, rounded corners, hover + pressed
                // states — the app-wide button look, in BOTH themes).
                Style houseButtonStyle = TryFindResource(typeof(Button)) as Style;
                if (houseButtonStyle != null) button.Style = houseButtonStyle;
                // catch #41: the PROVEN surface (the KnobControl idiom) —
                // the R150 build subscribed "PreviewMouseLeftUp", a member
                // my memory invented (the real name carries "Button" in
                // the middle). The protected overrides inside HoldButton
                // are members this repo has already compiled on the
                // machine; nothing here rides on API spelling again.
                button.Pressed += OnPushButtonDown;
                button.Released += OnPushButtonUp;
                return button;
            }
            if (mode == StaticIoMode.Toggle)
            {
                var toggle = new Button
                {
                    MinWidth = 92,
                    MinHeight = 34,
                    Margin = new Thickness(0, 6, 0, 2),
                    Tag = pin
                };
                bool on = _board.Snapshot(0.0).Level[pin];
                toggle.Content = on ? "ON" : "OFF";
                if (on)
                {
                    // R150c: a SOLID green with white text — readable in
                    // both themes (the old pale green carried no contrast
                    // plan). OFF clears the local values so the theme
                    // style's own DynamicResource setters apply again.
                    toggle.Background = ToggleOnBrush;
                    toggle.Foreground = ToggleTextBrush;
                }
                else
                {
                    toggle.ClearValue(Control.BackgroundProperty);
                    toggle.ClearValue(Control.ForegroundProperty);
                }
                toggle.Click += OnToggleClick;
                return toggle;
            }
            var led = new System.Windows.Shapes.Ellipse
            {
                Width = 34,
                Height = 34,
                Margin = new Thickness(0, 8, 0, 2),
                Fill = LedDarkBrush,
                Stroke = MakeBrush(0x77, 0x77, 0x77),
                StrokeThickness = 1.0,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _leds[pin] = led;
            return led;
        }

        private void OnPinModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppress) return;
            var combo = sender as ComboBox;
            if (combo == null) return;
            int pin = (int)combo.Tag;
            var item = combo.SelectedItem as ComboBoxItem;
            if (item == null) return;
            var mode = (StaticIoMode)(int)item.Tag;
            // what is connected to this pin right now? (SetMode unplugs it)
            int connections = 0;
            foreach (StaticIoWire wire in _board.GetWires())
            {
                if (wire.FromOutput == pin || wire.ToInput == pin) connections++;
            }
            if (_board.GetGeneratorHz(pin) > 0) connections++;
            try
            {
                _board.SetMode(pin, mode);
            }
            catch (Exception ex)
            {
                SetStatus("INVALID — " + ex.Message, FailBrush);
                RebuildCards();
                return;
            }
            RebuildCards();
            RefreshSources();
            RefreshWireList();
            RefreshGenList();
            RefreshNow();
            SetStatus("D" + pin + " set to " + item.Content + "."
                + (connections > 0
                    ? "  " + connections + " connection(s) on the pin were UNPLUGGED (a mode change rewires the pin — stated, never silent)."
                    : ""), null);
        }

        // ---- driving -----------------------------------------------------------

        private void OnPushButtonDown(object sender, EventArgs e)
        {
            var button = sender as HoldButton;
            if (button == null) return;
            int pin = (int)button.Tag;
            try { _board.Press(pin); }
            catch (Exception ex) { SetStatus("INVALID — " + ex.Message, FailBrush); return; }
            RefreshNow();
        }

        private void OnPushButtonUp(object sender, EventArgs e)
        {
            var button = sender as HoldButton;
            if (button == null) return;
            int pin = (int)button.Tag;
            try { _board.Release(pin); }
            catch (Exception ex) { SetStatus("INVALID — " + ex.Message, FailBrush); return; }
            RefreshNow();
        }

        private void OnToggleClick(object sender, RoutedEventArgs e)
        {
            var toggle = sender as Button;
            if (toggle == null) return;
            int pin = (int)toggle.Tag;
            try { _board.Flip(pin); }
            catch (Exception ex) { SetStatus("INVALID — " + ex.Message, FailBrush); return; }
            RebuildCards();
            RefreshNow();
        }

        // ---- wiring (the virtual jumpers) ------------------------------------------

        private void OnAddWire(object sender, RoutedEventArgs e)
        {
            int? from = ComboPin(WireFromCombo);
            int? to = ComboPin(WireToCombo);
            if (!from.HasValue || !to.HasValue)
            {
                SetStatus("Pick both ends first — 'from' needs a Button/Toggle pin, 'to' a free LED.",
                    FailBrush);
                return;
            }
            try
            {
                _board.AddWire(from.Value, to.Value);
            }
            catch (Exception ex)
            {
                SetStatus("INVALID — " + ex.Message, FailBrush);
                return;
            }
            RefreshSources();
            RefreshWireList();
            RefreshNow();
            SetStatus("Jumper added: D" + from.Value + " → D" + to.Value
                + " (the LED follows its driver).", PassBrush);
        }

        private void OnRemoveWire(object sender, RoutedEventArgs e)
        {
            int index = WireList.SelectedIndex;
            if (index < 0 || index >= _wireListInputs.Count)
            {
                SetStatus("Select a jumper in the list first.", FailBrush);
                return;
            }
            int to = _wireListInputs[index];
            _board.RemoveWire(to);
            RefreshSources();
            RefreshWireList();
            RefreshNow();
            SetStatus("Jumper to D" + to + " removed — the LED reads 0 again (the virtual pull-down).",
                null);
        }

        // ---- the generator ------------------------------------------------------------

        private void OnAttachGenerator(object sender, RoutedEventArgs e)
        {
            int? to = ComboPin(GenToCombo);
            if (!to.HasValue)
            {
                SetStatus("Pick the LED the generator feeds (make one first — the default pins are all LEDs).",
                    FailBrush);
                return;
            }
            double frequency;
            if (!TryParseNumber(GenFreqBox.Text, out frequency))
            {
                SetStatus("INVALID — the frequency must be a number (Hz).", FailBrush);
                return;
            }
            try
            {
                _board.AttachGenerator(to.Value, frequency);
            }
            catch (Exception ex)
            {
                SetStatus("INVALID — " + ex.Message, FailBrush);
                return;
            }
            RefreshSources();
            RefreshGenList();
            RefreshNow();
            SetStatus("Generator attached: D" + to.Value + " @ "
                + frequency.ToString("0.###", CultureInfo.InvariantCulture)
                + " Hz — the LED blinks while Run is on.", PassBrush);
        }

        private void OnDetachGenerator(object sender, RoutedEventArgs e)
        {
            int index = GenList.SelectedIndex;
            if (index < 0 || index >= _genListInputs.Count)
            {
                SetStatus("Select a generator in the list first.", FailBrush);
                return;
            }
            int to = _genListInputs[index];
            _board.DetachGenerator(to);
            RefreshSources();
            RefreshGenList();
            RefreshNow();
            SetStatus("Generator detached from D" + to + " — the pin reads 0 again.", null);
        }

        // ---- the run clock ---------------------------------------------------------------

        private void OnRun(object sender, RoutedEventArgs e)
        {
            if (_running)
            {
                if (_timer != null) _timer.Stop();
                _running = false;
                RunButton.Content = "Run ▶";
                SetStatus("Stopped — the display holds; buttons and toggles still respond (every interaction refreshes).",
                    null);
                return;
            }
            _runStart = System.Diagnostics.Stopwatch.GetTimestamp();
            if (_timer == null)
            {
                _timer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(1000.0 / RateHz())
                };
                _timer.Tick += OnRunTick;
            }
            _timer.Interval = TimeSpan.FromMilliseconds(1000.0 / RateHz());
            _timer.Start();
            _running = true;
            RunButton.Content = "Stop ■";
            RefreshNow();
            SetStatus("Running at " + RateHz().ToString("0.#",
                CultureInfo.InvariantCulture) + " Hz — generator LEDs animate; buttons and toggles are immediate.",
                PassBrush);
        }

        private void OnRunTick(object sender, EventArgs e)
        {
            RefreshNow();
        }

        private void OnRateChanged(object sender, SelectionChangedEventArgs e)
        {
            if (RunButton == null || !_running || _timer == null) return;
            _timer.Interval = TimeSpan.FromMilliseconds(1000.0 / RateHz());
        }

        private double RateHz()
        {
            int[] rates = { 1, 2, 5, 10, 20 };
            int index = RateCombo.SelectedIndex;
            return index >= 0 && index < rates.Length ? rates[index] : 10.0;
        }

        private double ElapsedSeconds()
        {
            return (System.Diagnostics.Stopwatch.GetTimestamp() - _runStart)
                / (double)System.Diagnostics.Stopwatch.Frequency;
        }

        // ---- refresh ---------------------------------------------------------------------

        private void RefreshNow()
        {
            double t = ElapsedSeconds();
            StaticIoSnapshot snapshot = _board.Snapshot(t);
            for (int pin = 0; pin < StaticIoBoard.PinCount; pin++)
            {
                if (_leds[pin] != null)
                {
                    _leds[pin].Fill = snapshot.Level[pin] ? LedLitBrush : LedDarkBrush;
                }
            }
            WordText.Text = "word 0x" + snapshot.WordAll.ToString("X4",
                CultureInfo.InvariantCulture);
            ClockText.Text = "t = " + t.ToString("0.00", CultureInfo.InvariantCulture) + " s";
        }

        private void RefreshSources()
        {
            _suppress = true;
            WireFromCombo.Items.Clear();
            WireToCombo.Items.Clear();
            GenToCombo.Items.Clear();
            for (int pin = 0; pin < StaticIoBoard.PinCount; pin++)
            {
                bool isOutput = _board.IsOutput(pin);
                if (isOutput)
                {
                    WireFromCombo.Items.Add(PinItem(pin));
                }
                else
                {
                    bool fed = _board.GetGeneratorHz(pin) > 0;
                    foreach (StaticIoWire wire in _board.GetWires())
                    {
                        if (wire.ToInput == pin) fed = true;
                    }
                    if (!fed) WireToCombo.Items.Add(PinItem(pin));
                    GenToCombo.Items.Add(PinItem(pin));
                }
            }
            if (WireFromCombo.Items.Count > 0) WireFromCombo.SelectedIndex = 0;
            if (WireToCombo.Items.Count > 0) WireToCombo.SelectedIndex = 0;
            if (GenToCombo.Items.Count > 0) GenToCombo.SelectedIndex = 0;
            _suppress = false;
        }

        private void RefreshWireList()
        {
            WireList.Items.Clear();
            _wireListInputs.Clear();
            foreach (StaticIoWire wire in _board.GetWires())
            {
                WireList.Items.Add("D" + wire.FromOutput + " → D" + wire.ToInput
                    + "   (the LED follows D" + wire.FromOutput + ")");
                _wireListInputs.Add(wire.ToInput);
            }
        }

        private void RefreshGenList()
        {
            GenList.Items.Clear();
            _genListInputs.Clear();
            for (int pin = 0; pin < StaticIoBoard.PinCount; pin++)
            {
                double frequency = _board.GetGeneratorHz(pin);
                if (frequency <= 0) continue;
                GenList.Items.Add("D" + pin + " @ "
                    + frequency.ToString("0.###", CultureInfo.InvariantCulture) + " Hz");
                _genListInputs.Add(pin);
            }
        }

        // ---- helpers -----------------------------------------------------------------------

        private static ComboBoxItem PinItem(int pin)
        {
            return new ComboBoxItem { Content = "D" + pin, Tag = pin };
        }

        private static int? ComboPin(ComboBox combo)
        {
            var item = combo != null ? combo.SelectedItem as ComboBoxItem : null;
            return item == null ? (int?)null : (int)item.Tag;
        }

        private static bool TryParseNumber(string text, out double value)
        {
            value = 0.0;
            if (text == null) return false;
            if (!double.TryParse(text.Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value)) return false;
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private void SetStatus(string text, SolidColorBrush brush)
        {
            StatusText.Text = text;
            StatusText.Foreground = brush ?? StatusText.Foreground;
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (_timer != null) _timer.Stop();
            base.OnClosing(e);
        }

        // ---- the momentary button (catch #41) --------------------------------------

        /// <summary>The momentary PUSH button on the PROVEN surface — the
        /// KnobControl idiom (protected On* overrides), not CLR-event
        /// subscription: the R150 build bet on "PreviewMouseLeftUp", a
        /// member my memory invented — the real name carries "Button" in
        /// the middle (PreviewMouseLeftButtonUp); the DOWN line compiled
        /// because that one was spelled right, which is exactly why only
        /// ONE error appeared on the machine. ButtonBase captures the
        /// mouse on press, so the release arrives even outside the button
        /// — honest momentary semantics, no stuck drives.</summary>
        private sealed class HoldButton : Button
        {
            /// <summary>Raised while the button is held (left button down).</summary>
            public event EventHandler Pressed;
            /// <summary>Raised on release (left button up — anywhere, captured).</summary>
            public event EventHandler Released;
            private bool _held;

            protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
            {
                base.OnMouseLeftButtonDown(e);   // ButtonBase captures the mouse
                _held = true;
                EventHandler pressed = Pressed;
                if (pressed != null) pressed(this, EventArgs.Empty);
            }

            protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
            {
                base.OnMouseLeftButtonUp(e);
                if (!_held) return;
                _held = false;
                EventHandler released = Released;
                if (released != null) released(this, EventArgs.Empty);
            }
        }

        // ---- the palette --------------------------------------------------------------------

        private static readonly SolidColorBrush PassBrush = MakeBrush(0x1B, 0x5E, 0x20);
        private static readonly SolidColorBrush FailBrush = MakeBrush(0xB7, 0x1C, 0x1C);
        private static readonly SolidColorBrush LedLitBrush = MakeBrush(0x2E, 0xCC, 0x40);
        private static readonly SolidColorBrush LedDarkBrush = MakeBrush(0x37, 0x47, 0x4B);
        private static readonly SolidColorBrush ToggleOnBrush = MakeBrush(0x2E, 0x7D, 0x32);
        private static readonly SolidColorBrush ToggleTextBrush = MakeBrush(0xFF, 0xFF, 0xFF);

        private static SolidColorBrush MakeBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }
}
