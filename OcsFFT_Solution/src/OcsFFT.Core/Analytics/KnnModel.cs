// =====================================================================
// ENF OcsFFT — Core / Analytics / KnnModel.cs
// ---------------------------------------------------------------------
// LX-20.4: Deterministic k-NN classifier and distance-based anomaly
// scorer in standardized feature space with ordinal tie-breaking.
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Features;
using Enf.OcsFFT.Core.Health;

namespace Enf.OcsFFT.Core.Analytics
{
    public sealed class KnnModel : IFaultModel
    {
        public ModelCard Card { get; private set; }
        public int K { get; private set; }
        public double[] Mean { get; private set; }
        public double[] Std { get; private set; }

        private double[,] _xNorm;
        private string[] _labels;
        private double _trainDistThreshold;

        private KnnModel() { }

        public static KnnModel Fit(double[,] x, string[] labels, int k = 5,
            string[] featureNames = null, string[] units = null, bool standardize = true)
        {
            if (x == null) throw new ArgumentNullException("x");
            if (labels == null) throw new ArgumentNullException("labels");
            int n = x.GetLength(0);
            int p = x.GetLength(1);
            if (labels.Length != n) throw new ArgumentException("Labels length must equal row count.");
            if (n < 2 || p < 1) throw new ArgumentException("Need at least 2 samples.");
            int kEff = Math.Max(1, Math.Min(k, n));

            var mean = new double[p];
            var std = new double[p];
            if (standardize)
            {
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
            }
            else
            {
                for (int c = 0; c < p; c++) std[c] = 1.0;
            }

            var norm = new double[n, p];
            for (int r = 0; r < n; r++)
                for (int c = 0; c < p; c++)
                    norm[r, c] = (x[r, c] - mean[c]) / std[c];

            // Compute leave-one-out k-NN distance baseline (95th percentile)
            var selfDists = new double[n];
            for (int i = 0; i < n; i++)
            {
                var dists = new List<double>(n - 1);
                for (int j = 0; j < n; j++)
                {
                    if (i == j) continue;
                    double d2 = 0.0;
                    for (int c = 0; c < p; c++)
                    {
                        double df = norm[i, c] - norm[j, c];
                        d2 += df * df;
                    }
                    dists.Add(Math.Sqrt(d2));
                }
                dists.Sort();
                int take = Math.Min(kEff, dists.Count);
                double avg = 0.0;
                for (int m = 0; m < take; m++) avg += dists[m];
                selfDists[i] = take > 0 ? avg / take : 0.0;
            }
            Array.Sort(selfDists);
            double thresh = selfDists[Math.Min(n - 1, (int)Math.Floor(0.95 * (n - 1)))];

            return new KnnModel
            {
                K = kEff,
                Mean = mean,
                Std = std,
                _xNorm = norm,
                _labels = (string[])labels.Clone(),
                _trainDistThreshold = Math.Max(thresh, 1e-6),
                Card = new ModelCard
                {
                    Name = "k-NN",
                    Algorithm = "k-NN (Euclidean, k=" + kEff + ")",
                    Features = AnalyticsHelpers.DefaultFeatureNames(p, featureNames),
                    Units = AnalyticsHelpers.DefaultUnits(p, units),
                    TrainN = n,
                    DataFingerprintSha256 = AnalyticsHelpers.ComputeMatrixSha256(x)
                }
            };
        }

        public string PredictLabel(double[] x)
        {
            return PredictVector(x).Label;
        }

        public Diagnosis Predict(FeatureSet fs)
        {
            return PredictVector(AnalyticsHelpers.ExtractFeatureVector(fs, Card));
        }

        public Diagnosis PredictVector(double[] x)
        {
            if (x == null || x.Length != Mean.Length)
                throw new ModelMismatchException("Input vector dimension does not match k-NN model.");

            int n = _xNorm.GetLength(0);
            int p = Mean.Length;
            var xN = new double[p];
            for (int c = 0; c < p; c++) xN[c] = (x[c] - Mean[c]) / Std[c];

            var nbrs = new List<KeyValuePair<double, int>>(n);
            for (int i = 0; i < n; i++)
            {
                double d2 = 0.0;
                for (int c = 0; c < p; c++)
                {
                    double df = xN[c] - _xNorm[i, c];
                    d2 += df * df;
                }
                nbrs.Add(new KeyValuePair<double, int>(Math.Sqrt(d2), i));
            }
            nbrs.Sort(delegate(KeyValuePair<double, int> a, KeyValuePair<double, int> b)
            {
                int cmp = a.Key.CompareTo(b.Key);
                return cmp != 0 ? cmp : a.Value.CompareTo(b.Value);
            });

            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            double distSum = 0.0;
            for (int m = 0; m < K; m++)
            {
                distSum += nbrs[m].Key;
                string lbl = _labels[nbrs[m].Value] ?? "";
                int cur;
                counts.TryGetValue(lbl, out cur);
                counts[lbl] = cur + 1;
            }

            string bestLabel = "";
            int bestVotes = -1;
            foreach (KeyValuePair<string, int> kv in counts)
            {
                if (kv.Value > bestVotes || (kv.Value == bestVotes && string.CompareOrdinal(kv.Key, bestLabel) < 0))
                {
                    bestVotes = kv.Value;
                    bestLabel = kv.Key;
                }
            }

            double avgDist = distSum / K;
            double ratio = avgDist / _trainDistThreshold;
            VerdictStatus st = ratio > 2.0 ? VerdictStatus.Fail
                : (ratio > 1.25 ? VerdictStatus.Suspect : VerdictStatus.Pass);

            var diag = new Diagnosis
            {
                Label = bestLabel,
                Confidence = (double)bestVotes / K,
                AnomalyScore = avgDist,
                Status = st,
                Why = AnalyticsHelpers.BuildZScoreEvidence(x, Mean, Std, Card)
            };
            AnalyticsHelpers.ApplyHonestyGuards(diag, Card, 10);
            return diag;
        }
    }
}
