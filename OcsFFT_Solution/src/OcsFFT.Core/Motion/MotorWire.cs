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
                Arr = plan.Arr,
                Ccr = (uint)PwmClockSolver.CcrForDuty(duty, plan.Arr,
                    pin.Info != null && pin.Info.IsNegative),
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
        /// the direction unchanged (the driver's own shorting brake).</summary>
        public static MotorWireAction[] Dc(MotorSlot slot, double dutyPercent,
            bool forward, double timerClockHz, double pwmHz, double maxDutyPercent)
        {
            if (slot == null || slot.Pins.Count < 2)
            {
                throw new ArgumentException("A DC motor needs a PWM pin and a direction pin.");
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
                Arr = plan.Arr,
                Ccr = (uint)PwmClockSolver.CcrForDuty(duty, plan.Arr,
                    slot.Pins[0].Info != null && slot.Pins[0].Info.IsNegative),
                Dtg = 0,
                Invert = 0
            };
            var dir = new MotorWireAction
            {
                Pin = slot.Pins[1],
                Psc = plan.Psc,
                Arr = plan.Arr,
                Ccr = (uint)PwmClockSolver.CcrForDuty(forward ? 100.0 : 0.0, plan.Arr,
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
                Arr = plan.Arr,
                Ccr = (uint)PwmClockSolver.CcrForDuty(50.0, plan.Arr,
                    slot.Pins[0].Info != null && slot.Pins[0].Info.IsNegative),
                Dtg = 0,
                Invert = 0,
                PatternTable = table,
                PatternPoints = duties.Length
            };
            var dir = new MotorWireAction
            {
                Pin = slot.Pins[1],
                Psc = plan.Psc,
                Arr = plan.Arr,
                Ccr = (uint)PwmClockSolver.CcrForDuty(forward ? 100.0 : 0.0, plan.Arr,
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
                    Arr = plan.Arr,
                    Ccr = (uint)PwmClockSolver.CcrForDuty(duty, plan.Arr,
                        slot.Pins[i].Info != null && slot.Pins[i].Info.IsNegative),
                    Dtg = 0,
                    Invert = 0
                });
            }
            return actions.ToArray();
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
