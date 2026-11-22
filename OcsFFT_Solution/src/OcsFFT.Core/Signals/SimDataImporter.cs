// =====================================================================
// ENF OcsFFT — Core / Signals / SimDataImporter.cs
// ---------------------------------------------------------------------
// LX-05.9: Smart simulation output importer (Vivado FIR Compiler hex,
// CSV, whitespace-delimited logs) with delimiter auto-detection,
// two's-complement fixed-point sign extension, and warning tracking.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class SimImportOptions
    {
        public string Delimiter;           // null => auto-detect
        public string CommentPrefix;       // "#", "%", "//"
        public bool? HasHeaderRow;         // null => auto-detect
        public int XColumn = -1;           // -1 => row index
        public int YColumn = 0;
        public int[] ExtraChannels;
        public SimNumberFormat NumFmt = SimNumberFormat.Float;
        public FixedPointFormat FpFmt = FixedPointFormat.Q15;
        public int SkipRows;
        public int MaxRows;
    }

    public sealed class SimImportResult
    {
        public double[] X = new double[0];
        public double[] Y = new double[0];
        public double[][] ExtraY = new double[0][];
        public int LinesParsed;
        public string[] WarningLines = new string[0];
    }

    public static class SimDataImporter
    {
        public static SimImportOptions AutoDetect(string text)
        {
            var opt = new SimImportOptions { CommentPrefix = "#", XColumn = -1, YColumn = 0 };
            if (string.IsNullOrWhiteSpace(text)) return opt;

            string[] rawLines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var dataLines = new List<string>();
            for (int i = 0; i < rawLines.Length && dataLines.Count < 12; i++)
            {
                string t = rawLines[i].Trim();
                if (t.Length == 0 || t.StartsWith("#", StringComparison.Ordinal)
                    || t.StartsWith("%", StringComparison.Ordinal)
                    || t.StartsWith("//", StringComparison.Ordinal))
                {
                    continue;
                }
                dataLines.Add(t);
            }
            if (dataLines.Count == 0) return opt;

            string[] candidates = { ",", "\t", ";", "|", " " };
            string bestDelim = " ";
            int bestCols = 1;
            for (int c = 0; c < candidates.Length; c++)
            {
                string d = candidates[c];
                int[] counts = new int[dataLines.Count];
                int minC = int.MaxValue, maxC = 0;
                for (int r = 0; r < dataLines.Count; r++)
                {
                    int cols = SplitRow(dataLines[r], d).Length;
                    counts[r] = cols;
                    if (cols < minC) minC = cols;
                    if (cols > maxC) maxC = cols;
                }
                if (minC == maxC && minC > bestCols)
                {
                    bestCols = minC;
                    bestDelim = d;
                }
            }

            opt.Delimiter = bestDelim;
            string[] firstCols = SplitRow(dataLines[0], bestDelim);
            double dummy;
            bool firstNumeric = firstCols.Length > 0
                && double.TryParse(firstCols[0], NumberStyles.Float, CultureInfo.InvariantCulture, out dummy);
            opt.HasHeaderRow = !firstNumeric;
            if (bestCols >= 2)
            {
                opt.XColumn = 0;
                opt.YColumn = 1;
            }
            return opt;
        }

        public static SimImportResult Import(string text, SimImportOptions options = null)
        {
            if (text == null) throw new ArgumentNullException("text");
            SimImportOptions opt = options ?? AutoDetect(text);
            string delim = string.IsNullOrEmpty(opt.Delimiter) ? " " : opt.Delimiter;
            FixedPointFormat fp = opt.FpFmt ?? FixedPointFormat.Q15;

            string[] rawLines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var xs = new List<double>();
            var ys = new List<double>();
            int extraCount = opt.ExtraChannels != null ? opt.ExtraChannels.Length : 0;
            var extras = new List<double>[extraCount];
            for (int e = 0; e < extraCount; e++) extras[e] = new List<double>();
            var warnings = new List<string>();

            bool skippedHeader = false;
            int dataLineIdx = 0;
            for (int li = 0; li < rawLines.Length; li++)
            {
                string t = rawLines[li].Trim();
                if (t.Length == 0) continue;
                if (IsComment(t, opt.CommentPrefix)) continue;

                if (dataLineIdx < opt.SkipRows)
                {
                    dataLineIdx++;
                    continue;
                }
                dataLineIdx++;

                if (opt.HasHeaderRow == true && !skippedHeader)
                {
                    skippedHeader = true;
                    continue;
                }

                string[] cols = SplitRow(t, delim);
                if (opt.YColumn < 0 || opt.YColumn >= cols.Length)
                {
                    warnings.Add("Line " + (li + 1) + ": missing Y column.");
                    continue;
                }

                double yVal;
                if (!TryParseToken(cols[opt.YColumn], opt.NumFmt, fp, out yVal))
                {
                    warnings.Add("Line " + (li + 1) + ": invalid Y token '" + cols[opt.YColumn] + "'.");
                    continue;
                }

                double xVal = xs.Count;
                if (opt.XColumn >= 0 && opt.XColumn < cols.Length)
                {
                    if (!TryParseToken(cols[opt.XColumn], SimNumberFormat.Float, fp, out xVal))
                    {
                        warnings.Add("Line " + (li + 1) + ": invalid X token '" + cols[opt.XColumn] + "'.");
                        continue;
                    }
                }

                xs.Add(xVal);
                ys.Add(yVal);
                for (int e = 0; e < extraCount; e++)
                {
                    int colIdx = opt.ExtraChannels[e];
                    double ev = double.NaN;
                    if (colIdx >= 0 && colIdx < cols.Length)
                        TryParseToken(cols[colIdx], opt.NumFmt, fp, out ev);
                    extras[e].Add(ev);
                }

                if (opt.MaxRows > 0 && ys.Count >= opt.MaxRows) break;
            }

            var extraArr = new double[extraCount][];
            for (int e = 0; e < extraCount; e++) extraArr[e] = extras[e].ToArray();

            return new SimImportResult
            {
                X = xs.ToArray(),
                Y = ys.ToArray(),
                ExtraY = extraArr,
                LinesParsed = ys.Count,
                WarningLines = warnings.ToArray()
            };
        }

        public static SimImportResult ImportVivadoFirOutput(string text, int wordBits = 18, int fracBits = 17)
        {
            var opt = new SimImportOptions
            {
                Delimiter = " ",
                CommentPrefix = "#",
                HasHeaderRow = false,
                XColumn = -1,
                YColumn = 0,
                NumFmt = SimNumberFormat.Hex,
                FpFmt = new FixedPointFormat { WordBits = wordBits, FractionalBits = fracBits, Signed = true }
            };
            return Import(text, opt);
        }

        /// <summary>Import Xilinx .coe file data into SimImportResult.</summary>
        public static SimImportResult ImportCoe(string text, int wordBits = 16, int fracBits = 15, bool signed = true)
        {
            double[] vals = FilterCoefficientExporter.ParseCoeToDoubles(text, wordBits, fracBits, signed);
            var xs = new double[vals.Length];
            for (int i = 0; i < vals.Length; i++) xs[i] = i;
            return new SimImportResult
            {
                X = xs,
                Y = vals,
                LinesParsed = vals.Length,
                WarningLines = new string[0]
            };
        }

        /// <summary>Import packed AXI-Stream Vivado XFFT hex output {Im[W-1:0], Re[W-1:0]} into separate real and imaginary arrays.</summary>
        public static SimImportResult ImportVivadoXfftPackedHex(string text, int partWordBits = 16, int partFracBits = 15, bool signed = true)
        {
            if (text == null) throw new ArgumentNullException("text");
            if (partWordBits < 2 || partWordBits > 31) throw new ArgumentOutOfRangeException("partWordBits");
            int partNibbles = (partWordBits + 3) / 4;
            int totalNibbles = partNibbles * 2;
            double scale = Math.Pow(2.0, partFracBits);

            string[] rawLines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var xs = new List<double>();
            var reList = new List<double>();
            var imList = new List<double>();
            var warnings = new List<string>();

            for (int li = 0; li < rawLines.Length; li++)
            {
                string t = rawLines[li].Trim();
                if (t.Length == 0 || IsComment(t, "#")) continue;
                string[] cols = SplitRow(t, " ");
                string tok = cols[0].Trim().TrimEnd(',', ';');
                if (tok.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) tok = tok.Substring(2);
                if (tok.Length == 0) continue;

                ulong packed;
                if (!ulong.TryParse(tok.PadLeft(totalNibbles, '0'), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out packed))
                {
                    warnings.Add("Line " + (li + 1) + ": invalid packed XFFT hex '" + cols[0] + "'.");
                    continue;
                }

                ulong partMask = (1UL << partWordBits) - 1UL;
                long rawRe = (long)(packed & partMask);
                long rawIm = (long)((packed >> (partNibbles * 4)) & partMask);
                if (signed)
                {
                    long signBit = 1L << (partWordBits - 1);
                    if ((rawRe & signBit) != 0) rawRe -= (1L << partWordBits);
                    if ((rawIm & signBit) != 0) rawIm -= (1L << partWordBits);
                }

                xs.Add(xs.Count);
                reList.Add(rawRe / scale);
                imList.Add(rawIm / scale);
            }

            return new SimImportResult
            {
                X = xs.ToArray(),
                Y = reList.ToArray(),
                ExtraY = new[] { imList.ToArray() },
                LinesParsed = reList.Count,
                WarningLines = warnings.ToArray()
            };
        }

        private static bool IsComment(string line, string customPrefix)
        {
            if (!string.IsNullOrEmpty(customPrefix) && line.StartsWith(customPrefix, StringComparison.Ordinal))
                return true;
            return line.StartsWith("#", StringComparison.Ordinal)
                || line.StartsWith("%", StringComparison.Ordinal)
                || line.StartsWith("//", StringComparison.Ordinal);
        }

        private static string[] SplitRow(string row, string delim)
        {
            if (delim == " ")
                return row.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            string[] raw = row.Split(new[] { delim }, StringSplitOptions.None);
            for (int i = 0; i < raw.Length; i++) raw[i] = raw[i].Trim();
            return raw;
        }

        private static bool TryParseToken(string token, SimNumberFormat fmt, FixedPointFormat fp, out double value)
        {
            value = 0.0;
            if (string.IsNullOrWhiteSpace(token)) return false;
            string t = token.Trim();

            if (fmt == SimNumberFormat.Float || fmt == SimNumberFormat.QFixed)
            {
                return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                    && !double.IsNaN(value) && !double.IsInfinity(value);
            }

            long rawInt;
            if (fmt == SimNumberFormat.Hex)
            {
                if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) t = t.Substring(2);
                if (!long.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rawInt)) return false;
            }
            else if (fmt == SimNumberFormat.BinaryInt)
            {
                if (t.StartsWith("0b", StringComparison.OrdinalIgnoreCase)) t = t.Substring(2);
                try { rawInt = Convert.ToInt64(t, 2); }
                catch { return false; }
            }
            else
            {
                if (!long.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out rawInt)) return false;
            }

            // Sign extension for bit widths < 64 (only for raw/non-negative bit patterns; avoid double-extending signed decimals)
            if (fp.Signed && fp.WordBits > 1 && fp.WordBits < 64 && rawInt >= 0)
            {
                long signBit = 1L << (fp.WordBits - 1);
                if ((rawInt & signBit) != 0)
                {
                    rawInt -= (1L << fp.WordBits);
                }
            }

            value = fmt == SimNumberFormat.DecimalInt && fp.FractionalBits == 0
                ? (double)rawInt
                : rawInt / Math.Pow(2.0, fp.FractionalBits);
            return true;
        }
    }
}
