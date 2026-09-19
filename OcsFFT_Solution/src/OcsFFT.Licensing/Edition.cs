// =====================================================================
// ENF OcsFFT — Licensing / Edition.cs
// ---------------------------------------------------------------------------
// Editions and the feature catalogue. This is the FOUNDATION of the
// commercial model: every capability that will ever be sold is listed here
// exactly once, and every call site in the product asks
// LicenseManager.IsFeatureEnabled(FeatureId.X) — never "which edition is
// this?". The Free/Pro split can therefore be reshaped (features moved
// between tiers, new tiers added) without touching feature code.
//
// Initial product intent (from the project brief):
//   * serial monitor + basic oscilloscope: free to a useful degree;
//   * intermediate/advanced features: paid.
//
// The FINAL split is a product decision that is still open — see
// docs/ARCHITECTURE.md § Licensing for the decision record and the planned
// online/offline/hybrid activation designs.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Licensing
{
    public enum Edition
    {
        Unknown = 0,
        Free = 1,
        Pro = 2,
        Enterprise = 3
    }

    /// <summary>
    /// The feature catalogue. Order groups by product area; treat the list
    /// as append-only (never renumber — values are persisted).
    /// </summary>
    public enum FeatureId
    {
        // --- Serial console -------------------------------------------------
        SerialCore = 100,              // terminal, connect/disconnect, ASCII/HEX
        SerialHexTools = 101,          // hex mode send/recv, hex+ASCII view
        SerialExport = 102,            // save sessions to TXT/CSV/binary
        SerialUnlimitedButtons = 110,  // beyond the free button count
        SerialAutoRepeat = 111,        // auto-repeat beyond the free limit
        SerialProfiles = 112,          // unlimited profiles + import/export

        // --- Oscilloscope ---------------------------------------------------
        ScopeBasic = 200,              // single-channel view, time domain
        ScopeAdvancedTriggers = 210,
        ScopeDeepMemory = 211,
        ScopeMathChannels = 212,

        // --- Spectrum / signal analysis -------------------------------------
        FftAnalyzer = 300,             // FFT spectrum view + measurements
        SpectrumEditor = 301,          // bin editing, masks, IFFT round-trip
        StftSpectrogram = 302,        // waterfall / STFT
        SignalGenerator = 310,         // synthesis / arbitrary waveform out
        LogicAnalyzer = 320,

        // --- Transports / performance --------------------------------------
        EthernetTransport = 400,       // high-rate link for 1 MHz+ capture
        HighSpeedCapture = 401,        // sustained >1 MS/s pipelines
        DeviceStreaming = 402,         // live device acquisition (simulation now, the H7 wire in 2.6); replay is free (A5)

        // --- Productivity ---------------------------------------------------
        ScriptingAutomation = 500,
        PluginExtensions = 501
    }

    /// <summary>Free-tier runtime limits enforced in code next to the gates.</summary>
    public static class FreeLimits
    {
        public const int CommandButtons = 8;
        public const int ConcurrentAutoRepeat = 1;
        public const int Profiles = 3;

        // R113 (E2.2): the free LIVE-acquisition taste (product-tunable
        // knobs; replay/file analysis is NOT limited — A5). Free streaming:
        // up to 100 kS/s on up to 2 channels; Pro unlocks the device.
        public const double LiveSampleRateHz = 100000.0;
        public const int LiveChannels = 2;
    }

    /// <summary>Which features each edition unlocks.</summary>
    public static class EditionFeatures
    {
        private static readonly HashSet<FeatureId> Free = new HashSet<FeatureId>
        {
            FeatureId.SerialCore,
            FeatureId.SerialHexTools,
            FeatureId.ScopeBasic
        };

        private static readonly HashSet<FeatureId> Pro = new HashSet<FeatureId>
        {
            FeatureId.SerialCore,
            FeatureId.SerialHexTools,
            FeatureId.SerialExport,
            FeatureId.SerialUnlimitedButtons,
            FeatureId.SerialAutoRepeat,
            FeatureId.SerialProfiles,
            FeatureId.ScopeBasic,
            FeatureId.ScopeAdvancedTriggers,
            FeatureId.ScopeDeepMemory,
            FeatureId.ScopeMathChannels,
            FeatureId.FftAnalyzer,
            FeatureId.SpectrumEditor,
            FeatureId.StftSpectrogram,
            FeatureId.SignalGenerator,
            FeatureId.LogicAnalyzer,
            FeatureId.EthernetTransport,
            FeatureId.HighSpeedCapture,
            FeatureId.DeviceStreaming,
            FeatureId.ScriptingAutomation,
            FeatureId.PluginExtensions
        };

        // Enterprise == Pro for now; a superset reserved for site licences.
        private static readonly HashSet<FeatureId> Enterprise = Pro;

        public static IReadOnlyCollection<FeatureId> For(Edition edition)
        {
            return SetFor(edition);
        }

        private static HashSet<FeatureId> SetFor(Edition edition)
        {
            switch (edition)
            {
                case Edition.Pro: return Pro;
                case Edition.Enterprise: return Enterprise;
                case Edition.Free: return Free;
                default: return Free;
            }
        }

        /// <summary>
        /// Membership test. Goes straight to the HashSet (O(1)) — note that
        /// IReadOnlyCollection&lt;T&gt; has no Contains instance method on
        /// .NET Framework, so this must not rely on LINQ being imported.
        /// </summary>
        public static bool Contains(Edition edition, FeatureId feature)
        {
            return SetFor(edition).Contains(feature);
        }

        public static string DisplayName(Edition edition)
        {
            switch (edition)
            {
                case Edition.Pro: return "PRO";
                case Edition.Enterprise: return "ENTERPRISE";
                case Edition.Free: return "FREE";
                default: return "FREE";
            }
        }
    }
}
