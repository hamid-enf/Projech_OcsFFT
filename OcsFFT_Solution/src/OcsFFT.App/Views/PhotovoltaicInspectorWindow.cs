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
    internal sealed class PhotovoltaicInspectorWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly PhysicalAssemblyRun _prior;
        private readonly ComboBox _component=new ComboBox {MinWidth=170,Margin=new Thickness(3)};
        private readonly ComboBox _quantity=new ComboBox {MinWidth=170,Margin=new Thickness(3)};
        private readonly Slider _endpoint=new Slider {Minimum=0,TickFrequency=1,IsSnapToTickEnabled=true,MinWidth=200,Margin=new Thickness(3)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        private readonly PhotovoltaicTracePlot _plot=new PhotovoltaicTracePlot();
        private readonly ComponentAssemblyViewport _view=new ComponentAssemblyViewport();
        private string Id => _component.SelectedItem as string??throw new ArgumentException("Select actual photovoltaic component.");
        private int Endpoint => (int)_endpoint.Value;
        public PhotovoltaicInspectorWindow(PhysicalAssemblyRun run,PhysicalAssemblyRun prior=null)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            _prior=prior;
            var parts=run.Document.Components.Where(p=>p.Analog?.Photovoltaic!=null).Select(p=>p.Id).ToArray();
            if(parts.Length==0||run.Samples.Count<2) throw new ArgumentException("Retained actual avalanche photovoltaic intervals required.");
            Title="Actual photovoltaic junction / carriers / optical and electrical work / die heat";
            Width=1320;
            Height=850;
            MinWidth=980;
            MinHeight=600;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            _component.ItemsSource=parts;
            _component.SelectedIndex=0;
            _quantity.ItemsSource=Enum.GetValues<PhotovoltaicQuantity>();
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
            Add(panel,"Independent excess-carrier BE root / balance",()=>Show(Carriers().Describe()));
            Add(panel,"Declared steady-carrier I-V / power probes",()=>Show(Curve().Describe()));
            Add(panel,"Export excess-carrier balance CSV",()=>Export(Carriers().Csv(),"photovoltaic-carriers.csv"));
            Add(panel,"Export declared isothermal I-V CSV",()=>Export(Curve().Csv(),"photovoltaic-steady-curve.csv"));
            Add(panel,"Actual initial differential flows",()=>Show(new PhotovoltaicInitialFlowReview(_run,Id).Describe()));
            Add(panel,"Cumulative optical / electrical work",()=>Show(new PhotovoltaicCumulativeReview(_run,Id).Describe()));
            Add(panel,"Actual optical-window accounting ratios",()=>Show(new PhotovoltaicOpticalWindow(_run,Id).Describe()));
            Add(panel,"Dark population recovery / local analytic solution",()=>Show(new PhotovoltaicDarkRecoveryReview(_run,Id).Describe()));
            Add(panel,"Local differential receipts",()=>Show(new PhotovoltaicDerivativeReview(_run,Id,Endpoint).Describe()));
            Add(panel,"Declared monochromatic responsivity",()=>Show(Responsivity().Describe()));
            Add(panel,"Export initial-state flow report",()=>Export(new PhotovoltaicInitialFlowReview(_run,Id).Describe(),"photovoltaic-initial-flows.txt"));
            Add(panel,"Export cumulative optical-work CSV",()=>Export(new PhotovoltaicCumulativeReview(_run,Id).Csv(),"photovoltaic-cumulative.csv"));
            Add(panel,"Export optical-window accounting CSV",()=>Export(new PhotovoltaicOpticalWindow(_run,Id).Csv(),"photovoltaic-optical-window.csv"));
            Add(panel,"Export dark recovery receipt CSV",()=>Export(new PhotovoltaicDarkRecoveryReview(_run,Id).Csv(),"photovoltaic-dark-recovery.csv"));
            Add(panel,"Export local differential receipt CSV",()=>Export(new PhotovoltaicDerivativeReview(_run,Id,Endpoint).Csv(),"photovoltaic-derivatives.csv"));
            Add(panel,"Export declared responsivity CSV",()=>Export(Responsivity().Csv(),"photovoltaic-responsivity.csv"));
            Add(panel,"Incident-light piecewise quadrature",()=>Show(new PhotovoltaicOpticalQuadratureReview(_run,Id).Describe()));
            Add(panel,"Export incident-light quadrature CSV",()=>Export(new PhotovoltaicOpticalQuadratureReview(_run,Id).Csv(),"photovoltaic-optical-quadrature.csv"));
            Add(panel,"Actual photon-number-equivalent dose budget",()=>Show(new PhotovoltaicOpticalWindow(_run,Id).PhotonBudget()));
            Add(panel,"Export photon-number-equivalent dose CSV",()=>Export(new PhotovoltaicOpticalWindow(_run,Id).PhotonCsv(),"photovoltaic-photon-dose.csv"));
            Add(panel,"Export carrier-energy endpoint telescoping CSV",()=>Export(Stores().CarrierCsv(),"photovoltaic-carrier-telescoping.csv"));
            Add(panel,"Export independent endpoint-store report",()=>Export(Stores().Describe(),"photovoltaic-stores.txt"));
            Add(panel,"Export independent topology CSV",()=>Export(new PhotovoltaicTopologyReview(_run.Document,Id).Csv(),"photovoltaic-topology.csv"));
            Add(panel,"Export full source-program attribution CSV",()=>Export(new PhotovoltaicSourceReview(_run).Csv(),"photovoltaic-source-programs.csv"));
            Add(panel,"Actual interval equations / energy",()=>Show(Interval().Describe()));
            Add(panel,"Actual complete history / energy",()=>Show(History().Describe()));
            Add(panel,"Independent law / charge / energy equations",()=>Show(Independent().Describe()));
            Add(panel,"Full external circuit energy",()=>Show(Network().Describe()));
            Add(panel,"Actual six-channel heat partition",()=>Show(Thermal().Describe()));
            Add(panel,"Actual endpoint stores / telescoping",()=>Show(Stores().Describe()));
            Add(panel,"Independent swept-lead clearance",()=>Show(Geometry().Describe()));
            Add(panel,"Declared junction C-V integral review",()=>Show(Charge().Describe()));
            Add(panel,"Actual support margins",()=>Show(Support().Describe()));
            Add(panel,"Exact model / package attribution",()=>Show(new PhotovoltaicEvidenceReview(_run.Document,Id).Describe()));
            Add(panel,"Independent windowed planar package",()=>Show(new PhotovoltaicPackageReview(_run.Document,Id).Describe()));
            Add(panel,"Actual all-pin / reference-invariant power",()=>Show(new PhotovoltaicPortReview(_run,Id,10).Describe()));
            Add(panel,"Export all-pin power review CSV",()=>Export(new PhotovoltaicPortReview(_run,Id,10).Csv(),"photovoltaic-ports.csv"));
            Add(panel,"Actual graph topology",()=>Show(new PhotovoltaicTopologyReview(_run.Document,Id).Describe()));
            Add(panel,"Actual prescribed source programs",()=>Show(new PhotovoltaicSourceReview(_run).Describe()));
            Add(panel,"Actual hybrid clock / edge alignment",()=>Show(new PhotovoltaicClockReview(_run).Describe()));
            Add(panel,"Export endpoint charge telescoping CSV",()=>Export(Stores().ChargeCsv(),"photovoltaic-charge-telescoping.csv"));
            Add(panel,"Local admittance context",()=>Show(Frequency().Local.Describe()));
            Add(panel,"Retained coarse/fine comparison (no solve)",()=>Show(Refinement().Describe()));
            Add(panel,"Export selected trace CSV",()=>Export(Trace().Csv(),"photovoltaic-trace.csv"));
            Add(panel,"Export interval history CSV",()=>Export(History().Csv(),"photovoltaic-energy.csv"));
            Add(panel,"Export independent equations CSV",()=>Export(Independent().Csv(),"photovoltaic-independent.csv"));
            Add(panel,"Export complete circuit energy CSV",()=>Export(Network().Csv(),"photovoltaic-network.csv"));
            Add(panel,"Export six-channel heat partition CSV",()=>Export(Thermal().Csv(),"photovoltaic-thermal.csv"));
            Add(panel,"Export independent geometry CSV",()=>Export(Geometry().Csv(),"photovoltaic-geometry.csv"));
            Add(panel,"Export C-V integral review CSV",()=>Export(Charge().Csv(),"photovoltaic-charge.csv"));
            Add(panel,"Export support inventory CSV",()=>Export(Support().Csv(),"photovoltaic-support.csv"));
            Add(panel,"Export local admittance CSV",()=>Export(Frequency().Csv(),"photovoltaic-local-admittance.csv"));
            Add(panel,"Export full model-only JSON",()=>Export(PhotovoltaicJson.Write(Part().Analog.Photovoltaic),"photovoltaic-model.json"));
            Add(panel,"Export full actual graph JSON",()=>Export(PhysicalAssemblyJson.Write(_run.Document),"photovoltaic-graph.json"));
            Add(panel,"Export current report",()=>Export(_report.Text,"photovoltaic-report.txt"));
            panel.Children.Add(new TextBlock {
                Text="All reports consume retained states and receipts. No report starts a solver. Die tint uses actual temperature, carrier tint uses the declared reservoir support scale and window tint uses actual incident irradiance. Layers, fingers and contacts remain fixed. Package dimensions do not calibrate electrical or thermal coefficients. No commercial precision, damage, noise, ppm drift or stability grade is implied.",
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
        private PhotovoltaicInterval Interval() => new PhotovoltaicInterval(_run,Id,Math.Max(1,Endpoint));
        private PhotovoltaicHistory History() => new PhotovoltaicHistory(_run,Id);
        private PhotovoltaicIndependentReview Independent() => new PhotovoltaicIndependentReview(_run,Id);
        private PhotovoltaicNetworkReview Network() => new PhotovoltaicNetworkReview(_run);
        private PhotovoltaicSupportReview Support() => new PhotovoltaicSupportReview(_run,Id);
        private PhotovoltaicTrace Trace() => new PhotovoltaicTrace(_run,Id,(PhotovoltaicQuantity)_quantity.SelectedItem);
        private PhotovoltaicThermalReview Thermal() => new PhotovoltaicThermalReview(_run,Id);
        private PhotovoltaicStoreInventory Stores() => new PhotovoltaicStoreInventory(_run,Id);
        private PhotovoltaicGeometryReview Geometry() => new PhotovoltaicGeometryReview(_run.Document,Id);
        private PhotovoltaicCarrierReview Carriers() => new PhotovoltaicCarrierReview(_run,Id);
        private PhotovoltaicChargeReview Charge()
        {
            var m=Part().Analog.Photovoltaic;
            return new PhotovoltaicChargeReview(m,new[] {-.25*m.V("maximumForwardVolts"),0,.1*m.V("maximumReverseVolts"),.3*m.V("maximumReverseVolts")});
        }
        private PhotovoltaicSteadyCurve Curve()
        {
            var m=Part().Analog.Photovoltaic;
            var point=new PhotovoltaicSnapshotReview(_run,Id,Endpoint);
            var probes=Enumerable.Range(0,100).Select(i=>-.95*m.V("maximumForwardVolts")+i*(.95*m.V("maximumForwardVolts")+.2*m.V("maximumReverseVolts"))/99);
            return new PhotovoltaicSteadyCurve(m,probes,Part().Drive.At(_run.Samples[Endpoint].Seconds),point.Kelvin);
        }
        private PhotovoltaicResponsivityReview Responsivity()
        {
            var m=Part().Analog.Photovoltaic;
            var values=Enumerable.Range(0,21).Select(i=>m.V("maximumIrradiance")*i/20);
            return new PhotovoltaicResponsivityReview(m,values);
        }
        private PhotovoltaicFrequencyReview Frequency()
            => new PhotovoltaicFrequencyReview(_run,Id,Endpoint,new double[] {0,1,10,100,1000,10000,100000});
        private PhotovoltaicRefinementReview Refinement()
        {
            if(_prior==null) throw new ArgumentException("No prior retained actual graph trajectory available. This inspector will not generate one.");
            return _prior.Document.Step>_run.Document.Step?new PhotovoltaicRefinementReview(_prior,_run,Id):new PhotovoltaicRefinementReview(_run,_prior,Id);
        }
        private void Refresh()
        {
            if(_quantity.SelectedItem==null||_component.SelectedItem==null) return;
            Try(()=>
            {
                var trace=Trace();
                _plot.Set(trace);
                var part=Part();
                _view.SetAssembly(PhotovoltaicVisual.Create(part,_run,_run.Samples[Endpoint],true),part.Span*1.7,"Fixed windowed planar body and P cathode marking. Die/carrier/window tint uses actual retained Kelvin, excess charge and incident irradiance on declared bounded scales. Layer thickness and collection fingers are explanatory, not optical/electrical calibration.");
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
