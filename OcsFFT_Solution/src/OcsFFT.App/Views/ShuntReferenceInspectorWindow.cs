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
    internal sealed class ShuntReferenceInspectorWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly PhysicalAssemblyRun _prior;
        private readonly ComboBox _component=new ComboBox {MinWidth=170,Margin=new Thickness(3)};
        private readonly ComboBox _quantity=new ComboBox {MinWidth=170,Margin=new Thickness(3)};
        private readonly Slider _endpoint=new Slider {Minimum=0,TickFrequency=1,IsSnapToTickEnabled=true,MinWidth=200,Margin=new Thickness(3)};
        private readonly TextBox _first=Input("0");
        private readonly TextBox _last=Input("1");
        private readonly TextBox _secondFirst=Input("1");
        private readonly TextBox _secondLast=Input("2");
        private readonly TextBox _frequencies=Input("0;1;10;100;1000;10000;100000");
        private readonly TextBox _quietVoltage=Input("1");
        private readonly TextBox _quietThermal=Input("1");
        private readonly TextBox _quietCharge=Input("0.000001");
        private readonly TextBox _quietDuration=Input("0.00001");
        private readonly CheckBox _thermal=new CheckBox {Content="Local thermal feedback",IsChecked=true,Margin=new Thickness(3)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        private readonly ShuntReferenceTracePlot _plot=new ShuntReferenceTracePlot();
        private readonly ComponentAssemblyViewport _view=new ComponentAssemblyViewport();
        private string Id => _component.SelectedItem as string??throw new ArgumentException("Select actual shunt-reference component.");
        private int Endpoint => (int)_endpoint.Value;
        public ShuntReferenceInspectorWindow(PhysicalAssemblyRun run,PhysicalAssemblyRun prior=null)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            _prior=prior;
            var parts=run.Document.Components.Where(p=>p.Analog?.ShuntReference!=null).Select(p=>p.Id).ToArray();
            if(parts.Length==0||run.Samples.Count<2) throw new ArgumentException("Retained actual avalanche shunt-reference intervals required.");
            Title="Actual avalanche reference / depletion charge / finite loading / single-die heat";
            Width=1320;
            Height=850;
            MinWidth=980;
            MinHeight=600;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            _component.ItemsSource=parts;
            _component.SelectedIndex=0;
            _quantity.ItemsSource=Enum.GetValues<ShuntReferenceQuantity>();
            _quantity.SelectedIndex=0;
            _endpoint.Maximum=run.Samples.Count-1;
            _endpoint.Value=run.Samples.Count-1;
            _last.Text=(run.Samples.Count-1).ToString(CultureInfo.InvariantCulture);
            _secondFirst.Text=Math.Max(1,run.Samples.Count/2).ToString(CultureInfo.InvariantCulture);
            _secondLast.Text=(run.Samples.Count-1).ToString(CultureInfo.InvariantCulture);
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
            Add(panel,"Actual interval equations / energy",()=>Show(Interval().Describe()));
            Add(panel,"Actual complete history / energy",()=>Show(History().Describe()));
            Add(panel,"Independent law / charge / energy equations",()=>Show(Independent().Describe()));
            Add(panel,"Full external circuit energy",()=>Show(Network().Describe()));
            Add(panel,"Actual thermal / entropy accounting",()=>Show(Thermal().Describe()));
            Add(panel,"Declared initial field-implied flows",()=>Show(new ShuntReferenceInitialFlowReview(_run,Id).Describe()));
            Add(panel,"Actual endpoint stores / telescoping",()=>Show(Stores().Describe()));
            Add(panel,"Cumulative physical work / method defects",()=>Show(Cumulative().Describe()));
            Add(panel,"Actual versus static projections",()=>Show(Projection().Describe()));
            Add(panel,"Independent swept-lead clearance",()=>Show(Geometry().Describe()));
            Add(panel,"Declared junction C-V integral review",()=>Show(Charge().Describe()));
            Add(panel,"Declared conductive / thermal curve",()=>Show(Curve().Describe()));
            Add(panel,"Fixed-state coefficient sensitivity",()=>Show(Sensitivity().Describe()));
            Add(panel,"Actual support margins",()=>Show(Support().Describe()));
            Add(panel,"Exact model / package attribution",()=>Show(new ShuntReferenceEvidenceReview(_run.Document,Id).Describe()));
            Add(panel,"Independent fixed axial package",()=>Show(new ShuntReferencePackageReview(_run.Document,Id).Describe()));
            Add(panel,"Actual all-pin / reference-invariant power",()=>Show(new ShuntReferencePortReview(_run,Id,10).Describe()));
            Add(panel,"Export all-pin power review CSV",()=>Export(new ShuntReferencePortReview(_run,Id,10).Csv(),"shunt-reference-ports.csv"));
            Add(panel,"Actual graph topology",()=>Show(new ShuntReferenceTopologyReview(_run.Document,Id).Describe()));
            Add(panel,"Actual prescribed source programs",()=>Show(new ShuntReferenceSourceReview(_run).Describe()));
            Add(panel,"Actual hybrid clock / edge alignment",()=>Show(new ShuntReferenceClockReview(_run).Describe()));
            Add(panel,"Frozen-terminal internal poles",()=>Show(new ShuntReferencePoleReview(Derivatives().Local).Describe()));
            Add(panel,"Export endpoint charge telescoping CSV",()=>Export(Stores().ChargeCsv(),"shunt-reference-charge-telescoping.csv"));
            Add(panel,"Export weighted window metrics CSV",()=>Export(new ShuntReferenceWindowMetrics(_run,Id).Csv(),"shunt-reference-window-metrics.csv"));
            Add(panel,"Export fixed-terminal local poles CSV",()=>Export(new ShuntReferencePoleReview(Derivatives().Local).Csv(),"shunt-reference-local-poles.csv"));
            Add(panel,"Endpoint-weighted window metrics",()=>Show(new ShuntReferenceWindowMetrics(_run,Id).Describe()));
            Add(panel,"Retained local differential Jacobian",()=>Show(Derivatives().Describe()));
            Label(panel,"Explicit frequency probes Hz separated by semicolons",_frequencies);
            panel.Children.Add(_thermal);
            Add(panel,"Local admittance context",()=>Show(Frequency().Local.Describe()));
            Add(panel,"Retained coarse/fine comparison (no solve)",()=>Show(Refinement().Describe()));
            Label(panel,"Explicit quiet voltage-slope threshold V/s",_quietVoltage);
            Label(panel,"Explicit quiet die-slope threshold K/s",_quietThermal);
            Label(panel,"Explicit quiet depletion-current threshold A",_quietCharge);
            Label(panel,"Explicit minimum quiet duration s",_quietDuration);
            Add(panel,"Inventory explicit-threshold quiet windows",()=>Show(Quiet().Describe()));
            Add(panel,"Export quiet-window evidence CSV",()=>Export(Quiet().Csv(),"shunt-reference-quiet.csv"));
            Label(panel,"First window start index",_first);
            Label(panel,"First window end index",_last);
            Label(panel,"Second window start index",_secondFirst);
            Label(panel,"Second window end index",_secondLast);
            Add(panel,"Compare actual selected regulation windows",()=>Show(Regulation().Describe()));
            Add(panel,"Export selected trace CSV",()=>Export(Trace().Csv(),"shunt-reference-trace.csv"));
            Add(panel,"Export interval history CSV",()=>Export(History().Csv(),"shunt-reference-energy.csv"));
            Add(panel,"Export independent equations CSV",()=>Export(Independent().Csv(),"shunt-reference-independent.csv"));
            Add(panel,"Export complete circuit energy CSV",()=>Export(Network().Csv(),"shunt-reference-network.csv"));
            Add(panel,"Export thermal / entropy CSV",()=>Export(Thermal().Csv(),"shunt-reference-thermal.csv"));
            Add(panel,"Export cumulative accounting CSV",()=>Export(Cumulative().Csv(),"shunt-reference-cumulative.csv"));
            Add(panel,"Export actual/static projection CSV",()=>Export(Projection().Csv(),"shunt-reference-projection.csv"));
            Add(panel,"Export independent geometry CSV",()=>Export(Geometry().Csv(),"shunt-reference-geometry.csv"));
            Add(panel,"Export C-V integral review CSV",()=>Export(Charge().Csv(),"shunt-reference-charge.csv"));
            Add(panel,"Export declared curve CSV",()=>Export(Curve().Csv(),"shunt-reference-curve.csv"));
            Add(panel,"Export parameter sensitivity CSV",()=>Export(Sensitivity().Csv(),"shunt-reference-sensitivity.csv"));
            Add(panel,"Export support inventory CSV",()=>Export(Support().Csv(),"shunt-reference-support.csv"));
            Add(panel,"Export local derivative CSV",()=>Export(Derivatives().Csv(),"shunt-reference-derivatives.csv"));
            Add(panel,"Export local admittance CSV",()=>Export(Frequency().Csv(),"shunt-reference-local-admittance.csv"));
            Add(panel,"Export full model-only JSON",()=>Export(ShuntReferenceJson.Write(Part().Analog.ShuntReference),"shunt-reference-model.json"));
            Add(panel,"Export full actual graph JSON",()=>Export(PhysicalAssemblyJson.Write(_run.Document),"shunt-reference-graph.json"));
            Add(panel,"Export current report",()=>Export(_report.Text,"shunt-reference-report.txt"));
            panel.Children.Add(new TextBlock {
                Text="All reports consume retained states and receipts. No report starts a solver. Die tint is actual temperature; junction stripe tint is field voltage with a documented bounded display scale, not emitted light or a moving depletion-width prediction. Cathode marking and terminals stay fixed. Package dimensions do not calibrate electrical or thermal coefficients. No commercial precision, damage, noise, ppm drift or stability grade is implied.",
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
        private ShuntReferenceInterval Interval() => new ShuntReferenceInterval(_run,Id,Math.Max(1,Endpoint));
        private ShuntReferenceHistory History() => new ShuntReferenceHistory(_run,Id);
        private ShuntReferenceIndependentReview Independent() => new ShuntReferenceIndependentReview(_run,Id);
        private ShuntReferenceNetworkReview Network() => new ShuntReferenceNetworkReview(_run);
        private ShuntReferenceSupportReview Support() => new ShuntReferenceSupportReview(_run,Id);
        private ShuntReferenceDerivativeReview Derivatives() => new ShuntReferenceDerivativeReview(_run,Id,Endpoint);
        private ShuntReferenceTrace Trace() => new ShuntReferenceTrace(_run,Id,(ShuntReferenceQuantity)_quantity.SelectedItem);
        private ShuntReferenceThermalReview Thermal() => new ShuntReferenceThermalReview(_run,Id);
        private ShuntReferenceStoreInventory Stores() => new ShuntReferenceStoreInventory(_run,Id);
        private ShuntReferenceCumulativeReview Cumulative() => new ShuntReferenceCumulativeReview(_run,Id);
        private ShuntReferenceProjectionReview Projection() => new ShuntReferenceProjectionReview(_run,Id);
        private ShuntReferenceGeometryReview Geometry() => new ShuntReferenceGeometryReview(_run.Document,Id);
        private ShuntReferenceChargeReview Charge()
        {
            var m=Part().Analog.ShuntReference;
            return new ShuntReferenceChargeReview(m,new[] {-.25*m.V("maximumForwardVolts"),0,.1*m.V("maximumReverseVolts"),.3*m.V("maximumReverseVolts"),.6*m.V("maximumReverseVolts")});
        }
        private ShuntReferenceCurveReview Curve()
        {
            var m=Part().Analog.ShuntReference;
            var voltages=Enumerable.Range(0,40).Select(i=>-.1*m.V("maximumForwardVolts")+i*(.4*m.V("maximumReverseVolts")+.1*m.V("maximumForwardVolts"))/39).ToArray();
            return new ShuntReferenceCurveReview(m,voltages,new[] {m.V("minimumKelvin"),m.V("initialKelvin"),m.V("maximumKelvin")}.Distinct());
        }
        private ShuntReferenceSensitivityReview Sensitivity()
        {
            var point=new ShuntReferenceSnapshotReview(_run,Id,Endpoint);
            return new ShuntReferenceSensitivityReview(Part().Analog.ShuntReference,point.JunctionVolts,point.Kelvin,new[] {"kneeVolts","kneeRounding","avalancheSiemens","zeroFarads","builtInVolts","leadOhms"});
        }
        private ShuntReferenceQuietWindowReview Quiet()
        {
            double Number(TextBox box)
            {
                if(!double.TryParse(box.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)||value<0) throw new ArgumentException("Finite explicit nonnegative threshold required.");
                return value;
            }
            return new ShuntReferenceQuietWindowReview(_run,Id,Number(_quietVoltage),Number(_quietThermal),Number(_quietCharge),Number(_quietDuration));
        }
        private ShuntReferenceFrequencyReview Frequency()
        {
            var frequencies=_frequencies.Text.Split(';',StringSplitOptions.RemoveEmptyEntries).Select(v=>double.Parse(v,NumberStyles.Float,CultureInfo.InvariantCulture)).ToArray();
            return new ShuntReferenceFrequencyReview(_run,Id,Endpoint,frequencies,_thermal.IsChecked==true);
        }
        private ShuntReferenceRefinementReview Refinement()
        {
            if(_prior==null) throw new ArgumentException("No prior retained actual graph trajectory available. This inspector will not generate one.");
            return _prior.Document.Step>_run.Document.Step?new ShuntReferenceRefinementReview(_prior,_run,Id):new ShuntReferenceRefinementReview(_run,_prior,Id);
        }
        private ShuntReferenceRegulationReview Regulation()
            => new ShuntReferenceRegulationReview(_run,Id,Integer(_first),Integer(_last),Integer(_secondFirst),Integer(_secondLast));
        private static int Integer(TextBox box)
        {
            if(!int.TryParse(box.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int value)||value<0) throw new ArgumentException("Nonnegative retained endpoint index required.");
            return value;
        }
        private void Refresh()
        {
            if(_quantity.SelectedItem==null||_component.SelectedItem==null) return;
            Try(()=>
            {
                var trace=Trace();
                _plot.Set(trace);
                var part=Part();
                _view.SetAssembly(ShuntReferenceVisual.Create(part,_run,_run.Samples[Endpoint],true),part.Span*1.7,"Fixed axial body, P cathode stripe and graph terminals. Die tint uses actual kelvin; junction tint uses actual voltage on a bounded explanatory scale. No moving depletion width or emitted-light claim.");
                _report.Text=Interval().Describe()+"\n"+trace.Describe();
                _status.Text="Actual retained endpoint "+Endpoint+" / "+(_run.Samples.Count-1)+"; t="+_run.Samples[Endpoint].Seconds.ToString("G17",CultureInfo.InvariantCulture)+" s. No nominal reference clipping or synthetic interpolation.";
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
