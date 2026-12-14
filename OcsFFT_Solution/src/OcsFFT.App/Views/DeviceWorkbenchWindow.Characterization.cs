using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Semiconductors;

namespace Enf.OcsFFT.App.Views
{
    internal sealed partial class DeviceWorkbenchWindow
    {
        private DeviceDcSweep _sweep;
        private void AddCharacterizationActions(Panel panel)
        {
            var sweep=MakeButton("Run 41-point loaded DC sweep");
            var export=MakeButton("Export loaded DC sweep…");
            var refine=MakeButton("Run explicit half-step comparison");
            var differential=MakeButton("Export local analytic differentials…");
            var pins=MakeButton("Inspect physical terminal binding");
            panel.Children.Add(differential);
            panel.Children.Add(pins);
            differential.Click+=(s,e)=>Export("device-local-differentials.csv","CSV (*.csv)|*.csv",()=> {
                var run=RequireRun();
                var sample=run.AtOrBefore(_cursor.Value).Devices[0];
                var inspection=new DeviceDifferentialInspection(RequireReview().Model,sample);
                _report.Text=inspection.Report();
                return inspection.Csv();
            });
            pins.Click+=(s,e)=>InspectPins();
            panel.Children.Add(sweep);
            panel.Children.Add(export);
            panel.Children.Add(refine);
            sweep.Click+=async (s,e)=>await SweepAsync();
            refine.Click+=async (s,e)=>await RefineAsync();
            export.Click+=(s,e)=>Export("device-loaded-dc-sweep.csv","CSV (*.csv)|*.csv",()=> {
                if(_sweep==null) throw new ArgumentException("Complete the loaded DC sweep for current reviewed inputs first.");
                return _sweep.Csv();
            });
        }
        private void InspectPins()
        {
            if(_cancellation!=null) return;
            try
            {
                var experiment=RequireReview();
                var rows=new System.Collections.Generic.List<object>();
                foreach(var pin in experiment.Package.Pins)
                    rows.Add(new {
                        pin.Label,Terminal=experiment.Model.TerminalNames[pin.TerminalIndex],
                        AnchorX=pin.Anchor.X,AnchorY=pin.Anchor.Y,AnchorZ=pin.Anchor.Z,
                        EndX=pin.End.X,EndY=pin.End.Y,EndZ=pin.End.Z,pin.WidthMetres,pin.ThicknessMetres,
                        ExposedLengthMetres=pin.Anchor.Distance(pin.End)
                    });
                var grid=new DataGrid {ItemsSource=rows,AutoGenerateColumns=true,IsReadOnly=true,CanUserAddRows=false};
                var panel=new DockPanel {Margin=new System.Windows.Thickness(10)};
                var notice=Note("Explicit educational front-view SI geometry. No standard package or manufacturer ordering-code association. Pin colors: terminal 0 orange, terminal 1 green, terminal 2 blue. No inferred pin-number fallback.");
                DockPanel.SetDock(notice,Dock.Top);
                panel.Children.Add(notice);
                panel.Children.Add(grid);
                new System.Windows.Window {
                    Owner=this,Title="Independent physical terminal binding",Width=1100,Height=400,Content=panel,
                    WindowStartupLocation=System.Windows.WindowStartupLocation.CenterOwner
                }.ShowDialog();
            }
            catch(Exception ex) when(InputError(ex)) { _status.Text="Physical binding inspection refused: "+ex.Message; }
        }
        private async Task SweepAsync()
        {
            if(_reviewed==null||_cancellation!=null) return;
            var experiment=_reviewed;
            var cancellation=BeginWorker("Solving 41 independent loaded DC equilibria, from the explicit low input to high input.");
            try
            {
                var sweep=await Task.Run(()=>DeviceDcSweep.Run(experiment,experiment.Fixture.InputLowVolts,experiment.Fixture.InputHighVolts,41,cancellation.Token),cancellation.Token);
                _sweep=sweep;
                _report.Text=Describe(experiment)+sweep.Report();
                _status.Text="Loaded DC sweep completed; transient history remains separate. No switching calibration inferred.";
            }
            catch(OperationCanceledException) { _status.Text="DC sweep cancelled; partial points not published as complete."; }
            catch(Exception ex) when(InputError(ex)) { _status.Text="DC sweep refused: "+ex.Message; }
            finally { EndWorker(cancellation); }
        }
        private async Task RefineAsync()
        {
            if(_run==null||_cancellation!=null) return;
            var coarse=_run;
            var options=coarse.Options;
            CancellationTokenSource cancellation=null;
            try
            {
                var fineOptions=new DeviceSolveOptions(options.MaximumStepSeconds*.5,options.DurationSeconds,
                    Math.Min(options.MinimumStepSeconds,options.MaximumStepSeconds*.5),options.ResidualToleranceAmps,
                    options.MaximumNewtonVoltageStep,options.MaximumNewtonIterations,options.MaximumBacktracks,options.MaximumAcceptedSteps,options.VoltageToleranceVolts);
                cancellation=BeginWorker("Solving the exact retained circuit with half the maximum step; original accepted history remains unchanged.");
                var fine=await Task.Run(()=>DeviceTransient.Run(coarse.Circuit,fineOptions,cancellation.Token),cancellation.Token);
                var comparison=new DeviceRefinementComparison(coarse,fine);
                _report.Text=coarse.Report()+"\n"+comparison.Report();
                _status.Text="Explicit refinement differences published. Trace, cursor and terminal CSV still reference the original run.";
            }
            catch(OperationCanceledException) { _status.Text="Refinement cancelled; original completed run is retained."; }
            catch(Exception ex) when(InputError(ex)) { _status.Text="Refinement refused: "+ex.Message; }
            finally { if(cancellation!=null) EndWorker(cancellation); }
        }
        private CancellationTokenSource BeginWorker(string status)
        {
            var cancellation=new CancellationTokenSource();
            _cancellation=cancellation;
            _editor.IsEnabled=false;
            _create.IsEnabled=false;
            _solve.IsEnabled=false;
            _status.Text=status;
            return cancellation;
        }
        private void EndWorker(CancellationTokenSource cancellation)
        {
            _cancellation=null;
            cancellation.Dispose();
            _editor.IsEnabled=true;
            _create.IsEnabled=true;
            _solve.IsEnabled=_reviewed!=null;
        }
    }
}
