using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private Point? _supplyTipDown;
        private bool _supplyTipDragging;
        private void OnOpenSupplyEditor(object sender,RoutedEventArgs e)
        { LabLogOperation(); HideStudioPanel(); CancelScopeAttachment(); ScopePanel.Visibility=Visibility.Collapsed; CancelGeneratorAttachment(); GeneratorEditorPanel.Visibility=Visibility.Collapsed; SupplyEditorPanel.Visibility=Visibility.Visible; SupplyEditorPanel.ScrollToTop(); ShowSupplyChannel();  ShowWorkspaceDock("DC supply",SupplyEditorPanel); }
        private void OnCloseSupplyEditor(object sender,RoutedEventArgs e)
        { LabLogOperation(); SupplyEditorPanel.Visibility=Visibility.Collapsed; OnHideWorkspaceDock(sender,e); }
        private void OnSelectSupplyChannel(object sender,RoutedEventArgs e)
        { LabLogOperation(); SupplyChannelCombo.SelectedIndex=int.Parse((string)((Button)sender).Tag,CultureInfo.InvariantCulture)-1; }
        private void CancelSupplyAttachment()
        {
            _supplyTipChannel=0; _supplyTipDown=null; _supplyTipDragging=false;
            InstrumentAttachBanner.Visibility=Visibility.Collapsed;
            _scene.ShowInstrumentTarget(null,false);
        }
        private int _supplyTipChannel;
        private bool _supplyTipPositive;
        private int SupplyChannelNumber { get { return Math.Max(0,SupplyChannelCombo.SelectedIndex)+1; } }
        private void OnSupplyChannelChanged(object sender,SelectionChangedEventArgs e)
        { if(SupplyResistanceBox!=null&&_dcSupply!=null) ShowSupplyChannel(); }
        private void ShowSupplyChannel()
        {
            if(SupplyResistanceBox==null) return;
            var c=_dcSupply.Channel(SupplyChannelNumber); var s=c.Settings;
            SupplyRangeCombo.SelectedIndex=(int)s.Range;
            SupplyVoltageBox.Text=s.Voltage.ToString("G",CultureInfo.InvariantCulture);
            SupplyCurrentBox.Text=s.CurrentLimit.ToString("G",CultureInfo.InvariantCulture);
            SupplyOvpBox.Text=s.OverVoltage.ToString("G",CultureInfo.InvariantCulture);
            SupplyResistanceBox.Text=s.OutputResistance.ToString("G",CultureInfo.InvariantCulture);
            SupplyCapacitanceBox.Text=G(s.OutputCapacitanceFarads); SupplyNoiseBox.Text=G(s.NoiseRmsVolts);
            SupplyNoiseRateBox.Text=G(s.NoiseKnotRateHz); SupplyNoiseSeedBox.Text=s.NoiseSeed.ToString(CultureInfo.InvariantCulture);
            SupplyEnabledCheck.IsChecked=s.Enabled; SupplyOcpCheck.IsChecked=s.TripOnOverCurrent;
            SupplyBondCheck.IsChecked=s.BondNegativeToGround;
            RefreshSupplyReadback();
        }
        private void RefreshSupplyReadback()
        {
            var c=_dcSupply.Channel(SupplyChannelNumber);
            SupplyReadback.Text="CH "+c.Number+"  "+(c.Trip!=DcSupplyTrip.None?"TRIP / "+c.Trip:c.HasReadback?c.Mode.ToString():"NOT RUN")
                +(c.HasReadback ? "\n"+c.MeasuredVoltage.ToString("F4",CultureInfo.InvariantCulture)+" V   "
                    +c.MeasuredCurrent.ToString("F5",CultureInfo.InvariantCulture)+" A\n"
                    +(c.MeasuredVoltage*c.MeasuredCurrent).ToString("F4",CultureInfo.InvariantCulture)+" W (regulator branch; includes output-cap charging)" : "\nRun DC operating point to measure.");
            SupplyTipNote.Text="+ "+(c.Positive.HasValue?c.Positive.Value.ToString():"unplugged")
                +"\n− "+(c.Negative.HasValue?c.Negative.Value.ToString():"unplugged");
        }
        private static double SupplyNumber(string text)
        {
            double value;
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out value)
                ||double.IsNaN(value)||double.IsInfinity(value)) throw new ArgumentException("Enter a finite number using a decimal point.");
            return value;
        }
        private void OnApplySupplyChannel(object sender,RoutedEventArgs e)
        { LabLogOperation();
            try
            {
                if(!uint.TryParse(SupplyNoiseSeedBox.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out uint noiseSeed))
                    throw new ArgumentException("Supply noise seed must be an unsigned 32-bit integer.");
                var settings=new DcSupplySettings((DcSupplyRange)SupplyRangeCombo.SelectedIndex,
                    SupplyNumber(SupplyVoltageBox.Text),SupplyNumber(SupplyCurrentBox.Text),
                    SupplyNumber(SupplyResistanceBox.Text),SupplyNumber(SupplyOvpBox.Text),
                    SupplyEnabledCheck.IsChecked==true,SupplyOcpCheck.IsChecked==true,SupplyBondCheck.IsChecked==true,SupplyNumber(SupplyCapacitanceBox.Text),SupplyNumber(SupplyNoiseBox.Text),SupplyNumber(SupplyNoiseRateBox.Text),noiseSeed);
                if(settings.BondNegativeToGround&&_graph.Ground==null) throw new ArgumentException("Create a circuit ground before bonding an output.");
                _dcSupply.Channel(SupplyChannelNumber).Configure(settings);
                SupplyChanged("CH "+SupplyChannelNumber+" settings applied. Run DC to update measurements.");
            }
            catch(ArgumentException ex) { LabLogException(ex); StatusLine.Text=ex.Message; }
        }
        private void OnResetSupplyTrip(object sender,RoutedEventArgs e)
        { LabLogOperation(); _dcSupply.Channel(SupplyChannelNumber).ResetProtection(); SupplyChanged("Protection reset; persistent faults will trip again on the next DC run."); }
        private void OnAllSupplyOff(object sender,RoutedEventArgs e)
        { LabLogOperation();
            foreach(var c in _dcSupply.Channels)
            {
                var s=c.Settings;
                c.Configure(s.WithEnabled(false));
            }
            if(_runtimeSession!=null&&(_runtimeSession.State==SimulationRunState.Running||_runtimeSession.State==SimulationRunState.Paused))
            {
                _runtimeSession.QueueAllSupplyOutputsOff(); ShowSupplyChannel(); _scene.DcSupply=_dcSupply; _scene.RefreshSupplyDisplays();
                StatusLine.Text="ALL OFF queued for the next accepted shared-clock step. Output capacitors retain charge; resume if paused.";
                return;
            }
            ShowSupplyChannel(); SupplyChanged("All four outputs disabled. Explicit ground bonds remain connected.");
        }
        private void SupplyChanged(string message)
        {
            ClearChart(); RebuildElements(); RefreshSupplyReadback();
            _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
            StatusLine.Text=message;
        }
        private void OnArmSupplyTip(object sender,RoutedEventArgs e)
        { LabLogOperation(); ArmSupplyTip(SupplyChannelNumber,(sender as Button)?.Tag as string=="p"); }
        private void ArmSupplyTip(int channel,bool positive)
        {
            if(WorkspaceDockPin.IsChecked!=true) OnHideWorkspaceDock(this,new RoutedEventArgs());
            if(_wireToolMode) OnToggleWireTool(this,new RoutedEventArgs());
            CancelWireToolPath(); _wireBendEditMode=false;
            if(WireBendEditButton!=null)
            { WireBendEditButton.Content="Edit path bends"; WireBendEditButton.Background=SystemColors.ControlBrush; }
            CancelGeneratorAttachment();
            if(WorkspaceDockPin.IsChecked!=true) SupplyEditorPanel.Visibility=Visibility.Collapsed;
            CancelScopeAttachment();
            _supplyTipChannel=channel; _supplyTipPositive=positive;
            SelectionLine.Text="CH "+channel+(positive?" +":" −")+": click a free hole on any breadboard. Esc cancels; existing tip stays connected until a valid new hole is accepted.";
            InstrumentAttachText.Text=SelectionLine.Text;
            InstrumentAttachBanner.Visibility=Visibility.Visible;
            LabViewport.Focus();
        }
        private void OnUnplugSupplyTip(object sender,RoutedEventArgs e)
        { LabLogOperation();
            CancelSupplyAttachment();
            _dcSupply.Channel(SupplyChannelNumber).Attach((sender as Button)?.Tag as string=="p",null);
            SupplyChanged("Supply tip unplugged.");
        }
        private void SelectSupplyHit(string identity)
        {
            _selectedBenchInstrument="$supply";
            SetElectricalInstrumentSelection(identity);

            var parts=identity.Split(':');
            if(parts.Length==1||parts.Length==3&&parts[1]=="edit") OnOpenSupplyEditor(this,new RoutedEventArgs());
            else ShowInstrumentLeadSelection(identity);

            if(parts.Length==3&&parts[1]=="edit"&&int.TryParse(parts[2],out int selected)&&selected>=1&&selected<=4)
            { CancelSupplyAttachment(); SupplyChannelCombo.SelectedIndex=selected-1; ShowSupplyChannel(); return; }
            if(parts.Length==1) CancelSupplyAttachment();
            if(parts.Length==3&&int.TryParse(parts[1],out int channel)&&channel>=1&&channel<=4)
            {
                SupplyChannelCombo.SelectedIndex=channel-1; ShowSupplyChannel();
                ArmSupplyTip(channel,parts[2]=="p");
            }
            else { ShowSupplyChannel(); SelectionLine.Text="Four-channel DC supply selected. Configure or attach a channel in its inspector."; }
        }
        private void HandleSupplyTipClick(Point point)
        {
            PickedObject hit=_scene.PickAt(point,new Size(LabViewport.ActualWidth,LabViewport.ActualHeight));
            var boardHit=_scene.PickAt(point,new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),true);
            if(!boardHit.Hit&&hit.JumperId!=null&&hit.JumperId.StartsWith("$supply",StringComparison.Ordinal))
            { SelectSupplyHit(hit.JumperId); return; }
            hit=boardHit;
            BreadboardInstance board; Point3D world;
            if(!hit.BoardHit||!_breadboards.TryGet(hit.Board,out board)
                ||!_scene.TryProjectToWorkbenchPlane(point,new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),board.Placement.Z,out world))
            { SelectionLine.Text="Choose a free breadboard hole. Esc cancels."; return; }
            double x,y,z,hx,hy,distance;
            board.WorldToLocal(world.X,world.Y,world.Z,out x,out y,out z);
            BreadboardContactLocation hole;
            if(!board.Definition.TryFindNearestHole(x,y,board.Id,board.Definition.PitchM*.7,out hole,out hx,out hy,out distance))
            { SelectionLine.Text="Click a physical hole, not the plastic between contacts."; return; }
            if(_breadboardSeats.IsOccupied(hole)||_breadboards.IsJumperHoleOccupied(hole)
                ||_dcSupply.IsOccupied(hole,_supplyTipChannel,_supplyTipPositive)||_generator.IsOccupied(hole)||_scope.IsOccupied(hole))
            { SelectionLine.Text="Hole occupied; select a free hole on the same copper strip."; return; }
            var c=_dcSupply.Channel(_supplyTipChannel);
            var previous=_supplyTipPositive?c.Positive:c.Negative;
            c.Attach(_supplyTipPositive,hole);
            try { SupplyChanged("CH "+c.Number+" tip attached to "+hole+". Run DC for CV/CC and protection readback."); CancelSupplyAttachment(); }
            catch(InvalidOperationException ex)
            { LabLogException(ex); c.Attach(_supplyTipPositive,previous); SupplyChanged("Tip attachment rolled back: "+ex.Message); }
        }
        private void PreviewSupplyAttachment(Point point)
        {
            var hit=_scene.PickAt(point,new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),true);
            BreadboardInstance board; Point3D world;
            if(!hit.BoardHit||!_breadboards.TryGet(hit.Board,out board)||!_scene.TryProjectToWorkbenchPlane(point,
                new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),board.Placement.Z,out world))
            { _scene.ShowInstrumentTarget(null,false); return; }
            double x,y,z,hx,hy,d; board.WorldToLocal(world.X,world.Y,world.Z,out x,out y,out z);
            BreadboardContactLocation hole;
            if(!board.Definition.TryFindNearestHole(x,y,board.Id,board.Definition.PitchM*.7,out hole,out hx,out hy,out d))
            { _scene.ShowInstrumentTarget(null,false); return; }
            bool valid=!_breadboardSeats.IsOccupied(hole)&&!_breadboards.IsJumperHoleOccupied(hole)
                &&!_dcSupply.IsOccupied(hole,_supplyTipChannel,_supplyTipPositive)&&!_generator.IsOccupied(hole)&&!_scope.IsOccupied(hole);
            _scene.ShowInstrumentTarget(hole,valid);
            InstrumentAttachText.Text="CH "+_supplyTipChannel+(_supplyTipPositive?" +":" −")+" → "+hole
                +(valid?" · release or click to connect":" · OCCUPIED")+"\nEsc cancels; original connection is retained until accepted.";
        }
        private bool RejectSupplyDynamicAnalysis()
        {
            if(!DcSupplyNetwork.HasAttachedTips(_dcSupply)) return false;
            ResultBox.Text="Standalone phasor AC analysis does not linearize the connected PSU's CV/CC/protection state.\n"
                +"Unplug supply tips for this AC analysis, or use shared-clock Play / scope Acquire with the PSU connected. "
                +"Mixed PSU/generator transients use quasi-static regulation, not a calibrated control-loop response.";
            return true;
        }
    }
}
