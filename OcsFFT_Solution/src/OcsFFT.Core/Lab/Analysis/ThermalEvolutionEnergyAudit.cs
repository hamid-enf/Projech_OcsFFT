using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ThermalEvolutionEnergyAudit
    {
        public double ExpectedExternalJoules { get; internal set; }
        public double IntegratedExternalJoules { get; internal set; }
        public double ExternalEnergyClosureJoules { get; internal set; }
        public double MaximumObservedKelvin { get; internal set; }
        public double FinalStoredJoules { get; internal set; }
        public double FinalGlobalResidualJoules { get; internal set; }
        public double SummedNodeResidualJoules { get; internal set; }
    }
    public sealed partial class ThermalPulseEvolutionReport
    {
        public ThermalEvolutionEnergyAudit AuditEnergyLedger()
        {
            int count = InitialEquilibrium.Nodes.Count;
            if (Steps == null || Rows == null || Steps.Count == 0 || Rows.Count != (Steps.Count + 1) * count)
                throw new InvalidOperationException("Thermal evolution ledger needs one complete row per node per accepted time.");
            var result = new ThermalEvolutionEnergyAudit
            {
                ExpectedExternalJoules = Pulse.Watts * (Pulse.StopSeconds - Pulse.StartSeconds)
            };
            double previousTime = 0;
            double absoluteBudget = 0;
            double residualSum = 0;
            for (int i = 0; i < count; i++)
            {
                var row = Rows[i];
                if (row.Component != InitialEquilibrium.Nodes[i].Component || row.TimeSeconds != 0)
                    throw new InvalidOperationException("Thermal trajectory initial row identity/time mismatch.");
                result.MaximumObservedKelvin = Math.Max(result.MaximumObservedKelvin, row.Kelvin);
            }
            for (int step = 0; step < Steps.Count; step++)
            {
                var sample = Steps[step];
                if (sample.TimeSeconds <= previousTime || sample.StepSeconds != sample.TimeSeconds - previousTime)
                    throw new InvalidOperationException("Thermal trajectory step time ledger is not contiguous.");
                var owners = new HashSet<ComponentInstanceId>();
                for (int node = 0; node < count; node++)
                {
                    var row = Rows[(step + 1) * count + node];
                    if (!owners.Add(row.Component) || row.Component != InitialEquilibrium.Nodes[node].Component || row.TimeSeconds != sample.TimeSeconds)
                        throw new InvalidOperationException("Thermal trajectory missing/duplicate/reordered node row.");
                    double external = previousTime >= Pulse.StartSeconds && previousTime < Pulse.StopSeconds && row.Component == Pulse.Component ? Pulse.Watts : 0;
                    if (external != row.ExternalHeatWatts || previousTime < Pulse.StartSeconds && sample.TimeSeconds > Pulse.StartSeconds ||
                        previousTime < Pulse.StopSeconds && sample.TimeSeconds > Pulse.StopSeconds)
                        throw new InvalidOperationException("Thermal trajectory pulse edge crossed without exact event alignment.");
                    var model = InitialEquilibrium.Nodes[node];
                    double previousKelvin = Rows[step * count + node].Kelvin;
                    double expectedStored = model.ThetaKelvinPerWatt == 0 ? 0
                        : CapacitiesJoulesPerKelvin[node] * (row.Kelvin - previousKelvin);
                    if (expectedStored != row.StoredEnergyChangeJoules || model.ThetaKelvinPerWatt == 0 && row.Kelvin != model.AmbientKelvin)
                        throw new InvalidOperationException("Thermal trajectory stored energy or fixed sink state does not match actual accepted temperatures.");
                    double expectedResidual = expectedStored - sample.StepSeconds *
                        (row.ElectricalPowerWatts + row.ExternalHeatWatts - row.ConductedOutWatts - row.AmbientHeatWatts);
                    double localScale = Math.Abs(expectedStored) + sample.StepSeconds *
                        (Math.Abs(row.ElectricalPowerWatts) + Math.Abs(row.ExternalHeatWatts) + Math.Abs(row.ConductedOutWatts) + Math.Abs(row.AmbientHeatWatts));
                    double localMismatch = Math.Abs(expectedResidual - row.EnergyResidualJoules);
                    if (!double.IsFinite(localMismatch) || !double.IsFinite(localScale) ||
                        (localScale == 0 ? localMismatch != 0 : localMismatch / localScale > 1e-10))
                        throw new InvalidOperationException("Thermal trajectory row does not reproduce the actual backward-Euler heat equation.");
                    result.IntegratedExternalJoules += sample.StepSeconds * row.ExternalHeatWatts;
                    residualSum += row.EnergyResidualJoules;
                    absoluteBudget += sample.StepSeconds * (Math.Abs(row.ElectricalPowerWatts) + Math.Abs(row.ExternalHeatWatts) + Math.Abs(row.AmbientHeatWatts));
                    result.MaximumObservedKelvin = Math.Max(result.MaximumObservedKelvin, row.Kelvin);
                }
                previousTime = sample.TimeSeconds;
            }
            if (previousTime != Evolution.DurationSeconds)
                throw new InvalidOperationException("Thermal trajectory is incomplete at requested duration.");
            var last = Steps[Steps.Count - 1];
            result.ExternalEnergyClosureJoules = Math.Abs(result.IntegratedExternalJoules - result.ExpectedExternalJoules);
            result.FinalStoredJoules = last.StoredEnergyFromInitialJoules;
            result.FinalGlobalResidualJoules = last.GlobalEnergyResidualJoules;
            result.SummedNodeResidualJoules = residualSum;
            double externalScale = Math.Max(result.IntegratedExternalJoules, result.ExpectedExternalJoules);
            if (!double.IsFinite(absoluteBudget) || !double.IsFinite(residualSum) || !double.IsFinite(result.IntegratedExternalJoules) ||
                (externalScale == 0 ? result.ExternalEnergyClosureJoules != 0 : result.ExternalEnergyClosureJoules / externalScale > 1e-10))
                throw new InvalidOperationException("Thermal pulse energy ledger fails finite/analytic rectangular-pulse closure.");
            double mismatch = Math.Abs(last.GlobalEnergyResidualJoules - residualSum);
            if (!double.IsFinite(mismatch) || (absoluteBudget == 0 ? mismatch != 0 : mismatch / absoluteBudget > 1e-8))
                throw new InvalidOperationException("Global thermal energy imbalance does not match summed actual accepted-step node residuals.");
            return result;
        }
    }
}
