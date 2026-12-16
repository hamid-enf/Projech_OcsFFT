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

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PhysicalInstrumentationWindow : Window
    {
        private readonly PhysicalAssemblyRun _run;
        private readonly ComboBox _component=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _sweepQuantity=new ComboBox {Margin=new Thickness(4)};
        private readonly InstrumentationSweepPlot _sweepPlot=new InstrumentationSweepPlot();
        private readonly ComboBox _quantity=new ComboBox {Margin=new Thickness(4)};
        private readonly Slider _index=new Slider {Minimum=1,Maximum=1,Value=1,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(4)};
        private readonly TextBox _frequency=Input("1000");
        private readonly TextBox _gain=Input("5000");
        private readonly TextBox _source=Input("50");
        private readonly TextBox _load=Input("10000");
        private readonly TextBox _reference=Input("1");
        private readonly TextBox _first=Input("1");
        private readonly TextBox _last=Input("1000000");
        private readonly TextBox _count=Input("81");
        private readonly CheckBox _common=new CheckBox {Content="LOCAL common-mode excitation",Margin=new Thickness(4)};
        private readonly CheckBox _cutaway=new CheckBox {Content="Illustrative independent-stage cutaway",IsChecked=false,Margin=new Thickness(4)};
        private readonly TextBlock _status=new TextBlock {Margin=new Thickness(5),TextWrapping=TextWrapping.Wrap};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly ComponentAssemblyViewport _preview=new ComponentAssemblyViewport();
        private readonly InstrumentationHistoryPlot _plot=new InstrumentationHistoryPlot();
        private InstrumentationIntervalHistory _history;
        private InstrumentationLoadedPorts _loaded;
        private InstrumentationFrequencySweep _sweep;
        private bool _refreshing;
        private string ComponentId => _component.SelectedItem as string??throw new ArgumentException("Select an actual independent instrumentation component.");
        private AssemblyComponent Component => _run.Document.Components.Single(c=>c.Id==ComponentId);
        private int Index => Math.Clamp((int)Math.Round(_index.Value),1,_run.Samples.Count-1);
        public PhysicalInstrumentationWindow(PhysicalAssemblyRun run)
        {
            _run=run??throw new ArgumentNullException(nameof(run));
            if(run.Samples.Count<2) throw new ArgumentException("Actual accepted instrumentation trajectory required; initial conditions alone are not operating proof.");
            var ids=run.Document.Components.Where(c=>c.Analog?.Instrumentation!=null).Select(c=>c.Id).ToArray();
            if(ids.Length==0) throw new ArgumentException("No independent three-stage instrumentation construction in this actual run. The earlier fixed-gain instrumentation model remains explicitly separate; place the three-stage variant from the physical library.");
            Title="Actual independent instrumentation stages / real gain terminals";
            Width=1220;
            Height=810;
            MinWidth=880;
            MinHeight=570;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(8)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var settings=new StackPanel {Width=340,Margin=new Thickness(5)};
            var scroll=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual stages / local numerical report",Content=_report});
            tabs.Items.Add(new TabItem {Header="Actual interval history",Content=_plot});
            tabs.Items.Add(new TabItem {Header="Separate LOCAL frequency plot",Content=_sweepPlot});
            tabs.Items.Add(new TabItem {Header="Independent physical body",Content=_preview});
            root.Children.Add(tabs);
            Heading(settings,"Actual solved component / accepted endpoint");
            settings.Children.Add(_component);
            _index.Maximum=run.Samples.Count-1;
            _index.Value=_index.Maximum;
            settings.Children.Add(_index);
            Add(settings,"Inspect actual accepted stage endpoint",Accepted);
            Add(settings,"Inspect actual gain-node wiring / attachments",()=>_report.Text=new InstrumentationActualWiring(_run.Document,ComponentId).Describe());
            Add(settings,"Summarize actual interval work / storage",()=>_report.Text=History().Describe());
            Add(settings,"Export actual interval work history…",()=>Save("actual-instrumentation-work.csv",History().Csv()));
            Add(settings,"Export actual pin voltages / currents / power…",()=>Save("actual-instrumentation-pins.csv",InstrumentationIntervalHistory.TerminalCsv(_run,ComponentId)));
            Add(settings,"Inspect represented domain margins",()=>_report.Text=new InstrumentationSupportAudit(_run,ComponentId).Describe());
            Add(settings,"Export represented domain witnesses…",()=>Save("actual-instrumentation-domains.csv",new InstrumentationSupportAudit(_run,ComponentId).Csv()));
            Heading(settings,"Actual history quantity (no synthetic initial current)");
            settings.Children.Add(_quantity);
            settings.Children.Add(_cutaway);
            Heading(settings,"Separate LOCAL fixed-rail characterization");
            Field(settings,"Local frequency [Hz]",_frequency);
            Field(settings,"RG1–RG2 resistor [ohm] or open",_gain);
            Field(settings,"Each input source resistance [ohm]",_source);
            Field(settings,"Output load [ohm]",_load);
            Field(settings,"REF source resistance [ohm]",_reference);
            settings.Children.Add(_common);
            Add(settings,"Inspect complete local signal-port admittance",()=>_report.Text=Matrix().Describe());
            Add(settings,"Export local signal-port admittance…",()=>Save("local-instrumentation-Y.csv",Matrix().Csv()));
            Add(settings,"Solve explicitly terminated LOCAL ports",EvaluateLocalLoading);
            Add(settings,"Export matching local voltage-envelope warnings…",()=>Save("local-instrumentation-excursion.csv",new InstrumentationLocalExcursion(_loaded??throw new InvalidOperationException("Evaluate matching local ports first.")).Csv()));
            Add(settings,"Export matching local terminated response…",()=>Save("local-instrumentation-loaded.csv",(_loaded??throw new InvalidOperationException("Evaluate the current local termination first.")).Csv()));
            Heading(settings,"Separate LOCAL logarithmic sweep");
            _sweepQuantity.ItemsSource=InstrumentationSweepPlot.Quantities;
            _sweepQuantity.SelectedIndex=0;
            _sweepQuantity.SelectionChanged+=(s,e)=>Guard(()=> {if(_sweep!=null) _sweepPlot.Set(_sweep,(string)_sweepQuantity.SelectedItem);});
            settings.Children.Add(_sweepQuantity);
            Field(settings,"First frequency [Hz]",_first);
            Field(settings,"Last frequency [Hz]",_last);
            Field(settings,"Explicit log sample count",_count);
            Add(settings,"Characterize local differential / common response",Sweep);
            Add(settings,"Export matching local sweep…",()=>Save("local-instrumentation-sweep.csv",(_sweep??throw new InvalidOperationException("Evaluate the current local sweep first.")).Csv()));
            settings.Children.Add(new TextBlock {
                Text="LOCAL controls never alter MAIN wiring or insert its missing gain resistor, load or rail supply. The real transient uses actual circuit nodes and finite sources. Local peak phasors are infinitesimal normalized derivatives at this accepted endpoint; a one-volt normalization is not a permitted large-signal input.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)
            });
            settings.Children.Add(new TextBlock {
                Text="Cutaway triangles and feedback routes are explanatory topology, not manufacturer die layout. Blue / violet / green bars show actual plus-front / minus-front / final voltages as fractions of actual rail span, not temperature, charge energy or device gain. Physical package pins and body dimensions come from their independent retained package.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)
            });
            _component.SelectionChanged+=(s,e)=>Guard(SelectComponent);
            _index.ValueChanged+=(s,e)=>Guard(()=> {InvalidateLocal();Accepted();});
            _quantity.SelectionChanged+=(s,e)=>Guard(Plot);
            _cutaway.Checked+=(s,e)=>Guard(Preview);
            _cutaway.Unchecked+=(s,e)=>Guard(Preview);
            _quantity.ItemsSource=InstrumentationHistoryPlot.Quantities;
            _quantity.SelectedIndex=0;
            foreach(var field in new[] {_frequency,_gain,_source,_load,_reference,_first,_last,_count}) field.TextChanged+=(s,e)=>InvalidateLocal();
            _common.Checked+=(s,e)=>InvalidateLocal();
            _common.Unchecked+=(s,e)=>InvalidateLocal();
            _component.ItemsSource=ids;
            _component.SelectedIndex=0;
        }
        private void InvalidateLocal()
        {
            bool hadResult=_loaded!=null||_sweep!=null;
            _loaded=null;
            _sweep=null;
            _sweepPlot.Clear();
            if(hadResult)
            {
                _report.Text="Local settings or the accepted source endpoint changed. Reevaluate matching local ports/sweep before interpreting or exporting a local result. Actual MAIN history remains unchanged.";
                _status.Text="Previous LOCAL result invalidated; no stale local export is permitted.";
            }
        }
        private void SelectComponent()
        {
            if(_refreshing||_component.SelectedItem==null) return;
            _refreshing=true;
            try
            {
                _history=null;
                InvalidateLocal();
                _plot.Clear();
                _report.Clear();
            }
            finally {_refreshing=false;}
            Accepted();
            Plot();
        }
        private InstrumentationIntervalHistory History() => _history??=new InstrumentationIntervalHistory(_run,ComponentId);
        private InstrumentationOperatingPoint Point() => new InstrumentationOperatingPoint(_run,ComponentId,Index);
        private InstrumentationPortMatrix Matrix() => new InstrumentationPortMatrix(Point(),Number(_frequency.Text));
        private void Accepted()
        {
            if(_refreshing||_component.SelectedItem==null) return;
            var point=Point();
            var receipt=new InstrumentationInterval(_run,ComponentId,Index);
            _report.Text=point.Describe()+"\n"+receipt.Describe();
            _status.Text=ComponentId+" / accepted endpoint "+Index+" at "+point.Seconds.ToString("G9",CultureInfo.InvariantCulture)+" s; actual run complete = "+_run.IsComplete;
            Preview();
        }
        private void Preview()
        {
            if(_component.SelectedItem==null) return;
            var part=Component;
            _preview.SetAssembly(AssemblyAnalogVisual.Create(part,_run,_run.Samples[Index],_cutaway.IsChecked==true),part.Span*1.35,"Declared retained body/pins; explanatory three-stage topology, not CAD or calibrated emission. Accepted actual voltage bars only.");
        }
        private void Plot()
        {
            if(_refreshing||_component.SelectedItem==null||!(_quantity.SelectedItem is string quantity)) return;
            _plot.Set(History(),quantity);
        }
        private double? Gain()
        {
            if(string.Equals(_gain.Text.Trim(),"open",StringComparison.OrdinalIgnoreCase)) return null;
            return Number(_gain.Text);
        }
        private void EvaluateLocalLoading()
        {
            var matrix=Matrix();
            var terms=_common.IsChecked==true?InstrumentationLoadedPorts.CommonMode(Number(_source.Text),Number(_load.Text),Number(_reference.Text))
                :InstrumentationLoadedPorts.Differential(Number(_source.Text),Number(_load.Text),Number(_reference.Text));
            _loaded=new InstrumentationLoadedPorts(matrix,terms,Gain());
            _report.Text=_loaded.Describe()+"\n"+new InstrumentationLocalExcursion(_loaded).Describe();
            _status.Text="Separate LOCAL frozen response computed; actual MAIN nodes and accepted history remain unchanged.";
        }
        private void Sweep()
        {
            if(!int.TryParse(_count.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int count)) throw new ArgumentException("An explicit integer local sample count is required.");
            _sweep=new InstrumentationFrequencySweep(Point(),Number(_first.Text),Number(_last.Text),count,Number(_source.Text),Number(_load.Text),Number(_reference.Text),Gain());
            _report.Text=_sweep.Describe();
            _sweepPlot.Set(_sweep,(string)_sweepQuantity.SelectedItem);
            _status.Text="Separate LOCAL differential/common sweeps computed at one accepted endpoint; this is not a new transient or manufacturer bandwidth qualification.";
        }
        private static TextBox Input(string value) => new TextBox {Text=value,Margin=new Thickness(4),MinWidth=95};
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture SI number required.");
            return value;
        }
        private static void Heading(Panel panel,string text) => panel.Children.Add(new TextBlock {Text=text,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,12,4,4)});
        private static void Field(Panel panel,string title,Control field)
        {
            panel.Children.Add(new TextBlock {Text=title,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            panel.Children.Add(field);
        }
        private void Add(Panel panel,string title,Action action)
        {
            var button=new Button {Content=title,Margin=new Thickness(4),Padding=new Thickness(5)};
            button.Click+=(s,e)=>Guard(action);
            panel.Children.Add(button);
        }
        private void Guard(Action action)
        {
            try {action();}
            catch(Exception ex) {_status.Text="Refused: "+ex.Message;}
        }
        private void Save(string name,string contents)
        {
            var dialog=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter="CSV (*.csv)|*.csv|All files (*.*)|*.*"};
            if(dialog.ShowDialog(this)==true)
            {
                File.WriteAllText(dialog.FileName,contents);
                _status.Text="Exported "+dialog.FileName;
            }
        }
    }
}
