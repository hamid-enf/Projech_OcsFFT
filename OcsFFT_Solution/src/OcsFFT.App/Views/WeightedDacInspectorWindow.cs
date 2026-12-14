using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Microsoft.Win32;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class WeightedDacInspectorWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly PhysicalAssemblyRun _prior;
        private readonly ComboBox _part=new ComboBox {MinWidth=150,Margin=new Thickness(4)};
        private readonly ComboBox _quantity=new ComboBox {MinWidth=150,Margin=new Thickness(4)};
        private readonly Slider _endpoint=new Slider {Minimum=1,TickFrequency=1,IsSnapToTickEnabled=true,Width=180,Margin=new Thickness(4)};
        private readonly TextBox _sourceR=new TextBox {Text="100",Width=70,Margin=new Thickness(4)};
        private readonly TextBox _loadR=new TextBox {Text="1000000000",Width=100,Margin=new Thickness(4)};
        private readonly TextBox _emf=new TextBox {Text="4.096",Width=70,Margin=new Thickness(4)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,FontFamily=new System.Windows.Media.FontFamily("Consolas"),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly WeightedDacTracePlot _plot=new WeightedDacTracePlot();
        private readonly ComponentAssemblyViewport _view=new ComponentAssemblyViewport();
        private string _csv="";
        public WeightedDacInspectorWindow(PhysicalAssemblyRun run,PhysicalAssemblyRun prior=null)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            _prior=prior;
            if(run.Samples.Count<2) throw new ArgumentException("Actual accepted weighted DAC receipts required.");
            Title="Independent nine-pin weighted resistor DAC / actual reference loading / finite five-gate fields";
            Width=1320;
            Height=900;
            var root=new DockPanel();
            var controls=new WrapPanel();
            DockPanel.SetDock(controls,Dock.Top);
            root.Children.Add(controls);
            controls.Children.Add(_part);
            foreach(var part in run.Document.Components.Where(p=>p.Analog?.WeightedDac!=null)) _part.Items.Add(part.Id);
            if(_part.Items.Count==0) throw new ArgumentException("No independent weighted DAC in actual run.");
            _part.SelectedIndex=0;
            _endpoint.Maximum=run.Samples.Count-1;
            _endpoint.Value=_endpoint.Maximum;
            controls.Children.Add(_endpoint);
            controls.Children.Add(_quantity);
            foreach(var quantity in Enum.GetValues<WeightedDacQuantity>()) _quantity.Items.Add(quantity);
            _quantity.SelectedItem=WeightedDacQuantity.OutputVolts;
            Button(controls,"Actual interval / independent cutaway",Interval);
            Button(controls,"Actual trace",Trace);
            Button(controls,"Independent weighted paths / port KCL",()=> {var r=new WeightedDacPathReview(_run,Id(),Index());Show(r.Describe(),r.Csv());});
            Button(controls,"Actual endpoint all pins",()=> {var r=new WeightedDacSnapshot(_run,Id(),Index());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent five-gate equations",()=> {var r=new WeightedDacGateEquationReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent capacitor inventory",()=> {var r=new WeightedDacFieldInventory(_run,Id(),Index());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent capacitor identities",()=> {var r=new WeightedDacFieldReview(_run,Id(),Index());Show(r.Describe(),r.Csv());});
            Button(controls,"Pre-solve field inventory",()=> {var r=new WeightedDacInitialInventory(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent rail-divider and moving plates",()=> {var r=new WeightedDacFrozenNetwork(_run,Id(),Index());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent actual gate-driver history",()=> {var r=new WeightedDacFrozenHistory(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Separate explicit source/load grid",()=> {var m=Part().Analog.WeightedDac;var r=new WeightedDacLoadSweep(m,Positive(_emf),m.V("referenceKelvin"),new[] {Positive(_sourceR),10*Positive(_sourceR)},new[] {Positive(_loadR),Positive(_loadR)/10});Show(r.Describe(),r.Csv());});
            Button(controls,"Independent die heat",()=> {var r=new WeightedDacThermalReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Actual support margins",()=> {var r=new WeightedDacSupportReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent endpoint word decisions",()=> {var r=new WeightedDacDecisionReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Actual word exposure",()=> {var r=new WeightedDacOccupancyReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Observed 10 mV idealized code windows",()=> {var r=new WeightedDacCodeWindows(_run,Id(),.01);Show(r.Describe(),r.Csv());});
            Button(controls,"Observed enabled-code coverage",CodeCoverage);
            Button(controls,"All-nine-pin charge and gauge work",()=> {var r=new WeightedDacPortReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Actual source/reference work",()=> {var r=new WeightedDacSourceReview(_run);Show(r.Describe(),r.Csv());});
            Button(controls,"Actual whole-circuit energy",()=> {var r=new WeightedDacNetworkReview(_run);Show(r.Describe(),r.Csv());});
            Button(controls,"Actual device window energy",()=> {var r=new WeightedDacHistory(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Running energy",()=> {var r=new WeightedDacCumulativeReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Actual source/chamber edge clock",()=> {var r=new WeightedDacClockReview(_run);Show(r.Describe(),r.Csv());});
            Button(controls,"Actual wiring topology",()=> {var r=new WeightedDacTopologyReview(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Fixed nine-pin package",()=> {var r=new WeightedDacPackageReview(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Whole lead-axis capsule gaps",()=> {var r=new IcCircuitLeadGeometry(Part().Analog.Package);Show(r.Describe(),r.Csv());});
            Button(controls,"Original law coefficient evidence",()=> {var r=new WeightedDacEvidenceReview(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Retained exact-time refinement",Refinement);
            Button(controls,"Separate gate-law curve",()=> {var m=Part().Analog.WeightedDac;var r=new WeightedDacLawCurve(m,m.V("referenceKelvin"),0,m.V("maximumGateVolts"),101);Show(r.Describe(),r.Csv());});
            Button(controls,"Separate gate-law derivatives",()=> {var r=new WeightedDacDerivativeReview(_run,Id(),Index(),1e-5,1e-3);Show(r.Describe(),r.Csv());});
            controls.Children.Add(new TextBlock {Text="Separate EMF / source ohm / load ohm",VerticalAlignment=VerticalAlignment.Center});
            controls.Children.Add(_emf);
            controls.Children.Add(_sourceR);
            controls.Children.Add(_loadR);
            Button(controls,"Separate fully-binary resistor code grid",CodeCurve);
            Button(controls,"Separate analytic resistance sensitivity",ResistanceSensitivity);
            Button(controls,"Export actual package OBJ",()=>Save("weighted-dac-package.obj","OBJ|*.obj",new IcPackageMesh(Part().Analog.Package).Obj(Part().Pose)));
            Button(controls,"Export actual package top SVG",()=>Save("weighted-dac-package.svg","SVG|*.svg",IcPackageDrawing.Svg(Part().Analog.Package)));
            Button(controls,"Export visible CSV",()=> {if(string.IsNullOrEmpty(_csv)) throw new ArgumentException("Visible report has no CSV.");Save("actual-weighted-dac-evidence.csv","CSV|*.csv",_csv);});
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual OUT/reference/gate traces",Content=_plot});
            tabs.Items.Add(new TabItem {Header="Actual fixed nine-pin body / explanatory weighted resistors",Content=_view});
            var grid=new Grid();
            grid.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            grid.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            grid.Children.Add(tabs);
            Grid.SetRow(_report,1);
            grid.Children.Add(_report);
            root.Children.Add(grid);
            Content=root;
            _part.SelectionChanged+=(_,__)=>Guard(Interval);
            _endpoint.ValueChanged+=(_,__)=>Guard(Interval);
            Interval();
            Trace();
        }
        private string Id() => _part.SelectedItem as string??throw new ArgumentException("Choose exact actual DAC component.");
        private int Index() => (int)Math.Round(_endpoint.Value);
        private Enf.OcsFFT.Core.Lab.Domain.AssemblyComponent Part() => _run.Document.Components.Single(p=>p.Id==Id());
        private void Interval()
        {
            var r=new WeightedDacInterval(_run,Id(),Index());
            _view.SetAssembly(WeightedDacVisual.Create(Part(),_run,_run.Samples[Index()],true),Part().Span*1.3,
                "Actual bit/enable gate and die state. Resistor meanders are explanatory, not manufacturer layout or dimensional resistance calibration. Actual reference supplies ladder energy; VDD powers real gate drivers.");
            Show(r.Describe(),new WeightedDacHistory(_run,Id(),Index()-1,Index()).Csv());
        }
        private void Trace()
        {
            var r=new WeightedDacTrace(_run,Id(),(WeightedDacQuantity)_quantity.SelectedItem);
            _plot.Set(r);
            Show(r.Describe(),r.Csv());
        }
        private void CodeCurve()
        {
            var m=Part().Analog.WeightedDac;
            var r=new WeightedDacCodeCurve(m,Positive(_emf),Positive(_sourceR),Positive(_loadR),m.V("referenceKelvin"));
            Show(r.Describe(),r.Csv());
        }
        private void CodeCoverage()
        {
            var review=new WeightedDacCodeWindows(_run,Id(),.01);
            string summary=review.Coverage();
            string csv=review.Csv();
            Show(summary,csv);
        }
        private void ResistanceSensitivity()
        {
            var model=Part().Analog.WeightedDac;
            double emf=Positive(_emf);
            double source=Positive(_sourceR);
            double load=Positive(_loadR);
            double kelvin=model.V("referenceKelvin");
            var review=new WeightedDacResistanceSensitivity(model,emf,source,load,kelvin,1e-4);
            Show(review.Describe(),review.Csv());
        }
        private void Refinement()
        {
            if(_prior==null) throw new ArgumentException("No prior retained run; review launches no solver.");
            var coarse=_prior.Document.Step>_run.Document.Step?_prior:_run;
            var fine=ReferenceEquals(coarse,_prior)?_run:_prior;
            var r=new WeightedDacRefinementReview(coarse,fine,Id());
            Show(r.Describe(),r.Csv());
        }
        private static double Positive(TextBox input)
        {
            if(!double.TryParse(input.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)||value<=0) throw new ArgumentException("Explicit positive finite separate coefficient required.");
            return value;
        }
        private void Show(string text,string csv) {_report.Text=text;_csv=csv;}
        private void Save(string name,string filter,string text)
        {
            var dialog=new SaveFileDialog {FileName=name,Filter=filter};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,text);
        }
        private void Button(Panel panel,string text,Action action)
        {
            var button=new Button {Content=text,Padding=new Thickness(5),Margin=new Thickness(3)};
            button.Click+=(_,__)=>Guard(action);
            panel.Children.Add(button);
        }
        private void Guard(Action action)
        {
            try {action();}
            catch(Exception e) {MessageBox.Show(this,e.Message,"Weighted DAC evidence request refused",MessageBoxButton.OK,MessageBoxImage.Warning);}
        }
    }
}
