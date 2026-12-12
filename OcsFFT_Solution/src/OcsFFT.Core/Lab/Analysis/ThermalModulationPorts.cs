using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ThermalUnitHeatResponse
    {
        public ComponentInstanceId Observed { get; internal set; }
        public ComponentInstanceId Driven { get; internal set; }
        public double FrequencyHz { get; internal set; }
        public Complex KelvinPerWatt { get; internal set; }
        public double? PrincipalPhaseDegrees { get; internal set; }
        public double? UnwrappedPhaseRadians { get; internal set; }
        public double? SecantDelaySeconds { get; internal set; }
        public bool BeginsPhaseSegment { get; internal set; }
    }
    public sealed class ThermalElectricalHeatPort
    {
        public ComponentInstanceId Driven { get; internal set; }
        public double FrequencyHz { get; internal set; }
        public Complex MeasuredVoltsPerWatt { get; internal set; }
        public double BaselineMeasuredVolts { get; internal set; }
    }
    public sealed class ThermalHeatPortReadback
    {
        public IReadOnlyList<ThermalUnitHeatResponse> ThermalPorts { get; internal set; }
        public IReadOnlyList<ThermalElectricalHeatPort> ElectricalPorts { get; internal set; }
        public double MaximumSuperpositionRelativeResidual { get; internal set; }
    }
    public sealed partial class ThermalModulationReport
    {
        public ThermalHeatPortReadback HeatPorts(CancellationToken cancellation = default(CancellationToken))
        {
            int n = Linearization.States.Count;
            var thermal = new List<ThermalUnitHeatResponse>(checked(n * n * Points.Count));
            var electrical = new List<ThermalElectricalHeatPort>(checked(n * Points.Count));
            var driveByState = new ThermalHarmonicDrive[n];
            for (int col = 0; col < n; col++)
                foreach (var drive in Request.Drives)
                    if (drive.Owner == Linearization.States[col].Component)
                        driveByState[col] = drive;
            for (int row = 0; row < n; row++)
                for (int col = 0; col < n; col++)
                {
                    double? previousPrincipal = null;
                    double? previousUnwrapped = null;
                    double previousFrequency = 0;
                    foreach (var point in Points)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        Complex z = point.ImpedanceKelvinPerWatt[row, col];
                        bool defined = z.Magnitude > Request.UnitHeatPhaseFloorKelvinPerWatt;
                        var response = new ThermalUnitHeatResponse
                        {
                            Observed = Linearization.States[row].Component,
                            Driven = Linearization.States[col].Component,
                            FrequencyHz = point.FrequencyHz,
                            KelvinPerWatt = z
                        };
                        if (defined)
                        {
                            double principal = Math.Atan2(z.Imaginary, z.Real);
                            response.PrincipalPhaseDegrees = principal * 180 / Math.PI;
                            response.BeginsPhaseSegment = !previousPrincipal.HasValue;
                            if (previousPrincipal.HasValue)
                            {
                                double difference = principal - previousPrincipal.Value;
                                if (difference > Math.PI)
                                    difference -= 2 * Math.PI;
                                if (difference <= -Math.PI)
                                    difference += 2 * Math.PI;
                                response.UnwrappedPhaseRadians = previousUnwrapped.Value + difference;
                                response.SecantDelaySeconds = ElectrothermalMapCircuit.Finite(-difference /
                                    (2 * Math.PI * (point.FrequencyHz - previousFrequency)), "thermal phase secant delay");
                            }
                            else
                            {
                                response.UnwrappedPhaseRadians = principal;
                            }
                            previousPrincipal = principal;
                            previousUnwrapped = response.UnwrappedPhaseRadians;
                            previousFrequency = point.FrequencyHz;
                        }
                        else
                        {
                            previousPrincipal = null;
                            previousUnwrapped = null;
                        }
                        thermal.Add(response);
                    }
                }
            double maximumResidual = 0;
            foreach (var point in Points)
            {
                cancellation.ThrowIfCancellationRequested();
                Complex reconstructedOutput = Complex.Zero;
                double outputScale = point.OutputVoltagePeak.Magnitude;
                for (int col = 0; col < n; col++)
                {
                    Complex value = Complex.Zero;
                    for (int row = 0; row < n; row++)
                        value = ThermalComplexSystem.Finite(value + Derivatives.OutputVoltagePerKelvin[row] * point.ImpedanceKelvinPerWatt[row, col]);
                    electrical.Add(new ThermalElectricalHeatPort
                    {
                        Driven = Linearization.States[col].Component,
                        FrequencyHz = point.FrequencyHz,
                        MeasuredVoltsPerWatt = value,
                        BaselineMeasuredVolts = Derivatives.BaselineOutputVoltage
                    });
                    var drive = driveByState[col];
                    if (drive != null)
                    {
                        Complex term = value * drive.PeakWatts;
                        reconstructedOutput = ThermalComplexSystem.Finite(reconstructedOutput + term);
                        outputScale += term.Magnitude;
                    }
                }
                maximumResidual = Math.Max(maximumResidual, ThermalModulationBalance.Relative(reconstructedOutput - point.OutputVoltagePeak, outputScale));
                for (int row = 0; row < n; row++)
                {
                    Complex reconstructed = Complex.Zero;
                    double scale = point.StateTemperaturePeakKelvin[row].Magnitude;
                    for (int col = 0; col < n; col++)
                    {
                        var drive = driveByState[col];
                        if (drive != null)
                        {
                            var term = point.ImpedanceKelvinPerWatt[row, col] * drive.PeakWatts;
                            reconstructed = ThermalComplexSystem.Finite(reconstructed + term);
                            scale += term.Magnitude;
                        }
                    }
                    maximumResidual = Math.Max(maximumResidual, ThermalModulationBalance.Relative(
                        reconstructed - point.StateTemperaturePeakKelvin[row], scale));
                }
            }
            return new ThermalHeatPortReadback
            {
                ThermalPorts = thermal.AsReadOnly(),
                ElectricalPorts = electrical.AsReadOnly(),
                MaximumSuperpositionRelativeResidual = maximumResidual
            };
        }
    }
}
