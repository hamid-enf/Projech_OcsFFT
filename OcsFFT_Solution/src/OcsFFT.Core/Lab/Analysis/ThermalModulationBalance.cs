using System;
using System.Collections.Generic;
using System.Numerics;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    internal static class ThermalModulationBalance
    {
        internal static double Relative(Complex residual, double scale)
        {
            double result = scale == 0 ? residual.Magnitude : residual.Magnitude / scale;
            if (!double.IsFinite(scale) || !double.IsFinite(result) || result > 1e-8)
                throw new ArgumentException("Modulated heat ledger does not close against unscaled complex powers.");
            return result;
        }
        internal static Complex Sum(double[,] derivative, int row, IReadOnlyList<Complex> temperatures)
        {
            Complex result = Complex.Zero;
            for (int col = 0; col < temperatures.Count; col++)
                result = ThermalComplexSystem.Finite(result + derivative[row, col] * temperatures[col]);
            return result;
        }
        // Frequency-independent data belongs to one sweep/validation call,
        // never to a global cache or to the mutable retained report. Validate
        // creates its own plan so edited retained thermal data is rechecked.
        internal sealed class Plan
        {
            internal readonly Dictionary<Enf.OcsFFT.Core.Lab.Domain.ComponentInstanceId, int> StateIndex;
            internal readonly int[] StateNodeRows;
            internal readonly Complex[] Drive;
            internal readonly double[] SurfaceDerivatives;
            internal readonly double[,] Laplacian;
            internal readonly MixedThermalLinearizationReport Local;
            internal readonly ThermalModulationRequest Request;
            internal Plan(MixedThermalLinearizationReport local, ThermalModulationRequest request)
            {
                Local = local;
                Request = request;
                int n = local.States.Count, m = local.Equilibrium.Nodes.Count;
                StateIndex = new Dictionary<Enf.OcsFFT.Core.Lab.Domain.ComponentInstanceId, int>(n);
                for (int i = 0; i < n; i++)
                    StateIndex.Add(local.States[i].Component, i);
                var nodeIndex = new Dictionary<Enf.OcsFFT.Core.Lab.Domain.ComponentInstanceId, int>(m);
                var baseTemperatures = new List<double>(m);
                for (int i = 0; i < m; i++)
                {
                    nodeIndex.Add(local.Equilibrium.Nodes[i].Component, i);
                    baseTemperatures.Add(local.Equilibrium.FinalRows[i].SolvedKelvin);
                }
                Drive = new Complex[n];
                foreach (var heat in request.Drives)
                    Drive[StateIndex[heat.Owner]] = heat.PeakWatts;
                StateNodeRows = new int[n];
                for (int i = 0; i < n; i++)
                    StateNodeRows[i] = nodeIndex[local.States[i].Component];
                var surface = new ThermalSurfacePlan(local.Equilibrium.Nodes,
                    local.Equilibrium.SurfaceBoundaries).AtTemperatures(baseTemperatures);
                SurfaceDerivatives = new double[m];
                for (int i = 0; i < m; i++)
                    SurfaceDerivatives[i] = surface[i].DerivativeWattsPerKelvin;
                Laplacian = new ThermalConductanceNetwork(local.Equilibrium.Nodes,
                    local.Equilibrium.ThermalLinks).ConductanceLaplacian();
            }
        }
        internal static ThermalModulationPoint Point(MixedThermalLinearizationReport local, ThermalObservableDerivatives derivatives,
            ThermalModulationRequest request, double[,] stiffness, double frequency, System.Threading.CancellationToken token)
        {
            return Point(new Plan(local, request), derivatives, stiffness, frequency, token);
        }
        internal static ThermalModulationPoint Point(Plan plan, ThermalObservableDerivatives derivatives,
            double[,] stiffness, double frequency, System.Threading.CancellationToken token)
        {
            var local = plan.Local;
            var request = plan.Request;
            int n = local.States.Count;
            int m = local.Equilibrium.Nodes.Count;
            var drive = plan.Drive;
            var solver = new ThermalComplexSystem(stiffness, local.States, frequency);
            var impedance = solver.Inverse(token);
            var temperatures = solver.Solve(drive);
            var allTemperatures = new Complex[m];
            for (int i = 0; i < n; i++)
                allTemperatures[plan.StateNodeRows[i]] = temperatures[i];
            var laplacian = plan.Laplacian;
            var nodes = new List<ThermalModulationNode>(m);
            double maximumResidual = 0;
            bool excursions = true;
            Complex output = Complex.Zero;
            for (int i = 0; i < n; i++)
                output = ThermalComplexSystem.Finite(output + derivatives.OutputVoltagePerKelvin[i] * temperatures[i]);
            for (int row = 0; row < m; row++)
            {
                token.ThrowIfCancellationRequested();
                var node = local.Equilibrium.Nodes[row];
                int state;
                bool dynamic = plan.StateIndex.TryGetValue(node.Component, out state);
                Complex temperature = allTemperatures[row];
                Complex external = dynamic ? drive[state] : Complex.Zero;
                Complex power = Sum(derivatives.PowerWattsPerKelvin, row, temperatures);
                Complex stored = dynamic ? Complex.ImaginaryOne * (2 * Math.PI * frequency * local.States[state].CapacityJoulesPerKelvin) * temperature : Complex.Zero;
                Complex ambient = dynamic ? temperature / node.ThetaKelvinPerWatt : Complex.Zero;
                Complex surfaceHeat = plan.SurfaceDerivatives[row] * temperature;
                Complex conducted = Complex.Zero;
                for (int col = 0; col < m; col++)
                    conducted = ThermalComplexSystem.Finite(conducted + laplacian[row, col] * allTemperatures[col]);
                Complex sink = dynamic ? Complex.Zero : power + external - conducted - surfaceHeat;
                Complex residual = ThermalComplexSystem.Finite(power + external - stored - ambient - surfaceHeat - conducted - sink);
                double scale = power.Magnitude + external.Magnitude + stored.Magnitude + ambient.Magnitude + surfaceHeat.Magnitude + conducted.Magnitude + sink.Magnitude;
                maximumResidual = Math.Max(maximumResidual, Relative(residual, scale));
                double peak = temperature.Magnitude;
                double baseline = local.Equilibrium.FinalRows[row].SolvedKelvin;
                bool bounds = baseline - peak >= node.MinimumKelvin && baseline + peak <= node.MaximumKelvin;
                bool budget = peak <= request.MaximumPeakKelvin;
                excursions &= bounds && budget;
                nodes.Add(new ThermalModulationNode
                {
                    Owner = node.Component,
                    FixedTemperature = !dynamic,
                    TemperaturePeakKelvin = ThermalComplexSystem.Finite(temperature),
                    TemperaturePhaseDegrees = peak > request.PhaseFloorKelvin ? (double?)(Math.Atan2(temperature.Imaginary, temperature.Real) * 180 / Math.PI) : null,
                    ExternalHeatPeakWatts = external,
                    ElectricalPowerPeakWatts = power,
                    StoredHeatRatePeakWatts = ThermalComplexSystem.Finite(stored),
                    AmbientHeatPeakWatts = ThermalComplexSystem.Finite(ambient),
                    SurfaceHeatPeakWatts = ThermalComplexSystem.Finite(surfaceHeat),
                    ConductedOutPeakWatts = conducted,
                    IsothermalSinkHeatPeakWatts = ThermalComplexSystem.Finite(sink),
                    BalanceResidualPeakWatts = residual,
                    TerminalVoltagePeak = Sum(derivatives.VoltagePerKelvin, row, temperatures),
                    TerminalCurrentPeak = Sum(derivatives.CurrentPerKelvin, row, temperatures),
                    PredictedMinimumKelvin = baseline - peak,
                    PredictedMaximumKelvin = baseline + peak,
                    WithinDeclaredTemperatureBounds = bounds,
                    WithinRequestedPeakBudget = budget
                });
            }
            return new ThermalModulationPoint
            {
                FrequencyHz = frequency,
                ImpedanceKelvinPerWatt = impedance,
                StateTemperaturePeakKelvin = Array.AsReadOnly(temperatures),
                Nodes = nodes.AsReadOnly(),
                OutputVoltagePeak = output,
                MaximumRelativeLinearResidual = solver.MaximumRelativeResidual,
                MaximumRelativeHeatBalanceResidual = maximumResidual,
                ExcursionChecksMet = excursions
            };
        }
    }
}
