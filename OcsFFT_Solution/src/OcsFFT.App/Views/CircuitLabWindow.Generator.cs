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
        { HideStudioPanel(); CancelScopeAttachment(); ScopePanel.Visibility=Visibility.Collapsed; CancelSupplyAttachment(); SupplyEditorPanel.Visibility=Visibility.Collapsed; GeneratorEditorPanel.Visibility=Visibility.Visible; GeneratorEditorPanel.ScrollToTop(); ShowGeneratorChannel(); }
        private void OnCloseGeneratorEditor(object sender,RoutedEventArgs e) { GeneratorEditorPanel.Visibility=Visibility.Collapsed; }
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
            GeneratorArbitraryBox.Text=string.Join(",",Array.ConvertAll(s.Arbitrary,G));
            GeneratorTipNote.Text="+ "+(c.Positive.HasValue?c.Positive.Value.ToString():"unplugged")+"\n− "+(c.Negative.HasValue?c.Negative.Value.ToString():"unplugged");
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
            return new GeneratorSettings((GeneratorWaveform)GeneratorWaveCombo.SelectedIndex,(GeneratorMode)GeneratorModeCombo.SelectedIndex,
                (GeneratorLoadDisplay)GeneratorLoadCombo.SelectedIndex,SupplyNumber(GeneratorFrequencyBox.Text),SupplyNumber(GeneratorAmplitudeBox.Text),
                SupplyNumber(GeneratorOffsetBox.Text),SupplyNumber(GeneratorPhaseBox.Text),SupplyNumber(GeneratorDutyBox.Text),SupplyNumber(GeneratorEdgeBox.Text),
                SupplyNumber(GeneratorResistanceBox.Text),SupplyNumber(GeneratorSweepEndBox.Text),SupplyNumber(GeneratorSweepTimeBox.Text),
                SupplyNumber(GeneratorModFrequencyBox.Text),SupplyNumber(GeneratorDepthBox.Text),SupplyNumber(GeneratorDeviationBox.Text),cycles,
                GeneratorEnabledCheck.IsChecked==true,GeneratorBondCheck.IsChecked==true,samples);
        }
        private void OnApplyGenerator(object sender,RoutedEventArgs e)
        {
            try
            {
                var settings=ReadGeneratorSettings();
                if(settings.BondNegative&&_graph.Ground==null) throw new ArgumentException("Create a circuit ground before bonding an output.");
                _generator.Channel(GeneratorChannelNumber).Configure(settings);
                GeneratorChanged("CH "+GeneratorChannelNumber+" generator settings applied. Run restarts all channels at a common t=0.");
            }
            catch(ArgumentException ex) { GeneratorRunNote.Text=ex.Message; StatusLine.Text=ex.Message; }
        }
        private void GeneratorChanged(string message)
        {
            ClearChart(); RebuildElements(); ShowGeneratorChannel();
            _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
            GeneratorRunNote.Text=message; StatusLine.Text=message;
        }
        private void OnAllGeneratorOff(object sender,RoutedEventArgs e)
        { foreach(var c in _generator.Channels) c.Configure(c.Settings.WithEnabled(false)); GeneratorChanged("All four generator outputs disabled; OFF resistance and explicit bonds remain."); }
        private void CancelGeneratorAttachment()
        { _generatorTipChannel=0; InstrumentAttachBanner.Visibility=Visibility.Collapsed; _scene.ShowInstrumentTarget(null,false); }
        private void ArmGeneratorTip(int number,bool positive)
        {
            CancelSupplyAttachment();
            if(_wireToolMode) OnToggleWireTool(this,new RoutedEventArgs()); CancelWireToolPath(); _wireBendEditMode=false;
            GeneratorEditorPanel.Visibility=Visibility.Collapsed;
            CancelScopeAttachment();
            _generatorTipChannel=number; _generatorTipPositive=positive;
            InstrumentAttachText.Text="GEN CH "+number+(positive?" +":" −")+": click a free hole on any board, or drag the tip there. Esc cancels without unplugging.";
            SelectionLine.Text=InstrumentAttachText.Text; InstrumentAttachBanner.Visibility=Visibility.Visible; LabViewport.Focus();
        }
        private void OnArmGeneratorTip(object sender,RoutedEventArgs e) { ArmGeneratorTip(GeneratorChannelNumber,((Button)sender).Tag as string=="p"); }
        private void OnUnplugGeneratorTip(object sender,RoutedEventArgs e)
        { CancelGeneratorAttachment(); _generator.Channel(GeneratorChannelNumber).Attach(((Button)sender).Tag as string=="p",null); GeneratorChanged("Generator tip unplugged."); }
        private void SelectGeneratorHit(string identity)
        {
            _selectedBenchInstrument="$generator";
            OnOpenGeneratorEditor(this,new RoutedEventArgs()); var parts=identity.Split(':');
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
            catch(InvalidOperationException ex) { channel.Attach(_generatorTipPositive,previous); GeneratorChanged("Attachment rolled back: "+ex.Message); }
        }
        private void OnAutoGeneratorTiming(object sender,RoutedEventArgs e)
        {
            double step=double.PositiveInfinity,frequency=double.PositiveInfinity;
            foreach(var c in _generator.Channels) if(c.Connected&&c.Settings.Enabled)
            { step=Math.Min(step,c.Settings.MaximumStepSeconds()); frequency=Math.Min(frequency,c.Settings.FrequencyHz); }
            if(double.IsInfinity(step)) { var s=_generator.Channel(GeneratorChannelNumber).Settings; step=s.MaximumStepSeconds(); frequency=s.FrequencyHz; }
            GeneratorDurationBox.Text=G(5/frequency); GeneratorStepBox.Text=G(step);
            GeneratorRunNote.Text="Sampling suggestion covers five cycles of the slowest enabled carrier. Sweep/burst duration may need a longer window. Size guards still apply; this is not an integration-error guarantee.";
        }
        private void OnRunGenerator(object sender,RoutedEventArgs e)
        {
            try
            {
                var run=GeneratorNetwork.Run(_graph,ElementsWithProbe(),_diodes,_generator,_dcSupply,
                    SupplyNumber(GeneratorDurationBox.Text),SupplyNumber(GeneratorStepBox.Text));
                if(!run.Ok) { ClearChart(); GeneratorRunNote.Text=run.FailureDetail; ResultBox.Text="Generator run refused/failed.\n"+run.FailureDetail; return; }
                if(!_lastPicked.IsEmpty&&run.Voltage(_lastPicked).Length==run.Time.Length)
                    PlotTransient(run,_lastPicked,"Driven circuit response: "+_lastPicked);
                else
                {
                    LabChart.SetAxisStyle("time","voltage (V)",AxisTickStyle.Time,AxisTickStyle.Plain); LabChart.SetAxisAutoRange(true,true);
                    for(int line=0;line<NativeScopeChart.LineCount;line++) LabChart.SetLineVisible(line,false);
                    foreach(var c in _generator.Channels)
                    {
                        var values=run.Voltage(GeneratorNetwork.SourceOwner(c.Number));
                        if(values.Length==run.Time.Length)
                        {
                            Color colour=c.Number==1?Color.FromRgb(241,181,63):c.Number==2?Color.FromRgb(75,196,224)
                                :c.Number==3?Color.FromRgb(187,140,239):Color.FromRgb(105,212,149);
                            LabChart.SetLineStroke(c.Number-1,colour.R,colour.G,colour.B,2,null);
                            LabChart.SetLineVisible(c.Number-1,true); LabChart.SetParametricData(c.Number-1,run.Time,values);
                        }
                    }
                    ChartHint.Visibility=Visibility.Collapsed;
                }
                PublishScopeTransient(run);
                GeneratorRunNote.Text="Circuit solved: "+(run.Time.Length-1)+" backward-Euler steps, h="+G(run.StepSeconds)+" s. Plotted voltages include finite output impedance and board contacts. Initial state is DC at source t=0, not a zero-energy reset.";
                ResultBox.Text=GeneratorRunNote.Text;
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            { ClearChart(); GeneratorRunNote.Text=ex.Message; ResultBox.Text="Generator run failed: "+ex.Message; }
        }
        private bool RejectGeneratorAc()
        {
            if(!_generator.HasTips) return false;
            ResultBox.Text="Generator tips are connected. Use Run / trigger in its editor for the actual time waveform. The existing AC sweep assumes a single sinusoidal phasor and cannot represent burst, chirp or modulation. Unplug generator tips to use that analysis.";
            return true;
        }
    }
}
