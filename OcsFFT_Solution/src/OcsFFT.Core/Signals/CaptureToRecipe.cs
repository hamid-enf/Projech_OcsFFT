// =====================================================================
// Enf.OcsFFT — Core / Signals / CaptureToRecipe.cs
// ---------------------------------------------------------------------------
// R166 (Epoch 4.7, gap G11): CAPTURE -> AWG ONE-CLICK REPLAY. "Our
// Signal Lab loads a capture for inspection only; the Arb Editor takes
// WAV/CSV — no .enfcap -> play path" (the PicoScope/AD3 gap). Pinned
// by mirror_r166.py (11/11, written BEFORE this file).
//
// THE PARAMETRIC PATH (our differentiator — the competitors only copy
// samples): a .enfcap recorded FROM a recipe carries its own
// SourceParams (OnSaveCapture writes SourceType = "recipe/" + kind and
// SourceParams = recipe.ToDict()); the one-click restores THE RECIPE
// ITSELF — exact, parametric replay on the deterministic seeded
// engines — instead of a dead sample table. Honesty guards, all
// mirror-pinned: SourceType must be "recipe/<kind>", the dict must
// carry an EXPLICIT "kind" key, the restored kind must MATCH the
// SourceType suffix, and the restored recipe must Validate — any miss
// falls through to the sample path (never a silent semantic loss; the
// samples still replay).
//
// THE SAMPLE PATH: an Arbitrary recipe — Table = the capture's samples
// (a CLONE, not a reference), fs = the capture's fs. The honest cap:
// 1,000,000 samples (the R160 arb-table anchor, the largest scan
// arb); above that REFUSED with the message — never a silent
// decimation (the no-silent-loss rule).
// =====================================================================

using System;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The capture-to-AWG bridge: one click, two honest
    /// paths (the parametric recipe or the sample table).</summary>
    public static class CaptureToRecipe
    {
        /// <summary>The arb-table anchor (R160): the largest table the
        /// scan's AWGs hold. A bigger capture is refused, never
        /// silently decimated.</summary>
        public const int MaxTableSamples = 1000000;

        /// <summary>Build the replay recipe from a capture. Throws
        /// InvalidOperationException with a plain-language message for
        /// a null capture, empty samples, or fs &lt;= 0.
        /// parametricReplay is true when the ORIGINAL recipe was
        /// restored (exact regeneration); false for the Arbitrary
        /// sample-table path.</summary>
        public static SignalRecipe FromCapture(CaptureData capture, out bool parametricReplay)
        {
            if (capture == null)
                throw new InvalidOperationException("No capture loaded.");
            if (capture.Samples == null || capture.Samples.Length == 0)
                throw new InvalidOperationException("The capture holds no samples.");
            if (double.IsNaN(capture.SampleRateHz) || double.IsInfinity(capture.SampleRateHz) || capture.SampleRateHz <= 0)
                throw new InvalidOperationException("The capture sample rate must be positive and finite.");

            // ---- the parametric path: restore the recipe itself -------
            if (!string.IsNullOrEmpty(capture.SourceType)
                && capture.SourceType.StartsWith("recipe/", StringComparison.Ordinal)
                && capture.SourceParams != null
                && capture.SourceParams.ContainsKey("kind"))
            {
                SignalRecipe restored = SignalRecipe.FromDict(capture.SourceParams);
                if (restored.Kind.ConfigValue() == capture.SourceType.Substring("recipe/".Length)
                    && restored.Validate() == null)
                {
                    parametricReplay = true;
                    return restored;
                }
                // Any miss falls through to the sample path — honest:
                // the samples still replay, nothing is invented.
            }

            // ---- the sample path: the table IS the capture ------------
            if (capture.Samples.Length > MaxTableSamples)
            {
                throw new InvalidOperationException("The capture holds " + capture.Samples.Length
                    + " samples; the AWG table holds " + MaxTableSamples
                    + " (the arb anchor). Trim or decimate the capture first - never silent.");
            }
            var table = new double[capture.Samples.Length];
            Array.Copy(capture.Samples, table, table.Length);
            var recipe = new SignalRecipe();
            recipe.Kind = SignalRecipeKind.Arbitrary;
            recipe.SampleRateHz = capture.SampleRateHz;
            recipe.Table = table;
            parametricReplay = false;
            return recipe;
        }
    }
}
