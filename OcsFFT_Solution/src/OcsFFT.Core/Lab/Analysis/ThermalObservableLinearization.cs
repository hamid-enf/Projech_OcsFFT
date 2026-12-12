using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    internal static class ThermalObservableLinearization
    {
        private static ThermalObservableTrial Trial(PassiveNetwork physical, IList<DiodeElement> diodes,
            MixedElectrothermalReport equilibrium, IReadOnlyList<double> baseline, int state, int node, double offset,
            NetId measured, NetId reference, List<ThermalObservableTrial> trials, CancellationToken token)
        {
            var shifted = new double[baseline.Count];
            for (int i = 0; i < shifted.Length; i++)
                shifted[i] = baseline[i];
            if (state >= 0)
            {
                shifted[node] += offset;
                if (shifted[node] == baseline[node])
                    throw new ArgumentException("Observable thermal perturbation is numerically indistinct.");
            }
            var circuit = ElectrothermalMapCircuit.AtTemperatures(physical, diodes, equilibrium.Nodes, shifted, token);
            if (state < 0)
                circuit.Reproduce(equilibrium);
            double voltage = circuit.Bias.OperatingPoint.VoltsAt(measured) - circuit.Bias.OperatingPoint.VoltsAt(reference);
            var result = new ThermalObservableTrial
            {
                StateColumn = state,
                OffsetKelvin = offset,
                OutputVoltage = ElectrothermalMapCircuit.Finite(voltage, "thermal observable voltage"),
                ElectricalResidual = circuit.Bias.BiasResidual,
                PowersWatts = circuit.Powers,
                Voltages = circuit.Voltages,
                Currents = circuit.Currents
            };
            trials.Add(result);
            return result;
        }
        private static double Derivative(double a, double b, double denominator)
        {
            return ElectrothermalMapCircuit.Finite((a - b) / denominator, "thermal observable derivative");
        }
        private static bool Agreement(double full, double half, double absolute, ref double maximum)
        {
            double difference = Math.Abs(full - half);
            if (!double.IsFinite(difference))
                throw new ArgumentException("Observable thermal derivative disagreement is nonfinite.");
            maximum = Math.Max(maximum, difference);
            return difference <= absolute + .01 * Math.Max(Math.Abs(full), Math.Abs(half));
        }
        internal static ThermalObservableDerivatives Run(PassiveNetwork physical, IList<DiodeElement> diodes,
            MixedThermalLinearizationReport local, NetId measured, NetId reference, CancellationToken token)
        {
            var equilibrium = local.Equilibrium;
            int n = local.States.Count;
            int m = equilibrium.Nodes.Count;
            var temperatures = new List<double>();
            foreach (var row in equilibrium.FinalRows)
                temperatures.Add(row.SolvedKelvin);
            var nodeIndex = new Dictionary<ComponentInstanceId, int>(m);
            for (int i = 0; i < m; i++)
                nodeIndex.Add(equilibrium.Nodes[i].Component, i);
            var stateNodes = new int[n];
            for (int i = 0; i < n; i++)
                if (!nodeIndex.TryGetValue(local.States[i].Component, out stateNodes[i]))
                    throw new ArgumentException("Dynamic state is absent from accepted thermal node list.");
            var trials = new List<ThermalObservableTrial>();
            var baseline = Trial(physical, diodes, equilibrium, temperatures, -1, 0, 0, measured, reference, trials, token);
            var output = new double[n];
            var voltage = new double[m, n];
            var current = new double[m, n];
            var power = new double[m, n];
            double maxV = 0;
            double maxI = 0;
            double maxP = 0;
            bool met = true;
            for (int col = 0; col < n; col++)
            {
                token.ThrowIfCancellationRequested();
                var state = local.States[col];
                int node = stateNodes[col];
                bool central = state.DifferenceScheme.StartsWith("central", StringComparison.Ordinal);
                double sign = state.DifferenceScheme.StartsWith("backward", StringComparison.Ordinal) ? -1 : 1;
                double h = state.PerturbationKelvin;
                var fullA = Trial(physical, diodes, equilibrium, temperatures, col, node, sign * h, measured, reference, trials, token);
                var halfA = Trial(physical, diodes, equilibrium, temperatures, col, node, sign * h / 2, measured, reference, trials, token);
                var fullB = central ? Trial(physical, diodes, equilibrium, temperatures, col, node, -sign * h, measured, reference, trials, token) : baseline;
                var halfB = central ? Trial(physical, diodes, equilibrium, temperatures, col, node, -sign * h / 2, measured, reference, trials, token) : baseline;
                double fullDenominator = sign * h * (central ? 2 : 1);
                double halfDenominator = fullDenominator / 2;
                double fullOutput = Derivative(fullA.OutputVoltage, fullB.OutputVoltage, fullDenominator);
                output[col] = Derivative(halfA.OutputVoltage, halfB.OutputVoltage, halfDenominator);
                met &= Agreement(fullOutput, output[col], 1e-9, ref maxV);
                for (int row = 0; row < m; row++)
                {
                    double fullV = Derivative(fullA.Voltages[row], fullB.Voltages[row], fullDenominator);
                    double fullI = Derivative(fullA.Currents[row], fullB.Currents[row], fullDenominator);
                    double fullP = Derivative(fullA.PowersWatts[row], fullB.PowersWatts[row], fullDenominator);
                    voltage[row, col] = Derivative(halfA.Voltages[row], halfB.Voltages[row], halfDenominator);
                    current[row, col] = Derivative(halfA.Currents[row], halfB.Currents[row], halfDenominator);
                    power[row, col] = Derivative(halfA.PowersWatts[row], halfB.PowersWatts[row], halfDenominator);
                    met &= Agreement(fullV, voltage[row, col], 1e-9, ref maxV);
                    met &= Agreement(fullI, current[row, col], 1e-12, ref maxI);
                    met &= Agreement(fullP, power[row, col], 1e-9, ref maxP);
                }
                for (int row = 0; row < n; row++)
                {
                    int observed = stateNodes[row];
                    double existing = local.PowerJacobianWattsPerKelvin[row, col];
                    double repeated = power[observed, col];
                    double scale = Math.Max(Math.Abs(existing), Math.Abs(repeated));
                    if (Math.Abs(existing - repeated) > 1e-9 + 1e-8 * scale)
                        throw new ArgumentException("Repeated observable trial power Jacobian does not reproduce common local thermal derivative.");
                }
            }
            return new ThermalObservableDerivatives
            {
                OutputVoltagePerKelvin = Array.AsReadOnly(output),
                VoltagePerKelvin = voltage,
                CurrentPerKelvin = current,
                PowerWattsPerKelvin = power,
                Trials = trials.AsReadOnly(),
                MaximumVoltageDisagreement = maxV,
                MaximumCurrentDisagreement = maxI,
                MaximumPowerDisagreement = maxP,
                AgreementMet = met,
                BaselineOutputVoltage = baseline.OutputVoltage
            };
        }
    }
}
