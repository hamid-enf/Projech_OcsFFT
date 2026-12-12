using System;
using System.Collections.Generic;
using System.Numerics;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class DiodeChargeAcRequest
    {
        public ComponentInstanceId DrivenSource { get; }
        public AcExcitation Drive { get; }
        public ElectrothermalMapBand Band { get; }
        public double DerivativeStepVolts { get; }
        public double MaximumJunctionPeakVolts { get; }
        public string Basis { get; }
        public bool AcceptFrozenThermalModels { get; }
        public IReadOnlyList<DiodeChargeSpecification> Specifications { get; }
        public DiodeChargeAcRequest(ComponentInstanceId source, AcExcitation drive, ElectrothermalMapBand band,
            double derivativeStep, double maximumJunctionPeak, IEnumerable<DiodeChargeSpecification> specifications, string basis, bool acceptFrozenThermalModels = false)
        {
            if (source.IsEmpty || band == null || specifications == null || string.IsNullOrWhiteSpace(basis) || basis.Length > 1024 ||
                !double.IsFinite(derivativeStep) || derivativeStep < 1e-9 || derivativeStep > .1 ||
                !double.IsFinite(maximumJunctionPeak) || maximumJunctionPeak <= 0 || maximumJunctionPeak > 1)
                throw new ArgumentException("Charge AC requires source, explicit band, derivative step 1e-9...1e-1 V, peak budget (0,1] V and attributed use basis.");
            drive.Validate();
            if (drive.Real == 0 && drive.Imaginary == 0 || Math.Max(Math.Abs(drive.Real), Math.Abs(drive.Imaginary)) > 1e6)
                throw new ArgumentException("Charge AC drive must be nonzero and bounded <=1e6 peak V/A per complex component.");
            var copy = new List<DiodeChargeSpecification>();
            var owners = new HashSet<ComponentInstanceId>();
            foreach (var specification in specifications)
            {
                if (specification == null || !owners.Add(specification.Owner))
                    throw new ArgumentException("Null/duplicate diode charge specification.");
                if (band.StopHz > specification.MaximumFrequencyHz)
                    throw new ArgumentException("Charge AC band exceeds declared model frequency ceiling: " + specification.Owner);
                copy.Add(specification);
                if (copy.Count > 64)
                    throw new ArgumentException("Charge AC supports at most 64 explicit diode charge models.");
            }
            if (copy.Count == 0)
                throw new ArgumentException("Charge AC needs at least one explicit charge specification.");
            DrivenSource = source;
            Drive = drive;
            Band = band;
            DerivativeStepVolts = derivativeStep;
            MaximumJunctionPeakVolts = maximumJunctionPeak;
            Specifications = copy.AsReadOnly();
            Basis = basis.Trim();
            AcceptFrozenThermalModels = acceptFrozenThermalModels;
        }
    }
    public sealed class DiodeChargeBias
    {
        public ComponentInstanceId Owner { get; internal set; }
        public double TemperatureKelvin { get; internal set; }
        public double TerminalVolts { get; internal set; }
        public double JunctionVolts { get; internal set; }
        public double CurrentAmperes { get; internal set; }
        public double SaturationAmperes { get; internal set; }
        public double Nvt { get; internal set; }
        public double CriticalVoltage { get; internal set; }
        public string ConductionBasis { get; internal set; }
        public double SeriesOhms { get; internal set; }
        public double JunctionConductanceSiemens { get; internal set; }
        public double TerminalConductanceSiemens { get; internal set; }
        public DiodeChargeValue Charge { get; internal set; }
        public DiodeChargeDerivativeAudit DerivativeAudit { get; internal set; }
    }
    public sealed class DiodeChargeDerivativeTrial
    {
        public double OffsetVolts { get; internal set; }
        public double Coulombs { get; internal set; }
        public double Farads { get; internal set; }
    }
    public sealed class DiodeChargeDerivativeAudit
    {
        public string Scheme { get; internal set; }
        public double StepVolts { get; internal set; }
        public double FullStepFarads { get; internal set; }
        public double HalfStepFarads { get; internal set; }
        public double AnalyticFarads { get; internal set; }
        public double MaximumRelativeDisagreement { get; internal set; }
        public bool AgreementMet { get; internal set; }
        public IReadOnlyList<DiodeChargeDerivativeTrial> Trials { get; internal set; }
    }
    public sealed class DiodeChargeAcDiodePoint
    {
        public ComponentInstanceId Owner { get; internal set; }
        public Complex TerminalVoltagePeak { get; internal set; }
        public Complex JunctionVoltagePeak { get; internal set; }
        public Complex TerminalCurrentPeak { get; internal set; }
        public Complex JunctionConductionCurrentPeak { get; internal set; }
        public Complex JunctionChargeCurrentPeak { get; internal set; }
        public Complex ChargePeakCoulombs { get; internal set; }
        public Complex TerminalAdmittanceSiemens { get; internal set; }
        public double SeriesAverageWatts { get; internal set; }
        public double JunctionAverageWatts { get; internal set; }
        public double CapacitiveReactiveVars { get; internal set; }
        public double AverageSmallSignalWatts { get; internal set; }
        public double RelativeCurrentClosure { get; internal set; }
        public double RelativePowerClosure { get; internal set; }
        public bool WithinPeakBudget { get; internal set; }
        public bool WithinDeclaredBiasWindow { get; internal set; }
        public bool WithinConductionBiasWindow { get; internal set; }
    }
    public sealed class DiodeChargeAcPoint
    {
        public double FrequencyHz { get; internal set; }
        public Complex ConductionOnlyOutput { get; internal set; }
        public Complex ChargeEnabledOutput { get; internal set; }
        public double ComplexChangeVolts { get; internal set; }
        public double? RelativeComplexChangePercent { get; internal set; }
        public double? PrincipalPhaseChangeDegrees { get; internal set; }
        public double MaximumRelativeMnaResidual { get; internal set; }
        public IReadOnlyList<DiodeChargeAcDiodePoint> Diodes { get; internal set; }
        public bool AllExcursionChecksMet { get; internal set; }
    }
    public sealed class DiodeChargeAdmittanceExtremum
    {
        public ComponentInstanceId Owner { get; internal set; }
        public double MaximumMagnitudeSiemens { get; internal set; }
        public double FrequencyHz { get; internal set; }
        public double MinimumRealSiemens { get; internal set; }
        public double MaximumJunctionPeakVolts { get; internal set; }
    }
    public sealed partial class DiodeChargeAcReport
    {
        public DiodeChargeAcRequest Request { get; internal set; }
        public NetId Measured { get; internal set; }
        public NetId Reference { get; internal set; }
        public double AmbientCelsius { get; internal set; }
        public string DriveUnit { get; internal set; }
        public double BiasResidual { get; internal set; }
        public IReadOnlyList<DiodeChargeBias> Biases { get; internal set; }
        public IReadOnlyList<DiodeChargeAcPoint> Points { get; internal set; }
        public IReadOnlyList<DiodeChargeAdmittanceExtremum> Extrema { get; internal set; }
        public double PlannedDenseWork { get; internal set; }
        public bool AllExcursionChecksMet { get; internal set; }
    }
}
