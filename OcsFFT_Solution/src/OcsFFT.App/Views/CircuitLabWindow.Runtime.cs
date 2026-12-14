using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private TransientSession _runtimeSession;
        private TransientResult _runtimeLastPublished;
        private CancellationTokenSource _runtimeCancellation;
        private DispatcherTimer _runtimeTimer;
        private readonly Stopwatch _runtimeWall=new Stopwatch();
        private bool _runtimeBusy,_runtimePaused,_runtimeStepSource;
        private int _runtimeEpoch,_runtimeBatch=16;
        private double _runtimeRate,_runtimeRequested,_runtimeLastWall;
        private double _runtimeDisplayUnit=1;
        private string _runtimeDisplaySymbol="s";
        private string _runtimeClockDetail="";
        private void InitializeRuntimeTransport()
        {
            _runtimeTimer=new DispatcherTimer(DispatcherPriority.Background) {Interval=TimeSpan.FromMilliseconds(33)};
            _runtimeTimer.Tick+=OnRuntimeTick;
            Closed+=(s,e)=> { InvalidateRuntime("Window closed"); if(_floatingWorkspaceDock!=null) _floatingWorkspaceDock.Close(); };
        }
        private void InvalidateRuntime(string reason)
        {
            _projectPhysicalSession=null;
            _projectPhysicalAccepted=null;
            if(_scene!=null) _scene.PhysicalPublication=null;
            LabLog(Enf.OcsFFT.App.Lab.LabLogLevel.Info,"runtime.invalidate","epoch="+_runtimeEpoch+" reason="+reason);
            _auditCancellation?.Cancel(); _lastAuditText=null; _lastNoiseCsv=null; _lastUncertaintyCsv=null; _lastSensitivityCsv=null; _lastBandUncertaintyCsv=null; _lastBandReport=null; _lastAcPowerCsv=null; _lastTwoPortCsv=null; _lastCrossNoiseCsv=null; _lastTwoPortSweep=null; _lastReferenceComparisonCsv=null; _lastDiffusionNoiseCsv=null; _lastLoadedTwoPortCsv=null; _lastRebiasedTerminationCsv=null; _lastDiodeThermalCsv=null; _lastOperatingMap=null; _lastMixedNoiseMap=null; _lastThermalModulation=null; _lastDiodeCharge=null; _lastJunctionNoise=null; _lastJunctionNoiseCsv=null; _lastDiodeChargeCsv=null; _lastDiodeThermalNoiseCsv=null;
            _bandPlotWindow?.Close(); _bandPlotWindow=null;
            _runtimeEpoch++; _runtimeTimer?.Stop(); _runtimeCancellation?.Cancel();
            _runtimeCancellation?.Dispose(); _runtimeCancellation=null; _runtimeSession=null; _runtimeLastPublished=null;
            _runtimeWall.Stop(); _runtimePaused=false;
            ResetScopeEventBinding();
            RefreshRuntimeSchedule();
            if(RuntimeBalanceText!=null) RuntimeBalanceText.Text="No accepted balance snapshot; initial capacitor currents may be undetermined.";
            if(PartOperatingText!=null) PartOperatingText.Text="";
            _scene?.ResetLedObservations();
            ResetElectricalVisualFrame(reason);
            if(MaterialReadbackText!=null) MaterialReadbackText.Text="Nonlinear material state reset; Play recomputes the DC bias.";
            if(ThermalReadbackText!=null) ThermalReadbackText.Text="Thermal state reset; Play starts components at ambient.";
            if(RuntimeClockText!=null) RuntimeClockText.Text="STOPPED · "+reason+" · Play starts a new trajectory using the selected storage initial state";
        }
        private static double RuntimeNumber(string text)
        {
            double value;
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out value)||double.IsNaN(value)||double.IsInfinity(value))
                throw new ArgumentException("Runtime fields require finite numbers with a decimal point.");
            return value;
        }
        private static double RuntimeSeconds(string text,int index)
        { return RuntimeNumber(text)*Math.Pow(10,-3*Math.Max(0,index)); }
        private async void OnRuntimePlay(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_runtimeBusy) { RuntimeClockText.Text="Waiting for the current accepted-step boundary…"; return; }
            if(HasProjectPhysicalNetwork) { await PlayProjectPhysical(); return; }
            try
            {
                bool continuous=RuntimeRecordMode.IsChecked!=true;
                var initialState=RuntimeUnenergizedCheck.IsChecked==true?TransientInitialState.UnenergizedStorage:TransientInitialState.DcEquilibrium;
                double presentationInterval=RuntimeSeconds(RuntimeStepBox.Text,RuntimeStepUnit.SelectedIndex);
                _runtimeDisplayUnit=Math.Pow(10,-3*Math.Max(0,RuntimeStepUnit.SelectedIndex));
                _runtimeDisplaySymbol=new[]{"s","ms","µs","ns","ps","fs"}[Math.Max(0,Math.Min(5,RuntimeStepUnit.SelectedIndex))];
                double step=RuntimeSeconds(RuntimeEngineStepBox.Text,RuntimeEngineStepUnit.SelectedIndex);
                double duration=RuntimeSeconds(RuntimeDurationBox.Text,RuntimeDurationUnit.SelectedIndex);
                double rate=RuntimeNumber(RuntimeRateBox.Text),ambient=RuntimeNumber(RuntimeAmbientBox.Text);
                if(step<=0||duration<=0||rate<=0||ambient<=-273.15||ambient>2000) throw new ArgumentException("Positive step, duration, pacing and ambient above absolute zero (up to 2000 °C) are required.");
                var playback=new BenchPlaybackClock(presentationInterval,rate);
                // Unit selection affects labels only; playback is explicitly physical seconds per wall second.
                rate=playback.PhysicalSecondsPerWallSecond;
                var clock=BenchClockSelection.Resolve(step,_generator,_dcSupply,_scope,_resistorThermalBindings);
                step=clock.InternalStepSeconds;
                _runtimeClockDetail=clock.Description+" · "+BenchFrequencyPolicy.Description(RuntimeIdealNetworkCheck.IsChecked==true?BenchModelFidelity.IdealLumpedNetwork:BenchModelFidelity.ConservativeBreadboard);
                if(_runtimeSession!=null&&_runtimeSession.State==SimulationRunState.Paused
                    &&_runtimeSession.Fidelity==(RuntimeIdealNetworkCheck.IsChecked==true?BenchModelFidelity.IdealLumpedNetwork:BenchModelFidelity.ConservativeBreadboard)
                    &&_runtimeSession.InitialState==initialState&&_runtimeSession.IsContinuous==continuous&&(continuous||_runtimeSession.EndSeconds==duration)&&_ambientCelsius==ambient&&!_runtimeStepSource)
                {
                    _runtimeSession.RefineMaximumStep(step);
                    _runtimeClockDetail+=" · retained trajectory ceiling "+_runtimeSession.MaximumStepSeconds.ToString("G6",CultureInfo.InvariantCulture)+" s";
                    _runtimeCancellation?.Dispose(); _runtimeCancellation=new CancellationTokenSource();
                    _runtimeSession.Play(); _runtimePaused=false; _runtimeRate=rate;
                    _runtimeLastWall=_runtimeWall.Elapsed.TotalSeconds; _runtimeWall.Start(); _runtimeTimer.Start(); RefreshRuntimeSchedule(); return;
                }
                _ambientCelsius=ambient; AmbientTemperatureBox.Text=ambient.ToString("G8",CultureInfo.InvariantCulture);
                bool stepSource=_runtimeStepSource; _runtimeStepSource=false;
                RebuildElements();
                if(_passiveCompilationFailure.Length>0) throw new ArgumentException(_passiveCompilationFailure);
                var elements=ElementsWithProbe(); string runtimeReference;
                var graph=BenchReference.Prepare(_solverGraph??_graph,_dcSupply,_generator,out runtimeReference);
                var diodes=new List<DiodeElement>(_diodes); var supply=_dcSupply.Clone();
                var drives=new Dictionary<ComponentInstanceId,Func<double,double>>();
                if(stepSource&&!_generator.HasTips)
                {
                    ComponentInstanceId source,observed; string why;
                    if(!FindSourceAndObserver(out source,out observed,out why)) throw new ArgumentException(why);
                    foreach(var element in elements) if(element.Owner==source)
                    { double value=element.Source.Typ; drives.Add(source,t=>t<=0?0:value); break; }
                }
                int capacity=4096;
                foreach(var channel in _scope.Channels) if(channel.Tip.HasValue)
                {
                    double required=Math.Ceiling(10*_scope.Settings.SecondsPerDivision/step)+2;
                    if(required>20001&&_scope.Settings.Mode!=ScopeTriggerMode.Roll) throw new ArgumentException("Scope display window exceeds 20,001 buffered samples. Reduce time/div or choose a valid larger step; do not bypass sampling limits.");
                    capacity=Math.Max(capacity,(int)Math.Min(20001,required));
                }
                LabLog(Enf.OcsFFT.App.Lab.LabLogLevel.Info,"runtime.start","epoch="+_runtimeEpoch+" step="+step+" duration="+duration+" capacity="+capacity+" elements="+elements.Count);
                var plan=BenchTransientPlan.CreateLive(graph,elements,diodes,_generator,supply,_scope,clock.RequestedStepSeconds,duration,capacity,_resistorThermalBindings,drives,_storageBindings,RuntimeIdealNetworkCheck.IsChecked==true?BenchModelFidelity.IdealLumpedNetwork:BenchModelFidelity.ConservativeBreadboard,initialState);
                _runtimeClockDetail+=" · "+plan.FiniteSourceClock.Describe();
                _runtimeClockDetail+=" · record needs at least "+plan.MinimumStepsAtCeiling.ToString("G5",CultureInfo.InvariantCulture)+" steps"
                    +" · raw history <= "+plan.HistorySpanAtCeiling.ToString("G5",CultureInfo.InvariantCulture)+" s at initial ceiling";
                if(plan.MinimumStepsAtCeiling>1e8) StatusLine.Text="Long numerical run: at least "+plan.MinimumStepsAtCeiling.ToString("G5",CultureInfo.InvariantCulture)+" accepted steps. No real-time completion promised; choose shorter physical record or slower playback.";
                _runtimeBatch=plan.SuggestedBatchSize;
                _runtimeCancellation=new CancellationTokenSource(); int epoch=_runtimeEpoch;
                _runtimeBusy=true; RefreshRuntimeSchedule(); RuntimeClockText.Text="INITIALIZING · solving initial-state constraints off the UI thread…";
                try
                {
                    var session=await Task.Run(()=>plan.StartSession(continuous));
                    if(epoch!=_runtimeEpoch) return;
                    _runtimeSession=session;
                    if(session.State==SimulationRunState.Faulted) throw new InvalidOperationException(session.FailureDetail);
                    if(session.ReferenceDomains!=null) LabLog(Enf.OcsFFT.App.Lab.LabLogLevel.Info,"runtime.reference-domains",session.ReferenceDomains.Describe());
                    session.Play(); _runtimeRate=rate; _runtimeRequested=0; _runtimeLastWall=0;
                    if(_runtimePaused) { session.Pause(); RuntimeClockText.Text="PAUSED · initialized at t = 0 s"; return; }
                    _runtimeWall.Restart(); _runtimeTimer.Start();
                    RuntimeClockText.Text="RUNNING · t = 0 s · "+initialState+" · "+_runtimeClockDetail;
                }
                finally { _runtimeBusy=false; RefreshRuntimeSchedule(); }
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            { LabLogException(ex); InvalidateRuntime("Start refused"); RuntimeClockText.Text="REFUSED · "+ex.Message; ResultBox.Text=ex.Message; }
        }
        private void OnRuntimePause(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_projectPhysicalSession!=null||HasProjectPhysicalNetwork) { PauseProjectPhysical(); return; }
            _runtimePaused=true; _runtimeTimer?.Stop(); _runtimeWall.Stop(); _runtimeCancellation?.Cancel();
            if(!_runtimeBusy) _runtimeSession?.Pause();
            RuntimeClockText.Text=_runtimeBusy?"PAUSING · waiting for accepted-step boundary":"PAUSED · t = "+(_runtimeSession==null?"0":_runtimeSession.Time.ToString("G9",CultureInfo.InvariantCulture))+" s";
            RefreshRuntimeSchedule();
        }
        private void OnRuntimeStop(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            InvalidateRuntime("Reset to t = 0");
            if(HasProjectPhysicalNetwork)
            {
                try { _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes); }
                catch(Exception ex) { LabLogException(ex); ResultBox.Text="Physical initial scene rebuild refused: "+ex.Message; }
            }
        }
        private async void OnRuntimeTick(object sender,EventArgs e)
        {
            if(_projectPhysicalSession!=null) { await TickProjectPhysical(); return; }
            if(_runtimeBusy||_runtimePaused||_runtimeSession==null) return;
            var session=_runtimeSession; int epoch=_runtimeEpoch; var token=_runtimeCancellation.Token;
            double wall=_runtimeWall.Elapsed.TotalSeconds;
            double requested=_runtimeRequested+Math.Max(0,wall-_runtimeLastWall)*_runtimeRate;
            _runtimeRequested=session.IsContinuous?requested:Math.Min(session.EndSeconds,requested); _runtimeLastWall=wall;
            double nextBoundary=session.NextAttemptTimeSeconds;
            if(double.IsFinite(nextBoundary)&&nextBoundary>_runtimeRequested)
            {
                double wait=Math.Max(0,nextBoundary-_runtimeRequested)/_runtimeRate;
                RuntimeClockText.Text="RUNNING · t = "+session.Time.ToString("G9",CultureInfo.InvariantCulture)
                    +" s · next solved step in "+wait.ToString("F1",CultureInfo.InvariantCulture)
                    +" wall s · step "+session.StepSeconds.ToString("G5",CultureInfo.InvariantCulture)
                    +" s / pace "+_runtimeRate.ToString("G5",CultureInfo.InvariantCulture)+" sim s/wall s";
                return;
            }
            _runtimeBusy=true;
            if(RuntimeSchedulePanel.IsExpanded) RefreshRuntimeSchedule();
            try
            {
                double target=_runtimeRequested;
                var run=await Task.Run(()=> { BenchWorkerSlice.AdvanceUntil(session,target,.020,token); return session.Snapshot(); });
                if(epoch!=_runtimeEpoch) return;
                _runtimeLastPublished=run;
                if(_runtimePaused) session.Pause();
                RuntimeClockText.Text=session.State.ToString().ToUpperInvariant()+" · t = "+BenchPlaybackClock.FormatTime(session.Time,_runtimeDisplayUnit,_runtimeDisplaySymbol)
                    +" · "+session.AcceptedSteps+" steps · requested "+_runtimeRate.ToString("G3",CultureInfo.InvariantCulture)+" sim s/wall s"
                    +" · behind "+BenchPlaybackClock.FormatTime(Math.Max(0,_runtimeRequested-session.Time),_runtimeDisplayUnit,_runtimeDisplaySymbol)
                    +(_runtimeRequested-session.Time>Math.Max(session.StepSeconds*2,_runtimeRate*.1)?" · slower than requested playback; physics steps NOT skipped":"")
                    +" · "+(session.UsesErrorControl?"electrical-storage error control · rejected "+session.RejectedSteps:"sampling-limited fixed step")
                    +" · next engine step "+session.StepSeconds.ToString("G5",CultureInfo.InvariantCulture)+" s · "+_runtimeClockDetail;
                if(session.State==SimulationRunState.Faulted)
                {
                    LabLog(Enf.OcsFFT.App.Lab.LabLogLevel.Error,"runtime.fault","time="+session.Time+" steps="+session.AcceptedSteps+" detail="+session.FailureDetail);
                    _runtimeTimer.Stop();
                    _runtimeWall.Stop();
                    ShowRuntimeBalance(run);
                    if(_values.TryGet(_lastPicked,out var selectedJunction)&&selectedJunction.Junction?.Depletion!=null)
                {
                    try { MaterialReadbackText.Text=JunctionStorageEvidence.Create(_lastPicked,selectedJunction,run).Describe(); }
                    catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
                    { MaterialReadbackText.Text="Accepted depletion evidence unavailable: "+ex.Message; }
                }
                UpdatePartObservations(run);
                    ResultBox.Text=session.FailureDetail;
                    RuntimeClockText.Text="FAULT · last accepted t="+session.Time.ToString("G9",CultureInfo.InvariantCulture)
                        +" s · "+session.FailureDetail+" · no failed trial state was published; accepted balance remains exportable";
                    ScopeStatusText.Text="RUNTIME FAULT · existing scope capture is unchanged and may predate the last accepted circuit state. Its capture/export time axis has NOT advanced.";
                    return;
                }
                if(session.State==SimulationRunState.Completed) { LabLog(Enf.OcsFFT.App.Lab.LabLogLevel.Info,"runtime.complete","time="+session.Time+" steps="+session.AcceptedSteps); _runtimeTimer.Stop(); _runtimeWall.Stop(); }
                var measured=session.SupplySnapshot(); if(measured!=null) { _dcSupply=measured; _scene.DcSupply=measured; RefreshSupplyReadback(); _scene.RefreshSupplyDisplays(); }
                var generated=session.GeneratorSnapshot();
                if(generated!=null) { _generator=generated; _scene.Generator=generated; _scene.RefreshGeneratorDisplays(); }
                if(run.TemperatureCelsiusByComponent.Count>0)
                {
                    double hottest=double.NegativeInfinity; ComponentInstanceId hottestId=default(ComponentInstanceId);
                    foreach(var temperature in run.TemperatureCelsiusByComponent) if(temperature.Value>hottest) { hottest=temperature.Value; hottestId=temperature.Key; }
                    RuntimeClockText.Text+=" · hottest "+hottestId+" "+hottest.ToString("F2",CultureInfo.InvariantCulture)+" °C";
                    double selectedTemperature;
                    if(run.TemperatureCelsiusByComponent.TryGetValue(_lastPicked,out selectedTemperature))
                        ThermalReadbackText.Text=_lastPicked+" · "+selectedTemperature.ToString("F3",CultureInfo.InvariantCulture)+" °C · single thermal mass / ambient model";
                    else ThermalReadbackText.Text="Select a thermally modelled resistor for its temperature. Hottest: "+hottestId+" "+hottest.ToString("F2",CultureInfo.InvariantCulture)+" °C";
                }
                MaterialReadbackText.Text="No configured nonlinear storage in this trajectory.";
                foreach(var pair in run.NonlinearStorageByComponent)
                {
                    if(!run.NonlinearStorageByComponent.ContainsKey(_lastPicked)||pair.Key==_lastPicked)
                    { MaterialReadbackText.Text=DescribeMaterialReadback(pair.Key,pair.Value); if(pair.Key==_lastPicked) break; }
                }
                UpdatePartObservations(run);
                ShowRuntimeBalance(run);
                PublishScopeTransient(run,true);
                if(WorkspaceDockContent.Content==AnalysisResultsHost&&_workspaceDockVisible&&(_floatingWorkspaceDock!=null||RightDockHost.IsVisible))
                {
                    var observed=_lastPicked;
                    if(observed.IsEmpty) { ComponentInstanceId source; string why; FindSourceAndObserver(out source,out observed,out why); }
                    if(!observed.IsEmpty&&run.Voltage(observed).Length==run.Time.Length)
                        PlotTransient(run,observed,"Shared clock · "+observed);
                }
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            { LabLogException(ex); InvalidateRuntime("Solver fault"); ResultBox.Text=ex.Message; RuntimeClockText.Text="FAULT · "+ex.Message; }
            finally { _runtimeBusy=false; RefreshRuntimeSchedule(); }
        }
    }
}
