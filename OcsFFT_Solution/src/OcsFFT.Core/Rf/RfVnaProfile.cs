// =====================================================================
// ENF OcsFFT — Core / Rf / RfVnaProfile.cs
// ---------------------------------------------------------------------
// Save a solved VNA calibration to a file and load it back.
//
// WHY THIS MATTERS MORE THAN IT LOOKS. An OSL calibration is 10-20
// minutes of hand work: connect open, sweep, connect short, sweep,
// connect load, sweep, connect the check standard, sweep, solve. If it
// disappears when the window closes, every session repeats it, and
// people start skipping it — which is worse than not having it, because
// then they quote uncalibrated numbers that look calibrated.
//
// WHAT IS STORED: the error terms themselves, per frequency, plus the
// facts needed to judge them later — what standards were assumed, the
// check-standard residual, the directivity, when it was taken, and on
// what. What is NOT stored: any claim that it is still valid. A
// calibration drifts with temperature and connector wear, so the file
// carries its own age and the loader reports it.
//
// INTEGRITY: following the repository's existing certificate convention
// (EnfCalFile), the file carries an FNV-1a-64 hash over its canonical
// text. A truncated or hand-edited file is detected instead of being
// loaded as though it were real error terms — silently loading a
// corrupted calibration is exactly the failure mode that produces
// confident wrong measurements.
//
// THE FORMAT IS TEXT AND EXPLICIT. Doubles are written with G17 so a
// save/load round-trip is bit-exact; an abbreviated format would add
// error to error terms that took real work to measure.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Rf
{
    /// <summary>A saved calibration: the terms plus how they were obtained.</summary>
    public sealed class VnaCalibrationProfile
    {
        public const string FormatSchema = "enf.vna-cal/v1";

        public string Instrument = "";
        public string Serial = "";
        public string Notes = "";
        public double PortImpedanceOhms = 50.0;
        /// <summary>The physical series resistor the reflection path used.</summary>
        public double ReferenceResistorOhms = double.NaN;
        public string CalibratedUtc = "";
        /// <summary>True when the standards' Gammas were the ideal +1/-1/0.</summary>
        public bool AssumedIdealStandards;
        /// <summary>True when a check standard was measured.</summary>
        public bool HasCheckStandard;
        /// <summary>Worst check-standard residual across the saved points.</summary>
        public double WorstCheckResidual = double.NaN;
        public List<VnaProfilePoint> Points = new List<VnaProfilePoint>();

        /// <summary>How old this calibration is, or null when the stamp is unreadable.</summary>
        public TimeSpan? Age
        {
            get
            {
                DateTime stamp;
                if (!DateTime.TryParse(CalibratedUtc, CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out stamp))
                    return null;
                return DateTime.UtcNow - stamp;
            }
        }

        /// <summary>A sentence a window can show when the file is loaded: age,
        /// check status, and what was assumed. Never says "valid".</summary>
        public string Describe()
        {
            TimeSpan? age = Age;
            string ageText = age.HasValue
                ? string.Format(CultureInfo.InvariantCulture, "{0:F1} day(s) old", age.Value.TotalDays)
                : "date unknown";
            return string.Format(CultureInfo.InvariantCulture,
                "{0} point(s), {1}, Z0 = {2:G4} ohm, R_ref = {3}. {4} {5}",
                Points.Count, ageText, PortImpedanceOhms,
                double.IsNaN(ReferenceResistorOhms) ? "not recorded"
                    : ReferenceResistorOhms.ToString("G4", CultureInfo.InvariantCulture) + " ohm",
                HasCheckStandard
                    ? "Certified against a check standard (worst miss "
                      + (double.IsNaN(WorstCheckResidual) ? "n/a" : WorstCheckResidual.ToString("G3", CultureInfo.InvariantCulture))
                      + ")."
                    : "NOT certified: no check standard was measured.",
                AssumedIdealStandards
                    ? "The standards were treated as ideal (+1 / -1 / 0); a real open's fringing "
                      + "capacitance is inside these terms."
                    : "Characterised standards were used.");
        }
    }

    /// <summary>One frequency's saved error terms.</summary>
    public sealed class VnaProfilePoint
    {
        public double FreqHz;
        public Complex Directivity;
        public Complex SourceMatch;
        public Complex Tracking;
        public double CheckResidual = double.NaN;
        public bool HasCheck;
    }

    /// <summary>Save, load and validate calibration profiles.</summary>
    public static class VnaCalibrationProfileFile
    {
        /// <summary>
        /// Serialise a profile to canonical text. Doubles are G17 so a round trip
        /// is exact; the hash covers everything above the "integrity" line.
        /// </summary>
        public static string Serialize(VnaCalibrationProfile profile)
        {
            if (profile == null) throw new ArgumentNullException("profile");
            var body = new StringBuilder(1024);
            body.Append(VnaCalibrationProfile.FormatSchema).Append('\n');
            body.Append("instrument=").Append(Escape(profile.Instrument)).Append('\n');
            body.Append("serial=").Append(Escape(profile.Serial)).Append('\n');
            body.Append("notes=").Append(Escape(profile.Notes)).Append('\n');
            body.Append("z0=").Append(G17(profile.PortImpedanceOhms)).Append('\n');
            body.Append("rref=").Append(G17(profile.ReferenceResistorOhms)).Append('\n');
            body.Append("utc=").Append(Escape(profile.CalibratedUtc)).Append('\n');
            body.Append("ideal_standards=").Append(profile.AssumedIdealStandards ? "1" : "0").Append('\n');
            body.Append("has_check=").Append(profile.HasCheckStandard ? "1" : "0").Append('\n');
            body.Append("worst_check=").Append(G17(profile.WorstCheckResidual)).Append('\n');
            body.Append("points=").Append(profile.Points.Count.ToString(CultureInfo.InvariantCulture)).Append('\n');
            for (int i = 0; i < profile.Points.Count; i++)
            {
                VnaProfilePoint p = profile.Points[i];
                body.Append("p ").Append(G17(p.FreqHz))
                    .Append(' ').Append(G17(p.Directivity.Real)).Append(' ').Append(G17(p.Directivity.Imaginary))
                    .Append(' ').Append(G17(p.SourceMatch.Real)).Append(' ').Append(G17(p.SourceMatch.Imaginary))
                    .Append(' ').Append(G17(p.Tracking.Real)).Append(' ').Append(G17(p.Tracking.Imaginary))
                    .Append(' ').Append(p.HasCheck ? "1" : "0")
                    .Append(' ').Append(G17(p.CheckResidual))
                    .Append('\n');
            }
            string text = body.ToString();
            return text + "integrity_fnv1a64=" + Fnv1a64Hex(text) + "\n";
        }

        /// <summary>
        /// Parse and VERIFY. A mismatch is an exception, not a warning: loading
        /// corrupted error terms silently is how a measurement becomes confident
        /// and wrong at the same time.
        /// </summary>
        public static VnaCalibrationProfile Deserialize(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                throw new InvalidDataException("The calibration profile is empty.");
            string body;
            string storedHash;
            SplitHash(text, out body, out storedHash);
            string computed = Fnv1a64Hex(body);
            if (!string.Equals(storedHash, computed, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(
                    "The VNA calibration profile failed its integrity check (expected "
                    + storedHash + ", computed " + computed + "). The file was edited or truncated; "
                    + "refusing to load error terms that may not be the ones that were measured.");

            var profile = new VnaCalibrationProfile();
            string[] lines = body.Replace("\r\n", "\n").Split('\n');
            if (lines.Length < 2 || lines[0].Trim() != VnaCalibrationProfile.FormatSchema)
                throw new InvalidDataException(
                    "This is not a VNA calibration profile (schema '" + lines[0].Trim() + "').");

            int declared = -1;
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.Length == 0) continue;
                if (line[0] == 'p' && line.Length > 1 && line[1] == ' ')
                {
                    profile.Points.Add(ParsePoint(line));
                    continue;
                }
                int eq = line.IndexOf('=');
                if (eq <= 0) throw new InvalidDataException("Unreadable line " + (i + 1) + " in the calibration profile.");
                string key = line.Substring(0, eq).Trim();
                string val = line.Substring(eq + 1).Trim();
                switch (key)
                {
                    case "instrument": profile.Instrument = Unescape(val); break;
                    case "serial": profile.Serial = Unescape(val); break;
                    case "notes": profile.Notes = Unescape(val); break;
                    case "z0": profile.PortImpedanceOhms = ParseDouble(val, key); break;
                    case "rref": profile.ReferenceResistorOhms = ParseDouble(val, key); break;
                    case "utc": profile.CalibratedUtc = Unescape(val); break;
                    case "ideal_standards": profile.AssumedIdealStandards = val == "1"; break;
                    case "has_check": profile.HasCheckStandard = val == "1"; break;
                    case "worst_check": profile.WorstCheckResidual = ParseDouble(val, key); break;
                    case "points": declared = int.Parse(val, CultureInfo.InvariantCulture); break;
                    default: break;    // forward compatibility: ignore unknown keys
                }
            }
            if (declared >= 0 && declared != profile.Points.Count)
                throw new InvalidDataException(string.Format(CultureInfo.InvariantCulture,
                    "The profile declares {0} point(s) but contains {1}; it is truncated.",
                    declared, profile.Points.Count));
            if (profile.Points.Count == 0)
                throw new InvalidDataException("The profile contains no frequency points.");
            for (int i = 0; i < profile.Points.Count; i++)
            {
                VnaProfilePoint p = profile.Points[i];
                if (!(p.FreqHz > 0.0) || double.IsNaN(p.FreqHz) || double.IsInfinity(p.FreqHz))
                    throw new InvalidDataException("Point " + (i + 1) + " has an invalid frequency.");
                if (p.Tracking.Magnitude < 1e-12)
                    throw new InvalidDataException(
                        "Point " + (i + 1) + " has zero tracking: the terms cannot be applied.");
            }
            return profile;
        }

        public static void Save(string path, VnaCalibrationProfile profile)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("A file path is required.");
            string full = Path.GetFullPath(path);
            string dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(full, Serialize(profile), new UTF8Encoding(false));
        }

        public static VnaCalibrationProfile Load(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("A file path is required.");
            return Deserialize(File.ReadAllText(path, Encoding.UTF8));
        }

        /// <summary>
        /// Fill a session from a loaded profile. The session's own checks still
        /// run on every point, so a profile whose terms are physically impossible
        /// is reported rather than trusted.
        /// </summary>
        public static void LoadInto(VnaCalibrationProfile profile, RfVnaCalibrationSession session)
        {
            if (profile == null) throw new ArgumentNullException("profile");
            if (session == null) throw new ArgumentNullException("session");
            session.Reset();
            session.RestorePoints(profile);
        }

        /// <summary>Build a profile from a session's solved points.</summary>
        public static VnaCalibrationProfile FromSession(RfVnaCalibrationSession session,
            string instrument, string serial, string notes,
            double portImpedanceOhms, double referenceResistorOhms)
        {
            if (session == null) throw new ArgumentNullException("session");
            if (!session.IsSolved || session.Points.Count == 0)
                throw new InvalidOperationException(
                    "Nothing has been solved yet: measure OPEN, SHORT and LOAD (and ideally a check "
                    + "standard) before saving a profile.");
            var profile = new VnaCalibrationProfile
            {
                Instrument = instrument ?? "",
                Serial = serial ?? "",
                Notes = notes ?? "",
                PortImpedanceOhms = portImpedanceOhms,
                ReferenceResistorOhms = referenceResistorOhms,
                CalibratedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
            };
            bool anyCheck = false;
            double worst = 0.0;
            for (int i = 0; i < session.Points.Count; i++)
            {
                VnaCalPoint p = session.Points[i];
                var sp = new VnaProfilePoint
                {
                    FreqHz = p.FreqHz,
                    Directivity = p.Terms.Directivity,
                    SourceMatch = p.Terms.SourceMatch,
                    Tracking = p.Terms.Tracking,
                    HasCheck = p.HasCheckStandard,
                    CheckResidual = p.CheckStandardResidual
                };
                if (p.HasCheckStandard)
                {
                    anyCheck = true;
                    if (!double.IsNaN(p.CheckStandardResidual) && p.CheckStandardResidual > worst)
                        worst = p.CheckStandardResidual;
                }
                profile.Points.Add(sp);
            }
            profile.HasCheckStandard = anyCheck;
            profile.WorstCheckResidual = anyCheck ? worst : double.NaN;
            profile.AssumedIdealStandards = true;    // the window measures the ideal trio
            return profile;
        }

        // ---------------------------------------------------------------

        private static VnaProfilePoint ParsePoint(string line)
        {
            string[] t = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (t.Length != 10)
                throw new InvalidDataException(
                    "A calibration point must have 10 fields (f, e00 re/im, e11 re/im, T re/im, check, residual); "
                    + "found " + t.Length + ".");
            var p = new VnaProfilePoint();
            p.FreqHz = ParseDouble(t[1], "frequency");
            p.Directivity = new Complex(ParseDouble(t[2], "e00"), ParseDouble(t[3], "e00"));
            p.SourceMatch = new Complex(ParseDouble(t[4], "e11"), ParseDouble(t[5], "e11"));
            p.Tracking = new Complex(ParseDouble(t[6], "T"), ParseDouble(t[7], "T"));
            p.HasCheck = t[8] == "1";
            p.CheckResidual = ParseDouble(t[9], "check residual");
            return p;
        }

        private static double ParseDouble(string text, string what)
        {
            double v;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                throw new InvalidDataException("The value '" + text + "' for " + what + " is not a number.");
            return v;
        }

        private static string G17(double v)
        {
            if (double.IsNaN(v)) return "nan";
            if (double.IsPositiveInfinity(v)) return "inf";
            if (double.IsNegativeInfinity(v)) return "-inf";
            return v.ToString("G17", CultureInfo.InvariantCulture);
        }

        private static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "\\r");
        }

        private static string Unescape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\n", "\n").Replace("\\r", "\r").Replace("\\\\", "\\");
        }

        private static void SplitHash(string text, out string body, out string hash)
        {
            const string marker = "integrity_fnv1a64=";
            int at = text.LastIndexOf(marker, StringComparison.Ordinal);
            if (at < 0)
                throw new InvalidDataException(
                    "The calibration profile has no integrity line; it may be a different file format "
                    + "or a truncated write.");
            body = text.Substring(0, at);
            string tail = text.Substring(at + marker.Length).Trim();
            int nl = tail.IndexOf('\n');
            hash = (nl >= 0 ? tail.Substring(0, nl) : tail).Trim();
            if (hash.Length == 0)
                throw new InvalidDataException("The calibration profile's integrity line is empty.");
        }

        /// <summary>FNV-1a-64 over the UTF-8 bytes, lowercase hex. The same
        /// construction the repository's calibration certificates use, so a
        /// reader of one convention can verify the other.</summary>
        internal static string Fnv1a64Hex(string text)
        {
            const ulong offset = 14695981039346656037UL;
            const ulong prime = 1099511628211UL;
            byte[] bytes = Encoding.UTF8.GetBytes(text ?? "");
            ulong h = offset;
            for (int i = 0; i < bytes.Length; i++)
            {
                h ^= bytes[i];
                h *= prime;
            }
            return h.ToString("x16", CultureInfo.InvariantCulture);
        }
    }
}
