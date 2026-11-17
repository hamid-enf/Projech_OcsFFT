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

            double freqScale = 1e9; // GHz default
            string dataType = "S";
            string format = "MA";
            var refZ = new List<double> { 50.0 };
            int ports = portCountHint.HasValue ? portCountHint.Value : 0;
            string matrixFormat = "FULL";
            string twoPortOrder = "21_12";
            int declaredFreqCount = -1;
            bool inInformationBlock = false;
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
                    if (seenOption) continue;
                    seenOption = true;
                    ParseOptionLine(trimmed.Substring(1), lineNo, out freqScale, out dataType, out format, refZ);
                    if (!string.Equals(dataType, "S", StringComparison.OrdinalIgnoreCase))
                        throw new TouchstoneParseException(lineNo, "Only S-parameter data type is supported (got '" + dataType + "').");
                    continue;
                }

                if (trimmed[0] == '[')
                {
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

                    if (lower.StartsWith("[version]", StringComparison.Ordinal))
                    {
                        string ver = trimmed.Substring("[version]".Length).Trim();
                        if (!string.Equals(ver, "2.0", StringComparison.Ordinal)
                            && !string.Equals(ver, "1.0", StringComparison.Ordinal)
                            && !string.Equals(ver, "1.1", StringComparison.Ordinal))
                            throw new TouchstoneParseException(lineNo, "Unsupported Touchstone [Version] '" + ver + "'.");
                    }
                    else if (lower.StartsWith("[number of ports]", StringComparison.Ordinal))
                    {
                        string val = trimmed.Substring("[number of ports]".Length).Trim();
                        int p;
                        if (!int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out p) || p < 1)
                            throw new TouchstoneParseException(lineNo, "Invalid [Number of Ports] value.");
                        ports = p;
                    }
                    else if (lower.StartsWith("[number of frequencies]", StringComparison.Ordinal))
                    {
                        string val = trimmed.Substring("[number of frequencies]".Length).Trim();
                        int nf;
                        if (!int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out nf) || nf < 1)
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
                        string[] parts = rest.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        refZ.Clear();
                        for (int i = 0; i < parts.Length; i++)
                        {
                            double rz;
                            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out rz) || rz <= 0.0)
                                throw new TouchstoneParseException(lineNo, "Invalid [Reference] impedance '" + parts[i] + "'.");
                            refZ.Add(rz);
                        }
                    }
                    else if (lower.StartsWith("[matrix format]", StringComparison.Ordinal))
                    {
                        matrixFormat = trimmed.Substring("[matrix format]".Length).Trim().ToUpperInvariant();
                    }
                    else if (lower.StartsWith("[end]", StringComparison.Ordinal))
                    {
                        break;
                    }
                    continue;
                }
                if (inInformationBlock) continue;

                string[] partsLine = trimmed.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < partsLine.Length; i++)
                {
                    tokens.Add(new Token { Text = partsLine[i], Line = lineNo });
                }
            }

            if (tokens.Count == 0)
                throw new TouchstoneParseException(1, "No S-parameter data points found.");

            // Infer port count from first frequency line if not specified via [Number of Ports] or hint
            if (ports <= 0)
            {
                int firstLine = tokens[0].Line;
                int countOnFirstLine = 0;
                for (int i = 0; i < tokens.Count && tokens[i].Line == firstLine; i++) countOnFirstLine++;
                if (countOnFirstLine == 3) ports = 1;
                else if (countOnFirstLine == 9) ports = 2;
                else if (countOnFirstLine == 1 + 2 * 9) ports = 3;
                else if (countOnFirstLine == 1 + 2 * 16) ports = 4;
                else
                    throw new TouchstoneParseException(firstLine,
                        "Cannot infer port count from first line (" + countOnFirstLine + " numbers); specify portCountHint or [Number of Ports].");
            }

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
            var freqs = new double[freqCount];
            var sMat = new Complex[freqCount, ports, ports];

            int idx = 0;
            for (int f = 0; f < freqCount; f++)
            {
                double rawFreq = ParseDouble(tokens[idx++]);
                freqs[f] = rawFreq * freqScale;

                if (ports == 2 && matrixFormat == "FULL")
                {
                    Complex s11 = PairToComplex(ParseDouble(tokens[idx++]), ParseDouble(tokens[idx++]), format);
                    Complex second = PairToComplex(ParseDouble(tokens[idx++]), ParseDouble(tokens[idx++]), format);
                    Complex third = PairToComplex(ParseDouble(tokens[idx++]), ParseDouble(tokens[idx++]), format);
                    Complex s22 = PairToComplex(ParseDouble(tokens[idx++]), ParseDouble(tokens[idx++]), format);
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
                            Complex v = PairToComplex(ParseDouble(tokens[idx++]), ParseDouble(tokens[idx++]), format);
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
                            Complex v = PairToComplex(ParseDouble(tokens[idx++]), ParseDouble(tokens[idx++]), format);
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
                            sMat[f, r, c] = PairToComplex(ParseDouble(tokens[idx++]), ParseDouble(tokens[idx++]), format);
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

        /// <summary>Renormalize all ports from uniform current RefZ[0] to newZ0.</summary>
        public static SParameterSet Renormalize(SParameterSet set, double newZ0)
        {
            if (set == null) throw new ArgumentNullException("set");
            if (!(newZ0 > 0.0)) throw new ArgumentOutOfRangeException("newZ0");
            double oldZ0 = (set.RefZ != null && set.RefZ.Length > 0) ? set.RefZ[0] : 50.0;
            double rho = (newZ0 - oldZ0) / (newZ0 + oldZ0);

            int fCount = set.FreqHz.Length;
            int n = set.Ports;
            var outS = new Complex[fCount, n, n];
            var outRef = new double[n];
            for (int p = 0; p < n; p++) outRef[p] = newZ0;

            for (int f = 0; f < fCount; f++)
            {
                if (n == 1)
                {
                    Complex s11 = set.S[f, 0, 0];
                    // S_new = (S_old - rho) / (1 - rho * S_old) using Z_dut = Z0*(1+S)/(1-S)
                    outS[f, 0, 0] = (s11 - rho) / (Complex.One - rho * s11);
                }
                else
                {
                    // S_new = (S_old - rho*I) * inv(I - rho*S_old)
                    var num = new Complex[n, n];
                    var den = new Complex[n, n];
                    for (int r = 0; r < n; r++)
                    {
                        for (int c = 0; c < n; c++)
                        {
                            Complex s = set.S[f, r, c];
                            num[r, c] = r == c ? s - rho : s;
                            den[r, c] = (r == c ? Complex.One : Complex.Zero) - rho * s;
                        }
                    }
                    Complex[,] invDen = InvertComplexMatrix(den, n);
                    Complex[,] prod = MultiplyComplexMatrix(num, invDen, n);
                    for (int r = 0; r < n; r++)
                        for (int c = 0; c < n; c++)
                            outS[f, r, c] = prod[r, c];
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
                    if (!double.TryParse(parts[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out rz) || rz <= 0.0)
                        throw new TouchstoneParseException(lineNo, "Invalid reference impedance.");
                    refZ.Clear();
                    refZ.Add(rz);
                }
            }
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

        private static Complex PairToComplex(double a, double b, string format)
        {
            if (format == "RI") return new Complex(a, b);
            if (format == "MA")
            {
                double rad = b * Math.PI / 180.0;
                return new Complex(a * Math.Cos(rad), a * Math.Sin(rad));
            }
            if (format == "DB")
            {
                double mag = Math.Pow(10.0, a / 20.0);
                double rad = b * Math.PI / 180.0;
                return new Complex(mag * Math.Cos(rad), mag * Math.Sin(rad));
            }
            throw new InvalidOperationException("Unsupported format: " + format);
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
