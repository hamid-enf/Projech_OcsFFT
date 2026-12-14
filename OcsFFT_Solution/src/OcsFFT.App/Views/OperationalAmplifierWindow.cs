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
    internal sealed class OperationalAmplifierWindow : Window
    {
        private readonly Dictionary<string,TextBox> _fields=new Dictionary<string,TextBox>();
        private readonly StackPanel _form=new StackPanel();
        private readonly DataGrid _samples=new DataGrid {AutoGenerateColumns=true,IsReadOnly=true,CanUserAddRows=false,EnableRowVirtualization=true};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=Note("General single-pole op-amp educational macro. Instrumentation amplifiers and high-speed models are separate outstanding families.");
        private readonly TextBlock _accepted=Note("Select an accepted row after a complete solve.");
        private OperationalAmplifierRun _run;
        private CancellationTokenSource _worker;
        public OperationalAmplifierWindow()
        {
            Title="Operational amplifier · finite gain, supply saturation, bandwidth, slew and current compliance";
            Width=1300;
            Height=850;
            MinWidth=1000;
            MinHeight=650;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(10)};
            var footer=new StackPanel();
            var actions=new WrapPanel();
            var run=Button("Solve actual noninverting feedback fixture");
            var refine=Button("Compare half integration step");
            var cancel=Button("Cancel solve");
            var export=Button("Export accepted terminal/state CSV…");
            foreach(var b in new[] {run,refine,cancel,export}) actions.Children.Add(b);
            actions.Children.Add(new Button {Content="Close",IsCancel=true,Margin=new Thickness(4)});
            footer.Children.Add(actions);
            footer.Children.Add(_status);
            DockPanel.SetDock(footer,Dock.Bottom);
            root.Children.Add(footer);
            var columns=new Grid();
            columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(390)});
            columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            columns.Children.Add(new ScrollViewer {Content=_form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            var tabs=new TabControl();
            var viewport=new ComponentAssemblyViewport();
            viewport.SetAssembly(Package(),.014,"Independent representative eight-pin single-amplifier package, top view counterclockwise: 1=NC, 2=IN−, 3=IN+, 4=V−, 5=NC, 6=OUT, 7=V+, 8=NC. Dot locates pin 1. NC pins have no inferred internal connection. Educational 10×6×3 mm molded body and 2.54 mm lead spacing; no manufacturer CAD or compatible ordering code claimed. Package dimensions never set gain or current limits.");
            tabs.Items.Add(new TabItem {Header="Independent IC package",Content=viewport});
            var samplePanel=new DockPanel();
            DockPanel.SetDock(_accepted,Dock.Bottom);
            samplePanel.Children.Add(_accepted);
            samplePanel.Children.Add(_samples);
            tabs.Items.Add(new TabItem {Header="Accepted circuit states",Content=samplePanel});
            tabs.Items.Add(new TabItem {Header="Model / power / limitations",Content=_report});
            Grid.SetColumn(tabs,1);
            columns.Children.Add(tabs);
            root.Children.Add(columns);
            Content=root;
            var model=OperationalAmplifierModel.Educational();
            _form.Children.Add(Note("Actual fixture: source through Rs to IN+; Rf from OUT to IN−; Rg from IN− to 0 V; load from OUT to 0 V. Finite differential input R is between IN+ and IN−. Both supply rails are explicit. Output current compliance and rail headroom operate in the equations, not just the display."));
            Add("gain","DC open-loop gain",model.DcOpenLoopGain);
            Add("pole","Dominant pole [Hz]",model.DominantPoleHz);
            Add("slew","Internal-state slew [V/s]",model.SlewVoltsPerSecond);
            Add("rout","Output-stage R [ohm]",model.OutputOhms);
            Add("ilim","Output-stage compliance [A]",model.OutputLimitAmps);
            Add("rin","Differential input R [ohm]",model.InputDifferentialOhms);
            Add("vos","Input offset [V]",model.InputOffsetVolts);
            Add("iq","Quiescent supply current [A]",model.QuiescentAmps);
            Add("vmin","Minimum supply span [V]",model.MinimumSupplyVolts);
            Add("vmax","Maximum supply span [V]",model.MaximumSupplyVolts);
            Add("outputHeadroom","Output headroom from each rail [V]",model.OutputHeadroomVolts);
            Add("inputHeadroom","Input common-mode headroom [V]",model.InputHeadroomVolts);
            Add("positive","Actual positive rail [V]",5);
            Add("negative","Actual negative rail [V]",-5);
            Add("rs","Source R [ohm]",50);
            Add("rf","Feedback Rf [ohm]",9000);
            Add("rg","Feedback Rg to ground [ohm]",1000);
            Add("rl","Output load [ohm]",1000);
            Add("offset","Source DC [V]",0);
            Add("peak","Source sinusoid peak [V]",.1);
            Add("frequency","Source sinusoid [Hz]",1000);
            Add("step","Maximum implicit-BE step [s]",1e-5);
            Add("duration","Duration [s]",.003);
            _samples.SelectionChanged+=(s,e)=> {
                if(_samples.SelectedItem is OperationalAmplifierSample sample)
                    _accepted.Text="Actual accepted t="+N(sample.Seconds)+" s; IN+="+N(sample.PlusVolts)+" V; IN−="+N(sample.MinusVolts)+
                        " V; OUT="+N(sample.OutputVolts)+" V; sourced output current="+N(sample.OutputAmps)+" A; macro heat="+N(sample.MacroDissipationWatts)+
                        " W; output KCL residual="+N(sample.OutputKclResidualAmps)+" A. Supply/input/output terminal work is separate from the uncalibrated internal signal-state voltage.";
            };
            run.Click+=async (s,e)=>await SolveAsync(false);
            refine.Click+=async (s,e)=>await SolveAsync(true);
            cancel.Click+=(s,e)=>_worker?.Cancel();
            export.Click+=(s,e)=>Guard(()=> {
                if(_run==null) throw new ArgumentException("Complete a fixture first.");
                var dialog=new Microsoft.Win32.SaveFileDialog {FileName="opamp-accepted-feedback.csv",Filter="CSV (*.csv)|*.csv"};
                if(dialog.ShowDialog(this)==true) ExpandedComponentCatalogStorage.WriteAtomic(dialog.FileName,_run.Csv());
            });
            Closing+=(s,e)=> { if(_worker!=null) { _worker.Cancel();e.Cancel=true;_status.Text="Cancellation requested; close after worker stops."; } };
        }
        private OperationalAmplifierFixture ReadFixture()
        {
            var model=new OperationalAmplifierModel("amplifier.opamp.user-defined",F("gain"),F("pole"),F("slew"),F("rout"),F("ilim"),F("rin"),F("vos"),F("iq"),F("vmin"),F("vmax"),F("outputHeadroom"),F("inputHeadroom"),
                new Provenance(SourceKind.UserDefined,"Explicit edited single-pole op-amp educational coefficients; not manufacturer calibration"));
            return new OperationalAmplifierFixture(model,F("positive"),F("negative"),F("rs"),F("rf"),F("rg"),F("rl"),F("offset"),F("peak"),F("frequency"));
        }
        private async Task SolveAsync(bool refinement)
        {
            if(_worker!=null) return;
            var original=_run;
            OperationalAmplifierFixture fixture=null;
            double step=0,duration=0;
            if(refinement)
            {
                if(original==null) { _status.Text="Complete original fixture before temporal refinement.";return; }
                fixture=original.Fixture;
                step=original.MaximumStep*.5;
                duration=original.Samples.Last().Seconds;
            }
            else Guard(()=> {fixture=ReadFixture();step=F("step");duration=F("duration");});
            if(fixture==null) return;
            var cancellation=new CancellationTokenSource();
            _worker=cancellation;
            _form.IsEnabled=false;
            try
            {
                var result=await Task.Run(()=>fixture.Run(step,duration,cancellation.Token),cancellation.Token);
                if(refinement)
                    _report.Text=original.Describe()+"\nExact same fixture half-step comparison: endpoint OUT difference="+N(result.Samples.Last().OutputVolts-original.Samples.Last().OutputVolts)+
                        " V; peak sampled |OUT| difference="+N(result.Samples.Max(s=>Math.Abs(s.OutputVolts))-original.Samples.Max(s=>Math.Abs(s.OutputVolts)))+
                        " V. Original accepted trace retained. This comparison is not a convergence certificate.";
                else
                {
                    _run=result;
                    _samples.ItemsSource=result.Samples;
                    _report.Text=result.Describe();
                }
                _status.Text="Complete accepted feedback solve retained. No project part or wire was silently replaced with this standalone macro.";
            }
            catch(OperationCanceledException) { _status.Text="Cancelled; no partial history published as a complete trajectory."; }
            catch(Exception ex) when(InputError(ex)) { _status.Text="Feedback fixture refused: "+ex.Message; }
            finally { _worker=null;cancellation.Dispose();_form.IsEnabled=true; }
        }
        private static Model3DGroup Package()
        {
            var group=new Model3DGroup();
            var plastic=PotentiometerVisual.Material(Color.FromRgb(42,45,50));
            var metal=PotentiometerVisual.Material(Color.FromRgb(165,176,184));
            var mark=PotentiometerVisual.Material(Color.FromRgb(209,212,195));
            PotentiometerVisual.Add(group,PotentiometerVisual.Box(0,0,0,.01,.006,.003),plastic);
            for(int pin=0;pin<8;pin++)
            {
                double x=((pin<4?pin:7-pin)/3.0-.5)*.00762,y=pin<4?-.004:.004;
                PotentiometerVisual.Add(group,PotentiometerVisual.Box(x,y,-.001,.00055,.003,.0003),metal);
            }
            PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(-.0035,-.0015,.00155,.0004,.0001,20),mark);
            return group;
        }
        private void Add(string key,string label,double value)
        {
            _form.Children.Add(Note(label));
            var box=new TextBox {Text=N(value),Margin=new Thickness(5)};
            box.TextChanged+=(s,e)=> { _run=null;_samples.ItemsSource=null;_report.Text="Inputs changed; prior accepted electrical evidence invalidated.";_accepted.Text="No matching accepted row."; };
            _fields.Add(key,box);
            _form.Children.Add(box);
        }
        private double F(string key)
        {
            if(!double.TryParse(_fields[key].Text,NumberStyles.Float,CultureInfo.InvariantCulture,out var value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant SI input required.");
            return value;
        }
        private void Guard(Action action)
        {
            if(_worker!=null) return;
            try { action(); } catch(Exception ex) when(InputError(ex)) { _status.Text="Op-amp action refused: "+ex.Message; }
        }
        private static bool InputError(Exception ex) => ex is ArgumentException||ex is InvalidOperationException||ex is ArithmeticException||ex is IOException||ex is UnauthorizedAccessException;
        private static TextBlock Note(string text) => new TextBlock {Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private static Button Button(string text) => new Button {Content=text,Margin=new Thickness(4)};
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
