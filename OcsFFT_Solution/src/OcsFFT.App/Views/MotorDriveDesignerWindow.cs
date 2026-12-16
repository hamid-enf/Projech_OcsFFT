using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class MotorDriveDesignerWindow : Window
    {
        private readonly ComboBox _experiment=new ComboBox {Margin=new Thickness(4)};
        private readonly ObservableCollection<FunctionalCoefficientRow> _rows=new ObservableCollection<FunctionalCoefficientRow>();
        private readonly DataGrid _grid=new DataGrid {AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false};
        private readonly TextBox _attribution=Input("Explicit educational motor drive/source assumption edit, not manufacturer calibration");
        private readonly TextBox _json=new TextBox {AcceptsReturn=true,AcceptsTab=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly ComponentAssemblyViewport _view=new ComponentAssemblyViewport();
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private readonly CheckBox _cutaway=new CheckBox {Content="Separate fixed housing / moving rotor cutaway",IsChecked=false,Margin=new Thickness(5)};
        private MotorDriveDesign _design;
        private FunctionalGraphSession _session;
        public PhysicalAssemblyDocument Result { get; private set; }
        public MotorDriveDesignerWindow()
        {
            Title="Actual motor / finite external drive / independent rigid shaft load";
            Width=1240;
            Height=820;
            MinWidth=920;
            MinHeight=540;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(6)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var settings=new StackPanel {Width=320};
            var scroll=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            Heading(settings,"Actual educational drive experiment");
            _experiment.ItemsSource=Enum.GetValues<MotorDriveExperiment>();
            settings.Children.Add(_experiment);
            Add(settings,"Load explicit experiment defaults / replace draft",Defaults);
            Heading(settings,"Drive coefficient attribution");
            settings.Children.Add(_attribution);
            Add(settings,"Apply drive grid / rebuild complete graph",Apply);
            Add(settings,"Edit actual motor / load / fixed-moving body…",EditMotor);
            Add(settings,"Edit actual electrical graph / source timelines…",()=>
            {
                var editor=new FunctionalGraphEditorWindow(Session()) {Owner=this};
                editor.ShowDialog();
                Refresh();
            });
            Add(settings,"Install CURRENT actual edited graph",()=>
            {
                Result=Session().Current;
                DialogResult=true;
            });
            settings.Children.Add(_cutaway);
            Add(settings,"Undo actual draft graph edit",()=> {Session().Undo();Refresh();});
            Add(settings,"Redo actual draft graph edit",()=> {Session().Redo();Refresh();});
            Heading(settings,"Strict complete interchange");
            Add(settings,"Write full drive DESIGN into JSON tab",()=>_json.Text=MotorDriveJson.Write(CurrentDesign()));
            Add(settings,"Adopt complete drive DESIGN from JSON tab",()=>Adopt(MotorDriveJson.Read(_json.Text)));
            Add(settings,"Write current actual GRAPH into JSON tab",()=>_json.Text=PhysicalAssemblyJson.Write(Session().Current));
            Add(settings,"Adopt complete actual GRAPH from JSON tab",()=> {Session().Adopt(PhysicalAssemblyJson.Read(_json.Text));Refresh();});
            Add(settings,"Import complete drive design…",()=>
            {
                var dialog=new OpenFileDialog {Filter="Complete motor drive design|*.json"};
                if(dialog.ShowDialog(this)==true) Adopt(MotorDriveJson.Read(File.ReadAllText(dialog.FileName)));
            });
            Add(settings,"Save complete drive design…",()=>Save("motor-drive-design.json",MotorDriveJson.Write(CurrentDesign())));
            Add(settings,"Save actual edited graph…",()=>Save("motor-drive-graph.json",PhysicalAssemblyJson.Write(Session().Current)));
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Independent external drive/source coefficients",Content=_grid});
            tabs.Items.Add(new TabItem {Header="Actual fixed housing / rotor / leads",Content=_view});
            tabs.Items.Add(new TabItem {Header="Actual construction / limitations",Content=_report});
            tabs.Items.Add(new TabItem {Header="Complete design OR graph JSON",Content=_json});
            root.Children.Add(tabs);
            FunctionalCircuitDesignerWindow.Column(_grid,"Coefficient","Key",170,true);
            FunctionalCircuitDesignerWindow.Column(_grid,"Unit","Unit",85,true);
            FunctionalCircuitDesignerWindow.Column(_grid,"Selected value","Value",110,false);
            FunctionalCircuitDesignerWindow.Column(_grid,"Physical meaning","Meaning",480,true);
            FunctionalCircuitDesignerWindow.Column(_grid,"Original attribution","Evidence",350,true);
            _grid.ItemsSource=_rows;
            _cutaway.Checked+=(s,e)=>Safe(Refresh);
            _cutaway.Unchecked+=(s,e)=>Safe(Refresh);
            _experiment.SelectedItem=MotorDriveExperiment.DirectForward;
            Defaults();
        }
        private static TextBox Input(string text) => new TextBox {Text=text,Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap};
        private static void Heading(Panel parent,string title)
        {
            parent.Children.Add(new TextBlock {Text=title,FontWeight=FontWeights.SemiBold,Margin=new Thickness(4,12,4,4),TextWrapping=TextWrapping.Wrap});
        }
        private void Add(Panel parent,string title,Action action)
        {
            var button=new Button {Content=title,Margin=new Thickness(4),Padding=new Thickness(3)};
            button.Click+=(s,e)=>Safe(action);
            parent.Children.Add(button);
        }
        private void Safe(Action action)
        {
            try {action();}
            catch(Exception error) {_status.Text=error.Message;}
        }
        private FunctionalGraphSession Session() => _session??throw new ArgumentException("Create a complete actual motor graph first.");
        private MotorDriveDesign CurrentDesign()
        {
            var motor=Session().Current.Components.SingleOrDefault(p=>p.Analog?.Motor!=null)?.Analog?.Motor
                ??throw new ArgumentException("Complete design export requires exactly one actual retained motor. Save arbitrary edited graph separately.");
            return _design.WithMotor(motor);
        }
        private void Defaults()
        {
            if(_experiment.SelectedItem is not MotorDriveExperiment experiment) throw new ArgumentException("Choose an actual experiment.");
            Adopt(MotorDriveDesign.Educational(experiment));
        }
        private void Adopt(MotorDriveDesign design)
        {
            var graph=MotorDriveRecipes.Create(design);
            _design=design;
            _experiment.SelectedItem=design.Experiment;
            _rows.Clear();
            foreach(var value in design.Inputs.Export())
                _rows.Add(new FunctionalCoefficientRow {
                    Key=value.Name,Unit=value.Unit,Value=value.Typ.ToString("G17",CultureInfo.InvariantCulture),
                    Meaning=MotorDriveDesign.Rules.Single(r=>r.Key==value.Name).Meaning,Evidence=value.Provenance.Reference
                });
            if(_session==null) _session=new FunctionalGraphSession(graph);
            else _session.Adopt(graph);
            Refresh();
        }
        private void Apply()
        {
            _grid.CommitEdit(DataGridEditingUnit.Cell,true);
            _grid.CommitEdit(DataGridEditingUnit.Row,true);
            if(_experiment.SelectedItem is not MotorDriveExperiment experiment) throw new ArgumentException("Select a construction.");
            if(string.IsNullOrWhiteSpace(_attribution.Text)) throw new ArgumentException("Explicit edited-assumption attribution required.");
            var evidence=new Provenance(SourceKind.UserDefined,_attribution.Text);
            var originals=_design.Inputs.Export().ToDictionary(p=>p.Name,StringComparer.Ordinal);
            var values=_rows.Select(row=>
            {
                if(!double.TryParse(row.Value,NumberStyles.Float,CultureInfo.InvariantCulture,out double selected)||!double.IsFinite(selected))
                    throw new ArgumentException("Finite invariant-culture drive coefficient required: "+row.Key);
                return originals[row.Key].Typ==selected?originals[row.Key]:ParameterSpec.Exact(row.Key,row.Unit,selected,evidence);
            }).ToArray();
            Adopt(new MotorDriveDesign(experiment,CurrentDesign().Motor,values));
        }
        private void EditMotor()
        {
            var graph=Session().Current;
            var motor=graph.Components.SingleOrDefault(p=>p.Analog?.Motor!=null)??throw new ArgumentException("Select a graph with one actual motor first.");
            var editor=new BrushMotorEditorWindow(graph,motor.Id) {Owner=this};
            if(editor.ShowDialog()==true) Session().Adopt(editor.Result);
            Refresh();
        }
        private void Refresh()
        {
            if(_session==null) return;
            var graph=_session.Current;
            _view.SetAssembly(PhysicalAssemblyVisual.Create(graph,null,null,_cutaway.IsChecked==true,"motor"),PhysicalAssemblyVisual.Span(graph),
                "Actual retained fixed housing/terminal geometry. Only the rotor/shaft/load subassembly rotates by EXPLICIT initial angle. No runtime motion, current or temperature result is fabricated before solve.");
            _report.Text=_design.Describe()+"\n\n"+PhysicalAssemblyAudit.Topology(graph)+"\n"+new FunctionalWiringReview(graph).Describe();
            _status.Text="Draft actual graph revision "+_session.Revision+"; no solve/build/test. Design export retains motor/load/body and recipe drive assumptions; later arbitrary wiring, source/torque/environment edits require saving the actual GRAPH. Apply grid intentionally rebuilds topology; Install uses current draft.";
        }
        private void Save(string name,string text)
        {
            var dialog=new SaveFileDialog {FileName=name,Filter="Complete retained JSON|*.json"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,text);
        }
    }
}
