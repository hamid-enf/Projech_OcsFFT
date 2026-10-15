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
            for (int k = 0; k < frequenciesHz.Length; k++)
            {
                double f = frequenciesHz[k];
                bool judged = false;
                for (int s = 0; s < _segments.Count; s++)
                {
                    SpectrumZoneMaskSegment seg = _segments[s];
                    if (seg.StartHz <= f && f < seg.EndHz)
                    {
                        judged = true;
                        // S14-02 (the V2 audit's fail-open item): a judged
                        // bin whose reading is not a finite number FAILS —
                        // the old bound checks (x < min, x > max) are both
                        // FALSE for NaN, so an imported NaN read PASS. The
                        // compliance direction is fail-closed. (A NaN BOUND
                        // still means "no bound on that side" — that
                        // convention is the user's, not the data's.)
                        double v = db[k];
                        bool ok = v >= -1e30 && v <= 1e30;
                        // R58 (the console-debt round): a READING that is
                        // not a finite number FAILS the bin — the old bound
                        // checks (v < min, v > max) are both false for NaN
                        // and the -Inf floor check was false too, so an
                        // imported NaN read PASS. Fail-closed, like the
                        // limit line's own law.
                        if (ok && !(v > double.NegativeInfinity && v < double.PositiveInfinity))
                        {
                            ok = false;
                        }
                        if (ok && !double.IsNaN(seg.MinDb) && v < seg.MinDb)
                        {
                            ok = false;
                        }
                        if (ok && !double.IsNaN(seg.MaxDb) && v > seg.MaxDb)
                        {
                            ok = false;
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
                        break;
                    }
                }
                if (!judged)
                {
                    result.OutsideCount++;
                }
            }
            result.Passed = result.FailCount == 0;
            return result;
        }
    }
}
