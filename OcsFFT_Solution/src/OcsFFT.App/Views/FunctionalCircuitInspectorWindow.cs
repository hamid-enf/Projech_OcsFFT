using System;
using System.Globalization;
using System.IO;
using System.Linq;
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
    internal sealed class FunctionalCircuitInspectorWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly ComboBox _input=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _output=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _reference=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _unit=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _adc=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _dac=new ComboBox {Margin=new Thickness(4)};
        private readonly TextBox _start=Input("0");
        private readonly TextBox _end=Input("0");
        private readonly TextBox _frequency=Input("1000");
        private readonly TextBox _harmonics=Input("8");
        private readonly TextBox _low=Input("1.5");
        private readonly TextBox _high=Input("3.5");
        private readonly CheckBox _initialHigh=new CheckBox {Content="Explicit initial pulse state HIGH",Margin=new Thickness(4)};
        private readonly Slider _index=new Slider {Minimum=0,IsSnapToTickEnabled=true,TickFrequency=1,Margin=new Thickness(4)};
        private readonly CheckBox _cutaway=new CheckBox {Content="Explanatory physical cutaway",IsChecked=false,Margin=new Thickness(4)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private readonly ComponentAssemblyViewport _preview=new ComponentAssemblyViewport();
        private readonly PowerStageNodePanel _nodes=new PowerStageNodePanel();
        private readonly FunctionalSignalPlot _plot=new FunctionalSignalPlot();
        private string _export;
        public FunctionalCircuitInspectorWindow(PhysicalAssemblyRun run)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            if(run.Samples.Count<2) throw new ArgumentException("Actual accepted trajectory required; candidate names and initialization alone are not a result.");
            Title="Actual functional circuits / feedback / conversion / signal and physical receipts";
            Width=1300;
            Height=850;
            MinWidth=940;
            MinHeight=560;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(6)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var controls=new StackPanel {Width=310};
            var scroll=new ScrollViewer {Content=controls,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            Label(controls,"Input signal node",_input);
            Label(controls,"Output signal node",_output);
            Label(controls,"Differential reference node",_reference);
            Label(controls,"Window start s",_start);
            Label(controls,"Window end s",_end);
            Label(controls,"Analysis fundamental Hz",_frequency);
            Label(controls,"Retained harmonics 1..32",_harmonics);
            Add(controls,"Measure actual selected signal pair",Measure);
            Add(controls,"Reconstruct actual R/C/source/unit receipts",Receipts);
            Add(controls,"Review actual installed support envelopes",()=>
            {
                var window=Window();
                var review=new FunctionalCircuitSupportReview(_run,window.first,window.last);
                SetReport(review.Describe(),review.Csv());
            });
            Label(controls,"Pulse low threshold V",_low);
            Label(controls,"Pulse high threshold V",_high);
            controls.Children.Add(_initialHigh);
            Add(controls,"Bracket actual output pulses / dwell",Pulses);
            Add(controls,"Review actual independent unit thermal paths",()=>
            {
                var window=Window();
                var review=new FunctionalThermalReview(_run,window.first,window.last);
                SetReport(review.Describe(),review.Csv());
            });
            Add(controls,"Review actual named pin incidence / geometry",()=>
            {
                var review=new FunctionalWiringReview(_run.Document);
                SetReport(review.Describe(),review.Csv());
            });
            Add(controls,"Review actual programmed source boundaries",()=>
            {
                var review=new PowerStageSourceTimelineReview(_run);
                SetReport(review.Describe(),review.Csv());
            });
            Label(controls,"Actual analog unit",_unit);
            controls.Children.Add(_cutaway);
            Label(controls,"Actual retained endpoint",_index);
            Add(controls,"Review selected accepted general-IC interval",GeneralInterval);
            Add(controls,"Reconstruct actual timer/comparator decisions",Decisions);
            Add(controls,"Open full general IC electrical inspector…",()=>new PhysicalGeneralIcWindow(_run) {Owner=this}.ShowDialog());
            Add(controls,"Open actual signed linear pass inspector…",()=>new PhysicalLinearPassWindow(_run) {Owner=this}.ShowDialog());
            Label(controls,"Actual ADC component",_adc);
            Label(controls,"Actual DAC component",_dac);
            Add(controls,"Reconstruct actual ADC-to-DAC bit-node link",Conversion);
            Add(controls,"Export last selected report CSV…",Export);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual measurements / limits",Content=_report});
            tabs.Items.Add(new TabItem {Header="Actual differential signal pair",Content=_plot});
            tabs.Items.Add(new TabItem {Header="Actual physical bodies / terminals",Content=_preview});
            tabs.Items.Add(new TabItem {Header="Actual node incidence / voltage / terminal work",Content=_nodes});
            root.Children.Add(tabs);
            var nodeNames=run.Document.Nodes.Select(n=>n.Id).ToArray();
            _input.ItemsSource=nodeNames;
            _output.ItemsSource=nodeNames;
            _reference.ItemsSource=nodeNames;
            _input.SelectedItem=nodeNames.Contains("signal")?"signal":nodeNames.First(n=>n!="0");
            _output.SelectedItem=nodeNames.Contains("output")?"output":nodeNames.First(n=>n!="0");
            _reference.SelectedItem="0";
            _unit.ItemsSource=run.Document.Components.Where(p=>p.Analog!=null).Select(p=>p.Id).ToArray();
            _unit.SelectedIndex=0;
            _adc.ItemsSource=run.Document.Components.Where(p=>p.Analog?.GeneralIc?.Function==GeneralIcFunction.ParallelAdc8).Select(p=>p.Id).ToArray();
            _dac.ItemsSource=run.Document.Components.Where(p=>p.Analog?.GeneralIc?.Function==GeneralIcFunction.ParallelDac8).Select(p=>p.Id).ToArray();
            _adc.SelectedIndex=0;
            _dac.SelectedIndex=0;
            _end.Text=N(run.Samples.Last().Seconds);
            _index.Maximum=run.Samples.Count-1;
            _index.Value=_index.Maximum;
            _index.ValueChanged+=(s,e)=>Safe(Preview);
            _unit.SelectionChanged+=(s,e)=>Safe(Preview);
            _cutaway.Checked+=(s,e)=>Safe(Preview);
            _cutaway.Unchecked+=(s,e)=>Safe(Preview);
            Preview();
            _report.Text="Select actual differential nodes and an explicit analysis frequency. No nominal source period or hidden expected output is inferred from arbitrary imported graph identity. All results refer only to the retained run. This window never starts a solve.";
        }
        private static TextBox Input(string text) => new TextBox {Text=text,Margin=new Thickness(4)};
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static double Number(TextBox field)
        {
            if(!double.TryParse(field.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                throw new ArgumentException("Finite invariant-culture numeric measurement input required.");
            return value;
        }
        private static string Selected(ComboBox field) => field.SelectedItem as string??throw new ArgumentException("Choose an actual retained graph identity.");
        private static void Label(Panel parent,string text,UIElement input)
        {
            parent.Children.Add(new TextBlock {Text=text,Margin=new Thickness(4,8,4,2)});
            parent.Children.Add(input);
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
        private void SetReport(string report,string csv)
        {
            _report.Text=report;
            _export=csv;
            _status.Text="Report reconstructed from actual accepted trajectory; not manufacturer qualification or an executed regression verdict.";
        }
        private void Measure()
        {
            double count=Number(_harmonics);
            if(count!=Math.Truncate(count)||count<1||count>32) throw new ArgumentException("Integral retained harmonic count 1..32 required.");
            var review=new FunctionalTransferReview(_run,Selected(_input),Selected(_output),Selected(_reference),Number(_start),Number(_end),Number(_frequency),(int)count);
            _plot.Set(review.Input,review.Output);
            SetReport(review.Describe(),review.Output.Csv());
        }
        private (int first,int last) Window()
        {
            double start=Number(_start),end=Number(_end);
            int First(double seconds)
            {
                double tolerance=Math.Max(1e-15,_run.Samples.Last().Seconds*1e-12);
                for(int i=0;i<_run.Samples.Count;i++)
                    if(Math.Abs(_run.Samples[i].Seconds-seconds)<=tolerance) return i;
                throw new ArgumentException("Receipt windows require actual retained endpoint times. Use selected endpoint time from physical status; clipped arbitrary signal windows are supported only by Measure.");
            }
            int first=First(start),last=First(end);
            if(last<=first) throw new ArgumentException("Nonempty increasing accepted endpoint window required.");
            return (first,last);
        }
        private void Receipts()
        {
            var window=Window();
            var review=new FunctionalCircuitReceipts(_run,window.first,window.last);
            SetReport(review.Describe(),review.Csv());
        }
        private void Pulses()
        {
            var window=Window();
            var review=new FunctionalPulseReview(_run,Selected(_output),Selected(_reference),window.first,window.last,Number(_low),Number(_high),_initialHigh.IsChecked==true);
            SetReport(review.Describe(),review.Csv());
        }
        private void GeneralInterval()
        {
            int index=(int)_index.Value;
            if(index<1) throw new ArgumentException("Initialization has no current/work receipt.");
            var review=new GeneralIcInterval(_run,Selected(_unit),index);
            SetReport(review.Describe(),new GeneralIcHistory(_run,Selected(_unit)).Csv());
        }
        private void Decisions()
        {
            var review=new GeneralIcAnalogDecisionReview(_run,Selected(_unit));
            SetReport(review.Describe(),review.Csv());
        }
        private void Conversion()
        {
            var review=new FunctionalConversionLinkReview(_run,Selected(_adc),Selected(_dac));
            SetReport(review.Describe(),review.Csv());
        }
        private void Preview()
        {
            int index=(int)_index.Value;
            var sample=_run.Samples[index];
            var model=PhysicalAssemblyVisual.Create(_run.Document,_run,sample,_cutaway.IsChecked==true,_unit.SelectedItem as string);
            _preview.SetAssembly(model,PhysicalAssemblyVisual.Span(_run.Document),"Actual retained endpoint "+N(sample.Seconds)+" s. Bodies remain fixed; only modeled state indications change. Named macro pins are not manufacturer package numbers. Power coloring is not thermal imagery.");
            _nodes.Set(_run,index);
            _status.Text="Endpoint "+index+" at "+N(sample.Seconds)+" s; interval receipt = "+sample.HasIntervalReceipt+"; captured run complete = "+_run.IsComplete;
        }
        private void Export()
        {
            if(string.IsNullOrEmpty(_export)) throw new ArgumentException("Create a selected report before exporting; no stale guessed CSV.");
            var dialog=new SaveFileDialog {FileName="functional-selected-report.csv",Filter="Actual selected report|*.csv"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,_export);
        }
    }
}
