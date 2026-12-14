using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PowerStagePhasorRow
    {
        public string Component { get; set; }
        public string Kind { get; set; }
        public string Unit { get; set; }
        public string Real { get; set; }="0";
        public string Imaginary { get; set; }="0";
        public Complex Read()
        {
            return new Complex(Number(Real),Number(Imaginary));
        }
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                throw new ArgumentException("Finite explicit local phasor required.");
            return value;
        }
    }
    internal sealed class PowerStageInspectorWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly PhysicalAssemblyRun _coarse;
        private readonly ComboBox _positive=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _negative=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _load=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _phaseA=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _phaseB=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _driver=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _quantity=new ComboBox {Margin=new Thickness(4)};
        private readonly TextBox _start=new TextBox {Text="0",Margin=new Thickness(4)};
        private readonly TextBox _end=new TextBox {Margin=new Thickness(4)};
        private readonly TextBox _period=new TextBox {Text="0.0001",Margin=new Thickness(4)};
        private readonly TextBox _frequency=new TextBox {Text="1000",Margin=new Thickness(4)};
        private readonly TextBox _first=new TextBox {Text="10",Margin=new Thickness(4)};
        private readonly TextBox _last=new TextBox {Text="100000",Margin=new Thickness(4)};
        private readonly TextBox _count=new TextBox {Text="21",Margin=new Thickness(4)};
        private readonly TextBox _clearance=new TextBox {Text="0.001",Margin=new Thickness(4)};
        private readonly CheckBox _thermal=new CheckBox {Content="Include local temperature feedback",IsChecked=true,Margin=new Thickness(4)};
        private readonly Slider _endpoint=new Slider {Minimum=1,IsSnapToTickEnabled=true,TickFrequency=1,Margin=new Thickness(4)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,FontFamily=new FontFamily("Consolas")};
        private readonly TextBlock _status=new TextBlock {Margin=new Thickness(5),TextWrapping=TextWrapping.Wrap};
        private readonly ComponentAssemblyViewport _physical=new ComponentAssemblyViewport();
        private readonly PowerStageTracePlot _plot=new PowerStageTracePlot();
        private readonly PowerStageNodePanel _nodes=new PowerStageNodePanel();
        private readonly ComboBox _firstSwitch=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _secondSwitch=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _transfer=new ComboBox {Margin=new Thickness(4)};
        private readonly TextBox _voltageProbe=new TextBox {Text="0.00001",Margin=new Thickness(4)};
        private readonly TextBox _kelvinProbe=new TextBox {Text="0.001",Margin=new Thickness(4)};
        private readonly DataGrid _phasors=new DataGrid {AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false};
        private readonly ObservableCollection<PowerStagePhasorRow> _rows=new ObservableCollection<PowerStagePhasorRow>();
        public PowerStageInspectorWindow(PhysicalAssemblyRun run,PhysicalAssemblyRun coarse=null)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            _coarse=coarse;
            if(run.Samples.Count<2) throw new ArgumentException("Actual accepted run required, not a recipe label or initial-only graph.");
            Title="Actual discrete power stage / work / switching / physical state";
            Width=1390;
            Height=900;
            MinWidth=1000;
            MinHeight=620;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(7)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var settings=new StackPanel {Width=330};
            var scroll=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            var tabs=new TabControl();
            root.Children.Add(tabs);
            tabs.Items.Add(new TabItem {Header="Actual selected-window report",Content=_report});
            tabs.Items.Add(new TabItem {Header="Actual accepted traces",Content=_plot});
            tabs.Items.Add(new TabItem {Header="Actual physical construction",Content=_physical});
            tabs.Items.Add(new TabItem {Header="Actual node / pin / power overlay",Content=_nodes});
            tabs.Items.Add(new TabItem {Header="Explicit LOCAL EMF / ambient phasors",Content=_phasors});
            Field(settings,"Actual output positive node",_positive);
            Field(settings,"Actual output negative node",_negative);
            Field(settings,"Actual resistor load component",_load);
            Field(settings,"Explicit phase A measurement node",_phaseA);
            Field(settings,"Explicit phase B measurement node",_phaseB);
            Field(settings,"Window first accepted endpoint index",_start);
            Field(settings,"Window last accepted endpoint index",_end);
            Field(settings,"Explicit analysis period [s], not inferred",_period);
            Add(settings,"Inspect actual selected window",()=>_report.Text=Review().Describe());
            Add(settings,"Inspect explicit initial field / thermal reservoirs",()=>_report.Text=new PowerStageReservoirSnapshot(_run,0).Describe());
            Add(settings,"Inspect selected actual field / thermal reservoirs",()=>_report.Text=new PowerStageReservoirSnapshot(_run,Index).Describe());
            Add(settings,"Export selected actual reservoirs…",()=>Save("actual-stage-reservoir-snapshot.csv",new PowerStageReservoirSnapshot(_run,Index).Csv()));
            Add(settings,"Inspect external charge / volt-second reservoirs",()=>_report.Text=new PowerStageReservoirReview(_run,Ports()).Describe());
            Add(settings,"Export actual external reservoirs…",()=>Save("actual-stage-reservoirs.csv",new PowerStageReservoirReview(_run,Ports()).Csv()));
            Add(settings,"Inspect source-program / accepted clock boundaries",()=>_report.Text=new PowerStageSourceTimelineReview(_run).Describe());
            Add(settings,"Export actual source-program boundaries…",()=>Save("actual-stage-source-boundaries.csv",new PowerStageSourceTimelineReview(_run).Csv()));
            Add(settings,"Inspect actual source absorption / losses",()=>_report.Text=new PowerStageSourceReview(_run,Ports()).Describe());
            Add(settings,"Export actual finite sources…",()=>Save("actual-stage-sources.csv",new PowerStageSourceReview(_run,Ports()).Csv()));
            Add(settings,"Inspect complete source / field / thermal work",()=>_report.Text=new PowerStageEnergyLedger(_run,Ports()).Describe());
            Add(settings,"Inspect actual period-aligned windows",()=>_report.Text=new PowerStageCycleReview(Review()).Describe());
            Add(settings,"Inspect actual switch / rectifier conduction",()=>_report.Text=new PowerStageSwitchingLedger(_run,Ports()).Describe());
            Add(settings,"Inspect actual boost feedback / shunt fault",()=>_report.Text=new PowerStageFeedbackReview(_run).Describe());
            Add(settings,"Export actual boost feedback / shunt witnesses…",()=>Save("actual-power-stage-feedback.csv",new PowerStageFeedbackReview(_run).Csv()));
            Add(settings,"Inspect actual electrical / thermal support",()=>_report.Text=new PowerStageSupportReview(_run,Ports()).Describe());
            Add(settings,"Inspect actual startup / threshold witnesses",()=>_report.Text=new PowerStageStartupReview(Review(),0,Number(_startupTarget.Text),Number(_startupTolerance.Text)).Describe());
            Field(settings,"Startup requested signed target [V]",_startupTarget);
            Field(settings,"Startup requested absolute band [V]",_startupTolerance);
            Add(settings,"Inspect same-document refinement",()=>_report.Text=Refinement().Describe());
            Field(settings,"Actual selected endpoint / physical / LOCAL",_endpoint);
            Add(settings,"Refresh actual physical endpoint",Physical);
            Field(settings,"Actual plotted quantity",_quantity);
            Add(settings,"Plot current actual selection",()=>_plot.Set(Review(),_quantity.SelectedItem as string??throw new ArgumentException("Choose quantity.")));
            Field(settings,"Requested endpoint-sphere distance [m]",_clearance);
            Add(settings,"Inspect independent package endpoint geometry",()=>_report.Text=Placement().Describe());
            Add(settings,"Export actual accepted window…",()=>Save("actual-power-stage.csv",Review().Csv()));
            Add(settings,"Export complete component energy ledger…",()=>Save("actual-power-stage-energy.csv",new PowerStageEnergyLedger(_run,Ports()).Csv()));
            Add(settings,"Export actual switching ledger…",()=>Save("actual-power-stage-switching.csv",new PowerStageSwitchingLedger(_run,Ports()).Csv()));
            Add(settings,"Export actual cycle windows…",()=>Save("actual-power-stage-cycles.csv",new PowerStageCycleReview(Review()).Csv()));
            Add(settings,"Export actual support witnesses…",()=>Save("actual-power-stage-support.csv",new PowerStageSupportReview(_run,Ports()).Csv()));
            Add(settings,"Export exact refinement pairs…",()=>Save("actual-power-stage-refinement.csv",Refinement().Csv()));
            Add(settings,"Inspect actual construction / unsupported features",()=>_report.Text=PowerStageConstructionReport.Describe(_run.Document));
            Add(settings,"Export actual retained construction…",()=>Save("actual-stage-construction.csv",PowerStageConstructionReport.Csv(_run.Document)));
            Add(settings,"Export geometric comparisons…",()=>Save("power-stage-endpoint-distances.csv",Placement().Csv()));
            Field(settings,"First actual switch for pair commutation",_firstSwitch);
            Field(settings,"Second actual switch for pair commutation",_secondSwitch);
            Add(settings,"Inspect actual selected-pair commutation",()=>_report.Text=Commutation().Describe());
            Add(settings,"Export actual selected-pair states…",()=>Save("actual-stage-commutation.csv",Commutation().Csv()));
            Field(settings,"Actual transfer device for LOCAL derivative check",_transfer);
            Field(settings,"LOCAL central voltage probe [V]",_voltageProbe);
            Field(settings,"LOCAL central temperature probe [K]",_kelvinProbe);
            Add(settings,"Inspect LOCAL constitutive derivative consistency",()=>_report.Text=Differential().Describe());
            Add(settings,"Export LOCAL constitutive derivative check…",()=>Save("local-stage-derivative.csv",Differential().Csv()));
            Field(settings,"LOCAL frequency [Hz]",_frequency);
            Field(settings,"LOCAL normalizing driver",_driver);
            settings.Children.Add(_thermal);
            Add(settings,"Inspect separate LOCAL frozen-stage response",()=>_report.Text=Local(Number(_frequency.Text)).Describe());
            Add(settings,"Export current LOCAL response…",()=>Save("local-frozen-power-stage.csv",Local(Number(_frequency.Text)).Csv()));
            Field(settings,"LOCAL first sweep frequency [Hz]",_first);
            Field(settings,"LOCAL last sweep frequency [Hz]",_last);
            Field(settings,"LOCAL logarithmic sample count",_count);
            Add(settings,"Inspect LOCAL frozen-stage frequency samples",()=>_report.Text=Sweep().Describe());
            Add(settings,"Export current LOCAL frequency samples…",()=>Save("local-power-stage-frequency.csv",Sweep().Csv()));
            settings.Children.Add(new TextBlock {Text="LOCAL fields never modify MAIN wiring, accepted state or source history. Switch/controller logic is frozen; no PWM loop response, converter stability, offline safety or manufacturer fidelity is certified. Physical die/channel colors are explanatory state indicators, not microscopic semiconductor imaging.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)});
            foreach(string path in new[] {"Kind","Component","Unit","Real","Imaginary"})
                _phasors.Columns.Add(new DataGridTextColumn {Header=path,Binding=new System.Windows.Data.Binding(path),IsReadOnly=path!="Real"&&path!="Imaginary",Width=path=="Component"?220:110});
            foreach(var part in run.Document.Components.Where(p=>p.Primitive==AssemblyPrimitive.VoltageDriver))
                _rows.Add(new PowerStagePhasorRow {Kind="EMF",Component=part.Id,Unit="V peak",Real=part.Id=="input-source"?"1":"0"});
            foreach(var part in run.Document.Components.Where(p=>p.Analog?.GeneralIc!=null||p.Analog?.ChargePump!=null))
                _rows.Add(new PowerStagePhasorRow {Kind="Ambient",Component=part.Id,Unit="K peak"});
            _phasors.ItemsSource=_rows;
            var nodes=run.Document.Nodes.Select(n=>n.Id).ToArray();
            foreach(var combo in new[] {_positive,_negative,_phaseA,_phaseB}) combo.ItemsSource=nodes;
            _positive.SelectedItem=nodes.Contains("output")?"output":nodes.First(n=>n!="0");
            _negative.SelectedItem="0";
            _phaseA.SelectedItem=nodes.Contains("phase-a")?"phase-a":"0";
            _phaseB.SelectedItem=nodes.Contains("phase-b")?"phase-b":"0";
            _load.ItemsSource=run.Document.Components.Where(p=>p.Primitive==AssemblyPrimitive.Resistor).Select(p=>p.Id).ToArray();
            _load.SelectedItem=run.Document.Components.Any(p=>p.Id=="load")?"load":_load.Items.Cast<string>().FirstOrDefault();
            _driver.ItemsSource=_rows.Where(r=>r.Kind=="EMF").Select(r=>r.Component).ToArray();
            _driver.SelectedItem=_rows.Any(r=>r.Component=="input-source")?"input-source":_driver.Items.Cast<string>().FirstOrDefault();
            var switches=run.Document.Components.Where(p=>p.Analog?.GeneralIc?.Function==Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.FloatingPowerSwitch).Select(p=>p.Id).ToArray();
            _firstSwitch.ItemsSource=switches;
            _secondSwitch.ItemsSource=switches;
            _firstSwitch.SelectedIndex=switches.Length>0?0:-1;
            _secondSwitch.SelectedIndex=switches.Length>1?1:-1;
            _transfer.ItemsSource=run.Document.Components.Where(p=>p.Analog?.GeneralIc!=null&&Enf.OcsFFT.Core.Lab.IntegratedCircuits.PowerTransferDefinition.IsTransfer(p.Analog.GeneralIc.Function)).Select(p=>p.Id).ToArray();
            _transfer.SelectedIndex=0;
            _end.Text=(run.Samples.Count-1).ToString(CultureInfo.InvariantCulture);
            _endpoint.Maximum=run.Samples.Count-1;
            _endpoint.Value=_endpoint.Maximum;
            _quantity.ItemsSource=PowerStageTracePlot.Quantities;
            _quantity.SelectedIndex=0;
            Physical();
        }
        private readonly TextBox _startupTarget=new TextBox {Text="5",Margin=new Thickness(4)};
        private readonly TextBox _startupTolerance=new TextBox {Text="0.1",Margin=new Thickness(4)};
        private int Index => Math.Clamp((int)Math.Round(_endpoint.Value),1,_run.Samples.Count-1);
        private PowerStagePorts Ports()
        {
            int first=Integer(_start.Text),last=Integer(_end.Text);
            if(first<0||last>=_run.Samples.Count||last<=first) throw new ArgumentException("Ordered actual accepted endpoint indices required.");
            string Choice(ComboBox box) => box.SelectedItem as string??throw new ArgumentException("Choose all actual ports explicitly.");
            return new PowerStagePorts(_run,Choice(_positive),Choice(_negative),Choice(_load),_run.Document.Components.Where(p=>p.Primitive==AssemblyPrimitive.VoltageDriver).Select(p=>p.Id),Choice(_phaseA),Choice(_phaseB),Number(_period.Text),_run.Samples[first].Seconds,_run.Samples[last].Seconds);
        }
        private PowerStageReview Review() => new PowerStageReview(_run,Ports());
        private PowerStagePlacementReview Placement() => new PowerStagePlacementReview(_run.Document,_run.Samples[Index],Number(_clearance.Text));
        private PowerStageRefinementReview Refinement()
            => new PowerStageRefinementReview(_coarse??throw new ArgumentException("Retain a same-document smaller-step run pair in the parent workbench first."),_run,Ports());
        private PowerStageCommutationReview Commutation()
            => new PowerStageCommutationReview(_run,Ports(),_firstSwitch.SelectedItem as string??throw new ArgumentException("Choose first actual switch."),_secondSwitch.SelectedItem as string??throw new ArgumentException("Choose a distinct second actual switch."));
        private PowerTransferDifferentialReview Differential()
            => new PowerTransferDifferentialReview(_run,_transfer.SelectedItem as string??throw new ArgumentException("Choose an actual power-transfer device."),Index,Number(_voltageProbe.Text),Number(_kelvinProbe.Text));
        private void Physical()
        {
            double span=_run.Document.Components.Max(p=>2*Math.Max(Math.Abs(p.Pose.X),Math.Abs(p.Pose.Y))+p.Span);
            _physical.SetAssembly(PhysicalAssemblyVisual.Create(_run.Document,_run,_run.Samples[Index],true,null),Math.Max(.03,span),"Actual retained component geometry, explicit node wires and accepted pin/thermal states. This is not manufacturer CAD, creepage/isolation certification or an automatic circuit-layout extraction.");
            _nodes.Set(_run,Index);
            _status.Text="Actual endpoint "+Index+" at "+_run.Samples[Index].Seconds.ToString("G12",CultureInfo.InvariantCulture)+" s; complete run = "+_run.IsComplete;
        }
        private void CommitLocal()
        {
            _phasors.CommitEdit(DataGridEditingUnit.Cell,true);
            _phasors.CommitEdit(DataGridEditingUnit.Row,true);
        }
        private PowerStageFrozenResponse Local(double hertz)
        {
            CommitLocal();
            return new PowerStageFrozenResponse(_run,Index,hertz,_rows.Where(r=>r.Kind=="EMF").ToDictionary(r=>r.Component,r=>r.Read()),_rows.Where(r=>r.Kind=="Ambient").ToDictionary(r=>r.Component,r=>r.Read()),_thermal.IsChecked==true);
        }
        private PowerStageFrequencySweep Sweep()
        {
            CommitLocal();
            var ports=Ports();
            return new PowerStageFrequencySweep(_run,Index,Number(_first.Text),Number(_last.Text),Integer(_count.Text),ports.OutputPositive,ports.OutputNegative,_driver.SelectedItem as string??throw new ArgumentException("Choose a local normalizing source."),_rows.Where(r=>r.Kind=="EMF").ToDictionary(r=>r.Component,r=>r.Read()),_rows.Where(r=>r.Kind=="Ambient").ToDictionary(r=>r.Component,r=>r.Read()),_thermal.IsChecked==true);
        }
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture number required.");
            return value;
        }
        private static int Integer(string text)
        {
            if(!int.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int value)) throw new ArgumentException("Explicit integer index/count required.");
            return value;
        }
        private static void Field(Panel panel,string title,UIElement field)
        {
            panel.Children.Add(new TextBlock {Text=title,Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap});
            panel.Children.Add(field);
        }
        private void Add(Panel panel,string title,Action action)
        {
            var button=new Button {Content=title,Margin=new Thickness(4),Padding=new Thickness(5),HorizontalContentAlignment=HorizontalAlignment.Left};
            button.Click+=(sender,args)=> {try {action();} catch(Exception error) {_status.Text=error.Message;}};
            panel.Children.Add(button);
        }
        private void Save(string name,string text)
        {
            var dialog=new SaveFileDialog {FileName=name,Filter="CSV evidence|*.csv"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,text);
        }
    }
}
