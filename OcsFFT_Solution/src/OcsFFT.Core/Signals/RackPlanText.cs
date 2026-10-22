// =====================================================================
// ENF OcsFFT — Core / Signals / RackPlanText.cs
// ---------------------------------------------------------------------------
// R159 (the Digital Output gap he named: «خروجی پلن محاسبه‌شده»). The panel
// already SOLVES every timer (PSC/ARR from the clock, CCR from the duty) and
// prints it under each group — but the numbers only existed on screen. This
// renders the WHOLE plan as text: the document he can hand to a colleague,
// paste into a report, or diff against yesterday's setup.
//
// The one law that matters here: the CCR in the text is computed with the
// SAME solver call the wire uses (PwmClockSolver.CcrForDuty with a FRACTION),
// so a printed plan can never disagree with what Apply would send. The motor
// path's percent law is the caller's job — this file takes percent and does
// the /100 conversion in exactly one place, named.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>One row of the plan (a pin on a timer).</summary>
    public sealed class RackPlanRow
    {
        public string Pin = "";
        public int Channel;
        public bool Negative;
        public double DutyPercent;
        public bool Invert;
        public bool Enabled = true;
        public int PatternPoints;
        public double DeadNanos;
    }

    /// <summary>One timer: the solved clock plan plus its rows.</summary>
    public sealed class RackPlanGroup
    {
        public int Timer;
        public double TargetHz;
        public int Psc;
        public long Arr;
        public double ActualHz;
        public double ErrorPpm;
        public bool Refused;
        public string Refusal = "";
        public readonly List<RackPlanRow> Rows = new List<RackPlanRow>();
    }

    /// <summary>The text document.</summary>
    public static class RackPlanText
    {
        private static string Inv(double value, string format)
        {
            return value.ToString(format, CultureInfo.InvariantCulture);
        }

        /// <summary>The CCR a percent duty becomes on this pin — ONE place,
        /// the same solver call the wire makes.</summary>
        public static long CcrOf(double dutyPercent, long arr, bool negative)
        {
            double fraction = dutyPercent / 100.0;
            if (fraction < 0) fraction = 0;
            if (fraction > 1) fraction = 1;
            return PwmClockSolver.CcrForDuty(fraction, arr, negative);
        }

        /// <summary>Render the plan. Deterministic (no clock, no locale) so
        /// two runs of the same rack are two identical files.</summary>
        public static string Describe(IEnumerable<RackPlanGroup> groups, double timerClockHz, string title)
        {
            if (groups == null) throw new ArgumentNullException("groups");
            var sb = new StringBuilder();
            sb.AppendLine("ENF PWM RACK PLAN");
            if (!string.IsNullOrEmpty(title)) sb.Append("title: ").AppendLine(title);
            sb.Append("timer clock: ").Append(Inv(timerClockHz / 1e6, "0.###")).AppendLine(" MHz");
            int timers = 0, rows = 0;
            foreach (RackPlanGroup group in groups)
            {
                if (group == null) continue;
                timers++;
                sb.AppendLine();
                sb.Append("TIM").Append(Inv(group.Timer, "0"))
                  .Append("  target ").Append(Inv(group.TargetHz, "0.###")).Append(" Hz");
                if (group.Refused)
                {
                    sb.Append("  REFUSED: ")
                      .AppendLine(string.IsNullOrEmpty(group.Refusal) ? "the clock cannot make this frequency." : group.Refusal);
                }
                else
                {
                    sb.Append("  PSC ").Append(Inv(group.Psc, "0"))
                      .Append("  ARR ").Append(Inv(group.Arr, "0"))
                      .Append("  actual ").Append(Inv(group.ActualHz, "0.####")).Append(" Hz")
                      .Append("  error ").Append(Inv(group.ErrorPpm, "0.###")).AppendLine(" ppm");
                }
                foreach (RackPlanRow row in group.Rows)
                {
                    if (row == null) continue;
                    rows++;
                    sb.Append("  ").Append((row.Pin + "        ").Substring(0, 6))
                      .Append(" CH").Append(Inv(row.Channel, "0")).Append(row.Negative ? "N" : " ")
                      .Append("  duty ").Append(Inv(row.DutyPercent, "0.###")).Append(" %")
                      .Append("  CCR ").Append(Inv(CcrOf(row.DutyPercent, group.Arr, row.Negative), "0"))
                      .Append(row.Invert ? "  invert" : "")
                      .Append(row.Enabled ? "" : "  DISABLED");
                    if (row.PatternPoints > 0)
                    {
                        sb.Append("  pattern ").Append(Inv(row.PatternPoints, "0")).Append(" pts");
                    }
                    if (row.DeadNanos > 0)
                    {
                        sb.Append("  dead ").Append(Inv(row.DeadNanos, "0.#")).Append(" ns");
                    }
                    sb.AppendLine();
                }
            }
            sb.AppendLine();
            sb.Append("total: ").Append(Inv(timers, "0")).Append(" timer(s), ")
              .Append(Inv(rows, "0")).AppendLine(" output(s)");
            return sb.ToString();
        }
    }
}
