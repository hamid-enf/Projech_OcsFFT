// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / RfTouchstoneAuditTests.cs
// ---------------------------------------------------------------------
// Regressions for the RF audit fixes:
//   RF-T1  Touchstone 1.x port-count inference (no header, no hint)
//   RF-T2  TDR passivity / sparse-sweep behaviour
//   RF-T3  transmission-line readout distinguishes reflected vs absorbed
//   RF-T4  zero-IF image rejection is not advertised as 48 dB
// Each case pins a number that the audit measured before the fix, so a
// future refactor that silently restores the old behaviour fails here.
// =====================================================================
using System;
using System.Globalization;
using System.Numerics;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.Core
{
    internal static class RfTouchstoneAuditTests
    {
        private static bool Near(double actual, double expected, double tolerance)
        {
            return Math.Abs(actual - expected) <= tolerance;
        }

        private static SParameterSet OnePort(double gammaRe, double gammaIm, int points)
        {
            var set = new SParameterSet
            {
                Ports = 1,
                FreqHz = new double[points],
                S = new Complex[points, 1, 1]
            };
            for (int i = 0; i < points; i++)
            {
                set.FreqHz[i] = 1e9 + i * 1e7;
                set.S[i, 0, 0] = new Complex(gammaRe, gammaIm);
            }
            return set;
        }

        public static void Run()
        {
            SelfTestHost.Section("RF Touchstone/TDR/zero-IF audit regressions");

            // RF-T1: a header-less 9-token record is one 2-port frequency point.
            SParameterSet guessed = TouchstoneParser.Parse(
                "1.0 0.1 0.0 0.9 0.0 0.9 0.0 0.1 0.0\n");
            SelfTestHost.Check(guessed.Ports == 2 && guessed.FreqHz.Length == 1,
                "RF-T1: headerless 9-token record infers 2 ports",
                "ports=" + guessed.Ports + " points=" + guessed.FreqHz.Length);

            // RF-T1: a 5-token headerless record is a 1-port sweep (the .s1p shape).
            SParameterSet onePort = TouchstoneParser.Parse(
                "1000000000 0.5 -20\n2000000000 0.4 -30\n");
            SelfTestHost.Check(onePort.Ports == 1 && onePort.FreqHz.Length == 2,
                "RF-T1: headerless 5-token records infer a 1-port sweep",
                "ports=" + onePort.Ports + " points=" + onePort.FreqHz.Length);

            // RF-T1: an out-of-range hint is a programmer error, not a guess.
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(
                delegate { TouchstoneParser.Parse("# HZ S RI R 50\n1 0 0\n", 0); },
                "RF-T1: hint=0 throws ArgumentOutOfRangeException");

            // RF-T1: a hint that contradicts the file header must be reported.
            SelfTestHost.CheckThrows<TouchstoneParseException>(
                delegate
                {
                    TouchstoneParser.Parse(
                        "# HZ S RI R 50\n[Number of Ports] 2\n1 0 0 0 0 0 0 0 0\n", 3);
                },
                "RF-T1: hint conflicting with [Number of Ports] throws");

            // RF-T1: a sweep that steps backwards cannot be solved by guessing.
            SelfTestHost.CheckThrows<TouchstoneParseException>(
                delegate
                {
                    TouchstoneParser.Parse(
                        "1000000000 0.1 0 0.9 0 0.9 0 0.1 0\n500000000 0.1 0 0.9 0 0.9 0 0.1 0\n");
                },
                "RF-T1: non-increasing frequencies rejected without a hint");

            // RF-T2: 75-ohm load reads back as 75 ohm in the middle of the TDR trace.
            TdrResult load = RfMetrics.ComputeTdr(OnePort(0.2, 0.0, 201), 0.66, WindowKind.Kaiser, 6.0, 2);
            int mid = load.ImpedanceOhms.Length / 2;
            SelfTestHost.Check(Near(load.ImpedanceOhms[mid], 75.0, 1.0) && !load.HasNonPassiveStep,
                "RF-T2: passive 75-ohm load reads 75 ohm with no non-passive bin",
                "Z=" + load.ImpedanceOhms[mid].ToString("F2", CultureInfo.InvariantCulture));

            // RF-T2: a short rings through the Kaiser window (flagged), but settles to 0 ohm.
            TdrResult shorted = RfMetrics.ComputeTdr(OnePort(-1.0, 0.0, 201), 0.66, WindowKind.Kaiser, 6.0, 2);
            double minZ = double.MaxValue;
            for (int i = 5; i < Math.Min(30, shorted.ImpedanceOhms.Length); i++)
                minZ = Math.Min(minZ, shorted.ImpedanceOhms[i]);
            SelfTestHost.Check(Near(minZ, 0.0, 2.0) && shorted.HasNonPassiveStep,
                "RF-T2: short settles to 0 ohm and the ringing is flagged",
                "minZ=" + minZ.ToString("F3", CultureInfo.InvariantCulture));

            // RF-T2: a 2-point sweep is refused with ArgumentException (the UI catches it).
            var sparse = new SParameterSet
            {
                Ports = 1,
                FreqHz = new double[] { 1e9, 2e9 },
                S = new Complex[2, 1, 1]
            };
            SelfTestHost.CheckThrows<ArgumentException>(
                delegate { RfMetrics.ComputeTdr(sparse); },
                "RF-T2: TDR below 4 points throws ArgumentException");

            // RF-T3: the readout must name the absorbed share, not a "transmitted" power.
            TransmissionLineResult line = RfLabEngine.AnalyzeTransmissionLine(50.0, 75.0, 0.0, 1e9, 0.25, 0.66, 0.0);
            SelfTestHost.Check(line.Summary != null
                && line.Summary.IndexOf("Load-absorbed", StringComparison.Ordinal) >= 0
                && line.Summary.IndexOf("Transmitted", StringComparison.Ordinal) < 0
                && Near(line.ReflectedPowerPct + line.TransmittedPowerPct, 100.0, 1e-9),
                "RF-T3: readout separates reflected from load-absorbed power",
                "reflected=" + line.ReflectedPowerPct.ToString("F1", CultureInfo.InvariantCulture));

            // RF-T3: |I| = |1-Gamma|/Z0, i.e. 0.8/50 = 0.016 A per volt at the load.
            SelfTestHost.Check(line.CurrentWave.Length > 0 && Near(line.CurrentWave[0], 0.016, 1e-6),
                "RF-T3: current wave is |1-Gamma|/Z0 without a hidden 50-ohm factor",
                "I(0)=" + (line.CurrentWave.Length > 0
                    ? line.CurrentWave[0].ToString("F6", CultureInfo.InvariantCulture) : "n/a"));

            // RF-T4: zero IF means the image sits on the signal: no rejection to claim.
            MultiStageCascadeSpurResult zeroIf = RfPhaseW3Engine.AnalyzeMultiStageRfCascadeAndSpurs(2400.0, 2400.0, 12.0);
            MultiStageCascadeSpurResult offset = RfPhaseW3Engine.AnalyzeMultiStageRfCascadeAndSpurs(2400.0, 2300.0, 12.0);
            SelfTestHost.Check(Near(zeroIf.ImageRejectionDb, 0.0, 1e-9)
                && Near(offset.ImageRejectionDb, 49.5, 0.2),
                "RF-T4: zero-IF image rejection is 0 dB; 100 MHz offset gives 49.5 dB",
                "zeroIF=" + zeroIf.ImageRejectionDb.ToString("F2", CultureInfo.InvariantCulture)
                + " offset=" + offset.ImageRejectionDb.ToString("F2", CultureInfo.InvariantCulture));

            CheckWriterRoundTrip();
            CheckExchangePrecision();
            CheckRealWorldReader();
        }

        /// <summary>
        /// The exchange test that matters: a file produced for a mainstream tool must
        /// come back with its numbers intact, and the loss must be the text format's
        /// own quantization rather than a bug. Measured, not assumed:
        ///   MA/RI at 9 significant digits leave ~5e-10 of linear magnitude;
        ///   DB stores 20*log10(|S|), so dm/m = (ln10/20)*d_dB ~ 5.8e-9 relative;
        ///   17-digit RI round-trips bit-exactly.
        /// Frequency always survives exactly, in every unit.
        /// </summary>
        private static void CheckExchangePrecision()
        {
            var set = new SParameterSet { Ports = 2, RefZ = new[] { 50.0, 50.0 } };
            set.FreqHz = new double[5];
            set.S = new System.Numerics.Complex[5, 2, 2];
            for (int i = 0; i < 5; i++)
            {
                set.FreqHz[i] = 1e6 * (i + 1);
                for (int a = 0; a < 2; a++)
                    for (int b = 0; b < 2; b++)
                        set.S[i, a, b] = new System.Numerics.Complex(0.1 * (a + 1) + 0.01 * i, 0.05 * (b + 1) - 0.02 * i);
            }

            var dialects = new[]
            {
                TouchstoneParser.TouchstoneFileOptions.ForVnaInterchange(),
                new TouchstoneParser.TouchstoneFileOptions { Format = TouchstoneParser.TouchstoneDataFormat.DB },
                TouchstoneParser.TouchstoneFileOptions.ForLegacyReader(),
                new TouchstoneParser.TouchstoneFileOptions
                {
                    FreqUnit = TouchstoneParser.TouchstoneFreqUnit.HZ,
                    Format = TouchstoneParser.TouchstoneDataFormat.RI,
                    SignificantDigits = 17
                }
            };

            for (int d = 0; d < dialects.Length; d++)
            {
                var o = dialects[d];
                SParameterSet back = TouchstoneParser.Parse(TouchstoneParser.Write(set, o), 2);
                double worstFreq = 0.0, worstS = 0.0, maxMag = 0.0;
                for (int i = 0; i < 5; i++)
                {
                    worstFreq = Math.Max(worstFreq, Math.Abs(back.FreqHz[i] - set.FreqHz[i]) / set.FreqHz[i]);
                    for (int a = 0; a < 2; a++)
                        for (int b = 0; b < 2; b++)
                        {
                            worstS = Math.Max(worstS, (back.S[i, a, b] - set.S[i, a, b]).Magnitude);
                            maxMag = Math.Max(maxMag, set.S[i, a, b].Magnitude);
                        }
                }
                bool isDb = o.Format == TouchstoneParser.TouchstoneDataFormat.DB;
                bool exact = o.Format == TouchstoneParser.TouchstoneDataFormat.RI && o.SignificantDigits >= 17;
                // The DB dialect's error is relative (log10 encoding); the linear ones are absolute.
                bool magOk = isDb ? worstS / maxMag <= 1.2e-8 : (exact ? worstS == 0.0 : worstS <= 5.0e-10);
                SelfTestHost.Check(back.FreqHz.Length == 5 && worstFreq < 1e-15 && magOk,
                    "RF-T7: " + o.Version + " " + o.FreqUnit + " " + o.Format
                        + " round-trips within the format's own limit (freq exact, S " + (isDb ? "relative " : "") + "loss)",
                    "freq=" + worstFreq.ToString("G3") + " S=" + worstS.ToString("G3"));
            }

            // A file written for a legacy 1.1 reader must not be offered v2 keywords,
            // and the option line must be exactly what such a reader expects.
            string legacy = TouchstoneParser.Write(set, TouchstoneParser.TouchstoneFileOptions.ForLegacyReader());
            SelfTestHost.Check(legacy.IndexOf("[Version]", StringComparison.Ordinal) < 0
                && legacy.IndexOf("[Number of Ports]", StringComparison.Ordinal) < 0
                && legacy.IndexOf("[End]", StringComparison.Ordinal) < 0
                && legacy.IndexOf("# MHZ S MA R 50", StringComparison.Ordinal) >= 0,
                "RF-T7: a 1.1 file has '# MHZ S MA R 50' and no v2 keywords");

            // A file with no option line at all defaults to GHz/MA per the standard.
            SParameterSet bare = TouchstoneParser.Parse("1.0 0.5 0\r\n2.0 0.5 0\r\n", 1);
            SelfTestHost.Check(bare.FreqHz.Length == 2
                && Math.Abs(bare.FreqHz[0] - 1e9) <= 1e-6
                && Math.Abs(bare.S[0, 0, 0].Magnitude - 0.5) < 1e-9,
                "RF-T7: no option line means GHz/MA by the standard's default, not a guess");
        }

        /// <summary>
        /// The writer must round-trip every dialect it advertises: 3 data formats x
        /// 4 frequency units x 3 versions, plus port counts 1, 2 and 4. A file we
        /// cannot read back is a file we should never have written.
        /// </summary>
        private static void CheckWriterRoundTrip()
        {
            var set = new SParameterSet
            {
                Ports = 2,
                RefZ = new[] { 50.0 },
                FreqHz = new[] { 1e6, 2.45e9, 6e9 },
                S = new Complex[3, 2, 2]
            };
            for (int i = 0; i < 3; i++)
            {
                set.S[i, 0, 0] = new Complex(0.12, -0.35);
                set.S[i, 1, 0] = new Complex(0.85, 0.22);
                set.S[i, 0, 1] = new Complex(0.85, 0.22);
                set.S[i, 1, 1] = new Complex(-0.44, 0.07);
            }

            int combos = 0, bad = 0;
            string firstBad = "";
            Array formats = Enum.GetValues(typeof(TouchstoneParser.TouchstoneDataFormat));
            Array units = Enum.GetValues(typeof(TouchstoneParser.TouchstoneFreqUnit));
            Array versions = Enum.GetValues(typeof(TouchstoneParser.TouchstoneVersion));
            foreach (TouchstoneParser.TouchstoneDataFormat fmt in formats)
                foreach (TouchstoneParser.TouchstoneFreqUnit unit in units)
                    foreach (TouchstoneParser.TouchstoneVersion ver in versions)
                    {
                        combos++;
                        var opt = new TouchstoneParser.TouchstoneFileOptions
                        { Version = ver, FreqUnit = unit, Format = fmt };
                        string label = ver + "/" + unit + "/" + fmt;
                        try
                        {
                            string text = TouchstoneParser.Write(set, opt);
                            int? hint = ver == TouchstoneParser.TouchstoneVersion.V2_0 ? (int?)2 : null;
                            SParameterSet back = TouchstoneParser.Parse(text, hint);
                            bool ok = back.Ports == 2 && back.FreqHz.Length == 3;
                            for (int i = 0; i < 3 && ok; i++)
                            {
                                ok = Math.Abs(back.FreqHz[i] - set.FreqHz[i]) <= Math.Max(1e-6, set.FreqHz[i] * 1e-9);
                                for (int r = 0; r < 2 && ok; r++)
                                    for (int c = 0; c < 2 && ok; c++)
                                        ok = (back.S[i, r, c] - set.S[i, r, c]).Magnitude <= 1e-8;
                            }
                            if (!ok) { bad++; if (firstBad.Length == 0) firstBad = label + " values"; }
                        }
                        catch (Exception ex)
                        {
                            bad++;
                            if (firstBad.Length == 0) firstBad = label + " " + ex.GetType().Name;
                        }
                    }
            SelfTestHost.Check(bad == 0,
                "RF-T5: every writer dialect round-trips (3 formats x 4 units x 3 versions)",
                bad + " of " + combos + " failed; first: " + firstBad);

            // 1.x must not emit the 2.0-only keyword block: legacy readers reject it.
            string v11 = TouchstoneParser.Write(set, new TouchstoneParser.TouchstoneFileOptions
            {
                Version = TouchstoneParser.TouchstoneVersion.V1_1,
                FreqUnit = TouchstoneParser.TouchstoneFreqUnit.MHZ,
                Format = TouchstoneParser.TouchstoneDataFormat.MA
            });
            SelfTestHost.Check(!v11.Contains("[Version]") && !v11.Contains("[Number of Ports]")
                && !v11.Contains("[End]") && v11.Contains("[Two-Port Data Order]"),
                "RF-T5: Touchstone 1.1 omits the 2.0-only keywords",
                v11.Split('\n')[0]);

            // Port counts other than 2.
            var p1 = new SParameterSet
            {
                Ports = 1, RefZ = new[] { 75.0 }, FreqHz = new[] { 1e3 },
                S = new Complex[1, 1, 1]
            };
            p1.S[0, 0, 0] = new Complex(0.3, -0.4);
            SParameterSet b1 = TouchstoneParser.Parse(
                TouchstoneParser.Write(p1, new TouchstoneParser.TouchstoneFileOptions
                { Format = TouchstoneParser.TouchstoneDataFormat.MA, FreqUnit = TouchstoneParser.TouchstoneFreqUnit.KHZ }), 1);
            SelfTestHost.Check(b1.Ports == 1 && Math.Abs(b1.RefZ[0] - 75.0) < 1e-9
                && (b1.S[0, 0, 0] - p1.S[0, 0, 0]).Magnitude < 1e-9,
                "RF-T5: 1-port 75-ohm file keeps its reference impedance");

            var p4 = new SParameterSet
            {
                Ports = 4, RefZ = new[] { 50.0 }, FreqHz = new[] { 1e9 },
                S = new Complex[1, 4, 4]
            };
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 4; c++)
                    p4.S[0, r, c] = new Complex(0.01 * (r + 1), 0.01 * (c + 1));
            SParameterSet b4 = TouchstoneParser.Parse(
                TouchstoneParser.Write(p4, new TouchstoneParser.TouchstoneFileOptions
                { Format = TouchstoneParser.TouchstoneDataFormat.DB }), 4);
            SelfTestHost.Check(b4.Ports == 4 && (b4.S[0, 3, 2] - p4.S[0, 3, 2]).Magnitude < 1e-9,
                "RF-T5: 4-port DB file keeps every term");

            // No software frequency ceiling: a set outside any instrument's range must
            // survive the writer untouched. Range limits belong to the acquisition layer.
            var wide = new SParameterSet
            {
                Ports = 1, RefZ = new[] { 50.0 }, FreqHz = new[] { 1.0, 3e12 },
                S = new Complex[2, 1, 1]
            };
            wide.S[0, 0, 0] = new Complex(0.5, 0.0);
            wide.S[1, 0, 0] = new Complex(0.6, 0.0);
            SParameterSet wb = TouchstoneParser.Parse(TouchstoneParser.Write(wide), 1);
            SelfTestHost.Check(Math.Abs(wb.FreqHz[0] - 1.0) < 1e-9 && Math.Abs(wb.FreqHz[1] - 3e12) < 1.0,
                "RF-T5: the writer imposes no frequency ceiling (1 Hz .. 3 THz kept)",
                wb.FreqHz[0] + " .. " + wb.FreqHz[1]);
        }

        /// <summary>
        /// Files that real instruments and Windows editors actually produce: a UTF-8
        /// BOM, European decimal commas, mixed-case option lines, tab columns, a record
        /// wrapped over two lines, a bare data block and a v2 [Reference] block.
        /// </summary>
        private static void CheckRealWorldReader()
        {
            Func<string, int?, SParameterSet> p = delegate(string t, int? h) { return TouchstoneParser.Parse(t, h); };
            string failures = "";

            Action<string, Action> expect = delegate(string label, Action body)
            {
                try { body(); }
                catch (Exception ex) { failures += label + "(" + ex.GetType().Name + ") "; }
            };

            expect("bom", delegate
            {
                SParameterSet s = p("\uFEFF# HZ S RI R 50\n1e6 0.1 0 0.9 0 0.9 0 0.1 0\n", 2);
                if (s.Ports != 2 || s.FreqHz.Length != 1) throw new Exception();
            });
            expect("comma", delegate
            {
                SParameterSet s = p("# HZ S RI R 50\n1000000 0,1 0 0,9 0 0,9 0 0,1 0\n", 2);
                if (Math.Abs(s.S[0, 0, 0].Real - 0.1) > 1e-9) throw new Exception();
                if (s.Comment == null || s.Comment.IndexOf("Decimal commas", StringComparison.Ordinal) < 0)
                    throw new Exception("the comma translation was not reported");
            });
            expect("mixedcase", delegate
            {
                SParameterSet s = p("#   mhz S db R 50   \n100  -20 0 -1 0 -1 0 -20 0\n", 2);
                if (Math.Abs(s.S[0, 1, 0].Magnitude - Math.Pow(10.0, -1.0 / 20.0)) > 1e-6) throw new Exception();
            });
            expect("wrapped", delegate
            {
                SParameterSet s = p("# HZ S RI R 50\n1000000 0.1 0 0.9 0\n0.9 0 0.1 0\n", 2);
                if (s.FreqHz.Length != 1) throw new Exception();
            });
            expect("tabs", delegate
            {
                SParameterSet s = p("# HZ S RI R 50\n1000000\t0.1\t0\t0.9\t0\t0.9\t0\t0.1\t0\n", 2);
                if (s.FreqHz.Length != 1) throw new Exception();
            });
            expect("bare", delegate
            {
                SParameterSet s = p("1000000 0.1 0 0.9 0 0.9 0 0.1 0\n", 2);
                if (s.Ports != 2 || s.FreqHz.Length != 1) throw new Exception();
            });
            expect("v2ref", delegate
            {
                SParameterSet s = p("[Version] 2.0\r\n# HZ S RI\r\n[Number of Ports] 2\r\n[Reference]\r\n50\r\n"
                    + "[Network Data]\r\n1e6 0.1 0 0.9 0 0.9 0 0.1 0\r\n[End]\r\n", 2);
                if (s.Ports != 2 || Math.Abs(s.RefZ[0] - 50.0) > 1e-9) throw new Exception();
            });

            SelfTestHost.Check(failures.Length == 0,
                "RF-T6: real-world files parse (BOM, decimal comma, tabs, wrapped, bare, v2 reference)",
                failures.Length == 0 ? "all 7 shapes" : failures);
        }
}
}
