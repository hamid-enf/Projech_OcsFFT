using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class DigitalPotentiometerWindow : Window
    {
        private DigitalPotentiometerIc _ic;
        private DigitalPotentiometerCodeSweep _sweep;
        private CancellationTokenSource _worker;
        private readonly Dictionary<string,TextBox> _fields=new Dictionary<string,TextBox>();
        private readonly StackPanel _form=new StackPanel();
        private readonly ComponentAssemblyViewport _viewport=new ComponentAssemblyViewport();
        private readonly DataGrid _points=new DataGrid {IsReadOnly=true,AutoGenerateColumns=true,CanUserAddRows=false,EnableRowVirtualization=true};
        private readonly DataGrid _receipts=new DataGrid {IsReadOnly=true,AutoGenerateColumns=true,CanUserAddRows=false,EnableRowVirtualization=true};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=Note("Separate volatile digital-pot IC, not an analog potentiometer with a renamed position slider.");
        public DigitalPotentiometerWindow()
        {
            Title="Digital potentiometer IC · power rails, real logic edges and loaded analog terminals";
            Width=1280;
            Height=820;
            MinWidth=950;
            MinHeight=600;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(10)};
            var footer=new StackPanel();
            var actions=new WrapPanel();
            var power=Button("Review spec + power-on reset");
            var write=Button("Clock a 16-bit wiper write");
            var shutdown=Button("Clock shutdown");
            var wake=Button("Clock wake");
            var off=Button("Power off with analog terminals at VSS");
            var sweep=Button("Sweep every code via SPI edges");
            var cancel=Button("Cancel sweep");
            var export=Button("Export code equilibria…");
            var protocol=Button("Export actual protocol receipts…");
            foreach(var b in new[] {power,write,shutdown,wake,off,sweep,cancel,export,protocol}) actions.Children.Add(b);
            actions.Children.Add(new Button {Content="Close",IsCancel=true,Margin=new Thickness(4)});
            footer.Children.Add(actions);
            footer.Children.Add(_status);
            DockPanel.SetDock(footer,Dock.Bottom);
            root.Children.Add(footer);
            var columns=new Grid();
            columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(380)});
            columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            columns.Children.Add(new ScrollViewer {Content=_form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Independent eight-pin IC package",Content=_viewport});
            tabs.Items.Add(new TabItem {Header="Loaded analog equilibria",Content=_points});
            tabs.Items.Add(new TabItem {Header="Logic edge receipts",Content=_receipts});
            tabs.Items.Add(new TabItem {Header="Model and terminal power",Content=_report});
            Grid.SetColumn(tabs,1);
            columns.Children.Add(tabs);
            root.Children.Add(columns);
            Content=root;
            var spec=DigitalPotentiometerSpecification.Educational();
            _form.Children.Add(Note("Educational toy SPI mode: sixteen bits, MSB first, capture rising SCLK, idle low. CS rising commits only a complete valid frame. 0x11,data writes volatile code; 0x20,0 shuts W off; 0x21,0 wakes. No manufacturer protocol compatibility or EEPROM is claimed."));
            Add("codes","Ladder codes [16,32,64,128,256]",spec.Codes);
            Add("reset","Volatile power-on code",spec.PowerOnCode);
            Add("track","Track [ohm]",spec.TrackOhms);
            Add("wiper","Wiper switch on R [ohm]",spec.WiperOhms);
            Add("end","Each end termination [ohm]",spec.EndOhms);
            Add("off","Off switch R [ohm]",spec.OffOhms);
            Add("minimumSupply","Minimum supported VDD−VSS [V]",spec.MinimumSupplyVolts);
            Add("maximumSupply","Maximum supported VDD−VSS [V]",spec.MaximumSupplyVolts);
            Add("iq","Powered quiescent supply [A]",spec.QuiescentAmps);
            Add("imax","Assumed analog current boundary [A]",spec.MaximumAnalogAmps);
            Add("pmax","Assumed track power boundary [W]",spec.MaximumTrackWatts);
            Add("halfMin","Minimum clock half-period [s]",spec.MinimumClockHalfPeriodSeconds);
            Add("setup","Data / CS setup support [s]",spec.DataSetupSeconds);
            Add("half","Applied protocol half-period [s]",2e-6);
            Add("supply","Applied VDD with VSS=0 [V]",3.3);
            Add("source","Analog source to A via source R [V]",1);
            Add("sourceR","Analog source R [ohm]",50);
            Add("load","W-to-VSS load [ohm]",100000);
            Add("code","Requested wiper code",128);
            power.Click+=(s,e)=>Guard(PowerOn);
            write.Click+=(s,e)=>Guard(()=>Command(0x11,CheckedByte("code")));
            shutdown.Click+=(s,e)=>Guard(()=>Command(0x20,0));
            wake.Click+=(s,e)=>Guard(()=>Command(0x21,0));
            off.Click+=(s,e)=>Guard(()=> {
                RequireIc();
                var receipt=_ic.Apply(new DigitalPotentiometerPins(_ic.Pins.Seconds+F("half"),0,0,true,false,false));
                var state=_ic.Inspect(0,0,0);
                _receipts.ItemsSource=new[] {receipt};
                _report.Text="Power removed; volatile code reset, W/track off resistances explicit. Analog terminals are all explicitly driven to 0 V in this power-off fixture. Total endpoint power "+N(state.TotalWatts)+" W. No power-off signal overdrive support is claimed.";
            });
            sweep.Click+=async (s,e)=>await SweepAsync();
            cancel.Click+=(s,e)=>_worker?.Cancel();
            export.Click+=(s,e)=>Export("digital-pot-code-equilibria.csv",()=>RequireSweep().Csv());
            protocol.Click+=(s,e)=>Export("digital-pot-logic-edges.csv",()=>RequireSweep().ProtocolCsv());
            Closing+=(s,e)=> { if(_worker!=null) { _worker.Cancel();e.Cancel=true; } };
            ShowPackage();
            PowerOn();
        }
        private DigitalPotentiometerSpecification ReadSpecification()
        {
            int codes=CheckedInteger("codes"),reset=CheckedInteger("reset");
            return new DigitalPotentiometerSpecification("digital-pot.user-defined",codes,reset,F("track"),F("wiper"),F("end"),F("off"),F("minimumSupply"),F("maximumSupply"),
                F("iq"),F("imax"),F("pmax"),F("halfMin"),F("setup"),new Provenance(SourceKind.UserDefined,"Explicit edited educational digital-pot IC assumptions; no manufacturer data qualification"));
        }
        private void PowerOn()
        {
            var ic=new DigitalPotentiometerIc(ReadSpecification());
            var receipt=ic.Apply(new DigitalPotentiometerPins(0,F("supply"),0,true,false,false));
            var point=new DigitalPotentiometerLoadedPoint(ic,F("source"),F("sourceR"),F("load"));
            _ic=ic;
            _sweep=null;
            _points.ItemsSource=new[] {point};
            _receipts.ItemsSource=new[] {receipt};
            _report.Text=point.Describe();
            _status.Text="New immutable IC specification installed; volatile power-on reset at explicit idle pins. No analog shaft or mechanical position exists on this IC.";
        }
        private void Command(byte command,byte data)
        {
            RequireIc();
            var working=_ic.Clone();
            var receipts=DigitalPotentiometerProtocol.Command(working,command,data,F("half"));
            var point=new DigitalPotentiometerLoadedPoint(working,F("source"),F("sourceR"),F("load"));
            _ic=working;
            _points.ItemsSource=new[] {point};
            _receipts.ItemsSource=receipts;
            _report.Text=point.Describe();
            _status.Text="Complete edge-validated command committed. Analog result is a static loaded equilibrium after the command, not a claimed settling-time trajectory.";
        }
        private async Task SweepAsync()
        {
            if(_worker!=null) return;
            DigitalPotentiometerSpecification spec=null;
            double supply=0,source=0,sourceR=0,load=0,half=0;
            Guard(()=> { spec=ReadSpecification();supply=F("supply");source=F("source");sourceR=F("sourceR");load=F("load");half=F("half"); });
            if(spec==null) return;
            var cancellation=new CancellationTokenSource();
            _worker=cancellation;
            _form.IsEnabled=false;
            try
            {
                var sweep=await Task.Run(()=>new DigitalPotentiometerCodeSweep(spec,supply,source,sourceR,load,half,cancellation.Token),cancellation.Token);
                _sweep=sweep;
                _ic=sweep.FinalState.Clone();
                _points.ItemsSource=sweep.Points;
                _receipts.ItemsSource=sweep.Receipts;
                _report.Text="Completed "+sweep.Points.Count+" exact-code logic transactions and resistive equilibria; retained "+sweep.Receipts.Count+" actual pin-event receipts.\n"+sweep.Points.Last().Describe();
                _status.Text="Full code sweep retained; no partial command or cancelled partial sweep presented as complete.";
            }
            catch(OperationCanceledException) { _status.Text="Sweep cancelled; prior complete state retained."; }
            catch(Exception ex) when(InputError(ex)) { _status.Text="Digital-pot sweep refused: "+ex.Message; }
            finally { _worker=null;cancellation.Dispose();_form.IsEnabled=true; }
        }
        private void ShowPackage()
        {
            var group=new Model3DGroup();
            var plastic=PotentiometerVisual.Material(Color.FromRgb(43,47,53));
            var metal=PotentiometerVisual.Material(Color.FromRgb(169,178,185));
            var mark=PotentiometerVisual.Material(Color.FromRgb(217,213,196));
            PotentiometerVisual.Add(group,PotentiometerVisual.Box(0,0,0,.01,.006,.003),plastic);
            for(int pin=0;pin<8;pin++)
            {
                double x=((pin<4?pin:7-pin)/3.0-.5)*.00762,y=pin<4?-.004:.004;
                PotentiometerVisual.Add(group,PotentiometerVisual.Box(x,y,-.001,.00055,.003,.0003),metal);
            }
            PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(-.0035,-.0015,.00155,.00045,.0001,20),mark);
            _viewport.SetAssembly(group,.014,"Separate educational eight-pin molded IC, not the analog pot package. Top view, counterclockwise numbering: 1=CS, 2=SCLK, 3=SDI, 4=VSS, 5=B, 6=W, 7=A, 8=VDD. Dot marks pin 1. Representative 10×6×3 mm body, 2.54 mm lead spacing; no manufacturer CAD, pinout or thermal rating claimed. This IC is workbench-only and is not silently inserted into the general project catalog.");
        }
        private void Add(string key,string label,double value)
        {
            _form.Children.Add(Note(label));
            var field=new TextBox {Text=N(value),Margin=new Thickness(5)};
            field.TextChanged+=(s,e)=> { if(key!="code"&&key!="half"&&key!="source"&&key!="sourceR"&&key!="load") _ic=null;_sweep=null;_points.ItemsSource=null;_receipts.ItemsSource=null;_report.Text=_ic==null?"Specification or supply changed; review and power on a new IC state first.":"Command/fixture inputs changed; prior equilibrium cleared. The existing powered IC register remains until an actual valid command commits."; };
            _fields.Add(key,field);
            _form.Children.Add(field);
        }
        private double F(string key)
        {
            if(!double.TryParse(_fields[key].Text,NumberStyles.Float,CultureInfo.InvariantCulture,out var value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant SI input required.");
            return value;
        }
        private int CheckedInteger(string key)
        {
            double value=F(key);
            if(value!=Math.Truncate(value)||value<int.MinValue||value>int.MaxValue) throw new ArgumentException("Exact bounded integer required: "+key);
            return (int)value;
        }
        private byte CheckedByte(string key)
        {
            int value=CheckedInteger(key);
            if(value<0||value>255) throw new ArgumentException("Byte code in [0,255] required.");
            return (byte)value;
        }
        private void RequireIc()
        {
            if(_ic==null) throw new ArgumentException("Review specification and power-on reset first.");
        }
        private DigitalPotentiometerCodeSweep RequireSweep() => _sweep??throw new ArgumentException("Complete an all-code sweep first.");
        private void Guard(Action action)
        {
            if(_worker!=null) return;
            try { action(); } catch(Exception ex) when(InputError(ex)) { _status.Text="Digital-pot action refused: "+ex.Message; }
        }
        private void Export(string name,Func<string> content)
        {
            Guard(()=> {
                string text=content();
                var dialog=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter="CSV (*.csv)|*.csv"};
                if(dialog.ShowDialog(this)==true) ExpandedComponentCatalogStorage.WriteAtomic(dialog.FileName,text);
            });
        }
        private static bool InputError(Exception ex) => ex is ArgumentException||ex is InvalidOperationException||ex is ArithmeticException||ex is IOException||ex is UnauthorizedAccessException;
        private static TextBlock Note(string text) => new TextBlock {Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private static Button Button(string text) => new Button {Content=text,Margin=new Thickness(4)};
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
