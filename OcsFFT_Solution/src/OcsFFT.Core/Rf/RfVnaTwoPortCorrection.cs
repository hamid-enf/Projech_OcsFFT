// =====================================================================
// ENF OcsFFT — Core / Rf / RfVnaTwoPortCorrection.cs
// ---------------------------------------------------------------------
// The bridge between "a solved calibration" and "the file the user
// actually has". RfVnaTwoPortSolver corrects one frequency; a .s2p file
// is a sweep, and a sweep is where the honest questions live:
//
//   * What if a frequency has no solved terms? The point is LEFT RAW and
//     NAMED — not interpolated, not dropped. Correcting it with the
//     nearest terms would produce a number that looks calibrated and is
//     not, which is the worst outcome in this whole subsystem.
//   * What if the DUT is not reciprocal? S12 and S21 are corrected
//     independently, because they were measured independently. Nothing
//     is copied from one to the other.
//   * What does the corrected file mean? A .s2p written from a corrected
//     sweep must carry the calibration's provenance, or a reader cannot
//     tell it from an uncalibrated one.
//
// The output is a new SParameterSet plus a report that says how many
// points were corrected, how many were left raw and why.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace Enf.OcsFFT.Core.Rf
{
    /// <summary>What correcting a whole sweep produced.</summary>
    public sealed class VnaTwoPortCorrectionReport
    {
        public int PointsCorrected;
        /// <summary>Points left uncorrected because no terms were close enough.</summary>
        public int PointsLeftRaw;
        /// <summary>Frequencies left raw, with the distance to the nearest solved point.</summary>
        public List<string> LeftRaw = new List<string>();

        /// <summary>True when every point was corrected.</summary>
        public bool Complete { get { return PointsLeftRaw == 0; } }

        /// <summary>True when the calibration behind this correction was certified.</summary>
        public bool Certified;

        /// <summary>Lines a writer puts in the file so provenance travels with the data.</summary>
        public List<string> Provenance = new List<string>();

        public string Summary = "";
    }

    public static class RfVnaTwoPortCorrection
    {
        /// <summary>
        /// Correct a measured two-port sweep through a solved 12-term
        /// calibration.
        ///
        /// <paramref name="maxDistanceHz"/> is how far a file point may sit
        /// from a solved frequency before the correction refuses it. It is
        /// deliberately explicit: the caller knows whether the calibration
        /// was taken on the same grid as the measurement or on a different
        /// one, and a default here would silently decide that for them.
        /// </summary>
        public static SParameterSet Correct(
            SParameterSet measured,
            RfVnaTwoPortCalibration calibration,
            double maxDistanceHz,
            out VnaTwoPortCorrectionReport report)
        {
            if (measured == null) throw new ArgumentNullException("measured");
            if (calibration == null) throw new ArgumentNullException("calibration");
            if (!(maxDistanceHz > 0.0))
                throw new ArgumentOutOfRangeException("maxDistanceHz",
                    "A correction must state how far a measured point may be from a calibrated one.");

            report = new VnaTwoPortCorrectionReport();
            if (measured.Ports != 2)
                throw new VnaCalibrationException(
                    "This correction is for two-port data; the measurement has " + measured.Ports + " port(s).");
            if (measured.FreqHz == null || measured.FreqHz.Length == 0)
                throw new VnaCalibrationException("The measurement has no frequency points.");
            if (!calibration.IsSolved)
                throw new VnaCalibrationException(
                    "No two-port calibration is solved, so nothing can be corrected. "
                    + "The data would otherwise be passed through looking calibrated.");

            int n = measured.FreqHz.Length;
            var result = new SParameterSet
            {
                Ports = 2,
                RefZ = (double[])measured.RefZ.Clone(),
                FreqHz = (double[])measured.FreqHz.Clone(),
                S = new Complex[n, 2, 2]
            };

            for (int i = 0; i < n; i++)
            {
                double f = measured.FreqHz[i];
                Complex m11 = measured.S[i, 0, 0];
                Complex m21 = measured.S[i, 1, 0];
                Complex m12 = measured.S[i, 0, 1];
                Complex m22 = measured.S[i, 1, 1];

                Complex s11, s21, s12, s22;
                try
                {
                    calibration.ApplyAt(f, m11, m21, m12, m22, maxDistanceHz,
                        out s11, out s21, out s12, out s22);
                    result.S[i, 0, 0] = s11;
                    result.S[i, 1, 0] = s21;
                    result.S[i, 0, 1] = s12;
                    result.S[i, 1, 1] = s22;
                    report.PointsCorrected++;
                }
                catch (VnaCalibrationException ex)
                {
                    // Left raw on purpose, and named. A point that looks
                    // calibrated and is not is worse than a gap.
                    result.S[i, 0, 0] = m11;
                    result.S[i, 1, 0] = m21;
                    result.S[i, 0, 1] = m12;
                    result.S[i, 1, 1] = m22;
                    report.PointsLeftRaw++;
                    report.LeftRaw.Add(FormatHz(f) + ": left RAW — " + ex.Message);
                }
            }

            report.Certified = calibration.IsCertified;
            report.Provenance.Add("! Corrected by ENF OcsFFT with a 12-term two-port calibration.");
            report.Provenance.Add("! " + report.PointsCorrected + " of " + n
                + " frequency point(s) corrected; " + report.PointsLeftRaw + " left raw (see the run log).");
            report.Provenance.Add(report.Certified
                ? "! The calibration WAS certified by a check standard that was not used in the solve."
                : "! The calibration was NOT certified: no check standard was measured, or it missed.");
            report.Provenance.Add("! S12 and S21 were corrected independently; nothing was assumed reciprocal.");

            report.Summary = string.Format(CultureInfo.InvariantCulture,
                "{0} of {1} point(s) corrected against a 12-term calibration ({2}). {3}",
                report.PointsCorrected, n,
                report.Certified ? "certified" : "NOT certified",
                report.PointsLeftRaw == 0
                    ? "Every measured point had terms within the stated distance."
                    : report.PointsLeftRaw + " point(s) had no terms close enough and were left raw — "
                      + "they are named above rather than interpolated.");

            result.Comment = string.Join("\n", report.Provenance.ToArray());
            return result;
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
