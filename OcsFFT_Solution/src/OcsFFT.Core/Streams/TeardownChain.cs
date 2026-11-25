// =====================================================================
// ENF OcsFFT — Core / Streams / TeardownChain.cs
// ---------------------------------------------------------------------------
// GPT-F06 (the external audit's lifecycle item — the half-open half): the
// teardown used to be a sequence of joins whose TIMEOUTS were logged and
// then RACED PAST. The report's own catches, all closed by this machine:
//   * the drain join's 2 s timeout logged and continued — the
//     pump/stages/taps were then disposed UNDER a drain still pulling
//     them (the resource-after-dispose class);
//   * the trigger task was waited AFTER the pump disposal — a capture in
//     flight while the pump died under it;
//   * previous.Wait(8000) was swallowed and device.Stop() ran on a port
//     the previous teardown chain still owned;
//   * a timeout was silently treated as "the worker is dead".
//
// THE LAW: an ordered chain of borrower stages. Each stage's disposal
// runs ONLY after its borrower's REAL exit — ANNOUNCED, never assumed
// (the report's explicit join state: a TaskCompletionSource the borrower
// sets in its finally, not a Thread reference + hope). A bounded wait
// that times out PARKS the chain: the fault is NAMED (the UI line + the
// diagnostics dump), new runs are HELD (the run gate reads the chain),
// and nothing the stuck borrower still reads is disposed under it. The
// walk resumes the moment the borrower actually leaves — a timeout is
// never "the worker is dead". Every OnExited fires EXACTLY ONCE however
// many times Advance is called, from however many threads.
// =====================================================================

using System;
using System.Threading.Tasks;

namespace Enf.OcsFFT.Core.Streams
{
    /// <summary>The teardown state machine (GPT-F06). The states are the
    /// report's own vocabulary; the walk is resumable: a parked chain
    /// completes when its borrower finally exits.</summary>
    public sealed class TeardownChain
    {
        /// <summary>Running (the borrowers own their resources) ->
        /// StopRequested (the UI asked; the walk may start) ->
        /// FaultedStopping (a stage's bounded wait timed out — the PARK:
        /// named, held, resumable) -> Completed (every borrower exited
        /// and every action ran).</summary>
        public enum ChainState
        {
            Running = 0,
            StopRequested = 1,
            FaultedStopping = 2,
            Completed = 3
        }

        /// <summary>One borrower stage: the BOUNDED wait for its real
        /// exit (re-callable — a parked stage returns true once the
        /// borrower finally leaves; a thrown wait counts as exited: a
        /// crashed borrower cannot borrow anymore), the action that runs
        /// EXACTLY ONCE after that exit (the disposal of what only this
        /// stage's borrower still read), and the fault callback for a
        /// timeout at THIS stage (the diagnostics dump + the UI
        /// line).</summary>
        public sealed class Stage
        {
            public readonly string Name;
            public readonly Func<bool> WaitExit;
            public readonly Action OnExited;
            public readonly Action OnFault;

            public Stage(string name, Func<bool> waitExit, Action onExited, Action onFault)
            {
                if (string.IsNullOrEmpty(name)) throw new ArgumentNullException("name");
                if (waitExit == null) throw new ArgumentNullException("waitExit");
                Name = name;
                WaitExit = waitExit;
                OnExited = onExited ?? delegate { };
                OnFault = onFault ?? delegate { };
            }
        }

        private readonly object _gate = new object();
        private readonly Stage[] _stages;
        private int _next;   // the advance cursor (guarded — the exactly-once law's own index)
        private volatile ChainState _state = ChainState.Running;
        private string _faultStage = "";   // written under _gate; read only when the volatile state says FaultedStopping
        private readonly TaskCompletionSource<bool> _completed = new TaskCompletionSource<bool>();

        public TeardownChain(params Stage[] stages)
        {
            if (stages == null || stages.Length == 0)
            {
                throw new ArgumentException("A teardown chain needs at least one stage.");
            }
            _stages = (Stage[])stages.Clone();
        }

        /// <summary>The chain's state — a volatile read: the UI thread
        /// never blocks on the walk's lock, however long a stage's
        /// disposal runs.</summary>
        public ChainState State { get { return _state; } }

        /// <summary>True when every stage's borrower exited and its
        /// action ran — the run gate's own bit (a parked chain is NOT
        /// complete: new runs are held).</summary>
        public bool Completed { get { return _state == ChainState.Completed; } }

        /// <summary>True while a stage's bounded wait has timed out and
        /// the chain is parked on that borrower's real exit.</summary>
        public bool FaultedStopping { get { return _state == ChainState.FaultedStopping; } }

        /// <summary>The parked stage's name ("" when not parked).</summary>
        public string FaultStage
        {
            get { return _state == ChainState.FaultedStopping ? _faultStage : ""; }
        }

        /// <summary>Completes when the chain does (the restart hooks and
        /// the run gate may wait it).</summary>
        public Task CompletionTask { get { return _completed.Task; } }

        /// <summary>The UI's own stop — the machine's opening transition.
        /// Idempotent; a parked or completed chain ignores it. NEVER
        /// waits: the UI thread stays free (the walk owns every
        /// wait).</summary>
        public void RequestStop()
        {
            lock (_gate)
            {
                if (_state == ChainState.Running) _state = ChainState.StopRequested;
            }
        }

        /// <summary>THE WALK: from the current cursor, wait each stage's
        /// borrower (bounded) and run its action on the real exit. A
        /// timeout parks the chain at that stage — FaultedStopping, the
        /// fault callback fires, false returns; the CALLER then waits the
        /// borrower's real exit (unbounded, on its own background
        /// thread) and calls Advance again: the parked stage passes the
        /// moment the borrower actually leaves. All stages done:
        /// Completed, the completion task fires, true returns. Safe from
        /// any thread, any number of calls — every OnExited fires
        /// EXACTLY ONCE (the cursor advances under the gate, the action
        /// runs inside it).</summary>
        public bool Advance()
        {
            while (true)
            {
                Stage stage;
                lock (_gate)
                {
                    if (_state == ChainState.Completed) return true;
                    stage = _stages[_next];
                }
                bool exited;
                try
                {
                    exited = stage.WaitExit();   // bounded — the park's own bound
                }
                catch (Exception)
                {
                    exited = true;   // a crashed/faulted borrower is GONE — it cannot borrow anymore
                }
                if (!exited)
                {
                    bool fireFault = false;
                    lock (_gate)
                    {
                        if (_state != ChainState.Completed)
                        {
                            // _faultStage FIRST, the volatile state LAST — the
                            // reader's acquire on _state then sees the name
                            fireFault = _state != ChainState.FaultedStopping;   // one fault per park, however many walks timed out
                            _faultStage = stage.Name;
                            _state = ChainState.FaultedStopping;
                        }
                    }
                    if (fireFault) stage.OnFault();   // outside the gate — it dumps, logs and dispatches
                    return false;
                }
                lock (_gate)
                {
                    if (_state == ChainState.Completed) return true;   // a concurrent walk finished it
                    stage.OnExited();   // inside the gate: the exactly-once law
                    _next++;
                    if (_next >= _stages.Length)
                    {
                        _faultStage = "";
                        _state = ChainState.Completed;
                        _completed.TrySetResult(true);
                        return true;
                    }
                    if (_state == ChainState.FaultedStopping)
                    {
                        _faultStage = "";
                        _state = ChainState.StopRequested;   // the parked walk resumed
                    }
                }
            }
        }
    }
}
