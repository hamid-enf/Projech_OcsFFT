// =====================================================================
// ENF OcsFFT — Core / Health / HealthEvaluator.cs
// ---------------------------------------------------------------------
// LX-03: Golden baseline builder + robust z / absolute-bound /
// shrinkage-Mahalanobis evaluator with explicit quality gates.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Features;

namespace Enf.OcsFFT.Core.Health
{
    public static class HealthEvaluator
    {
        public const double MadConsistencyFactor = 1.482602218505602;

        public static Baseline BuildBaseline(string id, string deviceName, string lab,
            IList<FeatureSet> goldenRuns, BaselineConditions conditions = null)
        {
            if (goldenRuns == null) throw new ArgumentNullException("goldenRuns");

            var baseline = new Baseline
            {
                Id = id ?? "",
                DeviceName = deviceName ?? "",
                Lab = lab ?? "",
                CreatedUtc = DateTime.UtcNow,
                GoldenRunCount = 0,
                Conditions = conditions ?? new BaselineConditions()
            };

            if (goldenRuns.Count == 0) return baseline;

            var valuesByFeature = new Dictionary<string, List<double>>(StringComparer.Ordinal);
            var unitsByFeature = new Dictionary<string, string>(StringComparer.Ordinal);

            int validRunCount = 0;
            for (int r = 0; r < goldenRuns.Count; r++)
            {
                FeatureSet fs = goldenRuns[r];
                if (fs == null) continue;
                validRunCount++;
                var vec = new Dictionary<string, double>(StringComparer.Ordinal);
                for (int i = 0; i < fs.Items.Count; i++)
                {
                    FeatureValue item = fs.Items[i];
                    if (!item.IsValid) continue;
                    List<double> list;
                    if (!valuesByFeature.TryGetValue(item.Name, out list))
                    {
                        list = new List<double>();
                        valuesByFeature[item.Name] = list;
                        unitsByFeature[item.Name] = item.Unit;
                    }
                    list.Add(item.Value);
                    vec[item.Name] = item.Value;
                }
                baseline.GoldenVectors.Add(vec);
            }
            baseline.GoldenRunCount = validRunCount;

            foreach (KeyValuePair<string, List<double>> kv in valuesByFeature)
            {
                List<double> vals = kv.Value;
                int n = vals.Count;
                if (n == 0) continue;

                var arr = vals.ToArray();
                Array.Sort(arr);
                double median = MedianSorted(arr);

                var dev = new double[n];
                double sum = 0.0;
                for (int i = 0; i < n; i++)
                {
                    sum += arr[i];
                    dev[i] = Math.Abs(arr[i] - median);
                }
                Array.Sort(dev);
                double mad = MedianSorted(dev);
                double mean = sum / n;
                double ss = 0.0;
                for (int i = 0; i < n; i++)
                {
                    double d = arr[i] - mean;
                    ss += d * d;
                }
                double std = n > 1 ? Math.Sqrt(ss / (n - 1)) : 0.0;

                baseline.Stats[kv.Key] = new FeatureStat
                {
                    Name = kv.Key,
                    Unit = unitsByFeature[kv.Key],
                    Median = median,
                    RobustScale = MadConsistencyFactor * mad,
                    Mean = mean,
                    Std = std,
                    Count = n
                };
            }

            return baseline;
        }

