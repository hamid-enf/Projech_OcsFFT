using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class JunctionNoiseOwnerBudget
    {
        public ComponentInstanceId Owner { get; internal set; }
        public int IndependentSources { get; internal set; }
        public JunctionNoisePower Charged { get; internal set; }
        public JunctionNoisePower Memoryless { get; internal set; }
        public double? FractionA { get; internal set; }
        public double? FractionB { get; internal set; }
        public double? FractionDifference { get; internal set; }
    }
    public sealed class JunctionNoiseKindBudget
    {
        public JunctionNoiseKind Kind { get; internal set; }
        public int IndependentSources { get; internal set; }
        public JunctionNoisePower Charged { get; internal set; }
        public JunctionNoisePower Memoryless { get; internal set; }
    }
    public static class JunctionNoiseAttribution
    {
        public static IReadOnlyList<JunctionNoiseOwnerBudget> Owners(JunctionNoiseReport report,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (report == null)
                throw new ArgumentNullException(nameof(report));
            report.Validate(cancellation);
            var order = new List<ComponentInstanceId>();
            var seen = new HashSet<ComponentInstanceId>();
            foreach (var source in report.Sources)
                if (seen.Add(source.Owner))
                    order.Add(source.Owner);
            var result = new List<JunctionNoiseOwnerBudget>();
            foreach (var owner in order)
            {
                cancellation.ThrowIfCancellationRequested();
                var charged = new List<JunctionNoisePower>();
                var memoryless = new List<JunctionNoisePower>();
                for (int i = 0; i < report.Sources.Count; i++)
                    if (report.Sources[i].Owner == owner)
                    {
                        charged.Add(report.Contributions[i].Charged);
                        memoryless.Add(report.Contributions[i].Memoryless);
                    }
                var sum = JunctionNoiseAlgebra.Sum(charged);
                result.Add(new JunctionNoiseOwnerBudget
                {
                    Owner = owner,
                    IndependentSources = charged.Count,
                    Charged = sum,
                    Memoryless = JunctionNoiseAlgebra.Sum(memoryless),
                    FractionA = report.Charged.A > 0 ? (double?)(sum.A / report.Charged.A) : null,
                    FractionB = report.Charged.B > 0 ? (double?)(sum.B / report.Charged.B) : null,
                    FractionDifference = report.Charged.Difference > 0 ? (double?)(sum.Difference / report.Charged.Difference) : null
                });
            }
            result.Sort((a, b) => b.Charged.Difference.CompareTo(a.Charged.Difference));
            return result.AsReadOnly();
        }
        public static IReadOnlyList<JunctionNoiseKindBudget> Kinds(JunctionNoiseReport report,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (report == null)
                throw new ArgumentNullException(nameof(report));
            report.Validate(cancellation);
            var result = new List<JunctionNoiseKindBudget>();
            foreach (JunctionNoiseKind kind in Enum.GetValues(typeof(JunctionNoiseKind)))
            {
                var charged = new List<JunctionNoisePower>();
                var memoryless = new List<JunctionNoisePower>();
                for (int i = 0; i < report.Sources.Count; i++)
                    if (report.Sources[i].Kind == kind)
                    {
                        charged.Add(report.Contributions[i].Charged);
                        memoryless.Add(report.Contributions[i].Memoryless);
                    }
                if (charged.Count == 0)
                    continue;
                result.Add(new JunctionNoiseKindBudget
                {
                    Kind = kind,
                    IndependentSources = charged.Count,
                    Charged = JunctionNoiseAlgebra.Sum(charged),
                    Memoryless = JunctionNoiseAlgebra.Sum(memoryless)
                });
            }
            return result.AsReadOnly();
        }
    }
}
