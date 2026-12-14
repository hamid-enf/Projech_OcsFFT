using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class DifferentialLinkPortPhasorRow
    {
        public string Pin { get; set; }
        public string RealPeakVolts { get; set; }
        public string ImaginaryPeakVolts { get; set; }
    }
    internal sealed class DifferentialLinkPortProbeWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly string _component;
        private readonly int _endpoint;
        private readonly ObservableCollection<DifferentialLinkPortPhasorRow> _rows=new ObservableCollection<DifferentialLinkPortPhasorRow>();
        private readonly DataGrid _grid=new DataGrid {AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false};
        private readonly TextBox _hertz=new TextBox {Text="1000",Width=140,Margin=new Thickness(4)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        public DifferentialLinkPortProbeWindow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            _component=component;
            _endpoint=endpoint;
            if(endpoint<1||endpoint>=run.Samples.Count) throw new ArgumentException("Select an accepted actual interval, not initialization.");
            if(run.Document.Components.Single(p=>p.Id==component).Analog?.DifferentialLink==null) throw new ArgumentException("Actual independent link required.");
            Title="SEPARATE frozen eight-port peak-phasor probe / "+component;
            Width=1000;
            Height=700;
            MinWidth=750;
            MinHeight=500;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(6)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var controls=new WrapPanel();
            DockPanel.SetDock(controls,Dock.Top);
            root.Children.Add(controls);
            controls.Children.Add(new TextBlock {Text="Explicit frequency Hz",Margin=new Thickness(4),VerticalAlignment=VerticalAlignment.Center});
            controls.Children.Add(_hertz);
            Add(controls,"Differential 1 mV",()=>Preset("differential"));
            Add(controls,"Common-mode 1 mV",()=>Preset("common"));
            Add(controls,"Gauge shift all ports 1 mV",()=>Preset("gauge"));
            Add(controls,"Evaluate separate frozen port law",Evaluate);
            FunctionalCircuitDesignerWindow.Column(_grid,"Actual pin","Pin",100,true);
            FunctionalCircuitDesignerWindow.Column(_grid,"Real PEAK V","RealPeakVolts",150,false);
            FunctionalCircuitDesignerWindow.Column(_grid,"Imaginary PEAK V","ImaginaryPeakVolts",150,false);
            _grid.ItemsSource=_rows;
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="All eight explicit port peak phasors",Content=_grid});
            tabs.Items.Add(new TabItem {Header="SEPARATE frozen response, not transient evidence",Content=_report});
            root.Children.Add(tabs);
            Preset("differential");
            _status.Text="No transient solver runs here. Conduction weight, temperature and interval-used hybrid gates remain frozen; all eight imposed incremental voltages must be explicit.";
        }
        private void Preset(string kind)
        {
            _rows.Clear();
            foreach(string pin in DifferentialLinkModel.Pins)
            {
                double real=kind=="gauge"?.001:kind=="common"&&(pin=="A"||pin=="B")?.001:kind=="differential"&&pin=="A"?.0005:kind=="differential"&&pin=="B"?-.0005:0;
                _rows.Add(new DifferentialLinkPortPhasorRow {Pin=pin,RealPeakVolts=real.ToString("G17",CultureInfo.InvariantCulture),ImaginaryPeakVolts="0"});
            }
        }
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture phasor/frequency required.");
            return value;
        }
        private void Evaluate()
        {
            _grid.CommitEdit(DataGridEditingUnit.Cell,true);
            _grid.CommitEdit(DataGridEditingUnit.Row,true);
            var phasors=_rows.ToDictionary(p=>p.Pin,p=>new Complex(Number(p.RealPeakVolts),Number(p.ImaginaryPeakVolts)),StringComparer.Ordinal);
            var ports=new DifferentialLinkFrozenPorts(_run,_component,_endpoint,Number(_hertz.Text));
            _report.Text=ports.Describe(phasors);
            _status.Text="Separate frozen local electrical calculation only. Peak phasors use 0.5*V*conj(I) average power; no RMS/peak ambiguity or external ground is silently inserted.";
        }
        private void Add(Panel panel,string title,Action action)
        {
            var button=new Button {Content=title,Margin=new Thickness(4),Padding=new Thickness(4)};
            button.Click+=(_,__)=>
            {
                try {action();}
                catch(Exception error) {_status.Text=error.Message;}
            };
            panel.Children.Add(button);
        }
    }
}
