// =====================================================================
// ENF OcsFFT — Core / Ui / DetachModel.cs
// ---------------------------------------------------------------------------
// Stage 7.0: the state machine behind the detachable chart host — a chart
// is either docked in its window or floating in its own window. Requests
// that do not match the state are ignored (guarded, never thrown) — the
// UI drives this from button clicks and window-close events.
// Verified by mirror70 before the C#.
// =====================================================================

namespace Enf.OcsFFT.Core.Ui
{
    /// <summary>Where a chart currently lives.</summary>
    public enum DetachState
    {
        /// <summary>In its instrument window (normal).</summary>
        Docked = 0,
        /// <summary>In its own floating window.</summary>
        Floating = 1
    }

    /// <summary>The docked/floating state machine (guarded transitions).</summary>
    public sealed class DetachModel
    {
        /// <summary>Current state.</summary>
        public DetachState State { get; private set; }

        /// <summary>Successful detach transitions so far (for tests/telemetry).</summary>
        public int DetachCount { get; private set; }

        /// <summary>Successful dock transitions so far.</summary>
        public int DockCount { get; private set; }

        public bool IsDocked { get { return State == DetachState.Docked; } }
        public bool IsFloating { get { return State == DetachState.Floating; } }

        /// <summary>Dock -> floating; ignored when already floating.</summary>
        public void Detach()
        {
            if (State != DetachState.Docked) return;
            State = DetachState.Floating;
            DetachCount++;
        }

        /// <summary>Floating -> docked (the detach button's window, or its close); ignored when already docked.</summary>
        public void Dock()
        {
            if (State != DetachState.Floating) return;
            State = DetachState.Docked;
            DockCount++;
        }
    }
}
