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
    internal sealed class ChargePumpInspectorWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly PhysicalAssemblyRun _prior;
        private readonly ComboBox _pump=Combo();
        private readonly ComboBox _quantity=Combo();
        private readonly ComboBox[] _branches={Combo(),Combo(),Combo(),Combo(),Combo()};
        private readonly ComboBox _source=Combo();
        private readonly TextBox _start=Input("0");
        private readonly TextBox _end=Input("0");
        private readonly TextBox _threshold=Input("-2");
        private readonly TextBox _frequency=Input("100");
        private readonly TextBox _real=Input("1");
        private readonly TextBox _imaginary=Input("0");
        private readonly TextBox _probeVolts=Input("0.0001");
        private readonly TextBox _probeKelvin=Input("0.001");
        private readonly Slider _endpoint=new Slider {Minimum=0,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(4)};
        private readonly CheckBox _cutaway=new CheckBox {Content="Actual fixed package / phase path cutaway",IsChecked=false,Margin=new Thickness(4)};
        private readonly CheckBox _thermal=new CheckBox {Content="SEPARATE local thermal feedback",IsChecked=true,Margin=new Thickness(4)};
        private readonly TextBox _report=Editor();
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        private readonly ComponentAssemblyViewport _view=new ComponentAssemblyViewport();
        private readonly ChargePumpTracePlot _plot=new ChargePumpTracePlot();
        private readonly PowerStageNodePanel _nodes=new PowerStageNodePanel();
        private string _csv;
        public ChargePumpInspectorWindow(PhysicalAssemblyRun run,PhysicalAssemblyRun prior=null)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            _prior=prior;
            if(run.Samples.Count<2||!run.Document.Components.Any(p=>p.Analog?.ChargePump!=null)) throw new ArgumentException("Actual accepted independent autonomous pump trajectory required.");
            Title="Actual autonomous pump / external flying charge / phase / startup / thermal";
            Width=1350;
            Height=870;
            MinWidth=980;
            MinHeight=580;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(6)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var controls=new StackPanel {Width=340};
            var scroll=new ScrollViewer {Content=controls,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            Label(controls,"Actual retained autonomous pump",_pump);
            Label(controls,"Actual endpoint, including explicit initial state",_endpoint);
            controls.Children.Add(_cutaway);
            Add(controls,"Inspect actual snapshot / pins / phase",Snapshot);
            Add(controls,"Review actual fixed package endpoint geometry",()=>
            {
                var review=new ChargePumpPackageReview(_run.Document,Pump);
                Report(review.Describe(),review.Csv());
            });
            Add(controls,"Reconstruct actual accepted IC interval",Interval);
            Add(controls,"Inspect actual UVLO/EN/startup/thermal events",Events);
            Label(controls,"Signed output measurement threshold V, NOT a target",_threshold);
            Add(controls,"Measure actual startup threshold arrival bracket",()=>
            {
                var review=new ChargePumpStartupReview(_run,Pump,Number(_threshold));
                Report(review.Describe(),review.Csv());
            });
            Add(controls,"Review actual declared clock/nonoverlap boundaries",()=>
            {
                var review=new ChargePumpClockReview(_run,Pump);
                Report(review.Describe(),review.Csv());
            });
            Add(controls,"Review actual independent pump network construction",()=>
            {
                var review=new ChargePumpNetworkReview(_run.Document);
                Report(review.Describe(),review.Csv());
            });
            Label(controls,"Actual work window start s",_start);
            Label(controls,"Actual work window end s",_end);
            Add(controls,"Reconstruct actual IC work history",History);
            Add(controls,"Review actual all-pin charge/work and floating return",()=>
            {
                var w=Window();
                var review=new ChargePumpPortReview(_run,Pump,w.first,w.last);
                Report(review.Describe(),review.Csv());
            });
            Add(controls,"Review actual shared-energy pump network trajectory",()=>
            {
                var w=Window();
                var review=new ChargePumpNetworkHistory(_run,w.first,w.last);
                Report(review.Describe(),review.Csv());
            });
            Add(controls,"Reconstruct WHOLE actual network work/KCL",Ledger);
            Add(controls,"Review accepted actual law support",Support);
            Add(controls,"Review actual oscillator cycles / state drift",Cycles);
            Add(controls,"Compare prior actual SAME-graph step refinement",Refinement);
            Label(controls,"Actual retained trace quantity",_quantity);
            Add(controls,"Plot actual retained quantity / export trace",Trace);
            Add(controls,"Select next actual interval phase transition",NextPhase);
            Add(controls,"Set actual work window to containing complete cycle",()=>SelectCycle(0));
            Add(controls,"Set actual work window to next complete cycle",()=>SelectCycle(1));
            Add(controls,"Set actual work window to previous complete cycle",()=>SelectCycle(-1));
            Add(controls,"Select actual peak junction temperature",PeakTemperature);
            Heading(controls,"Explicit independent field/ESR/load identities");
            string[] labels={"Flying capacitor P/N","Flying series resistor P/N","Output capacitor P/N","Output series resistor P/N","Output load resistor P/N"};
            for(int i=0;i<5;i++) Label(controls,labels[i],_branches[i]);
            Add(controls,"Reconstruct actual external charge/field/ESR transfer",Transfer);
            Heading(controls,"Independent frozen local response, NOT averaged pump gain");
            Label(controls,"Explicit perturbed finite source",_source);
            Label(controls,"Local frequency Hz",_frequency);
            Label(controls,"Selected source peak phasor real V",_real);
            Label(controls,"Selected source peak phasor imaginary V",_imaginary);
            controls.Children.Add(_thermal);
            Add(controls,"Solve SEPARATE actual network frozen-phase response",Local);
            Label(controls,"Independent path voltage derivative probe V",_probeVolts);
            Label(controls,"Independent path temperature probe K",_probeKelvin);
            Add(controls,"Review independent path differential laws",Differentials);
            Add(controls,"Export LAST selected report CSV…",Export);
            controls.Children.Add(new TextBlock {
                Text="No solve is launched for MAIN here. Local frequency response is an explicitly separate infinitesimal frozen-phase calculation on retained coefficients, not oscillator sidebands, averaged charge-pump output impedance, startup prediction or closed-loop stability. Recipe nominal -VIN/2VIN is never substituted for actual voltage. Manufacturer profile and commercial numbered pinout remain Unknown.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)
            });
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual selected evidence / explicit analysis limits",Content=_report});
            tabs.Items.Add(new TabItem {Header="Actual accepted phase / voltage / current / heat trace",Content=_plot});
            tabs.Items.Add(new TabItem {Header="Actual fixed body / accepted path phase",Content=_view});
            tabs.Items.Add(new TabItem {Header="Actual graph nodes / terminal incidence",Content=_nodes});
            root.Children.Add(tabs);
            _pump.ItemsSource=run.Document.Components.Where(p=>p.Analog?.ChargePump!=null).Select(p=>p.Id).ToArray();
            _pump.SelectedIndex=0;
            _quantity.ItemsSource=Enum.GetValues<PumpTraceQuantity>();
            _quantity.SelectedItem=PumpTraceQuantity.OutputVolts;
            string[] defaults={"flying-capacitor","flying-esr","output-reservoir","output-esr","load"};
            for(int i=0;i<5;i++)
            {
                var kind=i==0||i==2?AssemblyPrimitive.Capacitor:AssemblyPrimitive.Resistor;
                var choices=run.Document.Components.Where(p=>p.Primitive==kind).Select(p=>p.Id).ToArray();
                _branches[i].ItemsSource=choices;
                _branches[i].SelectedItem=choices.Contains(defaults[i])?defaults[i]:null;
            }
            var sources=run.Document.Components.Where(p=>p.Primitive==AssemblyPrimitive.VoltageDriver).Select(p=>p.Id).ToArray();
            _source.ItemsSource=sources;
            _source.SelectedItem=sources.Contains("supply")?"supply":sources.FirstOrDefault();
            _end.Text=N(run.Samples.Last().Seconds);
            _endpoint.Maximum=run.Samples.Count-1;
            _endpoint.Value=_endpoint.Maximum;
            _endpoint.ValueChanged+=(s,e)=>Safe(Preview);
            _pump.SelectionChanged+=(s,e)=>Safe(Preview);
            _cutaway.Checked+=(s,e)=>Safe(Preview);
            _cutaway.Unchecked+=(s,e)=>Safe(Preview);
            _plot.EndpointSelected+=index=>_endpoint.Value=index;
            Preview();
            Snapshot();
        }
        private static ComboBox Combo() => new ComboBox {Margin=new Thickness(4)};
        private static TextBox Input(string text) => new TextBox {Text=text,Margin=new Thickness(4)};
        private static TextBox Editor() => new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static string Selected(ComboBox combo) => combo.SelectedItem as string??throw new ArgumentException("Select actual retained component identity.");
        private string Pump => Selected(_pump);
        private int Index => (int)_endpoint.Value;
        private static double Number(TextBox field)
        {
            if(!double.TryParse(field.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture numerical input required.");
            return value;
        }
        private static void Label(Panel parent,string text,UIElement field)
        {
            parent.Children.Add(new TextBlock {Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,9,4,2)});
            parent.Children.Add(field);
        }
        private static void Heading(Panel parent,string text)
        {
            parent.Children.Add(new TextBlock {Text=text,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,14,4,3)});
        }
        private void Add(Panel parent,string text,Action action)
        {
            var button=new Button {Content=text,Margin=new Thickness(4),Padding=new Thickness(3)};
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
            _status.Text="Selected actual retained evidence or explicitly SEPARATE analysis; no executable regression/manufacturer/hardware qualification is implied.";
        }
        private (int first,int last) Window()
        {
            int Endpoint(double seconds)
            {
                double tolerance=Math.Max(1e-15,_run.Samples.Last().Seconds*1e-12);
                for(int index=0;index<_run.Samples.Count;index++)
                    if(Math.Abs(_run.Samples[index].Seconds-seconds)<=tolerance) return index;
                throw new ArgumentException("Work windows require actual accepted endpoint times; interpolated charge/work is not fabricated.");
            }
            int first=Endpoint(Number(_start)),last=Endpoint(Number(_end));
            if(last<=first) throw new ArgumentException("Increasing nonempty actual endpoint window required.");
            return (first,last);
        }
        private void Preview()
        {
            var part=_run.Document.Components.Single(p=>p.Id==Pump);
            var point=_run.Samples[Index];
            _view.SetAssembly(ChargePumpVisual.Create(part,_run,point,_cutaway.IsChecked==true),part.Span*1.5,
                "Actual accepted phase paths are highlighted without moving fixed package/leads. Explanatory internal die/path layout is not manufacturer CAD, carrier animation or calibrated electric-field imagery. Initialization has no energized interval phase receipt.");
            _nodes.Set(_run,Index);
            _status.Text="Actual endpoint #"+Index+" at "+N(point.Seconds)+" s; interval receipt "+point.HasIntervalReceipt+"; retained run complete "+_run.IsComplete;
        }
        private void Snapshot()
        {
            var review=new ChargePumpSnapshot(_run,Pump,Index);
            Report(review.Describe(),review.Csv());
        }
        private void Interval()
        {
            var review=new ChargePumpInterval(_run,Pump,Index);
            Report(review.Describe(),review.Csv());
        }
        private void History()
        {
            var w=Window();
            var review=new ChargePumpHistory(_run,Pump,w.first,w.last);
            Report(review.Describe(),review.Csv());
        }
        private void Ledger()
        {
            var w=Window();
            var review=new MotorDriveLedger(_run,w.first,w.last);
            Report("Actual network ledger includes pump internal field/thermal receipt and every supported external component; unrelated unsupported laws refuse rather than being assigned guessed work.\n\n"+review.Describe(),review.Csv());
        }
        private void Support()
        {
            var review=new ChargePumpSupportReview(_run,Pump);
            Report(review.Describe(),review.Csv());
        }
        private void Cycles()
        {
            var review=new ChargePumpCycleReview(_run,Pump);
            Report(review.Describe(),review.Csv());
        }
        private void Events()
        {
            var review=new ChargePumpEventReview(_run,Pump);
            Report(review.Describe(),review.Csv());
        }
        private void Transfer()
        {
            var w=Window();
            var selected=new ChargePumpSelection(_run,Pump,Selected(_branches[0]),Selected(_branches[1]),Selected(_branches[2]),Selected(_branches[3]),Selected(_branches[4]),w.first,w.last);
            var review=new ChargePumpTransferReview(_run,selected);
            Report(review.Describe(),review.Csv());
        }
        private void Trace()
        {
            if(_quantity.SelectedItem is not PumpTraceQuantity quantity) throw new ArgumentException("Actual pump trace quantity required.");
            var w=Window();
            var review=new ChargePumpTrace(_run,Pump,quantity,w.first,w.last);
            _plot.Set(review);
            Report(review.Describe(),review.Csv());
        }
        private void NextPhase()
        {
            int first=Math.Max(1,Index);
            var phase=new ChargePumpInterval(_run,Pump,first).Phase;
            for(int index=first+1;index<_run.Samples.Count;index++)
                if(new ChargePumpInterval(_run,Pump,index).Phase!=phase)
                {
                    _endpoint.Value=index;
                    Snapshot();
                    return;
                }
            throw new ArgumentException("No later represented interval-used pump phase change; hidden transitions are not inferred.");
        }
        private void SelectCycle(int direction)
        {
            var review=new ChargePumpCycleReview(_run,Pump);
            var complete=review.Cycles.Where(p=>p.CompleteOscillatorCycle).ToArray();
            if(complete.Length==0) throw new ArgumentException("No complete actual oscillator cycle retained; a partial one is not promoted to a complete work window.");
            int selected=-1;
            if(direction==0)
            {
                for(int index=0;index<complete.Length;index++)
                    if(Index>=complete[index].StartIndex&&Index<=complete[index].EndIndex)
                    {
                        selected=index;
                        break;
                    }
            }
            else if(direction>0)
            {
                for(int index=0;index<complete.Length;index++)
                    if(complete[index].StartIndex>Index)
                    {
                        selected=index;
                        break;
                    }
            }
            else
            {
                for(int index=complete.Length-1;index>=0;index--)
                    if(complete[index].EndIndex<Index)
                    {
                        selected=index;
                        break;
                    }
            }
            if(selected<0) throw new ArgumentException("No complete actual cycle in selected position/direction. Hidden intervals are not fabricated.");
            var cycle=complete[selected];
            _start.Text=N(cycle.Start);
            _end.Text=N(cycle.End);
            _endpoint.Value=cycle.EndIndex;
            History();
            _status.Text="Actual work window now uses exact retained complete-cycle endpoints, preserving autonomous origin and restart identity.";
        }
        private void PeakTemperature()
        {
            var trace=new ChargePumpTrace(_run,Pump,PumpTraceQuantity.JunctionKelvin);
            _endpoint.Value=trace.Points.OrderByDescending(p=>p.Value).ThenBy(p=>p.Index).First().Index;
            Snapshot();
        }
        private void Refinement()
        {
            if(_prior==null) throw new ArgumentException("No prior owner-authorized actual retained refinement trajectory. This inspector never launches MAIN.");
            var coarse=_prior.MaximumStep>_run.MaximumStep?_prior:_run;
            var fine=ReferenceEquals(coarse,_prior)?_run:_prior;
            var review=new ChargePumpRefinementReview(coarse,fine,Pump);
            Report(review.Describe(),review.Csv());
        }
        private void Local()
        {
            var sources=_run.Document.Components.Where(p=>p.Primitive==AssemblyPrimitive.VoltageDriver).ToDictionary(p=>p.Id,p=>Complex.Zero,StringComparer.Ordinal);
            sources[Selected(_source)]=new Complex(Number(_real),Number(_imaginary));
            var ambient=_run.Document.Components.Where(p=>p.Analog?.ChargePump!=null||p.Analog?.GeneralIc!=null).ToDictionary(p=>p.Id,p=>Complex.Zero,StringComparer.Ordinal);
            var review=new PowerStageFrozenResponse(_run,Index,Number(_frequency),sources,ambient,_thermal.IsChecked==true);
            Report(review.Describe(),review.Csv());
        }
        private void Differentials()
        {
            var review=new ChargePumpDifferentialReview(_run,Pump,Index,Number(_probeVolts),Number(_probeKelvin));
            Report(review.Describe(),review.Csv());
        }
        private void Export()
        {
            if(string.IsNullOrWhiteSpace(_csv)) throw new ArgumentException("Select an actual or explicitly separate report before CSV export.");
            var dialog=new SaveFileDialog {FileName="autonomous-pump-selected-report.csv",Filter="Last selected report CSV|*.csv"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,_csv);
        }
    }
}
