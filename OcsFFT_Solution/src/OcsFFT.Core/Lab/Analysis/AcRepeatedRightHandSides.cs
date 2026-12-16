using System;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    // Call-local reuse for experiments that change excitation, not admittance.
    // No frequency/owner heuristic: compare every coefficient bit before reuse.
    // Snapshot arrays are owned here so editing an AcSystem cannot make stale
    // factors appear valid through an aliased comparison buffer.
    internal sealed class AcRepeatedRightHandSides
    {
        private readonly int _order;
        private readonly double[] _real;
        private readonly double[] _imaginary;
        private readonly DenseLu _solver;

        private AcRepeatedRightHandSides(AcSystem system)
        {
            _order = system.Order;
            int count = checked(_order * _order);
            if (_order <= 0 || system.Real == null || system.Imaginary == null ||
                system.Real.Length != count || system.Imaginary.Length != count)
                throw new ArgumentException("Repeated AC solves require complete square packed coefficients.");
            _real = (double[])system.Real.Clone();
            _imaginary = (double[])system.Imaginary.Clone();
            _solver = new DenseLu(checked(2 * _order));
            var labels = new string[checked(2 * _order)];
            for (int i = 0; i < _order; i++)
            {
                string label = system.RowLabels != null && i < system.RowLabels.Length
                    && !string.IsNullOrEmpty(system.RowLabels[i])
                    ? system.RowLabels[i] : "row " + i;
                labels[i] = "real " + label;
                labels[i + _order] = "imaginary " + label;
            }
            _solver.RowLabels = labels;
            _solver.SetComplexBlockMatrix(_real, _imaginary);
            _solver.Factor();
        }
        private bool Matches(AcSystem system)
        {
            if (system.Order != _order || system.Real == null || system.Imaginary == null ||
                system.Real.Length != _real.Length || system.Imaginary.Length != _imaginary.Length)
                return false;
            for (int i = 0; i < _real.Length; i++)
                if (BitConverter.DoubleToInt64Bits(system.Real[i]) != BitConverter.DoubleToInt64Bits(_real[i]) ||
                    BitConverter.DoubleToInt64Bits(system.Imaginary[i]) != BitConverter.DoubleToInt64Bits(_imaginary[i]))
                    return false;
            return true;
        }
        internal static void Solve(AcSystem system, ref AcRepeatedRightHandSides reuse,
            out double[] real, out double[] imaginary)
        {
            if (system == null) throw new ArgumentNullException(nameof(system));
            if (system.BReal == null || system.BImaginary == null ||
                system.BReal.Length != system.Order || system.BImaginary.Length != system.Order)
                throw new ArgumentException("Repeated AC solves require one complex drive per row.");
            // Assign only after a successful factorization. A failed changed
            // matrix never replaces the last accepted factors with partial LU.
            if (reuse == null || !reuse.Matches(system))
                reuse = new AcRepeatedRightHandSides(system);
            int n = reuse._order;
            var rhs = new double[2 * n];
            Array.Copy(system.BReal, 0, rhs, 0, n);
            Array.Copy(system.BImaginary, 0, rhs, n, n);
            var solution = reuse._solver.Solve(rhs);
            foreach (double value in solution)
                if (!double.IsFinite(value))
                    throw new InvalidOperationException("Nonfinite AC response refused.");
            real = new double[n];
            imaginary = new double[n];
            Array.Copy(solution, 0, real, 0, n);
            Array.Copy(solution, n, imaginary, 0, n);
        }
    }
}
