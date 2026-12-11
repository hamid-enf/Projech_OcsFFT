// =====================================================================
// ENF OcsFFT — App / Views / SimulatorWindow.EncoderStudio.cs (partial)
// ---------------------------------------------------------------------------
// R295 — THE ENCODER STUDIO, DRIVEN ONTO THE SIMULATED WIRES.
//
// His order, in his words:
//
//   «برو توی دیجیتال آوتپوت PWM بخش انکودرز، هر آن چیزی که توی اونجا داریم ...
//    رو بیار اینجا کپی‌ش بکن ... روی موتور داده فرضی دیجیتال خودمون بذاریم.
//
//    منتها فرقش چیه؟ توی اون چیزی که توی دیجیتال آوتپوت اون خودش کاملا
//    اتوماتیک و ست هست روی سخت‌افزار، نمیخوام اون رو دست بزنیم. یک کپی ازش
//    میگیریم ...
//
//    وریفایش نیاز نیست. سینگل شاتش نیاز نیست و NX فینیتی باستش هم نیاز نیست.
//
//    ... با خط‌های دیجیتال که بتونیم همزمان چند تا انکودر رو ران کنیم روی
//    سیم‌ها با همین کیفیتی که اینجا هست. مثلا دستورات رو تعریف کنیم، لیست صف
//    دستورات داشته باشه و این چیزا.
//
//    و یه پارامتر میخوام بهش اضافه کنی که از حالت ایدئال خارج میشه، درصد نویز.»
//
// ---------------------------------------------------------------------------
// WHAT IS COPIED, AND WHY COPYING MEANS CALLING
//
// The DigitalScopeWindow encoder studio is ~2000 lines: 11 protocols, a command
// queue, per-command framing, per-command idle gaps. Re-implementing that here
// would be a SECOND DERIVATION of a wire format, and this project has paid for
// that mistake repeatedly.
//
// So the copy is a call. ProtocolEncoderEngine.Compile() is the same function
// the hardware studio calls; it returns a CompiledProtocolPlan whose
// PreviewWords array is already the bit-accurate word stream at the plan's own
// carrier rate. This file compiles a card's queue with it and stores the result
// on the lane group; SimulatedLanePlan replays those words onto the simulated
// lanes. One encoder, two sinks.
//
// WHAT IS DELIBERATELY *NOT* COPIED (his list):
//   * VERIFY      — the simulated board's own decoder IS the verifier; a second
//                   one would be a model checking a model.
//   * SINGLE SHOT — meaningless on a continuous simulation; a run either holds
//                   traffic or it does not.
//   * Nx / ∞      — the same, for the same reason.
// What replaces them is the thing the hardware cannot do and he keeps asking
// for: SEVERAL ENCODERS AT ONCE, one per card, each on its own run of lanes at
// its own bit rate.
//
// THE ONE THING THE HARDWARE STUDIO CANNOT DO: NOISE.
// His last paragraph. A real line has crosstalk, ring and jitter; the hardware
// studio models none of it because it IS the hardware. Here a card carries a
// noise percentage that the plan applies per sample (see
// SimulatedLanePlan.AddWireNoise), so a decoder can be tested against a line
// that is not ideal — which is the entire point of a simulator.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Transport;

namespace Enf.OcsFFT.App.Views
{
    public partial class SimulatorWindow
    {
        /// <summary>
        /// R295: THE RE-ENTRANCY GUARD.
        ///
        /// ReadCommand refreshes the list, the list selects an item, the selection
        /// loads the editor boxes, and a box change calls ReadCommand. Drawn out
        /// like that it is obviously a loop, and it is exactly how a Studio panel
        /// can hang on one keystroke. The project already solved this for the
        /// slider fields with a `Muted` flag; this is the same flag for the queue.
        /// </summary>
        private bool _commandGuard;

