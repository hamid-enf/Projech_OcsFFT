using System;
using System.Collections.Generic;
using System.Numerics;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ThermalHarmonicDrive
    {
        public ComponentInstanceId Owner { get; }
        public Complex PeakWatts { get; }
        public string Basis { get; }
        public ThermalHarmonicDrive(ComponentInstanceId owner, double realWatts, double imaginaryWatts, string basis)
        {
            if (owner.IsEmpty || !double.IsFinite(realWatts) || !double.IsFinite(imaginaryWatts) ||
                Math.Abs(realWatts) > 1e6 || Math.Abs(imaginaryWatts) > 1e6 || realWatts == 0 && imaginaryWatts == 0 ||
                string.IsNullOrWhiteSpace(basis) || basis.Length > 1024)
                throw new ArgumentException("Thermal modulation requires an owner, nonzero finite peak heat phasor <=1e6 W/component and attributed basis.");
            Owner = owner;
            PeakWatts = new Complex(realWatts, imaginaryWatts);
            Basis = basis.Trim();
        }
    }
    public sealed class ThermalModulationRequest
    {
        public double StartHz { get; }
        public double StopHz { get; }
        public int Points { get; }
        public double MaximumPeakKelvin { get; }
        public double PhaseFloorKelvin { get; }
        public IReadOnlyList<ThermalHarmonicDrive> Drives { get; }
        public string Basis { get; }
        public bool RequireComputedDecay { get; }
        public double UnitHeatPhaseFloorKelvinPerWatt { get; }
        public ThermalModulationRequest(double startHz, double stopHz, int points, double maximumPeakKelvin,
            double phaseFloorKelvin, IEnumerable<ThermalHarmonicDrive> drives, string basis, bool requireComputedDecay = true, double unitHeatPhaseFloor = 1e-12)
        {
            if (!double.IsFinite(startHz) || !double.IsFinite(stopHz) || startHz < 0 || stopHz < startHz ||
                points < 1 || points > 257 || (points == 1) != (startHz == stopHz) ||
                points > 1 && startHz == 0)
                throw new ArgumentException("Thermal band needs 1..257 samples; one static point may be zero Hz; log sweeps need positive ordered endpoints.");
            if (!double.IsFinite(maximumPeakKelvin) || maximumPeakKelvin <= 0 || maximumPeakKelvin > 100 ||
                !double.IsFinite(phaseFloorKelvin) || phaseFloorKelvin < 0 || phaseFloorKelvin > maximumPeakKelvin ||
                string.IsNullOrWhiteSpace(basis) || basis.Length > 1024 || drives == null)
                throw new ArgumentException("Thermal modulation requires explicit (0,100] K peak validity budget, phase floor and model-use basis.");
            if (!double.IsFinite(unitHeatPhaseFloor) || unitHeatPhaseFloor < 0 || unitHeatPhaseFloor > 1e12)
                throw new ArgumentException("Unit heat phase floor must be finite in [0,1e12] K/W.");
            var copy = new List<ThermalHarmonicDrive>();
            var owners = new HashSet<ComponentInstanceId>();
            foreach (var drive in drives)
            {
                if (drive == null || !owners.Add(drive.Owner))
                    throw new ArgumentException("Null/duplicate harmonic heat owner; combine complex drives explicitly.");
                copy.Add(drive);
                if (copy.Count > 16)
                    throw new ArgumentException("At most sixteen harmonic heat drives are supported.");
            }
            if (copy.Count == 0)
                throw new ArgumentException("At least one explicit harmonic heat drive is required.");
            StartHz = startHz;
            StopHz = stopHz;
            Points = points;
            MaximumPeakKelvin = maximumPeakKelvin;
            PhaseFloorKelvin = phaseFloorKelvin;
            Drives = copy.AsReadOnly();
            Basis = basis.Trim();
            RequireComputedDecay = requireComputedDecay;
            UnitHeatPhaseFloorKelvinPerWatt = unitHeatPhaseFloor;
            Frequencies();
        }
        public IReadOnlyList<double> Frequencies()
        {
            var result = new List<double>();
            for (int i = 0; i < Points; i++)
            {
                double f = i == 0 ? StartHz : i == Points - 1 ? StopHz :
                    Math.Exp(Math.Log(StartHz) + (Math.Log(StopHz) - Math.Log(StartHz)) * i / (Points - 1));
                if (!double.IsFinite(f) || f < 0 || i > 0 && f <= result[i - 1])
                    throw new ArgumentException("Thermal modulation frequency grid is nonfinite or numerically collapsed.");
                result.Add(f);
            }
            return result.AsReadOnly();
        }
    }
    public sealed class ThermalObservableTrial
    {
        public int StateColumn { get; internal set; }
        public double OffsetKelvin { get; internal set; }
        public double OutputVoltage { get; internal set; }
        public double ElectricalResidual { get; internal set; }
        public IReadOnlyList<double> PowersWatts { get; internal set; }
        public IReadOnlyList<double> Voltages { get; internal set; }
        public IReadOnlyList<double> Currents { get; internal set; }
    }
    public sealed class ThermalObservableDerivatives
    {
        public IReadOnlyList<double> OutputVoltagePerKelvin { get; internal set; }
        public double[,] VoltagePerKelvin { get; internal set; }
        public double[,] CurrentPerKelvin { get; internal set; }
        public double[,] PowerWattsPerKelvin { get; internal set; }
        public IReadOnlyList<ThermalObservableTrial> Trials { get; internal set; }
        public double MaximumVoltageDisagreement { get; internal set; }
        public double MaximumCurrentDisagreement { get; internal set; }
        public double MaximumPowerDisagreement { get; internal set; }
        public bool AgreementMet { get; internal set; }
        public double BaselineOutputVoltage { get; internal set; }
    }
    public sealed class ThermalModulationNode
    {
        public ComponentInstanceId Owner { get; internal set; }
        public bool FixedTemperature { get; internal set; }
        public Complex TemperaturePeakKelvin { get; internal set; }
        public double? TemperaturePhaseDegrees { get; internal set; }
        public Complex ExternalHeatPeakWatts { get; internal set; }
        public Complex ElectricalPowerPeakWatts { get; internal set; }
        public Complex StoredHeatRatePeakWatts { get; internal set; }
        public Complex AmbientHeatPeakWatts { get; internal set; }
        public Complex SurfaceHeatPeakWatts { get; internal set; }
        public Complex ConductedOutPeakWatts { get; internal set; }
        public Complex IsothermalSinkHeatPeakWatts { get; internal set; }
        public Complex BalanceResidualPeakWatts { get; internal set; }
        public Complex TerminalVoltagePeak { get; internal set; }
        public Complex TerminalCurrentPeak { get; internal set; }
        public double PredictedMinimumKelvin { get; internal set; }
        public double PredictedMaximumKelvin { get; internal set; }
        public bool WithinDeclaredTemperatureBounds { get; internal set; }
        public bool WithinRequestedPeakBudget { get; internal set; }
    }
    public sealed class ThermalModulationPoint
    {
        public double FrequencyHz { get; internal set; }
        public Complex[,] ImpedanceKelvinPerWatt { get; internal set; }
        public IReadOnlyList<Complex> StateTemperaturePeakKelvin { get; internal set; }
        public IReadOnlyList<ThermalModulationNode> Nodes { get; internal set; }
        public Complex OutputVoltagePeak { get; internal set; }
        public double MaximumRelativeLinearResidual { get; internal set; }
        public double MaximumRelativeHeatBalanceResidual { get; internal set; }
        public bool ExcursionChecksMet { get; internal set; }
    }
    public sealed class ThermalImpedanceExtremum
    {
        public ComponentInstanceId Observed { get; internal set; }
        public ComponentInstanceId Driven { get; internal set; }
        public double MaximumMagnitudeKelvinPerWatt { get; internal set; }
        public double FrequencyHz { get; internal set; }
        public double PhaseDegrees { get; internal set; }
    }
    public sealed partial class ThermalModulationReport
    {
        public MixedThermalLinearizationReport Linearization { get; internal set; }
        public ThermalModulationRequest Request { get; internal set; }
        public ThermalObservableDerivatives Derivatives { get; internal set; }
        public NetId Measured { get; internal set; }
        public NetId Reference { get; internal set; }
        public double[,] StiffnessWattsPerKelvin { get; internal set; }
        public IReadOnlyList<ThermalModulationPoint> Points { get; internal set; }
        public IReadOnlyList<ThermalImpedanceExtremum> ImpedanceExtrema { get; internal set; }
        public double PlannedDenseWork { get; internal set; }
        public int ObservableElectricalSolves { get; internal set; }
        public bool SufficientComputedDecayMet { get; internal set; }
        public bool AllExcursionChecksMet { get; internal set; }
    }
}
