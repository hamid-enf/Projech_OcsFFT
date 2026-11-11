// =====================================================================
// ENF OcsFFT - Core / Signals / TimeAlignment.cs
// ---------------------------------------------------------------------
// R668 (MS-10 / MM-07 / MM-12 / MS-08): THE CLAIM THAT WAS ONLY EVER A
// COMMENT.
//
// Four rows of the owner's book say one thing in four places:
//
//   MS-10  "captureهای آنالوگ و دیجیتال لزوماً هم‌زمان نیستند؛ skew
//           بدون trigger/timestamp مشترک معلوم فرض نشود."
//   MM-07  "lag/phase دو کانال بدون اثبات sync فیزیکی گزارش قطعی نشود."
//   MM-12  "equal software position اثبات skew یا sync فیزیکی نیست."
//   MS-08  "منشأ نرخ/واحد زنجیره ... هنوز ثابت نیست."
//
// And the code already AGREED with all four -- in prose. Grep the tree
// before this file existed and the law is everywhere:
//
//   DualChannelSource.cs   "Equal sample counters and one caller do not
//                           establish a shared physical time origin."
//   MixedCapture.cs        "Burst seams or physical synchronization are
//                           not represented by this API."
//   MsoMathEngine.cs       "Their units and synchronization are not
//                           tracked here"
//
// Every one of those sentences is true, correct, and completely
// unenforced. Underneath them, Analyze() still returns MeanDelaySec,
// the suite still prints a phase to two decimals, and the math card
// still labels its output [A] -- because a comment cannot refuse. A law
// that lives only in a comment is not a law; it is an apology issued in
// advance.
//
// THIS TYPE IS THE CLAIM MADE EXPLICIT. It travels with the data, it
// names its own evidence, and it carries the floor below which a delay
// between the two sources is not a measurement:
//
//   Relation           what is known                     cross-domain delay
//   -----------------  --------------------------------  ------------------
//   Unknown            nothing was recorded              NOT a measurement
//   Unrelated          different runs/files/devices      NOT a measurement
//   SharedClockOnly    one clock, separate arms:         RELATIVE only --
//                      the skew is CONSTANT but its      jitter yes,
//                      value was never measured          absolute no
//   MeasuredOffset     a calibration measured the        yes, +- the stated
//                      skew and stated its uncertainty   uncertainty
//   SameAcquisition    one trigger, one clock, one       yes, +- the
//                      buffer: sample i IS time i/fs     sampling floor
//
// THE FLOOR (the part that makes this arithmetic rather than policy).
// Even under SameAcquisition a cross-source delay is not free of error,
// and the bound comes from what the claim actually says. The claim is
// "index i of A is index i of B" — an INTEGER relation. It says nothing
// about where inside that one sample interval either event fell, and it
// cannot: a multiplexed front end visits its channels in turn, so two
// rows carrying the same index were sampled up to one period apart, and
// a simultaneous front end merely makes that bound conservative instead
// of tight. So the alignment's own uncertainty is ONE SAMPLE PERIOD,
// T = 1/fs, and it is derived rather than chosen.
//
// This is a floor on the RELATION, not on either measurement. A single
// row's own edge timing does far better than T — linear interpolation
// across the threshold is exact on a straight edge, and JitterAnalysis
// measures 1 fs of residual at 1 GS/s where T/sqrt(12) would have
// predicted 289 ps. That precision is real and belongs to the row. It
// does not transfer to the gap BETWEEN two rows, because nothing
// measured that gap.
//
// At 10 MS/s the floor is 100 ns, which is 36 degrees of phase at
// 1 MHz. A suite that prints "delta-phi +0.37 deg" off such a pair is
// printing a number 100x finer than the claim that licenses it.
// IsResolvable() is the comparison that stops it, and it is the only
// place in the tree allowed to answer that question.
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>R668: how the time origin of a second source relates to
    /// the first. The default is Unknown and the default is correct --
    /// a relation is something a caller PROVES, never something the
    /// absence of evidence supplies.</summary>
    public enum TimeOriginRelation
    {
        /// <summary>Nothing was recorded about the relation. The honest
        /// default: no cross-source time quantity may be reported.</summary>
        Unknown = 0,
        /// <summary>Different runs, files or devices. A common time axis
        /// does not exist -- not merely unmeasured, absent.</summary>
        Unrelated = 1,
        /// <summary>One clock source, separate arms/triggers. Intervals
        /// are comparable (the clocks do not drift apart) but the
        /// constant offset between the origins was never measured.</summary>
        SharedClockOnly = 2,
        /// <summary>A calibration measured the offset and stated an
        /// uncertainty. Absolute delays are available, to that bound.</summary>
        MeasuredOffset = 3,
        /// <summary>One trigger, one clock, one acquisition: index i of
        /// both sources is the same instant, to the sampling floor.</summary>
        SameAcquisition = 4
    }

    /// <summary>R668: the alignment claim itself -- immutable, carried
    /// BESIDE the samples, and always able to say where it came
    /// from.</summary>
    public sealed class TimeAlignment
    {
        /// <summary>ONE sample period, in sample periods. The alignment
        /// claim is an integer index relation (see the file header), so
        /// its uncertainty is the interval that integer names — no
        /// smaller, and nothing in the claim justifies a fraction of
        /// it.</summary>
        public const double PairFloorSamples = 1.0;

        /// <summary>What is known about the two origins.</summary>
        public readonly TimeOriginRelation Relation;

        /// <summary>Origin of B minus origin of A, seconds, when
        /// MeasuredOffset says so; 0 for SameAcquisition; NaN whenever
        /// the offset is not known -- NEVER 0 as a stand-in for
        /// "unknown", which is the exact lie R667 named.</summary>
        public readonly double OffsetSeconds;

        /// <summary>1-sigma uncertainty of any delay reported between
        /// these two sources. NaN when no delay may be reported at
        /// all.</summary>
        public readonly double UncertaintySeconds;

        /// <summary>WHERE the claim comes from, in the owner's language:
        /// "one trigger, one DMA buffer", "both from capture file X",
        /// "operator asserted". Never empty.</summary>
        public readonly string Evidence;

        private TimeAlignment(TimeOriginRelation relation, double offsetSeconds,
            double uncertaintySeconds, string evidence)
        {
            Relation = relation;
            OffsetSeconds = offsetSeconds;
            UncertaintySeconds = uncertaintySeconds;
            Evidence = string.IsNullOrEmpty(evidence) ? "(no evidence recorded)" : evidence;
        }

        /// <summary>Nothing is known. The default for every path that has
        /// not been taught to state its relation -- which is the honest
        /// state for that path, not a defect in this type.</summary>
        public static TimeAlignment Unknown(string why)
        {
            return new TimeAlignment(TimeOriginRelation.Unknown,
                double.NaN, double.NaN, why);
        }

        /// <summary>The two sources have no common time axis at all.</summary>
        public static TimeAlignment Unrelated(string why)
        {
            return new TimeAlignment(TimeOriginRelation.Unrelated,
                double.NaN, double.NaN, why);
        }

        /// <summary>One clock, separate arms: intervals comparable, the
        /// constant offset unmeasured. Durations and jitter survive;
        /// absolute delay does not.</summary>
        public static TimeAlignment SharedClockOnly(string evidence)
        {
            return new TimeAlignment(TimeOriginRelation.SharedClockOnly,
                double.NaN, double.NaN, evidence);
        }

        /// <summary>A calibration measured the offset. An uncertainty
        /// that is not finite and positive is refused: a measurement
        /// without a stated error is the thing this round exists to
        /// stop.</summary>
        public static TimeAlignment MeasuredOffset(double offsetSeconds,
            double uncertaintySeconds, string evidence)
        {
            if (double.IsNaN(offsetSeconds) || double.IsInfinity(offsetSeconds))
            {
                throw new ArgumentException(
                    "A measured offset must be finite.", "offsetSeconds");
            }
            if (double.IsNaN(uncertaintySeconds)
                || double.IsInfinity(uncertaintySeconds)
                || uncertaintySeconds <= 0.0)
            {
                throw new ArgumentException(
                    "A measured offset must carry a finite, positive "
                    + "uncertainty.", "uncertaintySeconds");
            }
            return new TimeAlignment(TimeOriginRelation.MeasuredOffset,
                offsetSeconds, uncertaintySeconds, evidence);
        }

        /// <summary>One trigger, one clock, one buffer. The uncertainty
        /// is the sampling floor of an interpolated edge PAIR, which is
        /// derived, not chosen.</summary>
        public static TimeAlignment SameAcquisition(double sampleRateHz, string evidence)
        {
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz)
                || sampleRateHz <= 0.0)
            {
                throw new ArgumentException(
                    "A shared acquisition must state its sample rate.",
                    "sampleRateHz");
            }
            return new TimeAlignment(TimeOriginRelation.SameAcquisition,
                0.0, PairFloorSamples / sampleRateHz, evidence);
        }

        /// <summary>True when an ABSOLUTE delay between the two sources
        /// is a measurement at all. SharedClockOnly is deliberately
        /// false: the offset is constant, and constant-but-unknown is
        /// still unknown.</summary>
        public bool AbsoluteDelayIsMeasurable
        {
            get
            {
                return Relation == TimeOriginRelation.SameAcquisition
                    || Relation == TimeOriginRelation.MeasuredOffset;
            }
        }

        /// <summary>True when DIFFERENCES of delays (jitter, drift, the
        /// spread of a delay population) are meaningful even though the
        /// absolute value may not be. A shared clock buys exactly
        /// this.</summary>
        public bool RelativeTimingIsMeasurable
        {
            get
            {
                return AbsoluteDelayIsMeasurable
                    || Relation == TimeOriginRelation.SharedClockOnly;
            }
        }

        /// <summary>The floor comparison. A delay whose magnitude does
        /// not exceed its own 1-sigma uncertainty is not distinguishable
        /// from zero and must not be rendered as a value. Unmeasurable
        /// relations answer false for every delay, including zero --
        /// because "no delay was observed" and "the question cannot be
        /// asked" are different sentences.</summary>
        public bool IsResolvable(double delaySeconds)
        {
            if (!AbsoluteDelayIsMeasurable) return false;
            if (double.IsNaN(delaySeconds) || double.IsInfinity(delaySeconds)) return false;
            return Math.Abs(delaySeconds) > UncertaintySeconds;
        }

        /// <summary>The sentence a window prints. Short, and it always
        /// names the evidence -- a verdict with no provenance is the
        /// defect one level up.</summary>
        public string Describe()
        {
            string head;
            switch (Relation)
            {
                case TimeOriginRelation.SameAcquisition:
                    head = "ALIGNED (one trigger, one clock), floor "
                        + FormatSeconds(UncertaintySeconds);
                    break;
                case TimeOriginRelation.MeasuredOffset:
                    head = "OFFSET MEASURED " + FormatSeconds(OffsetSeconds)
                        + " +- " + FormatSeconds(UncertaintySeconds);
                    break;
                case TimeOriginRelation.SharedClockOnly:
                    head = "SHARED CLOCK ONLY - intervals comparable, "
                        + "absolute skew NEVER MEASURED";
                    break;
                case TimeOriginRelation.Unrelated:
                    head = "NO COMMON TIME AXIS";
                    break;
                default:
                    head = "ALIGNMENT UNKNOWN";
                    break;
            }
            return head + " [" + Evidence + "]";
        }

        /// <summary>Seconds with an engineering suffix, invariant
        /// culture. Local so Core carries no formatting dependency.</summary>
        private static string FormatSeconds(double s)
        {
            if (double.IsNaN(s)) return "unknown";
            double a = Math.Abs(s);
            if (a == 0.0) return "0 s";
            if (a < 1e-9) return (s * 1e12).ToString("0.###", CultureInfo.InvariantCulture) + " ps";
            if (a < 1e-6) return (s * 1e9).ToString("0.###", CultureInfo.InvariantCulture) + " ns";
            if (a < 1e-3) return (s * 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " us";
            if (a < 1.0) return (s * 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " ms";
            return s.ToString("0.###", CultureInfo.InvariantCulture) + " s";
        }
    }
}
