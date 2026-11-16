// =====================================================================
// ENF OcsFFT — Core / Analytics / LogisticRegressionModel.cs
// ---------------------------------------------------------------------
// LX-20.5: L2-regularized binary Logistic Regression via IRLS (Newton-
// Raphson with damped Hessian) + optional Platt scaling calibration.
// =====================================================================

using System;
using Enf.OcsFFT.Core.Features;
using Enf.OcsFFT.Core.Health;

namespace Enf.OcsFFT.Core.Analytics
{
    public sealed class LogisticRegressionModel : IFaultModel
    {
        public ModelCard Card { get; private set; }
        public double[] Weights { get; private set; }
        public double Bias { get; private set; }
        public double[] Mean { get; private set; }
        public double[] Std { get; private set; }
        public double PlattA { get; private set; } = -1.0;
        public double PlattB { get; private set; } = 0.0;

        private LogisticRegressionModel() { }

        public static LogisticRegressionModel Fit(
            double[,] x,
            int[] y,
            double lambda = 0.01,
            int maxIter = 100,
            string[] featureNames = null,
            string[] units = null)
        {
            if (x == null) throw new ArgumentNullException("x");
            if (y == null) throw new ArgumentNullException("y");
            int n = x.GetLength(0);
            int p = x.GetLength(1);
            if (y.Length != n) throw new ArgumentException("y length must match row count.");
            if (n < 4 || p < 1 || p > 64)
                throw new ArgumentException("LogisticRegression requires n >= 4 and 1 <= p <= 64.");

            var mean = new double[p];
            var std = new double[p];
            for (int r = 0; r < n; r++)
                for (int c = 0; c < p; c++) mean[c] += x[r, c];
            for (int c = 0; c < p; c++) mean[c] /= n;

            for (int r = 0; r < n; r++)
                for (int c = 0; c < p; c++)
                {
                    double d = x[r, c] - mean[c];
                    std[c] += d * d;
                }
            for (int c = 0; c < p; c++)
            {
                std[c] = Math.Sqrt(std[c] / Math.Max(1, n - 1));
                if (std[c] < 1e-12) std[c] = 1.0;
            }

            // Augmented design matrix Phi [n, p+1] where col 0..p-1 are raw features and col p is bias 1
            // (We solve directly in raw coordinates to match sklearn LogisticRegression(C=1/lambda).coef_)
            int dDim = p + 1;
            var theta = new double[dDim]; // [w_0..w_{p-1}, bias]

            for (int iter = 0; iter < maxIter; iter++)
            {
                var pHat = new double[n];
                var wDiag = new double[n];
                var grad = new double[dDim];

                for (int i = 0; i < n; i++)
                {
                    double eta = theta[p];
                    for (int j = 0; j < p; j++) eta += theta[j] * x[i, j];
                    double pr = Sigmoid(eta);
                    pHat[i] = pr;
                    wDiag[i] = Math.Max(pr * (1.0 - pr), 1e-9);
                    double err = pr - y[i];
                    for (int j = 0; j < p; j++) grad[j] += x[i, j] * err;
                    grad[p] += err;
                }
                for (int j = 0; j < p; j++) grad[j] += lambda * theta[j];

                // Hessian H = X^T W X + lambda * diag(1..1, 0)
                var h = new double[dDim, dDim];
                for (int i = 0; i < n; i++)
                {
                    double wi = wDiag[i];
                    for (int a = 0; a < dDim; a++)
                    {
                        double xa = a < p ? x[i, a] : 1.0;
                        for (int b = a; b < dDim; b++)
                        {
                            double xb = b < p ? x[i, b] : 1.0;
                            h[a, b] += wi * xa * xb;
                        }
                    }
                }
                for (int a = 0; a < dDim; a++)
                {
                    for (int b = 0; b < a; b++) h[a, b] = h[b, a];
                    h[a, a] += (a < p ? lambda : 1e-10);
                }

                double[] step;
                if (!SolveLinear(h, grad, dDim, out step)) break;

                double normStep = 0.0;
                for (int a = 0; a < dDim; a++)
                {
                    theta[a] -= step[a];
                    normStep += step[a] * step[a];
                }
                if (Math.Sqrt(normStep) < 1e-8) break;
            }

            var weights = new double[p];
            Array.Copy(theta, 0, weights, 0, p);

            return new LogisticRegressionModel
            {
                Weights = weights,
                Bias = theta[p],
                Mean = mean,
                Std = std,
                Card = new ModelCard
                {
                    Name = "LogisticRegression",
                    Algorithm = "IRLS Logistic Regression (L2)",
                    Features = AnalyticsHelpers.DefaultFeatureNames(p, featureNames),
                    Units = AnalyticsHelpers.DefaultUnits(p, units),
                    TrainN = n,
                    DataFingerprintSha256 = AnalyticsHelpers.ComputeMatrixSha256(x)
                }
            };
        }

