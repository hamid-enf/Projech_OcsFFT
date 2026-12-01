// =====================================================================
// ENF OcsFFT — Core / Fft / EmcAnalysis.cs
// ---------------------------------------------------------------------------
// R162 (Epoch 4.7, gaps F3+F4+F5): THE EMC PACK.
//   F4 - CISPR DETECTORS: SpectrumCisprDetector — quasi-peak (the
//        switched charge/discharge engineering model of the CISPR QP
//        detector: charge 1 ms / discharge 160 ms on the LINEAR
//        envelope, the 150 kHz..1 GHz band constants; band A
//        45/500 ms available) + the average detector (one-pole,
//        default 100 ms). Stateful per bin in the SpectrumHold shape
//        (R158): auto-restart on a length change, defensive trace,
//        Frames — so the detectors slot into the SAME hold trace
//        (chart line 3) as max/min hold. ONE accumulation engine.
//   F3 - LIMIT LINES: LimitLine — piecewise-LOG-linear (MHz, dBuV)
//        points (the EMC convention) + the verdict engine: bins inside
//        the line's span are judged, the worst margin and the first
//        violation reported; outside the span there is NO verdict
//        (never a fake pass). The CISPR 32 Class B conducted presets
//        (QP + average) ship built in; the UI saves the spectrum CSV
//        on a NEW fail (save-on-event).
//   F5 - CHANNEL MATH: channel power (linear powers add, then dB,
//        plus 10*log10(binHz)), the 99% occupied bandwidth
//        (edge-inward, 0.5% each side), and ACPR (the adjacent/main
//        power ratio — the bin width cancels).
// Every golden was computed by the Python mirror FIRST
// (mirror_r162.py, 25/25) — which caught SEVEN of its own fixture
// bugs before any C# existed: the precharge rule (the pulse must land
// after an idle frame), the PRF == frame-rate ceiling (a continuous
// train reaches the peak exactly), the one-pole ripple (the sampled
// point is NOT the cycle mean), TWO classic dB slips (3 dB is x2, not
// x1000; -27 dB is not 0.002), a discharge off-by-one, and the
// underflow-only "dead channel".
//
// R51 (the V2 audit's S14-08 cost item): THE DETECTOR REARRANGEMENT —
// the same function on the cheaper engine, and no round-trip where
// the linear source already exists. The dB->linear conversion rode
// Math.Pow(10, db/20) for EVERY bin in EVERY frame (500k calls on a
// 1M-point capture); FeedDb now rides Math.Exp(db*(ln10/20)) — an
// EXACT identity, ulp-scale double-rounding differences that the
// one-pole detector damps (the R162 goldens hold to their 1e-12) —
// one multiply + a hardware-accelerated Exp instead of a full
// generic Pow. Feed(SpectrumResult) rides the spectrum's OWN linear
// amplitudes (ZERO transcendentals per frame; the old path
// round-tripped them through 20*log10 inside Analyze and back through
// the per-bin Pow) and a dead bin's state is the TRUE 0 — the old
// path injected the dB floor's 1e-12 phantom (invisible in dB, a lie
// in the linear state). TraceDb floors a dead state at the
// analyzer's own display floor (-240, the house DbFloor convention —
// never -Inf on a chart axis); TraceLinear exposes the linear state
// directly (a defensive copy, zero transcendentals) for consumers
// that can ride linear and skip TraceDb's per-read Log10s.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>The CISPR detector family (R162, F4).</summary>
    public enum CisprDetectorKind
    {
        /// <summary>Quasi-peak: switched charge (1 ms) / discharge
        /// (160 ms) on the linear envelope — the CISPR band B/C/D
        /// constants by default, band A (45/500 ms) selectable.</summary>
        QuasiPeak,
        /// <summary>Average: a one-pole linear average of the envelope
        /// (default 100 ms).</summary>
        Average
    }

    /// <summary>The stateful per-bin CISPR detector — the SpectrumHold
    /// shape (R158): a length change auto-restarts and Feed returns
    /// false, the trace is a defensive copy, Frames counts analyses.
    /// Slots into the same hold trace as max/min hold.</summary>
    public sealed class SpectrumCisprDetector
    {
        /// <summary>Band B/C/D (150 kHz..1 GHz) charge time, ms.</summary>
        public const double BandBcdChargeMs = 1.0;
        /// <summary>Band B/C/D discharge time, ms.</summary>
        public const double BandBcdDischargeMs = 160.0;
        /// <summary>Band A (9..150 kHz) charge time, ms.</summary>
        public const double BandAChargeMs = 45.0;
        /// <summary>Band A discharge time, ms.</summary>
        public const double BandADischargeMs = 500.0;
        /// <summary>The average detector's default time constant, ms.</summary>
        public const double DefaultAvgMs = 100.0;

        private readonly CisprDetectorKind _kind;
        private readonly double _framePeriodSeconds;
        private readonly double _chargeMs;
        private readonly double _dischargeMs;
        private readonly double _avgMs;
        private double[] _qp;
        private double[] _avg;
        // R51: ln(10)/20 — the Exp-engine constant (10^(db/20) ==
        // e^(db*ln10/20), an exact identity).
        private static readonly double Ln10Over20 = Math.Log(10.0) / 20.0;

        public SpectrumCisprDetector(CisprDetectorKind kind, double framePeriodSeconds)
            : this(kind, framePeriodSeconds, BandBcdChargeMs, BandBcdDischargeMs, DefaultAvgMs)
        {
        }

        public SpectrumCisprDetector(CisprDetectorKind kind, double framePeriodSeconds,
            double chargeMs, double dischargeMs, double avgMs)
        {
            if (framePeriodSeconds <= 0 || double.IsNaN(framePeriodSeconds))
                throw new ArgumentOutOfRangeException("framePeriodSeconds", "The frame period must be positive (the analysis block time, N/fs).");
            if (chargeMs <= 0) throw new ArgumentOutOfRangeException("chargeMs", "The charge time must be positive.");
            if (dischargeMs <= 0) throw new ArgumentOutOfRangeException("dischargeMs", "The discharge time must be positive.");
            if (avgMs <= 0) throw new ArgumentOutOfRangeException("avgMs", "The average time constant must be positive.");
            _kind = kind;
            _framePeriodSeconds = framePeriodSeconds;
            _chargeMs = chargeMs;
            _dischargeMs = dischargeMs;
            _avgMs = avgMs;
        }

        /// <summary>The detector family.</summary>
        public CisprDetectorKind Kind { get { return _kind; } }

        /// <summary>The frame period this detector was built for (the
        /// analysis block time, N/fs) — a change needs a new detector.</summary>
        public double FramePeriodSeconds { get { return _framePeriodSeconds; } }

        /// <summary>The charge time constant in ms (quasi-peak).</summary>
        public double ChargeMs { get { return _chargeMs; } }

        /// <summary>The discharge time constant in ms (quasi-peak).</summary>
        public double DischargeMs { get { return _dischargeMs; } }

        /// <summary>The average time constant in ms.</summary>

        /// <summary>Number of analyses folded into the current state.</summary>
        public int Frames { get; private set; }

        /// <summary>The detector trace in dB (a defensive copy). A dead
        /// state reads the analyzer's own display floor (-240, the house
        /// DbFloor convention) — never -Inf on a chart axis.</summary>
        public double[] TraceDb
        {
            get
            {
                if (_qp == null) return new double[0];
                double[] src = _kind == CisprDetectorKind.QuasiPeak ? _qp : _avg;
                var copy = new double[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    // R58 (the console-debt round): the LOG clamps at the
                    // display floor too — the born-broken shape floored
                    // only the dead state, so Feed(result)'s TRUE linear
                    // amplitudes printed -340 dB at sub-floor bins and the
                    // Feed/FeedDb agreement was off by ~100 dB on his
                    // bench. The house law: never below -240, alive or dead.
                    if (src[i] > 0)
                    {
                        double d = 20.0 * Math.Log10(src[i]);
                        copy[i] = d < SpectrumAnalyzer.DbFloor
                            ? SpectrumAnalyzer.DbFloor : d;
                    }
                    else
                    {
                        copy[i] = SpectrumAnalyzer.DbFloor;
                    }
                }
                return copy;
            }
        }

        /// <summary>R51 (S14-08): the LINEAR detector state, a defensive
        /// copy — ZERO transcendentals. Consumers that can ride linear
        /// (a dB-scaled chart axis, a linear readout) skip TraceDb's
        /// per-read Log10s entirely.</summary>
        public double[] TraceLinear
        {
            get
            {
                if (_qp == null) return new double[0];
                double[] src = _kind == CisprDetectorKind.QuasiPeak ? _qp : _avg;
                return (double[])src.Clone();
            }
        }

        /// <summary>Feed one analysis. True while live; false ONLY when
        /// a length change forced an auto-restart. R51 (S14-08): rides
        /// the spectrum's OWN linear amplitudes — ZERO transcendentals
        /// per frame (the old path round-tripped them through 20*log10
        /// inside Analyze and back through a per-bin Pow), and a dead
        /// bin's state is the TRUE 0 (the old dB-floor phantom 1e-12 is
        /// gone — invisible in dB, a lie in the linear state).</summary>
        public bool Feed(SpectrumResult spectrum)
        {
            // R90 (S15-05): the single-argument shape keeps the block
            // period — BIT-IDENTICAL to the old arithmetic (the R162
            // goldens hold untouched).
            return Feed(spectrum, _framePeriodSeconds);
        }

        /// <summary>R90 (S15-05, his V2 report): Feed with the REAL
        /// step — the seconds that actually passed since the previous
        /// feed (the wall clock), not the block's own N/fs. In live mode
        /// the analyses arrive on a 250..1000 ms timer while each block
        /// covers only its own duration (e.g. 65 ms): the detector's
        /// charge/discharge steps must ride the real cadence or an
        /// intermittent burst reads tens of dB high (his own catch, the
        /// S14-08 completion). A non-positive/NaN/infinite step refuses
        /// by name.</summary>
        public bool Feed(SpectrumResult spectrum, double dtSeconds)
        {
            if (spectrum == null) throw new ArgumentNullException("spectrum");
            if (spectrum.Amplitudes != null && spectrum.Db != null
                && spectrum.Amplitudes.Length == spectrum.Db.Length)
            {
                return Absorb((double[])spectrum.Amplitudes.Clone(), dtSeconds);
            }
            return FeedDb(spectrum.Db, dtSeconds);
        }

        /// <summary>The dB-trace overload (the detector works on any dB
        /// array, not only full results). R51 (S14-08, the cost item):
        /// the conversion rides the cheaper engine —
        /// Math.Exp(db*(ln10/20)) IS 10^(db/20) (an exact identity; the
        /// ulp-scale double-rounding differences damp in the one-pole
        /// detector — the R162 goldens hold to their 1e-12), one
        /// multiply + a hardware-accelerated Exp instead of a full
        /// generic Pow (500k calls/frame on a 1M-point capture). The
        /// NaN/+Inf/-Inf semantics are Pow's own (same limits).</summary>
        public bool FeedDb(double[] db)
        {
            // R90 (S15-05): the single-argument shape keeps the block
            // period — BIT-IDENTICAL to the old arithmetic.
            return FeedDb(db, _framePeriodSeconds);
        }

        /// <summary>R90 (S15-05): the dB overload with the REAL step
        /// (see Feed(SpectrumResult, double) — the same law, the dB
        /// view's own engine untouched).</summary>
        public bool FeedDb(double[] db, double dtSeconds)
        {
            if (db == null) throw new ArgumentNullException("db");
            var env = new double[db.Length];
            for (int i = 0; i < db.Length; i++) env[i] = Math.Exp(db[i] * Ln10Over20);
            return Absorb(env, dtSeconds);
        }

        /// <summary>The shared one-pole absorb (R51: the engines meet
        /// here — the state machine is untouched). R90 (S15-05): the
        /// one-pole steps ride dtSeconds — the REAL step for the new
        /// overloads, the block period for the single-argument
        /// shapes.</summary>
        private bool Absorb(double[] env, double dtSeconds)
        {
            if (!(dtSeconds > 0) || double.IsInfinity(dtSeconds))
            {
                throw new ArgumentOutOfRangeException("dtSeconds",
                    "The real step must be positive (seconds since the previous feed).");
            }
            if (_qp != null && _qp.Length == env.Length)
            {
                double ac = 1.0 - Math.Exp(-dtSeconds / (_chargeMs / 1000.0));
                double ad = 1.0 - Math.Exp(-dtSeconds / (_dischargeMs / 1000.0));
                double aa = 1.0 - Math.Exp(-dtSeconds / (_avgMs / 1000.0));
                for (int i = 0; i < env.Length; i++)
                {
                    double e = env[i];
                    double q = _qp[i];
                    _qp[i] = q + (e - q) * (e > q ? ac : ad);
                    double a = _avg[i];
                    _avg[i] = a + (e - a) * aa;
                }
                Frames++;
                return true;
            }
            bool restart = _qp != null && _qp.Length != env.Length;
            // The first frame PRECHARGES the state (a live trace, never
            // a cold ramp) - the SpectrumHold convention.
            _qp = (double[])env.Clone();
            _avg = (double[])env.Clone();
            Frames = 1;
            return !restart;
        }

        /// <summary>Cold start.</summary>
        public void Reset()
        {
            _qp = null;
            _avg = null;
            Frames = 0;
        }
    }

    /// <summary>One limit-line verdict (R162, F3).</summary>
    public sealed class LimitVerdict
    {
        /// <summary>True when every judged bin sits at or under the line.</summary>
        public bool Pass;
        /// <summary>The smallest (limit - value) margin in dB; negative on a fail.</summary>
        public double WorstMarginDb;
        /// <summary>The frequency of the worst margin, Hz.</summary>
        public double WorstFrequencyHz;
        /// <summary>The first violating frequency (Hz), or null on a pass.</summary>
        public double? FirstViolationHz;
    }

    /// <summary>S14-01 (the V2 audit's EMC verdict item): THE UNIT LAW.
    /// The analyzer's Db is dBV PEAK (20·log10 of a tone's peak
    /// amplitude); the CISPR limit lines are dBµV on an RMS-calibrated
    /// receiver. The bridge: dBµV = dBV + 120 − 20·log10(√2), plus the
    /// user's correction (probe/cable/LISN gain, dB). Without it the
    /// verdict sat ~123 dB below the limit and a conducted table could
    /// NEVER fail: the audit's example — a 1 mV RMS tone IS 60.0 dBµV,
    /// 4 dB OVER the 56 dBµV QP plateau — read as −57 dBV and PASSED
    /// with a +113 dB margin.</summary>
    public static class EmcUnits
    {
        /// <summary>20·log10(√2) = 10·log10(2) — the peak-to-RMS penalty
        /// of a pure tone (the receiver an RMS meter is).</summary>
        public const double PeakToRmsDb = 3.0102999566398121;

        /// <summary>R90 (S15-06, his V2 report): the harmonic gate's
        /// bridge — the IEC 61000-3-2 table is amperes RMS, the
        /// analyzer's HarmonicAmplitudes are PEAK amplitudes; a pure
        /// tone's rms is its peak ÷ √2. Without the bridge the gate
        /// compared a peak against an rms table — 3.01 dB (10·log10(2))
        /// harsher, a false FAIL on every compliant device that sat in
        /// the last 3 dB under the line. The verdict says INDICATIVE:
        /// the formal IEC 61000-4-7 apparatus (200 ms windows, 5 Hz
        /// groups) is not emulated.</summary>
        public static double RmsFromPeakAmplitude(double peakAmplitude)
        {
            return peakAmplitude / Math.Sqrt(2.0);
        }

        /// <summary>The full bridge: one spectrum bin in dBV peak to
        /// dBµV RMS, plus the user's correction in dB.</summary>
        public static double DbuVRmsFromDbVPeak(double dbVPeak, double correctionDb)
        {
            return dbVPeak + 120.0 - PeakToRmsDb + correctionDb;
        }
    }

    /// <summary>A piecewise-LOG-linear limit line: (MHz, dBuV) points;
    /// between points the limit interpolates linearly in log10(f) —
    /// the EMC convention. Bins OUTSIDE the line's frequency span are
    /// never judged (a 0.15..30 MHz conducted line does not judge a
    /// 40 MHz bin) — outside the span there is no verdict, never a
    /// fake pass.</summary>
    public sealed class LimitLine
    {
        private readonly double[] _mhz;
        private readonly double[] _db;
        private readonly double[] _logMhz;
        private readonly double[] _slopePerLog;

        private LimitLine(double[] mhz, double[] db)
        {
            _mhz = mhz;
            _db = db;
            _logMhz = new double[mhz.Length];
            _slopePerLog = new double[Math.Max(0, mhz.Length - 1)];
            for (int i = 0; i < mhz.Length; i++)
            {
                _logMhz[i] = Math.Log10(mhz[i]);
            }
            for (int i = 1; i < mhz.Length; i++)
            {
                double dl = _logMhz[i] - _logMhz[i - 1];
                _slopePerLog[i - 1] = dl > 0 ? (_db[i] - _db[i - 1]) / dl : 0.0;
            }
        }

        /// <summary>The number of points.</summary>
        public int Count { get { return _mhz.Length; } }

        /// <summary>The first point's frequency, MHz (the span start).</summary>
        public double StartMhz { get { return _mhz[0]; } }

        /// <summary>The last point's frequency, MHz (the span end).</summary>
        public double EndMhz { get { return _mhz[_mhz.Length - 1]; } }

        /// <summary>Parse "MHz dBuV" lines (comma or space separated,
        /// blank lines skipped). Needs >= 2 points with nondecreasing
        /// positive frequencies; repeated frequencies represent a vertical step.
        /// At a step the left-hand limit applies exactly at the boundary.</summary>
        public static LimitLine Parse(string text)
        {
            var mhz = new List<double>();
            var db = new List<double>();
            string[] lines = (text ?? "").Split('\n');
            foreach (string raw in lines)
            {
                string line = raw.Trim().TrimEnd('\r');
                if (line.Length == 0) continue;
                string[] parts = line.Replace(',', ' ').Split(
                    new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                double f, v;
                if (parts.Length != 2
                    || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out f)
                    || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                {
                    throw new FormatException("Each limit line needs 'MHz dBuV' - '" + line + "'.");
                }
                mhz.Add(f);
                db.Add(v);
            }
            if (mhz.Count < 2)
                throw new FormatException("A limit line needs at least two points.");
            for (int i = 0; i < mhz.Count; i++)
            {
                if (double.IsNaN(mhz[i]) || double.IsInfinity(mhz[i]) || mhz[i] <= 0)
                    throw new FormatException("Limit frequencies must be positive and finite (MHz).");
                if (double.IsNaN(db[i]) || double.IsInfinity(db[i]))
                    throw new FormatException("Limit values must be finite.");
                if (i > 0 && mhz[i] < mhz[i - 1])
                    throw new FormatException("Limit frequencies must be nondecreasing.");
            }
            return new LimitLine(mhz.ToArray(), db.ToArray());
        }

        /// <summary>The limit at a frequency (MHz), or null when the
        /// frequency is outside the line's span.</summary>
        public double? ValueAtMhz(double mhz)
        {
            if (mhz < _mhz[0] || mhz > _mhz[_mhz.Length - 1]) return null;
            for (int i = 1; i < _mhz.Length; i++)
            {
                if (mhz <= _mhz[i])
                {
                    if (_mhz[i] == _mhz[i - 1]) return _db[i - 1];
                    return _db[i - 1] + (Math.Log10(mhz) - _logMhz[i - 1]) * _slopePerLog[i - 1];
                }
            }
            return _db[_db.Length - 1];
        }

        /// <summary>Build a display polyline in dBV-PEAK (matching the main
        /// spectrum trace units) clipped to [minHz, maxHz].</summary>
        public void BuildDisplayCurveDbVPeak(double minHz, double maxHz, double correctionDb,
            out double[] outFreqHz, out double[] outDbVPeak)
        {
            double loMhz = Math.Max(_mhz[0], minHz / 1e6);
            double hiMhz = Math.Min(_mhz[_mhz.Length - 1], maxHz / 1e6);
            if (!(hiMhz > loMhz))
            {
                outFreqHz = new double[0];
                outDbVPeak = new double[0];
                return;
            }
            double offsetToDbV = -120.0 + EmcUnits.PeakToRmsDb - correctionDb;
            var fx = new List<double>(64);
            var fy = new List<double>(64);
            for (int seg = 1; seg < _mhz.Length; seg++)
            {
                double s0 = Math.Max(loMhz, _mhz[seg - 1]);
                double s1 = Math.Min(hiMhz, _mhz[seg]);
                if (s1 < s0) continue;
                if (_mhz[seg] == _mhz[seg - 1])
                {
                    // Preserve both endpoints of a vertical step in the plot.
                    double hz = _mhz[seg] * 1e6;
                    if (fx.Count == 0 || fx[fx.Count - 1] != hz)
                    {
                        fx.Add(hz);
                        fy.Add(_db[seg - 1] + offsetToDbV);
                    }
                    fx.Add(hz);
                    fy.Add(_db[seg] + offsetToDbV);
                    continue;
                }
                int steps = Math.Abs(_db[seg] - _db[seg - 1]) > 1e-6 ? 24 : 2;
                for (int k = 0; k < steps; k++)
                {
                    if (fx.Count > 0 && k == 0 && Math.Abs(fx[fx.Count - 1] - s0 * 1e6) < 1e-3) continue;
                    double t = steps == 1 ? 0.0 : (double)k / (steps - 1);
                    double mhz = s0 + (s1 - s0) * t;
                    double dbuv = _db[seg - 1] + (Math.Log10(mhz) - _logMhz[seg - 1]) * _slopePerLog[seg - 1];
                    fx.Add(mhz * 1e6);
                    fy.Add(dbuv + offsetToDbV);
                }
            }
            outFreqHz = fx.ToArray();
            outDbVPeak = fy.ToArray();
        }

        /// <summary>Judge a spectrum (frequencies in HZ, values in dB):
        /// every bin inside the line's span contributes a margin. Null
        /// when no bin falls inside the span.</summary>
        public LimitVerdict Evaluate(double[] frequenciesHz, double[] db)
        {
            return EvaluateCore(frequenciesHz, db, false, 0.0);
        }

        /// <summary>S14-01: judge a dBV-PEAK spectrum against the line's
        /// dBµV limits — zero extra array allocation.</summary>
        public LimitVerdict EvaluateDbuV(double[] frequenciesHz, double[] dbVPeak,
            double correctionDb)
        {
            return EvaluateCore(frequenciesHz, dbVPeak, true, correctionDb);
        }

        private LimitVerdict EvaluateCore(double[] frequenciesHz, double[] values,
            bool convertDbVPeak, double correctionDb)
        {
            if (frequenciesHz == null) throw new ArgumentNullException("frequenciesHz");
            if (values == null) throw new ArgumentNullException("values");
            if (frequenciesHz.Length != values.Length)
                throw new ArgumentException("Frequencies and values must be parallel.");
            LimitVerdict verdict = null;
            bool nonFinite = false;
            double startMhz = _mhz[0];
            double endMhz = _mhz[_mhz.Length - 1];
            int seg = 1;
            double prevMhz = double.NegativeInfinity;
            double dbvOffset = convertDbVPeak ? (120.0 - EmcUnits.PeakToRmsDb + correctionDb) : 0.0;

            for (int i = 0; i < frequenciesHz.Length; i++)
            {
                double mhz = frequenciesHz[i] / 1e6;
                if (mhz < startMhz || mhz > endMhz)
                {
                    prevMhz = mhz;
                    continue;
                }
                if (mhz >= prevMhz)
                {
                    while (seg < _mhz.Length - 1 && mhz > _mhz[seg]) seg++;
                }
                else
                {
                    seg = 1;
                    while (seg < _mhz.Length - 1 && mhz > _mhz[seg]) seg++;
                }
                prevMhz = mhz;

                double limit = _mhz[seg] == _mhz[seg - 1]
                    ? _db[seg - 1]
                    : _db[seg - 1] + (Math.Log10(mhz) - _logMhz[seg - 1]) * _slopePerLog[seg - 1];

                double raw = values[i];
                double v = convertDbVPeak ? (raw + dbvOffset) : raw;
                if (!(v >= -1e30 && v <= 1e30))
                {
                    nonFinite = true;
                    if (verdict == null)
                    {
                        verdict = new LimitVerdict();
                        verdict.WorstMarginDb = double.NaN;
                        verdict.WorstFrequencyHz = frequenciesHz[i];
                    }
                    if (verdict.FirstViolationHz == null)
                    {
                        verdict.FirstViolationHz = frequenciesHz[i];
                    }
                    continue;
                }
                double margin = limit - v;
                if (verdict == null || double.IsNaN(verdict.WorstMarginDb))
                {
                    if (verdict == null) verdict = new LimitVerdict();
                    verdict.WorstMarginDb = margin;
                    verdict.WorstFrequencyHz = frequenciesHz[i];
                }
                else if (margin < verdict.WorstMarginDb)
                {
                    verdict.WorstMarginDb = margin;
                    verdict.WorstFrequencyHz = frequenciesHz[i];
                }
                if (margin < 0 && verdict.FirstViolationHz == null)
                {
                    verdict.FirstViolationHz = frequenciesHz[i];
                }
            }
            if (verdict != null)
            {
                verdict.Pass = verdict.WorstMarginDb >= 0 && !nonFinite;
            }
            return verdict;
        }
    }

    /// <summary>The built-in EMC limit presets (R162, F3) — the CISPR 32
    /// Class B conducted-emission limits on mains ports, the standard
    /// pre-compliance tables.</summary>
    public static class EmcLimits
    {
        /// <summary>CISPR 32 Class B conducted, quasi-peak:
        /// 66 dBuV at 150 kHz falling log-linearly to 56 at 500 kHz,
        /// 56 to 5 MHz, 60 from 5 to 30 MHz.</summary>
        public static readonly LimitLine Cispr32ClassBConductedQp = LimitLine.Parse(
            "0.15 66\n0.5 56\n5 56\n5 60\n30 60");

        /// <summary>CISPR 32 Class B conducted, average: the same shape,
        /// 10 dB lower.</summary>
        public static readonly LimitLine Cispr32ClassBConductedAverage = LimitLine.Parse(
            "0.15 56\n0.5 46\n5 46\n5 50\n30 50");
    }

    /// <summary>The RF channel math (R162, F5): channel power, the 99%
    /// occupied bandwidth, and ACPR. The trace is dB per bin; linear
    /// POWERS (10^(db/10)) add, then dB returns.</summary>
    public static class ChannelMath
    {
        private static readonly double Ln10Over10 = Math.Log(10.0) / 10.0;

        /// <summary>Channel power in dB: 10*log10(sum of linear bin
        /// powers * binHz) — the bandwidth contributes 10*log10(binHz).
        /// An empty band is refused (nothing to integrate).</summary>
        public static double ChannelPowerDb(double[] db, double binHz)
        {
            if (db == null) throw new ArgumentNullException("db");
            return ChannelPowerDbRange(db, 0, db.Length, binHz);
        }

        public static double ChannelPowerDbRange(double[] db, int startIndex, int count, double binHz)
        {
            if (db == null) throw new ArgumentNullException("db");
            if (binHz <= 0) throw new ArgumentOutOfRangeException("binHz", "The bin width must be positive.");
            if (startIndex < 0 || count <= 0 || startIndex + count > db.Length)
                throw new ArgumentException("The channel is empty - no bins in the band.");
            double total = 0;
            int end = startIndex + count;
            for (int i = startIndex; i < end; i++) total += Math.Exp(db[i] * Ln10Over10);
            return 10.0 * Math.Log10(total * binHz);
        }

        /// <summary>The occupied bandwidth (Hz): the contiguous band
        /// holding `fraction` of the total power, found edge-inward —
        /// at most (1-fraction)/2 of the total is dropped from each
        /// side. A dead trace (zero total power) is refused.</summary>
        public static double OccupiedBandwidthHz(double[] db, double binHz, double fraction)
        {
            if (db == null) throw new ArgumentNullException("db");
            return OccupiedBandwidthHzRange(db, 0, db.Length, binHz, fraction);
        }

        public static double OccupiedBandwidthHzRange(double[] db, int startIndex, int count, double binHz, double fraction)
        {
            if (db == null) throw new ArgumentNullException("db");
            if (binHz <= 0) throw new ArgumentOutOfRangeException("binHz", "The bin width must be positive.");
            if (fraction <= 0 || fraction >= 1)
                throw new ArgumentOutOfRangeException("fraction", "The fraction must be in (0,1) - 0.99 is the regulation standard.");
            if (startIndex < 0 || count <= 0 || startIndex + count > db.Length)
                throw new ArgumentException("The trace is dead (zero total power) - no occupied bandwidth.");
            double total = 0;
            int end = startIndex + count;
            for (int i = startIndex; i < end; i++)
            {
                total += Math.Exp(db[i] * Ln10Over10);
            }
            if (total <= 0)
                throw new ArgumentException("The trace is dead (zero total power) - no occupied bandwidth.");
            double edgeAllowance = (1.0 - fraction) / 2.0 * total;
            int a = startIndex;
            double leftSum = 0.0;
            while (a < end - 1)
            {
                double next = leftSum + Math.Exp(db[a] * Ln10Over10);
                if (next > edgeAllowance) break;
                leftSum = next;
                a++;
            }
            int b = end - 1;
            double rightSum = 0.0;
            while (b > a)
            {
                double next = rightSum + Math.Exp(db[b] * Ln10Over10);
                if (next > edgeAllowance) break;
                rightSum = next;
                b--;
            }
            return (b - a + 1) * binHz;
        }

        /// <summary>The adjacent-channel power ratio in dB:
        /// 10*log10(adjacent power / main power) — negative for a
        /// well-behaved channel. The bin width cancels (a pure ratio).
        /// A main channel with zero power (deep underflow) is
        /// refused.</summary>
        public static double AcprDb(double[] mainDb, double[] adjacentDb)
        {
            if (mainDb == null) throw new ArgumentNullException("mainDb");
            if (adjacentDb == null) throw new ArgumentNullException("adjacentDb");
            return AcprDbRange(mainDb, 0, mainDb.Length, adjacentDb, 0, adjacentDb.Length);
        }

        public static double AcprDbRange(double[] mainDb, int mainStart, int mainCount,
            double[] adjacentDb, int adjStart, int adjCount)
        {
            if (mainDb == null) throw new ArgumentNullException("mainDb");
            if (adjacentDb == null) throw new ArgumentNullException("adjacentDb");
            double main = 0, adjacent = 0;
            int mainEnd = Math.Min(mainDb.Length, mainStart + mainCount);
            for (int i = Math.Max(0, mainStart); i < mainEnd; i++) main += Math.Exp(mainDb[i] * Ln10Over10);
            int adjEnd = Math.Min(adjacentDb.Length, adjStart + adjCount);
            for (int i = Math.Max(0, adjStart); i < adjEnd; i++) adjacent += Math.Exp(adjacentDb[i] * Ln10Over10);
            if (main <= 0)
                throw new ArgumentException("The main channel has zero power - no ratio.");
            return 10.0 * Math.Log10(adjacent / main);
        }
    }
}
