using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class GeneralIcTerminationRow
    {
        public string Pin { get; set; }
        public bool Open { get; set; }
        public string Ohms { get; set; }="1000";
        public string RealVolts { get; set; }="0";
        public string ImaginaryVolts { get; set; }="0";
        public GeneralIcLocalTermination Read()
        {
            double Number(string text)
            {
                if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture local termination fields required.");
                return value;
            }
            return new GeneralIcLocalTermination(Pin,Open?null:Number(Ohms),new Complex(Number(RealVolts),Number(ImaginaryVolts)));
        }
    }
    internal sealed class PhysicalGeneralIcWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly PhysicalAssemblyRun _coarse;
        private readonly ComboBox _component=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _pin=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _quantity=new ComboBox {Margin=new Thickness(4)};
        private readonly Slider _index=new Slider {Minimum=1,Value=1,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(4)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap};
        private readonly TextBox _frequency=Input("1000");
        private readonly TextBox _sweepFirst=Input("1");
        private readonly TextBox _sweepLast=Input("1000000");
        private readonly TextBox _sweepCount=Input("21");
        private readonly ComboBox _drivePin=new ComboBox {Margin=new Thickness(4)};
        private readonly CheckBox _electrothermal=new CheckBox {Content="Include local electrothermal Y feedback",IsChecked=true,Margin=new Thickness(4)};
        private readonly TextBox _ambientReal=Input("0");
        private readonly TextBox _ambientImaginary=Input("0");
        private readonly ComponentAssemblyViewport _preview=new ComponentAssemblyViewport();
        private readonly GeneralIcHistoryPlot _plot=new GeneralIcHistoryPlot();
        private readonly ObservableCollection<GeneralIcTerminationRow> _terms=new ObservableCollection<GeneralIcTerminationRow>();
        private readonly DataGrid _terminations=new DataGrid {AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false,Margin=new Thickness(4)};
        private GeneralIcHistory _history;
        public PhysicalGeneralIcWindow(PhysicalAssemblyRun run,PhysicalAssemblyRun coarse=null)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            _coarse=coarse;
            var ids=run.Document.Components.Where(p=>p.Analog?.GeneralIc!=null).Select(p=>p.Id).ToArray();
            if(ids.Length==0||run.Samples.Count<2) throw new ArgumentException("Actual accepted finite-pin general IC trajectory required; a candidate catalog entry is not a substitute.");
            Title="Actual general IC pins / hybrid timing / thermal work";
            Width=1330;
            Height=850;
            MinWidth=950;
            MinHeight=580;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(8)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var settings=new StackPanel {Width=335,Margin=new Thickness(4)};
            var scroll=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual accepted interval / evidence",Content=_report});
            tabs.Items.Add(new TabItem {Header="Actual history / pin traces",Content=_plot});
            tabs.Items.Add(new TabItem {Header="Actual physical pin / state visualization",Content=_preview});
            tabs.Items.Add(new TabItem {Header="Separate LOCAL explicit terminations",Content=_terminations});
            tabs.Items.Add(new TabItem {Header="Actual peripheral words / SRAM map",Content=_peripheralPanel});
            root.Children.Add(tabs);
            Heading(settings,"Actual retained IC / accepted endpoint");
            settings.Children.Add(_component);
            _index.Maximum=run.Samples.Count-1;
            _index.Value=_index.Maximum;
            settings.Children.Add(_index);
            Add(settings,"Open actual branch-level physical circuit / resistor noise…",()=>new IcCircuitWorkbenchWindow(_run) {Owner=this}.ShowDialog());
            Add(settings,"Inspect actual accepted interval",Accepted);
            Add(settings,"Summarize actual work history",()=>_report.Text=History().Describe());
            Add(settings,"Inspect actual timer/comparator decision margins",()=>_report.Text=new GeneralIcAnalogDecisionReview(_run,Id).Describe());
            Add(settings,"Export actual analog decision margins…",()=>Save("actual-general-ic-analog-decisions.csv",new GeneralIcAnalogDecisionReview(_run,Id).Csv()));
            Add(settings,"Inspect independent logic / pin contract",()=>_report.Text=GeneralIcLogicContract.Describe(Part.Analog.GeneralIc));
            Add(settings,"Inspect represented setup / hold / clock witnesses",()=>_report.Text=new GeneralIcTimingReview(_run,Id).Describe());
            Add(settings,"Export represented timing witnesses…",()=>Save("actual-general-ic-timing.csv",new GeneralIcTimingReview(_run,Id).Csv()));
            Add(settings,"Inspect actual scheduled events / sampled changes",()=>_report.Text=new GeneralIcEventLedger(_run,Id).Describe());
            Add(settings,"Inspect actual dimensional support",()=>_report.Text=new GeneralIcSupportAudit(_run,Id).Describe());
            Add(settings,"Inspect independent physical state snapshot",()=>_report.Text=Physical().Describe());
            Add(settings,"Inspect actual same-document refinement",()=>_report.Text=Refinement().Describe());
            Add(settings,"Inspect original independent coefficient evidence",()=>_report.Text=GeneralIcEvidence.Describe(Part));
            Heading(settings,"Actual peripheral conversion / protocol / power state");
            Add(settings,"Inspect committed peripheral state / SRAM cells",()=>_report.Text=new PeripheralIcSnapshot(_run,Id,Index).Describe());
            Add(settings,"Export selected actual SRAM cells…",()=>Save("actual-sram-cells.csv",new PeripheralIcSnapshot(_run,Id,Index).MemoryCsv()));
            Add(settings,"Inspect independent ADC apertures / completion",()=>_report.Text=new PeripheralConversionReview(_run,Id).Describe());
            Add(settings,"Export actual ADC apertures…",()=>Save("actual-adc-apertures.csv",new PeripheralConversionReview(_run,Id).Csv()));
            Add(settings,"Inspect actual ADC code occupancy",()=>_report.Text=new AdcCodeOccupancy(_run,Id).Describe());
            Add(settings,"Export actual ADC code occupancy…",()=>Save("actual-adc-code-occupancy.csv",new AdcCodeOccupancy(_run,Id).Csv()));
            Add(settings,"Inspect independent DAC branch currents / loading",()=>_report.Text=new PeripheralDacReview(_run,Id).Describe());
            Add(settings,"Export actual DAC branch reconstruction…",()=>Save("actual-dac-network.csv",new PeripheralDacReview(_run,Id).Csv()));
            Add(settings,"Inspect independently decoded actual SPI bus",()=>_report.Text=new SpiSramBusReview(_run,Id).Describe());
            Add(settings,"Export decoded actual SPI bytes…",()=>Save("actual-spi-bytes.csv",new SpiSramBusReview(_run,Id).BytesCsv()));
            Add(settings,"Export independently checked SRAM changes…",()=>Save("actual-spi-cell-changes.csv",new SpiSramBusReview(_run,Id).CellsCsv()));
            Add(settings,"Inspect same-document peripheral memory refinement",()=>_report.Text=new PeripheralMemoryRefinement(_coarse,_run,Id).Describe());
            Add(settings,"Export exact peripheral refinement differences…",()=>Save("actual-peripheral-memory-refinement.csv",new PeripheralMemoryRefinement(_coarse,_run,Id).Csv()));
            Add(settings,"Inspect peripheral state / deadline / coast audit",()=>_report.Text=new PeripheralStateAudit(_run,Id).Describe());
            Add(settings,"Export peripheral state / coast witnesses…",()=>Save("actual-peripheral-states.csv",new PeripheralStateAudit(_run,Id).Csv()));
            Add(settings,"Inspect represented peripheral timing",()=>_report.Text=new PeripheralTimingReview(_run,Id).Describe());
            Add(settings,"Export represented peripheral timing…",()=>Save("actual-peripheral-timing.csv",new PeripheralTimingReview(_run,Id).Csv()));
            Add(settings,"Inspect actual PWM / bridge exposure",()=>_report.Text=new PeripheralPowerReview(_run,Id).Describe());
            Add(settings,"Export actual PWM / bridge intervals…",()=>Save("actual-peripheral-power.csv",new PeripheralPowerReview(_run,Id).Csv()));
            Heading(settings,"Selected actual pin / plotted quantity");
            settings.Children.Add(_pin);
            settings.Children.Add(_quantity);
            Add(settings,"Export actual interval work history…",()=>Save("actual-general-ic-history.csv",History().Csv()));
            Add(settings,"Export actual all-pin currents / voltages…",()=>Save("actual-general-ic-pins.csv",History().PinsCsv()));
            Add(settings,"Export actual branch work / resistance…",()=>Save("actual-general-ic-branches.csv",History().BranchesCsv()));
            Add(settings,"Export actual committed event ledger…",()=>Save("actual-general-ic-events.csv",new GeneralIcEventLedger(_run,Id).Csv()));
            Add(settings,"Export actual dimensional support…",()=>Save("actual-general-ic-support.csv",new GeneralIcSupportAudit(_run,Id).Csv()));
            Add(settings,"Export actual geometry and pin state…",()=>Save("actual-general-ic-geometry.csv",Physical().Csv()));
            Add(settings,"Export actual refinement pairs…",()=>Save("actual-general-ic-refinement.csv",Refinement().Csv()));
            Heading(settings,"Separate LOCAL frozen-digital response");
            Field(settings,"Local frequency [Hz]",_frequency);
            Field(settings,"Local ambient perturbation real [K]",_ambientReal);
            Field(settings,"Local ambient perturbation imaginary [K]",_ambientImaginary);
            Add(settings,"Inspect LOCAL response for explicit terminations",()=>_report.Text=Local().Describe());
            Add(settings,"Export matching LOCAL full Y / loaded response…",()=>Save("local-general-ic-response.csv",Local().Csv()));
            Field(settings,"Local log sweep first Hz",_sweepFirst);
            Field(settings,"Local log sweep last Hz",_sweepLast);
            Field(settings,"Local log sweep sample count",_sweepCount);
            Field(settings,"Driving actual pin (receiving pin uses selected pin)",_drivePin);
            settings.Children.Add(_electrothermal);
            Add(settings,"Inspect LOCAL selected-port frequency samples",()=>_report.Text=Sweep().Describe());
            Add(settings,"Export matching LOCAL frequency samples…",()=>Save("local-general-ic-frequency-samples.csv",Sweep().Csv()));
            settings.Children.Add(new TextBlock {
                Text="Every LOCAL non-VSS pin needs an explicit open or finite source/load termination on the terminations tab. Sources are peak infinitesimal phasors, not new MAIN drives. Local logic/channel selection and event schedule are frozen. No logic propagation, timer oscillation spectrum, PSRR/noise qualification or manufacturer bandwidth is inferred.",
                Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap
            });
            settings.Children.Add(new TextBlock {
                Text="Physical pin colors use actual accepted relative voltages. Explanatory die cells show next committed logical memory, not preceding-interval currents or microscopic transistor activity. Initial current/work is unavailable; package layout is educational, not manufacturer CAD/pinout. Failed domain/setup/hold checks must not be relabelled as validated operation.",
                Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap
            });
            TextColumn("Actual pin","Pin",95,true);
            _terminations.Columns.Add(new DataGridCheckBoxColumn {Header="Open",Binding=new System.Windows.Data.Binding("Open"),Width=60});
            TextColumn("Finite ohms","Ohms",100,false);
            TextColumn("Source real V","RealVolts",110,false);
            TextColumn("Source imag V","ImaginaryVolts",110,false);
            _terminations.ItemsSource=_terms;
            _component.SelectionChanged+=(s,e)=>Guard(SelectComponent);
            _index.ValueChanged+=(s,e)=>Guard(Accepted);
            _pin.SelectionChanged+=(s,e)=>Guard(Plot);
            _quantity.SelectionChanged+=(s,e)=>Guard(Plot);
            _quantity.ItemsSource=GeneralIcHistoryPlot.Quantities;
            _quantity.SelectedIndex=0;
            _component.ItemsSource=ids;
            _component.SelectedIndex=0;
        }
        private readonly PeripheralStatePanel _peripheralPanel=new PeripheralStatePanel();
        private string Id => _component.SelectedItem as string??throw new ArgumentException("Select an actual retained general IC.");
        private int Index => Math.Clamp((int)Math.Round(_index.Value),1,_run.Samples.Count-1);
        private AssemblyComponent Part => _run.Document.Components.Single(p=>p.Id==Id);
        private GeneralIcHistory History() => _history??=new GeneralIcHistory(_run,Id);
        private GeneralIcPhysicalSnapshot Physical() => new GeneralIcPhysicalSnapshot(Part,_run,_run.Samples[Index]);
        private GeneralIcRefinement Refinement() => new GeneralIcRefinement(_coarse??throw new ArgumentException("Retain a same-document smaller-step pair in the parent workbench first; this inspector never starts a solve."),_run,Id);
        private void SelectComponent()
        {
            if(_component.SelectedItem==null) return;
            _history=null;
            _plot.Clear();
            _pin.ItemsSource=Part.PinIds;
            _pin.SelectedIndex=0;
            _drivePin.ItemsSource=Part.PinIds.Where(p=>p!="VSS").ToArray();
            _drivePin.SelectedIndex=0;
            _terms.Clear();
            foreach(string pin in Part.PinIds.Where(p=>p!="VSS")) _terms.Add(new GeneralIcTerminationRow {Pin=pin,Open=pin!="VDD",Ohms="1000"});
            Accepted();
            Plot();
        }
        private void Accepted()
        {
            if(_component.SelectedItem==null) return;
            _report.Text=new GeneralIcInterval(_run,Id,Index).Describe();
            _preview.SetAssembly(PhysicalAssemblyVisual.Body(Part,_run,_run.Samples[Index],true),Part.Span*1.2,"Actual accepted pin voltages/temperature and next committed logical state; explanatory macro internals, not manufacturer CAD or transistor activity.");
            _peripheralPanel.Set(_run,Id,Index);
            _status.Text=Id+" / accepted endpoint "+Index+" at "+_run.Samples[Index].Seconds.ToString("G10",CultureInfo.InvariantCulture)+" s; complete run = "+_run.IsComplete;
        }
        private void Plot()
        {
            if(_component.SelectedItem==null||!(_pin.SelectedItem is string pin)||!(_quantity.SelectedItem is string quantity)) return;
            _plot.Set(History(),pin,quantity);
        }
        private GeneralIcFrozenResponse Local()
        {
            _terminations.CommitEdit(DataGridEditingUnit.Cell,true);
            _terminations.CommitEdit(DataGridEditingUnit.Row,true);
            return new GeneralIcFrozenResponse(_run,Id,Index,Number(_frequency.Text),_terms.Select(p=>p.Read()),new Complex(Number(_ambientReal.Text),Number(_ambientImaginary.Text)));
        }
        private GeneralIcFrequencySweep Sweep()
        {
            _terminations.CommitEdit(DataGridEditingUnit.Cell,true);
            _terminations.CommitEdit(DataGridEditingUnit.Row,true);
            if(!int.TryParse(_sweepCount.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int count)) throw new ArgumentException("Explicit integer LOCAL sweep sample count required.");
            return new GeneralIcFrequencySweep(_run,Id,Index,_pin.SelectedItem as string??throw new ArgumentException("Select a non-VSS receiving pin."),_drivePin.SelectedItem as string??throw new ArgumentException("Select an actual driving pin."),_electrothermal.IsChecked==true,Number(_sweepFirst.Text),Number(_sweepLast.Text),count,_terms.Select(p=>p.Read()),new Complex(Number(_ambientReal.Text),Number(_ambientImaginary.Text)));
        }
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture local input required.");
            return value;
        }
        private void TextColumn(string title,string path,double width,bool readOnly)
            => _terminations.Columns.Add(new DataGridTextColumn {Header=title,Binding=new System.Windows.Data.Binding(path),Width=width,IsReadOnly=readOnly});
        private static TextBox Input(string value) => new TextBox {Text=value,Margin=new Thickness(4)};
        private static void Heading(Panel panel,string text) => panel.Children.Add(new TextBlock {Text=text,FontWeight=FontWeights.SemiBold,Margin=new Thickness(4,12,4,4),TextWrapping=TextWrapping.Wrap});
        private static void Field(Panel panel,string text,Control control)
        {
            panel.Children.Add(new TextBlock {Text=text,Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap});
            panel.Children.Add(control);
        }
        private void Add(Panel panel,string text,Action action)
        {
            var button=new Button {Content=text,Margin=new Thickness(4),Padding=new Thickness(5)};
            button.Click+=(s,e)=>Guard(action);
            panel.Children.Add(button);
        }
        private void Guard(Action action)
        {
            try {action();}
            catch(Exception ex) {_status.Text="Refused: "+ex.Message;}
        }
        private void Save(string name,string text)
        {
            var dialog=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter="CSV (*.csv)|*.csv|All files (*.*)|*.*"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,text);
        }
    }
}
