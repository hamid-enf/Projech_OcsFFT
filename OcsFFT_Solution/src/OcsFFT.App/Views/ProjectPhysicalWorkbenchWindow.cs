using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class ProjectPhysicalInitialRow
    {
        public string Net { get; set; }
        public bool ExplicitGround { get; set; }
        public string InitialVolts { get; set; }
    }
    internal sealed class ProjectPhysicalWorkbenchWindow : Window
    {
        private LabProject _project;
        private PhysicalAssemblyRun _dielectricRefinementPrior;
        private readonly ProjectPhysicalEditSession _session;
        private readonly ComboBox _wirePin=new ComboBox {Margin=new Thickness(4),MinWidth=180};
        private readonly TextBox _wireNet=new TextBox {Margin=new Thickness(4),Text="node.new"};
        private readonly Dictionary<string,PinId> _pinIdentity=new Dictionary<string,PinId>(StringComparer.Ordinal);
        private readonly CheckBox _nominalInfrastructure=new CheckBox {Content="Explicit nominal infrastructure analysis (retains original bounds)",Margin=new Thickness(4)};
        private readonly TextBox _step=new TextBox {Width=105,Margin=new Thickness(4)};
        private readonly TextBox _duration=new TextBox {Width=105,Margin=new Thickness(4)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {Margin=new Thickness(6),TextWrapping=TextWrapping.Wrap};
        private readonly DataGrid _initial=new DataGrid {AutoGenerateColumns=false,CanUserAddRows=false};
        private readonly ObservableCollection<ProjectPhysicalInitialRow> _initialRows=new ObservableCollection<ProjectPhysicalInitialRow>();
        private readonly DataGrid _history=new DataGrid {AutoGenerateColumns=true,IsReadOnly=true,CanUserAddRows=false,CanUserSortColumns=false,EnableRowVirtualization=true};
        private readonly DataGrid _pins=new DataGrid {AutoGenerateColumns=true,IsReadOnly=true,CanUserAddRows=false};
        private readonly ComponentAssemblyViewport _preview=new ComponentAssemblyViewport();
        private readonly ComboBox _positive=new ComboBox {Width=160,Margin=new Thickness(4)};
        private readonly ComboBox _negative=new ComboBox {Width=160,Margin=new Thickness(4)};
        private readonly TextBox _measurement=new TextBox {IsReadOnly=true,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly List<Button> _buttons=new List<Button>();
        private CancellationTokenSource _worker;
        private ProjectPhysicalCompilation _compiled;
        private ProjectPhysicalRun _run;
        private ProjectPhysicalTrace _measuredTrace;
        private readonly ProjectPhysicalTracePlot _tracePlot=new ProjectPhysicalTracePlot();
        private ProjectPhysicalComparison _comparison;
        private readonly TextBox _windowStart=new TextBox {Text="0",Margin=new Thickness(4)};
        private readonly TextBox _windowEnd=new TextBox {Text="0.001",Margin=new Thickness(4)};
        private readonly TextBox _threshold=new TextBox {Text="0",Margin=new Thickness(4)};
        private readonly ComboBox _probeComponent=new ComboBox {Margin=new Thickness(4)};
        private readonly TextBox _probeKey=new TextBox {Margin=new Thickness(4),Text="filament"};
        public LabProject ResultProject { get; private set; }
        public ProjectPhysicalRun Publication { get; private set; }
        public ProjectPhysicalWorkbenchWindow(LabProject project)
        {
            _project=ProjectPhysicalEdits.Copy(project);
            _session=new ProjectPhysicalEditSession(_project);
            Title="MAIN project · shared physical nodal/state analysis";
            Width=1320;
            Height=860;
            MinWidth=850;
            MinHeight=550;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(8)};
            Content=root;
            var transport=new StackPanel {Orientation=Orientation.Horizontal};
            Button(transport,"Review current main graph",Review);
            Button(transport,"Solve reviewed snapshot",()=>Start(false));
            Button(transport,"Same snapshot / half step",()=>Start(true));
            var cancel=new Button {Content="Cancel",Margin=new Thickness(4)};
            cancel.Click+=(s,e)=>_worker?.Cancel();
            transport.Children.Add(cancel);
            Button(transport,"Use selected endpoint on main scene",Publish);
            var scroller=new ScrollViewer {Content=transport,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
            DockPanel.SetDock(scroller,Dock.Top);
            root.Children.Add(scroller);
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var grid=new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(355)});
            root.Children.Add(grid);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Same main-graph physical scene",Content=_preview});
            tabs.Items.Add(new TabItem {Header="Compilation / limitations / receipts",Content=_report});
            tabs.Items.Add(new TabItem {Header="Actual accepted timeline",Content=_history});
            tabs.Items.Add(new TabItem {Header="Original main-net / pin values",Content=_pins});
            tabs.Items.Add(new TabItem {Header="Explicit differential measurement",Content=_measurement});
            tabs.Items.Add(new TabItem {Header="Represented probe plot",Content=_tracePlot});
            grid.Children.Add(tabs);
            var settings=new StackPanel {Margin=new Thickness(7)};
            Grid.SetColumn(settings,1);
            grid.Children.Add(new Border {Child=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},BorderThickness=new Thickness(1,0,0,0),BorderBrush=System.Windows.Media.Brushes.Gray});
            Grid.SetColumn(grid.Children[grid.Children.Count-1],1);
            settings.Children.Add(new TextBlock {Text="Retained physical analysis settings",FontWeight=FontWeights.Bold,Margin=new Thickness(4)});
            settings.Children.Add(_nominalInfrastructure);
            _nominalInfrastructure.IsChecked=_project.PhysicalSettings.UseNominalInfrastructure;
            Field(settings,"Maximum accepted step (s)",_step);
            Field(settings,"Duration (s)",_duration);
            _step.Text=N(_project.PhysicalSettings.Step);
            _duration.Text=N(_project.PhysicalSettings.Duration);
            settings.Children.Add(new TextBlock {Text="Initial conditions on actual MAIN net IDs. They are not a solved operating point. Reference net remains exactly zero.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            _initial.Columns.Add(new DataGridTextColumn {Header="Main net",Binding=new System.Windows.Data.Binding("Net"),IsReadOnly=true,Width=new DataGridLength(1,DataGridLengthUnitType.Star)});
            _initial.Columns.Add(new DataGridCheckBoxColumn {Header="0 V",Binding=new System.Windows.Data.Binding("ExplicitGround"),IsReadOnly=true,Width=45});
            _initial.Columns.Add(new DataGridTextColumn {Header="Initial V",Binding=new System.Windows.Data.Binding("InitialVolts"),Width=85});
            foreach(var net in _project.Graph.Nets.OrderBy(n=>n.Id.Value,StringComparer.Ordinal))
                _initialRows.Add(new ProjectPhysicalInitialRow {Net=net.Id.Value,ExplicitGround=net.IsGround,InitialVolts=N(_project.PhysicalSettings.Initial(net.Id))});
            _initial.ItemsSource=_initialRows;
            _initial.Height=205;
            settings.Children.Add(_initial);
            Button(settings,"Retain settings in the main document",RetainSettings);
            Button(settings,"Inspect actual switched power stage…",()=>new PowerStageInspectorWindow(RequireRun().Run,_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(settings,"Inspect actual autonomous pump / charge transfer…",()=>new ChargePumpInspectorWindow(RequireRun().Run,_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(settings,"Inspect actual motor / shaft / regeneration…",()=>new BrushMotorInspectorWindow(RequireRun().Run,_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(settings,"Inspect actual functional circuit signals / feedback…",()=>new FunctionalCircuitInspectorWindow(RequireRun().Run) {Owner=this}.ShowDialog());
            Button(settings,"Inspect actual general IC pins / events / heat…",()=>new PhysicalGeneralIcWindow(RequireRun().Run,_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(settings,"Inspect actual signed linear regulator…",()=>new PhysicalLinearPassWindow(RequireRun().Run) {Owner=this}.ShowDialog());
            Button(settings,"Power / general IC evidence library…",()=>new IntegratedCircuitLibraryWindow {Owner=this}.ShowDialog());
            settings.Children.Add(new TextBlock {Text="Staged MAIN graph wiring (explicit node ID)",Margin=new Thickness(4)});
            foreach(var component in _project.Graph.Components)
                foreach(var pin in component.Pins)
                {
                    var id=PinId.Of(component.Id,pin.Name);
                    _pinIdentity.Add(id.ToString(),id);
                }
            _wirePin.ItemsSource=_pinIdentity.Keys.ToArray();
            _wirePin.SelectedIndex=0;
            settings.Children.Add(_wirePin);
            settings.Children.Add(_wireNet);
            Button(settings,"Connect selected real pin to node",()=>Stage("Wire actual main pin",p=>ProjectPhysicalEdits.Connect(p,SelectedPin(),new NetId(_wireNet.Text.Trim()),true)));
            Button(settings,"Disconnect selected real pin",()=>Stage("Disconnect actual main pin",p=>ProjectPhysicalEdits.Disconnect(p,SelectedPin())));
            Button(settings,"Undo staged main edit",()=>Restore(_session.Undo()));
            Button(settings,"Redo staged main edit",()=>Restore(_session.Redo()));
            Button(settings,"Operate actual retained physical part…",()=> {
                var dialog=new ProjectPhysicalOperationWindow(_project) {Owner=this};
                if(dialog.ShowDialog()==true&&dialog.ResultProject!=null) Stage("Retain operating controls",p=>dialog.ResultProject);
            });
            Button(settings,"Edit explicit harness / groups…",()=> {
                var dialog=new ProjectPhysicalHarnessWindow(_project) {Owner=this};
                if(dialog.ShowDialog()==true&&dialog.ResultProject!=null) Stage("Retain explicit main harness",p=>dialog.ResultProject);
            });
            Button(settings,"Review actual main-net topology",()=>_report.Text=ProjectPhysicalTopology.Inspect(_project).Describe());
            Button(settings,"Export same-document refinement…",()=>Save("main-refinement.csv",()=> (_comparison??throw new InvalidOperationException("Run the same snapshot at half step first.")).Csv()));
            Button(settings,"Review all-terminal KCL / work",()=>_report.Text=ProjectPhysicalConservation.Analyze(RequireRun()).Describe());
            Button(settings,"Export interval KCL / work…",()=>Save("main-physical-conservation.csv",()=>ProjectPhysicalConservation.Analyze(RequireRun()).IntervalsCsv()));
            Button(settings,"Export actual component terminal work…",()=>Save("main-component-work.csv",()=>ProjectPhysicalConservation.Analyze(RequireRun()).ComponentsCsv()));
            Button(settings,"Review physical body / actuator envelopes",()=>_report.Text=ProjectPhysicalEnvelope.Inspect(_project));
            Button(settings,"Review explicit nonlinear / thermal initial states",()=>_report.Text=AssemblyInfrastructureInitialization.Describe(RequireCompilation().RequireAssembly()));
            Button(settings,"Export explicit initial storage…",()=>Save("main-initial-infrastructure-storage.csv",()=>AssemblyInfrastructureInitialization.Csv(RequireCompilation().RequireAssembly())));
            Button(settings,"Review accepted constitutive domains",()=>_report.Text=PhysicalConstitutiveEvidence.Analyze(RequireRun()).Describe());
            Button(settings,"Export accepted constitutive domain witnesses…",()=>Save("main-constitutive-domains.csv",()=> {
                using var writer=new StringWriter(CultureInfo.InvariantCulture);
                PhysicalConstitutiveEvidence.Analyze(RequireRun()).WriteCsv(writer);
                return writer.ToString();
            }));

            Button(settings,"Inspect actual junction polarity / conduction…",()=>new PhysicalJunctionWindow(_project,_run) {Owner=this}.ShowDialog());
            Button(settings,"Edit actual junction charge / carrier / optical inputs…",()=> {
                var dialog=new ProjectPhysicalJunctionEditorWindow(_project) {Owner=this};
                if(dialog.ShowDialog()==true&&dialog.ResultProject!=null) Stage("Explicit independent junction physics edit",p=>dialog.ResultProject);
            });
            Button(settings,"Operate actual passive material / thermal model…",()=> {
                var panel=new ProjectPhysicalPassiveWindow(_project,_run) {Owner=this};
                if(panel.ShowDialog()==true&&panel.ResultProject!=null) Stage("Explicit retained passive model edit",p=>panel.ResultProject);
            });

            Button(settings,"Edit actual rigid board seating…",()=> {
                var dialog=new ProjectPhysicalBoardWindow(_project) {Owner=this};
                if(dialog.ShowDialog()==true&&dialog.ResultProject!=null) Stage("Actual rigid board seating",p=>dialog.ResultProject);
            });
            Button(settings,"Inspect every actual family / moving state / terminals…",()=>new PhysicalFamilyOperatingWindow(_project,RequireRun()) {Owner=this}.ShowDialog());
            Button(settings,"Edit independent instrumentation stage construction…",()=> {
                var dialog=new ProjectInstrumentationEditorWindow(_project) {Owner=this};
                if(dialog.ShowDialog()==true&&dialog.ResultProject!=null) Stage("Independent instrumentation construction edit",p=>dialog.ResultProject);
            });
            Button(settings,"Edit actual compliant relay contacts / thermal physics…",()=> {
                var dialog=new ProjectRelayContactEditorWindow(_project) {Owner=this};
                if(dialog.ShowDialog()==true&&dialog.ResultProject!=null) Stage("Independent compliant relay contact physics",p=>dialog.ResultProject);
            });
            Button(settings,"Inspect actual compliant relay contact / heat work…",()=>new PhysicalRelayContactWindow(RequireRun().Run,_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(settings,"Edit actual dielectric / absorption / thermal paths…",()=> {
                var dialog=new ProjectDielectricEditorWindow(_project) {Owner=this};
                if(dialog.ShowDialog()==true&&dialog.ResultProject!=null) Stage("Independent dielectric package physics",p=>dialog.ResultProject);
            });
            Button(settings,"Inspect actual dielectric field / thermal work…",()=>new PhysicalDielectricWindow(RequireRun().Run,_dielectricRefinementPrior) {Owner=this}.ShowDialog());
            Button(settings,"Inspect actual independent instrumentation stages…",()=>new PhysicalInstrumentationWindow(RequireRun().Run) {Owner=this}.ShowDialog());
            Button(settings,"Inspect actual coupled winding field / ports…",()=>new PhysicalMutualFieldWindow(RequireRun()) {Owner=this}.ShowDialog());
            Button(settings,"Review actual bench receipts",()=>_report.Text=ProjectPhysicalBenchReadback.Describe(RequireRun()));
            Button(settings,"Explore actual finite network receipts…",()=>new PhysicalInfrastructureReceiptWindow(_project,RequireRun()) {Owner=this}.ShowDialog());
            Button(settings,"Export actual infrastructure branches…",()=>Save("main-physical-branches.csv",()=>ProjectPhysicalBenchReadback.Csv(RequireRun())));
            Button(settings,"Export actual internal copper nodes…",()=>Save("main-physical-copper.csv",()=>ProjectPhysicalBenchReadback.NodesCsv(RequireRun())));

            settings.Children.Add(new TextBlock {Text="Differential probe (no implicit ground)",Margin=new Thickness(4)});
            _positive.ItemsSource=_project.Graph.Nets.Select(n=>n.Id.Value).ToArray();
            _negative.ItemsSource=_project.Graph.Nets.Select(n=>n.Id.Value).ToArray();
            _positive.SelectedIndex=0;
            _negative.SelectedItem=_project.Graph.Ground?.Id.Value;
            settings.Children.Add(_positive);
            settings.Children.Add(_negative);
            Button(settings,"Measure actual node difference",Measure);
            Field(settings,"Represented window start (s)",_windowStart);
            Field(settings,"Represented window end (s)",_windowEnd);
            Field(settings,"Threshold in selected probe unit",_threshold);
            Button(settings,"Plot / measure explicit probe window",()=> {
                var trace=ProjectPhysicalExposure.Window(RequireTrace(),Number(_windowStart.Text),Number(_windowEnd.Text));
                _measurement.Text=ProjectPhysicalMeasurement.Describe(trace);
                _tracePlot.SetTrace(trace);
            });
            Button(settings,"Review represented time above threshold",()=>_measurement.Text=Exposure(true).Describe());
            Button(settings,"Review represented time below threshold",()=>_measurement.Text=Exposure(false).Describe());
            Button(settings,"Export represented above-threshold intervals…",()=>Save("main-represented-exposure.csv",()=>Exposure(true).Csv()));
            _probeComponent.ItemsSource=_project.Graph.Components.Where(c=>c.Definition.Value!="reference.voltage").Select(c=>c.Id.Value).ToArray();
            _probeComponent.SelectedIndex=0;
            settings.Children.Add(_probeComponent);
            settings.Children.Add(_probeKey);
            Button(settings,"Measure into selected actual pin",()=>MeasureProbe(ProjectPhysicalProbe.Current("Main pin current",SelectedPin())));
            Button(settings,"Measure selected component terminal power",()=>MeasureProbe(ProjectPhysicalProbe.Power("Main component absorbed terminal power",ProbeComponent())));
            Button(settings,"Measure exact retained state key",()=>MeasureProbe(ProjectPhysicalProbe.State("Main retained state",ProbeComponent(),_probeKey.Text.Trim())));
            Button(settings,"Measure exact observation key",()=>MeasureProbe(ProjectPhysicalProbe.State("Main accepted observation",ProbeComponent(),_probeKey.Text.Trim(),true)));
            Button(settings,"List available state / observation keys",()=> {
                var run=RequireRun();
                var id=ProbeComponent();
                _measurement.Text="States:\n"+string.Join("\n",ProjectPhysicalProbe.AvailableInternalKeys(run,id,false))+"\nAccepted observations:\n"+string.Join("\n",ProjectPhysicalProbe.AvailableInternalKeys(run,id,true));
            });
            Button(settings,"Export selected represented probe…",()=>Save("main-physical-probe.csv",()=>ProjectPhysicalMeasurement.Csv(_measuredTrace??throw new InvalidOperationException("Extract a matching probe first."))));
            Button(settings,"Export reproducible MAIN review package…",()=> {
                byte[] archive=ProjectPhysicalPackage.Write(_project);
                var dialog=new Microsoft.Win32.SaveFileDialog {FileName="main-physical-review.zip",Filter="Physical review package (*.zip)|*.zip"};
                if(dialog.ShowDialog(this)==true) File.WriteAllBytes(dialog.FileName,archive);
            });
            Button(settings,"Export MAIN node / pin CSV…",()=>Save("main-physical-history.csv",()=>RequireRun().Csv()));
            Button(settings,"Export complete internal-state CSV…",()=>Save("main-physical-internals.csv",()=>RequireRun().Run.Csv()));
            Button(settings,"Export all model / package evidence…",()=>Save("main-physical-evidence.csv",()=>AssemblyConstructionLedger.Csv(RequireCompilation().RequireAssembly())));
            Button(settings,"Export analog interval work…",()=>Save("main-physical-work.csv",()=>AssemblyAnalogReceipts.Csv(RequireRun().Run)));
            _history.SelectionChanged+=(s,e)=>Guard(SelectSample);
            Closing+=(s,e)=> {
                if(_worker==null) return;
                e.Cancel=true;
                _worker.Cancel();
                _status.Text="Cancellation requested. Close after the shared solve has stopped.";
            };
            Review();
        }
        private static void Field(Panel parent,string label,TextBox field)
        {
            var row=new StackPanel {Orientation=Orientation.Horizontal};
            row.Children.Add(new TextBlock {Text=label,VerticalAlignment=VerticalAlignment.Center,Width=205,TextWrapping=TextWrapping.Wrap});
            row.Children.Add(field);
            parent.Children.Add(row);
        }
        private void RetainSettings()
        {
            _initial.CommitEdit(DataGridEditingUnit.Cell,true);
            _initial.CommitEdit(DataGridEditingUnit.Row,true);
            var initial=_initialRows.Select(r=>new KeyValuePair<string,double>(r.Net,Number(r.InitialVolts)));
            var settings=new ProjectPhysicalSettings(Number(_step.Text),Number(_duration.Text),initial,_nominalInfrastructure.IsChecked==true);
            _session.Apply("Retain physical timing/initial conditions",p=>ProjectPhysicalEdits.SetSettings(p,settings));
            _project=_session.Snapshot();
            ResultProject=ProjectPhysicalEdits.Copy(_project);
            _run=null;
            _dielectricRefinementPrior=null;
            _measuredTrace=null;
            _tracePlot.Clear();
            _comparison=null;
            Publication=null;
            _history.ItemsSource=null;
            _pins.ItemsSource=null;
            Review();
            _status.Text="Settings retained in the staged main document. Prior accepted trajectory/publication invalidated. Close this window to adopt the staged settings.";
        }
        private PinId SelectedPin()
        {
            if(_wirePin.SelectedItem is not string name||!_pinIdentity.TryGetValue(name,out var pin)) throw new ArgumentException("Select an actual main-graph pin.");
            return pin;
        }
        private void Stage(string label,Func<LabProject,LabProject> edit)
        {
            _session.Apply(label,edit);
            Restore(_session.Snapshot());
        }
        private void Restore(LabProject project)
        {
            _project=project;
            ResultProject=ProjectPhysicalEdits.Copy(project);
            _run=null;
            _dielectricRefinementPrior=null;
            _measuredTrace=null;
            _tracePlot.Clear();
            _comparison=null;
            Publication=null;
            _history.ItemsSource=null;
            _pins.ItemsSource=null;
            _step.Text=N(project.PhysicalSettings.Step);
            _duration.Text=N(project.PhysicalSettings.Duration);
            _nominalInfrastructure.IsChecked=project.PhysicalSettings.UseNominalInfrastructure;
            RefreshActualSelectors();
            _initialRows.Clear();
            foreach(var net in project.Graph.Nets.OrderBy(n=>n.Id.Value,StringComparer.Ordinal))
                _initialRows.Add(new ProjectPhysicalInitialRow {Net=net.Id.Value,ExplicitGround=net.IsGround,InitialVolts=N(project.PhysicalSettings.Initial(net.Id))});
            Review();
            _status.Text="Staged main-graph edit retained; prior run invalidated. Undo/redo restores the complete graph, laws, pins and settings atomically. Close to adopt the staged main document.";
        }
        private void RefreshActualSelectors()
        {
            var selectedPin=_wirePin.SelectedItem;
            var selectedComponent=_probeComponent.SelectedItem;
            var selectedPositive=_positive.SelectedItem;
            var selectedNegative=_negative.SelectedItem;
            _pinIdentity.Clear();
            foreach(var component in _project.Graph.Components)
                foreach(var terminal in component.Pins)
                {
                    var pin=PinId.Of(component.Id,terminal.Name);
                    _pinIdentity.Add(pin.ToString(),pin);
                }
            _wirePin.ItemsSource=_pinIdentity.Keys.ToArray();
            _wirePin.SelectedItem=selectedPin;
            if(_wirePin.SelectedIndex<0) _wirePin.SelectedIndex=0;
            _probeComponent.ItemsSource=_project.Graph.Components.Where(c=>c.Definition.Value!="reference.voltage").Select(c=>c.Id.Value).ToArray();
            _probeComponent.SelectedItem=selectedComponent;
            if(_probeComponent.SelectedIndex<0) _probeComponent.SelectedIndex=0;
            var nets=_project.Graph.Nets.Select(n=>n.Id.Value).ToArray();
            _positive.ItemsSource=nets;
            _negative.ItemsSource=nets;
            _positive.SelectedItem=selectedPositive;
            _negative.SelectedItem=selectedNegative;
            if(_positive.SelectedIndex<0) _positive.SelectedIndex=0;
            if(_negative.SelectedIndex<0) _negative.SelectedItem=_project.Graph.Ground?.Id.Value;
        }
        private void Review()
        {
            _compiled=ProjectPhysicalCompiler.Compile(_project);
            _report.Text=_compiled.Describe();
            if(_compiled.Ok)
            {
                var doc=_compiled.Assembly;
                _preview.SetAssembly(ProjectPhysicalBoardPreview.Create(_project),ProjectPhysicalBoardPreview.Span(_project),"Compilation of the same main CircuitGraph, not a copied fixture. Wires depict actual explicit main-net identities; crossings do not connect.");
                _status.Text="Complete main graph reviewed. No device is omitted. Initial node potentials are prescribed, not a converged DC state.";
            }
            else
            {
                _preview.Clear("Main graph refused as a whole. Existing main-scene geometry and document remain intact; read the named model/equipment limitations.");
                _status.Text="Compilation refused; no partial network was run. Review every named unsupported construction, missing terminal or attached instrument.";
            }
        }
        private async void Start(bool refine)
        {
            if(_worker!=null) return;
            try
            {
                if(!refine) RetainSettings();
                var prior=refine?RequireRun():null;
                var project=ProjectPhysicalEdits.Copy(_project);
                _worker=new CancellationTokenSource();
                var token=_worker.Token;
                Busy(true);
                _status.Text="Solving immutable main-graph snapshot; all physical terminal equations share one nodal/state vector…";
                var run=await Task.Run(()=>ProjectPhysicalRun.Solve(project,token,prior==null?null:prior.Run.MaximumStep*.5),token);
                _run=run;
                _dielectricRefinementPrior=prior?.Run;
                _measuredTrace=null;
                _tracePlot.Clear();
                _comparison=null;
                Publication=null;
                _comparison=prior==null?null:new ProjectPhysicalComparison(prior,run);
                _report.Text=(_comparison?.Describe()??"")+"\n"+run.Describe();
                _history.ItemsSource=run.Run.Samples.Select((s,i)=>new {Index=i,TimeSeconds=s.Seconds,HasInterval=s.HasIntervalReceipt,NewtonIterations=s.NewtonIterations,ScaledResidual=s.ResidualNorm}).ToArray();
                _history.SelectedIndex=run.Samples.Count-1;
                _status.Text="Accepted endpoint history retained for this exact main-project snapshot. This is not manufacturer or continuous-time peak qualification.";
            }
            catch(OperationCanceledException) { _status.Text="Main physical solve cancelled; no partial run published."; }
            catch(Exception ex) { _status.Text="Main physical solve refused: "+ex.Message; }
            finally
            {
                _worker?.Dispose();
                _worker=null;
                Busy(false);
            }
        }
        private void SelectSample()
        {
            if(_run==null||_history.SelectedIndex<0) return;
            int index=_history.SelectedIndex;
            var sample=_run.Samples[index];
            var raw=_run.Run.Samples[index];
            var rows=new List<object>();
            foreach(var pair in sample.NodeVolts) rows.Add(new {Identity=pair.Key.Value,Kind="actual main net",Value=pair.Value,Unit="V"});
            foreach(var pair in sample.TerminalCurrents) rows.Add(new {Identity=pair.Key.ToString(),Kind=pair.Key.Owner==ProjectPhysicalInfrastructure.Owner?"derived infrastructure interface":"into actual main pin",Value=pair.Value,Unit="A"});
            _pins.ItemsSource=rows;
            var doc=_run.Run.Document;
            _preview.SetAssembly(ProjectPhysicalBoardPreview.Create(_project,_run,index),ProjectPhysicalBoardPreview.Span(_project),"Actual accepted endpoint. Dynamic graphics use this sample; prescribed contact geometry can show the next state while interval currents describe the preceding step.");
        }
        private void Publish()
        {
            var run=RequireRun();
            if(!run.Matches(_project)) throw new InvalidOperationException("Accepted run does not match the staged main document.");
            Publication=run;
            ResultProject=ProjectPhysicalEdits.Copy(_project);
            DialogResult=true;
        }
        public int SelectedPublicationIndex => Math.Max(0,_history.SelectedIndex);
        private void Measure()
        {
            var run=RequireRun();
            if(_positive.SelectedItem is not string plus||_negative.SelectedItem is not string minus) throw new ArgumentException("Choose two actual main-net identities.");
            MeasureProbe(ProjectPhysicalProbe.Voltage(plus+" minus "+minus,new NetId(plus),new NetId(minus)));
        }
        private ComponentInstanceId ProbeComponent()
        {
            if(_probeComponent.SelectedItem is not string id) throw new ArgumentException("Choose an actual main component.");
            return new ComponentInstanceId(id);
        }
        private void MeasureProbe(ProjectPhysicalProbe probe)
        {
            var run=RequireRun();
            _measuredTrace=probe.Extract(run);
            _measurement.Text=probe.Describe(run);
            _tracePlot.SetTrace(_measuredTrace);
        }
        private ProjectPhysicalTrace RequireTrace()
        {
            RequireRun();
            return _measuredTrace??throw new InvalidOperationException("Extract an actual matching main probe first.");
        }
        private ProjectPhysicalExposure Exposure(bool above)
        {
            return ProjectPhysicalExposure.Analyze(RequireTrace(),Number(_threshold.Text),above,Number(_windowStart.Text),Number(_windowEnd.Text));
        }
        private ProjectPhysicalRun RequireRun() => _run??throw new InvalidOperationException("No matching complete main-project accepted run.");
        private ProjectPhysicalCompilation RequireCompilation() => _compiled??throw new InvalidOperationException("Review the complete main graph first.");
        private void Busy(bool busy)
        {
            foreach(var b in _buttons) b.IsEnabled=!busy;
            _initial.IsEnabled=!busy;
            _step.IsEnabled=!busy;
            _duration.IsEnabled=!busy;
            _nominalInfrastructure.IsEnabled=!busy;
        }
        private void Button(Panel panel,string title,Action action)
        {
            var b=new Button {Content=title,Margin=new Thickness(4),Padding=new Thickness(5,3,5,3)};
            b.Click+=(s,e)=>Guard(action);
            _buttons.Add(b);
            panel.Children.Add(b);
        }
        private void Save(string name,Func<string> content)
        {
            string text=content();
            var dialog=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter="CSV (*.csv)|*.csv"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,text);
        }
        private void Guard(Action action)
        {
            try { action(); }
            catch(Exception ex) { _status.Text="Refused: "+ex.Message; }
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture SI number required.");
            return value;
        }
    }
}
