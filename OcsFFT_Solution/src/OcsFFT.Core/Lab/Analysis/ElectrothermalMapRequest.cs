using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ElectrothermalMapAxis
    {
        public IReadOnlyList<double> Values { get; }
        public string Basis { get; }
        public string Unit { get; }
        public ElectrothermalMapAxis(IEnumerable<double> values, string unit, string basis)
        {
            if (values == null || string.IsNullOrWhiteSpace(basis) || basis.Length > 1024)
                throw new ArgumentException("Operating-map axis needs explicit values and an attributed basis.");
            if (unit != "degC" && unit != "V" && unit != "A")
                throw new ArgumentException("Operating-map axis unit must be degC, V or A.");
            var copy = new List<double>();
            foreach (double value in values)
            {
                if (!double.IsFinite(value) || Math.Abs(value) > 1e9)
                    throw new ArgumentException("Map axis values must be finite and within +/-1e9 SI.");
                if (unit == "degC" && (value <= -273.15 || value > 1726.85))
                    throw new ArgumentException("Map ambient must be above absolute zero and <=2000 K.");
                if (copy.Count > 0 && value <= copy[copy.Count - 1])
                    throw new ArgumentException("Map axes must be strictly increasing; duplicate/reordered points refused.");
                copy.Add(value);
                if (copy.Count > 32)
                    throw new ArgumentException("Each operating-map axis supports at most 32 explicit samples.");
            }
            if (copy.Count == 0)
                throw new ArgumentException("Map axes cannot be empty.");
            Values = copy.AsReadOnly();
            Unit = unit;
            Basis = basis.Trim();
        }
    }
    public sealed class ElectrothermalMapBand
    {
        public double StartHz { get; }
        public double StopHz { get; }
        public int Points { get; }
        public double PhaseFloorVolts { get; }
        public ElectrothermalMapBand(double start, double stop, int points, double phaseFloor)
        {
            if (!double.IsFinite(start) || !double.IsFinite(stop) || start <= 0 || stop < start ||
                points < 1 || points > 257 || (points == 1) != (start == stop))
                throw new ArgumentException("Map band requires 1..257 points, positive ordered frequencies; one point requires equal endpoints.");
            if (!double.IsFinite(phaseFloor) || phaseFloor < 0 || phaseFloor > 1e9)
                throw new ArgumentException("Phase floor must be finite in [0,1e9] V.");
            StartHz = start;
            StopHz = stop;
            Points = points;
            PhaseFloorVolts = phaseFloor;
            Frequencies();
        }
        public IReadOnlyList<double> Frequencies()
        {
            var result = new List<double>();
            for (int i = 0; i < Points; i++)
            {
                double f = Points == 1 || i == 0 ? StartHz : i == Points - 1 ? StopHz :
                    Math.Exp(Math.Log(StartHz) + (Math.Log(StopHz) - Math.Log(StartHz)) * i / (Points - 1));
                if (!double.IsFinite(f) || f <= 0 || result.Count > 0 && f <= result[result.Count - 1])
                    throw new ArgumentException("Operating-map frequency samples are not finite, positive and numerically distinct.");
                result.Add(f);
            }
            return result.AsReadOnly();
        }
    }
    public enum ElectrothermalMapMetric
    {
        TemperatureKelvin,
        RiseKelvin,
        DissipationWatts,
        OutputMagnitudeVolts,
        ComplexChangeVolts,
        RelativeComplexChangePercent
    }
    public sealed class ElectrothermalMapLimit
    {
        public string Name { get; }
        public ElectrothermalMapMetric Metric { get; }
        public ComponentInstanceId Owner { get; }
        public double? Minimum { get; }
        public double? Maximum { get; }
        public string Basis { get; }
        public ElectrothermalMapLimit(string name, ElectrothermalMapMetric metric, ComponentInstanceId owner,
            double? minimum, double? maximum, string basis)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 128 || name.Contains('\n') || name.Contains('\r') ||
                !Enum.IsDefined(typeof(ElectrothermalMapMetric), metric) ||
                !minimum.HasValue && !maximum.HasValue ||
                minimum.HasValue && !double.IsFinite(minimum.Value) ||
                maximum.HasValue && !double.IsFinite(maximum.Value) ||
                minimum.HasValue && maximum.HasValue && minimum.Value > maximum.Value ||
                string.IsNullOrWhiteSpace(basis) || basis.Length > 1024)
                throw new ArgumentException("Map limit needs a name, valid metric, finite ordered bound(s) and explicit basis.");
            bool nodeMetric = metric == ElectrothermalMapMetric.TemperatureKelvin ||
                metric == ElectrothermalMapMetric.RiseKelvin || metric == ElectrothermalMapMetric.DissipationWatts;
            if (nodeMetric == owner.IsEmpty)
                throw new ArgumentException("Thermal limits require an owner; response limits require owner '-'.");
            Name = name.Trim();
            Metric = metric;
            Owner = owner;
            Minimum = minimum;
            Maximum = maximum;
            Basis = basis.Trim();
        }
    }
    public sealed class ElectrothermalMapRequest
    {
        public ComponentInstanceId Source { get; }
        public ElectrothermalMapAxis Ambient { get; }
        public ElectrothermalMapAxis Bias { get; }
        public ElectrothermalMapBand Band { get; }
        public AcExcitation Drive { get; }
        public string DriveBasis { get; }
        public IReadOnlyList<ElectrothermalMapLimit> Limits { get; }
        public int ScenarioCount => Ambient.Values.Count * Bias.Values.Count;
        public ElectrothermalMapRequest(ComponentInstanceId source, ElectrothermalMapAxis ambient,
            ElectrothermalMapAxis bias, ElectrothermalMapBand band, AcExcitation drive, string driveBasis,
            IEnumerable<ElectrothermalMapLimit> limits = null)
        {
            if (source.IsEmpty || ambient == null || bias == null || band == null ||
                ambient.Unit != "degC" || bias.Unit == "degC" ||
                string.IsNullOrWhiteSpace(driveBasis) || driveBasis.Length > 1024)
                throw new ArgumentException("Map requires source, ambient axis, V/A bias axis, band and explicit AC drive basis.");
            drive.Validate();
            double scale = Math.Max(Math.Abs(drive.Real), Math.Abs(drive.Imaginary));
            if (scale == 0 || scale > 1e9)
                throw new ArgumentException("Map AC drive must be explicit, nonzero and <=1e9 peak SI per complex component.");
            if (ambient.Values.Count * bias.Values.Count > 128)
                throw new ArgumentException("Operating map exceeds 128 complete thermal scenarios.");
            if ((long)ambient.Values.Count * bias.Values.Count * band.Points > 16384)
                throw new ArgumentException("Operating map exceeds 16384 paired frequency observations.");
            var list = new List<ElectrothermalMapLimit>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (limits != null)
                foreach (var limit in limits)
                {
                    if (limit == null || !names.Add(limit.Name))
                        throw new ArgumentException("Null or duplicate map limit name.");
                    list.Add(limit);
                    if (list.Count > 32)
                        throw new ArgumentException("At most 32 attributed map limits are supported.");
                }
            Source = source;
            Ambient = ambient;
            Bias = bias;
            Band = band;
            Drive = drive;
            DriveBasis = driveBasis.Trim();
            Limits = list.AsReadOnly();
        }
    }
    public sealed class ElectrothermalMapResponse
    {
        public double FrequencyHz { get; internal set; }
        public double AmbientReal { get; internal set; }
        public double AmbientImaginary { get; internal set; }
        public double HeatedReal { get; internal set; }
        public double HeatedImaginary { get; internal set; }
        public double AmbientMagnitude { get; internal set; }
        public double HeatedMagnitude { get; internal set; }
        public double ComplexChangeVolts { get; internal set; }
        public double? RelativeComplexChangePercent { get; internal set; }
        public double? MagnitudeChangeDecibels { get; internal set; }
        public double? PhaseChangeDegrees { get; internal set; }
    }
    public sealed class ElectrothermalMapThermalObservation
    {
        public ComponentInstanceId Component { get; internal set; }
        public string Kind { get; internal set; }
        public double TemperatureKelvin { get; internal set; }
        public double RiseKelvin { get; internal set; }
        public double PowerWatts { get; internal set; }
        public double AmbientPowerWatts { get; internal set; }
        public double PowerChangeWatts { get; internal set; }
        public double TerminalVoltage { get; internal set; }
        public double TerminalCurrent { get; internal set; }
        public double? ResistanceOhms { get; internal set; }
        public double? AmbientResistanceOhms { get; internal set; }
        public double? ConductanceSiemens { get; internal set; }
        public double? AmbientConductanceSiemens { get; internal set; }
        public double ConductedOutWatts { get; internal set; }
        public double SurfaceOutWatts { get; internal set; }
        public double ThetaPathOutWatts { get; internal set; }
        public double HeatBalanceResidualWatts { get; internal set; }
    }
    public sealed class ElectrothermalMapScenario
    {
        public int Index { get; internal set; }
        public int AmbientIndex { get; internal set; }
        public int BiasIndex { get; internal set; }
        public double AmbientCelsius { get; internal set; }
        public double BiasValue { get; internal set; }
        public MixedElectrothermalReport Equilibrium { get; internal set; }
        public double AmbientBiasResidual { get; internal set; }
        public double HeatedBiasResidual { get; internal set; }
        public double MaximumBiasReproductionError { get; internal set; }
        public IReadOnlyList<ElectrothermalMapThermalObservation> Thermal { get; internal set; }
        public IReadOnlyList<ElectrothermalMapResponse> Responses { get; internal set; }
        public IReadOnlyList<ElectrothermalMapLimitResult> LimitResults { get; internal set; }
        public bool SampledLimitsMet { get; internal set; }
        public int UndefinedLimitCount { get; internal set; }
    }
    public sealed partial class ElectrothermalMapReport
    {
        public ElectrothermalMapRequest Request { get; internal set; }
        public NetId Measured { get; internal set; }
        public NetId Reference { get; internal set; }
        public IReadOnlyList<ElectrothermalMapScenario> Scenarios { get; internal set; }
        public double PlannedDenseWork { get; internal set; }
        public int ThermalElectricalSolves { get; internal set; }
        public int AcSolves { get; internal set; }
        public IReadOnlyList<ElectrothermalMapExtremum> Extrema { get; internal set; }
        public IReadOnlyList<ElectrothermalMapEdge> Edges { get; internal set; }
        public int PassedScenarioCount { get; internal set; }
        public int FailedScenarioCount { get; internal set; }
        public int UndefinedScenarioCount { get; internal set; }
    }
}
