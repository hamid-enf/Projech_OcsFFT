// =====================================================================
// ENF OcsFFT — Core / Signals / TriggerFeasibility.cs
// ---------------------------------------------------------------------------
// F6: Pure diagnostic helper explaining why a configured trigger has not fired
// given an observed sample block (e.g., from an AUTO sweep or live preview).
// Returns null when no concrete infeasibility is detected.
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    public static class TriggerFeasibility
    {
        public static string Diagnose(
            double[] samples,
            double sampleRateHz,
            int triggerType,
            double level,
            double lower,
            double upper,
            double hysteresis,
            double pulseMinSec,
            double pulseMaxSec,
            int clockChannel,
            int dataChannel,
            double[] pairedSamples = null,
            double dataLevel = 0.0)
        {
            if (samples == null || samples.Length == 0)
            {
                return "No samples arrived yet on CH" + (clockChannel + 1).ToString(CultureInfo.InvariantCulture) + ".";
            }
            if (!(sampleRateHz > 0.0) || double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz))
            {
                return "Invalid sample rate.";
            }

            double min = double.PositiveInfinity;
            double max = double.NegativeInfinity;
            int finite = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                double v = samples[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                if (v < min) min = v;
                if (v > max) max = v;
                finite++;
            }
            if (finite == 0)
            {
                return "All observed samples on CH" + (clockChannel + 1).ToString(CultureInfo.InvariantCulture)
                    + " are non-finite.";
            }

            double hyst = Math.Abs(hysteresis);
            double samplePeriod = 1.0 / sampleRateHz;

            // Level-based families: Edge(0), Pulse(1), Glitch(4), Timeout(5), Nth(6), Setup&Hold(11)
            bool usesSingleLevel = triggerType == 0 || triggerType == 1 || triggerType == 4
                || triggerType == 5 || triggerType == 6 || triggerType == 11;
            if (usesSingleLevel)
            {
                if (level > max + hyst)
                {
                    return string.Format(CultureInfo.InvariantCulture,
                        "Trigger level {0:+0.###;-0.###} V is above CH{1} observed peak ({2:+0.###;-0.###} V).",
                        level, clockChannel + 1, max);
                }
                if (level < min - hyst)
                {
                    return string.Format(CultureInfo.InvariantCulture,
                        "Trigger level {0:+0.###;-0.###} V is below CH{1} observed minimum ({2:+0.###;-0.###} V).",
                        level, clockChannel + 1, min);
                }
                if (hyst > 0.0 && (triggerType == 0
                    ? (min > level - hyst && max < level + hyst)
                    : ((max - min) <= 2.0 * hyst)))
                {
                    return string.Format(CultureInfo.InvariantCulture,
                        "CH{0} observed span [{1:+0.###;-0.###}, {2:+0.###;-0.###}] V cannot overcome hysteresis band ({3:0.###} V) around {4:+0.###;-0.###} V.",
                        clockChannel + 1, min, max, hyst, level);
                }
            }

            // Window(2), Runt(3), Rise/Fall(7, 8)
            if (triggerType == 2 || triggerType == 3 || triggerType == 7 || triggerType == 8)
            {
                if (lower > upper)
                {
                    return string.Format(CultureInfo.InvariantCulture,
                        "Lower threshold ({0:+0.###;-0.###} V) exceeds upper threshold ({1:+0.###;-0.###} V).",
                        lower, upper);
                }
                if (max < lower || min > upper)
                {
                    return string.Format(CultureInfo.InvariantCulture,
                        "CH{0} span [{1:+0.###;-0.###}, {2:+0.###;-0.###}] V never enters band [{3:+0.###;-0.###}, {4:+0.###;-0.###}] V.",
                        clockChannel + 1, min, max, lower, upper);
                }
                if (triggerType == 3 && max >= upper && min <= lower)
                {
                    // Check whether any partial-amplitude Runt pulse actually exists in the observed block
                    bool highLow = samples[0] >= lower;
                    bool runtOpen = false;
                    bool runtReached = false;
                    bool foundRunt = false;
                    double loArm = lower + hyst;
                    double loDisarm = lower - hyst;
                    for (int i = 1; i < samples.Length; i++)
                    {
                        double v = samples[i];
                        if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                        if (!highLow && v >= loArm)
                        {
                            highLow = true;
                            runtOpen = true;
                            runtReached = v >= upper;
                        }
                        else if (highLow && v <= loDisarm)
                        {
                            highLow = false;
                            if (runtOpen && !runtReached) { foundRunt = true; break; }
                            runtOpen = false;
                        }
                        else if (runtOpen && !runtReached && v >= upper)
                        {
                            runtReached = true;
                        }
                    }
                    if (!foundRunt)
                    {
                        bool highHigh = samples[0] >= upper;
                        bool negOpen = false;
                        bool negTooDeep = false;
                        double hiArm = upper - hyst;
                        for (int i = 1; i < samples.Length; i++)
                        {
                            double v = samples[i];
                            if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                            if (highHigh && v <= hiArm)
                            {
                                highHigh = false;
                                negOpen = true;
                                negTooDeep = v <= lower;
                            }
                            else if (!highHigh && v >= upper + hyst)
                            {
                                highHigh = true;
                                if (negOpen && !negTooDeep) { foundRunt = true; break; }
                                negOpen = false;
                            }
                            else if (negOpen && !negTooDeep && v <= lower)
                            {
                                negTooDeep = true;
                            }
                        }
                    }
                    if (!foundRunt)
                    {
                        return string.Format(CultureInfo.InvariantCulture,
                            "No Runt pulse seen in observed CH{0} window (every pulse crosses both {1:+0.###;-0.###} V and {2:+0.###;-0.###} V).",
                            clockChannel + 1, lower, upper);
                    }
                }
            }

            // Pulse(1), Glitch(4), Timeout(5), Rise/Fall(7, 8): sub-sample timing check
            if ((triggerType == 1 || triggerType == 5 || triggerType == 7 || triggerType == 8)
                && pulseMaxSec > 0.0 && pulseMaxSec < samplePeriod)
            {
                return string.Format(CultureInfo.InvariantCulture,
                    "Upper width/time bound ({0:0.###} us) is shorter than one sample period ({1:0.###} us at {2:0.###} S/s).",
                    pulseMaxSec * 1e6, samplePeriod * 1e6, sampleRateHz);
            }
            if (triggerType == 4 && pulseMaxSec > 0.0)
            {
                if (pulseMaxSec < samplePeriod)
                {
                    return string.Format(CultureInfo.InvariantCulture,
                        "Glitch limit ({0:0.###} us) is shorter than one sample period ({1:0.###} us).",
                        pulseMaxSec * 1e6, samplePeriod * 1e6);
                }
                bool above = samples[0] >= level;
                int lastCross = -1;
                int shortestSamples = int.MaxValue;
                double armHi = level + hyst;
                double armLo = level - hyst;
                for (int i = 1; i < samples.Length; i++)
                {
                    double v = samples[i];
                    if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                    bool cross = (!above && v >= armHi) || (above && v <= armLo);
                    if (!cross) continue;
                    above = !above;
                    if (lastCross >= 0)
                    {
                        int spanSamples = i - lastCross;
                        if (spanSamples < shortestSamples) shortestSamples = spanSamples;
                    }
                    lastCross = i;
                }
                if (shortestSamples < int.MaxValue)
                {
                    double shortestSec = shortestSamples / sampleRateHz;
                    if (shortestSec > pulseMaxSec)
                    {
                        return string.Format(CultureInfo.InvariantCulture,
                            "No Glitch <= {0:0.###} ms in observed CH{1} window (shortest pulse is ~{2:0.###} ms).",
                            pulseMaxSec * 1e3, clockChannel + 1, shortestSec * 1e3);
                    }
                }
            }
            if (triggerType == 1 && pulseMinSec > pulseMaxSec && pulseMaxSec > 0.0)
            {
                return "Pulse minimum width exceeds pulse maximum width.";
            }

            // Setup & Hold (11)
            if (triggerType == 11)
            {
                if (dataChannel == clockChannel)
                {
                    return "Setup & Hold requires distinct Clock and Data channels.";
                }
                if (pairedSamples != null && pairedSamples.Length > 0)
                {
                    double dMin = double.PositiveInfinity, dMax = double.NegativeInfinity;
                    int dFinite = 0;
                    for (int i = 0; i < pairedSamples.Length; i++)
                    {
                        double v = pairedSamples[i];
                        if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                        if (v < dMin) dMin = v;
                        if (v > dMax) dMax = v;
                        dFinite++;
                    }
                    if (dFinite > 0 && (dataLevel > dMax + hyst || dataLevel < dMin - hyst))
                    {
                        return string.Format(CultureInfo.InvariantCulture,
                            "Setup & Hold data threshold ({0:+0.###;-0.###} V) is outside CH{1} range [{2:+0.###;-0.###}, {3:+0.###;-0.###}] V.",
                            dataLevel, dataChannel + 1, dMin, dMax);
                    }
                }
            }

            return null;
        }
    }
}
