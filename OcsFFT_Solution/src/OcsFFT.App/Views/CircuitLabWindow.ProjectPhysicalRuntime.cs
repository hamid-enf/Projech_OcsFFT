using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private ProjectPhysicalSession _projectPhysicalSession;
        private ProjectPhysicalRun _projectPhysicalAccepted;
        private bool HasProjectPhysicalNetwork => _physicalParts.Count>0||_graph.Components.Any(c=>ProjectPhysicalPart.IsDefinition(c.Definition));
        private async Task PlayProjectPhysical()
        {
            try
            {
                // A paused tick may still own the current cancellation source
                // on its worker. Do not replace/dispose it until that tick exits.
                if(_runtimeBusy) throw new ArgumentException("Wait for the current physical step to finish before resuming.");
                if(_runtimeStepSource) throw new ArgumentException("A legacy implicit step source cannot modify a retained physical network. Edit its actual finite-output source timeline explicitly.");
                double rate=RuntimeNumber(RuntimeRateBox.Text);
                if(rate<=0) throw new ArgumentException("Positive physical seconds per wall second required.");
                var snapshot=SnapshotBenchDocument();
                foreach(var owner in snapshot.PhysicalParts.Ids)
                    if(!CircuitLabScope.Includes(snapshot.PhysicalParts.Require(owner).Construction().Analog))
                        throw new ArgumentException(CircuitLabScope.DeferredReason+" Saved digital records remain intact, but are not active in this analog workflow.");
                if(_projectPhysicalSession!=null)
                {
                    if(!_projectPhysicalSession.Matches(snapshot)) throw new ArgumentException("Physical trajectory differs from the current main document. Reset before starting a new physical history.");
                    if(_projectPhysicalSession.State==PhysicalAssemblySessionState.Completed) throw new ArgumentException("Physical record is complete. Reset explicitly before replaying; no hidden periodic reset is performed.");
                    // BUG-07: never Dispose a CTS a worker may still hold —
                    // the token would throw ObjectDisposedException inside
                    // AdvanceUntil and be swallowed as FAULT MAIN PHYSICAL.
                    // An unreferenced CTS is reclaimed by the GC safely.
                    _runtimeCancellation=new CancellationTokenSource();
                    _projectPhysicalSession.Play();
                    _runtimePaused=false;
                    _runtimeRate=rate;
                    _runtimeLastWall=_runtimeWall.Elapsed.TotalSeconds;
                    _runtimeWall.Start();
                    _runtimeTimer.Start();
                    RuntimeClockText.Text="RUNNING · retained physical history resumed at "+_projectPhysicalSession.Time.ToString("G9",CultureInfo.InvariantCulture)+" s";
                    return;
                }
            _runtimeCancellation?.Cancel();
            // BUG-07: no Dispose here either — a still-running worker keeps
            // the old token; disposing it under the worker's feet turns a
            // normal cancel into a swallowed ObjectDisposedException.
            _runtimeCancellation=new CancellationTokenSource();
                var token=_runtimeCancellation.Token;
                int epoch=_runtimeEpoch;
                _runtimeBusy=true;
                _runtimePaused=false;
                _runtimeSession=null;
                _runtimeLastPublished=null;
                _scene.PhysicalPublication=null;
                _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                RuntimeClockText.Text="INITIALIZING MAIN PHYSICAL · actual graph, retained component states and explicit initial conditions…";
                var physical=await Task.Run(()=> {
                    token.ThrowIfCancellationRequested();
                    return new ProjectPhysicalSession(snapshot);
                },token);
                if(epoch!=_runtimeEpoch) return;
                _projectPhysicalSession=physical;
                if(_runtimePaused)
                {
                    physical.Pause();
                    RuntimeClockText.Text="PAUSED · retained physical initial conditions; no initial current receipt";
                    return;
                }
                physical.Play();
                _runtimeRate=rate;
                _runtimeRequested=0;
                _runtimeLastWall=0;
                _runtimeWall.Restart();
                _runtimeTimer.Start();
                RuntimeClockText.Text="RUNNING MAIN PHYSICAL · finite retained record "+physical.EndSeconds.ToString("G6",CultureInfo.InvariantCulture)+" s. Step/duration/initials come from MAIN physical settings; legacy DC/ambient/continuous controls are not substituted.";
                StatusLine.Text="Main Play now advances actual retained shared nodal/state equations. No precomputed playback and no omitted unsupported component. Pause preserves accepted electrical, thermal, mechanical and hybrid state.";
            }
            catch(OperationCanceledException)
            {
                RuntimeClockText.Text="Physical initialization cancelled; no trial state published.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                LabLogException(ex);
                InvalidateRuntime("Main physical start refused");
                RuntimeClockText.Text="REFUSED MAIN PHYSICAL · "+ex.Message;
                ResultBox.Text=ex.Message;
            }
            finally { _runtimeBusy=false; RefreshRuntimeSchedule(); }
        }
        private async Task TickProjectPhysical()
        {
            var session=_projectPhysicalSession;
            if(session==null||_runtimeBusy||_runtimePaused) return;
            int epoch=_runtimeEpoch;
            var token=_runtimeCancellation.Token;
            double wall=_runtimeWall.Elapsed.TotalSeconds;
            _runtimeRequested=Math.Min(session.EndSeconds,_runtimeRequested+Math.Max(0,wall-_runtimeLastWall)*_runtimeRate);
            _runtimeLastWall=wall;
            double target=_runtimeRequested;
            _runtimeBusy=true;
            try
            {
                int accepted=await Task.Run(()=>session.AdvanceUntil(target,.02,token),token);
                if(epoch!=_runtimeEpoch) return;
                if(_runtimePaused) session.Pause();
                if(accepted>0) PublishProjectPhysicalPrefix(session);
                if(session.State==PhysicalAssemblySessionState.Completed)
                {
                    _runtimeTimer.Stop();
                    _runtimeWall.Stop();
                }
                RuntimeClockText.Text=session.State.ToString().ToUpperInvariant()+" MAIN PHYSICAL · t="+session.Time.ToString("G9",CultureInfo.InvariantCulture)
                    +" / "+session.EndSeconds.ToString("G6",CultureInfo.InvariantCulture)+" s · "+session.AcceptedSteps+" accepted steps · requested "
                    +_runtimeRate.ToString("G4",CultureInfo.InvariantCulture)+" sim s/wall s · behind "+Math.Max(0,target-session.Time).ToString("G5",CultureInfo.InvariantCulture)
                    +" s · nonlinear recovery subdivision, NOT LTE control";
            }
            catch(OperationCanceledException)
            {
                if(epoch!=_runtimeEpoch) return;
                session.Pause();
                try { PublishProjectPhysicalPrefix(session); }
                catch(Exception publication) { LabLogException(publication); _scene.PhysicalPublication=null; }
                RuntimeClockText.Text="PAUSED MAIN PHYSICAL · last accepted t="+session.Time.ToString("G9",CultureInfo.InvariantCulture)+" s; cancelled trial discarded, accepted state retained";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                if(epoch!=_runtimeEpoch) return;
                _runtimeTimer.Stop();
                _runtimeWall.Stop();
                try { PublishProjectPhysicalPrefix(session); }
                catch(Exception publication) { LabLogException(publication); _scene.PhysicalPublication=null; }
                LabLogException(ex);
                RuntimeClockText.Text="FAULT MAIN PHYSICAL · accepted prefix ends at "+session.Time.ToString("G9",CultureInfo.InvariantCulture)+" s. "+ex.Message;
                ResultBox.Text=ex.Message+"\nOnly the last accepted prefix remains available. Failed trial states are not displayed or exported as completed trajectories.";
            }
            finally { _runtimeBusy=false; RefreshRuntimeSchedule(); }
        }
        private void PublishProjectPhysicalPrefix(ProjectPhysicalSession session)
        {
            if(!session.Matches(SnapshotBenchDocument())) throw new InvalidOperationException("Actual main document changed; stale physical publication refused.");
            var accepted=session.Snapshot();
            _projectPhysicalAccepted=accepted;
            _scene.PhysicalPublication=accepted;
            _scene.PhysicalPublicationIndex=accepted.Samples.Count-1;
            _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
            PublishPhysicalBenchReadbacks(accepted);

            if(accepted.Samples.Count>1)
            {
                var sample=accepted.Samples.Last();
                double maximum=sample.TerminalCurrents.Count==0?0:sample.TerminalCurrents.Values.Max(v=>Math.Abs(v));
                RuntimeBalanceText.Text=(accepted.IsComplete?"COMPLETE physical record":"ACCEPTED physical prefix")+" · "+sample.Seconds.ToString("G9",CultureInfo.InvariantCulture)+" s · max |actual pin current| "+maximum.ToString("G6",CultureInfo.InvariantCulture)+" A. Export all-terminal KCL/work for represented balance; this is not continuous energy certification.";
            }
        }
        private void PublishPhysicalBenchReadbacks(ProjectPhysicalRun accepted)
        {
            var snapshot=SnapshotBenchDocument();
            if(!accepted.Matches(snapshot)) throw new ArgumentException("Stale physical bench readback refused.");
            if(accepted.Samples.Count<2) return;
            if(snapshot.DcSupply.Channels.Any(c=>c.Connected))
            {
                var displayed=snapshot.DcSupply.Clone();
                ProjectPhysicalBenchReadback.Supply(snapshot,accepted,displayed);
                // Readback trips describe next-interval accepted memory. Never mutate
                // the authoritative supply trip and thereby rewrite run identity.
                _scene.DcSupply=displayed;
                _scene.RefreshSupplyDisplays();
                var c=displayed.Channel(SupplyChannelNumber);
                SupplyReadback.Text="PHYSICAL ACCEPTED ENDPOINT · CH "+c.Number+" · "+c.Mode+" · "+c.Trip+"\n"
                    +(c.HasReadback?c.MeasuredVoltage.ToString("G8",CultureInfo.InvariantCulture)+" V   "+c.MeasuredCurrent.ToString("G8",CultureInfo.InvariantCulture)+" A":"No connected channel receipt");
            }
            if(_scope.HasTips&&!_scope.Hold)
            {
                try
                {
                    var frame=ProjectPhysicalBenchReadback.Scope(snapshot,accepted);
                    _scope.Accept(frame);
                    if(frame.Ok&&ScopeFollowDisplayCheck.IsChecked==true) _scope.FitCapturedVoltages();
                    RenderScopeFrame();
                    _scene.RefreshScopeDisplay();
                }
                catch(ArgumentException ex)
                {
                    _scope.Invalidate();
                    RenderScopeFrame();
                    _scene.RefreshScopeDisplay();
                    ScopeStatusText.Text="PHYSICAL receiver capture refused: "+ex.Message;
                }
            }
            else if(!_scope.HasTips) ScopeStatusText.Text="MAIN PHYSICAL · no scope electrodes attached; actual finite infrastructure receipts remain available.";
        }
        private void PauseProjectPhysical()
        {
            _runtimePaused=true;
            _runtimeTimer.Stop();
            _runtimeWall.Stop();
            _runtimeCancellation?.Cancel();
            if(!_runtimeBusy) _projectPhysicalSession?.Pause();
            RuntimeClockText.Text="PAUSING MAIN PHYSICAL · accepted state is retained; an in-flight trial is cancelled before commit";
        }
        private void OnExportProjectPhysicalRuntime(object sender,RoutedEventArgs e)
        {
            try
            {
                var run=RequireProjectPhysicalAccepted();
                var dialog=new Microsoft.Win32.SaveFileDialog {FileName=run.IsComplete?"main-physical-complete.csv":"main-physical-accepted-prefix.csv",Filter="Actual main receipts (*.csv)|*.csv"};
                if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,"# "+(run.IsComplete?"COMPLETE retained physical record":"ACCEPTED PREFIX ONLY; not complete")+"\n"+run.Csv());
            }
            catch(Exception ex) { ResultBox.Text="Physical runtime export refused: "+ex.Message; }
        }
        private void OnReviewProjectPhysicalRuntime(object sender,RoutedEventArgs e)
        {
            try
            {
                var run=RequireProjectPhysicalAccepted();
                ResultBox.Text=(run.IsComplete?"COMPLETE physical record\n":"ACCEPTED PREFIX ONLY\n")+ProjectPhysicalConservation.Analyze(run).Describe();
            }
            catch(Exception ex) { ResultBox.Text="Physical runtime receipt refused: "+ex.Message; }
        }
        private ProjectPhysicalRun RequireProjectPhysicalAccepted()
        {
            var run=_projectPhysicalAccepted??throw new ArgumentException("No retained main-physical accepted history. Start and pause the main physical trajectory first.");
            if(!run.Matches(SnapshotBenchDocument())) throw new ArgumentException("Accepted history no longer matches actual main document.");
            if(run.Samples.Count<2) throw new ArgumentException("Initial conditions alone contain no accepted current/work interval.");
            return run;
        }
    }
}
