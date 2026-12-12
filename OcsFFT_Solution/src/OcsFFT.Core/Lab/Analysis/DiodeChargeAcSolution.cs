using System;
using System.Collections.Generic;
using System.Numerics;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    internal sealed class DiodeChargeAcSolution
    {
        private readonly CircuitGraph _graph;
        private readonly AcSystem _system;
        private readonly double[] _real;
        private readonly double[] _imaginary;
        internal double MaximumRelativeResidual { get; private set; }
        internal DiodeChargeAcSolution(CircuitGraph graph, IList<LabElement> elements, double frequency,
            IReadOnlyDictionary<ComponentInstanceId, AcExcitation> drives)
        {
            _graph = graph;
            AssemblyFailure failure;
            string detail;
            _system = AcAnalysis.Assemble(elements, graph, frequency, out failure, out detail, drives);
            if (_system == null)
                throw new ArgumentException("Charge AC assembly refused: " + detail);
            try
            {
                AcAnalysis.SolveComplex(_system, out _real, out _imaginary);
            }
            catch (SingularMatrixException ex)
            {
                throw new ArgumentException("Charge AC solve singular/near-singular: " + ex.Message);
            }
            for (int row = 0; row < _system.Order; row++)
            {
                Complex sum = Complex.Zero;
                Complex drive = new Complex(_system.BReal[row], _system.BImaginary[row]);
                double scale = drive.Magnitude;
                for (int col = 0; col < _system.Order; col++)
                {
                    int offset = row * _system.Order + col;
                    var term = new Complex(_system.Real[offset], _system.Imaginary[offset]) * new Complex(_real[col], _imaginary[col]);
                    sum = ThermalComplexSystem.Finite(sum + term);
                    scale += term.Magnitude;
                }
                double residual = scale == 0 ? (sum - drive).Magnitude : (sum - drive).Magnitude / scale;
                if (!double.IsFinite(scale) || !double.IsFinite(residual) || residual > 1e-8)
                    throw new ArgumentException("Charge AC failed original unscaled complex MNA residual.");
                MaximumRelativeResidual = Math.Max(MaximumRelativeResidual, residual);
            }
        }
        internal Complex Voltage(NetId net)
        {
            var declaration = _graph.Net(net);
            if (declaration == null)
                throw new ArgumentException("Charge AC observation refers to undeclared net.");
            if (declaration.IsGround)
                return Complex.Zero;
            for (int row = 0; row < _system.NodeRows; row++)
                if (_system.RowNet[row] == net)
                    return ThermalComplexSystem.Finite(new Complex(_real[row], _imaginary[row]));
            throw new ArgumentException("Declared non-ground net lacks a solved charge AC row.");
        }
    }
}
