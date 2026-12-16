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
using System.Windows.Data;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class InstrumentedChoice
    {
        public InstrumentedFamily Family { get; }
        public string Id => InstrumentedIdentity.StableId(Family);
        public string Name => InstrumentedIdentity.Description(Family);
        public InstrumentedChoice(InstrumentedFamily family) {Family=family;}
    }
    internal sealed class InstrumentedEditRow
    {
        public string Key { get; set; }
        public string Unit { get; set; }
        public string Value { get; set; }
        public string Meaning { get; set; }
        public string Evidence { get; set; }
    }
    internal sealed class InstrumentedWorkbenchWindow : Window
    {
        private readonly InstrumentedChoice[] _choices=Enum.GetValues<InstrumentedFamily>().Select(f=>new InstrumentedChoice(f)).ToArray();
        private readonly TextBox _search=new TextBox {Width=220,Margin=new Thickness(4)};
        private readonly ComboBox _family=new ComboBox {DisplayMemberPath="Name",MinWidth=380,Margin=new Thickness(4)};
        private readonly ObservableCollection<InstrumentedEditRow> _modelRows=new ObservableCollection<InstrumentedEditRow>();
        private readonly ObservableCollection<InstrumentedEditRow> _fixtureRows=new ObservableCollection<InstrumentedEditRow>();
        private readonly DataGrid _model=InputGrid();
        private readonly DataGrid _fixture=InputGrid();
        private readonly DataGrid _samples=new DataGrid {IsReadOnly=true,AutoGenerateColumns=true,CanUserAddRows=false,CanUserSortColumns=false,EnableRowVirtualization=true,EnableColumnVirtualization=true};
        private readonly TextBox _json=new TextBox {AcceptsReturn=true,AcceptsTab=true,FontFamily=new System.Windows.Media.FontFamily("Consolas"),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6)};
        private readonly TextBlock _stateLabel=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6)};
        private readonly ComponentAssemblyViewport _viewport=new ComponentAssemblyViewport();
        private readonly CheckBox _cutaway=new CheckBox {Content="Representative internal construction",IsChecked=false,Margin=new Thickness(4)};
        private readonly TextBox _firstFrequency=new TextBox {Text="1",Width=75,Margin=new Thickness(4)};
        private readonly TextBox _lastFrequency=new TextBox {Text="1000000",Width=90,Margin=new Thickness(4)};
        private readonly TextBox _frequencyCount=new TextBox {Text="121",Width=60,Margin=new Thickness(4)};
        private readonly List<Button> _mutatingButtons=new List<Button>();
        private InstrumentedExperiment _original;
        private InstrumentedExperiment _reviewed;
        private InstrumentedRun _run;
        private CancellationTokenSource _worker;
        private bool _installing;
        public InstrumentedWorkbenchWindow()
        {
            Title="Sensors, connectors, power and precision amplifiers · independent physical fixtures";
            Width=1420;
            Height=920;
            MinWidth=1000;
            MinHeight=650;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(10)};
            var header=new StackPanel();
            header.Children.Add(new TextBlock {Text="Educational connected fixtures, NOT manufacturer parts or general-project placement. Package/material/pin inventories are independent from electrical laws. No build/runtime validation claimed.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            var selector=new WrapPanel();
            selector.Children.Add(new TextBlock {Text="Search",VerticalAlignment=VerticalAlignment.Center});
            selector.Children.Add(_search);
            selector.Children.Add(_family);
            header.Children.Add(selector);
            DockPanel.SetDock(header,Dock.Top);
            root.Children.Add(header);
            var footer=new StackPanel();
            var actions=new WrapPanel();
            AddButton(actions,"Review edited tables",ReviewTables);
            AddButton(actions,"Apply full JSON construction",ApplyJson);
            AddButton(actions,"Load JSON…",Load);
            AddButton(actions,"Save reviewed JSON…",()=>Save("instrumented-experiment.json",()=>InstrumentedJson.Write(RequireReview())));
            AddButton(actions,"Solve connected fixture",()=>StartSolve(false));
            AddButton(actions,"Same experiment / half step",()=>StartSolve(true));
            var cancel=new Button {Content="Cancel solve",Margin=new Thickness(4)};
            cancel.Click+=(s,e)=>_worker?.Cancel();
            actions.Children.Add(cancel);
            AddButton(actions,"Export accepted CSV…",()=>Save("instrumented-history.csv",()=>RequireRun().Csv()));
            AddButton(actions,"Inspect equations",()=>_report.Text=InstrumentedInspection.Describe(RequireRun()));
            AddButton(actions,"Export report…",()=>Save("instrumented-report.txt",()=>RequireRun().Describe()+"\n"+InstrumentedInspection.Describe(RequireRun())));
            AddButton(actions,"DC construction report",()=>_report.Text=InstrumentedCharacterization.DcReport(RequireReview()));
            footer.Children.Add(actions);
            var frequencyControls=new WrapPanel();
            frequencyControls.Children.Add(new TextBlock {Text="Local small-signal sweep · first Hz",VerticalAlignment=VerticalAlignment.Center});
            frequencyControls.Children.Add(_firstFrequency);
            frequencyControls.Children.Add(new TextBlock {Text="last Hz",VerticalAlignment=VerticalAlignment.Center});
            frequencyControls.Children.Add(_lastFrequency);
            frequencyControls.Children.Add(new TextBlock {Text="points",VerticalAlignment=VerticalAlignment.Center});
            frequencyControls.Children.Add(_frequencyCount);
            AddButton(frequencyControls,"Export assumed-law AC CSV…",ExportFrequency);
            footer.Children.Add(frequencyControls);
            footer.Children.Add(_status);
            DockPanel.SetDock(footer,Dock.Bottom);
            root.Children.Add(footer);
            var panes=new Grid();
            panes.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(.52,GridUnitType.Star)});
            panes.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(6)});
            panes.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(.48,GridUnitType.Star)});
            var inputs=new TabControl();
            inputs.Items.Add(new TabItem {Header="Electrical construction",Content=_model});
            inputs.Items.Add(new TabItem {Header="Connected fixture",Content=_fixture});
            inputs.Items.Add(new TabItem {Header="Full package / pins / paths JSON",Content=_json});
            inputs.Items.Add(new TabItem {Header="Method / limits / receipts",Content=_report});
            panes.Children.Add(inputs);
            var splitter=new GridSplitter {Width=6,HorizontalAlignment=HorizontalAlignment.Stretch};
            Grid.SetColumn(splitter,1);
            panes.Children.Add(splitter);
            var results=new Grid();
            results.RowDefinitions.Add(new RowDefinition {Height=new GridLength(.6,GridUnitType.Star)});
            results.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            results.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            results.RowDefinitions.Add(new RowDefinition {Height=new GridLength(.4,GridUnitType.Star)});
            results.Children.Add(_viewport);
            Grid.SetRow(_cutaway,1);
            results.Children.Add(_cutaway);
            Grid.SetRow(_stateLabel,2);
            results.Children.Add(_stateLabel);
            Grid.SetRow(_samples,3);
            results.Children.Add(_samples);
            Grid.SetColumn(results,2);
            panes.Children.Add(results);
            root.Children.Add(panes);
            Content=root;
            _model.ItemsSource=_modelRows;
            _fixture.ItemsSource=_fixtureRows;
            _family.ItemsSource=_choices;
            _family.SelectionChanged+=(s,e)=> {
                if(_installing||_worker!=null) return;
                if(_family.SelectedItem is InstrumentedChoice selected) Install(InstrumentedExperiment.Educational(selected.Family));
                else Invalidate();
            };
            _search.TextChanged+=(s,e)=> {
                if(_installing||_worker!=null) return;
                string query=_search.Text.Trim();
                _family.ItemsSource=_choices.Where(c=>c.Name.Contains(query,StringComparison.OrdinalIgnoreCase)||c.Id.Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
            };
            _model.CellEditEnding+=(s,e)=>Invalidate();
            _fixture.CellEditEnding+=(s,e)=>Invalidate();
            _json.TextChanged+=(s,e)=>Invalidate();
            _samples.SelectionChanged+=(s,e)=>Preview();
            _cutaway.Checked+=(s,e)=>Preview();
            _cutaway.Unchecked+=(s,e)=>Preview();
            Closing+=(s,e)=> {
                if(_worker==null) return;
                _worker.Cancel();
                e.Cancel=true;
                _status.Text="Cancellation requested. Close after worker has stopped.";
            };
            Install(InstrumentedExperiment.Educational(InstrumentedFamily.NtcThermistor));
        }
        private void AddButton(Panel panel,string title,Action action)
        {
            var button=new Button {Content=title,Margin=new Thickness(4),Padding=new Thickness(7,3,7,3)};
            button.Click+=(s,e)=>Guard(action);
            _mutatingButtons.Add(button);
            panel.Children.Add(button);
        }
        private static DataGrid InputGrid()
        {
            var grid=new DataGrid {AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false,EnableRowVirtualization=true};
            foreach(var key in new[] {"Key","Value","Unit","Meaning","Evidence"})
                grid.Columns.Add(new DataGridTextColumn {Header=key,Binding=new Binding(key),IsReadOnly=key!="Value",Width=key=="Meaning"||key=="Evidence"?new DataGridLength(250):new DataGridLength(120)});
            return grid;
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private void Install(InstrumentedExperiment experiment)
        {
            _installing=true;
            try
            {
                _original=experiment;
                _reviewed=experiment;
                _run=null;
                _search.Text="";
                _family.ItemsSource=_choices;
                _family.SelectedItem=_choices.Single(c=>c.Family==experiment.Family);
                Fill(_modelRows,experiment.Model);
                Fill(_fixtureRows,experiment.Fixture);
                _json.Text=InstrumentedJson.Write(experiment);
                _samples.ItemsSource=null;
                _report.Text=InstrumentedInspection.Contract(experiment);
                _status.Text="Reviewed attributed construction. Edit tables then Review, or edit the full package JSON then Apply. These are explicit alternative editing paths.";
            }
            finally { _installing=false; }
            Preview();
        }
        private static void Fill(ObservableCollection<InstrumentedEditRow> rows,InstrumentedInputs inputs)
        {
            rows.Clear();
            var values=inputs.Export().ToDictionary(p=>p.Name,StringComparer.Ordinal);
            foreach(var rule in inputs.Rules)
            {
                var p=values[rule.Key];
                rows.Add(new InstrumentedEditRow {Key=p.Name,Value=N(p.Typ),Unit=p.Unit,Meaning=rule.Meaning,Evidence=p.Provenance.ToString()});
            }
        }
        private static IEnumerable<ParameterSpec> Edited(IEnumerable<InstrumentedEditRow> rows,InstrumentedInputs before)
        {
            var originals=before.Export().ToDictionary(p=>p.Name,StringComparer.Ordinal);
            return rows.Select(row=> {
                if(!double.TryParse(row.Value,NumberStyles.Float,CultureInfo.InvariantCulture,out var value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant SI number required: "+row.Key);
                var old=originals[row.Key];
                if(value==old.Typ) return old;
                return ParameterSpec.Exact(row.Key,row.Unit,value,new Provenance(SourceKind.UserDefined,"User edit in independent physical workbench; original input was "+old.Provenance));
            }).ToArray();
        }
        private void Invalidate()
        {
            if(_installing) return;
            _reviewed=null;
            _run=null;
            _samples.ItemsSource=null;
            _viewport.Clear("Changed inputs: old assembly and operating evidence invalidated.");
            _stateLabel.Text="No matching accepted state.";
            _report.Text="Inputs changed; previous numerical report is invalidated. Review a complete matching contract.";
            _status.Text="Review edited tables OR apply edited full JSON before solving/exporting. The unapplied alternative editor is not silently merged.";
        }
        private void ReviewTables()
        {
            _model.CommitEdit(DataGridEditingUnit.Cell,true);
            _model.CommitEdit(DataGridEditingUnit.Row,true);
            _fixture.CommitEdit(DataGridEditingUnit.Cell,true);
            _fixture.CommitEdit(DataGridEditingUnit.Row,true);
            if(_original==null) throw new InvalidOperationException("Choose an independent family first.");
            var experiment=new InstrumentedExperiment(_original.Id,_original.Family,Edited(_modelRows,_original.Model),Edited(_fixtureRows,_original.Fixture),_original.Package,_original.Connector?.Paths);
            Install(experiment);
        }
        private void ApplyJson() => Install(InstrumentedJson.Read(_json.Text));
        private InstrumentedExperiment RequireReview() => _reviewed??throw new InvalidOperationException("Review the matching complete construction first.");
        private InstrumentedRun RequireRun() => _run??throw new InvalidOperationException("No matching accepted run; solve the reviewed fixture first.");
        private void StartSolve(bool refine)
        {
            if(_worker!=null) throw new InvalidOperationException("A physical solve is already active.");
            var experiment=RequireReview();
            var previous=refine?RequireRun():null;
            _=SolveAsync(experiment,previous);
        }
        private async Task SolveAsync(InstrumentedExperiment experiment,InstrumentedRun previous)
        {
            _worker=new CancellationTokenSource();
            SetBusy(true);
            try
            {
                _status.Text="Solving retained connected physical fixture…";
                double? step=previous==null?null:previous.MaximumStep*.5;
                var token=_worker.Token;
                var result=await Task.Run(()=>experiment.Solve(token,step),token);
                _run=result;
                _report.Text=previous==null?result.Describe():previous.Compare(result)+"\n"+result.Describe();
                var table=new System.Data.DataTable();
                table.Columns.Add("time_s",typeof(double));
                table.Columns.Add("mode",typeof(string));
                foreach(var channel in result.Channels) table.Columns.Add(channel.Key+" ["+channel.Unit+"]",typeof(double));
                foreach(var sample in result.Samples)
                {
                    var row=new object[result.Channels.Count+2];
                    row[0]=sample.Seconds;
                    row[1]=sample.Mode;
                    for(int i=0;i<result.Channels.Count;i++) row[i+2]=sample[result.Channels[i].Key];
                    table.Rows.Add(row);
                }
                _samples.ItemsSource=table.DefaultView;
                _samples.SelectedIndex=result.Samples.Count-1;
                _status.Text="Accepted numerical history available. This is not runtime/manufacturer validation of the software or construction.";
                Preview();
            }
            catch(OperationCanceledException) { _status.Text="Solve cancelled; previous retained run, if any, remains explicit."; }
            catch(Exception ex) { _status.Text="Solve refused: "+ex.Message; }
            finally
            {
                _worker.Dispose();
                _worker=null;
                SetBusy(false);
            }
        }
        private void SetBusy(bool busy)
        {
            _search.IsEnabled=!busy;
            _family.IsEnabled=!busy;
            _model.IsEnabled=!busy;
            _fixture.IsEnabled=!busy;
            _json.IsReadOnly=busy;
            _firstFrequency.IsEnabled=!busy;
            _lastFrequency.IsEnabled=!busy;
            _frequencyCount.IsEnabled=!busy;
            foreach(var button in _mutatingButtons) button.IsEnabled=!busy;
        }
        private void Preview()
        {
            if(_reviewed==null) return;
            InstrumentedSample state=null;
            if(_run!=null&&_samples.SelectedIndex>=0&&_samples.SelectedIndex<_run.Samples.Count) state=_run.Samples[_samples.SelectedIndex];
            _viewport.SetAssembly(InstrumentedAssemblyVisual.Create(_reviewed,state,_cutaway.IsChecked==true),_reviewed.Package.MaximumSpan+.004,"SI package and explicit physical leads. Internals are representative assumed construction, NOT manufacturer CAD. Color is a temperature cue, not calibrated thermography.");
            _stateLabel.Text=state==null?"Reviewed package; no operating state selected.":"Accepted endpoint "+N(state.Seconds)+" s · "+state.Mode;
        }
        private void ExportFrequency()
        {
            var experiment=RequireReview();
            if(!double.TryParse(_firstFrequency.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out var first)) throw new ArgumentException("Finite first frequency required.");
            if(!double.TryParse(_lastFrequency.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out var last)) throw new ArgumentException("Finite last frequency required.");
            if(!int.TryParse(_frequencyCount.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out var count)) throw new ArgumentException("Integer frequency sample count required.");
            Save("instrumented-local-response.csv",()=>InstrumentedCharacterization.SweepCsv(experiment,first,last,count));
            _status.Text="Exported local assumed-law response, not manufacturer frequency data or a stability certificate.";
        }
        private void Load()
        {
            var dialog=new Microsoft.Win32.OpenFileDialog {Filter="Physical construction JSON (*.json)|*.json"};
            if(dialog.ShowDialog(this)!=true) return;
            var info=new FileInfo(dialog.FileName);
            if(info.Length>1048576) throw new ArgumentException("Construction file exceeds supported size.");
            Install(InstrumentedJson.Read(File.ReadAllText(dialog.FileName)));
        }
        private void Save(string name,Func<string> content)
        {
            string text=content();
            var dialog=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter=name.EndsWith(".json",StringComparison.Ordinal)?"JSON (*.json)|*.json":name.EndsWith(".csv",StringComparison.Ordinal)?"CSV (*.csv)|*.csv":"Text (*.txt)|*.txt"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,text);
        }
        private void Guard(Action action)
        {
            try { action(); }
            catch(Exception ex) { _status.Text="Refused: "+ex.Message; }
        }
    }
}
