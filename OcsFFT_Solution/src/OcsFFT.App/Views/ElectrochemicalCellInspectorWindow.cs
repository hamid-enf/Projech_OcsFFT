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
    internal sealed class ElectrochemicalCellInspectorWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly PhysicalAssemblyRun _prior;
        private readonly ComboBox _component=new ComboBox {MinWidth=170,Margin=new Thickness(3)};
        private readonly ComboBox _quantity=new ComboBox {MinWidth=170,Margin=new Thickness(3)};
        private readonly Slider _endpoint=new Slider {Minimum=0,TickFrequency=1,IsSnapToTickEnabled=true,MinWidth=200,Margin=new Thickness(3)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        private readonly ElectrochemicalCellTracePlot _plot=new ElectrochemicalCellTracePlot();
        private readonly ComponentAssemblyViewport _view=new ComponentAssemblyViewport();
        private string Id => _component.SelectedItem as string??throw new ArgumentException("Select actual electrochemical-cell component.");
        private int Endpoint => (int)_endpoint.Value;
        public ElectrochemicalCellInspectorWindow(PhysicalAssemblyRun run,PhysicalAssemblyRun prior=null)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            _prior=prior;
            var parts=run.Document.Components.Where(p=>p.Analog?.ElectrochemicalCell!=null).Select(p=>p.Id).ToArray();
            if(parts.Length==0||run.Samples.Count<2) throw new ArgumentException("Retained actual finite-charge cell intervals required.");
            Title="Actual finite-charge cell / chemical and electrical work / polarization / heat";
            Width=1320;
            Height=850;
            MinWidth=980;
            MinHeight=600;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            _component.ItemsSource=parts;
            _component.SelectedIndex=0;
            _quantity.ItemsSource=Enum.GetValues<ElectrochemicalCellQuantity>();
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
            Add(panel,"Export independent endpoint-store report",()=>Export(Stores().Describe(),"electrochemical-cell-stores.txt"));
            Add(panel,"Export independent topology CSV",()=>Export(new ElectrochemicalCellTopologyReview(_run.Document,Id).Csv(),"electrochemical-cell-topology.csv"));
            Add(panel,"OCV / chemical-energy differential and integral",()=>Show(Chemical().Describe()));
            Add(panel,"Actual electrochemical versus terminal coulombs",()=>Show(new ElectrochemicalCellCoulombReview(_run,Id).Describe()));
            Add(panel,"Independent two-RC relaxation receipts",()=>Show(new ElectrochemicalCellRelaxationReview(_run,Id).Describe()));
            Add(panel,"Actual terminal / OCV decomposition",()=>Show(new ElectrochemicalCellProjectionReview(_run,Id).Describe()));
            Add(panel,"Export chemical integral review CSV",()=>Export(Chemical().Csv(),"cell-chemical-law.csv"));
            Add(panel,"Export actual coulomb accounting CSV",()=>Export(new ElectrochemicalCellCoulombReview(_run,Id).Csv(),"cell-coulombs.csv"));
            Add(panel,"Export two-RC relaxation CSV",()=>Export(new ElectrochemicalCellRelaxationReview(_run,Id).Csv(),"cell-relaxation.csv"));
            Add(panel,"Export actual terminal decomposition CSV",()=>Export(new ElectrochemicalCellProjectionReview(_run,Id).Csv(),"cell-projection.csv"));
            Add(panel,"Export endpoint-store inventory CSV",()=>Export(Stores().Csv(),"cell-stores.csv"));
            Add(panel,"Actual cumulative chemical / electrical work",()=>Show(new ElectrochemicalCellCumulativeReview(_run,Id).Describe()));
            Add(panel,"Actual time-weighted window metrics",()=>Show(new ElectrochemicalCellWindowMetrics(_run,Id).Describe()));
            Add(panel,"Local analytic versus centered derivatives",()=>Show(new ElectrochemicalCellDerivativeReview(_run,Id,Endpoint).Describe()));
            Add(panel,"Actual accepted-step / local time-scale ratios",()=>Show(new ElectrochemicalCellTimeScaleReview(_run,Id).Describe()));
            Add(panel,"Frozen-charge relaxed-polarization load line",()=>Show(LoadLine().Describe()));
            Add(panel,"Fixed-state parameter sensitivities",()=>Show(Sensitivity().Describe()));
            Add(panel,"Export cumulative chemical-work CSV",()=>Export(new ElectrochemicalCellCumulativeReview(_run,Id).Csv(),"cell-cumulative.csv"));
            Add(panel,"Export actual window-metric CSV",()=>Export(new ElectrochemicalCellWindowMetrics(_run,Id).Csv(),"cell-window-metrics.csv"));
            Add(panel,"Export local derivative CSV",()=>Export(new ElectrochemicalCellDerivativeReview(_run,Id,Endpoint).Csv(),"cell-derivatives.csv"));
            Add(panel,"Export actual time-scale ratios CSV",()=>Export(new ElectrochemicalCellTimeScaleReview(_run,Id).Csv(),"cell-time-scales.csv"));
            Add(panel,"Export declared load-line CSV",()=>Export(LoadLine().Csv(),"cell-load-line.csv"));
            Add(panel,"Export fixed-state parameter sensitivity CSV",()=>Export(Sensitivity().Csv(),"cell-sensitivity.csv"));
            Add(panel,"Actual multi-cell charge / temperature spread",()=>Show(new ElectrochemicalCellPackReview(_run).Describe()));
            Add(panel,"Actual multi-cell graph terminal identities",()=>Show(ElectrochemicalCellPair.Describe(_run.Document)));
            Add(panel,"Export actual multi-cell inventory CSV",()=>Export(new ElectrochemicalCellPackReview(_run).Csv(),"cell-pack-inventory.csv"));
            Add(panel,"Actual full-window voltage / charge / thermal drift",()=>Show(new ElectrochemicalCellWindowDriftReview(_run,Id,0,_run.Samples.Count-1).Describe()));
            Add(panel,"Export full-window actual drift CSV",()=>Export(new ElectrochemicalCellWindowDriftReview(_run,Id,0,_run.Samples.Count-1).Csv(),"cell-window-drift.csv"));
            Add(panel,"Export declared reversible support inventory CSV",()=>Export(Chemical().SupportInventoryCsv(),"cell-reversible-support.csv"));
            Add(panel,"Actual interval equations / energy",()=>Show(Interval().Describe()));
            Add(panel,"Actual complete history / energy",()=>Show(History().Describe()));
            Add(panel,"Independent law / charge / energy equations",()=>Show(Independent().Describe()));
            Add(panel,"Full external circuit energy",()=>Show(Network().Describe()));
            Add(panel,"Actual four-channel heat / entropy",()=>Show(Thermal().Describe()));
            Add(panel,"Actual endpoint stores / telescoping",()=>Show(Stores().Describe()));
            Add(panel,"Independent swept-lead clearance",()=>Show(Geometry().Describe()));
            Add(panel,"Actual support margins",()=>Show(Support().Describe()));
            Add(panel,"Exact model / package attribution",()=>Show(new ElectrochemicalCellEvidenceReview(_run.Document,Id).Describe()));
            Add(panel,"Independent fixed prismatic package",()=>Show(new ElectrochemicalCellPackageReview(_run.Document,Id).Describe()));
            Add(panel,"Actual all-pin / reference-invariant power",()=>Show(new ElectrochemicalCellPortReview(_run,Id,10).Describe()));
            Add(panel,"Export all-pin power review CSV",()=>Export(new ElectrochemicalCellPortReview(_run,Id,10).Csv(),"electrochemical-cell-ports.csv"));
            Add(panel,"Actual graph topology",()=>Show(new ElectrochemicalCellTopologyReview(_run.Document,Id).Describe()));
            Add(panel,"Actual prescribed source programs",()=>Show(new ElectrochemicalCellSourceReview(_run).Describe()));
            Add(panel,"Actual hybrid clock / edge alignment",()=>Show(new ElectrochemicalCellClockReview(_run).Describe()));
            Add(panel,"Local admittance context",()=>Show(Frequency().Local.Describe()));
            Add(panel,"Retained coarse/fine comparison (no solve)",()=>Show(Refinement().Describe()));
            Add(panel,"Export selected trace CSV",()=>Export(Trace().Csv(),"electrochemical-cell-trace.csv"));
            Add(panel,"Export interval history CSV",()=>Export(History().Csv(),"electrochemical-cell-energy.csv"));
            Add(panel,"Export independent equations CSV",()=>Export(Independent().Csv(),"electrochemical-cell-independent.csv"));
            Add(panel,"Export complete circuit energy CSV",()=>Export(Network().Csv(),"electrochemical-cell-network.csv"));
            Add(panel,"Export cell heat / entropy CSV",()=>Export(Thermal().Csv(),"electrochemical-cell-thermal.csv"));
            Add(panel,"Export independent geometry CSV",()=>Export(Geometry().Csv(),"electrochemical-cell-geometry.csv"));
            Add(panel,"Export support inventory CSV",()=>Export(Support().Csv(),"electrochemical-cell-support.csv"));
            Add(panel,"Export local admittance CSV",()=>Export(Frequency().Csv(),"electrochemical-cell-local-admittance.csv"));
            Add(panel,"Export full model-only JSON",()=>Export(ElectrochemicalCellJson.Write(Part().Analog.ElectrochemicalCell),"electrochemical-cell-model.json"));
            Add(panel,"Export full actual graph JSON",()=>Export(PhysicalAssemblyJson.Write(_run.Document),"electrochemical-cell-graph.json"));
            Add(panel,"Export current report",()=>Export(_report.Text,"electrochemical-cell-report.txt"));
            panel.Children.Add(new TextBlock {
                Text="All reports consume retained states and receipts. No report starts a solver. Case tint uses actual temperature; fixed stack overlays use actual remaining charge and polarization on declared support scales. Case, layers and tabs do not move or swell. Package dimensions do not calibrate electrical or thermal coefficients. No commercial precision, damage, noise, ppm drift or stability grade is implied.",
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
        private ElectrochemicalCellInterval Interval() => new ElectrochemicalCellInterval(_run,Id,Math.Max(1,Endpoint));
        private ElectrochemicalCellHistory History() => new ElectrochemicalCellHistory(_run,Id);
        private ElectrochemicalCellIndependentReview Independent() => new ElectrochemicalCellIndependentReview(_run,Id);
        private ElectrochemicalCellNetworkReview Network() => new ElectrochemicalCellNetworkReview(_run);
        private ElectrochemicalCellSupportReview Support() => new ElectrochemicalCellSupportReview(_run,Id);
        private ElectrochemicalCellTrace Trace() => new ElectrochemicalCellTrace(_run,Id,(ElectrochemicalCellQuantity)_quantity.SelectedItem);
        private ElectrochemicalCellThermalReview Thermal() => new ElectrochemicalCellThermalReview(_run,Id);
        private ElectrochemicalCellStoreInventory Stores() => new ElectrochemicalCellStoreInventory(_run,Id);
        private ElectrochemicalCellGeometryReview Geometry() => new ElectrochemicalCellGeometryReview(_run.Document,Id);
        private ElectrochemicalCellChemicalReview Chemical()
        {
            var m=Part().Analog.ElectrochemicalCell;
            double lower=m.V("minimumFraction"),upper=m.V("maximumFraction");
            return new ElectrochemicalCellChemicalReview(m,Enumerable.Range(1,9).Select(i=>lower+(upper-lower)*i/10));
        }
        private ElectrochemicalCellLoadLineReview LoadLine()
        {
            var p=new ElectrochemicalCellSnapshotReview(_run,Id,Endpoint);
            return new ElectrochemicalCellLoadLineReview(Part().Analog.ElectrochemicalCell,p.Fraction,p.Kelvin,Enumerable.Range(-10,21).Select(i=>i*.1));
        }
        private ElectrochemicalCellSensitivityReview Sensitivity()
            => new ElectrochemicalCellSensitivityReview(_run,Id,Endpoint,new[] {"capacityCoulombs","baseVolts","slopeVolts","plateauVolts","seriesOhms","fastFarads","slowFarads"});
        private ElectrochemicalCellFrequencyReview Frequency()
            => new ElectrochemicalCellFrequencyReview(_run,Id,Endpoint,new double[] {.1,1,10,100,1000,10000});
        private ElectrochemicalCellRefinementReview Refinement()
        {
            if(_prior==null) throw new ArgumentException("No prior retained actual graph trajectory available. This inspector will not generate one.");
            return _prior.Document.Step>_run.Document.Step?new ElectrochemicalCellRefinementReview(_prior,_run,Id):new ElectrochemicalCellRefinementReview(_run,_prior,Id);
        }
        private void Refresh()
        {
            if(_quantity.SelectedItem==null||_component.SelectedItem==null) return;
            Try(()=>
            {
                var trace=Trace();
                _plot.Set(trace);
                var part=Part();
                _view.SetAssembly(ElectrochemicalCellVisual.Create(part,_run,_run.Samples[Endpoint],true),part.Span*1.7,"Fixed prismatic case and P-positive/N-negative tabs. Colors show actual remaining charge, temperature and polarization on declared support scales. Electrode/separator layers are explanatory, not capacity, chemistry, resistance or thermal calibration.");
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
