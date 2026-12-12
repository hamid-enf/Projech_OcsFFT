using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class MixedNoiseSignalReadback
    {
        public double FrequencyHz { get; internal set; }
        public double AmbientSignalRmsVolts { get; internal set; }
        public double HeatedSignalRmsVolts { get; internal set; }
        public double AmbientBandNoiseRmsVolts { get; internal set; }
        public double HeatedBandNoiseRmsVolts { get; internal set; }
        public double? AmbientSignalToNoisePowerRatio { get; internal set; }
        public double? HeatedSignalToNoisePowerRatio { get; internal set; }
        public double? AmbientSignalToNoiseDecibels { get; internal set; }
        public double? HeatedSignalToNoiseDecibels { get; internal set; }
    }
    public sealed class MixedNoisePartition
    {
        public string Group { get; internal set; }
        public int Sources { get; internal set; }
        public double AmbientVariance { get; internal set; }
        public double HeatedVariance { get; internal set; }
        public double SourceLawAllocation { get; internal set; }
        public double TransferAllocation { get; internal set; }
        public double? FractionOfHeatedVariance { get; internal set; }
    }
    public sealed class MixedNoiseDominanceChange
    {
        public double LeftFrequencyHz { get; internal set; }
        public double RightFrequencyHz { get; internal set; }
        public ComponentInstanceId LeftSource { get; internal set; }
        public string LeftMechanism { get; internal set; }
        public ComponentInstanceId RightSource { get; internal set; }
        public string RightMechanism { get; internal set; }
    }
    public sealed class MixedNoiseReadbackReport
    {
        public IReadOnlyList<MixedNoiseSignalReadback> Signals { get; internal set; }
        public IReadOnlyList<MixedNoisePartition> Partitions { get; internal set; }
        public IReadOnlyList<MixedNoiseDominanceChange> DominanceChanges { get; internal set; }
        public int NoDominantSourceSamples { get; internal set; }
        public double PartitionClosureResidual { get; internal set; }
    }
    public sealed partial class MixedNoiseMapReport
    {
        public MixedNoiseReadbackReport Readbacks(int scenarioIndex, CancellationToken cancellation = default(CancellationToken))
        {
            if (scenarioIndex < 0 || scenarioIndex >= Scenarios.Count)
                throw new ArgumentOutOfRangeException(nameof(scenarioIndex));
            var scenario = Scenarios[scenarioIndex];
            var operating = OperatingMap.Scenarios[scenarioIndex];
            var signals = new List<MixedNoiseSignalReadback>();
            foreach (var response in operating.Responses)
            {
                cancellation.ThrowIfCancellationRequested();
                double weight = MixedNoiseTransferPlan.Weight(response.FrequencyHz, Settings.ReceiverPoleHz);
                double ambientSignal = MixedNoiseTransferPlan.Nonnegative(response.AmbientMagnitude * response.AmbientMagnitude * weight / 2, "ambient sine signal power");
                double heatedSignal = MixedNoiseTransferPlan.Nonnegative(response.HeatedMagnitude * response.HeatedMagnitude * weight / 2, "heated sine signal power");
                double? ambientRatio = MixedNoiseArithmetic.Ratio(ambientSignal, scenario.Ambient.Variance);
                double? heatedRatio = MixedNoiseArithmetic.Ratio(heatedSignal, scenario.Heated.Variance);
                signals.Add(new MixedNoiseSignalReadback
                {
                    FrequencyHz = response.FrequencyHz,
                    AmbientSignalRmsVolts = Math.Sqrt(ambientSignal),
                    HeatedSignalRmsVolts = Math.Sqrt(heatedSignal),
                    AmbientBandNoiseRmsVolts = scenario.Ambient.RmsVolts,
                    HeatedBandNoiseRmsVolts = scenario.Heated.RmsVolts,
                    AmbientSignalToNoisePowerRatio = ambientRatio,
                    HeatedSignalToNoisePowerRatio = heatedRatio,
                    AmbientSignalToNoiseDecibels = ambientRatio.HasValue && ambientRatio.Value > 0 ?
                        (double?)(10 * Math.Log10(ambientRatio.Value)) : null,
                    HeatedSignalToNoiseDecibels = heatedRatio.HasValue && heatedRatio.Value > 0 ?
                        (double?)(10 * Math.Log10(heatedRatio.Value)) : null
                });
            }
            var groups = new Dictionary<string, MixedNoisePartition>(StringComparer.Ordinal);
            var ordered = new List<MixedNoisePartition>();
            for (int i = 0; i < scenario.Emitters.Count; i++)
            {
                var emitter = scenario.Emitters[i];
                string group = emitter.Mechanism.StartsWith("physical", StringComparison.Ordinal) ?
                    emitter.ThermalOwner.IsEmpty ? "unbound physical Johnson" : "thermal-owner physical Johnson" :
                    emitter.Mechanism.StartsWith("n=1", StringComparison.Ordinal) ? "diode diffusion shot" : "diode internal Rs Johnson";
                MixedNoisePartition partition;
                if (!groups.TryGetValue(group, out partition))
                {
                    partition = new MixedNoisePartition { Group = group };
                    groups.Add(group, partition);
                    ordered.Add(partition);
                }
                var source = scenario.Sources[i];
                partition.Sources++;
                partition.AmbientVariance = MixedNoiseTransferPlan.Nonnegative(partition.AmbientVariance + source.AmbientVariance, "partition cold variance");
                partition.HeatedVariance = MixedNoiseTransferPlan.Nonnegative(partition.HeatedVariance + source.HeatedVariance, "partition hot variance");
                partition.SourceLawAllocation = MixedNoiseArithmetic.Finite(partition.SourceLawAllocation + source.SourceLawAllocation);
                partition.TransferAllocation = MixedNoiseArithmetic.Finite(partition.TransferAllocation + source.TransferAllocation);
            }
            double sum = 0;
            foreach (var partition in ordered)
            {
                partition.FractionOfHeatedVariance = MixedNoiseArithmetic.Ratio(partition.HeatedVariance, scenario.Heated.Variance);
                sum = MixedNoiseTransferPlan.Nonnegative(sum + partition.HeatedVariance, "partition sum");
            }
            double closure = MixedNoiseArithmetic.Closure(sum, scenario.Heated.Variance, sum + scenario.Heated.Variance);
            var changes = new List<MixedNoiseDominanceChange>();
            int previous = -1;
            int zero = 0;
            for (int f = 0; f < scenario.Heated.Points.Count; f++)
            {
                cancellation.ThrowIfCancellationRequested();
                int largest = -1;
                double maximum = 0;
                for (int source = 0; source < scenario.Sources.Count; source++)
                {
                    double value = scenario.Heated.SourceSpectra[source].OutputDensities[f];
                    if (value > maximum)
                    {
                        maximum = value;
                        largest = source;
                    }
                }
                if (largest < 0)
                    zero++;
                if (f > 0 && previous >= 0 && largest >= 0 && previous != largest)
                    changes.Add(new MixedNoiseDominanceChange
                    {
                        LeftFrequencyHz = scenario.Heated.Points[f - 1].FrequencyHz,
                        RightFrequencyHz = scenario.Heated.Points[f].FrequencyHz,
                        LeftSource = scenario.Sources[previous].Primitive,
                        LeftMechanism = scenario.Sources[previous].Mechanism,
                        RightSource = scenario.Sources[largest].Primitive,
                        RightMechanism = scenario.Sources[largest].Mechanism
                    });
                previous = largest;
            }
            return new MixedNoiseReadbackReport
            {
                Signals = signals.AsReadOnly(),
                Partitions = ordered.AsReadOnly(),
                DominanceChanges = changes.AsReadOnly(),
                NoDominantSourceSamples = zero,
                PartitionClosureResidual = closure
            };
        }
    }
}
