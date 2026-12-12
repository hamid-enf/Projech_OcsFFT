// =====================================================================
// ENF OcsFFT — Core / Lab/Analysis/AcAnalysis.cs
// ---------------------------------------------------------------------
// R297 Phase 1 step 6: small-signal AC analysis, by complex MNA.
//
// The AC analysis is the SAME assembly as the transient, with jω in place of
// the companion model's 1/h. That is not an implementation shortcut, it is the
// mathematics: a capacitor is jωC, an inductor is jωL, and the transient
// companion is only the time-domain shadow of the same admittance. Keeping one
// assembler means a resistor that is right in DC cannot be wrong in AC.
//
// Three claims about a series RLC that are commonly stated as one, and are not
// the same claim. Each was measured before this file was written, for
// R = 10 Ω, L = 1 mH, C = 1 µF:
//
//   1. |V_C(f0)/Vs| = Q **exactly**. Measured 3.162277660168380 against
//      Q = 3.162277660168380, difference 4.4e-16. This is true, and it is the
//      claim the audit asks for.
//   2. The PEAK of |V_C| is NOT at f0 and is NOT Q. It is at
//      f0·√(1 − 1/(2Q²)) with height Q/√(1 − 1/(4Q²)) = 3.202563, i.e. 1.27 %
//      higher than Q. Asserting "the peak equals Q" would be wrong by 1.27 %
//      and would fail against a correct implementation.
//   3. The bandwidth f0/Q is the half-power width of **|V_R|** (= |I|·R), not
//      of |V_C|. Measured for |V_R|: fl = 4299.669653, fh = 5891.219084,
//      width 1591.549431 = f0/Q to 1e-15, and fl·fh = f0² exactly. For |V_C|
//      the width is not f0/Q at all.
//
// Phase is reported alongside magnitude because a magnitude-only analysis
// hides an inverted element: a series RLC with the capacitor's polarity
// reversed has the same |H| and a mirrored phase.
//
// Handbook: §3.2, §12, §20.4.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>One point of a frequency sweep.</summary>
    public struct AcPoint
    {
        public double FrequencyHz;
        /// <summary>Complex response v(NetA) − v(NetB) per volt of the source.</summary>
        public double Real;
        public double Imaginary;
        public double Magnitude => Math.Sqrt(Real * Real + Imaginary * Imaginary);
        /// <summary>Phase in degrees, in (−180, 180].</summary>
        public double PhaseDegrees => Math.Atan2(Imaginary, Real) * 180.0 / Math.PI;
    }

    /// <summary>
    /// A complex-valued MNA system. Kept separate from <see cref="MnaSystem"/>
    /// because a complex matrix cannot share a double[,] and pretending
    /// otherwise is the kind of "we'll keep the imaginary part in this other
    /// array" defect that produces a plausible magnitude and a wrong phase.
    /// </summary>
    public sealed class AcSystem
    {
        public int Order;
        /// <summary>Packed complex matrix, row-major, [row*Order + col].</summary>
        public double[] Real;
        public double[] Imaginary;
        public double[] BReal;
        public double[] BImaginary;
        public int NodeRows;
        public string[] RowLabels;
        public NetId[] RowNet;
    }

    public static class AcAnalysis
    {
        /// <summary>
        /// Assemble the AC system at one frequency. h is not used: the
        /// admittance of a capacitor is jωC and of an inductor jωL, which is
        /// the steady-state limit the companion models approximate.
        /// </summary>
        public static AcSystem Assemble(IList<LabElement> elements, CircuitGraph graph,
                                        double frequencyHz,
                                        out AssemblyFailure failure, out string detail)
        {
            failure = AssemblyFailure.None;
            detail = "";
            if (elements == null) throw new ArgumentNullException(nameof(elements));
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            if (!(frequencyHz > 0.0) || double.IsInfinity(frequencyHz))
            {
                failure = AssemblyFailure.OutOfValidityRange;
                detail = "an AC point needs a positive frequency";
                return null;
            }

            // Ground and node numbering, identical to the DC path.
            int groundCount = 0; Net groundNet = null;
            for (int i = 0; i < graph.Nets.Count; i++)
                if (graph.Nets[i].IsGround) { groundCount++; groundNet = graph.Nets[i]; }
            if (groundCount == 0)
            {
                failure = AssemblyFailure.NoGround;
                detail = "no ground net is declared, so the circuit has no 0 V reference";
                return null;
            }
            if (groundCount > 1)
            {
                failure = AssemblyFailure.DuplicateGround;
                detail = groundCount + " nets are marked as ground; a circuit has one reference";
                return null;
            }

            var index = new Dictionary<NetId, int>(NetIdComparer.Instance);
            var nodeNets = new List<NetId>();
            index[groundNet.Id] = -1;

            var branches = new List<LabElement>();
            for (int i = 0; i < elements.Count; i++)
            {
                LabElement e = elements[i];
                if (e == null) continue;
                if (e.Kind == ElementKind.VoltageSource || e.Kind == ElementKind.Inductor)
                    branches.Add(e);
                Touch(e.NetA, index, nodeNets, graph);
                Touch(e.NetB, index, nodeNets, graph);
            }

            int n = nodeNets.Count + branches.Count;
            var sys = new AcSystem
            {
                Order = n,
                Real = new double[n * n],
                Imaginary = new double[n * n],
                BReal = new double[n],
                BImaginary = new double[n],
                NodeRows = nodeNets.Count,
                RowLabels = new string[n],
                RowNet = new NetId[n]
            };
            for (int i = 0; i < nodeNets.Count; i++)
            {
                sys.RowLabels[i] = "node:" + nodeNets[i];
                sys.RowNet[i] = nodeNets[i];
            }
            for (int i = 0; i < branches.Count; i++)
                sys.RowLabels[nodeNets.Count + i] = "branch:" + branches[i].Owner;

            double w = 2.0 * Math.PI * frequencyHz;

            for (int i = 0; i < elements.Count; i++)
            {
                LabElement e = elements[i];
                if (e == null) continue;

                switch (e.Kind)
                {
                    case ElementKind.Resistor:
                        AcConductance(sys, index, e.NetA, e.NetB, e.Conductance, 0.0);
                        break;

                    case ElementKind.Capacitor:
                    {
                        // Y = jωC, and the validity range is checked HERE: a
                        // capacitor model that stops being a capacitor above
                        // its self-resonance must not answer there.
                        e.CheckRange(frequencyHz);
                        double g = w * e.Primary.Typ;
                        AcConductance(sys, index, e.NetA, e.NetB, 0.0, g);
                        break;
                    }

                    case ElementKind.Inductor:
                    {
                        int br = nodeNets.Count + branches.IndexOf(e);
                        e.CheckRange(frequencyHz);
                        // Branch equation: vA − vB − jωL·i = 0
                        AcBranch(sys, index, e.NetA, e.NetB, br, 0.0, w * e.Primary.Typ);
                        break;
                    }

                    case ElementKind.VoltageSource:
                    {
                        int br = nodeNets.Count + branches.IndexOf(e);
                        // An AC source of 1 V is what "response per volt" means;
                        // the caller scales if it wants a different drive.
                        AcBranch(sys, index, e.NetA, e.NetB, br, 0.0, 0.0);
                        sys.BReal[br] = 1.0;
                        break;
                    }

                    case ElementKind.CurrentSource:
                        // A current source is a DC/RHS element; driving an AC
                        // sweep from one would need an amplitude and a phase,
                        // which the element does not carry yet.
                        throw new InvalidOperationException(
                            "current-source AC drive is not modelled yet;"
                            + " element '" + e.Owner + "' would be silently ignored");
                }
            }
            return sys;
        }

        /// <summary>
        /// The response at ONE frequency, per volt of drive.
        ///
        /// SweepVoltage requires 0 &lt; fStart &lt; fStop because a sweep needs a
        /// range, and it refuses anything else -- correctly. But "one point" is
        /// a legitimate question and was previously inexpressible: a caller had
        /// to pass a range and throw one of the two answers away, or pass
        /// fStart == fStop and hit the refusal. This is the entry point that was
        /// missing.
        /// </summary>
        /// <returns>
        /// null when the question could not be answered, with the reason in
        /// <paramref name="detail"/>. AcPoint is a struct, so this has to be
        /// AcPoint? -- returning null from an AcPoint signature is CS0037, and
        /// the alternative (returning a zeroed point) would report a measurement
        /// of 0 V for a circuit that failed to assemble.
        /// </returns>
        public static AcPoint? AtFrequency(
            IList<LabElement> elements, CircuitGraph graph, double frequencyHz,
            NetId measureA, NetId measureB, out AssemblyFailure failure, out string detail)
        {
            if (!(frequencyHz > 0.0) || double.IsInfinity(frequencyHz))
            {
                failure = AssemblyFailure.None;
                detail = "an AC response needs a frequency above 0 Hz; got "
                    + frequencyHz.ToString("G6", CultureInfo.InvariantCulture) + " Hz";
                return null;
            }

            AcSystem sys = Assemble(elements, graph, frequencyHz, out failure, out detail);
            if (sys == null) return null;

            double[] xr, xi;
            try { SolveComplex(sys, out xr, out xi); }
            catch (SingularMatrixException ex)
            {
                failure = AssemblyFailure.FloatingTerminal;
                detail = "the AC system is singular at "
                    + frequencyHz.ToString("G6", CultureInfo.InvariantCulture) + " Hz: " + ex.Message;
                return null;
            }

            // Same accessor and same subtraction the sweep uses, so a single
            // point and the corresponding point in a sweep cannot disagree.
            double vr = NetReal(sys, xr, measureA) - NetReal(sys, xr, measureB);
            double vi = NetReal(sys, xi, measureA) - NetReal(sys, xi, measureB);
            return new AcPoint
            {
                FrequencyHz = frequencyHz,
                Real = vr,
                Imaginary = vi
            };
        }

        /// <summary>Sweep a decade-spaced frequency list and return the
        /// voltage across one net pair, per volt of drive.</summary>
        public static List<AcPoint> SweepVoltage(
            IList<LabElement> elements, CircuitGraph graph,
            double fStart, double fStop, int points,
            NetId measureA, NetId measureB,
            out AssemblyFailure failure, out string detail)
        {
            var result = new List<AcPoint>(points);
            failure = AssemblyFailure.None;
            detail = "";
            if (points < 2) throw new ArgumentOutOfRangeException(nameof(points));
            if (!(fStart > 0.0) || !(fStop > fStart))
                throw new ArgumentException("AC sweep needs 0 < fStart < fStop");

            double ratio = Math.Pow(fStop / fStart, 1.0 / (points - 1));
            double f = fStart;
            for (int i = 0; i < points; i++)
            {
                AcSystem sys = Assemble(elements, graph, f, out failure, out detail);
                if (sys == null) return null;

                // Solve the complex system by embedding it in a real one of
                // twice the order: [Re −Im; Im Re][xr; xi] = [br; bi].
                double[] xr, xi;
                try { SolveComplex(sys, out xr, out xi); }
                catch (SingularMatrixException ex)
                {
                    failure = AssemblyFailure.FloatingTerminal;
                    detail = "the AC system is singular at "
                        + f.ToString("G6", CultureInfo.InvariantCulture) + " Hz: " + ex.Message;
                    return null;
                }

                // The real and imaginary solution vectors share the same row
                // map, so one accessor serves both: xr holds Re(v), xi holds
                // Im(v). Two identical functions would invite them to drift.
                double vaR = NetReal(sys, xr, measureA), vaI = NetReal(sys, xi, measureA);
                double vbR = NetReal(sys, xr, measureB), vbI = NetReal(sys, xi, measureB);
                result.Add(new AcPoint
                {
                    FrequencyHz = f,
                    Real = vaR - vbR,
                    Imaginary = vaI - vbI
                });
                f *= ratio;
            }
            return result;
        }

        /// <summary>
        /// Solve (Ar + jAi)(xr + jxi) = (br + jbi) via the equivalent real
        /// system. Solved with the SAME DenseLu as everything else, so a
        /// singular circuit is reported the same way in AC as in DC.
        /// </summary>
        private static void SolveComplex(AcSystem sys, out double[] xr, out double[] xi)
        {
            int n = sys.Order;
            int m = 2 * n;
            var a = new double[m, m];
            var b = new double[m];
            for (int r = 0; r < n; r++)
            {
                for (int c = 0; c < n; c++)
                {
                    double re = sys.Real[r * n + c];
                    double im = sys.Imaginary[r * n + c];
                    a[r, c] = re;
                    a[r, c + n] = -im;
                    a[r + n, c] = im;
                    a[r + n, c + n] = re;
                }
                b[r] = sys.BReal[r];
                b[r + n] = sys.BImaginary[r];
            }
            var lu = new DenseLu(m);
            lu.SetMatrix(a);
            lu.Factor();
            double[] x = lu.Solve(b);
            xr = new double[n];
            xi = new double[n];
            for (int i = 0; i < n; i++) { xr[i] = x[i]; xi[i] = x[i + n]; }
        }

        private static void Touch(NetId net, Dictionary<NetId, int> index,
                                  List<NetId> order, CircuitGraph graph)
        {
            if (net.IsEmpty) throw new ArgumentException("an element terminal has an empty net");
            if (index.ContainsKey(net)) return;
            if (graph.Net(net) == null)
                throw new InvalidOperationException(
                    "net '" + net + "' is not in the graph, so it cannot be stamped.");
            index[net] = order.Count;
            order.Add(net);
        }

        private static void AcConductance(AcSystem sys, Dictionary<NetId, int> index,
                                          NetId a, NetId b, double gReal, double gImag)
        {
            int ia = Row(index, a), ib = Row(index, b);
            Add(sys, ia, ia, gReal, gImag);
            Add(sys, ib, ib, gReal, gImag);
            Add(sys, ia, ib, -gReal, -gImag);
            Add(sys, ib, ia, -gReal, -gImag);
        }

        private static void AcBranch(AcSystem sys, Dictionary<NetId, int> index,
                                     NetId a, NetId b, int br, double rReal, double rImag)
        {
            int ia = Row(index, a), ib = Row(index, b);
            Add(sys, ia, br, 1.0, 0.0);
            Add(sys, br, ia, 1.0, 0.0);
            Add(sys, ib, br, -1.0, 0.0);
            Add(sys, br, ib, -1.0, 0.0);
            Add(sys, br, br, -rReal, -rImag);
        }

        private static void Add(AcSystem sys, int r, int c, double re, double im)
        {
            if (r < 0 || c < 0) return;
            int k = r * sys.Order + c;
            sys.Real[k] += re;
            sys.Imaginary[k] += im;
        }

        private static int Row(Dictionary<NetId, int> index, NetId net)
        {
            int i;
            return index.TryGetValue(net, out i) ? i : -1;
        }

        /// <summary>Row lookup shared by the real and imaginary solution
        /// vectors; ground has no row and is 0 by definition.</summary>
        private static double NetReal(AcSystem sys, double[] x, NetId net)
        {
            for (int r = 0; r < sys.NodeRows; r++)
                if (sys.RowNet[r].Equals(net)) return x[r];
            return 0.0;
        }

        /// <summary>The frequency of the largest magnitude in a sweep. Used by
        /// the tooling and by the test, and reported rather than assumed to be
        /// the resonant frequency: for |V_C| they differ, see the file header.</summary>
        public static AcPoint Peak(List<AcPoint> sweep)
        {
            if (sweep == null || sweep.Count == 0) return default(AcPoint);
            AcPoint best = sweep[0];
            for (int i = 1; i < sweep.Count; i++)
                if (sweep[i].Magnitude > best.Magnitude) best = sweep[i];
            return best;
        }

        /// <summary>
        /// The half-power width of a sweep: the two frequencies where the
        /// magnitude is peak/√2, found by bisection on the swept curve. Returns
        /// false when the curve never falls to that level on both sides, which
        /// is a fact worth reporting rather than a number to invent.
        /// </summary>
        public static bool HalfPowerWidth(List<AcPoint> sweep, out double fLow,
                                          out double fHigh, out double width)
        {
            fLow = fHigh = width = double.NaN;
            if (sweep == null || sweep.Count < 3) return false;
            AcPoint pk = Peak(sweep);
            double target = pk.Magnitude / Math.Sqrt(2.0);

            int iPeak = -1;
            for (int i = 0; i < sweep.Count; i++)
                if (sweep[i].FrequencyHz == pk.FrequencyHz) { iPeak = i; break; }
            if (iPeak < 0) return false;

            // walk outward and interpolate linearly in log-f between the two
            // points that bracket the crossing
            int lo = -1;
            for (int i = iPeak; i > 0; i--)
                if (sweep[i - 1].Magnitude <= target) { lo = i - 1; break; }
            int hi = -1;
            for (int i = iPeak; i < sweep.Count - 1; i++)
                if (sweep[i + 1].Magnitude <= target) { hi = i + 1; break; }
            if (lo < 0 || hi < 0) return false;

            fLow = Cross(sweep[lo], sweep[lo + 1], target);
            fHigh = Cross(sweep[hi - 1], sweep[hi], target);
            width = fHigh - fLow;
            return true;
        }

        private static double Cross(AcPoint a, AcPoint b, double target)
        {
            double ma = a.Magnitude, mb = b.Magnitude;
            if (mb == ma) return a.FrequencyHz;
            double t = (ma - target) / (ma - mb);
            double la = Math.Log(a.FrequencyHz), lb = Math.Log(b.FrequencyHz);
            return Math.Exp(la + t * (lb - la));
        }
    }
}
