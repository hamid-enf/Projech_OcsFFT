// =====================================================================
// ENF OcsFFT — Core / Signals / DspGapClosureEngine.cs
// ---------------------------------------------------------------------
// International-Standard (IEEE / SPICE 3f5 / Hyvarinen / Julier-Uhlmann):
//   1. General SPICE Netlist Modified Nodal Analysis (MNA) AC + Transient
//   2. Interactive s/z Pole-Zero Placement & Conjugate-Symmetric Response
//   3. PhD Blind Source Separation: Symmetric FastICA (tanh) + SIR
//   4. PhD Nonlinear Bayesian Tracking: Scaled UKF vs SIR Particle Filter
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class SpiceMnaResult
    {
        public int NodeCount;
        public int ElementCount;
        public double[] TimeSec = new double[0];
        public double[] TransientNodeV = new double[0];
        public double[] FreqHz = new double[0];
        public double[] AcMagDb = new double[0];
        public double[] AcPhaseDeg = new double[0];
        public double Cutoff3DbHz;
        public string Summary = "";
    }

    public sealed class FastIcaResult
    {
        public double[] TimeSec = new double[0];
        public double[] MixedCh1 = new double[0];
        public double[] MixedCh2 = new double[0];
        public double[] Separated1 = new double[0];
        public double[] Separated2 = new double[0];
        public double[] TrueSource1 = new double[0];
        public double SirBeforeDb;
        public double SirAfterDb;
        public double SirGainDb;
        public string Summary = "";
    }

    public sealed class UkfParticleFilterResult
    {
        public double[] TrueX = new double[0];
        public double[] TrueY = new double[0];
        public double[] UkfX = new double[0];
        public double[] UkfY = new double[0];
        public double[] PfX = new double[0];
        public double[] PfY = new double[0];
        public double[] TimeSec = new double[0];
        public double[] UkfErrM = new double[0];
        public double[] PfErrM = new double[0];
        public double UkfRmseM;
        public double PfRmseM;
        public string Summary = "";
    }

    public static class DspGapClosureEngine
    {
        private struct SpiceElem
        {
            public char Kind; // R, C, L, V
            public int N1;
            public int N2;
            public double Value;
        }

        // ==============================================================
        // 1. GENERAL SPICE NETLIST MNA SOLVER (AC BODE + TRANSIENT)
        // ==============================================================
        public static SpiceMnaResult SolveSpiceNetlist(string netlist, int probeNode = 2, double stepVolts = 5.0)
        {
            if (string.IsNullOrWhiteSpace(netlist))
                throw new ArgumentException("SPICE netlist cannot be empty.", "netlist");

            var elems = new List<SpiceElem>();
            int maxNode = 0;
            string[] lines = netlist.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i].Trim();
                if (ln.Length == 0 || ln.StartsWith("*") || ln.StartsWith(".")) continue;
                string[] tok = ln.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
                if (tok.Length < 4) continue;
                char kind = char.ToUpperInvariant(tok[0][0]);
                if (kind != 'R' && kind != 'C' && kind != 'L' && kind != 'V') continue;
                int n1 = ParseNodeInt(tok[1]);
                int n2 = ParseNodeInt(tok[2]);
                double val = ParseSpiceValue(tok[tok.Length - 1]);
                if (n1 > maxNode) maxNode = n1;
                if (n2 > maxNode) maxNode = n2;
                elems.Add(new SpiceElem { Kind = kind, N1 = n1, N2 = n2, Value = val });
            }

            if (maxNode < 1 || elems.Count == 0)
                throw new ArgumentException("Netlist must define at least one valid R/C/L/V branch.");

            int outNode = Math.Max(1, Math.Min(maxNode, probeNode));
            // MNA dimension = maxNode (node voltages) + count(V) + count(L) branch currents
            var branchIdx = new List<int>();
            for (int i = 0; i < elems.Count; i++)
                if (elems[i].Kind == 'V' || elems[i].Kind == 'L') branchIdx.Add(i);

            int dim = maxNode + branchIdx.Count;

            // --- A. AC Sweep [G + jw*C] x = b ---
            const int nFreq = 120;
            var freqArr = new double[nFreq];
            var magDb = new double[nFreq];
            var phDeg = new double[nFreq];
            double f3db = 0.0;

            for (int fIdx = 0; fIdx < nFreq; fIdx++)
            {
                double f = 10.0 * Math.Pow(10000.0, (double)fIdx / (nFreq - 1)); // 10 Hz .. 100 kHz
                freqArr[fIdx] = f;
                double w = 2.0 * Math.PI * f;

                var mat = new Complex[dim, dim];
                var rhs = new Complex[dim];
                int bRow = maxNode;

                for (int i = 0; i < elems.Count; i++)
                {
                    SpiceElem el = elems[i];
                    if (el.Kind == 'R')
                    {
                        double g = 1.0 / Math.Max(1e-6, el.Value);
                        StampConductance(mat, el.N1, el.N2, new Complex(g, 0.0));
                    }
                    else if (el.Kind == 'C')
                    {
                        Complex yc = new Complex(0.0, w * Math.Max(1e-15, el.Value));
                        StampConductance(mat, el.N1, el.N2, yc);
                    }
                    else if (el.Kind == 'L')
                    {
                        StampBranch(mat, el.N1, el.N2, bRow);
                        mat[bRow, bRow] = new Complex(0.0, -w * Math.Max(1e-12, el.Value));
                        bRow++;
                    }
                    else if (el.Kind == 'V')
                    {
                        StampBranch(mat, el.N1, el.N2, bRow);
                        rhs[bRow] = new Complex(1.0, 0.0); // 1V AC small-signal probe
                        bRow++;
                    }
                }

                Complex[] xAc = SolveComplexLinear(mat, rhs, dim);
                Complex vOut = xAc[outNode - 1];
                magDb[fIdx] = 20.0 * Math.Log10(Math.Max(1e-6, vOut.Magnitude));
                phDeg[fIdx] = vOut.Phase * 180.0 / Math.PI;
            }

            double refDb = magDb[0];
            for (int i = 1; i < nFreq; i++)
                if (magDb[i] <= refDb - 3.01) { f3db = freqArr[i]; break; }

            // --- B. Transient Backward-Euler [G + C/dt] x_k = b_k + (C/dt) x_{k-1} ---
            const int nT = 240;
            double dt = 2.5e-5; // 25 us -> 6 ms window
            var tArr = new double[nT];
            var vTran = new double[nT];
            var xPrev = new double[dim];

            var aBase = new double[dim, dim];
            var cMat = new double[dim, dim];
            int bRowTr = maxNode;
            for (int i = 0; i < elems.Count; i++)
            {
                SpiceElem el = elems[i];
                if (el.Kind == 'R')
                {
                    double g = 1.0 / Math.Max(1e-6, el.Value);
                    StampReal(aBase, el.N1, el.N2, g);
                }
                else if (el.Kind == 'C')
                {
                    double gc = Math.Max(1e-15, el.Value) / dt;
                    StampReal(aBase, el.N1, el.N2, gc);
                    StampReal(cMat, el.N1, el.N2, gc);
                }
                else if (el.Kind == 'L')
                {
                    StampBranchReal(aBase, el.N1, el.N2, bRowTr);
                    double rl = -Math.Max(1e-12, el.Value) / dt;
                    aBase[bRowTr, bRowTr] += rl;
                    cMat[bRowTr, bRowTr] += rl;
                    bRowTr++;
                }
                else if (el.Kind == 'V')
                {
                    StampBranchReal(aBase, el.N1, el.N2, bRowTr);
                    bRowTr++;
                }
            }

            for (int k = 0; k < nT; k++)
            {
                tArr[k] = k * dt;
                var rhsTr = new double[dim];
                for (int r = 0; r < dim; r++)
                    for (int c = 0; c < dim; c++) rhsTr[r] += cMat[r, c] * xPrev[c];

                int bIdx = maxNode;
                for (int i = 0; i < elems.Count; i++)
                {
                    if (elems[i].Kind == 'L') bIdx++;
                    else if (elems[i].Kind == 'V')
                    {
                        double vSrc = k >= 4 ? stepVolts : 0.0;
                        rhsTr[bIdx++] = vSrc;
                    }
                }

                double[] xCur = SolveRealLinear(aBase, rhsTr, dim);
                xPrev = xCur;
                vTran[k] = xCur[outNode - 1];
            }

            return new SpiceMnaResult
            {
                NodeCount = maxNode,
                ElementCount = elems.Count,
                TimeSec = tArr,
                TransientNodeV = vTran,
                FreqHz = freqArr,
                AcMagDb = magDb,
                AcPhaseDeg = phDeg,
                Cutoff3DbHz = f3db,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "SPICE MNA Solver ({0} nodes, {1} elems, Probe N{2}): fc(-3dB)={3:F1} Hz | Final Step V={4:F3} V",
                    maxNode, elems.Count, outNode, f3db, vTran[nT - 1])
            };
        }

        // ==============================================================
        // 2. INTERACTIVE POLE-ZERO PLACEMENT HELPER
        // ==============================================================
        public static PoleZeroPlaneResult EvaluateInteractivePoleZero(
            double poleRadius, double poleAngleDeg,
            double zeroRadius, double zeroAngleDeg)
        {
            double pr = Math.Max(0.05, Math.Min(1.15, poleRadius));
            double pa = poleAngleDeg * Math.PI / 180.0;
            double zr = Math.Max(0.0, Math.Min(1.2, zeroRadius));
            double za = zeroAngleDeg * Math.PI / 180.0;

            Complex p1 = new Complex(pr * Math.Cos(pa), pr * Math.Sin(pa));
            Complex p2 = Complex.Conjugate(p1);
            Complex z1 = new Complex(zr * Math.Cos(za), zr * Math.Sin(za));
            Complex z2 = Complex.Conjugate(z1);

            double dcNum = ((Complex.One - z1) * (Complex.One - z2)).Real;
            double dcDen = ((Complex.One - p1) * (Complex.One - p2)).Real;
            double gain = Math.Abs(dcNum) > 1e-6 ? dcDen / dcNum : 1.0;

            return SignalsSystemsLabEngine.EvaluateZPlaneSystem(
                new[] { z1, z2 }, new[] { p1, p2 }, Math.Max(0.01, Math.Min(20.0, gain)));
        }

        // ==============================================================
        // 3. PHD BLIND SOURCE SEPARATION: SYMMETRIC FASTICA (HYVARINEN)
        // ==============================================================
        public static FastIcaResult RunFastIca(int numSamples = 512, double noiseStd = 0.02)
        {
            int n = Math.Max(128, Math.Min(2048, numSamples));
            const int m = 3;
            var rng = new Random(707);

            var tArr = new double[n];
            var s = new double[m, n];
            for (int k = 0; k < n; k++)
            {
                double t = k / 500.0;
                tArr[k] = t;
                // 3 non-Gaussian independent sources: sawtooth-like, rectified pulse, frequency-modulated
                double ph1 = (t * 7.0) % 1.0;
                s[0, k] = 2.0 * ph1 - 1.0;
                s[1, k] = Math.Sign(Math.Sin(2.0 * Math.PI * 11.0 * t)) * 0.85;
                s[2, k] = Math.Sin(2.0 * Math.PI * (4.0 * t + 0.5 * Math.Sin(2.0 * Math.PI * 1.5 * t)));
            }
            NormalizeRowsZeroMeanUnitVar(s, m, n);

            // Mixing matrix A (well-conditioned 3x3)
            var mixA = new double[,]
            {
                {  0.80,  0.55, -0.35 },
                { -0.45,  0.85,  0.40 },
                {  0.30, -0.40,  0.82 }
            };

            var x = new double[m, n];
            for (int r = 0; r < m; r++)
                for (int k = 0; k < n; k++)
                {
                    double acc = 0.0;
                    for (int c = 0; c < m; c++) acc += mixA[r, c] * s[c, k];
                    x[r, k] = acc + noiseStd * NextGaussian(rng);
                }
            NormalizeRowsZeroMeanUnitVar(x, m, n);

            // Covariance & ZCA/PCA Whitening
            var cov = new double[m, m];
            for (int r = 0; r < m; r++)
                for (int c = 0; c < m; c++)
                {
                    double acc = 0.0;
                    for (int k = 0; k < n; k++) acc += x[r, k] * x[c, k];
                    cov[r, c] = acc / n;
                }
            double[] eigV; double[,] eigU;
            JacobiSymEigen(cov, m, out eigV, out eigU);

            var z = new double[m, n]; // whitened: D^{-1/2} U^T x
            for (int i = 0; i < m; i++)
            {
                double invSqrt = 1.0 / Math.Sqrt(Math.Max(1e-6, eigV[i]));
                for (int k = 0; k < n; k++)
                {
                    double acc = 0.0;
                    for (int r = 0; r < m; r++) acc += eigU[r, i] * x[r, k];
                    z[i, k] = acc * invSqrt;
                }
            }

            // Symmetric FastICA iterations with g(u) = tanh(u)
            var w = new double[,] { { 1.0, 0.2, -0.1 }, { -0.2, 1.0, 0.3 }, { 0.1, -0.3, 1.0 } };
            SymmetricDecorrelate(w, m);

            for (int it = 0; it < 40; it++)
            {
                var wNew = new double[m, m];
                for (int i = 0; i < m; i++)
                {
                    double meanGp = 0.0;
                    var eZg = new double[m];
                    for (int k = 0; k < n; k++)
                    {
                        double u = w[i, 0] * z[0, k] + w[i, 1] * z[1, k] + w[i, 2] * z[2, k];
                        double g = Math.Tanh(u);
                        double gp = 1.0 - g * g;
                        meanGp += gp;
                        for (int j = 0; j < m; j++) eZg[j] += z[j, k] * g;
                    }
                    meanGp /= n;
                    for (int j = 0; j < m; j++)
                        wNew[i, j] = (eZg[j] / n) - meanGp * w[i, j];
                }
                SymmetricDecorrelate(wNew, m);
                w = wNew;
            }

            var y = new double[m, n];
            for (int i = 0; i < m; i++)
                for (int k = 0; k < n; k++)
                    y[i, k] = w[i, 0] * z[0, k] + w[i, 1] * z[1, k] + w[i, 2] * z[2, k];

            // Match separated rows to best true source (resolving ICA sign & permutation)
            int bestRow1 = MatchBestSourceRow(y, s, 0, m, n);
            int bestRow2 = MatchBestSourceRow(y, s, 1, m, n);
            if (bestRow2 == bestRow1) bestRow2 = (bestRow1 + 1) % m;

            var sep1 = ExtractAndAlignRow(y, bestRow1, s, 0, n);
            var sep2 = ExtractAndAlignRow(y, bestRow2, s, 1, n);
            var true1 = ExtractRow(s, 0, n);
            var mix1 = ExtractRow(x, 0, n);
            var mix2 = ExtractRow(x, 1, n);

            double sirBef = ComputeSourceSirDb(mix1, true1);
            double sirAft = ComputeSourceSirDb(sep1, true1);

            return new FastIcaResult
            {
                TimeSec = tArr,
                MixedCh1 = mix1,
                MixedCh2 = mix2,
                Separated1 = sep1,
                Separated2 = sep2,
                TrueSource1 = true1,
                SirBeforeDb = sirBef,
                SirAfterDb = sirAft,
                SirGainDb = sirAft - sirBef,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "FastICA Blind Source Separation (3x3 tanh): SIR {0:F1} dB -> {1:F1} dB (Gain = +{2:F1} dB)",
                    sirBef, sirAft, sirAft - sirBef)
            };
        }

        // ==============================================================
        // 4. PHD NONLINEAR FILTERING: UKF vs SIR PARTICLE FILTER
        // ==============================================================
        public static UkfParticleFilterResult RunUkfVsParticleFilter(int steps = 100, double rangeNoiseStd = 0.25)
        {
            int n = Math.Max(30, Math.Min(300, steps));
            double dt = 0.1;
            var rng = new Random(888);

            var tArr = new double[n];
            var tx = new double[n]; var ty = new double[n];
            var ux = new double[n]; var uy = new double[n];
            var px = new double[n]; var py = new double[n];
            var uErr = new double[n]; var pErr = new double[n];

            // True state: [x, y, vx, vy] curving motion
            double[] xTrue = { 4.0, 2.0, 1.4, 0.9 };
            // UKF state & covariance
            double[] xUkf = { 3.5, 2.5, 1.0, 1.0 };
            var pUkf = Diag4(1.0, 1.0, 0.5, 0.5);

            // Particle Filter (N=250 particles)
            const int nPart = 250;
            var part = new double[nPart, 4];
            var weights = new double[nPart];
            for (int p = 0; p < nPart; p++)
            {
                part[p, 0] = 3.5 + 0.8 * NextGaussian(rng);
                part[p, 1] = 2.5 + 0.8 * NextGaussian(rng);
                part[p, 2] = 1.0 + 0.4 * NextGaussian(rng);
                part[p, 3] = 1.0 + 0.4 * NextGaussian(rng);
                weights[p] = 1.0 / nPart;
            }

            double rStd = Math.Max(0.05, rangeNoiseStd);
            double bStd = 0.04; // rad
            double sumU2 = 0.0, sumP2 = 0.0;

            for (int k = 0; k < n; k++)
            {
                tArr[k] = k * dt;
                // Coordinated turn dynamics
                double omega = 0.18;
                StepCurvingState(xTrue, omega, dt);
                xTrue[2] += 0.03 * NextGaussian(rng);
                xTrue[3] += 0.03 * NextGaussian(rng);

                double zRange = Math.Sqrt(xTrue[0] * xTrue[0] + xTrue[1] * xTrue[1]) + rStd * NextGaussian(rng);
                double zBear = Math.Atan2(xTrue[1], xTrue[0]) + bStd * NextGaussian(rng);

                // --- UKF Step (4D state, 9 sigma points) ---
                RunUkfStep(xUkf, pUkf, omega, dt, zRange, zBear, rStd, bStd);

                // --- Particle Filter Step ---
                double wSum = 0.0;
                for (int p = 0; p < nPart; p++)
                {
                    var s = new[] { part[p, 0], part[p, 1], part[p, 2], part[p, 3] };
                    StepCurvingState(s, omega, dt);
                    s[0] += 0.04 * NextGaussian(rng); s[1] += 0.04 * NextGaussian(rng);
                    s[2] += 0.06 * NextGaussian(rng); s[3] += 0.06 * NextGaussian(rng);
                    part[p, 0] = s[0]; part[p, 1] = s[1]; part[p, 2] = s[2]; part[p, 3] = s[3];

                    double pr = Math.Sqrt(s[0] * s[0] + s[1] * s[1]);
                    double pb = Math.Atan2(s[1], s[0]);
                    double dr = zRange - pr;
                    double db = WrapAngle(zBear - pb);
                    double logL = -0.5 * ((dr * dr) / (rStd * rStd) + (db * db) / (bStd * bStd));
                    weights[p] = Math.Exp(Math.Max(-40.0, logL));
                    wSum += weights[p];
                }
                double mx = 0.0, my = 0.0;
                for (int p = 0; p < nPart; p++)
                {
                    weights[p] /= Math.Max(1e-18, wSum);
                    mx += weights[p] * part[p, 0];
                    my += weights[p] * part[p, 1];
                }
                SystematicResample(part, weights, nPart, rng);

                tx[k] = xTrue[0]; ty[k] = xTrue[1];
                ux[k] = xUkf[0]; uy[k] = xUkf[1];
                px[k] = mx; py[k] = my;

                double eu = Math.Sqrt((xUkf[0] - xTrue[0]) * (xUkf[0] - xTrue[0]) + (xUkf[1] - xTrue[1]) * (xUkf[1] - xTrue[1]));
                double ep = Math.Sqrt((mx - xTrue[0]) * (mx - xTrue[0]) + (my - xTrue[1]) * (my - xTrue[1]));
                uErr[k] = eu; pErr[k] = ep;
                sumU2 += eu * eu; sumP2 += ep * ep;
            }

            double ukfRmse = Math.Sqrt(sumU2 / n);
            double pfRmse = Math.Sqrt(sumP2 / n);

            return new UkfParticleFilterResult
            {
                TrueX = tx, TrueY = ty,
                UkfX = ux, UkfY = uy,
                PfX = px, PfY = py,
                TimeSec = tArr,
                UkfErrM = uErr, PfErrM = pErr,
                UkfRmseM = ukfRmse, PfRmseM = pfRmse,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Nonlinear Tracking (Range-Bearing): UKF RMSE={0:F3} m | Particle Filter (N=250) RMSE={1:F3} m",
                    ukfRmse, pfRmse)
            };
        }

        // ---- Private SPICE MNA, FastICA & UKF Helpers ----
        private static int ParseNodeInt(string tok)
        {
            int v;
            if (int.TryParse(tok.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return Math.Max(0, v);
            string digits = "";
            for (int i = 0; i < tok.Length; i++) if (char.IsDigit(tok[i])) digits += tok[i];
            return int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? Math.Max(0, v) : 0;
        }

        private static double ParseSpiceValue(string raw)
        {
            string s = raw.Trim().ToLowerInvariant();
            double mult = 1.0;
            if (s.EndsWith("meg")) { mult = 1e6; s = s.Substring(0, s.Length - 3); }
            else if (s.EndsWith("k")) { mult = 1e3; s = s.Substring(0, s.Length - 1); }
            else if (s.EndsWith("m")) { mult = 1e-3; s = s.Substring(0, s.Length - 1); }
            else if (s.EndsWith("u")) { mult = 1e-6; s = s.Substring(0, s.Length - 1); }
            else if (s.EndsWith("n")) { mult = 1e-9; s = s.Substring(0, s.Length - 1); }
            else if (s.EndsWith("p")) { mult = 1e-12; s = s.Substring(0, s.Length - 1); }
            else if (s.EndsWith("f")) { mult = 1e-15; s = s.Substring(0, s.Length - 1); }
            else if (s.EndsWith("g")) { mult = 1e9; s = s.Substring(0, s.Length - 1); }
            double v;
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v * mult : 1.0;
        }

        private static void StampConductance(Complex[,] m, int n1, int n2, Complex g)
        {
            if (n1 > 0) m[n1 - 1, n1 - 1] += g;
            if (n2 > 0) m[n2 - 1, n2 - 1] += g;
            if (n1 > 0 && n2 > 0) { m[n1 - 1, n2 - 1] -= g; m[n2 - 1, n1 - 1] -= g; }
        }

        private static void StampBranch(Complex[,] m, int n1, int n2, int bRow)
        {
            if (n1 > 0) { m[n1 - 1, bRow] += Complex.One; m[bRow, n1 - 1] += Complex.One; }
            if (n2 > 0) { m[n2 - 1, bRow] -= Complex.One; m[bRow, n2 - 1] -= Complex.One; }
        }

        private static void StampReal(double[,] m, int n1, int n2, double g)
        {
            if (n1 > 0) m[n1 - 1, n1 - 1] += g;
            if (n2 > 0) m[n2 - 1, n2 - 1] += g;
            if (n1 > 0 && n2 > 0) { m[n1 - 1, n2 - 1] -= g; m[n2 - 1, n1 - 1] -= g; }
        }

        private static void StampBranchReal(double[,] m, int n1, int n2, int bRow)
        {
            if (n1 > 0) { m[n1 - 1, bRow] += 1.0; m[bRow, n1 - 1] += 1.0; }
            if (n2 > 0) { m[n2 - 1, bRow] -= 1.0; m[bRow, n2 - 1] -= 1.0; }
        }

        private static Complex[] SolveComplexLinear(Complex[,] a, Complex[] b, int n)
        {
            var m = new Complex[n, n + 1];
            for (int r = 0; r < n; r++) { for (int c = 0; c < n; c++) m[r, c] = a[r, c]; m[r, n] = b[r]; }
            for (int col = 0; col < n; col++)
            {
                int piv = col;
                for (int r = col + 1; r < n; r++) if (m[r, col].Magnitude > m[piv, col].Magnitude) piv = r;
                for (int c = col; c <= n; c++) { Complex t = m[col, c]; m[col, c] = m[piv, c]; m[piv, c] = t; }
                Complex diag = m[col, col].Magnitude < 1e-12 ? new Complex(1e-12, 0.0) : m[col, col];
                for (int r = col + 1; r < n; r++)
                {
                    Complex f = m[r, col] / diag;
                    for (int c = col; c <= n; c++) m[r, c] -= f * m[col, c];
                }
            }
            var x = new Complex[n];
            for (int r = n - 1; r >= 0; r--)
            {
                Complex s = m[r, n];
                for (int c = r + 1; c < n; c++) s -= m[r, c] * x[c];
                x[r] = s / (m[r, r].Magnitude < 1e-12 ? new Complex(1e-12, 0.0) : m[r, r]);
            }
            return x;
        }

        private static double[] SolveRealLinear(double[,] a, double[] b, int n)
        {
            var m = new double[n, n + 1];
            for (int r = 0; r < n; r++) { for (int c = 0; c < n; c++) m[r, c] = a[r, c]; m[r, n] = b[r]; }
            for (int col = 0; col < n; col++)
            {
                int piv = col;
                for (int r = col + 1; r < n; r++) if (Math.Abs(m[r, col]) > Math.Abs(m[piv, col])) piv = r;
                for (int c = col; c <= n; c++) { double t = m[col, c]; m[col, c] = m[piv, c]; m[piv, c] = t; }
                double diag = Math.Abs(m[col, col]) < 1e-12 ? 1e-12 : m[col, col];
                for (int r = col + 1; r < n; r++)
                {
                    double f = m[r, col] / diag;
                    for (int c = col; c <= n; c++) m[r, c] -= f * m[col, c];
                }
            }
            var x = new double[n];
            for (int r = n - 1; r >= 0; r--)
            {
                double s = m[r, n];
                for (int c = r + 1; c < n; c++) s -= m[r, c] * x[c];
                x[r] = s / (Math.Abs(m[r, r]) < 1e-12 ? 1e-12 : m[r, r]);
            }
            return x;
        }

        private static void NormalizeRowsZeroMeanUnitVar(double[,] mat, int rows, int cols)
        {
            for (int r = 0; r < rows; r++)
            {
                double mean = 0.0;
                for (int c = 0; c < cols; c++) mean += mat[r, c];
                mean /= cols;
                double v = 0.0;
                for (int c = 0; c < cols; c++) { mat[r, c] -= mean; v += mat[r, c] * mat[r, c]; }
                double sd = Math.Sqrt(Math.Max(1e-12, v / cols));
                for (int c = 0; c < cols; c++) mat[r, c] /= sd;
            }
        }

        private static void JacobiSymEigen(double[,] aIn, int n, out double[] vals, out double[,] vecs)
        {
            var a = (double[,])aIn.Clone();
            vecs = new double[n, n];
            for (int i = 0; i < n; i++) vecs[i, i] = 1.0;
            for (int it = 0; it < 30 * n; it++)
            {
                int p = 0, q = 1; double mx = 0.0;
                for (int r = 0; r < n; r++)
                    for (int c = r + 1; c < n; c++)
                        if (Math.Abs(a[r, c]) > mx) { mx = Math.Abs(a[r, c]); p = r; q = c; }
                if (mx < 1e-12) break;
                double phi = Math.Abs(a[q, q] - a[p, p]) < 1e-14 ? Math.PI * 0.25 : 0.5 * Math.Atan2(2.0 * a[p, q], a[q, q] - a[p, p]);
                double cs = Math.Cos(phi), sn = Math.Sin(phi);
                double app = a[p, p], aqq = a[q, q], apq = a[p, q];
                a[p, p] = cs * cs * app - 2.0 * sn * cs * apq + sn * sn * aqq;
                a[q, q] = sn * sn * app + 2.0 * sn * cs * apq + cs * cs * aqq;
                a[p, q] = 0.0; a[q, p] = 0.0;
                for (int r = 0; r < n; r++)
                {
                    if (r == p || r == q) continue;
                    double arp = a[r, p], arq = a[r, q];
                    a[r, p] = cs * arp - sn * arq; a[p, r] = a[r, p];
                    a[r, q] = sn * arp + cs * arq; a[q, r] = a[r, q];
                }
                for (int r = 0; r < n; r++)
                {
                    double vrp = vecs[r, p], vrq = vecs[r, q];
                    vecs[r, p] = cs * vrp - sn * vrq;
                    vecs[r, q] = sn * vrp + cs * vrq;
                }
            }
            vals = new double[n];
            for (int i = 0; i < n; i++) vals[i] = a[i, i];
        }

        private static void SymmetricDecorrelate(double[,] w, int m)
        {
            // Gram-Schmidt orthonormalization on rows of W
            for (int i = 0; i < m; i++)
            {
                for (int j = 0; j < i; j++)
                {
                    double dot = 0.0;
                    for (int k = 0; k < m; k++) dot += w[i, k] * w[j, k];
                    for (int k = 0; k < m; k++) w[i, k] -= dot * w[j, k];
                }
                double nrm = 0.0;
                for (int k = 0; k < m; k++) nrm += w[i, k] * w[i, k];
                nrm = Math.Sqrt(Math.Max(1e-12, nrm));
                for (int k = 0; k < m; k++) w[i, k] /= nrm;
            }
        }

        private static int MatchBestSourceRow(double[,] y, double[,] s, int srcRow, int m, int n)
        {
            int best = 0; double bestCorr = -1.0;
            for (int r = 0; r < m; r++)
            {
                double c = Math.Abs(RowCorr(y, r, s, srcRow, n));
                if (c > bestCorr) { bestCorr = c; best = r; }
            }
            return best;
        }

        private static double RowCorr(double[,] a, int ra, double[,] b, int rb, int n)
        {
            double num = 0.0, na = 0.0, nb = 0.0;
            for (int k = 0; k < n; k++) { num += a[ra, k] * b[rb, k]; na += a[ra, k] * a[ra, k]; nb += b[rb, k] * b[rb, k]; }
            return num / Math.Sqrt(Math.Max(1e-12, na * nb));
        }

        private static double[] ExtractRow(double[,] a, int row, int n)
        {
            var r = new double[n];
            for (int i = 0; i < n; i++) r[i] = a[row, i];
            return r;
        }

        private static double[] ExtractAndAlignRow(double[,] y, int yRow, double[,] s, int sRow, int n)
        {
            double corr = RowCorr(y, yRow, s, sRow, n);
            double sign = corr < 0.0 ? -1.0 : 1.0;
            var r = new double[n];
            double varY = 0.0;
            for (int i = 0; i < n; i++) varY += y[yRow, i] * y[yRow, i];
            double sc = sign / Math.Sqrt(Math.Max(1e-12, varY / n));
            for (int i = 0; i < n; i++) r[i] = y[yRow, i] * sc;
            return r;
        }

        private static double ComputeSourceSirDb(double[] est, double[] truth)
        {
            double dot = 0.0, pT = 0.0, pE = 0.0;
            for (int i = 0; i < est.Length; i++) { dot += est[i] * truth[i]; pT += truth[i] * truth[i]; pE += est[i] * est[i]; }
            double scale = dot / Math.Max(1e-12, pT);
            double errP = 0.0;
            for (int i = 0; i < est.Length; i++) { double d = est[i] - scale * truth[i]; errP += d * d; }
            return 10.0 * Math.Log10(Math.Max(1e-12, scale * scale * pT) / Math.Max(1e-12, errP));
        }

        private static void StepCurvingState(double[] s, double omega, double dt)
        {
            double vx = s[2], vy = s[3];
            double cs = Math.Cos(omega * dt), sn = Math.Sin(omega * dt);
            s[0] += vx * dt;
            s[1] += vy * dt;
            s[2] = cs * vx - sn * vy;
            s[3] = sn * vx + cs * vy;
        }

        private static void RunUkfStep(double[] x, double[,] p, double omega, double dt, double zR, double zB, double rStd, double bStd)
        {
            const int n = 4;
            const int nSig = 2 * n + 1;
            const double alpha = 0.3, beta = 2.0, kappa = 0.0;
            double lam = alpha * alpha * (n + kappa) - n;
            double scale = Math.Sqrt(n + lam);

            double[,] lMat = Cholesky4(p);
            var sig = new double[nSig, n];
            for (int j = 0; j < n; j++) sig[0, j] = x[j];
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    sig[1 + i, j] = x[j] + scale * lMat[j, i];
                    sig[1 + n + i, j] = x[j] - scale * lMat[j, i];
                }

            var wm = new double[nSig];
            var wc = new double[nSig];
            wm[0] = lam / (n + lam);
            wc[0] = wm[0] + (1.0 - alpha * alpha + beta);
            for (int i = 1; i < nSig; i++) { wm[i] = 0.5 / (n + lam); wc[i] = wm[i]; }

            // Propagate sigma points
            var xPred = new double[n];
            for (int s = 0; s < nSig; s++)
            {
                var st = new[] { sig[s, 0], sig[s, 1], sig[s, 2], sig[s, 3] };
                StepCurvingState(st, omega, dt);
                for (int j = 0; j < n; j++) { sig[s, j] = st[j]; xPred[j] += wm[s] * st[j]; }
            }

            var pPred = Diag4(0.002, 0.002, 0.004, 0.004);
            for (int s = 0; s < nSig; s++)
                for (int r = 0; r < n; r++)
                    for (int c = 0; c < n; c++)
                        pPred[r, c] += wc[s] * (sig[s, r] - xPred[r]) * (sig[s, c] - xPred[c]);

            // Measurement transform
            var zSig = new double[nSig, 2];
            double zHatR = 0.0, zHatB = 0.0;
            for (int s = 0; s < nSig; s++)
            {
                zSig[s, 0] = Math.Sqrt(sig[s, 0] * sig[s, 0] + sig[s, 1] * sig[s, 1]);
                zSig[s, 1] = Math.Atan2(sig[s, 1], sig[s, 0]);
                zHatR += wm[s] * zSig[s, 0];
                zHatB += wm[s] * zSig[s, 1];
            }

            var sMat = new double[,] { { rStd * rStd, 0.0 }, { 0.0, bStd * bStd } };
            var pXz = new double[n, 2];
            for (int s = 0; s < nSig; s++)
            {
                double dr = zSig[s, 0] - zHatR;
                double db = WrapAngle(zSig[s, 1] - zHatB);
                sMat[0, 0] += wc[s] * dr * dr;
                sMat[0, 1] += wc[s] * dr * db;
                sMat[1, 0] += wc[s] * db * dr;
                sMat[1, 1] += wc[s] * db * db;
                for (int r = 0; r < n; r++)
                {
                    pXz[r, 0] += wc[s] * (sig[s, r] - xPred[r]) * dr;
                    pXz[r, 1] += wc[s] * (sig[s, r] - xPred[r]) * db;
                }
            }

            double det = Math.Max(1e-12, sMat[0, 0] * sMat[1, 1] - sMat[0, 1] * sMat[1, 0]);
            var sInv = new double[,] { { sMat[1, 1] / det, -sMat[0, 1] / det }, { -sMat[1, 0] / det, sMat[0, 0] / det } };
            var kGain = new double[n, 2];
            for (int r = 0; r < n; r++)
                for (int c = 0; c < 2; c++)
                    kGain[r, c] = pXz[r, 0] * sInv[0, c] + pXz[r, 1] * sInv[1, c];

            double innR = zR - zHatR;
            double innB = WrapAngle(zB - zHatB);
            for (int r = 0; r < n; r++)
            {
                x[r] = xPred[r] + kGain[r, 0] * innR + kGain[r, 1] * innB;
                for (int c = 0; c < n; c++)
                    p[r, c] = pPred[r, c] - (kGain[r, 0] * (sMat[0, 0] * kGain[c, 0] + sMat[0, 1] * kGain[c, 1])
                                           + kGain[r, 1] * (sMat[1, 0] * kGain[c, 0] + sMat[1, 1] * kGain[c, 1]));
            }
        }

        private static double[,] Diag4(double d0, double d1, double d2, double d3)
        {
            var m = new double[4, 4];
            m[0, 0] = d0; m[1, 1] = d1; m[2, 2] = d2; m[3, 3] = d3;
            return m;
        }

        private static double[,] Cholesky4(double[,] a)
        {
            var l = new double[4, 4];
            for (int i = 0; i < 4; i++)
                for (int j = 0; j <= i; j++)
                {
                    double sum = a[i, j];
                    for (int k = 0; k < j; k++) sum -= l[i, k] * l[j, k];
                    l[i, j] = i == j ? Math.Sqrt(Math.Max(1e-9, sum)) : sum / Math.Max(1e-9, l[j, j]);
                }
            return l;
        }

        private static void SystematicResample(double[,] part, double[] w, int n, Random rng)
        {
            var copy = (double[,])part.Clone();
            double step = 1.0 / n;
            double r = rng.NextDouble() * step;
            double cdf = w[0];
            int idx = 0;
            for (int m = 0; m < n; m++)
            {
                double u = r + m * step;
                while (u > cdf && idx < n - 1) { idx++; cdf += w[idx]; }
                for (int c = 0; c < 4; c++) part[m, c] = copy[idx, c];
                w[m] = step;
            }
        }

        private static double WrapAngle(double a)
        {
            while (a > Math.PI) a -= 2.0 * Math.PI;
            while (a < -Math.PI) a += 2.0 * Math.PI;
            return a;
        }

        private static double NextGaussian(Random rng)
        {
            double u1 = Math.Max(1e-12, rng.NextDouble());
            double u2 = rng.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }
    }
}
