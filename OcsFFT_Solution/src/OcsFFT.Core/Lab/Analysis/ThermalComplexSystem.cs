using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    internal sealed class ThermalComplexSystem
    {
        private readonly int _n;
        private readonly double[,] _stiffness;
        private readonly double[] _inertia;
        private readonly double[] _scale;
        private readonly DenseLu _solver;
        internal double MaximumRelativeResidual { get; private set; }
        internal static Complex Finite(Complex value)
        {
            if (!double.IsFinite(value.Real) || !double.IsFinite(value.Imaginary) || !double.IsFinite(value.Magnitude))
                throw new ArgumentException("Thermal modulation complex arithmetic exceeds finite support.");
            return value;
        }
        internal ThermalComplexSystem(double[,] stiffness, IReadOnlyList<ThermalDynamicState> states, double frequency)
        {
            _n = states.Count;
            if (_n < 1 || _n > 16 || stiffness.GetLength(0) != _n || stiffness.GetLength(1) != _n ||
                !double.IsFinite(frequency) || frequency < 0)
                throw new ArgumentException("Thermal complex system needs 1..16 states, square stiffness and finite nonnegative frequency.");
            _stiffness = (double[,])stiffness.Clone();
            _inertia = new double[_n];
            _scale = new double[_n];
            double omega = 2 * Math.PI * frequency;
            var matrix = new double[2 * _n, 2 * _n];
            for (int row = 0; row < _n; row++)
            {
                double inertia = omega * states[row].CapacityJoulesPerKelvin;
                if (!double.IsFinite(inertia) || inertia < 0)
                    throw new ArgumentException("Thermal j*omega*C exceeds finite support.");
                _inertia[row] = inertia;
                double scale = inertia;
                for (int col = 0; col < _n; col++)
                {
                    double value = stiffness[row, col];
                    if (!double.IsFinite(value))
                        throw new ArgumentException("Nonfinite thermal stiffness.");
                    scale = Math.Max(scale, Math.Abs(value));
                }
                if (scale == 0)
                    throw new ArgumentException("Singular zero row in thermal harmonic equations.");
                _scale[row] = scale;
                for (int col = 0; col < _n; col++)
                {
                    matrix[row, col] = stiffness[row, col] / scale;
                    matrix[row + _n, col + _n] = stiffness[row, col] / scale;
                }
                matrix[row, row + _n] = -inertia / scale;
                matrix[row + _n, row] = inertia / scale;
            }
            _solver = new DenseLu(2 * _n);
            _solver.SetMatrix(matrix);
            try
            {
                _solver.Factor();
            }
            catch (SingularMatrixException ex)
            {
                throw new ArgumentException("Thermal harmonic matrix singular/near-singular; no finite susceptibility published: " + ex.Message);
            }
        }
        internal Complex[] Solve(IReadOnlyList<Complex> drive)
        {
            if (drive.Count != _n)
                throw new ArgumentException("Thermal harmonic RHS must cover all dynamic states.");
            var rhs = new double[2 * _n];
            for (int row = 0; row < _n; row++)
            {
                var value = Finite(drive[row]);
                rhs[row] = value.Real / _scale[row];
                rhs[row + _n] = value.Imaginary / _scale[row];
                if (!double.IsFinite(rhs[row]) || !double.IsFinite(rhs[row + _n]))
                    throw new ArgumentException("Scaled thermal drive exceeds numerical support.");
            }
            var solved = _solver.Solve(rhs);
            var result = new Complex[_n];
            for (int row = 0; row < _n; row++)
                result[row] = Finite(new Complex(solved[row], solved[row + _n]));
            for (int row = 0; row < _n; row++)
            {
                Complex sum = Complex.ImaginaryOne * _inertia[row] * result[row];
                double scale = drive[row].Magnitude + sum.Magnitude;
                for (int col = 0; col < _n; col++)
                {
                    var term = _stiffness[row, col] * result[col];
                    sum = Finite(sum + term);
                    scale += term.Magnitude;
                }
                double residual = (sum - drive[row]).Magnitude;
                double relative = scale == 0 ? residual : residual / scale;
                if (!double.IsFinite(scale) || !double.IsFinite(relative) || relative > 1e-8)
                    throw new ArgumentException("Thermal harmonic solve failed original unscaled complex residual check.");
                MaximumRelativeResidual = Math.Max(MaximumRelativeResidual, relative);
            }
            return result;
        }
        internal Complex[,] Inverse(CancellationToken token)
        {
            var result = new Complex[_n, _n];
            var drive = new Complex[_n];
            for (int col = 0; col < _n; col++)
            {
                token.ThrowIfCancellationRequested();
                if (col > 0)
                    drive[col - 1] = Complex.Zero;
                drive[col] = Complex.One;
                var response = Solve(drive);
                for (int row = 0; row < _n; row++)
                    result[row, col] = response[row];
            }
            return result;
        }
    }
}
