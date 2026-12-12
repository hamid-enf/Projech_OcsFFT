using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class DiodeThermalDiagnostic
    {
        public ComponentInstanceId Component { get; internal set; }
        public double MaximumObservedKelvin { get; internal set; }
        public double MaximumAbsoluteResidualKelvin { get; internal set; }
        public double MaximumActualTemperatureStepKelvin { get; internal set; }
        public int ResidualSignChanges { get; internal set; }
        public int ResidualGrowthSteps { get; internal set; }
        public double InitialWatts { get; internal set; }
        public double FinalWatts { get; internal set; }
        public double CurrentChangeAmperes { get; internal set; }
        public double VoltageChangeVolts { get; internal set; }
        public int Observations { get; internal set; }
    }
    public sealed partial class DiodeThermalEquilibriumReport
    {
        public IReadOnlyList<DiodeThermalDiagnostic> SummarizeIterationPath()
        {
            var result = new List<DiodeThermalDiagnostic>();
            foreach (var spec in Specifications)
            {
                var diagnostic = new DiodeThermalDiagnostic { Component = spec.Component };
                DiodeThermalIteration first = null;
                DiodeThermalIteration previous = null;
                foreach (var row in History)
                {
                    if (row.Component != spec.Component)
                        continue;
                    if (first == null)
                    {
                        first = row;
                        diagnostic.InitialWatts = row.DissipatedWatts;
                    }
                    if (previous != null)
                    {
                        if (Math.Sign(previous.TemperatureResidualKelvin) * Math.Sign(row.TemperatureResidualKelvin) < 0)
                            diagnostic.ResidualSignChanges++;
                        if (Math.Abs(row.TemperatureResidualKelvin) > Math.Abs(previous.TemperatureResidualKelvin))
                            diagnostic.ResidualGrowthSteps++;
                        diagnostic.MaximumActualTemperatureStepKelvin = Math.Max(diagnostic.MaximumActualTemperatureStepKelvin,
                            Math.Abs(row.SolvedKelvin - previous.SolvedKelvin));
                    }
                    diagnostic.MaximumObservedKelvin = Math.Max(diagnostic.MaximumObservedKelvin, row.SolvedKelvin);
                    diagnostic.MaximumAbsoluteResidualKelvin = Math.Max(diagnostic.MaximumAbsoluteResidualKelvin,
                        Math.Abs(row.TemperatureResidualKelvin));
                    diagnostic.FinalWatts = row.DissipatedWatts;
                    diagnostic.CurrentChangeAmperes = row.TerminalCurrent - first.TerminalCurrent;
                    diagnostic.VoltageChangeVolts = row.TerminalVoltage - first.TerminalVoltage;
                    diagnostic.Observations++;
                    previous = row;
                }
                if (diagnostic.Observations != ElectricalSolves || !double.IsFinite(diagnostic.CurrentChangeAmperes) ||
                    !double.IsFinite(diagnostic.VoltageChangeVolts))
                    throw new InvalidOperationException("Thermal history diagnostic needs one finite observation per diode per electrical solve.");
                result.Add(diagnostic);
            }
            return result.AsReadOnly();
        }
    }
}
