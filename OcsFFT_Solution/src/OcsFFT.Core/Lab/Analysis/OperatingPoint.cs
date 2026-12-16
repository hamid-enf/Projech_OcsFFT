// =====================================================================
// ENF OcsFFT — Core / Lab/Analysis/OperatingPoint.cs
// ---------------------------------------------------------------------
// R297 Phase 1 step 6: DC operating point and DC sweep.
//
// These are the two analyses that are easy to fake. A DC operating point that
// reports "converged" while a node sits at a value the circuit cannot hold is
// indistinguishable, from the outside, from a correct one. So this file does
// three things a plausible implementation skips:
//
//   * it solves the nonlinear system with Newton even when there are no
//     diodes, because the same code path must be exercised or the diode path
//     is the only one that is ever tested;
//   * it reports the residual it accepted, not just a boolean;
//   * a DC sweep is a SEQUENCE of operating points with the previous answer as
//     the next initial guess — the standard continuation — and a failed step
//     is reported with the voltage at which it failed rather than silently
//     terminating the sweep early.
//
// Handbook: §12, §20.4.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>One point of a DC sweep.</summary>
    public struct DcPoint
    {
        public double SourceValue;
        public double MeasuredVolts;
        public bool Converged;
        public double Residual;
    }

    /// <summary>The outcome of a DC operating point.</summary>
    public sealed class OperatingPointResult
    {
        public bool Ok;
        public string FailureDetail = "";
        public double[] X;
        public MnaSystem System;
        public double Residual;
        public int Iterations;
        /// <summary>Voltage of a named net, or NaN when it has no row (ground
        /// is 0 V by definition, not by absence).</summary>
        public double VoltsAt(NetId net)
        {
            if (System == null || X == null || net.IsEmpty) return double.NaN;
            if(System.ReferenceDomains!=null&&!System.ReferenceDomains.SameDomain(net,System.ReferenceDomains.PrimaryDatum)) return double.NaN;
            return LocalPotential(net);
        }
        /// <summary>Differential voltage is defined only within one connected
        /// domain. Never subtract independently selected local zeroes.</summary>
        public double VoltageBetween(NetId a,NetId b)
        {
            if(System==null||X==null||a.IsEmpty||b.IsEmpty) return double.NaN;
            if(System.ReferenceDomains!=null&&!System.ReferenceDomains.SameDomain(a,b)) return double.NaN;
            return LocalPotential(a)-LocalPotential(b);
        }
        private double LocalPotential(NetId net)
        {
            double value;
            return System.TryLocalVoltage(X,net,out value)?value:double.NaN;
        }
    }

    public static class DcAnalysis
    {
        /// <summary>
        /// Solve the operating point. Diodes are passed through to Newton; a
        /// circuit with no diodes goes through the same iterations with an
        /// empty list and converges in one step, which is the correct
        /// behaviour of Newton on a linear system.
        /// </summary>
        public static OperatingPointResult OperatingPoint(
            CircuitGraph graph, IList<LabElement> elements, IList<DiodeElement> diodes,
            double[] initialGuess = null)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            var result = new OperatingPointResult();

            AssemblyFailure failure; string detail;
            MnaSystem sys = MnaAssembler.AssembleDc(elements, graph, out failure, out detail,diodes);
            if (sys == null)
            {
                result.FailureDetail = detail;
                return result;
            }
            result.System = sys;

            NewtonResult nr = NewtonSolver.Solve(sys, diodes, initialGuess);
            result.X = nr.X;
            result.Residual = nr.FinalResidual;
            result.Iterations = nr.Iterations;
            result.Ok = nr.Ok;
            if (!nr.Ok) result.FailureDetail = nr.FailureDetail;
            return result;
        }

        /// <summary>
        /// Sweep one voltage source and measure a net. Each step starts from
        /// the previous answer (continuation), which is what makes a diode
        /// sweep converge at every point instead of only near zero.
        ///
        /// A step that fails does NOT silently shorten the sweep: the point is
        /// recorded with Converged = false and the sweep stops, and the caller
        /// can see exactly which source value broke it.
        /// </summary>
        public static List<DcPoint> SweepVoltageSource(
            CircuitGraph graph, IList<LabElement> elements, IList<DiodeElement> diodes,
            ComponentInstanceId sourceOwner,
            double from, double to, int points, NetId measure)
        {
            if (points < 2) throw new ArgumentOutOfRangeException(nameof(points));
            if (!double.IsFinite(from)) throw new ArgumentOutOfRangeException(nameof(from));
            if (!double.IsFinite(to)) throw new ArgumentOutOfRangeException(nameof(to));
            var result = new List<DcPoint>(points);
            double[] guess = null;

            for (int i = 0; i < points; i++)
            {
                double fraction = i / (double)(points - 1);
                double value = from * (1.0 - fraction) + to * fraction;
                if (!double.IsFinite(value))
                    throw new ArgumentOutOfRangeException(nameof(to), "The sweep generated a non-finite source value.");

                // Replace the source value for this step only.
                var step = new List<LabElement>(elements.Count);
                bool found = false;
                for (int e = 0; e < elements.Count; e++)
                {
                    LabElement el = elements[e];
                    if (el == null) { step.Add(null); continue; }
                    if (el.Owner.Equals(sourceOwner) && el.Kind == ElementKind.VoltageSource)
                    {
                        found = true;
                        step.Add(new LabElement(el.Owner, el.Kind, el.NetA, el.NetB, el.Primary,
                            el.Source.WithExactValue(value, el.Source.Provenance), el.SeriesResistance));
                    }
                    else step.Add(el);
                }
                if (!found)
                    throw new ArgumentException(
                        "no voltage source '" + sourceOwner + "' to sweep", nameof(sourceOwner));

                OperatingPointResult op = OperatingPoint(graph, step, diodes, guess);
                result.Add(new DcPoint
                {
                    SourceValue = value,
                    MeasuredVolts = op.Ok ? op.VoltsAt(measure) : double.NaN,
                    Converged = op.Ok,
                    Residual = op.Residual
                });
                if (!op.Ok) break;
                guess = op.X;
            }
            return result;
        }
    }
}
