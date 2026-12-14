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
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PotentiometerInputRow
    {
        public string Key { get; set; }
        public string Value { get; set; }
        public string Unit { get; set; }
        public string Meaning { get; set; }
        public string Evidence { get; set; }
    }
    internal sealed class PotentiometerEditorWindow : Window
    {
        private readonly PartTemplate _template;
        private readonly PotentiometerPackage _package;
        private PotentiometerModel _original;
        private PotentiometerModel _reviewed;
        private PotentiometerFixtureSettings _settings;
        private PotentiometerTransientRun _run;
        private CancellationTokenSource _worker;
        private bool _syncingPosition;
        private readonly ObservableCollection<PotentiometerInputRow> _rows=new ObservableCollection<PotentiometerInputRow>();
        private readonly DataGrid _grid=new DataGrid {AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false};
        private readonly ComboBox _taper=new ComboBox {ItemsSource=Enum.GetValues<PotentiometerTaper>(),Margin=new Thickness(5)};
        private readonly ComboBox _method=new ComboBox {ItemsSource=Enum.GetValues<IntegrationMethod>(),SelectedIndex=0,Margin=new Thickness(5)};
        private readonly Dictionary<string,TextBox> _fields=new Dictionary<string,TextBox>();
        private readonly StackPanel _form=new StackPanel();
        private readonly ComponentAssemblyViewport _viewport=new ComponentAssemblyViewport();
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly DataGrid _samples=new DataGrid {IsReadOnly=true,AutoGenerateColumns=true,CanUserAddRows=false,EnableRowVirtualization=true};
        private readonly TextBlock _status=Note("Review first. No model has been applied.");
        private readonly TextBlock _cursorText=Note("No accepted RC history.");
        private readonly Slider _cursor=new Slider {Minimum=0,Maximum=1,Margin=new Thickness(5)};
        private readonly Slider _position=new Slider {Minimum=0,Maximum=1,TickFrequency=.1,Margin=new Thickness(5)};
        private readonly Button _apply=Action("Apply reviewed track to project");
        public PartValue ConfiguredValue { get; private set; }
        public PotentiometerEditorWindow(PartTemplate template,PartValue initial,string projectEvidence=null)
        {
            if(template==null||!PotentiometerModel.Supports(template.Definition.Value)||initial?.Potentiometer==null) throw new ArgumentException("Selected three-terminal potentiometer required.");
            _template=template;
            _package=PotentiometerPackage.ForDefinition(template.Definition.Value);
            Title="Potentiometer · independent physical actuator and connected track";
            Width=1340;
            Height=850;
            MinWidth=1000;
            MinHeight=650;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(10)};
            var footer=new StackPanel();
            var actions=new WrapPanel();
            var review=Action("Review construction + fixture");
            var dc=Action("Inspect loaded DC / AC");
            var sweep=Action("Export static position sweep…");
            var ac=Action("Export linear RC AC sweep…");
            var run=Action("Run actual RC fixture");
            var cancel=Action("Cancel solve");
            var export=Action("Export accepted RC history…");
            var save=Action("Export attributed track…");
            var load=Action("Load attributed track…");
            var evidence=Action("Inspect selected project endpoint");
            var digital=Action("Open separate digital-pot IC workbench");
            foreach(var button in new[] {review,dc,sweep,ac,run,cancel,export,save,load,evidence,digital,_apply}) actions.Children.Add(button);
            actions.Children.Add(new Button {Content="Close without applying",IsCancel=true,Margin=new Thickness(4)});
            footer.Children.Add(actions);
            footer.Children.Add(_status);
            DockPanel.SetDock(footer,Dock.Bottom);
            root.Children.Add(footer);
            var layout=new Grid();
            layout.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(460)});
            layout.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            layout.Children.Add(new ScrollViewer {Content=_form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            var tabs=new TabControl {Margin=new Thickness(8)};
            tabs.Items.Add(new TabItem {Header="Actual placement meshes",Content=_viewport});
            tabs.Items.Add(new TabItem {Header="Report / operating boundaries",Content=_report});
            var history=new DockPanel();
            var cursorPanel=new StackPanel();
            cursorPanel.Children.Add(_cursorText);
            cursorPanel.Children.Add(_cursor);
            DockPanel.SetDock(cursorPanel,Dock.Bottom);
            history.Children.Add(cursorPanel);
            history.Children.Add(_samples);
            tabs.Items.Add(new TabItem {Header="Accepted RC states",Content=history});
            Grid.SetColumn(tabs,1);
            layout.Children.Add(tabs);
            root.Children.Add(layout);
            Content=root;
            foreach(string name in new[] {"Key","Value","Unit","Meaning","Evidence"})
                _grid.Columns.Add(new DataGridTextColumn {Header=name,Binding=new System.Windows.Data.Binding(name),IsReadOnly=name!="Value",Width=new DataGridLength(name=="Meaning"||name=="Evidence"?240:120)});
            _grid.ItemsSource=_rows;
            _form.Children.Add(Note(_package.Describe()));
            _form.Children.Add(_taper);
            _form.Children.Add(_grid);
            _form.Children.Add(Note("Prescribed actuator position preview; changing it invalidates prior evidence. Review updates the actual retained track model."));
            _form.Children.Add(_position);
            var settings=PotentiometerFixtureSettings.Educational();
            Add("source","Fixture source DC [V]",settings.SourceVolts);
            Add("sourceR","Fixture source R [ohm]",settings.SourceOhms);
            Add("loadR","Fixture W-to-B load [ohm]",settings.LoadOhms);
            Add("outputC","Fixture W-to-B capacitor [F]",settings.OutputFarads);
            Add("frequency","Source sinusoid [Hz]",settings.FrequencyHz);
            Add("acPeak","Source sinusoid peak [V]",settings.AcPeakVolts);
            Add("step","Maximum integration step [s]",1e-5);
            Add("duration","Run duration [s]",.003);
            _form.Children.Add(_method);
            _grid.CellEditEnding+=(s,e)=>Invalidate();
            _taper.SelectionChanged+=(s,e)=>Invalidate();
            _method.SelectionChanged+=(s,e)=>Invalidate();
            _position.ValueChanged+=(s,e)=> {
                if(_original==null||_worker!=null||_syncingPosition) return;
                _rows.Single(r=>r.Key=="position").Value=N(_position.Value);
                _grid.Items.Refresh();
                Invalidate();
                ShowPhysical(_position.Value);
            };
            review.Click+=(s,e)=>Review();
            dc.Click+=(s,e)=>Guard(()=>_report.Text=PotentiometerCharacterization.Sensitivity(RequireReview(),_settings));
            sweep.Click+=(s,e)=>Export("potentiometer-static-positions.csv",()=>PotentiometerCharacterization.SweepCsv(RequireReview(),_settings,201));
            ac.Click+=(s,e)=>Export("potentiometer-linear-RC-ac.csv",()=>PotentiometerCharacterization.AcCsv(RequireReview(),_settings,.1,1e7,161));
            run.Click+=async (s,e)=>await RunAsync();
            cancel.Click+=(s,e)=>_worker?.Cancel();
            export.Click+=(s,e)=>Export("potentiometer-accepted-RC.csv",()=>RequireRun().Csv());
            save.Click+=(s,e)=>Export("potentiometer-track.json",()=>PotentiometerJson.Write(RequireReview()));
            load.Click+=(s,e)=>Load();
            evidence.Click+=(s,e)=>_report.Text="READ-ONLY PROJECT SNAPSHOT captured when editor opened; independent of unapplied edits and this window's separate RC fixture.\n"+(projectEvidence??"No matching actual project endpoint supplied. Run the connected project, pause, and reopen this editor. The separate RC fixture never substitutes project wiring.");
            digital.Click+=(s,e)=> { if(_worker==null) new DigitalPotentiometerWindow {Owner=this}.ShowDialog(); };
            _apply.Click+=(s,e)=> {
                if(_worker!=null||_reviewed==null) return;
                ConfiguredValue=new PartValue(_reviewed.Primary(),potentiometer:_reviewed);
                DialogResult=true;
            };
            _cursor.ValueChanged+=(s,e)=>ShowAccepted();
            Closing+=(s,e)=> { if(_worker!=null) { _worker.Cancel();e.Cancel=true;_status.Text="Cancellation requested. Close after the worker stops."; } };
            Install(initial.Potentiometer);
        }
        private void Install(PotentiometerModel model)
        {
            _original=null;
            _rows.Clear();
            foreach(var rule in PotentiometerModel.Rules)
                _rows.Add(new PotentiometerInputRow {Key=rule.Key,Value=N(model.Value(rule.Key)),Unit=rule.Unit,Meaning=rule.Meaning,Evidence=model.Parameter(rule.Key).Provenance.ToString()});
            _taper.SelectedItem=model.Taper;
            _position.Value=model.Position;
            _original=model;
            Review();
        }
        private void Invalidate()
        {
            _reviewed=null;
            _settings=null;
            _run=null;
            _samples.ItemsSource=null;
            _cursorText.Text="No matching accepted RC history; inputs changed.";
            _viewport.Clear("Physical construction not reviewed; slider preview is prescribed geometry only.");
            _apply.IsEnabled=false;
            _report.Text="Inputs changed; prior electrical evidence invalidated. Review first.";
        }
        private void Review()
        {
            if(_original==null||_worker!=null) return;
            _grid.CommitEdit(DataGridEditingUnit.Cell,true);
            _grid.CommitEdit(DataGridEditingUnit.Row,true);
            Invalidate();
            Guard(()=> {
                var inputs=_rows.Select(row=>Number(row.Value)==_original.Value(row.Key)?_original.Parameter(row.Key):
                    ParameterSpec.Exact(row.Key,row.Unit,Number(row.Value),new Provenance(SourceKind.UserDefined,"Explicit edited isothermal potentiometer input; not a manufacturer rating")));
                var model=new PotentiometerModel(_original.Id,(PotentiometerTaper)_taper.SelectedItem,inputs);
                var settings=new PotentiometerFixtureSettings(F("source"),F("sourceR"),F("loadR"),F("outputC"),F("frequency"),F("acPeak"));
                _package.RequireEnvelope(_template.Footprint);
                _syncingPosition=true;
                _position.Value=model.Position;
                _syncingPosition=false;
                _reviewed=model;
                _settings=settings;
                ShowPhysical(model.Position);
                _report.Text=model.Describe()+"\n"+PotentiometerCharacterization.Sensitivity(model,settings);
                _apply.IsEnabled=true;
                _status.Text="Reviewed three-terminal track and independent physical actuator. Applying stores only the track model, not the separate fixture wiring.";
            });
        }
        private void ShowPhysical(double position)
        {
            _viewport.SetAssembly(PotentiometerVisual.Create(_package,_template.Footprint,position),Math.Max(_package.Length,_package.Height+_package.ActuatorHeight),
                "Same meshes as actual project placement. Fixed body and moving shaft/handle are separate groups. Prescribed position is not a force, friction, wear or mechanical dynamics solve. Pins in inline order: A, W, B.");
        }
        private async Task RunAsync()
        {
            if(_worker!=null||_reviewed==null) return;
            var model=_reviewed;
            var settings=_settings;
            double step=0,duration=0;
            Guard(()=> {step=F("step");duration=F("duration");});
            if(step<=0||duration<=0) return;
            var method=(IntegrationMethod)_method.SelectedItem;
            var cancellation=new CancellationTokenSource();
            _worker=cancellation;
            _form.IsEnabled=false;
            _apply.IsEnabled=false;
            try
            {
                var run=await Task.Run(()=>new PotentiometerTransientFixture(model,settings).Run(step,duration,method,cancellation.Token),cancellation.Token);
                _run=run;
                _samples.ItemsSource=run.Samples;
                _cursor.Maximum=run.Samples.Last().Seconds;
                _report.Text=run.Describe();
                ShowAccepted();
                _status.Text="Actual accepted RC fixture completed; no project wire was changed.";
            }
            catch(OperationCanceledException) { _status.Text="Cancelled; no partial history published as complete."; }
            catch(Exception ex) when(InputError(ex)) { _status.Text="RC fixture refused: "+ex.Message; }
            finally
            {
                _worker=null;
                cancellation.Dispose();
                _form.IsEnabled=true;
                _apply.IsEnabled=_reviewed!=null;
            }
        }
        private void ShowAccepted()
        {
            if(_run==null) return;
            var sample=_run.AtOrBefore(_cursor.Value);
            _cursorText.Text="Actual accepted t="+N(sample.Seconds)+" s; W="+N(sample.WVolts)+" V; output field="+N(sample.CapacitorJoules)+" J. "+sample.Physical.Describe();
        }
        private void Add(string key,string label,double value)
        {
            _form.Children.Add(Note(label));
            var box=new TextBox {Text=N(value),Margin=new Thickness(5)};
            box.TextChanged+=(s,e)=>Invalidate();
            _fields.Add(key,box);
            _form.Children.Add(box);
        }
        private void Load()
        {
            if(_worker!=null) return;
            var file=new Microsoft.Win32.OpenFileDialog {Filter="Potentiometer track JSON (*.json)|*.json"};
            if(file.ShowDialog(this)!=true) return;
            Guard(()=> {
                if(new FileInfo(file.FileName).Length>262144) throw new ArgumentException("Bounded track record exceeded.");
                Install(PotentiometerJson.Read(File.ReadAllText(file.FileName)));
            });
        }
        private void Export(string name,Func<string> content)
        {
            if(_worker!=null) return;
            Guard(()=> {
                string text=content();
                var file=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter=name.EndsWith("json")?"JSON (*.json)|*.json":"CSV (*.csv)|*.csv"};
                if(file.ShowDialog(this)==true) ExpandedComponentCatalogStorage.WriteAtomic(file.FileName,text);
            });
        }
        private void Guard(Action action)
        {
            if(_worker!=null) return;
            try { action(); }
            catch(Exception ex) when(InputError(ex)) { _status.Text="Potentiometer action refused: "+ex.Message; }
        }
        private double F(string key) => Number(_fields[key].Text);
        private PotentiometerModel RequireReview() => _reviewed??throw new ArgumentException("Review complete track and fixture inputs first.");
        private PotentiometerTransientRun RequireRun() => _run??throw new ArgumentException("Complete the actual RC fixture first.");
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out var value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant SI input required.");
            return value;
        }
        private static bool InputError(Exception ex) => ex is ArgumentException||ex is InvalidOperationException||ex is IOException||ex is UnauthorizedAccessException||ex is JsonException||ex is ArithmeticException;
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static TextBlock Note(string text) => new TextBlock {Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private static Button Action(string text) => new Button {Content=text,Margin=new Thickness(4)};
    }
}
