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
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Parts;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class SwitchCommandEditRow
    {
        public string Id { get; set; }
        public string Seconds { get; set; }
        public string Kind { get; set; }
        public string Position { get; set; }
        public string Pole { get; set; }
        public string FieldTesla { get; set; }
        public SwitchActuationCommand Parse()
        {
            if(!Enum.TryParse<SwitchCommandKind>(Kind,false,out var kind)||kind.ToString()!=Kind) throw new ArgumentException("Explicit named command kind required.");
            return new SwitchActuationCommand(Id,Number(Seconds),kind,Integer(Position),string.IsNullOrWhiteSpace(Pole)?(int?)null:Integer(Pole),Number(FieldTesla));
        }
        private static int Integer(string text)
        {
            if(!int.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int value)) throw new ArgumentException("Invariant integer command input required.");
            return value;
        }
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant command number required.");
            return value;
        }
        public static SwitchCommandEditRow From(SwitchActuationCommand command)
        {
            return new SwitchCommandEditRow {
                Id=command.Id,Seconds=command.Seconds.ToString("G17",CultureInfo.InvariantCulture),Kind=command.Kind.ToString(),
                Position=command.Position.ToString(CultureInfo.InvariantCulture),Pole=command.Pole?.ToString(CultureInfo.InvariantCulture)??"",FieldTesla=command.FieldTesla.ToString("G17",CultureInfo.InvariantCulture)
            };
        }
    }
    internal sealed partial class SwitchWorkbenchWindow : Window
    {
        private SwitchEducationalAssembly _baseAssembly;
        private SwitchExperimentDocument _review;
        private SwitchCircuitCompilation _compilation;
        private SwitchCircuitRun _run;
        private CancellationTokenSource _cancellation;
        private readonly Dictionary<string,TextBox> _contactFields=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly Dictionary<string,TextBox> _physicalFields=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly Dictionary<string,TextBox> _experimentFields=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly ObservableCollection<SwitchCommandEditRow> _commands=new ObservableCollection<SwitchCommandEditRow>();
        private readonly ComboBox _style=Choice(Enum.GetValues<SwitchPackageStyle>());
        private readonly ComboBox _action=Choice(Enum.GetValues<ContactSwitchAction>());
        private readonly ComboBox _transfer=Choice(Enum.GetValues<ContactTransfer>());
        private readonly ComboBox _load=Choice(Enum.GetValues<SwitchExperimentLoad>());
        private readonly ComboBox _method=Choice(Enum.GetValues<IntegrationMethod>());
        private readonly TextBox _poles=new TextBox {Text="1",Width=42,Margin=new Thickness(4)};
        private readonly TextBox _positions=new TextBox {Text="2",Width=42,Margin=new Thickness(4)};
        private readonly CheckBox _normallyClosed=new CheckBox {Content="Single-throw NC",Margin=new Thickness(5),VerticalAlignment=VerticalAlignment.Center};
        private readonly TextBox _bounce=new TextBox {Text="0.1,0.25,0.45,0.7",Margin=new Thickness(4)};
        private readonly DataGrid _commandGrid=new DataGrid {AutoGenerateColumns=true,CanUserAddRows=false,CanUserDeleteRows=false,MinHeight=150};
        private readonly DataGrid _edges=ReadOnlyGrid();
        private readonly DataGrid _accepted=ReadOnlyGrid();
        private readonly DataGrid _pins=ReadOnlyGrid();
        private readonly TextBox _report=ReportBox();
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private readonly TextBlock _timeLabel=new TextBlock {Margin=new Thickness(5)};
        private readonly Slider _time=new Slider {Minimum=0,Maximum=.25,Value=0,Margin=new Thickness(5)};
        private readonly SwitchAssemblyViewport _viewport=new SwitchAssemblyViewport();
        private readonly SwitchTraceDrawing _trace=new SwitchTraceDrawing();
        private readonly Button _runButton=new Button {Content="Run connected RC/RL experiment",Margin=new Thickness(4),IsEnabled=false};
        private readonly StackPanel _editor=new StackPanel();
        private readonly WrapPanel _actions=new WrapPanel();
        public SwitchWorkbenchWindow()
        {
            Title="Switch mechanics and connected finite-contact experiment · educational, unsourced";
            Width=1400;
            Height=920;
            MinWidth=1050;
            MinHeight=680;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(10)};
            var banner=new TextBlock {
                Text="Independent switch workbench, not project placement. Physical body, topology/material inputs and actuation plan are separate. No manufacturer part number, ratings, arc, wear or safety certification. Preview time shows commanded mechanics/contact law; only an explicit run produces solved circuit evidence.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,0,5,8)
            };
            DockPanel.SetDock(banner,Dock.Top);
            root.Children.Add(banner);
            var factory=new WrapPanel();
            factory.Children.Add(_style);
            factory.Children.Add(_action);
            factory.Children.Add(_transfer);
            factory.Children.Add(new TextBlock {Text="Poles",VerticalAlignment=VerticalAlignment.Center});
            factory.Children.Add(_poles);
            factory.Children.Add(new TextBlock {Text="Positions",VerticalAlignment=VerticalAlignment.Center});
            factory.Children.Add(_positions);
            factory.Children.Add(_normallyClosed);
            var create=new Button {Content="Create explicit educational assembly",Margin=new Thickness(4)};
            factory.Children.Add(create);
            DockPanel.SetDock(factory,Dock.Top);
            root.Children.Add(factory);
            var footer=new StackPanel();
            var review=new Button {Content="Review inputs / topology / event plan",Margin=new Thickness(4)};
            var cancel=new Button {Content="Cancel running experiment",Margin=new Thickness(4)};
            var loadDocument=new Button {Content="Load switch JSON…",Margin=new Thickness(4)};
            var exportDocument=new Button {Content="Export reviewed switch JSON…",Margin=new Thickness(4)};
            var exportReport=new Button {Content="Export report…",Margin=new Thickness(4)};
            var exportTrace=new Button {Content="Export solved trace CSV…",Margin=new Thickness(4)};
            var exportEndpoint=new Button {Content="Export accepted contacts CSV…",Margin=new Thickness(4)};
            _actions.Children.Add(review);
            _actions.Children.Add(_runButton);
            AddAuditActions();
            _actions.Children.Add(cancel);
            _actions.Children.Add(loadDocument);
            _actions.Children.Add(exportDocument);
            _actions.Children.Add(exportReport);
            _actions.Children.Add(exportTrace);
            _actions.Children.Add(exportEndpoint);
            _actions.Children.Add(new Button {Content="Close",IsCancel=true,Margin=new Thickness(4)});
            footer.Children.Add(_actions);
            footer.Children.Add(_status);
            DockPanel.SetDock(footer,Dock.Bottom);
            root.Children.Add(footer);
            var panes=new Grid();
            panes.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(350)});
            panes.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            var scroll=new ScrollViewer {Content=_editor,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            panes.Children.Add(scroll);
            var tabs=new TabControl {Margin=new Thickness(8,0,0,0)};
            var geometry=new DockPanel();
            var clock=new StackPanel();
            clock.Children.Add(_timeLabel);
            clock.Children.Add(_time);
            DockPanel.SetDock(clock,Dock.Bottom);
            geometry.Children.Add(clock);
            geometry.Children.Add(_viewport);
            tabs.Items.Add(new TabItem {Header="Moving 3D assembly",Content=geometry});
            tabs.Items.Add(new TabItem {Header="Plan / solved evidence",Content=_report});
            tabs.Items.Add(new TabItem {Header="Contact event edges",Content=_edges});
            tabs.Items.Add(new TabItem {Header="Accepted endpoint",Content=_accepted});
            tabs.Items.Add(new TabItem {Header="Solved circuit trace",Content=_trace});
            tabs.Items.Add(new TabItem {Header="Physical pins",Content=_pins});
            Grid.SetColumn(tabs,1);
            panes.Children.Add(tabs);
            root.Children.Add(panes);
            Content=root;
            create.Click+=(s,e)=>CreateAssembly();
            review.Click+=(s,e)=>Review();
            _runButton.Click+=async (s,e)=>await RunAsync();
            cancel.Click+=(s,e)=>_cancellation?.Cancel();
            loadDocument.Click+=(s,e)=>LoadDocument();
            exportDocument.Click+=(s,e)=>Export("switch-experiment.json","JSON (*.json)|*.json",()=>RequireReview().ToJson());
            exportReport.Click+=(s,e)=>Export("switch-experiment-report.txt","Text (*.txt)|*.txt",()=>_run?.Report()??PlanReport(RequireReview()));
            exportTrace.Click+=(s,e)=>Export("switch-solved-trace.csv","CSV (*.csv)|*.csv",()=>RequireRun().SamplesCsv());
            exportEndpoint.Click+=(s,e)=>Export("switch-accepted-contacts.csv","CSV (*.csv)|*.csv",()=>SwitchAcceptedContact.Csv(RequireRun().EndpointContacts));
            _time.ValueChanged+=(s,e)=>PreviewTime();
            _load.SelectionChanged+=(s,e)=>Invalidate();
            _method.SelectionChanged+=(s,e)=>Invalidate();
            _commandGrid.CellEditEnding+=(s,e)=>Invalidate();
            Closed+=(s,e)=>_cancellation?.Cancel();
            CreateAssembly();
        }
        private void CreateAssembly()
        {
            if(_cancellation!=null) return;
            try
            {
                var style=(SwitchPackageStyle)_style.SelectedItem;
                var action=(ContactSwitchAction)_action.SelectedItem;
                if(style==SwitchPackageStyle.GlassReed) action=ContactSwitchAction.MagneticHysteresis;
                if(style==SwitchPackageStyle.DipBank) action=ContactSwitchAction.IndependentBank;
                _action.SelectedItem=action;
                var assembly=SwitchEducationalFactory.Create(style,Integer(_poles.Text),Integer(_positions.Text),_normallyClosed.IsChecked==true,action,(ContactTransfer)_transfer.SelectedItem);
                var commands=SwitchEducationalFactory.ExampleCommands(assembly.Electrical);
                var plan=new SwitchActuationPlan(assembly.Electrical,assembly.Bounce,commands);
                double duration=Math.Max(.25,plan.EndSeconds+.04);
                var settings=new SwitchExperimentSettings(SwitchExperimentLoad.ResistorCapacitor,5,1,100,1e-5,1e4,25,.0002,duration,IntegrationMethod.BackwardEuler);
                Install(new SwitchExperimentDocument(assembly,plan,settings));
            }
            catch(Exception ex) when(IsInputFailure(ex)) { _status.Text="Assembly refused: "+ex.Message; }
        }
        private void Install(SwitchExperimentDocument document)
        {
            Invalidate();
            _baseAssembly=document.Assembly;
            _contactFields.Clear();
            _physicalFields.Clear();
            _experimentFields.Clear();
            _editor.Children.Clear();
            _editor.Children.Add(new TextBlock {Text="Exact retained contact/material inputs (SI)",FontWeight=FontWeights.Bold,Margin=new Thickness(5)});
            foreach(string key in ContactSwitchModel.Keys)
                _contactFields.Add(key,Field(_editor,key+" ["+ContactSwitchModel.Unit(key)+"]",document.Assembly.Electrical[key].Typ));
            var package=document.Assembly.Physical;
            var physical=new StackPanel();
            string[] keys={"length","width","height","actuatorLength","actuatorWidth","actuatorHeight","actuatorAngle"};
            double[] values={package.Length,package.Width,package.Height,package.ActuatorLength,package.ActuatorWidth,package.ActuatorHeight,package.ActuatorAngleRadians};
            for(int i=0;i<keys.Length;i++) _physicalFields.Add(keys[i],Field(physical,keys[i]+(keys[i]=="actuatorAngle"?" [rad]":" [m]"),values[i]));
            physical.Children.Add(new TextBlock {Text="Pin coordinates are independent retained inputs. Smaller bodies must still fit them; full pin editing is available in the exported explicit JSON, not an automatic resize.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)});
            _editor.Children.Add(new Expander {Header="Independent physical body / actuator",Content=physical,Margin=new Thickness(5)});
            _editor.Children.Add(new TextBlock {Text="Normalized bounce toggle times, comma separated",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)});
            _bounce.Text=string.Join(",",document.Assembly.Bounce.NormalizedToggleTimes.Select(N));
            _bounce.TextChanged-=OnInputChanged;
            _bounce.TextChanged+=OnInputChanged;
            _editor.Children.Add(_bounce);
            _commands.Clear();
            foreach(var command in document.Plan.Commands) _commands.Add(SwitchCommandEditRow.From(command));
            _commandGrid.ItemsSource=_commands;
            _editor.Children.Add(new TextBlock {Text="Explicit ordered commands: Press / Release / Select / Reset / MagneticField",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)});
            _editor.Children.Add(_commandGrid);
            var commandButtons=new WrapPanel();
            var add=new Button {Content="Add command",Margin=new Thickness(4)};
            var remove=new Button {Content="Remove selected",Margin=new Thickness(4)};
            commandButtons.Children.Add(add);
            commandButtons.Children.Add(remove);
            add.Click+=(s,e)=> {
                _commands.Add(new SwitchCommandEditRow {Id="command-"+Guid.NewGuid().ToString("N").Substring(0,8),Seconds="0.2",Kind="Select",Position="0",Pole="",FieldTesla="0"});
                Invalidate();
            };
            remove.Click+=(s,e)=> { if(_commandGrid.SelectedItem is SwitchCommandEditRow row) _commands.Remove(row); Invalidate(); };
            _editor.Children.Add(commandButtons);
            var experiment=new StackPanel();
            _load.SelectedItem=document.Settings.Load;
            _method.SelectedItem=document.Settings.Method;
            experiment.Children.Add(_load);
            experiment.Children.Add(_method);
            var settings=document.Settings;
            string[] settingKeys={"supplyVolts","sourceResistance","loadResistance","storageValue","bleederResistance","ambientCelsius","stepSeconds","durationSeconds"};
            double[] settingValues={settings.SupplyVolts,settings.SourceResistance,settings.LoadResistance,settings.StorageValue,settings.BleederResistance,settings.AmbientCelsius,settings.StepSeconds,settings.DurationSeconds};
            for(int i=0;i<settingKeys.Length;i++) _experimentFields.Add(settingKeys[i],Field(experiment,settingKeys[i],settingValues[i]));
            experiment.Children.Add(new TextBlock {Text="RC: storageValue is farads. RL: storageValue is henries. Source and load resistance, storage bleeder and ambient are explicit. Initial storage is DC equilibrium, not automatically zero.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)});
            _editor.Children.Add(new Expander {Header="Connected characterization circuit",Content=experiment,IsExpanded=true,Margin=new Thickness(5)});
            _pins.ItemsSource=package.Pins.Select(p=>new {p.Id,AnchorX=p.BodyAnchor.X,AnchorY=p.BodyAnchor.Y,AnchorZ=p.BodyAnchor.Z,EndX=p.TerminalEnd.X,EndY=p.TerminalEnd.Y,EndZ=p.TerminalEnd.Z,p.Diameter}).ToList();
            Review();
        }
        private void OnInputChanged(object sender,TextChangedEventArgs e) => Invalidate();
        private TextBox Field(Panel parent,string label,double value)
        {
            parent.Children.Add(new TextBlock {Text=label,Margin=new Thickness(5,5,5,0)});
            var field=new TextBox {Text=N(value),Margin=new Thickness(5)};
            field.TextChanged+=OnInputChanged;
            parent.Children.Add(field);
            return field;
        }
        private void Invalidate()
        {
            _review=null;
            _compilation=null;
            _run=null;
            _runButton.IsEnabled=false;
            _accepted.ItemsSource=null;
            _edges.ItemsSource=null;
            _trace.SetRun(null);
            _report.Text="Inputs changed. Review again; old circuit evidence is no longer presented as current.";
            _status.Text="Unreviewed inputs are not applied to a run or project.";
        }
        private void Review()
        {
            if(_cancellation!=null||_baseAssembly==null) return;
            _commandGrid.CommitEdit(DataGridEditingUnit.Cell,true);
            _commandGrid.CommitEdit(DataGridEditingUnit.Row,true);
            Invalidate();
            try
            {
                var original=_baseAssembly.Electrical;
                var provenance=new Provenance(SourceKind.UserDefined,"Reviewed explicit switch workbench input; no manufacturer calibration");
                var inputs=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
                foreach(string key in ContactSwitchModel.Keys)
                    inputs.Add(key,WoundInductorModel.Replacement(original[key],Number(_contactFields[key].Text),provenance));
                var model=new ContactSwitchModel(original.Id,original.Action,original.Transfer,original.PoleCount,original.PositionCount,original.RestPosition,original.Routes,inputs);
                var old=_baseAssembly.Physical;
                var physical=new SwitchPackageModel(old.Id,old.Style,old.BodyMaterial,P("length"),P("width"),P("height"),P("actuatorLength"),P("actuatorWidth"),P("actuatorHeight"),P("actuatorAngle"),old.Pins,provenance);
                var bounce=new SwitchBouncePattern(_bounce.Text.Split(',',StringSplitOptions.RemoveEmptyEntries).Select(Number));
                var assembly=new SwitchEducationalAssembly(model,physical,bounce);
                var plan=new SwitchActuationPlan(model,bounce,_commands.Select(c=>c.Parse()));
                var settings=new SwitchExperimentSettings((SwitchExperimentLoad)_load.SelectedItem,E("supplyVolts"),E("sourceResistance"),E("loadResistance"),E("storageValue"),E("bleederResistance"),E("ambientCelsius"),E("stepSeconds"),E("durationSeconds"),(IntegrationMethod)_method.SelectedItem);
                var document=new SwitchExperimentDocument(assembly,plan,settings);
                new SwitchPlanAudit(plan,settings.DurationSeconds);
                var compilation=new SwitchCircuitCompilation(plan,settings);
                _review=document;
                _compilation=compilation;
                _edges.ItemsSource=plan.Edges;
                _report.Text=PlanReport(document);
                _time.Maximum=settings.DurationSeconds;
                _runButton.IsEnabled=true;
                PreviewTime();
                _status.Text="Explicit topology, dimensions, packing, command settling and bounded connected circuit reviewed. No circuit run yet.";
            }
            catch(Exception ex) when(IsInputFailure(ex)) { _status.Text="Review refused: "+ex.Message; }
        }
        private double P(string key) => Number(_physicalFields[key].Text);
        private double E(string key) => Number(_experimentFields[key].Text);
        private void PreviewTime()
        {
            if(_review==null) return;
            double time=_time.Value;
            var snapshot=new SwitchGeometrySnapshot(_review.Assembly.Physical,_review.Plan,time);
            _viewport.SetSnapshot(snapshot);
            _timeLabel.Text="Physical preview t="+N(time)+" s; left-sided contact state at exact event boundaries. Cutaway contact internals are illustrative, not manufacturer CAD.";
            _trace.CursorSeconds=time;
        }
        private async Task RunAsync()
        {
            if(_compilation==null||_cancellation!=null) return;
            var compilation=_compilation;
            var cancellation=new CancellationTokenSource();
            _cancellation=cancellation;
            _editor.IsEnabled=false;
            _runButton.IsEnabled=false;
            _status.Text="Solving explicit connected circuit on worker; accepted time, not UI animation, owns the trace.";
            try
            {
                var run=await Task.Run(()=>compilation.Run(cancellation.Token),cancellation.Token);
                _run=run;
                _accepted.ItemsSource=run.EndpointContacts;
                _report.Text=run.Report();
                _trace.SetRun(run);
                _status.Text="Accepted circuit run published; no arc, wear, manufacturer rating or thermal state inferred.";
            }
            catch(OperationCanceledException) { _status.Text="Experiment cancelled; no partial result presented as completed evidence."; }
            catch(Exception ex) when(IsInputFailure(ex)) { _status.Text="Connected run refused: "+ex.Message; }
            finally
            {
                _cancellation=null;
                cancellation.Dispose();
                _editor.IsEnabled=true;
                _runButton.IsEnabled=_review!=null;
            }
        }
        private void LoadDocument()
        {
            if(_cancellation!=null) return;
            var file=new Microsoft.Win32.OpenFileDialog {Filter="Switch JSON (*.json)|*.json"};
            if(file.ShowDialog(this)!=true) return;
            try
            {
                var info=new FileInfo(file.FileName);
                if(info.Length>1024*1024) throw new ArgumentException("Switch JSON exceeds bounded file budget.");
                var document=SwitchExperimentDocument.FromJson(File.ReadAllText(file.FileName));
                new SwitchCircuitCompilation(document.Plan,document.Settings);
                Install(document);
            }
            catch(Exception ex) when(IsInputFailure(ex)) { _status.Text="Import refused: "+ex.Message; }
        }
        private void Export(string name,string filter,Func<string> content)
        {
            if(_cancellation!=null) return;
            try
            {
                string text=content();
                var file=new Microsoft.Win32.SaveFileDialog {Filter=filter,FileName=name};
                if(file.ShowDialog(this)!=true) return;
                ExpandedComponentCatalogStorage.WriteAtomic(file.FileName,text);
                _status.Text="Reviewed inputs/evidence exported without changing the project.";
            }
            catch(Exception ex) when(IsInputFailure(ex)) { _status.Text="Export refused: "+ex.Message; }
        }
        private SwitchExperimentDocument RequireReview() => _review??throw new ArgumentException("Review current inputs first.");
        private SwitchCircuitRun RequireRun() => _run??throw new ArgumentException("Run the reviewed connected experiment first.");
        private static string PlanReport(SwitchExperimentDocument document)
        {
            return new SwitchPhysicalInspection(document.Assembly).Report()+new SwitchPlanAudit(document.Plan,document.Settings.DurationSeconds).Report()+document.Plan.Model.Describe()+"\nCommands "+document.Plan.Commands.Count+"; actual contact edges "+document.Plan.Edges.Count+"; settled by "+N(document.Plan.EndSeconds)+" s.\n"+
                "Package "+document.Assembly.Physical.Id+" / "+document.Assembly.Physical.Style+". Physical dimensions/terminals are independent of contact material law.\n"+
                "Motion preview is kinematic; contact state is the explicit delayed/bouncing plan. Neither is an accepted circuit publication until Run is requested.\n";
        }
        private static bool IsInputFailure(Exception ex)
        {
            return ex is ArgumentException||ex is InvalidOperationException||ex is IOException||ex is UnauthorizedAccessException||ex is JsonException||ex is FormatException||ex is OverflowException;
        }
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite SI number with invariant decimal point required.");
            return value;
        }
        private static int Integer(string text)
        {
            if(!int.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int value)) throw new ArgumentException("Integer topology count required.");
            return value;
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static ComboBox Choice<T>(IEnumerable<T> values)
        {
            var box=new ComboBox {Margin=new Thickness(4),MinWidth=95};
            foreach(var value in values) box.Items.Add(value);
            box.SelectedIndex=0;
            return box;
        }
        private static DataGrid ReadOnlyGrid()
        {
            return new DataGrid {IsReadOnly=true,AutoGenerateColumns=true,CanUserAddRows=false,CanUserDeleteRows=false,EnableRowVirtualization=true};
        }
        private static TextBox ReportBox()
        {
            return new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        }
    }
}
