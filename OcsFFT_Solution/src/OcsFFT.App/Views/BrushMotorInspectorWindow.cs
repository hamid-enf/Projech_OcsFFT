using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class BrushMotorInspectorWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly PhysicalAssemblyRun _prior;
        private readonly ComboBox _motor=Combo();
        private readonly ComboBox _quantity=Combo();
        private readonly ComboBox _bus=Combo();
        private readonly ComboBox[] _switches={Combo(),Combo(),Combo(),Combo()};
        private readonly Slider _index=new Slider {Minimum=0,IsSnapToTickEnabled=true,TickFrequency=1,Margin=new Thickness(5)};
        private readonly TextBox _start=Input("0");
        private readonly TextBox _end=Input("0");
        private readonly TextBox _hertz=Input("100");
        private readonly TextBox _resistance=Input("0.2");
        private readonly TextBox[] _phasors={Input("1"),Input("0"),Input("0"),Input("0"),Input("0"),Input("0")};
        private readonly TextBox _firstFrequency=Input("1");
        private readonly TextBox _lastFrequency=Input("100000");
        private readonly TextBox _frequencyCount=Input("21");
        private readonly CheckBox _thermal=new CheckBox {Content="Include incremental R(T) thermal feedback",IsChecked=true,Margin=new Thickness(4)};
        private readonly CheckBox _cutaway=new CheckBox {Content="Separate fixed housing / moving rotor cutaway",IsChecked=false,Margin=new Thickness(4)};
        private readonly TextBox[] _probes={Input("0.0001"),Input("0.001"),Input("0.00001"),Input("0.001")};
        private readonly TextBox _relativeProbe=Input("0.0001");
        private readonly TextBox _speedBand=Input("0.1");
        private readonly TextBox _torqueBand=Input("0.00001");
        private readonly TextBox _curveFirst=Input("-600");
        private readonly TextBox _curveLast=Input("600");
        private readonly TextBox _curveCount=Input("41");
        private readonly TextBox _curveSource=Input("12");
        private readonly TextBox _curveTorque=Input("0");
        private readonly TextBox _report=Editor();
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private readonly BrushMotorHistoryPlot _plot=new BrushMotorHistoryPlot();
        private readonly ComponentAssemblyViewport _view=new ComponentAssemblyViewport();
        private readonly PowerStageNodePanel _nodes=new PowerStageNodePanel();
        private string _csv;
        public BrushMotorInspectorWindow(PhysicalAssemblyRun run,PhysicalAssemblyRun prior=null)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            _prior=prior;
            if(run.Samples.Count<2||!run.Document.Components.Any(p=>p.Analog?.Motor!=null))
                throw new ArgumentException("Actual accepted motor trajectory required; an IC catalog entry or resistor is not mechanical simulation evidence.");
            Title="Actual motor armature / shaft / field / regeneration / independent thermal receipts";
            Width=1360;
            Height=880;
            MinWidth=970;
            MinHeight=580;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(6)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var settings=new StackPanel {Width=335};
            var scroll=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            Label(settings,"Actual retained motor",_motor);
            Label(settings,"Actual retained endpoint",_index);
            settings.Children.Add(_cutaway);
            Add(settings,"Inspect actual physical/state/field snapshot",Snapshot);
            Add(settings,"Review actual motor construction / source assumptions",()=>
            {
                var review=new MotorConstructionReview(_run.Document);
                Report(review.Describe(),review.Csv());
            });
            Add(settings,"Select previous actual motor speed reversal",()=>SeekReversal(-1));
            Add(settings,"Select next actual motor speed reversal",()=>SeekReversal(1));
            Add(settings,"Select actual maximum |armature current| endpoint",()=>SeekExtreme(BrushMotorQuantity.ArmatureCurrent,true));
            Add(settings,"Select actual maximum |shaft speed| endpoint",()=>SeekExtreme(BrushMotorQuantity.ShaftSpeed,true));
            Add(settings,"Select actual maximum motor temperature endpoint",()=>SeekExtreme(BrushMotorQuantity.Temperature,false));
            Add(settings,"Review actual independent body fit dimensions",()=>
            {
                var review=new BrushMotorClearance(_run.Document,Motor);
                Report(review.Describe(),review.Csv());
            });
            Add(settings,"Reconstruct selected accepted motor interval",Interval);
            Label(settings,"Actual endpoint-window start s",_start);
            Label(settings,"Actual endpoint-window end s",_end);
            Add(settings,"Summarize actual motor work/shaft/thermal history",History);
            Add(settings,"Reconstruct WHOLE actual motor drive energy/KCL",Ledger);
            Add(settings,"Review actual motor support / local time scales",Support);
            Label(settings,"Explicit near-rest speed band rad/s",_speedBand);
            Label(settings,"Explicit low-torque classification band N*m",_torqueBand);
            Add(settings,"Review actual contiguous operating-mode exposure",Exposure);
            Add(settings,"Review separate coupled/time-scale diagnostics",TimeScales);
            Label(settings,"Separate relative coefficient probe 1e-7..0.01",_relativeProbe);
            Add(settings,"Review separate bounded coefficient sensitivities",Sensitivity);
            Add(settings,"Compare prior SAME-graph smaller/larger step run",Refinement);
            Add(settings,"Review actual named pin/physical incidence",()=>
            {
                var review=new FunctionalWiringReview(_run.Document);
                Report(review.Describe(),review.Csv());
            });
            Label(settings,"Actual trace quantity / independent unit",_quantity);
            Add(settings,"Plot selected actual state/receipt trace",Trace);
            Heading(settings,"Actual bridge topology selection (not inferred)");
            Label(settings,"Actual finite bus source",_bus);
            string[] switchNames={"Upper-left actual switch","Lower-left actual switch","Upper-right actual switch","Lower-right actual switch"};
            for(int i=0;i<4;i++) Label(settings,switchNames[i],_switches[i]);
            Add(settings,"Reconstruct actual four-path gate/recirculation exposure",Bridge);
            Add(settings,"Review actual bus regeneration / source absorption",Regeneration);
            Add(settings,"Open actual general IC / driver electrical inspector…",()=>new PhysicalGeneralIcWindow(_run,_prior) {Owner=this}.ShowDialog());
            Heading(settings,"SEPARATE local motor response, explicit termination");
            Label(settings,"Local frequency Hz",_hertz);
            Label(settings,"Explicit differential source resistance ohm",_resistance);
            string[] phasorNames={"Source peak V real","Source peak V imaginary","Shaft torque N*m real","Shaft torque N*m imaginary","Ambient K real","Ambient K imaginary"};
            for(int i=0;i<6;i++) Label(settings,phasorNames[i],_phasors[i]);
            settings.Children.Add(_thermal);
            Add(settings,"Solve SEPARATE local motor response",Local);
            Label(settings,"Log sweep first Hz",_firstFrequency);
            Label(settings,"Log sweep last Hz",_lastFrequency);
            Label(settings,"Sweep count 2..128",_frequencyCount);
            Add(settings,"Build SEPARATE local sweep report",Sweep);
            Heading(settings,"Independent differential probes, not MAIN perturbation");
            string[] probeNames={"Current probe A","Speed probe rad/s","Angle probe rad","Temperature probe K"};
            for(int i=0;i<4;i++) Label(settings,probeNames[i],_probes[i]);
            Add(settings,"Compare analytic and independent central laws",Derivatives);
            Heading(settings,"SEPARATE hypothetical dynamometer slice");
            Label(settings,"First prescribed speed rad/s",_curveFirst);
            Label(settings,"Last prescribed speed rad/s",_curveLast);
            Label(settings,"Slice count 2..256",_curveCount);
            Label(settings,"Slice finite-source EMF V",_curveSource);
            Label(settings,"Slice shaft-source torque N*m",_curveTorque);
            Add(settings,"Build frozen-temperature torque/speed slice",Characteristic);
            Add(settings,"Export LAST selected report CSV…",Export);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual receipts / distinct analysis limits",Content=_report});
            tabs.Items.Add(new TabItem {Header="Actual motor state / field / power trace",Content=_plot});
            tabs.Items.Add(new TabItem {Header="Actual fixed housing / moving rotor",Content=_view});
            tabs.Items.Add(new TabItem {Header="Actual node incidence / terminal work",Content=_nodes});
            root.Children.Add(tabs);
            _motor.ItemsSource=run.Document.Components.Where(p=>p.Analog?.Motor!=null).Select(p=>p.Id).ToArray();
            _motor.SelectedIndex=0;
            _quantity.ItemsSource=Enum.GetValues<BrushMotorQuantity>();
            _quantity.SelectedItem=BrushMotorQuantity.ShaftSpeed;
            _bus.ItemsSource=run.Document.Components.Where(p=>p.Primitive==AssemblyPrimitive.VoltageDriver).Select(p=>p.Id).ToArray();
            _bus.SelectedItem=run.Document.Components.Any(p=>p.Id=="bus-source")?"bus-source":null;
            var switches=run.Document.Components.Where(p=>p.Analog?.GeneralIc?.Function==GeneralIcFunction.FloatingPowerSwitch).Select(p=>p.Id).ToArray();
            string[] defaults={"upper-left","lower-left","upper-right","lower-right"};
            for(int i=0;i<4;i++)
            {
                _switches[i].ItemsSource=switches;
                _switches[i].SelectedItem=switches.Contains(defaults[i])?defaults[i]:null;
            }
            _end.Text=N(run.Samples.Last().Seconds);
            _index.Maximum=run.Samples.Count-1;
            _index.Value=_index.Maximum;
            _index.ValueChanged+=(s,e)=>Safe(Preview);
            _motor.SelectionChanged+=(s,e)=>Safe(Preview);
            _cutaway.Checked+=(s,e)=>Safe(Preview);
            _cutaway.Unchecked+=(s,e)=>Safe(Preview);
            _plot.EndpointSelected+=index=>_index.Value=index;
            Preview();
            Snapshot();
        }
        private static ComboBox Combo() => new ComboBox {Margin=new Thickness(4)};
        private static TextBox Input(string text) => new TextBox {Text=text,Margin=new Thickness(4)};
        private static TextBox Editor() => new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static string Selected(ComboBox box) => box.SelectedItem as string??throw new ArgumentException("Select an actual retained component identity.");
        private string Motor => Selected(_motor);
        private int Index => (int)_index.Value;
        private static double Number(TextBox field)
        {
            if(!double.TryParse(field.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture numeric input required.");
            return value;
        }
        private static int Count(TextBox field,int minimum,int maximum)
        {
            double value=Number(field);
            if(value!=Math.Truncate(value)||value<minimum||value>maximum) throw new ArgumentException("Integral bounded analysis count required.");
            return (int)value;
        }
        private static void Label(Panel parent,string text,UIElement field)
        {
            parent.Children.Add(new TextBlock {Text=text,Margin=new Thickness(4,8,4,2),TextWrapping=TextWrapping.Wrap});
            parent.Children.Add(field);
        }
        private static void Heading(Panel parent,string text)
        {
            parent.Children.Add(new TextBlock {Text=text,FontWeight=FontWeights.SemiBold,Margin=new Thickness(4,14,4,4),TextWrapping=TextWrapping.Wrap});
        }
        private void Add(Panel parent,string title,Action action)
        {
            var button=new Button {Content=title,Margin=new Thickness(4),Padding=new Thickness(3)};
            button.Click+=(s,e)=>Safe(action);
            parent.Children.Add(button);
        }
        private void Safe(Action action)
        {
            try {action();}
            catch(Exception error) {_status.Text=error.Message;}
        }
        private void Report(string text,string csv)
        {
            _report.Text=text;
            _csv=csv;
            _status.Text="Selected report uses actual retained evidence or an explicitly SEPARATE analysis. No regression/manufacturer qualification verdict is implied.";
        }
        private void Preview()
        {
            var sample=_run.Samples[Index];
            var part=_run.Document.Components.Single(p=>p.Id==Motor);
            _view.SetAssembly(BrushMotorVisual.Create(part,_run,sample,_cutaway.IsChecked==true),part.Span*1.5,
                "Actual endpoint "+N(sample.Seconds)+" s; rotating only rotor/commutator/shaft/attached load. Fixed housing/magnets/brushes/terminals do not rotate. No wall-clock animation or hidden speed multiplier.");
            _nodes.Set(_run,Index);
            _status.Text="Retained endpoint #"+Index+" at "+N(sample.Seconds)+" s; interval receipt "+sample.HasIntervalReceipt+"; run complete "+_run.IsComplete;
        }
        private void SeekExtreme(BrushMotorQuantity quantity,bool absolute)
        {
            var trace=new BrushMotorTrace(_run,Motor,quantity);
            var chosen=trace.Points[0];
            double best=absolute?Math.Abs(chosen.Value):chosen.Value;
            foreach(var point in trace.Points)
            {
                double value=absolute?Math.Abs(point.Value):point.Value;
                if(value>best)
                {
                    chosen=point;
                    best=value;
                }
            }
            _index.Value=chosen.SampleIndex;
            Snapshot();
            _status.Text="Selected actual endpoint extremum; ties choose first retained sample, including explicit initialization. No between-step extremum is inferred.";
        }
        private void SeekReversal(int direction)
        {
            var trace=new BrushMotorTrace(_run,Motor,BrushMotorQuantity.ShaftSpeed);
            int index=Index;
            while(index+direction>=1&&index+direction<_run.Samples.Count)
            {
                index+=direction;
                double a=trace.Points[index-1].Value,b=trace.Points[index].Value;
                if(a*b<0||a!=0&&b==0)
                {
                    _index.Value=index;
                    Snapshot();
                    _status.Text="Selected actual bracket endpoint for represented speed sign change/arrival at exact zero, not an interpolated crossing time or contact impact.";
                    return;
                }
            }
            throw new ArgumentException("No further represented motor speed sign-change bracket in selected direction. Hidden crossings are not invented.");
        }
        private void Snapshot()
        {
            var review=new BrushMotorSnapshot(_run,Motor,Index);
            Report(review.Describe(),review.Csv());
        }
        private void Interval()
        {
            var review=new BrushMotorInterval(_run,Motor,Index);
            Report(review.Describe(),new BrushMotorHistory(_run,Motor,Math.Max(0,Index-1),Index).Csv());
        }
        private (int first,int last) Window()
        {
            int Endpoint(double seconds)
            {
                double tolerance=Math.Max(1e-15,_run.Samples.Last().Seconds*1e-12);
                for(int i=0;i<_run.Samples.Count;i++)
                    if(Math.Abs(_run.Samples[i].Seconds-seconds)<=tolerance) return i;
                throw new ArgumentException("Work windows require actual retained endpoint times; no interpolated work boundary.");
            }
            int first=Endpoint(Number(_start)),last=Endpoint(Number(_end));
            if(last<=first) throw new ArgumentException("Increasing nonempty actual endpoint window required.");
            return (first,last);
        }
        private void History()
        {
            var w=Window();
            var review=new BrushMotorHistory(_run,Motor,w.first,w.last);
            Report(review.Describe(),review.Csv());
        }
        private void Ledger()
        {
            var w=Window();
            var review=new MotorDriveLedger(_run,w.first,w.last);
            Report(review.Describe(),review.Csv());
        }
        private void Support()
        {
            var review=new BrushMotorSupportReview(_run,Motor);
            Report(review.Describe(),review.Csv());
        }
        private void Exposure()
        {
            var review=new BrushMotorExposure(_run,Motor,Number(_speedBand),Number(_torqueBand));
            Report(review.Describe(),review.Csv());
        }
        private void TimeScales()
        {
            var review=new BrushMotorTimeScales(_run,Motor,Number(_resistance));
            Report(review.Describe(),review.Csv());
        }
        private void Sensitivity()
        {
            var review=new BrushMotorSensitivity(_run,Motor,Index,Number(_relativeProbe));
            Report(review.Describe(),review.Csv());
        }
        private void Trace()
        {
            if(_quantity.SelectedItem is not BrushMotorQuantity quantity) throw new ArgumentException("Choose an actual motor trace quantity.");
            var w=Window();
            var trace=new BrushMotorTrace(_run,Motor,quantity,w.first,w.last);
            _plot.Set(trace);
            Report(trace.Describe(),trace.Csv());
        }
        private void Bridge()
        {
            var review=new MotorBridgeReview(_run,Motor,Selected(_bus),Selected(_switches[0]),Selected(_switches[1]),Selected(_switches[2]),Selected(_switches[3]));
            Report(review.Describe(),review.Csv());
        }
        private void Regeneration()
        {
            var w=Window();
            var review=new MotorRegenerationReview(_run,Motor,Selected(_bus),w.first,w.last);
            Report(review.Describe(),review.Csv());
        }
        private void Refinement()
        {
            if(_prior==null) throw new ArgumentException("No prior retained trajectory. Use the existing owner-authorized half-step action in the physical workbench; this inspector does not generate a run.");
            var coarse=_prior.MaximumStep>_run.MaximumStep?_prior:_run;
            var fine=ReferenceEquals(coarse,_prior)?_run:_prior;
            var review=new BrushMotorRefinementReview(coarse,fine,Motor);
            Report(review.Describe(),review.Csv());
        }
        private Complex Phasor(int pair) => new Complex(Number(_phasors[pair*2]),Number(_phasors[pair*2+1]));
        private void Local()
        {
            var review=new BrushMotorLocalResponse(_run,Motor,Index,Number(_hertz),Number(_resistance),Phasor(0),Phasor(1),Phasor(2),_thermal.IsChecked==true);
            Report(review.Describe(),"quantity,real,imaginary\ncurrent_A,"+N(review.Current.Real)+","+N(review.Current.Imaginary)+"\nspeed_rad_s,"+N(review.Speed.Real)+","+N(review.Speed.Imaginary)+"\nangle_rad,"+N(review.Angle.Real)+","+N(review.Angle.Imaginary)+"\nkelvin,"+N(review.Kelvin.Real)+","+N(review.Kelvin.Imaginary)+"\n");
        }
        private void Sweep()
        {
            var review=new BrushMotorFrequencySweep(_run,Motor,Index,Number(_firstFrequency),Number(_lastFrequency),Count(_frequencyCount,2,128),Number(_resistance),Phasor(0),Phasor(1),Phasor(2),_thermal.IsChecked==true);
            Report("SEPARATE local motor sweep. Same explicit termination/phasors and frozen endpoint; no automatic bridge reduction or PWM-loop inference.\n\n"+review.Points[0].Describe()+"\nLAST FREQUENCY\n"+review.Points.Last().Describe(),review.Csv());
        }
        private void Derivatives()
        {
            var review=new BrushMotorDifferentialReview(_run,Motor,Index,Number(_probes[0]),Number(_probes[1]),Number(_probes[2]),Number(_probes[3]));
            Report(review.Describe(),review.Csv());
        }
        private void Characteristic()
        {
            var part=_run.Document.Components.Single(p=>p.Id==Motor);
            var state=new BrushMotorSnapshot(_run,Motor,Index);
            var review=new BrushMotorCharacteristic(part.Analog.Motor.Model,Number(_curveFirst),Number(_curveLast),Count(_curveCount,2,256),state.Kelvin,state.UnwrappedAngle,Number(_curveSource),Number(_resistance),Number(_curveTorque));
            Report(review.Describe(),review.Csv());
        }
        private void Export()
        {
            if(string.IsNullOrWhiteSpace(_csv)) throw new ArgumentException("Create a selected report before CSV export.");
            var dialog=new SaveFileDialog {FileName="motor-selected-report.csv",Filter="Last selected actual or separate analysis|*.csv"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,_csv);
        }
    }
}
