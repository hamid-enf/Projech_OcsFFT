using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>One validated launch plan for generator, PSU, scope and thermal
    /// transients. No solving occurs while preparing a plan on the UI thread.</summary>
    public sealed class BenchTransientPlan
    {
        private CircuitGraph _graph;
        private List<LabElement> _elements;
        private List<DiodeElement> _diodes;
        private List<ResistorThermalBinding> _thermal;
        private List<NonlinearStorageBinding> _storage;
        private Dictionary<ComponentInstanceId,Func<double,double>> _drives;
        private SignalGenerator _generator;
        private BenchOscilloscope _scope;
        private DcPowerSupply _supply;
        private double _step,_duration,_work;
        private int _capacity;
        private bool _adaptive;
        private TransientInitialState _initialState;
        public BenchModelFidelity Fidelity { get; private set; }
        public int SuggestedBatchSize { get { return Math.Max(1,Math.Min(64,(int)(2e6/Math.Max(1,_work)))); } }
        public BenchClockSelection Clock { get; private set; }
        public GeneratorTimeline SourceTimeline { get; private set; }
        public int HistoryCapacity { get { return _capacity; } }
        public GeneratorBoundaryClockPlan FiniteSourceClock { get; private set; }
        public double MinimumStepsAtCeiling { get { return FiniteSourceClock.MinimumIntervalsAtCeiling??double.PositiveInfinity; } }
        public double HistorySpanAtCeiling { get { return (_capacity-1)*_step; } }
        private BenchTransientPlan() { }
        /// <summary>Live transport treats the requested interval as a maximum,
        /// never as a source period. Strict Create remains a fixed-step API.</summary>
        public static BenchTransientPlan CreateLive(CircuitGraph graph,IList<LabElement> elements,IList<DiodeElement> diodes,
            SignalGenerator generator,DcPowerSupply supply,BenchOscilloscope scope,double maximumStep,double duration,int capacity=4096,
            IReadOnlyList<ResistorThermalBinding> thermal=null,IReadOnlyDictionary<ComponentInstanceId,Func<double,double>> additionalDrives=null,IReadOnlyList<NonlinearStorageBinding> storage=null,BenchModelFidelity fidelity=BenchModelFidelity.ConservativeBreadboard,TransientInitialState initialState=TransientInitialState.DcEquilibrium)
        {
            if(!Enum.IsDefined(typeof(TransientInitialState),initialState)) throw new ArgumentException("Unknown transient initial-state contract.");
            var carrierSampling=PinCarrierSamplingPolicy.Create(elements,duration);
            var clock=BenchClockSelection.Resolve(maximumStep,generator,supply,scope,thermal,carrierSampling);
            var plan=Create(graph,elements,diodes,generator,supply,scope,clock.InternalStepSeconds,duration,capacity,thermal,additionalDrives,storage,
                allowPartialScopeHistory:scope!=null&&scope.Settings.Mode==ScopeTriggerMode.Roll,fidelity:fidelity);
            plan.Clock=clock; plan._adaptive=true; plan._initialState=initialState; return plan;
        }
        public static BenchTransientPlan Create(CircuitGraph graph,IList<LabElement> elements,IList<DiodeElement> diodes,
            SignalGenerator generator,DcPowerSupply supply,BenchOscilloscope scope,double step,double duration,int capacity=4096,
            IReadOnlyList<ResistorThermalBinding> thermal=null,IReadOnlyDictionary<ComponentInstanceId,Func<double,double>> additionalDrives=null,IReadOnlyList<NonlinearStorageBinding> storage=null,bool allowPartialScopeHistory=false,BenchModelFidelity fidelity=BenchModelFidelity.ConservativeBreadboard)
        {
            if(graph==null||elements==null) throw new ArgumentNullException();
            if(!Enum.IsDefined(typeof(BenchModelFidelity),fidelity)) throw new ArgumentException("Unknown model fidelity contract.");
            if(allowPartialScopeHistory&&(scope==null||scope.Settings.Mode!=ScopeTriggerMode.Roll))
                throw new ArgumentException("Partial scope history is an explicit rolling-only policy, not a triggered-frame sampling bypass.");
            if(!double.IsFinite(step)||!double.IsFinite(duration)||step<=0||duration<=0||capacity<2||capacity>20001)
                throw new ArgumentException("Finite positive step/duration and 2..20001 history samples are required.");
            PinCarrierSamplingPolicy.Create(elements,duration).ValidateFixedStep(step);
            var plan=new BenchTransientPlan {Fidelity=fidelity,_graph=new CircuitGraph(),_elements=new List<LabElement>(elements),
                _diodes=diodes==null?new List<DiodeElement>():new List<DiodeElement>(diodes),
                _storage=storage==null?new List<NonlinearStorageBinding>():new List<NonlinearStorageBinding>(storage),
                _thermal=thermal==null?new List<ResistorThermalBinding>():new List<ResistorThermalBinding>(thermal),
                _generator=generator?.Clone(),_scope=scope?.Clone(),_supply=supply?.Clone(),_step=step,_duration=duration,
                _drives=additionalDrives==null?new Dictionary<ComponentInstanceId,Func<double,double>>():new Dictionary<ComponentInstanceId,Func<double,double>>(additionalDrives)};
            string referenceDescription;
            plan._graph=BenchReference.Prepare(graph,plan._supply,plan._generator,out referenceDescription);
            if(plan._generator!=null) plan.SourceTimeline=new GeneratorTimeline(plan._generator);
            if(plan._generator!=null) foreach(var c in plan._generator.Channels) if(c.Connected&&c.Settings.Enabled)
            {
                var s=c.Settings;
                BenchFrequencyPolicy.Validate(s,fidelity);
                if(step>s.MaximumStepSeconds()*(1+1e-10))
                    throw new ArgumentException("Generator CH "+c.Number+": timestep too coarse for source sampling guard.");
                foreach(var e in elements) if(e!=null)
                { e.CheckRange(s.MinimumFrequencyHz); e.CheckRange(Math.Max(s.MaximumFrequencyHz,s.NoiseRmsVolts>0?s.NoiseKnotRateHz:0)); }
                foreach(var binding in plan._storage)
                {
                    binding.Model.CheckFrequency(s.MinimumFrequencyHz);
                    binding.Model.CheckFrequency(Math.Max(s.MaximumFrequencyHz,s.NoiseRmsVolts>0?s.NoiseKnotRateHz:0));
                }
                var owner=GeneratorNetwork.SourceOwner(c.Number);
                if(plan._drives.ContainsKey(owner)) throw new ArgumentException("Duplicate source drive: "+owner);
                plan._drives.Add(owner,plan.SourceTimeline.Drive(c.Number));
            }
            int active=0,attached=0;
            if(plan._supply!=null) foreach(var c in plan._supply.Channels) if(c.Connected)
            {
                attached++; if(c.Settings.Enabled&&c.Trip==DcSupplyTrip.None) active++;
                if(c.Settings.Enabled&&c.Settings.NoiseRmsVolts>0&&step>(1+1e-9)/(20*c.Settings.NoiseKnotRateHz))
                    throw new ArgumentException("PSU CH "+c.Number+": timestep must be <= 1/(20 * noise knot rate).");
                if(c.Settings.Enabled&&c.Settings.NoiseRmsVolts>0)
                    foreach(var binding in plan._storage) binding.Model.CheckFrequency(c.Settings.NoiseKnotRateHz);
            }
            if(scope!=null) foreach(var c in scope.Channels) if(c.Tip.HasValue)
            {
                if(c.Settings.ReceiverNoiseRmsVolts>0&&step>(1+1e-9)/(20*c.Settings.NoiseKnotRateHz))
                    throw new ArgumentException("Scope CH "+c.Number+": receiver noise requires step <= 1/(20 * noise knot rate).");
                if(c.Settings.ReceiverBandwidthHz>0&&step>(1+1e-9)/(20*c.Settings.ReceiverBandwidthHz))
                    throw new ArgumentException("Scope CH "+c.Number+": receiver bandwidth requires step <= 1/(20 * bandwidth Hz).");
            }
            int branches=0;
            foreach(var e in elements) if(e!=null&&(e.Kind==ElementKind.Inductor||e.Kind==ElementKind.VoltageSource)) branches++;
            double order=Math.Max(1,graph.Nets.Count+branches+active);
            plan._work=order*order*order*Math.Pow(3,active)*(plan._storage.Count>0?80:1);
            if(!double.IsFinite(plan._work)||plan._work>2e7) throw new ArgumentException("Shared transient dense/active-set work budget exceeded. Simplify the network; never skip numerical steps to keep up.");
            int receiverCount=0;
            if(scope!=null) foreach(var channel in scope.Channels) if(channel.Tip.HasValue) receiverCount++;
            int perSample=Math.Max(1,elements.Count+plan._diodes.Count+attached*4+receiverCount);
            plan._capacity=Math.Min(capacity,2000000/perSample);
            if(plan._capacity<2) throw new ArgumentException("Shared transient exceeds the two-million-element-sample history budget.");
            if(scope!=null) foreach(var c in scope.Channels) if(c.Tip.HasValue&&!allowPartialScopeHistory
                &&Math.Ceiling(10*scope.Settings.SecondsPerDivision/step)+2>plan._capacity)
                throw new ArgumentException("Scope display window does not fit the validated history budget; reduce time/div or simplify the network.");
            plan.FiniteSourceClock=new GeneratorBoundaryClockPlan(plan.SourceTimeline,0,duration,step);
            return plan;
        }
        public TransientSession StartSession(bool continuous=false)
        { return new TransientSession(_elements,_graph,_drives,_step,_duration,IntegrationMethod.BackwardEuler,_diodes,_capacity,_supply,_thermal,_generator,_storage,continuous,_scope,SourceTimeline,Fidelity,_adaptive,_initialState); }
        /// <summary>Bounded full-record acquisition using the SAME session kernel
        /// as paced Play/Pause. Protection/readbacks are returned only on request.</summary>
        public TransientResult Run(out DcPowerSupply finalSupply)
        {
            finalSupply=null;
            double count=MinimumStepsAtCeiling;
            if(!double.IsFinite(count)||count<1||count>20000||count+1>_capacity||count*_work>2e8)
                return new TransientResult {FailureDetail="Batch acquisition exceeds full-record sample or dense/active-set work budget. Shorten the record or use shared-clock Play; do not undersample."};
            var session=StartSession(); session.Play();
            while(session.State==SimulationRunState.Running)
            {
                if(session.AcceptedSteps>=Math.Min(20000,_capacity-1)
                    ||(session.AcceptedSteps+session.RejectedSteps)*(_adaptive?3:1)*_work>2e8)
                {
                    session.Stop(); finalSupply=session.SupplySnapshot();
                    var refused=session.Snapshot(); refused.Ok=false;
                    refused.FailureDetail="Adaptive batch exhausted its full-record sample/work budget before the requested end. No truncated record is presented as complete; shorten the record or use paced Play.";
                    return refused;
                }
                int remaining=(int)Math.Max(1,count-session.AcceptedSteps);
                int available=Math.Min(20000,_capacity-1)-(int)session.AcceptedSteps;
                if(session.Advance(Math.Min(available,Math.Min(1024,remaining)))==0) break;
            }
            finalSupply=session.SupplySnapshot(); return session.Snapshot();
        }
    }
}
