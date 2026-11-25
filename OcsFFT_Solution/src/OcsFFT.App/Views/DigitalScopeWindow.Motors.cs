// =====================================================================
// ENF OcsFFT — App / Views / DigitalScopeWindow.Motors.cs  (R154)
// ---------------------------------------------------------------------------
// The MOTOR PANELS, inside the Digital Output instrument (his order:
// «توی همون دیجیتال اینپوت این بخش‌ها رو داشته باشه»).
//
// Three tabs, one law each:
//   SERVO   — one output per servo, 50 Hz frame, a static duty; the
//             travel is a host ramp at the frame rate (a pattern is not
//             needed and would waste the timer's one DMA path).
//   DC      — PWM + DIR, an S-curve host ramp and coast. Brake is
//             disabled until a driver-specific brake contract exists.
//             Estimated RPM and stall current are shown for the bench.
//   STEPPER — driver mode: a DMA PULSE TABLE on STEP (zero CPU, exact
//             rate) + DIR static; 4/5-wire mode: four static duties
//             clocked by the host, at the honest ceiling.
//
// Every action goes through the ONE board session and the R153 FIFO, so
// a motor command can never interleave with a rack Apply or a Live burst.
// A claimed output is shown LOCKED in the rack (two owners on one CCR is
// the silent-failure class we removed in R153).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Motion;
using Enf.OcsFFT.Transport;

namespace Enf.OcsFFT.App.Views
{
    public partial class DigitalScopeWindow
    {
        private MotorPlanner _motorPlanner;
        private readonly List<MotorSlot> _servos = new List<MotorSlot>();
        private readonly List<MotorSlot> _dcMotors = new List<MotorSlot>();
        private readonly List<MotorSlot> _steppers = new List<MotorSlot>();
        // ---------------------------------------------------------------
        // the panel
        // ---------------------------------------------------------------
        /// <summary>R156 (his order — «اصلا جالب نیست» the top expander): the
        /// three motor tabs live in the LEFT dock now, beside the timers,
        /// under the same notebook as the rack. Each panel climbs into its
        /// own host (MotorServoHost / MotorDcHost / MotorStepperHost); the
        /// dry-run read-out stays shared at the dock's foot, so whatever
        /// tab he is on prints into the same place.</summary>
        private void InitMotorTabs()
        {
            if (MotorServoHost != null) MotorServoHost.Content = BuildServoTab();
            if (MotorDcHost != null) MotorDcHost.Content = BuildDcTab();
            if (MotorStepperHost != null) MotorStepperHost.Content = BuildStepperTab();
        }

        private static TextBlock MotorLabel(string text, string tip)
        {
            return new TextBlock
            {
                Text = text,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 5, 0),
                ToolTip = tip
            };
        }

        private StackPanel MotorCard(string title, string tip)
        {
            var head = new TextBlock
            {
                Text = title,
                FontWeight = FontWeights.SemiBold,
                ToolTip = tip
            };
            var panel = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            panel.Children.Add(head);
            return panel;
        }

