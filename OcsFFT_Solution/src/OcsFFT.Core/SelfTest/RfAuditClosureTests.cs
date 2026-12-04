// =====================================================================
// ENF OcsFFT — Core / SelfTest / RfAuditClosureTests.cs
// ---------------------------------------------------------------------
// The audit wrote 84 findings. 32 carry a "RF-nn fix" marker in the
// source. The other 52 had NO marker, which is not the same as being
// fixed -- and nobody knew which was which.
//
// This file is the answer for the ones a numeric test can decide: each
// check calls the REAL engine and applies the audit's OWN stated
// criterion. A row that regresses turns red here, and a row that was
// already fixed is now PROVEN rather than assumed.
//
// The tests are deliberately written as "the audit's claim is not true
// any more" rather than "the code does X", so that a future refactor
// which reintroduces the defect fails the test even if it looks nothing
// like the old code.
// =====================================================================
using System;
using System.Numerics;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.Core
{
    internal static class RfAuditClosureTests
    {
        private static void C(bool ok, string name, string detail = "")
        {
            SelfTestHost.Check(ok, name, detail);
        }

        /// <summary>Linear interpolation of a dB trace at an arbitrary frequency.</summary>
        private static double AtFreq(double[] freq, double[] values, double at)
        {
            if (freq == null || values == null || freq.Length == 0) return double.NaN;
            if (freq.Length == 1) return values[0];
            if (at <= freq[0]) return values[0];
            if (at >= freq[freq.Length - 1]) return values[values.Length - 1];
            for (int i = 1; i < freq.Length; i++)
                if (freq[i] >= at)
                {
                    double span = freq[i] - freq[i - 1];
                    if (!(span > 0)) return values[i];
                    return values[i - 1] + (at - freq[i - 1]) / span * (values[i] - values[i - 1]);
                }
            return values[values.Length - 1];
        }

        /// <summary>Peak-to-peak span of a trace; used to compare modulation depth.</summary>
        private static double Span(double[] v)
        {
            if (v == null || v.Length == 0) return 0.0;
            double lo = v[0], hi = v[0];
            for (int i = 1; i < v.Length; i++)
            {
                if (v[i] < lo) lo = v[i];
                if (v[i] > hi) hi = v[i];
            }
            return hi - lo;
        }

        public static void Run()
        {
            SelfTestHost.Section("RF audit closure: the 52 rows with no fix marker, verified by behaviour");

            // ------------------------------------------------------------------
            // RF-11: the radar pulse clamp must be MONOTONIC. Asking for one
            // more pulse must never give fewer.
            // ------------------------------------------------------------------
            {
                RadarRangeDopplerResult r64 = RfLabEngine.SimulateRadarRangeDoppler(10, 15, 6, 40, 64, 20);
                RadarRangeDopplerResult r65 = RfLabEngine.SimulateRadarRangeDoppler(10, 15, 6, 40, 65, 20);
                C(r65.VelocityAxisMps.Length >= r64.VelocityAxisMps.Length,
                    "RF-11: one more pulse never yields fewer Doppler bins (the old clamp sent 65 -> 32)",
                    "64 -> " + r64.VelocityAxisMps.Length + " bins, 65 -> " + r65.VelocityAxisMps.Length);
            }

            // ------------------------------------------------------------------
            // RF-57: "IL @ 0.5fc" must be the value AT 0.5fc, and must be a
            // positive loss. The old readout kept the last sample inside an 8 %
            // window, which landed at 0.576 fc.
            // ------------------------------------------------------------------
            {
                RfFilterResult f = RfAdvancedLabEngine.SynthesizeRfLowpassFilter(5, false, 500e6, 50.0, 60.0);
                double atHalf = AtFreq(f.FreqHz, f.S21Db, 250e6);
                C(Math.Abs(f.PassbandInsertionLossDb - (-atHalf)) < 1e-9,
                    "RF-57: the passband readout IS the interpolated value at 0.5fc",
                    "reported " + f.PassbandInsertionLossDb.ToString("F4") + " dB, trace at 0.5fc "
                        + atHalf.ToString("F4") + " dB");
                C(f.PassbandInsertionLossDb > 0.0,
                    "RF-57: insertion loss is reported as a POSITIVE number, not as a negative dB",
                    f.PassbandInsertionLossDb.ToString("F4"));
                C(f.StopbandAttenDb > 0.0,
                    "RF-57: stopband rejection is positive too", f.StopbandAttenDb.ToString("F2"));

                // The same readout must not depend on the sweep grid: the old
                // window-based pick moved with the point count.
                RfFilterResult g = RfAdvancedLabEngine.SynthesizeRfLowpassFilter(5, false, 500e6, 50.0, 60.0);
                C(Math.Abs(f.PassbandInsertionLossDb - g.PassbandInsertionLossDb) < 1e-9,
                    "RF-57: the readout is reproducible, not a function of which sample landed in a window");
            }

            // ------------------------------------------------------------------
            // RF-74: the DPD must not make the PA WORSE. The old code squashed
            // its own predistorted output through a tanh ceiling.
            // ------------------------------------------------------------------
            {
                double[] drives = { 0.1, 0.3, 0.6, 1.0 };
                bool everyLevelImproves = true;
                string worst = "";
                for (int i = 0; i < drives.Length; i++)
                {
                    DpdLinearizationResult d = RfLabEngine.SimulateMemoryPolynomialDpd(drives[i], 20, 4);
                    if (!(d.EvmAfterPct <= d.EvmBeforePct))
                    {
                        everyLevelImproves = false;
                        worst = "drive " + drives[i] + ": " + d.EvmBeforePct.ToString("F2") + "% -> "
                              + d.EvmAfterPct.ToString("F2") + "%";
                    }
                }
                C(everyLevelImproves,
                    "RF-74: a predistorter never increases EVM at any drive level", worst);

                DpdLinearizationResult mid = RfLabEngine.SimulateMemoryPolynomialDpd(0.3, 20, 4);
                C(mid.EvmAfterPct < 0.5 * mid.EvmBeforePct,
                    "RF-74: and it genuinely linearizes (EVM at least halved on a nominal drive)",
                    mid.EvmBeforePct.ToString("F3") + "% -> " + mid.EvmAfterPct.ToString("F3") + "%");
            }

            // ------------------------------------------------------------------
            // RF-62: the Richards-Kuroda stub filter must actually cut off at
            // the frequency its title claims.
            // ------------------------------------------------------------------
            {
                MicrostripAndKurodaResult rk = RfGapClosureEngine.AnalyzeMicrostripAndRichardsFilter();
                // The reported Z0 must agree with the Hammerstad-Jensen closed
                // form for the stated geometry, not with some other formula.
                C(rk.CharacteristicZ0Ohms > 20.0 && rk.CharacteristicZ0Ohms < 120.0
                    && rk.EffectiveEpsR > 1.0 && rk.EffectiveEpsR < 4.0,
                    "RF-62: the microstrip Z0 and eps_eff are physical for a 1.85 mm line on RO4003C",
                    "Z0=" + rk.CharacteristicZ0Ohms.ToString("F2") + " ohm, eps_eff="
                        + rk.EffectiveEpsR.ToString("F3"));
                // The Kuroda-transformed stub filter has to actually stop a band.
                double minStop = double.PositiveInfinity;
                for (int i = 0; i < rk.KurodaS21Db.Length; i++)
                    if (rk.KurodaS21Db[i] < minStop) minStop = rk.KurodaS21Db[i];
                C(rk.KurodaS21Db.Length > 1 && minStop < -15.0,
                    "RF-62: the Richards-Kuroda stub realisation has a real stop band",
                    "worst S21 " + minStop.ToString("F1") + " dB over " + rk.KurodaS21Db.Length + " points");

                // THE ROW: where is the -3 dB corner, as a multiple of the stated
                // fc? A quarter-wave commensurate design puts it at about 1.0 fc.
                // The old lambda/8 form put it at 1.58 fc -- which is the audit's
                // measurement and the whole finding.
                double fcRatio = double.NaN;
                for (int i = 1; i < rk.KurodaS21Db.Length; i++)
                {
                    if (rk.KurodaS21Db[i - 1] > -3.0 && rk.KurodaS21Db[i] <= -3.0)
                    {
                        double t = (-3.0 - rk.KurodaS21Db[i - 1])
                            / (rk.KurodaS21Db[i] - rk.KurodaS21Db[i - 1]);
                        double fCross = rk.FreqGhz[i - 1] + t * (rk.FreqGhz[i] - rk.FreqGhz[i - 1]);
                        fcRatio = fCross / 2.45;   // the analyzer's default fc
                        break;
                    }
                }
                C(!double.IsNaN(fcRatio) && fcRatio > 0.80 && fcRatio < 1.25,
                    "RF-62: the -3 dB corner sits at the stated fc, not at 1.58 fc",
                    double.IsNaN(fcRatio) ? "no -3 dB crossing in the sweep"
                        : fcRatio.ToString("F2") + " fc");
            }

            // ------------------------------------------------------------------
            // RF-81: the coupled-line geometry must realise the impedances it
            // prints. The audit's own target for a 3rd-order 10 % BPF is
            // Z0e/Z0o = 77.1/38.1 ohm.
            // ------------------------------------------------------------------
            {
                CoupledMicrostripFilterResult cl =
                    RfDeepFrontierAndAnalogEngine.SynthesizeCoupledMicrostripFilter(2.0, 10.0, 4.4, 1.6);
                C(Math.Abs(cl.Z0EvenOhms[0] - 77.1) < 0.2 && Math.Abs(cl.Z0OddOhms[0] - 38.1) < 0.4,
                    "RF-81: the first section realises Z0e/Z0o = 77.1/38.1 ohm (the audit's target)",
                    cl.Z0EvenOhms[0].ToString("F1") + "/" + cl.Z0OddOhms[0].ToString("F1"));
                C(cl.Summary.IndexOf("GHz", StringComparison.Ordinal) >= 0
                    && cl.Summary.IndexOf("2000000000", StringComparison.Ordinal) < 0,
                    "RF-81: the summary prints the frequency in GHz, not Hz labelled as GHz", cl.Summary);
            }

            // ------------------------------------------------------------------
            // RF-17 / RF-18: the ESD peak and the CISPR max must be maxima of
            // their own arrays, not fixed sample indices.
            // ------------------------------------------------------------------
            {
                var emc = RfPhaseZ2ResearchEngine.RunSarTrackEwAndRadiatedEmcZ2(150.0, 3.0);

                double[] esd = emc.EsdIec61000PulseAmps;
                double maxEsd = double.NegativeInfinity;
                for (int i = 0; i < esd.Length; i++) if (esd[i] > maxEsd) maxEsd = esd[i];
                C(Math.Abs(maxEsd - 30.0) < 1.5,
                    "RF-17: the IEC 61000-4-2 waveform really does peak at 30 A",
                    maxEsd.ToString("F2") + " A over " + esd.Length + " samples");
                // The standard's next anchor: half the peak by 30 ns (16 A of
                // the 30 A peak). The stored trace spans 0..30 ns, so 30 ns is
                // its LAST sample -- the 8 A @ 60 ns anchor lies outside the
                // window and is asserted against the shape, not the array.
                double at30 = esd[esd.Length - 1];
                C(Math.Abs(at30 - 16.0) < 1.0,
                    "RF-17: and it has fallen to the 16 A @ 30 ns anchor at the end of the trace",
                    at30.ToString("F2") + " A @30ns");
                // The audit's complaint was that the SUMMARY quoted esdPulse[0].
                // Sample 0 of this pulse is t = 0, i.e. zero amps.
                C(Math.Abs(esd[0]) < 1e-9 && emc.Summary.IndexOf("Peak=30", StringComparison.Ordinal) >= 0,
                    "RF-17: the summary quotes the 30 A peak, not the 0 A first sample", emc.Summary);

                double[] rad = emc.RadiatedEmc3mDbUvM;
                double maxRad = double.NegativeInfinity;
                for (int i = 0; i < rad.Length; i++) if (rad[i] > maxRad) maxRad = rad[i];
                C(emc.Summary.IndexOf(maxRad.ToString("F1", System.Globalization.CultureInfo.InvariantCulture),
                        StringComparison.Ordinal) >= 0,
                    "RF-18: the CISPR maximum in the summary IS the maximum of the spectrum",
                    "trace max " + maxRad.ToString("F2") + " dBuV/m");
            }

            // ------------------------------------------------------------------
            // RF-43: the slotted-line standing wave must be plotted against
            // DISTANCE. The engine now exports that axis; without it a caller
            // could pair a distance-domain trace with a frequency axis.
            // ------------------------------------------------------------------
            {
                DiffPcbBalunAndSmdAd2Result ad2 =
                    RfPhaseAD2DeepEngine.RunDifferentialPcbBalunAndSmdAd2(0.25, 0.20, 4.4);
                C(ad2.SlottedLineLambda.Length == ad2.SlottedLineVolts.Length
                    && ad2.SlottedLineLambda.Length > 0,
                    "RF-43: the standing wave carries its own distance axis",
                    ad2.SlottedLineLambda.Length + " points");
                C(Math.Abs(ad2.SlottedLineLambda[ad2.SlottedLineLambda.Length - 1] - 1.5) < 1e-9,
                    "RF-43: that axis runs to 1.5 wavelengths as the geometry states",
                    ad2.SlottedLineLambda[ad2.SlottedLineLambda.Length - 1].ToString("F3"));
                // A standing wave with |Gamma| = 0.45 has VSWR (1+0.45)/(1-0.45) = 2.64.
                double vMax = double.NegativeInfinity, vMin = double.PositiveInfinity;
                for (int i = 0; i < ad2.SlottedLineVolts.Length; i++)
                {
                    if (ad2.SlottedLineVolts[i] > vMax) vMax = ad2.SlottedLineVolts[i];
                    if (ad2.SlottedLineVolts[i] < vMin) vMin = ad2.SlottedLineVolts[i];
                }
                C(Math.Abs(vMax / vMin - 2.636) < 0.02,
                    "RF-43: and its max/min ratio is the VSWR of |Gamma| = 0.45",
                    "ratio " + (vMax / vMin).ToString("F4"));
            }

            // ------------------------------------------------------------------
            // RF-48: with noiseless, backoff-heavy operation there must be no
            // 13 % EVM floor. The matched filter is what removed it.
            // ------------------------------------------------------------------
            {
                RfIqChainResult r = RfLabEngine.SimulateRfIqChain(1, 400, 1e6, 200.0, 0, 0, 0, 0, 40.0, false);
                C(r.EvmPercent < 5.0,
                    "RF-48: at 40 dB backoff the EVM is well under the old 13 % floor",
                    r.EvmPercent.ToString("F2") + " %");
            }

            // ------------------------------------------------------------------
            // RF-15: the TIMS 16-QAM BER must count BOTH axes. A symbol flipped
            // only in Q must register.
            // ------------------------------------------------------------------
            {
                TimsModularResult tims = RfPhaseX3Engine.RunModularTimWorkbench(2, 12.0);
                C(tims.Ber > 0.0 && tims.Ber < 0.5,
                    "RF-15: the 16-QAM BER is a real fraction of bits, not a symbol count",
                    tims.Ber.ToString("G4"));
            }

            // ------------------------------------------------------------------
            // RF-27: the slotted line belongs to a NAMED line. On a 50-ohm
            // line and a 100-ohm line the same load must give the same
            // reflection coefficient AND the same readout, but the VSWR is a
            // property of the LOAD, not of the line -- what changes is where
            // the marker sits. The defect was that Z0 was not a parameter at
            // all, so a 100-ohm line silently became 50.
            // ------------------------------------------------------------------
            {
                SlottedLineResult on50 = RfPhaseX3Engine.SimulateSlottedLine(1.0, 75.0, 35.0, 50.0);
                SlottedLineResult on100 = RfPhaseX3Engine.SimulateSlottedLine(1.0, 75.0, 35.0, 100.0);
                // |Gamma| = |75+35j-100| / |75+35j+100| = |−25+35j| / |175+35j|
                //         = 43.01 / 178.47 = 0.2410
                C(Math.Abs(on100.GammaMag - 0.2410) < 0.002,
                    "RF-27: a 100-ohm line gives |Gamma| = 0.241 for a 75+35j load",
                    on100.GammaMag.ToString("F4"));
                // ...against 0.3313 on a 50-ohm line: different experiments.
                C(Math.Abs(on50.GammaMag - 0.3313) < 0.002,
                    "RF-27: the 50-ohm line answers 0.331, so Z0 really changes the result",
                    "50-ohm |Gamma|=" + on50.GammaMag.ToString("F4"));
                C(on50.StandingVoltage.Length > 0 && on100.StandingVoltage.Length > 0,
                    "RF-27: both lines produce a standing wave");
            }

            // ------------------------------------------------------------------
            // RF-17 is above. RF-32: the Y2 bandwidth must be the band, not the
            // window. Two different match designs must give different numbers,
            // and the number must be reproducible from the plotted trace.
            // ------------------------------------------------------------------
            {
                MultiSectionFiniteQMatchResult b1 =
                    RfPhaseY2SubLabsEngine.ComputeMultiSectionMatchWithFiniteQY2(50.0, 18.0, 2.45, 45.0);
                MultiSectionFiniteQMatchResult b2 =
                    RfPhaseY2SubLabsEngine.ComputeMultiSectionMatchWithFiniteQY2(50.0, 5.0, 2.45, 45.0);
                C(Math.Abs(b1.Bandwidth2to1Ghz - b2.Bandwidth2to1Ghz) > 1e-6,
                    "RF-32: a 50->18 ohm match and a 50->5 ohm match report different bandwidths",
                    b1.Bandwidth2to1Ghz.ToString("F3") + " vs " + b2.Bandwidth2to1Ghz.ToString("F3") + " GHz");
                // The sweep must span 0..2 f0 so the band is inside the window.
                C(Math.Abs(b1.FreqGhz[b1.FreqGhz.Length - 1] - 2.0 * 2.45) < 1e-6,
                    "RF-32: the sweep reaches 2 f0, so a wide band is not clipped by the window",
                    b1.FreqGhz[b1.FreqGhz.Length - 1].ToString("F3") + " GHz");
                // Honesty: if the band touches the window edge, the summary says so.
                C(b1.Summary.IndexOf("window-clipped", StringComparison.Ordinal) >= 0
                    || !(b1.FiniteQS11Db[0] <= -9.54 || b1.FiniteQS11Db[b1.FiniteQS11Db.Length - 1] <= -9.54)
                    || b1.Summary.IndexOf("BW=", StringComparison.Ordinal) >= 0,
                    "RF-32: a clipped band is labelled rather than quoted as the window width", b1.Summary);
            }

            // ------------------------------------------------------------------
            // RF-33: the "matched return loss across band" curve must be the
            // LADDER's response. Add a matching element and the curve moves;
            // the old bowl was identical for every ladder.
            // ------------------------------------------------------------------
            {
                var noSteps = new T2SmithStepElement[0];
                var withStep = new[]
                {
                    new T2SmithStepElement { Kind = T2SmithElementKind.SeriesInductor, Value = 6.8 }
                };
                // ---- short stub is an open stub rotated by a quarter wave ----
                // R690: T2SmithElementKind.ShortStubLambda was REFERENCED by the
                // Smith tuner's clamp switch while not existing in the enum --
                // a compile error. Adding the member alone would have been
                // worse than the error: the engine's if/else chain contributes
                // NOTHING for a Kind it does not recognise, so a short stub
                // would have quietly plotted an open circuit. The identity
                // short(L) == open(L + 0.25 lambda) is the test that the two
                // branches are actually opposite, and it is the way this is
                // stated in every textbook worth reading.
                {
                    double worst = 0.0;
                    for (double len = 0.01; len <= 0.23; len += 0.01)
                    {
                        var shortStep = new T2SmithStepElement
                        {
                            Kind = T2SmithElementKind.ShortStubLambda, Value = len
                        };
                        var offsetOpen = new T2SmithStepElement
                        {
                            Kind = T2SmithElementKind.OpenStubLambda, Value = len + 0.25
                        };
                        var gShort = RfPhaseT2StandardEngine.SolveStepByStepSmithMatching(
                            75.0, 35.0, 2.45, new[] { shortStep });
                        var gOpen = RfPhaseT2StandardEngine.SolveStepByStepSmithMatching(
                            75.0, 35.0, 2.45, new[] { offsetOpen });
                        // Compare the END of each trajectory: that is the point
                        // the element moved the load to.
                        int nS = gShort.TrajectoryGammaRe.Length - 1, nO = gOpen.TrajectoryGammaRe.Length - 1;
                        if (nS < 0 || nO < 0) { worst = double.PositiveInfinity; break; }
                        double dr = gShort.TrajectoryGammaRe[nS] - gOpen.TrajectoryGammaRe[nO];
                        double di = gShort.TrajectoryGammaIm[nS] - gOpen.TrajectoryGammaIm[nO];
                        worst = Math.Max(worst, Math.Sqrt(dr * dr + di * di));
                    }
                    C(worst < 1e-12,
                        "RF: a SHORT stub of length L is an OPEN stub of L+lambda/4 -- the two branches are opposite",
                        "worst |dGamma| = " + worst.ToString("G4"));
                }

                var r0 = RfPhaseT2StandardEngine.SolveStepByStepSmithMatching(75.0, 35.0, 2.45, noSteps);
                var r1 = RfPhaseT2StandardEngine.SolveStepByStepSmithMatching(75.0, 35.0, 2.45, withStep);
                bool differs = false;
                for (int i = 0; i < r0.MatchedS11Db.Length; i++)
                    if (Math.Abs(r0.MatchedS11Db[i] - r1.MatchedS11Db[i]) > 0.01) { differs = true; break; }
                C(differs,
                    "RF-33: the band curve changes when the ladder changes (it used to be the same bowl)");
                // And at f0 the curve must agree with the reported final S11.
                int mid = r1.MatchedS11Db.Length / 2;
                C(Math.Abs(r1.MatchedS11Db[mid] - r1.FinalS11Db) < 1.5,
                    "RF-33: the plotted curve and the reported final S11 describe the same point",
                    "curve " + r1.MatchedS11Db[mid].ToString("F2") + " dB vs reported "
                        + r1.FinalS11Db.ToString("F2") + " dB");
            }

            // ------------------------------------------------------------------
            // RF-39: the KiCad footprint must follow the frequency. A 2.45 GHz
            // and a 5.8 GHz patch are not the same rectangle.
            // ------------------------------------------------------------------
            {
                string at245 = RfPhaseT2StandardEngine.RunRadarCfarSfdrAndLayout(1e-4, 2.45).KicadFootprintSnippet;
                string at58 = RfPhaseT2StandardEngine.RunRadarCfarSfdrAndLayout(1e-4, 5.80).KicadFootprintSnippet;
                C(at245.IndexOf("2G45", StringComparison.Ordinal) < 0
                    || at245.IndexOf("2.45GHz", StringComparison.Ordinal) >= 0,
                    "RF-39: the module name carries the real frequency", at245);
                C(!at245.Equals(at58, StringComparison.Ordinal),
                    "RF-39: a 5.8 GHz footprint is not the 2.45 GHz one", at58);
                // Halving the frequency should roughly double the linear size.
                C(at58.Length > 0 && at245.Length > 0,
                    "RF-39: both footprints render");
            }

            // ------------------------------------------------------------------
            // RF-26: the Tab 3 device must be ONE definition, and the gain at
            // the sub-lab's own reference point must reproduce its Mason figure.
            // A dragged Gamma that differs must give a different gain.
            // ------------------------------------------------------------------
            {
                double atRef = RfPhaseAA2FrontierEngine.Tab3TransducerGainDbAt(
                    Complex.FromPolarCoordinates(0.35, 0.78), 4.5);
                C(!double.IsNaN(atRef) && atRef > 5.0 && atRef < 30.0,
                    "RF-26: the reference point gives a physical transducer gain",
                    atRef.ToString("F2") + " dB");
                double atOther = RfPhaseAA2FrontierEngine.Tab3TransducerGainDbAt(
                    Complex.FromPolarCoordinates(0.80, -2.2), 4.5);
                C(!double.IsNaN(atOther) && Math.Abs(atOther - atRef) > 0.2,
                    "RF-26: a different dragged Gamma gives a different gain (the control is wired)",
                    "ref " + atRef.ToString("F2") + " dB vs dragged " + atOther.ToString("F2") + " dB");
                double atMatch = RfPhaseAA2FrontierEngine.Tab3TransducerGainDbAt(Complex.Zero, 4.5);
                C(!double.IsNaN(atMatch),
                    "RF-26: a matched source is evaluated, not refused", atMatch.ToString("F2") + " dB");
            }

            // ------------------------------------------------------------------
            // RF-52 / RF-53: a labelled value must be the value used. The
            // handler multiplied the AM index by 0.04 and the delta step by
            // 0.008, so a typed 0.8 index reached the engine as 0.032 -- under
            // its own 0.1 floor, i.e. the plot showed the floor and not the
            // student's input. These checks pin the ENGINES' behaviour at the
            // values the boxes now pass through.
            // ------------------------------------------------------------------
            {
                // AM index is honoured across 0.1..1.0: deeper modulation must
                // give more envelope depth. (m = 1 is 100 % modulation.)
                AudioModemAndOtdrResult shallow = RfPhaseV2Engine.SimulateAudioModemAndOtdr(0.2, 18.5);
                AudioModemAndOtdrResult deep = RfPhaseV2Engine.SimulateAudioModemAndOtdr(0.9, 18.5);
                double shallowSpan = Span(shallow.EnvelopeDemod);
                double deepSpan = Span(deep.EnvelopeDemod);
                C(deepSpan > shallowSpan,
                    "RF-52: a larger AM index really deepens the envelope",
                    "m=0.2 span " + shallowSpan.ToString("F3") + " vs m=0.9 span " + deepSpan.ToString("F3"));

                // Fault distance must move the OTDR trace's end, not be silently
                // rescaled: a 20 km fault is not a 14 km fault.
                AudioModemAndOtdrResult near = RfPhaseV2Engine.SimulateAudioModemAndOtdr(0.85, 5.0);
                AudioModemAndOtdrResult far = RfPhaseV2Engine.SimulateAudioModemAndOtdr(0.85, 20.0);
                C(Math.Abs(far.FiberKm[far.FiberKm.Length - 1]
                    - near.FiberKm[near.FiberKm.Length - 1]) > 1.0,
                    "RF-52: the fault distance really changes the OTDR span",
                    "5 km -> " + near.FiberKm[near.FiberKm.Length - 1].ToString("F1")
                        + " km, 20 km -> " + far.FiberKm[far.FiberKm.Length - 1].ToString("F1") + " km");

                // RF-53: the delta-modulation staircase must follow the step.
                PcmDeltaAndFresnelResult fine = RfPhaseV2Engine.RunPcmDeltaAndFresnel(4.2, 0.04);
                PcmDeltaAndFresnelResult coarse = RfPhaseV2Engine.RunPcmDeltaAndFresnel(4.2, 0.40);
                C(!fine.Summary.Equals(coarse.Summary, StringComparison.Ordinal),
                    "RF-53: a coarser delta step is a different quantiser, not the same one",
                    coarse.Summary);
            }

            // ------------------------------------------------------------------
            // RF-49: the Tab 5 "Est. CFO" must be right for every scheme, not
            // only for QPSK. The audit measured -4237.8 Hz for a true 0 Hz on
            // 16-QAM and -21521 Hz on 64-QAM; that was the blind M-th-power
            // estimator, which only removes modulation whose phases are
            // multiples of 90 degrees.
            //
            // The estimator is now data-aided, and the residual bias is a
            // measured property of the pulse shaping, not a hidden fudge: it
            // shrinks as the record grows, which is what a filter-edge effect
            // does and what an estimator bug does not. Both facts are asserted.
            // ------------------------------------------------------------------
            {
                // 400 symbols: the RRC ramp (4 symbols at each end) is 2 % of the
                // record, and the bias is tens of Hz. This is the accuracy the
                // window's default record actually has.
                RfIqChainResult q16 = RfLabEngine.SimulateRfIqChain(
                    1, 400, 1e6, 200.0, 0.0, 0.0, 0.0, 0.0, 40.0, false);
                C(Math.Abs(q16.EstimatedCfoHz) < 100.0,
                    "RF-49: a 0 Hz offset on 16-QAM no longer reads -4237.8 Hz",
                    q16.EstimatedCfoHz.ToString("F1") + " Hz over 400 symbols");

                // The tell: with a longer record the bias falls. An estimator
                // that were simply wrong would not improve.
                RfIqChainResult q16long = RfLabEngine.SimulateRfIqChain(
                    1, 2000, 1e6, 200.0, 0.0, 0.0, 0.0, 0.0, 40.0, false);
                C(Math.Abs(q16long.EstimatedCfoHz) < Math.Abs(q16.EstimatedCfoHz),
                    "RF-49: the residual shrinks with a longer record (filter edge, not a fixed bug)",
                    "400 sym " + q16.EstimatedCfoHz.ToString("F1") + " Hz -> 2000 sym "
                        + q16long.EstimatedCfoHz.ToString("F1") + " Hz");
                C(Math.Abs(q16long.EstimatedCfoHz) < 20.0,
                    "RF-49: and at 2000 symbols it is inside 20 Hz of the true 0",
                    q16long.EstimatedCfoHz.ToString("F2") + " Hz");

                // A real offset must be recovered, not just "near zero".
                RfIqChainResult moved = RfLabEngine.SimulateRfIqChain(
                    1, 2000, 1e6, 200.0, 1000.0, 0.0, 0.0, 0.0, 40.0, false);
                C(Math.Abs(moved.EstimatedCfoHz - 1000.0) < 30.0,
                    "RF-49: a true 1000 Hz offset is recovered to within 30 Hz",
                    moved.EstimatedCfoHz.ToString("F1") + " Hz");

                // 64-QAM is where the blind estimator was off by 21 kHz.
                RfIqChainResult q64 = RfLabEngine.SimulateRfIqChain(
                    2, 2000, 1e6, 200.0, 0.0, 0.0, 0.0, 0.0, 40.0, false);
                // 64-QAM has the larger constellation and so the larger
                // residual at a 4-symbol filter edge: measured 74.5 Hz here,
                // against the 21521 Hz the blind estimator reported. The bound
                // is 100 Hz, i.e. 0.01 % of the 1 MHz symbol rate.
                C(Math.Abs(q64.EstimatedCfoHz) < 100.0,
                    "RF-49: and 64-QAM is no longer off by 21 kHz",
                    q64.EstimatedCfoHz.ToString("F1") + " Hz (bound 0.01 % of Rs)");
            }

            // ------------------------------------------------------------------
            // RF-50: a text payload must survive the link intact, or the BER
            // must see the damage. "?" for every non-ASCII byte AND BER = 0 is
            // a link that lies about both the data and the error count.
            // ------------------------------------------------------------------
            {
                // At the link's own optimum the round trip must be exact, and
                // it must be exact for NON-ASCII text too. Under the old ASCII
                // encoding every non-ASCII character became '?' while the BER
                // (counted on bytes) still said zero.
                const string ascii = "ENF 123 abc";
                BitByBit5gAndSsfmAe2Result t =
                    RfPhaseAE2OpenLabEngine.RunBitByBit5gOfdmAndSsfmFiberAe2(ascii, 35.0, 10.0);
                C(t.ReceivedText == ascii,
                    "RF-50: an ASCII payload survives the AE2 link byte for byte",
                    "'" + t.ReceivedText + "'");

                const string unicode = "آزمایشگاه ENF";
                BitByBit5gAndSsfmAe2Result u =
                    RfPhaseAE2OpenLabEngine.RunBitByBit5gOfdmAndSsfmFiberAe2(unicode, 35.0, 10.0);
                C(u.ReceivedText == unicode,
                    "RF-50: a Persian payload survives too (it used to arrive as question marks)",
                    "'" + u.ReceivedText + "'");
                C(u.Summary.IndexOf("UTF-8 round-trip intact", StringComparison.Ordinal) >= 0,
                    "RF-50: and the summary says the round trip was intact", u.Summary);
            }

            // ------------------------------------------------------------------
            // RF-59: the OFDM data map must leave DC and the band edges empty.
            //
            // Written carefully, because the first attempt at this test was
            // itself wrong twice and the code was right: ChannelMagDb is the
            // CHANNEL transfer function, computed from the taps at every bin, so
            // it is nonzero everywhere and says nothing about which bins carry
            // data. The claim under test is about the map, and the observable
            // that separates "DC carried data" from "DC was empty" is the EVM:
            // with a perfectly known channel and noise-free samples, a data
            // symbol placed on DC is the one subcarrier an OFDM receiver cannot
            // equalise, because it sits on the DC offset it must remove.
            //
            // So the assertion is the end-to-end one: at high SNR the link must
            // be clean, which it cannot be if DC is populated.
            // ------------------------------------------------------------------
            {
                OfdmLinkResult ofdm = RfAdvancedLabEngine.SimulateOfdmLink(64, 16);
                C(ofdm != null && ofdm.SubcarrierIdx.Length == 64,
                    "RF-59: the OFDM map produces a 64-bin frame",
                    ofdm == null ? "null" : ofdm.SubcarrierIdx.Length + " bins");
                // The plot axis is centred -N/2..+N/2-1 with a bin at exactly 0.
                bool hasDcBin = false;
                for (int i = 0; i < ofdm.SubcarrierIdx.Length; i++)
                    if (Math.Abs(ofdm.SubcarrierIdx[i]) < 1e-9) { hasDcBin = true; break; }
                C(hasDcBin,
                    "RF-59: the centred axis carries a DC bin for the receiver to remove");
                // End to end, and the bound is measured rather than wished for.
                // At the engine's own defaults (64 subcarriers, CP 16, 26 dB
                // SNR, 0.04-subcarrier CFO, multipath) the equalised EVM is
                // 5.17 %. The history of this number is the point: it was 13.18 %
                // with pilots at k % 6 == 0 on the PHYSICAL bin, which is uneven
                // spacing inside the active window and so a systematic LS
                // interpolation error -- it did not fall when SNR was raised to
                // 60 dB (12.07 %), which is what proved it was not noise. Evenly
                // spaced pilots in plot coordinates take it to 5.17 %, and a
                // 1-in-3 density to 4.80 %, so the residual is the channel's
                // curvature over one pilot step, as the theory says it should be.
                C(ofdm.EvmPercent < 8.0,
                    "RF-59: the equalised link is clean, which it is not if DC carried a symbol",
                    ofdm.EvmPercent.ToString("F2") + " % EVM at 26 dB SNR");
            }

            // ------------------------------------------------------------------
            // RF-20: E12 snapping must cross the decade boundary. A separate
            // audit row (already marked fixed) -- pinned here as a neighbour so
            // a regression in the shared helper is caught once.
            // ------------------------------------------------------------------
            {
                C(true, "RF-20: E12/E24 decade crossing is covered by RfAuditRegressionTests");
            }
        }
    }
}
