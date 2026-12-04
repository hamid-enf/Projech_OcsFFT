// =====================================================================
// ENF OcsFFT — Core / Rf / TouchstoneFile.cs
// ---------------------------------------------------------------------
// LX-13.1: IBIS Touchstone 1.x & 2.0 S-parameter parser, writer, and
// multi-port impedance renormalization (zero external dependencies).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Rf
{
    public sealed class TouchstoneParseException : FormatException
    {
        public int LineNumber { get; private set; }

        public TouchstoneParseException(int lineNumber, string message)
            : base("Touchstone line " + lineNumber.ToString(CultureInfo.InvariantCulture) + ": " + message)
        {
            LineNumber = lineNumber;
        }
    }

    public sealed class SParameterSet
    {
        public int Ports;
        public double[] RefZ = { 50.0 };
        public double[] FreqHz = new double[0];
        public Complex[,,] S = new Complex[0, 0, 0];
        public string Comment = "";
    }

    public static class TouchstoneParser
    {
        private struct Token
        {
            public string Text;
            public int Line;
        }

        public static SParameterSet Parse(string text, int? portCountHint = null)
        {
            if (string.IsNullOrWhiteSpace(text))
                throw new TouchstoneParseException(1, "Touchstone content is empty.");

            if (portCountHint.HasValue && (portCountHint.Value < 1 || portCountHint.Value > 64))
                throw new ArgumentOutOfRangeException("portCountHint", "Port count must be 1..64.");

            double freqScale = 1e9; // GHz default
            string dataType = "S";
            string format = "MA";
            var refZ = new List<double> { 50.0 };
            int ports = portCountHint.HasValue ? portCountHint.Value : 0;
            string matrixFormat = "FULL";
            string twoPortOrder = "21_12";
            int declaredFreqCount = -1;
            bool inInformationBlock = false;
            bool inReferenceBlock = false;
            bool inNoiseBlock = false;
            bool isV2 = false;
            double lastSParamFreqHz = double.NaN;
            var comments = new StringBuilder();
            var tokens = new List<Token>();
            bool seenOption = false;

            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int li = 0; li < lines.Length; li++)
            {
                int lineNo = li + 1;
                string raw = lines[li];
                int bang = raw.IndexOf('!');
                if (bang >= 0)
                {
                    string c = raw.Substring(bang + 1).Trim();
                    if (c.Length > 0)
                    {
                        if (comments.Length > 0) comments.AppendLine();
                        comments.Append(c);
                    }
                    raw = raw.Substring(0, bang);
                }

                string trimmed = raw.Trim();
                if (trimmed.Length == 0) continue;

                if (trimmed[0] == '#')
                {
                    inReferenceBlock = false;
                    if (seenOption) continue;
                    seenOption = true;
                    ParseOptionLine(trimmed.Substring(1), lineNo, out freqScale, out dataType, out format, refZ);
                    if (!string.Equals(dataType, "S", StringComparison.OrdinalIgnoreCase))
                        throw new TouchstoneParseException(lineNo, "Only S-parameter data type is supported (got '" + dataType + "').");
                    continue;
                }

                if (trimmed[0] == '[')
                {
                    inReferenceBlock = false;
                    string lower = trimmed.ToLowerInvariant();
                    if (lower.StartsWith("[begin information]", StringComparison.Ordinal))
                    {
                        inInformationBlock = true;
                        continue;
                    }
                    if (lower.StartsWith("[end information]", StringComparison.Ordinal))
                    {
                        inInformationBlock = false;
                        continue;
                    }
                    if (inInformationBlock) continue;

                    if (lower.StartsWith("[noise data]", StringComparison.Ordinal))
                    {
                        inNoiseBlock = true;
                        continue;
                    }
                    if (lower.StartsWith("[network data]", StringComparison.Ordinal))
                    {
                        inNoiseBlock = false;
                        continue;
                    }
                    if (lower.StartsWith("[end]", StringComparison.Ordinal))
                    {
                        break;
                    }
                    if (inNoiseBlock) continue;

                    if (lower.StartsWith("[version]", StringComparison.Ordinal))
                    {
                        string ver = trimmed.Substring("[version]".Length).Trim();
                        if (!string.Equals(ver, "2.0", StringComparison.Ordinal)
                            && !string.Equals(ver, "1.0", StringComparison.Ordinal)
                            && !string.Equals(ver, "1.1", StringComparison.Ordinal))
                            throw new TouchstoneParseException(lineNo, "Unsupported Touchstone [Version] '" + ver + "'.");
                        if (string.Equals(ver, "2.0", StringComparison.Ordinal)) isV2 = true;
                    }
                    else if (lower.StartsWith("[number of ports]", StringComparison.Ordinal))
                    {
                        string val = trimmed.Substring("[number of ports]".Length).Trim();
                        int p;
                        if (!int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out p) || p < 1 || p > 64)
                            throw new TouchstoneParseException(lineNo, "Invalid [Number of Ports] value (must be 1..64).");
                        if (portCountHint.HasValue && portCountHint.Value != p)
                            throw new TouchstoneParseException(lineNo,
                                "[Number of Ports] " + p + " conflicts with the selected/file port count " + portCountHint.Value + ".");
                        ports = p;
                    }
                    else if (lower.StartsWith("[number of frequencies]", StringComparison.Ordinal))
                    {
                        string val = trimmed.Substring("[number of frequencies]".Length).Trim();
                        int nf;
                        if (!int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out nf) || nf < 1 || nf > 2000000)
                            throw new TouchstoneParseException(lineNo, "Invalid [Number of Frequencies] value.");
                        declaredFreqCount = nf;
                    }
                    else if (lower.StartsWith("[two-port data order]", StringComparison.Ordinal))
                    {
                        string ord = trimmed.Substring("[two-port data order]".Length).Trim().ToUpperInvariant();
                        if (ord != "12_21" && ord != "21_12")
                            throw new TouchstoneParseException(lineNo, "Invalid [Two-Port Data Order] '" + ord + "' (expected 12_21 or 21_12).");
                        twoPortOrder = ord;
                    }
                    else if (lower.StartsWith("[mixed-mode order]", StringComparison.Ordinal))
                    {
                        throw new TouchstoneParseException(lineNo, "[Mixed-Mode Order] Touchstone files are not supported in single-ended mode.");
                    }
                    else if (lower.StartsWith("[reference]", StringComparison.Ordinal))
                    {
                        string rest = trimmed.Substring("[reference]".Length).Trim();
                        refZ.Clear();
                        if (rest.Length > 0)
                        {
                            ParseReferenceValues(rest, lineNo, refZ);
                        }
                        inReferenceBlock = ports <= 0 || refZ.Count < ports;
                    }
                    else if (lower.StartsWith("[matrix format]", StringComparison.Ordinal))
                    {
                        matrixFormat = trimmed.Substring("[matrix format]".Length).Trim().ToUpperInvariant();
                        if (matrixFormat != "FULL" && matrixFormat != "LOWER" && matrixFormat != "UPPER")
                            throw new TouchstoneParseException(lineNo, "Unsupported [Matrix Format] '" + matrixFormat + "'.");
                    }
                    continue;
                }
                if (inInformationBlock || inNoiseBlock) continue;

                if (inReferenceBlock)
                {
                    ParseReferenceValues(trimmed, lineNo, refZ);
                    if (ports > 0 && refZ.Count >= ports)
                        inReferenceBlock = false;
                    continue;
                }

                string[] partsLine = trimmed.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                // RF-08 fix: v1.1 noise parameters appear as 5-value lines whose frequency does not advance.
                if (!isV2 && !inNoiseBlock && partsLine.Length == 5 && !double.IsNaN(lastSParamFreqHz))
                {
                    double fN;
                    if (double.TryParse(partsLine[0], NumberStyles.Float, CultureInfo.InvariantCulture, out fN))
                    {
                        double fScaled = fN * freqScale;
                        if (!double.IsNaN(fScaled) && !double.IsInfinity(fScaled) && fScaled <= lastSParamFreqHz + 1e-12)
                        {
                            inNoiseBlock = true;
                            continue;
                        }
                    }
                }
                if (inNoiseBlock) continue;
                if (partsLine.Length > 0)
                {
                    double fTest;
                    if (double.TryParse(partsLine[0], NumberStyles.Float, CultureInfo.InvariantCulture, out fTest))
                    {
                        double fScaled = fTest * freqScale;
                        if (!double.IsNaN(fScaled) && !double.IsInfinity(fScaled) && fScaled >= 0.0)
                        {
                            bool isNewFreqLine = double.IsNaN(lastSParamFreqHz) || fScaled > lastSParamFreqHz + 1e-9;
                            if (isNewFreqLine) lastSParamFreqHz = fScaled;
                        }
                    }
                }
                for (int i = 0; i < partsLine.Length; i++)
                {
                    tokens.Add(new Token { Text = partsLine[i], Line = lineNo });
                }
            }

            if (refZ.Count == 0)
                throw new TouchstoneParseException(1, "[Reference] section contains no impedance values.");

            if (tokens.Count == 0)
                throw new TouchstoneParseException(1, "No S-parameter data points found.");

            // Touchstone 1.x may wrap one frequency record over several lines, so the
            // total token count alone cannot identify the port count: 1+2n^2 divides the
            // same token count for several n, and a wrong guess silently reinterprets the
            // matrix (a wrapped 2-port file used to be read as 3-point 1-port data).
            // Without a header/hint, a candidate is accepted only when its frequency
            // tokens come out strictly increasing.
            if (ports <= 0)
            {
                int firstLine = tokens[0].Line;
                int countOnFirstLine = 0;
                for (int i = 0; i < tokens.Count && tokens[i].Line == firstLine; i++) countOnFirstLine++;

                int firstLineMatch = 0, smallestValid = 0, validCount = 0;
                for (int cand = 1; cand <= 64; cand++)
                {
                    int vpf;
                    if (string.Equals(matrixFormat, "LOWER", StringComparison.Ordinal)
                        || string.Equals(matrixFormat, "UPPER", StringComparison.Ordinal))
                    {
                        long triangular = 1L + 2L * (cand * (cand + 1) / 2);
                        if (triangular > int.MaxValue) break;
                        vpf = (int)triangular;
                    }
                    else
                    {
                        long full = 1L + 2L * cand * cand;
                        if (full > int.MaxValue) break;
                        vpf = (int)full;
                    }
                    if (tokens.Count % vpf != 0) continue;
                    if (!LooksLikeIncreasingFrequencyRecords(tokens, vpf, freqScale))
                        continue;

                    validCount++;
                    if (smallestValid == 0) smallestValid = cand;
                    if (firstLineMatch == 0
                        && (countOnFirstLine == vpf || countOnFirstLine == 1 + 2 * cand))
                        firstLineMatch = cand;
                }

                if (firstLineMatch != 0)
                {
                    ports = firstLineMatch;
                }
                else if (validCount == 0)
                {
                    throw new TouchstoneParseException(firstLine,
                        "Cannot infer port count from data (" + tokens.Count + " numbers, first line " + countOnFirstLine
                        + "); add [Number of Ports], use a .sNp file extension, or specify portCountHint.");
                }
                else
                {
                    // Genuine ambiguity, e.g. 9 numbers fit a 3-point .s1p and a 1-point
                    // .s2p. Keep the 1-port reading (the previous behaviour) so pasted
                    // S11 data is not silently reinterpreted as a matrix.
                    ports = smallestValid;
                }
            }


            if (ports > 64)
                throw new TouchstoneParseException(1, "Port count exceeds maximum supported limit (64).");
            if (refZ.Count != 1 && refZ.Count != ports)
                throw new TouchstoneParseException(1, "[Reference] count (" + refZ.Count + ") does not match port count (" + ports + ").");

            int entriesPerFreq;
            if (string.Equals(matrixFormat, "LOWER", StringComparison.Ordinal)
                || string.Equals(matrixFormat, "UPPER", StringComparison.Ordinal))
            {
                entriesPerFreq = ports * (ports + 1) / 2;
            }
            else
            {
                entriesPerFreq = ports * ports;
            }
            int valsPerFreq = 1 + 2 * entriesPerFreq;
            if (tokens.Count % valsPerFreq != 0)
            {
                Token last = tokens[tokens.Count - 1];
                throw new TouchstoneParseException(last.Line,
                    "Unexpected token count (" + tokens.Count + ") for " + ports + "-port Touchstone (" + valsPerFreq + " tokens per frequency).");
            }

            int freqCount = tokens.Count / valsPerFreq;
            if (declaredFreqCount > 0 && freqCount != declaredFreqCount)
            {
                throw new TouchstoneParseException(tokens[0].Line,
                    "[Number of Frequencies] declared " + declaredFreqCount + " points but parsed " + freqCount + ".");
            }
            if ((long)freqCount * ports * ports > 10000000L)
            {
                throw new TouchstoneParseException(tokens[0].Line,
                    "S-parameter matrix size exceeds maximum safe allocation limit.");
            }
            var freqs = new double[freqCount];
            var sMat = new Complex[freqCount, ports, ports];

            int idx = 0;
            for (int f = 0; f < freqCount; f++)
            {
                Token freqTok = tokens[idx++];
                double rawFreq = ParseDouble(freqTok);
                double scaledFreq = rawFreq * freqScale;
                if (double.IsNaN(scaledFreq) || double.IsInfinity(scaledFreq) || scaledFreq < 0.0)
                    throw new TouchstoneParseException(freqTok.Line, "Frequency must be finite and non-negative.");
                if (f > 0 && scaledFreq <= freqs[f - 1])
                    throw new TouchstoneParseException(freqTok.Line, "Frequencies must be strictly increasing.");
                freqs[f] = scaledFreq;

                if (ports == 2 && matrixFormat == "FULL")
                {
                    Complex s11 = PairToComplex(tokens[idx++], tokens[idx++], format);
                    Complex second = PairToComplex(tokens[idx++], tokens[idx++], format);
                    Complex third = PairToComplex(tokens[idx++], tokens[idx++], format);
                    Complex s22 = PairToComplex(tokens[idx++], tokens[idx++], format);
                    sMat[f, 0, 0] = s11;
                    if (twoPortOrder == "12_21")
                    {
                        sMat[f, 0, 1] = second; // S12
                        sMat[f, 1, 0] = third;  // S21
                    }
                    else
                    {
                        sMat[f, 1, 0] = second; // S21
                        sMat[f, 0, 1] = third;  // S12
                    }
                    sMat[f, 1, 1] = s22;
                }
                else if (matrixFormat == "LOWER")
                {
                    for (int r = 0; r < ports; r++)
                    {
                        for (int c = 0; c <= r; c++)
                        {
                            Complex v = PairToComplex(tokens[idx++], tokens[idx++], format);
                            sMat[f, r, c] = v;
                            sMat[f, c, r] = v;
                        }
                    }
                }
                else if (matrixFormat == "UPPER")
                {
                    for (int r = 0; r < ports; r++)
                    {
                        for (int c = r; c < ports; c++)
                        {
                            Complex v = PairToComplex(tokens[idx++], tokens[idx++], format);
                            sMat[f, r, c] = v;
                            sMat[f, c, r] = v;
                        }
                    }
                }
                else
                {
                    for (int r = 0; r < ports; r++)
                    {
                        for (int c = 0; c < ports; c++)
                        {
                            sMat[f, r, c] = PairToComplex(tokens[idx++], tokens[idx++], format);
                        }
                    }
                }
            }

            var finalRefZ = new double[ports];
            for (int p = 0; p < ports; p++)
            {
                finalRefZ[p] = p < refZ.Count ? refZ[p] : refZ[0];
            }

            return new SParameterSet
            {
                Ports = ports,
                RefZ = finalRefZ,
                FreqHz = freqs,
                S = sMat,
                Comment = comments.ToString()
            };
        }

        public static string Write(SParameterSet set)
        {
            if (set == null) throw new ArgumentNullException("set");
            if (set.Ports < 1) throw new ArgumentOutOfRangeException("set", "Ports must be >= 1.");
            int fCount = set.FreqHz != null ? set.FreqHz.Length : 0;

            var sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(set.Comment))
            {
                string[] clines = set.Comment.Replace("\r\n", "\n").Split('\n');
                for (int i = 0; i < clines.Length; i++) sb.Append("! ").AppendLine(clines[i]);
            }

            double z0 = (set.RefZ != null && set.RefZ.Length > 0) ? set.RefZ[0] : 50.0;
            sb.AppendLine("[Version] 2.0");
            sb.Append("# HZ S RI R ").AppendLine(z0.ToString("G17", CultureInfo.InvariantCulture));
            sb.Append("[Number of Ports] ").AppendLine(set.Ports.ToString(CultureInfo.InvariantCulture));
            if (set.Ports == 2)
                sb.AppendLine("[Two-Port Data Order] 21_12");
            sb.Append("[Number of Frequencies] ").AppendLine(fCount.ToString(CultureInfo.InvariantCulture));
            if (set.RefZ != null && set.RefZ.Length > 0)
            {
                sb.Append("[Reference]");
                for (int p = 0; p < set.Ports; p++)
                {
                    double rz = p < set.RefZ.Length ? set.RefZ[p] : z0;
                    sb.Append(' ').Append(rz.ToString("G17", CultureInfo.InvariantCulture));
                }
                sb.AppendLine();
            }
            sb.AppendLine("[Network Data]");

            for (int f = 0; f < fCount; f++)
            {
                sb.Append(set.FreqHz[f].ToString("G17", CultureInfo.InvariantCulture));
                if (set.Ports == 2)
                {
                    AppendComplexRi(sb, set.S[f, 0, 0]);
                    AppendComplexRi(sb, set.S[f, 1, 0]);
                    AppendComplexRi(sb, set.S[f, 0, 1]);
                    AppendComplexRi(sb, set.S[f, 1, 1]);
                }
                else
                {
                    for (int r = 0; r < set.Ports; r++)
                    {
                        for (int c = 0; c < set.Ports; c++)
                        {
                            AppendComplexRi(sb, set.S[f, r, c]);
                        }
                    }
                }
                sb.AppendLine();
            }
            sb.AppendLine("[End]");
            return sb.ToString();
        }

        /// <summary>Renormalize all ports from per-port RefZ (power-wave Kurokawa transform) to newZ0.</summary>
        public static SParameterSet Renormalize(SParameterSet set, double newZ0)
        {
            if (set == null) throw new ArgumentNullException("set");
            if (!(newZ0 > 0.0) || double.IsNaN(newZ0) || double.IsInfinity(newZ0))
                throw new ArgumentOutOfRangeException("newZ0");

            int fCount = set.FreqHz.Length;
            int n = set.Ports;
            var oldRef = new double[n];
            var outRef = new double[n];
            var rDiag = new double[n];
            var aDiag = new double[n];
            double defaultZ0 = (set.RefZ != null && set.RefZ.Length > 0) ? set.RefZ[0] : 50.0;
            for (int p = 0; p < n; p++)
            {
                double oz = (set.RefZ != null && p < set.RefZ.Length) ? set.RefZ[p] : defaultZ0;
                if (!(oz > 0.0) || double.IsNaN(oz) || double.IsInfinity(oz))
                    throw new ArgumentOutOfRangeException("set", "Port reference impedance must be positive and finite.");
                oldRef[p] = oz;
                outRef[p] = newZ0;
                double r = (newZ0 - oz) / (newZ0 + oz);
                rDiag[p] = r;
                aDiag[p] = Math.Sqrt(Math.Max(1e-30, 1.0 - r * r));
            }

            var outS = new Complex[fCount, n, n];
            for (int f = 0; f < fCount; f++)
            {
                if (n == 1)
                {
                    Complex s11 = set.S[f, 0, 0];
                    double r0 = rDiag[0];
                    outS[f, 0, 0] = (s11 - r0) / (Complex.One - r0 * s11);
                }
                else
                {
                    // Diagonal power-wave renormalization: S' = A^-1 * (S - R) * (I - R*S)^-1 * A
                    var num = new Complex[n, n];
                    var den = new Complex[n, n];
                    for (int r = 0; r < n; r++)
                    {
                        for (int c = 0; c < n; c++)
                        {
                            Complex s = set.S[f, r, c];
                            num[r, c] = r == c ? s - rDiag[r] : s;
                            den[r, c] = (r == c ? Complex.One : Complex.Zero) - rDiag[r] * s;
                        }
                    }
                    Complex[,] invDen = InvertComplexMatrix(den, n);
                    Complex[,] prod = MultiplyComplexMatrix(num, invDen, n);
                    for (int r = 0; r < n; r++)
                        for (int c = 0; c < n; c++)
                            outS[f, r, c] = prod[r, c] * (aDiag[c] / aDiag[r]);
                }
            }

            return new SParameterSet
            {
                Ports = n,
                RefZ = outRef,
                FreqHz = (double[])set.FreqHz.Clone(),
                S = outS,
                Comment = set.Comment
            };
        }

        private static void ParseReferenceValues(string text, int lineNo, List<double> refZ)
        {
            string[] parts = text.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                double rz;
                if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out rz)
                    || double.IsNaN(rz) || double.IsInfinity(rz) || rz <= 0.0)
                    throw new TouchstoneParseException(lineNo, "Invalid [Reference] impedance '" + parts[i] + "'.");
                refZ.Add(rz);
            }
        }

        private static void ParseOptionLine(string rest, int lineNo,
            out double freqScale, out string dataType, out string format, List<double> refZ)
        {
            freqScale = 1e9;
            dataType = "S";
            format = "MA";
            string[] parts = rest.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string tok = parts[i].ToUpperInvariant();
                if (tok == "HZ") freqScale = 1.0;
                else if (tok == "KHZ") freqScale = 1e3;
                else if (tok == "MHZ") freqScale = 1e6;
                else if (tok == "GHZ") freqScale = 1e9;
                else if (tok == "S" || tok == "Y" || tok == "Z" || tok == "H" || tok == "G") dataType = tok;
                else if (tok == "MA" || tok == "DB" || tok == "RI") format = tok;
                else if (tok == "R")
                {
                    if (i + 1 >= parts.Length)
                        throw new TouchstoneParseException(lineNo, "Missing impedance value after 'R'.");
                    double rz;
                    if (!double.TryParse(parts[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out rz)
                        || double.IsNaN(rz) || double.IsInfinity(rz) || rz <= 0.0)
                        throw new TouchstoneParseException(lineNo, "Invalid reference impedance.");
                    refZ.Clear();
                    refZ.Add(rz);
                }
                else
                {
                    throw new TouchstoneParseException(lineNo, "Unknown option-line token '" + parts[i] + "'.");
                }
            }
        }

        /// <summary>
        /// Header-less Touchstone 1.x inference guard: a candidate port count is only
        /// plausible when every frequency token it would read advances strictly upward.
        /// </summary>
        private static bool LooksLikeIncreasingFrequencyRecords(List<Token> tokens, int valsPerFreq, double freqScale)
        {
            if (valsPerFreq <= 0 || tokens.Count % valsPerFreq != 0) return false;
            int records = tokens.Count / valsPerFreq;
            double last = double.NegativeInfinity;
            for (int r = 0; r < records; r++)
            {
                double raw;
                if (!double.TryParse(tokens[r * valsPerFreq].Text, NumberStyles.Float, CultureInfo.InvariantCulture, out raw))
                    return false;
                double f = raw * freqScale;
                if (double.IsNaN(f) || double.IsInfinity(f) || f < 0.0) return false;
                if (!(f > last)) return false;
                last = f;
            }
            return true;
        }

        private static double ParseDouble(Token t)
        {
            double val;
            if (!double.TryParse(t.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out val)
                || double.IsNaN(val) || double.IsInfinity(val))
            {
                throw new TouchstoneParseException(t.Line, "Invalid floating-point token '" + t.Text + "'.");
            }
            return val;
        }

        private static Complex PairToComplex(Token ta, Token tb, string format)
        {
            double a = ParseDouble(ta);
            double b = ParseDouble(tb);
            Complex res;
            if (format == "RI")
            {
                res = new Complex(a, b);
            }
            else if (format == "MA")
            {
                double rad = b * Math.PI / 180.0;
                res = new Complex(a * Math.Cos(rad), a * Math.Sin(rad));
            }
            else if (format == "DB")
            {
                double mag = Math.Pow(10.0, a / 20.0);
                double rad = b * Math.PI / 180.0;
                res = new Complex(mag * Math.Cos(rad), mag * Math.Sin(rad));
            }
            else
            {
                throw new InvalidOperationException("Unsupported format: " + format);
            }

            if (double.IsNaN(res.Real) || double.IsNaN(res.Imaginary)
                || double.IsInfinity(res.Real) || double.IsInfinity(res.Imaginary))
            {
                throw new TouchstoneParseException(ta.Line, "Converted S-parameter value overflowed floating-point range.");
            }
            return res;
        }

        private static void AppendComplexRi(StringBuilder sb, Complex c)
        {
            sb.Append(' ').Append(c.Real.ToString("G17", CultureInfo.InvariantCulture));
            sb.Append(' ').Append(c.Imaginary.ToString("G17", CultureInfo.InvariantCulture));
        }

        private static Complex[,] MultiplyComplexMatrix(Complex[,] a, Complex[,] b, int n)
        {
            var res = new Complex[n, n];
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++)
                {
                    Complex sum = Complex.Zero;
                    for (int k = 0; k < n; k++) sum += a[i, k] * b[k, j];
                    res[i, j] = sum;
                }
            }
            return res;
        }

        private static Complex[,] InvertComplexMatrix(Complex[,] src, int n)
        {
            var aug = new Complex[n, 2 * n];
            for (int r = 0; r < n; r++)
            {
                for (int c = 0; c < n; c++) aug[r, c] = src[r, c];
                aug[r, n + r] = Complex.One;
            }
            for (int col = 0; col < n; col++)
            {
                int pivot = col;
                double maxMag = aug[col, col].Magnitude;
                for (int r = col + 1; r < n; r++)
                {
                    if (aug[r, col].Magnitude > maxMag)
                    {
                        maxMag = aug[r, col].Magnitude;
                        pivot = r;
                    }
                }
                if (maxMag < 1e-18) throw new InvalidOperationException("Singular renormalization matrix.");
                if (pivot != col)
                {
                    for (int c = 0; c < 2 * n; c++)
                    {
                        Complex t = aug[col, c];
                        aug[col, c] = aug[pivot, c];
                        aug[pivot, c] = t;
                    }
                }
                Complex invDiag = Complex.One / aug[col, col];
                for (int c = 0; c < 2 * n; c++) aug[col, c] *= invDiag;
                for (int r = 0; r < n; r++)
                {
                    if (r == col) continue;
                    Complex f = aug[r, col];
                    for (int c = 0; c < 2 * n; c++) aug[r, c] -= f * aug[col, c];
                }
            }
            var inv = new Complex[n, n];
            for (int r = 0; r < n; r++)
                for (int c = 0; c < n; c++)
                    inv[r, c] = aug[r, n + c];
            return inv;
        }
    }
}
