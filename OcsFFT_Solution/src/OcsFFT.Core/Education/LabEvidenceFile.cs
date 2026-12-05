// =====================================================================
// ENF OcsFFT — Core / Education / LabEvidenceFile.cs
// ---------------------------------------------------------------------
// R692 — the bridge that lets a MEASURED record reach a student's answer
// without the student typing the word "measured".
//
// The rule LabJourney enforces is that an answer is evidenced only when a
// RECORD EXISTS. Until now the only way to get a record into a journey was
// for the code to construct one, which is fine inside a test and useless
// in a lab. This file is the missing middle: an instrument that has just
// measured something writes a small text file, and the player reads it.
//
// WHY A TEXT FILE AND NOT A FLAG IN THE SESSION
//   A flag would be set by the window that also grades the work — a report
//   cannot audit its own author. A file is different in three ways that
//   matter, and each one is checked on read rather than trusted:
//
//   1. It carries WHO measured it (instrument, serial, calibration state),
//      so the report can say what the number came from.
//   2. It carries the uncertainty budget, so a number without one is
//      visibly undeclared instead of silently zero.
//   3. It carries a checksum, so a file edited by hand after the fact —
//      the obvious way to turn a 3 dB loss into a 1 dB loss — is detected
//      rather than believed.
//
// The checksum is NOT a signature and cannot prove the file came from the
// instrument. It proves the file has not changed since it was written.
// That is a much smaller claim and it is the true one; confusing the two
// is how "tamper-evident" quietly becomes "authentic".
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.Core.Education
{
    /// <summary>One measured quantity, portable, checksummed, and refusing to
    /// pretend it is more than it is.</summary>
    public sealed class LabEvidenceFile
    {
        /// <summary>Format marker and version. A reader that does not know the
        /// version refuses the file instead of guessing at its meaning.</summary>
        public string Format = "ENF-EVIDENCE-1";

        /// <summary>What was measured, e.g. "S11 magnitude at the DUT connector".</summary>
        public string Measurand = "";
        /// <summary>The value, in <see cref="Unit"/>.</summary>
        public double Value = double.NaN;
        public string Unit = "";

        /// <summary>Which instrument produced it, e.g. "ENF board + series-resistor VNA".</summary>
        public string Instrument = "";
        /// <summary>Instrument serial or asset tag. Empty is allowed and reported
        /// as missing: an unattributed number is still a number, but the report
        /// must not imply an identity that was never supplied.</summary>
        public string InstrumentSerial = "";
        /// <summary>Calibration state at the moment of measurement, verbatim:
        /// "OSL solved at the reference plane", "uncalibrated", etc.</summary>
        public string CalibrationState = "";

        /// <summary>When, as a free string. Parsing a date here would add a
        /// failure mode without adding a fact the report needs.</summary>
        public string TakenAt = "";

        /// <summary>The uncertainty budget, as (quantity, standard uncertainty,
        /// unit, source) rows. Stored as rows rather than a single number so the
        /// report can name the dominant term — which is the only part of a budget
        /// a reader acts on.</summary>
        public List<UncertaintyTerm> Terms = new List<UncertaintyTerm>();

        /// <summary>Coverage factor used for the expanded uncertainty.</summary>
        public double CoverageFactor = 2.0;

        /// <summary>Free-text caveat from the instrument layer: "measured through
        /// a series reference resistor; no directional coupler is present" is the
        /// kind of sentence this exists for.</summary>
        public string Caveat = "";

        /// <summary>FNV-1a over the canonical body. Empty before sealing.</summary>
        public string Checksum = "";

        /// <summary>The exact text the checksum covers: everything except the
        /// checksum line itself, in a fixed field order. Writing it from one
        /// place is what makes the checksum reproducible.</summary>
        public string CanonicalBody()
        {
            var sb = new StringBuilder();
            sb.Append("format=").Append(Format).Append('\n');
            sb.Append("measurand=").Append(Measurand).Append('\n');
            sb.Append("value=").Append(Value.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("unit=").Append(Unit).Append('\n');
            sb.Append("instrument=").Append(Instrument).Append('\n');
            sb.Append("serial=").Append(InstrumentSerial).Append('\n');
            sb.Append("calibration=").Append(CalibrationState).Append('\n');
            sb.Append("taken=").Append(TakenAt).Append('\n');
            sb.Append("coverage=").Append(CoverageFactor.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("caveat=").Append(Caveat).Append('\n');
            for (int i = 0; i < Terms.Count; i++)
            {
                UncertaintyTerm t = Terms[i];
                sb.Append("term=").Append(t.Quantity).Append('|')
                  .Append(t.StandardUncertainty.ToString("R", CultureInfo.InvariantCulture)).Append('|')
                  .Append(t.Unit).Append('|')
                  .Append(t.Source).Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>FNV-1a 64 over the UTF-8 bytes of the canonical body, in hex.
        /// Chosen because it is ten lines, has no dependencies, and — crucially —
        /// is easy to reimplement in any language, so a student or a teacher can
        /// verify the file without this program.</summary>
        public static string ComputeChecksum(string body)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(body ?? "");
            ulong hash = 14695981039346656037UL;
            for (int i = 0; i < bytes.Length; i++)
            {
                hash ^= bytes[i];
                hash *= 1099511628211UL;
            }
            return hash.ToString("x16", CultureInfo.InvariantCulture);
        }

        /// <summary>Seal: compute and store the checksum. Called by the writer.</summary>
        public void Seal()
        {
            Checksum = ComputeChecksum(CanonicalBody());
        }

        /// <summary>Full file text: the canonical body plus the checksum line.</summary>
        public string ToText()
        {
            var sb = new StringBuilder();
            sb.Append(CanonicalBody());
            sb.Append("checksum=").Append(Checksum).Append('\n');
            return sb.ToString();
        }

        /// <summary>Build a record for the journey engine. The record's Measurand,
        /// Unit, Value, Conditions and Terms all come from this file — nothing is
        /// invented where the file was silent.</summary>
        public RfMeasurementRecord ToRecord()
        {
            var rec = new RfMeasurementRecord
            {
                Measurand = Measurand,
                Unit = Unit,
                Value = Value,
                CoverageFactor = CoverageFactor
            };
            // Field names taken from MeasurementConditions, not guessed: the
            // calibration field is CalibrationOf and the free-text field is Notes.
            rec.Conditions.Instrument = Instrument;
            rec.Conditions.InstrumentSerial = InstrumentSerial;
            rec.Conditions.CalibrationOf = CalibrationState;
            rec.Conditions.Notes = Caveat;
            for (int i = 0; i < Terms.Count; i++) rec.Terms.Add(Terms[i]);
            return rec;
        }

        /// <summary>Read a file. Every failure speaks plainly and names the line,
        /// because a student debugging a lab file has no other information.</summary>
        public static LabEvidenceFile Parse(string text)
        {
            if (text == null) throw new ArgumentNullException("text");
            var f = new LabEvidenceFile();
            bool sawFormat = false;
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var body = new StringBuilder();
            string storedChecksum = "";

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.Length == 0) continue;

                if (line.StartsWith("checksum=", StringComparison.Ordinal))
                {
                    storedChecksum = line.Substring("checksum=".Length).Trim();
                    continue;
                }
                body.Append(line).Append('\n');

                int eq = line.IndexOf('=');
                if (eq <= 0)
                    throw new FormatException("line " + (i + 1)
                        + " is not a key=value pair: '" + line + "'");
                string key = line.Substring(0, eq);
                string val = line.Substring(eq + 1);

                switch (key)
                {
                    case "format":
                        f.Format = val;
                        sawFormat = true;
                        if (val != "ENF-EVIDENCE-1")
                            throw new FormatException("this file says it is version '" + val
                                + "' but this reader only knows ENF-EVIDENCE-1. "
                                + "Refusing rather than guessing at the meaning.");
                        break;
                    case "measurand": f.Measurand = val; break;
                    case "value": f.Value = ParseDouble("value", val, i + 1); break;
                    case "unit": f.Unit = val; break;
                    case "instrument": f.Instrument = val; break;
                    case "serial": f.InstrumentSerial = val; break;
                    case "calibration": f.CalibrationState = val; break;
                    case "taken": f.TakenAt = val; break;
                    case "coverage": f.CoverageFactor = ParseDouble("coverage", val, i + 1); break;
                    case "caveat": f.Caveat = val; break;
                    case "term":
                    {
                        string[] parts = val.Split('|');
                        if (parts.Length != 4)
                            throw new FormatException("line " + (i + 1)
                                + ": a term needs quantity|uncertainty|unit|source, got '"
                                + val + "'");
                        f.Terms.Add(new UncertaintyTerm
                        {
                            Quantity = parts[0],
                            StandardUncertainty = ParseDouble("term uncertainty", parts[1], i + 1),
                            Unit = parts[2],
                            Source = parts[3]
                        });
                        break;
                    }
                    default:
                        // An unknown key is a REFUSAL, not a warning: a file written
                        // by a newer version may mean something by it that this
                        // reader would silently drop, and dropping evidence is the
                        // one thing an evidence reader must never do.
                        throw new FormatException("line " + (i + 1)
                            + " has a key this reader does not know: '" + key + "'");
                }
            }

            if (!sawFormat)
                throw new FormatException("the file has no format line; "
                    + "it is not an evidence file, whatever else it may be.");
            if (storedChecksum.Length == 0)
                throw new FormatException("the file has no checksum. "
                    + "An unsealed evidence file cannot be distinguished from one "
                    + "that was edited after writing, so it is refused.");
            f.Checksum = storedChecksum;

            string actual = ComputeChecksum(body.ToString());
            if (!string.Equals(actual, storedChecksum, StringComparison.OrdinalIgnoreCase))
                throw new FormatException("the checksum does not match: the file says "
                    + storedChecksum + " but its contents hash to " + actual
                    + ". The file was edited after it was written, or damaged. "
                    + "Either way this number is not what the instrument recorded.");

            if (double.IsNaN(f.Value))
                throw new FormatException("the file carries no value.");
            return f;
        }

        private static double ParseDouble(string what, string text, int line)
        {
            double v;
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                return v;
            throw new FormatException("line " + line + ": the " + what + " '" + text
                + "' is not a number. Decimal points are '.', not ','.");
        }
    }
}
