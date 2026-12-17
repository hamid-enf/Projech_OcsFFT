// =====================================================================
// ENF OcsFFT — Core / Lab/Solver/MnaAssembler.cs
// ---------------------------------------------------------------------
// R297 Phase 1 step 4: Modified Nodal Analysis.
//
// MNA in one paragraph, so the code can be checked against it. Every net gets
// a voltage unknown except ground (node 0, fixed at 0 V). KCL at each such
// node says the currents leaving sum to zero. Conductances stamp into the
// node matrix directly. Voltage sources and inductors carry a CURRENT
// unknown: their equation (vA − vB = value, or vA − vB − R·i = 0) becomes one
// extra row, and the unknown becomes one extra column. That is the whole
// difference between MNA and nodal analysis.
//
// What this deliberately does NOT do, and why it matters here:
//
//   * NO 1 MΩ "bigG" standing in for a voltage source. That trick exists in
//     DspPhaseT2StandardEngine and it makes a stiff source leak current that a
//     real source would not, which shows up as a wrong answer on a divider
//     with a realistic load. A voltage source here has a branch current.
//   * NO absolute tolerance on conductance. R = 0 is an ideal short and is
//     stamped as a very large conductance with the value REPORTED, because a
//     finite substitute that nobody is told about is a lie with a timeout.
//   * NO silent extrapolation. Every dependent element is asked whether the
//     operating frequency is inside its declared validity range first.
//
// Dimension: nets − 1 (ground excluded) + voltage sources + inductors.
//
// Handbook: §3.2, §12, §20.4, §28.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Why an assembly was refused. Separate from a string so a
    /// caller can react without parsing English.</summary>
    public enum AssemblyFailure
    {
        None = 0,
        NoGround = 1,
        FloatingTerminal = 2,
        OutOfValidityRange = 3,
        DuplicateGround = 4,
        ConflictingReferences = 5
    }

    /// <summary>The assembled system: A, its right-hand side, and the mapping
    /// from every matrix row back to the object that owns it.</summary>
    public sealed class MnaSystem
    {
        public CircuitReferenceDomains ReferenceDomains;
        /// <summary>The declared primary numerical reference, including legacy
        /// single-domain assembly. A missing row is not itself proof of ground.</summary>
        public NetId ReferenceNet;
        public double[,] A;
        public double[] B;
        /// <summary>Row i is the KCL equation at this net, or a branch named
        /// after its element. Used by every error message downstream.</summary>
        public string[] RowLabels;
        /// <summary>For each row, the net whose voltage it solves for, or
        /// empty for a branch row.</summary>
        public NetId[] RowNet;
        public int NodeRows;
        public int BranchRows;
        /// <summary>True when an ideal short was stamped; the UI must say so.</summary>
        public bool ContainsIdealShort;

        /// <summary>The capacitor history current Ieq this assembly applied, per
        /// capacitor. Recorded rather than recomputed: a caller that re-derives
        /// it can disagree with the matrix, and then the energy ledger silently
        /// measures the caller's formula instead of the solver's.</summary>
        public Dictionary<ComponentInstanceId, double> CapacitorIeq =
            new Dictionary<ComponentInstanceId, double>();

        /// <summary>The companion conductance Geq applied, per capacitor.</summary>
        public Dictionary<ComponentInstanceId, double> CapacitorGeq =
            new Dictionary<ComponentInstanceId, double>();

        /// <summary>Read a local numerical potential only from an actual
        /// node row or declared datum. Unknown/unused nets are never ground.</summary>
        internal bool TryLocalVoltage(double[] solution,NetId net,out double volts)
        {
            volts=double.NaN;
            if(net.IsEmpty||solution==null||RowNet==null||NodeRows<0
                ||NodeRows>RowNet.Length||NodeRows>solution.Length) return false;
            for(int row=0;row<NodeRows;row++) if(RowNet[row]==net)
            {
                if(!double.IsFinite(solution[row])) return false;
                volts=solution[row];
                return true;
            }
            bool datum=ReferenceDomains!=null?ReferenceDomains.IsDatum(net):!ReferenceNet.IsEmpty&&ReferenceNet==net;
            if(!datum) return false;
            volts=0;
            return true;
        }

        public int Order => A.GetLength(0);

        public string DescribeRow(int row)
            => row >= 0 && row < RowLabels.Length ? RowLabels[row] : "row " + row;
    }

    /// <summary>
    /// Builds the MNA system from a set of elements. Stateless and reusable:
    /// assembly is a pure function of the element list.
    /// </summary>
    public static class MnaAssembler
    {
        /// <summary>
        /// Assemble the DC system (no capacitors or inductors in the dynamic
        /// sense). Capacitors are OPEN at DC, inductors are SHORTS; the caller
        /// that wants a transient uses AssembleTransient with a time step.
        ///
        /// This split is not cosmetic. An operating-point analysis with a
        /// capacitor modelled as a resistor is the classic way a circuit
        /// "converges" to a point it never reaches.
        /// </summary>
        public static MnaSystem AssembleDc(IList<LabElement> elements, CircuitGraph graph,
                                           out AssemblyFailure failure, out string detail,IList<DiodeElement> diodes=null)
        {
            return Assemble(elements, graph, 0.0, IntegrationMethod.BackwardEuler,
                            transient: false, null, null, out failure, out detail,diodes:diodes);
        }

        /// <summary>Explicit DC current branches for nonlinear magnetic bias;
        /// legacy AssembleDc retains its finite-short convention.</summary>
        public static MnaSystem AssembleDcWithInductorBranches(IList<LabElement> elements,CircuitGraph graph,out AssemblyFailure failure,out string detail,IList<DiodeElement> diodes=null)
        { return Assemble(elements,graph,0,IntegrationMethod.BackwardEuler,false,null,null,out failure,out detail,true,diodes); }

        /// <summary>
        /// Assemble one transient step. h is the timestep in seconds and the
        /// companion values come from the previous step's terminal voltages
        /// and element currents, which the caller owns (the solver's STATE, not
        /// here — a matrix that remembers is a matrix that lies).
        /// </summary>
        public static MnaSystem AssembleTransient(
            IList<LabElement> elements, CircuitGraph graph,
            double h, IntegrationMethod method,
            IReadOnlyDictionary<ComponentInstanceId, double> voltageAcross,
            IReadOnlyDictionary<ComponentInstanceId, double> currentThrough,
            out AssemblyFailure failure, out string detail,IList<DiodeElement> diodes=null)
        {
            if (!(h > 0.0))
            {
                failure = AssemblyFailure.FloatingTerminal;
                detail = "a transient step needs a positive timestep; got "
                    + h.ToString("G6", CultureInfo.InvariantCulture) + " s";
                return null;
            }
            return Assemble(elements, graph, h, method, transient: true,
                            voltageAcross, currentThrough, out failure, out detail,diodes:diodes);
        }

        private static MnaSystem Assemble(
            IList<LabElement> elements, CircuitGraph graph, double h,
            IntegrationMethod method, bool transient,
            IReadOnlyDictionary<ComponentInstanceId, double> voltageAcross,
            IReadOnlyDictionary<ComponentInstanceId, double> currentThrough,
            out AssemblyFailure failure, out string detail,bool exactInductorBranches=false,IList<DiodeElement> diodes=null)
        {
            failure = AssemblyFailure.None;
            detail = "";

            if (elements == null) throw new ArgumentNullException(nameof(elements));
            if (graph == null) throw new ArgumentNullException(nameof(graph));

            // Model value ranges are independent of frequency. DC assembly
            // has no sweep frequency, so ask CheckRange(0): frequency-band
            // checks deliberately treat zero as DC, while each parameter's
            // declared VALUE validity is still enforced. Keep the assembler's
            // typed-failure contract: an invalid model is not an escaping UI exception.
            if (!transient)
            {
                for (int i = 0; i < elements.Count; i++)
                {
                    if (elements[i] == null) continue;
                    try { elements[i].CheckRange(0.0); }
                    catch (InvalidOperationException ex)
                    {
                        failure = AssemblyFailure.OutOfValidityRange;
                        detail = ex.Message;
                        return null;
                    }
                }
            }

            // ---- 1. ground, and the node numbering -------------------------
            // Exactly one ground. Zero grounds means no reference; more than
            // one means the user has marked two nets as ground and not joined
            // them, which is a wiring error, not a solver problem.
            PinCarrierBinding.ValidateInventory(elements,diodes);
            if(transient&&method!=IntegrationMethod.BackwardEuler) foreach(var element in elements)
                if(element?.PinCarrier!=null) throw new ArgumentException("PIN carrier integration supports BE only; TR state histories are not synthesized.");
            int groundCount = 0;
            Net groundNet = null;
            for (int i = 0; i < graph.Nets.Count; i++)
                if (graph.Nets[i].IsGround) { groundCount++; groundNet = graph.Nets[i]; }

            if (groundCount == 0)
            {
                failure = AssemblyFailure.NoGround;
                detail = "no ground net is declared, so the circuit has no 0 V "
                    + "reference and the node voltages are not defined. Mark one net as ground.";
                return null;
            }
            if (groundCount > 1)
            {
                failure = AssemblyFailure.DuplicateGround;
                detail = groundCount + " nets are marked as ground. A circuit has one "
                    + "reference; join them into one net or unmark all but one.";
                return null;
            }

            var nodeIndex = new Dictionary<NetId, int>(NetIdComparer.Instance);
            var nodeNets = new List<NetId>();
            // Ground is present but has no row; nodeIndex maps it to -1 so a
            // lookup cannot accidentally be treated as a real node.
            nodeIndex[groundNet.Id] = -1;
            CircuitReferenceDomains domains=null;
            if(graph.IndependentIslandDatums)
            {
                try { domains=CircuitReferenceDomains.Create(graph,elements,diodes); }
                catch(ArgumentException ex) { failure=AssemblyFailure.ConflictingReferences; detail=ex.Message; return null; }
                // Each disconnected network loses only its redundant common-
                // mode equation. There is no shunt, current sink or net merge.
                nodeIndex.Clear();
                foreach(var datum in domains.Datums) nodeIndex.Add(datum,-1);
            }

            var branches = new List<LabElement>();
            var branchPosition = new Dictionary<LabElement, int>();
            for (int i = 0; i < elements.Count; i++)
            {
                LabElement e = elements[i];
                if (e == null) continue;
                // Exact DC material-bias solves also allocate a real inductor
                // branch, avoiding subtraction of nearly equal common-mode
                // node voltages to recover a saturated winding's DC current.
                // The legacy finite-short mode remains the default.
                // The branch list MUST use the same condition as the stamping
                // switch. An inductor is a branch only during a transient; at
                // an operating point it is a short, stamped as a conductance,
                // and allocating a row for it would leave an all-zero row in
                // the matrix -- singular, for a reason that has nothing to do
                // with the circuit. R297: this mismatch was introduced by the
                // DC guard and is fixed here rather than by making the guard
                // stamp a dummy row.
                if (e.Kind == ElementKind.VoltageSource
                    || (e.Kind == ElementKind.Inductor && (transient||exactInductorBranches)))
                {
                    // Position lookup is O(1) and returns the first occurrence,
                    // exactly as List.IndexOf did, so the row layout is unchanged.
                    if (!branchPosition.ContainsKey(e)) branchPosition.Add(e, branches.Count);
                    branches.Add(e);
                }
                Touch(e.NetA, nodeIndex, nodeNets, graph);
                Touch(e.NetB, nodeIndex, nodeNets, graph);
            }

            if(diodes!=null) foreach(var diode in diodes) if(diode!=null)
            { Touch(diode.Anode,nodeIndex,nodeNets,graph); Touch(diode.Cathode,nodeIndex,nodeNets,graph); }

            // Node rows must have at least one element on them or KCL is 0 = 0
            // and the matrix is singular for a real reason worth naming.
            int n = nodeNets.Count + branches.Count;

            // ---- 2. allocate ------------------------------------------------
            var sys = new MnaSystem
            {
                ReferenceDomains=domains,
                ReferenceNet=groundNet.Id,
                A = new double[n, n],
                B = new double[n],
                RowLabels = new string[n],
                RowNet = new NetId[n],
                NodeRows = nodeNets.Count,
                BranchRows = branches.Count
            };
            for (int i = 0; i < nodeNets.Count; i++)
            {
                sys.RowLabels[i] = "node:" + nodeNets[i];
                sys.RowNet[i] = nodeNets[i];
            }
            for (int i = 0; i < branches.Count; i++)
            {
                sys.RowLabels[nodeNets.Count + i] = "branch:" + branches[i].Owner;
                sys.RowNet[nodeNets.Count + i] = default(NetId);
            }

            // ---- 3. stamps --------------------------------------------------
            for (int i = 0; i < elements.Count; i++)
            {
                LabElement e = elements[i];
                if (e == null) continue;

                switch (e.Kind)
                {
                    case ElementKind.Resistor:
                        StampConductance(sys, nodeIndex, e.NetA, e.NetB, e.Conductance);
                        if (e.Primary.Typ == 0.0) sys.ContainsIdealShort = true;
                        break;

                    case ElementKind.Capacitor:
                        if (!transient)
                        {
                            // Open at DC. Deliberately NOT a large resistor:
                            // that would let a DC operating point settle at a
                            // value the circuit never holds.
                            break;
                        }
                        double c = e.Primary.Typ;
                        if (!(c > 0.0))
                        {
                            failure = AssemblyFailure.FloatingTerminal;
                            detail = "capacitor '" + e.Owner + "' has C = "
                                + c.ToString("G6", CultureInfo.InvariantCulture)
                                + " F; the companion model needs a positive value.";
                            return null;
                        }
                        // The companion model, with the sign of the history
                        // term chosen so that KCL at NetA reads
                        //
                        //     Geq·v(n) − Ieq  =  current into the capacitor
                        //
                        // BE: Geq = C/h,   Ieq = Geq·v(t−h)
                        // TR: Geq = 2C/h, Ieq = Geq·v(t−h) + i(t−h)
                        //
                        // StampCurrent(a, b, i) subtracts i from row a, so the
                        // history term must be stamped with a MINUS sign. It was
                        // stamped with a plus, which made the node's equation
                        //
                        //     Geq·v(n) + Geq·v(t−h) = ...
                        //
                        // i.e. it added the old voltage instead of removing it.
                        // The visible effect was not a small error: the 1 µF /
                        // 1 ms RC step settled at 0.0032 V instead of 6.319 V,
                        // and the same inversion produced a NaN once the
                        // trapezoidal current history fed back into it (the
                        // series went +, −, +, − and diverged).
                        //
                        // Geq and Ieq are stored so the current can be
                        // reconstructed from the SAME numbers, rather than
                        // re-derived and silently disagreeing.
                        double geq = (method == IntegrationMethod.BackwardEuler)
                            ? c / h : 2.0 * c / h;
                        double vPrev = Lookup(voltageAcross, e.Owner);
                        double iPrev = Lookup(currentThrough, e.Owner);
                        double ieq = geq * vPrev;
                        if (method == IntegrationMethod.Trapezoidal) ieq += iPrev;
                        StampConductance(sys, nodeIndex, e.NetA, e.NetB, geq);
                        StampCurrent(sys, nodeIndex, e.NetA, e.NetB, -ieq);
                        sys.CapacitorGeq[e.Owner] = geq;
                        sys.CapacitorIeq[e.Owner] = ieq;
                        break;

                    case ElementKind.Inductor:
                    {
                        // R297: an inductor at an OPERATING POINT is a short,
                        // and that is what the method's own doc comment says.
                        // The companion branch below divides L by h, and h is
                        // EXACTLY ZERO for AssembleDc -- so before this guard
                        // existed the stamp was L/0 = +Infinity and the
                        // "short" behaved as an OPEN: a 3-node circuit put the
                        // node at the source voltage instead of at 0 V.
                        //
                        // The short is stamped the way a zero-ohm resistor is
                        // (1e12 S, and ContainsIdealShort so the caller can
                        // report that the answer rests on a limit). That is a
                        // large finite conductance, not an Infinity: Infinity
                        // poisons the LU elimination with Inf - Inf = NaN, and
                        // NaN passing a residual test is the silent-pass shape
                        // this whole audit exists to kill.
                        if (!transient)
                        {
                            if(exactInductorBranches)
                            {
                                int dcBranch=nodeNets.Count+BranchPosition(branchPosition,e);
                                StampBranch(sys,nodeIndex,e.NetA,e.NetB,dcBranch,0);
                                sys.ContainsIdealShort=true; break;
                            }
                            StampConductance(sys, nodeIndex, e.NetA, e.NetB,
                                IdealShort.Conductance);
                            sys.ContainsIdealShort = true;
                            break;
                        }
                        int br = nodeNets.Count + BranchPosition(branchPosition, e);
                        double l = e.Primary.Typ;
                        // BE: req = L/h, Veq = req·i(t)
                        // TR: req = 2L/h, Veq = req·i(t) + v(t)
                        double req = (method == IntegrationMethod.BackwardEuler)
                            ? l / h : 2.0 * l / h;
                        double ip = Lookup(currentThrough, e.Owner);
                        double vp = Lookup(voltageAcross, e.Owner);
                        double veq = req * ip;
                        if (method == IntegrationMethod.Trapezoidal) veq += vp;

                        // Equation: vA − vB − req·i = −veq
                        // i.e. vA − vB − req·i = −Veq  (Veq pushes the branch)
                        StampBranch(sys, nodeIndex, e.NetA, e.NetB, br, req);
                        sys.B[br] = -veq;
                        break;
                    }

                    case ElementKind.VoltageSource:
                    {
                        int br = nodeNets.Count + BranchPosition(branchPosition, e);
                        double value = e.Source.Typ;
                        double rs = e.SeriesResistance == null ? 0.0 : e.SeriesResistance.Typ;

                        // vA − vB − rs·i = value
                        StampBranch(sys, nodeIndex, e.NetA, e.NetB, br, rs);
                        sys.B[br] = value;
                        break;
                    }

                    case ElementKind.CurrentSource:
                    {
                        // Current flows from netB to netA INSIDE the source, so
                        // it leaves netA and enters netB: negative on A.
                        StampCurrent(sys, nodeIndex, e.NetA, e.NetB, e.Source.Typ);
                        break;
                    }
                }
            }

            MagneticWinding.StampTransient(elements,sys,transient?h:0,method,currentThrough);
            return sys;
        }

        private static double Lookup(IReadOnlyDictionary<ComponentInstanceId, double> d,
                                     ComponentInstanceId id)
        {
            if (d == null) return 0.0;
            double v;
            return d.TryGetValue(id, out v) ? v : 0.0;
        }

        private static void Touch(NetId net, Dictionary<NetId, int> index,
                                  List<NetId> order, CircuitGraph graph)
        {
            if (net.IsEmpty)
                throw new ArgumentException("an element terminal has an empty net");
            if (index.ContainsKey(net)) return;
            // A net that is not in the graph is a bug in the caller, and it is
            // worth refusing: silently numbering it would make the matrix
            // bigger than the circuit and the answer impossible to explain.
            if (graph.Net(net) == null)
                throw new InvalidOperationException(
                    "net '" + net + "' is not in the graph, so it cannot be stamped.");
            index[net] = order.Count;
            order.Add(net);
        }

        /// <summary>Stamp a conductance between two nets. The four-corner
        /// pattern is what makes the matrix symmetric: +g on both diagonals,
        /// −g on both off-diagonals. Getting a sign wrong here produces a
        /// circuit that behaves like a negative resistor.</summary>
        private static void StampConductance(MnaSystem sys, Dictionary<NetId, int> index,
                                             NetId a, NetId b, double g)
        {
            int ia = NodeRow(index, a), ib = NodeRow(index, b);
            if (ia >= 0) sys.A[ia, ia] += g;
            if (ib >= 0) sys.A[ib, ib] += g;
            if (ia >= 0 && ib >= 0) { sys.A[ia, ib] -= g; sys.A[ib, ia] -= g; }
        }

        /// <summary>Stamp a current source pushing current from b to a. It
        /// enters the right-hand side only: KCL has no unknown coefficient.</summary>
        private static void StampCurrent(MnaSystem sys, Dictionary<NetId, int> index,
                                         NetId a, NetId b, double i)
        {
            int ia = NodeRow(index, a), ib = NodeRow(index, b);
            if (ia >= 0) sys.B[ia] -= i;
            if (ib >= 0) sys.B[ib] += i;
        }

        /// <summary>
        /// Stamp a branch-current element (voltage source or inductor).
        ///
        /// Row br:  vA − vB − rs·i = rhs
        /// Columns: br in the KCL rows appears as +1 at a and −1 at b, which
        /// is the current leaving the node through the branch.
        ///
        /// The matrix stays symmetric here because rs is the same number in
        /// both places. With rs = 0 (an ideal source) the [br,br] entry is
        /// zero and symmetry still holds.
        /// </summary>
        private static void StampBranch(MnaSystem sys, Dictionary<NetId, int> index,
                                        NetId a, NetId b, int br, double rs)
        {
            int ia = NodeRow(index, a), ib = NodeRow(index, b);
            if (ia >= 0) { sys.A[ia, br] += 1.0; sys.A[br, ia] += 1.0; }
            if (ib >= 0) { sys.A[ib, br] -= 1.0; sys.A[br, ib] -= 1.0; }
            if (rs != 0.0) sys.A[br, br] -= rs;
        }

        private static int NodeRow(Dictionary<NetId, int> index, NetId net)
        {
            int i;
            return index.TryGetValue(net, out i) ? i : -1;
        }

        /// <summary>
        /// Collect the terminal voltages from a solution vector, keyed by
        /// component, for the next transient step. Kept here so the caller
        /// never has to know the row numbering — that is the whole point of
        /// the RowNet map.
        /// </summary>
        public static Dictionary<ComponentInstanceId, double> VoltagesAcross(
            MnaSystem sys, double[] x, IList<LabElement> elements)
        {
            if (sys == null || x == null || elements == null)
                throw new ArgumentNullException(nameof(sys));
            if (x.Length != sys.Order)
                throw new ArgumentException("solution length does not match the system order");

            var map = new Dictionary<NetId, double>(NetIdComparer.Instance);
            for (int r = 0; r < sys.NodeRows; r++)
                if (!sys.RowNet[r].IsEmpty) map[sys.RowNet[r]] = x[r];
            // Ground is not a row; it is 0 V by definition.
            var result = new Dictionary<ComponentInstanceId, double>();
            for (int i = 0; i < elements.Count; i++)
            {
                LabElement e = elements[i];
                if (e == null) continue;
                double va, vb;
                if (!map.TryGetValue(e.NetA, out va)) va = 0.0;
                if (!map.TryGetValue(e.NetB, out vb)) vb = 0.0;
                result[e.Owner] = va - vb;
            }
            return result;
        }

        private static int BranchPosition(Dictionary<LabElement, int> positions, LabElement element)
        {
            int position;
            return positions.TryGetValue(element, out position) ? position : -1;
        }
}
}
