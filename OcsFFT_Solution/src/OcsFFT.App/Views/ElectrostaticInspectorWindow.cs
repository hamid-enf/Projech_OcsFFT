using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Microsoft.Win32;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class ElectrostaticInspectorWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly PhysicalAssemblyRun _prior;
        private readonly ComboBox _component=new ComboBox {MinWidth=170,Margin=new Thickness(3)};
        private readonly ComboBox _quantity=new ComboBox {MinWidth=170,Margin=new Thickness(3)};
        private readonly Slider _endpoint=new Slider {Minimum=0,TickFrequency=1,IsSnapToTickEnabled=true,MinWidth=200,Margin=new Thickness(3)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        private readonly ElectrostaticTracePlot _plot=new ElectrostaticTracePlot();
        private readonly ComponentAssemblyViewport _view=new ComponentAssemblyViewport();
        private string Id => _component.SelectedItem as string??throw new ArgumentException("Select actual electrostatic component.");
        private int Endpoint => (int)_endpoint.Value;
        public ElectrostaticInspectorWindow(PhysicalAssemblyRun run,PhysicalAssemblyRun prior=null)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            _prior=prior;
            var parts=run.Document.Components.Where(p=>p.Analog?.Electrostatic!=null).Select(p=>p.Id).ToArray();
            if(parts.Length==0||run.Samples.Count<2) throw new ArgumentException("Retained actual coupled electrostatic intervals required.");
            Title="Actual reciprocal electrostatic / electrical and mechanical work / dielectric / heat";
            Width=1320;
            Height=850;
            MinWidth=980;
            MinHeight=600;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            _component.ItemsSource=parts;
            _component.SelectedIndex=0;
            _quantity.ItemsSource=Enum.GetValues<ElectrostaticQuantity>();
            _quantity.SelectedIndex=0;
            _endpoint.Maximum=run.Samples.Count-1;
            _endpoint.Value=run.Samples.Count-1;
            var root=new DockPanel {Margin=new Thickness(6)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var panel=new StackPanel {Width=350};
            var scroll=new ScrollViewer {Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            Label(panel,"Actual reference component",_component);
            Label(panel,"Actual retained quantity",_quantity);
            Label(panel,"Retained endpoint index",_endpoint);
            Add(panel,"Export independent endpoint-store report",()=>Export(Stores().Describe(),"electrostatic-stores.txt"));
            Add(panel,"Export independent topology CSV",()=>Export(new ElectrostaticTopologyReview(_run.Document,Id).Csv(),"electrostatic-topology.csv"));
            Add(panel,"Actual reciprocal terminal charge inventory",()=>Show(new ElectrostaticChargeReview(_run,Id).Describe()));
            Add(panel,"Independent dielectric RC receipts",()=>Show(new ElectrostaticDielectricReview(_run,Id).Describe()));
            Add(panel,"Convex spring energy and force",()=>Show(Spring().Describe()));
            Add(panel,"Export reciprocal charge CSV",()=>Export(new ElectrostaticChargeReview(_run,Id).Csv(),"electrostatic-charge.csv"));
            Add(panel,"Export dielectric RC CSV",()=>Export(new ElectrostaticDielectricReview(_run,Id).Csv(),"electrostatic-dielectric.csv"));
            Add(panel,"Export convex spring CSV",()=>Export(Spring().Csv(),"electrostatic-spring.csv"));
            Add(panel,"Export endpoint-store inventory CSV",()=>Export(Stores().Csv(),"electrostatic-stores.csv"));
            Add(panel,"Actual mechanical work and reciprocal coupling",()=>Show(new ElectrostaticMechanicalReview(_run,Id).Describe()));
            Add(panel,"Actual-point analytic equation derivatives",()=>Show(new ElectrostaticDerivativeReview(_run,Id,Math.Max(1,Endpoint)).Describe()));
            Add(panel,"Actual local step/time-scale ratios",()=>Show(new ElectrostaticTimeScaleReview(_run,Id).Describe()));
            Add(panel,"Export actual mechanical work CSV",()=>Export(new ElectrostaticMechanicalReview(_run,Id).Csv(),"electrostatic-mechanical.csv"));
            Add(panel,"Export equation derivative CSV",()=>Export(new ElectrostaticDerivativeReview(_run,Id,Math.Max(1,Endpoint)).Csv(),"electrostatic-derivatives.csv"));
            Add(panel,"Export step/time-scale CSV",()=>Export(new ElectrostaticTimeScaleReview(_run,Id).Csv(),"electrostatic-time-scales.csv"));
            Add(panel,"Actual time-weighted window metrics",()=>Show(new ElectrostaticWindowMetrics(_run,Id).Describe()));
            Add(panel,"Actual mechanical / chamber boundary receipts",()=>Show(new ElectrostaticBoundaryReview(_run,Id).Describe()));
            Add(panel,"Fixed-state declared coefficient sensitivities",()=>Show(Sensitivity().Describe()));
            Add(panel,"Declared ideal-voltage static force balance",()=>Show(Static().Describe()));
            Add(panel,"Actual retained state drift",()=>Show(Drift().Describe()));
            Add(panel,"Export actual window metrics CSV",()=>Export(new ElectrostaticWindowMetrics(_run,Id).Csv(),"electrostatic-window-metrics.csv"));
            Add(panel,"Export actual boundary receipts CSV",()=>Export(new ElectrostaticBoundaryReview(_run,Id).Csv(),"electrostatic-boundaries.csv"));
            Add(panel,"Export fixed-state sensitivities CSV",()=>Export(Sensitivity().Csv(),"electrostatic-sensitivity.csv"));
            Add(panel,"Export declared static force balance CSV",()=>Export(Static().Csv(),"electrostatic-static.csv"));
            Add(panel,"Export actual state drift CSV",()=>Export(Drift().Csv(),"electrostatic-drift.csv"));
            Add(panel,"Actual independent transducer assembly inventory",()=>Show(new ElectrostaticAssemblyInventory(_run).Describe()));
            Add(panel,"Local reciprocal transfer / passive conductance identities",()=>Show(Reciprocity().Describe()));
            Add(panel,"Export actual transducer assembly CSV",()=>Export(new ElectrostaticAssemblyInventory(_run).Csv(),"electrostatic-assembly.csv"));
            Add(panel,"Export local reciprocity identities CSV",()=>Export(Reciprocity().Csv(),"electrostatic-reciprocity.csv"));
            Add(panel,"Actual signed variable-gap field-work remainder",()=>Show(new ElectrostaticFieldReview(_run,Id).Describe()));
            Add(panel,"Gap capacitance / polarity / coenergy identities",()=>Show(Capacitance().Describe()));
            Add(panel,"Export signed gap-field work CSV",()=>Export(new ElectrostaticFieldReview(_run,Id).Csv(),"electrostatic-field.csv"));
            Add(panel,"Export capacitance-law identities CSV",()=>Export(Capacitance().Csv(),"electrostatic-capacitance.csv"));
            Add(panel,"Actual interval equations / energy",()=>Show(Interval().Describe()));
            Add(panel,"Actual complete history / energy",()=>Show(History().Describe()));
            Add(panel,"Independent law / charge / energy equations",()=>Show(Independent().Describe()));
            Add(panel,"Full external circuit energy",()=>Show(Network().Describe()));
            Add(panel,"Actual internal three-path heat / entropy",()=>Show(Thermal().Describe()));
            Add(panel,"Actual endpoint stores / telescoping",()=>Show(Stores().Describe()));
            Add(panel,"Independent swept-lead clearance",()=>Show(Geometry().Describe()));
            Add(panel,"Actual support margins",()=>Show(Support().Describe()));
            Add(panel,"Exact model / package attribution",()=>Show(new ElectrostaticEvidenceReview(_run.Document,Id).Describe()));
            Add(panel,"Independent fixed frame and moving electrode",()=>Show(new ElectrostaticPackageReview(_run.Document,Id).Describe()));
            Add(panel,"Actual all-pin / reference-invariant power",()=>Show(new ElectrostaticPortReview(_run,Id,10).Describe()));
            Add(panel,"Export all-pin power review CSV",()=>Export(new ElectrostaticPortReview(_run,Id,10).Csv(),"electrostatic-ports.csv"));
            Add(panel,"Actual graph topology",()=>Show(new ElectrostaticTopologyReview(_run.Document,Id).Describe()));
            Add(panel,"Actual prescribed source programs",()=>Show(new ElectrostaticSourceReview(_run).Describe()));
            Add(panel,"Actual hybrid clock / edge alignment",()=>Show(new ElectrostaticClockReview(_run).Describe()));
            Add(panel,"Local admittance context",()=>Show(Frequency().Local.Describe()));
            Add(panel,"Retained coarse/fine comparison (no solve)",()=>Show(Refinement().Describe()));
            Add(panel,"Export selected trace CSV",()=>Export(Trace().Csv(),"electrostatic-trace.csv"));
            Add(panel,"Export interval history CSV",()=>Export(History().Csv(),"electrostatic-energy.csv"));
            Add(panel,"Export independent dimensioned summary CSV",()=>Export(Independent().MetricsCsv(),"electrostatic-independent-metrics.csv"));
            Add(panel,"Export independent equations CSV",()=>Export(Independent().Csv(),"electrostatic-independent.csv"));
            Add(panel,"Export complete circuit energy CSV",()=>Export(Network().Csv(),"electrostatic-network.csv"));
            Add(panel,"Export electrode/suspension heat / entropy CSV",()=>Export(Thermal().Csv(),"electrostatic-thermal.csv"));
            Add(panel,"Export independent geometry CSV",()=>Export(Geometry().Csv(),"electrostatic-geometry.csv"));
            Add(panel,"Export support inventory CSV",()=>Export(Support().Csv(),"electrostatic-support.csv"));
            Add(panel,"Export local admittance CSV",()=>Export(Frequency().Csv(),"electrostatic-local-admittance.csv"));
            Add(panel,"Export full model-only JSON",()=>Export(ElectrostaticJson.Write(Part().Analog.Electrostatic),"electrostatic-model.json"));
            Add(panel,"Export full actual graph JSON",()=>Export(PhysicalAssemblyJson.Write(_run.Document),"electrostatic-graph.json"));
            Add(panel,"Export current report",()=>Export(_report.Text,"electrostatic-report.txt"));
            panel.Children.Add(new TextBlock {
                Text="All reports consume retained states and receipts. No report starts a solver. Moving-plate tint uses actual temperature and dielectric absorption on declared support scales. Clamp and electrical leads remain fixed; moving plate position uses actual gap closure without normalization. Package dimensions do not calibrate coupling, stiffness, mass or thermal coefficients. No commercial precision, damage, noise, ppm drift or stability grade is implied.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)
            });
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual retained trace",Content=_plot});
            tabs.Items.Add(new TabItem {Header="Independent package / explanatory section",Content=_view});
            tabs.Items.Add(new TabItem {Header="Actual equations / reports",Content=_report});
            root.Children.Add(tabs);
            _component.SelectionChanged+=(_,__)=>Refresh();
            _quantity.SelectionChanged+=(_,__)=>Refresh();
            _endpoint.ValueChanged+=(_,__)=>Refresh();
            Refresh();
        }
        private AssemblyComponent Part() => _run.Document.Components.Single(p=>p.Id==Id);
        private ElectrostaticInterval Interval() => new ElectrostaticInterval(_run,Id,Math.Max(1,Endpoint));
        private ElectrostaticHistory History() => new ElectrostaticHistory(_run,Id);
        private ElectrostaticIndependentReview Independent() => new ElectrostaticIndependentReview(_run,Id);
        private ElectrostaticNetworkReview Network() => new ElectrostaticNetworkReview(_run);
        private ElectrostaticSupportReview Support() => new ElectrostaticSupportReview(_run,Id);
        private ElectrostaticTrace Trace() => new ElectrostaticTrace(_run,Id,(ElectrostaticQuantity)_quantity.SelectedItem);
        private ElectrostaticThermalReview Thermal() => new ElectrostaticThermalReview(_run,Id);
        private ElectrostaticStoreInventory Stores() => new ElectrostaticStoreInventory(_run,Id);
        private ElectrostaticGeometryReview Geometry() => new ElectrostaticGeometryReview(_run.Document,Id);
        private ElectrostaticSpringReview Spring()
        {
            var m=Part().Analog.Electrostatic;
            return new ElectrostaticSpringReview(m,Enumerable.Range(-9,19).Select(i=>m.V("maximumPosition")*i/10));
        }
        private ElectrostaticSensitivityReview Sensitivity()
            => new ElectrostaticSensitivityReview(_run,Id,Math.Max(1,Endpoint),new[] {"gapFarads","parasiticFarads","restGap","mass","spring","cubicSpring","internalDamping","externalDamping","absorptionOhms","absorptionFarads","thermalCapacity"});
        private ElectrostaticStaticReview Static()
        {
            var p=new ElectrostaticSnapshotReview(_run,Id,Endpoint);
            return new ElectrostaticStaticReview(Part().Analog.Electrostatic,p.Volts,Part().Drive.At(p.Seconds),Enumerable.Range(-9,19).Select(i=>Part().Analog.Electrostatic.V("maximumPosition")*i/10));
        }
        private ElectrostaticWindowDriftReview Drift()
            => new ElectrostaticWindowDriftReview(_run,Id,0,_run.Samples.Count-1);
        private ElectrostaticReciprocityReview Reciprocity()
            => new ElectrostaticReciprocityReview(_run,Id,Endpoint,new double[] {0,.1,1,10,100,500,1000,10000});
        private ElectrostaticCapacitanceReview Capacitance()
        {
            var m=Part().Analog.Electrostatic;
            var point=new ElectrostaticSnapshotReview(_run,Id,Endpoint);
            return new ElectrostaticCapacitanceReview(m,point.Volts,Enumerable.Range(-9,19).Select(i=>m.V("maximumPosition")*i/10));
        }
        private ElectrostaticFrequencyReview Frequency()
            => new ElectrostaticFrequencyReview(_run,Id,Endpoint,new double[] {.1,1,10,100,1000,10000});
        private ElectrostaticRefinementReview Refinement()
        {
            if(_prior==null) throw new ArgumentException("No prior retained actual graph trajectory available. This inspector will not generate one.");
            return _prior.Document.Step>_run.Document.Step?new ElectrostaticRefinementReview(_prior,_run,Id):new ElectrostaticRefinementReview(_run,_prior,Id);
        }
        private void Refresh()
        {
            if(_quantity.SelectedItem==null||_component.SelectedItem==null) return;
            Try(()=>
            {
                var trace=Trace();
                _plot.Set(trace);
                var part=Part();
                _view.SetAssembly(ElectrostaticVisual.Create(part,_run,_run.Samples[Endpoint],true),part.Span*1.7,"Independent fixed clamp and electrical leads. Plate separation follows actual rest gap minus solved displacement in metres; no amplitude normalization. Parallel-electrode construction is explanatory, not a finite-element strain field, acoustic simulation or manufacturer calibration.");
                _report.Text=Interval().Describe()+"\n"+trace.Describe();
                _status.Text="Actual retained endpoint "+Endpoint+" / "+(_run.Samples.Count-1)+"; t="+_run.Samples[Endpoint].Seconds.ToString("G17",CultureInfo.InvariantCulture)+" s. No imposed nominal output clipping or synthetic interpolation.";
            });
        }
        private void Show(string report)
        {
            _report.Text=report;
            _status.Text="Report reconstructed from actual retained graph / declared law; no solver launched.";
        }
        private static TextBox Input(string text) => new TextBox {Text=text,Margin=new Thickness(3)};
        private static void Label(Panel panel,string label,UIElement field)
        {
            panel.Children.Add(new TextBlock {Text=label,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(3)});
            panel.Children.Add(field);
        }
        private void Add(Panel panel,string title,Action action)
        {
            var button=new Button {Content=title,Margin=new Thickness(3),Padding=new Thickness(5)};
            button.Click+=(_,__)=>Try(action);
            panel.Children.Add(button);
        }
        private void Try(Action action)
        {
            try {action();}
            catch(Exception error) {_status.Text=error.Message;}
        }
        private void Export(string text,string filename)
        {
            var dialog=new SaveFileDialog {FileName=filename,Filter="Data files|*.csv;*.json;*.txt|All files|*.*"};
            if(dialog.ShowDialog(this)!=true) return;
            File.WriteAllText(dialog.FileName,text);
            _status.Text="Exported "+dialog.FileName+"; physical validation remains separate.";
        }
    }
}
