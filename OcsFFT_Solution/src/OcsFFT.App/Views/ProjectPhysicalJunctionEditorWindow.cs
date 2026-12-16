using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class ProjectPhysicalJunctionEditorWindow : Window
    {
        private readonly ProjectPhysicalEditSession _session;
        private LabProject _project;
        private readonly ComboBox _component=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _input=new ComboBox {Margin=new Thickness(4)};
        private readonly TextBox _value=new TextBox {Margin=new Thickness(4)};
        private readonly TextBox _evidence=new TextBox {Margin=new Thickness(4),AcceptsReturn=true,MinHeight=70,TextWrapping=TextWrapping.Wrap};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap};
        private readonly ComponentAssemblyViewport _preview=new ComponentAssemblyViewport();
        private bool _refreshing;
        public LabProject ResultProject { get; private set; }
        private ComponentInstanceId Id => new ComponentInstanceId((string)_component.SelectedItem??throw new ArgumentException("Select an actual junction."));
        public ProjectPhysicalJunctionEditorWindow(LabProject project)
        {
            _project=ProjectPhysicalEdits.Copy(project);
            _session=new ProjectPhysicalEditSession(_project);
            Title="Edit actual independent junction / carrier / spectral inputs";
            Width=1150;
            Height=750;
            MinWidth=850;
            MinHeight=520;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(8)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var settings=new StackPanel {Width=345,Margin=new Thickness(6)};
            var scroll=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Original inputs / physical validity",Content=_report});
            tabs.Items.Add(new TabItem {Header="Independent physical envelope",Content=_preview});
            root.Children.Add(tabs);
            Heading(settings,"Existing actual main component");
            settings.Children.Add(_component);
            _component.SelectionChanged+=(s,e)=>Guard(RefreshInputs);
            Heading(settings,"Original independent input identity");
            settings.Children.Add(_input);
            _input.SelectionChanged+=(s,e)=>Guard(SelectInput);
            Heading(settings,"Explicit replacement / original SI unit");
            settings.Children.Add(_value);
            Heading(settings,"Human evidence / assumption (required)");
            settings.Children.Add(_evidence);
            AddButton(settings,"Stage actual coefficient replacement",Apply);
            AddButton(settings,"Undo staged edit",()=> {_project=_session.Undo();RefreshInputs();});
            AddButton(settings,"Redo staged edit",()=> {_project=_session.Redo();RefreshInputs();});
            AddButton(settings,"Inspect staged common-network compilation",Compile);
            AddButton(settings,"Export staged original parameter inventory…",Export);
            AddButton(settings,"Adopt complete staged main document",()=> {ResultProject=_session.Snapshot();DialogResult=true;});
            AddButton(settings,"Cancel without adopting",()=> {DialogResult=false;});
            settings.Children.Add(new TextBlock {
                Text="Electrical law, package and pin inventory remain separate authorities. Changing a coefficient creates UserDefined evidence; it never keeps a manufacturer's label/page for a replacement number. Invalid or contradictory complete models are refused atomically. Undo restores all original evidence, geometry and topology.",
                Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap
            });
            settings.Children.Add(new TextBlock {
                Text="Spectral collection derives Iphoto from area, angle, irradiance, QE and transmission. It is not an independently editable current when optics owns it. Junction charge laws require exactly zero hidden Rs; add a real external resistor rather than silently moving its loss. PIN independent population always initializes explicitly empty, not at an invented DC equilibrium.",
                Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap
            });
            var ids=_project.Graph.Components.Where(c=>!_project.PhysicalParts.TryGet(c.Id,out _)&&_project.Values.TryGet(c.Id,out var v)&&(v.Junction!=null||PartLibrary.Resolve(c,_project.Values)?.IsDiode==true)).Select(c=>c.Id.Value).ToArray();
            if(ids.Length==0) throw new ArgumentException("No existing independent junction in the actual main graph. Place one from its searchable component library first.");
            _component.ItemsSource=ids;
            _component.SelectedIndex=0;
        }
        private void RefreshInputs()
        {
            if(_refreshing||_component.SelectedItem==null) return;
            _refreshing=true;
            try
            {
                string previous=(_input.SelectedItem as PhysicalJunctionEditableInput)?.Path;
                var inputs=ProjectPhysicalJunctionEdits.Inputs(_project,Id);
                _input.ItemsSource=inputs;
                _input.SelectedItem=inputs.FirstOrDefault(p=>p.Path==previous)??inputs.First();
                _report.Text=Inventory();
                var compile=ProjectPhysicalCompiler.Compile(_project);
                if(compile.Ok)
                {
                    string key=compile.ComponentOwners.Single(p=>p.Value==Id).Key;
                    var part=compile.Assembly.Components.Single(c=>c.Id==key);
                    var component=_project.Graph.Component(Id);
                    var footprint=PartLibrary.Resolve(component,_project.Values).Footprint;
                    _preview.SetAssembly(RetainedJunctionConstructionVisual.Create(part,footprint,null,false),part.Span*1.8,"Staged declared package and original explicit terminals. Exterior bars are initial-state indicators, not measured light or manufacturer CAD.");
                }
                else _status.Text="Staged model retained, but complete main network compilation is refused: "+compile.Describe();
            }
            finally {_refreshing=false;}
            SelectInput();
        }
        private void SelectInput()
        {
            if(_refreshing||!(_input.SelectedItem is PhysicalJunctionEditableInput input)) return;
            _value.Text=N(input.Parameter.Typ);
            _status.Text=input.Path+" ["+input.Parameter.Unit+"] | original "+input.Parameter.Provenance.Source+" | "+input.Parameter.Provenance.Reference;
        }
        private void Apply()
        {
            var input=_input.SelectedItem as PhysicalJunctionEditableInput??throw new ArgumentException("Select one original parameter path.");
            if(!double.TryParse(_value.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                throw new ArgumentException("Finite invariant-culture SI scalar required.");
            var id=Id;
            _session.Apply("Explicit junction input "+input.Path,p=>ProjectPhysicalJunctionEdits.Coefficient(p,id,input.Path,value,_evidence.Text.Trim()));
            _project=_session.Snapshot();
            RefreshInputs();
            _status.Text="Complete junction edit staged. Matching electrical state/readbacks invalidated. Main project changes only on explicit adoption.";
        }
        private string Inventory()
        {
            var text=new StringBuilder("Original independently attributed junction inputs\n");
            text.AppendLine(Id.Value);
            foreach(var input in ProjectPhysicalJunctionEdits.Inputs(_project,Id))
            {
                var p=input.Parameter;
                text.Append(input.Path).Append(" = ").Append(N(p.Typ)).Append(' ').AppendLine(p.Unit);
                text.Append("  original min/typ/max ").Append(N(p.Min)).Append('/').Append(N(p.Typ)).Append('/').AppendLine(N(p.Max));
                text.Append("  ").Append(p.Provenance.Source).Append(" | ").Append(p.Provenance.Reference).Append(" | page ").Append(p.Provenance.PageOrFigure).Append(" | revision ").AppendLine(p.Provenance.Revision);
            }
            text.AppendLine("Missing manufacturer conditions/limits stay missing. This edit panel neither verifies datasheets nor turns educational assumptions into calibrated models.");
            return text.ToString();
        }
        private void Compile() => _report.Text=ProjectPhysicalCompiler.Compile(_project).Describe();
        private void Export()
        {
            var text=new StringBuilder("path,name,unit,min,selected,max,source,reference,page,revision,uncertainty_percent\n");
            foreach(var input in ProjectPhysicalJunctionEdits.Inputs(_project,Id))
            {
                var p=input.Parameter;
                text.Append(Q(input.Path)).Append(',').Append(Q(p.Name)).Append(',').Append(Q(p.Unit)).Append(',').Append(N(p.Min)).Append(',').Append(N(p.Typ)).Append(',').Append(N(p.Max)).Append(',').Append(p.Provenance.Source).Append(',').Append(Q(p.Provenance.Reference)).Append(',').Append(Q(p.Provenance.PageOrFigure)).Append(',').Append(Q(p.Provenance.Revision)).Append(',').Append(p.Provenance.UncertaintyPct.HasValue?N(p.Provenance.UncertaintyPct.Value):"").AppendLine();
            }
            var dialog=new Microsoft.Win32.SaveFileDialog {FileName="staged-junction-inputs.csv",Filter="CSV (*.csv)|*.csv"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,text.ToString());
        }
        private void Guard(Action action)
        {
            try {action();}
            catch(Exception ex) {_status.Text="Actual junction edit refused without partial adoption: "+ex.Message;}
        }
        private void AddButton(Panel parent,string label,Action action)
        {
            var button=new Button {Content=label,Margin=new Thickness(4),Padding=new Thickness(5)};
            button.Click+=(s,e)=>Guard(action);
            parent.Children.Add(button);
        }
        private static void Heading(Panel parent,string label) => parent.Children.Add(new TextBlock {Text=label,FontWeight=FontWeights.Bold,Margin=new Thickness(4,10,4,4),TextWrapping=TextWrapping.Wrap});
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static string Q(string value) => "\""+(value??"").Replace("\"","\"\"")+"\"";
    }
}
