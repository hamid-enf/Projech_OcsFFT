// =====================================================================
// ENF OcsFFT — Core / NumericGuard.cs
// ---------------------------------------------------------------------------
// GPT-F10 (the report's rate-guard item): the old guards tested only
// `<= 0` (or `!(x > 0)`) — but NaN <= 0 is FALSE and +Infinity passes
// every one of them, so a NaN or +Inf sample rate walked straight into
// the analyzers, the generators and the charts, where dt = 1/Fs became
// 0 or NaN and the frequency/time coordinates turned invalid (and the
// `!(x > 0)` half-form rejected NaN but still admitted +Inf). THE LAW:
// a public numeric API boundary rejects non-finite values FIRST —
// NaN, -Infinity and +Infinity are never rates, never frequencies —
// and the rejection happens BEFORE any array allocation or state
// change, naming its own parameter. Charting keeps its own LOCAL copy
// of the condition (the report's layering ask: no Core dependency for
// one condition); Core and the App share THIS one definition.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core
{
    /// <summary>GPT-F10: the finite-positive / finite-non-negative rate
    /// and frequency guards — the ONE definition every Core public API
    /// boundary shares. The exception names the caller's own parameter
    /// (the report's ask: the public APIs must show the correct
    /// parameter in the error).</summary>
    public static class NumericGuard
    {
        /// <summary>Rejects NaN, ±Infinity and anything <= 0 — the
        /// sample-rate / frequency contract (a rate of zero is not a
        /// rate; NaN and +Inf never were). Throws before any allocation
        /// or state change; an optional message preserves a site's own
        /// wording.</summary>
        public static void PositiveFinite(double value, string paramName, string message = null)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0.0)
            {
                if (message == null)
                {
                    throw new ArgumentOutOfRangeException(paramName);
                }
                throw new ArgumentOutOfRangeException(paramName, message);
            }
        }

        /// <summary>Rejects NaN and ±Infinity, admits zero — the
        /// non-negative family (a fold frequency of 0 Hz is a legal
        /// degenerate case; NaN and +Inf never are).</summary>
        public static void NonNegativeFinite(double value, string paramName, string message = null)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0.0)
            {
                if (message == null)
                {
                    throw new ArgumentOutOfRangeException(paramName);
                }
                throw new ArgumentOutOfRangeException(paramName, message);
            }
        }
    }
}
