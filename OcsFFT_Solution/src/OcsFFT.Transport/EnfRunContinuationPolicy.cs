// =====================================================================
// ENF OcsFFT — Transport / EnfRunContinuationPolicy.cs
// ---------------------------------------------------------------------------
// Report remediation (Phase 4, §4.2): ONE named authority for the
// run-continuation decision. Before this class the law lived in two places
// (OnBoardSessionError: wire-loss notices never stop; StopFaultedPlanarRollingIfNeeded:
// store fault always stops, loss budget stops only when opted in) with no
// shared name and no single Decide(facts) entry point.
//
// Binding semantics (unchanged from the R282 runs):
//   * A wire-loss notice on the run's own device NEVER stops the run, even
//     when the operator opted into stop-on-loss. The loss is kept as marked
//     gap(s); the wire-loss policy is independent of the planar budget.
//   * A store fault ALWAYS stops the rolling planar run (the store is
//     poisoned; "keep going" would forge provenance).
//   * Planar rejected+fault events stop the run only when the operator set
//     the loss-stop budget; budget < 1 is clamped to 1.
//   * Everything else keeps the run; no third path may stop it here.
//
// The policy is pure: no I/O, no clock, no globals — Decide(facts) is a
// total function, unit-testable without a board (see §13 self-tests).
// =====================================================================
using System;

namespace Enf.OcsFFT.Transport
{
    public enum RunContinuationAction : byte
    {
        /// <summary>Nothing wrong known; the run continues undimmed.</summary>
        ContinueHealthy = 0,
        /// <summary>Loss was observed and kept as marked gap(s); the run continues degraded and must say so (DEGRADED badge).</summary>
        ContinueDegraded = 1,
        /// <summary>The run must stop now; the caller performs the stop with the reason string.</summary>
        StopRequested = 2
    }

    public readonly struct RunContinuationDecision
    {
        public readonly RunContinuationAction Action;
        /// <summary>Stable machine reason code: none | wire-loss-continuation | store-fault | loss-budget-reached | user-requested</summary>
        public readonly string ReasonCode;
        /// <summary>Human-readable detail (invariant culture). Never empty.</summary>
        public readonly string Reason;

        public RunContinuationDecision(RunContinuationAction action, string reasonCode, string reason)
        {
            Action = action;
            ReasonCode = reasonCode ?? "none";
            Reason = reason ?? reasonCode ?? "none";
        }

        public bool KeepRunning { get { return Action != RunContinuationAction.StopRequested; } }
        public bool Degraded { get { return Action == RunContinuationAction.ContinueDegraded; } }
    }

    /// <summary>Facts the caller already knows; the policy does not discover anything.</summary>
    public struct RunContinuationFacts
    {
        /// <summary>Is a run live right now?</summary>
        public bool Running;
        /// <summary>Does the error/condition belong to the run's own device/session?</summary>
        public bool SameRunDevice;
        /// <summary>Was this condition classified as a wire-loss notice (replay abandoned, reorder window/byte budget, ENFS sequence gap, board STATS drop report)?</summary>
        public bool WireLossNotice;
        /// <summary>Is the planar store faulted?</summary>
        public bool StoreFaulted;
        /// <summary>Did the operator opt into stop-on-loss?</summary>
        public bool LossStopEnabled;
        /// <summary>Rejected + faulted planar frames (the ONLY budgeted events).</summary>
        public long LossEventCount;
        /// <summary>Configured loss budget (clamped to >= 1).</summary>
        public long LossBudget;
        /// <summary>Did the user explicitly request the stop?</summary>
        public bool UserRequestedStop;
    }

    public static class EnfRunContinuationPolicy
    {
        /// <summary>Clamp floor for the loss budget (a configured 0 means 1 — fail-safe, not unlimited).</summary>
        public const long LossBudgetFloor = 1;

        /// <summary>The canonical wire-loss classification. Prefix-matched, ordinal — the same strings the firmware and the replay worker log.</summary>
        public static bool IsWireLossNotice(string message)
        {
            return message != null
                && ((message.StartsWith("RAW UDP packet ", StringComparison.Ordinal)
                        && message.Contains("was unavailable or could not be recovered"))
                    || message.StartsWith("RAW UDP host reorder window exceeded:", StringComparison.Ordinal)
                    || message.StartsWith("RAW UDP host reorder byte budget exceeded:", StringComparison.Ordinal)
                    || message.StartsWith("session ENFS sequence gap", StringComparison.Ordinal)
                    || message.StartsWith("board STATS reports dropped ADC grid samples", StringComparison.Ordinal));
        }

        public static RunContinuationDecision Decide(in RunContinuationFacts facts)
        {
            // A wire-loss notice on the run's own device is kept as marked
            // gap(s); the run CONTINUES, degraded — even with loss-stop on.
            // The wire and the planar budget are independent policies.
            if (facts.Running && facts.SameRunDevice && facts.WireLossNotice)
            {
                return new RunContinuationDecision(RunContinuationAction.ContinueDegraded,
                    "wire-loss-continuation",
                    "wire loss kept as marked gap(s); acquisition continues (wire loss never stops the run)");
            }

            if (facts.UserRequestedStop)
            {
                return new RunContinuationDecision(RunContinuationAction.StopRequested,
                    "user-requested", "stop requested by the user");
            }

            // A faulted store is poisoned: no honest continuation exists.
            if (facts.StoreFaulted)
            {
                return new RunContinuationDecision(RunContinuationAction.StopRequested,
                    "store-fault", "the planar store faulted; the run cannot continue honestly");
            }

            // Planar rejected/fault budget — only when the operator opted in.
            long budget = facts.LossBudget < LossBudgetFloor ? LossBudgetFloor : facts.LossBudget;
            if (facts.LossStopEnabled && facts.LossEventCount >= budget)
            {
                return new RunContinuationDecision(RunContinuationAction.StopRequested,
                    "loss-budget-reached",
                    "loss budget reached (" + facts.LossEventCount
                    + " event(s) >= budget " + budget + ")");
            }

            return new RunContinuationDecision(RunContinuationAction.ContinueHealthy,
                "none", "no continuation condition");
        }
    }
}
