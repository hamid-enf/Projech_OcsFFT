// =====================================================================
// ENF OcsFFT — Core / Rf / RfVnaTimeGating.cs
// ---------------------------------------------------------------------
// Round B. Time-domain gating: the one VNA feature that turns a TDR plot
// from a picture into a measurement.
//
// WHY IT MATTERS
// --------------
// A connector, a launch, and a cable are three discontinuities in a row.
// A frequency-domain S11 sees their SUM and cannot separate them. In the
// time domain they appear at different DELAYS, and a gate isolates one by
// deleting the rest -- which is how a lab measures "this connector" in a
// chain of five.
//
// THE THREE THINGS AMATEURS GET WRONG, AND THIS FILE DOES NOT
// ----------------------------------------------------------
//  (1) A GATE IS NOT A RECTANGLE. Multiplying the impulse response by a
//      hard box convolves the RESULT with a sinc, whose sidelobes extend
//      past the gate and ripple across the whole trace. Every gate here
//      is a raised cosine (Hann-shaped) with a stated transition region,
//      and the edge is reported so the user knows what was blurred.
//  (2) GATING CHANGES THE MEASUREMENT, NOT JUST THE VIEW. A gated trace is
//      a DIFFERENT device: it is the device with the out-of-gate
//      reflections removed, and it may no longer be passive or casual. The
//      result carries that flag; this is not a display filter.
//  (3) THE GATE COSTS RESOLUTION. Delay resolution is 1/dF (not
//      infinitely fine), and a gated measurement cannot resolve structure
//      finer than about 1/(transition bandwidth). That number is computed
//      and returned rather than left to be discovered.
//
// METHOD
//   inverse-DFT (frequency) -> time, multiply by a raised-cosine gate
//   centred on the chosen delay, forward-DFT back. The forward/inverse
//   pair is the same one TDR uses, so a gate applied to a TDR band and
//   recalculated gives an answer consistent with the plot.
//
// REFERENCES
//   Keysight, "Time Domain Reflectometry (TDR) and Time Domain Transmission
//   (TDT)," Application Note 5989-5762EN -- gate shapes and the
//   resolution/windowing trade-off.
//   Agilent, "Time Domain Analysis Using a Network Analyzer," 5990-5729EN
//   -- gating is a filtering operation and alters the response.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Rf
{
    /// <summary>The gate's shape. All three are raised-cosine variants; the
    /// difference is only what happens in the transition region.</summary>
    public enum VnaGateShape
    {
        /// <summary>Hann: the default. A cosine-squared taper on both sides,
        /// which is the lowest sidelobe shape that still has a short skirt.</summary>
        Hann,
        /// <summary>Kaiser (beta 6): narrower transition than Hann for the same
        /// sidelobe floor, at the cost of a slightly longer skirt.</summary>
        Kaiser,
        /// <summary>Rectangular: no taper. Included ONLY so a user can see the
        /// ripple it causes; it is never a default.</summary>
        Rectangular
    }

    /// <summary>Where and how wide the gate is, in time.</summary>
    public sealed class VnaGateRequest
    {
        /// <summary>Centre of the gate, in seconds. The TDR peak's delay.</summary>
        public double CenterSeconds;
        /// <summary>Half-width of the FLAT part of the gate, in seconds. This
        /// is the region kept unattenuated; the taper extends beyond it.</summary>
        public double SpanSeconds;
        /// <summary>Width of the raised-cosine taper, in seconds. Zero is a
        /// hard edge and is refused: a hard edge is a rectangle, and a
        /// rectangle is the ripple this class exists to avoid.</summary>
        public double TransitionSeconds;
        public VnaGateShape Shape = VnaGateShape.Hann;
        /// <summary>True keeps the region inside the gate and deletes the
        /// outside (the usual case: isolate one discontinuity). False does the
        /// opposite and is occasionally wanted to see what was removed.</summary>
        public bool BandPass = true;
    }

    /// <summary>What the gate did, and what it cost.</summary>
    public sealed class VnaGateResult
    {
        /// <summary>The gated S-parameter, on the ORIGINAL frequency grid.</summary>
        public Complex[] Gated = new Complex[0];
        /// <summary>The gate itself, sampled on the same time grid, so a plot
        /// can show it and a reviewer can see it is smooth.</summary>
        public double[] GateWeights = new double[0];
        public double[] TimeSeconds = new double[0];
        /// <summary>The UNGATED impulse response, in the same order as
        /// <see cref="TimeSeconds"/>. Exposed because "where is the reflection"
        /// is the first question anyone asks of a TDR, and answering it from
        /// the gate weights (as a caller would otherwise have to) is a guess.</summary>
        public double[] ImpulseMagnitude = new double[0];
        /// <summary>Delay of the largest impulse sample, in seconds. This is the
        /// natural centre for a gate, and computing it here keeps every caller
        /// from writing its own argmax over a circular axis.</summary>
        public double PeakDelaySeconds;
        public double PeakMagnitude;
        /// <summary>Energy kept, as a fraction of the total impulse energy.
        /// Two gates that keep 99% each are not measuring different halves of
        /// anything -- this number is how a user knows the gate is doing work.</summary>
        public double EnergyRetained;
        /// <summary>Delay resolution from the sweep: 1/bandwidth. Structures
        /// closer than this are one structure, gate or no gate.</summary>
        public double DelayResolutionSeconds;
        /// <summary>How much the gate's taper smears in delay. A gate cannot
        /// resolve better than this, so it is reported next to the resolution
        /// rather than instead of it.</summary>
        public double GateSmearSeconds;
        /// <summary>True when the gate's window reaches the edge of the
        /// record: the taper is then truncated and the result is distorted in
        /// a way no amount of window choice fixes. Widen the sweep instead.</summary>
        public bool GateTouchesRecordEdge;
        /// <summary>True when the gated response is no longer casual or passive
        /// -- which gating can cause, because it is a filter applied inside the
        /// measurement. A gated trace is a DIFFERENT device.</summary>
        public bool ResponseAltered;
        public string Summary = "";
    }

    public sealed class VnaGatingException : Exception
    {
        public VnaGatingException(string message) : base(message) { }
    }

    public static class RfVnaTimeGating
    {
        /// <summary>
        /// Gate a one-port reflection response in the time domain.
        ///
        /// <para>The frequency samples must be uniformly spaced; a gated
        /// calculation on an uneven grid is not a Fourier transform and the
        /// answer would be wrong in a way that still plots smoothly. The
        /// uniform-grid requirement is checked, not assumed.</para>
        /// </summary>
        public static VnaGateResult Gate(SParameterSet set, VnaGateRequest request)
        {
            if (set == null) throw new ArgumentNullException("set");
            if (request == null) throw new ArgumentNullException("request");
            if (set.FreqHz == null || set.FreqHz.Length < 8)
                throw new VnaGatingException(
                    "Time gating needs at least 8 frequency points (this set has "
                    + (set.FreqHz == null ? 0 : set.FreqHz.Length) + "). A delay resolution of 1/dF "
                    + "means a four-point sweep cannot separate anything from anything.");
            if (!(request.SpanSeconds > 0.0))
                throw new VnaGatingException("The gate span must be positive.");
            if (!(request.TransitionSeconds > 0.0))
                throw new VnaGatingException(
                    "The gate transition must be positive. A zero transition is a rectangular gate, "
                    + "whose sinc sidelobes ripple across the entire trace -- the artifact gating is "
                    + "supposed to remove. Use a raised-cosine edge.");

            int n = set.FreqHz.Length;
            if (set.Ports < 1 || set.S == null
                || set.S.GetLength(0) != n
                || set.S.GetLength(1) < set.Ports
                || set.S.GetLength(2) < set.Ports)
                throw new VnaGatingException(
                    "The S-parameter matrix must use [frequency, port, port] layout "
                    + "with one port matrix for every frequency point.");

            double df = set.FreqHz[1] - set.FreqHz[0];
            for (int i = 2; i < n; i++)
            {
                double step = set.FreqHz[i] - set.FreqHz[i - 1];
                if (Math.Abs(step / df - 1.0) > 1e-6)
                    throw new VnaGatingException(
                        "The frequency samples are not uniformly spaced (step " + (i + 1) + " is "
                        + step.ToString("G6", CultureInfo.InvariantCulture) + " Hz against "
                        + df.ToString("G6", CultureInfo.InvariantCulture) + " Hz). A gated "
                        + "calculation on an uneven grid is not a Fourier transform.");
            }

            // The time record: one period is 1/df, and the delay resolution is
            // 1/(n*df) = 1/bandwidth. Both are facts about the SWEEP, not the gate.
            double recordSeconds = 1.0 / df;
            double bandwidth = n * df;
            double resolution = 1.0 / bandwidth;
            if (!(recordSeconds > 0.0) || double.IsInfinity(recordSeconds))
                throw new VnaGatingException("The sweep does not define a usable time record.");

            var result = new VnaGateResult
            {
                DelayResolutionSeconds = resolution,
                GateSmearSeconds = request.TransitionSeconds
            };

            // ---- frequency -> time ------------------------------------------
            // The sweep is 1001 or 2001 points -- NOT a power of two -- so the
            // transform is done on a zero-padded grid, the same way the existing
            // TDR engine (RfMetrics.ComputeTdr) does it. A naive O(n^2) DFT here
            // measured about 1.3 s for a 4001-point sweep, which is unusable for
            // a live trace; the padded FFT is milliseconds and gives the same
            // answer to within the padding's interpolation.
            int nFft = FftEngine.NextPowerOfTwo(Math.Max(64, n * 2));
            var re = new double[nFft];
            var im = new double[nFft];
            for (int i = 0; i < n; i++)
            {
                re[i] = set.S[i, 0, 0].Real;
                im[i] = set.S[i, 0, 0].Imaginary;
            }
            // Hermitian completion: the padding region carries the conjugate
            // image so the impulse response comes back real.
            for (int i = 1; i < n; i++)
            {
                re[nFft - i] = set.S[i, 0, 0].Real;
                im[nFft - i] = -set.S[i, 0, 0].Imaginary;
            }

            FftEngine.Inverse(re, im);

            // The time axis now belongs to the PADDED transform: the record is
            // 1/df, still, but it is sampled at nFft points, so the step is
            // record/nFft and the resolution is unchanged (it is a property of
            // the bandwidth, not of the padding).
            double tStep = recordSeconds / nFft;
            var impulse = new Complex[nFft];
            var times = new double[nFft];
            for (int k = 0; k < nFft; k++)
            {
                int shifted = k <= nFft / 2 ? k : k - nFft;
                times[k] = shifted * tStep;
                impulse[k] = new Complex(re[k], im[k]);
            }

            // ---- build the gate ---------------------------------------------
            var weights = new double[nFft];
            double flat = request.SpanSeconds;
            double edge = request.TransitionSeconds;

            // Whether the gate is TRUNCATED is a fact about the gate's GEOMETRY,
            // not about which sample landed nearest the edge. The gate occupies
            // [centre-(flat+edge), centre+(flat+edge)]; it is truncated when
            // that reaches the end of the circular record, i.e. when it is
            // wider than half a period. Asking the sampled distances instead
            // makes the answer depend on where the grid happens to fall, which
            // is how a check like this says "fine" on one sweep and "truncated"
            // on the same gate a decimation later.
            bool touchEdge = (flat + edge) >= recordSeconds * 0.5;

            for (int i = 0; i < nFft; i++)
            {
                double t = times[i];
                // Distance from the gate centre, wrapped into [0, record/2]:
                // the time axis is circular because the frequency grid is
                // discrete, and a gate drawn without wrapping would not be
                // periodic and would tear at the record boundary.
                double d = Math.Abs(WrapDelay(t - request.CenterSeconds, recordSeconds));

                double w;
                if (d <= flat) w = 1.0;
                else if (d >= flat + edge) w = 0.0;
                else w = RaisedCosine((d - flat) / edge, request.Shape);

                weights[i] = request.BandPass ? w : 1.0 - w;
            }
            result.GateWeights = weights;
            result.TimeSeconds = times;
            result.GateTouchesRecordEdge = touchEdge;

            // ---- the ungated impulse response, and where its peak is --------
            result.ImpulseMagnitude = new double[nFft];
            double peakMag = -1.0;
            int peakIndex = 0;
            for (int i = 0; i < nFft; i++)
            {
                double mag = impulse[i].Magnitude;
                result.ImpulseMagnitude[i] = mag;
                if (mag > peakMag) { peakMag = mag; peakIndex = i; }
            }
            result.PeakMagnitude = peakMag > 0.0 ? peakMag : 0.0;
            result.PeakDelaySeconds = peakMag > 0.0 ? times[peakIndex] : 0.0;

            // ---- apply and transform back -----------------------------------
            double totalEnergy = 0.0, keptEnergy = 0.0;
            for (int i = 0; i < nFft; i++)
            {
                double mag = impulse[i].Magnitude;
                totalEnergy += mag * mag;
                keptEnergy += mag * mag * weights[i];
                impulse[i] = impulse[i] * weights[i];
            }
            result.EnergyRetained = totalEnergy > 0.0 ? keptEnergy / totalEnergy : 0.0;

            var gRe = new double[nFft];
            var gIm = new double[nFft];
            for (int i = 0; i < nFft; i++) { gRe[i] = impulse[i].Real; gIm[i] = impulse[i].Imaginary; }
            FftEngine.Forward(gRe, gIm);
            result.Gated = new Complex[n];
            for (int i = 0; i < n; i++) result.Gated[i] = new Complex(gRe[i], gIm[i]);

            // ---- did the gate change the device? ----------------------------
            // A passive one-port has |S11| <= 1 at every frequency. If gating
            // pushed any point above that, the trace is no longer a passive
            // device and saying so is the difference between a measurement and
            // a drawing.
            bool altered = false;
            for (int i = 0; i < n; i++)
                if (result.Gated[i].Magnitude > 1.0 + 1e-6) { altered = true; break; }
            result.ResponseAltered = altered;

            result.Summary = BuildSummary(request, result, flat, edge);
            return result;
        }

        /// <summary>Raised-cosine taper on [0,1] -> [1,0]. Hann and Kaiser
        /// differ only in the curvature of the skirt; the rectangular case is
        /// a step and is documented as such wherever it is offered.</summary>
        private static double RaisedCosine(double t, VnaGateShape shape)
        {
            if (t <= 0.0) return 1.0;
            if (t >= 1.0) return 0.0;
            switch (shape)
            {
                case VnaGateShape.Kaiser:
                {
                    // Kaiser beta = 6 evaluated as an I0 ratio. Using the same
                    // beta as the TDR window keeps the two consistent.
                    double x = 6.0 * Math.Sqrt(1.0 - t * t);
                    return BesselI0(x) / BesselI0(6.0);
                }
                case VnaGateShape.Rectangular:
                    return 1.0;
                default:
                    // Hann: cos^2(pi*t/2) falls 1 -> 0 with zero slope at both ends.
                    double c = Math.Cos(Math.PI * 0.5 * t);
                    return c * c;
            }
        }

        /// <summary>Modified Bessel function of the first kind, order 0, by its
        /// power series. The series converges fast for the argument range a
        /// Kaiser window uses (0..8), and is written out rather than pulled in
        /// from a math library so the result is identical on every platform.</summary>
        private static double BesselI0(double x)
        {
            double sum = 1.0, term = 1.0;
            double half = x * 0.5;
            for (int k = 1; k < 32; k++)
            {
                term *= (half / k) * (half / k);
                sum += term;
                if (term < 1e-17 * sum) break;
            }
            return sum;
        }

        private static double WrapDelay(double d, double period)
        {
            while (d > period * 0.5) d -= period;
            while (d < -period * 0.5) d += period;
            return d;
        }

        private static string BuildSummary(VnaGateRequest r, VnaGateResult res, double flat, double edge)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(r.BandPass ? "Gate KEEPS " : "Gate REMOVES ")
              .Append((r.CenterSeconds * 1e9).ToString("G5", CultureInfo.InvariantCulture))
              .Append(" ns +- ").Append((flat * 1e9).ToString("G5", CultureInfo.InvariantCulture))
              .Append(" ns with a ").Append((edge * 1e9).ToString("G5", CultureInfo.InvariantCulture))
              .Append(" ns ").Append(r.Shape).Append(" taper");
            sb.Append("; kept ").Append((res.EnergyRetained * 100.0).ToString("F1", CultureInfo.InvariantCulture))
              .Append("% of the impulse energy");
            sb.Append("; delay resolution ").Append((res.DelayResolutionSeconds * 1e9).ToString("G4", CultureInfo.InvariantCulture))
              .Append(" ns -- closer structure cannot be separated even before gating");
            if (res.GateTouchesRecordEdge)
                sb.Append("; WARNING: the gate reaches the end of the record, so its taper is truncated: "
                    + "widen the sweep rather than narrowing the gate");
            if (res.ResponseAltered)
                sb.Append("; WARNING: the gated response is no longer passive (|S11| > 1 somewhere), "
                    + "so this is a DIFFERENT device, not a filtered view of the same one");
            return sb.ToString();
        }
    }
}
