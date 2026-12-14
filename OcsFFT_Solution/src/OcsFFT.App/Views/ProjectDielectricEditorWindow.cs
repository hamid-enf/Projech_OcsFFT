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
    internal sealed class ProjectDielectricEditorWindow : Window
    {
        private LabProject _project;
        private readonly ProjectPhysicalEditSession _session;
        private readonly ComboBox _component=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _path=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _positive=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _negative=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _coefficient=new ComboBox {Margin=new Thickness(4),DisplayMemberPath="Key"};
        private readonly TextBox _newId=Input("explicit-path");
        private readonly TextBox _value=Input("0");
        private readonly TextBox _leakage=Input("unknown");
        private readonly TextBox _geometry=Input("");
        private readonly TextBox _material=Input("");
        private readonly TextBox _evidence=new TextBox {Margin=new Thickness(4),AcceptsReturn=true,MinHeight=70,TextWrapping=TextWrapping.Wrap};
        private readonly TextBox _record=new TextBox {AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap};
        private readonly TextBlock _meaning=new TextBlock {Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap};
        private readonly ComponentAssemblyViewport _preview=new ComponentAssemblyViewport();
        private bool _refreshing;
        private ComponentInstanceId Id => new ComponentInstanceId(_component.SelectedItem as string??throw new ArgumentException("Select an existing actual physical component."));
        private CoupledFamilyExperiment Construction => ProjectDielectricEdits.Require(_project,Id);
        private string PathId => _path.SelectedItem as string??throw new ArgumentException("Select an existing retained dielectric path.");
        private DielectricRelaxationPath Selected => Construction.Dielectrics?.Paths.Single(p=>p.Id==PathId)??throw new ArgumentException("Explicitly add a retained path first.");
        public LabProject ResultProject { get; private set; }
        public ProjectDielectricEditorWindow(LabProject project)
        {
            _project=ProjectPhysicalEdits.Copy(project);
            _session=new ProjectPhysicalEditSession(_project);
            var ids=_project.PhysicalParts.Ids.Where(id=>_project.PhysicalParts.Require(id).Construction().Coupled!=null).Select(id=>id.Value).ToArray();
            if(ids.Length==0) throw new ArgumentException("Place an actual retained relay, optocoupler, thyristor/AC switch or fuse first. This editor never creates a decorative disconnected package.");
            Title="Actual dielectric displacement / absorption / electrothermal construction";
            Width=1240;
            Height=850;
            MinWidth=900;
            MinHeight=570;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(8)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var settings=new StackPanel {Width=355,Margin=new Thickness(5)};
            var scroll=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual independent inputs / evidence",Content=_report});
            tabs.Items.Add(new TabItem {Header="Complete strict network record",Content=_record});
            tabs.Items.Add(new TabItem {Header="Independent retained electrodes",Content=_preview});
            root.Children.Add(tabs);
            Heading(settings,"Existing actual MAIN component / retained path");
            settings.Children.Add(_component);
            settings.Children.Add(_path);
            Heading(settings,"Explicit new educational path (no inferred isolation)");
            settings.Children.Add(_newId);
            settings.Children.Add(_positive);
            settings.Children.Add(_negative);
            Add(settings,"Add selected-pin educational path explicitly",AddPath);
            Add(settings,"Remove selected retained path explicitly",()=>Stage("Remove explicit dielectric path",p=>ProjectDielectricEdits.RemovePath(p,Id,PathId)));
            Heading(settings,"Existing independent coefficient / original SI unit");
            settings.Children.Add(_coefficient);
            settings.Children.Add(_meaning);
            settings.Children.Add(_value);
            Heading(settings,"Human attribution for replacement assumptions");
            settings.Children.Add(_evidence);
            Add(settings,"Stage actual independent coefficient",Coefficient);
            Heading(settings,"Conductive leakage: explicit ohm or unknown");
            settings.Children.Add(_leakage);
            Add(settings,"Stage explicit leakage retention / omission",Leakage);
            Heading(settings,"Independent electrode geometry in metres");
            settings.Children.Add(new TextBlock {Text="positive x;y;z | negative x;y;z | width | height",Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap});
            settings.Children.Add(_geometry);
            settings.Children.Add(_material);
            Add(settings,"Stage independent geometry / material",Geometry);
            Add(settings,"Stage complete network record atomically",()=> {
                string record=_record.Text;
                Stage("Replace complete dielectric network",p=>ProjectDielectricEdits.Record(p,Id,record));
            });
            Add(settings,"Reload staged record (discard editor text)",Refresh);
            Add(settings,"Undo staged MAIN edit",()=> {_project=_session.Undo();Refresh();});
            Add(settings,"Redo staged MAIN edit",()=> {_project=_session.Redo();Refresh();});
            Add(settings,"Export complete independent network…",Export);
            Add(settings,"Adopt complete staged MAIN document",()=> {ResultProject=_session.Snapshot();DialogResult=true;});
            Add(settings,"Cancel without adopting",()=>DialogResult=false);
            settings.Children.Add(new TextBlock {
                Text="Adding a path is an explicit physics edit: it adds real displacement current, independent absorption memory and dielectric thermal states between the chosen actual pins. It can load or couple previously independent circuits. No electrical number comes from body dimensions. Unknown leakage means not retained, NOT certified infinite insulation.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)
            });
            settings.Children.Add(new TextBlock {
                Text="Use the complete record for atomic edits of constrained temperature/initial-state groups. The separate plate geometry must fit the retained package; editing it never changes C/R/thermal coefficients or the external pins. Electrodes and routes are independently declared explanatory geometry, not manufacturer CAD, creepage approval or a breakdown field solution.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)
            });
            _component.SelectionChanged+=(s,e)=>Guard(SelectComponent);
            _path.SelectionChanged+=(s,e)=>Guard(SelectPath);
            _coefficient.SelectionChanged+=(s,e)=>Guard(SelectCoefficient);
            _coefficient.ItemsSource=DielectricRelaxationPath.Rules;
            _coefficient.SelectedIndex=0;
            _component.ItemsSource=ids;
            _component.SelectedIndex=0;
        }
        private void SelectComponent()
        {
            if(_refreshing||_component.SelectedItem==null) return;
            var pins=Construction.Package.Pins.Select(p=>p.Id).ToArray();
            _positive.ItemsSource=pins;
            _negative.ItemsSource=pins;
            _positive.SelectedIndex=0;
            _negative.SelectedIndex=Math.Min(1,pins.Length-1);
            Refresh();
        }
        private void Refresh()
        {
            if(_refreshing||_component.SelectedItem==null) return;
            _refreshing=true;
            try
            {
                string previous=_path.SelectedItem as string;
                var network=Construction.Dielectrics;
                var paths=network?.Paths.Select(p=>p.Id).ToArray()??Array.Empty<string>();
                _path.ItemsSource=paths;
                _path.SelectedItem=paths.FirstOrDefault(p=>p==previous)??paths.FirstOrDefault();
                _report.Text=ProjectDielectricEdits.Inventory(_project,Id);
                _record.Text=network==null?"":DielectricNetworkJson.Write(network);
                _status.Text="Staged MAIN revision "+_session.Revision+". No build, transient solve or proof of numerical convergence is performed by this construction editor.";
            }
            finally {_refreshing=false;}
            SelectPath();
        }
        private void SelectPath()
        {
            if(_refreshing||_component.SelectedItem==null) return;
            if(_path.SelectedItem==null)
            {
                _preview.Clear("No independently retained dielectric network. Unknown added capacitance/leakage is not certified absent.");
                _geometry.Clear();
                _material.Clear();
                return;
            }
            var path=Selected;
            var part=_project.PhysicalParts.Require(Id).Construction();
            _preview.SetAssembly(DielectricPackageVisual.IsolatedView(part,null,null,path.Id),part.Span*1.2,"Declared retained electrodes and leads only. Separate plates do not imply a DC wire across the dielectric. No accepted field arrow or current is invented before an actual run.");
            string P(IsolatedPackagePoint p) => N(p.X)+";"+N(p.Y)+";"+N(p.Z);
            _geometry.Text=P(path.Geometry.PositiveCentre)+" | "+P(path.Geometry.NegativeCentre)+" | "+N(path.Geometry.Width)+" | "+N(path.Geometry.Height);
            _material.Text=path.Geometry.Material;
            _leakage.Text=path.HasRetainedConductiveLeakage?N(path.LeakageResistance.Typ):"unknown";
            SelectCoefficient();
        }
        private void SelectCoefficient()
        {
            if(_refreshing||_path.SelectedItem==null||!(_coefficient.SelectedItem is InstrumentedRule rule)) return;
            var parameter=Selected.Inputs.Export().Single(p=>p.Name==rule.Key);
            _value.Text=N(parameter.Typ);
            _meaning.Text=rule.Meaning+" ["+rule.Unit+"]; bounded model support ["+N(rule.Minimum)+", "+N(rule.Maximum)+"]. Original evidence: "+parameter.Provenance;
        }
        private void AddPath()
        {
            if(!(_positive.SelectedItem is string positive)||!(_negative.SelectedItem is string negative)) throw new ArgumentException("Explicitly choose two existing actual pins.");
            Stage("Explicit educational dielectric path",p=>ProjectDielectricEdits.AddExplicitEducationalPath(p,Id,_newId.Text.Trim(),positive,negative));
        }
        private void Coefficient()
        {
            if(!(_coefficient.SelectedItem is InstrumentedRule rule)) throw new ArgumentException("Existing independent coefficient required.");
            Stage("Independent dielectric coefficient "+rule.Key,p=>ProjectDielectricEdits.Coefficient(p,Id,PathId,rule.Key,Number(_value.Text),_evidence.Text));
        }
        private void Leakage()
        {
            double? ohms=string.Equals(_leakage.Text.Trim(),"unknown",StringComparison.OrdinalIgnoreCase)?null:Number(_leakage.Text);
            Stage("Explicit dielectric conductive leakage",p=>ProjectDielectricEdits.Leakage(p,Id,PathId,ohms,_evidence.Text));
        }
        private void Geometry()
        {
            var fields=_geometry.Text.Split('|');
            if(fields.Length!=4) throw new ArgumentException("Explicit electrode geometry format is positive x;y;z | negative x;y;z | width | height.");
            IsolatedPackagePoint Point(string text)
            {
                var coordinates=text.Split(';');
                if(coordinates.Length!=3) throw new ArgumentException("Each electrode centre needs exactly three SI coordinates.");
                return new IsolatedPackagePoint(Number(coordinates[0]),Number(coordinates[1]),Number(coordinates[2]));
            }
            var positive=Point(fields[0]);
            var negative=Point(fields[1]);
            Stage("Independent dielectric electrode geometry",p=>ProjectDielectricEdits.Geometry(p,Id,PathId,positive,negative,Number(fields[2]),Number(fields[3]),_material.Text,_evidence.Text));
        }
        private void Stage(string label,Func<LabProject,LabProject> edit)
        {
            _session.Apply(label,edit);
            _project=_session.Snapshot();
            Refresh();
        }
        private void Export()
        {
            var network=Construction.Dielectrics??throw new ArgumentException("Explicit retained dielectric network required.");
            var dialog=new Microsoft.Win32.SaveFileDialog {FileName="independent-dielectric-network.json",Filter="JSON (*.json)|*.json|All files (*.*)|*.*"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,DielectricNetworkJson.Write(network));
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture SI number required.");
            return value;
        }
        private static TextBox Input(string text) => new TextBox {Text=text,Margin=new Thickness(4)};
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
    }
}
