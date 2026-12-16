using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class OpticalCouplerInspectorWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly ComboBox _part=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _quantity=new ComboBox {Margin=new Thickness(4),ItemsSource=Enum.GetValues<OpticalCouplerQuantity>(),SelectedIndex=0};
        private readonly Slider _endpoint=new Slider {Minimum=0,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(4)};
        private readonly CheckBox _cutaway=new CheckBox {Content="Independent fixed two-die cutaway",IsChecked=false,Margin=new Thickness(4)};
        private readonly TextBox _first=new TextBox {Text="0",Margin=new Thickness(4)};
        private readonly TextBox _last=new TextBox {Margin=new Thickness(4)};
        private readonly TextBox _threshold=new TextBox {Text="2.5",Margin=new Thickness(4)};
        private readonly TextBox _hertz=new TextBox {Text="1000",Margin=new Thickness(4)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.NoWrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        private readonly ComponentAssemblyViewport _view=new ComponentAssemblyViewport();
        private readonly OpticalCouplerTracePlot _plot=new OpticalCouplerTracePlot();
        private string _csv;
        public OpticalCouplerInspectorWindow(PhysicalAssemblyRun run,PhysicalAssemblyRun prior=null)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            if(run.Samples.Count<2||!run.Document.Components.Any(p=>p.Analog?.OpticalCoupler!=null)) throw new ArgumentException("Actual accepted independent optical-coupler trajectory required.");
            Title="Actual optical coupling / photon energy / two-die heat / finite barrier";
            Width=1280;
            Height=850;
            MinWidth=920;
            MinHeight=560;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(6)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var tools=new StackPanel {Width=335};
            var scroll=new ScrollViewer {Content=tools,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            Label(tools,"Actual independent optical device",_part);
            Label(tools,"Actual endpoint, including initial inventory",_endpoint);
            tools.Children.Add(_cutaway);
            Label(tools,"First endpoint of accepted work window",_first);
            Label(tools,"Last endpoint of accepted work window",_last);
            Add(tools,"Inspect actual pins / optical inventory / two dies",()=>
            {
                var review=new OpticalCouplerSnapshot(_run,Part,Index);
                Report(review.Describe(),review.Csv());
            });
            Add(tools,"Reconstruct selected actual interval",()=>Report(new OpticalCouplerInterval(_run,Part,Index).Describe()));
            Add(tools,"Integrate actual device energy history",()=>
            {
                var review=new OpticalCouplerHistory(_run,Part,First,Last);
                Report(review.Describe(),review.Csv());
            });
            Add(tools,"Actual optical reservoir / recurrence / drain",()=>
            {
                var review=new OpticalCouplerTransportReview(_run,Part,First,Last);
                Report(review.Describe(),review.Csv());
            });
            Add(tools,"Actual two-die heat / thermal entropy identity",()=>
            {
                var review=new OpticalCouplerThermalReview(_run,Part,First,Last);
                Report(review.Describe(),review.Csv());
            });
            Add(tools,"Actual finite barrier leakage / displacement",()=>
            {
                var review=new OpticalCouplerBarrierReview(_run,Part,First,Last);
                Report(review.Describe(),review.Csv());
            });
            Add(tools,"Actual all-four-pin work / separate returns",()=>
            {
                var review=new OpticalCouplerPortReview(_run,Part,First,Last);
                Report(review.Describe(),review.Csv());
            });
            Add(tools,"Actual whole optical network source/field balance",()=>
            {
                var review=new OpticalCouplerNetworkReview(_run,First,Last);
                Report(review.Describe(),review.Csv());
            });
            Add(tools,"Independent package endpoint geometry",()=>
            {
                var review=new OpticalCouplerPackageReview(_run.Document,Part);
                Report(review.Describe(),review.Csv());
            });
            Add(tools,"Declared actual support margins",()=>
            {
                var review=new OpticalCouplerSupportReview(_run,Part,First,Last);
                Report(review.Describe(),review.Csv());
            });
            Add(tools,"Compare prior actual retained refinement",()=>
            {
                if(prior==null) throw new ArgumentException("No prior retained actual trajectory; comparison runs no solver.");
                var coarse=prior.Document.Step>_run.Document.Step?prior:_run;
                var fine=ReferenceEquals(coarse,prior)?_run:prior;
                var review=new OpticalCouplerRefinementReview(coarse,fine,Part);
                Report(review.Describe(),review.Csv());
            });
            Label(tools,"Actual trace / arrival quantity",_quantity);
            Add(tools,"Plot selected actual trace",Trace);
            Label(tools,"Signed measurement threshold in selected units",_threshold);
            Add(tools,"Measure signed actual threshold arrival brackets",()=>
            {
                var review=new OpticalCouplerArrivalReview(_run,Part,(OpticalCouplerQuantity)_quantity.SelectedItem,Number(_threshold),First,Last);
                Report(review.Describe(),review.Csv());
            });
            Label(tools,"SEPARATE fixed-temperature optical response Hz",_hertz);
            Add(tools,"SEPARATE 1 mV input local port response",()=>
            {
                var review=new OpticalCouplerLocalResponse(_run,Part,Index,Number(_hertz));
                var volts=new Dictionary<string,Complex> {{"A",new Complex(.001,0)},{"K",Complex.Zero},{"C",Complex.Zero},{"E",Complex.Zero}};
                Report(review.Describe(volts),review.Csv());
            });
            Add(tools,"SEPARATE custom four-port phasor probe…",()=>new OpticalCouplerPortProbeWindow(_run,Part,Index) {Owner=this}.ShowDialog());
            Add(tools,"Audit actual source-edge / optical grid",()=>
            {
                var review=new OpticalCouplerClockReview(_run);
                Report(review.Describe(),review.Csv());
            });
            Add(tools,"SEPARATE local optical response sweep",()=>
            {
                var review=new OpticalCouplerResponseSweep(_run,Part,Index,10,1e7,64);
                Report(review.Describe(),review.Csv());
            });
            Add(tools,"SEPARATE fixed-temperature LED law samples",()=>
            {
                var part=_run.Document.Components.Single(p=>p.Id==Part);
                var m=part.Analog.OpticalCoupler;
                double t=m.V("referenceKelvin"),maximum=Math.Min(1.7,Math.Min(m.V("maximumJunctionVolts"),39*m.ThermalVolts(t)));
                var review=new OpticalCouplerLawCurve(m,t,Math.Max(-1,m.V("minimumJunctionVolts")),maximum,128);
                Report(review.Describe(),review.Csv());
            });
            var next=new ComboBox {Margin=new Thickness(4),ItemsSource=_run.Document.Components.Where(p=>p.Analog?.OpticalCoupler!=null).Select(p=>p.Id).ToArray(),SelectedIndex=0};
            Label(tools,"Second actual optical device for cascade review",next);
            Add(tools,"Review actual collector-to-next-LED cascade",()=>
            {
                if(next.SelectedItem is not string second) throw new ArgumentException("Actual second optical device required.");
                Report(new OpticalCouplerCascadeReview(_run,Part,second,First,Last).Describe());
            });
            Add(tools,"Actual LED / detector conduction power partitions",()=>
            {
                var review=new OpticalCouplerPowerPartition(_run,Part,First,Last);
                Report(review.Describe(),review.Csv());
            });
            var voltsProbe=new TextBox {Text="0.000001",Margin=new Thickness(4)};
            var energyProbe=new TextBox {Text="0.000000000001",Margin=new Thickness(4)};
            Label(tools,"SEPARATE derivative junction probe V",voltsProbe);
            Label(tools,"SEPARATE derivative optical probe J",energyProbe);
            Add(tools,"SEPARATE local analytic / finite-difference slopes",()=>
            {
                var review=new OpticalCouplerDerivativeReview(_run,Part,Index,Number(voltsProbe),Number(energyProbe));
                Report(review.Describe(),review.Csv());
            });
            Add(tools,"Actual pin attachments / external return connectivity",()=>
            {
                var review=new OpticalCouplerTopologyReview(_run.Document,Part);
                Report(review.Describe(),review.Csv());
            });
            Add(tools,"Explicit initial field / light / thermal inventory",()=>
            {
                var review=new OpticalCouplerInitialInventory(_run.Document,Part);
                Report(review.Describe(),review.Csv());
            });
            Add(tools,"Export current explicit CSV…",Export);
            tools.Children.Add(new TextBlock {Text="No commercial CTR, phototransistor behavior, optical spectrum/noise, insulation certification, damage or protection model. Initial inventory is not solved source energy. Die/optical graphics are explanatory, not measured fields.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)});
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual independent fixed two-die package",Content=_view});
            tabs.Items.Add(new TabItem {Header="Actual retained trace",Content=_plot});
            tabs.Items.Add(new TabItem {Header="Independent reconstructed receipts",Content=_report});
            root.Children.Add(tabs);
            _part.ItemsSource=run.Document.Components.Where(p=>p.Analog?.OpticalCoupler!=null).Select(p=>p.Id).ToArray();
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
        private string Part => _part.SelectedItem as string??throw new ArgumentException("Actual optical device selection required.");
        private int Index => (int)_endpoint.Value;
        private int First => Integer(_first);
        private int Last => Integer(_last);
        private static int Integer(TextBox field)
        {
            if(!int.TryParse(field.Text,NumberStyles.None,CultureInfo.InvariantCulture,out int value)) throw new ArgumentException("Nonnegative exact actual endpoint index required.");
            return value;
        }
        private static double Number(TextBox field)
        {
            if(!double.TryParse(field.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant number required.");
            return value;
        }
        private void Preview()
        {
            var part=_run.Document.Components.Single(p=>p.Id==Part);
            var point=_run.Samples[Index];
            _view.SetAssembly(OpticalCouplerVisual.Create(part,_run,point,_cutaway.IsChecked==true),part.Span*1.5,
                "Actual fixed independent package. Separate die colors represent retained temperatures; dotted optical path color represents retained joule inventory. Geometry is explanatory, not manufacturer CAD, real photon trajectory, field calibration or insulation proof.");
            _status.Text="Actual endpoint #"+Index+" at "+point.Seconds.ToString("G17",CultureInfo.InvariantCulture)+" s; interval receipt "+point.HasIntervalReceipt+"; complete retained run "+_run.IsComplete;
        }
        private void Trace()
        {
            var review=new OpticalCouplerTrace(_run,Part,(OpticalCouplerQuantity)_quantity.SelectedItem,First,Last);
            _plot.Set(review);
            Report(review.Describe(),review.Csv());
        }
        private void Report(string text,string csv=null)
        {
            _report.Text=text;
            _csv=csv;
        }
        private void Export()
        {
            if(_csv==null) throw new ArgumentException("Choose an explicit CSV-producing report first.");
            var dialog=new SaveFileDialog {FileName="actual-two-die-optical.csv",Filter="CSV (*.csv)|*.csv"};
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
