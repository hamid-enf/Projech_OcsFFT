using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public enum SimulationRunState { Ready, Running, Paused, Completed, Stopped, Faulted }

    /// <summary>A resumable, single-owner MNA trajectory. Wall-clock pacing belongs
    /// to a scheduler, never to the integration equations. No WPF dependency.</summary>
    public sealed partial class TransientSession
    {
        private readonly CircuitGraph _graph=new CircuitGraph();
        private readonly List<LabElement> _elements;
        private readonly List<DiodeElement> _diodes;
        private readonly object _elementLawGate=new object();
        private readonly Dictionary<ComponentInstanceId,Func<double,double>> _drives;
        private Dictionary<ComponentInstanceId,double> _volts,_currents;
        private readonly Queue<long> _retainedStepIndices=new Queue<long>();
        private readonly Queue<double> _times=new Queue<double>();
        private readonly Dictionary<ComponentInstanceId,Queue<double>> _records=new Dictionary<ComponentInstanceId,Queue<double>>();
        private readonly int _capacity;
        private readonly BenchOscilloscope _scope;
        private GeneratorTimeline _sourceTimeline;
        public BenchModelFidelity Fidelity { get; }
        public TransientInitialState InitialState { get; }
        public bool UsesErrorControl { get; private set; }
        public long RejectedSteps { get; private set; }
        public double LastErrorRatio { get; private set; }
        private double _adaptiveCeiling,_adaptiveTrial;
        private int _rejectionStreak;
        private readonly object _generatorEditLock=new object();
        private SignalGenerator _pendingGenerator;
        private double _pendingGeneratorStep;
        private double _stepOrigin;
        private long _stepOriginTicks;
        private Dictionary<int,ScopeReceiverState> _receiverStates=new Dictionary<int,ScopeReceiverState>();
        private readonly Dictionary<int,Queue<double>> _receiverRecords=new Dictionary<int,Queue<double>>();
        /// <summary>Guards ONLY the retained-history queues and their lazy
        /// dictionaries (_times, _retainedStepIndices, _records,
        /// _receiverRecords) plus the scope-history append/snapshot pair.
        /// Record() runs on the advance worker while Snapshot() may be called
        /// from another thread; without this gate a reader could observe a
        /// half-enqueued step (Queue count changed mid-enumeration) and the
        /// UI's "solver fault" path would discard an accepted trajectory.
        /// No solve, no allocation-heavy work and no other lock is held under
        /// this gate, so it cannot participate in a lock cycle.</summary>
        private readonly object _historyGate=new object();
        private long _ticks;
        private ScopeHistoryStore _scopeHistory;
        private IReadOnlyList<TransientBranchState> _branchStates=Array.Empty<TransientBranchState>();
        private TransientInstantaneousBalance _instantaneousBalance;
        private TransientStepWork _lastStepWork;
        private TransientWorkLedger _workLedger;
        private readonly List<NonlinearStorageBinding> _storage=new List<NonlinearStorageBinding>();
        private readonly List<ResistorThermalBinding> _thermal=new List<ResistorThermalBinding>();
        // AtTime replaces entries without reordering; supply candidates append
        // their primitives after this prefix. Accepted lists retain these rows.
        private readonly Dictionary<ComponentInstanceId,int> _primitivePositions=new Dictionary<ComponentInstanceId,int>();
        private readonly Dictionary<ComponentInstanceId,NonlinearStorageBinding> _storageByPrimitive=new Dictionary<ComponentInstanceId,NonlinearStorageBinding>();
        private Dictionary<ComponentInstanceId,double> _temperatures=new Dictionary<ComponentInstanceId,double>();
        private DcPowerSupply _supply;
        private int _supplyOffRequested,_generatorOffRequested;
        private bool _generatorOutputsOff;
        private SignalGenerator _generator;
        /// <summary>Only constitutive source-law edits are live. Topology and
        /// storage changes require recompilation; refusing them preserves the
        /// accepted trajectory. The physical clock and C/L histories never reset.</summary>
        public void QueueGeneratorEdit(SignalGenerator candidate)
        {
            if(candidate==null||_generator==null) throw new ArgumentException("No generator is attached to this session.");
            var copy=candidate.Clone(); double maximum=MaximumStepSeconds;
            List<LabElement> validationElements;
            lock(_elementLawGate)
            {
                validationElements=new List<LabElement>(_elements);
                foreach(var scheduled in _scheduledChanges) validationElements.Add(scheduled.Replacement());
            }
            foreach(var channel in copy.Channels)
            {
                var old=_generator.Channel(channel.Number); var a=old.Settings; var b=channel.Settings;
                if(!Nullable.Equals(old.Positive,channel.Positive)||!Nullable.Equals(old.Negative,channel.Negative)
                    ||a.Enabled!=b.Enabled||a.BondNegative!=b.BondNegative||a.OutputResistance!=b.OutputResistance||a.OutputCapacitanceFarads!=b.OutputCapacitanceFarads)
                    throw new ArgumentException("Live Apply preserves connections, enable state, output impedance, capacitance and bonds. Stop before changing those settings.");
                if(channel.Connected&&b.Enabled)
                {
                    BenchFrequencyPolicy.Validate(b,Fidelity);
                    maximum=Math.Min(maximum,b.MaximumStepSeconds());
                    foreach(var element in validationElements) if(element!=null) { element.CheckRange(b.MinimumFrequencyHz); element.CheckRange(Math.Max(b.MaximumFrequencyHz,b.NoiseRmsVolts>0?b.NoiseKnotRateHz:0)); }
                    foreach(var binding in _storage) { binding.Model.CheckFrequency(b.MinimumFrequencyHz); binding.Model.CheckFrequency(Math.Max(b.MaximumFrequencyHz,b.NoiseRmsVolts>0?b.NoiseKnotRateHz:0)); }
                }
            }
            lock(_generatorEditLock) { _pendingGenerator=copy; _pendingGeneratorStep=maximum; }
        }
        public void QueueAllGeneratorOutputsOff() { if(_generator!=null) Interlocked.Exchange(ref _generatorOffRequested,1); }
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
        public CircuitReferenceDomains ReferenceDomains { get; private set; }
        public double Time { get; private set; }
        public double StepSeconds { get; private set; }
        public double LastAcceptedStepSeconds { get; private set; }
        public double MaximumStepSeconds { get { return UsesErrorControl?_adaptiveCeiling:StepSeconds; } }
        /// <summary>Exclusive-owner paused refinement. It never loosens an
        /// instrument/source sampling limit, rewinds physical time or clears
        /// storage, receiver, thermal or event state. Raising a ceiling needs
        /// a separately validated plan; a larger request here retains the
        /// existing conservative ceiling.</summary>
        public bool RefineMaximumStep(double maximumSeconds)
        {
            if(State!=SimulationRunState.Ready&&State!=SimulationRunState.Paused)
                throw new InvalidOperationException("Refine the integration ceiling only on a ready or exclusively owned paused session.");
            if(!double.IsFinite(maximumSeconds)||maximumSeconds<=0)
                throw new ArgumentException("A finite positive integration ceiling is required.");
            if(maximumSeconds>=MaximumStepSeconds) return false;
            if(!double.IsFinite(Time+maximumSeconds)||Time+maximumSeconds<=Time)
                throw new ArgumentException("The refined integration ceiling cannot advance the current physical time representation.");
            if(UsesErrorControl)
            {
                _adaptiveCeiling=maximumSeconds;
                _adaptiveTrial=Math.Min(_adaptiveTrial,maximumSeconds);
            }
            StepSeconds=Math.Min(StepSeconds,maximumSeconds);
            _stepOrigin=Time;
            _stepOriginTicks=_ticks;
            lock(_generatorEditLock)
                if(_pendingGenerator!=null) _pendingGeneratorStep=Math.Min(_pendingGeneratorStep,maximumSeconds);
            return true;
        }
        public double EndSeconds { get; }
        public bool IsContinuous { get; }
        public IntegrationMethod Method { get; }
        public double EnergySupplied { get; private set; }
        public double EnergyDissipated { get; private set; }
        public double EnergyStored { get; private set; }
        public double InitialEnergyStored { get; private set; }
        public long AcceptedSteps { get { return _ticks; } }
        public int BufferedSamples { get { lock(_historyGate) return _times.Count; } }

        public TransientSession(IList<LabElement> elements,CircuitGraph graph,
            IReadOnlyDictionary<ComponentInstanceId,Func<double,double>> drives,double step,double duration,
            IntegrationMethod method=IntegrationMethod.BackwardEuler,IList<DiodeElement> diodes=null,int capacity=4096,DcPowerSupply supply=null,IReadOnlyList<ResistorThermalBinding> thermal=null,SignalGenerator generator=null,IReadOnlyList<NonlinearStorageBinding> storage=null,bool continuous=false,BenchOscilloscope scope=null,GeneratorTimeline sourceTimeline=null,BenchModelFidelity fidelity=BenchModelFidelity.ConservativeBreadboard,bool adaptive=false,TransientInitialState initialState=TransientInitialState.DcEquilibrium)
        {
            if(elements==null||graph==null) throw new ArgumentNullException();
            if(!Enum.IsDefined(typeof(TransientInitialState),initialState)) throw new ArgumentException("Unknown transient initial-state contract.");
            InitialState=initialState;
            if(initialState==TransientInitialState.UnenergizedStorage&&method!=IntegrationMethod.BackwardEuler)
                throw new ArgumentException("Unenergized storage currently requires backward Euler; initial capacitor derivatives are not synthesized for trapezoidal history.");
            if(!Enum.IsDefined(typeof(BenchModelFidelity),fidelity)) throw new ArgumentException("Unknown model fidelity contract.");
            if(!Finite(step)||!Finite(duration)||step<=0||duration<=0||capacity<2||capacity>20001||!Enum.IsDefined(typeof(IntegrationMethod),method))
                throw new ArgumentException("Finite positive timestep/duration and 2..20001 history samples are required.");
            int receivers=0; if(scope!=null) foreach(var channel in scope.Channels) if(channel.Tip.HasValue) receivers++;
            if((long)capacity*Math.Max(1,elements.Count+(diodes==null?0:diodes.Count)+receivers)>2000000) throw new ArgumentException("History exceeds two million element samples.");
            foreach(var element in elements) if(element?.PinCarrier!=null&&method!=IntegrationMethod.BackwardEuler)
                throw new ArgumentException("Independent PIN carrier state supports BE only; no synthesized trapezoidal carrier history.");
            PinCarrierSamplingPolicy.Create(elements,duration).ValidateFixedStep(step);
            storage=JunctionStorageNetwork.Bindings(elements,storage);
            _scope=scope?.Clone(); _sourceTimeline=sourceTimeline; Fidelity=fidelity;
            IsContinuous=continuous; StepSeconds=step; EndSeconds=duration; Method=method; _capacity=capacity;
            _graph.CopySolverReferencePolicy(graph);
            foreach(var net in graph.Nets) _graph.AddNet(net.Id,net.IsGround);
            _supply=supply==null?null:supply.Clone(); _generator=generator?.Clone();
            _elements=new List<LabElement>(elements); _diodes=diodes==null?new List<DiodeElement>():new List<DiodeElement>(diodes);
            _drives=drives==null?new Dictionary<ComponentInstanceId,Func<double,double>>():new Dictionary<ComponentInstanceId,Func<double,double>>(drives);
            var owners=new HashSet<ComponentInstanceId>();
            for (int i = 0; i < _elements.Count; i++)
            {
                var e = _elements[i];
                if (e == null) continue;
                if (!owners.Add(e.Owner)) throw new ArgumentException("Transient element owners must be unique: "+e.Owner);
                _primitivePositions.Add(e.Owner, i);
            }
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
                    int position;
                    bool found=_primitivePositions.TryGetValue(binding.Primitive,out position)&&_elements[position].Kind==ElementKind.Resistor;
                    if(!found) throw new ArgumentException("Thermal binding needs a resistor primitive: "+binding.Primitive);
                    if(step>binding.Model.TimeConstant/20) throw new ArgumentException("Electrothermal split needs timestep <= thermal time constant / 20 for "+binding.Owner);
                    _thermal.Add(binding); _temperatures.Add(binding.Owner,binding.AmbientCelsius);
                }
            }
            if(storage!=null)
            {
                if(storage.Count>0&&method!=IntegrationMethod.BackwardEuler) throw new ArgumentException("Nonlinear Q/flux storage requires backward Euler.");
                var bound=new HashSet<ComponentInstanceId>();
                foreach(var binding in storage)
                {
                    if(binding==null||!bound.Add(binding.Primitive)) throw new ArgumentException("Null/duplicate nonlinear storage binding.");
                    int position;
                    bool found=_primitivePositions.TryGetValue(binding.Primitive,out position)&&_elements[position].Kind==binding.Model.Kind&&_elements[position].Primary.Typ==binding.Nominal.Typ;
                    if(!found) throw new ArgumentException("Nonlinear storage binding conflicts with primitive: "+binding.Primitive);
                    _storage.Add(binding);
                    _storageByPrimitive.Add(binding.Primitive,binding);
                }
            }
            bool storagePresent=false;
            foreach(var element in _elements) if(element!=null&&(element.Kind==ElementKind.Capacitor||element.Kind==ElementKind.Inductor)) storagePresent=true;
            UsesErrorControl=adaptive&&storagePresent&&method==IntegrationMethod.BackwardEuler;
            _adaptiveCeiling=step; _adaptiveTrial=step;
            foreach(var d in _drives)
            {
                int position;
                bool found=_primitivePositions.TryGetValue(d.Key,out position)&&_elements[position].Kind==ElementKind.VoltageSource;
                if(!found||d.Value==null) throw new ArgumentException("Missing driven voltage source: "+d.Key);
            }
            if(_sourceTimeline!=null) foreach(var channel in _sourceTimeline.Channels)
            {
                int position;
                var owner=GeneratorNetwork.SourceOwner(channel.Key);
                if(!_primitivePositions.TryGetValue(owner,out position)||_elements[position].Kind!=ElementKind.VoltageSource||!_drives.ContainsKey(owner))
                    throw new ArgumentException("Source timeline has no matching compiled driven voltage primitive: "+owner);
            }
            try
            {
                var live=AtTemperature(TransientSolver.AtTime(_elements,_drives,0));
                List<LabElement> accepted;
                var initialSupply=_supply?.Clone();
                var op=SolveCircuit(live,0,0,initialSupply,out accepted);
                if(!op.Ok) { Fault(op.FailureDetail); return; }
                live=accepted; var system=op.System; var x=op.X;
                var volts=MnaAssembler.VoltagesAcross(system,x,live); var currents=new Dictionary<ComponentInstanceId,double>();
                foreach(var e in live) if(e!=null) currents[e.Owner]=InitialState==TransientInitialState.UnenergizedStorage&&(e.Kind==ElementKind.Inductor||e.Kind==ElementKind.Capacitor)?0:TransientSolver.BranchCurrent(system,x,e);
                double energy=StoredEnergy(live,volts,currents);
                _receiverStates=PrepareReceiverStates(0,volts);
                _branchStates=PrepareBranchStates(0,live,system,x,volts,currents);
                _instantaneousBalance=new TransientInstantaneousBalance(_branchStates);
                _thermalStates=PrepareThermalStates(0,_temperatures,live,volts,currents);
                if(_thermalStates.Count>0) _thermalHistory=new TransientThermalHistory(_capacity,new TransientThermalHistoryRecord(_thermalStates,null));
                _volts=volts; _currents=currents; _supply=initialSupply; EnergyStored=energy; InitialEnergyStored=energy;
                Record(system,x,live);
            }
            catch(ArgumentException e) { Fault(e.Message); }
            catch(InvalidOperationException e) { Fault(e.Message); }
        }
        public void Play() { if(State==SimulationRunState.Ready||State==SimulationRunState.Paused) State=SimulationRunState.Running; }
        public void Pause() { if(State==SimulationRunState.Running) State=SimulationRunState.Paused; }
        public void Stop() { if(State!=SimulationRunState.Faulted) State=SimulationRunState.Stopped; }
        private void Fault(string detail) { State=SimulationRunState.Faulted; FailureDetail=detail; }
        private static bool Finite(double v) { return !double.IsNaN(v)&&!double.IsInfinity(v); }
        /// <summary>Next attempted physical boundary, including pending source
        /// refinement, scheduled law boundaries and a bounded record end.
        /// Read only with exclusive session ownership, like Snapshot.</summary>
        public double NextAttemptTimeSeconds
        {
            get
            {
                SignalGenerator edit;
                double interval,ceiling;
                return PrepareNextAttempt(out edit,out interval,out ceiling);
            }
        }
        private double PrepareNextAttempt(out SignalGenerator edit,out double candidateStep,out double editStepCeiling)
        {
            lock(_generatorEditLock) { edit=_pendingGenerator; candidateStep=edit==null?StepSeconds:_pendingGeneratorStep; }
            editStepCeiling=candidateStep;
            if(UsesErrorControl) candidateStep=Math.Min(candidateStep,_adaptiveTrial);
            double scheduled=UsesErrorControl||edit!=null?Time+candidateStep:_stepOrigin+(_ticks-_stepOriginTicks+1)*StepSeconds;
            double next=IsContinuous?scheduled:Math.Min(EndSeconds,scheduled);
            foreach(var change in _scheduledChanges) if(change.TimeSeconds>Time) { next=Math.Min(next,change.TimeSeconds); break; }
            return ClipToGeneratorBoundary(next,edit);
        }
        public int Advance(int budget,CancellationToken cancellation=default(CancellationToken),double? acceptedTimeLimit=null)
        {
            if(acceptedTimeLimit.HasValue&&(!Finite(acceptedTimeLimit.Value)||acceptedTimeLimit.Value<0))
                throw new ArgumentException("Accepted-time limit must be finite and nonnegative.");
            if(budget<1||budget>1024) throw new ArgumentOutOfRangeException(nameof(budget));
            int advanced=0;
            while(advanced<budget&&State==SimulationRunState.Running&&!cancellation.IsCancellationRequested)
            {
                SignalGenerator edit; double candidateStep,editStepCeiling;
                double next=PrepareNextAttempt(out edit,out candidateStep,out editStepCeiling);
                double scheduled=UsesErrorControl||edit!=null?Time+candidateStep:_stepOrigin+(_ticks-_stepOriginTicks+1)*StepSeconds;
                // A pacing request is only a ceiling on work already due. It
                // must not clip an electrical step to a UI/wall-clock instant.
                if(acceptedTimeLimit.HasValue&&Finite(next)&&next>acceptedTimeLimit.Value) break;
                double h=next-Time;
                if(!Finite(next)||h<=0) { Fault("Time resolution exhausted; choose a new origin/timestep. No clock-only advance occurred."); break; }
                try
                {
                    bool generatorSwitchOff=Volatile.Read(ref _generatorOffRequested)!=0;
                    var candidateDrives=_drives; GeneratorTimeline candidateTimeline=_sourceTimeline;
                    long candidateTimelineRevision=edit==null?_generatorTimelineRevision:checked(_generatorTimelineRevision+1);
                    if(edit!=null)
                    {
                        candidateTimeline=new GeneratorTimeline(edit);
                        candidateDrives=new Dictionary<ComponentInstanceId,Func<double,double>>(_drives);
                        foreach(var channel in edit.Channels) if(channel.Connected&&channel.Settings.Enabled)
                            candidateDrives[GeneratorNetwork.SourceOwner(channel.Number)]=candidateTimeline.Drive(channel.Number);
                    }
                    var candidateElements=_elements;
                    var dueChanges=new List<TransientScheduledChange>();
                    foreach(var change in _scheduledChanges) if(change.TimeSeconds<=Time) dueChanges.Add(change); else break;
                    if(dueChanges.Count>0)
                    {
                        candidateElements=new List<LabElement>(_elements);
                        if(ReferenceEquals(candidateDrives,_drives)) candidateDrives=new Dictionary<ComponentInstanceId,Func<double,double>>(_drives);
                        foreach(var change in dueChanges)
                        {
                            candidateElements[_primitivePositions[change.Owner]]=change.Replacement();
                            candidateDrives.Remove(change.Owner);
                        }
                    }
                    var live=AtTemperature(ElementsAtIntervalEnd(candidateElements,candidateDrives,next,candidateTimeline,_generatorOutputsOff||generatorSwitchOff));
                    if(_generatorOutputsOff||generatorSwitchOff) ApplyGeneratorOff(live);
                    var candidateSupply=_supply==null?null:_supply.Clone();
                    bool switchOff=Volatile.Read(ref _supplyOffRequested)!=0;
                    if(switchOff&&candidateSupply!=null) foreach(var channel in candidateSupply.Channels) channel.Configure(channel.Settings.WithEnabled(false));
                    List<LabElement> accepted;
                    var op=SolveCircuit(live,h,next,candidateSupply,out accepted,cancellation);
                    if(cancellation.IsCancellationRequested) break;
                    if(!op.Ok)
                    {
                        if(UsesErrorControl&&_rejectionStreak<32)
                        {
                            RejectedSteps++; _rejectionStreak++;
                            _adaptiveTrial=h*.5;
                            if(Time+_adaptiveTrial>Time) continue;
                        }
                        Fault(op.FailureDetail); break;
                    }
                    double errorRatio=0;
                    if(UsesErrorControl)
                    {
                        double middle=Time+h*.5;
                        if(middle<=Time||middle>=next) throw new InvalidOperationException("Adaptive trial exhausted representable physical time.");
                        var halfLive=AtTemperature(ElementsAtIntervalEnd(candidateElements,candidateDrives,middle,candidateTimeline,_generatorOutputsOff||generatorSwitchOff));
                        if(_generatorOutputsOff||generatorSwitchOff) ApplyGeneratorOff(halfLive);
                        var halfSupply=_supply?.Clone();
                        if(switchOff&&halfSupply!=null) foreach(var channel in halfSupply.Channels) channel.Configure(channel.Settings.WithEnabled(false));
                        List<LabElement> halfAccepted;
                        var half=SolveCircuit(halfLive,h*.5,middle,halfSupply,out halfAccepted,cancellation);
                        if(cancellation.IsCancellationRequested) break;
                        OperatingPointResult refined=null;
                        if(half.Ok)
                        {
                            var halfVolts=MnaAssembler.VoltagesAcross(half.System,half.X,halfAccepted);
                            var halfCurrents=TransientErrorControl.Currents(halfAccepted,half);
                            foreach(var binding in _storage) if(binding.Model.Kind==ElementKind.Capacitor)
                            {
                                int position=_primitivePositions[binding.Primitive];
                                var element=halfLive[position];
                                halfCurrents[binding.Primitive]=(binding.Model.Storage(element.Primary.Typ,halfVolts[binding.Primitive])-binding.Model.Storage(element.Primary.Typ,_volts[binding.Primitive]))/(h*.5);
                            }
                            List<LabElement> refinedAccepted;
                            refined=SolveCircuit(live,h*.5,next,halfSupply,out refinedAccepted,cancellation,halfVolts,halfCurrents);
                            if(candidateSupply!=null&&halfSupply!=null)
                                foreach(var channel in candidateSupply.Channels)
                                    if(channel.Trip!=halfSupply.Channel(channel.Number).Trip) { refined=new OperatingPointResult {FailureDetail="Trial protection histories disagree; refine the interval."}; break; }
                        }
                        if(cancellation.IsCancellationRequested) break;
                        errorRatio=TransientErrorControl.Ratio(live,op,refined);
                        if(errorRatio>1)
                        {
                            RejectAdaptiveTrial(h,errorRatio);
                            continue;
                        }
                    }
                    live=accepted; var sys=op.System; var x=op.X;
                    foreach(double v in x) if(!Finite(v)) throw new InvalidOperationException("Nonfinite solver answer refused.");
                    if(cancellation.IsCancellationRequested) break;
                    var volts=MnaAssembler.VoltagesAcross(sys,x,live); var currents=new Dictionary<ComponentInstanceId,double>();
                    double supplied=0,dissipated=0;
                    foreach(var e in live) if(e!=null)
                    {
                        double v=volts[e.Owner],old; if(!_volts.TryGetValue(e.Owner,out old)) old=v;
                        double i=e.Kind==ElementKind.Capacitor?TransientSolver.CapacitorCurrent(sys,e,v):TransientSolver.BranchCurrent(sys,x,e);
                        NonlinearStorageBinding storage;
                        if(e.Kind==ElementKind.Capacitor&&_storageByPrimitive.TryGetValue(e.Owner,out storage))
                            i=(storage.Model.Storage(e.Primary.Typ,v)-storage.Model.Storage(e.Primary.Typ,old))/h;
                        currents[e.Owner]=i;
                        if(e.Kind==ElementKind.Resistor) dissipated+=(v*v+old*old)*.5*e.Conductance*h;
                        else if(e.Kind==ElementKind.VoltageSource) { double previous; if(!_currents.TryGetValue(e.Owner,out previous)) previous=i; supplied-=(v+old)*.5*(i+previous)*.5*h; }
                        else if(e.Kind==ElementKind.CurrentSource) supplied-=(v+old)*.5*e.Source.Typ*h;
                    }
                    foreach(var diode in _diodes)
                    {
                        double voltage=diode.VoltageAcross(x,sys);
                        if(diode.Pin!=null)
                        {
                            dissipated+=diode.Pin.Law.Accepted(voltage,diode.Pin.Charge(sys,x)).DissipationWatts*h;
                            continue;
                        }

                        double current=diode.Model.Current(voltage,out _);
                        currents[diode.Owner]=current;

                        // Ordinary non-PIN diodes have no separate storage
                        // state in the legacy energy accumulator. Integrate
                        // terminal absorbed power from the accepted endpoints.
                        TransientBranchState previous=null;
                        for(int b=0;b<_branchStates.Count;b++)
                            if(_branchStates[b].Owner==diode.Owner)
                            { previous=_branchStates[b]; break; }
                        if(previous==null)
                            throw new InvalidOperationException("The previous accepted diode state is missing: "+diode.Owner);
                        dissipated+=(previous.AbsorbedPowerWatts+voltage*current)*.5*h;
                    }
                    var nextTemperatures=new Dictionary<ComponentInstanceId,double>(_temperatures);
                    double thermalErrorRatio=0;
                    foreach(var binding in _thermal)
                    {
                        double voltage=volts[binding.Primitive];
                        // Resistors have no MNA branch unknown. BranchCurrent returns
                        // zero for them; heat must use the solved primitive resistance.
                        double power=voltage*voltage/live[_primitivePositions[binding.Primitive]].Primary.Typ;
                        nextTemperatures[binding.Owner]=binding.Model.Advance(_temperatures[binding.Owner],binding.AmbientCelsius,power,h);
                        double oldResistance=binding.AtTemperature(_temperatures[binding.Owner]).Typ;
                        double nextResistance=binding.AtTemperature(nextTemperatures[binding.Owner]).Typ;
                        thermalErrorRatio=Math.Max(thermalErrorRatio,Math.Abs(nextResistance-oldResistance)/(oldResistance*.01));
                    }
                    if(thermalErrorRatio>1)
                    {
                        if(UsesErrorControl) { RejectAdaptiveTrial(h,thermalErrorRatio); continue; }
                        throw new InvalidOperationException("Electrothermal resistance changes by more than 1% per step; reduce timestep. No clock/thermal state committed.");
                    }
                    errorRatio=Math.Max(errorRatio,thermalErrorRatio);
                    double storedEnergy=StoredEnergy(live,volts,currents);
                    var nextReceivers=PrepareReceiverStates(next,volts);
                    var nextBranchStates=PrepareBranchStates(next,live,sys,x,volts,currents);
                    var nextInstantaneousBalance=new TransientInstantaneousBalance(nextBranchStates);
                    var nextStepWork=nextBranchStates.Count==0?null:new TransientStepWork(_branchStates,nextBranchStates,Method,
                        dueChanges.Count>0||edit!=null||switchOff||generatorSwitchOff
                        ||StartsAtGeneratorBoundary(candidateTimeline,edit!=null,_generatorOutputsOff||generatorSwitchOff));
                    var nextWorkLedger=nextStepWork==null?null:new TransientWorkLedger(_workLedger,nextStepWork);
                    var nextThermalStep=PrepareThermalStep(next,nextTemperatures,live,volts,currents,nextStepWork);
                    var nextThermalLedger=nextThermalStep==null?null:new TransientThermalLedger(_thermalLedger,nextThermalStep);
                    var nextThermalStates=PrepareThermalStates(next,nextTemperatures,live,volts,currents);
                    var nextThermalRecord=_thermalHistory==null?null:new TransientThermalHistoryRecord(nextThermalStates,nextThermalStep);
                    if(nextThermalRecord!=null) _thermalHistory.ValidateAppend(nextThermalRecord);
                    var boundaryCommit=PrepareGeneratorBoundaryCommit(candidateTimeline,candidateTimelineRevision,next,
                        edit!=null||generatorSwitchOff,_generatorOutputsOff||generatorSwitchOff);
                    if(cancellation.IsCancellationRequested) break;
                    // Commit one accepted step atomically. A failed/cancelled
                    // solve does not move the clock or replace C/L histories.
                    if(dueChanges.Count>0)
                    {
                        lock(_elementLawGate) foreach(var change in dueChanges)
                        {
                            _elements[_primitivePositions[change.Owner]]=change.Replacement();
                            _scheduledChanges.Remove(change);
                            _eventReceipts.Add(new TransientEventReceipt(change,next));
                        }
                        if(edit==null) { _drives.Clear(); foreach(var pair in candidateDrives) _drives.Add(pair.Key,pair.Value); }
                    }
                    // A clipped event interval must also reset a fixed-grid
                    // origin, otherwise the next multiplication skips a step.
                    if(!UsesErrorControl&&next!=scheduled) { _stepOrigin=next; _stepOriginTicks=_ticks+1; }
                    if(edit!=null)
                    {
                        _generator=edit; _sourceTimeline=candidateTimeline; _generatorOutputsOff=false;
                        _drives.Clear(); foreach(var pair in candidateDrives) _drives.Add(pair.Key,pair.Value);
                        StepSeconds=candidateStep; _stepOrigin=next; _stepOriginTicks=_ticks+1;
                        lock(_generatorEditLock) { if(ReferenceEquals(edit,_pendingGenerator)) _pendingGenerator=null; }
                    }
                    if(UsesErrorControl)
                    {
                        if(edit!=null) _adaptiveCeiling=Math.Min(_adaptiveCeiling,editStepCeiling);
                        LastErrorRatio=errorRatio; _rejectionStreak=0;
                        _adaptiveTrial=TransientErrorControl.NextInterval(h,errorRatio,_adaptiveCeiling);
                        StepSeconds=_adaptiveTrial;
                        // A new grid origin belongs to every accepted adaptive
                        // interval; no multiplication of a variable dt by ticks.
                        _stepOrigin=next; _stepOriginTicks=_ticks+1;
                    }
                    CommitGeneratorBoundaries(boundaryCommit);
                    _thermalStates=nextThermalStates; _lastThermalStep=nextThermalStep; _thermalLedger=nextThermalLedger;
                    if(nextThermalRecord!=null) _thermalHistory.CommitAppend(nextThermalRecord);
                    _temperatures=nextTemperatures; _receiverStates=nextReceivers; _branchStates=nextBranchStates; _instantaneousBalance=nextInstantaneousBalance; _lastStepWork=nextStepWork; _workLedger=nextWorkLedger;
                    if(switchOff) Interlocked.Exchange(ref _supplyOffRequested,0);
                    if(generatorSwitchOff)
                    {
                        _generatorOutputsOff=true; Interlocked.Exchange(ref _generatorOffRequested,0);
                        if(_generator!=null) foreach(var channel in _generator.Channels) channel.Configure(channel.Settings.WithEnabled(false));
                    }
                    _supply=candidateSupply; _volts=volts; _currents=currents; LastAcceptedStepSeconds=h; Time=next; _ticks++; advanced++;
                    EnergySupplied+=supplied; EnergyDissipated+=dissipated;
                    Record(sys,x,live); EnergyStored=storedEnergy;
                    if(!IsContinuous&&Time>=EndSeconds) State=SimulationRunState.Completed;
                }
                catch(ArgumentException e) { Fault(e.Message); }
                catch(InvalidOperationException e) { Fault(e.Message); }
            }
            return advanced;
        }
        private void RejectAdaptiveTrial(double interval,double ratio)
        {
            RejectedSteps++; _rejectionStreak++;
            _adaptiveTrial=TransientErrorControl.NextInterval(interval,ratio,_adaptiveCeiling);
            if(_rejectionStreak>32||_adaptiveTrial<=0||Time+_adaptiveTrial<=Time)
                throw new InvalidOperationException("Adaptive error target cannot be met within 32 retries; rejected electrical/thermal/protection state was not committed.");
        }
        private void ApplyGeneratorOff(List<LabElement> live)
        {
            if(_generator==null) return;
            foreach(var c in _generator.Channels) if(c.Connected)
            {
                int position;
                if (!_primitivePositions.TryGetValue(GeneratorNetwork.SourceOwner(c.Number),out position)) continue;
                var e=live[position];
                live[position]=new LabElement(e.Owner,ElementKind.Resistor,e.NetA,e.NetB,
                    ParameterSpec.Exact("Roff","ohm",1e6,new Provenance(SourceKind.Estimated,"Generator OFF leakage equivalent; Cout and explicit return bonds remain connected",uncertaintyPct:100)));
            }
        }
        private List<LabElement> AtTemperature(List<LabElement> live)
        {
            foreach(var binding in _thermal)
            {
                int position=_primitivePositions[binding.Primitive];
                var old=live[position];
                live[position]=new LabElement(old.Owner,old.Kind,old.NetA,old.NetB,binding.AtTemperature(_temperatures[binding.Owner]));
            }
            return live;
        }
        private OperatingPointResult SolveCircuit(List<LabElement> live,double h,double timeSeconds,DcPowerSupply supply,out List<LabElement> accepted,CancellationToken cancellation=default(CancellationToken),
            IReadOnlyDictionary<ComponentInstanceId,double> oldVolts=null,IReadOnlyDictionary<ComponentInstanceId,double> oldCurrents=null)
        {
            List<LabElement> last=null;
            Func<IList<LabElement>,OperatingPointResult> solve=candidate=>
            {
                var op=h==0&&InitialState==TransientInitialState.UnenergizedStorage
                    ?DcAnalysis.OperatingPoint(_graph,TransientInitialConditions.ConstrainUnenergized(candidate),_diodes)
                    :NonlinearStorageSolver.Solve(candidate,_graph,_diodes,h,Method,oldVolts??_volts,oldCurrents??_currents,_storage,false,cancellation);
                last=new List<LabElement>(candidate); return op;
            };
            var result=supply==null?solve(live):DcSupplyNetwork.Solve(_graph,live,_diodes,supply,solve,timeSeconds);
            accepted=last??live;
            if(result.Ok)
            {
                if(h==0&&InitialState==TransientInitialState.UnenergizedStorage) foreach(var binding in _storage) binding.Model.ValidateState(0);
                else NonlinearStorageSolver.Validate(result.System,result.X,accepted,_storage);
            }
            return result;
        }
        private double StoredEnergy(IList<LabElement> live,IDictionary<ComponentInstanceId,double> volts,IDictionary<ComponentInstanceId,double> currents)
        {
            double energy=0;
            foreach(var e in live) if(e!=null&&(e.Kind==ElementKind.Capacitor||e.Kind==ElementKind.Inductor))
            {
                if(e.PinCarrier!=null)
                {
                    double charge=volts[e.Owner]*e.PinCarrier.Law.Model.ChargeScale.Typ;
                    energy+=e.PinCarrier.Law.CarrierEnergy(charge);
                    continue;
                }
                double state=e.Kind==ElementKind.Capacitor?volts[e.Owner]:currents[e.Owner];
                NonlinearStorageBinding storage;
                _storageByPrimitive.TryGetValue(e.Owner,out storage);
                energy+=e.Magnetic!=null?MagneticWinding.SharedEnergy(e.Magnetic,id=>currents[id])/e.Magnetic.Model.WindingCount:
                    storage==null?.5*e.Primary.Typ*state*state:storage.Model.Energy(e.Primary.Typ,state);
            }
            if(!double.IsFinite(energy)) throw new InvalidOperationException("Stored energy is nonfinite; no accepted state/time committed.");
            return energy;
        }
        private IReadOnlyList<TransientBranchState> PrepareBranchStates(double time,IList<LabElement> live,MnaSystem system,double[] x,
            IReadOnlyDictionary<ComponentInstanceId,double> volts,IReadOnlyDictionary<ComponentInstanceId,double> currents)
        {
            var states=new List<TransientBranchState>(live.Count+_diodes.Count);
            foreach(var element in live) if(element!=null)
            {
                if(element.PinCarrier!=null) continue;
                double voltage=volts[element.Owner],current;
                if(element.Kind==ElementKind.Resistor) current=voltage*element.Conductance;
                else if(element.Kind==ElementKind.CurrentSource) current=element.Source.Typ;
                else if(!currents.TryGetValue(element.Owner,out current)) throw new ArgumentException("Missing accepted branch current: "+element.Owner);
                bool storage=element.Kind==ElementKind.Capacitor||element.Kind==ElementKind.Inductor;
                double energy=0;
                if(storage)
                {
                    double state=element.Kind==ElementKind.Capacitor?voltage:current;
                    NonlinearStorageBinding binding;
                    energy=element.Magnetic!=null?MagneticWinding.SharedEnergy(element.Magnetic,id=>currents[id])/element.Magnetic.Model.WindingCount:
                        _storageByPrimitive.TryGetValue(element.Owner,out binding)?binding.Model.Energy(element.Primary.Typ,state):.5*element.Primary.Typ*state*state;
                }
                states.Add(new TransientBranchState(element.Owner,element.NetA,element.NetB,time,voltage,current,energy,storage,currentDetermined:!(time==0&&InitialState==TransientInitialState.UnenergizedStorage&&element.Kind==ElementKind.Capacitor),kind:element.Kind));
            }
            foreach(var diode in _diodes)
            {
                double voltage=diode.VoltageAcross(x,system),conductance;
                if(diode.Pin!=null)
                {
                    diode.Model.CheckValidity(voltage);
                    var carrier=diode.Pin.Law.Accepted(voltage,diode.Pin.Charge(system,x));
                    states.Add(new TransientBranchState(diode.Owner,diode.Anode,diode.Cathode,time,voltage,carrier.TerminalAmps,carrier.ElectricalStorageJoules,true,true,storageDissipationWatts:carrier.DissipationWatts));
                    continue;
                }
                double current=diode.Model.Current(voltage,out conductance);
                double validityVoltage=diode.Model.Extension==null
                    ?voltage-current*(diode.Model.SeriesResistance?.Typ??0.0)
                    :voltage;
                diode.Model.CheckValidity(validityVoltage);
                states.Add(new TransientBranchState(diode.Owner,diode.Anode,diode.Cathode,time,voltage,current,0,false,true));
            }
            return states.AsReadOnly();
        }
        private Dictionary<int,ScopeReceiverState> PrepareReceiverStates(double time,IReadOnlyDictionary<ComponentInstanceId,double> volts)
        {
            var result=new Dictionary<int,ScopeReceiverState>();
            if(_scope==null) return result;
            foreach(var channel in _scope.Channels) if(channel.Tip.HasValue)
            {
                double input;
                if(!volts.TryGetValue(BenchScopeNetwork.ReadOwner(channel.Number),out input))
                    throw new ArgumentException("Live scope front-end owner is missing: CH"+channel.Number);
                ScopeReceiverState previous;
                if(!_receiverStates.TryGetValue(channel.Number,out previous)) previous=new ScopeReceiverState(channel.Settings);
                result.Add(channel.Number,previous.Accept(time,input));
            }
            return result;
        }
        private void Record(MnaSystem sys,double[] x,IList<LabElement> live)
        {
            ReferenceDomains=sys.ReferenceDomains;
            // Everything that mutates the retained-history queues lives under
            // one gate so Snapshot() copies a coherent set of arrays.
            lock(_historyGate)
            {
                foreach(var receiver in _receiverStates)
                {
                    Queue<double> samples;
                    if(!_receiverRecords.TryGetValue(receiver.Key,out samples)) { samples=new Queue<double>(); _receiverRecords.Add(receiver.Key,samples); }
                    samples.Enqueue(receiver.Value.OutputVolts); if(samples.Count>_capacity) samples.Dequeue();
                }
                if(_receiverStates.Count>0)
                {
                    if(_scopeHistory==null) _scopeHistory=new ScopeHistoryStore();
                    var values=new Dictionary<int,double>(_receiverStates.Count);
                    foreach(var receiver in _receiverStates) values.Add(receiver.Key,receiver.Value.OutputVolts);
                    // Ownership of this fresh dictionary transfers to the
                    // store (H-08): it is never touched again on this side.
                    _scopeHistory.AppendOwned(Time,values);
                }
                _retainedStepIndices.Enqueue(AcceptedSteps);
                if(_retainedStepIndices.Count>_capacity) _retainedStepIndices.Dequeue();
                _times.Enqueue(Time); if(_times.Count>_capacity) _times.Dequeue();
                foreach(var e in _elements) if(e!=null) Append(e.Owner,TransientSolver.ElementVoltage(sys,x,e));
                foreach(var d in _diodes) Append(d.Owner,d.VoltageAcross(x,sys));
            }
        }
        /// <summary>Caller holds _historyGate (Record is its only caller).</summary>
        private void Append(ComponentInstanceId id,double value)
        {
            Queue<double> q; if(!_records.TryGetValue(id,out q)) { q=new Queue<double>(); _records.Add(id,q); }
            q.Enqueue(value); if(q.Count>_capacity) q.Dequeue();
        }
        public TransientResult Snapshot()
        {
            // Copy every retained-history queue under one gate (VH-08): the
            // arrays published in this result must describe ONE consistent
            // step boundary, never a half-enqueued mixture. Only array copies
            // happen under the lock; the rest of the snapshot reads fields
            // that are replaced wholesale (never mutated in place) by the
            // owning thread.
            double[] times; long[] retained; Dictionary<int,double[]> receiverRecords;
            Dictionary<ComponentInstanceId,double[]> records; ScopeHistorySnapshot scopeHistory;
            lock(_historyGate)
            {
                times=_times.ToArray();
                retained=_retainedStepIndices.ToArray();
                receiverRecords=new Dictionary<int,double[]>(_receiverRecords.Count);
                foreach(var receiver in _receiverRecords) receiverRecords.Add(receiver.Key,receiver.Value.ToArray());
                records=new Dictionary<ComponentInstanceId,double[]>(_records.Count);
                foreach(var pair in _records) records.Add(pair.Key,pair.Value.ToArray());
                scopeHistory=_scopeHistory?.Snapshot();
            }
            var result=new TransientResult {MaximumStepSeconds=MaximumStepSeconds,InitialState=InitialState,Fidelity=Fidelity,UsesErrorControl=UsesErrorControl,RejectedSteps=RejectedSteps,LastErrorRatio=LastErrorRatio,ReceiverInputTopology=_scope?.InputTopology,SourceTimeline=_sourceTimeline,ReferenceDomains=ReferenceDomains,Ok=State!=SimulationRunState.Faulted,FailureDetail=FailureDetail,Time=times,
                StepSeconds=LastAcceptedStepSeconds>0?LastAcceptedStepSeconds:StepSeconds,Method=Method,InitialEnergyStored=InitialEnergyStored,EnergySupplied=EnergySupplied,EnergyDissipated=EnergyDissipated,EnergyStored=EnergyStored,
                EnergyImbalance=EnergySupplied-EnergyDissipated-(EnergyStored-InitialEnergyStored)};
            if(_volts!=null&&_currents!=null) foreach(var binding in _storage)
                result.NonlinearStorageByComponent.Add(binding.Owner,new NonlinearStorageReadback(binding,
                    binding.Model.Kind==ElementKind.Capacitor?_volts[binding.Primitive]:_currents[binding.Primitive]));
            if(retained.Length==result.Time.Length&&retained.Length>0)
            {
                result.FirstRetainedStepIndex=retained[0]; result.LastRetainedStepIndex=retained[retained.Length-1];
                result.RetainsEveryAcceptedStep=true;
                for(int i=1;i<retained.Length;i++) if(retained[i]!=retained[i-1]+1) { result.RetainsEveryAcceptedStep=false; break; }
            }
            foreach(var receiver in _receiverStates) result.ReceiverSettingsByChannel.Add(receiver.Key,receiver.Value.Settings);
            foreach(var receiver in receiverRecords) result.ReceiverVoltageByChannel.Add(receiver.Key,receiver.Value);
            foreach(var pair in _temperatures) result.TemperatureCelsiusByComponent.Add(pair.Key,pair.Value);
            foreach(var element in _elements) if(element?.PinCarrier!=null&&_volts!=null)
            {
                var pin=element.PinCarrier;
                double terminal=0; bool terminalFound=false;
                foreach(var state in _branchStates) if(state.Owner==pin.Owner)
                { terminal=state.VoltageAminusB; terminalFound=true; break; }
                if(!terminalFound) throw new InvalidOperationException("Accepted PIN carrier state has no physical terminal branch; no zero-voltage fallback.");
                result.PinCarrierByComponent.Add(pin.Owner,new PinCarrierReadback(pin,Time,terminal,_volts[element.Owner]*pin.Law.Model.ChargeScale.Typ));
            }
            result.BranchStates=_branchStates;
            result.InstantaneousBalance=_instantaneousBalance;
            result.LastStepWork=_lastStepWork;
            result.WorkLedger=_workLedger;
            result.ThermalStates=_thermalStates;
            result.LastThermalStep=_lastThermalStep;
            result.ThermalLedger=_thermalLedger;
            result.ThermalHistory=_thermalHistory?.Snapshot();
            result.ScopeHistory=scopeHistory;
            result.ScheduledEventReceipts=_eventReceipts.ToArray();
            result.GeneratorBoundaryReceipts=_generatorBoundaryReceipts.ToArray();
            result.GeneratorOutputsOff=_generatorOutputsOff;
            result.GeneratorTimelineRevision=_generatorTimelineRevision;
            result.PendingScheduledChanges=_scheduledChanges.Count;
            foreach(var pair in records) result.VoltageByComponent.Add(pair.Key,pair.Value);
            return result;
        }
    }
}
