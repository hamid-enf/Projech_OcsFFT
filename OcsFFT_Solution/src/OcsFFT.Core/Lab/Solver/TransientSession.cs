using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public enum SimulationRunState { Ready, Running, Paused, Completed, Stopped, Faulted }

    /// <summary>A resumable, single-owner MNA trajectory. Wall-clock pacing belongs
    /// to a scheduler, never to the integration equations. No WPF dependency.</summary>
    public sealed class TransientSession
    {
        private readonly CircuitGraph _graph=new CircuitGraph();
        private readonly List<LabElement> _elements;
        private readonly List<DiodeElement> _diodes;
        private readonly Dictionary<ComponentInstanceId,Func<double,double>> _drives;
        private Dictionary<ComponentInstanceId,double> _volts,_currents;
        private readonly Queue<double> _times=new Queue<double>();
        private readonly Dictionary<ComponentInstanceId,Queue<double>> _records=new Dictionary<ComponentInstanceId,Queue<double>>();
        private readonly int _capacity;
        private long _ticks;
        private readonly List<ResistorThermalBinding> _thermal=new List<ResistorThermalBinding>();
        private Dictionary<ComponentInstanceId,double> _temperatures=new Dictionary<ComponentInstanceId,double>();
        private DcPowerSupply _supply;
        private int _supplyOffRequested,_generatorOffRequested;
        private bool _generatorOutputsOff;
        private SignalGenerator _generator;
        public void QueueAllGeneratorOutputsOff() { Interlocked.Exchange(ref _generatorOffRequested,1); }
        public SignalGenerator GeneratorSnapshot() { return _generator?.Clone(); }
        /// <summary>Thread-safe front-panel command, applied at the next
        /// accepted electrical step, never by resetting capacitor history.</summary>
        public void QueueAllSupplyOutputsOff() { Interlocked.Exchange(ref _supplyOffRequested,1); }
        public DcPowerSupply SupplySnapshot()
        {
            if(_supply==null) return null; var copy=_supply.Clone();
            foreach(var c in _supply.Channels)
            { var d=copy.Channel(c.Number); d.HasReadback=c.HasReadback; d.MeasuredVoltage=c.MeasuredVoltage; d.MeasuredCurrent=c.MeasuredCurrent; d.Mode=c.Mode; }
            return copy;
        }
        public SimulationRunState State { get; private set; }=SimulationRunState.Ready;
        public string FailureDetail { get; private set; }="";
        public double Time { get; private set; }
        public double StepSeconds { get; }
        public double EndSeconds { get; }
        public IntegrationMethod Method { get; }
        public double EnergySupplied { get; private set; }
        public double EnergyDissipated { get; private set; }
        public double EnergyStored { get; private set; }
        public double InitialEnergyStored { get; private set; }
        public long AcceptedSteps { get { return _ticks; } }
        public int BufferedSamples { get { return _times.Count; } }

        public TransientSession(IList<LabElement> elements,CircuitGraph graph,
            IReadOnlyDictionary<ComponentInstanceId,Func<double,double>> drives,double step,double duration,
            IntegrationMethod method=IntegrationMethod.BackwardEuler,IList<DiodeElement> diodes=null,int capacity=4096,DcPowerSupply supply=null,IReadOnlyList<ResistorThermalBinding> thermal=null,SignalGenerator generator=null)
        {
            if(elements==null||graph==null) throw new ArgumentNullException();
            if(!Finite(step)||!Finite(duration)||step<=0||duration<=0||capacity<2||capacity>20001||!Enum.IsDefined(typeof(IntegrationMethod),method))
                throw new ArgumentException("Finite positive timestep/duration and 2..20001 history samples are required.");
            if((long)capacity*Math.Max(1,elements.Count+(diodes==null?0:diodes.Count))>2000000) throw new ArgumentException("History exceeds two million element samples.");
            StepSeconds=step; EndSeconds=duration; Method=method; _capacity=capacity;
            foreach(var net in graph.Nets) _graph.AddNet(net.Id,net.IsGround);
            _supply=supply==null?null:supply.Clone(); _generator=generator?.Clone();
            _elements=new List<LabElement>(elements); _diodes=diodes==null?new List<DiodeElement>():new List<DiodeElement>(diodes);
            _drives=drives==null?new Dictionary<ComponentInstanceId,Func<double,double>>():new Dictionary<ComponentInstanceId,Func<double,double>>(drives);
            var owners=new HashSet<ComponentInstanceId>();
            foreach(var e in _elements) if(e!=null&&!owners.Add(e.Owner)) throw new ArgumentException("Transient element owners must be unique: "+e.Owner);
            foreach(var diode in _diodes) if(diode==null||!owners.Add(diode.Owner)) throw new ArgumentException("Diode owners must be nonnull and unique across the circuit.");
            if(_supply!=null) foreach(var channel in _supply.Channels)
                if(channel.Connected&&channel.Settings.Enabled&&channel.Settings.NoiseRmsVolts>0&&step>(1+1e-9)/(20*channel.Settings.NoiseKnotRateHz))
                    throw new ArgumentException("Supply noise requires timestep <= 1/(20 * noise knot rate).");
            if(thermal!=null)
            {
                var primitives=new HashSet<ComponentInstanceId>();
                foreach(var binding in thermal)
                {
                    if(binding==null||!primitives.Add(binding.Primitive)||_temperatures.ContainsKey(binding.Owner)) throw new ArgumentException("Duplicate/null thermal binding.");
                    bool found=false; foreach(var e in _elements) if(e!=null&&e.Owner==binding.Primitive&&e.Kind==ElementKind.Resistor) found=true;
                    if(!found) throw new ArgumentException("Thermal binding needs a resistor primitive: "+binding.Primitive);
                    if(step>binding.Model.TimeConstant/20) throw new ArgumentException("Electrothermal split needs timestep <= thermal time constant / 20 for "+binding.Owner);
                    _thermal.Add(binding); _temperatures.Add(binding.Owner,binding.AmbientCelsius);
                }
            }
            foreach(var d in _drives)
            {
                bool found=false; foreach(var e in _elements) if(e!=null&&e.Owner==d.Key&&e.Kind==ElementKind.VoltageSource) found=true;
                if(!found||d.Value==null) throw new ArgumentException("Missing driven voltage source: "+d.Key);
            }
            try
            {
                var live=AtTemperature(TransientSolver.AtTime(_elements,_drives,0));
                List<LabElement> accepted;
                var op=SolveCircuit(live,0,0,_supply,out accepted);
                if(!op.Ok) { Fault(op.FailureDetail); return; }
                live=accepted; var system=op.System; var x=op.X;
                _volts=MnaAssembler.VoltagesAcross(system,x,live); _currents=new Dictionary<ComponentInstanceId,double>();
                foreach(var e in live) if(e!=null) _currents[e.Owner]=TransientSolver.BranchCurrent(system,x,e);
                Record(system,x,live); StoreEnergy(live); InitialEnergyStored=EnergyStored;
            }
            catch(ArgumentException e) { Fault(e.Message); }
            catch(InvalidOperationException e) { Fault(e.Message); }
        }
        public void Play() { if(State==SimulationRunState.Ready||State==SimulationRunState.Paused) State=SimulationRunState.Running; }
        public void Pause() { if(State==SimulationRunState.Running) State=SimulationRunState.Paused; }
        public void Stop() { if(State!=SimulationRunState.Faulted) State=SimulationRunState.Stopped; }
        private void Fault(string detail) { State=SimulationRunState.Faulted; FailureDetail=detail; }
        private static bool Finite(double v) { return !double.IsNaN(v)&&!double.IsInfinity(v); }
        public int Advance(int budget,CancellationToken cancellation=default(CancellationToken))
        {
            if(budget<1||budget>1024) throw new ArgumentOutOfRangeException(nameof(budget));
            int advanced=0;
            while(advanced<budget&&State==SimulationRunState.Running&&!cancellation.IsCancellationRequested)
            {
                double next=Math.Min(EndSeconds,(_ticks+1)*StepSeconds),h=next-Time;
                if(!Finite(next)||h<=0) { Fault("Time resolution exhausted; choose a new origin/timestep. No clock-only advance occurred."); break; }
                try
                {
                    bool generatorSwitchOff=Volatile.Read(ref _generatorOffRequested)!=0;
                    var live=AtTemperature(TransientSolver.AtTime(_elements,_drives,next));
                    if(_generatorOutputsOff||generatorSwitchOff) ApplyGeneratorOff(live);
                    var candidateSupply=_supply==null?null:_supply.Clone();
                    bool switchOff=Volatile.Read(ref _supplyOffRequested)!=0;
                    if(switchOff&&candidateSupply!=null) foreach(var channel in candidateSupply.Channels) channel.Configure(channel.Settings.WithEnabled(false));
                    List<LabElement> accepted;
                    var op=SolveCircuit(live,h,next,candidateSupply,out accepted);
                    if(!op.Ok) { Fault(op.FailureDetail); break; }
                    live=accepted; var sys=op.System; var x=op.X;
                    foreach(double v in x) if(!Finite(v)) throw new InvalidOperationException("Nonfinite solver answer refused.");
                    if(cancellation.IsCancellationRequested) break;
                    var volts=MnaAssembler.VoltagesAcross(sys,x,live); var currents=new Dictionary<ComponentInstanceId,double>();
                    double supplied=0,dissipated=0;
                    foreach(var e in live) if(e!=null)
                    {
                        double v=volts[e.Owner],old; if(!_volts.TryGetValue(e.Owner,out old)) old=v;
                        double i=e.Kind==ElementKind.Capacitor?TransientSolver.CapacitorCurrent(sys,e,v):TransientSolver.BranchCurrent(sys,x,e);
                        currents[e.Owner]=i;
                        if(e.Kind==ElementKind.Resistor) dissipated+=(v*v+old*old)*.5*e.Conductance*h;
                        else if(e.Kind==ElementKind.VoltageSource) { double previous; if(!_currents.TryGetValue(e.Owner,out previous)) previous=i; supplied-=(v+old)*.5*(i+previous)*.5*h; }
                        else if(e.Kind==ElementKind.CurrentSource) supplied+=(v+old)*.5*e.Source.Typ*h;
                    }
                    var nextTemperatures=new Dictionary<ComponentInstanceId,double>(_temperatures);
                    foreach(var binding in _thermal)
                    {
                        double voltage=volts[binding.Primitive],resistance=0;
                        foreach(var e in live) if(e!=null&&e.Owner==binding.Primitive) { resistance=e.Primary.Typ; break; }
                        double power=voltage*voltage/resistance;
                        nextTemperatures[binding.Owner]=binding.Model.Advance(_temperatures[binding.Owner],binding.AmbientCelsius,power,h);
                        double oldResistance=binding.AtTemperature(_temperatures[binding.Owner]).Typ;
                        double nextResistance=binding.AtTemperature(nextTemperatures[binding.Owner]).Typ;
                        if(Math.Abs(nextResistance-oldResistance)>oldResistance*.01)
                            throw new InvalidOperationException("Electrothermal resistance changes by more than 1% per step for "+binding.Owner+"; reduce timestep. No clock/thermal state committed.");
                    }
                    if(cancellation.IsCancellationRequested) break;
                    // Commit one accepted step atomically. A failed/cancelled
                    // solve does not move the clock or replace C/L histories.
                    _temperatures=nextTemperatures;
                    if(switchOff) Interlocked.Exchange(ref _supplyOffRequested,0);
                    if(generatorSwitchOff)
                    {
                        _generatorOutputsOff=true; Interlocked.Exchange(ref _generatorOffRequested,0);
                        if(_generator!=null) foreach(var channel in _generator.Channels) channel.Configure(channel.Settings.WithEnabled(false));
                    }
                    _supply=candidateSupply; _volts=volts; _currents=currents; Time=next; _ticks++; advanced++;
                    EnergySupplied+=supplied; EnergyDissipated+=dissipated;
                    Record(sys,x,live); StoreEnergy(live);
                    if(Time>=EndSeconds) State=SimulationRunState.Completed;
                }
                catch(ArgumentException e) { Fault(e.Message); }
                catch(InvalidOperationException e) { Fault(e.Message); }
            }
            return advanced;
        }
        private void ApplyGeneratorOff(List<LabElement> live)
        {
            if(_generator==null) return;
            foreach(var c in _generator.Channels) if(c.Connected)
                for(int i=0;i<live.Count;i++) if(live[i]!=null&&live[i].Owner==GeneratorNetwork.SourceOwner(c.Number))
                {
                    var e=live[i];
                    live[i]=new LabElement(e.Owner,ElementKind.Resistor,e.NetA,e.NetB,
                        ParameterSpec.Exact("Roff","ohm",1e6,new Provenance(SourceKind.Estimated,"Generator OFF leakage equivalent; Cout and explicit return bonds remain connected",uncertaintyPct:100)));
                    break;
                }
        }
        private List<LabElement> AtTemperature(List<LabElement> live)
        {
            foreach(var binding in _thermal)
                for(int i=0;i<live.Count;i++) if(live[i]!=null&&live[i].Owner==binding.Primitive)
                {
                    var old=live[i]; live[i]=new LabElement(old.Owner,old.Kind,old.NetA,old.NetB,binding.AtTemperature(_temperatures[binding.Owner])); break;
                }
            return live;
        }
        private OperatingPointResult SolveCircuit(List<LabElement> live,double h,double timeSeconds,DcPowerSupply supply,out List<LabElement> accepted)
        {
            List<LabElement> last=null;
            Func<IList<LabElement>,OperatingPointResult> solve=candidate=>
            {
                AssemblyFailure failure; string detail;
                var system=h==0?MnaAssembler.AssembleDc(candidate,_graph,out failure,out detail)
                    :MnaAssembler.AssembleTransient(candidate,_graph,h,Method,_volts,_currents,out failure,out detail);
                if(system==null) return new OperatingPointResult {FailureDetail=detail};
                var x=TransientSolver.SolveDrivenSystem(system,_diodes,out detail);
                last=new List<LabElement>(candidate);
                return new OperatingPointResult {Ok=x!=null,X=x,System=system,FailureDetail=detail};
            };
            var result=supply==null?solve(live):DcSupplyNetwork.Solve(_graph,live,_diodes,supply,solve,timeSeconds);
            accepted=last??live; return result;
        }
        private void StoreEnergy(IList<LabElement> live)
        {
            double energy=0;
            foreach(var e in live) if(e!=null)
            {
                if(e.Kind==ElementKind.Capacitor) energy+=.5*e.Primary.Typ*_volts[e.Owner]*_volts[e.Owner];
                else if(e.Kind==ElementKind.Inductor) energy+=.5*e.Primary.Typ*_currents[e.Owner]*_currents[e.Owner];
            }
            EnergyStored=energy;
        }
        private void Record(MnaSystem sys,double[] x,IList<LabElement> live)
        {
            _times.Enqueue(Time); if(_times.Count>_capacity) _times.Dequeue();
            foreach(var e in _elements) if(e!=null) Append(e.Owner,TransientSolver.ElementVoltage(sys,x,e));
            foreach(var d in _diodes) Append(d.Owner,d.VoltageAcross(x,sys));
        }
        private void Append(ComponentInstanceId id,double value)
        {
            Queue<double> q; if(!_records.TryGetValue(id,out q)) { q=new Queue<double>(); _records.Add(id,q); }
            q.Enqueue(value); if(q.Count>_capacity) q.Dequeue();
        }
        public TransientResult Snapshot()
        {
            var result=new TransientResult {Ok=State!=SimulationRunState.Faulted,FailureDetail=FailureDetail,Time=_times.ToArray(),
                StepSeconds=StepSeconds,Method=Method,InitialEnergyStored=InitialEnergyStored,EnergySupplied=EnergySupplied,EnergyDissipated=EnergyDissipated,EnergyStored=EnergyStored,
                EnergyImbalance=EnergySupplied-EnergyDissipated-(EnergyStored-InitialEnergyStored)};
            foreach(var pair in _temperatures) result.TemperatureCelsiusByComponent.Add(pair.Key,pair.Value);
            foreach(var pair in _records) result.VoltageByComponent.Add(pair.Key,pair.Value.ToArray());
            return result;
        }
    }
}
