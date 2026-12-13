using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class ThermalModulationReport
    {
        private static void Equal(double actual, double expected, string field)
        {
            if (!double.IsFinite(actual) || !double.IsFinite(expected) || actual != expected)
                throw new InvalidOperationException("Thermal modulation retained " + field + " is nonfinite or changed.");
        }
        private static void Equal(Complex actual, Complex expected, string field)
        {
            Equal(actual.Real, expected.Real, field + " real");
            Equal(actual.Imaginary, expected.Imaginary, field + " imaginary");
        }
        public void Validate(CancellationToken cancellation = default(CancellationToken))
        {
            cancellation.ThrowIfCancellationRequested();
            if (Linearization == null || Request == null || Derivatives == null || Points == null || ImpedanceExtrema == null ||
                Measured.IsEmpty || Reference.IsEmpty || Measured == Reference || !Linearization.Equilibrium.EquilibriumResidualMet ||
                !Linearization.DerivativeAgreementMet || !Derivatives.AgreementMet)
                throw new InvalidOperationException("Thermal modulation lacks accepted equilibrium, derivatives or complete observations.");
            int n = Linearization.States.Count;
            int m = Linearization.Equilibrium.Nodes.Count;
            if (n < 1 || n > 16 || m < n || m > 16 || Points.Count != Request.Points ||
                StiffnessWattsPerKelvin.GetLength(0) != n || StiffnessWattsPerKelvin.GetLength(1) != n ||
                Derivatives.OutputVoltagePerKelvin.Count != n)
                throw new InvalidOperationException("Thermal modulation matrix/state dimensions changed.");
            bool decay = true;
            var owners = new HashSet<Enf.OcsFFT.Core.Lab.Domain.ComponentInstanceId>();
            foreach (var state in Linearization.States)
            {
                if (!owners.Add(state.Component) || !double.IsFinite(state.CapacityJoulesPerKelvin) || state.CapacityJoulesPerKelvin <= 0)
                    throw new InvalidOperationException("Thermal modulation state capacity/identity invalid.");
                decay &= state.GershgorinUpperPerSecond < -1e-9;
            }
            if (decay != SufficientComputedDecayMet || Request.RequireComputedDecay && !decay)
                throw new InvalidOperationException("Thermal modulation decay policy/classification changed.");
            foreach (var drive in Request.Drives)
                if (!owners.Contains(drive.Owner))
                    throw new InvalidOperationException("Thermal heat drive lost its dynamic owner.");
            for (int row = 0; row < n; row++)
                for (int col = 0; col < n; col++)
                    Equal(StiffnessWattsPerKelvin[row, col], -Linearization.States[row].CapacityJoulesPerKelvin *
                        Linearization.DynamicMatrixPerSecond[row, col], "stiffness");
            foreach (var matrix in new[] { Derivatives.VoltagePerKelvin, Derivatives.CurrentPerKelvin, Derivatives.PowerWattsPerKelvin })
            {
                if (matrix.GetLength(0) != m || matrix.GetLength(1) != n)
                    throw new InvalidOperationException("Thermal observable derivative dimensions changed.");
                foreach (double value in matrix)
                    if (!double.IsFinite(value))
                        throw new InvalidOperationException("Thermal observable derivative is nonfinite.");
            }
            foreach (double derivative in Derivatives.OutputVoltagePerKelvin)
                if (!double.IsFinite(derivative))
                    throw new InvalidOperationException("Thermal measured-voltage derivative is nonfinite.");
            if (ObservableElectricalSolves != Derivatives.Trials.Count || Derivatives.Trials.Count < 1 + 2 * n ||
                !double.IsFinite(PlannedDenseWork) || PlannedDenseWork <= 0 || PlannedDenseWork > 2e8)
                throw new InvalidOperationException("Thermal modulation solve count or dense work ledger changed.");
            foreach (var trial in Derivatives.Trials)
            {
                cancellation.ThrowIfCancellationRequested();
                if (trial.StateColumn < -1 || trial.StateColumn >= n || trial.PowersWatts.Count != m ||
                    trial.Voltages.Count != m || trial.Currents.Count != m || !double.IsFinite(trial.OffsetKelvin) ||
                    !double.IsFinite(trial.OutputVoltage) || !double.IsFinite(trial.ElectricalResidual))
                    throw new InvalidOperationException("Thermal observable trial coverage/identity is invalid.");
                foreach (var list in new[] { trial.PowersWatts, trial.Voltages, trial.Currents })
                    foreach (double value in list)
                        if (!double.IsFinite(value))
                            throw new InvalidOperationException("Thermal observable trial readback is nonfinite.");
            }
            if (Derivatives.Trials[0].StateColumn != -1 || Derivatives.Trials[0].OffsetKelvin != 0)
                throw new InvalidOperationException("Thermal observable baseline trial identity changed.");
            Equal(Derivatives.BaselineOutputVoltage, Derivatives.Trials[0].OutputVoltage, "baseline measured voltage");
            var frequencies = Request.Frequencies();
            var balancePlan = new ThermalModulationBalance.Plan(Linearization, Request);
            bool excursions = true;
            for (int f = 0; f < Points.Count; f++)
            {
                cancellation.ThrowIfCancellationRequested();
                var actual = Points[f];
                Equal(actual.FrequencyHz, frequencies[f], "frequency");
                var expected = ThermalModulationBalance.Point(balancePlan, Derivatives, StiffnessWattsPerKelvin, frequencies[f], cancellation);
                if (actual.Nodes.Count != m || actual.StateTemperaturePeakKelvin.Count != n ||
                    actual.ImpedanceKelvinPerWatt.GetLength(0) != n || actual.ImpedanceKelvinPerWatt.GetLength(1) != n ||
                    actual.ExcursionChecksMet != expected.ExcursionChecksMet)
                    throw new InvalidOperationException("Thermal frequency response coverage or excursion flags changed.");
                Equal(actual.OutputVoltagePeak, expected.OutputVoltagePeak, "output modulation");
                Equal(actual.MaximumRelativeLinearResidual, expected.MaximumRelativeLinearResidual, "linear residual");
                Equal(actual.MaximumRelativeHeatBalanceResidual, expected.MaximumRelativeHeatBalanceResidual, "heat residual");
                for (int row = 0; row < n; row++)
                {
                    Equal(actual.StateTemperaturePeakKelvin[row], expected.StateTemperaturePeakKelvin[row], "state response");
                    for (int col = 0; col < n; col++)
                        Equal(actual.ImpedanceKelvinPerWatt[row, col], expected.ImpedanceKelvinPerWatt[row, col], "unit heat impedance");
                }
                for (int row = 0; row < m; row++)
                {
                    var a = actual.Nodes[row];
                    var b = expected.Nodes[row];
                    if (a.Owner != b.Owner || a.FixedTemperature != b.FixedTemperature || a.TemperaturePhaseDegrees != b.TemperaturePhaseDegrees ||
                        a.WithinDeclaredTemperatureBounds != b.WithinDeclaredTemperatureBounds || a.WithinRequestedPeakBudget != b.WithinRequestedPeakBudget)
                        throw new InvalidOperationException("Thermal node response identity/definedness/bounds changed.");
                    Equal(a.TemperaturePeakKelvin, b.TemperaturePeakKelvin, "node temperature");
                    Equal(a.ExternalHeatPeakWatts, b.ExternalHeatPeakWatts, "external heat");
                    Equal(a.ElectricalPowerPeakWatts, b.ElectricalPowerPeakWatts, "electrical modulation power");
                    Equal(a.StoredHeatRatePeakWatts, b.StoredHeatRatePeakWatts, "stored heat rate");
                    Equal(a.AmbientHeatPeakWatts, b.AmbientHeatPeakWatts, "ambient heat");
                    Equal(a.SurfaceHeatPeakWatts, b.SurfaceHeatPeakWatts, "surface heat");
                    Equal(a.ConductedOutPeakWatts, b.ConductedOutPeakWatts, "conducted heat");
                    Equal(a.IsothermalSinkHeatPeakWatts, b.IsothermalSinkHeatPeakWatts, "fixed sink heat");
                    Equal(a.BalanceResidualPeakWatts, b.BalanceResidualPeakWatts, "node residual");
                    Equal(a.TerminalVoltagePeak, b.TerminalVoltagePeak, "terminal modulation voltage");
                    Equal(a.TerminalCurrentPeak, b.TerminalCurrentPeak, "terminal modulation current");
                    Equal(a.PredictedMinimumKelvin, b.PredictedMinimumKelvin, "predicted lower excursion");
                    Equal(a.PredictedMaximumKelvin, b.PredictedMaximumKelvin, "predicted upper excursion");
                }
                excursions &= actual.ExcursionChecksMet;
            }
            if (excursions != AllExcursionChecksMet)
                throw new InvalidOperationException("Thermal modulation excursion summary changed.");
            HeatPorts(cancellation);
            FrequencyConditions(cancellation);
            var extrema = ThermalModulation.Extrema(Linearization, Points, cancellation);
            if (extrema.Count != ImpedanceExtrema.Count)
                throw new InvalidOperationException("Thermal impedance extrema coverage changed.");
            for (int i = 0; i < extrema.Count; i++)
            {
                var a = ImpedanceExtrema[i];
                var b = extrema[i];
                if (a.Observed != b.Observed || a.Driven != b.Driven)
                    throw new InvalidOperationException("Thermal impedance extremum port identity changed.");
                Equal(a.MaximumMagnitudeKelvinPerWatt, b.MaximumMagnitudeKelvinPerWatt, "sampled impedance maximum");
                Equal(a.FrequencyHz, b.FrequencyHz, "sampled maximum frequency");
                Equal(a.PhaseDegrees, b.PhaseDegrees, "sampled maximum phase");
            }
        }
    }
}
