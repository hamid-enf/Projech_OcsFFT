// =====================================================================
// ENF OcsFFT — Core / Fft / SpectrumZoneMask.cs
// ---------------------------------------------------------------------
// R197 (batch 7 of the scan harvest, gap B3): THE SPECTRUM MASK — the
// scan's finding: R&S zone triggers work across analog, SPECTRUM and
// math; Signal Hound ships frequency-mask triggering. Our zone engine
// is the time-domain waveform search; the R119 WaveformMask judges
// triggered windows. This is the R119 engine's own semantics, ONE
// DOMAIN OVER: segments on the FREQUENCY axis, judged against dB
// bounds — a bin inside [start, end) must stay within min..max, bins
// outside every segment are counted, never judged. NaN = no bound on
// that side (the limit-line convention).
//
// HONEST SCOPE: the analyzer is a one-shot instrument (each Analyze is
// one verdict) — there is no hardware trigger to arm. The verdict +
// the R194 run statistics (MaskRunStats — windows judged, fails, the
// binomial sigma, the rule of three) ride every Analyze; a run-until
// needs the automation epoch's continuous acquisition, said in the UI.
//
// THE CONTRACT (the twin of mirror_r197.py's S pins):
//   * the ctor SORTS the segments, then refuses overlaps (touching
//     allowed) — out-of-order input is legal, overlapping is not;
//   * [start, end) half-open (the WaveformMask rule);
//   * FirstFailHz = the first failing bin's frequency (NaN when none).
//
// Refusals (ArgumentException, the messages exact — mirror S3):
//   "The mask needs at least one segment."
//   "Mask segment N must have start < end."
//   "Mask segments must not overlap: segment M starts before segment N
//   ends (touching is allowed)."
//   "The spectrum and levels must have equal length."
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>One mask region: a frequency span with dB bounds
    /// (NaN = unbounded on that side).</summary>
    public sealed class SpectrumZoneMaskSegment
    {
        public double StartHz;
        public double EndHz;
        /// <summary>The floor in dB (NaN = no floor).</summary>
        public double MinDb;
        /// <summary>The ceiling in dB (NaN = no ceiling).</summary>
        public double MaxDb;
    }

    /// <summary>The mask verdict over one spectrum.</summary>
    public sealed class SpectrumZoneMaskResult
    {
        public int PassCount;
        public int FailCount;
        /// <summary>Bins outside every segment — counted, never
        /// judged.</summary>
        public int OutsideCount;
        /// <summary>True when no judged bin failed.</summary>
        public bool Passed;
        /// <summary>The first failing bin's frequency (NaN when
        /// none).</summary>
        public double FirstFailHz = double.NaN;
        /// <summary>Smallest signed margin (dB) over all judged bins
        /// (negative when failing), or NaN when no bin was judged.</summary>
        public double WorstMarginDb = double.NaN;
        /// <summary>Frequency (Hz) of the worst margin, or NaN.</summary>
        public double WorstHz = double.NaN;
    }

    /// <summary>The frequency-domain mask — the R119 semantics one
    /// domain over.</summary>
    public sealed class SpectrumZoneMask
    {
        private readonly List<SpectrumZoneMaskSegment> _segments;

        public SpectrumZoneMask(IEnumerable<SpectrumZoneMaskSegment> segments)
        {
            if (segments == null)
            {
                throw new ArgumentException(
                    "The mask needs at least one segment.");
            }
            var list = new List<SpectrumZoneMaskSegment>(segments);
            if (list.Count == 0)
            {
                throw new ArgumentException(
                    "The mask needs at least one segment.");
            }
            for (int i = 0; i < list.Count; i++)
            {
                if (!(list[i].StartHz < list[i].EndHz))
                {
                    throw new ArgumentException("Mask segment " + i
                        + " must have start < end.");
                }
            }
            list.Sort(delegate(SpectrumZoneMaskSegment a, SpectrumZoneMaskSegment b)
            {
                return a.StartHz.CompareTo(b.StartHz);
            });
            for (int i = 1; i < list.Count; i++)
            {
                if (list[i].StartHz < list[i - 1].EndHz)
                {
                    throw new ArgumentException(
                        "Mask segments must not overlap: segment " + i
                        + " starts before segment " + (i - 1)
                        + " ends (touching is allowed).");
                }
            }
            _segments = list;
        }

        /// <summary>The segments in sorted order.</summary>
        public IList<SpectrumZoneMaskSegment> Segments
        {
            get { return _segments; }
        }

        /// <summary>Judge one spectrum: a bin with start ≤ f &lt; end
        /// is judged against its bounds; bins outside every segment
        /// are counted, never judged.</summary>
        public SpectrumZoneMaskResult Evaluate(double[] frequenciesHz,
            double[] db)
        {
            if (frequenciesHz == null || db == null
                || frequenciesHz.Length != db.Length)
            {
                throw new ArgumentException(
                    "The spectrum and levels must have equal length.");
            }
            var result = new SpectrumZoneMaskResult();
            int segCount = _segments.Count;
            if (segCount == 0)
            {
                result.OutsideCount = frequenciesHz.Length;
                result.Passed = true;
                return result;
            }

            int segIdx = 0;
            double prevF = double.NegativeInfinity;
            for (int k = 0; k < frequenciesHz.Length; k++)
            {
                double f = frequenciesHz[k];
                SpectrumZoneMaskSegment matched = null;

                if (f >= prevF)
                {
                    // Monotonic grid fast-path: O(N + S) two-pointer sweep
                    while (segIdx < segCount && _segments[segIdx].EndHz <= f) segIdx++;
                    if (segIdx < segCount)
                    {
                        SpectrumZoneMaskSegment cand = _segments[segIdx];
                        if (cand.StartHz <= f && f < cand.EndHz) matched = cand;
                    }
                }
                else
                {
                    // Out-of-order frequency fallback: binary search O(log S)
                    int lo = 0, hi = segCount - 1;
                    while (lo <= hi)
                    {
                        int mid = lo + ((hi - lo) >> 1);
                        SpectrumZoneMaskSegment cand = _segments[mid];
                        if (f < cand.StartHz) hi = mid - 1;
                        else if (f >= cand.EndHz) lo = mid + 1;
                        else { matched = cand; break; }
                    }
                }
                prevF = f;

                if (matched == null)
                {
                    result.OutsideCount++;
                    continue;
                }

                double v = db[k];
                bool finite = !double.IsNaN(v) && !double.IsInfinity(v) && v >= -1e30 && v <= 1e30;
                bool ok = finite;
                double margin = double.PositiveInfinity;
                if (finite)
                {
                    if (!double.IsNaN(matched.MinDb))
                    {
                        double mLow = v - matched.MinDb;
                        if (mLow < margin) margin = mLow;
                        if (v < matched.MinDb) ok = false;
                    }
                    if (!double.IsNaN(matched.MaxDb))
                    {
                        double mHigh = matched.MaxDb - v;
                        if (mHigh < margin) margin = mHigh;
                        if (v > matched.MaxDb) ok = false;
                    }
                }
                else
                {
                    margin = double.NegativeInfinity;
                }

                if (!double.IsInfinity(margin) && (double.IsNaN(result.WorstMarginDb) || margin < result.WorstMarginDb))
                {
                    result.WorstMarginDb = margin;
                    result.WorstHz = f;
                }

                if (ok)
                {
                    result.PassCount++;
                }
                else
                {
                    result.FailCount++;
                    if (double.IsNaN(result.FirstFailHz))
                    {
                        result.FirstFailHz = f;
                    }
                }
            }
            result.Passed = result.FailCount == 0;
            return result;
        }
    }
}