        public static Verdict Evaluate(Baseline baseline, FeatureSet sample,
            HealthQualityContext quality = null, HealthEvalOptions options = null)
        {
            if (sample == null) throw new ArgumentNullException("sample");
            HealthEvalOptions opt = options ?? HealthEvalOptions.Default;
            HealthQualityContext q = quality ?? new HealthQualityContext();

            var verdict = new Verdict();

            if (baseline == null || baseline.GoldenRunCount < opt.MinGoldenRuns || baseline.Stats.Count == 0)
            {
                verdict.QualityFlags.Add("insufficient-baseline("
                    + (baseline != null ? baseline.GoldenRunCount : 0) + "<" + opt.MinGoldenRuns + ")");
            }
            else
            {
                foreach (KeyValuePair<string, FeatureStat> kv in baseline.Stats)
                {
                    FeatureStat st = kv.Value;
                    if (st == null || double.IsNaN(st.Median) || double.IsInfinity(st.Median)
                        || double.IsNaN(st.RobustScale) || double.IsInfinity(st.RobustScale)
                        || st.RobustScale < 0.0)
                    {
                        verdict.QualityFlags.Add("corrupt-baseline-stat(" + kv.Key + ")");
                        break;
                    }
                }
            }

            if (q.StreamGapCount > 0 || q.StreamLostSamples > 0)
            {
                verdict.QualityFlags.Add("stream-discontinuity(gaps=" + q.StreamGapCount
                    + ",lost=" + q.StreamLostSamples + ")");
            }
            if (q.RailSaturated || q.ClippedFraction > 0.005)
            {
                verdict.QualityFlags.Add("adc-clipping("
                    + (q.ClippedFraction * 100.0).ToString("0.##", CultureInfo.InvariantCulture) + "%)");
            }
            if (!double.IsNaN(q.SnrDb) && q.SnrDb < 10.0)
            {
                verdict.QualityFlags.Add("low-snr("
                    + q.SnrDb.ToString("0.#", CultureInfo.InvariantCulture) + "dB)");
            }
            if (sample.SamplesUsed < q.MinSamples)
            {
                verdict.QualityFlags.Add("low-sample-count(" + sample.SamplesUsed + "<" + q.MinSamples + ")");
            }
            double domFreq = sample.GetValueOrNaN("dominant_freq");
            if (!double.IsNaN(domFreq) && domFreq > 0.0 && sample.SampleRateHz > 0.0
                && sample.SampleRateHz < 10.0 * domFreq)
            {
                verdict.QualityFlags.Add("undersampled(fs="
                    + sample.SampleRateHz.ToString("0.#", CultureInfo.InvariantCulture)
                    + "<10x*" + domFreq.ToString("0.#", CultureInfo.InvariantCulture) + ")");
            }

            if (baseline != null && baseline.Conditions != null
                && !string.IsNullOrEmpty(baseline.Conditions.ChannelUnit)
                && !string.IsNullOrEmpty(sample.SignalUnit)
                && !string.Equals(baseline.Conditions.ChannelUnit, sample.SignalUnit, StringComparison.OrdinalIgnoreCase))
            {
                verdict.QualityFlags.Add("unit-mismatch(" + sample.SignalUnit + "!=" + baseline.Conditions.ChannelUnit + ")");
            }

            if (verdict.QualityFlags.Count > 0)
            {
                verdict.Status = VerdictStatus.Unknown;
                verdict.Score = double.NaN;
                verdict.Summary = "Unknown: quality gate refused evaluation ("
                    + string.Join(", ", verdict.QualityFlags) + ").";
                return verdict;
            }

            var allEvidence = new List<Evidence>();
            double maxAbsZ = 0.0;
            bool anyFail = false;
            bool anySuspect = false;
            var comparedNames = new List<string>();
            var sampleMap = new Dictionary<string, double>(StringComparer.Ordinal);

            for (int i = 0; i < sample.Items.Count; i++)
            {
                FeatureValue fv = sample.Items[i];
                if (!fv.IsValid) continue;

                FeatureStat stat;
                if (!baseline.Stats.TryGetValue(fv.Name, out stat) || stat == null) continue;

                HealthThresholdRule rule;
                opt.Rules.TryGetValue(fv.Name, out rule);

                double suspectZ = rule != null ? rule.SuspectZ : opt.DefaultSuspectZ;
                double failZ = rule != null ? rule.FailZ : opt.DefaultFailZ;
                double floor = rule != null ? rule.ScaleFloor : opt.DefaultScaleFloor;
                if (floor <= 0.0) floor = 1e-12;
                double relFloor = Math.Abs(stat.Median) * opt.DefaultRelativeScaleFloor;
                if (relFloor > floor) floor = relFloor;

                double denom = stat.RobustScale > floor ? stat.RobustScale : floor;
                double z = (fv.Value - stat.Median) / denom;
                double absZ = Math.Abs(z);
                if (absZ > maxAbsZ) maxAbsZ = absZ;

                VerdictStatus fStatus = VerdictStatus.Pass;
                string direction = "match";
                if (z > suspectZ) direction = "high";
                else if (z < -suspectZ) direction = "low";

                if (absZ > failZ)
                {
                    fStatus = VerdictStatus.Fail;
                    anyFail = true;
                }
                else if (absZ > suspectZ)
                {
                    fStatus = VerdictStatus.Suspect;
                    anySuspect = true;
                }

                if (rule != null)
                {
                    if ((rule.HasAbsoluteMin && fv.Value < rule.AbsoluteMin)
                        || (rule.HasAbsoluteMax && fv.Value > rule.AbsoluteMax))
                    {
                        fStatus = VerdictStatus.Fail;
                        direction = "out-of-spec";
                        anyFail = true;
                    }
                }

                comparedNames.Add(fv.Name);
                sampleMap[fv.Name] = fv.Value;

                allEvidence.Add(new Evidence
                {
                    Feature = fv.Name,
                    Unit = fv.Unit,
                    Value = fv.Value,
                    BaselineMedian = stat.Median,
                    RobustZ = z,
                    Threshold = fStatus == VerdictStatus.Fail ? failZ : suspectZ,
                    Direction = direction,
                    FeatureStatus = fStatus
                });
            }

            if (allEvidence.Count == 0)
            {
                verdict.Status = VerdictStatus.Unknown;
                verdict.QualityFlags.Add("no-overlapping-features");
                verdict.Score = double.NaN;
                verdict.Summary = "Unknown: no overlapping valid features with baseline.";
                return verdict;
            }

            allEvidence.Sort(delegate(Evidence a, Evidence b)
            {
                // Out-of-spec / Fail features rank before Suspect/Pass even when RobustZ is small
                int sc = ((int)b.FeatureStatus).CompareTo((int)a.FeatureStatus);
                if (sc != 0) return sc;
                int cmp = Math.Abs(b.RobustZ).CompareTo(Math.Abs(a.RobustZ));
                return cmp != 0 ? cmp : string.CompareOrdinal(a.Feature, b.Feature);
            });

            int topK = opt.TopContributors > 0 ? Math.Min(opt.TopContributors, allEvidence.Count) : allEvidence.Count;
            for (int i = 0; i < topK; i++)
            {
                verdict.Evidence.Add(allEvidence[i]);
            }

            // Optional shrinkage Mahalanobis distance when golden sample count >= 3 * dim
            if (opt.UseMahalanobisWhenEligible
                && comparedNames.Count >= 2
                && baseline.GoldenVectors != null
                && baseline.GoldenVectors.Count >= 3 * comparedNames.Count)
            {
                double mDist = ComputeShrinkageMahalanobis(
                    baseline, comparedNames, sampleMap, opt.MahalanobisShrinkage);
                verdict.MahalanobisDistance = mDist;
            }

            verdict.Score = maxAbsZ;
            verdict.Status = anyFail ? VerdictStatus.Fail
                : (anySuspect ? VerdictStatus.Suspect : VerdictStatus.Pass);

            Evidence top = verdict.Evidence[0];
            verdict.Summary = verdict.Status + " (max|z|="
                + maxAbsZ.ToString("0.00", CultureInfo.InvariantCulture)
                + ", top=" + top.Feature
                + " z=" + top.RobustZ.ToString("0.00", CultureInfo.InvariantCulture) + ")";
            return verdict;
        }

