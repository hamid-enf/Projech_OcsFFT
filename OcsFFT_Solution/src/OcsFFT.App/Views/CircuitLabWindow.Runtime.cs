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
        private CancellationTokenSource _runtimeCancellation;
        private DispatcherTimer _runtimeTimer;
        private readonly Stopwatch _runtimeWall=new Stopwatch();
        private bool _runtimeBusy,_runtimePaused,_runtimeStepSource;
        private int _runtimeEpoch,_runtimeBatch=16;
        private double _runtimeRate,_runtimeRequested,_runtimeLastWall;
        private void InitializeRuntimeTransport()
        {
            _runtimeTimer=new DispatcherTimer(DispatcherPriority.Background) {Interval=TimeSpan.FromMilliseconds(100)};
            _runtimeTimer.Tick+=OnRuntimeTick;
            Closed+=(s,e)=> { InvalidateRuntime("Window closed"); if(_floatingWorkspaceDock!=null) _floatingWorkspaceDock.Close(); };
        }
        private void InvalidateRuntime(string reason)
        {
            _runtimeEpoch++; _runtimeTimer?.Stop(); _runtimeCancellation?.Cancel();
            _runtimeCancellation?.Dispose(); _runtimeCancellation=null; _runtimeSession=null;
            _runtimeWall.Stop(); _runtimePaused=false;
            if(ThermalReadbackText!=null) ThermalReadbackText.Text="Thermal state reset; Play starts components at ambient.";
            if(RuntimeClockText!=null) RuntimeClockText.Text="STOPPED · "+reason+" · Play starts a new DC-initialized trajectory";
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
        {
            if(_runtimeBusy) { RuntimeClockText.Text="Waiting for the current accepted-step boundary…"; return; }
            try
            {
                double step=RuntimeSeconds(RuntimeStepBox.Text,RuntimeStepUnit.SelectedIndex);
                double duration=RuntimeSeconds(RuntimeDurationBox.Text,RuntimeDurationUnit.SelectedIndex);
                double rate=RuntimeNumber(RuntimeRateBox.Text),ambient=RuntimeNumber(RuntimeAmbientBox.Text);
                if(step<=0||duration<=0||rate<=0||ambient<=-273.15||ambient>2000) throw new ArgumentException("Positive step, duration, pacing and ambient above absolute zero (up to 2000 °C) are required.");
                if(_runtimeSession!=null&&_runtimeSession.State==SimulationRunState.Paused&&_runtimeSession.StepSeconds==step
                    &&_runtimeSession.EndSeconds==duration&&_ambientCelsius==ambient&&!_runtimeStepSource)
                {
                    _runtimeCancellation?.Dispose(); _runtimeCancellation=new CancellationTokenSource();
                    _runtimeSession.Play(); _runtimePaused=false; _runtimeRate=rate;
                    _runtimeLastWall=_runtimeWall.Elapsed.TotalSeconds; _runtimeWall.Start(); _runtimeTimer.Start(); return;
                }
                _ambientCelsius=ambient; AmbientTemperatureBox.Text=ambient.ToString("G8",CultureInfo.InvariantCulture);
                bool stepSource=_runtimeStepSource; _runtimeStepSource=false;
                RebuildElements();
                if(_passiveCompilationFailure.Length>0) throw new ArgumentException(_passiveCompilationFailure);
                var elements=ElementsWithProbe(); var graph=new CircuitGraph();
                foreach(var net in (_solverGraph??_graph).Nets) graph.AddNet(net.Id,net.IsGround);
                var diodes=new List<DiodeElement>(_diodes); var supply=_dcSupply.Clone();
                var drives=new Dictionary<ComponentInstanceId,Func<double,double>>();
                foreach(var channel in _generator.Channels) if(channel.Connected&&channel.Settings.Enabled)
                {
                    var settings=channel.Settings;
                    if(Math.Max(settings.MaximumFrequencyHz,settings.NoiseRmsVolts>0?settings.NoiseKnotRateHz:0)>100000||step>settings.MaximumStepSeconds()*(1+1e-10))
                        throw new ArgumentException("Generator bandwidth/sampling guard: reduce timestep or frequency; runtime does not bypass model validity.");
                    foreach(var element in elements) { element.CheckRange(settings.MinimumFrequencyHz); element.CheckRange(Math.Max(settings.MaximumFrequencyHz,settings.NoiseRmsVolts>0?settings.NoiseKnotRateHz:0)); }
                    drives.Add(GeneratorNetwork.SourceOwner(channel.Number),settings.SourceVolts);
                }
                if(stepSource&&!_generator.HasTips)
                {
                    ComponentInstanceId source,observed; string why;
                    if(!FindSourceAndObserver(out source,out observed,out why)) throw new ArgumentException(why);
                    foreach(var element in elements) if(element.Owner==source)
                    { double value=element.Source.Typ; drives.Add(source,t=>t<=0?0:value); break; }
                }
                foreach(var channel in _scope.Channels) if(channel.Settings.Enabled&&channel.Tip.HasValue&&channel.Settings.ReceiverNoiseRmsVolts>0
                    &&step>(1+1e-9)/(20*channel.Settings.NoiseKnotRateHz))
                    throw new ArgumentException("Scope receiver noise is undersampled; reduce step to <= 1/(20 * noise knot rate).");
                int branches=0,activeSupplies=0; foreach(var element in elements) if(element.Kind==ElementKind.Inductor||element.Kind==ElementKind.VoltageSource) branches++;
                foreach(var channel in supply.Channels) if(channel.Connected&&channel.Settings.Enabled) activeSupplies++;
                double order=graph.Nets.Count+branches+activeSupplies;
                double work=Math.Pow(Math.Max(1,order),3)*Math.Pow(3,activeSupplies);
                if(work>2e7) throw new ArgumentException("Runtime dense/active-set work budget exceeded. Simplify the network; numerical steps are never skipped to keep up.");
                _runtimeBatch=Math.Max(1,Math.Min(64,(int)(2e6/Math.Max(1,work))));
                int capacity=Math.Max(2,Math.Min(4096,2000000/Math.Max(1,elements.Count+diodes.Count)));
                var thermal=new List<ResistorThermalBinding>(_resistorThermalBindings);
                _runtimeCancellation=new CancellationTokenSource(); int epoch=_runtimeEpoch;
                _runtimeBusy=true; RuntimeClockText.Text="INITIALIZING · solving DC equilibrium off the UI thread…";
                try
                {
                    var session=await Task.Run(()=>new TransientSession(elements,graph,drives,step,duration,IntegrationMethod.BackwardEuler,diodes,capacity,supply,thermal));
                    if(epoch!=_runtimeEpoch) return;
                    _runtimeSession=session;
                    if(session.State==SimulationRunState.Faulted) throw new InvalidOperationException(session.FailureDetail);
                    session.Play(); _runtimeRate=rate; _runtimeRequested=0; _runtimeLastWall=0;
                    if(_runtimePaused) { session.Pause(); RuntimeClockText.Text="PAUSED · initialized at t = 0 s"; return; }
                    _runtimeWall.Restart(); _runtimeTimer.Start();
                    RuntimeClockText.Text="RUNNING · t = 0 s · DC initialized";
                }
                finally { _runtimeBusy=false; }
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            { InvalidateRuntime("Start refused"); RuntimeClockText.Text="REFUSED · "+ex.Message; ResultBox.Text=ex.Message; }
        }
        private void OnRuntimePause(object sender,RoutedEventArgs e)
        {
            _runtimePaused=true; _runtimeTimer?.Stop(); _runtimeWall.Stop(); _runtimeCancellation?.Cancel();
            if(!_runtimeBusy) _runtimeSession?.Pause();
            RuntimeClockText.Text=_runtimeBusy?"PAUSING · waiting for accepted-step boundary":"PAUSED · t = "+(_runtimeSession==null?"0":_runtimeSession.Time.ToString("G9",CultureInfo.InvariantCulture))+" s";
        }
        private void OnRuntimeStop(object sender,RoutedEventArgs e) { InvalidateRuntime("Reset to t = 0"); }
        private async void OnRuntimeTick(object sender,EventArgs e)
        {
            if(_runtimeBusy||_runtimePaused||_runtimeSession==null) return;
            var session=_runtimeSession; int epoch=_runtimeEpoch; var token=_runtimeCancellation.Token;
            double wall=_runtimeWall.Elapsed.TotalSeconds;
            _runtimeRequested=Math.Min(session.EndSeconds,_runtimeRequested+Math.Max(0,wall-_runtimeLastWall)*_runtimeRate); _runtimeLastWall=wall;
            int count=(int)Math.Min(_runtimeBatch,Math.Max(0,Math.Floor((_runtimeRequested-session.Time)/session.StepSeconds+1e-9)));
            if(_runtimeRequested>=session.EndSeconds&&session.Time<session.EndSeconds) count=Math.Max(1,count);
            if(count==0) return;
            _runtimeBusy=true;
            try
            {
                var run=await Task.Run(()=> { session.Advance(count,token); return session.Snapshot(); });
                if(epoch!=_runtimeEpoch) return;
                if(_runtimePaused) session.Pause();
                RuntimeClockText.Text=session.State.ToString().ToUpperInvariant()+" · t = "+session.Time.ToString("G9",CultureInfo.InvariantCulture)+" s"
                    +" · "+session.AcceptedSteps+" steps · requested "+_runtimeRate.ToString("G3",CultureInfo.InvariantCulture)+" sim s/wall s"
                    +(_runtimeRequested-session.Time>session.StepSeconds*_runtimeBatch?" · CPU limited (no skipped steps)":"");
                if(session.State==SimulationRunState.Faulted) { _runtimeTimer.Stop(); ResultBox.Text=session.FailureDetail; RuntimeClockText.Text="FAULT · "+session.FailureDetail; return; }
                if(session.State==SimulationRunState.Completed) { _runtimeTimer.Stop(); _runtimeWall.Stop(); }
                var measured=session.SupplySnapshot(); if(measured!=null) { _dcSupply=measured; _scene.DcSupply=measured; RefreshSupplyReadback(); _scene.RefreshSupplyDisplays(); }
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
            { InvalidateRuntime("Solver fault"); ResultBox.Text=ex.Message; RuntimeClockText.Text="FAULT · "+ex.Message; }
            finally { _runtimeBusy=false; }
        }
    }
}
