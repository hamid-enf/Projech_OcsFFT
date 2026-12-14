using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class MuxInspectorWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly PhysicalAssemblyRun _prior;
        private readonly ComboBox _part=new ComboBox {MinWidth=180,Margin=new Thickness(4)};
        private readonly ComboBox _quantity=new ComboBox {MinWidth=160,Margin=new Thickness(4)};
        private readonly TextBox _endpoint=new TextBox {Width=70,Margin=new Thickness(4)};
        private readonly TextBox _frequency=new TextBox {Text="1000",Width=90,Margin=new Thickness(4)};
        private readonly TextBox _threshold=new TextBox {Text="0.00001",Width=90,Margin=new Thickness(4)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,FontFamily=new System.Windows.Media.FontFamily("Consolas")};
        private readonly MuxTracePlot _plot=new MuxTracePlot {MinHeight=260};
        private string _csv="";
        public MuxInspectorWindow(PhysicalAssemblyRun run,PhysicalAssemblyRun prior=null)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            _prior=prior;
            Title="Actual ten-pin analog multiplexer: retained evidence, not nominal targets";
            Width=1200;
            Height=850;
            var root=new DockPanel();
            var controls=new WrapPanel();
            DockPanel.SetDock(controls,Dock.Top);
            root.Children.Add(controls);
            controls.Children.Add(new TextBlock {Text="Actual component",VerticalAlignment=VerticalAlignment.Center});
            controls.Children.Add(_part);
            foreach(var part in run.Document.Components.Where(p=>p.Analog?.Multiplexer!=null)) _part.Items.Add(part.Id);
            if(_part.Items.Count==0) throw new ArgumentException("No independent actual mux in this run.");
            _part.SelectedIndex=0;
            controls.Children.Add(new TextBlock {Text="Endpoint #",VerticalAlignment=VerticalAlignment.Center});
            controls.Children.Add(_endpoint);
            _endpoint.Text=(run.Samples.Count-1).ToString(CultureInfo.InvariantCulture);
            foreach(var quantity in Enum.GetValues<MuxQuantity>()) _quantity.Items.Add(quantity);
            _quantity.SelectedItem=MuxQuantity.CommonVolts;
            controls.Children.Add(_quantity);
            Button(controls,"Trace",Trace);
            Button(controls,"Actual pins",Snapshot);
            Button(controls,"Field inventory",()=> {var r=new MuxFieldInventory(_run,Id(),Index());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent capacitor identity",()=> {var r=new MuxFieldReview(_run,Id(),Index());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent channel currents",()=> {var r=new MuxSignalReview(_run,Id(),Index());Show(r.Describe(),r.Csv());});
            Button(controls,"Interval closure",Interval);
            Button(controls,"Window work",History);
            Button(controls,"Command decisions",Decisions);
            Button(controls,"Support margins",Support);
            Button(controls,"Independent thermal",()=> {var r=new MuxThermalReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent gate equations",()=> {var r=new MuxGateEquationReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Whole actual circuit work",()=> {var r=new MuxNetworkReview(_run);Show(r.Describe(),r.Csv());});
            Button(controls,"Running energy",()=> {var r=new MuxCumulativeReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Coefficient evidence",()=> {var r=new MuxEvidenceReview(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Conditional gate coefficients",()=> {var m=_run.Document.Components.Single(p=>p.Id==Id()).Analog.Multiplexer;var r=new MuxGateTimeScales(m,m.V("powerOn"),m.V("maximumStep"));Show(r.Describe(),r.Csv());});
            Button(controls,"Pre-solve initial inventory",()=> {var r=new MuxInitialInventory(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Interval command occupancy",()=> {var r=new MuxOccupancyReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Actual sources",()=> {var r=new MuxSourceReview(_run);Show(r.Describe(),r.Csv());});
            Button(controls,"COM loading",()=> {var r=new MuxLoadingReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Shared clock",()=> {var r=new MuxClockReview(_run);Show(r.Describe(),r.Csv());});
            Button(controls,"Channel derivatives",()=> {var r=new MuxDerivativeReview(_run,Id(),Index(),1e-5,1e-3);Show(r.Describe(),r.Csv());});
            Button(controls,"Actual topology",()=> {var r=new MuxTopologyReview(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Tracking error <= 10 mV",()=> {var r=new MuxSettlingReview(_run,Id(),.01);Show(r.Describe(),r.Csv());});
            Button(controls,"Separate X0-to-COM frequency sweep",()=> {var r=new MuxResponseSweep(_run,Id(),Index(),"X0","COM",10,1e6,81);Show(r.Describe(),r.Csv());});
            Button(controls,"Separate channel law curve",()=> {var m=_run.Document.Components.Single(p=>p.Id==Id()).Analog.Multiplexer;var r=new MuxLawCurve(m,m.V("referenceKelvin"),0,m.V("maximumGateVolts"),101);Show(r.Describe(),r.Csv());});
            Button(controls,"Fixed package",Package);
            Button(controls,"Port work",Ports);
            controls.Children.Add(new TextBlock {Text="Gate-conduction threshold S",VerticalAlignment=VerticalAlignment.Center});
            controls.Children.Add(_threshold);
            Button(controls,"Gate charge / overlap",Gates);
            controls.Children.Add(new TextBlock {Text="Separate Hz",VerticalAlignment=VerticalAlignment.Center});
            controls.Children.Add(_frequency);
            Button(controls,"Local ten-port matrix",Response);
            Button(controls,"Prior-step comparison",Refinement);
            Button(controls,"Export visible CSV",Export);
            var grid=new Grid();
            grid.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            grid.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            grid.Children.Add(_plot);
            Grid.SetRow(_report,1);
            grid.Children.Add(_report);
            root.Children.Add(grid);
            Content=root;
            Trace();
        }
        private string Id() => _part.SelectedItem as string??throw new ArgumentException("Choose exact actual mux component.");
        private int Index()
        {
            if(!int.TryParse(_endpoint.Text,NumberStyles.None,CultureInfo.InvariantCulture,out int index)||index<0||index>=_run.Samples.Count) throw new ArgumentException("Choose an existing retained endpoint index.");
            return index;
        }
        private static double Positive(TextBox box,string purpose)
        {
            if(!double.TryParse(box.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)||value<=0) throw new ArgumentException("Finite positive "+purpose+" required.");
            return value;
        }
        private void Show(string report,string csv)
        {
            _report.Text=report;
            _csv=csv;
        }
        private void Trace()
        {
            var trace=new MuxTrace(_run,Id(),(MuxQuantity)_quantity.SelectedItem);
            _plot.Set(trace);
            Show(trace.Describe(),trace.Csv());
        }
        private void Snapshot()
        {
            var review=new MuxSnapshot(_run,Id(),Index());
            Show(review.Describe(),review.Csv());
        }
        private void Interval()
        {
            var review=new MuxInterval(_run,Id(),Index());
            Show(review.Describe(),new MuxHistory(_run,Id(),Index()-1,Index()).Csv());
        }
        private void History()
        {
            var review=new MuxHistory(_run,Id());
            Show(review.Describe(),review.Csv());
        }
        private void Decisions()
        {
            var review=new MuxDecisionReview(_run,Id());
            Show(review.Describe(),review.Csv());
        }
        private void Support()
        {
            var review=new MuxSupportReview(_run,Id());
            Show(review.Describe(),review.Csv());
        }
        private void Package()
        {
            var review=new MuxPackageReview(_run.Document,Id());
            Show(review.Describe(),review.Csv());
        }
        private void Ports()
        {
            var review=new MuxPortReview(_run,Id());
            Show(review.Describe(),review.Csv());
        }
        private void Gates()
        {
            var review=new MuxGateReview(_run,Id(),Positive(_threshold,"conductance classification threshold"));
            Show(review.Describe(),review.Csv());
        }
        private void Response()
        {
            var review=new MuxLocalResponse(_run,Id(),Index(),Positive(_frequency,"separate response frequency"));
            var excitation=review.Pins.ToDictionary(p=>p,p=>p=="X0"?System.Numerics.Complex.One:System.Numerics.Complex.Zero);
            Show(review.Describe(excitation),review.Csv());
        }
        private void Refinement()
        {
            if(_prior==null) throw new ArgumentException("No prior retained run: first explicitly retain two otherwise-identical runs with distinct common steps.");
            var coarse=_prior.Document.Step>_run.Document.Step?_prior:_run;
            var fine=ReferenceEquals(coarse,_prior)?_run:_prior;
            var review=new MuxRefinementReview(coarse,fine,Id());
            Show(review.Describe(),review.Csv());
        }
        private void Export()
        {
            if(string.IsNullOrEmpty(_csv)) throw new ArgumentException("No exportable visible review selected.");
            var dialog=new SaveFileDialog {Filter="CSV|*.csv",FileName="actual-mux-evidence.csv"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,_csv);
        }
        private void Button(Panel panel,string caption,Action action)
        {
            var button=new Button {Content=caption,Margin=new Thickness(3),Padding=new Thickness(6)};
            button.Click+=(_,__)=>
            {
                try {action();}
                catch(Exception error) {MessageBox.Show(this,error.Message,"Mux evidence request refused",MessageBoxButton.OK,MessageBoxImage.Warning);}
            };
            panel.Children.Add(button);
        }
    }
}
