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
    internal sealed class ProjectRelayContactEditorWindow : Window
    {
        private LabProject _project;
        private readonly ProjectPhysicalEditSession _session;
        private readonly ComboBox _component=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _input=new ComboBox {Margin=new Thickness(4),DisplayMemberPath="Key"};
        private readonly TextBox _value=new TextBox {Margin=new Thickness(4)};
        private readonly TextBox _attribution=new TextBox {AcceptsReturn=true,MinHeight=70,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        private readonly TextBox _record=new TextBox {AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _meaning=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        private readonly ComponentAssemblyViewport _preview=new ComponentAssemblyViewport();
        private bool _refreshing;
        private ComponentInstanceId Id => new ComponentInstanceId(_component.SelectedItem as string??throw new ArgumentException("Select an actual retained relay."));
        public LabProject ResultProject { get; private set; }
        public ProjectRelayContactEditorWindow(LabProject project)
        {
            _project=ProjectPhysicalEdits.Copy(project);
            _session=new ProjectPhysicalEditSession(_project);
            var ids=_project.PhysicalParts.Ids.Where(id=>_project.PhysicalParts.Require(id).Construction().Coupled?.Relay!=null).Select(id=>id.Value).ToArray();
            if(ids.Length==0) throw new ArgumentException("Place an actual retained electromechanical relay first. This editor cannot convert an unrelated body into a relay.");
            Title="Actual compliant relay contacts / solved coil and contact temperatures";
            Width=1200;
            Height=790;
            MinWidth=880;
            MinHeight=560;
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
            tabs.Items.Add(new TabItem {Header="Independent law / original evidence",Content=_report});
            tabs.Items.Add(new TabItem {Header="Complete strict law / geometry record",Content=_record});
            tabs.Items.Add(new TabItem {Header="Actual retained moving contact geometry",Content=_preview});
            root.Children.Add(tabs);
            Heading(settings,"Existing actual main relay");
            settings.Children.Add(_component);
            Add(settings,"Explicitly enable educational compliant contacts",()=>Stage("Enable pressure-contact relay",p=>ProjectRelayContactEdits.EnableEducational(p,Id)));
            Add(settings,"Explicitly return to original logical relay law",()=>Stage("Remove pressure-contact extension",p=>ProjectRelayContactEdits.DisableExplicitly(p,Id)));
            Heading(settings,"Independent pressure / mechanical / thermal coefficient");
            settings.Children.Add(_input);
            settings.Children.Add(_meaning);
            settings.Children.Add(_value);
            Heading(settings,"New human evidence / assumption for replacement value");
            settings.Children.Add(_attribution);
            Add(settings,"Stage selected independent coefficient",Coefficient);
            Add(settings,"Stage complete strict record atomically",()=> {
                string record=_record.Text;
                Stage("Replace complete relay contact physics",p=>ProjectRelayContactEdits.Record(p,Id,record));
            });
            Add(settings,"Reload staged record (discard editor text)",Refresh);
            Add(settings,"Undo staged MAIN edit",()=> {_project=_session.Undo();Refresh();});
            Add(settings,"Redo staged MAIN edit",()=> {_project=_session.Redo();Refresh();});
            Add(settings,"Inspect complete main-network compilation",Compile);
            Add(settings,"Export independent contact construction…",Export);
            Add(settings,"Adopt complete staged MAIN document",()=> {ResultProject=_session.Snapshot();DialogResult=true;});
            Add(settings,"Cancel without adopting",()=>DialogResult=false);
            settings.Children.Add(new TextBlock {
                Text="This explicitly changes actual relay physics: contact normal forces react on the armature, contact pressure determines conductance, and three solved temperatures feed coil/contact resistance. No hidden pickup-delay or bounce pulse train is inserted. Original coil geometry, mass and return spring remain independently retained.",
                Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap
            });
            settings.Children.Add(new TextBlock {
                Text="Use the complete record to edit constrained temperature/touch groups and independent physical geometry atomically. Changed numeric inputs need new UserDefined attribution. Electrode/leaf geometry does not supply electrical resistance, stiffness or thermal capacity. The internal construction is explanatory retained geometry, not manufacturer CAD or switching qualification.",
                Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap
            });
            settings.Children.Add(new TextBlock {
                Text="The maximumStep coefficient is an explicit model support interval, not a convergence guarantee. Numerical magnetic-force partition and BE defects are reported separately from real Joule, viscous and hard-stop heat. Owner-run step refinement remains necessary; this editor does not build, execute tests or launch a transient.",
                Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap
            });
            _component.SelectionChanged+=(s,e)=>Guard(Refresh);
            _input.SelectionChanged+=(s,e)=>Guard(SelectInput);
            _input.ItemsSource=RelayContactPhysics.Rules;
            _input.SelectedIndex=0;
            _component.ItemsSource=ids;
            _component.SelectedIndex=0;
        }
        private void Refresh()
        {
            if(_refreshing||_component.SelectedItem==null) return;
            _refreshing=true;
            try
            {
                var c=ProjectRelayContactEdits.Require(_project,Id);
                _report.Text=ProjectRelayContactEdits.Describe(_project,Id);
                _record.Text=c.RelayContacts==null?"":RelayContactPhysicsJson.Write(c.RelayContacts);
                var part=_project.PhysicalParts.Require(Id).Construction();
                _preview.SetAssembly(PhysicalAssemblyVisual.Body(part,null,null,true),part.Span*1.2,"Actual retained package/contact geometry and explicit initial state. Illustrative coil turns/internal construction, not manufacturer CAD. No accepted force/current bars exist before a real run.");
                _status.Text="Staged MAIN revision "+_session.Revision+"; no build, numerical solve or validation claim.";
            }
            finally {_refreshing=false;}
            SelectInput();
        }
        private void SelectInput()
        {
            if(_refreshing||_component.SelectedItem==null||!(_input.SelectedItem is InstrumentedRule rule)) return;
            var model=ProjectRelayContactEdits.Require(_project,Id).RelayContacts;
            if(model==null)
            {
                _meaning.Text="Original relay law retained. Enable the explicit pressure-contact construction before editing its independent inputs.";
                _value.Clear();
                return;
            }
            var parameter=model.Inputs.Export().Single(p=>p.Name==rule.Key);
            _value.Text=parameter.Typ.ToString("G17",CultureInfo.InvariantCulture);
            _meaning.Text=rule.Meaning+" ["+rule.Unit+"]; implementation support ["+rule.Minimum.ToString("G8",CultureInfo.InvariantCulture)+", "+rule.Maximum.ToString("G8",CultureInfo.InvariantCulture)+"]. Original evidence: "+parameter.Provenance;
        }
        private void Coefficient()
        {
            if(!(_input.SelectedItem is InstrumentedRule rule)||!double.TryParse(_value.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Existing coefficient and finite invariant-culture SI value required.");
            Stage("Independent relay contact coefficient "+rule.Key,p=>ProjectRelayContactEdits.Coefficient(p,Id,rule.Key,value,_attribution.Text));
        }
        private void Stage(string label,Func<LabProject,LabProject> edit)
        {
            _session.Apply(label,edit);
            _project=_session.Snapshot();
            Refresh();
        }
        private void Compile()
        {
            var compilation=ProjectPhysicalCompiler.Compile(_project);
            _report.Text=compilation.Describe();
            _status.Text="Staged document-to-network inspection only. This is not a C# build, numerical convergence or manufacturer validation.";
        }
        private void Export()
        {
            var model=ProjectRelayContactEdits.Require(_project,Id).RelayContacts??throw new ArgumentException("No retained pressure-contact construction to export.");
            var dialog=new Microsoft.Win32.SaveFileDialog {FileName="relay-pressure-contact.json",Filter="JSON (*.json)|*.json|All files (*.*)|*.*"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,RelayContactPhysicsJson.Write(model));
        }
        private static void Heading(Panel panel,string text) => panel.Children.Add(new TextBlock {Text=text,FontWeight=FontWeights.SemiBold,Margin=new Thickness(4,12,4,4),TextWrapping=TextWrapping.Wrap});
        private void Add(Panel panel,string title,Action action)
        {
            var button=new Button {Content=title,Margin=new Thickness(4),Padding=new Thickness(5)};
            button.Click+=(s,e)=>Guard(action);
            panel.Children.Add(button);
        }
        private void Guard(Action action)
        {
            try {action();}
            catch(Exception ex) {_status.Text="Refused without partial adoption: "+ex.Message;}
        }
    }
}
