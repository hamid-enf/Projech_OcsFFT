using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>R593 / C04 — the plan a triggered capture follows when the
    /// dial sits BELOW the board's 3.7 kS/s floor.</summary>
    public sealed class TriggeredDecimationPlan
    {
        /// <summary>How many raw grid samples collapse into one output sample (1 = no decimation).</summary>
        public int DecimFactor;

        /// <summary>The honest rate the output carries (3700 / DecimFactor).</summary>
        public double EffectiveRateHz;

        /// <summary>Pre-trigger samples to ask the RAW grid for.</summary>
        public int RawPreTrigger;

        /// <summary>Post-trigger samples to ask the RAW grid for.</summary>
        public int RawPostTrigger;

        /// <summary>RawPreTrigger + RawPostTrigger, as a long because D multiplies it.</summary>
        public long RawTotal;

        /// <summary>True when RawTotal fits the capture buffer.</summary>
        public bool Fits;

        /// <summary>Null when Fits; otherwise the refusal, with the raw number named.</summary>
        public string Refusal;
    }

    /// <summary>R593 (C04 — «سامپل ریت در فرکانس های پایین تر در حالت تریگر
    /// اجرا نمیشه»): triggered acquisition below the board's floor.
    ///
    /// R269 refused and told the truth. R270 lifted the refusal for
    /// ROLLING — the board runs AT its 3.7 kS/s floor and the scope
    /// averages every D samples into one (real samples, an honest
    /// effective rate, a free anti-alias filter and a sqrt(D) noise cut)
    /// — but left TRIGGERED refusing, for this stated reason:
    ///
    ///     "its pre/post window counts live on the RAW grid and
    ///      decimation would change their meaning mid-flight."
    ///
    /// That objection is sound for a LIVE stream and DISSOLVES AT A
    /// BUFFER BOUNDARY. A triggered capture is not a stream: it is a
    /// finite window that is complete before anything is drawn. So the
    /// answer is to leave TriggeredAcquisition completely untouched,
    /// capture on the raw grid with the pre/post counts multiplied by D,
    /// and boxcar-decimate the RESULT. The counts then mean exactly what
    /// the user asked for — ask 512 pre and you GET 512 pre — and the
    /// trigger lands on a group boundary by construction, because
    /// RawPreTrigger = pre * D is a multiple of D, so no group ever
    /// straddles the trigger.
    ///
    /// THE ONE TRAP, measured in tools/mirrors/mirror_r593_triggered_
    /// decimation.py: the output sample at the trigger index does NOT
    /// carry the signal's value at the trigger instant. It carries the
    /// group's AVERAGE, whose true instant is (D-1)/2 raw samples later.
    /// For a 50 Hz sine at D=4 the trigger sample reads 0.126446 where
    /// the naive expectation is 0.0 — an error of 0.12645 in amplitude,
    /// or 0.405405 ms in time. The x axis of a decimated capture must
    /// therefore carry DecimationGeometry.GroupCenterOffsetSeconds, the
    /// SAME law R591 established for rolling. There is not a second
    /// time-origin law for triggered; there is one law, used twice.</summary>
    public static class TriggeredDecimation
    {
        /// <summary>R270's factor, reused verbatim so the two paths can
        /// never disagree: ceil(3700 / fs), and 1 at or above the floor.</summary>
        public static int FactorFor(double requestedHz)
        {
            if (requestedHz <= 0.0) throw new ArgumentOutOfRangeException("requestedHz", "the requested rate must be positive");
            if (requestedHz >= DecimationGeometry.BoardLowRateGridHz) return 1;
            return (int)Math.Ceiling(DecimationGeometry.BoardLowRateGridHz / requestedHz);
        }

        /// <summary>The group centre offset this plan's x axis owes — R591's
        /// law, delegated rather than re-derived.</summary>
        public static double GroupCenterOffsetSeconds(int decimFactor)
        {
            return DecimationGeometry.GroupCenterOffsetSeconds(
                decimFactor, DecimationGeometry.BoardLowRateGridHz);
        }

        /// <summary>Build the capture plan. <paramref name="maxRawSamples"/> is
        /// the capture buffer's own ceiling — the caller owns that number,
        /// this class never invents one.</summary>
        public static TriggeredDecimationPlan Plan(
            double requestedHz, int preTrigger, int postTrigger, long maxRawSamples)
        {
            if (preTrigger < 0) throw new ArgumentOutOfRangeException("preTrigger", "the pre-trigger count cannot be negative");
            if (postTrigger < 0) throw new ArgumentOutOfRangeException("postTrigger", "the post-trigger count cannot be negative");
            if (maxRawSamples <= 0) throw new ArgumentOutOfRangeException("maxRawSamples", "the capture ceiling must be positive");

            TriggeredDecimationPlan p = new TriggeredDecimationPlan();
            p.DecimFactor = FactorFor(requestedHz);
            p.EffectiveRateHz = p.DecimFactor > 1
                ? DecimationGeometry.BoardLowRateGridHz / p.DecimFactor
                : requestedHz;
            // long arithmetic before the int fields: D can be 74 and the
            // asked depth large, so the product must not wrap.
            long rawPre = (long)preTrigger * p.DecimFactor;
            long rawPost = (long)postTrigger * p.DecimFactor;
            p.RawTotal = rawPre + rawPost;
            p.Fits = p.RawTotal <= maxRawSamples && rawPre <= int.MaxValue && rawPost <= int.MaxValue;
            if (p.Fits)
            {
                p.RawPreTrigger = (int)rawPre;
                p.RawPostTrigger = (int)rawPost;
                p.Refusal = null;
            }
            else
            {
                p.RawPreTrigger = 0;
                p.RawPostTrigger = 0;
                p.Refusal = "Triggered capture at " + p.EffectiveRateHz.ToString("0.####")
                    + " S/s needs the board's 3.7 kS/s grid averaged by " + p.DecimFactor
                    + ", so " + preTrigger + " pre + " + postTrigger + " post samples ask the board for "
                    + p.RawTotal + " RAW samples — past the capture buffer's " + maxRawSamples
                    + ". Shorten the capture, or turn the DECADE stair up.";
            }
            return p;
        }

        /// <summary>Where the trigger sits after decimation. Exact, because
        /// the plan made RawPreTrigger a multiple of D.</summary>
        public static int TriggerIndexAfter(int rawTriggerIndex, int decimFactor)
        {
            if (rawTriggerIndex < 0) return -1;
            if (decimFactor <= 1) return rawTriggerIndex;
            return rawTriggerIndex / decimFactor;
        }

        /// <summary>Boxcar-average every D consecutive grid samples.
        /// A trailing PARTIAL group is dropped: averaging a short group
        /// would be a different measurement wearing the same x spacing.
        /// D &lt;= 1 returns the window itself (the identity — today's
        /// captures must not move by a hair).</summary>
        public static double[] Decimate(double[] window, int decimFactor)
        {
            if (window == null) return null;
            if (decimFactor <= 1) return window;
            int groups = window.Length / decimFactor;
            double[] outp = new double[groups];
            for (int k = 0; k < groups; k++)
            {
                int bas = k * decimFactor;
                double sum = 0.0;
                for (int i = 0; i < decimFactor; i++) sum += window[bas + i];
                outp[k] = sum / decimFactor;
            }
            return outp;
        }

        /// <summary>Decimate a whole captured result in place of the raw one.
        /// TriggeredAcquisition is not touched; this runs after it.</summary>
        public static TriggeredCaptureResult DecimateResult(TriggeredCaptureResult src, int decimFactor)
        {
            if (src == null) throw new ArgumentNullException("src");
            if (decimFactor <= 1) return src;

            TriggeredCaptureResult dst = new TriggeredCaptureResult();
            dst.Triggered = src.Triggered;
            dst.Examined = src.Examined;
            // The absolute index keeps the RAW clock: it is the board's own
            // sample count and the R260 frequency law reads it as such.
            dst.TriggerAbsoluteIndex = src.TriggerAbsoluteIndex;
            dst.TriggerIndexInWindow = src.TriggerIndexInWindow < 0
                ? -1
                : TriggerIndexAfter(src.TriggerIndexInWindow, decimFactor);
            if (src.Windows == null)
            {
                dst.Windows = null;
                return dst;
            }
            dst.Windows = new double[src.Windows.Length][];
            for (int w = 0; w < src.Windows.Length; w++)
            {
                dst.Windows[w] = Decimate(src.Windows[w], decimFactor);
            }
            return dst;
        }
    }
}
