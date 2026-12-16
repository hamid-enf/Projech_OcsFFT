using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class BrushMotorEditorWindow : Window
    {
        private readonly string _id;
        private readonly FunctionalGraphSession _session;
        private readonly ObservableCollection<FunctionalCoefficientRow> _motor=new ObservableCollection<FunctionalCoefficientRow>();
        private readonly ObservableCollection<FunctionalCoefficientRow> _load=new ObservableCollection<FunctionalCoefficientRow>();
        private readonly ObservableCollection<FunctionalCoefficientRow> _body=new ObservableCollection<FunctionalCoefficientRow>();
        private readonly ObservableCollection<FunctionalSourceEdgeRow> _edgeRows=new ObservableCollection<FunctionalSourceEdgeRow>();
        private readonly List<DataGrid> _coefficientGrids=new List<DataGrid>();
        private readonly TextBox _attribution=Input("Explicit independent educational motor/load/body/source edit, not commercial evidence");
        private readonly TextBox _torque=Input("0");
        private readonly TextBox _ambient=Input("298.15");
        private readonly TextBox _json=new TextBox {AcceptsReturn=true,AcceptsTab=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly DataGrid _edges=new DataGrid {AutoGenerateColumns=false,CanUserAddRows=true,CanUserDeleteRows=true};
        private readonly ComponentAssemblyViewport _view=new ComponentAssemblyViewport();
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        public PhysicalAssemblyDocument Result { get; private set; }
        public BrushMotorEditorWindow(PhysicalAssemblyDocument graph,string component)
        {
            _id=component;
            _session=new FunctionalGraphSession(graph??throw new ArgumentNullException(nameof(graph)));
            if(Part().Analog?.Motor==null) throw new ArgumentException("Actual motor construction required.");
            Title="Independent motor law / rigid shaft load / fixed-moving body / shaft source";
            Width=1240;
            Height=800;
            MinWidth=900;
            MinHeight=520;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(6)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var settings=new StackPanel {Width=300};
            var scroll=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            Label(settings,"Explicit changed-assumption attribution",_attribution);
            Add(settings,"Apply ALL motor/load/body grids atomically",Apply);
            Add(settings,"Accept CURRENT edited actual graph",()=> {Result=_session.Current;DialogResult=true;});
            Add(settings,"Undo accepted motor graph edit",()=> {_session.Undo();Refresh();});
            Add(settings,"Redo accepted motor graph edit",()=> {_session.Redo();Refresh();});
            Label(settings,"Shaft constant / timeline initial torque N*m",_torque);
            Add(settings,"Replace actual shaft source with constant torque",()=>Change(BrushMotorEdits.ConstantTorque(_session.Current,_id,Number(_torque),Evidence())));
            Add(settings,"Replace shaft source with explicit STEP timeline",Timeline);
            Label(settings,"Prescribed constant environment K",_ambient);
            Add(settings,"Apply actual motor environment",()=>
            {
                double kelvin=Number(_ambient);
                var environment=new AssemblyDrive(kelvin,kelvin,0,_session.Current.Duration,Evidence());
                Change(BrushMotorEdits.Replace(_session.Current,_id,Construction(),environment:environment));
            });
            Add(settings,"Write complete motor construction into JSON",()=>_json.Text=BrushMotorJson.Write(Construction()));
            Add(settings,"Adopt complete motor construction from JSON",()=>Change(BrushMotorEdits.Replace(_session.Current,_id,BrushMotorJson.Read(_json.Text))));
            Add(settings,"Review actual M+/M- package/electrical evidence",()=>_report.Text=AssemblyAnalogEvidence.Describe(Part()));
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Motor electromagnetic/thermal law",Content=Grid(_motor)});
            tabs.Items.Add(new TabItem {Header="Independent rigid load / spring / stops",Content=Grid(_load)});
            tabs.Items.Add(new TabItem {Header="Independent fixed/moving geometry",Content=Grid(_body)});
            tabs.Items.Add(new TabItem {Header="Actual shaft-source STEP boundaries",Content=_edges});
            tabs.Items.Add(new TabItem {Header="Fixed housing / moving shaft cutaway",Content=_view});
            tabs.Items.Add(new TabItem {Header="Complete MOTOR construction JSON",Content=_json});
            tabs.Items.Add(new TabItem {Header="Actual evidence / limitations",Content=_report});
            root.Children.Add(tabs);
            FunctionalCircuitDesignerWindow.Column(_edges,"Absolute seconds","Seconds",170,false);
            FunctionalCircuitDesignerWindow.Column(_edges,"Torque after edge N*m","Volts",200,false);
            _edges.ItemsSource=_edgeRows;
            Refresh();
        }
        private static TextBox Input(string value) => new TextBox {Text=value,Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap};
        private static double Number(TextBox field)
        {
            if(!double.TryParse(field.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture value required.");
            return value;
        }
        private AssemblyComponent Part() => _session.Current.Components.Single(p=>p.Id==_id);
        private BrushMotorConstruction Construction() => Part().Analog.Motor;
        private Provenance Evidence()
        {
            if(string.IsNullOrWhiteSpace(_attribution.Text)) throw new ArgumentException("Explicit changed-assumption attribution required.");
            return new Provenance(SourceKind.UserDefined,_attribution.Text);
        }
        private void Add(Panel parent,string title,Action action)
        {
            var button=new Button {Content=title,Margin=new Thickness(4),Padding=new Thickness(4)};
            button.Click+=(s,e)=>
            {
                try {action();}
                catch(Exception error) {_status.Text=error.Message;}
            };
            parent.Children.Add(button);
        }
        private static void Label(Panel parent,string text,UIElement field)
        {
            parent.Children.Add(new TextBlock {Text=text,Margin=new Thickness(4,10,4,2),TextWrapping=TextWrapping.Wrap});
            parent.Children.Add(field);
        }
        private DataGrid Grid(ObservableCollection<FunctionalCoefficientRow> rows)
        {
            var grid=new DataGrid {AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false,ItemsSource=rows};
            FunctionalCircuitDesignerWindow.Column(grid,"Coefficient","Key",180,true);
            FunctionalCircuitDesignerWindow.Column(grid,"Unit","Unit",100,true);
            FunctionalCircuitDesignerWindow.Column(grid,"Selected value","Value",110,false);
            FunctionalCircuitDesignerWindow.Column(grid,"Independent physical meaning","Meaning",480,true);
            FunctionalCircuitDesignerWindow.Column(grid,"Original attribution","Evidence",350,true);
            _coefficientGrids.Add(grid);
            return grid;
        }
        private static void Rows(ObservableCollection<FunctionalCoefficientRow> target,InstrumentedInputs inputs,IReadOnlyList<InstrumentedRule> rules)
        {
            target.Clear();
            foreach(var p in inputs.Export())
                target.Add(new FunctionalCoefficientRow {Key=p.Name,Unit=p.Unit,Value=p.Typ.ToString("G17",CultureInfo.InvariantCulture),Meaning=rules.Single(r=>r.Key==p.Name).Meaning,Evidence=p.Provenance.Reference});
        }
        private ParameterSpec[] Read(ObservableCollection<FunctionalCoefficientRow> rows,InstrumentedInputs original)
        {
            var old=original.Export().ToDictionary(p=>p.Name,StringComparer.Ordinal);
            var evidence=Evidence();
            return rows.Select(row=>
            {
                if(!double.TryParse(row.Value,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                    throw new ArgumentException("Finite coefficient required: "+row.Key);
                return old[row.Key].Typ==value?old[row.Key]:ParameterSpec.Exact(row.Key,row.Unit,value,evidence);
            }).ToArray();
        }
        private void Apply()
        {
            foreach(var grid in _coefficientGrids)
            {
                grid.CommitEdit(DataGridEditingUnit.Cell,true);
                grid.CommitEdit(DataGridEditingUnit.Row,true);
            }
            var original=Construction();
            var load=new MotorShaftLoad(original.Model.Load.Inputs.Id,Read(_load,original.Model.Load.Inputs));
            var model=new BrushMotorModel(original.Model.Inputs.Id,Read(_motor,original.Model.Inputs),load);
            var body=new BrushMotorBody(original.Body.Inputs.Id,Read(_body,original.Body.Inputs));
            Change(BrushMotorEdits.Replace(_session.Current,_id,new BrushMotorConstruction(model,body)));
        }
        private void Change(PhysicalAssemblyDocument next)
        {
            _session.Adopt(next);
            Refresh();
            _status.Text="Accepted actual draft revision "+_session.Revision+". M+/M- connectivity and body pose are retained. Geometry changes do not recalculate inertia/resistance/flux. No numerical solve/build/test was performed.";
        }
        private void Timeline()
        {
            _edges.CommitEdit(DataGridEditingUnit.Cell,true);
            _edges.CommitEdit(DataGridEditingUnit.Row,true);
            var edges=_edgeRows.Select(row=>
            {
                if(!double.TryParse(row.Seconds,NumberStyles.Float,CultureInfo.InvariantCulture,out double time)||!double.IsFinite(time)||
                    !double.TryParse(row.Volts,NumberStyles.Float,CultureInfo.InvariantCulture,out double torque)||!double.IsFinite(torque))
                    throw new ArgumentException("Every shaft STEP edge needs finite absolute seconds and torque N*m.");
                return new AssemblyDriveEdge(time,torque);
            }).ToArray();
            Change(BrushMotorEdits.TorqueTimeline(_session.Current,_id,Number(_torque),edges,Evidence()));
        }
        private void Refresh()
        {
            var c=Construction();
            Rows(_motor,c.Model.Inputs,BrushMotorModel.Rules);
            Rows(_load,c.Model.Load.Inputs,MotorShaftLoad.Rules);
            Rows(_body,c.Body.Inputs,BrushMotorBody.Rules);
            _torque.Text=Part().Drive.At(0).ToString("G17",CultureInfo.InvariantCulture);
            _ambient.Text=Part().Environment.At(0).ToString("G17",CultureInfo.InvariantCulture);
            _edgeRows.Clear();
            var drive=Part().Drive;
            if(drive.Timeline!=null)
                foreach(var edge in drive.Timeline.Edges) _edgeRows.Add(new FunctionalSourceEdgeRow {Seconds=edge.Seconds.ToString("G17",CultureInfo.InvariantCulture),Volts=edge.ValueAfter.ToString("G17",CultureInfo.InvariantCulture)});
            else if(drive.Before!=drive.During)
            {
                if(drive.On>0) _edgeRows.Add(new FunctionalSourceEdgeRow {Seconds=drive.On.ToString("G17",CultureInfo.InvariantCulture),Volts=drive.During.ToString("G17",CultureInfo.InvariantCulture)});
                if(drive.Off<=_session.Current.Duration) _edgeRows.Add(new FunctionalSourceEdgeRow {Seconds=drive.Off.ToString("G17",CultureInfo.InvariantCulture),Volts=drive.Before.ToString("G17",CultureInfo.InvariantCulture)});
            }
            var part=Part();
            _view.SetAssembly(BrushMotorVisual.Create(part,null,null,false),part.Span*1.5,"Only rotor/shaft/load disk are positioned at the explicit INITIAL angle. Fixed housing, magnets, brushes and M+/M- leads do not rotate. This is not a running simulation or manufacturer CAD.");
            _report.Text=c.Model.Describe()+"\n"+AssemblyAnalogEvidence.Describe(part);
        }
    }
}