        /// <summary>
        /// R295: the encoder kinds a simulated card can be compiled as.
        ///
        /// These are exactly the protocols BOTH sides know: the encoder studio can
        /// generate them and the simulated wire/decoder path can carry them. CAN FD
        /// and Parallel bus are absent because the catalogue already says they are
        /// not generated — a card that offered them would be offering a wire that
        /// does not exist.
        /// </summary>
        internal static EncoderProtocolKind? EncoderKindForRole(SimulatedLaneRole role)
        {
            switch (role)
            {
                case SimulatedLaneRole.Uart: return EncoderProtocolKind.Uart;
                case SimulatedLaneRole.ModbusRtu: return EncoderProtocolKind.ModbusRtu;
                case SimulatedLaneRole.Lin: return EncoderProtocolKind.Lin;
                case SimulatedLaneRole.OneWire: return EncoderProtocolKind.OneWire;
                case SimulatedLaneRole.NecIr: return EncoderProtocolKind.NecIr;
                case SimulatedLaneRole.Manchester: return EncoderProtocolKind.Manchester;
                case SimulatedLaneRole.Can: return EncoderProtocolKind.CanWire;
                case SimulatedLaneRole.I2c: return EncoderProtocolKind.I2c;
                case SimulatedLaneRole.Smbus: return EncoderProtocolKind.Smbus;
                case SimulatedLaneRole.Spi: return EncoderProtocolKind.Spi;
                case SimulatedLaneRole.I2s: return EncoderProtocolKind.I2s;
                default: return null;
            }
        }

        /// <summary>
        /// R295: build the tiny output/timer tables the compiler insists on.
        ///
        /// The hardware compiler validates that a protocol's pins are on outputs
        /// whose timers can produce the rate — a real constraint on an H743 and a
        /// meaningless one on a synthesised board, which has no timers to run out
        /// of. Rather than bypass the validation (which would let a hardware-only
        /// rule leak into the simulator's results), the tables describe the
        /// SIMULATED board honestly: every lane is pattern-capable, and each role
        /// gets its own distinct timer index so the "do two roles share a timer"
        /// question is answered the way the hardware answers it when it can.
        /// </summary>
        private static int[] SimulatedOutputs(int laneCount)
        {
            var outs = new int[laneCount];
            for (int i = 0; i < laneCount; i++) outs[i] = i;
            return outs;
        }

        private static int[] SimulatedTimers(int laneCount)
        {
            var timers = new int[laneCount];
            for (int i = 0; i < laneCount; i++) timers[i] = i;
            return timers;
        }

        private static bool[] SimulatedPatternCapable(int laneCount)
        {
            var capable = new bool[laneCount];
            for (int i = 0; i < laneCount; i++) capable[i] = true;
            return capable;
        }

        /// <summary>
        /// R295: COMPILE A CARD'S QUEUE ONTO THE SIMULATED MOTOR.
        ///
        /// Returns null when the card has no queue (a plain wire encoder keeps
        /// working exactly as it did — this is additive), and returns null with a
        /// stated reason when the compile refuses, so the card can say why instead
        /// of silently falling back to the old encoder. A silent fallback is how an
        /// operator measures the wrong wire and never finds out.
        /// </summary>
        private static string CompileCardPlan(LaneGroupRow row, out CompiledProtocolPlan plan)
        {
            plan = null;
            if (row == null) return "no card";
            EncoderProtocolKind? kind = EncoderKindForRole(row.Group.Role);
            if (kind == null) return "this role has no encoder studio equivalent";
            var queue = row.Commands;
            if (queue == null || queue.Count == 0) return null;   // nothing to override

            string[] roles = ProtocolEncoderEngine.RolesFor(kind.Value);
            int lanes = roles.Length;
            if (row.Group.LanesNeeded < lanes)
                return "this card is " + row.Group.LanesNeeded + " lane(s) but "
                    + roles.Length + " are needed for " + row.Group.Role;

            try
            {
                plan = ProtocolEncoderEngine.Compile(
                    kind.Value,
                    queue,
                    row.Group.BitRateHz,
                    row.UartParityMode(),
                    row.SpiCpol(),
                    row.SpiCpha(),
                    // His list: single-shot and burst are not wanted here, so the
                    // simulated card always loops. What the hardware calls
                    // "continuous" is simply "a running wire".
                    EncoderRepeatMode.ContinuousLoop,
                    1,
                    SimulatedOutputs(lanes),
                    SimulatedTimers(lanes),
                    SimulatedPatternCapable(lanes));
            }
            catch (ArgumentException ex)
            {
                // The compiler's refusals are the useful ones: an empty queue, a
                // rate no clock can make, a payload that will not fit. Pass the
                // sentence through rather than swallowing it.
                return ex.Message;
            }
            return null;
        }

