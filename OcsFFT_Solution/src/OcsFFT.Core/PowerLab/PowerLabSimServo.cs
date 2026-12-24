using System;

namespace Enf.OcsFFT.Core.PowerLab
{
    /// <summary>Round-63: the pure arithmetic of the live clock's
    /// compensation servo (the window owns the state, this owns
    /// the law -- so the numbers are self-testable in Core).
    ///
    /// The problem it answers (owner's 2026-12-6 log): at
    /// 100 kHz-1 MHz the honest march can only advance
    /// h/cost sim-seconds per wall second (ratio 0.09-0.11 at
    /// 1 MHz), so the x10/x100/x1000 speed buttons changed
    /// nothing absolute -- they only grew the wall debt. The
    /// servo closes the loop on that debt like a PI controller:
    ///  * the window integrates the COMMANDED sim time
    ///    (elapsed * unit * speed) into a target clock; lag is
    ///    target minus what the engine actually reached;
    ///  * RepayS (the integral arm) adds a bounded share of the
    ///    lag back into the next request, so a behind-schedule
    ///    clock is asked to catch up instead of silently
    ///    re-baselining (the Round-38 accrual law, generalised);
    ///  * Boost (the proportional arm) scales the step budget
    ///    with the lag measured in ticks-of-command -- more
    ///    debt, more wall per tick (still capped by the
    ///    window's 0.45 s wall slot); the derivative term
    ///    (closingTicks: how fast the lag is shrinking) damps
    ///    the boost back down as the debt closes, so the servo
    ///    does not overshoot into UI freezes;
    ///  * MaxAheadS forgives debt beyond 30 ticks of command --
    ///    after a long x1000 spree at a bench that cannot keep
    ///    up, stepping back to x1 must not force minutes of
    ///    catch-up marching.
    /// For periodic benches the engine's cycle skip repays the
    /// debt outright (whole verified periods); the servo is
    /// what makes the debt VISIBLE and bounded everywhere else.
    /// All functions are total and pure: same inputs, same
    /// outputs, every machine.</summary>
    public static class PowerLabSimServo
    {
        /// <summary>Lag expressed in ticks of this tick's command
        /// (the dimensionless error the boost law reads).</summary>
        public static double LagTicks(double lagS,
            double commandedS)
        {
            if (!(commandedS > 0.0) || !(lagS > 0.0)) return 0.0;
            return lagS / commandedS;
        }

        /// <summary>How much of the lag to repay in this request:
        /// a quarter of the debt, but never more than four ticks
        /// of command plus a 2%-of-debt creep -- bounded so one
        /// post-freeze tick cannot demand a minute of sim time.</summary>
        public static double RepayS(double lagS,
            double commandedS)
        {
            if (!(lagS > 0.0)) return 0.0;
            double cap = Math.Max(0.0, commandedS) * 4.0
                + lagS * 0.02;
            double rep = lagS * 0.25;
            return rep < cap ? rep : cap;
        }

        /// <summary>The budget boost (1 = legacy fit): proportional
        /// to lagTicks, damped by how fast the lag is closing
        /// (the derivative arm), EMA-smoothed against tick noise
        /// and clamped to [1, 16].</summary>
        public static double Boost(double prevBoost,
            double lagTicks, double closingTicks)
        {
            double raw = 1.0 + 0.75 * Math.Max(0.0, lagTicks);
            double damp = 1.0 + 0.5 * Math.Max(0.0, closingTicks);
            raw /= damp;
            if (raw < 1.0) raw = 1.0;
            else if (raw > 16.0) raw = 16.0;
            double prev = prevBoost > 0.0 ? prevBoost : 1.0;
            double b = prev * 0.6 + raw * 0.4;
            if (b < 1.0) b = 1.0;
            else if (b > 16.0) b = 16.0;
            return b;
        }

        /// <summary>The forgiving horizon: at most 30 ticks of
        /// command ahead of the engine before the excess debt
        /// is dropped (and logged by the caller).</summary>
        public static double MaxAheadS(double commandedS)
        {
            return 30.0 * Math.Max(0.0, commandedS);
        }
    }
}
