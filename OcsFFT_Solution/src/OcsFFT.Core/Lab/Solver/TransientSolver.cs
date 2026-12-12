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
        public bool Ok;
        public string FailureDetail = "";
        public double[] Time = new double[0];
        /// <summary>Voltage at NetA − NetB for the named component, by step.</summary>
        public Dictionary<ComponentInstanceId, double[]> VoltageByComponent =
            new Dictionary<ComponentInstanceId, double[]>();
        public IntegrationMethod Method;
        public double StepSeconds;
        /// <summary>Energy the source delivered, joules.</summary>
        public double EnergySupplied;
        /// <summary>Energy the resistors dissipated, joules.</summary>
        public double EnergyDissipated;
        /// <summary>Energy stored in capacitors at the end, joules.</summary>
        public double EnergyStored;
        /// <summary>Supplied − dissipated − stored. Zero for a correct step,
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
            var result = new TransientResult
            {
                Method = method,
                StepSeconds = stepSeconds,
                Time = new double[0]
            };
            if (elements == null) throw new ArgumentNullException(nameof(elements));
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            if (steps < 1)
            {
                result.FailureDetail = "a transient run needs at least one step";
                return result;
            }
            if (!(stepSeconds > 0.0)||double.IsInfinity(stepSeconds)||double.IsInfinity(stepSeconds*steps))
            {
                result.FailureDetail = "the timestep must be positive";
                return result;
            }

            // --- the source value lives on the element, so swap it in/out
            // through a working copy rather than mutating the caller's list.
            var work = new List<LabElement>(elements.Count);
            for (int i = 0; i < elements.Count; i++)
            {
                LabElement e = elements[i];
                if (e == null) { work.Add(null); continue; }
                work.Add(e);
            }

            if(drives==null||drives.Count==0) { result.FailureDetail="At least one source drive is required."; return result; }
            foreach(var drive in drives)
            {
                bool found=false;
                foreach(var e in work) if(e!=null&&e.Owner.Equals(drive.Key)&&e.Kind==ElementKind.VoltageSource) found=true;
                if(!found||drive.Value==null) { result.FailureDetail="No driven voltage source '"+drive.Key+"' in the circuit."; return result; }
            }
            if(!Enum.IsDefined(typeof(IntegrationMethod),method)) { result.FailureDetail="Unknown integration method."; return result; }
            result.Time=new double[steps+1];

            // --- t = 0: DC operating point at the initial source value
            AssemblyFailure failure; string detail;
            MnaSystem dc = MnaAssembler.AssembleDc(
                AtTime(work,drives,0), graph, out failure, out detail);
            if (dc == null)
            {
                result.FailureDetail = detail;
                return result;
            }
            double[] x0 = SolveDrivenSystem(dc,diodes,out detail);
            if (x0 == null) { result.FailureDetail = detail; return result; }

            Dictionary<ComponentInstanceId, double> vPrev =
                MnaAssembler.VoltagesAcross(dc, x0, work);
            var iPrev = new Dictionary<ComponentInstanceId, double>();
            for (int i = 0; i < work.Count; i++)
            {
                LabElement e = work[i];
                if (e != null) iPrev[e.Owner] = BranchCurrent(dc, x0, e);
            }

            // --- allocate the recorded waveforms and record t = 0
            var curves = new Dictionary<ComponentInstanceId, double[]>();
            for (int i = 0; i < work.Count; i++)
            {
                LabElement e = work[i];
                if (e == null) continue;
                if (!curves.ContainsKey(e.Owner)) curves[e.Owner] = new double[steps + 1];
                curves[e.Owner][0] = ElementVoltage(dc, x0, e);
            }
            if(diodes!=null) foreach(var diode in diodes)
            {
                if(!curves.ContainsKey(diode.Owner)) curves[diode.Owner]=new double[steps+1];
                curves[diode.Owner][0]=diode.VoltageAcross(x0,dc);
            }
            result.Time[0] = 0.0;

            // --- energy ledger, accumulated step by step
            double energySupplied = 0.0, energyDissipated = 0.0;
            List<LabElement> live = AtTime(work,drives,0);

            for (int s = 1; s <= steps; s++)
            {
                live=AtTime(work,drives,s*stepSeconds);
                MnaSystem sys = MnaAssembler.AssembleTransient(
                    live, graph, stepSeconds, method, vPrev, iPrev,
                    out failure, out detail);
                if (sys == null) { result.FailureDetail = detail; return result; }

                double[] x = SolveDrivenSystem(sys,diodes,out detail);
                if (x == null) { result.FailureDetail = detail; return result; }

                double t = s * stepSeconds;
                result.Time[s] = t;

                for (int i = 0; i < live.Count; i++)
                {
                    LabElement e = live[i];
                    if (e == null) continue;
                    double v = ElementVoltage(sys, x, e);
                    curves[e.Owner][s] = v;

                    // Energy accounting uses the trapezoidal rule on the
                    // MEASURED waveforms, which is independent of the solver's
                    // own integration: that is what makes it a check.
                    double vOld = vPrev[e.Owner];
                    double amp = 0.5 * (v + vOld);
                    if (e.Kind == ElementKind.Resistor)
                    {
                        // (v² + vOld²)/2 · G · h is the trapezoidal power
                        // integral of a linear resistor, and v is the voltage
                        // across THIS element, not across a neighbouring one.
                        double p = (v * v + vOld * vOld) * 0.5 * e.Conductance;
                        energyDissipated += p * stepSeconds;
                    }
                    else if (e.Kind == ElementKind.VoltageSource)
                    {
                        // SIGN. StampBranch puts +1 at A[NetA_row, br], so the
                        // branch unknown i is the current LEAVING NetA through
                        // the source -- i.e. the current flowing into the
                        // positive terminal, which is the source ABSORBING.
                        //
                        // The energy DELIVERED is therefore -V·i, and the code
                        // had +V·i. The run reported "supplied =
                        // -9.5833e-6 J" for a circuit that is being charged
                        // from a 10 V source: a negative supply is not a
                        // rounding detail, it is the source being credited with
                        // absorbing the energy it is providing.
                        //
                        // Only this term is wrong: with the sign corrected the
                        // ledger closes, because dissipation and stored energy
                        // were already right (they are quadratic and cannot
                        // carry a sign error).
                        double iNow = BranchCurrent(sys, x, e);
                        double iOld = iPrev[e.Owner];
                        energySupplied -= amp * 0.5 * (iNow + iOld) * stepSeconds;
                    }
                    else if (e.Kind == ElementKind.CurrentSource)
                    {
                        energySupplied += amp * e.Source.Typ * stepSeconds;
                    }
                }

                if(diodes!=null) foreach(var diode in diodes) curves[diode.Owner][s]=diode.VoltageAcross(x,sys);
                vPrev = MnaAssembler.VoltagesAcross(sys, x, live);
                for (int i = 0; i < live.Count; i++)
                {
                    LabElement e = live[i];
                    if (e == null) continue;
                    // A capacitor has no branch row, so its current comes from
                    // its own companion equation: i = Geq·v − Ieq. Without
                    // this, the trapezoidal history term is zero and TR silently
                    // degenerates to backward Euler — which still passes the
                    // 63 % check at fine steps, so it would never be noticed.
                    iPrev[e.Owner] = e.Kind == ElementKind.Capacitor
                        ? CapacitorCurrent(sys, e, curves[e.Owner][s])
                        : BranchCurrent(sys, x, e);
                }
            }

            // stored energy at the end
            double stored = 0.0;
            for (int i = 0; i < live.Count; i++)
            {
                LabElement e = live[i];
                if (e == null || e.Kind != ElementKind.Capacitor) continue;
                double vEnd = curves[e.Owner][steps];
                stored += 0.5 * e.Primary.Typ * vEnd * vEnd;
            }

            result.Ok = true;
            result.VoltageByComponent = curves;
            result.EnergySupplied = energySupplied;
            result.EnergyDissipated = energyDissipated;
            result.EnergyStored = stored;
            result.EnergyImbalance = energySupplied - energyDissipated - stored;
            return result;
        }

        private static double[] SolveDrivenSystem(MnaSystem system,IList<DiodeElement> diodes,out string detail)
        {
            if(diodes==null||diodes.Count==0) return SolveOrFail(system,out detail);
            var result=NewtonSolver.Solve(system,diodes);
            detail=result.Ok?"":result.FailureDetail;
            return result.Ok?result.X:null;
        }
        private static List<LabElement> AtTime(List<LabElement> work,IReadOnlyDictionary<ComponentInstanceId,Func<double,double>> drives,double time)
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
                    copy=WithSource(copy,source,value);
                }
            }
            return copy;
        }

        /// <summary>A copy of the element list with one source's value replaced.</summary>
        private static List<LabElement> WithSource(List<LabElement> work, LabElement source, double value)
        {
            var copy = new List<LabElement>(work.Count);
            for (int i = 0; i < work.Count; i++)
            {
                LabElement e = work[i];
                if (e != null && e.Owner.Equals(source.Owner))
                {
                    // Rebuild with the new value but keep the same provenance:
                    // the provenance describes where the PARAMETER comes from,
                    // and the sweep value is the user's choice, not a claim
                    // about the part.
                    copy.Add(new LabElement(e.Owner, e.Kind, e.NetA, e.NetB,
                        e.Primary, ParameterSpec.Exact(e.Source.Name, e.Source.Unit, value,
                            e.Source.Provenance), e.SeriesResistance));
                }
                else copy.Add(e);
            }
            return copy;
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
        private static double CapacitorCurrent(MnaSystem sys, LabElement e, double v)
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

        private static double ElementVoltage(MnaSystem sys, double[] x, LabElement e)
        {
            double va = NetVoltage(sys, x, e.NetA);
            double vb = NetVoltage(sys, x, e.NetB);
            return va - vb;
        }

        private static double NetVoltage(MnaSystem sys, double[] x, NetId net)
        {
            for (int r = 0; r < sys.NodeRows; r++)
                if (sys.RowNet[r].Equals(net)) return x[r];
            return 0.0;  // ground
        }

        /// <summary>The branch current for a voltage source or inductor, or 0
        /// for an element that has no branch unknown.</summary>
        private static double BranchCurrent(MnaSystem sys, double[] x, LabElement e)
        {
            if (sys.RowNet == null) return 0.0;
            string want = "branch:" + e.Owner.Value;
            for (int r = sys.NodeRows; r < sys.Order; r++)
                if (string.Equals(sys.RowLabels[r], want, StringComparison.Ordinal))
                    return x[r];
            return 0.0;
        }
    }
}
