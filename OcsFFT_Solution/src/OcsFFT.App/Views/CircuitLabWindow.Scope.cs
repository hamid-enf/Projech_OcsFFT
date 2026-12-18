using System;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
using AxisTickStyle=Enf.OcsFFT.Charting.Views.AxisTickStyle;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private int _scopeTipChannel;
        private bool _scopeTipIsSignal;
        private int ScopeChannelNumber { get { return Math.Max(0,ScopeChannelCombo.SelectedIndex)+1; } }
        private void OnOpenScope(object sender,RoutedEventArgs e)
        { LabLogOperation(); HideStudioPanel();
            CancelSupplyAttachment(); CancelGeneratorAttachment(); CancelScopeAttachment();
            SupplyEditorPanel.Visibility=Visibility.Collapsed; GeneratorEditorPanel.Visibility=Visibility.Collapsed;
            ScopePanel.Visibility=Visibility.Visible; ScopePanel.ScrollToTop(); ShowScopeSettings(); RenderScopeFrame();
         ShowWorkspaceDock("Oscilloscope",ScopePanel); }
        private void OnCloseScope(object sender,RoutedEventArgs e) { LabLogOperation(); ScopePanel.Visibility=Visibility.Collapsed; OnHideWorkspaceDock(sender,e); }
        private void OnScopeChannelChanged(object sender,SelectionChangedEventArgs e)
        { if(ScopePositionBox!=null&&_scope!=null) { ShowScopeChannel(); RenderScopeFrame(); } }
        private void OnScopeDisplayKnobEdited(object sender,RoutedEventArgs e)
        {
            if(!_built||_scope==null) return;
            var channel=_scope.Channel(ScopeChannelNumber);
            if(ScopeFollowDisplayCheck.IsChecked==true)
            {
                if(sender==ScopeVoltsBox) ScopePositionBox.Text=G(channel.Settings.PositionVolts);
                else ScopeVoltsBox.Text=G(channel.Settings.VoltsPerDivision);
            }
            try
            {
                double division=RuntimeNumber(ScopeVoltsBox.Text),position=RuntimeNumber(ScopePositionBox.Text);
                // Vertical gain, not a viewport-only edit: with the ADC
                // enabled the input rails follow ±4 divisions (P2).
                channel.Configure(channel.Settings.WithVerticalScale(division,position));
                ScopeFollowDisplayCheck.IsChecked=false;
                RenderScopeFrame(); _scene.RefreshScopeDisplay();
            }
            catch(ArgumentException) { ScopeStatusText.Text="Display edit pending: enter valid V/div and position. Circuit clock is unchanged."; }
        }
        private void OnChooseScopeRoll(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            var settings=_scope.Settings;
            _scope.Configure(new ScopeAcquisitionSettings(settings.SecondsPerDivision,settings.StepSeconds,settings.TriggerChannel,
                settings.TriggerLevelVolts,settings.Slope,ScopeTriggerMode.Roll,settings.PretriggerFraction,settings.BondCommonToGround,settings.SampleRateHz));
            ShowScopeSettings();
            ScopeStatusText.Text="ROLL · no edge trigger; next accepted samples update the display. Circuit clock and generator phase unchanged.";
            _scene.RefreshScopeDisplay();
        }
        private void OnScopeDisplayOptionsChanged(object sender,RoutedEventArgs e)
        {
            if(_scope==null||ScopeMiniChart==null||ScopeFollowDisplayCheck==null||ScopeFollowTimeCheck==null||ScopeMeasurements==null) return;
            if(_scope.LastFrame!=null&&_scope.LastFrame.Ok&&ScopeFollowDisplayCheck.IsChecked==true) _scope.FitCapturedVoltages();
            RenderScopeFrame();
            if(_scene!=null) _scene.RefreshScopeDisplay();
        }
        /// <summary>The standard horizontal ladder: 1-2-5 decades, 1 ps..1
        /// s/div — the same rung law as the main ENF Instrument Studio
        /// scope's s/div knob (explicit literals: no Math.Pow drift can ever
        /// push a rung past the 1 ps..1 s validation bound).</summary>
        private static readonly double[] ScopeTimeLadder={
            1e-12,2e-12,5e-12,1e-11,2e-11,5e-11,1e-10,2e-10,5e-10,
            1e-9,2e-9,5e-9,1e-8,2e-8,5e-8,1e-7,2e-7,5e-7,
            1e-6,2e-6,5e-6,1e-5,2e-5,5e-5,1e-4,2e-4,5e-4,
            1e-3,2e-3,5e-3,1e-2,2e-2,5e-2,0.1,0.2,0.5,1.0};
        /// <summary>The instrument's own sample-rate axis: index 0 = AUTO
        /// (solver stream, legacy raw capture), then 1-2-5 decades from
        /// 10 S/s to 1 GS/s. Independent of the solver step.</summary>
        private static readonly double[] ScopeRateLadder={
            0,
            10,20,50,100,200,500,1e3,2e3,5e3,1e4,2e4,5e4,
            1e5,2e5,5e5,1e6,2e6,5e6,1e7,2e7,5e7,1e8,2e8,5e8,1e9};
        private static string ScopeTimeLabel(double seconds)
        {
            if(seconds>=1) return "1 s";
            if(seconds>=1e-3) return (seconds*1e3).ToString("G4",CultureInfo.InvariantCulture)+" ms";
            if(seconds>=1e-6) return (seconds*1e6).ToString("G4",CultureInfo.InvariantCulture)+" µs";
            if(seconds>=1e-9) return (seconds*1e9).ToString("G4",CultureInfo.InvariantCulture)+" ns";
            return (seconds*1e12).ToString("G4",CultureInfo.InvariantCulture)+" ps";
        }
        private static string ScopeRateLabel(double hz)
        {
            if(hz<=0) return "AUTO · solver stream";
            if(hz>=1e6) return (hz/1e6).ToString("G4",CultureInfo.InvariantCulture)+" MS/s";
            if(hz>=1e3) return (hz/1e3).ToString("G4",CultureInfo.InvariantCulture)+" kS/s";
            return hz.ToString("G4",CultureInfo.InvariantCulture)+" S/s";
        }
        private void EnsureScopeTimebaseControls()
        {
            if(ScopeTimeCombo.Items.Count==0)
                foreach(double value in ScopeTimeLadder) ScopeTimeCombo.Items.Add(ScopeTimeLabel(value));
            if(ScopeSampleRateCombo.Items.Count==0)
                foreach(double value in ScopeRateLadder) ScopeSampleRateCombo.Items.Add(ScopeRateLabel(value));
        }
        private static int NearestScopeIndex(double[] ladder,double value)
        {
            if(value<=0) { for(int i=0;i<ladder.Length;i++) if(ladder[i]==0) return i; return 0; }
            int best=0; bool found=false; double bestScore=double.MaxValue;
            for(int i=0;i<ladder.Length;i++)
            {
                if(ladder[i]<=0) continue;
                double score=Math.Abs(Math.Log(ladder[i]/value));
                if(!found||score<bestScore) { bestScore=score; best=i; found=true; }
            }
            return best;
        }
        private double ScopeTimeAt()
        {
            int index=ScopeTimeCombo.SelectedIndex;
            return index>=0&&index<ScopeTimeLadder.Length?ScopeTimeLadder[index]:_scope.Settings.SecondsPerDivision;
        }
        private double ScopeRateAt()
        {
            int index=ScopeSampleRateCombo.SelectedIndex;
            return index>=0&&index<ScopeRateLadder.Length?ScopeRateLadder[index]:_scope.Settings.SampleRateHz;
        }
        private void ShowScopeSettings()
        {
            if(ScopePositionBox==null) return;
            EnsureScopeTimebaseControls();
            var s=_scope.Settings;
            ScopeTimeCombo.SelectedIndex=NearestScopeIndex(ScopeTimeLadder,s.SecondsPerDivision);
            ScopeSampleRateCombo.SelectedIndex=NearestScopeIndex(ScopeRateLadder,s.SampleRateHz);
            ScopeStepBox.Text=G(s.StepSeconds);
            ScopeTriggerChannelCombo.SelectedIndex=s.TriggerChannel-1; ScopeTriggerModeCombo.SelectedIndex=(int)s.Mode;
            ScopeSlopeCombo.SelectedIndex=(int)s.Slope; ScopeLevelBox.Text=G(s.TriggerLevelVolts); ScopePreBox.Text=G(100*s.PretriggerFraction);
            ScopeTopologyCombo.SelectedIndex=(int)_scope.InputTopology;
            ScopeBondCheck.IsChecked=s.BondCommonToGround; ShowScopeChannel(); RenderScopeFrame();
        }
        private void ShowScopeChannel()
        {
            var c=_scope.Channel(ScopeChannelNumber); var s=c.Settings;
            ScopeEnabledCheck.IsChecked=s.Enabled; ScopeCouplingCombo.SelectedIndex=(int)s.Coupling; ScopeProbeCombo.SelectedIndex=s.ProbeFactor==10?1:0;
            ScopeInputResistanceBox.Text=G(s.InputResistanceOhms); ScopeInputCapacitanceBox.Text=G(s.InputCapacitanceFarads);
            ScopeReceiverNoiseBox.Text=G(s.ReceiverNoiseRmsVolts); ScopeReceiverRateBox.Text=G(s.NoiseKnotRateHz);
            ScopeReceiverSeedBox.Text=s.NoiseSeed.ToString(CultureInfo.InvariantCulture); ScopeAdcBitsBox.Text=s.AdcBits.ToString(CultureInfo.InvariantCulture);
            ScopeAdcRangeBox.Text=G(s.AdcFullScaleVolts); ScopeBandwidthBox.Text=G(s.ReceiverBandwidthHz);
            ScopeVoltsBox.Text=G(s.VoltsPerDivision); ScopePositionBox.Text=G(s.PositionVolts);
            ScopeContactNote.Text="TIP: "+(c.Tip.HasValue?c.Tip.Value.ToString():"unplugged")+"\nCOMMON CLIP: "+(c.Ground.HasValue?c.Ground.Value.ToString():"unplugged")
                +(_scope.InputTopology==ScopeInputTopology.SharedCommon?"\nShared-input scope: all four clips are common.":"\nIdeal isolated-input model: each channel requires its own return; no interchannel bond is stamped.")
                +" Apply before switching a channel's edited settings.";
        }
        private void OnScopeProbeDefaults(object sender,SelectionChangedEventArgs e)
        {
            if(ScopeInputResistanceBox==null||ScopeInputCapacitanceBox==null) return;
            bool ten=ScopeProbeCombo.SelectedIndex==1;
            ScopeInputResistanceBox.Text=ten?"10000000":"1000000";
            ScopeInputCapacitanceBox.Text=ten?"15e-12":"100e-12";
        }
        private bool ApplyScopeSettings()
        {
            try
            {
                if(!uint.TryParse(ScopeReceiverSeedBox.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out uint noiseSeed)
                    ||!int.TryParse(ScopeAdcBitsBox.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int adcBits))
                    throw new ArgumentException("Receiver seed and ADC bits must be integers.");
                var channel=new ScopeChannelSettings(ScopeEnabledCheck.IsChecked==true,(ScopeCoupling)ScopeCouplingCombo.SelectedIndex,
                    ScopeProbeCombo.SelectedIndex==1?10:1,SupplyNumber(ScopeVoltsBox.Text),SupplyNumber(ScopePositionBox.Text),
                    SupplyNumber(ScopeInputResistanceBox.Text),SupplyNumber(ScopeInputCapacitanceBox.Text),SupplyNumber(ScopeReceiverNoiseBox.Text),
                    SupplyNumber(ScopeReceiverRateBox.Text),noiseSeed,adcBits,4*SupplyNumber(ScopeVoltsBox.Text),SupplyNumber(ScopeBandwidthBox.Text));
                var acquisition=new ScopeAcquisitionSettings(ScopeTimeAt(),SupplyNumber(ScopeStepBox.Text),
                    ScopeTriggerChannelCombo.SelectedIndex+1,SupplyNumber(ScopeLevelBox.Text),(ScopeTriggerSlope)ScopeSlopeCombo.SelectedIndex,
                    (ScopeTriggerMode)ScopeTriggerModeCombo.SelectedIndex,SupplyNumber(ScopePreBox.Text)/100,ScopeBondCheck.IsChecked==true,ScopeRateAt());
                if(acquisition.BondCommonToGround&&_graph.Ground==null) throw new ArgumentException("Create a circuit reference before bonding scope common.");
                if(acquisition.BondCommonToGround&&!_scope.Settings.BondCommonToGround&&_scope.HasTips
                    &&MessageBox.Show(this,"Bonding scope common connects every attached ground clip to the circuit reference through a finite low resistance. This can short circuit nodes. Apply this bond?",
                        "Shared scope common",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return false;
                var topology=(ScopeInputTopology)Math.Max(0,ScopeTopologyCombo.SelectedIndex);
                if(topology==ScopeInputTopology.IsolatedPairs&&acquisition.BondCommonToGround) throw new ArgumentException("Uncheck shared-common bonding before selecting an isolated-input instrument.");
                if(topology!=_scope.InputTopology&&MessageBox.Show(this,
                    "Change the simulated input hardware? Shared inputs connect all returns. Isolated pairs stamp separate input loads with ideal isolation, not a safety-rated physical barrier or calibrated common-mode response. This recompiles the circuit and resets its trajectory.",
                    "Input hardware topology",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return false;
                bool presentationOnly=topology==_scope.InputTopology
                    &&acquisition.BondCommonToGround==_scope.Settings.BondCommonToGround
                    &&acquisition.StepSeconds==_scope.Settings.StepSeconds
                    &&ScopeReceiver.SameFrontEnd(channel,_scope.Channel(ScopeChannelNumber).Settings);
                var heldFrame=_scope.LastFrame; bool held=_scope.Hold;
                if(topology==ScopeInputTopology.SharedCommon) _scope.ConfigureInputTopology(topology);
                _scope.Channel(ScopeChannelNumber).Configure(channel); _scope.Configure(acquisition); _scope.ConfigureInputTopology(topology);
                if(presentationOnly)
                {
                    if(held&&heldFrame!=null&&heldFrame.Ok) { _scope.Accept(heldFrame); _scope.SetHold(true); }
                    else if(_runtimeLastPublished!=null) PublishScopeTransient(_runtimeLastPublished,true);
                    else if(heldFrame!=null) _scope.Accept(heldFrame);
                    RenderScopeFrame();
                    ScopeStatusText.Text+=" · display/trigger settings changed without resetting the circuit clock";
                    return true;
                }
                RebuildElements(); RenderScopeFrame(); _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes); return true;
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            { LabLogException(ex); ScopeStatusText.Text=ex.Message; StatusLine.Text=ex.Message; return false; }
        }
        private void OnApplyScope(object sender,RoutedEventArgs e)
        { LabLogOperation(); if(ApplyScopeSettings()) ScopeStatusText.Text+=" · settings applied; connected probes still load the circuit even when hidden."; }
        private void OnAcquireScope(object sender,RoutedEventArgs e)
        { LabLogOperation();
            if(_runtimeBusy&&_runtimeSession==null)
            {
                ScopeStatusText.Text="Trajectory initialization is still in progress; wait for an accepted-state publication before acquiring.";
                return;
            }
            if(!ApplyScopeSettings()) return;
            _scope.SetHold(false);
            if(_runtimeSession!=null)
            {
                // Acquisition is a view of the existing trajectory, including
                // paused/completed states. It must not resume a pause, replace
                // record duration, or reset unenergized storage behind the UI.
                var run=_runtimeLastPublished;
                if(!_runtimeBusy) run=_runtimeSession.Snapshot();
                if(run==null)
                {
                    ScopeStatusText.Text="Waiting for the first accepted trajectory publication. No new run was started.";
                    return;
                }
                PublishScopeTransient(run,true);
                string frameStatus=_scope.LastFrame==null?"no frame":_scope.LastFrame.Status;
                ScopeStatusText.Text="Existing trajectory · "+_runtimeSession.State+" · "+frameStatus
                    +" · acquisition did not resume, restart or change record duration. Use Play explicitly to resume, or Stop/reset for a new initial state.";
                return;
            }
            RuntimeEngineStepBox.Text=ScopeStepBox.Text; RuntimeEngineStepUnit.SelectedIndex=0;
            RuntimeDurationBox.Text=(20*_scope.Settings.SecondsPerDivision).ToString("G9",CultureInfo.InvariantCulture); RuntimeDurationUnit.SelectedIndex=0;
            ScopeStatusText.Text="Acquiring the shared clock trajectory; connected channels load the same circuit.";
            OnRuntimePlay(sender,e);
        }
        private void OnHoldScope(object sender,RoutedEventArgs e)
        { LabLogOperation(); if(_scope.LastFrame==null||!_scope.LastFrame.Ok) { ScopeStatusText.Text="Acquire a valid frame before holding it."; return; } _scope.SetHold(!_scope.Hold); RenderScopeFrame(); _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes); }
        private void OnAutoScaleScope(object sender,RoutedEventArgs e)
        { LabLogOperation();
            try { _scope.FitCapturedVoltages(); ShowScopeChannel(); RenderScopeFrame(); _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes); }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { LabLogException(ex); ScopeStatusText.Text=ex.Message; }
        }
        private static Color ScopeColour(int channel)
        { return channel==1?Color.FromRgb(241,181,63):channel==2?Color.FromRgb(75,196,224):channel==3?Color.FromRgb(187,140,239):Color.FromRgb(105,212,149); }
        private void RenderScopeFrame()
        {
            // M-07: the scope panel ships collapsed; drawing envelopes, traces
            // and measurements into a hidden panel every tick is pure cost.
            // Every control this method and RenderScopeHistory touch lives
            // inside ScopePanel, and ShowScope re-renders on the way back, so
            // nothing is lost by skipping while collapsed.
            if(ScopePanel==null||ScopePanel.Visibility!=Visibility.Visible) return;
            if(ScopeMiniChart==null) return;
            var frame=_scope.LastFrame;
            UpdateScopeSampleRateReadout(frame);
            if(ScopeCursorReadout!=null&&(frame==null||!frame.Ok)) ScopeCursorReadout.Text="No valid captured frame; acquire before measuring or exporting.";
            ScopeHoldButton.Content=_scope.Hold?"Release hold":"Hold frame";
            ScopeStatusText.Text=(frame==null?"SIMULATED · NO ACQUISITION":frame.Status)+(_scope.Hold?" · HELD":"");
            for(int i=0;i<4;i++) ScopeMiniChart.SetLineVisible(i,false);
            ScopeMeasurements.Text="";
            if(ScopeAnalysisReadout!=null) ScopeAnalysisReadout.Text="Raw signal analysis requires a captured channel; compressed history cannot reconstruct edges.";
            ScopeEmptyHint.Text=frame==null?"Connect a tip and a return, then Play or Acquire.":frame.Status;
            ScopeEmptyHint.Visibility=frame!=null&&frame.Ok?Visibility.Collapsed:Visibility.Visible;
            ScopeMiniChart.SetAxisStyle(_scope.Settings.Mode==ScopeTriggerMode.Roll?"time before newest sample (s)":"time relative to trigger (s)","probe voltage (V)",AxisTickStyle.Time,AxisTickStyle.Plain);
            ScopeMiniChart.SetAxisAutoRange(false,false);
            double window=10*_scope.Settings.SecondsPerDivision;
            ScopeMiniChart.SetXRange(-window*_scope.Settings.PretriggerFraction,window*(1-_scope.Settings.PretriggerFraction)); ScopeMiniChart.SetYRange(-4,4);
            if(frame==null||!frame.Ok)
            {
                if(ScopeCapturedEventCombo!=null) ScopeCapturedEventCombo.ItemsSource=null;
                if(ScopeCapturedEventHint!=null) ScopeCapturedEventHint.Text="No current capture. A previously bound event cannot be resolved until an eligible raw record exists; edit the reference field to unbind.";
                return;
            }
            if(frame.IsHistorySummary) { RenderScopeHistory(frame); return; }
            bool visibleChannel=false;
            foreach(var trace in frame.Traces) if(_scope.Channel(trace.Channel).Settings.Enabled) visibleChannel=true;
            if(!visibleChannel) { ScopeEmptyHint.Text="All captured channels are hidden; physical probe loading and acquisition continue."; ScopeEmptyHint.Visibility=Visibility.Visible; return; }
            double[] time=frame.Time; var text=new StringBuilder();
            ScopeMiniChart.SetXRange(time[0],time[time.Length-1]);
            int axisChannel=0;
            foreach(var candidate in frame.Traces)
            {
                if(!_scope.Channel(candidate.Channel).Settings.Enabled) continue;
                if(axisChannel==0) axisChannel=candidate.Channel;
                if(candidate.Channel==ScopeChannelNumber) { axisChannel=ScopeChannelNumber; break; }
            }
            var axisSettings=_scope.Channel(axisChannel).Settings;
            double low=-4*axisSettings.VoltsPerDivision-axisSettings.PositionVolts;
            double high=4*axisSettings.VoltsPerDivision-axisSettings.PositionVolts;
            if(ScopeFollowDisplayCheck.IsChecked==true)
            {
                low=0; high=0;
                foreach(var candidate in frame.Traces)
                {
                    if(!_scope.Channel(candidate.Channel).Settings.Enabled) continue;
                    low=Math.Min(low,candidate.Minimum);
                    high=Math.Max(high,candidate.Maximum);
                }
                var fitted=ScopeVoltageDisplayRange.Fit(low,high);
                low=fitted.LowerVolts;
                high=fitted.UpperVolts;
            }
            ScopeMiniChart.SetYRange(low,high);
            ScopeMiniChart.SetAxisStyle(_scope.Settings.Mode==ScopeTriggerMode.Roll?"time before newest sample (s)":"time relative to trigger (s)","probe voltage (V) · shared scale",AxisTickStyle.Time,AxisTickStyle.Plain);
            foreach(var trace in frame.Traces)
            {
                if(!_scope.Channel(trace.Channel).Settings.Enabled) continue;
                double[] values=trace.Samples; bool clipped=false;
                for(int i=0;i<values.Length;i++) clipped|=values[i]<low||values[i]>high;
                var colour=ScopeColour(trace.Channel);
                ScopeMiniChart.SetLineStroke(trace.Channel-1,colour.R,colour.G,colour.B,2,null);
                double[] displayTime,displayVoltage;
                bool envelope=ScopeDisplayEnvelope.Reduce(time,values,Math.Max(64,(int)Math.Min(4096,Math.Max(64,ScopeMiniChart.ActualWidth)*2)),out displayTime,out displayVoltage);
                ScopeMiniChart.SetParametricData(trace.Channel-1,displayTime,displayVoltage); ScopeMiniChart.SetLineVisible(trace.Channel-1,true);
                if(text.Length>0) text.AppendLine();
                if(envelope) text.Append("PEAK ENVELOPE · ");
                text.Append("CH").Append(trace.Channel).Append("   Time mean ").Append(G(trace.Mean)).Append(" V   time RMS ").Append(G(trace.Rms))
                    .Append(" V   Vpp ").Append(G(trace.Maximum-trace.Minimum)).Append(" V   f_est ")
                    .Append(double.IsNaN(trace.FrequencyHz)?"—":G(trace.FrequencyHz)+" Hz").Append(clipped?" · DISPLAY CLIPPED":"");
                if(double.IsNaN(trace.FrequencyHz)) text.Append(" · ").Append(trace.Analysis.Periodic.Status);
            }
            ScopeMeasurements.Text=text.ToString()+"\nDC: a steady nonzero voltage is a flat line; Vpp measures variation, so it may be zero. All traces use the labelled voltage axis.";
            if(text.ToString().Contains("DISPLAY CLIPPED")) ScopeStatusText.Text+=" · trace outside voltage viewport: enable Auto range or select the channel and Fit";
            RenderScopeRawAnalysis(frame);
            RefreshScopeCursors();
        }
        /// <summary>The classic front-panel sample-rate readout: derived ONLY
        /// from the accepted samples of the captured frame — never from the
        /// requested step — so a request can never be displayed as if it were
        /// a measurement (rewrite acceptance, continuation-16 P1/P3).</summary>
        private void UpdateScopeSampleRateReadout(ScopeFrame frame)
        {
            if(ScopeSampleRateText==null) return;
            if(frame==null||!frame.Ok||frame.IsHistorySummary||frame.TimeSpan.IsEmpty||frame.TimeSpan.Length<2)
            {
                ScopeSampleRateText.Text="Actual sample rate: no raw capture yet.";
                return;
            }
            var time=frame.TimeSpan;
            double minimum=double.MaxValue,maximum=0;
            for(int i=1;i<time.Length;i++)
            {
                double delta=time[i]-time[i-1];
                if(delta<minimum) minimum=delta;
                if(delta>maximum) maximum=delta;
            }
            bool uniform=maximum<=minimum*(1+1e-9)&&minimum>0;
            string text="Actual sample rate: "
                +(uniform
                    ?G(1/maximum)+" Hz uniform acquisition grid (Δt "+G(minimum)+" s)"
                    :"Δt "+G(minimum)+"…"+G(maximum)+" s → "+G(1/maximum)+"…"+G(1/minimum)+" Hz · nonuniform solver stream; no single sample rate")
                +" · "+time.Length+" accepted samples";
            // Everything above is measured from the captured time axis —
            // never the requested knob. The solver's actual max step is a
            // captured frame fact, disclosed beside the grid rate so an
            // interpolated grid can never pose as solver information
            // (rewrite acceptance P1/P3: a request is not a measurement).
            if(frame.MaximumIntegrationStepSeconds.HasValue&&frame.MaximumIntegrationStepSeconds.Value>0)
            {
                double solverRate=1/frame.MaximumIntegrationStepSeconds.Value;
                text+=" · solver max Δt "+G(frame.MaximumIntegrationStepSeconds.Value)+" s ("+G(solverRate)+" Hz)";
                bool independentGrid=frame.Acquisition!=null&&frame.Acquisition.SampleRateHz>0;
                if(independentGrid&&uniform)
                    text+=1/maximum>solverRate*(1+1e-9)
                        ?" · grid above solver rate: linear reconstruction of the receiver stream"
                        :" · decimated from the solver stream";
            }
            ScopeSampleRateText.Text=text;
        }
        private void OnMeasureScopeCursors(object sender,RoutedEventArgs e) { LabLogOperation(); RefreshScopeCursors(); }
        private void OnScopeCursorSpan(object sender,RoutedEventArgs e)
        { LabLogOperation();
            var frame=_scope.LastFrame;
            if(frame==null||!frame.Ok) { ScopeCursorReadout.Text="Acquire a valid frame first."; return; }
            if(frame.IsHistorySummary) { ScopeCursorReadout.Text="Retained bucket history has no raw cursor samples. Zoom in for a raw capture."; return; }
            var time=frame.TimeSpan; ScopeCursorABox.Text=time[0].ToString("R",System.Globalization.CultureInfo.InvariantCulture);
            ScopeCursorBBox.Text=time[time.Length-1].ToString("R",System.Globalization.CultureInfo.InvariantCulture); RefreshScopeCursors();
        }
        private void RefreshScopeCursors()
        {
            if(ScopeCursorReadout==null) return;
            try
            {
                var m=Enf.OcsFFT.Core.Lab.Solver.ScopeMeasurements.Measure(_scope.LastFrame,ScopeChannelNumber,RuntimeNumber(ScopeCursorABox.Text),RuntimeNumber(ScopeCursorBBox.Text));
                ScopeCursorReadout.Text="CH"+m.Channel+" · A "+G(m.CursorAVolts)+" V · B "+G(m.CursorBVolts)+" V · Δt "+G(m.DeltaSeconds)+" s · ΔV "+G(m.DeltaVolts)+" V"
                    +"\n1/|Δt| "+(double.IsFinite(m.ReciprocalIntervalHz)?G(m.ReciprocalIntervalHz)+" Hz":"undefined")
                    +" · secant "+(double.IsFinite(m.SecantVoltsPerSecond)?G(m.SecantVoltsPerSecond)+" V/s":"undefined")
                    +"\nWindow Vpp "+G(m.PeakToPeakVolts)+" V · mean "+G(m.MeanVolts)+" V · RMS "+G(m.RmsVolts)+" V · AC RMS "+G(m.AcRmsVolts)+" V · integral "+G(m.IntegralVoltSeconds)+" V*s";
            }
            catch(ArgumentException ex) { LabLogException(ex); ScopeCursorReadout.Text=ex.Message; }
        }
        private void OnExportScopeCapture(object sender,RoutedEventArgs e)
        { LabLogOperation();
            string temporary=null;
            try
            {
                var package=CreateScopeExportPackage();
                var dialog=new Microsoft.Win32.SaveFileDialog {Title="Export simulated scope capture",Filter="Scope capture archive (*.zip)|*.zip",DefaultExt=".zip",AddExtension=true,FileName="scope-capture.zip"};
                if(dialog.ShowDialog(this)!=true) return;
                temporary=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(dialog.FileName),".scope-capture-"+Guid.NewGuid().ToString("N")+".tmp");
                using(var file=new System.IO.FileStream(temporary,System.IO.FileMode.CreateNew,System.IO.FileAccess.Write,System.IO.FileShare.None))
                using(var archive=new System.IO.Compression.ZipArchive(file,System.IO.Compression.ZipArchiveMode.Create))
                {
                    foreach(var entry in new[]{new {Name=package.WaveformFileName,Text=package.WaveformCsv},new {Name=package.MeasurementsFileName,Text=package.MeasurementsCsv},new {Name="metadata.json",Text=package.MetadataJson}})
                    {
                        using(var writer=new System.IO.StreamWriter(archive.CreateEntry(entry.Name).Open(),new UTF8Encoding(false))) writer.Write(entry.Text);
                    }
                    foreach(var entry in package.AnalysisFiles)
                    {
                        using(var writer=new System.IO.StreamWriter(archive.CreateEntry(entry.Key).Open(),new UTF8Encoding(false))) writer.Write(entry.Value);
                    }
                }
                System.IO.File.Move(temporary,dialog.FileName,true); temporary=null;
                ScopeCursorReadout.Text=package.IsHistorySummary
                    ?"Exported complete history buckets and time-weighted statistics. This archive is not a raw waveform or cursor measurement."
                    :"Exported raw receiver samples, time statistics, complete transitions/cycles, cursor measurements and captured settings. Simulated data, not a hardware calibration.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is System.IO.IOException||ex is UnauthorizedAccessException)
            { LabLogException(ex); ScopeCursorReadout.Text="Export refused: "+ex.Message; }
            finally { if(temporary!=null) { try { System.IO.File.Delete(temporary); } catch(System.IO.IOException) { } catch(UnauthorizedAccessException) { } } }
        }
        private void PublishScopeTransient(TransientResult run,bool latest=false)
        {
            if(!_scope.HasTips||_scope.Hold) return;
            var frame=BenchScopeAcquisition.FromTransient(_scope,run,latest,ScopeFollowTimeCheck.IsChecked==true);
            _scope.Accept(frame);
            if(frame.Ok&&ScopeFollowDisplayCheck.IsChecked==true) { _scope.FitCapturedVoltages(); }
            RenderScopeFrame();
            _scene.RefreshScopeDisplay();
        }
        private void CancelScopeAttachment()
        { _scopeTipChannel=0; InstrumentAttachBanner.Visibility=Visibility.Collapsed; _scene.ShowInstrumentTarget(null,false); }
        private void ArmScopeTip(int channel,bool signal)
        {
            if(WorkspaceDockPin.IsChecked!=true) OnHideWorkspaceDock(this,new RoutedEventArgs());
            CancelSupplyAttachment(); CancelGeneratorAttachment();
            if(_wireToolMode) OnToggleWireTool(this,new RoutedEventArgs()); CancelWireToolPath(); _wireBendEditMode=false;
            if(WorkspaceDockPin.IsChecked!=true) ScopePanel.Visibility=Visibility.Collapsed; _scopeTipChannel=channel; _scopeTipIsSignal=signal;
            InstrumentAttachText.Text="SCOPE CH "+channel+(signal?" TIP":(_scope.InputTopology==ScopeInputTopology.SharedCommon?" SHARED RETURN":" ISOLATED PAIR RETURN"))+": click a free hole or drag here. Esc cancels.";
            InstrumentAttachBanner.Visibility=Visibility.Visible; SelectionLine.Text=InstrumentAttachText.Text; LabViewport.Focus();
        }
        private void OnArmScopeTip(object sender,RoutedEventArgs e) { LabLogOperation(); ArmScopeTip(ScopeChannelNumber,((Button)sender).Tag as string=="p"); }
        private void OnUnplugScopeTip(object sender,RoutedEventArgs e)
        { LabLogOperation(); CancelScopeAttachment(); _scope.Channel(ScopeChannelNumber).Attach(((Button)sender).Tag as string=="p",null); ScopeContactChanged("Scope contact unplugged."); }
        private void ScopeContactChanged(string message)
        {
            ClearChart(); RebuildElements(); ShowScopeChannel(); RenderScopeFrame();
            _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes); StatusLine.Text=message;
        }
        private void SelectScopeHit(string identity)
        {
            _selectedBenchInstrument="$scope";
            SetElectricalInstrumentSelection(identity);
            var parts=identity.Split(':');
            if(parts.Length==1||parts.Length==3&&parts[1]=="edit") OnOpenScope(this,new RoutedEventArgs());
            else ShowInstrumentLeadSelection(identity);

            if(parts.Length==3&&parts[1]=="edit"&&int.TryParse(parts[2],out int selected)&&selected>=1&&selected<=4)
            { ScopeChannelCombo.SelectedIndex=selected-1; ShowScopeChannel(); return; }
            if(parts.Length==3&&int.TryParse(parts[1],out int channel)&&channel>=1&&channel<=4)
            { ScopeChannelCombo.SelectedIndex=channel-1; ShowScopeChannel(); ArmScopeTip(channel,parts[2]=="p"); }
        }
        private bool TryScopeTarget(Point point,out BreadboardContactLocation hole,out bool valid)
        {
            hole=default(BreadboardContactLocation); valid=false;
            var hit=_scene.PickAt(point,new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),true);
            BreadboardInstance board; Point3D world;
            if(!hit.BoardHit||!_breadboards.TryGet(hit.Board,out board)||!_scene.TryProjectToWorkbenchPlane(point,new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),board.Placement.Z,out world)) return false;
            double x,y,z,hx,hy,d; board.WorldToLocal(world.X,world.Y,world.Z,out x,out y,out z);
            if(!board.Definition.TryFindNearestHole(x,y,board.Id,board.Definition.PitchM*.7,out hole,out hx,out hy,out d)) return false;
            valid=!_breadboardSeats.IsOccupied(hole)&&!_breadboards.IsJumperHoleOccupied(hole)&&!_dcSupply.IsOccupied(hole)&&!_generator.IsOccupied(hole)
                &&!_scope.IsOccupied(hole,_scopeTipChannel,_scopeTipIsSignal); return true;
        }
        private void PreviewScopeAttachment(Point point)
        {
            BreadboardContactLocation hole; bool valid;
            if(!TryScopeTarget(point,out hole,out valid)) { _scene.ShowInstrumentTarget(null,false); return; }
            _scene.ShowInstrumentTarget(hole,valid);
            InstrumentAttachText.Text="SCOPE CH "+_scopeTipChannel+(_scopeTipIsSignal?" TIP":" COMMON")+" → "+hole+(valid?" · connect/release":" · OCCUPIED")+"\nEsc retains the previous contact. "+(_scope.InputTopology==ScopeInputTopology.SharedCommon?"Shared-input scope: all returns are common.":"Isolated-input instrument: this return belongs only to its channel.");
        }
        private void HandleScopeTipClick(Point point)
        {
            BreadboardContactLocation hole; bool valid;
            if(!TryScopeTarget(point,out hole,out valid))
            {
                var hit=_scene.PickAt(point,new Size(LabViewport.ActualWidth,LabViewport.ActualHeight));
                if(hit.JumperId!=null&&hit.JumperId.StartsWith("$scope",StringComparison.Ordinal)) SelectScopeHit(hit.JumperId);
                return;
            }
            if(!valid) { SelectionLine.Text="Occupied scope destination; choose a free hole on the strip."; return; }
            if(!_scopeTipIsSignal&&_scope.WouldJoinReturns(hole,_scopeTipChannel,_breadboards)
                &&MessageBox.Show(this,"CH "+_scopeTipChannel+" return will be electrically connected to the other return clips. Different circuit nodes may be shorted. Connect anyway?\n\nFor independent returns, cancel and select the ideal isolated-pair instrument.",
                    "Connect shared return?",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
            var c=_scope.Channel(_scopeTipChannel); var previous=_scopeTipIsSignal?c.Tip:c.Ground;
            c.Attach(_scopeTipIsSignal,hole);
            try { ScopeContactChanged("Scope contact attached to "+hole); CancelScopeAttachment(); }
            catch(InvalidOperationException ex) { LabLogException(ex); c.Attach(_scopeTipIsSignal,previous); ScopeContactChanged("Scope attachment rolled back: "+ex.Message); }
        }
    }
}
