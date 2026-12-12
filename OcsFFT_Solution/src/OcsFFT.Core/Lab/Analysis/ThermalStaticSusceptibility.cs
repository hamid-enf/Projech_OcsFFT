using System;
using System.Collections.Generic;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ThermalStaticSusceptibility
    {
        public double[,] KelvinPerWatt { get; private set; }
        public double MaximumRelativeResidual { get; private set; }
        public string Qualification { get; private set; }
        internal static ThermalStaticSusceptibility Calculate(double[,] dynamicMatrix, IReadOnlyList<ThermalDynamicState> states)
        {
            int n = states.Count;
            var result = new ThermalStaticSusceptibility();
            var stiffness = new double[n, n];
            for (int row = 0; row < n; row++)
                for (int col = 0; col < n; col++)
                {
                    double value = -states[row].CapacityJoulesPerKelvin * dynamicMatrix[row, col];
                    if (!double.IsFinite(value))
                    {
                        result.Qualification = "Static susceptibility unavailable: nonfinite local heat stiffness.";
                        return result;
                    }
                    stiffness[row, col] = value;
                }
            try
            {
                var solver = new DenseLu(n);
                solver.SetMatrix(stiffness);
                solver.Factor();
                var inverse = new double[n, n];
                for (int col = 0; col < n; col++)
                {
                    var drive = new double[n];
                    drive[col] = 1;
                    var temperature = solver.Solve(drive);
                    for (int row = 0; row < n; row++)
                    {
                        if (!double.IsFinite(temperature[row]))
                            throw new InvalidOperationException("Nonfinite incremental thermal susceptibility.");
                        inverse[row, col] = temperature[row];
                    }
                    for (int row = 0; row < n; row++)
                    {
                        double sum = 0;
                        double scale = Math.Abs(drive[row]);
                        for (int inner = 0; inner < n; inner++)
                        {
                            double term = stiffness[row, inner] * temperature[inner];
                            sum += term;
                            scale += Math.Abs(term);
                        }
                        double residual = scale > 0 ? Math.Abs(sum - drive[row]) / scale : 0;
                        if (!double.IsFinite(sum) || !double.IsFinite(scale) || !double.IsFinite(residual) || residual > 1e-8)
                            throw new InvalidOperationException("Incremental thermal susceptibility residual exceeds support.");
                        result.MaximumRelativeResidual = Math.Max(result.MaximumRelativeResidual, residual);
                    }
                }
                result.KelvinPerWatt = inverse;
                result.Qualification = "Inverse local static heat stiffness, unit external-watt normalization only; NOT a stable nonlinear temperature prediction.";
            }
            catch (SingularMatrixException)
            {
                result.Qualification = "Static susceptibility undefined: singular/near-singular local heat stiffness.";
            }
            catch (InvalidOperationException ex)
            {
                result.Qualification = "Static susceptibility unavailable: " + ex.Message;
            }
            return result;
        }
    }
}
