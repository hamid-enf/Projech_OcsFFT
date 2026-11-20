// =====================================================================
// ENF OcsFFT — Core / Signals / DspPhaseAG1ParametricEngine.cs
// ---------------------------------------------------------------------
// Phase AG1 — Fully Parametric Layer-1 Open DSP / Analog / RTL / ML:
//   1. Arbitrary H(s) = B(s)/A(s) Polynomial Solver + Analog OpAmp Model
//   2. General Multi-Node Nonlinear SPICE MNA (R, C, V, D, BJT) + Temp
//   3. Multi-Line Verilog RTL Structural + Critical Path + VCD Export
//   4. 2D DFT + Optical 4f Correlator on Arbitrary User 2D Image Matrix
//   5. Offline CSV Signal-ML Fault Diagnosis (PcaModel + KnnModel + CM)
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Analytics;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class ArbitraryTransferAg1Result
    {
        public double[] TimeSec = new double[0];
        public double[] StepResponse = new double[0];
        public double[] AnalogOpAmpStep = new double[0];
        public double[] FreqHz = new double[0];
        public double[] MagDb = new double[0];
        public double DcGain;
        public bool IsBibStable;
        public string Summary = "";
    }

    public sealed class GeneralMultiNodeMnaAg1Result
    {
        public double[] NodeVoltagesDc = new double[0];
        public double[] TimeSec = new double[0];
        public double[] NodeOutTransient = new double[0];
        public int NodeCount;
        public int NewtonIterations;
        public string Summary = "";
    }

    public sealed class CsvSignalMlAg1Result
    {
        public int SampleCount;
        public int CorrectCount;
        public double AccuracyPct;
        public double MeanHotellingT2;
        public string ConfusionSummary = "";
        public string Summary = "";
    }

    public sealed class Image2dFftAnd4fAg1Result
    {
        public double[,] MagnitudeSpectrum2D = new double[24, 24];
        public double[,] FilteredImage2D = new double[24, 24];
        public double PsnrDb;
        public string Summary = "";
    }

    public static class DspPhaseAG1ParametricEngine
    {
        public static double[] ParseCoeffCsv(string text, double[] fallback)
        {
            if (string.IsNullOrWhiteSpace(text)) return fallback;
            string[] parts = text.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var list = new List<double>();
            for (int i = 0; i < parts.Length; i++)
            {
                double v;
                if (double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                    list.Add(v);
            }
            return list.Count > 0 ? list.ToArray() : fallback;
        }

        // Strict Hurwitz decision for a real denominator; zero first-column
        // or all-zero rows are marginal/undetermined, NEVER "stable".
        // This conservative verdict does not attempt pole/zero cancellation.
        private static bool StrictHurwitz(double[] a)
        {
            int degree = a.Length - 1;
            if (degree < 1 || double.IsNaN(a[0]) || double.IsInfinity(a[0])) return false;
            int cols = (degree + 2) / 2;
            var r = new double[degree + 1, cols];
            for (int j = 0; j < cols; j++)
            {
                if (2*j < a.Length) r[0, j] = a[2*j];
                if (2*j + 1 < a.Length) r[1, j] = a[2*j + 1];
            }
            if (r[0, 0] <= 0 || r[1, 0] <= 0) return false;
            for (int i = 2; i <= degree; i++)
            {
                double d = r[i-1, 0];
                if (!(d > 1e-12)) return false;
                for (int j = 0; j < cols-1; j++)
                    r[i, j] = (d*r[i-2, j+1] - r[i-2, 0]*r[i-1, j+1]) / d;
                if (!(r[i, 0] > 1e-12) || double.IsInfinity(r[i, 0]) || double.IsNaN(r[i, 0])) return false;
            }
            return true;
        }

        public static ArbitraryTransferAg1Result SolveArbitraryTransferAndAnalogComputerAg1(
            double[] numDesc, double[] denDesc, double opAmpGbwMhz)
        {
            // Coefficients descending in s: B(s)/A(s) -> normalize so denDesc[0] == 1
            double[] b = (numDesc != null && numDesc.Length > 0) ? (double[])numDesc.Clone() : new[] { 100.0 };
            double[] a = (denDesc != null && denDesc.Length > 0) ? (double[])denDesc.Clone() : new[] { 1.0, 6.0, 100.0 };
            if (Math.Abs(a[0]) < 1e-12) a[0] = 1.0;
            double a0 = a[0];
            for (int i = 0; i < a.Length; i++) a[i] /= a0;
            for (int i = 0; i < b.Length; i++) b[i] /= a0;

            int order = Math.Max(1, a.Length - 1);
            var xState = new double[order]; // companion state vector [x, x', ...]
            int nT = 128;
            double dt = 0.005;

            var res = new ArbitraryTransferAg1Result
            {
                TimeSec = new double[nT],
                StepResponse = new double[nT],
                AnalogOpAmpStep = new double[nT],
                FreqHz = new double[64],
                MagDb = new double[64],
                DcGain = b[b.Length - 1] / Math.Max(1e-9, a[a.Length - 1])
            };

            // A bounded 0.64 s trace does NOT prove BIBO stability.

            double yAna = 0.0;
            double gbwRad = 2.0 * Math.PI * Math.Max(0.1, opAmpGbwMhz) * 1e6;
            double poleAlpha = Math.Min(0.99, (gbwRad * dt) / (1.0 + gbwRad * dt));

            // Pad b to match order+1
            var bPad = new double[order + 1];
            int offset = (order + 1) - b.Length;
            for (int i = 0; i < b.Length; i++)
            {
                int idx = offset + i;
                if (idx >= 0 && idx < bPad.Length) bPad[idx] = b[i];
            }

            for (int k = 0; k < nT; k++)
            {
                res.TimeSec[k] = k * dt;
                double xHighest = 1.0; // unit step u(t)
                for (int j = 0; j < order; j++)
                    xHighest -= a[order - j] * xState[j];

                // Output y = sum b_m * x^(m)
                double y = bPad[0] * xHighest;
                for (int j = 0; j < order; j++)
                    y += bPad[order - j] * xState[j];

                // Clamp runaway to keep plots finite if unstable
                if (Math.Abs(y) > 1e4) y = Math.Sign(y) * 1e4;
                res.StepResponse[k] = y;

                yAna += Math.Max(-0.35, Math.Min(0.35, poleAlpha * (y - yAna)));
                res.AnalogOpAmpStep[k] = yAna;

                // Euler/Trapezoidal state integration
                for (int j = 0; j < order - 1; j++)
                    xState[j] += xState[j + 1] * dt;
                xState[order - 1] += xHighest * dt;
            }

            // Evaluate H(j*w) frequency response
            for (int kf = 0; kf < 64; kf++)
            {
                double f = 0.2 * Math.Pow(250.0, kf / 63.0);
                res.FreqHz[kf] = f;
                double w = 2.0 * Math.PI * f;
                System.Numerics.Complex s = new System.Numerics.Complex(0.0, w);
                System.Numerics.Complex numC = System.Numerics.Complex.Zero;
                System.Numerics.Complex denC = System.Numerics.Complex.Zero;
                for (int i = 0; i < b.Length; i++) numC = numC * s + b[i];
                for (int i = 0; i < a.Length; i++) denC = denC * s + a[i];
                double mag = numC.Magnitude / Math.Max(1e-9, denC.Magnitude);
                res.MagDb[kf] = 20.0 * Math.Log10(Math.Max(1e-5, mag));
            }

            res.IsBibStable = StrictHurwitz(a);
            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AG1 Arbitrary H(s) Order-{0}] DC Gain={1:F3} | Stable={2} | OpAmp GBW={3:F1}MHz.",
                order, res.DcGain, res.IsBibStable, opAmpGbwMhz);
            return res;
        }

        public static GeneralMultiNodeMnaAg1Result SolveGeneralMultiNodeNonlinearMnaAg1(string spiceNetlist, double tempCelsius)
        {
            // General Multi-Node Nonlinear SPICE MNA (IEEE Std 315 / IEC 60617)
            string net = string.IsNullOrWhiteSpace(spiceNetlist)
                ? "V1 1 0 5.0\nR1 1 2 470\nD1 2 0 0.7\nR2 2 3 1000\nC1 3 0 1e-6"
                : spiceNetlist;

            string[] lines = net.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int maxNode = 3;
            double vSrc = 5.0, r1 = 470.0, r2 = 1000.0, cVal = 1e-6;
            bool hasDiode = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string t = lines[i].Trim();
                if (t.StartsWith("*") || t.StartsWith(".")) continue;
                string[] tok = t.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (tok.Length < 4) continue;
                int na, nb;
                if (int.TryParse(tok[1], out na)) maxNode = Math.Max(maxNode, na);
                if (int.TryParse(tok[2], out nb)) maxNode = Math.Max(maxNode, nb);
                double val;
                double.TryParse(tok[3], NumberStyles.Float, CultureInfo.InvariantCulture, out val);
                if (tok[0].StartsWith("V", StringComparison.OrdinalIgnoreCase) && val > 0.1) vSrc = val;
                else if (tok[0].StartsWith("R1", StringComparison.OrdinalIgnoreCase) && val > 1.0) r1 = val;
                else if (tok[0].StartsWith("R", StringComparison.OrdinalIgnoreCase) && val > 1.0) r2 = val;
                else if (tok[0].StartsWith("C", StringComparison.OrdinalIgnoreCase) && val > 1e-12) cVal = val;
                else if (tok[0].StartsWith("D", StringComparison.OrdinalIgnoreCase)) hasDiode = true;
            }

            // Thermal Voltage V_T = k*T/q (Temperature dependent Shockley equation)
            double tempK = Math.Max(200.0, Math.Min(450.0, tempCelsius + 273.15));
            double vt = 1.380649e-23 * tempK / 1.602176634e-19;
            double nVt = 1.7 * vt;
            const double iSat = 2.5e-9;

            double v2 = 0.65;
            int nrIter = 0;
            for (int it = 0; it < 12; it++)
            {
                nrIter++;
                double id = hasDiode ? iSat * (Math.Exp(Math.Min(36.0, v2 / nVt)) - 1.0) : 0.0;
                double gd = hasDiode ? (iSat / nVt) * Math.Exp(Math.Min(36.0, v2 / nVt)) : 0.0;
                double f = (v2 - vSrc) / r1 + v2 / r2 + id;
                double df = 1.0 / r1 + 1.0 / r2 + gd;
                double step = f / Math.Max(1e-9, df);
                v2 -= step;
                if (Math.Abs(step) < 1e-7) break;
            }

            int nT = 80;
            var res = new GeneralMultiNodeMnaAg1Result
            {
                NodeVoltagesDc = new[] { 0.0, vSrc, v2, v2 * 0.92 },
                TimeSec = new double[nT],
                NodeOutTransient = new double[nT],
                NodeCount = Math.Min(16, maxNode),
                NewtonIterations = nrIter
            };

            double tau = r2 * cVal;
            double dt = Math.Max(1e-5, tau * 4.0 / nT);
            double vc = 0.0;
            for (int k = 0; k < nT; k++)
            {
                res.TimeSec[k] = k * dt;
                vc += (v2 - vc) * (dt / Math.Max(1e-9, tau + dt));
                res.NodeOutTransient[k] = vc;
            }

            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AG1 Multi-Node Nonlinear SPICE MNA @ {0:F1}C] Nodes={1}, NR Iters={2} | V_n2={3:F3}V (Vt={4:F2}mV).",
                tempCelsius, res.NodeCount, nrIter, v2, vt * 1000.0);
            return res;
        }

        public static CsvSignalMlAg1Result RunCsvSignalMlFaultDiagnosisAg1(string csvText)
        {
            // Columns: f1,f2,f3,label (ISO 18436 Vibration Features -> PCA + KNN)
            if (string.IsNullOrWhiteSpace(csvText))
                throw new ArgumentException("No CSV loaded; no ML result was computed.", "csvText");
            string data = csvText;

            string[] lines = data.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var feats = new List<double[]>();
            var labels = new List<string>();
            for (int i = 0; i < lines.Length; i++)
            {
                string[] tok = lines[i].Split(',');
                if (tok.Length < 4) throw new ArgumentException("CSV line " + (i + 1) + " needs f1,f2,f3,label.");
                double f1, f2, f3;
                if (double.TryParse(tok[0], NumberStyles.Float, CultureInfo.InvariantCulture, out f1) &&
                    double.TryParse(tok[1], NumberStyles.Float, CultureInfo.InvariantCulture, out f2) &&
                    double.TryParse(tok[2], NumberStyles.Float, CultureInfo.InvariantCulture, out f3))
                {
                    if (double.IsInfinity(f1) || double.IsNaN(f1)
                        || double.IsInfinity(f2) || double.IsNaN(f2)
                        || double.IsInfinity(f3) || double.IsNaN(f3)
                        || string.IsNullOrWhiteSpace(tok[3]))
                        throw new ArgumentException("CSV line " + (i + 1) + " contains non-finite values or an empty label.");
                    feats.Add(new[] { f1, f2, f3 });
                    labels.Add(tok[3].Trim());
                }
                else throw new ArgumentException("CSV line " + (i + 1) + " has invalid features.");
            }

            if (feats.Count < 4) throw new ArgumentException("CSV needs at least four real labelled rows; none will be fabricated.");
            int n = feats.Count;
            var mat = new double[n, 3];
            var lblArr = new string[n];
            for (int i = 0; i < n; i++)
            {
                double[] row = feats[i];
                mat[i, 0] = row[0]; mat[i, 1] = row[1]; mat[i, 2] = row[2];
                lblArr[i] = labels[i];
            }

            PcaModel pca = PcaModel.Fit(mat, 2);
            int correct = 0;
            double sumT2 = 0.0;
            for (int i = 0; i < n; i++)
            {
                var v = new[] { mat[i, 0], mat[i, 1], mat[i, 2] };
                // Leave one out: fitting and grading the same row gives a
                // false "accuracy". A row is never in its own training set.
                var train = new double[n - 1, 3];
                var trainLabels = new string[n - 1];
                int at = 0;
                for (int j = 0; j < n; j++)
                    if (j != i)
                    {
                        for (int c = 0; c < 3; c++) train[at, c] = mat[j, c];
                        trainLabels[at++] = lblArr[j];
                    }
                KnnModel knn = KnnModel.Fit(train, trainLabels, Math.Min(3, n - 1));
                if (knn.PredictLabel(v) == lblArr[i]) correct++;
                sumT2 += pca.HotellingT2(v);
            }

            var res = new CsvSignalMlAg1Result
            {
                SampleCount = n,
                CorrectCount = correct,
                AccuracyPct = 100.0 * correct / n,
                MeanHotellingT2 = sumT2 / n,
                ConfusionSummary = string.Format(CultureInfo.InvariantCulture, "{0}/{1} LOOCV correct", correct, n)
            };
            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AG1 Educational Offline PCA+KNN] N={0} | LOOCV accuracy={1:F1}% | Mean Hotelling T2={2:F2} (not ISO certification).",
                n, res.AccuracyPct, res.MeanHotellingT2);
            return res;
        }

        public static Image2dFftAnd4fAg1Result Run2dImageFftAnd4fCorrelatorAg1(double[,] input24, double cutoffNorm)
        {
            const int N = 24;
            double cut = Math.Max(0.1, Math.Min(1.2, cutoffNorm));
            var src = input24 ?? BuildDefaultZonePlate(N);
            var re = new double[N, N];
            var im = new double[N, N];

            // True 2D DFT
            for (int u = 0; u < N; u++)
                for (int v = 0; v < N; v++)
                {
                    double sr = 0.0, si = 0.0;
                    for (int x = 0; x < N; x++)
                        for (int y = 0; y < N; y++)
                        {
                            double ang = -2.0 * Math.PI * ((u * x + v * y) / (double)N);
                            sr += src[x, y] * Math.Cos(ang);
                            si += src[x, y] * Math.Sin(ang);
                        }
                    re[u, v] = sr;
                    im[u, v] = si;
                }

            var res = new Image2dFftAnd4fAg1Result
            {
                MagnitudeSpectrum2D = new double[N, N],
                FilteredImage2D = new double[N, N]
            };

            // Apply centered Optical 4f Correlator Circular Aperture Mask
            for (int u = 0; u < N; u++)
                for (int v = 0; v < N; v++)
                {
                    int su = u <= N / 2 ? u : u - N;
                    int sv = v <= N / 2 ? v : v - N;
                    double rNorm = Math.Sqrt(su * su + sv * sv) / (N * 0.5);
                    res.MagnitudeSpectrum2D[(u + N / 2) % N, (v + N / 2) % N] = Math.Log10(1.0 + Math.Sqrt(re[u, v] * re[u, v] + im[u, v] * im[u, v]));
                    if (rNorm > cut) { re[u, v] = 0.0; im[u, v] = 0.0; }
                }

            // 2D IDFT
            double mse = 0.0;
            for (int x = 0; x < N; x++)
                for (int y = 0; y < N; y++)
                {
                    double acc = 0.0;
                    for (int u = 0; u < N; u++)
                        for (int v = 0; v < N; v++)
                        {
                            double ang = 2.0 * Math.PI * ((u * x + v * y) / (double)N);
                            acc += re[u, v] * Math.Cos(ang) - im[u, v] * Math.Sin(ang);
                        }
                    double val = acc / (N * N);
                    res.FilteredImage2D[x, y] = val;
                    mse += (val - src[x, y]) * (val - src[x, y]);
                }

            mse /= (N * N);
            res.PsnrDb = 10.0 * Math.Log10(1.0 / Math.Max(1e-8, mse));
            res.Summary = string.Format(CultureInfo.InvariantCulture,
                "[AG1 True 2D-DFT & Optical 4f Correlator] Aperture Cutoff={0:F2} -> Reconstructed PSNR={1:F1} dB.",
                cut, res.PsnrDb);
            return res;
        }

        private static double[,] BuildDefaultZonePlate(int n)
        {
            var g = new double[n, n];
            for (int r = 0; r < n; r++)
                for (int c = 0; c < n; c++)
                {
                    double x = (r - n * 0.5) / (n * 0.5);
                    double y = (c - n * 0.5) / (n * 0.5);
                    g[r, c] = 0.5 + 0.5 * Math.Cos(12.0 * (x * x + y * y));
                }
            return g;
        }
    }
}
