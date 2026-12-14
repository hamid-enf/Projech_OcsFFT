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
    internal sealed class MovingCoilInspectorWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly PhysicalAssemblyRun _prior;
        private readonly ComboBox _part=new ComboBox {MinWidth=120,Margin=new Thickness(4)};
        private readonly ComboBox _quantity=new ComboBox {MinWidth=160,Margin=new Thickness(4)};
        private readonly Slider _endpoint=new Slider {Minimum=1,TickFrequency=1,IsSnapToTickEnabled=true,Width=180,Margin=new Thickness(4)};
        private readonly TextBox _frequency=new TextBox {Text="250",Width=70,Margin=new Thickness(4)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,FontFamily=new System.Windows.Media.FontFamily("Consolas"),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly MovingCoilTracePlot _plot=new MovingCoilTracePlot();
        private readonly ComponentAssemblyViewport _view=new ComponentAssemblyViewport();
        private string _csv="";
        public MovingCoilInspectorWindow(PhysicalAssemblyRun run,PhysicalAssemblyRun prior=null)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            _prior=prior;
            if(run.Samples.Count<2) throw new ArgumentException("Actual noninitial moving-coil receipts required.");
            Title="Reciprocal moving-coil transducer / actual cone motion / electrical and mechanical energy";
            Width=1320;
            Height=900;
            var root=new DockPanel();
            var controls=new WrapPanel();
            DockPanel.SetDock(controls,Dock.Top);
            root.Children.Add(controls);
            controls.Children.Add(_part);
            foreach(var part in run.Document.Components.Where(p=>p.Analog?.MovingCoil!=null)) _part.Items.Add(part.Id);
            if(_part.Items.Count==0) throw new ArgumentException("No independent moving coil in actual run.");
            _part.SelectedIndex=0;
            _endpoint.Maximum=run.Samples.Count-1;
            _endpoint.Value=_endpoint.Maximum;
            controls.Children.Add(_endpoint);
            controls.Children.Add(_quantity);
            _quantity.ItemsSource=Enum.GetValues<MovingCoilQuantity>();
            _quantity.SelectedItem=MovingCoilQuantity.Position;
            Button(controls,"Actual interval / physical cone position",Interval);
            Button(controls,"Actual trace",Trace);
            Button(controls,"Observed near-rest windows / explicit thresholds",()=> {var r=new MovingCoilQuietWindows(_run,Id(),1e-5,1e-3,1e-3,1,.01);Show(r.Describe(),r.Csv());});
            Button(controls,"Actual five-state endpoint",()=> {var r=new MovingCoilSnapshot(_run,Id(),Index());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent finite cavity pressure/flow",()=> {var r=new MovingCoilCavityReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent coil heat and entropy",()=> {var r=new MovingCoilThermalReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent winding/electrical work budget",()=> {var r=new MovingCoilElectricalBudget(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Separate harmonic back-volume load",()=> {var r=new MovingCoilCavityCurve(Part().Analog.MovingCoil,1,20000,201,.01);Show(r.Describe(),r.Csv());});
            Button(controls,"Independent mechanical force-work budget",()=> {var r=new MovingCoilMechanicalBudget(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent two-terminal charge/work",()=> {var r=new MovingCoilPortReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Conditional pre-solve vector field",()=> {var r=new MovingCoilInitialFlow(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Local drive derivative comparison",()=> {var r=new MovingCoilDerivativeReview(_run,Id(),Index(),1e-4);Show(r.Describe(),r.Csv());});
            Button(controls,"Actual moving geometry / independent area",()=> {var r=new MovingCoilGeometryReview(_run,Id(),Index());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent electrical/force/heat equations",()=> {var r=new MovingCoilIndependentReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Actual state energy inventory",()=> {var r=new MovingCoilInventory(_run,Id(),Index());Show(r.Describe(),r.Csv());});
            Button(controls,"Explicit pre-solve stores",()=> {var r=new MovingCoilInventory(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent store differences",()=>Show(new MovingCoilStoreReview(_run,Id(),Index()).Describe(),""));
            Button(controls,"Actual support margins",()=> {var r=new MovingCoilSupportReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Device energy window",()=> {var r=new MovingCoilHistory(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Running device energy",()=> {var r=new MovingCoilCumulativeReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Supported whole-graph energy",()=> {var r=new MovingCoilNetworkReview(_run);Show(r.Describe(),r.Csv());});
            Button(controls,"Actual source work and absorption",()=> {var r=new MovingCoilSourceReview(_run);Show(r.Describe(),r.Csv());});
            Button(controls,"Actual source/chamber edges",()=> {var r=new MovingCoilClockReview(_run);Show(r.Describe(),r.Csv());});
            Button(controls,"Actual node topology",()=> {var r=new MovingCoilTopologyReview(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Fixed basket and electrical pins",()=> {var r=new MovingCoilPackageReview(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Actual whole lead-axis gaps",()=> {var r=new IcCircuitLeadGeometry(Part().Analog.Package);Show(r.Describe(),r.Csv());});
            Button(controls,"Independent coefficient evidence",()=> {var r=new MovingCoilEvidenceReview(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Actual-state local drive partials",()=> {var r=new MovingCoilLocalReview(_run,Id(),Index());Show(r.Describe(),r.Csv());});
            Button(controls,"Separate convex suspension curve",()=> {var r=new MovingCoilForceCurve(Part().Analog.MovingCoil,Temperature(),101);Show(r.Describe(),r.Csv());});
            Button(controls,"Actual amplifier/speaker shared node",()=> {var r=new MovingCoilAudioReview(_run,Id(),"audio.opamp");Show(r.Describe(),r.Csv());});
            Button(controls,"Retained exact-time refinement",Refinement);
            controls.Children.Add(new TextBlock {Text="Projection fundamental Hz",VerticalAlignment=VerticalAlignment.Center});
            controls.Children.Add(_frequency);
            Button(controls,"Actual trace projections f,2f,3f",Projection);
            Button(controls,"Separate centered RMS AC 10..20000 Hz",Ac);
            Button(controls,"Export fixed basket envelope OBJ",()=>Save("moving-coil-envelope.obj","OBJ|*.obj",new IcPackageMesh(Part().Analog.Package).Obj(Part().Pose)));
            Button(controls,"Export fixed electrical package SVG",()=>Save("moving-coil-package.svg","SVG|*.svg",IcPackageDrawing.Svg(Part().Analog.Package)));
            Button(controls,"Export visible CSV",()=> {if(string.IsNullOrEmpty(_csv)) throw new ArgumentException("Choose a CSV report first.");Save("moving-coil-evidence.csv","CSV|*.csv",_csv);});
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual current/cone/thermal traces",Content=_plot});
            tabs.Items.Add(new TabItem {Header="Fixed basket / actually displaced cone",Content=_view});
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
        private string Id() => _part.SelectedItem as string??throw new ArgumentException("Choose exact actual speaker component.");
        private int Index() => (int)Math.Round(_endpoint.Value);
        private AssemblyComponent Part() => _run.Document.Components.Single(p=>p.Id==Id());
        private double Temperature() => _run.Samples[Index()].State(_run.Layout,Part(),MovingCoilModel.Temperature);
        private void Interval()
        {
            var r=new MovingCoilInterval(_run,Id(),Index());
            _view.SetAssembly(MovingCoilVisual.Create(Part(),_run,_run.Samples[Index()],true),Part().Span*1.7,
                "Fixed basket and electrical terminals; cone/coil translated by actual solved displacement in metres, not amplitude-normalized animation. Coil color uses actual kelvin. Displayed turns, spokes and cone shape are explanatory and do not calibrate force, inductance, piston area or sound pressure.");
            Show(r.Describe(),new MovingCoilHistory(_run,Id(),Index()-1,Index()).Csv());
        }
        private void Trace()
        {
            var r=new MovingCoilTrace(_run,Id(),(MovingCoilQuantity)_quantity.SelectedItem);
            _plot.Set(r);
            Show(r.Describe(),r.Csv());
        }
        private void Projection()
        {
            if(!double.TryParse(_frequency.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double hz)||!double.IsFinite(hz)||hz<=0) throw new ArgumentException("Explicit positive finite projection frequency required.");
            var r=new MovingCoilProjection(_run,Id(),(MovingCoilQuantity)_quantity.SelectedItem,new[] {hz,2*hz,3*hz});
            Show(r.Describe(),r.Csv());
        }
        private void Ac()
        {
            var r=new MovingCoilAcCurve(Part().Analog.MovingCoil,10,20000,201,Temperature(),.1,.2);
            Show(r.Describe(),r.Csv());
        }
        private void Refinement()
        {
            if(_prior==null) throw new ArgumentException("No prior retained trajectory; review launches no solver.");
            var coarse=_prior.Document.Step>_run.Document.Step?_prior:_run;
            var fine=ReferenceEquals(coarse,_prior)?_run:_prior;
            var r=new MovingCoilRefinementReview(coarse,fine,Id());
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
            catch(Exception error) {MessageBox.Show(this,error.Message,"Moving-coil evidence request refused",MessageBoxButton.OK,MessageBoxImage.Warning);}
        }
    }
}
