using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Parts;
using Enf.OcsFFT.Core.Lab.Semiconductors;

namespace Enf.OcsFFT.App.Views
{
    internal sealed partial class DeviceWorkbenchWindow
    {
        private void Invalidate()
        {
            _reviewed=null;
            _sweep=null;
            _run=null;
            _solve.IsEnabled=false;
            _terminalReadout.ItemsSource=null;
            _trace.SetRun(null);
            _viewport.ShowSample(null);
            _report.Text="Inputs changed; previous evidence is invalidated. Review before running or exporting.";
            _status.Text="Unreviewed inputs do not change a project or produce accepted circuit evidence.";
        }
        private void Review()
        {
            if(_cancellation!=null||_installed==null) return;
            _coefficientGrid.CommitEdit(DataGridEditingUnit.Cell,true);
            _coefficientGrid.CommitEdit(DataGridEditingUnit.Row,true);
            Invalidate();
            try
            {
                var model=_installed.Model;
                foreach(var row in _coefficients)
                {
                    double value=Number(row.Value);
                    if(value!=model.Value(row.Key)) model=model.With(row.Key,value,UserInput("Edited device coefficient"));
                }
                var p=_installed.Package;
                bool changed=P("width")!=p.WidthMetres||P("depth")!=p.DepthMetres||P("height")!=p.HeightMetres||P("tabWidth")!=p.TabWidthMetres||P("tabHeight")!=p.TabHeightMetres||P("tabThickness")!=p.TabThicknessMetres;
                var package=new DevicePhysicalPackage(p.Id,p.Style,p.Material,P("width"),P("depth"),P("height"),P("tabWidth"),P("tabHeight"),P("tabThickness"),p.TabTerminalIndex,p.Pins,changed?UserInput("Edited independent package dimensions"):p.Provenance);
                var original=_installed.Fixture.Solve;
                var solve=new DeviceSolveOptions(F("step"),F("duration"),Math.Min(original.MinimumStepSeconds,F("step")),F("residual"),original.MaximumNewtonVoltageStep,
                    original.MaximumNewtonIterations,original.MaximumBacktracks,original.MaximumAcceptedSteps,original.VoltageToleranceVolts);
                var fixture=new DeviceFixtureSettings(F("supply"),F("loadR"),F("controlR"),F("returnR"),F("outputC"),F("bleederR"),F("low"),F("high"),F("on"),F("rise"),F("off"),F("fall"),solve);
                var experiment=new DeviceExperiment(model,package,fixture);
                _reviewed=experiment;
                _viewport.ShowExperiment(experiment);
                _report.Text=Describe(experiment);
                _cursor.Maximum=solve.DurationSeconds;
                _solve.IsEnabled=true;
                _status.Text="Complete model, terminal binding and fixture reviewed. No accepted circuit run yet.";
            }
            catch(Exception ex) when(InputError(ex)) { _status.Text="Review refused: "+ex.Message; }
        }
        private async Task SolveAsync()
        {
            if(_reviewed==null||_cancellation!=null) return;
            var experiment=_reviewed;
            var cancellation=new CancellationTokenSource();
            _cancellation=cancellation;
            _editor.IsEnabled=false;
            _create.IsEnabled=false;
            _solve.IsEnabled=false;
            _status.Text="Solving coupled terminal current/charge and carrier state. Rendering does not advance physical time.";
            try
            {
                var run=await Task.Run(()=>experiment.Run(cancellation.Token),cancellation.Token);
                _run=run;
                _report.Text=Describe(experiment)+run.Report();
                _trace.SetRun(run);
                ShowCursor();
                _status.Text="Completed accepted history published. Newton convergence is not manufacturer calibration or temporal-convergence proof.";
            }
            catch(OperationCanceledException) { _status.Text="Solve cancelled; no partial run presented as a completed result."; }
            catch(Exception ex) when(InputError(ex)) { _status.Text="Device circuit refused: "+ex.Message; }
            finally
            {
                cancellation.Dispose();
                _cancellation=null;
                _editor.IsEnabled=true;
                _create.IsEnabled=true;
                _solve.IsEnabled=_reviewed!=null;
            }
        }
        private void ShowCursor()
        {
            if(_run==null) return;
            var sample=_run.AtOrBefore(_cursor.Value);
            _viewport.ShowSample(sample);
            _trace.CursorSeconds=sample.Seconds;
            var state=sample.Devices[0];
            var model=_reviewed.Model;
            _terminalReadout.ItemsSource=Enumerable.Range(0,3).Select(pin=>new {
                Terminal=model.TerminalNames[pin],AcceptedSeconds=sample.Seconds,Volts=state.Volts[pin],ConductionAmps=state.ConductionAmps[pin],
                TotalAmps=state.TotalAmps[pin],ChargeCoulombs=state.ChargeCoulombs[pin],state.Region
            }).ToList();
            _cursorLabel.Text="Accepted sample at or before cursor: "+N(sample.Seconds)+" s; residual "+N(sample.ResidualAmps)+" A-equivalent; carrier charge proxy "+N(state.CarrierChargeEstimateCoulombs)+" C. No interpolated invented state.";
        }
        private void Load()
        {
            if(_cancellation!=null) return;
            var file=new Microsoft.Win32.OpenFileDialog {Filter="Device experiment JSON (*.json)|*.json"};
            if(file.ShowDialog(this)!=true) return;
            try
            {
                if(new FileInfo(file.FileName).Length>1048576) throw new ArgumentException("Device file exceeds byte budget.");
                Install(DeviceExperimentJson.Read(File.ReadAllText(file.FileName)));
            }
            catch(Exception ex) when(InputError(ex)) { _status.Text="Import refused without applying to project: "+ex.Message; }
        }
        private void Export(string name,string filter,Func<string> content)
        {
            if(_cancellation!=null) return;
            try
            {
                string value=content();
                var file=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter=filter};
                if(file.ShowDialog(this)==true) ExpandedComponentCatalogStorage.WriteAtomic(file.FileName,value);
            }
            catch(Exception ex) when(InputError(ex)) { _status.Text="Export refused: "+ex.Message; }
        }
        private TextBox Field(Panel panel,string label,double value)
        {
            panel.Children.Add(new TextBlock {Text=label,Margin=new Thickness(5,4,5,0)});
            var box=new TextBox {Text=N(value),Margin=new Thickness(5)};
            box.TextChanged+=(s,e)=>Invalidate();
            panel.Children.Add(box);
            return box;
        }
        private static TextBlock Note(string text) => new TextBlock {Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private static Button MakeButton(string text) => new Button {Content=text,Margin=new Thickness(4)};
        private static ComboBox Choice<T>(System.Collections.Generic.IEnumerable<T> values)
        {
            var box=new ComboBox {Margin=new Thickness(4),MinWidth=110};
            foreach(var value in values) box.Items.Add(value);
            box.SelectedIndex=0;
            return box;
        }
        private static Provenance UserInput(string purpose) => new Provenance(SourceKind.UserDefined,purpose+"; no manufacturer calibration");
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant SI number required.");
            return value;
        }
        private double F(string key) => Number(_fixtureFields[key].Text);
        private double P(string key) => Number(_packageFields[key].Text);
        private DeviceExperiment RequireReview() => _reviewed??throw new ArgumentException("Review inputs first.");
        private DeviceRun RequireRun() => _run??throw new ArgumentException("Complete a reviewed connected run first.");
        private static bool InputError(Exception ex)
        {
            return ex is ArgumentException||ex is InvalidOperationException||ex is ArithmeticException||ex is IOException||ex is UnauthorizedAccessException||ex is JsonException;
        }
        private static string Describe(DeviceExperiment experiment) => experiment.Package.Describe(experiment.Model)+"\n"+experiment.Model.Describe();
    }
}
