using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
using Enf.OcsFFT.App.Controls;
using AxisTickStyle = Enf.OcsFFT.Charting.Views.AxisTickStyle;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private int _generatorTipChannel;
        private bool _generatorTipPositive;
        private int GeneratorChannelNumber { get { return Math.Max(0,GeneratorChannelCombo.SelectedIndex)+1; } }
        private void OnOpenGeneratorEditor(object sender,RoutedEventArgs e)
        { LabLogOperation(); HideStudioPanel(); CancelScopeAttachment(); ScopePanel.Visibility=Visibility.Collapsed; CancelSupplyAttachment(); SupplyEditorPanel.Visibility=Visibility.Collapsed; GeneratorEditorPanel.Visibility=Visibility.Visible; GeneratorEditorPanel.ScrollToTop(); ShowGeneratorChannel();  ShowWorkspaceDock("Function generator",GeneratorEditorPanel); }
        private void OnCloseGeneratorEditor(object sender,RoutedEventArgs e) { LabLogOperation(); GeneratorEditorPanel.Visibility=Visibility.Collapsed; OnHideWorkspaceDock(sender,e); }
        private void OnGeneratorChannelChanged(object sender,SelectionChangedEventArgs e)
        { if(GeneratorResistanceBox!=null&&_generator!=null) ShowGeneratorChannel(); }
        private static string G(double value) { return value.ToString("G9",CultureInfo.InvariantCulture); }
        private void ShowGeneratorChannel()
        {
            var c=_generator.Channel(GeneratorChannelNumber); var s=c.Settings;
            GeneratorWaveCombo.SelectedIndex=(int)s.Waveform; GeneratorModeCombo.SelectedIndex=(int)s.Mode; GeneratorLoadCombo.SelectedIndex=(int)s.LoadDisplay;
            GeneratorFrequencyBox.Text=G(s.FrequencyHz); GeneratorAmplitudeBox.Text=G(s.AmplitudeVpp); GeneratorOffsetBox.Text=G(s.OffsetVolts);
            GeneratorPhaseBox.Text=G(s.PhaseDegrees); GeneratorResistanceBox.Text=G(s.OutputResistance); GeneratorDutyBox.Text=G(s.DutyPercent);
            GeneratorEdgeBox.Text=G(s.EdgePercent); GeneratorSweepEndBox.Text=G(s.SweepEndHz); GeneratorSweepTimeBox.Text=G(s.SweepSeconds);
            GeneratorModFrequencyBox.Text=G(s.ModulationHz); GeneratorDepthBox.Text=G(s.ModulationDepth); GeneratorDeviationBox.Text=G(s.DeviationHz);
            GeneratorBurstBox.Text=s.BurstCycles.ToString(CultureInfo.InvariantCulture); GeneratorEnabledCheck.IsChecked=s.Enabled;
            GeneratorBondCheck.IsChecked=s.BondNegative;
            GeneratorCapacitanceBox.Text=G(s.OutputCapacitanceFarads); GeneratorNoiseBox.Text=G(s.NoiseRmsVolts);
            GeneratorNoiseRateBox.Text=G(s.NoiseKnotRateHz); GeneratorNoiseSeedBox.Text=s.NoiseSeed.ToString(CultureInfo.InvariantCulture);
            GeneratorArbitraryBox.Text=string.Join(",",Array.ConvertAll(s.Arbitrary,G));
            GeneratorTipNote.Text="+ "+(c.Positive.HasValue?c.Positive.Value.ToString():"unplugged")+"\n− "+(c.Negative.HasValue?c.Negative.Value.ToString():"unplugged");
            RenderGeneratorPreview(s);
        }
        private void OnPreviewGeneratorEdits(object sender,RoutedEventArgs e)
        {
            if(!_built||_generator==null) return;
            try { RenderGeneratorPreview(ReadGeneratorSettings()); GeneratorRunNote.Text="Preview of pending edits · Apply commits; the running source is unchanged."; }
            catch(ArgumentException) { GeneratorRunNote.Text="Preview pending: finish a valid parameter combination. The running source is unchanged."; }
        }
        private void RenderGeneratorPreview(GeneratorSettings s)
        {
            var values=new double[241]; double min=double.PositiveInfinity,max=double.NegativeInfinity;
            for(int i=0;i<values.Length;i++) { values[i]=s.SourceVolts(2.0*i/240/s.FrequencyHz); min=Math.Min(min,values[i]); max=Math.Max(max,values[i]); }
            double span=Math.Max(.1,max-min); var points=new PointCollection();
            for(int i=0;i<values.Length;i++) points.Add(new Point(280.0*i/240,70-60*(values[i]-min)/span));
            GeneratorPreview.Points=points;
        }
        private GeneratorSettings ReadGeneratorSettings()
        {
            var tokens=GeneratorArbitraryBox.Text.Split(new[]{',',';',' ','\t','\r','\n'},StringSplitOptions.RemoveEmptyEntries);
            var samples=new double[tokens.Length]; for(int i=0;i<samples.Length;i++) samples[i]=SupplyNumber(tokens[i]);
            if(!int.TryParse(GeneratorBurstBox.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int cycles)) throw new ArgumentException("Burst cycles must be an integer.");
            if(!uint.TryParse(GeneratorNoiseSeedBox.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out uint seed)) throw new ArgumentException("Noise seed must be an unsigned 32-bit integer.");
            return new GeneratorSettings((GeneratorWaveform)GeneratorWaveCombo.SelectedIndex,(GeneratorMode)GeneratorModeCombo.SelectedIndex,
                (GeneratorLoadDisplay)GeneratorLoadCombo.SelectedIndex,SupplyNumber(GeneratorFrequencyBox.Text),SupplyNumber(GeneratorAmplitudeBox.Text),
                SupplyNumber(GeneratorOffsetBox.Text),SupplyNumber(GeneratorPhaseBox.Text),SupplyNumber(GeneratorDutyBox.Text),SupplyNumber(GeneratorEdgeBox.Text),
                SupplyNumber(GeneratorResistanceBox.Text),SupplyNumber(GeneratorSweepEndBox.Text),SupplyNumber(GeneratorSweepTimeBox.Text),
                SupplyNumber(GeneratorModFrequencyBox.Text),SupplyNumber(GeneratorDepthBox.Text),SupplyNumber(GeneratorDeviationBox.Text),cycles,
                GeneratorEnabledCheck.IsChecked==true,GeneratorBondCheck.IsChecked==true,samples,SupplyNumber(GeneratorCapacitanceBox.Text),SupplyNumber(GeneratorNoiseBox.Text),
                SupplyNumber(GeneratorNoiseRateBox.Text),seed);
        }
        private void OnApplyGenerator(object sender,RoutedEventArgs e)
        { LabLogOperation();
            try
            {
                var settings=ReadGeneratorSettings();
                if(settings.BondNegative&&_graph.Ground==null) throw new ArgumentException("Create a circuit ground before bonding an output.");
                if(_runtimeSession!=null&&(_runtimeSession.State==SimulationRunState.Running||_runtimeSession.State==SimulationRunState.Paused))
                {
                    var candidate=_generator.Clone(); candidate.Channel(GeneratorChannelNumber).Configure(settings);
                    _runtimeSession.QueueGeneratorEdit(candidate);
                    GeneratorRunNote.Text="Queued for the next accepted physical step · clock and storage preserved · source law uses absolute physical time.";
                    StatusLine.Text=GeneratorRunNote.Text;
                    return;
                }
                _generator.Channel(GeneratorChannelNumber).Configure(settings);
                GeneratorChanged("CH "+GeneratorChannelNumber+" settings applied to stopped circuit.");
            }
            catch(ArgumentException ex) { LabLogException(ex); GeneratorRunNote.Text=ex.Message; StatusLine.Text=ex.Message; }
        }
        private void OnApplyAndRunGenerator(object sender,RoutedEventArgs e)
        {
            if(_runtimeSession!=null&&(_runtimeSession.State==SimulationRunState.Running||_runtimeSession.State==SimulationRunState.Paused))
            { OnApplyGenerator(sender,e); return; }
            LabLogOperation();
            try
            {
                var settings=ReadGeneratorSettings();
                if(settings.BondNegative&&_graph.Ground==null) throw new ArgumentException("Create a circuit reference before bonding an output.");
                _generator.Channel(GeneratorChannelNumber).Configure(settings);
                GeneratorChanged("Output settings applied. Internal integration resolves source timing automatically.");
                OnRunGenerator(sender,e);
            }
            catch(ArgumentException ex) { LabLogException(ex); GeneratorRunNote.Text=ex.Message; StatusLine.Text=ex.Message; }
        }
        private void GeneratorChanged(string message)
        {
            ClearChart(); RebuildElements(); ShowGeneratorChannel();
            _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
            GeneratorRunNote.Text=message; StatusLine.Text=message;
        }
        private void OnAllGeneratorOff(object sender,RoutedEventArgs e)
        { LabLogOperation();
            foreach(var c in _generator.Channels) c.Configure(c.Settings.WithEnabled(false));
            if(_runtimeSession!=null&&(_runtimeSession.State==SimulationRunState.Running||_runtimeSession.State==SimulationRunState.Paused))
            {
                _runtimeSession.QueueAllGeneratorOutputsOff(); ShowGeneratorChannel(); _scene.Generator=_generator;
                GeneratorRunNote.Text="ALL OFF queued for the next accepted shared-clock step. Cout, circuit energy and phase clock are not reset; resume if paused.";
                StatusLine.Text=GeneratorRunNote.Text; return;
            }
            GeneratorChanged("All four generator outputs disabled; OFF resistance, output capacitance and explicit bonds remain.");
        }
        private void CancelGeneratorAttachment()
        { _generatorTipChannel=0; InstrumentAttachBanner.Visibility=Visibility.Collapsed; _scene.ShowInstrumentTarget(null,false); }
        private void ArmGeneratorTip(int number,bool positive)
        {
            if(WorkspaceDockPin.IsChecked!=true) OnHideWorkspaceDock(this,new RoutedEventArgs());
            CancelSupplyAttachment();
            if(_wireToolMode) OnToggleWireTool(this,new RoutedEventArgs()); CancelWireToolPath(); _wireBendEditMode=false;
            if(WorkspaceDockPin.IsChecked!=true) GeneratorEditorPanel.Visibility=Visibility.Collapsed;
            CancelScopeAttachment();
            _generatorTipChannel=number; _generatorTipPositive=positive;
            InstrumentAttachText.Text="GEN CH "+number+(positive?" +":" −")+": click a free hole on any board, or drag the tip there. Esc cancels without unplugging.";
            SelectionLine.Text=InstrumentAttachText.Text; InstrumentAttachBanner.Visibility=Visibility.Visible; LabViewport.Focus();
        }
        private void OnArmGeneratorTip(object sender,RoutedEventArgs e) { LabLogOperation(); ArmGeneratorTip(GeneratorChannelNumber,((Button)sender).Tag as string=="p"); }
        private void OnUnplugGeneratorTip(object sender,RoutedEventArgs e)
        { LabLogOperation(); CancelGeneratorAttachment(); _generator.Channel(GeneratorChannelNumber).Attach(((Button)sender).Tag as string=="p",null); GeneratorChanged("Generator tip unplugged."); }
        private void SelectGeneratorHit(string identity)
        {
            _selectedBenchInstrument="$generator";
            SetElectricalInstrumentSelection(identity);
            var parts=identity.Split(':');
            if(parts.Length==1||parts.Length==3&&parts[1]=="edit") OnOpenGeneratorEditor(this,new RoutedEventArgs());
            else ShowInstrumentLeadSelection(identity);

            if(parts.Length==3&&parts[1]=="edit"&&int.TryParse(parts[2],out int selected)&&selected>=1&&selected<=4)
            { CancelGeneratorAttachment(); GeneratorChannelCombo.SelectedIndex=selected-1; ShowGeneratorChannel(); return; }
            if(parts.Length==3&&int.TryParse(parts[1],out int channel)&&channel>=1&&channel<=4)
            { GeneratorChannelCombo.SelectedIndex=channel-1; ShowGeneratorChannel(); ArmGeneratorTip(channel,parts[2]=="p"); }
        }
        private bool TryGeneratorTarget(Point point,out BreadboardContactLocation hole,out bool valid)
        {
            hole=default(BreadboardContactLocation); valid=false;
            var hit=_scene.PickAt(point,new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),true);
            BreadboardInstance board; Point3D world;
            if(!hit.BoardHit||!_breadboards.TryGet(hit.Board,out board)||!_scene.TryProjectToWorkbenchPlane(point,
                new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),board.Placement.Z,out world)) return false;
            double x,y,z,hx,hy,d; board.WorldToLocal(world.X,world.Y,world.Z,out x,out y,out z);
            if(!board.Definition.TryFindNearestHole(x,y,board.Id,board.Definition.PitchM*.7,out hole,out hx,out hy,out d)) return false;
            valid=!_breadboardSeats.IsOccupied(hole)&&!_breadboards.IsJumperHoleOccupied(hole)&&!_dcSupply.IsOccupied(hole)
                &&!_generator.IsOccupied(hole,_generatorTipChannel,_generatorTipPositive)&&!_scope.IsOccupied(hole);
            return true;
        }
        private void PreviewGeneratorAttachment(Point point)
        {
            BreadboardContactLocation hole; bool valid;
            if(!TryGeneratorTarget(point,out hole,out valid)) { _scene.ShowInstrumentTarget(null,false); return; }
            _scene.ShowInstrumentTarget(hole,valid);
            InstrumentAttachText.Text="GEN CH "+_generatorTipChannel+(_generatorTipPositive?" +":" −")+" → "+hole
                +(valid?" · release or click to connect":" · OCCUPIED")+"\nEsc cancels; original tip retained until accepted.";
        }
        private void HandleGeneratorTipClick(Point point)
        {
            var hit=_scene.PickAt(point,new Size(LabViewport.ActualWidth,LabViewport.ActualHeight));
            if(!_scene.PickAt(point,new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),true).Hit&&hit.JumperId!=null&&hit.JumperId.StartsWith("$generator",StringComparison.Ordinal)) { SelectGeneratorHit(hit.JumperId); return; }
            BreadboardContactLocation hole; bool valid;
            if(!TryGeneratorTarget(point,out hole,out valid)||!valid) { SelectionLine.Text="Select a free physical breadboard hole; Esc cancels."; return; }
            var channel=_generator.Channel(_generatorTipChannel); var previous=_generatorTipPositive?channel.Positive:channel.Negative;
            channel.Attach(_generatorTipPositive,hole);
            try { GeneratorChanged("Generator tip attached to "+hole); CancelGeneratorAttachment(); }
            catch(InvalidOperationException ex) { LabLogException(ex); channel.Attach(_generatorTipPositive,previous); GeneratorChanged("Attachment rolled back: "+ex.Message); }
        }
        private void OnAutoGeneratorTiming(object sender,RoutedEventArgs e)
        { LabLogOperation();
            double step=double.PositiveInfinity,frequency=double.PositiveInfinity;
            foreach(var c in _generator.Channels) if(c.Connected&&c.Settings.Enabled)
            { step=Math.Min(step,c.Settings.MaximumStepSeconds()); frequency=Math.Min(frequency,c.Settings.FrequencyHz); }
            if(double.IsInfinity(step)) { var s=_generator.Channel(GeneratorChannelNumber).Settings; step=s.MaximumStepSeconds(); frequency=s.FrequencyHz; }
            GeneratorDurationBox.Text=G(5/frequency); GeneratorStepBox.Text=G(step);
            GeneratorRunNote.Text="Sampling suggestion covers five cycles of the slowest enabled carrier. Sweep/burst duration may need a longer window. Size guards still apply; this is not an integration-error guarantee.";
        }
        private void OnRunGenerator(object sender,RoutedEventArgs e)
        { LabLogOperation();
            RuntimeEngineStepBox.Text=GeneratorStepBox.Text; RuntimeEngineStepUnit.SelectedIndex=0;
            RuntimeDurationBox.Text=GeneratorDurationBox.Text; RuntimeDurationUnit.SelectedIndex=0;
            GeneratorRunNote.Text="Running on the workbench clock. Pause/Stop and elapsed time are in the top transport; this button no longer starts an independent batch.";
            OnRuntimePlay(sender,e);
        }
        private bool RejectGeneratorAc()
        {
            if(!_generator.HasTips) return false;
            ResultBox.Text="Generator tips are connected. Use Run / trigger in its editor for the actual time waveform. The existing AC sweep assumes a single sinusoidal phasor and cannot represent burst, chirp or modulation. Unplug generator tips to use that analysis.";
            return true;
        }
    }
}
