using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ThermalPhaseReadback
    {
        public double PhaseDegrees { get; internal set; }
        public ComponentInstanceId Owner { get; internal set; }
        public double TemperatureKelvin { get; internal set; }
        public double TemperatureIncrementKelvin { get; internal set; }
        public double MeasuredVoltage { get; internal set; }
        public double TerminalVoltage { get; internal set; }
        public double TerminalCurrent { get; internal set; }
        public double ElectricalPowerWatts { get; internal set; }
        public double IncrementalExternalHeatWatts { get; internal set; }
        public double StoredEnergyIncrementJoules { get; internal set; }
        public double StoredEnergyRateWatts { get; internal set; }
        public double IncrementalAmbientHeatWatts { get; internal set; }
        public double IncrementalSurfaceHeatWatts { get; internal set; }
        public double IncrementalConductedHeatWatts { get; internal set; }
        public double IncrementalSinkHeatWatts { get; internal set; }
        public double IncrementalHeatResidualWatts { get; internal set; }
        public bool WithinDeclaredTemperatureBounds { get; internal set; }
        public bool PredictedElectricalDissipationNonnegative { get; internal set; }
    }
    public sealed partial class ThermalModulationReport
    {
        private static double Project(Complex value, Complex rotation)
        {
            return ElectrothermalMapCircuit.Finite((value * rotation).Real, "harmonic phase projection");
        }
        public IReadOnlyList<ThermalPhaseReadback> PhaseReadbacks(int frequencyIndex, int samples = 16,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (frequencyIndex < 0 || frequencyIndex >= Points.Count || samples < 4 || samples > 256)
                throw new ArgumentException("Thermal phase readback needs a retained frequency and 4..256 uniformly spaced phase samples.");
            var point = Points[frequencyIndex];
            if (point.FrequencyHz == 0)
                throw new ArgumentException("Zero-Hz susceptibility is static algebra, not a periodic waveform; use complex static readback instead.");
            var result = new List<ThermalPhaseReadback>();
            for (int sample = 0; sample < samples; sample++)
            {
                cancellation.ThrowIfCancellationRequested();
                double degrees = 360.0 * sample / samples;
                double angle = degrees * Math.PI / 180;
                var rotation = new Complex(Math.Cos(angle), Math.Sin(angle));
                double measured = Derivatives.BaselineOutputVoltage + Project(point.OutputVoltagePeak, rotation);
                for (int node = 0; node < point.Nodes.Count; node++)
                {
                    var response = point.Nodes[node];
                    var model = Linearization.Equilibrium.Nodes[node];
                    var baseline = Linearization.Equilibrium.FinalRows[node];
                    double increment = Project(response.TemperaturePeakKelvin, rotation);
                    double temperature = ElectrothermalMapCircuit.Finite(baseline.SolvedKelvin + increment, "reconstructed temperature");
                    double capacity = 0;
                    foreach (var state in Linearization.States)
                        if (state.Component == model.Component)
                            capacity = state.CapacityJoulesPerKelvin;
                    double powerIncrement = Project(response.ElectricalPowerPeakWatts, rotation);
                    double external = Project(response.ExternalHeatPeakWatts, rotation);
                    double stored = Project(response.StoredHeatRatePeakWatts, rotation);
                    double ambient = Project(response.AmbientHeatPeakWatts, rotation);
                    double surface = Project(response.SurfaceHeatPeakWatts, rotation);
                    double conducted = Project(response.ConductedOutPeakWatts, rotation);
                    double sink = Project(response.IsothermalSinkHeatPeakWatts, rotation);
                    double residual = powerIncrement + external - stored - ambient - surface - conducted - sink;
                    double scale = response.ElectricalPowerPeakWatts.Magnitude + response.ExternalHeatPeakWatts.Magnitude + response.StoredHeatRatePeakWatts.Magnitude +
                        response.AmbientHeatPeakWatts.Magnitude + response.SurfaceHeatPeakWatts.Magnitude + response.ConductedOutPeakWatts.Magnitude + response.IsothermalSinkHeatPeakWatts.Magnitude;
                    ThermalModulationBalance.Relative(new Complex(residual, 0), scale);
                    double power = ElectrothermalMapCircuit.Finite(baseline.PowerWatts + powerIncrement, "reconstructed dissipation");
                    result.Add(new ThermalPhaseReadback
                    {
                        PhaseDegrees = degrees,
                        Owner = response.Owner,
                        TemperatureKelvin = temperature,
                        TemperatureIncrementKelvin = increment,
                        MeasuredVoltage = ElectrothermalMapCircuit.Finite(measured, "reconstructed measured voltage"),
                        TerminalVoltage = baseline.Voltage + Project(response.TerminalVoltagePeak, rotation),
                        TerminalCurrent = baseline.Current + Project(response.TerminalCurrentPeak, rotation),
                        ElectricalPowerWatts = power,
                        IncrementalExternalHeatWatts = external,
                        StoredEnergyIncrementJoules = ElectrothermalMapCircuit.Finite(capacity * increment, "reconstructed stored heat"),
                        StoredEnergyRateWatts = stored,
                        IncrementalAmbientHeatWatts = ambient,
                        IncrementalSurfaceHeatWatts = surface,
                        IncrementalConductedHeatWatts = conducted,
                        IncrementalSinkHeatWatts = sink,
                        IncrementalHeatResidualWatts = residual,
                        WithinDeclaredTemperatureBounds = temperature >= model.MinimumKelvin && temperature <= model.MaximumKelvin,
                        PredictedElectricalDissipationNonnegative = power >= 0
                    });
                }
            }
            return result.AsReadOnly();
        }
    }
}
