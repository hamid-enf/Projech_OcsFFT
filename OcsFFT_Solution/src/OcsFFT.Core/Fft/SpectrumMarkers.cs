// =====================================================================
// ENF OcsFFT — Core / Fft / SpectrumMarkers.cs
// ---------------------------------------------------------------------------
// R158 (E4.7): the spectrum markers suite (F1+F2) — delta markers, the
// marker table, next-peak left/right, and max/min-hold over successive
// analyses.
//
// The creative angle (roadmap F1): peak search by TRUE TOPOGRAPHIC
// PROMINENCE — the mountaineer's definition — instead of the
// competitors' flat "peak excursion" shortcut. From a candidate bin,
// walk LEFT until a bin STRICTLY higher is found (or the edge); the
// left saddle is the MINIMUM along that walk. Same to the RIGHT.
//   prominence = db[i] − max(saddleLeft, saddleRight)
// A candidate is the RIGHT EDGE of its plateau (db[i] ≥ db[i−1] AND
// db[i] > db[i+1]) — deterministic and documented. A peak qualifies
// when prominence ≥ the excursion (dB). The classic shoulder case is
// pinned: a −5 dB shoulder on a 0 dB giant, with an −8 dB saddle, has
// prominence exactly 3 dB — filtered at excursion 6, kept at 2.
//
// Honesty rules:
//   * a marker at any frequency snaps to the NEAREST BIN and the
//     readout REPORTS the snapped frequency — the fs/N quantization is
//     never hidden (the same honesty as the analyzer's fundamental);
//     out-of-span frequencies clamp to the edge bins;
//   * max/min-hold over successive analyses: a block-length change
//     changes what a bin MEANS, so the hold auto-restarts and Feed
//     returns false — the honest signal, never silent mixing;
//   * the marker table persists through dicts (repair-not-reject, like
//     every persisted model).
//
// All goldens are the Python mirror's output (mirror_r158.py, computed
// BEFORE this file).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>One spectrum marker (M1..M12, the instrument convention).</summary>
    public sealed class SpectrumMarker
    {
        public int Number;
        public double FrequencyHz;
        public bool Enabled = true;
    }

    /// <summary>The marker table: up to 12 markers, lowest-free numbering.</summary>
    public sealed class SpectrumMarkerSet
    {
        /// <summary>M1..M12 — the instrument convention.</summary>
        public const int Capacity = 12;

        private readonly List<SpectrumMarker> _markers = new List<SpectrumMarker>();

        public int Count { get { return _markers.Count; } }

        public IList<SpectrumMarker> Markers { get { return _markers; } }

        /// <summary>Add a marker at a frequency; returns its 1-based
        /// number, or -1 when the table is full.</summary>
        public int Add(double frequencyHz)
        {
            if (_markers.Count >= Capacity) return -1;
            int number = 1;
            while (true)
            {
                bool free = true;
                foreach (SpectrumMarker marker in _markers)
                {
                    if (marker.Number == number) { free = false; break; }
                }
                if (free) break;
                number++;
            }
            _markers.Add(new SpectrumMarker { Number = number, FrequencyHz = frequencyHz });
            return number;
        }

        /// <summary>Remove a marker by number; true when one was removed.</summary>
        public bool Remove(int number)
        {
            for (int i = 0; i < _markers.Count; i++)
            {
                if (_markers[i].Number == number)
                {
                    _markers.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        public void Clear()
        {
            _markers.Clear();
        }

        /// <summary>Dict round-trip (repair-not-reject: invalid entries
        /// are skipped, the first 12 valid ones kept).</summary>
        public Dictionary<string, object> ToDict()
        {
            var list = new List<object>();
            foreach (SpectrumMarker marker in _markers)
            {
                list.Add(new Dictionary<string, object>
                {
                    { "number", marker.Number },
                    { "frequency_hz", marker.FrequencyHz },
                    { "enabled", marker.Enabled }
                });
            }
            return new Dictionary<string, object> { { "markers", list } };
        }

        public static SpectrumMarkerSet FromDict(object raw)
        {
            var set = new SpectrumMarkerSet();
            var dict = raw as IDictionary<string, object>;
            if (dict == null) return set;
            var list = Dicts.Get(dict, "markers") as System.Collections.IList;
            if (list == null) return set;
            foreach (object entry in list)
            {
                if (set.Count >= Capacity) break;
                var markerDict = entry as IDictionary<string, object>;
                if (markerDict == null) continue;
                int number = Dicts.AsInt(markerDict, "number", 0);
                if (number < 1 || number > Capacity) continue;
                bool duplicate = false;
                foreach (SpectrumMarker existing in set._markers)
                {
                    if (existing.Number == number) { duplicate = true; break; }
                }
                if (duplicate) continue;
                set._markers.Add(new SpectrumMarker
                {
                    Number = number,
                    FrequencyHz = Dicts.AsDouble(markerDict, "frequency_hz", 0),
                    Enabled = Dicts.AsInt(markerDict, "enabled", 1) != 0
                });
            }
            return set;
        }
    }

    /// <summary>Peak search by true topographic prominence (bins).</summary>
    public static class SpectrumPeakSearch
    {
        /// <summary>The topographic prominence of a bin (dB): the height
        /// above the higher of the two saddles — walk each way until a
        /// STRICTLY higher bin (or the edge); the saddle is the minimum
        /// along the walk.</summary>
        public static double Prominence(double[] db, int i)
        {
            if (db == null) throw new ArgumentNullException("db");
            if (i < 0 || i >= db.Length) throw new ArgumentOutOfRangeException("i");
            int n = db.Length;
            if (n == 1) return 0.0;
            double saddleLeft = db[i];
            int j = i - 1;
            while (j >= 0 && db[j] <= db[i])
            {
                if (db[j] < saddleLeft) saddleLeft = db[j];
                j--;
            }
            if (j >= 0 && db[j] < saddleLeft) saddleLeft = db[j];
            double saddleRight = db[i];
            j = i + 1;
            while (j < n && db[j] <= db[i])
            {
                if (db[j] < saddleRight) saddleRight = db[j];
                j++;
            }
            if (j < n && db[j] < saddleRight) saddleRight = db[j];
            return db[i] - Math.Max(saddleLeft, saddleRight);
        }

        /// <summary>A peak candidate is the RIGHT EDGE of its plateau.</summary>
        public static bool IsCandidate(double[] db, int i)
        {
            if (db == null) throw new ArgumentNullException("db");
            if (i <= 0 || i >= db.Length - 1) return false;
            return db[i] >= db[i - 1] && db[i] > db[i + 1];
        }

        /// <summary>S14-06 (the V2 audit's prominence item): ALL the
        /// prominences in ONE linear pass — the aggregate-stack law. For
        /// every index i: the saddle on each side is the minimum from i to
        /// the nearest STRICTLY higher bin (or the edge) — the same ranges
        /// the walk in <see cref="Prominence"/> visits — so every value is
        /// BIT-IDENTICAL to the walk's (min over the same doubles, the
        /// same Math.Max and subtraction). The walk is O(N) per candidate
        /// and a descending spectrum (1/f noise, a low-pass skirt) never
        /// finds a taller right bin: the old searches, which walked EVERY
        /// candidate, were O(N^2) — ~1e10 comparisons at 262k bins, tens
        /// of seconds on the UI thread. Each stack entry carries the
        /// minimum of its segment; popping merges the segments, so the
        /// total work is <= 4N stack operations.</summary>
        internal static double[] AllProminences(double[] db)
        {
            int n = db.Length;
            var prom = new double[n];
            if (n <= 1)
            {
                if (n == 1) prom[0] = 0.0;
                return prom;
            }
            var rightSaddle = new double[n];
            var leftSaddle = new double[n];
            var stackIdx = new int[n];
            var stackMin = new double[n];
            // the right side: i runs from the edge inwards; the stack
            // holds the not-yet-dominated barriers, their segment minima
            int sp = 0;
            for (int i = n - 1; i >= 0; i--)
            {
                double agg = db[i];
                while (sp > 0 && db[stackIdx[sp - 1]] <= db[i])
                {
                    if (stackMin[sp - 1] < agg) agg = stackMin[sp - 1];
                    sp--;
                }
                rightSaddle[i] = agg;
                stackIdx[sp] = i;
                stackMin[sp] = agg;
                sp++;
            }
            // the left side, mirrored
            sp = 0;
            for (int i = 0; i < n; i++)
            {
                double agg = db[i];
                while (sp > 0 && db[stackIdx[sp - 1]] <= db[i])
                {
                    if (stackMin[sp - 1] < agg) agg = stackMin[sp - 1];
                    sp--;
                }
                leftSaddle[i] = agg;
                stackIdx[sp] = i;
                stackMin[sp] = agg;
                sp++;
            }
            for (int i = 0; i < n; i++)
            {
                double higher = leftSaddle[i] > rightSaddle[i]
                    ? leftSaddle[i] : rightSaddle[i];
                prom[i] = db[i] - higher;
            }
            return prom;
        }

        /// <summary>The next qualifying peak strictly right of a bin
        /// (leftmost first), or -1.</summary>
        public static int NextPeakRight(double[] db, int fromBin, double excursionDb)
        {
            if (db == null) throw new ArgumentNullException("db");
            // S14-06: the table replaces the per-candidate walk (O(N), and
            // the values are the walk's own — the equivalence is pinned)
            double[] prom = AllProminences(db);
            for (int i = fromBin + 1; i <= db.Length - 2; i++)
            {
                if (IsCandidate(db, i) && prom[i] >= excursionDb) return i;
            }
            return -1;
        }

        /// <summary>The next qualifying peak strictly left of a bin
        /// (rightmost first), or -1.</summary>
        public static int NextPeakLeft(double[] db, int fromBin, double excursionDb)
        {
            if (db == null) throw new ArgumentNullException("db");
            double[] prom = AllProminences(db);   // S14-06
            for (int i = Math.Min(fromBin - 1, db.Length - 2); i >= 1; i--)
            {
                if (IsCandidate(db, i) && prom[i] >= excursionDb) return i;
            }
            return -1;
        }

        /// <summary>The strongest qualifying peak (lowest bin on a tie),
        /// or -1.</summary>
        public static int HighestPeak(double[] db, double excursionDb)
        {
            if (db == null) throw new ArgumentNullException("db");
            double[] prom = AllProminences(db);   // S14-06
            int best = -1;
            for (int i = 1; i <= db.Length - 2; i++)
            {
                if (IsCandidate(db, i) && prom[i] >= excursionDb)
                {
                    if (best < 0 || db[i] > db[best]) best = i;
                }
            }
            return best;
        }
    }

    /// <summary>One marker's readout against a spectrum.</summary>
    public sealed class SpectrumMarkerReadout
    {
        public int Number;
        /// <summary>The SNAPPED bin frequency (fs/N quantization,
        /// reported — never hidden).</summary>
        public double SnappedHz;
        public double Db;
        public double Amplitude;
        /// <summary>F-09: the peak-refined contract. False (and the refined
        /// fields default) whenever no estimator exists (None) or no local
        /// max sits in the marker's ±1 window — the BIN readout above is
        /// then the whole answer, never silently replaced.</summary>
        public bool Refined;
        /// <summary>The refined frequency ((peakBin + delta) · fs/N).</summary>
        public double RefinedHz;
        /// <summary>The refined dB (the amplitude contract's estimator).</summary>
        public double RefinedDb;
        /// <summary>The refined amplitude (the analyzer's own per-method
        /// contract: WindowMatched = the lobe fit's scale; Parabolic = the
        /// parabola's correction; Jacobsen/Quinn = the raw bin).</summary>
        public double RefinedAmplitude;
    }

    /// <summary>A delta readout between two markers.</summary>
    public sealed class SpectrumDeltaReadout
    {
        public int ReferenceNumber;
        public int MovingNumber;
        public double DeltaHz;
        public double DeltaDb;
    }

    /// <summary>Marker readouts + deltas.</summary>
    public static class SpectrumMarkers
    {
        /// <summary>Read one marker against a spectrum (nearest bin,
        /// clamped to the span).</summary>
        public static SpectrumMarkerReadout Read(SpectrumResult spectrum, SpectrumMarker marker)
        {
            if (spectrum == null) throw new ArgumentNullException("spectrum");
            if (marker == null) throw new ArgumentNullException("marker");
            int length = spectrum.Db.Length;
            int bin = (int)Math.Round(marker.FrequencyHz / spectrum.BinWidthHz);
            if (bin < 0) bin = 0;
            if (bin > length - 1) bin = length - 1;
            return new SpectrumMarkerReadout
            {
                Number = marker.Number,
                SnappedHz = spectrum.Frequencies[bin],
                Db = spectrum.Db[bin],
                Amplitude = spectrum.Amplitudes[bin]
            };
        }

        /// <summary>F-09 (the audit's P1 design-limit item): the
        /// PEAK-REFINED readout — the same estimator the analyzer's own f0
        /// path rides (the caller's InterpCombo selection, ONE law, parity
        /// by construction: the same PeakInterpolation functions on the
        /// same re/im), applied to the LOCAL MAX the marker sits on or is
        /// within the estimator's own ±1 window of. THE AMPLITUDE CONTRACT
        /// follows the analyzer's own per-method law (WindowMatched = the
        /// lobe fit's scale, its failure or a parametric window falling
        /// back to Jacobsen's frequency + the RAW bin amplitude; Parabolic
        /// = the 3-point parabola's correction; Jacobsen/Quinn = the
        /// frequency refined, the amplitude raw). THE HONESTY GATE: no
        /// estimator (None) or no local max in the window → the plain BIN
        /// readout with Refined = false — a refined value never appears
        /// without a peak under it, and the raw fields above are NEVER
        /// touched. Proven in tools/mirrors/mirror_f09.py.</summary>
        public static SpectrumMarkerReadout ReadRefined(SpectrumResult spectrum,
            SpectrumMarker marker, InterpolationMethod interpolation, bool clampDelta)
        {
            SpectrumMarkerReadout readout = Read(spectrum, marker);
            if (interpolation == InterpolationMethod.None) return readout;
            int length = spectrum.Db.Length;
            int bin = (int)Math.Round(marker.FrequencyHz / spectrum.BinWidthHz);
            if (bin < 0) bin = 0;
            if (bin > length - 1) bin = length - 1;
            // the local-max window (the estimator's own ±1): the marker's
            // own bin first, else the strongest valid neighbour — a marker
            // on the tone's skirt still reads the tone
            int peakK = -1;
            if (IsLocalMax(spectrum.Amplitudes, bin))
            {
                peakK = bin;
            }
            else
            {
                for (int c = bin - 1; c <= bin + 1; c += 2)
                {
                    if (IsLocalMax(spectrum.Amplitudes, c)
                        && (peakK < 0 || spectrum.Amplitudes[c] > spectrum.Amplitudes[peakK]))
                    {
                        peakK = c;
                    }
                }
            }
            if (peakK < 1 || spectrum.Re == null || spectrum.Im == null) return readout;
            // R177b: initialized at the declaration (the analyzer's own
            // fallback contract as the seed — every branch rewrites them)
            double delta = 0;
            double amplitude = spectrum.Amplitudes[peakK];
            if (interpolation == InterpolationMethod.WindowMatched)
            {
                double[] coefficients = null;
                try
                {
                    coefficients = WindowFunctions.Coefficients(spectrum.Window);
                }
                catch (ArgumentException)
                {
                    // Kaiser/Gaussian: no cosine coefficients — the classic
                    // fallback, the analyzer's own path
                }
                if (coefficients != null)
                {
                    double lobeAmplitude;
                    delta = PeakInterpolation.EstimateDeltaWindowMatched(
                        spectrum.Re, spectrum.Im, peakK, coefficients, clampDelta,
                        out lobeAmplitude);
                    if (lobeAmplitude > 0)
                    {
                        amplitude = lobeAmplitude;
                    }
                    else
                    {
                        delta = PeakInterpolation.EstimateDelta(
                            spectrum.Re, spectrum.Im, spectrum.Amplitudes, peakK,
                            InterpolationMethod.Jacobsen, clampDelta);
                        amplitude = spectrum.Amplitudes[peakK];
                    }
                }
                else
                {
                    delta = PeakInterpolation.EstimateDelta(
                        spectrum.Re, spectrum.Im, spectrum.Amplitudes, peakK,
                        InterpolationMethod.Jacobsen, clampDelta);
                    amplitude = spectrum.Amplitudes[peakK];
                }
            }
            else
            {
                delta = PeakInterpolation.EstimateDelta(
                    spectrum.Re, spectrum.Im, spectrum.Amplitudes, peakK,
                    interpolation, clampDelta);
                amplitude = spectrum.Amplitudes[peakK];
                if (interpolation == InterpolationMethod.Parabolic)
                {
                    amplitude = PeakInterpolation.ParabolicAmplitude(
                        spectrum.Amplitudes[peakK - 1], spectrum.Amplitudes[peakK],
                        spectrum.Amplitudes[peakK + 1], delta);
                }
            }
            double db = amplitude > 0 ? 20.0 * Math.Log10(amplitude) : SpectrumAnalyzer.DbFloor;
            if (db < SpectrumAnalyzer.DbFloor) db = SpectrumAnalyzer.DbFloor;
            readout.Refined = true;
            readout.RefinedHz = (peakK + delta) * spectrum.BinWidthHz;
            readout.RefinedDb = db;
            readout.RefinedAmplitude = amplitude;
            return readout;
        }

        /// <summary>F-09: the local-max law (FFTA's own is_local_max —
        /// the estimator's window needs both neighbours and a strict
        /// right-edge beat).</summary>
        private static bool IsLocalMax(double[] amplitudes, int k)
        {
            if (k <= 0 || k + 1 >= amplitudes.Length) return false;
            return amplitudes[k] >= amplitudes[k - 1] && amplitudes[k] > amplitudes[k + 1];
        }

        /// <summary>The delta between two markers (moving − reference),
        /// signs preserved.</summary>
        public static SpectrumDeltaReadout Delta(SpectrumResult spectrum,
            SpectrumMarker reference, SpectrumMarker moving)
        {
            if (reference == null) throw new ArgumentNullException("reference");
            if (moving == null) throw new ArgumentNullException("moving");
            SpectrumMarkerReadout r = Read(spectrum, reference);
            SpectrumMarkerReadout m = Read(spectrum, moving);
            return new SpectrumDeltaReadout
            {
                ReferenceNumber = reference.Number,
                MovingNumber = moving.Number,
                DeltaHz = m.SnappedHz - r.SnappedHz,
                DeltaDb = m.Db - r.Db
            };
        }
    }

    /// <summary>The hold kind: the running per-bin max, min or arithmetic
    /// mean over successive analyses.</summary>
    public enum SpectrumHoldKind
    {
        Max,
        Min,
        /// <summary>R174 (the F2 remainder): the running per-bin
        /// arithmetic mean of the dB trace — the trace's own unit, the
        /// same unit Max/Min work in. A POWER average is a different
        /// animal: that is the CISPR average DETECTOR's job (R162, the
        /// one-pole engine) — never conflated.</summary>
        Average
    }

    /// <summary>Max/min/average-hold over successive analyses. A block-length
    /// change changes what a bin MEANS: the hold auto-restarts and Feed
    /// returns false — the honest signal, never silent mixing. The Average
    /// kind accumulates the running SUM internally; TraceDb returns the
    /// mean (the sum never leaks).</summary>
    public sealed class SpectrumHold
    {
        private readonly SpectrumHoldKind _kind;
        private double[] _traceDb;

        public SpectrumHold(SpectrumHoldKind kind)
        {
            _kind = kind;
        }

        /// <summary>Number of analyses folded into the current trace.</summary>
        public int Frames { get; private set; }

        /// <summary>The held trace (a defensive copy; Average returns the
        /// per-bin mean = running sum / Frames).</summary>
        public double[] TraceDb
        {
            get
            {
                if (_traceDb == null) return new double[0];
                if (_kind == SpectrumHoldKind.Average)
                {
                    var mean = new double[_traceDb.Length];
                    for (int i = 0; i < mean.Length; i++)
                    {
                        mean[i] = _traceDb[i] / Frames;
                    }
                    return mean;
                }
                return (double[])_traceDb.Clone();
            }
        }

        /// <summary>True while the trace is live; false ONLY when a
        /// length change forced an auto-restart.</summary>
        public bool Feed(SpectrumResult spectrum)
        {
            if (spectrum == null) throw new ArgumentNullException("spectrum");
            return FeedDb(spectrum.Db);
        }

        /// <summary>The dB-trace overload (the hold works on any dB
        /// array, not only full results).</summary>
        public bool FeedDb(double[] db)
        {
            if (db == null) throw new ArgumentNullException("db");
            if (_traceDb != null && _traceDb.Length == db.Length)
            {
                for (int i = 0; i < db.Length; i++)
                {
                    if (_kind == SpectrumHoldKind.Max)
                    {
                        if (db[i] > _traceDb[i]) _traceDb[i] = db[i];
                    }
                    else if (_kind == SpectrumHoldKind.Min)
                    {
                        if (db[i] < _traceDb[i]) _traceDb[i] = db[i];
                    }
                    else
                    {
                        _traceDb[i] += db[i];   // Average: the running SUM
                    }
                }
                Frames++;
                return true;
            }
            bool restart = _traceDb != null && _traceDb.Length != db.Length;
            _traceDb = (double[])db.Clone();
            Frames = 1;
            return !restart;
        }

        public void Reset()
        {
            _traceDb = null;
            Frames = 0;
        }
    }
}
