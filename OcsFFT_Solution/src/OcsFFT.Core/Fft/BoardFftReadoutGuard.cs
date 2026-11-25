// =====================================================================
// ENF OcsFFT — Core / Fft / BoardFftReadoutGuard.cs
// ---------------------------------------------------------------------------
// R711 (queue item 3 of docs/AUDIT_V2_ADJUDICATION.md §6; audit v2-5's C1):
// the HARDWARE parity readout refuses when its "fundamental" is the
// channel's own DC pedestal.
//
// THE CHAIN, all three parts shipped and each defensible alone:
//   * the wire's volts law puts 0 V at vref/2 (enf_fft_engine.c:110), so a
//     SILENT channel arrives at the engine as a 1.65 V rail;
//   * FFTA's peak detector rejects only bin 0 (ffta_peak.c:8), so the
//     pedestal's windowed lobe wins at BIN 1;
//   * DC removal defaults to off by a deliberate law — "DC is reported,
//     never silently removed" (the tooltip at FftAnalyzerWindow.xaml:227).
// Together they print f0 = 5.859 Hz, A1 = 1.8563 V, ENOB = -1.04 for a
// 1.00 V tone at 755 Hz, with a straight face (re-measured here:
// tools/probes/ffta_dc_pedestal_probe.c).
//
// THE LAW. A peak inside DC's own main lobe is not a measurement: it is
// the offset wearing the fundamental's name. The width of that lobe is
// not a constant — it is the WINDOW's, and the engine already computes
// it: enf_fft_engine.c sets metrics.exclusionBins = (unsigned)(enbw +
// 0.999f) + 4u (capped 63) from FFTA's OWN enbwBins. This guard reuses
// that exact expression, so the refusal boundary IS the engine's own
// definition of DC leakage — a peak the engine would have excluded as
// skirt if it sat anywhere else cannot also be the signal.
//
// WHY NOT just default the checkbox on: that would break the R95 law
// (DC is reported, never silently removed) and would quietly change
// every number the panel has ever printed. Refusing changes nothing a
// user measured; it only stops the panel asserting what it cannot know.
// The refusal names the one-click cure.
//
// THE POCKET IS CONDITIONAL ON "DC KEPT". With Remove DC on, bin 1 is a
// legitimate low-frequency tone (at 48 kS/s and N = 4096 a 50 Hz line
// IS bin 4.3) and the readout stands. The ambiguity this guard refuses
// exists only while the pedestal is still in the record — which is the
// board's shipped default (enf_device.c:39, remove_dc = 0).
//
// Pure Core: no WPF, no transport types. The App hands in the four
// facts the wire already carries (peak bin, the DC flag, the window's
// ENBW as the host computes it for the window the board echoed, and
// ENOB) and renders the verdict.
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Fft
{
    /// <summary>The guard's judgement on one hardware results event.</summary>
    public sealed class BoardFftVerdict
    {
        /// <summary>True when the metric block must NOT be printed as a
        /// measurement.</summary>
        public bool Refused;
        /// <summary>Why — one sentence naming the cause and the cure.
        /// Null exactly when the readout stands.</summary>
        public string Reason;
        /// <summary>The DC pocket the judgement used, in bins.</summary>
        public int DcPocketBins;
        /// <summary>False when the window's ENBW was not available, in
        /// which case the pocket fell back to the universal minimum.</summary>
        public bool PocketMeasured;
    }

    /// <summary>R711: the one guard between the board's FFT metrics and
    /// the panel that prints them.</summary>
    public static class BoardFftReadoutGuard
    {
        /// <summary>Every window's DC lobe covers bin 1 — even the
        /// rectangular window's, whose half-lobe is exactly one bin. So a
        /// peak at bin 1 with DC kept is the pedestal under ANY window,
        /// including the ones this host cannot name.</summary>
        public const int MinimumPocketBins = 1;

        /// <summary>The firmware's own cap (enf_fft_engine.c: guard &gt; 63u
        /// =&gt; 63u).</summary>
        public const int MaximumPocketBins = 63;

        /// <summary>The engine's own exclusion law, in C#:
        /// (unsigned)(enbw + 0.999f) + 4, capped at 63. Outside the range
        /// the firmware itself tests (0 &lt; enbw &lt; 64) the pocket is not
        /// measurable and the universal minimum is returned.</summary>
        public static int DcPocketBins(double enbwBins)
        {
            if (double.IsNaN(enbwBins) || enbwBins <= 0.0 || enbwBins >= 64.0)
            {
                return MinimumPocketBins;
            }
            int pocket = (int)(enbwBins + 0.999) + 4;
            if (pocket > MaximumPocketBins) pocket = MaximumPocketBins;
            if (pocket < MinimumPocketBins) pocket = MinimumPocketBins;
            return pocket;
        }

        /// <summary>Judge one results event. <paramref name="enbwBins"/> is
        /// the ENBW of the window the board ECHOED (not the one the panel
        /// currently shows); pass a non-positive value when the host
        /// cannot name that window, and the pocket falls back to bin 1.
        /// <paramref name="windowName"/> only decorates the sentence.</summary>
        public static BoardFftVerdict Judge(int peakBin, bool dcRemoved,
            double enbwBins, double enob, string windowName)
        {
            var verdict = new BoardFftVerdict();
            bool measured = !double.IsNaN(enbwBins) && enbwBins > 0.0 && enbwBins < 64.0;
            verdict.PocketMeasured = measured;
            verdict.DcPocketBins = DcPocketBins(enbwBins);
            string window = string.IsNullOrEmpty(windowName) ? "this window" : windowName;

            // (0) No peak at all. The wire carries bin 0 when the engine
            // found none (enf_fft_engine.c: PeakCount > 0 ? ... : 0), and
            // every metric below it was computed against a fundamental
            // that does not exist.
            if (peakBin <= 0)
            {
                verdict.Refused = true;
                verdict.Reason = "the engine reported no peak (bin 0), so f0, A1, SNR, "
                    + "SINAD, ENOB, THD and SFDR were all computed against a fundamental "
                    + "that was never found — this is a refusal, not a reading.";
                return verdict;
            }

            // (1) THE DC POCKET. Only while the pedestal is still in the
            // record: with Remove DC on, a low bin is a low tone.
            if (!dcRemoved && peakBin <= verdict.DcPocketBins)
            {
                verdict.Refused = true;
                verdict.Reason = "the peak is bin "
                    + peakBin.ToString(CultureInfo.InvariantCulture)
                    + ", inside DC's own main lobe (" + window + "'s pocket is "
                    + verdict.DcPocketBins.ToString(CultureInfo.InvariantCulture)
                    + " bin" + (verdict.DcPocketBins == 1 ? "" : "s")
                    + (measured ? ", the engine's own exclusion width" : ", the universal minimum — this host cannot name the board's window")
                    + "), and this pass kept DC. The board is measuring the channel's "
                    + "offset, not its signal: the wire puts 0 V at vref/2, so a silent "
                    + "input is a 1.65 V rail and its windowed lobe outbids the tone. "
                    + "Tick Remove DC (or null the offset at the input) and the readout returns.";
                return verdict;
            }

            // (2) A NEGATIVE OR UNDEFINED ENOB. Independent of the pocket:
            // it says the "signal" carries less power than the noise and
            // distortion it is being divided by.
            if (double.IsNaN(enob))
            {
                verdict.Refused = true;
                verdict.Reason = "ENOB is not a number, so the metric set has no "
                    + "fundamental to stand on — refused rather than printed.";
                return verdict;
            }
            if (enob < 0.0)
            {
                verdict.Refused = true;
                verdict.Reason = "ENOB reads "
                    + enob.ToString("F2", CultureInfo.InvariantCulture)
                    + " bits. A negative ENOB says the fundamental the engine crowned "
                    + "carries LESS power than the noise and distortion it is divided "
                    + "by — that is a refusal condition, not a measurement. Check the "
                    + "channel's DC offset and the window.";
                return verdict;
            }

            verdict.Refused = false;
            verdict.Reason = null;
            return verdict;
        }
    }
}
