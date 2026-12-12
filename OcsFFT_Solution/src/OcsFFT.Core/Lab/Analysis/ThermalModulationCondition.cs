using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ThermalFrequencyCondition
    {
        public double FrequencyHz { get; internal set; }
        public double MatrixInfinityNormWattsPerKelvin { get; internal set; }
        public double InverseInfinityNormKelvinPerWatt { get; internal set; }
        public double ComputedConditionInfinity { get; internal set; }
        public double? RelativeDistanceFromStaticInverse { get; internal set; }
        public double InertiaNormalizedDistanceFromIdentity { get; internal set; }
        public double MaximumReciprocityDifferenceKelvinPerWatt { get; internal set; }
        public double? RelativeReciprocityDifference { get; internal set; }
        public double GlobalRelativeHeatClosure { get; internal set; }
    }
    public sealed partial class ThermalModulationReport
    {
        public IReadOnlyList<ThermalFrequencyCondition> FrequencyConditions(CancellationToken cancellation = default(CancellationToken))
        {
            int n = Linearization.States.Count;
            var result = new List<ThermalFrequencyCondition>();
            var staticInverse = Linearization.StaticSusceptibility?.KelvinPerWatt;
            foreach (var point in Points)
            {
                cancellation.ThrowIfCancellationRequested();
                double matrixNorm = 0;
                double inverseNorm = 0;
                double staticNorm = 0;
                double differenceNorm = 0;
                double inertiaDifference = 0;
                double reciprocalDifference = 0;
                double largestElement = 0;
                for (int row = 0; row < n; row++)
                {
                    double aSum = 0;
                    double zSum = 0;
                    double staticSum = 0;
                    double diffSum = 0;
                    double inertiaSum = 0;
                    for (int col = 0; col < n; col++)
                    {
                        Complex a = new Complex(StiffnessWattsPerKelvin[row, col], row == col ?
                            2 * Math.PI * point.FrequencyHz * Linearization.States[row].CapacityJoulesPerKelvin : 0);
                        Complex z = point.ImpedanceKelvinPerWatt[row, col];
                        aSum += a.Magnitude;
                        zSum += z.Magnitude;
                        if (staticInverse != null)
                        {
                            staticSum += Math.Abs(staticInverse[row, col]);
                            diffSum += (z - staticInverse[row, col]).Magnitude;
                        }
                        var normalized = Complex.ImaginaryOne * (2 * Math.PI * point.FrequencyHz * Linearization.States[row].CapacityJoulesPerKelvin) * z;
                        inertiaSum += (normalized - (row == col ? Complex.One : Complex.Zero)).Magnitude;
                        reciprocalDifference = Math.Max(reciprocalDifference, (z - point.ImpedanceKelvinPerWatt[col, row]).Magnitude);
                        largestElement = Math.Max(largestElement, z.Magnitude);
                    }
                    matrixNorm = Math.Max(matrixNorm, aSum);
                    inverseNorm = Math.Max(inverseNorm, zSum);
                    staticNorm = Math.Max(staticNorm, staticSum);
                    differenceNorm = Math.Max(differenceNorm, diffSum);
                    inertiaDifference = Math.Max(inertiaDifference, inertiaSum);
                }
                Complex incoming = Complex.Zero;
                Complex outgoing = Complex.Zero;
                Complex conductionSum = Complex.Zero;
                double scale = 0;
                foreach (var node in point.Nodes)
                {
                    incoming += node.ExternalHeatPeakWatts + node.ElectricalPowerPeakWatts;
                    outgoing += node.StoredHeatRatePeakWatts + node.AmbientHeatPeakWatts + node.SurfaceHeatPeakWatts + node.IsothermalSinkHeatPeakWatts;
                    conductionSum += node.ConductedOutPeakWatts;
                    scale += node.ExternalHeatPeakWatts.Magnitude + node.ElectricalPowerPeakWatts.Magnitude + node.StoredHeatRatePeakWatts.Magnitude +
                        node.AmbientHeatPeakWatts.Magnitude + node.SurfaceHeatPeakWatts.Magnitude + node.IsothermalSinkHeatPeakWatts.Magnitude + node.ConductedOutPeakWatts.Magnitude;
                }
                double heatClosure = ThermalModulationBalance.Relative(incoming - outgoing, scale);
                ThermalModulationBalance.Relative(conductionSum, scale);
                result.Add(new ThermalFrequencyCondition
                {
                    FrequencyHz = point.FrequencyHz,
                    MatrixInfinityNormWattsPerKelvin = ElectrothermalMapCircuit.Finite(matrixNorm, "thermal matrix norm"),
                    InverseInfinityNormKelvinPerWatt = ElectrothermalMapCircuit.Finite(inverseNorm, "thermal inverse norm"),
                    ComputedConditionInfinity = ElectrothermalMapCircuit.Finite(matrixNorm * inverseNorm, "thermal condition"),
                    RelativeDistanceFromStaticInverse = staticInverse != null && staticNorm > 0 ?
                        (double?)(differenceNorm / staticNorm) : null,
                    InertiaNormalizedDistanceFromIdentity = ElectrothermalMapCircuit.Finite(inertiaDifference, "inertial asymptote diagnostic"),
                    MaximumReciprocityDifferenceKelvinPerWatt = reciprocalDifference,
                    RelativeReciprocityDifference = largestElement > 0 ? (double?)(reciprocalDifference / largestElement) : null,
                    GlobalRelativeHeatClosure = heatClosure
                });
            }
            return result.AsReadOnly();
        }
    }
}
