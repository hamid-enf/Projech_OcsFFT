// =====================================================================
// ENF OcsFFT — Core / Signals / AcquisitionProvenance.cs
// ---------------------------------------------------------------------------
// GPT-F05 (the external audit's provenance item — its biggest remaining
// P1): the aggregate transfer families enter FFT/STFT as if they were
// raw waveforms. The wire can carry MINMAX (a [min,max] PAIR per window —
// the conventional min-then-max ORDER FABRICATES a waveform: every pair
// rises), AVG (a boxcar low-pass at an effective rate), RMS (a
// centered-code block statistic — sign and phase are GONE), SUM (the
// window's signed code sum, not energy), and SKIP (decimation with NO anti-alias
// filter); the software acquire modes add PeakDetect/Envelope (min/max
// pairs), HighRes (a boxcar-2 mean that halves the rate) and the
// exponential Average; the low-rate path adds its ÷D averaging decimator.
// The old header carried none of it — the analyzers drew "the spectrum"
// and emitted THD/SINAD/ENOB on whatever arrived, unnamed.
//
// THE CONTRACT (the report's own shape):
//   * AcquisitionProvenance — ONE immutable DTO at the Core boundary,
//     built ONLY from the echoed configuration and the actual processing
//     path (never guessed from a UI label), carried by the tap header
//     and by capture snapshots;
//   * SpectrumEligibility.Evaluate(provenance) — ONE policy every
//     analyzer consults: a stream that is not a raw uniform waveform may
//     be DRAWN as a NAMED visualization, but the quality numbers
//     (THD/SINAD/ENOB/SNR/SFDR) are BARRED unless the stream is raw —
//     an uncompensated response, an aliased band or a fabricated pair
//     ordering makes every one of them a lie.
//
// The numeric truths (proven in mirror_f05 + the self-tests, machine
// precision): a K-boxcar's response is |sin(pi f K/fs)/(K sin(pi f/fs))|
// — a coherent tone at the effective band edge reads 2/pi = -3.92 dB
// low; SKIP folds a tone above the effective Nyquist to |f - fs_eff|
// with the magnitude PRESERVED (no filter at all); a pure sine through
// MINMAX comes out with its dominant tone at the ENCODING's alternation
// rate and ~78% THD+N — the encoding's own spectrum, not the signal's.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The wire transfer family, as Core sees it. The App maps
    /// the echoed EnfProtocol.Tm* byte to this at the ONE build site —
    /// Core never references the Transport layer, so the protocol's own
    /// constants can never leak in here (and drift).</summary>
    public enum WireFamily
    {
        None = 0,     // no board behind the run (local synthetic sources)
        Raw = 1,      // one true sample per interval
        MinMax = 2,   // a [min,max] pair per K window (the pair ordering is conventional)
        Average = 3,  // the boxcar mean per K window
        Skip = 4,     // every K-th sample — NO anti-alias filter
        Rms = 5,      // the non-negative block statistic
        Sum = 6       // signed source-code sum (sum/K draws a mean, not energy)
    }

    /// <summary>What the stream's samples actually ARE, after the whole
    /// path (wire family, software acquire mode, low-rate decimator)
    /// has acted. The classification is the COMPOSITE: the strongest
    /// artifact wins (an envelope beats a mean; a skip's aliasing beats
    /// an IIR mean; every mean folds into BlockMean).</summary>
    public enum SampleRepresentation
    {
        RawUniform = 0,      // one true sample per interval — full metrology
        SkipDecimated = 1,   // every K-th sample: the band above fs_eff/2 folds in UNATTENUATED
        BlockMean = 2,       // boxcar mean per K (wire AVG / HighRes / the ÷D decimator)
        MinMaxEnvelope = 3,  // wire MINMAX: [min,max] pairs — the ordering FABRICATES a waveform
        RmsEnvelope = 4,     // wire RMS: non-negative block statistic, phase and sign gone
        BlockSum = 5,        // wire SUM: signed code sum (the census Sigma= path)
        PeakEnvelope = 6,    // software PeakDetect/Envelope: min/max pairs at the full rate
        ExponentialMean = 7  // software Average: the one-pole running mean (alpha = 2/(N+1))
    }

    /// <summary>GPT-F05: the acquisition's provenance — the immutable
    /// data contract. Built only from the echoed configuration and the
    /// actual processing path; carried by ScopeTapRunHeader (the live
    /// stream) and by CaptureData (saved snapshots). Never mutated: the
    /// hub restamps RunId/WithRate/WithBits on its atomic header
    /// swaps.</summary>
    public sealed class AcquisitionProvenance
    {
        public readonly long RunId;
        /// <summary>The rate the app asked the board for (the UI's own
        /// request, before the transfer family and the acquire mode
        /// reshape the stream).</summary>
        public readonly double RequestedSampleRateHz;
        /// <summary>The rate the analyzed stream actually rides (the
        /// echoed effective grid, the acquire mode's own ratio, the
        /// low-rate decimator — the number the sample axis must agree
        /// with).</summary>
        public readonly double EffectiveSampleRateHz;
        public readonly WireFamily Transfer;
        /// <summary>The echoed aggregation K (1 on RAW / no board).</summary>
        public readonly int TransferK;
        public readonly AcquireMode AcquireMode;
        public readonly SampleRepresentation Representation;
        public readonly int AdcResolutionBits;
        /// <summary>The low-rate path's averaging decimator factor
        /// (1 = off — the drain's ÷D block mean).</summary>
        public readonly int LowRateDecimFactor;
        /// <summary>The software Average/Envelope depth N (0 = off).</summary>
        public readonly int AverageDepth;
        /// <summary>The highest frequency the stream can honestly carry:
        /// the effective Nyquist. What the band CONTAINS is the
        /// eligibility verdict's own truth (droop, aliasing, artifacts).</summary>
        public readonly double ValidMetrologyBandHz;
        /// <summary>The eligibility signature: EVERY field that changes
        /// what the samples mean. A change here is a new session for the
        /// analyzers (the F-04 cursor retires the block and the mask —
        /// the report's own acceptance: a mask with incompatible bin
        /// meaning must retire).</summary>
        public readonly string Signature;
        public readonly string UnitsTag;

        /// <summary>The hub's initial header (before any run): raw,
        /// unknown, not running.</summary>
        public static readonly AcquisitionProvenance Default = new AcquisitionProvenance(
            0, 0.0, 0.0, WireFamily.None, 1, AcquireMode.Sample, 0, 1, 0);

        public AcquisitionProvenance(long runId, double requestedHz, double effectiveHz,
            WireFamily transfer, int transferK, AcquireMode acquireMode,
            int adcResolutionBits, int lowRateDecimFactor, int averageDepth)
            : this(runId, requestedHz, effectiveHz, transfer, transferK, acquireMode,
                   adcResolutionBits, lowRateDecimFactor, averageDepth, null)
        {
        }

        public AcquisitionProvenance(long runId, double requestedHz, double effectiveHz,
            WireFamily transfer, int transferK, AcquireMode acquireMode,
            int adcResolutionBits, int lowRateDecimFactor, int averageDepth, string unitsTag)
        {
            RunId = runId;
            RequestedSampleRateHz = requestedHz;
            EffectiveSampleRateHz = effectiveHz;
            Transfer = transfer;
            TransferK = transferK < 1 ? 1 : transferK;
            AcquireMode = acquireMode;
            Representation = Classify(transfer, TransferK, acquireMode, lowRateDecimFactor);
            AdcResolutionBits = adcResolutionBits;
            LowRateDecimFactor = lowRateDecimFactor < 1 ? 1 : lowRateDecimFactor;
            AverageDepth = averageDepth < 0 ? 0 : averageDepth;
            ValidMetrologyBandHz = effectiveHz > 0 ? effectiveHz * 0.5 : 0.0;
            UnitsTag = string.IsNullOrEmpty(unitsTag) ? "V|V|V" : unitsTag;
            string baseSig = runId.ToString(CultureInfo.InvariantCulture)
                + "|" + requestedHz.ToString("R", CultureInfo.InvariantCulture)
                + "|" + effectiveHz.ToString("R", CultureInfo.InvariantCulture)
                + "|" + ((int)transfer).ToString(CultureInfo.InvariantCulture)
                + "|" + TransferK.ToString(CultureInfo.InvariantCulture)
                + "|" + ((int)acquireMode).ToString(CultureInfo.InvariantCulture)
                + "|" + ((int)Representation).ToString(CultureInfo.InvariantCulture)
                + "|" + AdcResolutionBits.ToString(CultureInfo.InvariantCulture)
                + "|" + LowRateDecimFactor.ToString(CultureInfo.InvariantCulture)
                + "|" + AverageDepth.ToString(CultureInfo.InvariantCulture);
            Signature = string.Equals(UnitsTag, "V|V|V", StringComparison.Ordinal)
                ? baseSig
                : (baseSig + "|U:" + UnitsTag);
        }

        /// <summary>An honest default for captures saved before this
        /// contract existed: the file IS a waveform (the scope's saves
        /// are display traces), so the analysis assumes raw — stated in
        /// the label, never silently faked. New saves carry the real
        /// provenance in their header.</summary>
        public static AcquisitionProvenance AssumedRaw(double effectiveHz, double requestedHz)
        {
            if (effectiveHz <= 0) throw new ArgumentOutOfRangeException("effectiveHz");
            return new AcquisitionProvenance(0, requestedHz > 0 ? requestedHz : effectiveHz,
                effectiveHz, WireFamily.Raw, 1, AcquireMode.Sample, 0, 1, 0);
        }

        /// <summary>THE COMPOSITE CLASSIFIER — the strongest artifact
        /// wins. A min/max pair ordering (wire MINMAX, software
        /// PeakDetect/Envelope) fabricates a waveform: it beats every
        /// mean. RMS and SUM are centered-code block statistics, not
        /// original waveforms or physical energy. SKIP's aliasing beats an IIR
        /// mean. Every boxcar stage (wire AVG, HighRes, the ÷D
        /// decimator) folds into ONE BlockMean — cascaded boxcars are
        /// still a boxcar response, just narrower.</summary>
        public static SampleRepresentation Classify(WireFamily transfer, int transferK,
            AcquireMode acquireMode, int decimFactor)
        {
            // (1) the wire family's own statistics
            if (transfer == WireFamily.MinMax) return SampleRepresentation.MinMaxEnvelope;
            if (transfer == WireFamily.Rms) return SampleRepresentation.RmsEnvelope;
            if (transfer == WireFamily.Sum) return SampleRepresentation.BlockSum;
            // (2) the software envelope pairings
            if (acquireMode == AcquireMode.PeakDetect || acquireMode == AcquireMode.Envelope)
                return SampleRepresentation.PeakEnvelope;
            // (3) the skip: decimation with NO anti-alias filter —
            // content above the effective Nyquist folds in unattenuated
            if (transfer == WireFamily.Skip) return SampleRepresentation.SkipDecimated;
            // (4) the exponential running mean (the software Average)
            if (acquireMode == AcquireMode.Average) return SampleRepresentation.ExponentialMean;
            // (5) every boxcar stage folds into one BlockMean
            if (transfer == WireFamily.Average
                || acquireMode == AcquireMode.HighRes
                || decimFactor > 1)
                return SampleRepresentation.BlockMean;
            // (6) nothing touched the samples
            return SampleRepresentation.RawUniform;
        }

        /// <summary>The composite mean factor — the product of every
        /// boxcar stage (wire AVG's K, HighRes's pair, the ÷D
        /// decimator). The boxcar null sits exactly at the effective
        /// rate, so the whole output band is the boxcar's main lobe —
        /// with the 2/pi droop at the edge named by the verdict.</summary>
        public int CompositeMeanFactor()
        {
            int f = (Transfer == WireFamily.Average ? TransferK : 1)
                * (AcquireMode == AcquireMode.HighRes ? 2 : 1)
                * LowRateDecimFactor;
            return f < 1 ? 1 : f;
        }

        public AcquisitionProvenance WithRunId(long runId)
        {
            return new AcquisitionProvenance(runId, RequestedSampleRateHz, EffectiveSampleRateHz,
                Transfer, TransferK, AcquireMode, AdcResolutionBits, LowRateDecimFactor, AverageDepth, UnitsTag);
        }

        public AcquisitionProvenance WithRate(double effectiveHz)
        {
            if (effectiveHz <= 0) throw new ArgumentOutOfRangeException("effectiveHz");
            return new AcquisitionProvenance(RunId, RequestedSampleRateHz, effectiveHz,
                Transfer, TransferK, AcquireMode, AdcResolutionBits, LowRateDecimFactor, AverageDepth, UnitsTag);
        }

        public AcquisitionProvenance WithBits(int adcResolutionBits)
        {
            return new AcquisitionProvenance(RunId, RequestedSampleRateHz, EffectiveSampleRateHz,
                Transfer, TransferK, AcquireMode, adcResolutionBits, LowRateDecimFactor, AverageDepth, UnitsTag);
        }

        public AcquisitionProvenance WithUnits(string[] units)
        {
            string tag = "V|V|V";
            if (units != null && units.Length > 0)
            {
                string u0 = units.Length > 0 ? Enf.OcsFFT.Core.Units.ChannelUnits.Normalize(units[0]) : "V";
                string u1 = units.Length > 1 ? Enf.OcsFFT.Core.Units.ChannelUnits.Normalize(units[1]) : "V";
                string u2 = units.Length > 2 ? Enf.OcsFFT.Core.Units.ChannelUnits.Normalize(units[2]) : "V";
                tag = u0 + "|" + u1 + "|" + u2;
            }
            return new AcquisitionProvenance(RunId, RequestedSampleRateHz, EffectiveSampleRateHz,
                Transfer, TransferK, AcquireMode, AdcResolutionBits, LowRateDecimFactor, AverageDepth, tag);
        }

        /// <summary>The capture-file carry (the .enfcap header's
        /// optional "provenance" key — free-form JSON, backward and
        /// forward compatible: old readers ignore it, old files load
        /// with Provenance = null and the analysis assumes raw).</summary>
        public Dictionary<string, object> ToDict()
        {
            var d = new Dictionary<string, object>();
            d["run_id"] = RunId;
            d["requested_hz"] = RequestedSampleRateHz;
            d["effective_hz"] = EffectiveSampleRateHz;
            d["transfer"] = (int)Transfer;
            d["transfer_k"] = TransferK;
            d["acquire_mode"] = (int)AcquireMode;
            d["representation"] = (int)Representation;
            d["resolution_bits"] = AdcResolutionBits;
            d["decim_factor"] = LowRateDecimFactor;
            d["average_depth"] = AverageDepth;
            return d;
        }

        /// <summary>Reads the carry back (null when the file predates
        /// the contract). A malformed entry is REJECTED, not guessed:
        /// the representation field must match the classifier's own
        /// verdict on the recorded facts — a file that lies about what
        /// its samples are never loads as truth.</summary>
        public static AcquisitionProvenance FromDict(Dictionary<string, object> d)
        {
            if (d == null) return null;
            long runId = AsLong(d, "run_id", 0);
            double requested = AsDouble(d, "requested_hz", 0.0);
            double effective = AsDouble(d, "effective_hz", 0.0);
            WireFamily transfer = (WireFamily)AsInt(d, "transfer", (int)WireFamily.None);
            int transferK = AsInt(d, "transfer_k", 1);
            AcquireMode acquire = (AcquireMode)AsInt(d, "acquire_mode", (int)AcquireMode.Sample);
            int bits = AsInt(d, "resolution_bits", 0);
            int decim = AsInt(d, "decim_factor", 1);
            int depth = AsInt(d, "average_depth", 0);
            int rep = AsInt(d, "representation", -1);
            AcquisitionProvenance p = new AcquisitionProvenance(runId, requested, effective,
                transfer, transferK, acquire, bits, decim, depth);
            if (rep >= 0 && rep != (int)p.Representation)
            {
                throw new InvalidOperationException(
                    "capture provenance is inconsistent: the header says representation "
                    + rep + " but the recorded facts classify as " + (int)p.Representation
                    + " — refusing to load a file that misnames its own samples.");
            }
            return p;
        }

        private static int AsInt(Dictionary<string, object> d, string key, int fallback)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return fallback;
            if (v is int) return (int)v;
            if (v is long) return (int)(long)v;
            if (v is double) return (int)(double)v;
            int parsed;
            if (int.TryParse(v.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                return parsed;
            return fallback;
        }

        private static long AsLong(Dictionary<string, object> d, string key, long fallback)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return fallback;
            if (v is long) return (long)v;
            if (v is int) return (int)v;
            if (v is double) return (long)(double)v;
            long parsed;
            if (long.TryParse(v.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                return parsed;
            return fallback;
        }

        private static double AsDouble(Dictionary<string, object> d, string key, double fallback)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return fallback;
            if (v is double) return (double)v;
            if (v is int) return (int)v;
            if (v is long) return (long)v;
            double parsed;
            if (double.TryParse(v.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                return parsed;
            return fallback;
        }
    }

    /// <summary>The one policy's verdict: what may be DONE with a
    /// stream of this provenance.</summary>
    public sealed class SpectrumEligibilityVerdict
    {
        /// <summary>May the FFT/STFT DRAW this stream's spectrum (as a
        /// NAMED visualization — the scope's own chart draws the same
        /// stream as a trace; the analyzer drawing its spectrum is the
        /// same honesty, once NAMED)?</summary>
        public readonly bool SpectrumAllowed;
        /// <summary>May the quality numbers (THD/SINAD/ENOB/SNR/SFDR)
        /// be emitted? Only a raw uniform waveform with an
        /// uncompensated-response-free path earns this — everything
        /// else is a NAMED visualization.</summary>
        public readonly bool MetrologyAllowed;
        public readonly double ValidBandHz;
        /// <summary>The representation's own name — it rides the source
        /// label, the readouts and the report (the report's
        /// acceptance: the name must be VISIBLE, never a silent raw
        /// claim).</summary>
        public readonly string RepresentationName;
        /// <summary>The honest line about the band (droop, aliasing,
        /// the pair-ordering artifact, the role).</summary>
        public readonly string Disclaimer;
        /// <summary>When metrology is barred: WHY (the bar's own
        /// words, shown where the numbers would have been).</summary>
        public readonly string Reason;

        internal SpectrumEligibilityVerdict(bool spectrumAllowed, bool metrologyAllowed,
            double validBandHz, string representationName, string disclaimer, string reason)
        {
            SpectrumAllowed = spectrumAllowed;
            MetrologyAllowed = metrologyAllowed;
            ValidBandHz = validBandHz;
            RepresentationName = representationName;
            Disclaimer = disclaimer;
            Reason = reason;
        }
    }

    /// <summary>GPT-F05: THE ONE POLICY. Every analyzer (the FFT
    /// window's presets and report, the STFT window's live session)
    /// consults this before drawing or measuring — never its own
    /// scattered ifs. The verdict rides the ANALYSIS's own provenance
    /// (the F-04 pair law: snapshotted with the block at its pull,
    /// never re-read from the hub at render time).</summary>
    public static class SpectrumEligibility
    {
        /// <summary>The one evaluation. The matrix (the report's own
        /// directives):
        ///   RawUniform — the full law: spectrum AND metrology;
        ///   BlockMean / SkipDecimated / ExponentialMean — spectrum as
        ///     a NAMED visualization with the band truth (the boxcar
        ///     droop / the unattenuated fold / the one-pole response);
        ///     the quality numbers are BARRED;
        ///   MinMaxEnvelope / PeakEnvelope / RmsEnvelope — spectrum as
        ///     a NAMED visualization of the DECODED stream (the scope
        ///     draws the same stream); the quality numbers are BARRED —
        ///     the pair ordering FABRICATES harmonics, the RMS statistic
        ///     has no sign or phase;
        ///   BlockSum — NO spectrum: the signed source-code sum is a
        ///     window statistic (census Sigma=), not physical energy and
        ///     not the original waveform.</summary>
        public static SpectrumEligibilityVerdict Evaluate(AcquisitionProvenance p)
        {
            if (p == null) throw new ArgumentNullException("p");
            double band = p.ValidMetrologyBandHz;
            string bandText = band > 0
                ? " valid band 0—" + band.ToString("0.###", CultureInfo.InvariantCulture) + " Hz"
                : "";
            switch (p.Representation)
            {
                case SampleRepresentation.RawUniform:
                    return new SpectrumEligibilityVerdict(true, true, band, "RAW",
                        "a raw uniform waveform — the full Nyquist band is valid" + bandText + ".",
                        "");
                case SampleRepresentation.BlockMean:
                    {
                        int k = p.CompositeMeanFactor();
                        double droopDb = 20.0 * Math.Log10(2.0 / Math.PI);
                        return new SpectrumEligibilityVerdict(true, false, band,
                            "block-averaged ÷" + k.ToString(CultureInfo.InvariantCulture),
                            "block-averaged (a ÷" + k.ToString(CultureInfo.InvariantCulture)
                                + " boxcar): the response droops to 2/pi = "
                                + droopDb.ToString("0.0", CultureInfo.InvariantCulture)
                                + " dB at the band edge, and content above the effective Nyquist folds in attenuated only by the boxcar's skirts"
                                + bandText + ".",
                            "the boxcar response is uncompensated — a tone at the band edge reads "
                                + droopDb.ToString("0.0", CultureInfo.InvariantCulture)
                                + " dB low; THD/SINAD/ENOB would lie.");
                    }
                case SampleRepresentation.SkipDecimated:
                    return new SpectrumEligibilityVerdict(true, false, band, "skip-decimated",
                        "skip-decimated ÷" + p.TransferK.ToString(CultureInfo.InvariantCulture)
                            + " with NO anti-alias filter: content above the effective Nyquist folds in UNATTENUATED"
                            + bandText + ".",
                        "there is no anti-alias filter — everything above the effective Nyquist aliases into the band with its full magnitude; THD/SINAD/ENOB would measure the fold, not the signal.");
                case SampleRepresentation.ExponentialMean:
                    return new SpectrumEligibilityVerdict(true, false, band,
                        "exponential average N=" + p.AverageDepth.ToString(CultureInfo.InvariantCulture),
                        "the exponential running mean (N=" + p.AverageDepth.ToString(CultureInfo.InvariantCulture)
                            + ", alpha = 2/(N+1)): a one-pole low-pass whose response is uncompensated"
                            + bandText + ".",
                        "the running mean's one-pole response is uncompensated — the higher harmonics are attenuated; THD/SINAD/ENOB would read the filter, not the signal.");
                case SampleRepresentation.MinMaxEnvelope:
                    return new SpectrumEligibilityVerdict(true, false, band, "MINMAX envelope",
                        "the DECODED min/max stream (÷" + p.TransferK.ToString(CultureInfo.InvariantCulture)
                            + ", the [min,max] pair order): a NAMED visualization of the encoding — the pair ordering fabricates a waveform"
                            + bandText + ".",
                        "the conventional min-then-max pair ordering FABRICATES a waveform — a pure sine comes out ~78% THD+N with its dominant tone at the encoding's alternation rate; those harmonics are the ENCODING's, not the signal's.");
                case SampleRepresentation.PeakEnvelope:
                    return new SpectrumEligibilityVerdict(true, false, band, "peak envelope",
                        "the peak-detect min/max pairs: a NAMED visualization of the envelope — the pair ordering fabricates a waveform"
                            + bandText + ".",
                        "the min/max pair ordering FABRICATES a waveform (every pair rises); its harmonics are the ENCODING's, not the signal's.");
                case SampleRepresentation.RmsEnvelope:
                    return new SpectrumEligibilityVerdict(true, false, band, "RMS envelope",
                        "the per-window centered-code RMS statistic (÷" + p.TransferK.ToString(CultureInfo.InvariantCulture)
                            + "): sign and phase are gone; conversion of this code statistic is not necessarily the physical voltage RMS" + bandText + ".",
                        "RMS is a block statistic — the sign and phase of the wave are GONE at the source; a waveform spectrum of it is not the signal's spectrum.");
                case SampleRepresentation.BlockSum:
                    return new SpectrumEligibilityVerdict(false, false, band, "SUM statistic",
                        "the per-window SUM statistic (÷" + p.TransferK.ToString(CultureInfo.InvariantCulture)
                            + "): a signed source-code sum, not energy — sum÷K draws a MEAN for display, but cannot return the detail inside the block.",
                        "SUM is not a waveform or a physical energy measurement: the census Sigma= readout carries the signed code sum; no spectrum is drawn for it.");
                default:
                    throw new InvalidOperationException(
                        "unknown SampleRepresentation " + (int)p.Representation);
            }
        }
    }
}