        private static double ComputeShrinkageMahalanobis(Baseline baseline,
            List<string> cols, Dictionary<string, double> xMap, double shrinkage)
        {
            int d = cols.Count;
            int n = baseline.GoldenVectors.Count;
            var rows = new List<double[]>(n);
            for (int r = 0; r < n; r++)
            {
                Dictionary<string, double> gv = baseline.GoldenVectors[r];
                if (gv == null) continue;
                var row = new double[d];
                bool ok = true;
                for (int j = 0; j < d; j++)
                {
                    double v;
                    if (!gv.TryGetValue(cols[j], out v) || double.IsNaN(v) || double.IsInfinity(v))
                    {
                        ok = false;
                        break;
                    }
                    row[j] = v;
                }
                if (ok) rows.Add(row);
            }
            if (rows.Count < 3 * d) return double.NaN;

            var mean = new double[d];
            for (int r = 0; r < rows.Count; r++)
            {
                for (int j = 0; j < d; j++) mean[j] += rows[r][j];
            }
            for (int j = 0; j < d; j++) mean[j] /= rows.Count;

            // Standardize dimensions before shrinkage so Hz (1e3..1e6) does not blind mV/mA (1e-4)
            var std = new double[d];
            double invN = 1.0 / (rows.Count - 1);
            for (int j = 0; j < d; j++)
            {
                double v = 0.0;
                for (int r = 0; r < rows.Count; r++)
                {
                    double dj = rows[r][j] - mean[j];
                    v += dj * dj;
                }
                std[j] = Math.Max(1e-9, Math.Sqrt(v * invN));
            }

            var cov = new double[d, d];
            for (int r = 0; r < rows.Count; r++)
            {
                for (int i = 0; i < d; i++)
                {
                    double di = (rows[r][i] - mean[i]) / std[i];
                    for (int j = i; j < d; j++)
                    {
                        cov[i, j] += di * ((rows[r][j] - mean[j]) / std[j]);
                    }
                }
            }
            for (int i = 0; i < d; i++)
            {
                for (int j = i; j < d; j++)
                {
                    cov[i, j] *= invN;
                    cov[j, i] = cov[i, j];
                }
            }
            double alpha = Math.Max(0.01, Math.Min(0.99, shrinkage));
            for (int i = 0; i < d; i++)
            {
                for (int j = 0; j < d; j++)
                {
                    cov[i, j] = (1.0 - alpha) * cov[i, j] + (i == j ? alpha : 0.0);
                }
            }

            var diff = new double[d];
            for (int j = 0; j < d; j++) diff[j] = (xMap[cols[j]] - mean[j]) / std[j];

            double[] sol = SolveLinearSystem(cov, diff, d);
            if (sol == null) return double.NaN;
            double quad = 0.0;
            for (int j = 0; j < d; j++) quad += diff[j] * sol[j];
            return quad >= 0.0 ? Math.Sqrt(quad) : double.NaN;
        }

