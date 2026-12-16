using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class DifferentialBusInspectorWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly ComboBox _part=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _quantity=new ComboBox {Margin=new Thickness(4),ItemsSource=Enum.GetValues<DifferentialLinkQuantity>(),SelectedIndex=0};
        private readonly Slider _endpoint=new Slider {Minimum=0,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(4)};
        private readonly CheckBox _cutaway=new CheckBox {Content="Independent fixed package cutaway",IsChecked=false,Margin=new Thickness(4)};
        private readonly TextBox _first=new TextBox {Text="0",Margin=new Thickness(4)};
        private readonly TextBox _last=new TextBox {Margin=new Thickness(4)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.NoWrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(4)};
        private readonly TextBlock _status=new TextBlock {Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap};
        private readonly ComponentAssemblyViewport _view=new ComponentAssemblyViewport();
        private readonly DifferentialLinkTracePlot _plot=new DifferentialLinkTracePlot();
        private string _csv;
        public DifferentialBusInspectorWindow(PhysicalAssemblyRun run,PhysicalAssemblyRun prior=null)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            if(run.Samples.Count<2||!run.Document.Components.Any(p=>p.Analog?.DifferentialLink!=null)) throw new ArgumentException("Accepted actual differential bus history required.");
            Title="Actual shared differential bus / finite contention / receiver / thermal";
            Width=1250;
            Height=820;
            MinWidth=900;
            MinHeight=560;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(6)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var tools=new StackPanel {Width=320};
            var scroll=new ScrollViewer {Content=tools,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            Label(tools,"Actual retained independent link",_part);
            Label(tools,"Actual accepted endpoint",_endpoint);
            tools.Children.Add(_cutaway);
            Label(tools,"First endpoint of work window",_first);
            Label(tools,"Last endpoint of work window",_last);
            Add(tools,"Actual endpoint pins / NEXT memory",()=>
            {
                var review=new DifferentialLinkSnapshot(_run,Part,Index);
                Show(review.Describe(),review.Csv());
            });
            Add(tools,"Reconstruct selected actual interval",()=>Show(new DifferentialLinkInterval(_run,Part,Index).Describe()));
            Add(tools,"Integrate actual device work",()=>
            {
                var review=new DifferentialLinkHistory(_run,Part,First,Last);
                Show(review.Describe(),review.Csv());
            });
            Add(tools,"Shared bus / contention / full energy",()=>
            {
                var review=new DifferentialBusNetworkReview(_run,First,Last);
                Show(review.Describe(),review.Csv());
            });
            Add(tools,"Actual receiver / DE / UVLO / trip events",()=>
            {
                var review=new DifferentialLinkEvents(_run,Part);
                Show(review.Describe(),review.Csv());
            });
            Add(tools,"All-eight-pin work / charge / gauge",()=>
            {
                var review=new DifferentialLinkPortReview(_run,Part,First,Last);
                Show(review.Describe(),review.Csv());
            });
            Add(tools,"Declared actual support margins",()=>
            {
                var review=new DifferentialLinkSupportReview(_run,Part,First,Last);
                Show(review.Describe(),review.Csv());
            });
            Add(tools,"Actual package endpoint clearance inventory",()=>
            {
                var review=new DifferentialLinkPackageReview(_run.Document,Part);
                Show(review.Describe(),review.Csv());
            });
            var threshold=new TextBox {Text="0",Margin=new Thickness(4)};
            var band=new TextBox {Text="0.08",Margin=new Thickness(4)};
            Label(tools,"Signed A-B measurement threshold V, not target",threshold);
            Label(tools,"Full measurement classification band V",band);
            Add(tools,"Measure actual signed A-B arrival brackets",()=>
            {
                if(!double.TryParse(threshold.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double level)||
                    !double.TryParse(band.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double width)) throw new ArgumentException("Explicit finite signal measurement threshold and band required.");
                var review=new DifferentialLinkSignalReview(_run,Part,level,width,First,Last);
                Show(review.Describe(),review.Csv());
            });
            Add(tools,"Internal-bit threshold-to-commit delay brackets",()=>
            {
                var review=new DifferentialLinkTimingReview(_run,Part);
                Show(review.Describe(),review.Csv());
            });
            Add(tools,"Audit actual shared time-grid boundaries",()=>
            {
                var review=new DifferentialLinkClockReview(_run);
                Show(review.Describe(),review.Csv());
            });
            Add(tools,"Exact four-rail crossover heat decomposition",()=>
            {
                var review=new DifferentialLinkCrossoverReview(_run,Part,First,Last);
                Show(review.Describe(),review.Csv());
            });
            var frequency=new TextBox {Text="1000",Margin=new Thickness(4)};
            Label(tools,"SEPARATE frozen electrical port frequency Hz",frequency);
            Add(tools,"SEPARATE frozen 1 mV differential port probe",()=>
            {
                if(!double.TryParse(frequency.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double hz)) throw new ArgumentException("Finite explicit frequency required.");
                var review=new DifferentialLinkFrozenPorts(_run,Part,Index,hz);
                Show(review.Describe(review.DifferentialExcitation(.001)),review.Csv());
            });
            Add(tools,"Independently reconstruct actual hybrid decisions",()=>
            {
                var review=new DifferentialLinkDecisionAudit(_run,Part);
                Show(review.Describe(),review.Csv());
            });
            Add(tools,"SEPARATE custom all-eight-port peak phasors…",()=>
                new DifferentialLinkPortProbeWindow(_run,Part,Index) {Owner=this}.ShowDialog());
            Add(tools,"Compare prior retained run / exact shared endpoints",()=>
            {
                if(prior==null) throw new ArgumentException("No prior retained actual trajectory is available; this comparison does not run a solver.");
                var coarse=prior.Document.Step>_run.Document.Step?prior:_run;
                var fine=ReferenceEquals(coarse,prior)?_run:prior;
                var review=new DifferentialLinkRefinementReview(coarse,fine,Part);
                Show(review.Describe(),review.Csv());
            });
            Add(tools,"Actual bus terminal attachments / topology",()=>
            {
                var review=new DifferentialBusTopologyReview(_run.Document);
                Show(review.Describe(),review.Csv());
            });
            Add(tools,"Junction / ambient thermal and entropy identity",()=>
            {
                var review=new DifferentialLinkThermalReview(_run,Part,First,Last);
                Show(review.Describe(),review.Csv());
            });
            Add(tools,"SEPARATE frozen 10 Hz–10 MHz port sweep",()=>
            {
                var review=new DifferentialLinkFrozenSweep(_run,Part,Index,10,1e7,64,.001);
                Show(review.Describe(),review.Csv());
            });
            var branch=new ComboBox {Margin=new Thickness(4),ItemsSource=_run.Document.Components.Where(p=>p.Primitive.HasValue).Select(p=>p.Id).ToArray(),SelectedIndex=0};
            Label(tools,"Actual external R/C/L/source branch",branch);
            Add(tools,"Actual external branch field / heat / source work",()=>
            {
                if(branch.SelectedItem is not string selected) throw new ArgumentException("Actual branch selection required.");
                var review=new DifferentialBusBranchReview(_run,selected,First,Last);
                Show(review.Describe(),review.Csv());
            });
            Label(tools,"Actual retained trace quantity",_quantity);
            Add(tools,"Plot / export selected actual trace",Trace);
            Add(tools,"Export current report CSV…",Export);
            tools.Children.Add(new TextBlock {Text="No standard qualification, distributed cable, protocol decoding/arbitration, collision protection or ESD/backpower law. The graphic shows fixed explanatory geometry and NEXT memory; interval review uses previous memory.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)});
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual fixed package",Content=_view});
            tabs.Items.Add(new TabItem {Header="Actual endpoint trace",Content=_plot});
            tabs.Items.Add(new TabItem {Header="Reconstructed receipts",Content=_report});
            root.Children.Add(tabs);
            _part.ItemsSource=run.Document.Components.Where(p=>p.Analog?.DifferentialLink!=null).Select(p=>p.Id).ToArray();
            _part.SelectedIndex=0;
            _endpoint.Maximum=run.Samples.Count-1;
            _endpoint.Value=run.Samples.Count-1;
            _last.Text=(run.Samples.Count-1).ToString(CultureInfo.InvariantCulture);
            _part.SelectionChanged+=(_,__)=>Try(Preview);
            _endpoint.ValueChanged+=(_,__)=>Try(Preview);
            _cutaway.Checked+=(_,__)=>Try(Preview);
            _cutaway.Unchecked+=(_,__)=>Try(Preview);
            Preview();
            Trace();
        }
        private string Part => _part.SelectedItem as string??throw new ArgumentException("Actual link selection required.");
        private int Index => (int)_endpoint.Value;
        private int First => Integer(_first);
        private int Last => Integer(_last);
        private static int Integer(TextBox field)
        {
            if(!int.TryParse(field.Text,NumberStyles.None,CultureInfo.InvariantCulture,out int value)) throw new ArgumentException("Nonnegative exact endpoint index required.");
            return value;
        }
        private void Preview()
        {
            var part=_run.Document.Components.Single(p=>p.Id==Part);
            var point=_run.Samples[Index];
            _view.SetAssembly(DifferentialLinkVisual.Create(part,_run,point,_cutaway.IsChecked==true),part.Span*1.5,
                "Independent eight-pin fixed terminals and explanatory die. Color represents retained conduction weight, NEXT enable/receiver state and junction temperature, not a calibrated field or manufacturer layout.");
            _status.Text="Endpoint #"+Index+" at "+point.Seconds.ToString("G17",CultureInfo.InvariantCulture)+" s; interval receipt "+point.HasIntervalReceipt+"; complete retained run "+_run.IsComplete;
        }
        private void Trace()
        {
            var quantity=(DifferentialLinkQuantity)_quantity.SelectedItem;
            var trace=new DifferentialLinkTrace(_run,Part,quantity,First,Last);
            _plot.Set(trace);
            Show(trace.Describe(),trace.Csv());
        }
        private void Show(string text,string csv=null)
        {
            _report.Text=text;
            _csv=csv;
        }
        private void Export()
        {
            if(_csv==null) throw new ArgumentException("Choose a report with an explicit CSV first.");
            var dialog=new SaveFileDialog {FileName="actual-differential-bus.csv",Filter="CSV (*.csv)|*.csv"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,_csv);
        }
        private static void Label(Panel panel,string text,UIElement field)
        {
            panel.Children.Add(new TextBlock {Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            panel.Children.Add(field);
        }
        private void Add(Panel panel,string label,Action action)
        {
            var button=new Button {Content=new TextBlock {Text=label,TextWrapping=TextWrapping.Wrap},Margin=new Thickness(4),Padding=new Thickness(5)};
            button.Click+=(_,__)=>Try(action);
            panel.Children.Add(button);
        }
        private void Try(Action action)
        {
            try {action();}
            catch(Exception error) {_status.Text=error.Message;}
        }
    }
}
