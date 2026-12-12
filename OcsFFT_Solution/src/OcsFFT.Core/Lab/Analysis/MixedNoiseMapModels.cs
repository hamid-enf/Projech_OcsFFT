using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class MixedNoiseMapLimit
    {
        public string Name { get; }
        public double StartHz { get; }
        public double StopHz { get; }
        public double MaximumRmsVolts { get; }
        public string Basis { get; }
        public MixedNoiseMapLimit(string name, double start, double stop, double maximumRms, string basis)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 128 || name.Contains('\r') || name.Contains('\n') ||
                !double.IsFinite(start) || !double.IsFinite(stop) || start <= 0 || stop <= start ||
                !double.IsFinite(maximumRms) || maximumRms < 0 || maximumRms > 1e9 ||
                string.IsNullOrWhiteSpace(basis) || basis.Length > 1024)
                throw new ArgumentException("Noise-map limit needs name, finite positive band, nonnegative RMS bound <=1e9 V and explicit basis.");
            Name = name.Trim();
            StartHz = start;
            StopHz = stop;
            MaximumRmsVolts = maximumRms;
            Basis = basis.Trim();
        }
    }
    public sealed class MixedNoiseMapSettings
    {
        public double ReceiverPoleHz { get; }
        public int AuditBands { get; }
        public IReadOnlyList<MixedNoiseMapLimit> Limits { get; }
        public MixedNoiseMapSettings(double receiverPole = 0, int auditBands = 4, IEnumerable<MixedNoiseMapLimit> limits = null)
        {
            if (!double.IsFinite(receiverPole) || receiverPole < 0 || auditBands < 1 || auditBands > 32)
                throw new ArgumentException("Noise-map receiver pole must be finite/nonnegative and audit bands 1..32.");
            var copy = new List<MixedNoiseMapLimit>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (limits != null)
                foreach (var limit in limits)
                {
                    if (limit == null || !names.Add(limit.Name))
                        throw new ArgumentException("Null/duplicate noise-map limit name.");
                    copy.Add(limit);
                    if (copy.Count > 16)
                        throw new ArgumentException("At most sixteen explicit noise-map band limits are supported.");
                }
            ReceiverPoleHz = receiverPole;
            AuditBands = auditBands;
            Limits = copy.AsReadOnly();
        }
    }
    public sealed class MixedNoiseEmitter
    {
        public ComponentInstanceId Primitive { get; internal set; }
        public ComponentInstanceId ThermalOwner { get; internal set; }
        public string Mechanism { get; internal set; }
        public string InputUnit { get; internal set; }
        public double AmbientKelvin { get; internal set; }
        public double HeatedKelvin { get; internal set; }
        public double AmbientInputDensity { get; internal set; }
        public double HeatedInputDensity { get; internal set; }
        public double? AmbientResistanceOhms { get; internal set; }
        public double? HeatedResistanceOhms { get; internal set; }
        public string TemperatureBasis { get; internal set; }
    }
    public sealed class MixedNoiseSourceChange
    {
        public ComponentInstanceId Primitive { get; internal set; }
        public string Mechanism { get; internal set; }
        public double AmbientVariance { get; internal set; }
        public double SourceChangedVariance { get; internal set; }
        public double TransferChangedVariance { get; internal set; }
        public double HeatedVariance { get; internal set; }
        public double SignedChange { get; internal set; }
        public double SourceLawAllocation { get; internal set; }
        public double TransferAllocation { get; internal set; }
        public double AllocationClosure { get; internal set; }
        public double? HeatedToAmbientRatio { get; internal set; }
    }
    public sealed class MixedNoiseFrequencyChange
    {
        public double FrequencyHz { get; internal set; }
        public double AmbientDensity { get; internal set; }
        public double SourceChangedDensity { get; internal set; }
        public double TransferChangedDensity { get; internal set; }
        public double HeatedDensity { get; internal set; }
        public double SignedChange { get; internal set; }
        public double SourceLawAllocation { get; internal set; }
        public double TransferAllocation { get; internal set; }
    }
    public sealed class MixedNoiseBandChange
    {
        public double StartHz { get; internal set; }
        public double StopHz { get; internal set; }
        public double AmbientVariance { get; internal set; }
        public double SourceChangedVariance { get; internal set; }
        public double TransferChangedVariance { get; internal set; }
        public double HeatedVariance { get; internal set; }
        public double SignedChange { get; internal set; }
        public double SourceLawAllocation { get; internal set; }
        public double TransferAllocation { get; internal set; }
    }
    public sealed class MixedNoiseLimitResult
    {
        public string Name { get; internal set; }
        public double StartHz { get; internal set; }
        public double StopHz { get; internal set; }
        public double AmbientRmsVolts { get; internal set; }
        public double HeatedRmsVolts { get; internal set; }
        public double MaximumRmsVolts { get; internal set; }
        public double MarginVolts { get; internal set; }
        public bool Passed { get; internal set; }
    }
    public sealed class MixedNoiseScenario
    {
        public int ScenarioIndex { get; internal set; }
        public IReadOnlyList<MixedNoiseEmitter> Emitters { get; internal set; }
        public DiffusionNoiseReport Ambient { get; internal set; }
        public DiffusionNoiseReport SourceChanged { get; internal set; }
        public DiffusionNoiseReport TransferChanged { get; internal set; }
        public DiffusionNoiseReport Heated { get; internal set; }
        public NoiseBandAudit AmbientAudit { get; internal set; }
        public NoiseBandAudit HeatedAudit { get; internal set; }
        public IReadOnlyList<MixedNoiseFrequencyChange> Frequencies { get; internal set; }
        public IReadOnlyList<MixedNoiseSourceChange> Sources { get; internal set; }
        public IReadOnlyList<MixedNoiseBandChange> Bands { get; internal set; }
        public IReadOnlyList<MixedNoiseLimitResult> Limits { get; internal set; }
        public double VarianceChange { get; internal set; }
        public double SourceLawAllocation { get; internal set; }
        public double TransferAllocation { get; internal set; }
        public double SourceClosureResidual { get; internal set; }
        public double FrequencyClosureResidual { get; internal set; }
        public double AllocationClosureResidual { get; internal set; }
        public double? HeatedToAmbientVarianceRatio { get; internal set; }
        public bool SampledLimitsMet { get; internal set; }
    }
    public sealed class MixedNoiseExtremum
    {
        public string Quantity { get; internal set; }
        public double Minimum { get; internal set; }
        public double Maximum { get; internal set; }
        public int MinimumScenario { get; internal set; }
        public int MaximumScenario { get; internal set; }
    }
    public sealed partial class MixedNoiseMapReport
    {
        public ElectrothermalMapReport OperatingMap { get; internal set; }
        public MixedNoiseMapSettings Settings { get; internal set; }
        public IReadOnlyList<MixedNoiseScenario> Scenarios { get; internal set; }
        public IReadOnlyList<MixedNoiseExtremum> Extrema { get; internal set; }
        public double PlannedDenseWork { get; internal set; }
        public int TransferSolves { get; internal set; }
        public int PassedScenarios { get; internal set; }
        public int FailedScenarios { get; internal set; }
    }
}