        /// <summary>
        /// R295: push the compiled plan onto the group so the wire replays it.
        ///
        /// The plan's own carrier is the word rate; PreviewWords is the template.
        /// Both are stored, plus the idle word, so the group can park the wires
        /// between frames instead of drawing whatever the last word happened to be.
        /// </summary>
        private static void ApplyCardPlan(LaneGroupRow row, CompiledProtocolPlan plan)
        {
            if (row == null || row.Group == null) return;
            if (plan == null || plan.PreviewWords == null || plan.PreviewWords.Length == 0
                || plan.Clock == null || plan.Clock.Refused || !(plan.Clock.Fout > 0.0))
            {
                // Back to the plain wire encoder, on purpose: a refused plan must
                // not leave the PREVIOUS plan's words on the wires.
                row.Group.EncodedWords = null;
                row.Group.EncodedWordRateHz = 0.0;
                row.Group.EncodedIdleWord = 0u;
                row.Group.EncodedPlanKey = null;
                return;
            }
            row.Group.EncodedWords = plan.PreviewWords;
            row.Group.EncodedWordRateHz = plan.Clock.Fout;
            uint idle = 0u;
            if (plan.IdleLevels != null)
            {
                for (int i = 0; i < plan.IdleLevels.Length && i < 8; i++)
                    if (plan.IdleLevels[i] != 0) idle |= 1u << i;
            }
            row.Group.EncodedIdleWord = idle;
            // CS0618: an enum's ToString(IFormatProvider) is obsolete -- the
            // provider is ignored, because an enum name is not localised. The call
            // LOOKED culture-safe and was not, which is the same trap as parsing
            // invariant text with a culture: the shape of the call is the lie, not
            // the argument. The protocol name identifies a plan, so it is invariant
            // by definition and needs no provider at all.
            row.Group.EncodedPlanKey = plan.Protocol.ToString();
        }

        /// <summary>
        /// R295: ONE SENTENCE PER CARD, stating what is actually on the wire.
        ///
        /// Without this the card would show the OLD wire encoder's frame and the
        /// plan's frame would be what is really driving the pins — two descriptions
        /// of one wire, which is the defect this project keeps closing. When a
        /// queue is compiled this returns null so the caller can print the plan's
        /// own numbers instead.
        /// </summary>
        private static string CardPlanRefusal(LaneGroupRow row)
        {
            CompiledProtocolPlan plan;
            string refusal = CompileCardPlan(row, out plan);
            ApplyCardPlan(row, plan);
            return refusal;
        }

