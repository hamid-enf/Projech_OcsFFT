// =====================================================================
// ENF OcsFFT — App / Controls / KnobControl.xaml.cs
// ---------------------------------------------------------------------------
// Stage 7.0: the rotary knob control. All VALUE logic lives in Core
// (KnobValue over a KnobLadder — mirror70-verified); this file is input
// plumbing and drawing only: vertical drag, wheel, keyboard (Shift =
// fine), touch drag; the needle maps the value logarithmically onto a
// 270° sweep; the readout formats via KnobFormat.Engineering.
// =====================================================================

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.Core.Ui;

namespace Enf.OcsFFT.App.Controls
{
    public partial class KnobControl : UserControl
    {
        /// <summary>Pixels of vertical drag for one step.</summary>
        private const double DragPixelsPerStep = 8.0;

        private KnobValue _knob;
        private double _dragAccumulator;
        private double _lastDragY;
        private bool _dragging;

        /// <summary>Raised after every value change (coarse, fine or set).</summary>
        public event EventHandler ValueChanged;

        public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
            "Label", typeof(string), typeof(KnobControl),
            new PropertyMetadata("knob", OnLabelChanged));

        /// <summary>The dial's diameter in pixels (R66: default 96 — the R65
        /// 64 px dial was too small for a primary instrument control).</summary>
        public static readonly DependencyProperty DialSizeProperty = DependencyProperty.Register(
            "DialSize", typeof(double), typeof(KnobControl),
            new PropertyMetadata(96.0, OnDialSizeChanged));

        public KnobControl()
        {
            InitializeComponent();
            // A usable default until the host configures the real ladder
            // (the windows configure in their constructors, after
            // InitializeComponent — the R59b ordering).
            Configure(KnobLadder.FromSequence125(1e-6, 1.0), 1e-4);
            ApplyDialSize();
            BuildTicks(11);
        }

        /// <summary>The dial's diameter in pixels.</summary>
        public double DialSize
        {
            get { return (double)GetValue(DialSizeProperty); }
            set { SetValue(DialSizeProperty, value); }
        }

