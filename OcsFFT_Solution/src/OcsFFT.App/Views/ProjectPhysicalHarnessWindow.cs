using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class ProjectPhysicalHarnessWindow : Window
    {
        private readonly CircuitReviewPanel _circuitReview = new CircuitReviewPanel();
        private readonly FriendlyTerminalPanel _friendly = new FriendlyTerminalPanel();
        private bool _applyingFriendly;
        private LabProject _project;
        private readonly ProjectPhysicalEditSession _session;
        private readonly TextBox _assignments=Editor();
        private readonly TextBox _review=Editor(true);
        private readonly TextBox _primary=Input("node.main");
        private readonly TextBox _secondary=Input("node.new");
        private readonly CheckBox _create=new CheckBox {Content="Explicitly create unknown destination nets",Margin=new Thickness(4)};
        private readonly CheckBox _discard=new CheckBox {Content="Discard absorbed-net initial potential on merge",Margin=new Thickness(4)};
        private readonly CheckBox _retainConnections=new CheckBox {Content="Duplicate actual electrical connections too",Margin=new Thickness(4)};
        private readonly TextBox _group=Editor();
        private readonly TextBox _newId=Input("physical.copy");
        private readonly TextBox _dx=Input("0.02");
        private readonly TextBox _dy=Input("0");
        private readonly TextBox _dz=Input("0");
        private readonly TextBox _angle=Input("0");
        private readonly TextBox _pivotX=Input("0");
        private readonly TextBox _pivotY=Input("0");
        private readonly ComboBox _component=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _mode=new ComboBox {Margin=new Thickness(4),ItemsSource=Enum.GetValues<WireRoutingMode>()};
        private readonly TextBlock _status=new TextBlock {Margin=new Thickness(6),TextWrapping=TextWrapping.Wrap};
        public LabProject ResultProject { get; private set; }
        public ProjectPhysicalHarnessWindow(LabProject project)
        {
            _project=ProjectPhysicalEdits.Copy(project);
            _session=new ProjectPhysicalEditSession(_project);
            Title="MAIN physical harness / groups · explicit topology";
            Width=1120;
            Height=800;
            MinWidth=820;
            MinHeight=530;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(8)};
            Content=root;
            var bar=new StackPanel {Orientation=Orientation.Horizontal};
            Button(bar,"Undo",()=> { if (_friendly.ConfirmDiscard(this)) Restore(_session.Undo()); });
            Button(bar,"Redo",()=> { if (_friendly.ConfirmDiscard(this)) Restore(_session.Redo()); });
            Button(bar,"Adopt staged document",()=> {
                if (!_friendly.ConfirmDiscard(this)) return;
                ResultProject=_session.Snapshot();
                DialogResult=true;
            });
            var transport=new ScrollViewer {Content=bar,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
            DockPanel.SetDock(transport,Dock.Top);
            root.Children.Add(transport);
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var grid=new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(355)});
            root.Children.Add(grid);
            var tabs=new TabControl();
            var terminalTab = new TabItem {Header="Choose terminals / nets",Content=_friendly};
            tabs.Items.Add(terminalTab);
            tabs.Items.Add(new TabItem {Header="Circuit review / find objects",Content=_circuitReview});
            _circuitReview.TerminalRequested += pin => {
                _friendly.FocusTerminal(pin);
                tabs.SelectedItem = terminalTab;
            };
            _circuitReview.NetRequested += net => _primary.Text = net.Value;
            _circuitReview.ComponentRequested += id => {
                _project.PhysicalParts.Require(id);
                _component.SelectedItem = id.Value;
            };
            tabs.Items.Add(new TabItem {Header="Advanced actual-pin assignments",Content=_assignments});
            _friendly.StageRequested += (label, edit) => {
                _applyingFriendly = true;
                try { Stage(label, edit); }
                finally { _applyingFriendly = false; }
            };
            tabs.Items.Add(new TabItem {Header="Topology / operation preview",Content=_review});
            tabs.Items.Add(new TabItem {Header="Selected group / split pins",Content=_group});
            grid.Children.Add(tabs);
            var settings=new StackPanel {Margin=new Thickness(6)};
            var scroll=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            Grid.SetColumn(scroll,1);
            grid.Children.Add(scroll);
            Heading(settings,"Batch actual-terminal wiring");
            settings.Children.Add(new TextBlock {Text="Each non-comment row: actual-pin = actual-main-net. Exported pin spelling is authoritative; neither package pin numbers nor crossing wires are guessed.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            settings.Children.Add(_create);
            Button(settings,"Preview candidate harness",()=>_review.Text=ProjectPhysicalHarness.Parse(_project,_assignments.Text,_create.IsChecked==true).Describe(_project));
            Button(settings,"Apply complete harness atomically",()=>Stage("Explicit terminal harness",p=>ProjectPhysicalHarness.Apply(p,ProjectPhysicalHarness.Parse(p,_assignments.Text,_create.IsChecked==true))));
            Button(settings,"Refresh text from staged actual graph",()=>_assignments.Text=ProjectPhysicalHarness.Export(_project));
            Button(settings,"Save harness text…",()=>Save("main-harness.txt",_assignments.Text));
            Button(settings,"Load candidate harness text…",Load);
            Heading(settings,"Explicit net operations");
            Field(settings,"Primary / destination net",_primary);
            Field(settings,"Secondary / absorbed / created net",_secondary);
            settings.Children.Add(_discard);
            Button(settings,"Merge secondary into primary",()=>Confirm("Merge these two actual electrical nets? This intentionally creates a short between their terminal inventories.",()=>Stage("Merge actual nets",p=>ProjectPhysicalHarness.Merge(p,new NetId(_primary.Text.Trim()),new NetId(_secondary.Text.Trim()),_discard.IsChecked==true))));
            Button(settings,"Split listed actual pins into secondary",()=>Stage("Split explicit terminal subset",p=>ProjectPhysicalHarness.Split(p,new NetId(_primary.Text.Trim()),new NetId(_secondary.Text.Trim()),SelectedPins(p))));
            Button(settings,"Set primary as sole explicit datum",()=>Stage("Explicit main datum",p=>ProjectPhysicalEdits.SetDatum(p,new NetId(_primary.Text.Trim()))));
            _mode.SelectedItem=WireRoutingMode.Polyline;
            settings.Children.Add(_mode);
            Button(settings,"Show primary net as physical route tree",()=>Stage("Actual net presentation tree",p=>ProjectPhysicalHarness.RouteNet(p,new NetId(_primary.Text.Trim()),(WireRoutingMode)_mode.SelectedItem,0xFF4488DD,.00045)));
            Heading(settings,"Duplicate independent physical part");
            settings.Children.Add(_component);
            Field(settings,"New actual component identity",_newId);
            settings.Children.Add(_retainConnections);
            Button(settings,"Duplicate at explicit offset",Duplicate);
            Heading(settings,"Rigid group operation");
            settings.Children.Add(new TextBlock {Text="Group tab: one exact main component ID per row. For split: one exact actual pin per row instead. No wildcard or prefix selection is inferred.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            Field(settings,"Translate X (m)",_dx);
            Field(settings,"Translate Y (m)",_dy);
            Field(settings,"Translate Z (m)",_dz);
            Field(settings,"Rotate about Z (degrees)",_angle);
            Field(settings,"Pivot X (m)",_pivotX);
            Field(settings,"Pivot Y (m)",_pivotY);
            Button(settings,"Transform listed physical group",()=>Stage("Rigid actual physical group",p=>ProjectPhysicalHarness.TransformGroup(p,SelectedComponents(p),Number(_dx.Text),Number(_dy.Text),Number(_dz.Text),Number(_angle.Text)*Math.PI/180,Number(_pivotX.Text),Number(_pivotY.Text))));
            Button(settings,"Place listed group above Z=0 plane",()=>Stage("Physical free-body plane alignment",p=>ProjectPhysicalGeometryEdits.PlaceOnPlane(p,SelectedComponents(p),0,.0005)));
            Heading(settings,"Review only (no inferred electrical law)");
            Button(settings,"Inspect actual topology and saved routes",Review);
            Button(settings,"Export actual net/pin inventory…",()=>Save("main-topology.csv",ProjectPhysicalTopology.Inspect(_project).Csv()));
            Button(settings,"Export authored route geometry…",()=>Save("main-route-geometry.csv",ProjectPhysicalTopology.Inspect(_project).RoutesCsv()));
            _assignments.Text=ProjectPhysicalHarness.Export(_project);
            _friendly.Load(_project);
            _circuitReview.Load(_project);
            RefreshComponents();
            Review();
        }
        private void Duplicate()
        {
            if(_component.SelectedItem is not string id) throw new ArgumentException("Choose a physical component to duplicate.");
            var original=new ComponentInstanceId(id);
            if(!_project.Placements.TryGet(original,out var p)) throw new ArgumentException("Missing actual physical pose.");
            var pose=new Placement(p.X+Number(_dx.Text),p.Y+Number(_dy.Text),p.Z+Number(_dz.Text),p.RotationRadians);
            Stage("Duplicate retained physical construction",project=>ProjectPhysicalHarness.Duplicate(project,original,new ComponentInstanceId(_newId.Text.Trim()),pose,_newId.Text.Trim(),_retainConnections.IsChecked==true));
        }
        private IReadOnlyList<PinId> SelectedPins(LabProject project)
        {
            var available=project.Graph.Components.SelectMany(c=>c.Pins.Select(p=>PinId.Of(c.Id,p.Name))).ToArray();
            return Rows(_group.Text).Select(row=> {
                var matches=available.Where(p=>p.ToString()==row).ToArray();
                if(matches.Length!=1) throw new ArgumentException("Group row does not name exactly one actual pin: "+row);
                return matches[0];
            }).ToArray();
        }
        private IReadOnlyList<ComponentInstanceId> SelectedComponents(LabProject project)
        {
            return Rows(_group.Text).Select(row=> {
                var id=new ComponentInstanceId(row);
                project.PhysicalParts.Require(id);
                return id;
            }).ToArray();
        }
        private static string[] Rows(string text)
        {
            if(text.Length>65536) throw new ArgumentException("Bounded group inventory required.");
            return text.Replace("\r","").Split('\n').Select(s=>s.Trim()).Where(s=>s.Length>0&&!s.StartsWith("#",StringComparison.Ordinal)).ToArray();
        }
        private void Stage(string label,Func<LabProject,LabProject> edit)
        {
            if (!_applyingFriendly && !_friendly.ConfirmDiscard(this)) return;
            _session.Apply(label,edit);
            Restore(_session.Snapshot());
            _status.Text=label+" staged as one complete undoable document. Nothing is adopted until you explicitly choose Adopt.";
        }
        private void Restore(LabProject project)
        {
            _project=project;
            _friendly.Load(_project);
            _circuitReview.Load(_project);
            RefreshComponents();
            Review();
        }
        private void RefreshComponents()
        {
            var selected=_component.SelectedItem;
            _component.ItemsSource=_project.PhysicalParts.Ids.Select(p=>p.Value).ToArray();
            _component.SelectedItem=selected;
            if(_component.SelectedIndex<0) _component.SelectedIndex=0;
        }
        private void Review()
        {
            _review.Text=ProjectPhysicalTopology.Inspect(_project).Describe();
            _status.Text="Topology review is not solver convergence, galvanic isolation proof, cable safety or manufacturer CAD verification.";
        }
        private void Confirm(string prompt,Action action)
        {
            if(MessageBox.Show(this,prompt,"Explicit electrical topology change",MessageBoxButton.YesNo,MessageBoxImage.Warning)==MessageBoxResult.Yes) action();
        }
        private void Load()
        {
            var dialog=new Microsoft.Win32.OpenFileDialog {Filter="Harness text (*.txt)|*.txt"};
            if(dialog.ShowDialog(this)!=true) return;
            if(new FileInfo(dialog.FileName).Length>65536) throw new ArgumentException("Candidate harness exceeds bounded text inventory.");
            _assignments.Text=File.ReadAllText(dialog.FileName);
            _status.Text="Candidate text loaded. Preview and explicitly apply it; no topology has changed.";
        }
        private void Save(string name,string text)
        {
            var dialog=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter="Text / CSV (*.*)|*.*"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,text);
        }
        private void Button(Panel panel,string label,Action action)
        {
            var button=new Button {Content=label,Margin=new Thickness(4),Padding=new Thickness(5)};
            button.Click+=(s,e)=> {
                try { action(); }
                catch(Exception ex) { _status.Text="Explicit operation refused: "+ex.Message; }
            };
            panel.Children.Add(button);
        }
        private static TextBox Input(string text) => new TextBox {Text=text,Margin=new Thickness(4)};
        private static TextBox Editor(bool readOnly=false)
        {
            return new TextBox {IsReadOnly=readOnly,AcceptsReturn=true,AcceptsTab=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(4)};
        }
        private static void Heading(Panel panel,string text)
        {
            panel.Children.Add(new TextBlock {Text=text,FontWeight=FontWeights.Bold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,12,4,4)});
        }
        private static void Field(Panel panel,string label,TextBox field)
        {
            panel.Children.Add(new TextBlock {Text=label,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,4,4,0)});
            panel.Children.Add(field);
        }
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture SI number required.");
            return value;
        }
    }
}
