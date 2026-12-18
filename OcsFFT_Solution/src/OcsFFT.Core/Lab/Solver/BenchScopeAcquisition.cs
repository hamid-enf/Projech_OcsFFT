using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ScopeTrace
    {
        public int Channel { get; }
        private readonly double[] _samples;
        private readonly double[] _sampleTimes;
        public double[] Samples { get { return (double[])_samples.Clone(); } }
        /// <summary>Read-only borrowed samples. The trace owns its private snapshot;
        /// callers needing a mutable buffer must use Samples instead.</summary>
        public ReadOnlySpan<double> SampleSpan { get { return _samples; } }
        public int SampleCount { get { return _samples.Length; } }
        public double Minimum { get; }
        public double Maximum { get; }
        public double Mean { get; }
        public double Rms { get; }
        public double FrequencyHz { get; }
        public ScopeSignalAnalysis Analysis { get; }
        public double AcRms { get { return Analysis.Statistics.AcRmsVolts; } }
        public double SampleMean { get { return Analysis.Statistics.SampleMeanVolts; } }
        public ScopeTrace(int channel,double[] time,double[] samples)
        {
            if(time==null||samples==null||time.Length!=samples.Length||samples.Length<2) throw new ArgumentException("A scope trace needs paired time/voltage samples.");
            if(channel<1||channel>4) throw new ArgumentOutOfRangeException(nameof(channel));
            for(int i=0;i<time.Length;i++) if(double.IsNaN(time[i])||double.IsInfinity(time[i])||(i>0&&time[i]<=time[i-1])) throw new ArgumentException("Trace time must increase and be finite.");
            Channel=channel; _samples=(double[])samples.Clone();
            _sampleTimes=(double[])time.Clone();
            Analysis=new ScopeSignalAnalysis(_sampleTimes,_samples);
            var statistics=Analysis.Statistics;
            Minimum=statistics.MinimumVolts;
            Maximum=statistics.MaximumVolts;
            Mean=statistics.MeanVolts;
            Rms=statistics.RmsVolts;
            FrequencyHz=Analysis.Periodic.FrequencyHz??double.NaN;
        }
        internal bool HasTimeAxis(ReadOnlySpan<double> time)
        {
            return time.SequenceEqual(_sampleTimes);
        }
    }
    public sealed class ScopeFrame
    {
        private readonly double[] _time;
        private readonly List<ScopeTrace> _traces;
        private readonly System.Collections.ObjectModel.ReadOnlyCollection<ScopeTrace> _traceView;
        public double[] Time { get { return (double[])_time.Clone(); } }
        public ReadOnlySpan<double> TimeSpan { get { return _time; } }
        public IReadOnlyList<ScopeTrace> Traces { get { return _traceView; } }
        public string Status { get; }
        public bool Triggered { get; }
        public bool IsStatic { get; }
        private readonly System.Collections.ObjectModel.ReadOnlyDictionary<int,ScopeChannelSettings> _channelSettings;
        public IReadOnlyDictionary<int,ScopeChannelSettings> ChannelSettings { get { return _channelSettings; } }
        public ScopeAcquisitionSettings Acquisition { get; }
        /// <summary>Absolute trigger/display-origin time. In AUTO with no edge,
        /// this is the untriggered display anchor, not an invented edge event.</summary>
        public double? TriggerAbsoluteSeconds { get; }
        public ScopeInputTopology InputTopology { get; }
        public GeneratorTimeline SourceTimeline { get; }
        public BenchModelFidelity? Fidelity { get; }
        public TransientInitialState? InitialState { get; }
        public ScopeHistoryWindow HistoryWindow { get; }
        public bool IsHistorySummary { get { return HistoryWindow!=null; } }
        public IReadOnlyList<TransientEventReceipt> ScheduledEvents { get; }
        public IReadOnlyList<GeneratorBoundaryReceipt> GeneratorBoundaries { get; }
        public double? IntegrationStepSeconds { get; }
        public double? MaximumIntegrationStepSeconds { get; }
        public ScopeTriggerCrossing TriggerCrossing { get; }
        public bool Ok { get { return HistoryWindow!=null?HistoryWindow.HasData:_traces.Count>0&&_time.Length>=2; } }
        public ScopeFrame(string status,double[] time=null,IEnumerable<ScopeTrace> traces=null,bool triggered=false,bool isStatic=false,IDictionary<int,ScopeChannelSettings> settings=null,ScopeAcquisitionSettings acquisition=null,double? triggerAbsoluteSeconds=null,ScopeInputTopology inputTopology=ScopeInputTopology.SharedCommon,GeneratorTimeline sourceTimeline=null,double? integrationStepSeconds=null,BenchModelFidelity? fidelity=null,IEnumerable<TransientEventReceipt> scheduledEvents=null,TransientInitialState? initialState=null,ScopeHistoryWindow historyWindow=null,ScopeTriggerCrossing triggerCrossing=null,double? maximumIntegrationStepSeconds=null,IEnumerable<GeneratorBoundaryReceipt> generatorBoundaries=null)
        {
            ScheduledEvents=new List<TransientEventReceipt>(scheduledEvents??Array.Empty<TransientEventReceipt>()).AsReadOnly();
            var sourceBoundaries=new List<GeneratorBoundaryReceipt>();
            var boundaryIds=new HashSet<string>(StringComparer.Ordinal);
            foreach(var boundary in generatorBoundaries??Array.Empty<GeneratorBoundaryReceipt>())
            {
                if(boundary==null||!boundaryIds.Add(boundary.Id)||sourceBoundaries.Count>=TransientSession.MaximumGeneratorBoundaryReceipts)
                    throw new ArgumentException("Captured source boundary receipts must be unique, nonnull and bounded.");
                sourceBoundaries.Add(boundary);
            }
            GeneratorBoundaries=sourceBoundaries.AsReadOnly();
            InputTopology=inputTopology; Fidelity=fidelity; InitialState=initialState; HistoryWindow=historyWindow; SourceTimeline=sourceTimeline; IntegrationStepSeconds=integrationStepSeconds;
            if(triggerAbsoluteSeconds.HasValue&&!double.IsFinite(triggerAbsoluteSeconds.Value)) throw new ArgumentException("Frame absolute trigger time must be finite.");
            _channelSettings=new System.Collections.ObjectModel.ReadOnlyDictionary<int,ScopeChannelSettings>(settings==null?new Dictionary<int,ScopeChannelSettings>():new Dictionary<int,ScopeChannelSettings>(settings));
            if(maximumIntegrationStepSeconds.HasValue&&(!double.IsFinite(maximumIntegrationStepSeconds.Value)||maximumIntegrationStepSeconds.Value<=0))
                throw new ArgumentException("Captured integration ceiling must be finite and positive when present.");
            MaximumIntegrationStepSeconds=maximumIntegrationStepSeconds;
            Acquisition=acquisition; TriggerAbsoluteSeconds=triggerAbsoluteSeconds; TriggerCrossing=triggerCrossing;
            if(triggerCrossing!=null&&(!triggered||isStatic||historyWindow!=null||triggerAbsoluteSeconds!=triggerCrossing.Seconds))
                throw new ArgumentException("A raw trigger bracket must match the actual transient trigger anchor.");
            Status=status; _time=time==null?new double[0]:(double[])time.Clone();
            _traces=traces==null?new List<ScopeTrace>():new List<ScopeTrace>(traces); _traceView=_traces.AsReadOnly(); Triggered=triggered; IsStatic=isStatic;
            for(int i=0;i<_time.Length;i++) if(!double.IsFinite(_time[i])||(i>0&&(_time[i]<=_time[i-1]||!double.IsFinite(_time[i]-_time[i-1]))))
                throw new ArgumentException("Scope frame time must be finite and strictly increasing.");
            if(_time.Length>1&&!double.IsFinite(_time[_time.Length-1]-_time[0])) throw new ArgumentException("Scope frame time span exceeds finite range.");
            foreach(var pair in _channelSettings) if(pair.Key<1||pair.Key>4||pair.Value==null) throw new ArgumentException("Invalid captured channel settings.");
            if(HistoryWindow!=null)
            {
                if(!HistoryWindow.HasData||_time.Length!=0||_traces.Count!=0||Triggered||IsStatic)
                    throw new ArgumentException("History frames must be nonempty summaries, not mixed raw samples, DC snapshots or trigger evidence.");
                if(Acquisition!=null&&Acquisition.Mode!=ScopeTriggerMode.Roll)
                    throw new ArgumentException("Retained summary frames are supported only in Roll mode.");
            }
            var seen=new HashSet<int>();
            foreach(var trace in _traces) if(trace==null||!seen.Add(trace.Channel)||trace.SampleCount!=_time.Length||!trace.HasTimeAxis(_time))
                throw new ArgumentException("Scope frame channels must be unique and match every timestamp of its time axis.");
        }
    }
    public static class BenchScopeNetwork
    {
        public static NetId Terminal(int number,bool tip) { return new NetId(BreadboardPhysicalNetworkBuilder.CopperNetPrefix+"scope."+number+(tip?".tip":".ground")); }
        public static NetId Common { get { return new NetId(BreadboardPhysicalNetworkBuilder.CopperNetPrefix+"scope.common"); } }
        public static NetId Return(BenchOscilloscope scope,ScopeProbeChannel channel)
        { return scope.InputTopology==ScopeInputTopology.SharedCommon?Common:new NetId(BreadboardPhysicalNetworkBuilder.CopperNetPrefix+"scope.isolated."+channel.Number); }
        public static NetId Input(BenchOscilloscope scope,ScopeProbeChannel channel)
        { return channel.Settings.Coupling==ScopeCoupling.GND?Return(scope,channel):Input(channel); }
        public static NetId Input(ScopeProbeChannel c) { return c.Settings.Coupling==ScopeCoupling.GND?Common:c.Settings.Coupling==ScopeCoupling.AC
            ?new NetId(BreadboardPhysicalNetworkBuilder.CopperNetPrefix+"scope.input."+c.Number):Terminal(c.Number,true); }
        public static ComponentInstanceId ReadOwner(int number) { return new ComponentInstanceId("$benchscope.read."+number); }
        private static ParameterSpec P(string name,string unit,double value,bool userDefined=false)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(userDefined?SourceKind.UserDefined:SourceKind.Estimated,"Circuit Laboratory passive scope front end",
            "generic input-referred equivalent; custom settings are user-defined, not calibrated manufacturer bandwidth",userDefined?0:100)).ValidWithinFrequency(.001,100000); }
        public static void AddElements(CircuitGraph graph,List<LabElement> elements,BenchOscilloscope scope)
        {
            if(!scope.HasTips) return;
            if(scope.Settings.BondCommonToGround)
            {
                if(graph.Ground==null) throw new InvalidOperationException("Scope common bond requires an existing circuit reference.");
                elements.Add(new LabElement(new ComponentInstanceId("$benchscope.bond"),ElementKind.Resistor,Common,graph.Ground.Id,P("Rbond","ohm",.001)));
            }
            foreach(var c in scope.Channels)
            {
                // All four BNC shields/ground clips are genuinely common.
                if(c.Ground.HasValue) elements.Add(new LabElement(new ComponentInstanceId("$benchscope.return."+c.Number),ElementKind.Resistor,
                    Terminal(c.Number,false),Return(scope,c),P("Rreturn","ohm",.001)));
                if(!c.Tip.HasValue) continue;
                NetId input=Input(scope,c);
                if(c.Settings.Coupling==ScopeCoupling.AC)
                    elements.Add(new LabElement(new ComponentInstanceId("$benchscope.coupling."+c.Number),ElementKind.Capacitor,
                        Terminal(c.Number,true),input,P("Ccoupling","F",10e-9)));
                var probe=new ProbeModel(ReadOwner(c.Number),input,P("Rinput","ohm",c.Settings.InputResistanceOhms,c.Settings.InputResistanceOhms!=(c.Settings.ProbeFactor==10?10e6:1e6)),
                    P("Cinput","F",c.Settings.InputCapacitanceFarads,c.Settings.InputCapacitanceFarads!=(c.Settings.ProbeFactor==10?15e-12:100e-12)));
                elements.AddRange(probe.LoadElements(Return(scope,c)));
            }
        }
    }
    public static class BenchScopeAcquisition
    {
        public static ScopeFrame Run(CircuitGraph graph,IList<LabElement> elements,IList<DiodeElement> diodes,
            BenchOscilloscope scope,SignalGenerator generator,DcPowerSupply supply,IReadOnlyList<ResistorThermalBinding> thermal=null,IReadOnlyList<NonlinearStorageBinding> storage=null)
        {
            if(!scope.HasTips||!scope.HasRequiredReturns) return new ScopeFrame("NO RETURN: conventional scopes need one shared return; isolated-input instruments require each enabled input pair's own return.");
            // One source pass for all attached tips. Only retain owners here:
            // terminal/kind checks below still inspect every matching entry.
            var frontEnds=new Dictionary<ComponentInstanceId,List<LabElement>>();
            var readOwners=new HashSet<ComponentInstanceId>();
            foreach(var channel in scope.Channels) if(channel.Tip.HasValue) readOwners.Add(BenchScopeNetwork.ReadOwner(channel.Number));
            foreach(var e in elements) if(e!=null&&e.Kind==ElementKind.Resistor&&readOwners.Contains(e.Owner))
            {
                List<LabElement> rows;
                if(!frontEnds.TryGetValue(e.Owner,out rows)) frontEnds.Add(e.Owner,rows=new List<LabElement>());
                rows.Add(e);
            }
            bool active=false;
            foreach(var c in scope.Channels) if(c.Tip.HasValue)
            {
                active|=c.Settings.Enabled;
                bool compiled=false;
                List<LabElement> candidates;
                if(frontEnds.TryGetValue(BenchScopeNetwork.ReadOwner(c.Number),out candidates))
                    foreach(var e in candidates) if(e.NetA==BenchScopeNetwork.Input(scope,c)&&e.NetB==BenchScopeNetwork.Return(scope,c)) compiled=true;
                if(!compiled||graph.Net(BenchScopeNetwork.Return(scope,c))==null||graph.Net(BenchScopeNetwork.Terminal(c.Number,true))==null)
                    return new ScopeFrame("STALE NETWORK: compile the connected scope front end before acquiring.");
            }
            if(!active) return new ScopeFrame("NO CHANNEL: enable a channel and attach its tip.");
            bool driven=false; if(generator!=null) foreach(var c in generator.Channels) driven|=c.Connected&&c.Settings.Enabled;
            if(supply!=null) foreach(var c in supply.Channels) driven|=c.Connected&&c.Settings.Enabled&&c.Settings.NoiseRmsVolts>0;
            double window=10*scope.Settings.SecondsPerDivision;
            if(driven)
            {
                try
                {
                    var plan=BenchTransientPlan.CreateLive(graph,elements,diodes,generator,supply,scope,scope.Settings.StepSeconds,2*window,20001,thermal,storage:storage);
                    DcPowerSupply finalSupply; return FromTransient(scope,plan.Run(out finalSupply));
                }
                catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
                { return new ScopeFrame("ACQUISITION REFUSED: "+ex.Message); }
            }
            // A DC solution is displayed as an explicitly labelled flat
            // snapshot, not invented noise or a fake time-varying acquisition.
            var op=NonlinearStorageSolver.OperatingPoint(graph,elements,diodes,supply,storage);
            if(!op.Ok) return new ScopeFrame("DC FAILED: "+op.FailureDetail);
            try { NonlinearStorageSolver.Validate(op.System,op.X,elements,storage); }
            catch(InvalidOperationException ex) { return new ScopeFrame("DC MODEL LIMIT: "+ex.Message); }
            if(scope.Settings.Mode!=ScopeTriggerMode.Auto&&scope.Settings.Mode!=ScopeTriggerMode.Roll) return new ScopeFrame("WAITING: a static DC snapshot has no edge trigger.",isStatic:true);
            int points=101;
            if(scope.Settings.SampleRateHz>0)
            {
                points=(int)Math.Round(window*scope.Settings.SampleRateHz,MidpointRounding.AwayFromZero)+1;
                if(points<2) points=2;
                if(points>ScopeAcquisitionSettings.MaximumRecordPoints)
                    return new ScopeFrame("RECORD TOO LARGE: time/div × sample rate exceeds "
                        +ScopeAcquisitionSettings.MaximumRecordPoints+" points; reduce time/div or the sample rate.");
            }
            var time=new double[points]; var traces=new List<ScopeTrace>();
            for(int i=0;i<time.Length;i++) time[i]=window*(i/(double)(points-1)-scope.Settings.PretriggerFraction);
            foreach(var c in scope.Channels) if(c.Settings.Enabled&&c.Tip.HasValue)
            {
                double v=c.Settings.AcquireVolts(op.VoltageBetween(BenchScopeNetwork.Input(scope,c),BenchScopeNetwork.Return(scope,c)),0);
                var values=new double[time.Length]; for(int i=0;i<values.Length;i++) values[i]=v;
                traces.Add(new ScopeTrace(c.Number,time,values));
            }
            return new ScopeFrame(traces.Count>0?"SIMULATED · DC SNAPSHOT · not a transient record":"NO CHANNEL: enable a channel and attach its tip.",time,traces,isStatic:true,settings:CaptureSettings(scope),acquisition:scope.Settings,inputTopology:scope.InputTopology);
        }
        private static Dictionary<int,ScopeChannelSettings> CaptureSettings(BenchOscilloscope scope)
        {
            var settings=new Dictionary<int,ScopeChannelSettings>(); foreach(var c in scope.Channels) settings.Add(c.Number,c.Settings); return settings;
        }
        /// <summary>Linear reconstruction of the receiver stream at the
        /// instrument's uniform grid (times relative to the trigger). Clamped
        /// at the record ends; the bracket pointer only moves forward because
        /// the grid is strictly increasing.</summary>
        private static void InterpolateUniform(ReadOnlySpan<double> sourceTime,ReadOnlySpan<double> sourceValues,
            double trigger,ReadOnlySpan<double> relativeTime,Span<double> destination)
        {
            if(sourceTime.Length!=sourceValues.Length||sourceTime.Length<2)
                throw new ArgumentException("Interpolation needs paired source samples with at least two points.");
            if(relativeTime.Length!=destination.Length) throw new ArgumentException("Grid and destination lengths must match.");
            int last=sourceTime.Length-1;
            int bracket=0;
            for(int i=0;i<relativeTime.Length;i++)
            {
                double absolute=trigger+relativeTime[i];
                if(absolute<=sourceTime[0]) { destination[i]=sourceValues[0]; continue; }
                if(absolute>=sourceTime[last]) { destination[i]=sourceValues[last]; continue; }
                while(bracket+1<last&&sourceTime[bracket+1]<=absolute) bracket++;
                double t0=sourceTime[bracket],t1=sourceTime[bracket+1];
                double f=(absolute-t0)/(t1-t0);
                destination[i]=sourceValues[bracket]+(sourceValues[bracket+1]-sourceValues[bracket])*f;
            }
        }
        private static double[] ReceiverSamples(ScopeProbeChannel channel,TransientResult run)
        {
            ScopeChannelSettings captured;
            if(run.ReceiverSettingsByChannel.TryGetValue(channel.Number,out captured))
            {
                double[] samples;
                return ScopeReceiver.SameFrontEnd(captured,channel.Settings)&&run.ReceiverVoltageByChannel.TryGetValue(channel.Number,out samples)
                    &&samples.Length==run.Time.Length?samples:Array.Empty<double>();
            }
            var input=run.Voltage(BenchScopeNetwork.ReadOwner(channel.Number));
            if(input.Length!=run.Time.Length) return Array.Empty<double>();
            return ScopeReceiver.Process(channel.Settings,run.Time,input);
        }
        public static ScopeFrame FromTransient(BenchOscilloscope scope,TransientResult run,bool latest=false,bool followLiveWindow=false)
        {
            if(run==null||!run.Ok) return new ScopeFrame("ACQUISITION FAILED: "+(run==null?"no circuit run":run.FailureDetail));
            if(run.ReceiverInputTopology.HasValue&&run.ReceiverInputTopology.Value!=scope.InputTopology) return new ScopeFrame("STALE RUN: input hardware topology changed; recompile and acquire.");
            if(!scope.HasRequiredReturns) return new ScopeFrame("NO RETURN: shared-input scopes need a common clip; isolated-input instruments need each enabled channel's own return.");
            if(run.Time.Length<2) return new ScopeFrame("NO DATA: transient record is too short.");
            double maximumStep = 0;
            for(int i=0;i<run.Time.Length;i++)
            {
                if(double.IsNaN(run.Time[i])||double.IsInfinity(run.Time[i])||(i>0&&run.Time[i]<=run.Time[i-1]))
                    return new ScopeFrame("INVALID DATA: time must be finite and strictly increasing.");
                if (i > 0)
                    maximumStep = Math.Max(maximumStep, run.Time[i] - run.Time[i-1]);
            }
            // Same channel order and noise-before-bandwidth refusal precedence.
            // A maximum over the validated axis replaces a full scan per channel.
            foreach(var c in scope.Channels) if(c.Settings.Enabled&&c.Tip.HasValue&&c.Settings.ReceiverNoiseRmsVolts>0)
                if(maximumStep>(1+1e-9)/(20*c.Settings.NoiseKnotRateHz))
                    return new ScopeFrame("UNDERSAMPLED RECEIVER NOISE: reduce integration timestep to <= 1/(20 * noise knot rate).");
            foreach(var c in scope.Channels) if(c.Settings.Enabled&&c.Tip.HasValue&&c.Settings.ReceiverBandwidthHz>0)
                if(maximumStep>(1+1e-9)/(20*c.Settings.ReceiverBandwidthHz))
                    return new ScopeFrame("UNDERSAMPLED RECEIVER BANDWIDTH: reduce integration timestep to <= 1/(20 * receiver bandwidth Hz).");
            var received=new Dictionary<int,double[]>();
            foreach(var c in scope.Channels) if(c.Settings.Enabled&&c.Tip.HasValue)
            {
                var samples=ReceiverSamples(c,run);
                if(samples.Length!=run.Time.Length) return new ScopeFrame("STALE RUN: scope front-end samples are absent. Acquire again after attaching probes.");
                try { ScopeRawRecordStatistics.Validate(run.Time,samples); }
                catch(ArgumentException ex) { return new ScopeFrame("INVALID RAW RECEIVER CH"+c.Number+": "+ex.Message); }
                received.Add(c.Number,samples);
            }
            double nominalWindow=10*scope.Settings.SecondsPerDivision;
            double start=run.Time[0],end=run.Time[run.Time.Length-1];
            if(scope.Settings.Mode==ScopeTriggerMode.Roll&&run.ScopeHistory!=null&&run.ScopeHistory.HasIntervals
                &&end-start<nominalWindow*(1-1e-8)&&run.ScopeHistory.StartSeconds<start)
            {
                bool visible=false;
                foreach(var channel in scope.Channels) if(channel.Settings.Enabled&&received.ContainsKey(channel.Number)) visible=true;
                if(visible)
                {
                    var history=run.ScopeHistory.Select(Math.Max(0,end-nominalWindow),end);
                    if(history.HasData&&history.EndSeconds-history.StartSeconds>end-start)
                        return ScopeHistoryAcquisition.Frame(scope,run,history);
                }
            }
            // Live Auto may show the accepted samples during warm-up or on a
            // coarse clock. Never invent intermediate samples or relax receiver
            // sampling guards; Normal/Single retain their exact trigger window.
            bool rollMode=scope.Settings.Mode==ScopeTriggerMode.Roll;
            bool rolling=rollMode||(latest&&followLiveWindow&&scope.Settings.Mode==ScopeTriggerMode.Auto);
            double window=rolling?Math.Min(end-start,Math.Max(nominalWindow,maximumStep*10)):nominalWindow;
            double pre=rollMode?window:window*scope.Settings.PretriggerFraction;
            double trigger=start+pre; bool triggered=false;
            if(rollMode) trigger=end;
            else if(latest) trigger=Math.Max(start,end-window)+pre;
            var triggerChannel=scope.Channel(scope.Settings.TriggerChannel);
            double[] source; if(!received.TryGetValue(triggerChannel.Number,out source)) source=Array.Empty<double>();
            ScopeTriggerCrossing triggerCrossing=null;
            if(!rollMode&&triggerChannel.Settings.Enabled&&triggerChannel.Tip.HasValue&&source.Length==run.Time.Length)
            {
                triggerCrossing=ScopeTriggerSearch.Find(run.Time,source,scope.Settings.TriggerLevelVolts,scope.Settings.Slope,
                    window,scope.Settings.PretriggerFraction,latest);
                if(triggerCrossing!=null) { trigger=triggerCrossing.Seconds; triggered=true; }
            }
            if(!triggered&&scope.Settings.Mode!=ScopeTriggerMode.Auto&&!rollMode) return new ScopeFrame("WAITING FOR TRIGGER: no qualifying edge with a complete pre/post-trigger window.");
            if(!ScopePhysicalTime.AtOrAfter(end,start+window)) return new ScopeFrame("SHORT RECORD: acquire a longer circuit record or reduce time/div.");
            double left=trigger-pre,right=left+window;
            int first=ScopeSampleKernels.LowerBound(run.Time,ScopePhysicalTime.LowerSearchBoundary(left));
            int last=ScopeSampleKernels.UpperBound(run.Time,ScopePhysicalTime.UpperSearchBoundary(right))-1;
            if(last-first<1) return new ScopeFrame("NO DATA: timestep is too coarse for the display window.");
            double sampleRate=scope.Settings.SampleRateHz;
            double[] time;
            if(sampleRate>0)
            {
                // The instrument's own horizontal axis: a uniform acquisition
                // grid of the whole 10-division window at the requested
                // sample rate, independent of the solver's adaptive steps.
                // Each grid point is the linear reconstruction of the
                // receiver stream at that instant (the bandwidth/noise guards
                // above keep that stream oversampled), so a decimated grid
                // selects real samples and a finer grid re-samples a
                // reconstructed smooth signal — the status and the front-
                // panel readout always name the solver's actual max step
                // beside the grid rate, so a request is never shown as a
                // measurement.
                long points=(long)Math.Round(window*sampleRate,MidpointRounding.AwayFromZero)+1;
                if(points<2) points=2;
                if(points>ScopeAcquisitionSettings.MaximumRecordPoints)
                    return new ScopeFrame("RECORD TOO LARGE: time/div × sample rate exceeds "
                        +ScopeAcquisitionSettings.MaximumRecordPoints+" points; reduce time/div or the sample rate.");
                time=new double[points];
                double gridStep=window/(points-1);
                for(int i=0;i<points;i++) time[i]=-pre+i*gridStep;
            }
            else
            {
                time=new double[last-first+1];
                ScopeSampleKernels.CopyRelativeTimes(run.Time.AsSpan(first,time.Length),time,trigger);
            }
            var traces=new List<ScopeTrace>();
            foreach(var c in scope.Channels) if(c.Settings.Enabled&&c.Tip.HasValue)
            {
                var input=received[c.Number];
                var values=new double[time.Length];
                if(sampleRate>0) InterpolateUniform(run.Time.AsSpan(),input.AsSpan(),trigger,time.AsSpan(),values.AsSpan());
                else Array.Copy(input,first,values,0,values.Length);
                traces.Add(new ScopeTrace(c.Number,time,values));
            }
            string status=traces.Count==0?"NO CHANNEL: attach and enable a tip.":rollMode?"SIMULATED · ROLL · newest sample at 0 s":triggered
                ?"SIMULATED · TRIGGERED"+(scope.Settings.Mode==ScopeTriggerMode.Single?" · SINGLE HELD":" · frame held")
                :"SIMULATED · AUTO / no edge · frame held";
            status+=" · "+BenchFrequencyPolicy.Description(run.Fidelity);
            if(rolling) status+=" · LIVE window "+window.ToString("G5",System.Globalization.CultureInfo.InvariantCulture)+" s · "+time.Length+" accepted samples";
            if(rolling&&window<nominalWindow*(1-1e-8)) status+=" · PARTIAL HISTORY: requested "+nominalWindow.ToString("G5",System.Globalization.CultureInfo.InvariantCulture)+" s; no older samples invented";
            foreach(var c in scope.Channels) if(c.Settings.Enabled&&c.Tip.HasValue)
            {
                if(c.Settings.ReceiverBandwidthHz>0) status+=" · CH"+c.Number+" one-pole BW "+c.Settings.ReceiverBandwidthHz.ToString("G6",System.Globalization.CultureInfo.InvariantCulture)+" Hz";
                if(c.Settings.AdcBits>0) status+=" · CH"+c.Number+" ADC "+c.Settings.AdcBits+" bit (rails follow V/div at ±4 divisions)";
                if(c.Settings.ReceiverNoiseRmsVolts>0) status+=" · CH"+c.Number+" receiver noise";
            }
            if(sampleRate>0)
            {
                status+=" · ACQ "+time.Length+" pts @ "+sampleRate.ToString("G6",System.Globalization.CultureInfo.InvariantCulture)
                    +" Hz uniform grid (instrument timebase, independent of the solver step)";
                if(maximumStep>0)
                    status+=sampleRate>1/maximumStep*(1+1e-9)
                        ?" · grid above solver rate: linear reconstruction of the receiver stream (solver max Δt "+maximumStep.ToString("G6",System.Globalization.CultureInfo.InvariantCulture)+" s)"
                        :" · decimated from the solver stream (max Δt "+maximumStep.ToString("G6",System.Globalization.CultureInfo.InvariantCulture)+" s)";
            }
            return new ScopeFrame(status,time,traces,triggered,settings:CaptureSettings(scope),acquisition:scope.Settings,triggerAbsoluteSeconds:trigger,inputTopology:scope.InputTopology,sourceTimeline:run.SourceTimeline,integrationStepSeconds:double.IsFinite(run.StepSeconds)&&run.StepSeconds>0?run.StepSeconds:(double?)null,fidelity:run.Fidelity,scheduledEvents:run.ScheduledEventReceipts,initialState:run.InitialState,triggerCrossing:triggerCrossing,
                maximumIntegrationStepSeconds:double.IsFinite(run.MaximumStepSeconds)&&run.MaximumStepSeconds>0?run.MaximumStepSeconds:(double?)null,
                generatorBoundaries:run.GeneratorBoundaryReceipts);
        }
    }
}
