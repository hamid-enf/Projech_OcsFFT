using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class IncandescentLampWindow : Window
    {
        private readonly Dictionary<string,TextBox> _fields=new Dictionary<string,TextBox>();
        private readonly StackPanel _form=new StackPanel();
        private readonly ComponentAssemblyViewport _viewport=new ComponentAssemblyViewport();
        private readonly DataGrid _samples=new DataGrid {IsReadOnly=true,AutoGenerateColumns=true,CanUserAddRows=false,EnableRowVirtualization=true};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=Note("Educational incandescent filament; not an LED, discharge lamp or qualified manufacturer lamp.");
        private readonly TextBlock _cursorText=Note("No accepted trajectory.");
        private readonly Slider _cursor=new Slider {Minimum=0,Maximum=1,Margin=new Thickness(6)};
        private readonly CheckBox _glass=new CheckBox {Content="Show transparent envelope (uncheck to inspect filament)",IsChecked=true,Margin=new Thickness(6)};
        private IncandescentLampRun _run;
        private CancellationTokenSource _worker;
        private readonly LampPackage _package=LampPackage.Educational();
        public IncandescentLampWindow()
        {
            Title="Incandescent lamp · electrical inrush, filament thermal state and spectral radiation";
            Width=1280;
            Height=850;
            MinWidth=950;
            MinHeight=650;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(10)};
            var footer=new StackPanel();
            var actions=new WrapPanel();
            var run=Button("Solve implicit electrothermal trajectory");
            var refine=Button("Compare half thermal step");
            var cancel=Button("Cancel");
            var csv=Button("Export accepted trajectory…");
            var spectrum=Button("Export accepted-state Planck spectrum…");
            foreach(var action in new[] {run,refine,cancel,csv,spectrum}) actions.Children.Add(action);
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
            var physical=new DockPanel();
            var clock=new StackPanel();
            clock.Children.Add(_glass);
            clock.Children.Add(_cursorText);
            clock.Children.Add(_cursor);
            DockPanel.SetDock(clock,Dock.Bottom);
            physical.Children.Add(clock);
            physical.Children.Add(_viewport);
            tabs.Items.Add(new TabItem {Header="Filament and independent package",Content=physical});
            tabs.Items.Add(new TabItem {Header="Accepted thermal/electrical samples",Content=_samples});
            tabs.Items.Add(new TabItem {Header="Model / energy / limitations",Content=_report});
            Grid.SetColumn(tabs,1);
            columns.Children.Add(tabs);
            root.Children.Add(columns);
            Content=root;
            var model=IncandescentLampModel.Educational();
            _form.Children.Add(Note("Source R + actual temperature-dependent filament resistance are solved together with a single constant-C thermal state. Bisection solves a monotone implicit BE heat equation on every accepted interval. Pulse boundaries split the step exactly. This standalone fixture is not silently stamped as a fixed resistor in the general project."));
            Add("Rref","Reference filament R [ohm]",model.ReferenceOhms);
            Add("Tref","Reference temperature [K]",model.ReferenceKelvin);
            Add("alpha","Linear R(T) alpha [1/K]",model.AlphaPerKelvin);
            Add("Cth","Filament heat capacity [J/K]",model.HeatCapacityJoulesPerKelvin);
            Add("Kth","Conductive heat coefficient [W/K]",model.ConductionWattsPerKelvin);
            Add("area","Radiating filament area [m²]",model.FilamentAreaSquareMetres);
            Add("emissivity","Gray emissivity [0,1]",model.Emissivity);
            Add("Tmin","Material-law minimum [K]",model.MinimumKelvin);
            Add("Tmax","Material-law maximum [K]",model.MaximumKelvin);
            Add("Imax","Explicit current boundary [A]",model.MaximumAbsAmps);
            Add("transmission","Envelope radiant transmission [0,1]",model.EnvelopeTransmission);
            Add("ambient","Ambient / initial filament [K]",293.15);
            Add("sourceR","Source internal R [ohm]",.5);
            Add("volts","Powered source EMF [V]",3);
            Add("on","Turn-on [s]",.01);
            Add("off","Turn-off [s]",.15);
            Add("step","Maximum thermal step [s]",.0001);
            Add("duration","Duration [s]",.3);
            run.Click+=async (s,e)=>await RunAsync(false);
            refine.Click+=async (s,e)=>await RunAsync(true);
            cancel.Click+=(s,e)=>_worker?.Cancel();
            csv.Click+=(s,e)=>Export("lamp-accepted-electrothermal.csv",()=>RequireRun().Csv());
            spectrum.Click+=(s,e)=>Export("lamp-accepted-planck-spectrum.csv",()=> {
                var retained=RequireRun();
                return LampSpectrum.Csv(retained.Fixture.Model,retained.AtOrBefore(_cursor.Value).Kelvin);
            });
            _cursor.ValueChanged+=(s,e)=>Preview();
            _glass.Checked+=(s,e)=>Preview();
            _glass.Unchecked+=(s,e)=>Preview();
            Closing+=(s,e)=> { if(_worker!=null) { _worker.Cancel();e.Cancel=true;_status.Text="Cancellation requested; close after worker stops."; } };
            Preview();
        }
        private IncandescentLampFixture ReadFixture()
        {
            var model=new IncandescentLampModel("lamp.user-defined",F("Rref"),F("Tref"),F("alpha"),F("Cth"),F("Kth"),F("area"),F("emissivity"),F("Tmin"),F("Tmax"),F("Imax"),F("transmission"),
                new Provenance(SourceKind.UserDefined,"Explicit edited incandescent macro coefficients; not tungsten calibration or manufacturer part qualification"));
            return new IncandescentLampFixture(model,F("ambient"),F("sourceR"),F("volts"),F("on"),F("off"));
        }
        private async Task RunAsync(bool refinement)
        {
            if(_worker!=null) return;
            IncandescentLampFixture fixture=null;
            double step=0,duration=0;
            if(refinement)
            {
                if(_run==null) { _status.Text="Complete the original trajectory before comparing half step.";return; }
                fixture=_run.Fixture;
                step=_run.MaximumStepSeconds*.5;
                duration=_run.Samples.Last().Seconds;
            }
            else
            {
                Guard(()=> {fixture=ReadFixture();step=F("step");duration=F("duration");});
                if(fixture==null) return;
            }
            var original=_run;
            var cancellation=new CancellationTokenSource();
            _worker=cancellation;
            _form.IsEnabled=false;
            _status.Text="Solving the accepted electrical/thermal fixture; cursor rendering cannot advance its state.";
            try
            {
                var solved=await Task.Run(()=>fixture.Run(step,duration,cancellation.Token),cancellation.Token);
                if(refinement)
                {
                    _report.Text=original.Describe()+"\nHalf-step comparison at exactly retained fixture and end time: endpoint temperature difference="+
                        N(solved.Samples.Last().Kelvin-original.Samples.Last().Kelvin)+" K; peak sampled temperature difference="+
                        N(solved.Samples.Max(s=>s.Kelvin)-original.Samples.Max(s=>s.Kelvin))+" K; peak sampled |current| difference="+
                        N(solved.Samples.Max(s=>Math.Abs(s.Amps))-original.Samples.Max(s=>Math.Abs(s.Amps)))+" A. These are differences, not a convergence certificate; original accepted trace remains retained.";
                }
                else
                {
                    _run=solved;
                    _samples.ItemsSource=solved.Samples;
                    _cursor.Maximum=solved.Samples.Last().Seconds;
                    _report.Text=solved.Describe();
                    Preview();
                }
                _status.Text="Completed immutable thermal trajectory / comparison. Actual nonlinear material calibration and temporal accuracy remain unverified.";
            }
            catch(OperationCanceledException) { _status.Text="Cancelled; partial trajectory not published as complete."; }
            catch(Exception ex) when(InputError(ex)) { _status.Text="Lamp solve refused: "+ex.Message; }
            finally { _worker=null;cancellation.Dispose();_form.IsEnabled=true; }
        }
        private void Preview()
        {
            var sample=_run?.AtOrBefore(_cursor.Value);
            double kelvin=sample?.Kelvin??293.15;
            _viewport.SetAssembly(IncandescentLampVisual.Create(_package,kelvin,_glass.IsChecked==true),_package.BulbHeight+_package.BaseHeight,
                "Representative bulb/base/contact/support/filament geometry. Display coil turns do not define electrical R or thermal area. Filament display color is a labeled artistic temperature map, not calibrated photometry or emitted optical power. Spectral watts are computed independently from gray Planck radiation. No ambient light cast or envelope heating is claimed.");
            _cursorText.Text=sample==null?"No accepted history; ambient package preview only.":"Actual accepted t="+N(sample.Seconds)+" s; filament "+N(sample.Kelvin)+" K; current "+N(sample.Amps)+
                " A; enthalpy above ambient "+N(sample.EnthalpyJoules)+" J; emitted 380–780 nm radiant output after assumed transmission "+N(sample.VisibleRadiantWatts.Value)+" W. Not lumens.";
        }
        private void Add(string key,string label,double value)
        {
            _form.Children.Add(Note(label));
            var field=new TextBox {Text=N(value),Margin=new Thickness(5)};
            field.TextChanged+=(s,e)=> {
                _run=null;
                _samples.ItemsSource=null;
                _report.Text="Inputs changed; prior trajectory and spectra invalidated.";
                _cursorText.Text="No retained accepted trajectory.";
                _viewport.Clear("Inputs changed; previous accepted temperature display invalidated.");
            };
            _fields.Add(key,field);
            _form.Children.Add(field);
        }
        private double F(string key)
        {
            if(!double.TryParse(_fields[key].Text,NumberStyles.Float,CultureInfo.InvariantCulture,out var value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant SI number required.");
            return value;
        }
        private void Guard(Action action)
        {
            if(_worker!=null) return;
            try { action(); } catch(Exception ex) when(InputError(ex)) { _status.Text="Lamp action refused: "+ex.Message; }
        }
        private void Export(string name,Func<string> content)
        {
            Guard(()=> {
                string text=content();
                var dialog=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter="CSV (*.csv)|*.csv"};
                if(dialog.ShowDialog(this)==true) ExpandedComponentCatalogStorage.WriteAtomic(dialog.FileName,text);
            });
        }
        private IncandescentLampRun RequireRun() => _run??throw new ArgumentException("Complete a lamp trajectory first.");
        private static bool InputError(Exception ex) => ex is ArgumentException||ex is InvalidOperationException||ex is ArithmeticException||ex is IOException||ex is UnauthorizedAccessException;
        private static TextBlock Note(string text) => new TextBlock {Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private static Button Button(string text) => new Button {Content=text,Margin=new Thickness(4)};
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
