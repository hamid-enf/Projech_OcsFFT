using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Microsoft.Win32;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class IcCircuitWorkbenchWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly ComboBox _component=new ComboBox {MinWidth=150,Margin=new Thickness(4)};
        private readonly ComboBox _branch=new ComboBox {MinWidth=190,Margin=new Thickness(4)};
        private readonly ComboBox _pin=new ComboBox {MinWidth=80,Margin=new Thickness(4)};
        private readonly ComboBox _quantity=new ComboBox {MinWidth=120,Margin=new Thickness(4)};
        private readonly Slider _endpoint=new Slider {Minimum=1,TickFrequency=1,IsSnapToTickEnabled=true,Width=200,Margin=new Thickness(4)};
        private readonly TextBox _frequency=new TextBox {Text="1000",Width=80,Margin=new Thickness(4)};
        private readonly TextBox _load=new TextBox {Text="10000",Width=80,Margin=new Thickness(4)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,FontFamily=new System.Windows.Media.FontFamily("Consolas"),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly ComponentAssemblyViewport _view=new ComponentAssemblyViewport();
        private readonly IcCircuitTracePlot _plot=new IcCircuitTracePlot();
        private readonly CheckBox _current=new CheckBox {Content="Color relative |current| (otherwise heat)",IsChecked=true,Margin=new Thickness(4)};
        private readonly CheckBox _fields=new CheckBox {Content="Show actual declared capacitors",IsChecked=true,Margin=new Thickness(4)};
        private readonly IcCircuitSchematicPlot _schematic=new IcCircuitSchematicPlot();
        private string _csv="";
        public IcCircuitWorkbenchWindow(PhysicalAssemblyRun run)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            if(run.Samples.Count<2) throw new ArgumentException("At least one accepted interval required for actual branch circuit view.");
            Title="Physical IC equivalent circuit / all registered functions / explicit model limits";
            Width=1380;
            Height=900;
            var root=new DockPanel();
            var controls=new WrapPanel();
            DockPanel.SetDock(controls,Dock.Top);
            root.Children.Add(controls);
            controls.Children.Add(_component);
            foreach(var part in run.Document.Components.Where(p=>p.Analog?.GeneralIc!=null)) _component.Items.Add(part.Id);
            if(_component.Items.Count==0) throw new ArgumentException("Actual general IC component required.");
            _component.SelectedIndex=0;
            _endpoint.Maximum=run.Samples.Count-1;
            _endpoint.Value=_endpoint.Maximum;
            controls.Children.Add(_endpoint);
            controls.Children.Add(_current);
            controls.Children.Add(_fields);
            Button(controls,"Actual circuit",Circuit);
            Button(controls,"Branch energies",()=> {var r=new IcCircuitEnergy(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Physical groups",()=> {var r=new IcCircuitGroups(Graph());Show(r.Describe(),r.Csv());});
            Button(controls,"All-pin charge/work",()=> {var r=new IcCircuitPortReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Circuit source work",()=> {var r=new IcCircuitSourceReview(_run);Show(r.Describe(),r.Csv());});
            Button(controls,"Whole network energy",()=> {var r=new IcCircuitNetworkReview(_run);Show(r.Describe(),r.Csv());});
            Button(controls,"Running energy",()=> {var r=new IcCircuitCumulativeReview(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Actual topology",()=> {var r=new IcCircuitTopologyReview(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Source/chamber clock",()=> {var r=new IcCircuitClockReview(_run);Show(r.Describe(),r.Csv());});
            Button(controls,"Physical coefficient evidence",()=> {var r=new IcCircuitEvidenceReview(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Pin current partitions",()=> {var r=new IcCircuitPinBalance(Graph());Show(r.Describe(),r.Csv());});
            Button(controls,"Package top drawing SVG",()=>Save("actual-package-top.svg","SVG|*.svg",IcPackageDrawing.Svg(Part().Analog.Package)));
            Button(controls,"Finite load grid",LoadSweep);
            Button(controls,"Separate unit-heat thermal response",()=> {var r=new IcCircuitThermalResponse(Part().Analog.GeneralIc,Positive(_frequency),Complex.One,Complex.Zero);Show(r.Describe(),r.Csv());});
            Button(controls,"Separate noise grid comparison",()=> {var r=new IcNoiseQuadratureReview(Graph(),Pin(),"VSS",10,1e6,21,Loads());Show(r.Describe(),r.Csv());});
            Button(controls,"Hypothetical isolated pin charge sharing",()=> {var pins=Graph().Pins.Where(p=>p!="VSS"&&p!="VDD").Take(2).ToArray();var r=new IcCircuitChargeSharing(Graph(),pins);Show(r.Describe(),r.Csv());});
            Button(controls,"Fixed package",()=> {var r=new IcCircuitPackageReview(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Full lead-axis clearance",()=> {var r=new IcCircuitLeadGeometry(Part().Analog.Package);Show(r.Describe(),r.Csv());});
            Button(controls,"World package pose",()=> {var r=new IcPackageFrame(Part());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent capacitor identities",()=> {var r=new IcCircuitFieldIdentity(_run,Id(),Index());Show(r.Describe(),r.Csv());});
            Button(controls,"Independent thermal equation",()=> {var r=new IcCircuitThermalIdentity(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Initial fields (no solve)",()=> {var r=new IcCircuitInitialFields(_run.Document,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Actual branch statistics",()=> {var r=new IcCircuitBranchStatistics(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"Used command exposures",()=> {var r=new IcCircuitCommandExposure(_run,Id());Show(r.Describe(),r.Csv());});
            Button(controls,"First vs selected interval",()=> {var r=new IcCircuitComparison(new IcCircuitGraph(_run,Id(),1),Graph());Show(r.Describe(),r.Csv());});
            Button(controls,"Mesh topology",()=> {var r=new IcMeshTopologyReview(new IcPackageMesh(Part().Analog.Package));Show(r.Describe(),r.Csv());});
            Button(controls,"Assembly package proximity",()=> {var r=new IcPackageBroadPhase(_run.Document);Show(r.Describe(),r.Csv());});
            Button(controls,"Export integrity-tagged evidence ZIP",ExportBundle);
            Button(controls,"Mesh inventory",()=> {var r=new IcPackageMesh(Part().Analog.Package);Show(r.Describe(),"");});
            Button(controls,"Export actual package OBJ",()=>Save("physical-ic-package.obj","OBJ|*.obj",new IcPackageMesh(Part().Analog.Package).Obj(Part().Pose)));
            Button(controls,"Export branch schematic SVG",()=>Save("actual-ic-branches.svg","SVG|*.svg",IcCircuitSchematicSvg.Write(Graph())));
            Button(controls,"Capacitance matrix",()=> {var r=new IcCircuitCapacitance(Graph());Show(r.Describe(),r.Csv());});
            Button(controls,"Fixed-coefficient derivatives",()=> {var r=new IcCircuitBranchSensitivity(Graph());Show(r.Describe(),r.Csv());});
            controls.Children.Add(_branch);
            foreach(var q in Enum.GetValues<IcCircuitQuantity>()) _quantity.Items.Add(q);
            _quantity.SelectedIndex=0;
            controls.Children.Add(_quantity);
            Button(controls,"Actual branch trace",Trace);
            controls.Children.Add(_pin);
            controls.Children.Add(new TextBlock {Text="Separate Hz / noiseless shunt ohm",VerticalAlignment=VerticalAlignment.Center});
            controls.Children.Add(_frequency);
            controls.Children.Add(_load);
            Button(controls,"Separate port/branch complex power",()=> {var g=Graph();var v=g.Pins.ToDictionary(p=>p,p=>p==Pin()?Complex.One:Complex.Zero);var r=new IcCircuitPassivity(g,Positive(_frequency),v);Show(r.Describe(),r.Csv());});
            Button(controls,"Frozen Y",()=> {var r=new IcCircuitAdmittance(Graph(),Positive(_frequency));Show(r.Describe(),r.Csv());});
            Button(controls,"Frozen effective R to VSS",()=> {var r=new IcCircuitResistance(Graph(),Pin(),"VSS");Show(r.Describe(),r.Csv());});
            Button(controls,"Frozen resistor paths <= 1 Mohm",()=> {var r=new IcCircuitCurrentPaths(Graph(),Pin(),"VSS",1e6);Show(r.Describe(),r.Csv());});
            Button(controls,"Resistor-only noise",Noise);
            Button(controls,"Leading 90% resistor-noise budget",()=> {var n=new IcCircuitNoise(Graph(),Pin(),"VSS",Positive(_frequency),Loads());var r=new IcCircuitNoiseBudget(n,.9);Show(r.Describe(),r.Csv());});
            Button(controls,"Correlated resistor-noise spectrum",Covariance);
            Button(controls,"Resistor noise 10 Hz–1 MHz",NoiseSweep);
            Button(controls,"Unit local peak source via finite shunts",EvaluateLocalLoading);
            Button(controls,"All general IC source coverage",()=> {var r=new IcPhysicalFamilyAtlas();Show(r.Describe(),r.Csv());});
            Button(controls,"Export displayed CSV",()=> {if(string.IsNullOrEmpty(_csv)) throw new ArgumentException("Current report has no CSV inventory.");Save("actual-ic-circuit.csv","CSV|*.csv",_csv);});
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual branch die / schematic topology, NOT manufacturer layout",Content=_view});
            tabs.Items.Add(new TabItem {Header="Actual branch trace",Content=_plot});
            tabs.Items.Add(new TabItem {Header="Actual equivalent schematic",Content=new ScrollViewer {Content=_schematic,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
            var grid=new Grid();
            grid.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            grid.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            grid.Children.Add(tabs);
            Grid.SetRow(_report,1);
            grid.Children.Add(_report);
            root.Children.Add(grid);
            Content=root;
            _component.SelectionChanged+=(_,__)=>Guard(Select);
            _endpoint.ValueChanged+=(_,__)=>Guard(Circuit);
            _current.Checked+=(_,__)=>Guard(Circuit);
            _current.Unchecked+=(_,__)=>Guard(Circuit);
            _fields.Checked+=(_,__)=>Guard(Circuit);
            _fields.Unchecked+=(_,__)=>Guard(Circuit);
            Select();
        }
        private string Id() => (string)_component.SelectedItem;
        private string Pin() => _pin.SelectedItem as string??throw new ArgumentException("Choose exact non-VSS actual terminal.");
        private int Index() => (int)Math.Round(_endpoint.Value);
        private AssemblyComponent Part() => _run.Document.Components.Single(p=>p.Id==Id());
        private IcCircuitGraph Graph() => new IcCircuitGraph(_run,Id(),Index());
        private void Select()
        {
            var graph=Graph();
            _branch.ItemsSource=graph.Elements.Select(e=>e.Id).ToArray();
            _branch.SelectedIndex=0;
            _pin.ItemsSource=graph.Pins.Where(p=>p!="VSS").ToArray();
            _pin.SelectedIndex=0;
            Circuit();
        }
        private void Circuit()
        {
            var graph=Graph();
            _view.SetAssembly(IcCircuitVisual.Create(Part(),_run,Index(),_current.IsChecked==true,_fields.IsChecked==true),Part().Span*1.3,
                "Actual reconstructed resistor/capacitor/bias branches. Relative color normalization is per endpoint. Routing is explanatory, not silicon geometry; currents use the PRECEDING interval command.");
            _schematic.Set(graph);
            Show(graph.Describe(),graph.Csv());
        }
        private void Trace()
        {
            var trace=new IcCircuitTrace(_run,Id(),_branch.SelectedItem as string??throw new ArgumentException("Exact branch required."),(IcCircuitQuantity)_quantity.SelectedItem);
            _plot.Set(trace);
            Show(trace.Describe(),trace.Csv());
        }
        private System.Collections.Generic.Dictionary<string,double> Loads() => Graph().Pins.Where(p=>p!="VSS").ToDictionary(p=>p,p=>Positive(_load));
        private void Noise()
        {
            var r=new IcCircuitNoise(Graph(),Pin(),"VSS",Positive(_frequency),Loads());
            Show(r.Describe(),r.Csv());
        }
        private void Covariance()
        {
            var r=new IcCircuitNoiseCovariance(Graph(),"VSS",Positive(_frequency),Loads());
            Show(r.Describe(),r.Csv());
        }
        private void NoiseSweep()
        {
            var r=new IcCircuitNoiseSweep(Graph(),Pin(),"VSS",10,1e6,81,Loads());
            Show(r.Describe(),r.Csv());
        }
        private void EvaluateLocalLoading()
        {
            var terms=Graph().Pins.Where(p=>p!="VSS").Select(p=>new GeneralIcLocalTermination(p,Positive(_load),p==Pin()?Complex.One:Complex.Zero)).ToArray();
            var r=new IcCircuitLoadedResponse(Graph(),"VSS",Positive(_frequency),terms);
            Show(r.Describe(),r.Csv());
        }
        private static double Positive(TextBox box)
        {
            if(!double.TryParse(box.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double v)||!double.IsFinite(v)||v<=0) throw new ArgumentException("Finite explicit positive coefficient required.");
            return v;
        }
        private void Show(string report,string csv) {_report.Text=report;_csv=csv;}
        private void LoadSweep()
        {
            string receiving=Pin();
            string driving=Graph().Pins.FirstOrDefault(p=>p!="VSS"&&p!=receiving)??throw new ArgumentException("A distinct driving pin is required.");
            var r=new IcCircuitLoadSweep(Graph(),driving,receiving,"VSS",Positive(_frequency),Positive(_load),10,1e6,41);
            Show(r.Describe(),r.Csv());
        }
        private void ExportBundle()
        {
            var bundle=new IcCircuitExportBundle(_run,Id(),Index());
            var dialog=new SaveFileDialog {FileName="actual-physical-ic-evidence.zip",Filter="ZIP|*.zip"};
            if(dialog.ShowDialog(this)!=true) return;
            using var stream=new FileStream(dialog.FileName,FileMode.Create,FileAccess.Write);
            using var zip=new System.IO.Compression.ZipArchive(stream,System.IO.Compression.ZipArchiveMode.Create);
            foreach(var file in bundle.Files)
            {
                var entry=zip.CreateEntry(file.Key,System.IO.Compression.CompressionLevel.Optimal);
                using var writer=new StreamWriter(entry.Open(),new System.Text.UTF8Encoding(false));
                writer.Write(file.Value);
            }
            Show("Exported explicit actual equivalent-circuit evidence. SHA256 is integrity, not manufacturer authenticity. No solver was run.","");
        }
        private void Save(string name,string filter,string content)
        {
            var dialog=new SaveFileDialog {FileName=name,Filter=filter};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,content);
        }
        private void Button(Panel panel,string caption,Action action)
        {
            var button=new Button {Content=caption,Padding=new Thickness(5),Margin=new Thickness(3)};
            button.Click+=(_,__)=>Guard(action);
            panel.Children.Add(button);
        }
        private void Guard(Action action)
        {
            try {action();}
            catch(Exception error) {MessageBox.Show(this,error.Message,"Physical circuit request refused",MessageBoxButton.OK,MessageBoxImage.Warning);}
        }
    }
}
