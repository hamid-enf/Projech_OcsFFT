// =====================================================================
// ENF OcsFFT — Core / Signals / AutoSetPlan.cs
// ---------------------------------------------------------------------------
// R654 (F2): the FULL Auto-set — the horizontal and the trigger, not
// only the vertical rescue.
//
// The scope already had a button called Auto-set, and the audit row said
// plainly what it actually is: «دکمهٔ موجود Rescue است» — a RESCUE. R282y
// pinned that behaviour by the owner's own order («چنل دو من دی سی بود و
// روی محور مینیمم صفر باید قرار بگیره ولی اتو سد عملا اوردش وسط»): a
// VISIBLE trace is never touched, not its V/div and not its position.
// That law is right and it is not being changed here. The cost of it is
// that the button can never do what a bench DSO's AUTOSET does — pick a
// time/div that shows a few periods and park the trigger at 50 % — and
// so the row stayed open asking for a SECOND, explicit action.
//
// This is that action's arithmetic, as a pure function so it can be
// judged without a board:
//
//     AutoSetPlan p = AutoSet.Plan(x, i0, i1, fs, vdivLadder,
//                                  timeDivLadder, 10.0, 8.0);
//
// Nothing here touches UI state. The planner REPORTS what a full
// auto-set would do — every field is a panel value the operator can see
// and then override — and the caller applies it. The division of labour
// matters: a plan that cannot be inspected is the «هیچ اتفاقی نمیافته»
// complaint waiting to happen again.
//
// The frequency estimate rides MeasurementMath.Frequency, whose own
// remark has said since R134: "No production consumer as of R134 —
// retained deliberately as golden-tested public surface. Wiring a
// consumer is a feature decision, not a fix." This IS that feature
// decision. The robustness it brings is not decoration: the median of
// mid-level crossing intervals with a 5 % hysteresis band is what keeps
// one glitch from choosing the operator's time/div.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>What a full auto-set would set, and why. Every field is a
    /// value the panel already owns — the plan is inspectable before it is
    /// applied, and applying it is the caller's act.</summary>
    public sealed class AutoSetPlan
    {
        /// <summary>A periodic signal was measured and the horizontal
        /// choice is real. False = the vertical half of the plan is still
        /// valid; the time base was left alone on purpose.</summary>
        public bool Periodic;

        /// <summary>The measured fundamental (NaN when not periodic).</summary>
        public double MeasuredHz = double.NaN;

        /// <summary>The robust levels the plan was built from.</summary>
        public double Top = double.NaN;
        public double Base = double.NaN;

        /// <summary>Span = Top - Base. Zero for an honest DC.</summary>
        public double SpanVolts;

        /// <summary>Midpoint = (Top + Base) / 2 — the 50 % level a bench
        /// scope triggers on.</summary>
        public double MidVolts;

        /// <summary>Index into the V/div ladder handed in.</summary>
        public int VdivIndex = -1;

        /// <summary>Vertical position in DIVISIONS of the chosen V/div
        /// (the R268 unit — never volts).</summary>
        public double PositionDiv;

        /// <summary>Index into the time/div ladder handed in (-1 = leave
        /// the time base exactly where the operator put it).</summary>
        public int TimeDivIndex = -1;

        /// <summary>How many periods the chosen time/div puts on screen
        /// (NaN when not periodic).</summary>
        public double PeriodsOnScreen = double.NaN;

        /// <summary>The 50 % trigger level, in the same units as the
        /// samples handed in.</summary>
        public double TriggerLevel = double.NaN;

        /// <summary>Rising, always: a 50 % level with a rising edge is the
        /// bench default, and an auto-set that guesses the edge direction
        /// surprises the operator for no gain.</summary>
        public bool TriggerRising = true;

        /// <summary>True when the trigger half of the plan is real. A DC
        /// level has no edge to trigger on and the plan says so instead of
        /// arming a trigger that can never fire (the R653/Single lesson:
        /// an arm that cannot fire reads as a broken instrument).</summary>
        public bool TriggerUsable;

        /// <summary>One line, in the operator's terms, naming every change
        /// the plan would make.</summary>
        public string Reason = "";
    }

    /// <summary>The full auto-set planner. Pure arithmetic: no UI, no
    /// device, no state.</summary>
    public static class AutoSet
    {
        /// <summary>Of the 8 vertical divisions, how much of the screen a
        /// fitted trace should occupy. 6 of 8 leaves a division and a half
        /// of headroom top and bottom — a trace that exactly fills the
        /// graticule clips the moment the source moves.</summary>
        public const double VerticalFillDivs = 6.0;

        /// <summary>How many periods a full auto-set aims to show. Three
        /// is the bench convention: enough to see the shape repeat, few
        /// enough that the edges are still resolvable.</summary>
        public const double TargetPeriods = 3.0;

        /// <summary>At least one whole period must fit, even when the
        /// ladder cannot reach the three-period target.</summary>
        public const double MinPeriodsOnScreen = 1.0;

        /// <summary>A span below this (in the sample's own unit) is not a
        /// signal with edges — it is a level. The trigger half of the plan
        /// stands down rather than arming on noise.</summary>
        public const double DeadSpan = 1e-9;

        /// <summary>How much of each tail the planner refuses to let vote.
        /// 0.5 % of a 50 000-sample window is 250 samples — far more than
        /// any glitch, far less than any real duty cycle.</summary>
        public const double ClipFraction = 0.005;

        public static AutoSetPlan Plan(double[] x, int i0, int i1,
            double sampleRateHz, double[] vdivLadder, double[] timeDivLadder,
            double horizontalDivs, double verticalDivs)
        {
            AutoSetPlan plan = new AutoSetPlan();
            if (x == null || vdivLadder == null || vdivLadder.Length == 0)
            {
                plan.Reason = "Auto-set: no data and no V/div ladder — nothing planned.";
                return plan;
            }
            if (i0 < 0) i0 = 0;
            if (i1 > x.Length - 1) i1 = x.Length - 1;
            if (i1 < i0)
            {
                plan.Reason = "Auto-set: the window is empty — nothing planned.";
                return plan;
            }
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                plan.Reason = "Auto-set: the sample rate is not known — nothing planned.";
                return plan;
            }
            if (horizontalDivs <= 0) horizontalDivs = 10.0;
            if (verticalDivs <= 0) verticalDivs = 8.0;

            // ----------------------------------------------------------
            // The levels. TopBase, not min/max: R126's lesson is that one
            // spike must not own the arithmetic that chooses a scale.
            //
            // R654, MEASURED DURING THIS ROUND: TopBase alone is not
            // enough for a PLANNER. It splits the record at the midpoint
            // of min/max and takes the mode of each half — and a single
            // 40 V spike on a 2 Vpp sine drags that midpoint to ~19 V, so
            // the upper half contains ONLY the spike and its mode IS the
            // spike. The mirror measured the damage: V/div 10 instead of
            // 0.5, the mid level at 19.5 V, and the frequency estimator
            // then found no crossings at all, so the time base and the
            // trigger were abandoned. One sample in fifty thousand, and
            // the auto-set is useless.
            //
            // The cure is a trimmed window: clip (never drop — the time
            // axis must survive for the period measurement) to the 0.5 %
            // and 99.5 % quantiles before measuring. A real signal loses
            // nothing; a lone spike loses its vote.
            // ----------------------------------------------------------
            double[] guarded = ClipTails(x, i0, i1);
            int g0 = 0, g1 = guarded.Length - 1;
            if (g1 < g0)
            {
                plan.Reason = "Auto-set: the window holds no finite samples — nothing planned.";
                return plan;
            }
            double top, baseLevel;
            MeasurementMath.TopBase(guarded, g0, g1, out top, out baseLevel);
            if (double.IsNaN(top) || double.IsNaN(baseLevel))
            {
                plan.Reason = "Auto-set: the window holds no finite samples — nothing planned.";
                return plan;
            }
            plan.Top = top;
            plan.Base = baseLevel;
            plan.SpanVolts = top - baseLevel;
            plan.MidVolts = (top + baseLevel) / 2.0;

            // ----------------------------------------------------------
            // Vertical: the SMALLEST ladder step that still fits the span
            // inside the fill budget. Smallest = the largest readable
            // trace; a step chosen "safely" large is the invisible-trace
            // complaint in a different costume.
            // ----------------------------------------------------------
            double needed = plan.SpanVolts / VerticalFillDivs;
            int vIndex = -1;
            for (int k = 0; k < vdivLadder.Length; k++)
            {
                double step = vdivLadder[k];
                if (double.IsNaN(step) || double.IsInfinity(step) || step <= 0) continue;
                if (step >= needed) { vIndex = k; break; }
            }
            if (vIndex < 0)
            {
                // The span does not fit at any step: take the coarsest and
                // say so rather than silently clipping.
                vIndex = LastUsable(vdivLadder);
            }
            if (plan.SpanVolts <= DeadSpan && Math.Abs(plan.MidVolts) > 0)
            {
                // An honest DC: there is no span to fit, so the step is
                // chosen to keep the LEVEL on the graticule once centred.
                for (int k = 0; k < vdivLadder.Length; k++)
                {
                    double step = vdivLadder[k];
                    if (double.IsNaN(step) || double.IsInfinity(step) || step <= 0) continue;
                    if (Math.Abs(plan.MidVolts) / step <= verticalDivs) { vIndex = k; break; }
                }
            }
            plan.VdivIndex = vIndex;
            double vdiv = vIndex >= 0 && vIndex < vdivLadder.Length ? vdivLadder[vIndex] : 1.0;
            if (double.IsNaN(vdiv) || double.IsInfinity(vdiv) || vdiv <= 0) vdiv = 1.0;

            // Position in DIVISIONS of that step: centre the trace on the
            // graticule's middle. The owner's DC law is not contradicted —
            // this is the EXPLICIT full auto-set, a different button from
            // the rescue that must never move a visible trace.
            plan.PositionDiv = plan.MidVolts / vdiv;

            // ----------------------------------------------------------
            // The trigger: the 50 % level, rising.
            // ----------------------------------------------------------
            plan.TriggerLevel = plan.MidVolts;
            plan.TriggerRising = true;
            plan.TriggerUsable = plan.SpanVolts > DeadSpan;

            // ----------------------------------------------------------
            // Horizontal: the ladder step whose period count lands closest
            // to the three-period target, never below one whole period.
            // ----------------------------------------------------------
            double hz = double.NaN;
            if (plan.TriggerUsable)
            {
                hz = MeasurementMath.Frequency(guarded, sampleRateHz, g0, g1);
            }
            if (!double.IsNaN(hz) && !double.IsInfinity(hz) && hz > 0
                && timeDivLadder != null && timeDivLadder.Length > 0)
            {
                plan.Periodic = true;
                plan.MeasuredHz = hz;
                double target = TargetPeriods / (hz * horizontalDivs);
                int best = -1;
                double bestScore = double.PositiveInfinity;
                int bestFallback = -1;
                double bestFallbackScore = double.PositiveInfinity;
                for (int k = 0; k < timeDivLadder.Length; k++)
                {
                    double perDiv = timeDivLadder[k];
                    if (double.IsNaN(perDiv) || double.IsInfinity(perDiv) || perDiv <= 0) continue;
                    double periods = perDiv * horizontalDivs * hz;
                    double score = Math.Abs(Math.Log(perDiv) - Math.Log(target));
                    if (score < bestFallbackScore) { bestFallbackScore = score; bestFallback = k; }
                    if (periods < MinPeriodsOnScreen) continue;
                    if (score < bestScore) { bestScore = score; best = k; }
                }
                if (best < 0) best = bestFallback;
                plan.TimeDivIndex = best;
                if (best >= 0)
                {
                    plan.PeriodsOnScreen = timeDivLadder[best] * horizontalDivs * hz;
                }
            }

            plan.Reason = Describe(plan, vdiv);
            return plan;
        }

        /// <summary>R654: the spike guard. A COPY of the window with the
        /// non-finite samples preserved as gaps and the finite
        /// extremes clipped to the 0.5 % / 99.5 % quantiles. Clipped, not
        /// removed: dropping samples would shorten the record and move
        /// every crossing interval the period measurement depends on.
        /// </summary>
        private static double[] ClipTails(double[] x, int i0, int i1)
        {
            int n = i1 - i0 + 1;
            if (n <= 0) return new double[0];
            double[] copy = new double[n];
            int finite = 0;
            for (int i = 0; i < n; i++)
            {
                double v = x[i0 + i];
                copy[i] = v;
                if (!double.IsNaN(v) && !double.IsInfinity(v)) finite++;
            }
            if (finite == 0) return new double[0];
            double[] sorted = new double[finite];
            int k = 0;
            for (int i = 0; i < n; i++)
            {
                double v = copy[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                sorted[k++] = v;
            }
            Array.Sort(sorted);
            int lowIdx = (int)Math.Floor(ClipFraction * (finite - 1));
            int highIdx = (int)Math.Ceiling((1.0 - ClipFraction) * (finite - 1));
            if (lowIdx < 0) lowIdx = 0;
            if (highIdx > finite - 1) highIdx = finite - 1;
            double low = sorted[lowIdx];
            double high = sorted[highIdx];
            for (int i = 0; i < n; i++)
            {
                double v = copy[i];
                if (double.IsNaN(v) || double.IsInfinity(v))
                {
                    copy[i] = double.NaN;
                    continue;
                }
                if (v < low) v = low;
                if (v > high) v = high;
                copy[i] = v;
            }
            return copy;
        }

        private static int LastUsable(double[] ladder)
        {
            for (int k = ladder.Length - 1; k >= 0; k--)
            {
                double step = ladder[k];
                if (double.IsNaN(step) || double.IsInfinity(step) || step <= 0) continue;
                return k;
            }
            return -1;
        }

        private static string Describe(AutoSetPlan plan, double vdiv)
        {
            string vertical = "V/div " + Fmt(vdiv) + ", position "
                + plan.PositionDiv.ToString("0.##",
                    System.Globalization.CultureInfo.InvariantCulture) + " div";
            if (!plan.Periodic)
            {
                return plan.TriggerUsable
                    ? "Full auto-set: " + vertical
                        + "; no periodic edge was measurable, so the time base is left where you put it."
                    : "Full auto-set: " + vertical
                        + "; the trace is a level, not a signal — the time base and the trigger are left alone.";
            }
            return "Full auto-set: " + vertical + "; "
                + plan.PeriodsOnScreen.ToString("0.#",
                    System.Globalization.CultureInfo.InvariantCulture)
                + " periods of " + Fmt(plan.MeasuredHz)
                + "Hz on screen; trigger at the 50 % level "
                + Fmt(plan.TriggerLevel) + " rising.";
        }

        private static string Fmt(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "—";
            double a = Math.Abs(v);
            if (a >= 1e6) return (v / 1e6).ToString("0.###",
                System.Globalization.CultureInfo.InvariantCulture) + " M";
            if (a >= 1e3) return (v / 1e3).ToString("0.###",
                System.Globalization.CultureInfo.InvariantCulture) + " k";
            if (a >= 1.0 || a == 0) return v.ToString("0.###",
                System.Globalization.CultureInfo.InvariantCulture) + " ";
            if (a >= 1e-3) return (v * 1e3).ToString("0.###",
                System.Globalization.CultureInfo.InvariantCulture) + " m";
            return (v * 1e6).ToString("0.###",
                System.Globalization.CultureInfo.InvariantCulture) + " µ";
        }
    }
}
