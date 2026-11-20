// =====================================================================
// ENF OcsFFT — Core / Analytics / ModelEvaluator.cs
// ---------------------------------------------------------------------
// LX-20.6 & 20.7: Deterministic stratified K-fold cross-validation,
// ROC/AUC, confusion matrix, and EWMA/CUSUM time-series drift detection.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Analytics
{
    public sealed class RocCurve
    {
        public double[] Fpr = new double[0];
        public double[] Tpr = new double[0];
        public double[] Thresholds = new double[0];
    }

    public sealed class CvResult
    {
        public double MeanAccuracy;
        public double StdAccuracy;
        public double MeanAuc;
        public int[,] ConfusionMatrix = new int[2, 2];
    }

    public static class ModelEvaluator
    {
        /// <summary>Deterministic stratified K-fold evaluation for binary models.</summary>
        public static CvResult StratifiedKFoldBinary(
            Func<double[,], int[], IFaultModel> trainer,
            double[,] x,
            int[] y,
            int kFolds = 5,
            int seed = 42)
        {
            if (trainer == null) throw new ArgumentNullException("trainer");
            if (x == null || y == null) throw new ArgumentNullException("x");
            if (kFolds < 2) throw new ArgumentOutOfRangeException("kFolds", "kFolds must be >= 2.");
            int n = x.GetLength(0);
            int p = x.GetLength(1);
            if (y.Length != n || n < kFolds) throw new ArgumentException("Invalid dataset or fold count.");

            var posIdx = new List<int>();
            var negIdx = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (y[i] == 1) posIdx.Add(i);
                else negIdx.Add(i);
            }
            if (posIdx.Count < kFolds || negIdx.Count < kFolds)
                throw new ArgumentException("Each class must have at least kFolds samples for stratified K-fold evaluation.");

            var rng = new Random(seed);
            ShuffleDeterministic(posIdx, rng);
            ShuffleDeterministic(negIdx, rng);

            var foldOf = new int[n];
            for (int i = 0; i < posIdx.Count; i++) foldOf[posIdx[i]] = i % kFolds;
            for (int i = 0; i < negIdx.Count; i++) foldOf[negIdx[i]] = i % kFolds;

            var accs = new double[kFolds];
            var aucs = new double[kFolds];
            var cm = new int[2, 2];

            for (int fold = 0; fold < kFolds; fold++)
            {
                var trIdx = new List<int>();
                var teIdx = new List<int>();
                for (int i = 0; i < n; i++)
                {
                    if (foldOf[i] == fold) teIdx.Add(i);
                    else trIdx.Add(i);
                }

                var xTr = SliceRows(x, trIdx, p);
                var yTr = new int[trIdx.Count];
                for (int i = 0; i < trIdx.Count; i++) yTr[i] = y[trIdx[i]];

                IFaultModel model = trainer(xTr, yTr);
                var scores = new double[teIdx.Count];
                var labels = new int[teIdx.Count];
                int correct = 0;
                for (int i = 0; i < teIdx.Count; i++)
                {
                    var row = ExtractRow(x, teIdx[i], p);
                    Diagnosis d = model.PredictVector(row);
                    int pred = (d.AnomalyScore >= 0.5 || string.Equals(d.Label, "fault", StringComparison.Ordinal)
                        || string.Equals(d.Label, "1", StringComparison.Ordinal)) ? 1 : 0;
                    int actual = y[teIdx[i]] == 1 ? 1 : 0;
                    scores[i] = d.AnomalyScore;
                    labels[i] = actual;
                    if (pred == actual) correct++;
                    cm[actual, pred]++;
                }
                accs[fold] = teIdx.Count > 0 ? (double)correct / teIdx.Count : 0.0;
                aucs[fold] = Auc(Roc(scores, labels));
            }

            double mAcc = 0.0, mAuc = 0.0;
            for (int f = 0; f < kFolds; f++) { mAcc += accs[f]; mAuc += aucs[f]; }
            mAcc /= kFolds;
            mAuc /= kFolds;
            double varAcc = 0.0;
            for (int f = 0; f < kFolds; f++) varAcc += (accs[f] - mAcc) * (accs[f] - mAcc);

            return new CvResult
            {
                MeanAccuracy = mAcc,
                StdAccuracy = Math.Sqrt(varAcc / kFolds),
                MeanAuc = mAuc,
                ConfusionMatrix = cm
            };
        }

        public static RocCurve Roc(double[] scores, int[] labels)
        {
            if (scores == null || labels == null || scores.Length != labels.Length || scores.Length == 0)
                throw new ArgumentException("Scores and labels must match and be non-empty.");

            int n = scores.Length;
            int totalPos = 0, totalNeg = 0;
            var order = new int[n];
            for (int i = 0; i < n; i++)
            {
                order[i] = i;
                if (labels[i] == 1) totalPos++;
                else totalNeg++;
            }
            Array.Sort(order, delegate(int a, int b) { return scores[b].CompareTo(scores[a]); });

            var fpr = new List<double> { 0.0 };
            var tpr = new List<double> { 0.0 };
            var th = new List<double> { double.PositiveInfinity };

            int tp = 0, fp = 0;
            for (int i = 0; i < n; i++)
            {
                if (labels[order[i]] == 1) tp++;
                else fp++;
                if (i == n - 1 || scores[order[i]] != scores[order[i + 1]])
                {
                    fpr.Add(totalNeg > 0 ? (double)fp / totalNeg : 0.0);
                    tpr.Add(totalPos > 0 ? (double)tp / totalPos : 0.0);
                    th.Add(scores[order[i]]);
                }
            }

            return new RocCurve
            {
                Fpr = fpr.ToArray(),
                Tpr = tpr.ToArray(),
                Thresholds = th.ToArray()
            };
        }

        public static double Auc(RocCurve roc)
        {
            if (roc == null || roc.Fpr.Length < 2) return 0.5;
            // Degenerate single-class fold where FPR or TPR never advances from 0
            double maxFpr = roc.Fpr[roc.Fpr.Length - 1];
            double maxTpr = roc.Tpr[roc.Tpr.Length - 1];
            if (maxFpr <= 0.0 || maxTpr <= 0.0) return 0.5;
            double area = 0.0;
            for (int i = 1; i < roc.Fpr.Length; i++)
            {
                double dx = roc.Fpr[i] - roc.Fpr[i - 1];
                area += 0.5 * (roc.Tpr[i] + roc.Tpr[i - 1]) * dx;
            }
            return area;
        }

        private static void ShuffleDeterministic(List<int> list, Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                int t = list[i]; list[i] = list[j]; list[j] = t;
            }
        }

        private static double[,] SliceRows(double[,] x, List<int> indices, int p)
        {
            var m = new double[indices.Count, p];
            for (int r = 0; r < indices.Count; r++)
                for (int c = 0; c < p; c++) m[r, c] = x[indices[r], c];
            return m;
        }

        private static double[] ExtractRow(double[,] x, int row, int p)
        {
            var r = new double[p];
            for (int c = 0; c < p; c++) r[c] = x[row, c];
            return r;
        }
    }

    public static class DriftDetector
    {
        public static bool[] EwmaControlChart(double[] x, double mu0, double sigma, double lambda = 0.1, double lFactor = 3.0)
        {
            if (x == null) throw new ArgumentNullException("x");
            if (!(sigma > 0.0)) throw new ArgumentOutOfRangeException("sigma");
            if (!(lambda > 0.0 && lambda <= 1.0)) throw new ArgumentOutOfRangeException("lambda");

            var alarms = new bool[x.Length];
            double z = mu0;
            double steadyRadius = lFactor * sigma * Math.Sqrt(lambda / (2.0 - lambda));
            for (int i = 0; i < x.Length; i++)
            {
                z = lambda * x[i] + (1.0 - lambda) * z;
                alarms[i] = Math.Abs(z - mu0) > steadyRadius;
            }
            return alarms;
        }

        public static int[] CusumChangePoints(double[] x, double mu0, double sigma, double kSlack = 0.5, double hLimit = 5.0)
        {
            if (x == null) throw new ArgumentNullException("x");
            if (!(sigma > 0.0)) throw new ArgumentOutOfRangeException("sigma");

            var changes = new List<int>();
            double sPos = 0.0;
            double sNeg = 0.0;
            for (int i = 0; i < x.Length; i++)
            {
                double stdVal = (x[i] - mu0) / sigma;
                sPos = Math.Max(0.0, sPos + stdVal - kSlack);
                sNeg = Math.Max(0.0, sNeg - stdVal - kSlack);
                if (sPos > hLimit || sNeg > hLimit)
                {
                    changes.Add(i);
                    sPos = 0.0;
                    sNeg = 0.0;
                }
            }
            return changes.ToArray();
        }
    }
}
