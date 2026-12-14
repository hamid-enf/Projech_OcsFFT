using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;
using Microsoft.Win32;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class ThermoelectricInspectorWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly PhysicalAssemblyRun _prior;
        private readonly ComboBox _part=new ComboBox {MinWidth=120,Margin=new Thickness(4)};
        private readonly ComboBox _quantity=new ComboBox {MinWidth=160,Margin=new Thickness(4)};
        private readonly Slider _endpoint=new Slider {Minimum=1,TickFrequency=1,IsSnapToTickEnabled=true,Width=180,Margin=new Thickness(4)};
        private readonly TextBox _span=new TextBox {Text="2",Width=60,Margin=new Thickness(4)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,FontFamily=new System.Windows.Media.FontFamily("Consolas"),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly ThermoelectricTracePlot _plot=new ThermoelectricTracePlot();
        private readonly ComponentAssemblyViewport _view=new ComponentAssemblyViewport();
        private string _csv="";
        public ThermoelectricInspectorWindow(PhysicalAssemblyRun run,PhysicalAssemblyRun prior=null)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            _prior=prior;
            if(run.Samples.Count<2) throw new ArgumentException("Actual noninitial thermoelectric receipts required.");
            Title="Reciprocal two-face thermoelectric / actual heat transport / energy and entropy";
            Width=1320;
            Height=900;
            var root=new DockPanel();
            var controls=new WrapPanel();
            DockPanel.SetDock(controls,Dock.Top);
            root.Children.Add(controls);
            controls.Children.Add(_part);
            foreach(var part in run.Document.Components.Where(p=>p.Analog?.Thermoelectric!=null)) _part.Items.Add(part.Id);
            if(_part.Items.Count==0) throw new ArgumentException("No independent thermoelectric module in actual run.");
            _part.SelectedIndex=0;
            _endpoint.Maximum=run.Samples.Count-1;
            _endpoint.Value=_endpoint.Maximum;
            controls.Children.Add(_endpoint);
            controls.Children.Add(_quantity);
            _quantity.ItemsSource=Enum.GetValues<ThermoelectricQuantity>();
            _quantity.SelectedItem=ThermoelectricQuantity.ColdKelvin;
            Button(controls,"Actual interval / two ceramic faces",Interval);
            Button(controls,"Actual trace",Trace);
            Button(controls,"Independent reciprocal equations / entropy",()=> {var r=new ThermoelectricIndependentReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Actual face/current inventory",()=> {var r=new ThermoelectricInventory(_run,Id(),Index());Show(r.Describe(),r.Csv());});
            Button(controls,"Explicit pre-solve inventory",()=> {var r=new ThermoelectricInventory(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent store increment identities",()=> {var r=new ThermoelectricStoreReview(_run,Id(),Index());Show(r.Describe(),r.Csv());});
            Button(controls,"Actual two-contact heat/entropy",()=> {var r=new ThermoelectricContactReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Actual signed boundary ratios",()=> {var r=new ThermoelectricPerformanceReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Actual endpoint pin and face snapshot",()=> {var r=new ThermoelectricSnapshot(_run,Id(),Index());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent ranked signed face heat budget",()=> {var r=new ThermoelectricHeatBudget(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Observed signed regimes",()=> {var r=new ThermoelectricRegimeReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Conditional initial vector field",()=> {var r=new ThermoelectricInitialFlow(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Actual exergy at explicit 298.15 K reference",()=> {var r=new ThermoelectricExergyReview(_run,Id(),298.15);Show(r.Describe(),r.Csv());});
            Button(controls,"Independent drive derivatives",()=> {var r=new ThermoelectricDerivativeReview(_run,Id(),Index(),1e-5,1e-3);Show(r.Describe(),r.Csv());});
            Button(controls,"Restricted passive exact-law comparison",()=>Show(new ThermoelectricRelaxationComparison(_run,Id()).Describe(),""));
            Button(controls,"Actual shared generator-to-motor port",()=> {var r=new ThermoelectricSharedPortReview(_run,Id(),"consumer.motor","M+");Show(r.Describe(),r.Csv());});
            Button(controls,"Separate mean-temperature material curve",MaterialCurve);
            Button(controls,"Actual support margins",()=> {var r=new ThermoelectricSupportReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Actual two-pin charge / gauge work",()=> {var r=new ThermoelectricPortReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Device energy/entropy window",()=> {var r=new ThermoelectricHistory(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Running device energy",()=> {var r=new ThermoelectricCumulativeReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Whole supported graph energy",()=> {var r=new ThermoelectricNetworkReview(_run);Show(r.Describe(),r.Csv());});
            Button(controls,"Actual electrical source work",()=> {var r=new ThermoelectricSourceReview(_run);Show(r.Describe(),r.Csv());});
            Button(controls,"Actual source/chamber edge clock",()=> {var r=new ThermoelectricClockReview(_run);Show(r.Describe(),r.Csv());});
            Button(controls,"Actual electrical topology",()=> {var r=new ThermoelectricTopologyReview(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Fixed face geometry / coefficient normalizations",()=> {var r=new ThermoelectricGeometryReview(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Fixed ceramic package",()=> {var r=new ThermoelectricPackageReview(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Actual whole lead-axis gaps",()=> {var r=new IcCircuitLeadGeometry(Part().Analog.Package);Show(r.Describe(),r.Csv());});
            Button(controls,"Coefficient and geometry evidence",()=> {var r=new ThermoelectricEvidenceReview(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Local continuous-state partials",()=> {var r=new ThermoelectricLocalReview(_run,Id(),Index());Show(r.Describe(),r.Csv());});
            Button(controls,"Retained exact-time refinement",Refinement);
            controls.Children.Add(new TextBlock {Text="Separate branch span ±A",VerticalAlignment=VerticalAlignment.Center});
            controls.Children.Add(_span);
            Button(controls,"Separate fixed-face cooling/generation curve",OperatingCurve);
            Button(controls,"Separate fixed-face generator loads .01..1000 ohm",GeneratorCurve);
            Button(controls,"Export fixed package OBJ",()=>Save("thermoelectric.obj","OBJ|*.obj",new IcPackageMesh(Part().Analog.Package).Obj(Part().Pose)));
            Button(controls,"Export fixed package SVG",()=>Save("thermoelectric.svg","SVG|*.svg",IcPackageDrawing.Svg(Part().Analog.Package)));
            Button(controls,"Export visible CSV",()=> {if(string.IsNullOrEmpty(_csv)) throw new ArgumentException("Choose a CSV report first.");Save("thermoelectric-evidence.csv","CSV|*.csv",_csv);});
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual face/current traces",Content=_plot});
            tabs.Items.Add(new TabItem {Header="Fixed ceramic sandwich / explanatory legs",Content=_view});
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
        private string Id() => _part.SelectedItem as string??throw new ArgumentException("Choose actual module.");
        private int Index() => (int)Math.Round(_endpoint.Value);
        private AssemblyComponent Part() => _run.Document.Components.Single(p=>p.Id==Id());
        private double State(string key) => _run.Samples[Index()].State(_run.Layout,Part(),key);
        private void Interval()
        {
            var r=new ThermoelectricInterval(_run,Id(),Index());
            _view.SetAssembly(ThermoelectricVisual.Create(Part(),_run,_run.Samples[Index()],true),Part().Span*1.3,
                "Fixed two-pin ceramic sandwich. Top is hot-face state; bottom cold-face state, regardless of temperature ordering. Color uses actual kelvin. Leg count and transport glyphs are explanatory, not material calibration, particles or microscopic layout.");
            Show(r.Describe(),new ThermoelectricHistory(_run,Id(),Index()-1,Index()).Csv());
        }
        private void Trace()
        {
            var r=new ThermoelectricTrace(_run,Id(),(ThermoelectricQuantity)_quantity.SelectedItem);
            _plot.Set(r);
            Show(r.Describe(),r.Csv());
        }
        private void OperatingCurve()
        {
            if(!double.TryParse(_span.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double span)||!double.IsFinite(span)||span<=0) throw new ArgumentException("Explicit positive supported current span required.");
            var r=new ThermoelectricOperatingCurve(Part().Analog.Thermoelectric,State(ThermoelectricModel.Hot),State(ThermoelectricModel.Cold),-span,span,101);
            Show(r.Describe(),r.Csv());
        }
        private void GeneratorCurve()
        {
            var r=new ThermoelectricGeneratorCurve(Part().Analog.Thermoelectric,State(ThermoelectricModel.Hot),State(ThermoelectricModel.Cold),.01,1000,101);
            Show(r.Describe(),r.Csv());
        }
        private void MaterialCurve()
        {
            var model=Part().Analog.Thermoelectric;
            double delta=State(ThermoelectricModel.Hot)-State(ThermoelectricModel.Cold);
            double first=model.V("minimumKelvin")+Math.Abs(delta)*.5;
            double last=model.V("maximumKelvin")-Math.Abs(delta)*.5;
            if(first>=last) throw new ArgumentException("Actual face span leaves no interior mean-temperature grid.");
            var review=new ThermoelectricMaterialCurve(model,first,last,delta,101);
            Show(review.Describe(),review.Csv());
        }
        private void Refinement()
        {
            if(_prior==null) throw new ArgumentException("No prior retained trajectory; review launches no solver.");
            var coarse=_prior.Document.Step>_run.Document.Step?_prior:_run;
            var fine=ReferenceEquals(coarse,_prior)?_run:_prior;
            var r=new ThermoelectricRefinementReview(coarse,fine,Id());
            Show(r.Describe(),r.Csv());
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
            catch(Exception error) {MessageBox.Show(this,error.Message,"Thermoelectric evidence request refused",MessageBoxButton.OK,MessageBoxImage.Warning);}
        }
    }
}
