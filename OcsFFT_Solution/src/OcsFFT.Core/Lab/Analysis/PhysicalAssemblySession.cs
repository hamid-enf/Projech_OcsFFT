using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum PhysicalAssemblySessionState
    {
        Ready,
        Running,
        Paused,
        Completed,
        Faulted
    }
    public sealed class PhysicalAssemblySession
    {
        private readonly object _gate=new object();
        private readonly AssemblyUnknownLayout _layout;
        private readonly List<PhysicalAssemblySnapshot> _samples=new List<PhysicalAssemblySnapshot>();
        private double[] _previous;
        private AssemblyMemory _memory;
        private double _time;
        private PhysicalAssemblySessionState _state;
        private string _failure;
        public PhysicalAssemblyDocument Document { get; }
        public double MaximumStep { get; }
        public double Time { get { lock(_gate) return _time; } }
        public int AcceptedSteps { get { lock(_gate) return _samples.Count-1; } }
        public PhysicalAssemblySessionState State { get { lock(_gate) return _state; } }
        public string Failure { get { lock(_gate) return _failure; } }
        public PhysicalAssemblySession(PhysicalAssemblyDocument document,double? maximumStep=null)
        {
            Document=document??throw new ArgumentNullException(nameof(document));
            MaximumStep=maximumStep??document.Step;
            if(MaximumStep>document.Step) throw new ArgumentException("Retained assembly refinement may only reduce maximum interval.");
            CoupledTimeGrid.RequireRun(MaximumStep,document.Duration,32000);
            double relayConstitutiveStep=MaximumStep;
            foreach(var part in document.Components)
            {
                if(part.Coupled?.RelayContacts!=null) relayConstitutiveStep=Math.Min(relayConstitutiveStep,part.Coupled.RelayContacts.Value("maximumStep"));
                if(part.Analog?.GeneralIc!=null) relayConstitutiveStep=Math.Min(relayConstitutiveStep,part.Analog.GeneralIc.V("maximumStep"));
                if(part.Analog?.Motor!=null) relayConstitutiveStep=Math.Min(relayConstitutiveStep,part.Analog.Motor.Model.V("maximumStep"));
                if(part.Analog?.ChargePump!=null) relayConstitutiveStep=Math.Min(relayConstitutiveStep,part.Analog.ChargePump.V("maximumStep"));
                if(part.Analog?.DifferentialLink!=null) relayConstitutiveStep=Math.Min(relayConstitutiveStep,part.Analog.DifferentialLink.V("maximumStep"));
                if(part.Analog?.OpticalCoupler!=null) relayConstitutiveStep=Math.Min(relayConstitutiveStep,part.Analog.OpticalCoupler.V("maximumStep"));
                if(part.Analog?.TrackHold!=null) relayConstitutiveStep=Math.Min(relayConstitutiveStep,part.Analog.TrackHold.V("maximumStep"));
                if(part.Analog?.Electrostatic!=null) relayConstitutiveStep=Math.Min(relayConstitutiveStep,part.Analog.Electrostatic.V("maximumStep"));
                if(part.Analog?.Piezoelectric!=null) relayConstitutiveStep=Math.Min(relayConstitutiveStep,part.Analog.Piezoelectric.V("maximumStep"));
                if(part.Analog?.ElectrochemicalCell!=null) relayConstitutiveStep=Math.Min(relayConstitutiveStep,part.Analog.ElectrochemicalCell.V("maximumStep"));
                if(part.Analog?.Photovoltaic!=null) relayConstitutiveStep=Math.Min(relayConstitutiveStep,part.Analog.Photovoltaic.V("maximumStep"));
                if(part.Analog?.ShuntReference!=null) relayConstitutiveStep=Math.Min(relayConstitutiveStep,part.Analog.ShuntReference.V("maximumStep"));
                if(part.Analog?.MovingCoil!=null) relayConstitutiveStep=Math.Min(relayConstitutiveStep,part.Analog.MovingCoil.V("maximumStep"));
                if(part.Analog?.Thermoelectric!=null) relayConstitutiveStep=Math.Min(relayConstitutiveStep,part.Analog.Thermoelectric.V("maximumStep"));
                if(part.Analog?.WeightedDac!=null) relayConstitutiveStep=Math.Min(relayConstitutiveStep,part.Analog.WeightedDac.V("maximumStep"));
                if(part.Analog?.Multiplexer!=null) relayConstitutiveStep=Math.Min(relayConstitutiveStep,part.Analog.Multiplexer.V("maximumStep"));
            }
            CoupledTimeGrid.RequireRun(relayConstitutiveStep,document.Duration,32000);
            _layout=new AssemblyUnknownLayout(document);
            _previous=_layout.Initial();
            var initial=new Dictionary<string,double>(StringComparer.Ordinal);
            foreach(var part in document.Components)
                if(part.Instrumented?.Connector!=null)
                    initial[part.Id+".engaged"]=part.Instrumented.Connector.Engaged(false,part.Drive.At(0))?1:0;
            foreach(var part in document.Components)
                if(part.Analog?.LinearPass!=null)
                {
                    var model=part.Analog.LinearPass;
                    double input=model.Sign*(_layout.Pin(_previous,part,"IN")-_layout.Pin(_previous,part,"RETURN"));
                    initial[part.Id+".linear-pass-enabled"]=model.NextEnabled(false,input)?1:0;
                    initial[part.Id+".linear-pass-shutdown"]=model.NextShutdown(false,model.V("initialKelvin"))?1:0;
                }
            foreach(var part in document.Components)
                if(part.Analog?.GeneralIc!=null) GeneralIcHybrid.Initialize(part.Analog.GeneralIc,part.Id,pin=>_layout.Pin(_previous,part,pin)-_layout.Pin(_previous,part,"VSS"),initial);
            foreach(var part in document.Components)
                if(part.Analog?.DifferentialLink!=null) DifferentialLinkHybrid.Initialize(part.Analog.DifferentialLink,part.Id,initial);
            foreach(var part in document.Components)
            {
                if(part.Analog?.TrackHold!=null) TrackHoldHybrid.Initialize(part.Id,initial);
                if(part.Analog?.WeightedDac!=null) WeightedDacHybrid.Initialize(part.Id,initial);
                if(part.Analog?.Multiplexer!=null) MuxHybrid.Initialize(part.Id,initial);
            }
            _memory=new AssemblyMemory(initial);
            _samples.Add(new PhysicalAssemblySnapshot(_layout,0,_previous,_memory,null,0));
            _state=PhysicalAssemblySessionState.Ready;
        }
        public void Play()
        {
            lock(_gate)
            {
                if(_state==PhysicalAssemblySessionState.Faulted) throw new InvalidOperationException(_failure);
                if(_state==PhysicalAssemblySessionState.Completed) throw new InvalidOperationException("Completed retained physical session must be reset explicitly; hidden cycling/reinitialization is not allowed.");
                _state=PhysicalAssemblySessionState.Running;
            }
        }
        public void Pause()
        {
            lock(_gate)
                if(_state==PhysicalAssemblySessionState.Running||_state==PhysicalAssemblySessionState.Ready) _state=PhysicalAssemblySessionState.Paused;
        }
        public int AdvanceUntil(double targetSeconds,double wallBudgetSeconds,CancellationToken cancellation=default)
        {
            if(!double.IsFinite(targetSeconds)||targetSeconds<0||!double.IsFinite(wallBudgetSeconds)||wallBudgetSeconds<=0||wallBudgetSeconds>2)
                throw new ArgumentException("Finite nonnegative physical target and positive bounded worker-slice budget required.");
            lock(_gate)
            {
                if(_state!=PhysicalAssemblySessionState.Running) return 0;
                double target=Math.Min(targetSeconds,Document.Duration);
                int before=_samples.Count;
                var watch=Stopwatch.StartNew();
                while(_state==PhysicalAssemblySessionState.Running&&_time<target)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var prepared=Prepare();
                    double next=Next(prepared);
                    if(next>target) break;
                    Accept(prepared,next,cancellation);
                    if(watch.Elapsed.TotalSeconds>=wallBudgetSeconds) break;
                }
                return _samples.Count-before;
            }
        }
        public void Step(CancellationToken cancellation=default)
        {
            lock(_gate)
            {
                if(_state==PhysicalAssemblySessionState.Completed) return;
                if(_state==PhysicalAssemblySessionState.Faulted) throw new InvalidOperationException(_failure);
                cancellation.ThrowIfCancellationRequested();
                var prepared=Prepare();
                double next=Next(prepared);
                Accept(prepared,next,cancellation);
                if(_state!=PhysicalAssemblySessionState.Completed) _state=PhysicalAssemblySessionState.Paused;
            }
        }
        private AssemblyMemory Prepare()
        {
            try { return AssemblyHybridClock.Prepare(_layout,_time,_previous,_memory); }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                _failure=ex.Message;
                _state=PhysicalAssemblySessionState.Faulted;
                throw;
            }
        }
        private double Next(AssemblyMemory prepared)
        {
            try { return AssemblyHybridClock.Next(_layout,_time,MaximumStep,prepared); }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                _failure=ex.Message;
                _state=PhysicalAssemblySessionState.Faulted;
                throw;
            }
        }
        private void Accept(AssemblyMemory prepared,double next,CancellationToken cancellation)
        {
            try
            {
                if(_samples.Count>=40000) throw new InvalidOperationException("Physical accepted-history capacity exhausted. No unbounded trajectory, dropped state or truncated complete result is produced.");
                AssemblyNonlinearResult accepted=null;
                AssemblyInterval interval=null;
                Exception last=null;
                for(int subdivision=0;subdivision<16;subdivision++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if(next-_time<=CoupledTimeGrid.Resolution(_time,Document.Duration)) break;
                    interval=new AssemblyInterval(_time,next,_previous,prepared);
                    try
                    {
                        accepted=AssemblyNonlinearSolve.Solve(_layout,interval,cancellation);
                        break;
                    }
                    catch(ArgumentException ex) { last=ex; }
                    catch(InvalidOperationException ex) { last=ex; }
                    next=_time+(next-_time)*.5;
                }
                if(accepted==null) throw new InvalidOperationException("Physical interval refused at "+_time.ToString("G17",CultureInfo.InvariantCulture)+" s. Subdivision is nonlinear/domain recovery, not LTE control. "+last?.Message,last);
                cancellation.ThrowIfCancellationRequested();
                var committed=AssemblyHybridClock.Commit(_layout,interval,accepted);
                var snapshot=new PhysicalAssemblySnapshot(_layout,interval.End,accepted.Vector,committed,accepted.Evaluation,accepted.Iterations);
                _memory=committed;
                _previous=(double[])accepted.Vector.Clone();
                _time=interval.End;
                _samples.Add(snapshot);
                if(_time>=Document.Duration) _state=PhysicalAssemblySessionState.Completed;
            }
            catch(OperationCanceledException) { throw; }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                _failure=ex.Message;
                _state=PhysicalAssemblySessionState.Faulted;
                throw;
            }
        }
        public PhysicalAssemblyRun Snapshot()
        {
            lock(_gate) return new PhysicalAssemblyRun(Document,_layout,MaximumStep,new List<PhysicalAssemblySnapshot>(_samples));
        }
        public PhysicalAssemblyRun Complete(CancellationToken cancellation=default)
        {
            Play();
            while(State==PhysicalAssemblySessionState.Running)
            {
                int accepted=AdvanceUntil(Document.Duration,.1,cancellation);
                lock(_gate)
                {
                    // Complete owns the full-duration target, so unlike interactive
                    // slices it cannot legitimately stop before the next endpoint.
                    if(accepted==0&&_state==PhysicalAssemblySessionState.Running)
                    {
                        _failure="Complete physical run made no accepted time advance at "+_time.ToString("G17",CultureInfo.InvariantCulture)+" s. No truncated prefix is reported as complete.";
                        _state=PhysicalAssemblySessionState.Faulted;
                        throw new InvalidOperationException(_failure);
                    }
                }
            }
            if(State!=PhysicalAssemblySessionState.Completed) throw new InvalidOperationException("Complete physical run unavailable: "+Failure);
            return Snapshot();
        }
    }
    public sealed class ProjectPhysicalSession
    {
        private readonly ProjectPhysicalCompilation _compilation;
        private readonly string _fingerprint;
        private readonly PhysicalAssemblySession _session;
        public PhysicalAssemblySessionState State => _session.State;
        public double Time => _session.Time;
        public double EndSeconds => _session.Document.Duration;
        public int AcceptedSteps => _session.AcceptedSteps;
        public string Failure => _session.Failure;
        public ProjectPhysicalSession(LabProject project)
        {
            var copy=Enf.OcsFFT.Core.Lab.Editing.ProjectPhysicalEdits.Copy(project);
            _fingerprint=ProjectPhysicalRun.Fingerprint(copy);
            _compilation=ProjectPhysicalCompiler.Compile(copy);
            _session=new PhysicalAssemblySession(_compilation.RequireAssembly());
        }
        public bool Matches(LabProject project) => _fingerprint==ProjectPhysicalRun.Fingerprint(project);
        public void Play() => _session.Play();
        public void Pause() => _session.Pause();
        public int AdvanceUntil(double seconds,double wallBudget,CancellationToken token=default) => _session.AdvanceUntil(seconds,wallBudget,token);
        public void Step(CancellationToken token=default) => _session.Step(token);
        public ProjectPhysicalRun Snapshot() => new ProjectPhysicalRun(_compilation,_session.Snapshot(),_fingerprint);
    }
}
