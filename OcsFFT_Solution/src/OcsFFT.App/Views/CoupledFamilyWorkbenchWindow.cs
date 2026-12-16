using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class CoupledFamilyChoice
    {
        public CoupledDeviceFamily Family { get; }
        public string Id { get; }
        public string Name { get; }
        public CoupledFamilyChoice(CoupledDeviceFamily family,string id,string name) {Family=family;Id=id;Name=name;}
    }
    internal sealed class CoupledPinRow
    {
        public string Id { get; set; }
        public int Number { get; set; }
        public string AnchorX { get; set; }
        public string AnchorY { get; set; }
        public string AnchorZ { get; set; }
        public string EndX { get; set; }
        public string EndY { get; set; }
        public string EndZ { get; set; }
    }
    internal sealed class CoupledFamilyWorkbenchWindow : Window
    {
        private readonly CoupledFamilyChoice[] _choices={
            new CoupledFamilyChoice(CoupledDeviceFamily.Relay,"connected.relay.educational","Electromechanical SPDT relay"),
            new CoupledFamilyChoice(CoupledDeviceFamily.Scr,"connected.scr.educational","SCR · gated unidirectional latch"),
            new CoupledFamilyChoice(CoupledDeviceFamily.Triac,"connected.triac.educational","TRIAC · bilateral gated AC switch"),
            new CoupledFamilyChoice(CoupledDeviceFamily.Diac,"connected.diac.educational","DIAC · two-terminal bilateral breakover"),
            new CoupledFamilyChoice(CoupledDeviceFamily.PhototransistorOptocoupler,"connected.phototransistoroptocoupler.educational","Optocoupler · LED / phototransistor charge"),
            new CoupledFamilyChoice(CoupledDeviceFamily.Fuse,"connected.fuse.educational","Protection fuse · sensible / latent enthalpy")
        };
        private readonly TextBox _search=new TextBox {Margin=new Thickness(5)};
        private readonly ComboBox _family=new ComboBox {DisplayMemberPath="Name",Margin=new Thickness(5)};
        private readonly ObservableCollection<PotentiometerInputRow> _modelRows=new ObservableCollection<PotentiometerInputRow>();
        private readonly ObservableCollection<PotentiometerInputRow> _fixtureRows=new ObservableCollection<PotentiometerInputRow>();
        private readonly ObservableCollection<CoupledPinRow> _pinRows=new ObservableCollection<CoupledPinRow>();
        private readonly DataGrid _model=Inputs();
        private readonly DataGrid _fixture=Inputs();
        private readonly DataGrid _pins=new DataGrid {AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false,MinHeight=160};
        private readonly DataGrid _samples=new DataGrid {AutoGenerateColumns=true,IsReadOnly=true,CanUserAddRows=false,EnableRowVirtualization=true,EnableColumnVirtualization=true};
        private readonly ComponentAssemblyViewport _viewport=new ComponentAssemblyViewport();
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly StackPanel _form=new StackPanel();
        private readonly Dictionary<string,TextBox> _dimensions=new Dictionary<string,TextBox>();
        private readonly TextBlock _status=Note("Standalone connected fixtures, not general-project components. No educational construction is manufacturer-qualified.");
        private readonly TextBlock _accepted=Note("No accepted state selected.");
        private readonly CheckBox _cutaway=new CheckBox {Content="Cutaway / inspect internal fixed and moving geometry",IsChecked=false,Margin=new Thickness(6)};
        private CoupledFamilyExperiment _original;
        private CoupledFamilyExperiment _reviewed;
        private CoupledFamilyResult _run;
        private CancellationTokenSource _worker;
        private bool _installing;
        public CoupledFamilyWorkbenchWindow()
        {
            Title="Relay / SCR / TRIAC / DIAC / optocoupler / fuse · connected physical workbenches";
            Width=1400;
            Height=880;
            MinWidth=1050;
            MinHeight=650;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(10)};
            var footer=new StackPanel();
            var actions=new WrapPanel();
            var review=Button("Review full electrical / package / fixture contract");
            var solve=Button("Solve connected operating fixture");
            var refine=Button("Compare exact retained fixture at half step");
            var cancel=Button("Cancel");
            var load=Button("Import attributed experiment…");
            var save=Button("Export reviewed experiment…");
            var csv=Button("Export accepted branch / state CSV…");
            var report=Button("Export current report…");
            var laws=Button("Inspect accepted constitutive / method identities");
            var events=Button("Export accepted transition receipts…");
            var inspect=Button("Inspect run statistics / detected transitions");
            foreach(var b in new[] {review,solve,refine,cancel,load,save,csv,report,inspect,laws,events}) actions.Children.Add(b);
            actions.Children.Add(new Button {Content="Close",IsCancel=true,Margin=new Thickness(4)});
            footer.Children.Add(actions);
            footer.Children.Add(_status);
            DockPanel.SetDock(footer,Dock.Bottom);
            root.Children.Add(footer);
            var columns=new Grid();
            columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(500)});
            columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            columns.Children.Add(new ScrollViewer {Content=_form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto});
            var tabs=new TabControl {Margin=new Thickness(8,0,0,0)};
            var physical=new DockPanel();
            var bottom=new StackPanel();
            bottom.Children.Add(_cutaway);
            bottom.Children.Add(_accepted);
            DockPanel.SetDock(bottom,Dock.Bottom);
            physical.Children.Add(bottom);
            physical.Children.Add(_viewport);
            tabs.Items.Add(new TabItem {Header="Independent package / actual accepted state",Content=physical});
            tabs.Items.Add(new TabItem {Header="Accepted circuit / operating samples",Content=_samples});
            tabs.Items.Add(new TabItem {Header="Evidence / model boundaries",Content=_report});
            Grid.SetColumn(tabs,1);
            columns.Children.Add(tabs);
            root.Children.Add(columns);
            Content=root;
            _form.Children.Add(Note("Search these implemented standalone fixture families by name or stable ID. They are not general-project solver/catalog placement or certified manufacturer PNs."));
            _form.Children.Add(_search);
            _form.Children.Add(_family);
            _form.Children.Add(Note("Component operating coefficients, independently attributed; only Value is editable. SI units."));
            _model.ItemsSource=_modelRows;
            _form.Children.Add(_model);
            _form.Children.Add(Note("Actual connected fixture inputs and integration policy; not component ratings."));
            _fixture.ItemsSource=_fixtureRows;
            _form.Children.Add(_fixture);
            _form.Children.Add(Note("Independent physical body dimensions. Changing a dimension never rescales pin coordinates or changes an electrical coefficient."));
            foreach(string key in new[] {"length","width","height","leadDiameter","motionClearance"})
            {
                _form.Children.Add(Note(key+" [m]"));
                var box=new TextBox {Margin=new Thickness(5)};
                box.TextChanged+=(s,e)=>Invalidate();
                _dimensions.Add(key,box);
                _form.Children.Add(box);
            }
            _form.Children.Add(Note("Explicit physical pin anchors and ends in local SI coordinates. Names and numbers cannot be reassigned. No hidden manufacturer pinout assumption."));
            foreach(string key in new[] {"Id","Number","AnchorX","AnchorY","AnchorZ","EndX","EndY","EndZ"})
                _pins.Columns.Add(new DataGridTextColumn {Header=key,Binding=new System.Windows.Data.Binding(key),IsReadOnly=key=="Id"||key=="Number",Width=90});
            _pins.ItemsSource=_pinRows;
            _form.Children.Add(_pins);
            foreach(var grid in new[] {_model,_fixture,_pins}) grid.CellEditEnding+=(s,e)=>Invalidate();
            _search.TextChanged+=(s,e)=> {
                if(_installing||_worker!=null) return;
                string text=_search.Text.Trim();
                _family.ItemsSource=_choices.Where(c=>c.Name.Contains(text,StringComparison.OrdinalIgnoreCase)||c.Id.Contains(text,StringComparison.OrdinalIgnoreCase)).ToList();
            };
            _family.SelectionChanged+=(s,e)=> {
                if(_installing||_worker!=null) return;
                if(_family.SelectedItem is CoupledFamilyChoice choice) Install(CoupledFamilyExperiment.Educational(choice.Family));
                else Invalidate();
            };
            _cutaway.Checked+=(s,e)=>Preview();
            _cutaway.Unchecked+=(s,e)=>Preview();
            _samples.SelectionChanged+=(s,e)=>Preview();
            review.Click+=(s,e)=>Review();
            solve.Click+=async (s,e)=>await SolveAsync(false);
            refine.Click+=async (s,e)=>await SolveAsync(true);
            cancel.Click+=(s,e)=>_worker?.Cancel();
            load.Click+=(s,e)=>Load();
            save.Click+=(s,e)=>Export("connected-experiment.json",()=>CoupledFamilyJson.Write(RequireReview()));
            csv.Click+=(s,e)=>Export("connected-accepted-states.csv",()=>RequireRun().Csv());
            report.Click+=(s,e)=>Export("connected-evidence.txt",()=> {RequireReview();return _report.Text;});
            laws.Click+=(s,e)=>Guard(()=>_report.Text=CoupledConstitutiveInspection.Describe(RequireRun()));
            events.Click+=(s,e)=>Export("connected-transition-receipts.csv",()=>CoupledTransitionLedger.Csv(RequireRun()));
            inspect.Click+=(s,e)=>Guard(()=>_report.Text=CoupledRunStatistics.Describe(RequireRun()));
            Closing+=(s,e)=> { if(_worker!=null) { _worker.Cancel();e.Cancel=true;_status.Text="Cancellation requested; close after worker stops."; } };
            _family.ItemsSource=_choices;
            Install(CoupledFamilyExperiment.Educational(CoupledDeviceFamily.Relay));
        }
        private void Install(CoupledFamilyExperiment experiment)
        {
            _installing=true;
            try
            {
                _original=experiment;
                _search.Text="";
                _family.ItemsSource=_choices;
                _family.SelectedItem=_choices.Single(c=>c.Family==experiment.Family);
                _modelRows.Clear();
                foreach(var rule in CoupledFamilyExperiment.ModelRules(experiment.Family))
                {
                    var p=experiment.ModelInputs.Single(q=>q.Name==rule.Key);
                    _modelRows.Add(Row(p,rule.Meaning));
                }
                _fixtureRows.Clear();
                foreach(var rule in CoupledFamilyExperiment.FixtureRules(experiment.Family))
                    _fixtureRows.Add(Row(experiment.FixtureInputs.Single(p=>p.Name==rule.Key),rule.Meaning));
                var package=experiment.Package;
                foreach(var pair in new[] {("length",package.Length),("width",package.Width),("height",package.Height),("leadDiameter",package.LeadDiameter),("motionClearance",package.MotionClearance)})
                    _dimensions[pair.Item1].Text=N(pair.Item2);
                _pinRows.Clear();
                foreach(var pin in package.Pins)
                    _pinRows.Add(new CoupledPinRow {Id=pin.Id,Number=pin.Number,AnchorX=N(pin.BodyAnchor.X),AnchorY=N(pin.BodyAnchor.Y),AnchorZ=N(pin.BodyAnchor.Z),EndX=N(pin.End.X),EndY=N(pin.End.Y),EndZ=N(pin.End.Z)});
            }
            finally { _installing=false; }
            Review();
        }
        private static PotentiometerInputRow Row(ParameterSpec p,string meaning) => new PotentiometerInputRow {Key=p.Name,Value=N(p.Typ),Unit=p.Unit,Meaning=meaning,Evidence=p.Provenance.ToString()};
        private void Invalidate()
        {
            if(_installing) return;
            _reviewed=null;
            _run=null;
            _samples.ItemsSource=null;
            _report.Text="Inputs changed; previous electrical evidence invalidated. Review the complete contract before solving or exporting.";
            _accepted.Text="No matching accepted state.";
            _viewport.Clear("Inputs changed; old geometry and accepted-state display invalidated.");
        }
        private static IEnumerable<ParameterSpec> Edited(IEnumerable<PotentiometerInputRow> rows,IEnumerable<ParameterSpec> original)
        {
            var before=original.ToDictionary(p=>p.Name,StringComparer.Ordinal);
            return rows.Select(row=> {
                double value=Number(row.Value);
                return value==before[row.Key].Typ?before[row.Key]:ParameterSpec.Exact(row.Key,row.Unit,value,new Provenance(SourceKind.UserDefined,"Explicit edited educational operating/fixture assumption; not manufacturer calibration"));
            }).ToList();
        }
        private void Review()
        {
            if(_worker!=null||_original==null||!(_family.SelectedItem is CoupledFamilyChoice choice)) return;
            foreach(var grid in new[] {_model,_fixture,_pins})
            {
                grid.CommitEdit(DataGridEditingUnit.Cell,true);
                grid.CommitEdit(DataGridEditingUnit.Row,true);
            }
            Invalidate();
            Guard(()=> {
                var p=_original.Package;
                var pins=_pinRows.Select(row=>new IsolatedPackagePin(row.Id,row.Number,new IsolatedPackagePoint(Number(row.AnchorX),Number(row.AnchorY),Number(row.AnchorZ)),new IsolatedPackagePoint(Number(row.EndX),Number(row.EndY),Number(row.EndZ)))).ToList();
                bool samePins=pins.Count==p.Pins.Count&&pins.Zip(p.Pins,(a,b)=>a.BodyAnchor.Distance(b.BodyAnchor)==0&&a.End.Distance(b.End)==0).All(same=>same);
                bool sameBody=D("length")==p.Length&&D("width")==p.Width&&D("height")==p.Height&&D("leadDiameter")==p.LeadDiameter&&D("motionClearance")==p.MotionClearance;
                var source=samePins&&sameBody?p.Provenance:new Provenance(SourceKind.UserDefined,"Explicit edited independent educational physical dimensions and pin positions; not manufacturer CAD");
                var package=new IsolatedFamilyPackage(p.Id,choice.Family,p.Style,D("length"),D("width"),D("height"),D("leadDiameter"),D("motionClearance"),pins,source);
                _reviewed=new CoupledFamilyExperiment(_original.Id,choice.Family,Edited(_modelRows,_original.ModelInputs),Edited(_fixtureRows,_original.FixtureInputs),package,_original.Dielectrics,_original.RelayContacts);
                _report.Text=package.Describe()+"\n"+(_reviewed.Relay?.Describe()??_reviewed.Thyristor?.Describe()??_reviewed.Optocoupler?.Describe()??_reviewed.Fuse.Describe())+
                    "\n"+CoupledTimeGrid.Describe()+"\nReview constructed the exact model and actual fixture settings, but performed no solve. Running remains standalone and does not invent general-project connectivity or certified operating limits.";
                Preview();
                _status.Text="Complete independent electrical, fixture and physical contract reviewed. No solve or project rewiring occurred.";
            });
        }
        private async Task SolveAsync(bool refinement)
        {
            if(_worker!=null) return;
            var original=_run;
            if(_reviewed==null||refinement&&original==null) { _status.Text="Review first; temporal refinement also requires an original completed run.";return; }
            var experiment=refinement?original.Experiment:_reviewed;
            var cancellation=new CancellationTokenSource();
            _worker=cancellation;
            _form.IsEnabled=false;
            try
            {
                var run=await Task.Run(()=>experiment.Solve(cancellation.Token,refinement?(double?)(original.Step*.5):null),cancellation.Token);
                if(refinement) _report.Text=original.Describe()+"\n"+new CoupledRunComparison(original,run).Describe();
                else
                {
                    _run=run;
                    _samples.ItemsSource=run.Rows;
                    _report.Text=run.Describe();
                    _samples.SelectedIndex=0;
                    Preview();
                }
                _status.Text="Complete accepted fixture evidence retained. Half-step differences are not a convergence certificate.";
            }
            catch(OperationCanceledException) { _status.Text="Cancelled; no partial trajectory published as a complete run."; }
            catch(Exception ex) when(InputError(ex)) { _status.Text="Connected fixture refused: "+ex.Message; }
            finally { _worker=null;cancellation.Dispose();_form.IsEnabled=true; }
        }
        private void Preview()
        {
            if(_reviewed==null) return;
            double x=0,led=0;
            bool operated=false,opened=false;
            string text="Reviewed rest/unpowered package preview only; no operating state has been accepted.";
            if(_run!=null&&_samples.SelectedItem!=null)
            {
                text=CoupledRunStatistics.DescribeSample(_samples.SelectedItem);
                if(_samples.SelectedItem is ElectromechanicalRelaySample relay) { x=relay.PositionMetres;operated=relay.NormallyOpenClosed; }
                if(_samples.SelectedItem is OptocouplerChargeSample opto) led=opto.LedAmps;
                if(_samples.SelectedItem is ProtectiveFuseSample fuse) opened=fuse.Opened;
            }
            var package=_reviewed.Package;
            if(_reviewed.RelayContacts!=null||_reviewed.Dielectrics!=null)
            {
                var links=package.Pins.Select(pin=>new KeyValuePair<string,string>(pin.Id,"unbound"));
                var construction=new AssemblyComponent("reviewed-construction",null,null,.1,.01,.01,.01,null,_reviewed,AssemblyDrive.Constant(0),AssemblyDrive.Constant(298.15),new AssemblyPose(0,0,0,0),links);
                _viewport.SetAssembly(PhysicalAssemblyVisual.Body(construction,null,null,_cutaway.IsChecked==true),package.MaximumSpan+.004,"Complete retained extension/package geometry and explicit INITIAL states only. The older standalone fixture cannot solve these additional coupled states; use the common physical assembly for actual operating evidence.");
                _accepted.Text="Initial construction only; no standalone accepted pressure/contact/thermal or dielectric trajectory is substituted.";
                return;
            }
            _viewport.SetAssembly(IsolatedFamilyVisual.Create(package,_reviewed.Relay,x,operated,led,opened,_cutaway.IsChecked==true),package.MaximumSpan+.004,
                "Same independent package record and explicit lead coordinates as the review/import. Representative internal winding turns and die geometry are not manufacturer CAD. Relay armature translation uses actual accepted SI travel; contact transfer is the computed hysteretic state. Optocoupler emitter color is an artistic current indicator, not photometry; the optical barrier has no conductive bridge. Tab electrical connection is not qualified. These fixtures are not general-project placement parts.");
            _accepted.Text=text;
        }
        private void Load()
        {
            if(_worker!=null) return;
            var dialog=new Microsoft.Win32.OpenFileDialog {Filter="Connected experiment JSON (*.json)|*.json"};
            if(dialog.ShowDialog(this)!=true) return;
            Guard(()=> {
                if(new FileInfo(dialog.FileName).Length>524288) throw new ArgumentException("Bounded experiment file size exceeded.");
                Install(CoupledFamilyJson.Read(File.ReadAllText(dialog.FileName)));
            });
        }
        private void Export(string name,Func<string> content)
        {
            Guard(()=> {
                string text=content();
                var dialog=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter=name.EndsWith("json")?"JSON (*.json)|*.json":name.EndsWith("csv")?"CSV (*.csv)|*.csv":"Text (*.txt)|*.txt"};
                if(dialog.ShowDialog(this)==true) ExpandedComponentCatalogStorage.WriteAtomic(dialog.FileName,text);
            });
        }
        private void Guard(Action action)
        {
            if(_worker!=null) return;
            try { action(); } catch(Exception ex) when(InputError(ex)) { _status.Text="Connected experiment action refused: "+ex.Message; }
        }
        private CoupledFamilyExperiment RequireReview() => _reviewed??throw new ArgumentException("Review the entire component/package/fixture first.");
        private CoupledFamilyResult RequireRun() => _run??throw new ArgumentException("Complete an accepted connected fixture first.");
        private double D(string key) => Number(_dimensions[key].Text);
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out var value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant SI number required.");
            return value;
        }
        private static DataGrid Inputs()
        {
            var grid=new DataGrid {AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false,MinHeight=220};
            foreach(string name in new[] {"Key","Value","Unit","Meaning","Evidence"})
                grid.Columns.Add(new DataGridTextColumn {Header=name,Binding=new System.Windows.Data.Binding(name),IsReadOnly=name!="Value",Width=name=="Meaning"||name=="Evidence"?230:120});
            return grid;
        }
        private static bool InputError(Exception ex) => ex is ArgumentException||ex is InvalidOperationException||ex is ArithmeticException||ex is IOException||ex is UnauthorizedAccessException||ex is JsonException;
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static TextBlock Note(string text) => new TextBlock {Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private static Button Button(string text) => new Button {Content=text,Margin=new Thickness(4)};
    }
}
