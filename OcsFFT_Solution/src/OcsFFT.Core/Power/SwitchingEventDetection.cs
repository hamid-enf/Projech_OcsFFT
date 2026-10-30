// Experimental threshold-based switching windows, not a standard DPT detector.
// The caller must keep captures, ledgers and sample arrays stable for the whole
// call; file inputs must have been loaded with the checksum-verifying loader.
using System;
using System.Threading;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core.Power
{
    /// <summary>One conservative inclusive window. Each crossing index is
    /// the index of the sample immediately AFTER the corresponding crossing
    /// bracket; neither crossing time is interpolated.</summary>
    public sealed class SwitchingDetectedEvent
    {
        public SwitchingSampleWindow Window { get; internal set; }
        public int VoltageCrossingIndex { get; internal set; }
        public int CurrentCrossingIndex { get; internal set; }
    }

    /// <summary>Two independently searched events and their sampled-power
    /// integral. The user-supplied thresholds, search intervals and offset
    /// do not establish physical alignment, calibration or standard DPT limits.</summary>
    public sealed class SwitchingDetectedPair
    {
        public SwitchingDetectedEvent On { get; internal set; }
        public SwitchingDetectedEvent Off { get; internal set; }
        public SwitchingPairResult Energy { get; internal set; }
    }

    public static class SwitchingEventDetection
    {
        /// <summary>Search two explicit inclusive index ranges. In the ON
        /// search, current must cross its threshold upward exactly once before
        /// voltage crosses downward exactly once; OFF is voltage upward then
        /// current downward. Any reverse/repeated crossing, exact threshold
        /// sample, missing edge, simultaneous pair, non-finite sample or lack
        /// of a post-crossing guard sample is rejected as ambiguous. Edges are
        /// between strict opposite sides of a threshold; the window extends
        /// from the sample before the first crossing to the sample after the
        /// second crossing, inside the search range. No interpolation occurs.
        /// Voltage threshold is in volts, current threshold in amperes after
        /// optional shunt conversion. I_aligned[i] = I_raw[i + offset].</summary>
        public static SwitchingDetectedPair DetectAndAnalyzeCapturesAssumingAligned(
            CaptureData voltage, CaptureData current, string shuntText, bool alignmentAssumed,
            SwitchingSampleWindow onSearch, SwitchingSampleWindow offSearch,
            double voltageThreshold, double currentThresholdAmps, int currentOffsetSamples,
            double? assumedFrequencyHz, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!PowerProfiler.IsFinite(voltageThreshold) || !PowerProfiler.IsFinite(currentThresholdAmps))
                throw new ArgumentException("Both thresholds must be finite numbers.");
            PowerCaptureGuard.ValidateAlignedSet(alignmentAssumed, cancellationToken, voltage, current);
            cancellationToken.ThrowIfCancellationRequested();
            double shunt = PowerCaptureGuard.ParseOptionalPositive(shuntText, "Shunt resistance");
            SwitchingDetectedEvent on = FindEvent(voltage.Samples, current.Samples, onSearch,
                voltageThreshold, currentThresholdAmps, shunt, currentOffsetSamples, true, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            SwitchingDetectedEvent off = FindEvent(voltage.Samples, current.Samples, offSearch,
                voltageThreshold, currentThresholdAmps, shunt, currentOffsetSamples, false, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            SwitchingPairResult energy = SwitchingPowerAnalysis.AnalyzeChecked(voltage.Samples, current.Samples,
                voltage.SampleRateHz, on.Window, off.Window, assumedFrequencyHz, shunt,
                voltage.Interrupted || current.Interrupted,
                voltage.Provenance == null || current.Provenance == null, cancellationToken, currentOffsetSamples);
            cancellationToken.ThrowIfCancellationRequested();
            return new SwitchingDetectedPair { On = on, Off = off, Energy = energy };
        }

        private static SwitchingDetectedEvent FindEvent(double[] volts, double[] current,
            SwitchingSampleWindow search, double vThreshold, double iThreshold, double shunt,
            int offset, bool on, CancellationToken token)
        {
            if (search == null || search.LastIndex >= volts.Length)
                throw new ArgumentException("Each search range must fit the voltage capture.");
            SwitchingPowerAnalysis.ValidateShiftedWindow(search, current.Length, offset);
            int vCross = -1, iCross = -1, vDirection = 0, iDirection = 0;
            int previousV = 0, previousI = 0;
            for (int i = search.FirstIndex; i <= search.LastIndex; i++)
            {
                if (((i - search.FirstIndex) & 4095) == 0) token.ThrowIfCancellationRequested();
                double v = volts[i], amps = current[(int)((long)i + offset)];
                if (!PowerProfiler.IsFinite(v) || !PowerProfiler.IsFinite(amps))
                    throw new ArgumentException("A search sample is non-finite at voltage index " + i + ".");
                if (shunt != 0.0) amps = PowerProfiler.CheckedQuotient(amps, shunt, "shunt current");
                int vSide = Side(v, vThreshold), iSide = Side(amps, iThreshold);
                if (vSide == 0 || iSide == 0)
                    throw new ArgumentException("A search sample equals a threshold; choose thresholds without ties.");
                if (i != search.FirstIndex)
                {
                    if (vSide != previousV)
                    {
                        if (vCross >= 0) throw new ArgumentException("Multiple voltage threshold crossings make the search ambiguous.");
                        vCross = i; vDirection = vSide;
                    }
                    if (iSide != previousI)
                    {
                        if (iCross >= 0) throw new ArgumentException("Multiple current threshold crossings make the search ambiguous.");
                        iCross = i; iDirection = iSide;
                    }
                }
                previousV = vSide; previousI = iSide;
            }
            token.ThrowIfCancellationRequested();
            if (vCross < 0 || iCross < 0)
                throw new ArgumentException("Both threshold crossings are required in each search range.");
            if ((on && (iDirection != 1 || vDirection != -1 || iCross >= vCross))
                || (!on && (vDirection != 1 || iDirection != -1 || vCross >= iCross)))
                throw new ArgumentException("Crossing directions or order are ambiguous for the selected ON/OFF search.");
            int firstCross = on ? iCross : vCross;
            int secondCross = on ? vCross : iCross;
            if (secondCross >= search.LastIndex)
                throw new ArgumentException("A sample after the second crossing is required inside the search range.");
            return new SwitchingDetectedEvent
            {
                Window = new SwitchingSampleWindow(firstCross - 1, secondCross + 1),
                VoltageCrossingIndex = vCross,
                CurrentCrossingIndex = iCross
            };
        }

        private static int Side(double sample, double threshold)
        {
            return sample < threshold ? -1 : sample > threshold ? 1 : 0;
        }
    }
}
