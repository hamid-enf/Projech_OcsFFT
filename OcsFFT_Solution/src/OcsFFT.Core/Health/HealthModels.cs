// =====================================================================
// ENF OcsFFT — Core / Health / HealthModels.cs
// ---------------------------------------------------------------------
// LX-03: Golden baseline + auditable verdict engine shared across
// Component Health Labs (LX-11), ATE TestSequence, and offline AI
// diagnostics (LX-20).
//
// HONEST SCOPE:
//   * Never emits Pass/Suspect/Fail when data integrity or signal
//     quality gates fail (emits Unknown with explicit QualityFlags).
//   * Every verdict carries per-feature Evidence (value, baseline
//     median, robust z-score, threshold, direction).
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Health
{
    public enum VerdictStatus
    {
        Pass,
        Suspect,
        Fail,
        Unknown
    }

    public sealed class FeatureStat
    {
        public string Name = "";
        public string Unit = "";
        public double Median;
        /// <summary>1.4826 * MAD (consistent estimator of std under normality).</summary>
        public double RobustScale;
        public double Mean;
        public double Std;
        public int Count;
    }

    public sealed class BaselineConditions
    {
        public double SampleRateHz;
        public string ChannelUnit = "V";
        public string Notes = "";
        public Dictionary<string, string> Tags = new Dictionary<string, string>(StringComparer.Ordinal);
    }

    public sealed class Baseline
    {
        public int SchemaVersion = 1;
        public string Id = "";
        public string DeviceName = "";
        public string Lab = "";
        public DateTime CreatedUtc = DateTime.UtcNow;
        public int GoldenRunCount;
        public BaselineConditions Conditions = new BaselineConditions();
        public Dictionary<string, FeatureStat> Stats = new Dictionary<string, FeatureStat>(StringComparer.Ordinal);
        /// <summary>Optional golden feature matrix rows (when golden runs >= 3 * features,
        /// enables shrinkage Mahalanobis scoring).</summary>
        public List<Dictionary<string, double>> GoldenVectors = new List<Dictionary<string, double>>();
    }

    public sealed class HealthThresholdRule
    {
        public string FeatureName = "";
        public double SuspectZ = 3.0;
        public double FailZ = 5.0;
        public bool HasAbsoluteMin;
        public double AbsoluteMin;
        public bool HasAbsoluteMax;
        public double AbsoluteMax;
        /// <summary>Minimum robust scale floor to avoid division by zero when MAD == 0.</summary>
        public double ScaleFloor = 1e-6;
    }

    public sealed class HealthQualityContext
    {
        public double ClippedFraction;
        public double SnrDb = double.NaN;
        public int MinSamples = 64;
        /// <summary>Stream integrity counters from the scope/device ledger (Rule 9).</summary>
        public long StreamGapCount;
        public long StreamLostSamples;
        public bool RailSaturated;
    }

    public sealed class HealthEvalOptions
    {
        public int MinGoldenRuns = 5;
        public double DefaultSuspectZ = 3.0;
        public double DefaultFailZ = 5.0;
        public double DefaultScaleFloor = 1e-6;
        public double DefaultRelativeScaleFloor = 1e-3;
        public int TopContributors = 5;
        public bool UseMahalanobisWhenEligible = false;
        public double MahalanobisShrinkage = 0.15;
        public Dictionary<string, HealthThresholdRule> Rules =
            new Dictionary<string, HealthThresholdRule>(StringComparer.Ordinal);

        public static HealthEvalOptions Default
        {
            get { return new HealthEvalOptions(); }
        }
    }

    public sealed class Evidence
    {
        public string Feature = "";
        public string Unit = "";
        public double Value;
        public double BaselineMedian;
        public double RobustZ;
        public double Threshold;
        public string Direction = "match"; // "high" | "low" | "match" | "out-of-spec"
        public VerdictStatus FeatureStatus = VerdictStatus.Pass;
    }

    public sealed class Verdict
    {
        public VerdictStatus Status = VerdictStatus.Unknown;
        public double Score;
        public double MahalanobisDistance = double.NaN;
        public List<Evidence> Evidence = new List<Evidence>();
        public List<string> QualityFlags = new List<string>();
        public string Summary = "";
    }
}
