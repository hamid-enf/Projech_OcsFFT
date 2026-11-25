// =====================================================================
// ENF OcsFFT — Core / Analytics / PcaModel.cs
// ---------------------------------------------------------------------
// LX-20.2: Deterministic Principal Component Analysis (PCA) using
// symmetric Jacobi eigenvalue decomposition (p <= 50), Hotelling's T^2,
// and reconstruction-error anomaly detection with feature Evidence.
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Features;
using Enf.OcsFFT.Core.Health;

namespace Enf.OcsFFT.Core.Analytics
{
    public sealed class PcaModel : IFaultModel
    {
        public ModelCard Card { get; private set; }
        public int NComponents { get; private set; }
        public double[] Mean { get; private set; }
        public double[] Std { get; private set; }
        public double[] Eigenvalues { get; private set; }
        public double[,] Eigenvectors { get; private set; } // [p, NComponents]
        public double[] ExplainedVarianceRatio { get; private set; }
        public double T2SuspectThreshold { get; private set; }
        public double T2FailThreshold { get; private set; }

        private PcaModel() { }

        public static PcaModel Fit(double[,] x, int nComponents,
            string[] featureNames = null, string[] units = null)
        {
            if (x == null) throw new ArgumentNullException("x");
            int n = x.GetLength(0);
            int p = x.GetLength(1);
            if (n < 2 || p < 1 || p > 64)
                throw new ArgumentException("PCA requires n >= 2 and 1 <= p <= 64.");
            if (nComponents < 1 || nComponents > p)
                throw new ArgumentOutOfRangeException("nComponents");

            var mean = new double[p];
            var std = new double[p];
            for (int r = 0; r < n; r++)
                for (int c = 0; c < p; c++)
                    mean[c] += x[r, c];
            for (int c = 0; c < p; c++) mean[c] /= n;

            var xc = new double[n, p];
            for (int r = 0; r < n; r++)
            {
                for (int c = 0; c < p; c++)
                {
                    double d = x[r, c] - mean[c];
                    xc[r, c] = d;
                    std[c] += d * d;
                }
            }
            for (int c = 0; c < p; c++) std[c] = Math.Sqrt(std[c] / Math.Max(1, n - 1));

            // Sample covariance C = Xc^T * Xc / (n - 1)
            var cov = new double[p, p];
            for (int i = 0; i < p; i++)
            {
                for (int j = i; j < p; j++)
                {
                    double s = 0.0;
                    for (int r = 0; r < n; r++) s += xc[r, i] * xc[r, j];
                    double v = s / (n - 1);
                    cov[i, j] = v;
                    cov[j, i] = v;
                }
            }

            double[] evals;
            double[,] evecs;
            JacobiEigenSymmetric(cov, p, out evals, out evecs);

            // Sort eigenvalues descending
            var order = new int[p];
            for (int i = 0; i < p; i++) order[i] = i;
            Array.Sort(order, delegate(int a, int b) { return evals[b].CompareTo(evals[a]); });

            double totalVar = 0.0;
            for (int i = 0; i < p; i++)
            {
                if (evals[i] < 0.0) evals[i] = 0.0;
                totalVar += evals[i];
            }

            var topVals = new double[nComponents];
            var topVecs = new double[p, nComponents];
            var ratio = new double[nComponents];

            for (int k = 0; k < nComponents; k++)
            {
                int src = order[k];
                topVals[k] = evals[src];
                ratio[k] = totalVar > 0.0 ? (evals[src] / totalVar) : 0.0;

                // Deterministic sign convention (largest-magnitude component positive, matching sklearn SVD flip)
                int maxRow = 0;
                double maxAbs = 0.0;
                for (int r = 0; r < p; r++)
                {
                    double av = Math.Abs(evecs[r, src]);
                    if (av > maxAbs) { maxAbs = av; maxRow = r; }
                }
                double sign = evecs[maxRow, src] < 0.0 ? -1.0 : 1.0;
                for (int r = 0; r < p; r++) topVecs[r, k] = evecs[r, src] * sign;
            }

            var model = new PcaModel
            {
                NComponents = nComponents,
                Mean = mean,
                Std = std,
                Eigenvalues = topVals,
                Eigenvectors = topVecs,
                ExplainedVarianceRatio = ratio,
                T2SuspectThreshold = Chi2Quantile95(nComponents),
                T2FailThreshold = Chi2Quantile99(nComponents),
                Card = new ModelCard
                {
                    Name = "PCA",
                    Algorithm = "PCA (Jacobi)",
                    Features = AnalyticsHelpers.DefaultFeatureNames(p, featureNames),
                    Units = AnalyticsHelpers.DefaultUnits(p, units),
                    TrainN = n,
                    DataFingerprintSha256 = AnalyticsHelpers.ComputeMatrixSha256(x)
                }
            };
            return model;
        }

        public double[] Transform(double[] x)
        {
            if (x == null || x.Length != Mean.Length)
                throw new ModelMismatchException("Input vector dimension does not match fitted PCA model.");

            var scores = new double[NComponents];
            for (int k = 0; k < NComponents; k++)
            {
                double s = 0.0;
                for (int j = 0; j < Mean.Length; j++) s += (x[j] - Mean[j]) * Eigenvectors[j, k];
                scores[k] = s;
            }
            return scores;
        }

