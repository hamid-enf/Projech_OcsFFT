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
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class ProjectInstrumentationEditorWindow : Window
    {
        private readonly ProjectPhysicalEditSession _session;
        private LabProject _project;
        private readonly ComboBox _component=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _coefficient=new ComboBox {Margin=new Thickness(4)};
        private readonly TextBox _value=Input();
        private readonly TextBox _attribution=new TextBox {Margin=new Thickness(4),AcceptsReturn=true,MinHeight=65,TextWrapping=TextWrapping.Wrap};
        private readonly TextBox _batch=new TextBox {AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBox _json=new TextBox {AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {Margin=new Thickness(5),TextWrapping=TextWrapping.Wrap};
        private readonly TextBlock _meaning=new TextBlock {Margin=new Thickness(5),TextWrapping=TextWrapping.Wrap};
        private readonly ComponentAssemblyViewport _preview=new ComponentAssemblyViewport();
        private bool _refreshing;
        public LabProject ResultProject { get; private set; }
        private ComponentInstanceId Id => new ComponentInstanceId(_component.SelectedItem as string??throw new ArgumentException("Select an existing actual three-stage construction."));
        public ProjectInstrumentationEditorWindow(LabProject project)
        {
            _project=ProjectPhysicalEdits.Copy(project);
            _session=new ProjectPhysicalEditSession(_project);
            var ids=_project.PhysicalParts.Ids.Where(id=>_project.PhysicalParts.Require(id).Construction().Analog?.Instrumentation!=null).Select(id=>id.Value).ToArray();
            if(ids.Length==0) throw new ArgumentException("No independent three-stage instrumentation part in this MAIN document. Place its searchable analog variant first; an older fixed-gain instrumentation law is deliberately not converted.");
            Title="Edit actual independent instrumentation stage construction";
            Width=1180;
            Height=790;
            MinWidth=880;
            MinHeight=540;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(8)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var settings=new StackPanel {Width=330,Margin=new Thickness(5)};
            var scroll=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Independent coefficients / original evidence",Content=_report});
            tabs.Items.Add(new TabItem {Header="Atomic coefficient assignments",Content=_batch});
            tabs.Items.Add(new TabItem {Header="Strict complete electrical record",Content=_json});
            tabs.Items.Add(new TabItem {Header="Independent physical package",Content=_preview});
            root.Children.Add(tabs);
            Heading(settings,"Actual MAIN component (unchanged pin identities)");
            settings.Children.Add(_component);
            Heading(settings,"Existing independent electrical coefficient");
            settings.Children.Add(_coefficient);
            settings.Children.Add(_meaning);
            settings.Children.Add(_value);
            Heading(settings,"Human attribution / assumption for changed values");
            settings.Children.Add(_attribution);
            Add(settings,"Stage selected actual coefficient",ApplyOne);
            Add(settings,"Load all exact values into assignments",()=>_batch.Text=InstrumentationConstructionEdits.Assignments(_project,Id));
            Add(settings,"Stage complete assignment batch atomically",ApplyBatch);
            Add(settings,"Stage strict electrical record atomically",ApplyRecord);
            Add(settings,"Reload staged records (discard editor text)",Refresh);
            Add(settings,"Undo staged document edit",()=> {_project=_session.Undo();Refresh();});
            Add(settings,"Redo staged document edit",()=> {_project=_session.Redo();Refresh();});
            Add(settings,"Inspect common-network compilation only",Compile);
            Add(settings,"Export staged electrical record…",()=>Save("instrumentation-electrical.json",ThreeStageInstrumentationJson.Write(Model())));
            Add(settings,"Export staged physical / electrical evidence…",()=>Save("instrumentation-evidence.txt",InstrumentationConstructionEdits.Inventory(_project,Id)));
            Add(settings,"Adopt complete staged MAIN document",()=> {ResultProject=_session.Snapshot();DialogResult=true;});
            Add(settings,"Cancel without adopting",()=>DialogResult=false);
            settings.Children.Add(new TextBlock {
                Text="Batch assignments are existingKey = finiteNumber in the original SI unit, one per line. Use one batch to change mutually constrained rails/headrooms atomically; no invalid intermediate model is adopted. Changed values receive new UserDefined evidence. Unchanged original records retain their own evidence, page, revision and validity.",
                Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap
            });
            settings.Children.Add(new TextBlock {
                Text="The strict electrical record contains every independent attributed scalar; it cannot change package dimensions or actual pin identities. It does not supply a gain resistor, output load, source resistance or ideal rail. Those must exist as real parts/wires in MAIN. Complete physical geometry remains editable in its separate construction record.",
                Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap
            });
            _component.SelectionChanged+=(s,e)=>Guard(Refresh);
            _coefficient.SelectionChanged+=(s,e)=>Guard(SelectCoefficient);
            _component.ItemsSource=ids;
            _component.SelectedIndex=0;
        }
        private ThreeStageInstrumentationModel Model() => InstrumentationConstructionEdits.Require(_project,Id);
        private void Refresh()
        {
            if(_refreshing||_component.SelectedItem==null) return;
            _refreshing=true;
            try
            {
                string previous=(_coefficient.SelectedItem as InstrumentedRule)?.Key;
                _coefficient.ItemsSource=ThreeStageInstrumentationModel.Rules;
                _coefficient.DisplayMemberPath="Key";
                _coefficient.SelectedItem=ThreeStageInstrumentationModel.Rules.FirstOrDefault(r=>r.Key==previous)??ThreeStageInstrumentationModel.Rules.First();
                _report.Text=InstrumentationConstructionEdits.Inventory(_project,Id);
                _batch.Text=InstrumentationConstructionEdits.Assignments(_project,Id);
                _json.Text=ThreeStageInstrumentationJson.Write(Model());
                var part=_project.PhysicalParts.Require(Id).Construction();
                _preview.SetAssembly(AssemblyAnalogVisual.Create(part,null,null,false),part.Span*1.35,"Closed independent exterior package; three-stage topology remains in the physical model. No accepted current or output-voltage bars exist before an actual run; this is not manufacturer CAD.");
                _status.Text="Staged document revision "+_session.Revision+". No build or transient solve is performed by this editor.";
            }
            finally {_refreshing=false;}
            SelectCoefficient();
        }
        private void SelectCoefficient()
        {
            if(_refreshing||!(_coefficient.SelectedItem is InstrumentedRule rule)||_component.SelectedItem==null) return;
            var parameter=Model().Inputs.Export().Single(p=>p.Name==rule.Key);
            _value.Text=parameter.Typ.ToString("G17",CultureInfo.InvariantCulture);
            _meaning.Text=rule.Meaning+" ["+rule.Unit+"]; numerical model support ["+rule.Minimum.ToString("G8",CultureInfo.InvariantCulture)+", "+rule.Maximum.ToString("G8",CultureInfo.InvariantCulture)+"]. These are not manufacturer guaranteed limits.";
        }
        private void ApplyOne()
        {
            if(!(_coefficient.SelectedItem is InstrumentedRule rule)) throw new ArgumentException("Select an existing independent coefficient.");
            var values=InstrumentationConstructionEdits.ParseBatch(rule.Key+" = "+_value.Text.Trim());
            Stage("Independent instrumentation coefficient "+rule.Key,p=>InstrumentationConstructionEdits.Batch(p,Id,values,_attribution.Text));
        }
        private void ApplyBatch()
        {
            var values=InstrumentationConstructionEdits.ParseBatch(_batch.Text);
            Stage("Atomic independent instrumentation coefficient batch",p=>InstrumentationConstructionEdits.Batch(p,Id,values,_attribution.Text));
        }
        private void ApplyRecord()
        {
            string text=_json.Text;
            Stage("Strict independent instrumentation electrical record",p=>InstrumentationConstructionEdits.ReplaceElectricalRecord(p,Id,text));
        }
        private void Stage(string label,Func<LabProject,LabProject> edit)
        {
            _session.Apply(label,edit);
            _project=_session.Snapshot();
            Refresh();
        }
        private void Compile()
        {
            var compiled=ProjectPhysicalCompiler.Compile(_project);
            _report.Text=compiled.Describe();
            _status.Text=compiled.Ok?"Source document compiled into its explicit common-network construction. This is not a C# build, numerical run or convergence proof.":"Complete MAIN construction refused; staged document is not relabeled operational.";
        }
        private static TextBox Input() => new TextBox {Margin=new Thickness(4)};
        private static void Heading(Panel panel,string text) => panel.Children.Add(new TextBlock {Text=text,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,12,4,4)});
        private void Add(Panel panel,string label,Action action)
        {
            var button=new Button {Content=label,Margin=new Thickness(4),Padding=new Thickness(5)};
            button.Click+=(s,e)=>Guard(action);
            panel.Children.Add(button);
        }
        private void Guard(Action action)
        {
            try {action();}
            catch(Exception ex) {_status.Text="Refused without partial adoption: "+ex.Message;}
        }
        private void Save(string name,string contents)
        {
            var dialog=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter="Record (*.json;*.txt)|*.json;*.txt|All files (*.*)|*.*"};
            if(dialog.ShowDialog(this)==true)
            {
                File.WriteAllText(dialog.FileName,contents);
                _status.Text="Exported "+dialog.FileName;
            }
        }
    }
}
