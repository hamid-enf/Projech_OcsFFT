// =====================================================================
// ENF OcsFFT — Core / Signals / WaveformMask.cs
// ---------------------------------------------------------------------------
// R119 (Epoch 3.1): the time-domain PASS/FAIL mask (the A3 delta) — the
// oscilloscope-style envelope test: segments of time, each with an upper
// and a lower bound, evaluated against a sampled waveform.
//
// Contract (documented, honest):
//   * a segment spans [Start, End] seconds with bounds [Min, Max] volts —
//     BOTH ends inclusive (a sample exactly ON a boundary belongs to the
//     mask and is judged; a value exactly ON a limit PASSES);
//   * segments must be ordered and NON-OVERLAPPING; touching is allowed
//     (Start == previous End) — a sample at a shared boundary belongs to
//     the EARLIER segment (deterministic);
//   * gaps between segments are LEGAL — a sample in a gap is OUTSIDE the
//     mask: counted, never judged, never a failure (not evaluated is not
//     passed silently — OutsideCount says so);
//   * a non-finite sample INSIDE a segment is a hard error (a mask cannot
//     judge it); a non-finite sample in a gap is never evaluated;
//   * the failure list is capped (4096) for memory honesty on 10M-sample
//     captures — FailCount is the TRUTH, the list is a bounded sample of
//     it, and FirstFailure is always exact.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>One time span with its voltage envelope.</summary>
    public sealed class MaskSegment
    {
        public double StartSeconds;
        public double EndSeconds;
        public double MinValue;
        public double MaxValue;
    }

    /// <summary>One failing sample (time, index, value).</summary>
    public sealed class MaskSampleFailure
    {
        public readonly double TimeSeconds;
        public readonly int SampleIndex;
        public readonly double Value;

        public MaskSampleFailure(double timeSeconds, int sampleIndex, double value)
        {
            TimeSeconds = timeSeconds;
            SampleIndex = sampleIndex;
            Value = value;
        }
    }

    /// <summary>The evaluation outcome — every sample accounted for.</summary>
    public sealed class WaveformMaskResult
    {
        /// <summary>Samples inside a segment and within its bounds.</summary>
        public int PassCount;
        /// <summary>Samples inside a segment and OUTSIDE its bounds.</summary>
        public int FailCount;
        /// <summary>Samples in the gaps / beyond the mask's span (never judged).</summary>
        public int OutsideCount;
        /// <summary>True when FailCount == 0 (outside samples do not fail).</summary>
        public bool Passed;
        /// <summary>The first failure, or null when none.</summary>
        public MaskSampleFailure FirstFailure;
        /// <summary>A bounded list of failures (see FailureCap).</summary>
        public List<MaskSampleFailure> Failures = new List<MaskSampleFailure>();
    }

    public sealed class WaveformMask
    {
        /// <summary>The failures list is capped at this many entries; FailCount
        /// always carries the true total (no silent truncation).</summary>
        public const int FailureCap = 4096;

        private readonly MaskSegment[] _segments;

        /// <summary>Build from ordered, non-overlapping segments (touching
        /// allowed). Throws ArgumentException with a plain-language message
        /// otherwise.</summary>
        public WaveformMask(IEnumerable<MaskSegment> segments)
        {
            if (segments == null) throw new ArgumentNullException("segments");
            var list = new List<MaskSegment>(segments);
            if (list.Count == 0)
            {
                throw new ArgumentException("A mask needs at least one segment.");
            }
            for (int i = 0; i < list.Count; i++)
            {
                MaskSegment segment = list[i];
                if (segment == null)
                {
                    throw new ArgumentException("Mask segment " + i + " is null.");
                }
                if (double.IsNaN(segment.StartSeconds) || double.IsInfinity(segment.StartSeconds)
                    || double.IsNaN(segment.EndSeconds) || double.IsInfinity(segment.EndSeconds)
                    || double.IsNaN(segment.MinValue) || double.IsInfinity(segment.MinValue)
                    || double.IsNaN(segment.MaxValue) || double.IsInfinity(segment.MaxValue))
                {
                    throw new ArgumentException("Mask segment " + i + " has a non-finite bound.");
                }
                if (segment.EndSeconds <= segment.StartSeconds)
                {
                    throw new ArgumentException("Mask segment " + i + ": End must be after Start.");
                }
                if (segment.MaxValue < segment.MinValue)
                {
                    throw new ArgumentException("Mask segment " + i + ": Max must be >= Min.");
                }
                if (i > 0 && segment.StartSeconds < list[i - 1].EndSeconds)
                {
                    throw new ArgumentException("Mask segments must not overlap: segment " + i
                        + " starts before segment " + (i - 1) + " ends (touching is allowed).");
                }
            }
            _segments = list.ToArray();
        }

        public int SegmentCount
        {
            get { return _segments.Length; }
        }

        /// <summary>Evaluate a sampled window. <paramref name="t0Seconds"/> is
        /// the absolute time of sample 0 (e.g. -preTrigger/fs for a
        /// trigger-centred window). Every sample lands in exactly one of
        /// PassCount / FailCount / OutsideCount.</summary>
        public WaveformMaskResult Evaluate(double[] samples, double sampleRateHz, double t0Seconds)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (!(sampleRateHz > 0) || double.IsInfinity(sampleRateHz))
            {
                throw new ArgumentOutOfRangeException("sampleRateHz", "Sample rate must be > 0.");
            }
            if (double.IsNaN(t0Seconds) || double.IsInfinity(t0Seconds))
            {
                throw new ArgumentOutOfRangeException("t0Seconds", "The time origin must be finite.");
            }

            var result = new WaveformMaskResult();
            for (int i = 0; i < samples.Length; i++)
            {
                double time = t0Seconds + i / sampleRateHz;
                // The FIRST segment whose End >= time (a shared boundary
                // therefore belongs to the earlier segment).
                int low = 0, high = _segments.Length - 1, found = -1;
                while (low <= high)
                {
                    int mid = (low + high) / 2;
                    if (_segments[mid].EndSeconds < time) low = mid + 1;
                    else { found = mid; high = mid - 1; }
                }
                if (found < 0 || _segments[found].StartSeconds > time)
                {
                    result.OutsideCount++;
                    continue;   // in a gap or past the span: counted, never judged
                }

                double value = samples[i];
                if (double.IsNaN(value) || double.IsInfinity(value))
                {
                    throw new ArgumentException("Sample " + i + " (t="
                        + time.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture)
                        + "s) is non-finite — a mask cannot judge it.");
                }
                MaskSegment segment = _segments[found];
                if (value >= segment.MinValue && value <= segment.MaxValue)
                {
                    result.PassCount++;
                }
                else
                {
                    result.FailCount++;
                    var failure = new MaskSampleFailure(time, i, value);
                    if (result.FirstFailure == null) result.FirstFailure = failure;
                    if (result.Failures.Count < FailureCap) result.Failures.Add(failure);
                }
            }
            result.Passed = result.FailCount == 0;
            return result;
        }
    }
}