        /// <summary>R295: the sentence a compiled card shows: what the wire is,
        /// how long a frame is, and how many frames a second it carries.</summary>
        private static string DescribeCompiledPlan(CompiledProtocolPlan plan)
        {
            if (plan == null) return "";
            double frameSeconds = plan.SinglePassDurationSeconds;
            return plan.Protocol.ToString() + " \u00b7 "
                + plan.TotalCompiledTicks.ToString("0", CultureInfo.InvariantCulture) + " ticks \u00b7 "
                + (frameSeconds > 0.0
                    ? (frameSeconds * 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " \u00b5s/frame \u00b7 "
                        + (1.0 / frameSeconds).ToString("0.###", CultureInfo.InvariantCulture) + " frames/s"
                    : "no frame")
                + " \u00b7 " + plan.CommandCount.ToString("0", CultureInfo.InvariantCulture) + " command(s)"
                + " \u00b7 bit rate "
                + plan.ActualBitRateHz.ToString("0.###", CultureInfo.InvariantCulture) + " Hz";
        }

        /// <summary>
        /// R295: THE COMMAND QUEUE CARD — the copy he asked for.
        ///
        /// This mirrors the hardware studio's "TIMED 64-CMD TX QUEUE" section:
        /// a list of commands, an editor for the selected one, add/clone/remove,
        /// and a verdict line. What it does NOT mirror is the verify button and
        /// the single-shot / Nx / ∞ selector, on his instruction. What it adds is
        /// the thing only a simulator can offer: the queue is compiled by the same
        /// engine and the resulting wire is what the simulated lanes carry, at the
        /// same time as every other card's.
        /// </summary>
        private void BuildCommandQueueCard(LaneGroupRow row, StackPanel body)
        {
            if (row == null || body == null) return;
            if (EncoderKindForRole(row.Group.Role) == null)
            {
                // A generic source (clock, counter, random) has no frame to queue.
                // Saying so is better than an empty box that looks broken.
                return;
            }

            body.Children.Add(StudioCaption("COMMAND QUEUE"));

            row.CommandList = new ListBox
            {
                Height = 72,
                Margin = new Thickness(0, 0, 0, 4),
                Background = StudioBrush(Color.FromRgb(0x21, 0x27, 0x34)),
                BorderBrush = StudioBrush(Color.FromRgb(0x36, 0x41, 0x56)),
                Foreground = StudioBrush(Color.FromRgb(0xC6, 0xD2, 0xE4)),
                FontFamily = MonoFamily,
                FontSize = 9.5
            };
            row.CommandList.SelectionChanged += delegate
            {
                if (!IsLoaded) return;
                SelectCommand(row, row.CommandList.SelectedIndex);
            };
            body.Children.Add(row.CommandList);

            // ---- the editor for the selected command ----
            var edit = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            // Wrapped in a Border so the whole editor can be DISABLED when no
            // command is selected -- an editable box that writes nowhere is how a
            // panel teaches the operator to distrust it.
            row.CommandEditor = new Border
            {
                Child = edit,
                IsEnabled = false,
                Margin = new Thickness(0)
            };

            var addrCell = new StackPanel { Margin = new Thickness(0, 0, 8, 4) };
            addrCell.Children.Add(StudioCaption("ADDR"));
            row.CommandAddress = StudioBox("0x50", 54);
            row.CommandAddress.TextChanged += delegate { ReadCommand(row); };
            addrCell.Children.Add(row.CommandAddress);
            edit.Children.Add(addrCell);

            var subCell = new StackPanel { Margin = new Thickness(0, 0, 8, 4) };
            subCell.Children.Add(StudioCaption("SUB/CMD"));
            row.CommandSub = StudioBox("0x01", 54);
            row.CommandSub.TextChanged += delegate { ReadCommand(row); };
            subCell.Children.Add(row.CommandSub);
            edit.Children.Add(subCell);

            var payCell = new StackPanel { Margin = new Thickness(0, 0, 8, 4) };
            payCell.Children.Add(StudioCaption("PAYLOAD"));
            row.CommandPayload = StudioBox("45 4E 46", 150);
            row.CommandPayload.TextChanged += delegate { ReadCommand(row); };
            payCell.Children.Add(row.CommandPayload);
            edit.Children.Add(payCell);

            var gapCell = new StackPanel { Margin = new Thickness(0, 0, 8, 4) };
            gapCell.Children.Add(StudioCaption("GAP AFTER"));
            row.CommandGap = StudioBox("8", 54);
            row.CommandGap.TextChanged += delegate { ReadCommand(row); };
            gapCell.Children.Add(row.CommandGap);
            edit.Children.Add(gapCell);

            var unitCell = new StackPanel { Margin = new Thickness(0, 0, 8, 4) };
            unitCell.Children.Add(StudioCaption("UNIT"));
            row.CommandGapUnit = StudioCombo(72, "\u00b5s", "ms", "s", "ticks");
            row.CommandGapUnit.SelectionChanged += delegate { ReadCommand(row); };
            unitCell.Children.Add(row.CommandGapUnit);
            edit.Children.Add(unitCell);

            var flagCell = new StackPanel { Margin = new Thickness(0, 0, 8, 4) };
            flagCell.Children.Add(StudioCaption("FLAG"));
            row.CommandFlag = new CheckBox
            {
                Content = "read / enhanced",
                FontSize = 9.5,
                Margin = new Thickness(0, 3, 0, 0),
                Foreground = StudioBrush(Color.FromRgb(0xC6, 0xD2, 0xE4))
            };
            row.CommandFlag.Checked += delegate { ReadCommand(row); };
            row.CommandFlag.Unchecked += delegate { ReadCommand(row); };
            flagCell.Children.Add(row.CommandFlag);
            edit.Children.Add(flagCell);

            body.Children.Add(row.CommandEditor);

            // ---- add / clone / remove ----
            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 4)
            };
            buttons.Children.Add(StudioButton("+ Add", delegate
            {
                row.Commands.Add(DefaultCommand(row));
                RefreshCommandList(row);
                row.CommandList.SelectedIndex = row.Commands.Count - 1;
            }));
            buttons.Children.Add(StudioButton("Clone", delegate
            {
                if (row.SelectedCommandIndex < 0 || row.SelectedCommandIndex >= row.Commands.Count) return;
                row.Commands.Add(CloneCommand(row.Commands[row.SelectedCommandIndex]));
                RefreshCommandList(row);
                row.CommandList.SelectedIndex = row.Commands.Count - 1;
            }));
            buttons.Children.Add(StudioButton("Remove", delegate
            {
                if (row.SelectedCommandIndex < 0 || row.SelectedCommandIndex >= row.Commands.Count) return;
                row.Commands.RemoveAt(row.SelectedCommandIndex);
                RefreshCommandList(row);
                if (row.Commands.Count > 0)
                    row.CommandList.SelectedIndex = Math.Min(row.SelectedCommandIndex, row.Commands.Count - 1);
            }));
            buttons.Children.Add(StudioButton("Clear", delegate
            {
                row.Commands.Clear();
                RefreshCommandList(row);
            }));
            body.Children.Add(buttons);