        public double ReconstructionError(double[] x)
        {
            double[] scores = Transform(x);
            int p = Mean.Length;
            double errSq = 0.0, origSq = 0.0;
            for (int j = 0; j < p; j++)
            {
                double xc = x[j] - Mean[j];
                double rec = 0.0;
                for (int k = 0; k < NComponents; k++) rec += scores[k] * Eigenvectors[j, k];
                double d = xc - rec;
                errSq += d * d;
                origSq += xc * xc;
            }
            return origSq > 1e-18 ? Math.Sqrt(errSq) / Math.Sqrt(origSq) : Math.Sqrt(errSq);
        }

        public double HotellingT2(double[] x)
        {
            double[] scores = Transform(x);
            double t2 = 0.0;
            for (int k = 0; k < NComponents; k++)
            {
                double lam = Math.Max(Eigenvalues[k], 1e-12);
                t2 += (scores[k] * scores[k]) / lam;
            }
            return t2;
        }

        public Diagnosis Predict(FeatureSet fs)
        {
            return PredictVector(AnalyticsHelpers.ExtractFeatureVector(fs, Card));
        }

        public Diagnosis PredictVector(double[] x)
        {
            double t2 = HotellingT2(x);
            double recErr = ReconstructionError(x);
            VerdictStatus st = t2 > T2FailThreshold ? VerdictStatus.Fail
                : (t2 > T2SuspectThreshold ? VerdictStatus.Suspect : VerdictStatus.Pass);
            string label = st == VerdictStatus.Pass ? "nominal"
                : (st == VerdictStatus.Suspect ? "suspect-drift" : "anomaly");
            double conf = 1.0 - Math.Exp(-Math.Abs(t2) / Math.Max(1.0, T2SuspectThreshold));
            var diag = new Diagnosis
            {
                Label = label,
                AnomalyScore = t2,
                Confidence = st == VerdictStatus.Pass ? (1.0 - Math.Min(0.95, t2 / T2FailThreshold)) : conf,
                Status = st,
                Why = AnalyticsHelpers.BuildZScoreEvidence(x, Mean, Std, Card),
                Note = "T2=" + t2.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
                    + ", reconErr=" + recErr.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
            };
            AnalyticsHelpers.ApplyHonestyGuards(diag, Card, 10);
            return diag;
        }

        private static void JacobiEigenSymmetric(double[,] aIn, int p, out double[] evals, out double[,] v)
        {
            var a = (double[,])aIn.Clone();
            v = new double[p, p];
            for (int i = 0; i < p; i++) v[i, i] = 1.0;

            for (int sweep = 0; sweep < 80; sweep++)
            {
                double maxOff = 0.0;
                for (int i = 0; i < p; i++)
                    for (int j = i + 1; j < p; j++)
                        if (Math.Abs(a[i, j]) > maxOff) maxOff = Math.Abs(a[i, j]);
                if (maxOff < 1e-13) break;

                for (int i = 0; i < p - 1; i++)
                {
                    for (int j = i + 1; j < p; j++)
                    {
                        double aij = a[i, j];
                        if (Math.Abs(aij) < 1e-15) continue;
                        double diff = a[j, j] - a[i, i];
                        double t;
                        if (Math.Abs(diff) < 1e-18) t = 1.0;
                        else
                        {
                            double tau = diff / (2.0 * aij);
                            t = Math.Sign(tau) / (Math.Abs(tau) + Math.Sqrt(1.0 + tau * tau));
                        }
                        double c = 1.0 / Math.Sqrt(1.0 + t * t);
                        double s = t * c;

                        double aii = a[i, i];
                        double ajj = a[j, j];
                        a[i, i] = aii - t * aij;
                        a[j, j] = ajj + t * aij;
                        a[i, j] = 0.0;
                        a[j, i] = 0.0;

                        for (int k = 0; k < p; k++)
                        {
                            if (k == i || k == j) continue;
                            double aki = a[k, i], akj = a[k, j];
                            a[k, i] = c * aki - s * akj;
                            a[i, k] = a[k, i];
                            a[k, j] = s * aki + c * akj;
                            a[j, k] = a[k, j];
                        }
                        for (int k = 0; k < p; k++)
                        {
                            double vki = v[k, i], vkj = v[k, j];
                            v[k, i] = c * vki - s * vkj;
                            v[k, j] = s * vki + c * vkj;
                        }
                    }
                }
            }

            evals = new double[p];
            for (int i = 0; i < p; i++) evals[i] = a[i, i];
        }

        internal static double Chi2Quantile95(int df)
        {
            // Wilson-Hilferty approximation accurate to <1% for df >= 1
            if (df == 1) return 3.841;
            if (df == 2) return 5.991;
            double z = 1.6448536;
            double h = 2.0 / (9.0 * df);
            double t = 1.0 - h + z * Math.Sqrt(h);
            return df * t * t * t;
        }

        internal static double Chi2Quantile99(int df)
        {
            if (df == 1) return 6.635;
            if (df == 2) return 9.210;
            double z = 2.3263479;
            double h = 2.0 / (9.0 * df);
            double t = 1.0 - h + z * Math.Sqrt(h);
            return df * t * t * t;
        }
    }
}
