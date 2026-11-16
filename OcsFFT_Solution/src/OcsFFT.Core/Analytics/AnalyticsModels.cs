// =====================================================================
// ENF OcsFFT — Core / Analytics / AnalyticsModels.cs
// ---------------------------------------------------------------------
// LX-20.1 & 20.8: Shared contracts, ModelCard provenance (SHA-256 of
// training data), and honesty guards for deterministic offline AI/ML
// fault models. Reuses FeatureSet (LX-02) and Evidence/VerdictStatus (LX-03).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Enf.OcsFFT.Core.Features;
using Enf.OcsFFT.Core.Health;

namespace Enf.OcsFFT.Core.Analytics
{
    public sealed class ModelMismatchException : InvalidOperationException
    {
        public ModelMismatchException(string message) : base(message) { }
    }

    public sealed class ModelCard
    {
        public string Name = "";
        public string Version = "1.0";
        public string Algorithm = "";
        public string[] Features = new string[0];
        public string[] Units = new string[0];
        public int TrainN;
        public Dictionary<string, double> CrossValScores = new Dictionary<string, double>(StringComparer.Ordinal);
        public string DataFingerprintSha256 = "";
        public DateTime CreatedUtc = DateTime.UtcNow;

        public string ToJson()
        {
            var d = new Dictionary<string, object>
            {
                { "name", Name ?? "" },
                { "version", Version ?? "1.0" },
                { "algorithm", Algorithm ?? "" },
                { "features", Features ?? new string[0] },
                { "units", Units ?? new string[0] },
                { "trainN", TrainN },
                { "crossValScores", CrossValScores ?? new Dictionary<string, double>() },
                { "dataFingerprintSha256", DataFingerprintSha256 ?? "" },
                { "createdUtc", CreatedUtc.ToString("O", CultureInfo.InvariantCulture) }
            };
            return Json.Write(d);
        }
    }

    public sealed class Diagnosis
    {
        public string Label = "unknown";
        public double Confidence;
        public double AnomalyScore;
        public List<Evidence> Why = new List<Evidence>();
        public VerdictStatus Status = VerdictStatus.Unknown;
        public string Note = "";
    }

    public interface IFaultModel
    {
        ModelCard Card { get; }
        Diagnosis Predict(FeatureSet fs);
        Diagnosis PredictVector(double[] x);
    }

    public static class AnalyticsHelpers
    {
        public static string ComputeMatrixSha256(double[,] x)
        {
            if (x == null) return "";
            int rows = x.GetLength(0);
            int cols = x.GetLength(1);
            var sb = new StringBuilder(rows * cols * 12);
            sb.Append(rows).Append('x').Append(cols).Append(':');
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    sb.Append(x[r, c].ToString("R", CultureInfo.InvariantCulture)).Append(';');
                }
            }
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
                var hex = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) hex.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return hex.ToString();
            }
        }

        public static double[] ExtractFeatureVector(FeatureSet fs, ModelCard card)
        {
            if (fs == null) throw new ArgumentNullException("fs");
            if (card == null || card.Features == null || card.Features.Length == 0)
                throw new ModelMismatchException("ModelCard does not specify expected features.");

            var v = new double[card.Features.Length];
            for (int i = 0; i < card.Features.Length; i++)
            {
                FeatureValue fv;
                if (!fs.TryGet(card.Features[i], out fv) || !fv.IsValid || double.IsNaN(fv.Value) || double.IsInfinity(fv.Value))
                {
                    throw new ModelMismatchException("FeatureSet missing valid feature '" + card.Features[i] + "'.");
                }
                v[i] = fv.Value;
            }
            return v;
        }

        public static string[] DefaultFeatureNames(int p, string[] names)
        {
            if (names != null && names.Length == p) return (string[])names.Clone();
            var arr = new string[p];
            for (int i = 0; i < p; i++) arr[i] = "f" + i.ToString(CultureInfo.InvariantCulture);
            return arr;
        }

        public static string[] DefaultUnits(int p, string[] units)
        {
            if (units != null && units.Length == p) return (string[])units.Clone();
            var arr = new string[p];
            for (int i = 0; i < p; i++) arr[i] = "";
            return arr;
        }

        public static void ApplyHonestyGuards(Diagnosis diag, ModelCard card, int minRequiredSamples)
        {
            if (diag == null || card == null) return;
            if (card.TrainN < minRequiredSamples)
            {
                diag.Status = VerdictStatus.Unknown;
                diag.Label = "unknown (insufficient training data)";
                diag.Confidence = 0.0;
                diag.Note = "Training samples (" + card.TrainN + ") < required minimum (" + minRequiredSamples + ").";
                return;
            }
            double cvAcc;
            if (card.CrossValScores != null && card.CrossValScores.TryGetValue("accuracy", out cvAcc) && cvAcc < 0.6)
            {
                if (diag.Label.IndexOf("[low confidence]", StringComparison.Ordinal) < 0)
                    diag.Label += " [low confidence]";
            }
        }

        public static List<Evidence> BuildZScoreEvidence(
            double[] x, double[] mean, double[] std, ModelCard card, int topK = 5, double threshold = 3.0)
        {
            int p = x.Length;
            var list = new List<Evidence>(p);
            for (int j = 0; j < p; j++)
            {
                double s = (std != null && j < std.Length && std[j] > 1e-12) ? std[j] : 1e-6;
                double z = (x[j] - mean[j]) / s;
                VerdictStatus st = Math.Abs(z) > 5.0 ? VerdictStatus.Fail
                    : (Math.Abs(z) > threshold ? VerdictStatus.Suspect : VerdictStatus.Pass);
                list.Add(new Evidence
                {
                    Feature = (card.Features != null && j < card.Features.Length) ? card.Features[j] : ("f" + j),
                    Unit = (card.Units != null && j < card.Units.Length) ? card.Units[j] : "",
                    Value = x[j],
                    BaselineMedian = mean[j],
                    RobustZ = z,
                    Threshold = threshold,
                    Direction = Math.Abs(z) <= threshold ? "match" : (z > 0 ? "high" : "low"),
                    FeatureStatus = st
                });
            }
            list.Sort(delegate(Evidence a, Evidence b) { return Math.Abs(b.RobustZ).CompareTo(Math.Abs(a.RobustZ)); });
            if (topK > 0 && list.Count > topK) list.RemoveRange(topK, list.Count - topK);
            return list;
        }
    }
}
