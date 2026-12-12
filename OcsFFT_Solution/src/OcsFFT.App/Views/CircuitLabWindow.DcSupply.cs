using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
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
                    +(c.MeasuredVoltage*c.MeasuredCurrent).ToString("F4",CultureInfo.InvariantCulture)+" W" : "\nRun DC operating point to measure.");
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
        {
            try
            {
                var settings=new DcSupplySettings((DcSupplyRange)SupplyRangeCombo.SelectedIndex,
                    SupplyNumber(SupplyVoltageBox.Text),SupplyNumber(SupplyCurrentBox.Text),
                    SupplyNumber(SupplyResistanceBox.Text),SupplyNumber(SupplyOvpBox.Text),
                    SupplyEnabledCheck.IsChecked==true,SupplyOcpCheck.IsChecked==true,SupplyBondCheck.IsChecked==true);
                _dcSupply.Channel(SupplyChannelNumber).Configure(settings);
                SupplyChanged("CH "+SupplyChannelNumber+" settings applied. Run DC to update measurements.");
            }
            catch(ArgumentException ex) { StatusLine.Text=ex.Message; }
        }
        private void OnResetSupplyTrip(object sender,RoutedEventArgs e)
        { _dcSupply.Channel(SupplyChannelNumber).ResetProtection(); SupplyChanged("Protection reset; persistent faults will trip again on the next DC run."); }
        private void OnAllSupplyOff(object sender,RoutedEventArgs e)
        {
            foreach(var c in _dcSupply.Channels)
            {
                var s=c.Settings;
                c.Configure(new DcSupplySettings(s.Range,s.Voltage,s.CurrentLimit,s.OutputResistance,s.OverVoltage,false,s.TripOnOverCurrent,s.BondNegativeToGround));
            }
            ShowSupplyChannel(); SupplyChanged("All four outputs disabled. Explicit ground bonds remain connected.");
        }
        private void SupplyChanged(string message)
        {
            RebuildElements(); RefreshSupplyReadback();
            _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
            StatusLine.Text=message;
        }
        private void OnArmSupplyTip(object sender,RoutedEventArgs e)
        { ArmSupplyTip(SupplyChannelNumber,(sender as Button)?.Tag as string=="p"); }
        private void ArmSupplyTip(int channel,bool positive)
        {
            if(_wireToolMode) OnToggleWireTool(this,new RoutedEventArgs());
            CancelWireToolPath(); _wireBendEditMode=false;
            if(WireBendEditButton!=null)
            { WireBendEditButton.Content="Edit path bends"; WireBendEditButton.Background=SystemColors.ControlBrush; }
            _supplyTipChannel=channel; _supplyTipPositive=positive;
            SelectionLine.Text="CH "+channel+(positive?" +":" −")+": click a free hole on any breadboard. Esc cancels; existing tip stays connected until a valid new hole is accepted.";
            LabViewport.Focus();
        }
        private void OnUnplugSupplyTip(object sender,RoutedEventArgs e)
        {
            _supplyTipChannel=0;
            _dcSupply.Channel(SupplyChannelNumber).Attach((sender as Button)?.Tag as string=="p",null);
            SupplyChanged("Supply tip unplugged.");
        }
        private void SelectSupplyHit(string identity)
        {
            SupplyInspectorCard.BringIntoView();
            var parts=identity.Split(':');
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
            BreadboardInstance board; Point3D world;
            if(!hit.BoardHit||!_breadboards.TryGet(hit.Board,out board)
                ||!_scene.TryProjectToWorkbenchPlane(point,new Size(LabViewport.ActualWidth,LabViewport.ActualHeight),board.Placement.Z,out world))
            { SelectionLine.Text="Choose a free breadboard hole. Esc cancels."; return; }
            double x,y,z,hx,hy,distance;
            board.WorldToLocal(world.X,world.Y,world.Z,out x,out y,out z);
            BreadboardContactLocation hole;
            if(!board.Definition.TryFindNearestHole(x,y,board.Id,board.Definition.PitchM*.4,out hole,out hx,out hy,out distance))
            { SelectionLine.Text="Click a physical hole, not the plastic between contacts."; return; }
            if(_breadboardSeats.IsOccupied(hole)||_breadboards.IsJumperHoleOccupied(hole)
                ||_dcSupply.IsOccupied(hole,_supplyTipChannel,_supplyTipPositive))
            { SelectionLine.Text="Hole occupied; select a free hole on the same copper strip."; return; }
            var c=_dcSupply.Channel(_supplyTipChannel);
            var previous=_supplyTipPositive?c.Positive:c.Negative;
            c.Attach(_supplyTipPositive,hole);
            try { SupplyChanged("CH "+c.Number+" tip attached to "+hole+". Run DC for CV/CC and protection readback."); _supplyTipChannel=0; }
            catch(InvalidOperationException ex)
            { c.Attach(_supplyTipPositive,previous); SupplyChanged("Tip attachment rolled back: "+ex.Message); }
        }
        private bool RejectSupplyDynamicAnalysis()
        {
            if(!DcSupplyNetwork.HasAttachedTips(_dcSupply)) return false;
            ResultBox.Text="This supply currently has a static DC regulator model only.\n"
                +"AC/transient analysis is blocked while any supply tip is attached, rather than silently ignoring its load or current limit. "
                +"Unplug the eight tips to use the existing AC/transient engine.";
            return true;
        }
    }
}