        private static double[] SolveLinearSystem(double[,] a, double[] b, int n)
        {
            var m = new double[n, n + 1];
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++) m[i, j] = a[i, j];
                m[i, n] = b[i];
            }

            for (int col = 0; col < n; col++)
            {
                int pivot = col;
                double best = Math.Abs(m[col, col]);
                for (int row = col + 1; row < n; row++)
                {
                    double v = Math.Abs(m[row, col]);
                    if (v > best)
                    {
                        best = v;
                        pivot = row;
                    }
                }
                if (best < 1e-12) return null;
                if (pivot != col)
                {
                    for (int k = col; k <= n; k++)
                    {
                        double tmp = m[col, k];
                        m[col, k] = m[pivot, k];
                        m[pivot, k] = tmp;
                    }
                }
                double diag = m[col, col];
                for (int row = col + 1; row < n; row++)
                {
                    double factor = m[row, col] / diag;
                    for (int k = col; k <= n; k++)
                    {
                        m[row, k] -= factor * m[col, k];
                    }
                }
            }

            var x = new double[n];
            for (int i = n - 1; i >= 0; i--)
            {
                double s = m[i, n];
                for (int j = i + 1; j < n; j++) s -= m[i, j] * x[j];
                x[i] = s / m[i, i];
            }
            return x;
        }

        private static double MedianSorted(double[] sorted)
        {
            int n = sorted.Length;
            if (n == 0) return double.NaN;
            int mid = n / 2;
            if ((n & 1) == 1) return sorted[mid];
            return 0.5 * (sorted[mid - 1] + sorted[mid]);
        }
    }
}