            // ---- the verdict: what is actually on the wire ----
            row.PlanText = new TextBlock
            {
                FontSize = 9,
                TextWrapping = TextWrapping.Wrap,
                FontFamily = MonoFamily,
                Foreground = StudioBrush(StudioCaptionColor),
                Text = "no queue: the card uses the plain wire encoder"
            };
            body.Children.Add(row.PlanText);

            RefreshCommandList(row);
        }

        private static ProtocolQueueCommand DefaultCommand(LaneGroupRow row)
        {
            var cmd = new ProtocolQueueCommand();
            // A first command that produces something visible for this protocol:
            // his order was that the panel must work when he opens it, not after he
            // works out what to type.
            switch (row.Group.Role)
            {
                case SimulatedLaneRole.Uart:
                case SimulatedLaneRole.ModbusRtu:
                    cmd.Payload = "text:ENF\r\n";
                    break;
                case SimulatedLaneRole.I2c:
                case SimulatedLaneRole.Smbus:
                    cmd.Address = 0x50;
                    cmd.SubCommand = 0x01;
                    cmd.Payload = "45 4E 46";
                    break;
                default:
                    cmd.Payload = "45 4E 46";
                    break;
            }
            cmd.PostDelayValue = 100.0;
            cmd.PostDelayUnit = EncoderTimeUnit.Microseconds;
            return cmd;
        }

        private static ProtocolQueueCommand CloneCommand(ProtocolQueueCommand src)
        {
            return new ProtocolQueueCommand
            {
                Address = src.Address,
                Flag = src.Flag,
                SubCommand = src.SubCommand,
                Payload = src.Payload,
                PostGapTicks = src.PostGapTicks,
                PostDelayValue = src.PostDelayValue,
                PostDelayUnit = src.PostDelayUnit
            };
        }

        private void RefreshCommandList(LaneGroupRow row)
        {
            if (row == null || row.CommandList == null) return;
            int keep = row.SelectedCommandIndex;
            row.CommandList.Items.Clear();
            for (int i = 0; i < row.Commands.Count; i++)
            {
                row.CommandList.Items.Add((i + 1).ToString("00", CultureInfo.InvariantCulture)
                    + "  " + row.Commands[i].Summary(EncoderKindForRole(row.Group.Role).Value));
            }
            row.SelectedCommandIndex = row.Commands.Count == 0 ? -1
                : Math.Min(Math.Max(keep, 0), row.Commands.Count - 1);
            bool wasGuard = _commandGuard;
            _commandGuard = true;
            try
            {
                if (row.SelectedCommandIndex >= 0 && row.CommandList.SelectedIndex != row.SelectedCommandIndex)
                    row.CommandList.SelectedIndex = row.SelectedCommandIndex;
            }
            finally { _commandGuard = wasGuard; }
            PublishCardPlan(row);
        }

        /// <summary>Load the selected command into the editor boxes.</summary>
        private void SelectCommand(LaneGroupRow row, int index)
        {
            if (row == null || _commandGuard) return;
            row.SelectedCommandIndex = index;
            bool has = index >= 0 && index < row.Commands.Count;
            if (row.CommandEditor != null) row.CommandEditor.IsEnabled = has;
            if (!has) return;
            ProtocolQueueCommand cmd = row.Commands[index];
            if (row.CommandAddress != null)
                row.CommandAddress.Text = "0x" + cmd.Address.ToString("X2", CultureInfo.InvariantCulture);
            if (row.CommandSub != null)
                row.CommandSub.Text = "0x" + cmd.SubCommand.ToString("X2", CultureInfo.InvariantCulture);
            if (row.CommandPayload != null) row.CommandPayload.Text = cmd.Payload ?? "";
            if (row.CommandGap != null)
                row.CommandGap.Text = cmd.PostDelayValue.ToString("0.###", CultureInfo.InvariantCulture);
            if (row.CommandGapUnit != null) row.CommandGapUnit.SelectedIndex = (int)cmd.PostDelayUnit;
            if (row.CommandFlag != null) row.CommandFlag.IsChecked = cmd.Flag;
        }

