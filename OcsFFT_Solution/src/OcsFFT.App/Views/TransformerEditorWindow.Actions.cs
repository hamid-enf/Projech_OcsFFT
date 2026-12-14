using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    internal sealed partial class TransformerEditorWindow
    {
        private string _acCsv;
        private async Task RunFixtureAsync()
        {
            if(_fixture==null||_cancellation!=null) return;
            var fixture=_fixture;
            var cancellation=BeginWorker("Solving the actual compiled transformer fixture; accepted branch states, not UI clocks, own the trace.");
            try
            {
                var run=await Task.Run(()=>fixture.Run(cancellation.Token),cancellation.Token);
                _run=run;
                _trace.SetRun(run);
                _report.Text=run.Report();
                PreviewTime();
                _status.Text="Full accepted fixture history published. This is a grounded-return test circuit, not project rewiring or a manufacturer rating.";
            }
            catch(OperationCanceledException) { _status.Text="Transformer fixture cancelled; partial trajectory not published as a completed result."; }
            catch(Exception ex) when(InputError(ex)) { _status.Text="Transformer transient refused: "+ex.Message; }
            finally { EndWorker(cancellation); }
        }
        private async Task AcAsync()
        {
            if(_fixture==null||_cancellation!=null) return;
            var fixture=_fixture;
            var cancellation=BeginWorker("Solving full compiled AC network, including winding/interwinding capacitive paths and loss branches.");
            try
            {
                var result=await Task.Run(()=> {
                    cancellation.Token.ThrowIfCancellationRequested();
                    var point=TransformerAcEvidence.Solve(fixture,fixture.Settings.FrequencyHz);
                    string csv=TransformerAcEvidence.SweepCsv(fixture,fixture.Settings.FrequencyHz*.5,fixture.Settings.FrequencyHz*10,41,cancellation.Token);
                    return (point,csv);
                },cancellation.Token);
                _acCsv=result.csv;
                _report.Text=RequireReview().Magnetic.Transformer.Describe()+"\n"+result.point.Describe();
                _readout.ItemsSource=result.point.Windings.Select(w=>new {
                    w.Winding,w.MagnitudeVoltsRms,VoltagePeakReal=w.TerminalPeakVolts.Real,VoltagePeakImaginary=w.TerminalPeakVolts.Imaginary,
                    CurrentPeakReal=w.WindingPeakAmps.Real,CurrentPeakImaginary=w.WindingPeakAmps.Imaginary,w.CopperAverageWatts,w.LoadAverageWatts
                }).ToList();
                _status.Text="Full AC point and 41-point sweep solved with actual terminal parasitics. AC readout is separate from any retained transient cursor.";
                ShowAcExport();
            }
            catch(OperationCanceledException) { _status.Text="Full transformer AC sweep cancelled; partial frequency list not published."; }
            catch(Exception ex) when(InputError(ex)) { _status.Text="Transformer AC fixture refused: "+ex.Message; }
            finally { EndWorker(cancellation); }
        }
        private void ShowAcExport()
        {
            var text=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=System.Windows.TextWrapping.Wrap,Text=_acCsv,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            var panel=new DockPanel {Margin=new System.Windows.Thickness(10)};
            var save=Button("Export completed full AC sweep…");
            DockPanel.SetDock(save,Dock.Bottom);
            panel.Children.Add(save);
            panel.Children.Add(text);
            var dialog=new System.Windows.Window {
                Owner=this,Title="Full compiled transformer AC sweep",Width=1100,Height=600,Content=panel,
                WindowStartupLocation=System.Windows.WindowStartupLocation.CenterOwner
            };
            save.Click+=(s,e)=> {
                try
                {
                    var file=new Microsoft.Win32.SaveFileDialog {FileName="transformer-full-ac-sweep.csv",Filter="CSV (*.csv)|*.csv"};
                    if(file.ShowDialog(dialog)==true) ExpandedComponentCatalogStorage.WriteAtomic(file.FileName,_acCsv);
                }
                catch(Exception ex) when(InputError(ex)) { _status.Text="AC sweep export refused: "+ex.Message; }
            };
            dialog.ShowDialog();
        }
        private async Task RefineAsync()
        {
            if(_run==null||_cancellation!=null) return;
            var coarse=_run;
            var s=coarse.Fixture.Settings;
            CancellationTokenSource cancellation=null;
            try
            {
                var fineSettings=new TransformerFixtureSettings(s.DrivenWinding,s.SourceVoltsRms,s.SourceResistanceOhms,s.FrequencyHz,s.OffsetVolts,
                    s.MaximumStepSeconds*.5,s.DurationSeconds,s.Method,s.LoadOhms);
                var fineFixture=new TransformerFixture(coarse.Fixture.Template,coarse.Fixture.Value,fineSettings,coarse.Fixture.Rectifier?.Settings);
                cancellation=BeginWorker("Solving the exact same retained transformer at half the maximum step; original accepted trace remains retained.");
                var fine=await Task.Run(()=>fineFixture.Run(cancellation.Token),cancellation.Token);
                _report.Text=coarse.Report()+"\n"+new TransformerRefinement(coarse,fine).Report();
                _status.Text="Explicit refinement differences published; trace and CSV still refer to the original accepted run. No automatic convergence certificate.";
            }
            catch(OperationCanceledException) { _status.Text="Transformer refinement cancelled; original completed run retained."; }
            catch(Exception ex) when(InputError(ex)) { _status.Text="Transformer refinement refused: "+ex.Message; }
            finally { if(cancellation!=null) EndWorker(cancellation); }
        }
        private void PreviewTime()
        {
            if(_run==null) return;
            var sample=_run.AtOrBefore(_time.Value);
            _trace.CursorSeconds=sample.Seconds;
            _readout.ItemsSource=sample.Windings;
            _timeLabel.Text="Actual accepted t="+N(sample.Seconds)+" s; core B="+N(sample.CoreFluxDensityTesla)+" T; shared magnetic field="+N(sample.SharedMagneticJoules)+" J; terminal electric field="+N(sample.ElectricFieldJoules)+" J. Geometry is static; no fictitious field-speed animation.";
        }
        private CancellationTokenSource BeginWorker(string status)
        {
            var cancellation=new CancellationTokenSource();
            _cancellation=cancellation;
            _form.IsEnabled=false;
            _accept.IsEnabled=false;
            _status.Text=status;
            return cancellation;
        }
        private void EndWorker(CancellationTokenSource cancellation)
        {
            _cancellation=null;
            cancellation.Dispose();
            _form.IsEnabled=true;
            _accept.IsEnabled=_reviewed!=null;
        }
        private void LoadConstruction()
        {
            if(_cancellation!=null) return;
            var file=new Microsoft.Win32.OpenFileDialog {Filter="Transformer construction JSON (*.json)|*.json"};
            if(file.ShowDialog(this)!=true) return;
            try
            {
                if(new FileInfo(file.FileName).Length>524288) throw new ArgumentException("Construction file exceeds bounded byte budget.");
                var construction=TransformerConstructionJson.Read(File.ReadAllText(file.FileName));
                Install(construction);
            }
            catch(Exception ex) when(InputError(ex)) { _status.Text="Transformer import refused without changing project: "+ex.Message; }
        }
        private void Export(string name,string filter,Func<string> content)
        {
            if(_cancellation!=null) return;
            try
            {
                string text=content();
                var file=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter=filter};
                if(file.ShowDialog(this)==true) ExpandedComponentCatalogStorage.WriteAtomic(file.FileName,text);
            }
            catch(Exception ex) when(InputError(ex)) { _status.Text="Transformer export refused: "+ex.Message; }
        }
    }
}
