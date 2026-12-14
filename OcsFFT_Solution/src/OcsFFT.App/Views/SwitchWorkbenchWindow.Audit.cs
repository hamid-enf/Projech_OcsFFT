using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed partial class SwitchWorkbenchWindow
    {
        private void AddAuditActions()
        {
            var contactDwells=new Button {Content="Export exact contact dwells…",Margin=new Thickness(4)};
            var poleDwells=new Button {Content="Export simultaneous closures…",Margin=new Thickness(4)};
            var metrics=new Button {Content="Export sampled metrics…",Margin=new Thickness(4)};
            var refine=new Button {Content="Compare explicit half-step run",Margin=new Thickness(4)};
            var inspect=new Button {Content="Inspect contacts at preview time",Margin=new Thickness(4)};
            _actions.Children.Add(contactDwells);
            _actions.Children.Add(poleDwells);
            _actions.Children.Add(metrics);
            _actions.Children.Add(refine);
            _actions.Children.Add(inspect);
            contactDwells.Click+=(s,e)=>Export("switch-contact-dwells.csv","CSV (*.csv)|*.csv",()=>Audit().ContactsCsv());
            poleDwells.Click+=(s,e)=>Export("switch-pole-closures.csv","CSV (*.csv)|*.csv",()=>Audit().PolesCsv());
            metrics.Click+=(s,e)=>Export("switch-sampled-metrics.csv","CSV (*.csv)|*.csv",()=>new SwitchTraceMetrics(RequireRun()).Csv());
            refine.Click+=async (s,e)=>await RefineAsync();
            inspect.Click+=(s,e)=>InspectPreviewContacts();
        }
        private SwitchPlanAudit Audit()
        {
            var document=RequireReview();
            return new SwitchPlanAudit(document.Plan,document.Settings.DurationSeconds);
        }
        private void InspectPreviewContacts()
        {
            if(_cancellation!=null) return;
            try
            {
                var document=RequireReview();
                var plan=document.Plan;
                double time=_time.Value;
                var states=plan.Model.Routes.Select(route=>new {
                    route.Id,
                    route.Pole,
                    route.CommonPin,
                    route.ThrowPin,
                    PreviewSeconds=time,
                    LeftClosed=plan.ClosedAt(route.Id,time),
                    RightClosed=plan.ClosedAt(route.Id,time,true),
                    LeftResistanceOhms=plan.Model.Resistance(plan.ClosedAt(route.Id,time),document.Settings.AmbientCelsius),
                    KinematicPosition=plan.PositionAt(route.Pole,time),
                    LastEdge=plan.Edges.LastOrDefault(edge=>edge.RouteId==route.Id&&edge.Seconds<time)?.Seconds,
                    NextEdge=plan.Edges.FirstOrDefault(edge=>edge.RouteId==route.Id&&edge.Seconds>=time)?.Seconds
                }).ToList();
                var grid=ReadOnlyGrid();
                grid.ItemsSource=states;
                var panel=new DockPanel {Margin=new Thickness(10)};
                var notice=new TextBlock {
                    Text="Retained contact plan inspection only. Left and right limits differ at an exact event. These rows are not accepted circuit voltages/currents, and moving actuator position does not certify closure.",
                    TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)
                };
                DockPanel.SetDock(notice,Dock.Top);
                panel.Children.Add(notice);
                panel.Children.Add(grid);
                new Window {
                    Owner=this,Title="Switch contact plan at preview time",Width=1050,Height=420,
                    MinWidth=600,MinHeight=250,WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=panel
                }.ShowDialog();
            }
            catch(Exception ex) when(IsInputFailure(ex)) { _status.Text="Contact inspection refused: "+ex.Message; }
        }
        private async Task RefineAsync()
        {
            if(_cancellation!=null) return;
            CancellationTokenSource cancellation=null;
            try
            {
                var coarse=RequireRun();
                var settings=coarse.Compilation.Settings;
                var fineSettings=new SwitchExperimentSettings(settings.Load,settings.SupplyVolts,settings.SourceResistance,
                    settings.LoadResistance,settings.StorageValue,settings.BleederResistance,settings.AmbientCelsius,
                    settings.StepSeconds*.5,settings.DurationSeconds,settings.Method);
                var fineCompilation=new SwitchCircuitCompilation(coarse.Compilation.Plan,fineSettings);
                cancellation=new CancellationTokenSource();
                _cancellation=cancellation;
                _editor.IsEnabled=false;
                _runButton.IsEnabled=false;
                _status.Text="Explicit half-step comparison running; original accepted run is retained unchanged.";
                var fine=await Task.Run(()=>fineCompilation.Run(cancellation.Token),cancellation.Token);
                var comparison=new SwitchRefinementComparison(coarse,fine);
                _report.Text=coarse.Report()+"\n"+comparison.Report();
                _status.Text="Half-step differences published. No automatic convergence or manufacturer-accuracy claim. CSV trace and 3D cursor still refer to the original run.";
            }
            catch(OperationCanceledException)
            {
                _status.Text="Half-step comparison cancelled; original completed run remains available.";
            }
            catch(Exception ex) when(IsInputFailure(ex))
            {
                _status.Text="Refinement refused: "+ex.Message;
            }
            finally
            {
                if(cancellation!=null)
                {
                    _cancellation=null;
                    cancellation.Dispose();
                    _editor.IsEnabled=true;
                    _runButton.IsEnabled=_review!=null;
                }
            }
        }
    }
}
