using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class ProjectPhysicalPassiveWindow : Window
    {
        private LabProject _project;
        private readonly ProjectPhysicalEditSession _session;
        private readonly ProjectPhysicalRun _originalRun;
        private readonly ComboBox _component=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _input=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _branch=new ComboBox {Margin=new Thickness(4)};
        private readonly ComboBox _ordinate=new ComboBox {Margin=new Thickness(4),ItemsSource=new[] {"storage","differential","energy","headroom"},SelectedIndex=0};
        private readonly TextBox _value=Field("0");
        private readonly TextBox _evidence=Field("Explicit user-defined educational modeling assumption; not manufacturer data");
        private readonly TextBox _frequency=Field("1000");
        private readonly TextBox _sweepEnd=Field("100000");
        private PhysicalPassiveIncrementalSweep _incrementalSweep;
        private CancellationTokenSource _sweepWorker;
        private bool _closed;
        private readonly CheckBox _thermalFeedback=new CheckBox {Content="Include retained electrothermal tangent feedback",Margin=new Thickness(4)};
        private readonly TextBox _minimum=Field("0");
        private readonly TextBox _maximum=Field("1");
        private readonly CheckBox _cutaway=new CheckBox {Content="Retained construction cutaway",IsChecked=true,Margin=new Thickness(4)};
        private readonly Slider _sample=new Slider {Minimum=0,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(5)};
        private readonly TextBox _report=Report();
        private readonly TextBox _inputs=Report();
        private readonly PhysicalConstitutivePlot _plot=new PhysicalConstitutivePlot();
        private readonly ComponentAssemblyViewport _preview=new ComponentAssemblyViewport();
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6)};
        private PhysicalConstitutiveSweep _curve;
        private bool _refreshing;
        public LabProject ResultProject { get; private set; }
        private ComponentInstanceId Id => new ComponentInstanceId(_component.SelectedItem as string??throw new ArgumentException("Select an actual retained passive component."));
        private ProjectPhysicalRun MatchingRun => _originalRun!=null&&_originalRun.Matches(_project)?_originalRun:null;
        private AssemblyComponent CompiledPart()
        {
            var compiled=MatchingRun?.Compilation??ProjectPhysicalCompiler.Compile(_project);
            var document=compiled.RequireAssembly();
            string solver=compiled.ComponentOwners.Single(p=>p.Value==Id).Key;
            return document.Components.Single(c=>c.Id==solver);
        }
        public ProjectPhysicalPassiveWindow(LabProject project,ProjectPhysicalRun run=null)
        {
            _project=ProjectPhysicalEdits.Copy(project);
            _session=new ProjectPhysicalEditSession(_project);
            _originalRun=run!=null&&run.Matches(project)?run:null;
            Title="Actual retained passive / material law / thermal operation";
            Width=1280;
            Height=850;
            MinWidth=880;
            MinHeight=560;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(8)};
            Content=root;
            var transport=new StackPanel {Orientation=Orientation.Horizontal};
            AddButton(transport,"Undo staged edit",()=>Restore(_session.Undo()));
            AddButton(transport,"Redo staged edit",()=>Restore(_session.Redo()));
            AddButton(transport,"Adopt complete staged document",()=> {ResultProject=_session.Snapshot();DialogResult=true;});
            var top=new ScrollViewer {Content=transport,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
            DockPanel.SetDock(top,Dock.Top);
            root.Children.Add(top);
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var grid=new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(365)});
            root.Children.Add(grid);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual construction",Content=_preview});
            tabs.Items.Add(new TabItem {Header="Accepted operation / thermal work",Content=_report});
            tabs.Items.Add(new TabItem {Header="Independent material inputs",Content=_inputs});
            tabs.Items.Add(new TabItem {Header="Retained analytic material curve",Content=_plot});
            grid.Children.Add(tabs);
            var settings=new StackPanel {Margin=new Thickness(6)};
            var scroll=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            Grid.SetColumn(scroll,1);
            grid.Children.Add(scroll);
            Heading(settings,"Actual authoritative main component");
            settings.Children.Add(_component);
            settings.Children.Add(_cutaway);
            settings.Children.Add(_sample);
            _sample.Maximum=Math.Max(0,(_originalRun?.Samples.Count??1)-1);
            _sample.ValueChanged+=(s,e)=>Guard(Preview);
            _cutaway.Checked+=(s,e)=>Guard(Preview);
            _cutaway.Unchecked+=(s,e)=>Guard(Preview);
            _component.SelectionChanged+=(s,e)=>Guard(SelectComponent);
            AddButton(settings,"Review exact accepted endpoint",OperatingPoint);
            AddButton(settings,"Review thermal work identity",()=>_report.Text=PhysicalPassiveOperatingPoint.ThermalSummary(RequireRun(),Id));
            AddButton(settings,"Export actual thermal intervals…",()=>Export("main-passive-thermal.csv",writer=>PhysicalPassiveOperatingPoint.WriteThermalHistory(RequireRun(),Id,writer)));
            AddButton(settings,"Export original attributed material inputs…",()=>Export("main-passive-inputs.csv",writer=>writer.Write(ProjectPhysicalPassiveInputs.Csv(_project,Id))));
            Heading(settings,"Frozen-bias local incremental network / Hz");
            settings.Children.Add(_frequency);
            settings.Children.Add(_thermalFeedback);
            AddButton(settings,"Evaluate actual local terminal admittance",()=>_report.Text=Incremental().Describe());
            settings.Children.Add(new TextBlock {Text="Logarithmic sweep end / Hz (64 intervals):",Margin=new Thickness(4)});
            settings.Children.Add(_sweepEnd);
            AddButton(settings,"Evaluate same-bias local derivative sweep",EvaluateSweep);
            AddButton(settings,"Cancel local derivative sweep",()=>_sweepWorker?.Cancel());
            AddButton(settings,"Export exact local derivative sweep…",()=>Export("main-passive-local-sweep.csv",writer=>writer.Write((_incrementalSweep??throw new ArgumentException("Evaluate a current same-bias sweep first.")).Csv())));

            AddButton(settings,"Export actual incremental branch phasors…",()=>Export("main-passive-incremental.csv",writer=>writer.Write(Incremental().Csv())));
            Heading(settings,"Atomic explicit coefficient edit (SI)");
            settings.Children.Add(_input);
            settings.Children.Add(_value);
            settings.Children.Add(_evidence);
            _input.SelectionChanged+=(s,e)=>Guard(SelectInput);
            AddButton(settings,"Stage exact selected coefficient",EditCoefficient);
            settings.Children.Add(new TextBlock {Text="Changed values become USER DEFINED; original manufacturer evidence is not copied onto altered numbers. Geometry-owned consistency is enforced. Editing never writes a transient state into initial conditions or silently substitutes typical values.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            Heading(settings,"Actual compiled nonlinear / thermal branch");
            settings.Children.Add(_branch);
            _branch.SelectionChanged+=(s,e)=>Guard(SelectBranch);
            settings.Children.Add(_minimum);
            settings.Children.Add(_maximum);
            settings.Children.Add(_ordinate);
            _ordinate.SelectionChanged+=(s,e)=>Guard(()=> {if(_curve!=null) _plot.Set(_curve,(string)_ordinate.SelectedItem);});
            AddButton(settings,"Sample actual analytic law in domain",Curve);
            AddButton(settings,"Export actual sampled material curve…",()=>Export("retained-material-curve.csv",writer=>writer.Write((_curve??throw new ArgumentException("Sample a current actual law first.")).Csv())));
            _plot.CursorReadout=text=>_status.Text=text;
            settings.Children.Add(new TextBlock {Text="Curve sections are material laws, not a circuit transient or a solved equilibrium. Heat color maps an actual retained temperature for inspection; it does not simulate visible radiation. Cutaway removal never removes electrical material. Frequency-qualified or uncertain inputs remain honestly refused for unrestricted shared transient analysis.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            var ids=_project.Graph.Components.Where(c=>_project.Values.TryGet(c.Id,out var value)&&value.Passive!=null).Select(c=>c.Id.Value).ToArray();
            _component.ItemsSource=ids;
            if(ids.Length==0) throw new ArgumentException("No actual retained passive construction in this main document.");
            _component.SelectedIndex=0;
            Closed+=(s,e)=> {_closed=true;_sweepWorker?.Cancel();};
        }
        private ProjectPhysicalRun RequireRun()
        {
            return MatchingRun??throw new ArgumentException("No matching accepted main history. Adopt staged edits, solve the actual main document, then reopen this panel. Old states are never reused after a model edit.");
        }
        private void SelectComponent()
        {
            if(_component.SelectedItem==null) return;
            _curve=null;
            _incrementalSweep=null;
            _sweepWorker?.Cancel();
            _inputs.Text=ProjectPhysicalPassiveInputs.Describe(_project,Id);
            _input.ItemsSource=ProjectPhysicalPassiveEdits.Editable(_project,Id).Select(i=>i.Inventory+"/"+i.Name).ToArray();
            _input.SelectedIndex=0;
            RefreshBranches();
            Preview();
        }
        private void RefreshBranches()
        {
            try
            {
                var part=CompiledPart();
                _branch.ItemsSource=part.Infrastructure?.Branches.Where(b=>b.StorageLaw!=null||b.ThermalLaw!=null).Select(b=>b.Id).ToArray()??Array.Empty<string>();
                _branch.SelectedIndex=_branch.Items.Count>0?0:-1;
            }
            catch(ArgumentException ex)
            {
                _branch.ItemsSource=Array.Empty<string>();
                _report.Text="Whole main compilation refused, not partially simulated: "+ex.Message;
            }
        }
        private void SelectInput()
        {
            if(_input.SelectedItem is not string key) return;
            var split=key.Split('/');
            var input=ProjectPhysicalPassiveEdits.Editable(_project,Id).Single(i=>i.Inventory==split[0]&&i.Name==split[1]);
            _value.Text=N(input.Value);
        }
        private void EditCoefficient()
        {
            if(_input.SelectedItem is not string key) throw new ArgumentException("Choose an exact actual coefficient identity.");
            var split=key.Split('/');
            var id=Id;
            _session.Apply("Explicit passive input "+key,p=>ProjectPhysicalPassiveEdits.Coefficient(p,id,split[0],split[1],Number(_value.Text),_evidence.Text.Trim()));
            Restore(_session.Snapshot());
        }
        private void Restore(LabProject project)
        {
            _project=project;
            _curve=null;
            SelectComponent();
            _status.Text="Complete staged main document restored. Accepted history is available only if its exact fingerprint still matches; adopt explicitly to keep edits.";
        }
        private void Preview()
        {
            if(_refreshing||_component.SelectedItem==null) return;
            _incrementalSweep=null;
            _sweepWorker?.Cancel();
            _refreshing=true;
            try
            {
                if(!_project.Values.TryGet(Id,out var value)) throw new ArgumentException("Missing actual passive values.");
                var template=PartLibrary.Resolve(_project.Graph.Component(Id),_project.Values)??throw new ArgumentException("Missing independent physical package.");
                double? kelvin=null;
                if(MatchingRun!=null)
                {
                    try { kelvin=PhysicalPassiveOperatingPoint.At(_project,MatchingRun,Id,(int)_sample.Value).MaximumKelvin; }
                    catch(ArgumentException) { }
                }
                var model=RetainedPassiveConstructionVisual.Create(value,template.Footprint,_cutaway.IsChecked==true,kelvin);
                double span=Math.Max(template.Footprint.PinPitchM,Math.Max(template.Footprint.BodyLengthM,Math.Max(template.Footprint.BodyWidthM,template.Footprint.BodyHeightM)))*1.6;
                _preview.SetAssembly(model,span,"Actual retained declared construction; independent material geometry, not inferred from nominal C/L. Open surfaces are inspection cutaways. Microscopic enhancement and core mean paths are model assumptions, not manufacturer CAD.");
                if(MatchingRun!=null) OperatingPoint();
            }
            finally { _refreshing=false; }
        }
        private void OperatingPoint()
        {
            _report.Text=PhysicalPassiveOperatingPoint.At(_project,RequireRun(),Id,(int)_sample.Value).Describe();
        }
        private InfrastructureBranch SelectedBranch()
        {
            if(_branch.SelectedItem is not string id) throw new ArgumentException("Choose an actual compiled nonlinear/thermal branch. A refused whole network has no partial branch solve.");
            return CompiledPart().Infrastructure.Branches.Single(b=>b.Id==id);
        }
        private void SelectBranch()
        {
            if(_branch.SelectedItem==null) return;
            var branch=SelectedBranch();
            if(branch.StorageLaw!=null)
            {
                _minimum.Text=N(-branch.StorageLaw.MaximumState.Selected);
                _maximum.Text=N(branch.StorageLaw.MaximumState.Selected);
            }
            else
            {
                _minimum.Text=N(branch.ThermalLaw.InitialKelvin);
                _maximum.Text=N(branch.ThermalLaw.CeilingKelvin);
            }
            _curve=null;
        }
        private void Curve()
        {
            var branch=SelectedBranch();
            _curve=branch.StorageLaw!=null?PhysicalConstitutiveSweep.Storage(branch,Number(_minimum.Text),Number(_maximum.Text)):PhysicalConstitutiveSweep.Thermal(branch,Number(_minimum.Text),Number(_maximum.Text));
            _plot.Set(_curve,(string)_ordinate.SelectedItem);
            _report.Text=_curve.Describe();
        }
        private async void EvaluateSweep()
        {
            if(_sweepWorker!=null)
            {
                _status.Text="A local derivative sweep is still active; cancel it or wait. No duplicate worker was started.";
                return;
            }
            CancellationTokenSource worker=null;
            try
            {
                var run=RequireRun();
                var owner=Id;
                int index=(int)_sample.Value;
                double first=Number(_frequency.Text),last=Number(_sweepEnd.Text);
                bool thermal=_thermalFeedback.IsChecked==true;
                string fingerprint=run.DocumentFingerprint;
                worker=new CancellationTokenSource();
                _sweepWorker=worker;
                _incrementalSweep=null;
                _status.Text="Evaluating actual same-bias constitutive derivatives on a bounded background worker; main geometry and accepted history are unchanged.";
                var result=await Task.Run(()=>PhysicalPassiveIncrementalSweep.Evaluate(run,owner,index,first,last,64,thermal,worker.Token),worker.Token);
                if(_closed||worker.IsCancellationRequested) return;
                if(MatchingRun==null||MatchingRun.DocumentFingerprint!=fingerprint||Id!=owner||(int)_sample.Value!=index)
                {
                    _status.Text="Local sweep result discarded: selected component, accepted endpoint or authoritative document changed. No stale curve was published.";
                    return;
                }
                _incrementalSweep=result;
                _report.Text=result.Describe();
                _status.Text="Complete local derivative sweep retained for the exact selected accepted endpoint. It is not a new transient or full-main AC run.";
            }
            catch(OperationCanceledException)
            {
                if(!_closed) _status.Text="Local derivative sweep cancelled; partial points were not published or exported as a completed sweep.";
            }
            catch(Exception ex)
            {
                if(!_closed) _status.Text="Actual local derivative sweep refused: "+ex.Message;
            }
            finally
            {
                if(ReferenceEquals(_sweepWorker,worker)) _sweepWorker=null;
                worker?.Dispose();
            }
        }
        private PhysicalPassiveIncrementalNetwork Incremental()
        {
            return PhysicalPassiveIncrementalNetwork.At(RequireRun(),Id,(int)_sample.Value,Number(_frequency.Text),_thermalFeedback.IsChecked==true);
        }
        private void Export(string name,Action<TextWriter> write)
        {
            var file=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter="CSV (*.csv)|*.csv"};
            if(file.ShowDialog(this)!=true) return;
            string temporary=file.FileName+".passive-tmp";
            try
            {
                using(var writer=new StreamWriter(temporary,false,new System.Text.UTF8Encoding(true))) write(writer);
                File.Move(temporary,file.FileName,true);
                _status.Text="Exported actual retained physical inputs/receipts. No trial or stale history included.";
            }
            finally { if(File.Exists(temporary)) File.Delete(temporary); }
        }
        private void AddButton(Panel parent,string label,Action action)
        {
            var button=new Button {Content=label,Margin=new Thickness(4),Padding=new Thickness(5)};
            button.Click+=(s,e)=>Guard(action);
            parent.Children.Add(button);
        }
        private void Guard(Action action)
        {
            try {action();}
            catch(Exception ex) {_status.Text="Actual passive operation refused: "+ex.Message;}
        }
        private static TextBox Field(string text) => new TextBox {Text=text,Margin=new Thickness(4)};
        private static TextBox Report() => new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(4)};
        private static void Heading(Panel parent,string label) => parent.Children.Add(new TextBlock {Text=label,FontWeight=FontWeights.Bold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,12,4,4)});
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture SI coefficient required.");
            return value;
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
