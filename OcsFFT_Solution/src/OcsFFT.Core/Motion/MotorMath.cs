// =====================================================================
// ENF OcsFFT — Core / Motion / MotorMath.cs
// ---------------------------------------------------------------------------
// R154 (his order: «کنترل دی‌سی موتورها، سرو موتورها و استپر موتورها —
// به صورت بهینه، هم توی برنامه هم توی سخت‌افزار»).
//
// THE HARDWARE TRUTH this file is built on (read from the firmware, not
// assumed):
//   * a PWM output is one timer channel — its DUTY is set per channel,
//     independently, at any time (SET_PWM / the live fader);
//   * a PATTERN table is one per TIMER (enf_pwm.c: pat_by_tim[slot]) —
//     the update-DMA feeds ONE channel's CCR register from ONE table.
//     Two patterns on two channels of the same timer cannot run at once,
//     and the three DMAR-burst phase is not built yet;
//   * the frequency (PSC/ARR) is per TIMER — every channel of a timer
//     shares one carrier.
//
// WHAT THAT MEANS FOR MOTORS (honest, and the planner enforces it):
//   * SERVO  — needs a 50 Hz carrier with a 0.5..2.5 ms pulse: that is a
//              STATIC DUTY (2.5..12.5 %). No pattern, no DMA, no CPU.
//              Up to N channels on any timers → five servos are easy.
//   * DC     — PWM duty (speed) + a DIRECTION pin (a second channel held
//              at 0/1). Also static duty; a ramp is a sequence of duty
//              steps at the servo/DC control tick (no pattern needed).
//   * STEPPER (driver: STEP/DIR) — the STEP pin needs a CONTINUOUS pulse
//              train: that is exactly what the per-timer pattern engine
//              does with ZERO CPU (a 50 % square table). One timer per
//              stepper, direction on a static channel.
//   * STEPPER (4-wire bipolar / 5-wire unipolar, no driver) — needs FOUR
//              independent tables on four channels: NOT possible with
//              one pattern per timer (and cross-timer phase alignment is
//              not guaranteed). Full/half step is therefore driven by
//              host duty updates at a HONEST rate limit; true
//              microstepping is the next firmware phase (per-channel
//              tables / the DMAR burst). The planner says so instead of
//              pretending.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Motion
{
    /// <summary>The three motor families this round controls.</summary>
    public enum MotorKind
    {
        Dc,
        Servo,
        Stepper
    }

    /// <summary>How a stepper is wired to the board.</summary>
    public enum StepperWiring
    {
        /// <summary>STEP + DIR (+ optional EN) into a driver (A4988,
        /// DRV8825, TB6600…) — the STEP pin runs a DMA pattern.</summary>
        DriverStepDir,
        /// <summary>Four half-bridges on four board pins (A+, A-, B+, B-).</summary>
        Bipolar4Wire,
        /// <summary>ULN2003-style unipolar, four coils (5-wire motor).</summary>
        Unipolar5Wire
    }

    /// <summary>Step resolution.</summary>
    public enum StepperMode
    {
        Full,
        Half,
        Micro4,
        Micro8,
        Micro16
    }

    /// <summary>The servo frame's law: 50 Hz (20 ms) and a 0.5..2.5 ms
    /// pulse from 0 to 180 degrees (the hobby-servo standard).</summary>
    public static class ServoLaw
    {
        public const double FrameHz = 50.0;
        public const double FrameMs = 20.0;
        public const double MinPulseUs = 500.0;
        public const double MaxPulseUs = 2500.0;
        public const double MinAngle = 0.0;
        public const double MaxAngle = 180.0;

        /// <summary>Pulse width in microseconds for an angle (clamped).</summary>
        public static double PulseUs(double angleDeg)
        {
            if (double.IsNaN(angleDeg)) angleDeg = MinAngle;
            if (angleDeg < MinAngle) angleDeg = MinAngle;
            if (angleDeg > MaxAngle) angleDeg = MaxAngle;
            return MinPulseUs + (MaxPulseUs - MinPulseUs) * (angleDeg / (MaxAngle - MinAngle));
        }

        /// <summary>The duty in percent of the 20 ms frame (2.5 .. 12.5).</summary>
        public static double DutyPercent(double angleDeg)
        {
            return PulseUs(angleDeg) / (FrameMs * 1000.0) * 100.0;
        }

        /// <summary>The angle a duty percent commands (clamped, 0..180).</summary>
        public static double AngleFromDuty(double dutyPercent)
        {
            if (double.IsNaN(dutyPercent)) dutyPercent = 0.0;
            double pulseUs = dutyPercent / 100.0 * FrameMs * 1000.0;
            double t = (pulseUs - MinPulseUs) / (MaxPulseUs - MinPulseUs);
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            return MinAngle + t * (MaxAngle - MinAngle);
        }

        /// <summary>A slew-limited ramp: the angles from → to over
        /// `points` frames, with a raised-cosine ease (no jerk at either
        /// end — a hobby servo buzzes on a linear ramp's corners).</summary>
        public static double[] Travel(double fromDeg, double toDeg, int points)
        {
            if (points < 2) points = 2;
            var table = new double[points];
            for (int i = 0; i < points; i++)
            {
                double u = (double)i / (points - 1);
                double eased = 0.5 - 0.5 * Math.Cos(Math.PI * u);
                table[i] = fromDeg + (toDeg - fromDeg) * eased;
            }
            return table;
        }
    }

    /// <summary>Stepper arithmetic: step rates, RPM, and the DMA pulse
    /// table that makes the STEP pin a hardware clock.</summary>
    public static class StepperLaw
    {
        public const int FullStepsPerRev = 200;   // 1.8 deg, the bench standard

        /// <summary>Full steps per revolution for a mode (200 base).</summary>
        public static int EffectiveStepsPerRev(StepperMode mode)
        {
            switch (mode)
            {
                case StepperMode.Full: return FullStepsPerRev;
                case StepperMode.Half: return FullStepsPerRev * 2;
                case StepperMode.Micro4: return FullStepsPerRev * 4;
                case StepperMode.Micro8: return FullStepsPerRev * 8;
                case StepperMode.Micro16: return FullStepsPerRev * 16;
                default: return FullStepsPerRev;
            }
        }

        /// <summary>Step pulses per second for an RPM and resolution.</summary>
        public static double StepRateHz(double rpm, StepperMode mode)
        {
            return Math.Abs(rpm) * EffectiveStepsPerRev(mode) / 60.0;
        }

        /// <summary>RPM for a step rate.</summary>
        public static double RpmFromStepRate(double stepHz, StepperMode mode)
        {
            return stepHz * 60.0 / EffectiveStepsPerRev(mode);
        }

        /// <summary>The DMA table for the STEP pin: a 50 % square at
        /// stepHz inside a carrier of carrierHz, `points` entries long.
        /// The pattern engine clocks ONE entry per carrier period, so the
        /// table's cycle count must be a whole number — the plan is
        /// refused when the request cannot be exact (honest timing).</summary>
        public static double[] StepTable(double stepHz, double carrierHz, int points)
        {
            if (points < 2)
            {
                throw new ArgumentException("A step table needs a carrier and at least two points.");
            }
            NumericGuard.PositiveFinite(carrierHz, "carrierHz",
                "A step table needs a carrier and at least two points.");
            double cycles = stepHz / carrierHz * points;
            if (cycles < 1.0 || Math.Abs(cycles - Math.Round(cycles)) > 1e-6)
            {
                throw new ArgumentException(
                    "The step rate (" + stepHz.ToString("0.###") + " Hz) does not fit the carrier ("
                    + carrierHz.ToString("0.###") + " Hz) as a whole number of pulses in "
                    + points + " points — pick a carrier that divides it (the pattern "
                    + "engine clocks one table entry per carrier period).");
            }
            int pulses = (int)Math.Round(cycles);
            var table = new double[points];
            int half = Math.Max(1, points / (pulses * 2));
            for (int i = 0; i < points; i++)
            {
                table[i] = ((i / half) % 2) == 0 ? 1.0 : 0.0;
            }
            return table;
        }

        /// <summary>The pulses one loop of a table emits: the 0->1 edges,
        /// counted CYCLICALLY. R156 (his log: "pulses=63" on a table that
        /// plainly holds 64): a rising-edge scan from index 1 loses the
        /// first pulse of a table that starts HIGH — the wrap from the
        /// last entry back to entry 0 is a rise too. Both the self-test
        /// and the dry run read the count from here now.</summary>
        public static int PulsesInTable(double[] table)
        {
            if (table == null) throw new ArgumentNullException("table");
            if (table.Length < 2) return 0;
            int pulses = 0;
            for (int i = 0; i < table.Length; i++)
            {
                int here = table[i] > 0.5 ? 1 : 0;
                int before = table[(i + table.Length - 1) % table.Length] > 0.5 ? 1 : 0;
                if (here == 1 && before == 0) pulses++;
            }
            return pulses;
        }

        /// <summary>The coil table for a 4-wire stepper: four duty values
        /// (A+, A-, B+, B-) per step. The host clocks this — see the
        /// header's honest rate limit.</summary>
        public static int[][] PhaseTable(StepperMode mode)
        {
            // full step: one coil pair energised at a time (max torque per
            // step, the classic wave drive is the Half sequence's even rows)
            int[][] full = new int[][]
            {
                new[] { 1, 0, 1, 0 },
                new[] { 0, 1, 1, 0 },
                new[] { 0, 1, 0, 1 },
                new[] { 1, 0, 0, 1 }
            };
            if (mode == StepperMode.Full) return full;
            // half step: full-step rows interleaved with both-coils rows
            int[][] half = new int[][]
            {
                new[] { 1, 0, 0, 0 },
                new[] { 1, 0, 1, 0 },
                new[] { 0, 0, 1, 0 },
                new[] { 0, 1, 1, 0 },
                new[] { 0, 1, 0, 0 },
                new[] { 0, 1, 0, 1 },
                new[] { 0, 0, 0, 1 },
                new[] { 1, 0, 0, 1 }
            };
            return half;
        }

        /// <summary>The honest ceiling for host-clocked (4-wire) stepping:
        /// one duty update per step needs a round trip per step, so the
        /// practical rate is far below the DMA mode's. Named, not hidden.</summary>
        public const double HostStepCeilingHz = 400.0;
    }

    /// <summary>DC motor arithmetic: duty ↔ speed, ramps, and the small
    /// amount of physics a bench actually uses.</summary>
    public static class DcLaw
    {
        /// <summary>Duty for a wanted percentage of full speed, with a
        /// stiction floor (a real motor does not turn below ~8 %).</summary>
        public static double DutyPercent(double speedPercent, double stictionPercent)
        {
            double s = Math.Abs(speedPercent);
            if (s < 0.0001) return 0.0;
            if (s > 100.0) s = 100.0;
            if (stictionPercent < 0) stictionPercent = 0;
            if (stictionPercent > 60) stictionPercent = 60;
            double duty = stictionPercent + (100.0 - stictionPercent) * (s / 100.0);
            return duty > 100.0 ? 100.0 : duty;
        }

        /// <summary>An S-curve duty ramp (raised cosine) — smooth start,
        /// smooth stop, no current spike at either end.</summary>
        public static double[] Ramp(double fromDuty, double toDuty, int points)
        {
            if (points < 2) points = 2;
            var table = new double[points];
            for (int i = 0; i < points; i++)
            {
                double u = (double)i / (points - 1);
                double eased = 0.5 - 0.5 * Math.Cos(Math.PI * u);
                table[i] = fromDuty + (toDuty - fromDuty) * eased;
            }
            return table;
        }

        /// <summary>The next duty toward a target, limited by a rise per
        /// control tick (the host ramp used when no pattern is free).</summary>
        public static double StepToward(double now, double target, double maxRisePerTick)
        {
            double delta = target - now;
            if (Math.Abs(delta) <= maxRisePerTick) return target;
            return now + Math.Sign(delta) * maxRisePerTick;
        }

        /// <summary>Free-running RPM from the applied voltage, the back-EMF
        /// constant and the winding resistance — the open-loop estimate a
        /// bench uses when no encoder is wired.</summary>
        public static double RpmEstimate(double dutyPercent, double supplyVolts,
            double kvRpmPerVolt, double windingOhms, double stallAmps)
        {
            if (kvRpmPerVolt <= 0) return 0.0;
            double volts = supplyVolts * Math.Max(0.0, Math.Min(100.0, dutyPercent)) / 100.0;
            double drop = Math.Min(volts, stallAmps * Math.Max(0.01, windingOhms));
            return Math.Max(0.0, (volts - drop) * kvRpmPerVolt);
        }

        /// <summary>The stall current a duty implies (the number that
        /// matters for the driver's rating).</summary>
        public static double StallAmps(double dutyPercent, double supplyVolts, double windingOhms)
        {
            if (windingOhms <= 0) return 0.0;
            return supplyVolts * Math.Max(0.0, Math.Min(100.0, dutyPercent)) / 100.0 / windingOhms;
        }
    }
}
