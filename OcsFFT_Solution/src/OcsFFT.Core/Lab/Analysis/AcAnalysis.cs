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
        /// <summary>Complex response v(NetA) − v(NetB) in volts.
        /// Legacy null excitation uses 1 V on every voltage source.</summary>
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
        public CircuitReferenceDomains ReferenceDomains;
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
                                        out AssemblyFailure failure, out string detail, IReadOnlyDictionary<ComponentInstanceId,AcExcitation> excitations=null)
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
            var structure = BuildStructure(elements, graph, excitations, out failure, out detail);
            if (structure == null) return null;
            var sys = AllocateSystem(structure);
            StampSystem(sys, structure, elements, frequencyHz, excitations);
            return sys;
        }

        /// <summary>
        /// Everything <see cref="Assemble"/> does that does not depend on the
        /// frequency: drive validation, the ground/datum scan, node
        /// numbering, branch collection and the row labels. A sweep builds
        /// this ONCE — the topology of a circuit does not change while the
        /// frequency does (H-07).
        /// </summary>
        private sealed class AcStructure
        {
            public CircuitReferenceDomains ReferenceDomains;
            public Dictionary<NetId, int> Index;
            public List<NetId> NodeNets;
            public List<LabElement> Branches;
            public Dictionary<LabElement, int> BranchIndices;
            public int NodeCount;
            public int Order;
            public string[] RowLabels;
            public NetId[] RowNet;
        }

        private static AcStructure BuildStructure(IList<LabElement> elements, CircuitGraph graph,
            IReadOnlyDictionary<ComponentInstanceId,AcExcitation> excitations,
            out AssemblyFailure failure, out string detail)
        {
            failure = AssemblyFailure.None;
            detail = "";
            if (elements == null) throw new ArgumentNullException(nameof(elements));
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            if(excitations!=null && excitations.Count>0)
            {
                var independentSources = new HashSet<ComponentInstanceId>();
                foreach (var e in elements)
                    if (e != null && (e.Kind == ElementKind.VoltageSource || e.Kind == ElementKind.CurrentSource))
                        independentSources.Add(e.Owner);
                // Enumerate drives in their original order: an unknown owner
                // must still be refused before validating that owner's value.
                foreach(var pair in excitations)
                {
                    if(!independentSources.Contains(pair.Key))
                        throw new ArgumentException("AC excitation names no independent source: "+pair.Key);
                    pair.Value.Validate();
                }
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
            CircuitReferenceDomains domains=null;
            if(graph.IndependentIslandDatums)
            {
                try { domains=CircuitReferenceDomains.Create(graph,elements,null); }
                catch(ArgumentException ex) { failure=AssemblyFailure.ConflictingReferences; detail=ex.Message; return null; }
                index.Clear(); foreach(var datum in domains.Datums) index.Add(datum,-1);
            }

            var branches = new List<LabElement>();
            // LabElement has reference identity. Keep the first row for a
            // repeated instance, exactly as List.IndexOf did; owner identity
            // is not sufficient because different branch instances can share it.
            var branchIndices = new Dictionary<LabElement, int>();
            for (int i = 0; i < elements.Count; i++)
            {
                LabElement e = elements[i];
                if (e == null) continue;
                if (e.Kind == ElementKind.VoltageSource || e.Kind == ElementKind.Inductor)
                {
                    if (!branchIndices.ContainsKey(e))
                        branchIndices.Add(e, branches.Count);
                    branches.Add(e);
                }
                Touch(e.NetA, index, nodeNets, graph);
                Touch(e.NetB, index, nodeNets, graph);
            }

            int n = nodeNets.Count + branches.Count;
            var structure = new AcStructure
            {
                ReferenceDomains=domains,
                Index=index,
                NodeNets=nodeNets,
                Branches=branches,
                BranchIndices=branchIndices,
                NodeCount=nodeNets.Count,
                Order=n,
                RowLabels=new string[n],
                RowNet=new NetId[n]
            };
            for (int i = 0; i < nodeNets.Count; i++)
            {
                structure.RowLabels[i] = "node:" + nodeNets[i];
                structure.RowNet[i] = nodeNets[i];
            }
            for (int i = 0; i < branches.Count; i++)
                structure.RowLabels[nodeNets.Count + i] = "branch:" + branches[i].Owner;
            return structure;
        }

        private static AcSystem AllocateSystem(AcStructure structure)
        {
            return new AcSystem
            {
                ReferenceDomains=structure.ReferenceDomains,
                Order = structure.Order,
                Real = new double[structure.Order * structure.Order],
                Imaginary = new double[structure.Order * structure.Order],
                BReal = new double[structure.Order],
                BImaginary = new double[structure.Order],
                NodeRows = structure.NodeCount,
                RowLabels = structure.RowLabels,
                RowNet = structure.RowNet
            };
        }

        /// <summary>
        /// Stamp every frequency-dependent entry of an existing system. The
        /// per-frequency checks inside (model validity, source range) stay
        /// here because they answer a question about THIS frequency; the
        /// stamps themselves are the same arithmetic Assemble has always
        /// done, in the same order, so a swept point stays bit-identical to
        /// the corresponding single-point assembly.
        /// </summary>
        private static void StampSystem(AcSystem sys, AcStructure structure, IList<LabElement> elements,
            double frequencyHz, IReadOnlyDictionary<ComponentInstanceId,AcExcitation> excitations)
        {
            Array.Clear(sys.Real, 0, sys.Real.Length);
            Array.Clear(sys.Imaginary, 0, sys.Imaginary.Length);
            Array.Clear(sys.BReal, 0, sys.BReal.Length);
            Array.Clear(sys.BImaginary, 0, sys.BImaginary.Length);
            var index = structure.Index;
            var nodeNets = structure.NodeNets;
            var branchIndices = structure.BranchIndices;
            double w = 2.0 * Math.PI * frequencyHz;

            for (int i = 0; i < elements.Count; i++)
            {
                LabElement e = elements[i];
                if (e == null) continue;

                if(e.RequiredStorageLaw!=null)
                    throw new InvalidOperationException("AC requires a solved-bias depletion tangent, not its nominal Cj0: "+e.Owner);
                if(e.SeriesResistance!=null)
                {
                    var p=e.SeriesResistance;
                    if((p.Validity!=null&&!p.Validity.Contains(p.Typ))||(p.FrequencyValidity!=null&&!p.FrequencyValidity.Contains(frequencyHz)))
                        throw new InvalidOperationException("AC source series resistance outside declared validity: "+e.Owner);
                }
                switch (e.Kind)
                {
                    case ElementKind.Resistor:
                        e.CheckRange(frequencyHz);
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
                        int br = nodeNets.Count + branchIndices[e];
                        e.CheckRange(frequencyHz);
                        // Branch equation: vA − vB − jωL·i = 0
                        AcBranch(sys, index, e.NetA, e.NetB, br, 0.0, w * e.Primary.Typ);
                        break;
                    }

                    case ElementKind.VoltageSource:
                    {
                        int br = nodeNets.Count + branchIndices[e];
                        // Null excitation retains historical unit-voltage drives.
                        // An explicit map is independent of the configured DC value.
                        double rs=e.SeriesResistance?.Typ??0;
                        AcBranch(sys, index, e.NetA, e.NetB, br, rs, 0.0);
                        AcExcitation drive;
                        if(excitations==null) drive=new AcExcitation(1,0);
                        else if(!excitations.TryGetValue(e.Owner,out drive)) drive=new AcExcitation(0,0);
                        sys.BReal[br] = drive.Real;
                        sys.BImaginary[br] = drive.Imaginary;
                        break;
                    }

                    case ElementKind.CurrentSource:
                    {
                        if(excitations==null&&e.Source.Typ!=0) throw new InvalidOperationException("current-source AC drive requires explicit excitations; element '"+e.Owner+"'");
                        AcExcitation drive;
                        if(excitations==null||!excitations.TryGetValue(e.Owner,out drive)) drive=new AcExcitation(0,0);
                        int ar=index[e.NetA],br=index[e.NetB];
                        if(ar>=0) { sys.BReal[ar]-=drive.Real; sys.BImaginary[ar]-=drive.Imaginary; }
                        if(br>=0) { sys.BReal[br]+=drive.Real; sys.BImaginary[br]+=drive.Imaginary; }
                        break;
                    }
                }
            }
            MagneticWinding.StampAc(elements,sys,frequencyHz);
            PinCarrierBinding.StampAc(elements,sys,frequencyHz);
        }

        /// <summary>
        /// One reused factorisation for a whole sweep: the embedded real
        /// matrix changes with frequency, so it must be refactorised at every
        /// point, but nothing about the solver has to be re-allocated or
        /// re-labelled to do it. Solve() mirrors <see cref="SolveComplex"/>
        /// entry for entry — same checks, same messages, same order — so a
        /// swept point and the corresponding single point cannot disagree.
        /// </summary>
        private sealed class SweepSolver
        {
            private readonly DenseLu _lu;
            private readonly double[] _b;

            public SweepSolver(AcStructure structure)
            {
                int n = structure.Order;
                int m = 2 * n;
                _lu = new DenseLu(m);
                _b = new double[m];
                var rowLabels = new string[m];
                for (int i = 0; i < n; i++)
                {
                    string label = structure.RowLabels != null && i < structure.RowLabels.Length
                        && !string.IsNullOrEmpty(structure.RowLabels[i])
                        ? structure.RowLabels[i] : "row " + i;
                    rowLabels[i] = "real " + label;
                    rowLabels[i + n] = "imaginary " + label;
                }
                _lu.RowLabels = rowLabels;
            }

            public void Solve(AcSystem sys, out double[] xr, out double[] xi)
            {
                int n = sys.Order;
                Array.Copy(sys.BReal, 0, _b, 0, n);
                Array.Copy(sys.BImaginary, 0, _b, n, n);
                _lu.SetComplexBlockMatrix(sys.Real, sys.Imaginary);
                _lu.Factor();
                double[] x = _lu.Solve(_b);
                foreach(double value in x) if(!double.IsFinite(value)) throw new InvalidOperationException("Nonfinite AC response refused.");
                xr = new double[n];
                xi = new double[n];
                for (int i = 0; i < n; i++) { xr[i] = x[i]; xi[i] = x[i + n]; }
            }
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
            NetId measureA, NetId measureB, out AssemblyFailure failure, out string detail, IReadOnlyDictionary<ComponentInstanceId,AcExcitation> excitations=null)
        {
            AcRepeatedRightHandSides unused = null;
            return AtFrequencyCore(elements, graph, frequencyHz, measureA, measureB,
                out failure, out detail, excitations, false, ref unused);
        }
        internal static AcPoint? AtFrequencyRepeated(IList<LabElement> elements, CircuitGraph graph, double frequencyHz,
            NetId measureA, NetId measureB, out AssemblyFailure failure, out string detail,
            IReadOnlyDictionary<ComponentInstanceId,AcExcitation> excitations, ref AcRepeatedRightHandSides factors)
        {
            return AtFrequencyCore(elements, graph, frequencyHz, measureA, measureB,
                out failure, out detail, excitations, true, ref factors);
        }
        private static AcPoint? AtFrequencyCore(IList<LabElement> elements, CircuitGraph graph, double frequencyHz,
            NetId measureA, NetId measureB, out AssemblyFailure failure, out string detail,
            IReadOnlyDictionary<ComponentInstanceId,AcExcitation> excitations, bool reuse,
            ref AcRepeatedRightHandSides factors)
        {
            if (!(frequencyHz > 0.0) || double.IsInfinity(frequencyHz))
            {
                failure = AssemblyFailure.OutOfValidityRange;
                detail = "an AC response needs a frequency above 0 Hz; got "
                    + frequencyHz.ToString("G6", CultureInfo.InvariantCulture) + " Hz";
                return null;
            }

            ValidateMeasurement(graph,measureA,measureB);
            AcSystem sys = Assemble(elements, graph, frequencyHz, out failure, out detail,excitations);
            if (sys == null) return null;
            ValidateMeasurementRows(sys,graph,measureA,measureB);

            double[] xr, xi;
            try
            {
                if (reuse) AcRepeatedRightHandSides.Solve(sys, ref factors, out xr, out xi);
                else SolveComplex(sys, out xr, out xi);
            }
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
            out AssemblyFailure failure, out string detail, IReadOnlyDictionary<ComponentInstanceId,AcExcitation> excitations=null)
        {
            if(points<2||points>20001) throw new ArgumentOutOfRangeException(nameof(points),"AC sweep requires 2..20001 points.");
            var result = new List<AcPoint>(points);
            failure = AssemblyFailure.None;
            detail = "";
            if (!double.IsFinite(fStart)||!double.IsFinite(fStop)||!(fStart > 0.0) || !(fStop > fStart))
                throw new ArgumentException("AC sweep needs 0 < fStart < fStop");

            ValidateMeasurement(graph,measureA,measureB);
            double logStart=Math.Log(fStart),logStop=Math.Log(fStop);
            double f = fStart;
            // H-07: build the frequency-independent skeleton ONCE and stamp
            // every point into the same buffers with one reused DenseLu.
            // Order of observable operations per point is the one the
            // original per-point Assemble+SolveComplex had: frequency
            // refusal, drive validation, stamps, row validation, solver.
            AcStructure structure = null;
            AcSystem sys = null;
            SweepSolver solver = null;
            for (int i = 0; i < points; i++)
            {
                f=i==0?fStart:i==points-1?fStop:Math.Exp(logStart+(logStop-logStart)*i/(points-1));
                // Same refusal Assemble gives a non-positive frequency: the
                // log map can underflow a denormal fStart to 0.
                if (!(f > 0.0) || double.IsInfinity(f))
                {
                    failure = AssemblyFailure.OutOfValidityRange;
                    detail = "an AC point needs a positive frequency";
                    return null;
                }
                if (structure == null)
                {
                    structure = BuildStructure(elements, graph, excitations, out failure, out detail);
                    if (structure == null) return null;
                    sys = AllocateSystem(structure);
                }
                StampSystem(sys, structure, elements, f, excitations);
                ValidateMeasurementRows(sys,graph,measureA,measureB);
                if (solver == null) solver = new SweepSolver(structure);

                // Solve the complex system by embedding it in a real one of
                // twice the order: [Re −Im; Im Re][xr; xi] = [br; bi].
                double[] xr, xi;
                try { solver.Solve(sys, out xr, out xi); }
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
            }
            return result;
        }

        /// <summary>
        /// Solve (Ar + jAi)(xr + jxi) = (br + jbi) via the equivalent real
        /// system. Solved with the SAME DenseLu as everything else, so a
        /// singular circuit is reported the same way in AC as in DC.
        /// </summary>
        internal static void SolveComplex(AcSystem sys, out double[] xr, out double[] xi)
        {
            int n = sys.Order;
            int m = 2 * n;
            var b = new double[m];
            Array.Copy(sys.BReal, 0, b, 0, n);
            Array.Copy(sys.BImaginary, 0, b, n, n);
            var lu = new DenseLu(m);
            var rowLabels = new string[m];
            for (int i = 0; i < n; i++)
            {
                string label = sys.RowLabels != null && i < sys.RowLabels.Length
                    && !string.IsNullOrEmpty(sys.RowLabels[i])
                    ? sys.RowLabels[i] : "row " + i;
                rowLabels[i] = "real " + label;
                rowLabels[i + n] = "imaginary " + label;
            }
            lu.RowLabels = rowLabels;
            lu.SetComplexBlockMatrix(sys.Real, sys.Imaginary);
            lu.Factor();
            double[] x = lu.Solve(b);
            foreach(double value in x) if(!double.IsFinite(value)) throw new InvalidOperationException("Nonfinite AC response refused.");
            xr = new double[n];
            xi = new double[n];
            for (int i = 0; i < n; i++) { xr[i] = x[i]; xi[i] = x[i + n]; }
        }

        private static void ValidateMeasurementRows(AcSystem system,CircuitGraph graph,NetId a,NetId b)
        {
            if(system.ReferenceDomains!=null&&!system.ReferenceDomains.SameDomain(a,b))
                throw new ArgumentException("AC voltage across independently floating domains is undefined; connect a real measurement impedance or bond.");
            foreach(var net in new[]{a,b})
            {
                if(graph.Net(net).IsGround||(system.ReferenceDomains!=null&&system.ReferenceDomains.IsDatum(net))) continue;
                bool found=false; for(int i=0;i<system.NodeRows;i++) found|=system.RowNet[i]==net;
                if(!found) throw new ArgumentException("AC measured net has no stamped circuit connection: "+net);
            }
        }
        private static void ValidateMeasurement(CircuitGraph graph,NetId a,NetId b)
        {
            if(graph==null) throw new ArgumentNullException(nameof(graph));
            if(a.IsEmpty||b.IsEmpty||graph.Net(a)==null||graph.Net(b)==null)
                throw new ArgumentException("AC measurement terminals must name declared circuit nets.");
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
