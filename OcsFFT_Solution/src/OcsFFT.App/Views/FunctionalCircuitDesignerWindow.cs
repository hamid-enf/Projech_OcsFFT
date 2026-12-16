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
    internal sealed class FunctionalCoefficientRow
    {
        public string Key { get; set; }
        public string Unit { get; set; }
        public string Value { get; set; }
        public string Meaning { get; set; }
        public string Evidence { get; set; }
    }
    internal sealed class FunctionalCircuitDesignerWindow : Window
    {
        private readonly ComboBox _kind=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _component=new ComboBox {Margin=new Thickness(4)};
        private readonly TextBox _attribution=Input("Explicit user-defined external functional circuit edit, not manufacturer qualification");
        private readonly TextBox _json=Editor();
        private readonly TextBox _report=Editor(true);
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private readonly ComponentAssemblyViewport _preview=new ComponentAssemblyViewport();
        private readonly CheckBox _cutaway=new CheckBox {Content="Show explanatory cutaway",Margin=new Thickness(4),IsChecked=false};
        private readonly ObservableCollection<FunctionalCoefficientRow> _rows=new ObservableCollection<FunctionalCoefficientRow>();
        private readonly DataGrid _grid=new DataGrid {AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false};
        private FunctionalCircuitDesign _design;
        private FunctionalGraphSession _session;
        private bool _loading;
        public PhysicalAssemblyDocument Result { get; private set; }
        public FunctionalCircuitDesignerWindow()
        {
            Title="Independent functional circuits / actual R-C-feedback / physical leads";
            Width=1250;
            Height=820;
            MinWidth=920;
            MinHeight=540;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(6)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var controls=new StackPanel {Width=315};
            var scroll=new ScrollViewer {Content=controls,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            Heading(controls,"Independent educational external circuit");
            _kind.ItemsSource=Enum.GetValues<FunctionalCircuitKind>().Where(CircuitLabScope.Includes).ToArray();
            controls.Children.Add(_kind);
            Add(controls,"Load explicit defaults / replace draft",Defaults);
            Heading(controls,"Attribution for edited assumptions");
            controls.Children.Add(_attribution);
            Add(controls,"Apply complete coefficient grid / rebuild graph",Apply);
            Add(controls,"Install current actual graph",()=>
            {
                Result=Session().Current;
                DialogResult=true;
            });
            Heading(controls,"Physical graph / component");
            controls.Children.Add(_component);
            controls.Children.Add(_cutaway);
            Add(controls,"Edit actual pins / primitives / source programs…",()=>
            {
                var editor=new FunctionalGraphEditorWindow(Session()) {Owner=this};
                editor.ShowDialog();
                GraphChanged();
            });
            Add(controls,"Undo actual graph edit",()=> {Session().Undo();GraphChanged();});
            Add(controls,"Redo actual graph edit",()=> {Session().Redo();GraphChanged();});
            Heading(controls,"Complete interchange, no partial adoption");
            Add(controls,"Write design coefficients to JSON tab",()=>_json.Text=FunctionalCircuitJson.Write(_design));
            Add(controls,"Adopt complete design from JSON tab",()=>AdoptDesign(FunctionalCircuitJson.Read(_json.Text)));
            Add(controls,"Write actual graph to JSON tab",()=>_json.Text=PhysicalAssemblyJson.Write(Session().Current));
            Add(controls,"Adopt complete actual graph from JSON tab",()=>
            {
                var document=PhysicalAssemblyJson.Read(_json.Text);
                Session().Adopt(document);
                GraphChanged();
            });
            Add(controls,"Import complete design…",()=>
            {
                var dialog=new OpenFileDialog {Filter="Complete functional design|*.json"};
                if(dialog.ShowDialog(this)==true) AdoptDesign(FunctionalCircuitJson.Read(File.ReadAllText(dialog.FileName)));
            });
            Add(controls,"Save complete design…",()=>Save("functional-design.json",FunctionalCircuitJson.Write(_design)));
            Add(controls,"Save actual edited graph…",()=>Save("functional-graph.json",PhysicalAssemblyJson.Write(Session().Current)));
            Add(controls,"Review actual topology / pins",Review);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Complete editable construction assumptions",Content=_grid});
            tabs.Items.Add(new TabItem {Header="Actual physical body / lead geometry",Content=_preview});
            tabs.Items.Add(new TabItem {Header="Actual circuit / limitations / topology",Content=_report});
            tabs.Items.Add(new TabItem {Header="Complete strict design OR graph JSON",Content=_json});
            root.Children.Add(tabs);
            Column(_grid,"Coefficient","Key",170,true);
            Column(_grid,"Unit","Unit",65,true);
            Column(_grid,"Selected value","Value",115,false);
            Column(_grid,"Physical meaning","Meaning",450,true);
            Column(_grid,"Original attribution","Evidence",350,true);
            _grid.ItemsSource=_rows;
            _component.SelectionChanged+=(s,e)=>Safe(Preview);
            _cutaway.Checked+=(s,e)=>Safe(Preview);
            _cutaway.Unchecked+=(s,e)=>Safe(Preview);
            _kind.SelectedItem=FunctionalCircuitKind.TimerAstable;
            Defaults();
        }
        private static TextBox Input(string value) => new TextBox {Text=value,Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap};
        private static TextBox Editor(bool readOnly=false) => new TextBox {
            IsReadOnly=readOnly,AcceptsReturn=true,AcceptsTab=true,
            FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto
        };
        internal static void Column(DataGrid grid,string title,string path,double width,bool readOnly)
        {
            grid.Columns.Add(new DataGridTextColumn {Header=title,Binding=new System.Windows.Data.Binding(path),Width=width,IsReadOnly=readOnly});
        }
        private void Add(Panel parent,string text,Action action)
        {
            var button=new Button {Content=text,Margin=new Thickness(4),Padding=new Thickness(4)};
            button.Click+=(s,e)=>Safe(action);
            parent.Children.Add(button);
        }
        private static void Heading(Panel parent,string text)
        {
            parent.Children.Add(new TextBlock {Text=text,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,12,5,4)});
        }
        private void Safe(Action action)
        {
            try {action();}
            catch(Exception error) {_status.Text=error.Message;}
        }
        private FunctionalGraphSession Session() => _session??throw new ArgumentException("Create or import a complete actual graph first.");
        private void Defaults()
        {
            if(_kind.SelectedItem is not FunctionalCircuitKind kind) throw new ArgumentException("Choose a functional construction.");
            AdoptDesign(FunctionalCircuitDesign.Educational(kind));
        }
        private void AdoptDesign(FunctionalCircuitDesign next)
        {
            var graph=FunctionalCircuitRecipes.Create(next);
            _loading=true;
            _design=next;
            _kind.SelectedItem=next.Kind;
            _rows.Clear();
            foreach(var scalar in next.Inputs.Export())
            {
                var rule=FunctionalCircuitDesign.Rules.Single(r=>r.Key==scalar.Name);
                _rows.Add(new FunctionalCoefficientRow {
                    Key=scalar.Name,Unit=scalar.Unit,Value=scalar.Typ.ToString("G17",CultureInfo.InvariantCulture),
                    Meaning=rule.Meaning,Evidence=scalar.Provenance.Reference
                });
            }
            if(_session==null) _session=new FunctionalGraphSession(graph);
            else _session.Adopt(graph);
            _loading=false;
            GraphChanged();
        }
        private void Apply()
        {
            _grid.CommitEdit(DataGridEditingUnit.Cell,true);
            _grid.CommitEdit(DataGridEditingUnit.Row,true);
            if(string.IsNullOrWhiteSpace(_attribution.Text)) throw new ArgumentException("Explicit edit attribution required.");
            if(_kind.SelectedItem is not FunctionalCircuitKind kind) throw new ArgumentException("Choose a construction.");
            var evidence=new Provenance(SourceKind.UserDefined,_attribution.Text);
            var old=_design.Inputs.Export().ToDictionary(p=>p.Name,StringComparer.Ordinal);
            var values=_rows.Select(row=>
            {
                if(!double.TryParse(row.Value,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                    throw new ArgumentException("Finite invariant coefficient required: "+row.Key);
                return old[row.Key].Typ==value?old[row.Key]:ParameterSpec.Exact(row.Key,row.Unit,value,evidence);
            }).ToArray();
            var next=new FunctionalCircuitDesign(_design.Id,kind,values);
            AdoptDesign(next);
        }
        private void GraphChanged()
        {
            if(_loading||_session==null) return;
            string selected=_component.SelectedItem as string;
            _component.ItemsSource=_session.Current.Components.Select(p=>p.Id).ToArray();
            _component.SelectedItem=_session.Current.Components.Any(p=>p.Id==selected)?selected:_session.Current.Components.First().Id;
            Preview();
            Review();
            _status.Text="Draft graph revision "+_session.Revision+"; no solve or executable validation performed. Install uses CURRENT graph, not regenerated defaults. Design coefficient export does not contain later arbitrary graph edits; save actual graph separately.";
        }
        private void Preview()
        {
            if(_loading||_session==null) return;
            var document=_session.Current;
            var model=PhysicalAssemblyVisual.Create(document,null,null,_cutaway.IsChecked==true,_component.SelectedItem as string);
            _preview.SetAssembly(model,PhysicalAssemblyVisual.Span(document),"Actual retained positions, terminal-to-node graph and independent explanatory bodies. No current/voltage/temperature is invented before solve. Named terminal order is not a manufacturer numbered pinout.");
        }
        private void Review()
        {
            if(_session==null) return;
            _report.Text=_design.Describe()+"\n\n"+PhysicalAssemblyAudit.Topology(_session.Current)+"\n"+new FunctionalWiringReview(_session.Current).Describe();
        }
        private void Save(string name,string text)
        {
            var dialog=new SaveFileDialog {FileName=name,Filter="Complete JSON|*.json"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,text);
        }
    }
}
