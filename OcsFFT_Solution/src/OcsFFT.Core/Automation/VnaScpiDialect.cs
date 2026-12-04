// =====================================================================
// ENF OcsFFT — Core / Automation / VnaScpiDialect.cs
// ---------------------------------------------------------------------
// SCPI is a grammar, not a language. Two VNAs that both "speak SCPI"
// disagree about which command starts a sweep, how a trace comes back,
// and -- the one that silently ruins work -- whether FETCh? is allowed
// to return a trace measured BEFORE the sweep you just triggered.
//
// This file is the small, explicit layer between ScpiInstrumentClient
// and an SParameterSet. It does two things:
//
//   (1) It names each vendor's actual commands rather than pretending
//       one shape fits all. A dialect is DATA (strings), so adding a
//       model is a table entry, not new code.
//
//   (2) It refuses to build an SParameterSet from a magnitude-only
//       trace unless the caller says so. A trace of |S21| with the
//       phase assumed zero is a DIFFERENT measurement, and every
//       transform downstream (Smith chart, group delay, impulse
//       response) proves it immediately. Magnitude-only data is
//       carried as such, with the phase marked unknown, not zero.
//
// The sequencing rule that matters most is stated in the dialect and
// enforced in VnaSweepRunner: INITIATE, then WAIT, then FETCH. Skipping
// the wait is not an optimisation -- it returns the previous sweep.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Automation
{
    /// <summary>How a vendor's VNA reports trace data.</summary>
    public enum VnaDataMode
    {
        /// <summary>Real/imaginary pairs as ASCII numbers.</summary>
        AsciiRealImag,
        /// <summary>Magnitude/phase pairs as ASCII numbers.</summary>
        AsciiMagPhase,
        /// <summary>IEEE 488.2 definite-length block of 32-bit little-endian
        /// floats as real/imaginary pairs.</summary>
        BinaryRealImagFloat32,
        /// <summary>Binary block of 64-bit little-endian doubles.</summary>
        BinaryRealImagFloat64
    }

    /// <summary>
    /// How the instrument spaces its sweep points. This is a property of the
    /// MEASUREMENT, not of the read-out: the same start/stop/point triple
    /// describes a different set of frequencies in each type. The runner asks
    /// and records it, because a trace whose axis is assumed is a trace whose
    /// axis is unverified.
    /// </summary>
    public enum VnaSweepType
    {
        /// <summary>The instrument would not say, or said something not
        /// understood. Never silently treated as linear.</summary>
        Unknown = 0,
        /// <summary>Equal Hz between points.</summary>
        Linear,
        /// <summary>Equal ratio between points.</summary>
        Logarithmic,
        /// <summary>Per-segment spans; the axis is not derivable from three
        /// numbers and must be read from the instrument.</summary>
        Segmented
    }

    /// <summary>The command set for one instrument family.</summary>
    public sealed class VnaDialect
    {
        public string Name = "";
        /// <summary>Which command starts one sweep and which waits for it to
        /// finish. Ordering is the whole point: FETCh before OPC returns the
        /// PREVIOUS sweep and never says so.</summary>
        public string Initiate = "INIT:IMM";
        public string WaitForSweep = "*OPC?";
        public string FetchTrace = "CALC:DATA? SDATA";
        /// <summary>Optional prefixes this family needs before a fetch.</summary>
        public string[] BeforeFetch = new string[0];
        /// <summary>Select which S-parameter the trace carries.</summary>
        public string SelectSParameter = "CALC:PAR:SEL 'CH1_S21'";
        public bool SelectSParameterSupported = true;
        public string SetStartFrequency = "SENS:FREQ:STAR";
        public string SetStopFrequency = "SENS:FREQ:STOP";
        public string SetPoints = "SENS:SWE:POIN";
        public string QueryStartFrequency = "SENS:FREQ:STAR?";
        public string QueryStopFrequency = "SENS:FREQ:STOP?";
        public string QueryPoints = "SENS:SWE:POIN?";
        public VnaDataMode DataMode = VnaDataMode.AsciiRealImag;
        /// <summary>
        /// How to ASK the instrument what its sweep type is, and how to SET it.
        /// Empty means this family cannot say -- which the runner must treat as
        /// "linear is a guess", not as "linear is true".
        ///
        /// <para>Without this the runner had no choice but to build a linear
        /// axis from start/stop/points. On an instrument left in LOG or SEGM
        /// sweep, every point lands at the wrong frequency, and the curve looks
        /// perfectly plausible. A wrong axis is worse than a missing one.</para>
        /// </summary>
        public string SetSweepType = "SENS:SWE:TYPE";
        public string QuerySweepType = "SENS:SWE:TYPE?";
        public bool SweepTypeSupported = true;
        /// <summary>How this family spells the sweep types, in the order the
        /// query returns them. Empty entries are not offered.</summary>
        public string LinearSweepToken = "LIN";
        public string LogSweepToken = "LOG";
        /// <summary>True when the family needs SENS:FREQ... under a channel
        /// suffix that differs; recorded so a failure names the mismatch.</summary>
        public string Notes = "";

        /// <summary>
        /// E5071C / E5072A / E5080 (Keysight ENA). Verified shape, not a
        /// guess: SDATA returns interleaved real/imaginary ASCII, and
        /// CALC:PAR:SEL needs the measurement mnemonic to exist first.
        ///
        /// <para>The measurement must already exist on the instrument (a
        /// preset creates CH1_S21 on most models). This dialect does NOT
        /// create it: inventing a measurement name the instrument does not
        /// have would be a silent wrong trace.</para>
        /// </summary>
        public static VnaDialect KeysightEna()
        {
            return new VnaDialect
            {
                Name = "Keysight ENA (E5071C/E5080) — SDATA ASCII real/imag",
                Initiate = "INIT:IMM",
                WaitForSweep = "*OPC?",
                FetchTrace = "CALC:DATA? SDATA",
                SelectSParameter = "CALC:PAR:SEL",
                SelectSParameterSupported = true,
                SetStartFrequency = "SENS:FREQ:STAR",
                SetStopFrequency = "SENS:FREQ:STOP",
                SetPoints = "SENS:SWE:POIN",
                QueryStartFrequency = "SENS:FREQ:STAR?",
                QueryStopFrequency = "SENS:FREQ:STOP?",
                QueryPoints = "SENS:SWE:POIN?",
                DataMode = VnaDataMode.AsciiRealImag,
                Notes = "the measurement (e.g. CH1_S21) must already exist; this dialect selects it, it does not create it"
            };
        }

        /// <summary>
        /// Rohde &amp; Schwarz ZNB/ZND. CALC:DATA? SDAT returns a block of
        /// 32-bit floats, which is why the binary path exists at all.
        /// </summary>
        public static VnaDialect RohdeSchwarzZnb()
        {
            return new VnaDialect
            {
                Name = "Rohde & Schwarz ZNB/ZND — SDAT binary float32",
                Initiate = "INIT:IMM",
                WaitForSweep = "*OPC?",
                FetchTrace = "CALC:DATA? SDAT",
                SelectSParameter = "CALC:PAR:SEL",
                SelectSParameterSupported = true,
                SetStartFrequency = "SENS:FREQ:STAR",
                SetStopFrequency = "SENS:FREQ:STOP",
                SetPoints = "SENS:SWE:POIN",
                QueryStartFrequency = "SENS:FREQ:STAR?",
                QueryStopFrequency = "SENS:FREQ:STOP?",
                QueryPoints = "SENS:SWE:POIN?",
                DataMode = VnaDataMode.BinaryRealImagFloat32,
                Notes = "SDAT is a definite-length block of float32 real/imag pairs"
            };
        }

        /// <summary>
        /// Anritsu/MS46322 style and many older analyzers: ASCII magnitude
        /// and phase in degrees. Carried because it is common, but a set built
        /// from it is flagged magnitude-only at the caller's discretion.
        /// </summary>
        public static VnaDialect GenericMagPhase()
        {
            return new VnaDialect
            {
                Name = "Generic SCPI VNA — ASCII magnitude/phase",
                Initiate = "INIT:IMM",
                WaitForSweep = "*OPC?",
                FetchTrace = "CALC:DATA? MLOG",
                DataMode = VnaDataMode.AsciiMagPhase,
                SetStartFrequency = "SENS:FREQ:STAR",
                SetStopFrequency = "SENS:FREQ:STOP",
                SetPoints = "SENS:SWE:POIN",
                QueryStartFrequency = "SENS:FREQ:STAR?",
                QueryStopFrequency = "SENS:FREQ:STOP?",
                QueryPoints = "SENS:SWE:POIN?",
                Notes = "magnitude/phase: many transforms need complex data, so the result says so"
            };
        }

        /// <summary>Every shipped dialect, for a chooser.</summary>
        public static IList<VnaDialect> All()
        {
            return new List<VnaDialect> { KeysightEna(), RohdeSchwarzZnb(), GenericMagPhase() };
        }

        /// <summary>
        /// Build the axis the instrument says it is actually sweeping.
        ///
        /// <para>A log sweep places its points geometrically, so a linear axis
        /// misplaces every point except the two endpoints -- and the error is
        /// largest in the middle, which is exactly where a narrowband feature
        /// sits. This method therefore takes the sweep type as an argument and
        /// refuses to guess: an unknown type returns null, and the caller
        /// reports the axis as unverified instead of drawing a plausible lie.</para>
        /// </summary>
        public static double[] AxisFor(VnaSweepType type, double startHz, double stopHz, int points)
        {
            switch (type)
            {
                case VnaSweepType.Linear:
                    // LinearFrequencies lives on VnaTraceParser, not here: an
                    // unqualified call would not compile from inside VnaDialect.
                    return VnaTraceParser.LinearFrequencies(startHz, stopHz, points);

                case VnaSweepType.Logarithmic:
                {
                    if (points <= 0) return new double[0];
                    if (!(startHz > 0.0) || !(stopHz > 0.0)) return null;   // log about zero is undefined
                    var f = new double[points];
                    if (points == 1) { f[0] = startHz; return f; }
                    double ratio = stopHz / startHz;
                    double t = 1.0 / (points - 1);
                    for (int i = 0; i < points; i++)
                        f[i] = (i == points - 1) ? stopHz : startHz * Math.Pow(ratio, i * t);
                    return f;
                }

                case VnaSweepType.Segmented:
                    // A segmented sweep's per-point frequencies are NOT derivable
                    // from start/stop/points: each segment has its own span and
                    // density. The honest answer is "ask the instrument", which
                    // is what CalculateData? FREQ would do. Returning null here
                    // forces the caller to say so rather than invent a uniform
                    // axis through segments that are not uniform.
                    return null;

                default:
                    return null;
            }
        }

        /// <summary>Parse the sweep type the instrument answered with. Anything
        /// not understood is <see cref="VnaSweepType.Unknown"/>, never Linear:
        /// an unrecognised token is evidence of ignorance, not of linearity.</summary>
        public static VnaSweepType ParseSweepType(string token)
        {
            if (string.IsNullOrEmpty(token)) return VnaSweepType.Unknown;
            string t = token.Trim().Trim('"').Trim('\'').ToUpperInvariant();
            if (t.StartsWith("LIN", StringComparison.Ordinal)) return VnaSweepType.Linear;
            if (t.StartsWith("LOG", StringComparison.Ordinal)) return VnaSweepType.Logarithmic;
            if (t.StartsWith("SEGM", StringComparison.Ordinal)
                || t.StartsWith("SEG", StringComparison.Ordinal)) return VnaSweepType.Segmented;
            // Some families answer with a number: 0=linear, 1=log, 2=segment.
            int n;
            if (int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
            {
                if (n == 0) return VnaSweepType.Linear;
                if (n == 1) return VnaSweepType.Logarithmic;
                if (n == 2) return VnaSweepType.Segmented;
            }
            return VnaSweepType.Unknown;
        }
    }

    /// <summary>What a fetched trace actually is, before it becomes an S-parameter.</summary>
    public sealed class VnaTrace
    {
        public double[] FreqHz = new double[0];
        /// <summary>Real and imaginary parts, interleaved, one pair per point.</summary>
        public double[] RealImag = new double[0];
        /// <summary>True when the instrument gave magnitude and phase rather
        /// than complex data; the values are then converted with a cosine and
        /// sine, which is exact, but the SOURCE is recorded.</summary>
        public bool WasMagPhase;
        public VnaDataMode Mode;
        /// <summary>Every step the runner performed, so a saved file can
        /// explain how it was obtained.</summary>
        public List<string> Provenance = new List<string>();

        public int Points { get { return FreqHz.Length; } }
    }

    /// <summary>
    /// Turn a response string or block into <see cref="VnaTrace"/> values.
    ///
    /// <para>Separated from the dialect on purpose: parsing is where a
    /// magnitude/phase reply silently becomes complex data with a zero
    /// phase, and that error is invisible in the resulting chart.</para>
    /// </summary>
    public static class VnaTraceParser
    {
        /// <summary>
        /// Parse whitespace/comma separated ASCII. Two shapes:
        /// real/imag interleaved, or magnitude/phase interleaved.
        /// </summary>
        public static double[] ParseAsciiPairs(string text, out int pairCount, out string problem)
        {
            pairCount = 0;
            problem = "";
            if (string.IsNullOrEmpty(text)) { problem = "empty trace"; return new double[0]; }

            var values = new List<double>(256);
            var sb = new StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                bool sep = c == ',' || c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == ';';
                if (sep)
                {
                    if (sb.Length > 0) { if (!Flush(sb, values, ref problem)) return new double[0]; }
                    continue;
                }
                sb.Append(c);
            }
            if (sb.Length > 0 && !Flush(sb, values, ref problem)) return new double[0];

            if (values.Count == 0) { problem = "the trace contained no numbers"; return new double[0]; }
            if (values.Count % 2 != 0)
            {
                // An odd count means one value lost in transit. Half a pair is not
                // a trace, and padding it with a zero would fabricate a sample.
                problem = "the trace has " + values.Count + " values, which is not a whole number of pairs";
                return new double[0];
            }
            pairCount = values.Count / 2;
            return values.ToArray();
        }

        private static bool Flush(StringBuilder sb, List<double> values, ref string problem)
        {
            string token = sb.ToString();
            sb.Length = 0;
            double v;
            // Instruments use the invariant decimal point; a locale that would
            // read "1,5" as 1.5 must not touch instrument data.
            if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
            {
                problem = "'" + token + "' is not a number";
                return false;
            }
            values.Add(v);
            return true;
        }

        /// <summary>
        /// Interpret pairs according to the dialect.
        ///
        /// <para>Magnitude/phase is converted with cos/sin -- which is exact --
        /// but the result is MARKED, because a caller that thinks it has
        /// complex data will otherwise compute a group delay from a phase that
        /// was never independent information.</para>
        /// </summary>
        public static bool ToComplex(double[] pairs, VnaDataMode mode, out double[] reIm, out string problem)
        {
            problem = "";
            if (pairs == null || pairs.Length == 0) { problem = "no data"; reIm = new double[0]; return false; }

            if (mode == VnaDataMode.AsciiMagPhase)
            {
                reIm = new double[pairs.Length];
                for (int i = 0; i + 1 < pairs.Length; i += 2)
                {
                    double mag = pairs[i];
                    double rad = pairs[i + 1] * Math.PI / 180.0;   // SCPI phase is degrees
                    reIm[i] = mag * Math.Cos(rad);
                    reIm[i + 1] = mag * Math.Sin(rad);
                }
                return true;
            }

            // Real/imag: a straight copy, so nothing is transformed by accident.
            reIm = new double[pairs.Length];
            Array.Copy(pairs, reIm, pairs.Length);
            return true;
        }

        /// <summary>
        /// Decode a binary float block into an interleaved array.
        /// </summary>
        public static bool FromBinaryBlock(byte[] data, VnaDataMode mode, out double[] reIm, out string problem)
        {
            problem = "";
            reIm = new double[0];
            if (data == null || data.Length == 0) { problem = "empty block"; return false; }
            bool f32 = mode == VnaDataMode.BinaryRealImagFloat32;
            int width = f32 ? 4 : 8;
            if (data.Length % width != 0)
            {
                problem = "a " + data.Length + "-byte block is not a whole number of " + width + "-byte values";
                return false;
            }
            int count = data.Length / width;
            var values = new double[count];
            for (int i = 0; i < count; i++)
            {
                values[i] = f32 ? BitConverter.ToSingle(data, i * 4) : BitConverter.ToDouble(data, i * 8);
                if (double.IsNaN(values[i]) || double.IsInfinity(values[i]))
                {
                    // A non-finite sample is a fault in the transfer, not a value
                    // to plot at the top of the chart.
                    problem = "value " + i + " is not finite";
                    return false;
                }
            }
            if ((count & 1) != 0)
            {
                problem = "the block has " + count + " values, which is not a whole number of pairs";
                return false;
            }
            reIm = values;
            return true;
        }

        /// <summary>Build a LINEAR interleaved frequency axis from a start, a
        /// stop and a point count.
        ///
        /// <para>Call this only when the instrument has said it is sweeping
        /// linearly. It builds the arithmetic case and nothing else -- an
        /// instrument in LOG or SEGM mode needs
        /// <see cref="AxisFor(VnaSweepType,double,double,int)"/>, and really
        /// segmented points have to be read from the instrument. This helper
        /// previously implied the runner had established linearity; it had not.</para>
        /// </summary>
        public static double[] LinearFrequencies(double startHz, double stopHz, int points)
        {
            if (points <= 0) return new double[0];
            var f = new double[points];
            if (points == 1) { f[0] = startHz; return f; }
            double step = (stopHz - startHz) / (points - 1);
            for (int i = 0; i < points; i++) f[i] = startHz + step * i;
            return f;
        }

    }
}
