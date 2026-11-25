// =====================================================================
// ENF OcsFFT — Core / Signals / IeeePulseMetrics.cs
// ---------------------------------------------------------------------
// R181: IEEE Std 181-2011 / IEEE Std 1057 / JEDEC JESD65B single-pass
// precision pulse, transition, state-level, and clock-jitter engine.
//
// Engineering standards enforced:
//   1. IEEE Std 181-2011 State Levels: 256-bin bimodal amplitude histogram
//      finds State 0 (Vbase) and State 1 (Vtop) centroids (Vamp = Vtop - Vbase)
//      on pulse/clock signals so ringing spikes do NOT corrupt 10%/50%/90%
//      thresholds, while quantifying Positive Overshoot (%) and Negative
//      Undershoot / Preshoot (%). Unimodal signals (sine/triangle) fall back
//      cleanly to Vmin / Vmax.
//   2. IEEE Std 1057 Moments: Single O(N) pass computes Vmin, Vmax, Vpp,
//      Mean (DC), Total RMS, True AC RMS (sigma = sqrt(max(0, RMS^2 - Mean^2))),
//      and Crest Factor (|Vpeak| / RMS).
//   3. Sub-Sample Linear Crossing Interpolation + Schmitt Arming:
//      Eliminates +/-1 sample integer period quantization jitter on non-integer
//      f_s / f_0 ratios, guarantees exact cycle time conservation
//      (PosWidth + NegWidth == Period), and computes Rising / Falling Slew Rates
//      (dV/dt = (Vhigh - Vlow) / t_edge in V/s).
//   4. JEDEC JESD65B Clock Jitter: Computes Period Jitter (TIE RMS & Pk-Pk)
//      and Cycle-to-Cycle Jitter (J_cc RMS & Pk-Pk = |T_{k+1} - T_k|).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Reference level law for relative (%) thresholds.</summary>
    public enum IeeeReferenceMode
    {
        /// <summary>IEEE Std 181-2011 bimodal histogram state levels (Vbase / Vtop) when bimodal; Vmin / Vmax otherwise.</summary>
        Ieee181TopBase = 0,

        /// <summary>Peak excursion levels (Vmin / Vmax).</summary>
        PeakMinMax = 1
    }

    /// <summary>R183: Zero-phase DSP front-end conditioning modes for Measurement Suite.</summary>
    public enum DspConditionMode
    {
        Raw = 0,
        AcCoupled = 1,
        ZeroPhaseLpfWide = 2,
        ZeroPhaseLpfTight = 3,
        ZeroPhaseNotch50Hz = 4,
        ZeroPhaseNotch60Hz = 5
    }

    /// <summary>R183: IEEE Std 1057-2017 Clause 4.1 4-Parameter Matrix Least-Squares Sine-Fit report.</summary>
    public sealed class IeeeSineFitReport
    {
        public bool IsValid;
        public double FittedFrequencyHz;
        public double AmplitudePeak;
        public double AmplitudeRms;
        public double PhaseDeg;
        public double DcOffset;
        public double ResidualRms;
        public double SinadDb;
        /// <summary>Input-amplitude-referred ENOB from SINAD, clamped at zero.
        /// No full-scale amplitude correction or ADC calibration is assumed.</summary>
        public double Enob;
    }

    /// <summary>R183: Dual-channel quadrature lock-in phase, propagation skew, gain, and correlation report.</summary>
    public sealed class IeeeDualChannelReport
    {
        public bool IsValid;
        public double ReferenceFrequencyHz;
        public double PhaseDiffDeg;
        public double SkewSeconds;
        public double GainDb;
        public double AmplitudeRatio;
        public double CorrelationR;

        /// <summary>R668 (MM-07/MM-12): what the caller could PROVE about
        /// the two channels' time origins. Never null; Unknown by
        /// default, which is what every caller that says nothing
        /// deserves.</summary>
        public TimeAlignment Alignment = TimeAlignment.Unknown("no alignment was supplied");

        /// <summary>R668 (MM-07): true only when SkewSeconds is an
        /// interval between two physical events. False means it is the
        /// phase difference of two index grids expressed in seconds —
        /// a real number, computed correctly, about something other
        /// than the instrument.</summary>
        public bool SkewIsAbsolute;

        /// <summary>R668 (MM-07): the 1-sigma floor on the skew, from the
        /// alignment. A skew smaller than this is not distinguishable
        /// from zero no matter how many digits the lock-in produced.</summary>
        public double SkewFloorSeconds = double.NaN;

        /// <summary>R668 (MM-07): that same floor converted to degrees at
        /// the reference frequency (360 * f0 * floor). The suite renders
        /// phase, so the suite needs the floor in the unit it
        /// renders.</summary>
        public double PhaseFloorDeg = double.NaN;

        /// <summary>R668 (MM-07): THE AMBIGUITY NOBODY DECLARED. The skew
        /// is derived from a phase wrapped into (-180, +180], so it is
        /// only ever known MODULO one reference period — a pair skewed
        /// by 1.25 periods reads as 0.25 of one, with no hint that the
        /// whole cycles were lost. Equals 1/f0 when a frequency was
        /// found.</summary>
        public double SkewAmbiguityPeriodSeconds = double.NaN;

        /// <summary>R668 (MM-07): true when |skew| exceeds its own floor
        /// AND the alignment licenses an absolute number. The one
        /// question a UI should ask before printing a skew.</summary>
        public bool SkewIsResolvable;
    }

    /// <summary>Sub-sample precision metrics of one complete active-edge cycle.</summary>
    public sealed class IeeeCycleRecord
    {
        public double StartTimeSeconds;
        public double PeriodSeconds;
        public double FrequencyHz;
        public double PositiveWidthSeconds;
        public double NegativeWidthSeconds;
        public double Duty;
        public double RiseSeconds;
        public double FallSeconds;
        public double RisingSlewVoltsPerSec;
        public double FallingSlewVoltsPerSec;
        public double C2CJitterSeconds;
        /// <summary>IEEE Std 2414-2020 Time Interval Error (phase error vs OLS ideal linear clock) in seconds.</summary>
        public double TieSeconds;
        public double Vmin;
        public double Vmax;
        public double Vpp;
        public double Mean;
        public double Rms;
        /// <summary>Sub-sample piecewise-linear single-cycle integral ∫ v(t) dt in Volt-seconds (V·s).</summary>
        public double AreaVoltSeconds;
    }

    /// <summary>IEEE Std 1241-2010 / IEEE Std 1057 dynamic spectral quality report.</summary>
    public sealed class IeeeSpectralReport
    {
        public bool IsValid;
        public int FftLength;
        public double FundamentalHz;
        public double SinadDb;
        /// <summary>Input-amplitude-referred ENOB from SINAD, clamped at zero.
        /// No full-scale amplitude correction or ADC calibration is assumed.</summary>
        public double Enob;
        public double ThdPlusNDb;
        public double ThdPlusNPercent;
        public double ThdDb;
        public double ThdPercent;
        public double SnrDb;
        public double SfdrDb;
        public double SpurHz;
        public double NoiseFloorDb;
    }

    /// <summary>Complete IEEE 181 / IEEE 1057 / IEEE 2414 / JEDEC JESD65B measurement report over [StartIndex..EndIndex].</summary>
    public sealed class IeeePulseReport
    {
        public int StartIndex;
        public int EndIndex;
        public int SampleCount;
        /// <summary>Finite samples used for block moments. A partial gate is
        /// not a continuous waveform; edge/cycle metrics are unavailable.</summary>
        public int ValidSamples;
        /// <summary>Non-finite samples within the requested gate.</summary>
        public int NonFiniteSamples;

        // IEEE 1057 Full-Gate Block Moments (Welford cancellation-free)
        public double Vmin;
        public double Vmax;
        public double Vpp;
        public double Mean;
        public double Rms;
        public double AcRms;
        public double CrestFactor;

        // R183: IEEE AC/DC Power & Step-Response Metrology
        public double MeanAbsRectified;
        public double AcMeanAbsRectified;
        public double FormFactor;
        public double RippleFactorPercent;
        public double RipplePpPercent;
        public double DcDriftVoltsPerSec;
        /// <summary>IEEE Std 181-2011 step settling time from 50% transition to within ±2% of Vamp around Vtop/Vbase.</summary>
        public double SettlingTime2PctSeconds;

        // IEEE 1057 Exact Sub-Sample Integer-Period Moments (zero fractional-cycle leakage)
        public double CycleMean;
        public double CycleRms;
        public double CycleAcRms;
        public double PulseAreaVoltSeconds;

        // IEEE 181 State Levels & Aberrations
        public bool IsBimodal;
        public double Vbase;
        public double Vtop;
        public double Vamp;
        public double OvershootPosPercent;
        public double OvershootNegPercent;
        public double ResolvedLowVolts;
        public double ResolvedMidVolts;
        public double ResolvedHighVolts;
        /// <summary>R667 (MM-02): the fraction of valid samples that sat
        /// in one of the two dwell bands - the evidence the state test
        /// actually turns on. NaN when no histogram was built. A reader
        /// who sees IsBimodal=false can now tell "this is not a pulse"
        /// (a third of the record dwells, as noise does) from "this is a
        /// pulse with long ramps" (half to two thirds).</summary>
        public double StateDwellFraction;
        /// <summary>R667 (MM-02): why the IEEE 181 top/base reading was
        /// refused, in one phrase, or null when it was accepted. The
        /// refusal used to be silent: the report simply fell back to
        /// vmin/vmax - the min/max reference that top/base exists to
        /// replace - and nothing distinguished that fallback from a
        /// genuine two-state reading.</summary>
        public string StateRefusal;

        // Multi-Cycle Sub-Sample Means
        public int CycleCount;
        public double MeanPeriodSeconds;
        public double MeanFrequencyHz;
        public double MeanPositiveWidthSeconds;
        public double MeanNegativeWidthSeconds;
        public double MeanDuty;
        public double MeanRiseSeconds;
        public double MeanFallSeconds;
        public double MeanRisingSlewVoltsPerSec;
        public double MeanFallingSlewVoltsPerSec;

        // IEEE Std 2414-2020 & JEDEC JESD65B Clock Jitter
        public double OlsClockFrequencyHz;
        /// <summary>RMS OLS residual over K observed edges (SSE / K).</summary>
        public double TieRmsSeconds;
        /// <summary>OLS residual standard error sqrt(SSE / (K-2)), K >= 3.
        /// Its variance estimator assumes an appropriate independent,
        /// homoscedastic residual model; it is not a hardware noise floor.</summary>
        public double TieResidualStdErrorSeconds;
        public double TiePpSeconds;
        public double PeriodJitterRmsSeconds;
        public double PeriodJitterPpSeconds;
        public double C2CJitterRmsSeconds;
        public double C2CJitterPpSeconds;

        public List<IeeeCycleRecord> Cycles;
    }

    /// <summary>Stateless single-pass IEEE Std 181 / 1057 / JEDEC JESD65B analyzer.</summary>
    public static class IeeePulseMetrics
    {
        private const int StateHistogramBins = 256;

        /// <summary>Analyze the entire sample array.</summary>
        public static IeeePulseReport Analyze(
            double[] samples,
            double sampleRateHz,
            ThresholdSet thresholds,
            IeeeReferenceMode referenceMode)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (samples.Length == 0)
            {
                return EmptyReport(0, -1);
            }
            return Analyze(samples, sampleRateHz, 0, samples.Length - 1, thresholds, referenceMode);
        }

        /// <summary>Analyze a gated sample slice [i0..i1] inclusive.</summary>
        public static IeeePulseReport Analyze(
            double[] samples,
            double sampleRateHz,
            int i0,
            int i1,
            ThresholdSet thresholds,
            IeeeReferenceMode referenceMode)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            if (thresholds == null) thresholds = ThresholdSet.Relative10_50_90();
            if (i0 < 0) i0 = 0;
            if (i1 >= samples.Length) i1 = samples.Length - 1;
            if (i1 < i0)
            {
                return EmptyReport(i0, i1);
            }

            int n = i1 - i0 + 1;
            var report = EmptyReport(i0, i1);
            report.SampleCount = n;

            // ---- Fused Pass 1: Welford cancellation-free IEEE 1057 moments + min/max ----
            double vmin = double.PositiveInfinity;
            double vmax = double.NegativeInfinity;
            double wMean = 0.0;
            double wM2 = 0.0;
            int validCount = 0;
            for (int i = i0; i <= i1; i++)
            {
                double v = samples[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                if (v < vmin) vmin = v;
                if (v > vmax) vmax = v;
                validCount++;
                double delta = v - wMean;
                wMean += delta / validCount;
                wM2 += delta * (v - wMean);
            }
            report.ValidSamples = validCount;
            report.NonFiniteSamples = n - validCount;
            if (validCount == 0)
            {
                // A gate with no numeric data is not a zero-volt signal.
                report.Vmin = report.Vmax = report.Vpp = double.NaN;
                report.Mean = report.Rms = report.AcRms = report.CrestFactor = double.NaN;
                report.MeanAbsRectified = report.AcMeanAbsRectified = double.NaN;
                report.DcDriftVoltsPerSec = double.NaN;
                report.Vbase = report.Vtop = report.Vamp = double.NaN;
                report.OvershootPosPercent = report.OvershootNegPercent = double.NaN;
                report.ResolvedLowVolts = report.ResolvedMidVolts = report.ResolvedHighVolts = double.NaN;
                return report;
            }

            double vpp = vmax - vmin;
            double mean = wMean;
            double acVar = Math.Max(0.0, wM2 / validCount);
            double acRms = Math.Sqrt(acVar);
            double rms = Math.Sqrt(mean * mean + acVar);
            double peakAbs = Math.Max(Math.Abs(vmin), Math.Abs(vmax));

            report.Vmin = vmin;
            report.Vmax = vmax;
            report.Vpp = vpp;
            report.Mean = mean;
            report.Rms = rms;
            report.AcRms = acRms;
            report.CrestFactor = rms > 1e-15 ? (peakAbs / rms) : 0.0;

            // ---- R183: Rectified Mean, Form Factor, DC Ripple %, & OLS DC Drift (V/s) ----
            double sumAbs = 0.0;
            double sumAcAbs = 0.0;
            double idxMean = 0.5 * (i0 + i1);
            double sXX = 0.0;
            double sXY = 0.0;
            for (int i = i0; i <= i1; i++)
            {
                double v = samples[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                sumAbs += Math.Abs(v);
                double dv = v - mean;
                sumAcAbs += Math.Abs(dv);
                double di = i - idxMean;
                sXX += di * di;
                sXY += di * dv;
            }
            double rectMean = sumAbs / validCount;
            double acRectMean = sumAcAbs / validCount;
            report.MeanAbsRectified = rectMean;
            report.AcMeanAbsRectified = acRectMean;
            report.FormFactor = acRectMean > 1e-12
                ? (acRms / acRectMean)
                : (rectMean > 1e-12 ? (rms / rectMean) : double.NaN);
            double absDc = Math.Abs(mean);
            report.RippleFactorPercent = absDc > 1e-6 ? (100.0 * acRms / absDc) : double.NaN;
            report.RipplePpPercent = absDc > 1e-6 ? (100.0 * vpp / absDc) : double.NaN;
            // The old centred-index formula assumes the entire grid exists.
            // Do not report a fitted slope for a partially observed gate.
            report.DcDriftVoltsPerSec = validCount != n ? double.NaN
                : (sXX > 0.0 ? ((sXY / sXX) * sampleRateHz) : 0.0);

            // ---- IEEE Std 181-2011 256-bin Bimodal State Level Extraction ----
            double vbase = vmin;
            double vtop = vmax;
            bool isBimodal = false;
            double osPosPct = 0.0;
            double osNegPct = 0.0;
            // R667 (MM-02): the evidence and the verdict travel together.
            double dwellFraction = double.NaN;
            string stateRefusal = "the record is too short or too flat to hold two states";

            if (vpp > 1e-12 && validCount >= 8)
            {
                var counts = new int[StateHistogramBins];
                double invW = StateHistogramBins / vpp;
                for (int i = i0; i <= i1; i++)
                {
                    double v = samples[i];
                    if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                    int b = (int)Math.Floor((v - vmin) * invW);
                    if (b < 0) b = 0;
                    else if (b >= StateHistogramBins) b = StateHistogramBins - 1;
                    counts[b]++;
                }

                int half = StateHistogramBins / 2;
                int loIdx = 0;
                int loCnt = -1;
                for (int k = 0; k < half; k++)
                {
                    int c3 = counts[k]
                        + (k > 0 ? counts[k - 1] : 0)
                        + (k + 1 < half ? counts[k + 1] : 0);
                    if (c3 > loCnt)
                    {
                        loCnt = c3;
                        loIdx = k;
                    }
                }

                int hiIdx = half;
                int hiCnt = -1;
                for (int k = half; k < StateHistogramBins; k++)
                {
                    int c3 = counts[k]
                        + (k > half ? counts[k - 1] : 0)
                        + (k + 1 < StateHistogramBins ? counts[k + 1] : 0);
                    if (c3 > hiCnt)
                    {
                        hiCnt = c3;
                        hiIdx = k;
                    }
                }

                int valleyCnt = validCount;
                for (int k = loIdx; k <= hiIdx; k++)
                {
                    if (counts[k] < valleyCnt) valleyCnt = counts[k];
                }

                double binW = vpp / StateHistogramBins;
                double candBase = vmin + (loIdx + 0.5) * binW;
                double candTop = vmin + (hiIdx + 0.5) * binW;
                // R652 (MM-02): the support gate USED TO BE max(4, 6% of
                // the record), and that 6% was a DUTY ASSUMPTION wearing
                // the clothes of a statistical floor. IEEE Std 181 makes
                // no such assumption: a 3% duty pulse has two states and
                // a top/base, it simply spends little time at the top.
                // Because the mode support was measured against the WHOLE
                // RECORD, any duty below ~6% (or above ~94%) was rejected
                // no matter how clean it was, and the report silently fell
                // back to vmin/vmax -- which is precisely the min/max
                // reference that IEEE 181 top/base exists to replace, and
                // it rides the overshoot.
                //
                // MEASURED over a duty x SNR grid with the edges scaled to
                // the shorter state (mirror_r652_pulse_states.py): the old
                // gate recognised 5 of 13 clean duties between 2% and 98%;
                // this one recognises 13 of 13. The loosening was NOT free
                // to assume -- it was paid for by sweeping 6 unimodal
                // families (sine, triangle, sawtooth, noise-only,
                // sine+2nd, ramp) across 8 SNRs down to 6 dB: 144 cases,
                // ZERO false positives, at this gate and at the shipped
                // one alike. The absolute floor rises 4 -> 8 samples so a
                // handful of bins can never pass as a state, and the
                // valley test (<= 45% of the SMALLER mode) tightens as the
                // smaller mode shrinks, so a short state is held to a
                // STRICTER separation, not a looser one.
                int minModeSupport = Math.Max(8, (int)(0.01 * validCount));
                int smallerMode = Math.Min(loCnt, hiCnt);

                // A sine's sample histogram is naturally U-shaped: peaks
                // and an empty valley alone do not establish flat pulse
                // states. Require sustained population near each candidate,
                // relative to its own half of the histogram so an uneven
                // pulse duty is not treated like a balanced one. This is a
                // conservative waveform heuristic, not certification of
                // IEEE conformance or a guarantee for undersampled signals.
                long loPopulation = 0, hiPopulation = 0, loNear = 0, hiNear = 0;
                // R667 (MM-02): the band is 8% of the STATE SEPARATION,
                // not 8% of vpp.
                //
                // THE DEFECT. vpp is vmax - vmin, so it contains the
                // overshoot, the undershoot and both noise tails. The
                // dwell gate is the NOISE DEFENCE of this test (R652 put
                // it there for exactly that), and pricing its width in
                // vpp made it widen as noise rose: at 6 dB SNR the tails
                // alone can add tens of percent to vpp, and the gate that
                // is supposed to reject noise relaxed in proportion. A
                // 20%/20% overshoot pair does the same thing for a
                // perfectly good pulse - vpp is then 1.4x the separation
                // and the "8%" band is really 11.2% of the quantity IEEE
                // 181 defines the states against.
                //
                // THE REPAIR costs nothing a clean pulse has: with no
                // overshoot and no tails vpp EQUALS candTop - candBase
                // and the band is bit-identical to the shipped one. It
                // only stops growing where growth was never earned. The
                // separation cannot collapse either - the acceptance
                // clause below already requires it to be at least 20% of
                // vpp, so the band is never narrower than 1.6% of vpp.
                double stateSeparation = candTop - candBase;
                double dwellBand = 0.08 * (stateSeparation > 0.0 ? stateSeparation : vpp);
                for (int k = 0; k < StateHistogramBins; k++)
                {
                    double center = vmin + (k + 0.5) * binW;
                    if (k < half)
                    {
                        loPopulation += counts[k];
                        if (Math.Abs(center - candBase) <= dwellBand) loNear += counts[k];
                    }
                    else
                    {
                        hiPopulation += counts[k];
                        if (Math.Abs(center - candTop) <= dwellBand) hiNear += counts[k];
                    }
                }

                // R652 (MM-02), THE OTHER HALF OF THE SAME CORRECTION:
                // dropping the duty assumption above would have bought
                // the short-duty pulses at the price of NOISE. Measured:
                // with the looser support gate and nothing else, 160
                // unimodal draws produced 5 false states at 6 dB SNR and
                // 2 at 10 dB where the old gate produced none -- a real
                // regression, and shipping it quietly would have traded
                // one wrong answer for another.
                //
                // The guard that pays for it is not another duty rule, it
                // is the DEFINITION: A WAVEFORM WITH TWO STATES SPENDS
                // MOST OF ITS TIME AT THEM. Noise does not -- its samples
                // spread across the whole range, so only a third of them
                // land in the two dwell bands. Requiring 70% of the
                // record to sit within 8% of vpp of one level or the
                // other costs nothing a pulse has and everything noise
                // lacks. MEASURED: 13 of 13 clean duties from 2% to 98%
                // AND zero false positives at 6, 10, 14 and 20 dB -- the
                // first configuration that beats the shipped gate on BOTH
                // axes rather than trading them.
                //
                // ITS COST, DECLARED: a pulse whose ramps occupy more
                // than about 15% of the period EACH (30% of the record in
                // transition) no longer qualifies. That is a trapezoid on
                // its way to being a triangle, and IEEE 181 top/base is
                // already a doubtful reading there.
                // R667 (MM-02): the dwell evidence is recorded whether or
                // not the gate passes. A refusal with no number behind it
                // cannot be audited across a duty x noise grid, which is
                // exactly what this row asks for.
                dwellFraction = validCount > 0
                    ? (double)(loNear + hiNear) / validCount : double.NaN;

                // R667 (MM-02): one clause, one phrase. Evaluated in the
                // same order as the gate so the FIRST failing clause is
                // the one reported.
                if ((candTop - candBase) < 0.20 * vpp)
                    stateRefusal = "the two candidate levels are less than 20% of vpp apart";
                else if (smallerMode < minModeSupport)
                    stateRefusal = "the shorter state holds fewer than "
                        + minModeSupport.ToString(CultureInfo.InvariantCulture) + " samples";
                else if (valleyCnt > 0.45 * smallerMode)
                    stateRefusal = "the valley between the levels is not empty enough "
                        + "relative to the shorter state";
                else if (loPopulation <= 0 || hiPopulation <= 0)
                    stateRefusal = "one half of the amplitude range is empty";
                else if ((loNear + hiNear) < 0.70 * validCount)
                    stateRefusal = "only "
                        + (100.0 * dwellFraction).ToString("0.0", CultureInfo.InvariantCulture)
                        + "% of the record dwells at a level, under the 70% a two-state "
                        + "waveform must show (long ramps and noise both land here)";
                else if (loNear < 0.55 * loPopulation || hiNear < 0.55 * hiPopulation)
                    stateRefusal = "the samples in one half are spread rather than "
                        + "gathered at that half's level";
                else
                    stateRefusal = null;

                if ((candTop - candBase) >= 0.20 * vpp
                    && smallerMode >= minModeSupport
                    && valleyCnt <= 0.45 * smallerMode
                    && loPopulation > 0 && hiPopulation > 0
                    && (loNear + hiNear) >= 0.70 * validCount
                    && loNear >= 0.55 * loPopulation && hiNear >= 0.55 * hiPopulation)
                {
                    long wLo = 0;
                    double sLo = 0.0;
                    int loStart = Math.Max(0, loIdx - 2);
                    int loEnd = Math.Min(half - 1, loIdx + 2);
                    for (int k = loStart; k <= loEnd; k++)
                    {
                        wLo += counts[k];
                        sLo += counts[k] * (vmin + (k + 0.5) * binW);
                    }

                    long wHi = 0;
                    double sHi = 0.0;
                    int hiStart = Math.Max(half, hiIdx - 2);
                    int hiEnd = Math.Min(StateHistogramBins - 1, hiIdx + 2);
                    for (int k = hiStart; k <= hiEnd; k++)
                    {
                        wHi += counts[k];
                        sHi += counts[k] * (vmin + (k + 0.5) * binW);
                    }

                    if (wLo <= 0 || wHi <= 0 || (sHi / wHi) <= (sLo / wLo))
                    {
                        // R667 (MM-02): the gate passed and the refinement
                        // still failed to order the two means. Rare, and it
                        // used to leave StateRefusal reading "accepted".
                        stateRefusal = "the refined level means did not come out in order";
                    }
                    if (wLo > 0 && wHi > 0 && (sHi / wHi) > (sLo / wLo))
                    {
                        isBimodal = true;
                        vbase = sLo / wLo;
                        vtop = sHi / wHi;
                        double stateAmp = vtop - vbase;
                        if (stateAmp > 1e-12)
                        {
                            osPosPct = Math.Max(0.0, (vmax - vtop) / stateAmp * 100.0);
                            osNegPct = Math.Max(0.0, (vbase - vmin) / stateAmp * 100.0);
                        }
                    }
                }
            }

            report.IsBimodal = isBimodal;
            report.StateDwellFraction = dwellFraction;
            report.StateRefusal = isBimodal ? null : stateRefusal;
            report.Vbase = vbase;
            report.Vtop = vtop;
            report.Vamp = vtop - vbase;
            report.OvershootPosPercent = osPosPct;
            report.OvershootNegPercent = osNegPct;

            double refLo = (referenceMode == IeeeReferenceMode.Ieee181TopBase && isBimodal) ? vbase : vmin;
            double refHi = (referenceMode == IeeeReferenceMode.Ieee181TopBase && isBimodal) ? vtop : vmax;
            if (refHi < refLo)
            {
                refLo = vmin;
                refHi = vmax;
            }

            double lowV;
            double midV;
            double highV;
            thresholds.Levels(refLo, refHi, out lowV, out midV, out highV);
            report.ResolvedLowVolts = lowV;
            report.ResolvedMidVolts = midV;
            report.ResolvedHighVolts = highV;

            // Moments and levels above describe only the finite samples.
            // Do not synthesize an edge, a period, or jitter across a hole;
            // in particular ThresholdMath's single-edge fallback deliberately
            // rejects non-finite input. The report counts the partial gate.
            if (report.NonFiniteSamples != 0 || !(highV > midV && midV > lowV) || n < 2)
            {
                return report;
            }

            // ---- Sub-Sample Schmitt-Armed Crossing Extraction ----
            double spanHalf = Math.Min(midV - lowV, highV - midV);
            double band = Math.Max(0.0, Math.Min(0.05 * vpp, 0.25 * spanHalf));

            var riseIdx = new List<int>();
            var riseTime = new List<double>();
            var fallIdx = new List<int>();
            var fallTime = new List<double>();

            bool upArmed = samples[i0] < midV;
            bool downArmed = samples[i0] > midV;

            for (int i = i0 + 1; i <= i1; i++)
            {
                double s = samples[i];
                if (double.IsNaN(s) || double.IsInfinity(s)) continue;

                if (!upArmed)
                {
                    if (s < midV - band) upArmed = true;
                }
                else if (s >= midV + band)
                {
                    int m = i;
                    while (m > i0 + 1 && !(samples[m - 1] < midV && samples[m] >= midV))
                    {
                        m--;
                    }
                    riseIdx.Add(m);
                    riseTime.Add(InterpolateCrossing(samples, m, midV));
                    upArmed = false;
                }

                if (!downArmed)
                {
                    if (s > midV + band) downArmed = true;
                }
                else if (s <= midV - band)
                {
                    int m = i;
                    while (m > i0 + 1 && !(samples[m - 1] >= midV && samples[m] < midV))
                    {
                        m--;
                    }
                    fallIdx.Add(m);
                    fallTime.Add(InterpolateCrossing(samples, m, midV));
                    downArmed = false;
                }
            }

            // Single-edge fallback when neither polarity has >= 2 crossings in a short gate.
            // Uses resolved (lowV, midV, highV) directly so IEEE Std 181 Vbase/Vtop reference law is honored.
            if (riseIdx.Count < 2 && fallIdx.Count < 2)
            {
                ThresholdSet resolvedSet = ThresholdSet.Absolute(lowV, midV, highV);
                double singleRise = ThresholdMath.RiseTime(samples, sampleRateHz, i0, i1, resolvedSet);
                double singleFall = ThresholdMath.FallTime(samples, sampleRateHz, i0, i1, resolvedSet);
                report.MeanRiseSeconds = singleRise;
                report.MeanFallSeconds = singleFall;
                if (!double.IsNaN(singleRise) && singleRise > 1e-15)
                {
                    report.MeanRisingSlewVoltsPerSec = (highV - lowV) / singleRise;
                }
                if (!double.IsNaN(singleFall) && singleFall > 1e-15)
                {
                    report.MeanFallingSlewVoltsPerSec = (highV - lowV) / singleFall;
                }
                if (riseIdx.Count == 1)
                {
                    int endPlat = fallIdx.Count >= 1 && fallIdx[0] > riseIdx[0] ? fallIdx[0] : i1;
                    report.SettlingTime2PctSeconds = ComputeSettlingSeconds(samples, riseIdx[0], riseTime[0], endPlat, refHi, 0.02 * (refHi - refLo), sampleRateHz);
                }
                else if (fallIdx.Count == 1)
                {
                    int endPlat = riseIdx.Count >= 1 && riseIdx[0] > fallIdx[0] ? riseIdx[0] : i1;
                    report.SettlingTime2PctSeconds = ComputeSettlingSeconds(samples, fallIdx[0], fallTime[0], endPlat, refLo, 0.02 * (refHi - refLo), sampleRateHz);
                }
                return report;
            }

            bool risingAnchor = riseIdx.Count >= 2;
            List<int> priIdx = risingAnchor ? riseIdx : fallIdx;
            List<double> priTime = risingAnchor ? riseTime : fallTime;
            List<int> secIdx = risingAnchor ? fallIdx : riseIdx;
            List<double> secTime = risingAnchor ? fallTime : riseTime;
            var activeEdgeTimes = new List<double>(priTime.Count);

            double invFs = 1.0 / sampleRateHz;
            int secCur = 0;
            int prevSecSample = i0;
            double sumPeriod = 0.0;
            double sumPosW = 0.0;
            double sumNegW = 0.0;
            double sumDuty = 0.0;
            int dutyN = 0;
            double sumRise = 0.0;
            int riseN = 0;
            double sumFall = 0.0;
            int fallN = 0;
            double sumSlewPos = 0.0;
            int slewPosN = 0;
            double sumSlewNeg = 0.0;
            int slewNegN = 0;
            double sumSettle = 0.0;
            int settleN = 0;
            double settleBand = 0.02 * Math.Max(1e-12, refHi - refLo);
            double sumD1Total = 0.0;
            double sumD2Total = 0.0;
            double sumSpanSamples = 0.0;

            for (int k = 0; k + 1 < priIdx.Count; k++)
            {
                int aIdx = priIdx[k];
                double aT = priTime[k];
                int anIdx = priIdx[k + 1];
                double anT = priTime[k + 1];
                if (anT <= aT || anIdx <= aIdx) continue;

                if (activeEdgeTimes.Count == 0)
                {
                    activeEdgeTimes.Add(aT);
                }
                activeEdgeTimes.Add(anT);

                while (secCur < secIdx.Count && secTime[secCur] <= aT)
                {
                    prevSecSample = secIdx[secCur];
                    secCur++;
                }
                bool hasSec = secCur < secIdx.Count && secTime[secCur] < anT;
                int bIdx = hasSec ? secIdx[secCur] : -1;
                double bT = hasSec ? secTime[secCur] : 0.0;

                double periodSec = (anT - aT) * invFs;
                double freqHz = 1.0 / periodSec;
                double firstHalf = hasSec ? ((bT - aT) * invFs) : double.NaN;
                double secondHalf = hasSec ? ((anT - bT) * invFs) : double.NaN;
                double posW = risingAnchor ? firstHalf : secondHalf;
                double negW = risingAnchor ? secondHalf : firstHalf;
                double duty = hasSec ? (posW / periodSec) : double.NaN;

                // Per-cycle min/max + exact sub-sample piecewise-linear moments over [aT .. anT]
                double cMin = samples[aIdx];
                double cMax = samples[aIdx];
                for (int m = aIdx; m < anIdx; m++)
                {
                    double cv = samples[m];
                    if (cv < cMin) cMin = cv;
                    if (cv > cMax) cMax = cv;
                }
                double cycMeanV;
                double cycAcRmsV;
                double cycRmsV;
                double cycAreaVs;
                double segD1;
                double segD2;
                IntegrateLinearSpan(samples, aT, anT, mean, invFs,
                    out cycMeanV, out cycAcRmsV, out cycRmsV, out cycAreaVs, out segD1, out segD2);
                sumD1Total += segD1;
                sumD2Total += segD2;
                sumSpanSamples += (anT - aT);

                // Bounded sub-sample Rise Time & Fall Time
                double riseSec;
                double fallSec;
                if (risingAnchor)
                {
                    int endRise = hasSec ? bIdx : anIdx;
                    riseSec = ComputeBoundedRiseSeconds(samples, i0, prevSecSample, aIdx, endRise, lowV, highV, sampleRateHz);
                    fallSec = hasSec
                        ? ComputeBoundedFallSeconds(samples, i0, aIdx, bIdx, anIdx, lowV, highV, sampleRateHz)
                        : double.NaN;
                }
                else
                {
                    int endFall = hasSec ? bIdx : anIdx;
                    fallSec = ComputeBoundedFallSeconds(samples, i0, prevSecSample, aIdx, endFall, lowV, highV, sampleRateHz);
                    riseSec = hasSec
                        ? ComputeBoundedRiseSeconds(samples, i0, aIdx, bIdx, anIdx, lowV, highV, sampleRateHz)
                        : double.NaN;
                }
                double slewPos = (!double.IsNaN(riseSec) && riseSec > 1e-15) ? ((highV - lowV) / riseSec) : double.NaN;
                double slewNeg = (!double.IsNaN(fallSec) && fallSec > 1e-15) ? ((highV - lowV) / fallSec) : double.NaN;

                var rec = new IeeeCycleRecord
                {
                    StartTimeSeconds = (aT - i0) * invFs,
                    PeriodSeconds = periodSec,
                    FrequencyHz = freqHz,
                    PositiveWidthSeconds = posW,
                    NegativeWidthSeconds = negW,
                    Duty = duty,
                    RiseSeconds = riseSec,
                    FallSeconds = fallSec,
                    RisingSlewVoltsPerSec = slewPos,
                    FallingSlewVoltsPerSec = slewNeg,
                    C2CJitterSeconds = 0.0,
                    TieSeconds = 0.0,
                    Vmin = cMin,
                    Vmax = cMax,
                    Vpp = cMax - cMin,
                    Mean = cycMeanV,
                    Rms = cycRmsV,
                    AreaVoltSeconds = cycAreaVs
                };
                report.Cycles.Add(rec);

                sumPeriod += periodSec;
                if (hasSec)
                {
                    sumPosW += posW;
                    sumNegW += negW;
                    sumDuty += duty;
                    dutyN++;
                }
                if (!double.IsNaN(riseSec))
                {
                    sumRise += riseSec;
                    riseN++;
                }
                if (!double.IsNaN(fallSec))
                {
                    sumFall += fallSec;
                    fallN++;
                }
                if (!double.IsNaN(slewPos))
                {
                    sumSlewPos += slewPos;
                    slewPosN++;
                }
                if (!double.IsNaN(slewNeg))
                {
                    sumSlewNeg += slewNeg;
                    slewNegN++;
                }
                if (hasSec)
                {
                    double targetLevel = risingAnchor ? refHi : refLo;
                    double ts = ComputeSettlingSeconds(samples, aIdx, aT, bIdx, targetLevel, settleBand, sampleRateHz);
                    if (!double.IsNaN(ts))
                    {
                        sumSettle += ts;
                        settleN++;
                    }
                }
            }

            int cycN = report.Cycles.Count;
            report.CycleCount = cycN;
            if (settleN > 0)
            {
                report.SettlingTime2PctSeconds = sumSettle / settleN;
            }
            if (cycN > 0)
            {
                report.MeanPeriodSeconds = sumPeriod / cycN;
                report.MeanFrequencyHz = report.MeanPeriodSeconds > 0.0 ? (1.0 / report.MeanPeriodSeconds) : double.NaN;
                if (sumSpanSamples > 0.0)
                {
                    double meanDelta = sumD1Total / sumSpanSamples;
                    double cycMean = mean + meanDelta;
                    double cycAcVar = Math.Max(0.0, (sumD2Total / sumSpanSamples) - meanDelta * meanDelta);
                    report.CycleMean = cycMean;
                    report.CycleAcRms = Math.Sqrt(cycAcVar);
                    report.CycleRms = Math.Sqrt(cycMean * cycMean + cycAcVar);
                    report.PulseAreaVoltSeconds = cycMean * (sumSpanSamples * invFs / cycN);
                }
                if (dutyN > 0)
                {
                    report.MeanPositiveWidthSeconds = sumPosW / dutyN;
                    report.MeanNegativeWidthSeconds = sumNegW / dutyN;
                    report.MeanDuty = sumDuty / dutyN;
                }
                if (riseN > 0) report.MeanRiseSeconds = sumRise / riseN;
                if (fallN > 0) report.MeanFallSeconds = sumFall / fallN;
                if (slewPosN > 0) report.MeanRisingSlewVoltsPerSec = sumSlewPos / slewPosN;
                if (slewNegN > 0) report.MeanFallingSlewVoltsPerSec = sumSlewNeg / slewNegN;
            }

            // ---- IEEE Std 2414-2020 OLS Clock TIE + JEDEC JESD65B Period & C2C Jitter ----
            if (cycN >= 1 && activeEdgeTimes.Count == cycN + 1)
            {
                if (cycN == 1)
                {
                    report.OlsClockFrequencyHz = report.MeanFrequencyHz;
                }
                else
                {
                    int edgeK = activeEdgeTimes.Count;
                    double kMean = 0.5 * (edgeK - 1);
                    double tMean = 0.0;
                    for (int k = 0; k < edgeK; k++)
                    {
                        tMean += (activeEdgeTimes[k] - i0) * invFs;
                    }
                    tMean /= edgeK;

                    double sKK = (double)edgeK * ((double)edgeK * edgeK - 1.0) / 12.0;
                    double sKT = 0.0;
                    for (int k = 0; k < edgeK; k++)
                    {
                        double tk = (activeEdgeTimes[k] - i0) * invFs;
                        sKT += (k - kMean) * (tk - tMean);
                    }
                    double tOls = sKK > 0.0 ? (sKT / sKK) : report.MeanPeriodSeconds;
                    double t0Ols = tMean - kMean * tOls;
                    report.OlsClockFrequencyHz = tOls > 0.0 ? (1.0 / tOls) : report.MeanFrequencyHz;

                    double tieSq = 0.0;
                    double tieMin = double.PositiveInfinity;
                    double tieMax = double.NegativeInfinity;
                    for (int k = 0; k < edgeK; k++)
                    {
                        double tk = (activeEdgeTimes[k] - i0) * invFs;
                        double tie = tk - (t0Ols + k * tOls);
                        tieSq += tie * tie;
                        if (tie < tieMin) tieMin = tie;
                        if (tie > tieMax) tieMax = tie;
                        if (k < cycN)
                        {
                            report.Cycles[k].TieSeconds = tie;
                        }
                    }
                    report.TieRmsSeconds = Math.Sqrt(tieSq / edgeK);
                    report.TieResidualStdErrorSeconds = Math.Sqrt(tieSq / (edgeK - 2));
                    report.TiePpSeconds = tieMax - tieMin;
                }
            }

            if (cycN >= 2)
            {
                double pMean = report.MeanPeriodSeconds;
                double pVar = 0.0;
                double pMin = report.Cycles[0].PeriodSeconds;
                double pMax = pMin;
                double c2cSq = 0.0;
                double c2cMax = 0.0;

                for (int k = 0; k < cycN; k++)
                {
                    double p = report.Cycles[k].PeriodSeconds;
                    double dp = p - pMean;
                    pVar += dp * dp;
                    if (p < pMin) pMin = p;
                    if (p > pMax) pMax = p;

                    if (k > 0)
                    {
                        double c2c = Math.Abs(p - report.Cycles[k - 1].PeriodSeconds);
                        report.Cycles[k].C2CJitterSeconds = c2c;
                        c2cSq += c2c * c2c;
                        if (c2c > c2cMax) c2cMax = c2c;
                    }
                }
                report.Cycles[0].C2CJitterSeconds = report.Cycles[1].C2CJitterSeconds;
                report.PeriodJitterRmsSeconds = Math.Sqrt(pVar / cycN);
                report.PeriodJitterPpSeconds = pMax - pMin;
                report.C2CJitterRmsSeconds = Math.Sqrt(c2cSq / (cycN - 1));
                report.C2CJitterPpSeconds = c2cMax;
            }

            return report;
        }

        // IEEE Std 1241-2010 Eq. (90) exact constants: 10*log10(1.5) and 20*log10(2).
        private static readonly double IdealQuantizationOffsetDb = 10.0 * Math.Log10(1.5);
        private static readonly double IdealDbPerBit = 20.0 * Math.Log10(2.0);

        /// <summary>IEEE Std 1241-2010 / IEEE Std 1057 spectral dynamic quality over the full sample array.</summary>
        public static IeeeSpectralReport AnalyzeSpectralQuality(double[] samples, double sampleRateHz)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (samples.Length < 64) return EmptySpectralReport();
            return AnalyzeSpectralQuality(samples, sampleRateHz, 0, samples.Length - 1);
        }

        /// <summary>
        /// IEEE Std 1241-2010 / IEEE Std 1057 dynamic spectral quality analyzer over [i0..i1].
        /// Uses DC-removed 4-term Blackman-Harris windowing + Quinn sub-bin carrier estimator
        /// and exact Parseval one-sided bin power integration (SINAD, ENOB, THD+N, THD, SNR, SFDR).
        /// </summary>
        public static IeeeSpectralReport AnalyzeSpectralQuality(
            double[] samples, double sampleRateHz, int i0, int i1)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0.0)
            {
                return EmptySpectralReport();
            }
            if (i0 < 0) i0 = 0;
            if (i1 >= samples.Length) i1 = samples.Length - 1;
            int span = i1 - i0 + 1;
            if (span < 64) return EmptySpectralReport();

            int cap = Math.Min(65536, span);
            int fftN = 64;
            while ((fftN << 1) <= cap) fftN <<= 1;

            int offset = i0 + (span - fftN) / 2;
            var block = new double[fftN];
            double minV = double.PositiveInfinity;
            double maxV = double.NegativeInfinity;
            for (int i = 0; i < fftN; i++)
            {
                double v = samples[offset + i];
                if (double.IsNaN(v) || double.IsInfinity(v)) return EmptySpectralReport();
                if (v < minV) minV = v;
                if (v > maxV) maxV = v;
                block[i] = v;
            }
            if (maxV - minV <= 1e-14) return EmptySpectralReport();

            SpectrumResult spec = SpectrumAnalyzer.Analyze(
                block, sampleRateHz, WindowKind.BlackmanHarris, 10,
                null, InterpolationMethod.WindowMatched, true, true, false);
            if (spec == null || spec.NonFiniteSamples > 0 || spec.Re == null || spec.Im == null)
            {
                return EmptySpectralReport();
            }

            int bins = fftN / 2 + 1;
            int guard = WindowFunctions.MainLobeHalfWidthBins(WindowKind.BlackmanHarris, null);
            // Search the complete non-DC band before deciding whether the
            // carrier is resolvable. Skipping low bins can relabel a weak
            // sidelobe or numerical noise as the fundamental.
            int peak = 1;
            double peakPow = -1.0;
            for (int k = 1; k < bins; k++)
            {
                double w = (k == bins - 1) ? 1.0 : 2.0;
                double p = w * (spec.Re[k] * spec.Re[k] + spec.Re[k] * 0.0 + spec.Im[k] * spec.Im[k]);
                if (p > peakPow)
                {
                    peakPow = p;
                    peak = k;
                }
            }
            if (!(peakPow > 0.0) || peak <= guard) return EmptySpectralReport();

            int sigLo = Math.Max(1, peak - guard);
            int sigHi = Math.Min(bins - 1, peak + guard);
            int dcPocket = Math.Min(guard, Math.Max(0, sigLo - 1));
            double pSig = 0.0;
            for (int k = sigLo; k <= sigHi; k++)
            {
                double w = (k == bins - 1) ? 1.0 : 2.0;
                pSig += w * (spec.Re[k] * spec.Re[k] + spec.Im[k] * spec.Im[k]);
            }
            if (!(pSig > 0.0)) return EmptySpectralReport();

            double f0 = (spec.FundamentalHz > 0.0 && Math.Abs((spec.FundamentalHz * fftN / sampleRateHz) - peak) <= 1.5
                && spec.InterpolatedFundamentalHz > 0.0)
                ? spec.InterpolatedFundamentalHz
                : (peak * sampleRateHz / fftN);
            double k0Exact = f0 * fftN / sampleRateHz;
            var isHarm = new bool[bins];
            for (int h = 2; h <= 10; h++)
            {
                // Real-sampled harmonics above Nyquist fold back into
                // the one-sided spectrum; they are not broadband noise.
                int hk = (int)Math.Round(h * k0Exact) % fftN;
                if (hk > fftN / 2) hk = fftN - hk;
                // An alias overlapping DC or the carrier cannot be
                // separated from it; do not count carrier leakage as THD.
                if (hk - guard <= dcPocket || (hk - guard <= sigHi && hk + guard >= sigLo)) continue;
                int hLo = hk - guard;
                int hHi = Math.Min(bins - 1, hk + guard);
                for (int k = hLo; k <= hHi; k++) isHarm[k] = true;
            }

            double pNad = 0.0;
            double pHarm = 0.0;
            int spurBin = 0;
            double spurDb = SpectrumAnalyzer.DbFloor;
            for (int k = dcPocket + 1; k < bins; k++)
            {
                if (k >= sigLo && k <= sigHi) continue;
                double w = (k == bins - 1) ? 1.0 : 2.0;
                double p = w * (spec.Re[k] * spec.Re[k] + spec.Im[k] * spec.Im[k]);
                pNad += p;
                if (isHarm[k]) pHarm += p;
                if (spec.Db != null && k < spec.Db.Length && (spurBin == 0 || spec.Db[k] > spurDb))
                {
                    spurBin = k;
                    spurDb = spec.Db[k];
                }
            }

            double pNoise = Math.Max(0.0, pNad - pHarm);
            double sinadDb = pNad > 0.0 ? (10.0 * Math.Log10(pSig / pNad)) : 140.0;
            double thdDb = pHarm > 0.0 ? (10.0 * Math.Log10(pHarm / pSig)) : -140.0;
            double snrDb = pNoise > 0.0 ? (10.0 * Math.Log10(pSig / pNoise)) : 140.0;
            double enob = Math.Max(0.0, (sinadDb - IdealQuantizationOffsetDb) / IdealDbPerBit);

            double carrierDb = spec.LobeFitAmplitude > 0.0
                ? (20.0 * Math.Log10(spec.LobeFitAmplitude))
                : (spec.Db != null && peak < spec.Db.Length ? spec.Db[peak] : 0.0);
            // A raw spur-bin height suffers window scalloping for an
            // off-bin tone. Apply the same window-matched interpolation
            // used for the carrier when both neighbouring bins exist.
            double spurDelta = 0.0;
            if (spurBin > 0 && spurBin < bins - 1)
            {
                double fittedSpur;
                double delta = PeakInterpolation.EstimateDeltaWindowMatched(
                    spec.Re, spec.Im, spurBin, WindowFunctions.Coefficients(WindowKind.BlackmanHarris), true, out fittedSpur);
                if (fittedSpur > 0.0 && !double.IsInfinity(fittedSpur))
                {
                    spurDelta = delta;
                }
            }
            // Compare total window-lobe power to the carrier lobe, not a
            // single scalloped bin. This assumes a resolvable isolated spur;
            // nearby tones/noise can contaminate the same pocket.
            double pSpur = 0.0;
            if (spurBin > 0)
            {
                int spurLo = Math.Max(dcPocket + 1, spurBin - guard);
                int spurHi = Math.Min(bins - 1, spurBin + guard);
                for (int k = spurLo; k <= spurHi; k++)
                {
                    if (k >= sigLo && k <= sigHi) continue;
                    double w = (k == bins - 1) ? 1.0 : 2.0;
                    pSpur += w * (spec.Re[k] * spec.Re[k] + spec.Im[k] * spec.Im[k]);
                }
            }
            double sfdrDb = pSpur > 0.0 ? Math.Max(0.0, 10.0 * Math.Log10(pSig / pSpur)) : 140.0;

            return new IeeeSpectralReport
            {
                IsValid = true,
                FftLength = fftN,
                FundamentalHz = f0,
                SinadDb = sinadDb,
                Enob = enob,
                ThdPlusNDb = -sinadDb,
                ThdPlusNPercent = pNad > 0.0 ? (100.0 * Math.Sqrt(pNad / pSig)) : 0.0,
                ThdDb = thdDb,
                ThdPercent = pHarm > 0.0 ? (100.0 * Math.Sqrt(pHarm / pSig)) : 0.0,
                SnrDb = snrDb,
                SfdrDb = sfdrDb,
                SpurHz = spurBin > 0 ? ((spurBin + spurDelta) * sampleRateHz / fftN) : 0.0,
                NoiseFloorDb = spec.NoiseFloorDb - carrierDb
            };
        }

        private static IeeeSpectralReport EmptySpectralReport()
        {
            return new IeeeSpectralReport
            {
                IsValid = false,
                FftLength = 0,
                FundamentalHz = double.NaN,
                SinadDb = double.NaN,
                Enob = double.NaN,
                ThdPlusNDb = double.NaN,
                ThdPlusNPercent = double.NaN,
                ThdDb = double.NaN,
                ThdPercent = double.NaN,
                SnrDb = double.NaN,
                SfdrDb = double.NaN,
                SpurHz = double.NaN,
                NoiseFloorDb = double.NaN
            };
        }

        private static void IntegrateLinearSpan(
            double[] x, double tA, double tB, double anchor, double invFs,
            out double meanV, out double acRmsV, out double rmsV, out double areaVs,
            out double intD1, out double intD2)
        {
            intD1 = 0.0;
            intD2 = 0.0;
            int lastIdx = x.Length - 1;
            if (tA < 0.0) tA = 0.0;
            if (tB > lastIdx) tB = lastIdx;
            double span = tB - tA;
            if (!(span > 1e-15))
            {
                int idx = Math.Max(0, Math.Min(lastIdx, (int)Math.Round(tA)));
                meanV = x[idx];
                acRmsV = 0.0;
                rmsV = Math.Abs(meanV);
                areaVs = 0.0;
                return;
            }

            int mStart = (int)Math.Floor(tA);
            if (mStart >= lastIdx) mStart = lastIdx - 1;
            int mEnd = (int)Math.Floor(tB);
            if (mEnd >= lastIdx) mEnd = lastIdx - 1;

            if (mStart == mEnd)
            {
                AccumulateLinearSegment(x, mStart, tA, tB, anchor, ref intD1, ref intD2);
            }
            else
            {
                AccumulateLinearSegment(x, mStart, tA, mStart + 1.0, anchor, ref intD1, ref intD2);
                for (int m = mStart + 1; m < mEnd; m++)
                {
                    double d0 = x[m] - anchor;
                    double d1 = x[m + 1] - anchor;
                    intD1 += 0.5 * (d0 + d1);
                    intD2 += (d0 * d0 + d0 * d1 + d1 * d1) / 3.0;
                }
                if (tB > mEnd)
                {
                    AccumulateLinearSegment(x, mEnd, mEnd, tB, anchor, ref intD1, ref intD2);
                }
            }

            double meanDelta = intD1 / span;
            meanV = anchor + meanDelta;
            double acVar = Math.Max(0.0, (intD2 / span) - meanDelta * meanDelta);
            acRmsV = Math.Sqrt(acVar);
            rmsV = Math.Sqrt(meanV * meanV + acVar);
            areaVs = meanV * (span * invFs);
        }

        private static void AccumulateLinearSegment(
            double[] x, int m, double u0, double u1, double anchor,
            ref double intD1, ref double intD2)
        {
            double dt = u1 - u0;
            if (dt <= 0.0) return;
            double xa = x[m];
            double slope = x[m + 1] - xa;
            double d0 = (xa + (u0 - m) * slope) - anchor;
            double d1 = (xa + (u1 - m) * slope) - anchor;
            intD1 += dt * 0.5 * (d0 + d1);
            intD2 += dt * ((d0 * d0 + d0 * d1 + d1 * d1) / 3.0);
        }

        private static IeeePulseReport EmptyReport(int i0, int i1)
        {
            return new IeeePulseReport
            {
                StartIndex = i0,
                EndIndex = i1,
                SampleCount = 0,
                FormFactor = double.NaN,
                RippleFactorPercent = double.NaN,
                RipplePpPercent = double.NaN,
                SettlingTime2PctSeconds = double.NaN,
                CycleMean = double.NaN,
                CycleRms = double.NaN,
                CycleAcRms = double.NaN,
                PulseAreaVoltSeconds = double.NaN,
                MeanPeriodSeconds = double.NaN,
                MeanFrequencyHz = double.NaN,
                MeanPositiveWidthSeconds = double.NaN,
                MeanNegativeWidthSeconds = double.NaN,
                MeanDuty = double.NaN,
                MeanRiseSeconds = double.NaN,
                MeanFallSeconds = double.NaN,
                MeanRisingSlewVoltsPerSec = double.NaN,
                MeanFallingSlewVoltsPerSec = double.NaN,
                OlsClockFrequencyHz = double.NaN,
                TieRmsSeconds = double.NaN,
                TieResidualStdErrorSeconds = double.NaN,
                TiePpSeconds = double.NaN,
                PeriodJitterRmsSeconds = double.NaN,
                PeriodJitterPpSeconds = double.NaN,
                C2CJitterRmsSeconds = double.NaN,
                C2CJitterPpSeconds = double.NaN,
                Cycles = new List<IeeeCycleRecord>()
            };
        }

        private static double InterpolateCrossing(double[] x, int idx, double level)
        {
            double a = x[idx - 1];
            double b = x[idx];
            double d = b - a;
            if (Math.Abs(d) <= 1e-30) return idx;
            return (idx - 1) + (level - a) / d;
        }

        private static double ComputeBoundedRiseSeconds(
            double[] x, int gateStart, int prevFall, int rIdx, int endRise,
            double lowV, double highV, double fs)
        {
            int scanStart = Math.Max(gateStart, prevFall);
            int iLow = -1;
            for (int i = rIdx; i >= scanStart; i--)
            {
                if (x[i] <= lowV) { iLow = i; break; }
            }
            if (iLow < 0) return double.NaN;

            int iHigh = -1;
            for (int i = rIdx; i <= endRise; i++)
            {
                if (x[i] >= highV) { iHigh = i; break; }
            }
            if (iHigh < 0 || iHigh < iLow) return double.NaN;

            int stepLo = -1;
            for (int i = Math.Max(gateStart + 1, iLow + 1); i <= iHigh; i++)
            {
                if (x[i - 1] < lowV && lowV <= x[i]) stepLo = i;
            }
            if (stepLo < 0 && x[iLow] == lowV && iLow > gateStart && x[iLow - 1] < lowV)
            {
                stepLo = iLow;
            }
            if (stepLo < 0) return double.NaN;

            int stepHi = -1;
            for (int i = stepLo; i <= iHigh; i++)
            {
                if (x[i - 1] < highV && highV <= x[i]) { stepHi = i; break; }
            }
            if (stepHi < 0) return double.NaN;

            double dt = (InterpolateCrossing(x, stepHi, highV) - InterpolateCrossing(x, stepLo, lowV)) / fs;
            return dt >= 0.0 ? dt : double.NaN;
        }

        private static double ComputeBoundedFallSeconds(
            double[] x, int gateStart, int rIdx, int fIdx, int rnIdx,
            double lowV, double highV, double fs)
        {
            int scanStart = Math.Max(gateStart, rIdx);
            int iHigh = -1;
            for (int i = fIdx; i >= scanStart; i--)
            {
                if (x[i] >= highV) { iHigh = i; break; }
            }
            if (iHigh < 0) return double.NaN;

            int iLow = -1;
            for (int i = fIdx; i <= rnIdx; i++)
            {
                if (x[i] <= lowV) { iLow = i; break; }
            }
            if (iLow < 0 || iLow < iHigh) return double.NaN;

            int stepHi = -1;
            for (int i = Math.Max(gateStart + 1, iHigh + 1); i <= iLow; i++)
            {
                if (x[i - 1] >= highV && highV > x[i]) stepHi = i;
            }
            if (stepHi < 0) return double.NaN;

            int stepLo = -1;
            for (int i = stepHi; i <= iLow; i++)
            {
                if (x[i - 1] >= lowV && lowV > x[i]) { stepLo = i; break; }
            }
            if (stepLo < 0) return double.NaN;

            double dt = (InterpolateCrossing(x, stepLo, lowV) - InterpolateCrossing(x, stepHi, highV)) / fs;
            return dt >= 0.0 ? dt : double.NaN;
        }

        private static double ComputeSettlingSeconds(double[] x, int edgeIdx, double edgeMidTime, int plateauEndIdx, double targetLevel, double tolVolts, double fs)
        {
            if (x == null || !(tolVolts > 0.0) || !(fs > 0.0)) return double.NaN;
            int guardEnd = plateauEndIdx - Math.Max(1, (plateauEndIdx - edgeIdx) / 10);
            if (guardEnd <= edgeIdx + 1 || guardEnd >= x.Length) return double.NaN;
            if (Math.Abs(x[guardEnd] - targetLevel) > tolVolts) return double.NaN;

            int lastOut = -1;
            for (int i = guardEnd - 1; i >= edgeIdx; i--)
            {
                if (Math.Abs(x[i] - targetLevel) > tolVolts)
                {
                    lastOut = i;
                    break;
                }
            }
            if (lastOut < 0) return 0.0;
            if (lastOut + 1 >= x.Length) return double.NaN;

            double err0 = Math.Abs(x[lastOut] - targetLevel);
            double err1 = Math.Abs(x[lastOut + 1] - targetLevel);
            double denom = err0 - err1;
            double frac = denom > 1e-30 ? Math.Max(0.0, Math.Min(1.0, (err0 - tolVolts) / denom)) : 1.0;
            double settleSample = lastOut + frac;
            double dt = (settleSample - edgeMidTime) / fs;
            return dt >= 0.0 ? dt : 0.0;
        }

        /// <summary>R183: Zero-phase DSP front-end conditioning (Welford AC coupling, 4th-order zero-phase
        /// forward-backward Butterworth LPF with odd-symmetric mirror boundary padding, and zero-phase 50/60 Hz notch).</summary>
        public static double[] ConditionWave(double[] raw, double sampleRateHz, DspConditionMode mode)
        {
            if (raw == null) return null;
            int n = raw.Length;
            if (n == 0 || mode == DspConditionMode.Raw || !(sampleRateHz > 0.0)) return raw;

            var y = new double[n];
            if (mode == DspConditionMode.AcCoupled)
            {
                double mean = 0.0;
                int cnt = 0;
                for (int i = 0; i < n; i++)
                {
                    double v = raw[i];
                    if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                    cnt++;
                    mean += (v - mean) / cnt;
                }
                for (int i = 0; i < n; i++) y[i] = raw[i] - mean;
                return y;
            }

            if (n < 8)
            {
                Array.Copy(raw, y, n);
                return y;
            }

            double b0, b1, b2, a1, a2;
            if (mode == DspConditionMode.ZeroPhaseLpfWide || mode == DspConditionMode.ZeroPhaseLpfTight)
            {
                double fc = mode == DspConditionMode.ZeroPhaseLpfWide ? (0.10 * sampleRateHz) : (0.02 * sampleRateHz);
                ComputeButterworthLpfBiquad(fc, sampleRateHz, out b0, out b1, out b2, out a1, out a2);
            }
            else
            {
                double fNotch = mode == DspConditionMode.ZeroPhaseNotch60Hz ? 60.0 : 50.0;
                if (fNotch >= 0.48 * sampleRateHz)
                {
                    Array.Copy(raw, y, n);
                    return y;
                }
                // R646/MM-06: the grid drifts and the nameplate does not. A
                // projection at 50.000 Hz against a record at 49.8 Hz leaves
                // the tone standing; the estimator returns the nameplate
                // unchanged when the record really is at it.
                fNotch = EstimateMainsHz(raw, sampleRateHz, fNotch);
                // R183a: on typical oscilloscope captures (< 16 mains cycles, e.g. 20..200 ms),
                // a narrow IIR notch resonator's settling time constant tau = Q/(pi*f0) exceeds
                // the record window; exact 3-parameter least-squares coherent projection cancels
                // the mains sinusoid with zero edge ringing, exact DC unity, and zero phase shift.
                if (n < 16.0 * (sampleRateHz / fNotch))
                {
                    double ca, cb, cc;
                    double ssr = Solve3ParamSineFit(raw, 0, 1, n, sampleRateHz, fNotch, out ca, out cb, out cc);
                    if (!double.IsInfinity(ssr) && !double.IsNaN(ssr))
                    {
                        double w0 = 2.0 * Math.PI * fNotch / sampleRateHz;
                        double kc = 0.5 * (n - 1);
                        double th0 = -w0 * kc;
                        double cosT = Math.Cos(th0);
                        double sinT = Math.Sin(th0);
                        double cosW = Math.Cos(w0);
                        double sinW = Math.Sin(w0);
                        for (int i = 0; i < n; i++)
                        {
                            y[i] = raw[i] - (ca * cosT + cb * sinT);
                            double nc = cosT * cosW - sinT * sinW;
                            double ns = sinT * cosW + cosT * sinW;
                            cosT = nc;
                            sinT = ns;
                        }
                        return y;
                    }
                }
                ComputeNotchBiquad(fNotch, sampleRateHz, 15.0, out b0, out b1, out b2, out a1, out a2);
            }

            return ZeroPhaseFiltFilt(raw, b0, b1, b2, a1, a2);
        }

        internal static void ComputeButterworthLpfBiquad(double fcHz, double fsHz, out double b0, out double b1, out double b2, out double a1, out double a2)
        {
            double ratio = Math.Max(1e-4, Math.Min(0.45, fcHz / fsHz));
            double k = Math.Tan(Math.PI * ratio);
            double k2 = k * k;
            double root2k = 1.4142135623730951 * k;
            double norm = 1.0 / (1.0 + root2k + k2);
            b0 = k2 * norm;
            b1 = 2.0 * b0;
            b2 = b0;
            a1 = 2.0 * (k2 - 1.0) * norm;
            a2 = (1.0 - root2k + k2) * norm;
        }

        private static void ComputeNotchBiquad(double f0Hz, double fsHz, double q, out double b0, out double b1, out double b2, out double a1, out double a2)
        {
            double w0 = 2.0 * Math.PI * (f0Hz / fsHz);
            double cosW = Math.Cos(w0);
            double alpha = Math.Sin(w0) / (2.0 * Math.Max(1.0, q));
            double norm = 1.0 / (1.0 + alpha);
            b0 = norm;
            b1 = -2.0 * cosW * norm;
            b2 = norm;
            a1 = -2.0 * cosW * norm;
            a2 = (1.0 - alpha) * norm;
        }

        /// <summary>R646: how many samples this biquad's own step response
        /// needs to settle inside 1e-4 of its final value. The reflection pad
        /// has to be at least this long or the record's ends carry the
        /// filter's startup instead of the signal.</summary>
        internal static int RequiredPadSamples(double b0, double b1, double b2, double a1, double a2)
        {
            const int Cap = 4096;
            const double Tol = 1.0e-4;
            double z1 = 0.0;
            double z2 = 0.0;
            double[] step = new double[Cap];
            for (int i = 0; i < Cap; i++)
            {
                double yi = b0 + z1;
                z1 = b1 - a1 * yi + z2;
                z2 = b2 - a2 * yi;
                step[i] = yi;
            }
            double final = step[Cap - 1];
            double scale = Math.Max(1.0, Math.Abs(final));
            int last = 0;
            for (int i = 0; i < Cap; i++)
            {
                if (Math.Abs(step[i] - final) > Tol * scale) last = i + 1;
            }
            int need = last + 1;
            return need < Cap ? need : Cap;
        }

        /// <summary>R646/MM-06: the mains frequency the record actually
        /// carries, found by least squares in a narrow band around the
        /// nameplate value.
        ///
        /// <para>The nameplate is evaluated FIRST and kept unless a
        /// candidate beats its residual by <c>MainsAcceptRatio</c>, so a
        /// record that really is at 50.000 Hz is processed exactly as it
        /// was before this round. The search runs on a decimated view: the
        /// band of interest is three orders below the sample rate, so the
        /// cost of looking does not grow with the record.</para></summary>
        public static double EstimateMainsHz(double[] raw, double sampleRateHz, double nominalHz)
        {
            const double SearchHz = 1.5;
            const int CoarseSteps = 60;
            const int RefinePasses = 4;
            const double MainsAcceptRatio = 0.9;
            const int MinSearchSamples = 2048;

            if (raw == null || !(sampleRateHz > 0.0) || !(nominalHz > 0.0)) return nominalHz;
            int n = raw.Length;
            if (n < 8) return nominalHz;

            int stride = 1;
            while (n / (stride * 2) >= MinSearchSamples
                && sampleRateHz / (stride * 2) > 20.0 * nominalHz)
            {
                stride *= 2;
            }
            int m = n / stride;
            double effFs = sampleRateHz / stride;

            double a, b, c;
            double baseSsr = Solve3ParamSineFit(raw, 0, stride, m, effFs, nominalHz, out a, out b, out c);
            if (double.IsInfinity(baseSsr) || double.IsNaN(baseSsr)) return nominalHz;

            double lo = Math.Max(nominalHz - SearchHz, 0.1);
            double hi = Math.Min(nominalHz + SearchHz, 0.45 * effFs);
            if (!(hi > lo)) return nominalHz;

            double bestF = nominalHz;
            double best = baseSsr;
            double step = (hi - lo) / CoarseSteps;
            for (int i = 0; i <= CoarseSteps; i++)
            {
                double f = lo + i * step;
                double ssr = Solve3ParamSineFit(raw, 0, stride, m, effFs, f, out a, out b, out c);
                if (!double.IsInfinity(ssr) && !double.IsNaN(ssr) && ssr < best)
                {
                    best = ssr;
                    bestF = f;
                }
            }
            for (int pass = 0; pass < RefinePasses; pass++)
            {
                double left = bestF - step * 0.5;
                double right = bestF + step * 0.5;
                if (left > 0.0)
                {
                    double ssr = Solve3ParamSineFit(raw, 0, stride, m, effFs, left, out a, out b, out c);
                    if (!double.IsInfinity(ssr) && !double.IsNaN(ssr) && ssr < best)
                    {
                        best = ssr;
                        bestF = left;
                    }
                }
                if (right > 0.0)
                {
                    double ssr = Solve3ParamSineFit(raw, 0, stride, m, effFs, right, out a, out b, out c);
                    if (!double.IsInfinity(ssr) && !double.IsNaN(ssr) && ssr < best)
                    {
                        best = ssr;
                        bestF = right;
                    }
                }
                step *= 0.5;
            }
            if (best >= MainsAcceptRatio * baseSsr) return nominalHz;
            return bestF;
        }

        private static double[] ZeroPhaseFiltFilt(double[] x, double b0, double b1, double b2, double a1, double a2)
        {
            int n = x.Length;
            // R646/MM-06: the pad is the filter's settling length, measured
            // from these very coefficients. The fixed 48 that stood here was
            // shorter than the tight mode needs (95), and the difference
            // showed up as a bend in the first samples of every record.
            int pad = Math.Min(n - 1, RequiredPadSamples(b0, b1, b2, a1, a2));
            int m = n + 2 * pad;
            var buf = new double[m];
            double x0 = x[0];
            double xLast = x[n - 1];
            for (int i = 0; i < pad; i++) buf[i] = 2.0 * x0 - x[pad - i];
            Array.Copy(x, 0, buf, pad, n);
            for (int i = 0; i < pad; i++) buf[pad + n + i] = 2.0 * xLast - x[n - 2 - i];

            // Steady-state step initialization prevents startup transient
            double sumDen = 1.0 + a1 + a2;
            double dcGain = Math.Abs(sumDen) > 1e-12 ? ((b0 + b1 + b2) / sumDen) : 1.0;

            // Forward pass (Direct Form II Transposed)
            double z1 = (dcGain - b0) * buf[0];
            double z2 = (b2 - dcGain * a2) * buf[0];
            for (int i = 0; i < m; i++)
            {
                double xi = buf[i];
                double yi = b0 * xi + z1;
                z1 = b1 * xi - a1 * yi + z2;
                z2 = b2 * xi - a2 * yi;
                buf[i] = yi;
            }

            // Backward pass -> exact zero phase (0.0 rad phase shift across all frequencies)
            z1 = (dcGain - b0) * buf[m - 1];
            z2 = (b2 - dcGain * a2) * buf[m - 1];
            for (int i = m - 1; i >= 0; i--)
            {
                double xi = buf[i];
                double yi = b0 * xi + z1;
                z1 = b1 * xi - a1 * yi + z2;
                z2 = b2 * xi - a2 * yi;
                buf[i] = yi;
            }

            var outArr = new double[n];
            Array.Copy(buf, pad, outArr, 0, n);
            return outArr;
        }

        /// <summary>R183: IEEE Std 1057-2017 Clause 4.1 4-Parameter Matrix Least-Squares Sine-Fit
        /// (solves x[n] = A*cos(w*u_n) + B*sin(w*u_n) + C with golden-section frequency refinement).</summary>
        public static IeeeSineFitReport AnalyzeSineFit(double[] samples, double sampleRateHz, int i0, int i1, double freqHintHz)
        {
            var empty = new IeeeSineFitReport
            {
                IsValid = false,
                FittedFrequencyHz = double.NaN,
                AmplitudePeak = double.NaN,
                AmplitudeRms = double.NaN,
                PhaseDeg = double.NaN,
                DcOffset = double.NaN,
                ResidualRms = double.NaN,
                SinadDb = double.NaN,
                Enob = double.NaN
            };
            if (samples == null || !(sampleRateHz > 0.0)) return empty;
            if (i0 < 0) i0 = 0;
            if (i1 >= samples.Length) i1 = samples.Length - 1;
            int span = i1 - i0 + 1;
            if (span < 16) return empty;
            // The later stride is a performance choice, not permission to
            // overlook a missing sample between selected points.
            for (int i = i0; i <= i1; i++)
                if (double.IsNaN(samples[i]) || double.IsInfinity(samples[i])) return empty;

            // Search on a bounded contiguous block at the original rate.
            // Striding can alias another tone onto the carrier and can put
            // a valid carrier above the decimated Nyquist limit.
            int m = Math.Min(span, 8192);
            int searchStart = i0 + (span - m) / 2;
            int stride = 1;
            double effFs = sampleRateHz;

            if (double.IsNaN(freqHintHz) || freqHintHz <= 0.0 || freqHintHz >= 0.49 * sampleRateHz)
            {
                IeeeSpectralReport spec = AnalyzeSpectralQuality(samples, sampleRateHz, i0, i1);
                if (spec != null && spec.IsValid && spec.FundamentalHz > 0.0)
                {
                    freqHintHz = spec.FundamentalHz;
                }
                else
                {
                    return empty;
                }
            }
            if (freqHintHz >= 0.49 * effFs) return empty;

            double df = Math.Max(0.5 * sampleRateHz / span, 0.02 * freqHintHz);
            double lower = Math.Max(1e-3, freqHintHz - df);
            double upper = Math.Min(0.485 * effFs, freqHintHz + df);
            if (!(upper > lower)) return empty;
            // The least-squares frequency objective is multimodal across a
            // wide interval. Sample it at half a block Fourier bin before
            // applying a local golden-section search around the best grid
            // point; golden-section search alone assumes one minimum.
            double targetStep = 0.5 * effFs / m;
            int steps = Math.Max(1, (int)Math.Ceiling((upper - lower) / targetStep));
            double gridStep = (upper - lower) / steps;
            int best = 0;
            double bestError = double.PositiveInfinity;
            double a, b, c;
            for (int j = 0; j <= steps; j++)
            {
                double freq = lower + j * gridStep;
                double error = Solve3ParamSineFit(samples, searchStart, stride, m, effFs, freq, out a, out b, out c);
                if (error < bestError) { bestError = error; best = j; }
            }
            if (double.IsInfinity(bestError) || double.IsNaN(bestError)) return empty;
            double fLo = lower + Math.Max(0, best - 1) * gridStep;
            double fHi = lower + Math.Min(steps, best + 1) * gridStep;
            const double invPhi = 0.6180339887498949;
            double f1 = fHi - invPhi * (fHi - fLo);
            double f2 = fLo + invPhi * (fHi - fLo);
            double ssr1 = Solve3ParamSineFit(samples, searchStart, stride, m, effFs, f1, out a, out b, out c);
            double ssr2 = Solve3ParamSineFit(samples, searchStart, stride, m, effFs, f2, out a, out b, out c);
            for (int iter = 0; iter < 28; iter++)
            {
                if (ssr1 < ssr2)
                {
                    fHi = f2; f2 = f1; ssr2 = ssr1;
                    f1 = fHi - invPhi * (fHi - fLo);
                    ssr1 = Solve3ParamSineFit(samples, searchStart, stride, m, effFs, f1, out a, out b, out c);
                }
                else
                {
                    fLo = f1; f1 = f2; ssr1 = ssr2;
                    f2 = fLo + invPhi * (fHi - fLo);
                    ssr2 = Solve3ParamSineFit(samples, searchStart, stride, m, effFs, f2, out a, out b, out c);
                }
            }
            double seed = 0.5 * (fLo + fHi);
            // Refine within one full-gate main lobe around the block seed.
            // A frequency search has no global-optimum guarantee for an
            // arbitrary multitone/nonstationary input.
            double halfBin = 0.5 * sampleRateHz / span;
            fLo = Math.Max(lower, seed - halfBin);
            fHi = Math.Min(upper, seed + halfBin);
            f1 = fHi - invPhi * (fHi - fLo);
            f2 = fLo + invPhi * (fHi - fLo);
            ssr1 = Solve3ParamSineFit(samples, i0, 1, span, sampleRateHz, f1, out a, out b, out c);
            ssr2 = Solve3ParamSineFit(samples, i0, 1, span, sampleRateHz, f2, out a, out b, out c);
            for (int iter = 0; iter < 24; iter++)
            {
                if (ssr1 < ssr2)
                {
                    fHi = f2; f2 = f1; ssr2 = ssr1;
                    f1 = fHi - invPhi * (fHi - fLo);
                    ssr1 = Solve3ParamSineFit(samples, i0, 1, span, sampleRateHz, f1, out a, out b, out c);
                }
                else
                {
                    fLo = f1; f1 = f2; ssr1 = ssr2;
                    f2 = fLo + invPhi * (fHi - fLo);
                    ssr2 = Solve3ParamSineFit(samples, i0, 1, span, sampleRateHz, f2, out a, out b, out c);
                }
            }
            double fBest = 0.5 * (fLo + fHi);
            // Fit and score coefficients on the full requested gate.
            double ssrBest = Solve3ParamSineFit(samples, i0, 1, span, sampleRateHz, fBest, out a, out b, out c);
            if (double.IsInfinity(ssrBest) || double.IsNaN(ssrBest)) return empty;

            double ampPeak = Math.Sqrt(a * a + b * b);
            if (!(ampPeak > 1e-12)) return empty;

            double ampRms = ampPeak / 1.4142135623730951;
            double resRms = Math.Sqrt(Math.Max(0.0, ssrBest / span));
            double sinadDb = resRms > 1e-18 ? (20.0 * Math.Log10(ampRms / resRms)) : 140.0;
            if (sinadDb > 140.0) sinadDb = 140.0;
            double enob = Math.Max(0.0, (sinadDb - IdealQuantizationOffsetDb) / IdealDbPerBit);

            // Convert centered phase back to gate start t = i0 / fs
            double halfCenter = 0.5 * (span - 1);
            double wRadPerSample = 2.0 * Math.PI * fBest / sampleRateHz;
            // x[k] = A*cos(w*(k - kc)) + B*sin(w*(k - kc)) = R*sin(w*(k - kc) + phi_c) where sin(phi_c)=A/R, cos(phi_c)=B/R
            double phiCenter = Math.Atan2(a, b);
            double phiStart = phiCenter - wRadPerSample * halfCenter;
            double phaseDeg = (phiStart * 180.0 / Math.PI) % 360.0;
            if (phaseDeg > 180.0) phaseDeg -= 360.0;
            if (phaseDeg <= -180.0) phaseDeg += 360.0;

            return new IeeeSineFitReport
            {
                IsValid = true,
                FittedFrequencyHz = fBest,
                AmplitudePeak = ampPeak,
                AmplitudeRms = ampRms,
                PhaseDeg = phaseDeg,
                DcOffset = c,
                ResidualRms = resRms,
                SinadDb = sinadDb,
                Enob = enob
            };
        }

        private static double Solve3ParamSineFit(double[] x, int i0, int stride, int m, double effFs, double freqHz, out double a, out double b, out double c)
        {
            a = 0.0;
            b = 0.0;
            c = 0.0;
            double w = 2.0 * Math.PI * freqHz / effFs;
            double kc = 0.5 * (m - 1);

            double sCC = 0.0, sCS = 0.0, sC1 = 0.0;
            double sSS = 0.0, sS1 = 0.0;
            double sYC = 0.0, sYS = 0.0, sY1 = 0.0;

            // Trigonometric recurrence around center kc avoids O(M) sin/cos calls!
            double theta0 = -w * kc;
            double cosT = Math.Cos(theta0);
            double sinT = Math.Sin(theta0);
            double cosW = Math.Cos(w);
            double sinW = Math.Sin(w);

            for (int k = 0; k < m; k++)
            {
                double y = x[i0 + k * stride];
                sCC += cosT * cosT;
                sCS += cosT * sinT;
                sC1 += cosT;
                sSS += sinT * sinT;
                sS1 += sinT;
                sYC += y * cosT;
                sYS += y * sinT;
                sY1 += y;

                double nextCos = cosT * cosW - sinT * sinW;
                double nextSin = sinT * cosW + cosT * sinW;
                cosT = nextCos;
                sinT = nextSin;
            }

            double n = m;
            // Solve symmetric 3x3 normal system M * [a, b, c]^T = rhs via Cramer's / cofactor inversion
            double m00 = sCC, m01 = sCS, m02 = sC1;
            double m11 = sSS, m12 = sS1, m22 = n;

            double c00 = m11 * m22 - m12 * m12;
            double c01 = -(m01 * m22 - m12 * m02);
            double c02 = m01 * m12 - m11 * m02;
            double det = m00 * c00 + m01 * c01 + m02 * c02;
            if (Math.Abs(det) <= 1e-18) return double.PositiveInfinity;

            double c11 = m00 * m22 - m02 * m02;
            double c12 = -(m00 * m12 - m01 * m02);
            double c22 = m00 * m11 - m01 * m01;
            double invDet = 1.0 / det;

            a = (c00 * sYC + c01 * sYS + c02 * sY1) * invDet;
            b = (c01 * sYC + c11 * sYS + c12 * sY1) * invDet;
            c = (c02 * sYC + c12 * sYS + c22 * sY1) * invDet;

            // Compute exact residual sum of squares in a second recurrence pass (cancellation-free)
            cosT = Math.Cos(theta0);
            sinT = Math.Sin(theta0);
            double ssr = 0.0;
            for (int k = 0; k < m; k++)
            {
                double r = x[i0 + k * stride] - (a * cosT + b * sinT + c);
                ssr += r * r;
                double nextCos = cosT * cosW - sinT * sinW;
                double nextSin = sinT * cosW + cosT * sinW;
                cosT = nextCos;
                sinT = nextSin;
            }
            return ssr;
        }

        /// <summary>R183: Dual-channel transfer metrology (quadrature lock-in phase difference Δφ°,
        /// propagation delay Δt, AC RMS gain in dB, and Pearson correlation coefficient r).</summary>
        public static IeeeDualChannelReport AnalyzeDualChannel(double[] primary, double[] reference, double sampleRateHz, int i0, int i1, double freqHintHz)
        {
            return AnalyzeDualChannel(primary, reference, sampleRateHz, i0, i1, freqHintHz, null);
        }

        /// <summary>R668 (MM-07/MM-12): the same analysis, told what the
        /// caller could prove about the two channels' time origins. The
        /// arithmetic below is unchanged — the lock-in was never the
        /// problem. What changes is that the skew now leaves here with
        /// the licence that permits it, its floor, and the period it is
        /// only known modulo.</summary>
        public static IeeeDualChannelReport AnalyzeDualChannel(double[] primary, double[] reference, double sampleRateHz, int i0, int i1, double freqHintHz, TimeAlignment alignment)
        {
            var empty = new IeeeDualChannelReport
            {
                IsValid = false,
                ReferenceFrequencyHz = double.NaN,
                PhaseDiffDeg = double.NaN,
                SkewSeconds = double.NaN,
                GainDb = double.NaN,
                AmplitudeRatio = double.NaN,
                CorrelationR = double.NaN
            };
            if (primary == null || reference == null || !(sampleRateHz > 0.0)) return empty;
            int maxEnd = Math.Min(primary.Length, reference.Length) - 1;
            if (i0 < 0) i0 = 0;
            if (i1 > maxEnd) i1 = maxEnd;
            int n = i1 - i0 + 1;
            if (n < 16) return empty;

            double meanX = 0.0, meanY = 0.0;
            for (int i = i0; i <= i1; i++)
            {
                if (double.IsNaN(primary[i]) || double.IsInfinity(primary[i])
                    || double.IsNaN(reference[i]) || double.IsInfinity(reference[i])) return empty;
                meanX += primary[i];
                meanY += reference[i];
            }
            meanX /= n;
            meanY /= n;

            double varX = 0.0, varY = 0.0, covXY = 0.0;
            for (int i = i0; i <= i1; i++)
            {
                double dx = primary[i] - meanX;
                double dy = reference[i] - meanY;
                varX += dx * dx;
                varY += dy * dy;
                covXY += dx * dy;
            }
            double rmsX = Math.Sqrt(varX / n);
            double rmsY = Math.Sqrt(varY / n);
            double denom = Math.Sqrt(varX * varY);
            double corrR = denom > 1e-18 ? Math.Max(-1.0, Math.Min(1.0, covXY / denom)) : double.NaN;
            double ratio = rmsY > 1e-12 ? (rmsX / rmsY) : double.NaN;
            double gainDb = (!double.IsNaN(ratio) && ratio > 1e-12) ? (20.0 * Math.Log10(ratio)) : double.NaN;

            double f0 = freqHintHz;
            if (double.IsNaN(f0) || f0 <= 0.0 || f0 >= 0.49 * sampleRateHz)
            {
                IeeeSpectralReport sp = AnalyzeSpectralQuality(reference, sampleRateHz, i0, i1);
                if (sp != null && sp.IsValid && sp.FundamentalHz > 0.0) f0 = sp.FundamentalHz;
            }

            double phaseDeg = double.NaN;
            double skewSec = double.NaN;
            if (!double.IsNaN(f0) && f0 > 0.0 && f0 < 0.49 * sampleRateHz && rmsX > 1e-12 && rmsY > 1e-12)
            {
                // Windowed quadrature lock-in projection over an integer cycle count (or Hann-weighted span)
                double w = 2.0 * Math.PI * f0 / sampleRateHz;
                double cosW = Math.Cos(w);
                double sinW = Math.Sin(w);
                double cosT = 1.0, sinT = 0.0;
                double ix = 0.0, qx = 0.0, iy = 0.0, qy = 0.0;
                for (int k = 0; k < n; k++)
                {
                    double win = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * k / (n - 1));
                    double dx = (primary[i0 + k] - meanX) * win;
                    double dy = (reference[i0 + k] - meanY) * win;
                    ix += dx * cosT;
                    qx -= dx * sinT;
                    iy += dy * cosT;
                    qy -= dy * sinT;
                    double nc = cosT * cosW - sinT * sinW;
                    double ns = sinT * cosW + cosT * sinW;
                    cosT = nc;
                    sinT = ns;
                }
                // Cross-phasor Z = P_x * conj(P_y) -> angle(Z) = phi_primary - phi_reference
                double magX2 = ix * ix + qx * qx;
                double magY2 = iy * iy + qy * qy;
                if (magY2 > 1e-24 && magX2 > 1e-24)
                {
                    ratio = Math.Sqrt(magX2 / magY2);
                    gainDb = 20.0 * Math.Log10(ratio);
                }
                double crossRe = ix * iy + qx * qy;
                double crossIm = qx * iy - ix * qy;
                if (crossRe * crossRe + crossIm * crossIm > 1e-24)
                {
                    phaseDeg = Math.Atan2(crossIm, crossRe) * (180.0 / Math.PI);
                    skewSec = -(phaseDeg / 360.0) / f0; // positive skew = primary delayed relative to reference
                }
            }

            TimeAlignment claim = alignment != null ? alignment
                : TimeAlignment.Unknown("the caller stated no relation between the two channels' origins");
            double floor = claim.AbsoluteDelayIsMeasurable
                ? claim.UncertaintySeconds : double.NaN;
            bool resolvable = claim.IsResolvable(skewSec);
            return new IeeeDualChannelReport
            {
                IsValid = true,
                ReferenceFrequencyHz = f0,
                PhaseDiffDeg = phaseDeg,
                SkewSeconds = skewSec,
                GainDb = gainDb,
                AmplitudeRatio = ratio,
                CorrelationR = corrR,
                Alignment = claim,
                SkewIsAbsolute = claim.AbsoluteDelayIsMeasurable,
                SkewFloorSeconds = floor,
                // The lock-in renders phase, so the floor must exist in
                // degrees too, or the comparison the operator needs is
                // one he has to do in his head at the bench.
                PhaseFloorDeg = (!double.IsNaN(floor) && !double.IsNaN(f0) && f0 > 0.0)
                    ? 360.0 * f0 * floor : double.NaN,
                SkewAmbiguityPeriodSeconds = (!double.IsNaN(f0) && f0 > 0.0)
                    ? 1.0 / f0 : double.NaN,
                SkewIsResolvable = resolvable
            };
        }
    }
}