        /// <summary>Copy the editor boxes back into the selected command.</summary>
        private void ReadCommand(LaneGroupRow row)
        {
            if (row == null || _commandGuard) return;
            if (row.SelectedCommandIndex < 0
                || row.SelectedCommandIndex >= row.Commands.Count) return;
            _commandGuard = true;
            try
            {
                ReadCommandCore(row);
            }
            finally { _commandGuard = false; }
        }

        private void ReadCommandCore(LaneGroupRow row)
        {
            ProtocolQueueCommand cmd = row.Commands[row.SelectedCommandIndex];
            cmd.Address = ParseHexOrInt(row.CommandAddress, cmd.Address);
            cmd.SubCommand = ParseHexOrInt(row.CommandSub, cmd.SubCommand);
            if (row.CommandPayload != null) cmd.Payload = row.CommandPayload.Text ?? "";
            if (row.CommandGap != null)
            {
                double gap;
                if (double.TryParse((row.CommandGap.Text ?? "").Trim(), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out gap) && gap >= 0.0)
                    cmd.PostDelayValue = gap;
            }
            if (row.CommandGapUnit != null) cmd.PostDelayUnit = (EncoderTimeUnit)row.CommandGapUnit.SelectedIndex;
            if (row.CommandFlag != null) cmd.Flag = row.CommandFlag.IsChecked == true;
            RefreshCommandList(row);
        }

        private static int ParseHexOrInt(TextBox box, int fallback)
        {
            if (box == null) return fallback;
            string text = (box.Text ?? "").Trim();
            if (text.Length == 0) return fallback;
            int value;
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(text.Substring(2), NumberStyles.HexNumber,
                        CultureInfo.InvariantCulture, out value)) return value;
                return fallback;
            }
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                ? value : fallback;
        }

        /// <summary>
        /// R295: compile this card's queue and say what happened.
        ///
        /// A refusal is PRINTED, never swallowed: if the engine will not compile
        /// the queue the card must not silently fall back to the plain encoder,
        /// because then the operator measures one wire while the panel claims
        /// another. That is the exact failure this project keeps recording.
        /// </summary>
        private void PublishCardPlan(LaneGroupRow row)
        {
            if (row == null) return;
            string refusal = CardPlanRefusal(row);
            if (row.PlanText == null) return;
            if (refusal != null)
            {
                row.PlanText.Text = "QUEUE NOT COMPILED \u2014 " + refusal
                    + "  (the card is drawing its plain wire encoder instead)";
                row.PlanText.Foreground = StudioBrush(Color.FromRgb(0xFF, 0x8A, 0x8A));
                return;
            }
            if (row.Commands.Count == 0)
            {
                row.PlanText.Text = "no queue: the card uses the plain wire encoder";
                row.PlanText.Foreground = StudioBrush(StudioCaptionColor);
                return;
            }
            CompiledProtocolPlan plan;
            CompileCardPlan(row, out plan);
            if (plan == null)
            {
                row.PlanText.Text = "no plan";
                row.PlanText.Foreground = StudioBrush(StudioCaptionColor);
                return;
            }
            row.PlanText.Text = DescribeCompiledPlan(plan);
            row.PlanText.Foreground = StudioBrush(Color.FromRgb(0x7E, 0xE7, 0x87));
        }

        /// <summary>R295: a studio button, in the same palette as the rest of the
        /// card so the queue controls do not look bolted on.</summary>
        private static Button StudioButton(string text, RoutedEventHandler onClick)
        {
            var button = new Button
            {
                Content = text,
                FontSize = 9.5,
                MinWidth = 54,
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(0, 0, 5, 0),
                Background = StudioBrush(Color.FromRgb(0x21, 0x27, 0x34)),
                Foreground = StudioBrush(Color.FromRgb(0xC6, 0xD2, 0xE4)),
                BorderBrush = StudioBrush(Color.FromRgb(0x36, 0x41, 0x56)),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            if (onClick != null) button.Click += onClick;
            return button;
        }
    }
}
