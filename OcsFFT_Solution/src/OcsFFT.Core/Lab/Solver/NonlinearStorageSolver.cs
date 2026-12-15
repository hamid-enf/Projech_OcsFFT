using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Charge/flux-conserving backward-Euler companions, iterated
    /// around the existing diode solve and inside each PSU active-set candidate.
    /// Never changes accepted histories during a trial/protection re-solve.</summary>
    public static class NonlinearStorageSolver
    {
        private static LabElement Element(IList<LabElement> elements,NonlinearStorageBinding binding)
        {
            foreach(var e in elements) if(e!=null&&e.Owner==binding.Primitive&&e.Kind==binding.Model.Kind) return e;
            throw new ArgumentException("Missing nonlinear storage primitive: "+binding.Primitive);
        }
        public static double State(MnaSystem system,double[] x,LabElement e)
        { return e.Kind==ElementKind.Capacitor?TransientSolver.ElementVoltage(system,x,e):TransientSolver.BranchCurrent(system,x,e); }
        private static double Previous(IReadOnlyDictionary<ComponentInstanceId,double> history,ComponentInstanceId owner)
        {
            double value;
            if(history==null||!history.TryGetValue(owner,out value)||!double.IsFinite(value)) throw new ArgumentException("Missing nonlinear accepted history: "+owner);
            return value;
        }
        public static void Validate(MnaSystem system,double[] x,IList<LabElement> elements,IReadOnlyList<NonlinearStorageBinding> bindings)
        {
            bindings=JunctionStorageNetwork.Bindings(elements,bindings);
            if(bindings==null) return;
            foreach(var binding in bindings) binding.Model.ValidateState(State(system,x,Element(elements,binding)));
        }
        // Per candidate, never shared across sessions or supply active sets.
        // Owner alone is insufficient for the low-level API: Element's original
        // first owner+kind match is preserved even for malformed duplicate owners.
        private sealed class CandidateIndex
        {
            private readonly Dictionary<(ComponentInstanceId,ElementKind),LabElement> _elements =
                new Dictionary<(ComponentInstanceId,ElementKind),LabElement>();
            private readonly Dictionary<NetId,int> _nodes = new Dictionary<NetId,int>();
            private readonly Dictionary<string,int> _branches = new Dictionary<string,int>(StringComparer.Ordinal);
            internal CandidateIndex(IList<LabElement> elements,MnaSystem system)
            {
                foreach(var element in elements) if(element!=null)
                    _elements.TryAdd((element.Owner,element.Kind),element);
                for(int i=0;i<system.NodeRows;i++) _nodes.TryAdd(system.RowNet[i],i);
                for(int i=system.NodeRows;i<system.Order;i++) _branches.TryAdd(system.RowLabels[i],i);
            }
            internal LabElement Element(NonlinearStorageBinding binding)
            {
                LabElement element;
                if(_elements.TryGetValue((binding.Primitive,binding.Model.Kind),out element)) return element;
                throw new ArgumentException("Missing nonlinear storage primitive: "+binding.Primitive);
            }
            internal int Node(NetId net)
            { int row; return _nodes.TryGetValue(net,out row)?row:-1; }
            internal int Branch(ComponentInstanceId owner)
            {
                int row;
                if(_branches.TryGetValue("branch:"+owner.Value,out row)) return row;
                throw new ArgumentException("Nonlinear inductor branch is missing: "+owner);
            }
        }
        private sealed class PreparedStorage
        {
            internal readonly LabElement Element;
            internal readonly int A,B;
            internal int BranchRow=-1;
            internal PreparedStorage(CandidateIndex index,NonlinearStorageBinding binding)
            {
                Element=index.Element(binding);
                A=index.Node(Element.NetA); B=index.Node(Element.NetB);
            }
            internal double Voltage(double[] x)
            { return (A<0?0.0:x[A])-(B<0?0.0:x[B]); }
            internal double State(double[] x)
            { return Element.Kind==ElementKind.Capacitor?Voltage(x):x[BranchRow]; }
        }
        public static OperatingPointResult Solve(IList<LabElement> elements,CircuitGraph graph,IList<DiodeElement> diodes,double h,IntegrationMethod method,
            IReadOnlyDictionary<ComponentInstanceId,double> oldVolts,IReadOnlyDictionary<ComponentInstanceId,double> oldCurrents,IReadOnlyList<NonlinearStorageBinding> bindings,bool validateAcceptedState=true,CancellationToken cancellation=default(CancellationToken))
        {
            if(!double.IsFinite(h)||h<0) throw new ArgumentException("Storage companion interval must be finite and nonnegative.");
            PinCarrierSamplingPolicy.ValidateTrialInterval(elements,h);
            if(method!=IntegrationMethod.BackwardEuler) foreach(var element in elements)
                if(element?.PinCarrier!=null) throw new ArgumentException("Independent PIN carrier state currently requires BE integration.");
            bindings=JunctionStorageNetwork.Bindings(elements,bindings);
            bool nonlinear=bindings!=null&&bindings.Count>0;
            if(nonlinear&&method!=IntegrationMethod.BackwardEuler) throw new ArgumentException("Nonlinear Q/flux storage currently supports backward Euler only; trapezoidal integration is refused.");
            var guesses=new Dictionary<ComponentInstanceId,double>();
            if(nonlinear&&h>0) foreach(var binding in bindings)
                guesses.Add(binding.Primitive,Previous(binding.Model.Kind==ElementKind.Capacitor?oldVolts:oldCurrents,binding.Primitive));
            CandidateIndex index=null;
            PreparedStorage[] prepared=null;
            int iterations=nonlinear&&h>0?80:1;
            for(int iteration=0;iteration<iterations;iteration++)
            {
                if(cancellation.IsCancellationRequested) return new OperatingPointResult {FailureDetail="Storage candidate cancelled before commit."};
                AssemblyFailure failure; string detail;
                var system=h==0?(nonlinear?MnaAssembler.AssembleDcWithInductorBranches(elements,graph,out failure,out detail,diodes):MnaAssembler.AssembleDc(elements,graph,out failure,out detail,diodes))
                    :MnaAssembler.AssembleTransient(elements,graph,h,method,oldVolts,oldCurrents,out failure,out detail,diodes);
                if(system==null) return new OperatingPointResult {FailureDetail=detail};
                if(nonlinear&&h>0&&index==null)
                {
                    index=new CandidateIndex(elements,system);
                    prepared=new PreparedStorage[bindings.Count];
                }
                if(nonlinear&&h>0) for(int bindingIndex=0;bindingIndex<bindings.Count;bindingIndex++)
                {
                    var binding=bindings[bindingIndex];
                    var entry=prepared[bindingIndex]??(prepared[bindingIndex]=new PreparedStorage(index,binding));
                    var e=entry.Element; double nominal=e.Primary.Typ,guess=guesses[binding.Primitive];
                    double old=Previous(e.Kind==ElementKind.Capacitor?oldVolts:oldCurrents,e.Owner);
                    double slope=binding.Model.Differential(nominal,guess),stored=binding.Model.Storage(nominal,guess),previous=binding.Model.Storage(nominal,old);
                    if(e.Kind==ElementKind.Capacitor)
                    {
                        double conductance=slope/h,history=(previous-stored+slope*guess)/h;
                        double dg=conductance-system.CapacitorGeq[e.Owner],di=history-system.CapacitorIeq[e.Owner];
                        int a=entry.A,b=entry.B;
                        if(a>=0) { system.A[a,a]+=dg; system.B[a]+=di; }
                        if(b>=0) { system.A[b,b]+=dg; system.B[b]-=di; }
                        if(a>=0&&b>=0) { system.A[a,b]-=dg; system.A[b,a]-=dg; }
                        system.CapacitorGeq[e.Owner]=conductance; system.CapacitorIeq[e.Owner]=history;
                    }
                    else
                    {
                        if(entry.BranchRow<0) entry.BranchRow=index.Branch(e.Owner);
                        int row=entry.BranchRow; system.A[row,row]= -slope/h;
                        system.B[row]=(stored-previous-slope*guess)/h;
                    }
                }
                double[] x; double residual;
                if(diodes!=null&&diodes.Count>0)
                {
                    var inner=NewtonSolver.Solve(system,diodes); x=inner.Ok?inner.X:null; detail=inner.FailureDetail; residual=inner.FinalResidual;
                }
                else
                { x=TransientSolver.SolveDrivenSystem(system,null,out detail); residual=x==null?double.PositiveInfinity:DenseLu.ResidualNorm(system.A,x,system.B); }
                if(x==null) return new OperatingPointResult {FailureDetail=detail};
                if(!double.IsFinite(residual)) return new OperatingPointResult {FailureDetail="Nonfinite numerical residual refused."};
                bool converged=true;
                if(nonlinear&&h>0) for(int bindingIndex=0;bindingIndex<bindings.Count;bindingIndex++)
                {
                    var binding=bindings[bindingIndex]; var entry=prepared[bindingIndex];
                    var e=entry.Element; double state=entry.State(x),nominal=e.Primary.Typ;
                    if(!double.IsFinite(state)) return new OperatingPointResult {FailureDetail="Nonfinite nonlinear storage state refused."};
                    double old=Previous(e.Kind==ElementKind.Capacitor?oldVolts:oldCurrents,e.Owner);
                    double rate=(binding.Model.Storage(nominal,state)-binding.Model.Storage(nominal,old))/h;
                    double measured=e.Kind==ElementKind.Capacitor?TransientSolver.CapacitorCurrent(system,e,state):entry.Voltage(x);
                    // Scale the absolute term with this device's natural
                    // charge/flux scale; a fixed ampere tolerance would silently
                    // accept a wrong first tangent for tiny capacitors.
                    double tolerance=1e-10*(nominal*binding.Model.Knee.Typ/h)+1e-8*Math.Max(Math.Abs(rate),Math.Abs(measured));
                    double storageResidual=Math.Abs(rate-measured);
                    residual=Math.Max(residual,storageResidual);
                    if(!double.IsFinite(rate)||!double.IsFinite(measured)||!double.IsFinite(tolerance)||storageResidual>tolerance) converged=false;
                    double guess=guesses[e.Owner],limit=8*binding.Model.Knee.Typ;
                    guesses[e.Owner]=guess+Math.Clamp(state-guess,-limit,limit);
                }
                if(converged)
                {
                    if(nonlinear&&validateAcceptedState) Validate(system,x,elements,bindings);
                    return new OperatingPointResult {Ok=true,System=system,X=x,Iterations=iteration+1,Residual=residual};
                }
            }
            return new OperatingPointResult {FailureDetail="Nonlinear charge/flux companions did not converge within 80 outer iterations; reduce timestep or soften the declared curve. No state/time committed."};
        }
        public static OperatingPointResult OperatingPoint(CircuitGraph graph,IList<LabElement> elements,IList<DiodeElement> diodes,
            DcPowerSupply supply,IReadOnlyList<NonlinearStorageBinding> bindings)
        {
            bindings=JunctionStorageNetwork.Bindings(elements,bindings);
            if(bindings==null||bindings.Count==0) return supply==null?DcAnalysis.OperatingPoint(graph,elements,diodes):DcSupplyNetwork.Solve(graph,elements,diodes,supply);
            Func<IList<LabElement>,OperatingPointResult> solve=candidate=>Solve(candidate,graph,diodes,0,IntegrationMethod.BackwardEuler,null,null,bindings,false);
            var result=supply==null?solve(elements):DcSupplyNetwork.Solve(graph,elements,diodes,supply,solve);
            if(result.Ok)
            {
                try { Validate(result.System,result.X,elements,bindings); }
                catch(InvalidOperationException ex) { return new OperatingPointResult {FailureDetail=ex.Message}; }
            }
            return result;
        }
        /// <summary>DC bias is solved first; AC sees differential C(Vdc)/L(Idc).
        /// This is a local small-signal tangent, never a large-signal amplitude fit.</summary>
        public static List<LabElement> Linearize(CircuitGraph graph,IList<LabElement> elements,IReadOnlyList<NonlinearStorageBinding> bindings)
        {
            var result=new List<LabElement>(elements);
            bindings=JunctionStorageNetwork.Bindings(elements,bindings);
            if(bindings==null||bindings.Count==0) return result;
            var op=OperatingPoint(graph,elements,null,null,bindings);
            return LinearizeAtBias(elements,bindings,op);
        }
        internal static List<LabElement> LinearizeAtBias(IList<LabElement> elements,IReadOnlyList<NonlinearStorageBinding> bindings,OperatingPointResult op)
        {
            var result=new List<LabElement>(elements);
            bindings=JunctionStorageNetwork.Bindings(elements,bindings);
            if(bindings==null||bindings.Count==0) return result;
            if(!op.Ok) throw new ArgumentException("Nonlinear storage AC bias solve failed: "+op.FailureDetail);
            Validate(op.System,op.X,elements,bindings);
            foreach(var binding in bindings)
                for(int i=0;i<result.Count;i++) if(result[i]!=null&&result[i].Owner==binding.Primitive)
                {
                    var e=result[i]; double state=State(op.System,op.X,e),factor=binding.Model.Differential(e.Primary.Typ,state)/e.Primary.Typ;
                    var p=new ParameterSpec(e.Primary.Name,e.Primary.Unit,e.Primary.Min*factor,e.Primary.Typ*factor,e.Primary.Max*factor,e.Primary.Provenance);
                    // Validate the original nominal value before transforming it.
                    // Its value interval is NOT a bound on the biased derivative.
                    e.CheckRange(0);
                    bool hasBand=e.Primary.FrequencyValidity!=null;
                    double lower=e.Primary.FrequencyValidity?.Min??0,upper=e.Primary.FrequencyValidity?.Max??double.MaxValue;
                    foreach(var coefficient in binding.Model.Parameters) if(coefficient.FrequencyValidity!=null)
                    { hasBand=true; lower=Math.Max(lower,coefficient.FrequencyValidity.Min??0); upper=Math.Min(upper,coefficient.FrequencyValidity.Max??double.MaxValue); }
                    if(binding.Model.Depletion!=null)
                    { hasBand=true; upper=Math.Min(upper,binding.Model.Depletion.MaximumFrequency.Typ); }
                    if(binding.Model.Diffusion!=null)
                    { hasBand=true; upper=Math.Min(upper,binding.Model.Diffusion.Model.MaximumFrequency.Typ); }
                    // A ceiling-only AC band covers positive frequencies, not
                    // DC itself. Preserve the upper bound without inventing a
                    // finite lower cutoff or relaxing ParameterSpec's contract.
                    if(hasBand) lower=Math.Max(lower,double.Epsilon);
                    if(hasBand&&lower>=upper) throw new ArgumentException("Nonlinear curve and primary have disjoint or empty positive-frequency validity windows.");
                    if(hasBand) p.ValidWithinFrequency(lower,upper);
                    result[i]=new LabElement(e.Owner,e.Kind,e.NetA,e.NetB,p); break;
                }
            return result;
        }
    }
}
