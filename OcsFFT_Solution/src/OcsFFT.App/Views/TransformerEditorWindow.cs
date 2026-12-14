using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Parts;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class TransformerEditRow
    {
        public string Key { get; set; }
        public string Value { get; set; }
        public string Unit { get; set; }
        public string Meaning { get; set; }
        public string Evidence { get; set; }
    }
    internal sealed partial class TransformerEditorWindow : Window
    {
        private readonly PartTemplate _template;
        private TransformerConstruction _original;
        private PartValue _reviewed;
        private TransformerFixture _fixture;
        private TransformerFixtureRun _run;
        private CancellationTokenSource _cancellation;
        private readonly ObservableCollection<TransformerEditRow> _rows=new ObservableCollection<TransformerEditRow>();
        private readonly Dictionary<string,TextBox> _fields=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly CheckBox _bridge=new CheckBox {Content="Attach explicit nonlinear bridge + reservoir in fixture only",Margin=new Thickness(5)};
        private readonly ComboBox _style=new ComboBox {Margin=new Thickness(4),ItemsSource=Enum.GetValues<TransformerBodyStyle>()};
        private readonly ComboBox _method=new ComboBox {Margin=new Thickness(4),ItemsSource=Enum.GetValues<IntegrationMethod>()};
        private readonly ComboBox _driven=new ComboBox {Margin=new Thickness(4)};
        private readonly DataGrid _inputs=new DataGrid {AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false,MinHeight=250};
        private readonly DataGrid _readout=new DataGrid {AutoGenerateColumns=true,IsReadOnly=true,CanUserAddRows=false};
        private readonly StackPanel _form=new StackPanel();
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private readonly TextBlock _timeLabel=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private readonly Slider _time=new Slider {Minimum=0,Maximum=.003,Margin=new Thickness(5)};
        private readonly TransformerViewport _viewport=new TransformerViewport();
        private readonly TransformerTraceView _trace=new TransformerTraceView();
        private readonly Button _accept=new Button {Content="Use reviewed transformer in project",Margin=new Thickness(4),IsEnabled=false};
        public PartValue ConfiguredValue { get; private set; }
        public TransformerEditorWindow(PartTemplate template,PartValue value)
        {
            if(template==null||value?.Magnetic?.Transformer==null||!TransformerPresets.Supports(template.Definition.Value))
                throw new ArgumentException("An explicit project transformer definition and complete construction required.");
            _template=template;
            Title="Project transformer configuration · "+template.TechnologyName;
            Width=1480;
            Height=940;
            MinWidth=1100;
            MinHeight=650;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(10)};
            var notice=Note("This model is placeable in the main project. Independent winding turns/dots/DCR, core reluctance and terminal loss/capacitance are compiled by the existing circuit builder. All presets are explicit educational assumptions, not manufacturer parts or mains-safe transformers. Saturation is withheld outside the declared linear B range.");
            DockPanel.SetDock(notice,Dock.Top);
            root.Children.Add(notice);
            var footer=new StackPanel();
            var actions=new WrapPanel();
            var review=Button("Review construction / compiled inventory");
            var run=Button("Run connected transient fixture");
            var ac=Button("Solve full AC fixture");
            var refine=Button("Compare explicit half-step run");
            var cancel=Button("Cancel worker");
            var load=Button("Load construction JSON…");
            var save=Button("Export reviewed construction…");
            var report=Button("Export current report…");
            var windings=Button("Export accepted winding CSV…");
            var fields=Button("Export accepted fields/loss CSV…");
            foreach(var button in new[] {review,run,ac,refine,cancel,load,save,report,windings,fields,_accept}) actions.Children.Add(button);
            actions.Children.Add(new Button {Content="Close without applying",IsCancel=true,Margin=new Thickness(4)});
            AddInspectionActions(actions);
            footer.Children.Add(actions);
            footer.Children.Add(_status);
            DockPanel.SetDock(footer,Dock.Bottom);
            root.Children.Add(footer);
            var layout=new Grid();
            layout.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(470)});
            layout.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            layout.Children.Add(new ScrollViewer {Content=_form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            var tabs=new TabControl {Margin=new Thickness(8,0,0,0)};
            var physical=new DockPanel();
            var clock=new StackPanel();
            clock.Children.Add(_timeLabel);
            clock.Children.Add(_time);
            DockPanel.SetDock(clock,Dock.Bottom);
            physical.Children.Add(clock);
            physical.Children.Add(_viewport);
            tabs.Items.Add(new TabItem {Header="Actual project meshes",Content=physical});
            tabs.Items.Add(new TabItem {Header="Accepted fixture trace",Content=_trace});
            tabs.Items.Add(new TabItem {Header="Accepted winding readout",Content=_readout});
            tabs.Items.Add(new TabItem {Header="Construction / evidence",Content=_report});
            Grid.SetColumn(tabs,1);
            layout.Children.Add(tabs);
            root.Children.Add(layout);
            Content=root;
            foreach(string column in new[] {"Key","Value","Unit","Meaning","Evidence"})
                _inputs.Columns.Add(new DataGridTextColumn {Header=column,Binding=new System.Windows.Data.Binding(column),IsReadOnly=column!="Value",Width=new DataGridLength(column=="Meaning"||column=="Evidence"?230:140)});
            _inputs.CellEditEnding+=(s,e)=>Invalidate();
            _bridge.Checked+=(s,e)=>Invalidate();
            _bridge.Unchecked+=(s,e)=>Invalidate();
            _style.SelectionChanged+=(s,e)=>Invalidate();
            _method.SelectionChanged+=(s,e)=>Invalidate();
            _driven.SelectionChanged+=(s,e)=>Invalidate();
            review.Click+=(s,e)=>Review();
            run.Click+=async (s,e)=>await RunFixtureAsync();
            ac.Click+=async (s,e)=>await AcAsync();
            refine.Click+=async (s,e)=>await RefineAsync();
            cancel.Click+=(s,e)=>_cancellation?.Cancel();
            load.Click+=(s,e)=>LoadConstruction();
            save.Click+=(s,e)=>Export("transformer-construction.json","JSON (*.json)|*.json",()=>TransformerConstructionJson.Write(RequireReview().Magnetic.Transformer));
            report.Click+=(s,e)=>Export("transformer-report.txt","Text (*.txt)|*.txt",()=> { RequireReview(); return _report.Text; });
            windings.Click+=(s,e)=>Export("transformer-windings.csv","CSV (*.csv)|*.csv",()=>RequireRun().WindingCsv());
            fields.Click+=(s,e)=>Export("transformer-fields.csv","CSV (*.csv)|*.csv",()=>RequireRun().FieldCsv());
            _accept.Click+=(s,e)=> { if(_reviewed==null||_cancellation!=null) return; ConfiguredValue=_reviewed; DialogResult=true; };
            _time.ValueChanged+=(s,e)=>PreviewTime();
            Closed+=(s,e)=>_cancellation?.Cancel();
            Install(value.Magnetic.Transformer);
        }
        private void Install(TransformerConstruction construction)
        {
            if(construction.WindingCount!=MagneticAssemblyModel.DefinitionWindings(_template.Definition.Value))
                throw new ArgumentException("Imported construction cannot substitute the selected physical pin count.");
            TransformerGeometry.RequirePackageEnvelope(construction,_template.Footprint);
            _original=construction;
            _rows.Clear();
            _fields.Clear();
            foreach(var control in new System.Windows.UIElement[] {_driven,_method,_bridge})
                if(System.Windows.Media.VisualTreeHelper.GetParent(control) is Panel oldPanel) oldPanel.Children.Remove(control);
            _form.Children.Clear();
            _style.SelectedItem=construction.Style;
            _form.Children.Add(_style);
            _form.Children.Add(Note("SI inputs are independent and attributed. Coil display turns are representative; actual integer turns drive the electrical model. Package dimensions cannot exceed the registered placement envelope."));
            foreach(var rule in TransformerConstruction.Rules(construction.WindingCount))
                _rows.Add(new TransformerEditRow {Key=rule.Key,Value=N(construction.Value(rule.Key)),Unit=rule.Unit,Meaning=rule.Meaning,Evidence=construction.Parameter(rule.Key).Provenance.ToString()});
            _inputs.ItemsSource=_rows;
            _form.Children.Add(_inputs);
            var fixture=TransformerFixtureSettings.Educational(construction.WindingCount);
            _driven.Items.Clear();
            for(int i=0;i<construction.WindingCount;i++) _driven.Items.Add(i+1);
            _driven.SelectedIndex=0;
            _method.SelectedItem=fixture.Method;
            var panel=new StackPanel();
            panel.Children.Add(Note("SEPARATE GROUNDED-RETURN CHARACTERIZATION FIXTURE: every winding end is explicitly grounded here. These connections never change the project. Drive selection determines step-up/down; loads apply to all other windings."));
            panel.Children.Add(_driven);
            panel.Children.Add(_method);
            Add(panel,"rms","Source [V RMS]",fixture.SourceVoltsRms);
            Add(panel,"sourceR","Explicit source resistance [ohm]",fixture.SourceResistanceOhms);
            Add(panel,"frequency","Source frequency [Hz]",fixture.FrequencyHz);
            Add(panel,"offset","DC source offset [V]",fixture.OffsetVolts);
            Add(panel,"step","Maximum integration step [s]",fixture.MaximumStepSeconds);
            Add(panel,"duration","Duration from DC equilibrium [s]",fixture.DurationSeconds);
            for(int i=0;i<construction.WindingCount;i++) Add(panel,"load"+i,"Winding "+(i+1)+" load [ohm], ignored only when driven",fixture.LoadOhms[i]);
            panel.Children.Add(_bridge);
            Add(panel,"bridgeWinding","Rectified winding [1-based index, must not be driven]",2);
            Add(panel,"bridgeR","Rectifier load [ohm]",1000);
            Add(panel,"bridgeC","Reservoir [F]",1e-6);
            Add(panel,"bridgeReferenceR","Explicit negative-to-reference resistor [ohm]",1e8);
            Add(panel,"bridgeIs","Diode Is [A]",1e-12);
            Add(panel,"bridgeN","Diode emission coefficient",1.7);
            Add(panel,"bridgeRs","Diode series R [ohm]",.2);
            Add(panel,"bridgeVmin","Diode reverse model boundary [V], not rating",-100);
            Add(panel,"bridgeVmax","Diode forward model boundary [V], not rating",2);
            _form.Children.Add(new Expander {Header="Actual connected fixture settings",Content=panel,IsExpanded=true,Margin=new Thickness(4)});
            Review();
        }
        private void Invalidate()
        {
            _reviewed=null;
            _fixture=null;
            _acCsv=null;
            _run=null;
            _accept.IsEnabled=false;
            _readout.ItemsSource=null;
            _trace.SetRun(null);
            _report.Text="Inputs changed; prior evidence invalidated. Review before applying or solving.";
            _status.Text="No unreviewed input has been applied to the project.";
        }
        private void Review()
        {
            if(_original==null||_cancellation!=null) return;
            _inputs.CommitEdit(DataGridEditingUnit.Cell,true);
            _inputs.CommitEdit(DataGridEditingUnit.Row,true);
            Invalidate();
            try
            {
                var parameters=new List<ParameterSpec>();
                foreach(var row in _rows)
                {
                    double value=Number(row.Value);
                    parameters.Add(value==_original.Value(row.Key)?_original.Parameter(row.Key):ParameterSpec.Exact(row.Key,row.Unit,value,
                        new Provenance(SourceKind.UserDefined,"Explicit edited transformer construction assumption; not manufacturer calibrated")));
                }
                var construction=new TransformerConstruction(_original.Id,(TransformerBodyStyle)_style.SelectedItem,_original.WindingCount,parameters);
                TransformerGeometry.RequirePackageEnvelope(construction,_template.Footprint);
                var valueMap=new PartValue(construction.Primary(),magnetic:construction.ToMagnetic());
                var loads=Enumerable.Range(0,construction.WindingCount).Select(i=>F("load"+i)).ToArray();
                var settings=new TransformerFixtureSettings(_driven.SelectedIndex,F("rms"),F("sourceR"),F("frequency"),F("offset"),F("step"),F("duration"),(IntegrationMethod)_method.SelectedItem,loads);
                TransformerRectifierSettings bridge=null;
                if(_bridge.IsChecked==true)
                {
                    double winding=F("bridgeWinding");
                    if(winding!=Math.Truncate(winding)||winding<1||winding>construction.WindingCount) throw new ArgumentException("Bridge winding must be an actual integer winding index.");
                    bridge=new TransformerRectifierSettings((int)winding-1,F("bridgeR"),F("bridgeC"),F("bridgeReferenceR"),F("bridgeIs"),F("bridgeN"),F("bridgeRs"),F("bridgeVmin"),F("bridgeVmax"));
                }
                var fixture=new TransformerFixture(_template,valueMap,settings,bridge);
                _reviewed=valueMap;
                _fixture=fixture;
                _viewport.ShowConstruction(construction,_template.Footprint);
                _report.Text=construction.Describe()+"\n"+new TransformerGeometry(construction).Describe()+"\nCompiled fixture primitives: "+fixture.Network.Elements.Count+". No solve performed by review.";
                _time.Maximum=settings.DurationSeconds;
                _accept.IsEnabled=true;
                _status.Text="Complete transformer construction, physical envelope and compiled loss/capacitive inventory reviewed. Applying stores the model in the project; fixture results never alter wiring.";
            }
            catch(Exception ex) when(InputError(ex)) { _status.Text="Transformer review refused: "+ex.Message; }
        }
        private void Add(Panel panel,string key,string label,double value)
        {
            panel.Children.Add(Note(label));
            var box=new TextBox {Text=N(value),Margin=new Thickness(5)};
            box.TextChanged+=(s,e)=>Invalidate();
            _fields.Add(key,box);
            panel.Children.Add(box);
        }
        private double F(string key) => Number(_fields[key].Text);
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant SI number required.");
            return value;
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static TextBlock Note(string text) => new TextBlock {Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private static Button Button(string text) => new Button {Content=text,Margin=new Thickness(4)};
        private static bool InputError(Exception ex) => ex is ArgumentException||ex is InvalidOperationException||ex is IOException||ex is UnauthorizedAccessException||ex is JsonException||ex is ArithmeticException;
        private PartValue RequireReview() => _reviewed??throw new ArgumentException("Review transformer inputs first.");
        private TransformerFixtureRun RequireRun() => _run??throw new ArgumentException("Complete the reviewed connected fixture run first.");
    }
}
