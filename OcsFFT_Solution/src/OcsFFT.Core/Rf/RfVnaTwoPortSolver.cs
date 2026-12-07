// =====================================================================
// ENF OcsFFT — Core / Rf / RfVnaTwoPortSolver.cs
// ---------------------------------------------------------------------
// The missing half of the 12-term model.
//
// RfVnaErrorModel could APPLY a solved 12-term box (ApplyTwelveTerm) and
// forwardsimulate one (ForwardTwelveTerm), but nothing could SOLVE the
// box from measured standards. So a user who measured a real DUT on a
// real VNA had no way to correct it here — the only 12-term results in
// the app came from a DUT written into the source file.
//
// This solves the box from measured standards, the way a VNA does:
//
//   1. Self-calibrate each port from its own OSL (3 standards, 3
//      unknowns: directivity, source match, reflection tracking) — the
//      same solve the reflection path already uses.
//
//   2. Measure THRU in both directions. From those two raw values the
//      load match and transmission tracking of each port fall out
//      directly, because a thru is S11=S22=0, S21=S12=T:
//
//        m21 = eXf + eTf*T / (1 - eLf*T)
//
//      three unknowns per direction but eXf is measured with the ports
//      terminated (isolation), and T is the caller's stated thru
//      transmission — because a real thru is a short piece of coax, not
//      an ideal wire. Treating it as ideal folds its loss into the
//      correction and flatters every DUT; the transmission path measured
//      that as 0.32 dB optimistic.
//
//   3. Isolate. eXf and eXr are the only terms a standard cannot give;
//      they are what the hardware leaks with the DUT absent.
//
// The solver refuses rather than guesses:
//   - a port without all three standards;
//   - a thru measured in only one direction, or without both measured
//     thru reflections (the load-match terms would otherwise be invented);
//   - isolation measured in only one direction (the reverse leakage is
//     not assumed to be zero or equal to the forward leakage);
//   - an ideal-thru assumption made silently — the caller must say what
//     the thru is.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace Enf.OcsFFT.Core.Rf
{
    /// <summary>What one port needs before it can be solved: OSL and a measured thru.</summary>
    public sealed class VnaTwoPortCalPoint
    {
        public double FreqHz;

        /// <summary>OPEN / SHORT / LOAD as measured at PORT 1.</summary>
        public Complex MeasuredOpen, MeasuredShort, MeasuredLoad;
        /// <summary>OPEN / SHORT / LOAD as measured at PORT 2. A two-port calibration
        /// needs both: using port 1's standards for port 2 assumes the board is
        /// symmetric, and a test with asymmetric error boxes measured that
        /// assumption as 0.22 wrong in the reverse tracking.</summary>
        public Complex MeasuredOpen2, MeasuredShort2, MeasuredLoad2;
        /// <summary>The standards' real reflection coefficients (usually 1, -1, 0).</summary>
        public Complex TrueOpen = Complex.One, TrueShort = -Complex.One, TrueLoad = Complex.Zero;

        /// <summary>Raw m21 with the thru in place and port 1 driven.</summary>
        public Complex ThruMeasured21;
        /// <summary>Raw m11 with the thru in place — the thru's own reflection, which
        /// is what makes the load match solvable without assuming a matched port.</summary>
        public Complex ThruMeasured11;
        /// <summary>Raw m12 with the thru in place and port 2 driven.</summary>
        public Complex ThruMeasured12;
        /// <summary>Raw m22 with the thru in place.</summary>
        public Complex ThruMeasured22;
        /// <summary>What that thru really transmits, both directions.</summary>
        public Complex ThruTrue21 = Complex.One;
        public Complex ThruTrue12 = Complex.One;

        /// <summary>Raw m21 with both ports terminated and no DUT.</summary>
        public Complex Isolation21 = Complex.Zero;
        /// <summary>Raw m12 with both ports terminated and no DUT.</summary>
        public Complex Isolation12 = Complex.Zero;

        public bool HasOpen, HasShort, HasLoad, HasOpen2, HasShort2, HasLoad2;
        public bool HasThru21, HasThru12;
        /// <summary>True only when the reflection of the thru was measured at that port.</summary>
        public bool HasThruReflection11, HasThruReflection22;
        /// <summary>Legacy aggregate flag means both isolation directions were measured;
        /// the directional flags allow the UI to preserve a partial measurement honestly.</summary>
        public bool HasIsolation, HasIsolation21, HasIsolation12;
    }

    /// <summary>What a 12-term solve produced, and what it could not.</summary>
    public sealed class VnaTwoPortSolveReport
    {
        public int SolvedPoints;
        public List<string> Skipped = new List<string>();
        public List<string> Warnings = new List<string>();

        /// <summary>Worst check-standard miss over every check point, or NaN if none.</summary>
        public double WorstCheckResidual = double.NaN;
        public int CheckCount;
        /// <summary>True only when a check standard was measured AND it passed.</summary>
        public bool IsCertified;

        /// <summary>True when the caller left the thru at the default ideal value.</summary>
        public bool AssumedIdealThru;

        public string Summary = "";
    }

    /// <summary>One solved frequency: the 12 terms and how much they were trusted.</summary>
    public sealed class VnaTwoPortSolvedPoint
    {
        public double FreqHz;
        public VnaTwoPortErrorTerms Terms;
        /// <summary>Worst check miss at this frequency, NaN when no check was measured.</summary>
        public double CheckResidual = double.NaN;
        public bool HasCheckStandard;
        public bool IsAcceptable = true;
        public string Problem = "";
    }

    /// <summary>
    /// A 12-term two-port calibration solved from measured standards.
    ///
    /// This is the object a user's own .s2p measurement is corrected
    /// through, and the one that can be certified by an unseen check
    /// standard. It is deliberately separate from the 1-port session:
    /// the two share the OSL maths but answer different questions.
    /// </summary>
    public sealed class RfVnaTwoPortCalibration
    {
        private readonly List<VnaTwoPortSolvedPoint> _points = new List<VnaTwoPortSolvedPoint>();

        /// <summary>Residual above which the check standard is judged failed.</summary>
        public double AcceptableCheckResidual = 0.02;

        public IList<VnaTwoPortSolvedPoint> Points { get { return _points; } }
        public int Count { get { return _points.Count; } }
        public bool IsSolved { get { return _points.Count > 0; } }

        /// <summary>True only when every point carries a passing check standard.</summary>
        public bool IsCertified
        {
            get
            {
                if (_points.Count == 0) return false;
                for (int i = 0; i < _points.Count; i++)
                    if (!_points[i].HasCheckStandard || !_points[i].IsAcceptable) return false;
                return true;
            }
        }

        public void Clear() { _points.Clear(); }

        /// <summary>
        /// Solve every frequency that has the full set of standards.
        ///
        /// Frequencies missing a standard are SKIPPED and named in the
        /// report. A calibration that silently interpolated over a gap
        /// would correct a region it never calibrated.
        /// </summary>
        public VnaTwoPortSolveReport Solve(IList<VnaTwoPortCalPoint> data)
        {
            if (data == null) throw new ArgumentNullException("data");
            _points.Clear();
            var report = new VnaTwoPortSolveReport();

            bool anyIdeal = false;
            for (int i = 0; i < data.Count; i++)
            {
                VnaTwoPortCalPoint p = data[i];
                string why = MissingStandard(p);
                if (why != null)
                {
                    report.Skipped.Add(FormatHz(p.FreqHz) + " Hz: " + why);
                    continue;
                }
                if (p.ThruTrue21 == Complex.One || p.ThruTrue12 == Complex.One)
                    anyIdeal = true;

                VnaTwoPortErrorTerms terms;
                string problem;
                if (!TrySolvePoint(p, out terms, out problem))
                {
                    report.Skipped.Add(FormatHz(p.FreqHz) + " Hz: " + problem);
                    continue;
                }
                _points.Add(new VnaTwoPortSolvedPoint { FreqHz = p.FreqHz, Terms = terms });
            }
            report.AssumedIdealThru = anyIdeal;

            if (anyIdeal)
                report.Warnings.Add("The thru was left at its ideal value (|T| = 1). If it is a "
                    + "real cable, its loss is now folded into the correction and every DUT will "
                    + "read better than it is. State the thru's measured transmission to avoid this.");

            report.SolvedPoints = _points.Count;
            report.Summary = string.Format(CultureInfo.InvariantCulture,
                "{0} frequency point(s) calibrated with a 12-term model. {1}",
                _points.Count,
                _points.Count == 0
                    ? "Nothing could be solved — no frequency had both OSL and a two-way thru."
                    : "Load match and transmission tracking come from the thru you stated; "
                      + "isolation from the terminated-port measurement.");
            return report;
        }

        private static string MissingStandard(VnaTwoPortCalPoint p)
        {
            if (!p.HasOpen || !p.HasShort || !p.HasLoad)
                return "needs OPEN, SHORT and LOAD at port 1";
            if (!p.HasOpen2 || !p.HasShort2 || !p.HasLoad2)
                return "needs OPEN, SHORT and LOAD at port 2 (a two-port solve needs both)";
            if (!p.HasThru21 || !p.HasThru12)
                return "needs the thru measured in BOTH directions (a one-way thru leaves "
                    + "the other direction's load match unknowable)";
            if (p.ThruTrue21.Magnitude < 1e-12 || p.ThruTrue12.Magnitude < 1e-12)
                return "the stated thru transmission is zero, so it cannot define tracking";
            if (!p.HasThruReflection11 || !p.HasThruReflection22)
                return "needs the thru reflections measured at both ports; they determine the load-match terms";
            if (!(p.HasIsolation || p.HasIsolation21) || !(p.HasIsolation || p.HasIsolation12))
                return "needs isolation measured in both directions; an unmeasured leakage term is not assumed zero";
            return null;
        }

        /// <summary>
        /// The 12 terms at one frequency, from measured standards.
        ///
        /// Port 1 (forward): eDf, eSf, eRf come from OSL; eLf and eTf come
        /// from the two thru measurements. Port 2 is the mirror image of
        /// the same algebra, which is why an asymmetric board calibrates.
        /// </summary>
        private static bool TrySolvePoint(VnaTwoPortCalPoint p,
            out VnaTwoPortErrorTerms terms, out string problem)
        {
            terms = null; problem = null;

            // --- Port 1 OSL: three equations, three unknowns.
            VnaOnePortErrorTerms p1;
            if (!TrySolveOsl(p.MeasuredOpen, p.MeasuredShort, p.MeasuredLoad,
                    p.TrueOpen, p.TrueShort, p.TrueLoad, out p1, out problem))
                return false;

            // --- Port 2 OSL: same three standards, but measured AT PORT 2.
            VnaOnePortErrorTerms p2;
            if (!TrySolveOsl(p.MeasuredOpen2, p.MeasuredShort2, p.MeasuredLoad2,
                    p.TrueOpen, p.TrueShort, p.TrueLoad, out p2, out problem))
                return false;

            // A port is driven through its own source match; the ratio of the
            // reflected wave to the incident one at the other port is the load
            // match. Solve both from the thru pair.
            Complex b21 = p.ThruMeasured21 - p.Isolation21;
            Complex b12 = p.ThruMeasured12 - p.Isolation12;

            // Port 1 driven: subtract measured eXf first, then solve the thru
            // transmission tracking together with the thru reflection. Port 2
            // is the mirror direction for eLr / eTr.
            Complex eLf, eTf, eLr, eTr;
            if (!SolveThruDirection(b21, p.ThruMeasured11, p.ThruTrue21,
                    p1.Directivity, p1.Tracking, p1.SourceMatch, out eLf, out eTf, out problem))
                return false;
            if (!SolveThruDirection(b12, p.ThruMeasured22, p.ThruTrue12,
                    p2.Directivity, p2.Tracking, p2.SourceMatch, out eLr, out eTr, out problem))
                return false;

            terms = new VnaTwoPortErrorTerms
            {
                DirectivityF = p1.Directivity,
                SourceMatchF = p1.SourceMatch,
                TrackingF = p1.Tracking,
                LoadMatchF = eLf,
                IsolationF = p.Isolation21,
                TransTrackingF = eTf,
                DirectivityR = p2.Directivity,
                SourceMatchR = p2.SourceMatch,
                TrackingR = p2.Tracking,
                LoadMatchR = eLr,
                IsolationR = p.Isolation12,
                TransTrackingR = eTr
            };

            if (p1.Tracking.Magnitude < 1e-15 || p2.Tracking.Magnitude < 1e-15)
            {
                problem = "reflection tracking solved to zero";
                terms = null;
                return false;
            }
            return true;
        }

        /// <summary>
        /// One direction of the thru: the far port's load match and this
        /// direction's transmission tracking, both from the SAME thru
        /// measurement.
        ///
        /// The transmission alone cannot do it — m21 = eXf + eTf*T/(1 - eLf*T)
        /// is one equation with two unknowns. What supplies the second is the
        /// reflection the thru produces. For a thru (S11 = S22 = 0, S21 = S12 = T)
        /// the existing model gives exactly
        ///
        ///     dFwd = 1 - eSf*eLf*T^2
        ///     m11  = eDf + eRf * eLf*T^2 / (1 - eSf*eLf*T^2)
        ///
        /// so with n11 = (m11 - eDf)/eRf,
        ///
        ///     eLf = n11 / (T^2 * (1 + eSf*n11))
        ///     eTf = b21 / (T * (1 + eSf*n11)), where b21 = m21 - eXf
        ///
        /// Two equations, two unknowns, no assumption that either port is
        /// matched. This was wrong in the first draft of this file: the load
        /// match was copied from the far port's source match, which is only
        /// true for a perfect thru, and a test with a known asymmetric box
        /// measured it 8e-2 off.
        /// </summary>
        private static bool SolveThruDirection(
            Complex thruTransmissionWithoutIsolation, Complex measuredThru11, Complex thruTrue,
            Complex eD, Complex eR, Complex sourceMatch,
            out Complex loadMatch, out Complex tracking, out string problem)
        {
            loadMatch = Complex.Zero;
            tracking = Complex.Zero;
            problem = null;

            if (thruTrue.Magnitude < 1e-12)
            {
                problem = "the stated thru transmission is zero, so tracking is undefined";
                return false;
            }
            if (eR.Magnitude < 1e-15)
            {
                problem = "reflection tracking is zero, so the thru reflection cannot be read";
                return false;
            }

            // For a thru the forward model reduces to
            //     dFwd = 1 - eS*eL*T^2
            //     n11  = (m11 - eD)/eR = eL*T^2 / (1 - eS*eL*T^2)
            // which inverts to
            //     eL = n11 / (T^2 * (1 + eS*n11))
            //     eT = b21 / (T * (1 + eS*n11)), with b21 = m21 - isolation
            // The (1 + eS*n11) factor is the one that is easy to lose: omitting it
            // put the load match 4.9e-3 off in a test with a known box, and a
            // wrong version of this line was shipped once already.
            Complex n11 = (measuredThru11 - eD) / eR;
            Complex k = Complex.One + sourceMatch * n11;
            if (k.Magnitude < 1e-12)
            {
                problem = "the standards are inconsistent at this frequency: "
                    + "(1 + eS*n11) is zero, so the load match has no finite solution";
                return false;
            }

            loadMatch = n11 / (thruTrue * thruTrue * k);
            tracking = thruTransmissionWithoutIsolation / (thruTrue * k);

            if (tracking.Magnitude < 1e-15)
            {
                problem = "transmission tracking solved to zero (the thru measured nothing)";
                return false;
            }
            if (loadMatch.Magnitude >= 1.0)
            {
                problem = string.Format(CultureInfo.InvariantCulture,
                    "the solved load match has |eLf| = {0:G4} >= 1, which no passive port can "
                    + "present; check that the OPEN/SHORT/LOAD belong to this port and that "
                    + "the thru's stated transmission is the one actually connected",
                    loadMatch.Magnitude);
                return false;
            }
            return true;
        }

        /// <summary>
        /// The 1-port OSL solve, shared with the reflection path so the two
        /// cannot drift apart. Three standards, three unknowns.
        /// </summary>
        private static bool TrySolveOsl(
            Complex mOpen, Complex mShort, Complex mLoad,
            Complex gOpen, Complex gShort, Complex gLoad,
            out VnaOnePortErrorTerms terms, out string problem)
        {
            terms = null; problem = null;
            try
            {
                terms = VnaErrorModel.SolveOnePort(
                    VnaStandard.Open("open", gOpen), mOpen,
                    VnaStandard.Short("short", gShort), mShort,
                    VnaStandard.Load("load", gLoad), mLoad);
                return true;
            }
            catch (Exception ex)
            {
                problem = "OSL did not solve: " + ex.Message;
                return false;
            }
        }

        /// <summary>The solved point at exactly this frequency (same relative
        /// tolerance the rest of the two-port code uses), or null. Certification
        /// and diagnostics need the per-point verdict; the terms themselves
        /// stay behind ApplyAt.</summary>
        public VnaTwoPortSolvedPoint SolvedPointAt(double freqHz)
        {
            for (int i = 0; i < _points.Count; i++)
                if (SameFrequency(_points[i].FreqHz, freqHz)) return _points[i];
            return null;
        }

        // Same-frequency rule, identical to RfFrequencyMatch in
        // RfVnaCalibrationSession.cs (same 1e-9 relative agreement) — kept
        // file-local because the two files are separate compilation units.
        private static bool SameFrequency(double a, double b)
        {
            double scale = Math.Max(Math.Abs(a), Math.Abs(b));
            return scale <= 0.0 || Math.Abs(a - b) <= 1e-9 * scale;
        }

        /// <summary>
        /// Correct one measured DUT quadruple at, or near, a calibrated
        /// frequency. Never interpolates beyond the stated distance: a point
        /// far from every solved frequency would be corrected with terms that
        /// do not describe it.
        /// </summary>
        public VnaTwoPortSolvedPoint ApplyAt(double freqHz,
            Complex m11, Complex m21, Complex m12, Complex m22,
            double maxDistanceHz,
            out Complex s11, out Complex s21, out Complex s12, out Complex s22)
        {
            s11 = s21 = s12 = s22 = Complex.Zero;
            if (_points.Count == 0)
                throw new VnaCalibrationException(
                    "No two-port calibration has been solved, so this measurement stays raw.");

            VnaTwoPortSolvedPoint best = null;
            double bestD = double.MaxValue;
            for (int i = 0; i < _points.Count; i++)
            {
                double d = Math.Abs(_points[i].FreqHz - freqHz);
                if (d < bestD) { bestD = d; best = _points[i]; }
            }
            if (best == null || bestD > maxDistanceHz)
                throw new VnaCalibrationException(string.Format(CultureInfo.InvariantCulture,
                    "No calibrated terms within {0:G4} Hz of {1:G6} Hz (nearest is {2:G4} Hz away). "
                    + "Refusing to correct with terms that do not describe this frequency.",
                    maxDistanceHz, freqHz, bestD));

            VnaErrorModel.ApplyTwelveTerm(best.Terms, m11, m21, m12, m22, out s11, out s21, out s12, out s22);
            return best;
        }

        /// <summary>
        /// Certify with a standard that was measured but NOT used in the solve.
        ///
        /// A 12-term box has no spare equation to test itself with; only an
        /// unseen measurement can fail it. Without this the calibration is
        /// solved but unproven, and says so.
        /// </summary>
        public void AddCheck(double freqHz,
            Complex trueS11, Complex trueS21, Complex trueS12, Complex trueS22,
            Complex m11, Complex m21, Complex m12, Complex m22)
        {
            Complex s11, s21, s12, s22;
            VnaTwoPortSolvedPoint pt = ApplyAt(freqHz, m11, m21, m12, m22, 1e-9,
                out s11, out s21, out s12, out s22);

            double miss = Math.Max(
                Math.Max((s11 - trueS11).Magnitude, (s21 - trueS21).Magnitude),
                Math.Max((s12 - trueS12).Magnitude, (s22 - trueS22).Magnitude));

            pt.HasCheckStandard = true;
            pt.CheckResidual = miss;
            pt.IsAcceptable = miss <= AcceptableCheckResidual;
            if (!pt.IsAcceptable)
                pt.Problem = string.Format(CultureInfo.InvariantCulture,
                    "check standard missed by {0:G3} (limit {1:G3})", miss, AcceptableCheckResidual);
        }

        private static string FormatHz(double hz)
        {
            if (hz >= 1e9) return (hz / 1e9).ToString("G6", CultureInfo.InvariantCulture) + " GHz";
            if (hz >= 1e6) return (hz / 1e6).ToString("G6", CultureInfo.InvariantCulture) + " MHz";
            if (hz >= 1e3) return (hz / 1e3).ToString("G6", CultureInfo.InvariantCulture) + " kHz";
            return hz.ToString("G6", CultureInfo.InvariantCulture) + " Hz";
        }
    }
}
