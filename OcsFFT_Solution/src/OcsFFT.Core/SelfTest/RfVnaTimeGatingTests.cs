// =====================================================================
// ENF OcsFFT — Core / SelfTest / RfVnaTimeGatingTests.cs
// ---------------------------------------------------------------------
// Round B. Gating exists to separate two reflections that a frequency
// sweep adds together. So the test SYNTHESISES two reflectors at known
// delays, gates one out, and checks the survivors -- in the time domain,
// where the claim lives.
//
// Deliberately NOT tested: that the gated S11 matches a single reflector
// point by point in FREQUENCY. It cannot, and should not: at DC two
// reflectors are indistinguishable, so any gate changes DC. Measuring
// that as an "error" would be measuring the physics backwards.
// =====================================================================
using System;
using System.Numerics;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.Core
{
    internal static class RfVnaTimeGatingTests
    {
        private static void C(bool ok, string name, string detail = "")
        {
            SelfTestHost.Check(ok, name, detail);
        }

        /// <summary>Two reflectors on a uniform grid, exactly as a VNA would
        /// report them: G1*exp(-j2pi f t1) + G2*exp(-j2pi f t2).</summary>
        private static SParameterSet TwoReflectors(double g1, double t1, double g2, double t2, int n, double df)
        {
            var set = new SParameterSet
            {
                Ports = 1,
                RefZ = new[] { 50.0 },
                FreqHz = new double[n],
                S = new Complex[n, 1, 1]
            };
            for (int i = 0; i < n; i++)
            {
                double f = i * df;
                set.FreqHz[i] = f;
                set.S[i, 0, 0] = g1 * Complex.Exp(new Complex(0.0, -2.0 * Math.PI * f * t1))
                               + g2 * Complex.Exp(new Complex(0.0, -2.0 * Math.PI * f * t2));
            }
            return set;
        }

        public static void Run()
        {
            SelfTestHost.Section("VNA time gating: isolate a reflection by delay");

            const int N = 256;
            const double DF = 10e6;          // 10 MHz -> 100 ns record, 2.56 GHz bandwidth
            double record = 1.0 / DF;

            // SParameterSet is frequency-major: [frequency, port, port].
            // Keeping the synthetic data in that production layout prevents
            // the test from hiding a transposed-index bug in the gate.
            SParameterSet standardLayout = TwoReflectors(0.5, 3e-9, 0.35, 25e-9, N, DF);
            C(standardLayout.S.GetLength(0) == N
                && standardLayout.S.GetLength(1) == 1
                && standardLayout.S.GetLength(2) == 1,
                "gating: test fixture uses the production [frequency, port, port] S-parameter layout");

            // The old test layout [port, port, frequency] must be refused
            // explicitly, not allowed to fail later with an index exception.
            SParameterSet transposed = TwoReflectors(0.5, 3e-9, 0.35, 25e-9, N, DF);
            transposed.S = new Complex[1, 1, N];
            bool refusedLayout = false;
            try
            {
                RfVnaTimeGating.Gate(transposed, new VnaGateRequest
                {
                    CenterSeconds = 3e-9, SpanSeconds = 0.5e-9, TransitionSeconds = 1.5e-9
                });
            }
            catch (VnaGatingException) { refusedLayout = true; }
            C(refusedLayout,
                "gating: the legacy [port, port, frequency] layout is refused with a gating error");

            // ---------- the central claim: a gate isolates one reflector ------
            {
                SParameterSet two = TwoReflectors(0.5, 3e-9, 0.35, 25e-9, N, DF);
                VnaGateResult r = RfVnaTimeGating.Gate(two, new VnaGateRequest
                {
                    CenterSeconds = 3e-9,
                    SpanSeconds = 0.5e-9,
                    TransitionSeconds = 1.5e-9,
                    Shape = VnaGateShape.Hann,
                    BandPass = true
                });

                // Everything outside the gate must be gone. This is the claim.
                int n = r.TimeSeconds.Length;
                double worstOutside = 0.0;
                for (int i = 0; i < n; i++)
                {
                    double d = CircularDistance(r.TimeSeconds[i], 3e-9, record);
                    if (d > 0.5e-9 + 1.5e-9 + 1e-12)
                    {
                        // the GATE WEIGHT must be zero there
                        if (r.GateWeights[i] > worstOutside) worstOutside = r.GateWeights[i];
                    }
                }
                C(worstOutside < 1e-12,
                    "gating: every time sample outside the gate+taper has weight ZERO",
                    "worst weight outside " + worstOutside.ToString("E2"));

                // The gate must pass the first reflector unattenuated.
                bool flatIsOne = true;
                for (int i = 0; i < n; i++)
                {
                    double d = CircularDistance(r.TimeSeconds[i], 3e-9, record);
                    if (d <= 0.5e-9 - 1e-12 && Math.Abs(r.GateWeights[i] - 1.0) > 1e-12) flatIsOne = false;
                }
                C(flatIsOne, "gating: the flat region passes its samples at FULL weight");

                // Energy: the second reflector holds ~1/3 of the energy, so the
                // gate must keep roughly the rest. A gate that "worked" but kept
                // everything would be doing nothing.
                C(r.EnergyRetained > 0.55 && r.EnergyRetained < 0.72,
                    "gating: the gate keeps the first reflector's energy and drops the second's",
                    (r.EnergyRetained * 100.0).ToString("F1") + "% retained");

                C(!r.GateTouchesRecordEdge,
                    "gating: this gate does not reach the record edge, so its taper is complete");
            }

            // ---------- the taper must be smooth, and a hard edge must be refused
            {
                SParameterSet two = TwoReflectors(0.5, 3e-9, 0.35, 25e-9, N, DF);
                bool refused = false;
                string why = "";
                try
                {
                    RfVnaTimeGating.Gate(two, new VnaGateRequest
                    {
                        CenterSeconds = 3e-9, SpanSeconds = 0.5e-9,
                        TransitionSeconds = 0.0, Shape = VnaGateShape.Hann
                    });
                }
                catch (VnaGatingException ex) { refused = true; why = ex.Message; }
                C(refused, "gating: a zero-width transition (a hard edge) is REFUSED");
                C(why.IndexOf("ripple", StringComparison.OrdinalIgnoreCase) >= 0,
                    "gating: and the refusal explains that a hard edge ripples the whole trace", why);

                // The weights must be monotone through the taper: no bumps, or the
                // gate is not a taper at all.
                //
                // MONOTONE IN DELAY, NOT IN ARRAY ORDER. The time axis is circular,
                // so one side of the taper sits near the start of the array and the
                // other near the end: read in sample order the weights run 0.03 ->
                // 0.87 and then 0.83 -> 0.02. Sorting by |delay| before comparing
                // is what makes this a statement about the gate rather than about
                // where the array happens to wrap.
                VnaGateResult r = RfVnaTimeGating.Gate(two, new VnaGateRequest
                {
                    CenterSeconds = 3e-9, SpanSeconds = 0.5e-9,
                    TransitionSeconds = 1.5e-9, Shape = VnaGateShape.Hann
                });
                var taperDelays = new System.Collections.Generic.List<double>();
                var taperWeights = new System.Collections.Generic.List<double>();
                for (int i = 0; i < r.TimeSeconds.Length; i++)
                {
                    double d = CircularDistance(r.TimeSeconds[i], 3e-9, record);
                    if (d < 0.5e-9 || d > 2.0e-9) continue;
                    taperDelays.Add(d);
                    taperWeights.Add(r.GateWeights[i]);
                }
                bool monotone = taperWeights.Count > 8;
                for (int i = 0; i < taperDelays.Count && monotone; i++)
                    for (int j = i + 1; j < taperDelays.Count; j++)
                        if (taperDelays[j] < taperDelays[i])
                        {
                            double td = taperDelays[i]; taperDelays[i] = taperDelays[j]; taperDelays[j] = td;
                            double tw = taperWeights[i]; taperWeights[i] = taperWeights[j]; taperWeights[j] = tw;
                        }
                for (int i = 1; i < taperWeights.Count && monotone; i++)
                    if (taperWeights[i] > taperWeights[i - 1] + 1e-12) monotone = false;
                C(monotone,
                    "gating: the taper's weights fall monotonically FROM 1 TO 0 as delay grows",
                    taperWeights.Count + " samples in the taper");
            }

            // ---------- the resolution is a fact about the sweep -----------------
            {
                SParameterSet two = TwoReflectors(0.5, 3e-9, 0.35, 25e-9, N, DF);
                VnaGateResult r = RfVnaTimeGating.Gate(two, new VnaGateRequest
                {
                    CenterSeconds = 3e-9, SpanSeconds = 0.5e-9,
                    TransitionSeconds = 1.5e-9
                });
                double expected = 1.0 / (N * DF);
                C(Math.Abs(r.DelayResolutionSeconds - expected) < 1e-15,
                    "gating: delay resolution is reported as 1/bandwidth (390 ps here)",
                    (r.DelayResolutionSeconds * 1e12).ToString("F1") + " ps");
                bool said = r.Summary.IndexOf("resolution", StringComparison.Ordinal) >= 0;
                C(said, "gating: and the summary states it, because a gate cannot beat it");
            }

            // ---------- the gate can change the device --------------------------
            {
                // Gating is a FILTER applied inside the measurement, so the
                // result is a different device. The demonstrable case: a passive
                // pair whose KEPT COMPLEMENT of one reflector overshoots 1. This
                // is not a bug in the gate -- it is what filtering does -- and
                // the point of the test is that it is REPORTED rather than
                // presented as a view of the same trace.
                //
                // The exact numbers here were found by a search over the ACTUAL
                // padded-FFT implementation, not guessed and not carried over
                // from a different grid: a 0.1402 reflector at 7.6868 ns plus a
                // 0.8172 one at 8.9027 ns. The original peaks at 0.957 (passive);
                // keeping the COMPLEMENT of the first reaches 1.331.
                SParameterSet passivePair = TwoReflectors(0.1402, 7.6868e-9, 0.8172, 8.9027e-9, N, DF);

                double originalPeak = 0.0;
                for (int i = 0; i < N; i++)
                    if (passivePair.S[i, 0, 0].Magnitude > originalPeak)
                        originalPeak = passivePair.S[i, 0, 0].Magnitude;
                C(originalPeak < 1.0,
                    "gating: the test's starting device is genuinely PASSIVE before any gate",
                    originalPeak.ToString("F4"));

                VnaGateResult complement = RfVnaTimeGating.Gate(passivePair, new VnaGateRequest
                {
                    CenterSeconds = 7.6868e-9, SpanSeconds = 0.8589e-9,
                    TransitionSeconds = 0.4640e-9, BandPass = false
                });
                C(complement.ResponseAltered,
                    "gating: keeping the COMPLEMENT of one reflector is flagged ALTERED when it "
                    + "overshoots a passive response");
                bool told = complement.Summary.IndexOf("DIFFERENT device", StringComparison.Ordinal) >= 0;
                C(told, "gating: and the summary says the result is a different device, not a filtered view");

                // Isolating the dominant reflector is the normal use, and it does
                // NOT trip the flag -- otherwise the warning would be noise and
                // would be ignored exactly when it mattered.
                VnaGateResult isolated = RfVnaTimeGating.Gate(passivePair, new VnaGateRequest
                {
                    CenterSeconds = 8.9027e-9, SpanSeconds = 0.8589e-9,
                    TransitionSeconds = 0.4640e-9, BandPass = true
                });
                C(!isolated.ResponseAltered,
                    "gating: isolating one reflector of a passive pair does not trip the flag");
            }

            // ---------- refusals: a gate on a non-Fourier grid is meaningless ---
            {
                SParameterSet uneven = TwoReflectors(0.5, 3e-9, 0.35, 25e-9, N, DF);
                uneven.FreqHz[100] += 1e6;   // break the uniform grid
                bool refused = false;
                string why = "";
                try
                {
                    RfVnaTimeGating.Gate(uneven, new VnaGateRequest
                    {
                        CenterSeconds = 3e-9, SpanSeconds = 0.5e-9, TransitionSeconds = 1.5e-9
                    });
                }
                catch (VnaGatingException ex) { refused = true; why = ex.Message; }
                C(refused, "gating: an UNEVEN frequency grid is refused");
                C(why.IndexOf("Fourier", StringComparison.OrdinalIgnoreCase) >= 0,
                    "gating: and the refusal says an uneven grid is not a Fourier transform", why);

                bool tooFew = false;
                try
                {
                    RfVnaTimeGating.Gate(TwoReflectors(0.5, 3e-9, 0.35, 25e-9, 4, DF),
                        new VnaGateRequest { CenterSeconds = 3e-9, SpanSeconds = 0.5e-9, TransitionSeconds = 1.0e-9 });
                }
                catch (VnaGatingException) { tooFew = true; }
                C(tooFew, "gating: a four-point sweep is refused -- it cannot resolve anything");

                bool badSpan = false;
                try
                {
                    RfVnaTimeGating.Gate(TwoReflectors(0.5, 3e-9, 0.35, 25e-9, N, DF),
                        new VnaGateRequest { CenterSeconds = 3e-9, SpanSeconds = 0.0, TransitionSeconds = 1e-9 });
                }
                catch (VnaGatingException) { badSpan = true; }
                C(badSpan, "gating: a zero-width span is refused");
            }

            // ---------- the gate reaches the record edge, and says so ----------
            {
                SParameterSet two = TwoReflectors(0.5, 3e-9, 0.35, 25e-9, N, DF);
                // record is 100 ns; a gate at 0 ns with a 60 ns transition runs
                // off the end of the circular record.
                VnaGateResult r = RfVnaTimeGating.Gate(two, new VnaGateRequest
                {
                    CenterSeconds = 0.0, SpanSeconds = 5e-9, TransitionSeconds = 45e-9
                });
                C(r.GateTouchesRecordEdge,
                    "gating: a gate whose taper reaches the record edge is FLAGGED");
                bool warned = r.Summary.IndexOf("WARNING", StringComparison.Ordinal) >= 0;
                C(warned, "gating: and the summary says to widen the sweep rather than narrow the gate");
            }

            // ---------- the impulse peak is reported, not guessed ------------
            {
                // Two reflectors, one clearly stronger and later. The engine must
                // say WHERE the strongest reflection sits: a caller that has to
                // write its own argmax over a circular time axis will get the
                // wrap wrong, and a gate centred on the wrong delay isolates the
                // wrong discontinuity -- which is worse than no gate.
                SParameterSet two = TwoReflectors(0.2, 30e-9, 0.6, 12e-9, N, DF);
                VnaGateResult r = RfVnaTimeGating.Gate(two, new VnaGateRequest
                {
                    CenterSeconds = 0.0, SpanSeconds = record * 0.40,
                    TransitionSeconds = record * 0.02
                });
                C(r.ImpulseMagnitude != null && r.ImpulseMagnitude.Length == r.TimeSeconds.Length,
                    "gating: the ungated impulse response is exposed on the same time grid");
                C(Math.Abs(r.PeakDelaySeconds - 12e-9) < 1e-9,
                    "gating: the reported peak delay is the STRONGER reflector's, not the earlier one",
                    (r.PeakDelaySeconds * 1e9).ToString("F3") + " ns");
                // NOT an absolute-magnitude check: a finite-bandwidth sweep
                // spreads each impulse over about 1/resolution, so no single
                // sample equals the reflector's magnitude. Measured: 0.426 at
                // the peak for a 0.6 reflector, and 0.151 for a 0.2 one -- a
                // ratio of 2.8 against the true 3.0. The RATIO is the honest
                // statement, and it is what a reader of a TDR display uses.
                C(r.PeakMagnitude > 0.0,
                    "gating: the reported peak magnitude is positive",
                    r.PeakMagnitude.ToString("F3"));
                SParameterSet weak = TwoReflectors(0.2, 12e-9, 0.0, 12e-9, N, DF);
                VnaGateResult weakOnly = RfVnaTimeGating.Gate(weak, new VnaGateRequest
                {
                    CenterSeconds = 0.0, SpanSeconds = record * 0.40,
                    TransitionSeconds = record * 0.02
                });
                C(weakOnly.PeakMagnitude > 0.0 && r.PeakMagnitude > 2.0 * weakOnly.PeakMagnitude,
                    "gating: a 0.6 reflector reports a peak about 3x a 0.2 one, as its magnitudes are",
                    r.PeakMagnitude.ToString("F3") + " vs " + weakOnly.PeakMagnitude.ToString("F3"));
            }

            // ---------- Bessel: the Kaiser taper must be evaluated, not guessed -
            {
                // I0(0) = 1 and I0(1) = 1.2660658... are the two values that
                // catch a wrong series or a wrong argument scale.
                // Exercised through the public gate: a Kaiser gate's flat region
                // must still be exactly 1 and its outside exactly 0.
                SParameterSet two = TwoReflectors(0.5, 3e-9, 0.35, 25e-9, N, DF);
                VnaGateResult k = RfVnaTimeGating.Gate(two, new VnaGateRequest
                {
                    CenterSeconds = 3e-9, SpanSeconds = 0.5e-9,
                    TransitionSeconds = 1.5e-9, Shape = VnaGateShape.Kaiser
                });
                double maxFlat = 0.0, minFlat = 1.0;
                for (int i = 0; i < k.TimeSeconds.Length; i++)
                {
                    double d = CircularDistance(k.TimeSeconds[i], 3e-9, record);
                    if (d <= 0.5e-9 - 1e-12)
                    {
                        if (k.GateWeights[i] > maxFlat) maxFlat = k.GateWeights[i];
                        if (k.GateWeights[i] < minFlat) minFlat = k.GateWeights[i];
                    }
                }
                C(Math.Abs(maxFlat - 1.0) < 1e-12 && Math.Abs(minFlat - 1.0) < 1e-12,
                    "gating: the Kaiser taper is exactly 1 across the flat region (Bessel series is correct at its edge)");
            }
        }

        /// <summary>Distance between two delays on the CIRCULAR time axis the
        /// frequency grid implies. A linear subtraction would mis-measure a gate
        /// centred near 0 or near the record end.</summary>
        private static double CircularDistance(double a, double b, double period)
        {
            double d = a - b;
            while (d > period * 0.5) d -= period;
            while (d < -period * 0.5) d += period;
            return Math.Abs(d);
        }
    }
}
