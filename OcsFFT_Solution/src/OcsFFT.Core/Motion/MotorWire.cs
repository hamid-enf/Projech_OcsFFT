// =====================================================================
// ENF OcsFFT — Core / Motion / MotorWire.cs
// ---------------------------------------------------------------------------
// R154: THE MOTOR → WIRE PLANS. Every motor action ends up as either
//   * a SET_PWM (PSC/ARR/CCR per channel — static duty), or
//   * a SET_PWM_PATTERN (PSC/ARR + a CCR table on the timer's DMA),
// which are the two verbs the firmware has verified since R148/R151.
// Nothing new is invented on the wire for motors — that is the point:
// the hardware optimisation IS the existing zero-CPU pattern engine.
//
// Timing law: all channels of one timer share the solver's PSC/ARR, so a
// stepper's STEP pattern and its DIR pin are planned against the SAME
// clock program; a servo's 50 Hz frame is solved once per timer.
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Motion
{
    /// <summary>One channel's command.</summary>
    public sealed class MotorWireAction
    {
        public MotorPin Pin;
        public int Psc;
        public uint Arr;
        public uint Ccr;
        public int Dtg = 0;
        public int Invert = 0;
        /// <summary>Null = a static duty (SET_PWM); otherwise the DMA
        /// table (SET_PWM_PATTERN), one CCR value per carrier period.</summary>
        public uint[] PatternTable;
        public int PatternPoints;

        public bool IsPattern { get { return PatternTable != null; } }
    }

    /// <summary>The builder. Every method returns the actions for the
    /// slot's pins, or throws an ArgumentException with the honest reason
    /// (an unsolvable frequency, a table that cannot be exact).</summary>
    public static class MotorWire
    {
        /// <summary>R155 (his build log — CS0266 x6): the solver speaks
        /// `long` ARR (a 32-bit timer can reach 2^32), the wire's plan is
        /// `uint`. ONE converter does the clamp, so no call site can
        /// silently truncate an ARR into a wrong frequency.</summary>
        public static uint ArrOf(long arr)
        {
            if (arr < 1) return 1;
            if (arr > uint.MaxValue) return uint.MaxValue;
            return (uint)arr;
        }

        /// <summary>R156 (HIS LOG — the panels all read 100 %): the compare
        /// value, and THE UNIT BUG this name now makes impossible. Every
        /// motor law speaks PERCENT (ServoLaw.DutyPercent(90) = 7.5,
        /// DcLaw.DutyPercent(50,8) = 54) while PwmClockSolver.CcrForDuty
        /// speaks a FRACTION (0.075). Passing 7.5 to a 0..1 law clamped to
        /// the period: CCR = ARR+1 → a 100 % line, a servo pinned at its
        /// end stop, a motor at full supply. The conversion lives HERE,
        /// once, and the name says which unit it takes.</summary>
        public static uint CcrOfPercent(double dutyPercent, long arr, bool isNegative)
        {
            if (double.IsNaN(dutyPercent)) dutyPercent = 0.0;
            if (dutyPercent < 0) dutyPercent = 0.0;
            if (dutyPercent > 100.0) dutyPercent = 100.0;
            long ccr = PwmClockSolver.CcrForDuty(dutyPercent / 100.0, arr, isNegative);
            if (ccr < 0) return 0;
            if (ccr > uint.MaxValue) return uint.MaxValue;
            return (uint)ccr;
        }

        /// <summary>The duty a compare value plays, in PERCENT (the unit
        /// the dry run and the panels print).</summary>
        public static double DutyPercentOf(uint ccr, long arr, bool isNegative)
        {
            double period = arr + 1.0;
            double high = isNegative ? period - ccr : ccr;
            return high / period * 100.0;
        }

        /// <summary>SERVO: 50 Hz frame, duty from the angle. One static
        /// duty per frame — no DMA (the pulse is the duty itself).</summary>
        public static MotorWireAction Servo(MotorPin pin, double angleDeg, double timerClockHz)
        {
            if (pin == null) throw new ArgumentNullException("pin");
            PwmClockSolver.PwmClockPlan plan = PwmClockSolver.Solve(
                timerClockHz, ServoLaw.FrameHz, pin.Info != null && pin.Info.Wide32);
            if (plan == null || plan.Refused)
            {
                throw new ArgumentException("TIM" + pin.Timer
                    + " cannot make a 50 Hz servo frame from " + timerClockHz + " Hz.");
            }
            double duty = ServoLaw.DutyPercent(angleDeg);
            return new MotorWireAction
            {
                Pin = pin,
                Psc = plan.Psc,
                Arr = ArrOf(plan.Arr),
                Ccr = CcrOfPercent(duty, plan.Arr, pin.Info != null && pin.Info.IsNegative),
                Dtg = 0,
                Invert = 0
            };
        }

        /// <summary>The servo's achievable resolution on this timer, in
        /// degrees per CCR count — the honest number behind "how precise
        /// can the arm go" (the pulse is quantised by ARR).</summary>
        public static double ServoResolutionDegrees(double angleDeg, double timerClockHz, bool wide32)
        {
            PwmClockSolver.PwmClockPlan plan = PwmClockSolver.Solve(
                timerClockHz, ServoLaw.FrameHz, wide32);
            if (plan == null || plan.Refused) return double.NaN;
            double period = plan.Arr + 1.0;
            double usPerCount = ServoLaw.FrameMs * 1000.0 / period;
            double span = ServoLaw.MaxPulseUs - ServoLaw.MinPulseUs;
            return usPerCount / span * (ServoLaw.MaxAngle - ServoLaw.MinAngle);
        }

        /// <summary>DC: PWM duty on the PWM pin, the direction on the DIR
        /// pin (static 0/1). A coast is duty 0; a brake is duty 100 with
        /// the direction unchanged (the driver's own shorting brake).
        ///
        /// R169 (his self-test's one failure): EVERY refusal here is named and
        /// carried by the exception's message, because a slot built by hand —
        /// not by MotorPlanner — is exactly how an under-wired motor reaches
        /// this method. The card that failed handed it ONE pin and the message
        /// said why; what it could not say was which pin was missing. Now it
        /// can, and the two pins must share a timer: the DIR line rides the
        /// PWM timer's ARR (a static 0 or full), so pins on two timers would
        /// silently program the wrong period.</summary>
        public static MotorWireAction[] Dc(MotorSlot slot, double dutyPercent,
            bool forward, double timerClockHz, double pwmHz, double maxDutyPercent)
        {
            if (slot == null)
            {
                throw new ArgumentNullException("slot");
            }
            if (slot.Pins.Count < 2)
            {
                throw new ArgumentException("A DC motor needs a PWM pin and a direction pin — "
                    + "this slot carries " + slot.Pins.Count
                    + " (MotorPlanner claims two outputs: PWM + DIR).");
            }
            if (slot.Pins[0] == null || slot.Pins[1] == null)
            {
                throw new ArgumentException("A DC motor's slot has a null pin entry — "
                    + "rebuild it through MotorPlanner.");
            }
            if (slot.Pins[0].Timer != slot.Pins[1].Timer)
            {
                throw new ArgumentException("A DC motor's DIR pin must share the PWM timer: "
                    + "the plan is TIM" + slot.Pins[0].Timer + "'s, and a DIR line on TIM"
                    + slot.Pins[1].Timer + " would be programmed with another timer's period.");
            }
            double duty = dutyPercent;
            if (duty > maxDutyPercent) duty = maxDutyPercent;
            if (duty < 0) duty = 0;
            if (duty > 100) duty = 100;
            PwmClockSolver.PwmClockPlan plan = PwmClockSolver.Solve(
                timerClockHz, pwmHz, slot.Pins[0].Info != null && slot.Pins[0].Info.Wide32);
            if (plan == null || plan.Refused)
            {
                throw new ArgumentException("TIM" + slot.Pins[0].Timer
                    + " cannot make " + pwmHz + " Hz from " + timerClockHz + " Hz.");
            }
            var pwm = new MotorWireAction
            {
                Pin = slot.Pins[0],
                Psc = plan.Psc,
                Arr = ArrOf(plan.Arr),
                Ccr = CcrOfPercent(duty, plan.Arr, slot.Pins[0].Info != null && slot.Pins[0].Info.IsNegative),
                Dtg = 0,
                Invert = 0
            };
            var dir = new MotorWireAction
            {
                Pin = slot.Pins[1],
                Psc = plan.Psc,
                Arr = ArrOf(plan.Arr),
                Ccr = CcrOfPercent(forward ? 100.0 : 0.0, plan.Arr,
                    slot.Pins[1].Info != null && slot.Pins[1].Info.IsNegative),
                Dtg = 0,
                Invert = 0
            };
            return new[] { pwm, dir };
        }

        /// <summary>STEPPER (driver): a DMA pattern on STEP at the step
        /// rate, DIR static. The table is 50 % square with a whole number
        /// of pulses per loop (StepperLaw.StepTable enforces it).</summary>
        public static MotorWireAction[] StepperDriver(MotorSlot slot, double stepHz,
            bool forward, double timerClockHz, double carrierHz, int points, double maxDutyPercent)
        {
            if (slot == null || slot.Pins.Count < 2)
            {
                throw new ArgumentException("A driver-mode stepper needs a STEP pin and a DIR pin.");
            }
            PwmClockSolver.PwmClockPlan plan = PwmClockSolver.Solve(
                timerClockHz, carrierHz, slot.Pins[0].Info != null && slot.Pins[0].Info.Wide32);
            if (plan == null || plan.Refused)
            {
                throw new ArgumentException("TIM" + slot.Pins[0].Timer
                    + " cannot make " + carrierHz + " Hz from " + timerClockHz + " Hz.");
            }
            double[] duties = StepperLaw.StepTable(stepHz, carrierHz, points);
            uint[] table = PwmPatterns.CcrTable(duties, plan.Arr,
                slot.Pins[0].Info != null && slot.Pins[0].Info.IsNegative);
            var step = new MotorWireAction
            {
                Pin = slot.Pins[0],
                Psc = plan.Psc,
                Arr = ArrOf(plan.Arr),
                Ccr = CcrOfPercent(50.0, plan.Arr, slot.Pins[0].Info != null && slot.Pins[0].Info.IsNegative),
                Dtg = 0,
                Invert = 0,
                PatternTable = table,
                PatternPoints = duties.Length
            };
            var dir = new MotorWireAction
            {
                Pin = slot.Pins[1],
                Psc = plan.Psc,
                Arr = ArrOf(plan.Arr),
                Ccr = CcrOfPercent(forward ? 100.0 : 0.0, plan.Arr,
                    slot.Pins[1].Info != null && slot.Pins[1].Info.IsNegative),
                Dtg = 0,
                Invert = 0
            };
            return new[] { step, dir };
        }

        /// <summary>STEPPER (4/5-wire): one phase row as four static
        /// duties on the slot's four pins — the host clocks the rows
        /// (StepperLaw.HostStepCeilingHz is the honest ceiling).</summary>
        public static MotorWireAction[] StepperPhase(MotorSlot slot, int phaseRow,
            double timerClockHz, double carrierHz, double coilDutyPercent)
        {
            if (slot == null || slot.Pins.Count < 4)
            {
                throw new ArgumentException("A 4-wire stepper needs four pins (A+, A-, B+, B-).");
            }
            int[][] phases = StepperLaw.PhaseTable(slot.Mode);
            int row = ((phaseRow % phases.Length) + phases.Length) % phases.Length;
            int[] levels = phases[row];
            PwmClockSolver.PwmClockPlan plan = PwmClockSolver.Solve(
                timerClockHz, carrierHz, slot.Pins[0].Info != null && slot.Pins[0].Info.Wide32);
            if (plan == null || plan.Refused)
            {
                throw new ArgumentException("TIM" + slot.Pins[0].Timer
                    + " cannot make " + carrierHz + " Hz from " + timerClockHz + " Hz.");
            }
            var actions = new List<MotorWireAction>();
            for (int i = 0; i < 4; i++)
            {
                double duty = levels[i] == 1 ? coilDutyPercent : 0.0;
                actions.Add(new MotorWireAction
                {
                    Pin = slot.Pins[i],
                    Psc = plan.Psc,
                    Arr = ArrOf(plan.Arr),
                    Ccr = CcrOfPercent(duty, plan.Arr,
                        slot.Pins[i].Info != null && slot.Pins[i].Info.IsNegative),
                    Dtg = 0,
                    Invert = 0
                });
            }
            return actions.ToArray();
        }


        /// <summary>R155 (his order: «سخت‌افزار موتور وصل نمی‌کنم — فعلا
        /// فقط دیباگ و تست عملکرد کلی»): the DRY RUN. One honest line per
        /// action, computed from the same plan the wire would carry — no
        /// board, no pin, no current. This is what the panels print when
        /// no board is connected, so the whole motor path can be checked
        /// (frequencies, duties, table shape) before anything is wired.</summary>
        public static string Describe(MotorWireAction action, double timerClockHz)
        {
            if (action == null) throw new ArgumentNullException("action");
            double period = action.Arr + 1.0;
            double duty = DutyPercentOf(action.Ccr, action.Arr,
                action.Pin.Info != null && action.Pin.Info.IsNegative);
            double hz = timerClockHz / ((action.Psc + 1.0) * period);
            var sb = new System.Text.StringBuilder();
            sb.Append("TIM").Append(action.Pin.Timer)
              .Append(" CH").Append(action.Pin.Channel)
              .Append(action.Pin.Info != null && action.Pin.Info.IsNegative ? "N" : "")
              .Append(" · ").Append(action.Pin.PinName)
              .Append(" · ").Append(hz.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)).Append(" Hz")
              .Append(" · PSC ").Append(action.Psc).Append(" ARR ").Append(action.Arr)
              .Append(" · CCR ").Append(action.Ccr)
              .Append(" (").Append(duty.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)).Append(" %)");
            if (action.IsPattern)
            {
                // R156: the pulse count is a cyclic edge count, not "how
                // many entries are high" — a servo reader must be able to
                // trust this line the way the board will.
                var shape = new double[action.PatternTable.Length];
                for (int k = 0; k < shape.Length; k++)
                {
                    shape[k] = action.PatternTable[k] > action.Arr / 2 ? 1.0 : 0.0;
                }
                sb.Append(" · TABLE ").Append(action.PatternPoints).Append(" points, ")
                  .Append(StepperLaw.PulsesInTable(shape)).Append(" pulse(s), loop ")
                  .Append((action.PatternPoints * (action.Psc + 1.0) * period / timerClockHz)
                      .ToString("0.####", System.Globalization.CultureInfo.InvariantCulture))
                  .Append(" s");
            }
            return sb.ToString();
        }

        /// <summary>R155: the whole plan as text (the dry run's body).</summary>
        public static string DescribePlan(IEnumerable<MotorWireAction> actions, double timerClockHz, string what)
        {
            if (actions == null) throw new ArgumentNullException("actions");
            var sb = new System.Text.StringBuilder();
            sb.Append("DRY RUN (no board) — ").AppendLine(what ?? "");
            int n = 0;
            foreach (MotorWireAction action in actions)
            {
                sb.Append("  ").AppendLine(Describe(action, timerClockHz));
                n++;
            }
            if (n == 0) sb.AppendLine("  (no actions)");
            return sb.ToString();
        }

        /// <summary>The honest ceiling for a host-clocked 4-wire stepper:
        /// a full step needs one set of four duty writes; the bridge's
        /// per-phase duty latency is what it is. This is the number the
        /// panel refuses past.</summary>
        public static double MaxHostStepRateHz()
        {
            return StepperLaw.HostStepCeilingHz;
        }
    }
}
