// =====================================================================
// ENF OcsFFT — Core / Lab/Solver/TransientSolver.cs
// ---------------------------------------------------------------------
// R297 Phase 1 step 4: the RC step, which is where a simulator's honesty is
// easiest to check and easiest to fake.
//
// The acceptance test is "the RC step at one tau reaches 63.21 %". A solver
// can pass that while being wrong in every other way — it is one number at one
// instant. So this file also records the ENERGY LEDGER: the resistor must
// dissipate exactly the energy the capacitor gained plus whatever the source
// supplied. A trapezoidal step that is unstable, or a companion model with a
// sign error, passes the 63 % check at some step sizes and fails the ledger.
//
// State lives HERE and only here, keyed by component instance — never by
// array index, so re-ordering the element list cannot silently load the wrong
// history (LAB_ARCHITECTURE 4.1).
//
// Handbook: §5.3, §12, §28.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>The result of one transient run, with the numbers a reviewer
    /// needs to check it rather than trust it.</summary>
    public sealed class TransientResult
    {
        public CircuitReferenceDomains ReferenceDomains;
        public GeneratorTimeline SourceTimeline;
        public ScopeHistorySnapshot ScopeHistory;
        public BenchModelFidelity Fidelity;
        public TransientInitialState InitialState;
        public bool UsesErrorControl;
        public double MaximumStepSeconds;
        public long RejectedSteps;
        public double LastErrorRatio;
        public TransientEventReceipt[] ScheduledEventReceipts=Array.Empty<TransientEventReceipt>();
        public int PendingScheduledChanges;
        public bool GeneratorOutputsOff;
        public long GeneratorTimelineRevision;
        public GeneratorBoundaryReceipt[] GeneratorBoundaryReceipts=Array.Empty<GeneratorBoundaryReceipt>();
        public TransientInstantaneousBalance InstantaneousBalance;
        public TransientStepWork LastStepWork;
        public TransientWorkLedger WorkLedger;
        public IReadOnlyList<TransientThermalState> ThermalStates=Array.Empty<TransientThermalState>();
        public TransientThermalStep LastThermalStep;
        public TransientThermalLedger ThermalLedger;
        public TransientThermalHistorySnapshot ThermalHistory;
        public IReadOnlyList<TransientBranchState> BranchStates=Array.Empty<TransientBranchState>();
        public ScopeInputTopology? ReceiverInputTopology;
        public Dictionary<int,double[]> ReceiverVoltageByChannel=new Dictionary<int,double[]>();
        public Dictionary<int,ScopeChannelSettings> ReceiverSettingsByChannel=new Dictionary<int,ScopeChannelSettings>();
        public bool Ok;
        public string FailureDetail = "";
        public double[] Time = new double[0];
        /// <summary>Voltage at NetA − NetB for the named component, by step.</summary>
        public Dictionary<ComponentInstanceId, double[]> VoltageByComponent =
            new Dictionary<ComponentInstanceId, double[]>();
        public Dictionary<ComponentInstanceId,double> TemperatureCelsiusByComponent = new Dictionary<ComponentInstanceId,double>();
        public Dictionary<ComponentInstanceId,NonlinearStorageReadback> NonlinearStorageByComponent = new Dictionary<ComponentInstanceId,NonlinearStorageReadback>();
        public bool RetainsEveryAcceptedStep;
        public long FirstRetainedStepIndex=-1;
        public long LastRetainedStepIndex=-1;
        public Dictionary<ComponentInstanceId,PinCarrierReadback> PinCarrierByComponent=new Dictionary<ComponentInstanceId,PinCarrierReadback>();
        public IntegrationMethod Method;
        public double StepSeconds;
        /// <summary>Energy the source delivered, joules.</summary>
        public double EnergySupplied;
        /// <summary>Energy the resistors dissipated, joules.</summary>
        public double EnergyDissipated;
        /// <summary>Energy stored in capacitors and inductors at the end, joules.</summary>
        public double EnergyStored;
        public double InitialEnergyStored;
        /// <summary>Supplied − dissipated − change in stored energy. Zero for a correct step,
        /// up to integration error. This is the number that catches a wrong
        /// companion model.</summary>
        public double EnergyImbalance;

        public double[] Voltage(ComponentInstanceId id)
        {
            double[] v;
            return VoltageByComponent.TryGetValue(id, out v) ? v : new double[0];
        }

        /// <summary>The value at a chosen time, by linear interpolation
        /// between the two nearest steps. Interpolating rather than returning
        /// the nearest step matters: with 100 steps, snapping to a step can
        /// move a value by 1 % and hide a defect the size of the one being
        /// looked for.</summary>
        public double ValueAt(ComponentInstanceId id, double t)
        {
            double[] v = Voltage(id);
            if (v.Length == 0) return double.NaN;
            if (t <= Time[0]) return v[0];
            if (t >= Time[Time.Length - 1]) return v[v.Length - 1];
            for (int i = 1; i < Time.Length; i++)
            {
                if (Time[i] >= t)
                {
                    double span = Time[i] - Time[i - 1];
                    if (span <= 0.0) return v[i];
                    double f = (t - Time[i - 1]) / span;
                    return v[i - 1] + f * (v[i] - v[i - 1]);
                }
            }
            return v[v.Length - 1];
        }
    }

    /// <summary>Steps a circuit forward in time over the one MNA system.</summary>
    public static class TransientSolver
    {
        /// <summary>
        /// Run a step input. The source named by <paramref name="sourceOwner"/>
        /// supplies <paramref name="sourceValue"/> for all t > 0, and
        /// <paramref name="initialSourceValue"/> at t = 0 (usually 0).
        ///
        /// The t = 0 point is solved as a DC operating point with the initial
        /// source value. That is not a formality: starting every capacitor at
        /// 0 V regardless of the circuit is what makes a run "converge" to a
        /// state the circuit was never in.
        /// </summary>
        public static TransientResult RunStep(
            IList<LabElement> elements, CircuitGraph graph,
            ComponentInstanceId sourceOwner,
            double initialSourceValue, double sourceValue,
            double stepSeconds, int steps, IntegrationMethod method)
        {
            return RunDriven(elements,graph,new Dictionary<ComponentInstanceId,Func<double,double>>
                { [sourceOwner]=t=>t<=0?initialSourceValue:sourceValue },stepSeconds,steps,method);
        }

        /// <summary>Synchronous independent voltage-source drives. DC at t=0
        /// initializes all dynamic states; each step evaluates ALL sources at
        /// its physical time. Optional diode stamps use the existing Newton kernel.</summary>
        public static TransientResult RunDriven(IList<LabElement> elements,CircuitGraph graph,
            IReadOnlyDictionary<ComponentInstanceId,Func<double,double>> drives,
            double stepSeconds,int steps,IntegrationMethod method,IList<DiodeElement> diodes=null)
        {
            if(elements==null||graph==null) throw new ArgumentNullException();
            if(steps<1||steps>20000||drives==null||drives.Count==0)
                return new TransientResult {FailureDetail="A batch needs source drives and 1..20000 steps; use a resumable session for longer runs."};
            try
            {
                var session=new TransientSession(elements,graph,drives,stepSeconds,stepSeconds*steps,method,diodes,steps+1);
                session.Play();
                while(session.State==SimulationRunState.Running) session.Advance(Math.Min(1024,steps));
                return session.Snapshot();
            }
            catch(ArgumentException e) { return new TransientResult {FailureDetail=e.Message}; }
        }

        internal static double[] SolveDrivenSystem(MnaSystem system,IList<DiodeElement> diodes,out string detail)
        {
            if(diodes==null||diodes.Count==0) return SolveOrFail(system,out detail);
            var result=NewtonSolver.Solve(system,diodes);
            detail=result.Ok?"":result.FailureDetail;
            return result.Ok?result.X:null;
        }
        internal static List<LabElement> AtTime(List<LabElement> work,IReadOnlyDictionary<ComponentInstanceId,Func<double,double>> drives,double time)
        {
            var copy=new List<LabElement>(work);
            foreach(var source in work)
            {
                if(source==null) continue;
                Func<double,double> drive;
                if(drives.TryGetValue(source.Owner,out drive))
                {
                    double value=drive(time);
                    if(double.IsNaN(value)||double.IsInfinity(value)) throw new ArgumentException("Non-finite source sample at "+time);
                    ReplaceSource(copy,source,value);
                }
            }
            return copy;
        }

        // AtTime owns this list copy. Replace matching entries in that copy,
        // rather than allocating/copying another full list for every drive.
        // Walk all matches: repeated owners in low-level input retain the
        // previous last-drive-call behavior and per-entry source provenance.
        private static void ReplaceSource(List<LabElement> work, LabElement source, double value)
        {
            for (int i = 0; i < work.Count; i++)
            {
                LabElement e = work[i];
                if (e != null && e.Owner.Equals(source.Owner))
                {
                    ParameterSpec replacement = e.Source.WithExactValue(value, e.Source.Provenance);
                    if (replacement.Validity != null && !replacement.Validity.Contains(value))
                        throw new InvalidOperationException("Transient source '" + e.Owner + "' is "
                            + replacement.Validity.DescribeViolation(value));
                    work[i] = new LabElement(e.Owner, e.Kind, e.NetA, e.NetB,
                        e.Primary, replacement, e.SeriesResistance);
                }
            }
        }

        /// <summary>
        /// The capacitor's own current this step, into the element from NetA to
        /// NetB: i = Geq·v − Ieq.
        ///
        /// Geq and Ieq come FROM THE SYSTEM THAT WAS ASSEMBLED, never re-derived
        /// here. That is the whole point: the assembler and this function must
        /// not each own a copy of the companion equation, because two copies is
        /// how a sign disagrees with itself. This one reads the assembler's own
        /// stored numbers, and the assembler stores them in the convention this
        /// line assumes (which is why the KCL history term is stamped negated).
        /// </summary>
        internal static double CapacitorCurrent(MnaSystem sys, LabElement e, double v)
        {
            double geq, ieq;
            if (!sys.CapacitorGeq.TryGetValue(e.Owner, out geq)) return 0.0;
            if (!sys.CapacitorIeq.TryGetValue(e.Owner, out ieq)) ieq = 0.0;
            return geq * v - ieq;
        }

        private static double[] SolveOrFail(MnaSystem sys, out string detail)
        {
            detail = "";
            try
            {
                var lu = new DenseLu(sys.Order);
                lu.RowLabels = sys.RowLabels;
                lu.SetMatrix(sys.A);
                lu.Factor();
                return lu.Solve(sys.B);
            }
            catch (SingularMatrixException ex)
            {
                detail = ex.Message;
                return null;
            }
            catch (InvalidOperationException ex)
            {
                detail = ex.Message;
                return null;
            }
        }

        internal static double ElementVoltage(MnaSystem sys, double[] x, LabElement e)
        {
            double va = NetVoltage(sys, x, e.NetA);
            double vb = NetVoltage(sys, x, e.NetB);
            return va - vb;
        }

        private static double NetVoltage(MnaSystem sys, double[] x, NetId net)
        {
            double value;
            if(sys!=null&&sys.TryLocalVoltage(x,net,out value)) return value;
            throw new ArgumentException("No finite accepted node row or declared local datum for transient terminal: "+net);
        }

        /// <summary>The branch current for a voltage source or inductor, or 0
        /// for an element that has no branch unknown (except the disclosed
        /// finite-short DC inductor current).</summary>
        internal static double BranchCurrent(MnaSystem sys, double[] x, LabElement e)
        {
            if (sys.RowNet == null) return 0.0;
            string want = "branch:" + e.Owner.Value;
            for (int r = sys.NodeRows; r < sys.Order; r++)
                if (string.Equals(sys.RowLabels[r], want, StringComparison.Ordinal))
                    return x[r];
            // DC inductors use the assembler's disclosed finite ideal-short
            // conductance, not a branch unknown. Preserve that initial current.
            if(e.Kind==ElementKind.Inductor) return ElementVoltage(sys,x,e)*IdealShort.Conductance;
            return 0.0;
        }
    }
}
