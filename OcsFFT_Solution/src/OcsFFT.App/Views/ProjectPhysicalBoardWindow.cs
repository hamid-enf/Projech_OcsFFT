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
    internal sealed class ProjectPhysicalBoardWindow : Window
    {
        private LabProject _project;
        private PhysicalSeatCandidateSearch _candidates;
        private readonly ComboBox _candidate=new ComboBox {Margin=new Thickness(4)};
        private readonly ProjectPhysicalEditSession _session;
        private readonly ComboBox _component=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _board=new ComboBox {Margin=new Thickness(4)};
        private readonly TextBox _seats=Editor();
        private readonly TextBox _report=Editor(true);
        private readonly ComponentAssemblyViewport _preview=new ComponentAssemblyViewport();
        private readonly CheckBox _nominal=new CheckBox {Content="Explicitly evaluate nominal infrastructure coefficients",Margin=new Thickness(4)};
        private readonly TextBox _depth=Field("0.001");
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6)};
        public LabProject ResultProject { get; private set; }
        public ProjectPhysicalBoardWindow(LabProject project)
        {
            _project=ProjectPhysicalEdits.Copy(project);
            _session=new ProjectPhysicalEditSession(_project);
            Title="MAIN retained physical seating / finite bench network";
            Width=1200;
            Height=800;
            MinWidth=850;
            MinHeight=550;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(8)};
            Content=root;
            var top=new StackPanel {Orientation=Orientation.Horizontal};
            Button(top,"Undo",()=>Restore(_session.Undo()));
            Button(top,"Redo",()=>Restore(_session.Redo()));
            Button(top,"Adopt staged main document",()=> {ResultProject=_session.Snapshot();DialogResult=true;});
            var transport=new ScrollViewer {Content=top,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
            DockPanel.SetDock(transport,Dock.Top);
            root.Children.Add(transport);
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var grid=new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(370)});
            root.Children.Add(grid);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual board / retained packages",Content=_preview});
            tabs.Items.Add(new TabItem {Header="Explicit lead-to-hole assignments",Content=_seats});
            tabs.Items.Add(new TabItem {Header="Complete network / support review",Content=_report});
            grid.Children.Add(tabs);
            var settings=new StackPanel {Margin=new Thickness(6)};
            var scroll=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            Grid.SetColumn(scroll,1);
            grid.Children.Add(scroll);
            Heading(settings,"Actual physical construction / board");
            settings.Children.Add(_component);
            settings.Children.Add(_board);
            _component.ItemsSource=_project.PhysicalParts.Ids.Select(id=>id.Value).ToArray();
            _board.ItemsSource=_project.Breadboards.Boards.Select(b=>b.Id.Value).ToArray();
            _component.SelectionChanged+=(s,e)=>Guard(LoadPart);
            _board.SelectionChanged+=(s,e)=> { _candidates=null; _candidate.ItemsSource=null; Guard(DescribeBoard); };
            settings.Children.Add(new TextBlock {Text="Each row: exact-package-pin,actual-strip-id,zero-based-hole-position. All package leads need explicit distinct holes. The rigid fit never stretches a package, bends leads or changes dot/polarity labels.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            settings.Children.Add(new TextBlock {Text="Insertion depth (m):",Margin=new Thickness(4)});
            settings.Children.Add(_depth);
            Button(settings,"Find bounded real fixed-lead fits",()=> {
                _candidates=PhysicalSeatCandidateSearch.Find(_project,Component(),Board(),Number(_depth.Text));
                _candidate.ItemsSource=Enumerable.Range(1,_candidates.Candidates.Count).Select(i=>"Candidate "+i).ToArray();
                _candidate.SelectedIndex=_candidates.Candidates.Count>0?0:-1;
                _report.Text=_candidates.Describe();
            });
            settings.Children.Add(_candidate);
            Button(settings,"Copy candidate assignments for explicit review",()=> {
                if(_candidates==null||_candidate.SelectedIndex<0) throw new ArgumentException("Find and select a current physical fit candidate first.");
                var candidate=_candidates.Candidates[_candidate.SelectedIndex];
                ProjectPhysicalSeating.Fit(_project,Component(),candidate.Targets,Number(_depth.Text));
                _seats.Text=candidate.Assignments();
                _report.Text=candidate.Describe();
            });
            Button(settings,"Review rigid physical fit",ReviewFit);
            Button(settings,"Seat complete actual lead pattern",()=>Stage("Rigid retained package seating",p=>ProjectPhysicalSeating.Seat(p,Component(),Targets(),Number(_depth.Text)))) ;
            Button(settings,"Detach actual package contacts",()=>Stage("Detach actual retained contacts",p=>ProjectPhysicalSeating.Detach(p,Component())));
            Button(settings,"Inspect persisted actual seating",()=>_report.Text=ProjectPhysicalSeating.Describe(_project,Component()));
            Button(settings,"List actual board strips / holes",DescribeBoard);
            Button(settings,"Review all actual aperture occupants",()=>_report.Text=ProjectPhysicalContactInventory.Inspect(_project).Describe());
            Button(settings,"Inspect actual lead endpoint coordinates",()=>_report.Text=ProjectPhysicalContactInventory.PinPattern(_project,Component()));
            Button(settings,"Export actual board-hole coordinates…",()=>Save("physical-board-holes.csv",ProjectPhysicalContactInventory.BoardCoordinates(_project,Board())));
            Button(settings,"Export actual package-pin coordinates…",()=>Save("physical-package-pins.csv",ProjectPhysicalContactInventory.PinPattern(_project,Component())));
            Button(settings,"Load candidate assignments…",Load);
            Button(settings,"Save explicit assignments…",()=>Save("physical-seating.csv",_seats.Text));
            Heading(settings,"Exact / nominal analysis policy");
            settings.Children.Add(_nominal);
            settings.Children.Add(new TextBlock {Text="Default exact mode refuses intervals from estimated profiles. Nominal mode is an explicit analysis choice: original minimum/typical/maximum and evidence remain retained in the derived ledger. This is not uncertainty propagation or manufacturer qualification.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            Button(settings,"Retain explicit infrastructure policy",()=>Stage("Explicit infrastructure evaluation policy",p=>ProjectPhysicalEdits.SetSettings(p,new ProjectPhysicalSettings(p.PhysicalSettings.Step,p.PhysicalSettings.Duration,p.PhysicalSettings.InitialVolts,_nominal.IsChecked==true))));
            Button(settings,"Review whole actual main compilation",ReviewCompilation);
            Heading(settings,"Equipment stays in the ordinary main workspace");
            settings.Children.Add(new TextBlock {Text="Use the main bench supply / generator / scope panels to place actual tips and edit retained settings. This window does not create invisible sources, common returns or fake ideal board links. The same contacts, strip splits, jumper conductors and front-end loading are compiled into the physical solve.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            _component.SelectedIndex=0;
            _board.SelectedIndex=0;
            Restore(_project);
        }
        private ComponentInstanceId Component()
        {
            if(_component.SelectedItem is not string id) throw new ArgumentException("Choose an actual retained main component.");
            return new ComponentInstanceId(id);
        }
        private BoardId Board()
        {
            if(_board.SelectedItem is not string id) throw new ArgumentException("Choose an existing actual board instance.");
            return new BoardId(id);
        }
        private System.Collections.Generic.IReadOnlyDictionary<string,BreadboardContactLocation> Targets()
        {
            return ProjectPhysicalSeating.Parse(_project,Component(),Board(),_seats.Text);
        }
        private void LoadPart()
        {
            if(_component.SelectedItem==null) return;
            var id=Component();
            _candidates=null;
            _candidate.ItemsSource=null;
            var seats=_project.BreadboardSeats.Seats.Where(s=>s.Pin.Owner==id).ToArray();
            if(seats.Length>0)
            {
                _board.SelectedItem=seats[0].Location.BoardId.Value;
                _seats.Text="# actual-pin,actual-strip,zero-based-position\n"+string.Join("\n",seats.Select(s=>s.Pin.PinName+","+s.Location.StripId.Value+","+s.Location.Position.ToString(CultureInfo.InvariantCulture)));
            }
            else _seats.Text="# Assign explicit physical holes for every actual package lead\n"+string.Join("\n",_project.PhysicalParts.Require(id).Pins.Select(pin=>"# "+pin+",strip-id,0"));
        }
        private void ReviewFit()
        {
            var pose=ProjectPhysicalSeating.Fit(_project,Component(),Targets(),Number(_depth.Text));
            _report.Text="Supported rigid declared-geometry fit (not manufacturer mechanical qualification):\n"+pose+"\nNo electrical topology or seating has changed. Choose Seat explicitly to retain actual finite contacts.";
        }
        private void DescribeBoard()
        {
            if(_board.SelectedItem==null) return;
            if(!_project.Breadboards.TryGet(Board(),out var board)) throw new ArgumentException("Missing actual board.");
            var text=new System.Text.StringBuilder(board.Id+" | "+board.Definition.Name+"\n");
            foreach(var strip in board.Definition.Strips)
                text.Append(strip.Id).Append(" | ").Append(strip.Label).Append(" | ").Append(strip.Kind).Append(" | positions 0..").Append(strip.Count-1).AppendLine();
            text.AppendLine("Board local top surface is Z=0; body extends below it. Positions are exact immutable hole identities, not rounded world coordinates or electrical nodes.");
            _report.Text=text.ToString();
        }
        private void ReviewCompilation()
        {
            var compilation=ProjectPhysicalCompiler.Compile(_project);
            _report.Text=compilation.Describe()+"\n"+ProjectPhysicalBenchCampaign.Review(_project).Describe();
            if(compilation.Ok)
                foreach(var component in compilation.Assembly.Components.Where(c=>c.Infrastructure!=null)) _report.AppendText("\n"+component.Infrastructure.Description);
        }
        private void Stage(string label,Func<LabProject,LabProject> edit)
        {
            _session.Apply(label,edit);
            Restore(_session.Snapshot());
            _status.Text=label+" staged as one complete undoable main-document operation. Adopt explicitly; closing cancels staged changes.";
        }
        private void Restore(LabProject project)
        {
            _project=project;
            _candidates=null;
            _candidate.ItemsSource=null;
            _nominal.IsChecked=project.PhysicalSettings.UseNominalInfrastructure;
            _preview.SetAssembly(ProjectPhysicalBoardPreview.Create(project),ProjectPhysicalBoardPreview.Span(project),"Actual declared board apertures, placed package geometry and instrument contact locations. No geometry creates an electrical contact without a persisted explicit seating/tip record.");
            ReviewCompilation();
        }
        private void Load()
        {
            var file=new Microsoft.Win32.OpenFileDialog {Filter="Explicit seating assignments (*.csv;*.txt)|*.csv;*.txt"};
            if(file.ShowDialog(this)!=true) return;
            if(new FileInfo(file.FileName).Length>16384) throw new ArgumentException("Bounded candidate seating text required.");
            _seats.Text=File.ReadAllText(file.FileName);
        }
        private void Save(string name,string text)
        {
            var file=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter="CSV (*.csv)|*.csv"};
            if(file.ShowDialog(this)==true) File.WriteAllText(file.FileName,text);
        }
        private void Button(Panel panel,string text,Action action)
        {
            var button=new Button {Content=text,Margin=new Thickness(4),Padding=new Thickness(5)};
            button.Click+=(s,e)=>Guard(action);
            panel.Children.Add(button);
        }
        private void Guard(Action action)
        {
            try { action(); }
            catch(Exception ex) { _status.Text="Actual physical seating/network refused: "+ex.Message; }
        }
        private static TextBox Field(string value) => new TextBox {Text=value,Margin=new Thickness(4)};
        private static TextBox Editor(bool readOnly=false) => new TextBox {IsReadOnly=readOnly,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(4)};
        private static void Heading(Panel panel,string text) => panel.Children.Add(new TextBlock {Text=text,FontWeight=FontWeights.Bold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,12,4,4)});
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture SI insertion depth required.");
            return value;
        }
    }
}