        private static void OnDialSizeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((KnobControl)d).ApplyDialSize();
        }

        private void ApplyDialSize()
        {
            if (DialGrid == null || NeedleLine == null || CenterDot == null) return;
            double size = DialSize;
            if (double.IsNaN(size) || size < 48) size = 48;
            if (size > 256) size = 256;
            DialGrid.Width = size;
            DialGrid.Height = size;
            double c = size / 2.0;
            NeedleLine.X1 = c;
            NeedleLine.Y1 = c;
            NeedleLine.X2 = c;
            NeedleLine.Y2 = Math.Max(4.0, c - size * 0.7);
            CenterDot.Width = Math.Max(6.0, size * 0.11);
            CenterDot.Height = CenterDot.Width;
            BuildTicks(11);
        }

        /// <summary>Caption above the dial (e.g. "s/div").</summary>
        public string Label
        {
            get { return (string)GetValue(LabelProperty); }
            set { SetValue(LabelProperty, value); }
        }

        private static void OnLabelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var knob = (KnobControl)d;
            if (knob.LabelText != null)
            {
                knob.LabelText.Text = e.NewValue == null ? "" : (string)e.NewValue;
            }
        }

        /// <summary>The current value (always inside the ladder's span).</summary>
        public double Value
        {
            get { return _knob == null ? 0.0 : _knob.Value; }
        }

        /// <summary>Unit shown in the readout (e.g. "s", "V").</summary>
        public string Unit { get; set; }

        /// <summary>Install the ladder + initial value (call once, after InitializeComponent).</summary>
        public void Configure(KnobLadder ladder, double initial)
        {
            _knob = new KnobValue(ladder, initial);
            Refresh();
        }

        /// <summary>Set an arbitrary value (clamped); raises ValueChanged.</summary>
        public void SetValue(double value)
        {
            if (_knob == null) return;
            double before = _knob.Value;
            _knob.SetValue(value);
            if (_knob.Value != before)
            {
                Refresh();
                OnValueChanged();
            }
        }

        private void Step(bool up, bool fine)
        {
            if (_knob == null) return;
            double before = _knob.Value;
            if (fine)
            {
                if (up) _knob.FineUp();
                else _knob.FineDown();
            }
            else
            {
                if (up) _knob.CoarseUp();
                else _knob.CoarseDown();
            }
            if (_knob.Value != before)
            {
                Refresh();
                OnValueChanged();
            }
        }

        private void OnValueChanged()
        {
            var handler = ValueChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void Refresh()
        {
            if (_knob == null || ValueText == null) return;
            ValueText.Text = KnobFormat.Engineering(_knob.Value, string.IsNullOrEmpty(Unit) ? "" : Unit);
            // Logarithmic needle sweep: bottom rung at -135°, top rung at +135°.
            double logMin = Math.Log(_knob.Minimum);
            double logMax = Math.Log(_knob.Maximum);
            double fraction = logMax > logMin
                ? (Math.Log(_knob.Value) - logMin) / (logMax - logMin)
                : 0.0;
            NeedleRotation.Angle = -135.0 + 270.0 * fraction;
        }

        private void BuildTicks(int count)
        {
            if (TickCanvas == null) return;
            TickCanvas.Children.Clear();
            double size = DialSize;
            if (double.IsNaN(size) || size < 48) size = 48;
            if (size > 256) size = 256;
            double c = size / 2.0;
            double outer = c - 3.0;
            double inner = outer - Math.Max(4.0, size * 0.07);
            for (int i = 0; i < count; i++)
            {
                double angle = (-135.0 + 270.0 * i / (count - 1)) * Math.PI / 180.0;
                var tick = new Line
                {
                    X1 = c + outer * Math.Sin(angle),
                    Y1 = c - outer * Math.Cos(angle),
                    X2 = c + inner * Math.Sin(angle),
                    Y2 = c - inner * Math.Cos(angle),
                    StrokeThickness = 1,
                    Stroke = TryFindResource("Brush.Border") as Brush
                };
                TickCanvas.Children.Add(tick);
            }
        }

        // ------------------------------------------------------------------
        // Input: vertical drag (up = increase).
        // ------------------------------------------------------------------
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            _dragging = true;
            _lastDragY = e.GetPosition(DialGrid).Y;
            _dragAccumulator = 0;
            // Keyboard focus so Up/Down/PgUp/PgDn reach the knob (touch
            // drags arrive here too, via WPF's touch-to-mouse promotion —
            // charts carry the pinch gestures, knobs do not need them).
            if (!DialGrid.IsKeyboardFocused) DialGrid.Focus();
            DialGrid.CaptureMouse();
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_dragging) return;
            double y = e.GetPosition(DialGrid).Y;
            _dragAccumulator += _lastDragY - y;   // upward drag increases
            _lastDragY = y;
            bool fine = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
            while (_dragAccumulator >= DragPixelsPerStep)
            {
                Step(true, fine);
                _dragAccumulator -= DragPixelsPerStep;
            }
            while (_dragAccumulator <= -DragPixelsPerStep)
            {
                Step(false, fine);
                _dragAccumulator += DragPixelsPerStep;
            }
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (!_dragging) return;
            _dragging = false;
            DialGrid.ReleaseMouseCapture();
            e.Handled = true;
        }

        // ------------------------------------------------------------------
        // Input: mouse wheel (Shift = fine).
        // ------------------------------------------------------------------
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            bool fine = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
            Step(e.Delta > 0, fine);
            e.Handled = true;
        }

        // ------------------------------------------------------------------
        // Input: keyboard — Up/Down (Shift = fine), PgUp/PgDn = 3 coarse.
        // ------------------------------------------------------------------
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            bool fine = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
            switch (e.Key)
            {
                case Key.Up:
                    Step(true, fine);
                    e.Handled = true;
                    break;
                case Key.Down:
                    Step(false, fine);
                    e.Handled = true;
                    break;
                case Key.PageUp:
                    Step(true, false);
                    Step(true, false);
                    Step(true, false);
                    e.Handled = true;
                    break;
                case Key.PageDown:
                    Step(false, false);
                    Step(false, false);
                    Step(false, false);
                    e.Handled = true;
                    break;
            }
        }

    }
}
