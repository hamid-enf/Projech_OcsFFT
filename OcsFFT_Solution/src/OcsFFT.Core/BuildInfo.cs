// =====================================================================
// ENF OcsFFT — Core / BuildInfo.cs
// ---------------------------------------------------------------------------
// Single source of truth for the human-readable build tag. Bumped every
// shipped round (see docs/SESSION_LOG.md) so a screenshot or a pasted
// self-test header always identifies the exact build — the lesson of run
// rounds 19/23, where stale binaries and torn copies cost whole rounds.
// The tag is printed by the self-test header and shown in the FFT
// Analyzer title + hint line. It is deliberately manual (no timestamps,
// no git calls at runtime): each round's ship step updates this constant.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core
{
    /// <summary>Build identification (updated per shipped round).</summary>
    public static class BuildInfo
    {
        /// <summary>Human-readable build tag — shown in the UI and the self-test header.</summary>
        public const string Tag = "R112b · 2026-09-19 · device-border build fixes · catch #15 (cross-class private, ambiguous Thread ctor, never-completes event)";

        /// <summary>Phase/stage label for window titles.</summary>
        public const string Stage = "3.7–3.9 · 4.3 · 5.2–5.5";
    }
}