        // ---------------------------------------------------------------
        // SERVO
        // ---------------------------------------------------------------
        private UIElement BuildServoTab()
        {
            var host = new StackPanel { Margin = new Thickness(6) };
            var bar = new WrapPanel();
            var add = new Button
            {
                Content = "Add servo",
                MinWidth = 92,
                ToolTip = "Claim the next free output as a servo (50 Hz frame, 0.5–2.5 ms pulse). "
                    + "Each servo owns one pin; the firmware needs no changes for this."
            };
            add.Click += delegate { AddServo(); };
            bar.Children.Add(add);
            var all = new Button
            {
                Content = "Centre all",
                MinWidth = 92,
                Margin = new Thickness(6, 0, 0, 0),
                ToolTip = "Slew every servo to 90° (the safe centre) over the ramp time."
            };
            all.Click += delegate { CentreAllServos(); };
            bar.Children.Add(all);
            _servoSummary = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0),
                Foreground = (Brush)FindResource("Brush.TextDim")
            };
            bar.Children.Add(_servoSummary);
            host.Children.Add(bar);

            _servoList = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            host.Children.Add(_servoList);
            host.Children.Add(new TextBlock
            {
                Text = "A servo holds its position by itself: the duty IS the angle. "
                     + "Nothing is clocked by the app after the send (zero CPU, zero jitter).",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0),
                FontSize = 11,
                Foreground = (Brush)FindResource("Brush.TextDim")
            });
            RefreshMotorSummary();
            return host;
        }

        private StackPanel _servoList;
        private TextBlock _servoSummary;

        private ComboBox CreateMotorPinSelector(int suggestedIndex, double width)
        {
            var box = new ComboBox
            {
                Width = width,
                Height = 24,
                Padding = new Thickness(5, 1, 3, 1),
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            };
            IList<PwmOutputInfo> outputs = _motorPlanner != null ? _motorPlanner.Outputs : null;
            if (outputs != null)
            {
                for (int i = 0; i < outputs.Count; i++)
                {
                    PwmOutputInfo o = outputs[i];
                    string dma = o.PatternCapable ? " [DMA]" : "";
                    string taken = (_motorPlanner != null && _motorPlanner.IsClaimed(i)) ? " (in use)" : "";
                    box.Items.Add(o.PinName + " · TIM" + o.Timer.ToString(CultureInfo.InvariantCulture)
                        + " CH" + o.Channel.ToString(CultureInfo.InvariantCulture) + dma + taken);
                }
            }
            if (box.Items.Count > 0)
            {
                box.SelectedIndex = (suggestedIndex >= 0 && suggestedIndex < box.Items.Count) ? suggestedIndex : 0;
            }
            return box;
        }

        private static void StyleArmButton(Button btn, bool armed)
        {
            if (btn == null) return;
            btn.Content = armed ? "\u25cf ARMED (Disarm)" : "\u25cb Arm Output";
            btn.FontWeight = FontWeights.SemiBold;
            btn.Background = new SolidColorBrush(armed
                ? Color.FromRgb(0x16, 0x35, 0x26)
                : Color.FromRgb(0x28, 0x21, 0x17));
            btn.BorderBrush = new SolidColorBrush(armed
                ? Color.FromRgb(0x34, 0xD3, 0x99)
                : Color.FromRgb(0xF5, 0x9E, 0x0B));
            btn.Foreground = new SolidColorBrush(armed
                ? Color.FromRgb(0x6E, 0xE7, 0xB7)
                : Color.FromRgb(0xFB, 0xBF, 0x24));
        }

        private void AddServo()
        {
            if (_motorPlanner == null || _motorPlanner.Outputs.Count == 0)
            {
                HintText.Text = "Connect a board first — a servo requires choosing a physical PWM pin.";
                return;
            }
            var slot = new MotorSlot
            {
                Kind = MotorKind.Servo,
                Name = "Servo " + (_servos.Count + 1),
                Setpoint = 90.0,
                Armed = false
            };
            _servos.Add(slot);
            _servoList.Children.Add(BuildServoRow(slot));
            RefreshMotorSummary();
            HintText.Text = slot.Name + " added DISARMED (output safe OFF) — select its PWM pin and click Arm Output when ready.";
        }

        private UIElement BuildServoRow(MotorSlot slot)
        {
            int[] suggested = _motorPlanner.SuggestDefaultOutputs(MotorKind.Servo, StepperWiring.DriverStepDir, slot);
            int defIdx = suggested.Length > 0 ? suggested[0] : 0;

            var card = MotorCard(slot.Name + "  ·  [DISARMED — Select Pin]",
                "Select the physical PWM pin wired to this servo, then click Arm Output. 50 Hz frame; 0.5 ms = 0°, 1.5 ms = 90°, 2.5 ms = 180°.");
            var titleBlock = card.Children[0] as TextBlock;

            var pinBar = new WrapPanel { Margin = new Thickness(0, 4, 0, 2) };
            pinBar.Children.Add(MotorLabel("PWM Pin:", "Choose the exact STM32H743 PWM output pin connected to your servo signal wire."));
            ComboBox pinCombo = CreateMotorPinSelector(defIdx, 176);
            pinBar.Children.Add(pinCombo);

            var armBtn = new Button
            {
                MinWidth = 116,
                Height = 24,
                Margin = new Thickness(8, 0, 0, 0),
                Padding = new Thickness(8, 1, 8, 1),
                ToolTip = "Safety gate: claims the selected pin and enables live 50 Hz servo PWM output (or parks & releases the pin when disarmed)."
            };
            StyleArmButton(armBtn, false);
            pinBar.Children.Add(armBtn);

            var rel = new Button
            {
                Content = "Remove",
                MinWidth = 64,
                Height = 24,
                Margin = new Thickness(6, 0, 0, 0),
                ToolTip = "Park this output (duty 0), release any claimed pin, and remove this servo card."
            };
            pinBar.Children.Add(rel);
            card.Children.Add(pinBar);

            var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            var slider = new Slider
            {
                Minimum = 0, Maximum = 180, Value = 90, Width = 210,
                IsMoveToPointEnabled = true,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Commanded servo angle (0..180°). Transmits to hardware only while Armed."
            };
            var box = new TextBox { Width = 54, Text = "90", Margin = new Thickness(8, 0, 0, 0) };
            var sendBtn = new Button
            {
                Content = "Send Angle",
                MinWidth = 76,
                Height = 24,
                Margin = new Thickness(8, 0, 0, 0),
                ToolTip = "Transmit the current servo angle pulse (requires Arm Output)."
            };
            var readout = new TextBlock
            {
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                Foreground = (Brush)FindResource("Brush.TextDim")
            };
            Action<double> show = delegate(double deg)
            {
                double pulse = ServoLaw.PulseUs(deg);
                int selPin = pinCombo.SelectedIndex;
                bool wide32 = selPin >= 0 && selPin < _motorPlanner.Outputs.Count && _motorPlanner.Outputs[selPin].Wide32;
                double res = MotorWire.ServoResolutionDegrees(deg, _timerClockHz, wide32);
                string stateTag = slot.Armed ? "ARMED" : "SAFE OFF";
                readout.Text = "[" + stateTag + "] " + pulse.ToString("0", CultureInfo.InvariantCulture) + " us · duty "
                    + ServoLaw.DutyPercent(deg).ToString("0.00", CultureInfo.InvariantCulture) + " % · "
                    + (double.IsNaN(res) ? "res n/a" : res.ToString("0.00", CultureInfo.InvariantCulture) + " deg/cnt");
            };

            armBtn.Click += delegate
            {
                if (!slot.Armed)
                {
                    MotorAllocation alloc = _motorPlanner.AllocateExplicit(slot, new int[] { pinCombo.SelectedIndex });
                    if (!alloc.Ok)
                    {
                        HintText.Text = "⚠ " + alloc.Refusal;
                        return;
                    }
                    slot.Armed = true;
                    pinCombo.IsEnabled = false;
                    StyleArmButton(armBtn, true);
                    if (titleBlock != null) titleBlock.Text = slot.Name + "  ·  " + slot.Pins[0].PinName + " (ARMED)";
                    RefreshMotorSummary();
                    LockRackRowsForMotors();
                    show(slider.Value);
                    SendServoAngle(slot, slider.Value);
                }
                else
                {
                    SendMotorStop(slot);
                    _motorPlanner.Release(slot);
                    pinCombo.IsEnabled = true;
                    StyleArmButton(armBtn, false);
                    if (titleBlock != null) titleBlock.Text = slot.Name + "  ·  [DISARMED — Select Pin]";
                    RefreshMotorSummary();
                    LockRackRowsForMotors();
                    show(slider.Value);
                    HintText.Text = slot.Name + " disarmed — pin parked & released.";
                }
            };

            bool sync = false;
            pinCombo.SelectionChanged += delegate { show(slider.Value); };
            slider.ValueChanged += delegate
            {
                if (sync) return;
                sync = true;
                box.Text = slider.Value.ToString("0.#", CultureInfo.InvariantCulture);
                sync = false;
                slot.Setpoint = slider.Value;
                show(slider.Value);
                if (slot.Armed) SendServoAngle(slot, slider.Value);
            };
            box.TextChanged += delegate
            {
                if (sync) return;
                double deg;
                if (!double.TryParse((box.Text ?? "").Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out deg)) return;
                if (deg < 0) deg = 0;
                if (deg > 180) deg = 180;
                sync = true;
                slider.Value = deg;
                sync = false;
                slot.Setpoint = deg;
                show(deg);
                if (slot.Armed) SendServoAngle(slot, deg);
            };
            sendBtn.Click += delegate
            {
                if (!slot.Armed)
                {
                    HintText.Text = "⚠ " + slot.Name + " is Disarmed — select its PWM pin and click Arm Output first.";
                    return;
                }
                SendServoAngle(slot, slider.Value);
            };
            rel.Click += delegate
            {
                if (slot.Armed && slot.Pins.Count > 0) SendMotorStop(slot);
                _motorPlanner.Release(slot);
                _servos.Remove(slot);
                _servoList.Children.Remove(card);
                RefreshMotorSummary();
                LockRackRowsForMotors();
            };
            row.Children.Add(slider);
            row.Children.Add(box);
            row.Children.Add(new TextBlock { Text = "deg", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) });
            row.Children.Add(sendBtn);
            row.Children.Add(readout);
            card.Children.Add(row);
            show(90);
            return card;
        }

        private void SendServoAngle(MotorSlot slot, double angleDeg)
        {
            if (slot == null || !slot.Armed || slot.Pins.Count == 0)
            {
                HintText.Text = "⚠ Servo is Disarmed — select its PWM pin and click Arm Output before driving hardware.";
                return;
            }
            slot.Setpoint = angleDeg;
            MotorWireAction action;
            try { action = MotorWire.Servo(slot.Pins[0], angleDeg, _timerClockHz); }
            catch (Exception ex) { HintText.Text = "⚠ " + ex.Message; return; }
            SendMotorActions(new List<MotorWireAction> { action },
                "Servo " + slot.Pins[0].PinName + " → " + angleDeg.ToString("0.#", CultureInfo.InvariantCulture) + "°");
        }

        private void CentreAllServos()
        {
            int armedCount = 0;
            foreach (MotorSlot slot in _servos)
            {
                if (slot.Armed && slot.Pins.Count > 0)
                {
                    SendServoAngle(slot, 90.0);
                    armedCount++;
                }
            }
            if (armedCount == 0)
            {
                HintText.Text = "No armed servos — select each servo's PWM pin and click Arm Output first.";
            }
        }

        // ---------------------------------------------------------------
        // DC
        // ---------------------------------------------------------------
        private StackPanel _dcList;
        private TextBlock _dcSummary;

        private UIElement BuildDcTab()
        {
            var host = new StackPanel { Margin = new Thickness(6) };
            var bar = new WrapPanel();
            var add = new Button
            {
                Content = "Add DC motor",
                MinWidth = 108,
                ToolTip = "Claim two outputs: PWM (speed) + DIR (direction). Works with any "
                    + "H-bridge/driver board (L298N, TB6612, BTS7960)."
            };
            add.Click += delegate { AddDcMotor(); };
            bar.Children.Add(add);
            _dcSummary = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0),
                Foreground = (Brush)FindResource("Brush.TextDim")
            };
            bar.Children.Add(_dcSummary);
            host.Children.Add(bar);

            _dcList = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            host.Children.Add(_dcList);
            host.Children.Add(new TextBlock
            {
                Text = "Speed, ramp and current are computed here; the board receives a duty "
                     + "and a direction. Set the supply volts and the winding ohms under the row "
                     + "to get honest RPM and stall-current numbers.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0),
                FontSize = 11,
                Foreground = (Brush)FindResource("Brush.TextDim")
            });
            return host;
        }

        private void AddDcMotor()
        {
            if (_motorPlanner == null || _motorPlanner.Outputs.Count < 2)
            {
                HintText.Text = "Connect a board first — a DC motor requires choosing PWM + DIR pins.";
                return;
            }
            var slot = new MotorSlot
            {
                Kind = MotorKind.Dc,
                Name = "DC " + (_dcMotors.Count + 1),
                Armed = false
            };
            _dcMotors.Add(slot);
            _dcList.Children.Add(BuildDcRow(slot));
            RefreshMotorSummary();
            HintText.Text = slot.Name + " added DISARMED (0% duty, pins safe OFF) — choose PWM & DIR pins (same timer) and click Arm Output.";
        }

        private UIElement BuildDcRow(MotorSlot slot)
        {
            int[] suggested = _motorPlanner.SuggestDefaultOutputs(MotorKind.Dc, StepperWiring.DriverStepDir, slot);
            int defPwm = suggested.Length > 0 ? suggested[0] : 0;
            int defDir = suggested.Length > 1 ? suggested[1] : Math.Min(1, _motorPlanner.Outputs.Count - 1);

            var card = MotorCard(slot.Name + "  ·  [DISARMED — Select PWM & DIR Pins]",
                "Select PWM (speed) + DIR (direction) pins on the SAME timer, then click Arm Output.");
            var titleBlock = card.Children[0] as TextBlock;

            var pinBar = new WrapPanel { Margin = new Thickness(0, 4, 0, 2) };
            pinBar.Children.Add(MotorLabel("PWM:", "Speed PWM output pin."));
            ComboBox pwmCombo = CreateMotorPinSelector(defPwm, 160);
            pinBar.Children.Add(pwmCombo);

            pinBar.Children.Add(new TextBlock { Text = "DIR:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 5, 0), ToolTip = "Direction output pin (must share the same TIMx as PWM)." });
            ComboBox dirPinCombo = CreateMotorPinSelector(defDir, 160);
            pinBar.Children.Add(dirPinCombo);

            var armBtn = new Button
            {
                MinWidth = 116,
                Height = 24,
                Margin = new Thickness(8, 0, 0, 0),
                Padding = new Thickness(8, 1, 8, 1),
                ToolTip = "Safety gate: validates & claims PWM + DIR pins (0% initial speed) or parks & releases pins when disarmed."
            };
            StyleArmButton(armBtn, false);
            pinBar.Children.Add(armBtn);

            var rel = new Button
            {
                Content = "Remove",
                MinWidth = 64,
                Height = 24,
                Margin = new Thickness(6, 0, 0, 0),
                ToolTip = "Stop, release claimed pins, and remove this DC motor card."
            };
            pinBar.Children.Add(rel);
            card.Children.Add(pinBar);

            var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            var speed = new Slider
            {
                Minimum = 0, Maximum = 100, Value = 0, Width = 190,
                IsMoveToPointEnabled = true,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Target speed as a percentage of the supply (0 = stopped). Drives hardware only while Armed."
            };
            var dirBox = new ComboBox { Width = 80, Margin = new Thickness(8, 0, 0, 0) };
            dirBox.Items.Add("Forward");
            dirBox.Items.Add("Reverse");
            dirBox.SelectedIndex = 0;
            dirBox.ToolTip = "The DIR pin's level (the driver decides which way that turns).";
            var supply = new TextBox { Width = 46, Text = "12", Margin = new Thickness(8, 0, 0, 0), ToolTip = "Supply volts (for the RPM and stall-current estimate)." };
            var ohms = new TextBox { Width = 42, Text = "3.0", Margin = new Thickness(6, 0, 0, 0), ToolTip = "Winding resistance in ohms (the motor's datasheet)." };
            var kv = new TextBox { Width = 46, Text = "1000", Margin = new Thickness(6, 0, 0, 0), ToolTip = "Kv: RPM per volt at no load (the datasheet)." };
            var readout = new TextBlock
            {
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                Foreground = (Brush)FindResource("Brush.TextDim")
            };
            Func<double> supplyV = delegate
            {
                double v; return double.TryParse(supply.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0 ? v : 12.0;
            };
            Func<double> ohmsV = delegate
            {
                double v; return double.TryParse(ohms.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0 ? v : 3.0;
            };
            Func<double> kvV = delegate
            {
                double v; return double.TryParse(kv.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0 ? v : 1000.0;
            };
            Action update = delegate
            {
                double duty = DcLaw.DutyPercent(speed.Value, 8.0);
                double rpm = DcLaw.RpmEstimate(duty, supplyV(), kvV(), ohmsV(), 2.5);
                double amps = DcLaw.StallAmps(duty, supplyV(), ohmsV());
                string stateTag = slot.Armed ? "ARMED" : "SAFE OFF";
                readout.Text = "[" + stateTag + "] duty " + duty.ToString("0.0", CultureInfo.InvariantCulture) + " % · est "
                    + rpm.ToString("0", CultureInfo.InvariantCulture) + " rpm · stall "
                    + amps.ToString("0.00", CultureInfo.InvariantCulture) + " A";
            };

            armBtn.Click += delegate
            {
                if (!slot.Armed)
                {
                    MotorAllocation alloc = _motorPlanner.AllocateExplicit(slot, new int[] { pwmCombo.SelectedIndex, dirPinCombo.SelectedIndex });
                    if (!alloc.Ok)
                    {
                        HintText.Text = "⚠ " + alloc.Refusal;
                        return;
                    }
                    slot.Armed = true;
                    pwmCombo.IsEnabled = false;
                    dirPinCombo.IsEnabled = false;
                    StyleArmButton(armBtn, true);
                    if (titleBlock != null)
                        titleBlock.Text = slot.Name + "  ·  " + slot.Pins[0].PinName + " PWM · " + slot.Pins[1].PinName + " DIR (ARMED)";
                    RefreshMotorSummary();
                    LockRackRowsForMotors();
                    update();
                    HintText.Text = slot.Name + " ARMED on " + slot.PinsText() + " (parked at 0% until you move speed or press Apply).";
                }
                else
                {
                    speed.Value = 0;
                    SendMotorStop(slot);
                    _motorPlanner.Release(slot);
                    pwmCombo.IsEnabled = true;
                    dirPinCombo.IsEnabled = true;
                    StyleArmButton(armBtn, false);
                    if (titleBlock != null)
                        titleBlock.Text = slot.Name + "  ·  [DISARMED — Select PWM & DIR Pins]";
                    RefreshMotorSummary();
                    LockRackRowsForMotors();
                    update();
                    HintText.Text = slot.Name + " disarmed — PWM & DIR pins parked and released.";
                }
            };

            speed.ValueChanged += delegate
            {
                update();
                if (slot.Armed) SendDc(slot, speed.Value, dirBox.SelectedIndex == 0);
            };

            var apply = new Button
            {
                Content = "Apply",
                MinWidth = 60,
                Margin = new Thickness(8, 0, 0, 0),
                ToolTip = "Send the duty + direction now (requires Arm Output)."
            };
            apply.Click += delegate { update(); SendDc(slot, speed.Value, dirBox.SelectedIndex == 0); };
            var coast = new Button
            {
                Content = "Coast",
                MinWidth = 60,
                Margin = new Thickness(6, 0, 0, 0),
                ToolTip = "Duty 0 — the motor free-wheels (the driver's outputs off)."
            };
            coast.Click += delegate { speed.Value = 0; if (slot.Armed) SendMotorStop(slot); };
            var brake = new Button
            {
                Content = "Brake",
                MinWidth = 60,
                Margin = new Thickness(6, 0, 0, 0),
                // A generic PWM + DIR interface does not specify how to
                // short the bridge. Sending 100% forward is not a brake.
                IsEnabled = false,
                ToolTip = "Brake unavailable: PWM + DIR does not specify this driver's brake state. Use a driver-specific safe stop."
            };
            ToolTipService.SetShowOnDisabled(brake, true);
            rel.Click += delegate
            {
                if (slot.Armed && slot.Pins.Count > 0) SendMotorStop(slot);
                _motorPlanner.Release(slot);
                _dcMotors.Remove(slot);
                _dcList.Children.Remove(card);
                RefreshMotorSummary();
                LockRackRowsForMotors();
            };
            row.Children.Add(speed);
            row.Children.Add(dirBox);
            row.Children.Add(MotorLabel("Vs", "Supply volts."));
            row.Children.Add(supply);
            row.Children.Add(MotorLabel("Ω", "Winding resistance."));
            row.Children.Add(ohms);
            row.Children.Add(MotorLabel("Kv", "RPM per volt."));
            row.Children.Add(kv);
            row.Children.Add(apply);
            row.Children.Add(coast);
            row.Children.Add(brake);
            row.Children.Add(readout);
            card.Children.Add(row);
            update();
            return card;
        }

        private void SendDc(MotorSlot slot, double speedPercent, bool forward)
        {
            if (slot == null || !slot.Armed || slot.Pins.Count < 2)
            {
                HintText.Text = "⚠ DC motor is Disarmed — select PWM & DIR pins (same timer) and click Arm Output first.";
                return;
            }
            MotorWireAction[] actions;
            try { actions = MotorWire.Dc(slot, DcLaw.DutyPercent(speedPercent, 8.0), forward, _timerClockHz, 20000.0, slot.MaxDutyPercent); }
            catch (Exception ex) { HintText.Text = "⚠ " + ex.Message; return; }
            SendMotorActions(new List<MotorWireAction>(actions),
                "DC " + slot.Pins[0].PinName + " at " + speedPercent.ToString("0", CultureInfo.InvariantCulture) + " %"
                + (forward ? " forward" : " reverse"));
        }

        // ---------------------------------------------------------------
        // STEPPER
        // ---------------------------------------------------------------
        private StackPanel _stepperList;
        private TextBlock _stepperSummary;

        private UIElement BuildStepperTab()
        {
            var host = new StackPanel { Margin = new Thickness(6) };
            var bar = new WrapPanel();
            var wiring = new ComboBox { Width = 150, VerticalAlignment = VerticalAlignment.Center };
            wiring.Items.Add("Driver (STEP/DIR)");
            wiring.Items.Add("4-wire bipolar");
            wiring.Items.Add("5-wire unipolar");
            wiring.SelectedIndex = 0;
            wiring.ToolTip = "Driver mode puts the STEP pin on the DMA pattern engine — a rock-solid "
                + "pulse train with zero CPU. Four-wire mode drives the coils directly from four pins "
                + "(host-clocked; slower, see the note).";
            bar.Children.Add(MotorLabel("Wiring:", "How the motor is connected to the board."));
            bar.Children.Add(wiring);
            var add = new Button
            {
                Content = "Add stepper",
                MinWidth = 98,
                Margin = new Thickness(8, 0, 0, 0),
                ToolTip = "Claim the outputs this wiring needs (2 for a driver, 4 for the coils)."
            };
            add.Click += delegate
            {
                StepperWiring wiringSel = wiring.SelectedIndex == 0 ? StepperWiring.DriverStepDir
                    : wiring.SelectedIndex == 1 ? StepperWiring.Bipolar4Wire : StepperWiring.Unipolar5Wire;
                AddStepper(wiringSel);
            };
            bar.Children.Add(add);
            _stepperSummary = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0),
                Foreground = (Brush)FindResource("Brush.TextDim")
            };
            bar.Children.Add(_stepperSummary);
            host.Children.Add(bar);

            _stepperList = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            host.Children.Add(_stepperList);
            host.Children.Add(new TextBlock
            {
                Text = "Driver mode: the STEP pin runs a DMA pulse table — exact rate, zero CPU, "
                     + "nothing for the host to do after the upload. Four-wire mode: four pins clocked "
                     + "by the app (honest ceiling " + StepperLaw.HostStepCeilingHz.ToString("0", CultureInfo.InvariantCulture)
                     + " steps/s) because this firmware has ONE pattern per timer — true microstepping "
                     + "is the next firmware phase.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0),
                FontSize = 11,
                Foreground = (Brush)FindResource("Brush.TextDim")
            });
            return host;
        }

        private void AddStepper(StepperWiring wiring)
        {
            int need = MotorPlanner.OutputCount(MotorKind.Stepper, wiring);
            if (_motorPlanner == null || _motorPlanner.Outputs.Count < need)
            {
                HintText.Text = "Connect a board first — a stepper requires choosing " + need + " physical pins.";
                return;
            }
            var slot = new MotorSlot
            {
                Kind = MotorKind.Stepper,
                Wiring = wiring,
                Mode = StepperMode.Full,
                Name = "Stepper " + (_steppers.Count + 1),
                Armed = false
            };
            _steppers.Add(slot);
            _stepperList.Children.Add(BuildStepperRow(slot));
            RefreshMotorSummary();
            HintText.Text = slot.Name + " added DISARMED (pins safe OFF) — select its physical pins and click Arm Output.";
        }

        private UIElement BuildStepperRow(MotorSlot slot)
        {
            bool driver = slot.Wiring == StepperWiring.DriverStepDir;
            int need = MotorPlanner.OutputCount(MotorKind.Stepper, slot.Wiring);
            int[] suggested = _motorPlanner.SuggestDefaultOutputs(MotorKind.Stepper, slot.Wiring, slot);
            string[] roleLabels = driver
                ? new string[] { "STEP (DMA):", "DIR:" }
                : new string[] { "A+:", "A-:", "B+:", "B-:" };

            var card = MotorCard(slot.Name + "  ·  [DISARMED — Select " + (driver ? "STEP & DIR" : "4 Coil") + " Pins]",
                driver ? "Select a [DMA]-capable STEP pin + DIR pin on the SAME timer, then click Arm Output."
                       : "Select four pins on the SAME timer for coils A+/A-/B+/B-, then click Arm Output.");
            var titleBlock = card.Children[0] as TextBlock;

            var pinBar = new WrapPanel { Margin = new Thickness(0, 4, 0, 2) };
            var pinCombos = new ComboBox[need];
            for (int k = 0; k < need; k++)
            {
                pinBar.Children.Add(new TextBlock
                {
                    Text = roleLabels[k],
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(k == 0 ? 0 : 6, 0, 4, 0)
                });
                int sug = k < suggested.Length ? suggested[k] : k;
                pinCombos[k] = CreateMotorPinSelector(sug, driver ? 156 : 124);
                pinBar.Children.Add(pinCombos[k]);
            }

            var armBtn = new Button
            {
                MinWidth = 116,
                Height = 24,
                Margin = new Thickness(8, 0, 0, 0),
                Padding = new Thickness(8, 1, 8, 1),
                ToolTip = "Safety gate: validates & claims the selected pins (keeping coils stopped) or parks & releases pins when disarmed."
            };
            StyleArmButton(armBtn, false);
            pinBar.Children.Add(armBtn);

            var rel = new Button
            {
                Content = "Remove",
                MinWidth = 64,
                Height = 24,
                Margin = new Thickness(6, 0, 0, 0),
                ToolTip = "Stop, release claimed pins, and remove this stepper card."
            };
            pinBar.Children.Add(rel);
            card.Children.Add(pinBar);

            var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            var mode = new ComboBox { Width = 96, VerticalAlignment = VerticalAlignment.Center };
            mode.Items.Add("Full step");
            mode.Items.Add("Half step");
            mode.Items.Add("Micro 4");
            mode.Items.Add("Micro 8");
            mode.Items.Add("Micro 16");
            mode.SelectedIndex = 0;
            mode.ToolTip = "Resolution. A driver does the microstepping itself when its MS pins are set; "
                + "the app only changes the step count (and the rate for the same RPM).";
            var rpm = new TextBox { Width = 58, Text = "60", Margin = new Thickness(8, 0, 0, 0) };
            var dir = new ComboBox { Width = 76, Margin = new Thickness(8, 0, 0, 0) };
            dir.Items.Add("CW");
            dir.Items.Add("CCW");
            dir.SelectedIndex = 0;
            var readout = new TextBlock
            {
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                Foreground = (Brush)FindResource("Brush.TextDim")
            };
            Func<StepperMode> modeOf = delegate
            {
                switch (mode.SelectedIndex)
                {
                    case 1: return StepperMode.Half;
                    case 2: return StepperMode.Micro4;
                    case 3: return StepperMode.Micro8;
                    case 4: return StepperMode.Micro16;
                    default: return StepperMode.Full;
                }
            };
            Action update = delegate
            {
                StepperMode m = modeOf();
                double r;
                if (!double.TryParse((rpm.Text ?? "").Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out r)) r = 60;
                double hz = StepperLaw.StepRateHz(r, m);
                string stateTag = slot.Armed ? "ARMED" : "SAFE OFF";
                readout.Text = "[" + stateTag + "] " + hz.ToString("0", CultureInfo.InvariantCulture) + " steps/s · "
                    + StepperLaw.EffectiveStepsPerRev(m).ToString(CultureInfo.InvariantCulture) + " steps/rev"
                    + (driver ? "" : " · host-clocked");
            };
            mode.SelectionChanged += delegate { update(); };
            rpm.TextChanged += delegate { update(); };

            armBtn.Click += delegate
            {
                if (!slot.Armed)
                {
                    var chosen = new int[need];
                    for (int k = 0; k < need; k++) chosen[k] = pinCombos[k].SelectedIndex;
                    MotorAllocation alloc = _motorPlanner.AllocateExplicit(slot, chosen);
                    if (!alloc.Ok)
                    {
                        HintText.Text = "⚠ " + alloc.Refusal;
                        return;
                    }
                    slot.Armed = true;
                    for (int k = 0; k < need; k++) pinCombos[k].IsEnabled = false;
                    StyleArmButton(armBtn, true);
                    if (titleBlock != null) titleBlock.Text = slot.Name + "  ·  " + slot.PinsText() + " (ARMED)";
                    RefreshMotorSummary();
                    LockRackRowsForMotors();
                    update();
                    HintText.Text = slot.Name + " ARMED on " + slot.PinsText() + " (idle until you press " + (driver ? "Run" : "Step") + ").";
                }
                else
                {
                    SendMotorStop(slot);
                    _motorPlanner.Release(slot);
                    for (int k = 0; k < need; k++) pinCombos[k].IsEnabled = true;
                    StyleArmButton(armBtn, false);
                    if (titleBlock != null)
                        titleBlock.Text = slot.Name + "  ·  [DISARMED — Select " + (driver ? "STEP & DIR" : "4 Coil") + " Pins]";
                    RefreshMotorSummary();
                    LockRackRowsForMotors();
                    update();
                    HintText.Text = slot.Name + " disarmed — pins parked & released.";
                }
            };

            var run = new Button
            {
                Content = driver ? "Run" : "Step",
                MinWidth = 60,
                Margin = new Thickness(8, 0, 0, 0),
                ToolTip = driver ? "Upload the pulse table — the motor turns until Stop (requires Arm Output)."
                                 : "Turn a number of steps (requires Arm Output)."
            };
            run.Click += delegate
            {
                StepperMode m = modeOf();
                double r;
                if (!double.TryParse((rpm.Text ?? "").Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out r)) r = 60;
                SendStepper(slot, m, r, dir.SelectedIndex == 0);
            };
            var stop = new Button
            {
                Content = "Stop",
                MinWidth = 60,
                Margin = new Thickness(6, 0, 0, 0),
                ToolTip = "Park every pin of this stepper (the coils are de-energised)."
            };
            stop.Click += delegate { if (slot.Armed) SendMotorStop(slot); };
            rel.Click += delegate
            {
                if (slot.Armed && slot.Pins.Count > 0) SendMotorStop(slot);
                _motorPlanner.Release(slot);
                _steppers.Remove(slot);
                _stepperList.Children.Remove(card);
                RefreshMotorSummary();
                LockRackRowsForMotors();
            };
            row.Children.Add(mode);
            row.Children.Add(MotorLabel("RPM", "Target speed."));
            row.Children.Add(rpm);
            row.Children.Add(dir);
            row.Children.Add(run);
            row.Children.Add(stop);
            row.Children.Add(readout);
            card.Children.Add(row);
            update();
            return card;
        }

        private void SendStepper(MotorSlot slot, StepperMode mode, double rpm, bool forward)
        {
            if (slot == null || !slot.Armed || slot.Pins.Count == 0)
            {
                HintText.Text = "⚠ Stepper is Disarmed — select its pins and click Arm Output before running.";
                return;
            }
            slot.Mode = mode;
            double stepHz = StepperLaw.StepRateHz(rpm, mode);
            try
            {
                if (slot.Wiring == StepperWiring.DriverStepDir)
                {
                    // the carrier is the table's clock: 16 kHz gives 4096
                    // points = 0.256 s per loop and exact pulses for any
                    // rate that divides it; the pattern loops forever.
                    const double CarrierHz = 16000.0;
                    const int Points = 1024;
                    double quantised = Math.Max(1.0,
                        Math.Round(stepHz * Points / CarrierHz) * CarrierHz / Points);
                    MotorWireAction[] actions = MotorWire.StepperDriver(
                        slot, quantised, forward, _timerClockHz, CarrierHz, Points, slot.MaxDutyPercent);
                    SendMotorActions(new List<MotorWireAction>(actions),
                        "Stepper " + slot.Pins[0].PinName + " at "
                        + StepperLaw.RpmFromStepRate(quantised, mode).ToString("0.#", CultureInfo.InvariantCulture) + " rpm ("
                        + quantised.ToString("0", CultureInfo.InvariantCulture) + " steps/s)");
                }
                else
                {
                    if (stepHz > MotorWire.MaxHostStepRateHz())
                    {
                        HintText.Text = "⚠ " + stepHz.ToString("0", CultureInfo.InvariantCulture)
                            + " steps/s is past the host-clocked ceiling ("
                            + MotorWire.MaxHostStepRateHz().ToString("0", CultureInfo.InvariantCulture)
                            + "/s) — lower the RPM or use a driver-mode stepper (the DMA path is exact at any rate).";
                        return;
                    }
                    MotorWireAction[] actions = MotorWire.StepperPhase(slot, 0, _timerClockHz, 20000.0, 50.0);
                    SendMotorActions(new List<MotorWireAction>(actions),
                        "Stepper " + slot.PinsText() + " phase 0 (hold)");
                }
            }
            catch (Exception ex)
            {
                HintText.Text = "⚠ " + ex.Message;
            }
        }

        // ---------------------------------------------------------------
        // the one send path
        // ---------------------------------------------------------------
        private void SendMotorActions(List<MotorWireAction> actions, string what)
        {
            if (RefuseDigitalOutputStartWhileHeld()) return;
            EnfDevice board = SessionBoard();
            if (board == null || !_hardwareLive)
            {
                // R155 (his order: no motor hardware on the bench yet —
                // «فقط دیباگشون می‌کنیم»): with no board the panel does a
                // DRY RUN: the same plan is computed and printed (every
                // PSC/ARR/CCR, the real frequency, the table's shape), and
                // nothing touches a pin. The whole motor path is therefore
                // testable before one wire exists.
                HintText.Text = MotorWire.DescribePlan(actions, _timerClockHz, what).Trim();
                if (DryRunBox != null)
                {
                    DryRunBox.Text = HintText.Text;
                    DryRunBox.Visibility = Visibility.Visible;
                }
                return;
            }
            if (_applyBusy)
            {
                HintText.Text = "The wire is busy — that motor command was not sent. Press again in a moment.";
                return;
            }
            long safetyEpoch;
            if (!TryCaptureOutputEpoch(board, out safetyEpoch)) return;
            _applyBusy = true;
            SetWireButtons(false);
            EnfDevice captured = board;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string failure = null;
                try
                {
                    using (captured.BeginPwmOperation(safetyEpoch))
                    foreach (MotorWireAction action in actions)
                    {
                        if (action.IsPattern)
                        {
                            captured.SetPwmPattern(new EnfPwmPatternRequest
                            {
                                Output = action.Pin.OutputIndex,
                                Psc = action.Psc,
                                Arr = action.Arr,
                                Points = action.PatternPoints,
                                Dtg = action.Dtg,
                                Invert = action.Invert
                            }, action.PatternTable);
                        }
                        else
                        {
                            captured.SetPwm(new EnfPwmRequest
                            {
                                Output = action.Pin.OutputIndex,
                                Psc = action.Psc,
                                Arr = action.Arr,
                                Ccr = action.Ccr,
                                Dtg = action.Dtg,
                                Invert = action.Invert
                            });
                        }
                    }
                }
                catch (Exception ex) { failure = ex.Message; }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _applyBusy = false;
                    SetWireButtons(true);
                    HintText.Text = failure == null
                        ? what + " — the board echoed it."
                        : "⚠ motor command failed — " + failure;
                    DrainPatternQueue();
                    RefreshMotorSummary();
                }));
            });
        }

        private void SendMotorStop(MotorSlot slot)
        {
            EnfDevice board = SessionBoard();
            if (board == null || !_hardwareLive) return;
            if (_applyBusy) { HintText.Text = "The wire is busy — the stop was not sent. Press again."; return; }
            _applyBusy = true;
            SetWireButtons(false);
            EnfDevice captured = board;
            List<MotorPin> pins = new List<MotorPin>(slot.Pins);
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string failure = null;
                try
                {
                    foreach (MotorPin pin in pins)
                    {
                        try { captured.SetPwmPatternStop(pin.OutputIndex); }
                        catch (Exception) { }
                        captured.SetPwmStop(pin.OutputIndex);
                    }
                }
                catch (Exception ex) { failure = ex.Message; }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _applyBusy = false;
                    SetWireButtons(true);
                    HintText.Text = failure == null
                        ? "Motor parked — " + slot.Name + "'s pins are idle."
                        : "⚠ motor stop failed — " + failure;
                    DrainPatternQueue();
                }));
            });
        }

        // ---------------------------------------------------------------
        // the rack reacts to the motors (one owner per pin)
        // ---------------------------------------------------------------
        private void LockRackRowsForMotors()
        {
            if (_rows == null) return;
            foreach (PwmRow row in _rows)
            {
                bool claimed = _motorPlanner != null && _motorPlanner.IsClaimed(row.OutputIndex);
                if (row.EnableBox != null) row.EnableBox.IsEnabled = !claimed;
                if (row.DutySlider != null) row.DutySlider.IsEnabled = !claimed;
                if (row.DutyBox != null) row.DutyBox.IsEnabled = !claimed;
                if (row.PatternKindBox != null) row.PatternKindBox.IsEnabled = !claimed && row.Info.PatternCapable;
                if (row.PatternRunButton != null) row.PatternRunButton.IsEnabled = !claimed && row.Info.PatternCapable;
                if (row.Readout != null && claimed)
                {
                    row.Readout.Text = "claimed by a motor panel (one owner per pin) — Release it there first.";
                }
            }
        }

        private void RefreshMotorSummary()
        {
            if (_motorPlanner == null) return;
            string text = _motorPlanner.Summary();
            if (_servoSummary != null) _servoSummary.Text = text;
            if (_dcSummary != null) _dcSummary.Text = text;
            if (_stepperSummary != null) _stepperSummary.Text = text;
            if (MotorHeader != null) MotorHeader.Text = "MOTORS — " + text;
        }

        /// <summary>R154: the board (re)connected — rebuild the planner
        /// from THIS board's descriptor and drop every claim (a claim on
        /// another board's pins is meaningless).</summary>
        private void ResetMotorsFor(List<PwmOutputInfo> outputs)
        {
            _motorPlanner = new MotorPlanner(outputs);
            _servos.Clear();
            _dcMotors.Clear();
            _steppers.Clear();
            if (_servoList != null) _servoList.Children.Clear();
            if (_dcList != null) _dcList.Children.Clear();
            if (_stepperList != null) _stepperList.Children.Clear();
            RefreshMotorSummary();
            LockRackRowsForMotors();
        }
    }
}
