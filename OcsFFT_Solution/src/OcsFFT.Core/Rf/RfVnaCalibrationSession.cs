// =====================================================================
// ENF OcsFFT — Core / Rf / RfVnaCalibrationSession.cs
// ---------------------------------------------------------------------
// The open/short/load procedure as a state machine a window can drive:
// measure three standards, solve the error terms, verify the solve by
// re-measuring the standards through it, then measure the DUT.
//
// WHY A SESSION AND NOT A FUNCTION. The standards are measured at
// different times, by hand, with a connector changed between them. The
// user needs to see which steps are done, what the residual is after
// the solve, and what to do when the calibration is degenerate — none
// of which fits in a pure function. The state is explicit and every
// transition is checked, so the window cannot apply terms that were
// never solved.
//
// THE VERIFICATION IS THE POINT. After solving, the session feeds the
// standards' own measurements back through the correction. If the open
// does not come back as an open, the calibration is wrong and the
// session refuses to certify it (it can still be used, but it carries
// the warning). A VNA that lets you apply a bad calibration without
// telling you is worse than no calibration.
//
// THE STANDARD VALUES ARE THE USER'S. An open at 1 MHz and an open at
// 1 GHz are not the same reflector; a short has lead inductance; a load
// is only as good as its return loss. The session takes the Gamma each
// standard is believed to present, at each frequency, and never assumes
// +1/-1/0 unless asked to.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace Enf.OcsFFT.Core.Rf
{
    /// <summary>Which standard is being measured.</summary>
    public enum VnaCalStandard { None = 0, Open = 1, Short = 2, Load = 3 }

    /// <summary>What the session currently knows.</summary>
    public enum VnaCalState
    {
        /// <summary>No standards measured yet.</summary>
        Empty = 0,
        /// <summary>Some but not all three measured.</summary>
        Incomplete = 1,
        /// <summary>All three measured, terms solved.</summary>
        Solved = 2,
        /// <summary>Solved and a check standard the fit never saw confirms it.
        /// A 3-term calibration WITHOUT a check standard stays at Solved: it
        /// cannot certify itself.</summary>
        Verified = 3,
        /// <summary>Solved but the residual is too large to call it verified.</summary>
        SolvedButUnverified = 4
    }

    /// <summary>One measured standard: its assumed Gamma and what the VNA saw.</summary>
    public sealed class VnaMeasuredStandard
    {
        public VnaCalStandard Kind;
        public double FreqHz;
        public Complex AssumedGamma;
        public Complex Measured;
        /// <summary>Set by the caller from the user: was the standard's Gamma
        /// an ideal one (+1/-1/0) or a characterised one?</summary>
        public bool AssumedIdeal;
    }

    /// <summary>The result of solving and checking, for one frequency.</summary>
    public sealed class VnaCalPoint
    {
        public double FreqHz;
        public VnaOnePortErrorTerms Terms;
        /// <summary>The residual against a CHECK standard the solve never saw,
        /// in linear Gamma units. NaN when no check standard was measured. This
        /// is the only residual that means anything: the fit to the three
        /// solved standards is exact by construction.</summary>
        public double Residual;

        /// <summary>Explicit alias for <see cref="Residual"/>, named so a reader
        /// cannot mistake it for the meaningless self-fit.</summary>
        public double CheckStandardResidual;

        /// <summary>True when a check standard was measured at this frequency.</summary>
        public bool HasCheckStandard;

        /// <summary>Non-empty when the solved terms are physically impossible
        /// (|e11| >= 1, leakage above the signal path), which means the
        /// measurements were wrong.</summary>
        public string PlausibilityProblem = "";
        /// <summary>Directivity the calibration reports, relative to tracking.</summary>
        public double DirectivityDb;
        /// <summary>The model reproduces its standards to this tolerance; above
        /// it the calibration carries a warning.</summary>
        public bool IsAcceptable;
        /// <summary>Why it is not acceptable, when it is not.</summary>
        public string Warning = "";

        /// <summary>
        /// The uncertainty a calibrated point deserves: the residual is a
        /// direct estimate of the systematic error the model could not
        /// explain, so it is used as a Type B rectangular term (a/sqrt(3))
        /// rather than being dropped. This is the honest number to quote
        /// next to a calibrated S11.
        /// </summary>
        public RfMeasurementRecord ToUncertaintyRecord(string measurand, Complex calibrated)
        {
            var rec = new RfMeasurementRecord
            {
                Measurand = measurand,
                Unit = "linear",
                Value = calibrated.Magnitude
            };
            rec.Conditions.Instrument = "DAC/ADC VNA, 3-term OSL calibration";
            rec.Conditions.Notes = string.Format(CultureInfo.InvariantCulture,
                "f = {0:G6} Hz; directivity {1:F1} dB; calibration residual {2:G3}",
                FreqHz, DirectivityDb, Residual);
            // Only a CHECK-standard residual is evidence of error; the self-fit
            // residual of a 3-term model is zero by construction and is not
            // quoted as if it were an accuracy figure.
            if (HasCheckStandard && CheckStandardResidual > 0.0)
            {
                rec.Terms.Add(UncertaintyTerm.FromRectangular(
                    "check-standard miss (systematic)", CheckStandardResidual, "linear",
                    "the calibration predicted this much error on a reflector it never saw"));
            }
            else
            {
                rec.Conditions.Notes += "; uncertainty not quantified: no check standard was measured";
            }
            return rec;
        }
    }

    /// <summary>
    /// The open/short/load session. One instance per sweep; it accumulates
    /// standard measurements across frequencies and solves per point.
    /// </summary>
    /// <summary>Same-frequency rule shared by both calibration classes in this
    /// file: relative agreement to 1e-9 of the larger magnitude. One rule, one
    /// implementation — a re-measured standard and the frequency index must
    /// agree on which pairs are "the same point", or a re-check could land
    /// beside its own stale reading.</summary>
    internal static class RfFrequencyMatch
    {
        public static bool Same(double a, double b)
        {
            double scale = Math.Max(Math.Abs(a), Math.Abs(b));
            return scale <= 0.0 || Math.Abs(a - b) <= 1e-9 * scale;
        }
    }

    public sealed class RfVnaCalibrationSession
    {
        private readonly Dictionary<VnaCalStandard, List<VnaMeasuredStandard>> _standards
            = new Dictionary<VnaCalStandard, List<VnaMeasuredStandard>>();
        private readonly Dictionary<VnaCalStandard, int> _counts
            = new Dictionary<VnaCalStandard, int>();
        private List<VnaCalPoint> _points = new List<VnaCalPoint>();
        private bool _solved;
        private readonly List<VnaMeasuredStandard> _checks = new List<VnaMeasuredStandard>();

        /// <summary>Residual above which the calibration is reported but not
        /// certified. 0.02 linear is ~2 % of a reflection coefficient: large
        /// enough to matter, small enough that a good bench clears it.</summary>
        public double AcceptableResidual = 0.02;

        /// <summary>True when all three standards have been measured at least once.</summary>
        public bool HasAllStandards
        {
            get
            {
                return Count(VnaCalStandard.Open) > 0
                    && Count(VnaCalStandard.Short) > 0
                    && Count(VnaCalStandard.Load) > 0;
            }
        }

        public int Count(VnaCalStandard kind)
        {
            int c;
            return _counts.TryGetValue(kind, out c) ? c : 0;
        }

        public VnaCalState State
        {
            get
            {
                if (Count(VnaCalStandard.Open) == 0 && Count(VnaCalStandard.Short) == 0 && Count(VnaCalStandard.Load) == 0)
                    return VnaCalState.Empty;
                if (!HasAllStandards) return VnaCalState.Incomplete;
                // Measured but not yet solved is its own state: the previous
                // version reported "Solved" here, before any solve had run.
                if (!_solved) return VnaCalState.Incomplete;
                bool anyWarning = false, anyCheck = false;
                for (int i = 0; i < _points.Count; i++)
                {
                    if (!_points[i].IsAcceptable) anyWarning = true;
                    if (_points[i].HasCheckStandard) anyCheck = true;
                }
                if (anyWarning) return VnaCalState.SolvedButUnverified;
                return anyCheck ? VnaCalState.Verified : VnaCalState.Solved;
            }
        }

        /// <summary>True once <see cref="Solve"/> has succeeded at least once
        /// and no new standard has been added since.</summary>
        public bool IsSolved { get { return _solved; } }

        /// <summary>The solved points, empty until <see cref="Solve"/> succeeds.</summary>
        public List<VnaCalPoint> Points { get { return _points; } }

        /// <summary>
        /// Record one standard measurement. The assumed Gamma is the user's
        /// statement of what that standard is; passing Complex.One for every
        /// frequency is allowed but the record is marked "ideal" so a report
        /// can say the calibration rested on that assumption.
        /// </summary>
        public void AddStandard(VnaCalStandard kind, double freqHz, Complex assumedGamma, Complex measured, bool assumedIdeal)
        {
            if (kind == VnaCalStandard.None)
                throw new ArgumentException("A standard measurement must name which standard it is.");
            if (!(freqHz > 0.0) || double.IsNaN(freqHz) || double.IsInfinity(freqHz))
                throw new ArgumentException("The frequency must be positive and finite.");
            if (double.IsNaN(measured.Real) || double.IsNaN(measured.Imaginary))
                throw new ArgumentException("The measured reflection is not finite.");

            List<VnaMeasuredStandard> list;
            if (!_standards.TryGetValue(kind, out list))
            {
                list = new List<VnaMeasuredStandard>();
                _standards[kind] = list;
            }
            list.Add(new VnaMeasuredStandard
            {
                Kind = kind,
                FreqHz = freqHz,
                AssumedGamma = assumedGamma,
                Measured = measured,
                AssumedIdeal = assumedIdeal
            });
            _counts[kind] = list.Count;
            // Any new measurement invalidates a previous solve: the terms no
            // longer describe the data in the session.
            _points = new List<VnaCalPoint>();
            _solved = false;
        }

        /// <summary>
        /// Record a CHECK standard: a fourth reflector whose Gamma is known and
        /// which is deliberately NOT used in the solve. Its residual is the only
        /// evidence that the calibration is right, because a 3-term fit to three
        /// standards is exact by construction and always residual-free.
        /// </summary>
        public void AddCheckStandard(double freqHz, Complex assumedGamma, Complex measured)
        {
            if (!(freqHz > 0.0) || double.IsNaN(freqHz) || double.IsInfinity(freqHz))
                throw new ArgumentException("The frequency must be positive and finite.");
            // RF-02 (the RF audit): re-measuring a check REPLACES the earlier
            // reading at the same frequency — keeping both let the older one
            // win silently (the nearest-match scan kept the first-best), so a
            // bad-then-good re-check stayed invisible.
            for (int i = _checks.Count - 1; i >= 0; i--)
                if (RfFrequencyMatch.Same(_checks[i].FreqHz, freqHz)) _checks.RemoveAt(i);
            _checks.Add(new VnaMeasuredStandard
            {
                Kind = VnaCalStandard.None,
                FreqHz = freqHz,
                AssumedGamma = assumedGamma,
                Measured = measured
            });
            // RF-02: a new check invalidates the previous solve's verdicts —
            // the stored points were judged WITHOUT this reflector. Force a
            // re-solve so the verdict can never look current while it is stale.
            _points = new List<VnaCalPoint>();
            _solved = false;
        }

        public int CheckStandardCount { get { return _checks.Count; } }

        /// <summary>
        /// Install terms that came from a saved profile.
        ///
        /// These were solved earlier, by this code or by an earlier run of it, so
        /// there is nothing to re-solve — but they are still checked: a profile
        /// written by a different build, or one whose numbers no longer make
        /// physical sense, must not be applied just because it loaded. Each point
        /// goes through the same plausibility test the solver uses.
        /// </summary>
        public void RestorePoints(VnaCalibrationProfile profile)
        {
            if (profile == null) throw new ArgumentNullException("profile");
            _points = new List<VnaCalPoint>();
            _solved = false;
            for (int i = 0; i < profile.Points.Count; i++)
            {
                VnaProfilePoint sp = profile.Points[i];
                var terms = new VnaOnePortErrorTerms
                {
                    Directivity = sp.Directivity,
                    SourceMatch = sp.SourceMatch,
                    Tracking = sp.Tracking
                };
                string problem = VnaErrorModel.PlausibilityProblem(terms);
                var pt = new VnaCalPoint
                {
                    FreqHz = sp.FreqHz,
                    Terms = terms,
                    Residual = sp.HasCheck ? sp.CheckResidual : double.NaN,
                    CheckStandardResidual = sp.HasCheck ? sp.CheckResidual : double.NaN,
                    HasCheckStandard = sp.HasCheck,
                    PlausibilityProblem = problem,
                    DirectivityDb = terms.DirectivityDb,
                    IsAcceptable = problem.Length == 0
                        && (!sp.HasCheck || double.IsNaN(sp.CheckResidual) || sp.CheckResidual <= AcceptableResidual)
                };
                if (!pt.IsAcceptable)
                    pt.Warning = problem.Length > 0
                        ? "loaded terms are physically impossible at " + FormatHz(sp.FreqHz) + " Hz: " + problem
                        : "the loaded profile's check standard missed by " + sp.CheckResidual.ToString("G3", CultureInfo.InvariantCulture);
                _points.Add(pt);
            }
            _solved = _points.Count > 0;
        }

        /// <summary>Forget everything (the user reconnected the standards).</summary>
        public void Reset()
        {
            _standards.Clear();
            _counts.Clear();
            _checks.Clear();
            _points = new List<VnaCalPoint>();
            _solved = false;
        }

        /// <summary>
        /// Solve at every frequency where all three standards were measured.
        /// Frequencies without all three are skipped and reported, never
        /// interpolated: an error term at a frequency nobody measured is a
        /// guess, and a guessed error term corrupts a real measurement.
        /// </summary>
        public VnaSolveReport Solve()
        {
            var report = new VnaSolveReport();
            if (!HasAllStandards)
            {
                report.Summary = "Not all three standards have been measured, so nothing was solved.";
                return report;
            }
            var freqs = new List<double>();
            var open = _standards[VnaCalStandard.Open];
            for (int i = 0; i < open.Count; i++) freqs.Add(open[i].FreqHz);
            freqs.Sort();

            _points = new List<VnaCalPoint>();
            for (int i = 0; i < freqs.Count; i++)
            {
                double f = freqs[i];
                VnaMeasuredStandard o = FindNearest(VnaCalStandard.Open, f);
                VnaMeasuredStandard s = FindNearest(VnaCalStandard.Short, f);
                VnaMeasuredStandard l = FindNearest(VnaCalStandard.Load, f);
                if (o == null || s == null || l == null)
                {
                    report.Skipped.Add(FormatHz(f) + " Hz: a standard is missing at this frequency");
                    continue;
                }
                if (!RfFrequencyMatch.Same(o.FreqHz, f) || !RfFrequencyMatch.Same(s.FreqHz, f) || !RfFrequencyMatch.Same(l.FreqHz, f))
                {
                    report.Skipped.Add(FormatHz(f) + " Hz: the standards were measured at different frequencies");
                    continue;
                }
                try
                {
                    VnaOnePortErrorTerms terms = VnaErrorModel.SolveOnePort(
                        VnaStandard.Open("open", o.AssumedGamma), o.Measured,
                        VnaStandard.Short("short", s.AssumedGamma), s.Measured,
                        VnaStandard.Load("load", l.AssumedGamma), l.Measured);

                    // A 3-term fit to its own three standards is exact by
                    // construction, so that residual is not evidence of anything.
                    // What CAN fail: a check standard the model never saw, and
                    // the physical plausibility of the terms themselves.
                    string plausible = VnaErrorModel.PlausibilityProblem(terms);
                    double checkResidual = double.NaN;
                    VnaMeasuredStandard check = FindNearestCheck(f);
                    if (check != null && RfFrequencyMatch.Same(check.FreqHz, f))
                        checkResidual = VnaErrorModel.CheckStandardResidual(terms, check.AssumedGamma, check.Measured);

                    bool hasCheck = !double.IsNaN(checkResidual);
                    double judged = hasCheck ? checkResidual : double.NaN;
                    var pt = new VnaCalPoint
                    {
                        FreqHz = f,
                        Terms = terms,
                        Residual = judged,
                        CheckStandardResidual = checkResidual,
                        HasCheckStandard = hasCheck,
                        PlausibilityProblem = plausible,
                        DirectivityDb = terms.DirectivityDb,
                        IsAcceptable = plausible.Length == 0 && (!hasCheck || checkResidual <= AcceptableResidual)
                    };
                    if (!pt.IsAcceptable)
                    {
                        if (plausible.Length > 0)
                            pt.Warning = FormatHz(f) + " Hz: " + plausible
                                + ". The 3-term model forces a fit to three standards, so a physically "
                                + "impossible result means the measurements were wrong, not that the fit failed.";
                        else
                            pt.Warning = string.Format(CultureInfo.InvariantCulture,
                                "{0:G6} Hz: the check standard misses by {1:G3} (limit {2:G3}), so the "
                                + "calibration does not predict a reflector it never saw. The terms are "
                                + "available but are not certified.", f, checkResidual, AcceptableResidual);
                    }
                    _points.Add(pt);
                }
                catch (VnaCalibrationException ex)
                {
                    report.Skipped.Add(FormatHz(f) + " Hz: " + ex.Message);
                }
            }

            _solved = _points.Count > 0;
            int verified = 0, withCheck = 0;
            double worst = 0.0;
            for (int i = 0; i < _points.Count; i++)
            {
                if (_points[i].IsAcceptable) verified++;
                if (_points[i].HasCheckStandard)
                {
                    withCheck++;
                    if (_points[i].CheckStandardResidual > worst) worst = _points[i].CheckStandardResidual;
                }
            }
            report.Points = _points;
            report.WorstResidual = worst;
            report.VerifiedPoints = verified;
            report.PointsWithCheckStandard = withCheck;
            report.State = State;
            report.Summary = string.Format(CultureInfo.InvariantCulture,
                "{0} frequency point(s) solved, {1} certified; {2} point(s) skipped. "
                + "{3}",
                _points.Count, verified, report.Skipped.Count,
                withCheck == 0
                    ? "NO CHECK STANDARD was measured: the terms fit their three standards exactly "
                      + "(a 3-term model has no freedom left to fail), so this calibration is "
                      + "believed only insofar as the connectors, the standards' assumed values and "
                      + "the directivity reading are themselves believed. Measure a fourth reflector "
                      + "to certify it."
                    : State == VnaCalState.Solved
                        ? string.Format(CultureInfo.InvariantCulture,
                            "A check standard was measured at {0} point(s) and the worst miss is {1:G3} "
                            + "(limit {2:G3}): the calibration predicts a reflector it never saw.",
                            withCheck, worst, AcceptableResidual)
                        : string.Format(CultureInfo.InvariantCulture,
                            "The calibration FAILED its check: worst miss {0:G3} against a {1:G3} limit. "
                            + "Applying it will produce numbers that look calibrated and are not.",
                            worst, AcceptableResidual));
            return report;
        }

        /// <summary>
        /// Correct a DUT measurement with the solved terms at the nearest
        /// calibrated frequency. Throws when there is no calibration, or when
        /// the nearest calibrated point is further than
        /// <paramref name="maxDistanceHz"/> away — correcting a measurement
        /// with error terms from another frequency is interpolation of a
        /// systematic error, and it must be the caller's explicit choice.
        /// </summary>
        public VnaCalPoint ApplyAt(double freqHz, Complex measuredDut, double maxDistanceHz,
            out Complex calibrated)
        {
            calibrated = Complex.Zero;
            if (_points.Count == 0)
                throw new VnaCalibrationException(
                    "No calibration has been solved yet; measure open, short and load first.");
            VnaCalPoint best = null;
            double bestD = double.MaxValue;
            for (int i = 0; i < _points.Count; i++)
            {
                double d = Math.Abs(_points[i].FreqHz - freqHz);
                if (d < bestD) { bestD = d; best = _points[i]; }
            }
            if (best == null)
                throw new VnaCalibrationException("No calibration point is available.");
            if (bestD > maxDistanceHz)
                throw new VnaCalibrationException(string.Format(CultureInfo.InvariantCulture,
                    "The nearest calibrated frequency is {0:G6} Hz away from {1:G6} Hz, which exceeds the "
                    + "{2:G6} Hz limit. Measure the standards at this frequency, or raise the limit knowingly.",
                    bestD, freqHz, maxDistanceHz));
            // RF-01 (the RF audit): a point can carry terms the plausibility
            // gate refused — physically impossible error coefficients fitted
            // to three standards (the fit always succeeds; the numbers are
            // the lie). Applying those prints numbers that look calibrated
            // and are not. Note the distinction: a plausible point whose
            // CHECK standard missed is returned and labelled FAILED by the
            // callers — that is a certification verdict, not an impossible
            // box, and erasing it from the drawing would hide the failure
            // the labels exist to show.
            if (best.PlausibilityProblem != null && best.PlausibilityProblem.Length > 0)
                throw new VnaCalibrationException(string.Format(CultureInfo.InvariantCulture,
                    "The calibration at {0:G6} Hz fitted physically impossible terms: {1} "
                    + "Measure the standards again and re-solve before correcting with this box.",
                    best.FreqHz, best.PlausibilityProblem));
            calibrated = VnaErrorModel.ApplyOnePort(best.Terms, measuredDut);
            return best;
        }

        private VnaMeasuredStandard FindNearest(VnaCalStandard kind, double freqHz)
        {
            List<VnaMeasuredStandard> list;
            if (!_standards.TryGetValue(kind, out list) || list.Count == 0) return null;
            VnaMeasuredStandard best = null;
            double bestD = double.MaxValue;
            for (int i = 0; i < list.Count; i++)
            {
                double d = Math.Abs(list[i].FreqHz - freqHz);
                if (d < bestD) { bestD = d; best = list[i]; }
            }
            return best;
        }

        private VnaMeasuredStandard FindNearestCheck(double freqHz)
        {
            VnaMeasuredStandard best = null;
            double bestD = double.MaxValue;
            for (int i = 0; i < _checks.Count; i++)
            {
                double d = Math.Abs(_checks[i].FreqHz - freqHz);
                if (d < bestD) { bestD = d; best = _checks[i]; }
            }
            return best;
        }


        private static string FormatHz(double hz)
        {
            return hz.ToString("G6", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// The transmission calibration: isolation and thru, plus the check that
    /// makes it meaningful.
    ///
    /// WHAT A THRU MEASURES. If you connect a thru and the VNA reads 0.97 at
    /// -8 degrees, that is not "the VNA's tracking is 0.97 at -8". It is the
    /// tracking TIMES the thru's own transmission, and the thru is a piece of
    /// coax with loss and a length. Treating the thru as ideal folds its loss
    /// into the correction and makes every DUT look better than it is — the
    /// classic way a lossy test cable "improves" an insertion loss spec.
    ///
    /// So the caller states the thru's transmission, and the session keeps it.
    /// The default of 1 is offered and named as an assumption.
    ///
    /// THE CHECK. An attenuation standard (a known pad) or a second thru of
    /// known loss, measured but NOT used in the solve, is what proves the
    /// transmission correction. Same principle as the reflection check: a fit
    /// to its own data cannot fail.
    /// </summary>
    public sealed class RfVnaTransmissionCalibration
    {
        private readonly List<double> _freqs = new List<double>();
        private readonly List<Complex> _iso = new List<Complex>();
        private readonly List<Complex> _thru = new List<Complex>();
        private readonly List<Complex> _thruTrue = new List<Complex>();
        private readonly List<double> _checkFreq = new List<double>();
        private readonly List<Complex> _checkTrue = new List<Complex>();
        private readonly List<Complex> _checkMeasured = new List<Complex>();
        private List<VnaTwoPortErrorTerms> _terms = new List<VnaTwoPortErrorTerms>();
        private bool _solved;

        /// <summary>Residual above which the attenuation check fails.</summary>
        public double AcceptableResidual = 0.02;

        /// <summary>The verdict of the LAST Solve on the check standards:
        /// true = every measured check passed, false = at least one failed,
        /// null = no check has been measured, or the registered data changed
        /// since the last solve (the verdict is stale until re-solved).
        /// The UI/labels read THIS — never the bare CheckCount, which says a
        /// pad exists, not that the correction predicts it.</summary>
        public bool? LastCheckCertified { get; private set; }

        public bool IsSolved { get { return _solved; } }
        public int PointCount { get { return _freqs.Count; } }
        public int CheckCount { get { return _checkFreq.Count; } }

        /// <summary>Frequencies at which the thru was actually solved (the same
        /// skip rule TermsAt applies). Used to bound how far a measurement may
        /// sit from the calibration grid.</summary>
        public List<double> SolvedFrequencies
        {
            get
            {
                var list = new List<double>();
                for (int i = 0; i < _freqs.Count; i++)
                {
                    if (_thru[i] == Complex.Zero || _thruTrue[i].Magnitude < 1e-12) continue;
                    list.Add(_freqs[i]);
                }
                return list;
            }
        }

        /// <summary>Record the isolation measurement (ports terminated).</summary>
        public void AddIsolation(double freqHz, Complex measured21)
        {
            // Kept in step with the thru list: an isolation with no thru at the
            // same frequency cannot form a tracking term.
            int i = IndexOf(freqHz);
            if (i < 0)
            {
                _freqs.Add(freqHz);
                _iso.Add(measured21);
                _thru.Add(Complex.Zero);
                _thruTrue.Add(Complex.One);
            }
            else _iso[i] = measured21;
            _solved = false;
            LastCheckCertified = null;
        }

        /// <summary>Record the thru measurement, and what that thru really is.</summary>
        public void AddThru(double freqHz, Complex measured21, Complex thruTrueTransmission)
        {
            int i = IndexOf(freqHz);
            if (i < 0)
            {
                _freqs.Add(freqHz);
                _iso.Add(Complex.Zero);
                _thru.Add(measured21);
                _thruTrue.Add(thruTrueTransmission);
            }
            else
            {
                _thru[i] = measured21;
                _thruTrue[i] = thruTrueTransmission;
            }
            _solved = false;
            LastCheckCertified = null;
        }

        /// <summary>Record a known attenuator or thru measured but not used in the solve.</summary>
        public void AddCheck(double freqHz, Complex trueTransmission, Complex measured21)
        {
            // RF-03 (the RF audit): re-measuring a check REPLACES the earlier
            // reading at the same frequency — the old reading must not survive
            // invisibly and win the nearest-match race.
            for (int i = _checkFreq.Count - 1; i >= 0; i--)
                if (RfFrequencyMatch.Same(_checkFreq[i], freqHz))
                {
                    _checkFreq.RemoveAt(i);
                    _checkTrue.RemoveAt(i);
                    _checkMeasured.RemoveAt(i);
                }
            _checkFreq.Add(freqHz);
            _checkTrue.Add(trueTransmission);
            _checkMeasured.Add(measured21);
            // RF-03: the verdict from any previous solve did not see THIS pad,
            // so it is stale until Solve runs again.
            LastCheckCertified = null;
        }

        public void Reset()
        {
            _freqs.Clear(); _iso.Clear(); _thru.Clear(); _thruTrue.Clear();
            _checkFreq.Clear(); _checkTrue.Clear(); _checkMeasured.Clear();
            _terms = new List<VnaTwoPortErrorTerms>();
            _solved = false;
            LastCheckCertified = null;
        }

        /// <summary>Solve tracking at every frequency that has both isolation and thru.</summary>
        public VnaTransmissionSolveReport Solve()
        {
            var report = new VnaTransmissionSolveReport();
            _terms = new List<VnaTwoPortErrorTerms>();
            for (int i = 0; i < _freqs.Count; i++)
            {
                if (_thru[i] == Complex.Zero)
                {
                    report.Skipped.Add(FormatHz(_freqs[i]) + " Hz: no thru was measured");
                    continue;
                }
                if (_thruTrue[i].Magnitude < 1e-12)
                {
                    report.Skipped.Add(FormatHz(_freqs[i]) + " Hz: the stated thru transmission is zero");
                    continue;
                }
                _terms.Add(VnaErrorModel.SolveTransmission(_thru[i], _thru[i],
                    VnaStandard.Thru("thru", _thruTrue[i]), _iso[i], _iso[i]));
            }
            _solved = _terms.Count > 0;   // one solved frequency is enough to correct with; a two-port calibration has no global "certified" state, that is IsCertified on the report

            // Check points: the model has no freedom here.
            double worst = 0.0;
            int checks = 0;
            for (int i = 0; i < _checkFreq.Count; i++)
            {
                // RF-03: a check only certifies the frequency it was measured
                // at — pulling the nearest term from another frequency and
                // calling the result "checked" was the reported bug.
                VnaTwoPortErrorTerms t = TermAtExactFrequency(_checkFreq[i]);
                if (t == null)
                {
                    report.Skipped.Add(FormatHz(_checkFreq[i]) + " Hz: check standard has no cal point at this frequency");
                    continue;
                }
                Complex corrected = VnaErrorModel.ApplyTransmissionForward(t, _checkMeasured[i]);
                double err = (corrected - _checkTrue[i]).Magnitude;
                if (err > worst) worst = err;
                checks++;
                report.CheckPoints.Add(string.Format(CultureInfo.InvariantCulture,
                    "{0:G6} Hz: known {1:G4} -> corrected {2:G4}, miss {3:G3}{4}",
                    _checkFreq[i], _checkTrue[i], corrected, err,
                    err > AcceptableResidual ? "  [FAILED]" : ""));
            }
            report.WorstCheckResidual = worst;
            report.CheckCount = checks;
            report.IsCertified = checks > 0 && worst <= AcceptableResidual;
            // Persist the verdict for the labels (see LastCheckCertified).
            LastCheckCertified = checks > 0 ? report.IsCertified : (bool?)null;
            report.Summary = string.Format(CultureInfo.InvariantCulture,
                "{0} frequency point(s) calibrated; {1} check point(s), worst miss {2:G3} (limit {3:G3}). {4}",
                _terms.Count, checks, worst, AcceptableResidual,
                checks == 0
                    ? "NO ATTENUATION CHECK was measured, so the transmission correction is "
                      + "believed only as far as the thru's stated transmission is believed. "
                      + "Measure a known pad to certify it."
                    : report.IsCertified
                        ? "The correction predicts attenuation it never saw."
                        : "The correction FAILED its attenuation check — do not quote the corrected S21 as certified.");
            return report;
        }

        /// <summary>Correct a measured S21 at, or near, a calibrated frequency.</summary>
        public VnaTwoPortErrorTerms TermsAt(double freqHz)
        {
            return TermsAt(freqHz, double.MaxValue);
        }

        /// <summary>Correct a measured S21, refusing frequencies further than
        /// <paramref name="maxDistanceHz"/> from the nearest calibrated point —
        /// the same rule the reflection path enforces. The unbounded overload
        /// above exists for diagnostic dumps and stays unbounded.</summary>
        public VnaTwoPortErrorTerms TermsAt(double freqHz, double maxDistanceHz)
        {
            if (_terms.Count == 0) return null;
            if (!(maxDistanceHz >= 0.0) || double.IsNaN(maxDistanceHz))
                throw new ArgumentOutOfRangeException("maxDistanceHz", "The maximum distance must be a non-negative number (or infinity).");
            // _terms follows _freqs order but only for solved points; rebuild by
            // looking up the nearest solved frequency.
            VnaTwoPortErrorTerms best = null;
            double bestD = double.MaxValue;
            int k = 0;
            for (int i = 0; i < _freqs.Count; i++)
            {
                if (_thru[i] == Complex.Zero || _thruTrue[i].Magnitude < 1e-12) continue;
                if (k >= _terms.Count) break;
                double d = Math.Abs(_freqs[i] - freqHz);
                if (d < bestD) { bestD = d; best = _terms[k]; }
                k++;
            }
            if (best == null) return null;
            if (bestD > maxDistanceHz) return null;
            return best;
        }

        /// <summary>The term solved at exactly this frequency (same relative
        /// tolerance as the standards index), or null — the check standard may
        /// only certify the frequency it was measured at.</summary>
        private VnaTwoPortErrorTerms TermAtExactFrequency(double freqHz)
        {
            int k = 0;
            for (int i = 0; i < _freqs.Count; i++)
            {
                if (_thru[i] == Complex.Zero || _thruTrue[i].Magnitude < 1e-12) continue;
                if (k >= _terms.Count) break;
                if (RfFrequencyMatch.Same(_freqs[i], freqHz)) return _terms[k];
                k++;
            }
            return null;
        }


        private int IndexOf(double freqHz)
        {
            for (int i = 0; i < _freqs.Count; i++)
            {
                double scale = Math.Max(Math.Abs(_freqs[i]), Math.Abs(freqHz));
                if (scale <= 0.0 || Math.Abs(_freqs[i] - freqHz) <= 1e-9 * scale) return i;
            }
            return -1;
        }

        private static string FormatHz(double hz)
        {
            return hz.ToString("G6", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>What a transmission solve produced.</summary>
    public sealed class VnaTransmissionSolveReport
    {
        public List<string> Skipped = new List<string>();
        public List<string> CheckPoints = new List<string>();
        public double WorstCheckResidual;
        public int CheckCount;
        public bool IsCertified;
        public string Summary = "";
    }

    /// <summary>What a solve produced, including what it could not do.</summary>
    public sealed class VnaSolveReport
    {
        public List<VnaCalPoint> Points = new List<VnaCalPoint>();
        public List<string> Skipped = new List<string>();
        /// <summary>Worst CHECK-standard residual. Zero when no check standard
        /// was measured — which means "not checked", not "perfect".</summary>
        public double WorstResidual;
        public int VerifiedPoints;
        public int PointsWithCheckStandard;
        public VnaCalState State;
        public string Summary = "";
    }
}
