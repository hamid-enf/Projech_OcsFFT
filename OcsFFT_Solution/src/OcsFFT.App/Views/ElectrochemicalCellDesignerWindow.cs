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
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class ElectrochemicalCellDesignerWindow : Window
    {
        private readonly ComboBox _experiment=new ComboBox {Margin=new Thickness(4)};
        private readonly ObservableCollection<FunctionalCoefficientRow> _modelRows=new ObservableCollection<FunctionalCoefficientRow>();
        private readonly ObservableCollection<FunctionalCoefficientRow> _circuitRows=new ObservableCollection<FunctionalCoefficientRow>();
        private readonly DataGrid _modelGrid=Grid();
        private readonly DataGrid _circuitGrid=Grid();
        private readonly TextBox _attribution=Input("Explicit independent educational electrochemical-cell module circuit/model edit, not commercial PN calibration");
        private readonly TextBox _json=Editor(false);
        private readonly TextBox _report=Editor(true);
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private readonly ComponentAssemblyViewport _view=new ComponentAssemblyViewport();
        private readonly CheckBox _cutaway=new CheckBox {Content="Independent fixed package / explanatory internal paths",IsChecked=false,Margin=new Thickness(4)};
        private ElectrochemicalCellDesign _design;
        private FunctionalGraphSession _session;
        public PhysicalAssemblyDocument Result { get; private set; }
        public ElectrochemicalCellDesignerWindow()
        {
            Title="Independent electrochemical-cell transducer / nonlinear charge and thermal energy";
            Width=1260;
            Height=850;
            MinWidth=920;
            MinHeight=560;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(6)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var controls=new StackPanel {Width=330};
            var scroll=new ScrollViewer {Content=controls,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            Label(controls,"Explicit actual external circuit experiment",_experiment);
            _experiment.ItemsSource=Enum.GetValues<ElectrochemicalCellExperiment>();
            _experiment.SelectedIndex=0;
            Label(controls,"Changed assumptions attribution",_attribution);
            Add(controls,"Load explicit educational defaults / replace draft",Defaults);
            Add(controls,"Apply ALL model/circuit grids / rebuild actual graph",Apply);
            Add(controls,"Edit actual electrical graph / sources / geometry…",Graph);
            Add(controls,"Edit actual electrochemical-cell module / package independently…",Pump);
            Add(controls,"Undo last accepted actual graph edit",()=> {_session.Undo();Refresh();});
            Add(controls,"Redo last accepted actual graph edit",()=> {_session.Redo();Refresh();});
            controls.Children.Add(_cutaway);
            Add(controls,"Refresh actual construction preview",Refresh);
            Add(controls,"Write RECIPE assumptions JSON (not arbitrary graph)",()=>_json.Text=ElectrochemicalCellDesignJson.Write(_design));
            Add(controls,"Read complete RECIPE assumptions from JSON",()=>Adopt(ElectrochemicalCellDesignJson.Read(_json.Text)));
            Add(controls,"Write ACTUAL complete edited graph JSON",()=>_json.Text=PhysicalAssemblyJson.Write(_session.Current));
            Add(controls,"Read ACTUAL complete graph JSON",()=>
            {
                var graph=PhysicalAssemblyJson.Read(_json.Text);
                if(!graph.Components.Any(p=>p.Analog?.ElectrochemicalCell!=null)) throw new ArgumentException("Actual analog electrochemical-cell module graph required.");
                _session.Adopt(graph);
                Refresh();
            });
            Add(controls,"Export original/current RECIPE assumptions…",()=>Save("finite-charge-cell-design.json",ElectrochemicalCellDesignJson.Write(_design)));
            Add(controls,"Export ACTUAL complete edited graph…",()=>Save("electrochemical-cell-actual-graph.json",PhysicalAssemblyJson.Write(_session.Current)));
            Add(controls,"Import complete RECIPE assumptions…",()=>
            {
                var dialog=new OpenFileDialog {Filter="Complete analog electrochemical-cell module recipe|*.json"};
                if(dialog.ShowDialog(this)==true) Adopt(ElectrochemicalCellDesignJson.Read(File.ReadAllText(dialog.FileName)));
            });
            Add(controls,"Accept CURRENT ACTUAL graph / install",()=> {Result=_session.Current;DialogResult=true;});
            controls.Children.Add(new TextBlock {
                Text="Model/circuit grids define a recipe and rebuilding replaces arbitrary graph edits. The ACTUAL graph is retained separately: recipe JSON never pretends to encode arbitrary rewiring/source edits. Remaining charge, fast and slow polarization and internal temperature are solved states. Electrical reservoir and load remain actual graph components; finite chemical inventory, internal resistance and thermal path are independently declared. No solve is launched here.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)
            });
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Independent electrothermal electrochemical-cell module physics",Content=_modelGrid});
            tabs.Items.Add(new TabItem {Header="External fields / sources / independent body",Content=_circuitGrid});
            tabs.Items.Add(new TabItem {Header="Complete recipe OR actual graph JSON",Content=_json});
            tabs.Items.Add(new TabItem {Header="Actual fixed-body construction preview",Content=_view});
            tabs.Items.Add(new TabItem {Header="Actual assumptions / wiring limits",Content=_report});
            root.Children.Add(tabs);
            _modelGrid.ItemsSource=_modelRows;
            _circuitGrid.ItemsSource=_circuitRows;
            Defaults();
        }
        private static TextBox Input(string text) => new TextBox {Text=text,Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap};
        private static TextBox Editor(bool readOnly) => new TextBox {IsReadOnly=readOnly,AcceptsReturn=true,AcceptsTab=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private static DataGrid Grid()
        {
            var grid=new DataGrid {AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false};
            FunctionalCircuitDesignerWindow.Column(grid,"Coefficient","Key",170,true);
            FunctionalCircuitDesignerWindow.Column(grid,"Unit","Unit",85,true);
            FunctionalCircuitDesignerWindow.Column(grid,"Selected value","Value",120,false);
            FunctionalCircuitDesignerWindow.Column(grid,"Independent physical meaning","Meaning",470,true);
            FunctionalCircuitDesignerWindow.Column(grid,"Original attribution","Evidence",380,true);
            return grid;
        }
        private static void Label(Panel parent,string text,UIElement field)
        {
            parent.Children.Add(new TextBlock {Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,10,4,2)});
            parent.Children.Add(field);
        }
        private void Add(Panel parent,string text,Action action)
        {
            var button=new Button {Content=text,Margin=new Thickness(4),Padding=new Thickness(3)};
            button.Click+=(s,e)=>
            {
                try {action();}
                catch(Exception error) {_status.Text=error.Message;}
            };
            parent.Children.Add(button);
        }
        private Provenance Evidence()
        {
            if(string.IsNullOrWhiteSpace(_attribution.Text)) throw new ArgumentException("Explicit changed-assumption attribution required.");
            return new Provenance(SourceKind.UserDefined,_attribution.Text);
        }
        private void Defaults()
        {
            if(_experiment.SelectedItem is not ElectrochemicalCellExperiment experiment) throw new ArgumentException("Choose exact topology/experiment.");
            Adopt(ElectrochemicalCellDesign.Educational(experiment));
        }
        private static void Rows(ObservableCollection<FunctionalCoefficientRow> target,InstrumentedInputs inputs,System.Collections.Generic.IReadOnlyList<InstrumentedRule> rules)
        {
            target.Clear();
            foreach(var value in inputs.Export())
                target.Add(new FunctionalCoefficientRow {
                    Key=value.Name,Unit=value.Unit,Value=value.Typ.ToString("G17",CultureInfo.InvariantCulture),
                    Meaning=rules.Single(r=>r.Key==value.Name).Meaning,Evidence=value.Provenance.Reference
                });
        }
        private void Adopt(ElectrochemicalCellDesign design)
        {
            var graph=ElectrochemicalCellRecipes.Create(design);
            _design=design;
            _experiment.SelectedItem=design.Experiment;
            Rows(_modelRows,design.Model.Inputs,ElectrochemicalCellModel.Rules);
            Rows(_circuitRows,design.Inputs,ElectrochemicalCellDesign.Rules);
            if(_session==null) _session=new FunctionalGraphSession(graph);
            else _session.Adopt(graph);
            Refresh();
        }
        private ParameterSpec[] Read(ObservableCollection<FunctionalCoefficientRow> rows,InstrumentedInputs original)
        {
            var old=original.Export().ToDictionary(p=>p.Name,StringComparer.Ordinal);
            var evidence=Evidence();
            return rows.Select(row=>
            {
                if(!double.TryParse(row.Value,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite selected assumption required: "+row.Key);
                return old[row.Key].Typ==value?old[row.Key]:ParameterSpec.Exact(row.Key,row.Unit,value,evidence);
            }).ToArray();
        }
        private void Apply()
        {
            foreach(var grid in new[] {_modelGrid,_circuitGrid})
            {
                grid.CommitEdit(DataGridEditingUnit.Cell,true);
                grid.CommitEdit(DataGridEditingUnit.Row,true);
            }
            if(_experiment.SelectedItem is not ElectrochemicalCellExperiment experiment) throw new ArgumentException("Exact topology/experiment required.");
            var model=new ElectrochemicalCellModel(_design.Model.Id,Read(_modelRows,_design.Model.Inputs));
            Adopt(new ElectrochemicalCellDesign(model,experiment,Read(_circuitRows,_design.Inputs)));
        }
        private void Graph()
        {
            new FunctionalGraphEditorWindow(_session) {Owner=this}.ShowDialog();
            Refresh();
        }
        private void Pump()
        {
            var parts=_session.Current.Components.Where(p=>p.Analog?.ElectrochemicalCell!=null).ToArray();
            if(parts.Length!=1) throw new ArgumentException("Select an analog electrochemical-cell module in the actual graph editor when more than one exists.");
            var editor=new ElectrochemicalCellEditorWindow(_session.Current,parts[0].Id) {Owner=this};
            if(editor.ShowDialog()==true) _session.Adopt(editor.Result);
            Refresh();
        }
        private void Refresh()
        {
            var graph=_session.Current;
            var part=graph.Components.First(p=>p.Analog?.ElectrochemicalCell!=null);
            _view.SetAssembly(ElectrochemicalCellVisual.Create(part,null,null,_cutaway.IsChecked==true),part.Span*1.5,
                "Actual retained independent fixed package geometry; explanatory paths are unenergized in a construction preview, not animated switching. No manufacturer die/CAD identity is implied.");
            _report.Text=AssemblyAnalogEvidence.Describe(part)+"\n\n"+new FunctionalWiringReview(graph).Describe();
            _status.Text="Actual graph revision "+_session.Revision+"; recipe grids remain separate from arbitrary graph edits. No run or manufacturer verification performed.";
        }
        private void Save(string name,string text)
        {
            var dialog=new SaveFileDialog {FileName=name,Filter="Complete attributed JSON|*.json"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,text);
        }
    }
}
