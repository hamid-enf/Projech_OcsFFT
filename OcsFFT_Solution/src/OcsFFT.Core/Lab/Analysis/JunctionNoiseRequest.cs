using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class JunctionNoiseRequest
    {
        public ElectrothermalMapBand Band { get; }
        public double DerivativeStepVolts { get; }
        public double WhiteNoiseCeilingHz { get; }
        public double ReceiverAPoleHz { get; }
        public double ReceiverBPoleHz { get; }
        public NetId OutputA { get; }
        public NetId OutputB { get; }
        public NetId Reference { get; }
        public string Basis { get; }
        public bool AcceptFrozenThermalModels { get; }
        public IReadOnlyList<DiodeChargeSpecification> Specifications { get; }
        public JunctionNoiseRequest(ElectrothermalMapBand band, double step, double whiteCeiling,
            double poleA, double poleB, NetId outputA, NetId outputB, NetId reference,
            IEnumerable<DiodeChargeSpecification> specifications, string basis, bool frozen = false)
        {
            if (band == null || band.Points < 3 || band.Points % 2 == 0 ||
                !double.IsFinite(step) || step < 1e-9 || step > .1 ||
                !double.IsFinite(whiteCeiling) || whiteCeiling < band.StopHz ||
                !double.IsFinite(poleA) || poleA < 0 || !double.IsFinite(poleB) || poleB < 0 ||
                outputA.IsEmpty || outputB.IsEmpty || reference.IsEmpty || outputA == reference || outputB == reference ||
                specifications == null || string.IsNullOrWhiteSpace(basis) || basis.Length > 1024)
                throw new ArgumentException("Junction noise requires odd positive log band, explicit white-noise validity ceiling, outputs/reference, receiver poles and attributed low-frequency n=1 assumption.");
            var copy = new List<DiodeChargeSpecification>();
            var owners = new HashSet<ComponentInstanceId>();
            foreach (var spec in specifications)
            {
                if (spec == null || !owners.Add(spec.Owner) || spec.MaximumFrequencyHz < band.StopHz)
                    throw new ArgumentException("Missing/duplicate charge specification or insufficient charge frequency ceiling.");
                copy.Add(spec);
                if (copy.Count > 64)
                    throw new ArgumentException("Junction noise supports at most 64 diodes.");
            }
            if (copy.Count == 0)
                throw new ArgumentException("Junction noise requires explicitly modelled diodes.");
            Band = band;
            DerivativeStepVolts = step;
            WhiteNoiseCeilingHz = whiteCeiling;
            ReceiverAPoleHz = poleA;
            ReceiverBPoleHz = poleB;
            OutputA = outputA;
            OutputB = outputB;
            Reference = reference;
            Specifications = copy.AsReadOnly();
            Basis = basis.Trim();
            AcceptFrozenThermalModels = frozen;
        }
    }
    public enum JunctionNoiseKind
    {
        PhysicalResistor,
        SourceSeriesResistance,
        JunctionShot,
        DiodeSeriesResistance
    }
    public sealed class JunctionNoiseSource
    {
        public ComponentInstanceId Owner { get; internal set; }
        public JunctionNoiseKind Kind { get; internal set; }
        public NetId Positive { get; internal set; }
        public NetId Negative { get; internal set; }
        public double InputDensity { get; internal set; }
        public string InputUnit { get; internal set; }
        public double TemperatureKelvin { get; internal set; }
        public string Basis { get; internal set; }
        internal bool SeriesVoltage => Kind == JunctionNoiseKind.SourceSeriesResistance;
    }
    public sealed class JunctionNoiseTransfer
    {
        public System.Numerics.Complex ChargedA { get; internal set; }
        public System.Numerics.Complex ChargedB { get; internal set; }
        public System.Numerics.Complex MemorylessA { get; internal set; }
        public System.Numerics.Complex MemorylessB { get; internal set; }
        public double MaximumRelativeResidual { get; internal set; }
    }
    public sealed class JunctionNoisePower
    {
        public double A { get; internal set; }
        public double B { get; internal set; }
        public System.Numerics.Complex Cross { get; internal set; }
        public double Difference { get; internal set; }
        public double? Coherence { get; internal set; }
        public double? CrossPhaseDegrees { get; internal set; }
    }
    public sealed class JunctionNoisePoint
    {
        public double FrequencyHz { get; internal set; }
        public IReadOnlyList<JunctionNoiseTransfer> Transfers { get; internal set; }
        public JunctionNoisePower Charged { get; internal set; }
        public JunctionNoisePower Memoryless { get; internal set; }
        public JunctionNoisePower CumulativeCharged { get; internal set; }
        public JunctionNoisePower CumulativeMemoryless { get; internal set; }
    }
    public sealed class JunctionNoiseContribution
    {
        public int SourceIndex { get; internal set; }
        public JunctionNoisePower Charged { get; internal set; }
        public JunctionNoisePower Memoryless { get; internal set; }
    }
    public sealed partial class JunctionNoiseReport
    {
        public JunctionNoiseRequest Request { get; internal set; }
        public double AmbientCelsius { get; internal set; }
        public double BiasResidual { get; internal set; }
        public double PlannedDenseWork { get; internal set; }
        public IReadOnlyList<DiodeChargeBias> Biases { get; internal set; }
        public IReadOnlyList<JunctionNoiseSource> Sources { get; internal set; }
        public IReadOnlyList<JunctionNoisePoint> Points { get; internal set; }
        public IReadOnlyList<JunctionNoiseContribution> Contributions { get; internal set; }
        public JunctionNoisePower Charged { get; internal set; }
        public JunctionNoisePower Memoryless { get; internal set; }
        public JunctionNoisePower CoarseCharged { get; internal set; }
        public JunctionNoisePower CoarseMemoryless { get; internal set; }
    }
}