        public double DecisionScore(double[] x)
        {
            if (x == null || x.Length != Weights.Length)
                throw new ModelMismatchException("Input vector dimension does not match LogisticRegression model.");
            double s = Bias;
            for (int j = 0; j < Weights.Length; j++) s += Weights[j] * x[j];
            return s;
        }

        public double[] Probabilities(double[] x)
        {
            double p1 = Sigmoid(-(PlattA * DecisionScore(x) + PlattB));
            return new[] { 1.0 - p1, p1 };
        }

        public void SetPlattCalibration(double a, double b)
        {
            PlattA = a;
            PlattB = b;
        }

        public Diagnosis Predict(FeatureSet fs)
        {
            return PredictVector(AnalyticsHelpers.ExtractFeatureVector(fs, Card));
        }

        public Diagnosis PredictVector(double[] x)
        {
            double[] probs = Probabilities(x);
            double p1 = probs[1];
            bool fault = p1 >= 0.5;
            double conf = fault ? p1 : probs[0];
            VerdictStatus st = p1 >= 0.7 ? VerdictStatus.Fail
                : (p1 >= 0.35 ? VerdictStatus.Suspect : VerdictStatus.Pass);

            var diag = new Diagnosis
            {
                Label = fault ? "fault" : "nominal",
                Confidence = conf,
                AnomalyScore = p1,
                Status = st,
                Why = AnalyticsHelpers.BuildZScoreEvidence(x, Mean, Std, Card)
            };
            AnalyticsHelpers.ApplyHonestyGuards(diag, Card, 10);
            return diag;
        }

        private static double Sigmoid(double z)
        {
            if (z >= 0.0)
            {
                double e = Math.Exp(-z);
                return 1.0 / (1.0 + e);
            }
            double ep = Math.Exp(z);
            return ep / (1.0 + ep);
        }

        private static bool SolveLinear(double[,] aIn, double[] bIn, int n, out double[] x)
        {
            x = new double[n];
            var a = new double[n, n + 1];
            for (int r = 0; r < n; r++)
            {
                for (int c = 0; c < n; c++) a[r, c] = aIn[r, c];
                a[r, n] = bIn[r];
            }

            for (int col = 0; col < n; col++)
            {
                int pivot = col;
                double maxAbs = Math.Abs(a[col, col]);
                for (int r = col + 1; r < n; r++)
                {
                    if (Math.Abs(a[r, col]) > maxAbs) { maxAbs = Math.Abs(a[r, col]); pivot = r; }
                }
                if (maxAbs < 1e-15) return false;
                if (pivot != col)
                {
                    for (int c = col; c <= n; c++)
                    {
                        double t = a[col, c]; a[col, c] = a[pivot, c]; a[pivot, c] = t;
                    }
                }
                double diag = a[col, col];
                for (int r = col + 1; r < n; r++)
                {
                    double f = a[r, col] / diag;
                    for (int c = col; c <= n; c++) a[r, c] -= f * a[col, c];
                }
            }

            for (int r = n - 1; r >= 0; r--)
            {
                double sum = a[r, n];
                for (int c = r + 1; c < n; c++) sum -= a[r, c] * x[c];
                x[r] = sum / a[r, r];
            }
            return true;
        }
    }
}
