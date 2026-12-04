// =====================================================================
// ENF OcsFFT — Core / SelfTest / RfVnaProfileTests.cs
// ---------------------------------------------------------------------
// The calibration profile: it must be exact on the way out and back,
// it must refuse a file that was edited or truncated, and loaded terms
// must still face the same plausibility check the solver applies.
//
// The reason each of those matters:
//   * exactness — error terms took 10-20 minutes of hand work; an
//     abbreviated number format would add its own error on top.
//   * integrity — a corrupted file that loads silently produces
//     confident wrong measurements, which is the worst outcome here.
//   * plausibility — a profile from a different build, or one whose
//     numbers were never physical, must not be applied just because the
//     hash matches.
// =====================================================================
using System;
using System.IO;
using System.Numerics;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.Core
{
    internal static class RfVnaProfileTests
    {
        public static void Run()
        {
            SelfTestHost.Section("RF VNA calibration profile: exact round trip, tamper detection, plausibility");

            var session = new RfVnaCalibrationSession();
            Func<double, VnaOnePortErrorTerms> box = f => new VnaOnePortErrorTerms
            {
                Directivity = new Complex(0.02, -0.015),
                SourceMatch = new Complex(0.07, 0.04),
                Tracking = new Complex(0.93, -0.10)
            };
            Complex gO = Complex.One, gS = new Complex(-1.0, 0.0), gL = Complex.Zero;
            Complex gC = Complex.FromPolarCoordinates(0.3333, 0.0);
            double[] freqs = { 1e3, 1e4, 1e5 };
            foreach (double f in freqs)
            {
                VnaOnePortErrorTerms b = box(f);
                session.AddStandard(VnaCalStandard.Open, f, gO, VnaErrorModel.ForwardOnePort(b, gO), true);
                session.AddStandard(VnaCalStandard.Short, f, gS, VnaErrorModel.ForwardOnePort(b, gS), true);
                session.AddStandard(VnaCalStandard.Load, f, gL, VnaErrorModel.ForwardOnePort(b, gL), true);
                session.AddCheckStandard(f, gC, VnaErrorModel.ForwardOnePort(b, gC));
            }
            session.Solve();

            VnaCalibrationProfile profile = VnaCalibrationProfileFile.FromSession(
                session, "DAC/ADC board", "SN-001", "profile test", 50.0, 100.0);
            string text = VnaCalibrationProfileFile.Serialize(profile);
            VnaCalibrationProfile back = VnaCalibrationProfileFile.Deserialize(text);

            bool exact = back.Points.Count == profile.Points.Count;
            if (exact)
                for (int i = 0; i < profile.Points.Count; i++)
                {
                    VnaProfilePoint a = profile.Points[i], b = back.Points[i];
                    if (a.FreqHz != b.FreqHz || a.Directivity != b.Directivity
                        || a.SourceMatch != b.SourceMatch || a.Tracking != b.Tracking) exact = false;
                }
            SelfTestHost.Check(exact,
                "RF-P1: every error term round-trips bit-exactly (G17, not a rounded format)");

            SelfTestHost.Check(back.HasCheckStandard && !double.IsNaN(back.WorstCheckResidual)
                && back.PortImpedanceOhms == 50.0 && back.ReferenceResistorOhms == 100.0,
                "RF-P1: the check status, Z0 and R_ref survive the round trip",
                back.Describe());

            // A profile must never call itself valid — only say how old it is and
            // whether a check standard certified it.
            string described = back.Describe();
            SelfTestHost.Check(described.IndexOf("Certified", StringComparison.Ordinal) >= 0
                && described.IndexOf("valid", StringComparison.OrdinalIgnoreCase) < 0,
                "RF-P1: Describe() states certification and age, and never claims validity",
                described.Length > 90 ? described.Substring(0, 90) + "..." : described);

            // Tampering: a single changed digit must be caught by the hash.
            string tampered = text.Replace("p 1000", "p 1001");
            bool caughtEdit = false;
            try { VnaCalibrationProfileFile.Deserialize(tampered); }
            catch (InvalidDataException ex) { caughtEdit = ex.Message.IndexOf("integrity", StringComparison.OrdinalIgnoreCase) >= 0; }
            SelfTestHost.Check(tampered != text && caughtEdit,
                "RF-P2: an edited profile is refused by the integrity check, not loaded as error terms");

            bool caughtTruncation = false;
            try { VnaCalibrationProfileFile.Deserialize(text.Substring(0, text.Length / 2)); }
            catch (InvalidDataException) { caughtTruncation = true; }
            SelfTestHost.Check(caughtTruncation, "RF-P2: a truncated profile is refused");

            bool caughtSchema = false;
            try { VnaCalibrationProfileFile.Deserialize("some-other-format\nintegrity_fnv1a64=0000000000000000\n"); }
            catch (InvalidDataException) { caughtSchema = true; }
            SelfTestHost.Check(caughtSchema, "RF-P2: a file of another format is refused by its schema line");

            // Loaded terms must be usable...
            var restored = new RfVnaCalibrationSession();
            VnaCalibrationProfileFile.LoadInto(back, restored);
            Complex gTrue = new Complex(0.2, 0.0);
            Complex calibrated;
            restored.ApplyAt(1e4, VnaErrorModel.ForwardOnePort(box(1e4), gTrue), 1.0, out calibrated);
            SelfTestHost.Check(restored.IsSolved && (calibrated - gTrue).Magnitude < 1e-12,
                "RF-P3: a loaded profile calibrates a 75 ohm load to Gamma = 0.2",
                calibrated.ToString());

            // ...but physically impossible terms must be flagged, not trusted.
            var impossible = new VnaCalibrationProfile { PortImpedanceOhms = 50.0 };
            impossible.Points.Add(new VnaProfilePoint
            {
                FreqHz = 1e3,
                Directivity = new Complex(0.02, 0.0),
                SourceMatch = new Complex(1.5, 0.0),
                Tracking = new Complex(0.9, 0.0)
            });
            var suspect = new RfVnaCalibrationSession();
            VnaCalibrationProfileFile.LoadInto(impossible, suspect);
            SelfTestHost.Check(suspect.Points.Count == 1 && !suspect.Points[0].IsAcceptable
                && suspect.Points[0].PlausibilityProblem.Length > 0,
                "RF-P3: loaded terms with |e11| > 1 are flagged as impossible, not applied silently",
                suspect.Points[0].PlausibilityProblem);

            // Saving nothing must be an error, not an empty file.
            bool refusedEmpty = false;
            try { VnaCalibrationProfileFile.FromSession(new RfVnaCalibrationSession(), "x", "y", "z", 50.0, 100.0); }
            catch (InvalidOperationException) { refusedEmpty = true; }
            SelfTestHost.Check(refusedEmpty, "RF-P3: saving an unsolved session is refused");

            // A 75-ohm bench keeps its Z0; nothing silently normalises it to 50.
            VnaCalibrationProfile z75 = VnaCalibrationProfileFile.FromSession(session, "b", "c", "75 ohm bench", 75.0, 100.0);
            VnaCalibrationProfile z75back = VnaCalibrationProfileFile.Deserialize(
                VnaCalibrationProfileFile.Serialize(z75));
            SelfTestHost.Check(z75back.PortImpedanceOhms == 75.0,
                "RF-P3: a 75 ohm bench keeps its Z0 through save and load",
                z75back.PortImpedanceOhms.ToString());
        }
    }
}
