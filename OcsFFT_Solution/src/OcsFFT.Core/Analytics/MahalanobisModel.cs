// =====================================================================
// ENF OcsFFT — Core / Analytics / MahalanobisModel.cs
// ---------------------------------------------------------------------
// LX-20.3: Multivariate Mahalanobis distance with analytical Ledoit-Wolf
// shrinkage and LDL^T solver (no external matrix library).
// =====================================================================

using System;
using Enf.OcsFFT.Core.Features;
using Enf.OcsFFT.Core.Health;

namespace Enf.OcsFFT.Core.Analytics
{
    public sealed class MahalanobisModel : IFaultModel
    {
        public ModelCard Card { get; private set; }
        public double[] Mean { get; private set; }
        public double[] Std { get; private set; }
        public double[,] ShrunkCovariance { get; private set; }
        public double[,] InvCovariance { get; private set; }
        public double ShrinkageAlpha { get; private set; }

        private MahalanobisModel() { }

        public static MahalanobisModel Fit(double[,] x, string[] featureNames = null, string[] units = null)
        {
            if (x == null) throw new ArgumentNullException("x");
            int n = x.GetLength(0);
            int p = x.GetLength(1);
            if (n < 3 || p < 1 || p > 64)
                throw new ArgumentException("Mahalanobis requires n >= 3 and 1 <= p <= 64.");

            var mean = new double[p];
            for (int r = 0; r < n; r++)
                for (int c = 0; c < p; c++)
                    mean[c] += x[r, c];
            for (int c = 0; c < p; c++) mean[c] /= n;

            var xc = new double[n, p];
            var std = new double[p];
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

            var sMat = new double[p, p];
            for (int i = 0; i < p; i++)
            {
                for (int j = i; j < p; j++)
                {
                    double acc = 0.0;
                    for (int r = 0; r < n; r++) acc += xc[r, i] * xc[r, j];
                    double v = acc / n; // MLE covariance for Ledoit-Wolf shrinkage formula
                    sMat[i, j] = v;
                    sMat[j, i] = v;
                }
            }

            double traceS = 0.0;
            double traceS2 = 0.0;
            for (int i = 0; i < p; i++)
            {
                traceS += sMat[i, i];
                for (int j = 0; j < p; j++) traceS2 += sMat[i, j] * sMat[i, j];
            }

            double mu = traceS / p;
            double denom = (n + 2.0) * (traceS2 - traceS * traceS / p);
            double alpha = denom > 1e-18
                ? (((double)(n - 2) / n) * traceS2 + traceS * traceS) / denom
                : 1.0;
            alpha = Math.Max(0.02, Math.Min(1.0, alpha));

            var shrunk = new double[p, p];
            for (int i = 0; i < p; i++)
            {
                for (int j = 0; j < p; j++)
                {
                    double target = i == j ? Math.Max(mu, 1e-12) : 0.0;
                    shrunk[i, j] = (1.0 - alpha) * sMat[i, j] + alpha * target;
                }
                shrunk[i, i] += 1e-12;
            }

            double[,] inv = InvertSymmetricLdl(shrunk, p);
            return new MahalanobisModel
            {
                Mean = mean,
                Std = std,
                ShrunkCovariance = shrunk,
                InvCovariance = inv,
                ShrinkageAlpha = alpha,
                Card = new ModelCard
                {
                    Name = "Mahalanobis",
                    Algorithm = "LedoitWolf-Mahalanobis",
                    Features = AnalyticsHelpers.DefaultFeatureNames(p, featureNames),
                    Units = AnalyticsHelpers.DefaultUnits(p, units),
                    TrainN = n,
                    DataFingerprintSha256 = AnalyticsHelpers.ComputeMatrixSha256(x)
                }
            };
        }

        public double DistanceSquared(double[] x)
        {
            if (x == null || x.Length != Mean.Length)
                throw new ModelMismatchException("Input vector dimension does not match Mahalanobis model.");
            int p = Mean.Length;
            var d = new double[p];
            for (int i = 0; i < p; i++) d[i] = x[i] - Mean[i];

            double d2 = 0.0;
            for (int i = 0; i < p; i++)
            {
                double rowSum = 0.0;
                for (int j = 0; j < p; j++) rowSum += InvCovariance[i, j] * d[j];
                d2 += d[i] * rowSum;
            }
            return Math.Max(0.0, d2);
        }

        public double Distance(double[] x)
        {
            return Math.Sqrt(DistanceSquared(x));
        }

        public Diagnosis Predict(FeatureSet fs)
        {
            return PredictVector(AnalyticsHelpers.ExtractFeatureVector(fs, Card));
        }

        public Diagnosis PredictVector(double[] x)
        {
            double d2 = DistanceSquared(x);
            double d = Math.Sqrt(d2);
            int df = Mean.Length;
            double sus = PcaModel.Chi2Quantile95(df);
            double fail = PcaModel.Chi2Quantile99(df);
            VerdictStatus st = d2 > fail ? VerdictStatus.Fail
                : (d2 > sus ? VerdictStatus.Suspect : VerdictStatus.Pass);

            var diag = new Diagnosis
            {
                Label = st == VerdictStatus.Pass ? "nominal" : (st == VerdictStatus.Suspect ? "suspect" : "outlier"),
                AnomalyScore = d,
                Confidence = st == VerdictStatus.Pass ? Math.Max(0.05, 1.0 - d2 / fail) : (1.0 - Math.Exp(-d2 / fail)),
                Status = st,
                Why = AnalyticsHelpers.BuildZScoreEvidence(x, Mean, Std, Card)
            };
            AnalyticsHelpers.ApplyHonestyGuards(diag, Card, 10);
            return diag;
        }

        internal static double[,] InvertSymmetricLdl(double[,] a, int n)
        {
            var l = new double[n, n];
            var d = new double[n];
            for (int i = 0; i < n; i++)
            {
                double sumD = a[i, i];
                for (int k = 0; k < i; k++) sumD -= l[i, k] * l[i, k] * d[k];
                if (sumD < 1e-15) sumD = 1e-15;
                d[i] = sumD;
                l[i, i] = 1.0;
                for (int j = i + 1; j < n; j++)
                {
                    double sumL = a[j, i];
                    for (int k = 0; k < i; k++) sumL -= l[j, k] * l[i, k] * d[k];
                    l[j, i] = sumL / d[i];
                }
            }

            // Solve A * x = e_col for each column
            var inv = new double[n, n];
            for (int col = 0; col < n; col++)
            {
                var y = new double[n];
                for (int i = 0; i < n; i++)
                {
                    double sum = (i == col) ? 1.0 : 0.0;
                    for (int k = 0; k < i; k++) sum -= l[i, k] * y[k];
                    y[i] = sum;
                }
                for (int i = n - 1; i >= 0; i--)
                {
                    double sum = y[i] / d[i];
                    for (int k = i + 1; k < n; k++) sum -= l[k, i] * inv[k, col];
                    inv[i, col] = sum;
                }
            }
            return inv;
        }
    }
}
