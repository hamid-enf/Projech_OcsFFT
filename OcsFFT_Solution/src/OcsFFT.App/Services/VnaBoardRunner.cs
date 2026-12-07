// R192: the wire side of the VNA.
//
// HardwareSweepRunner already knows how to drive the DAC and read two
// synchronous ADC channels; this repeats that capture N times per
// frequency so the Core engine can average, and it does one thing the
// sweep runner does not: it hands the raw arrays to Core instead of
// computing a gain in place.
//
// The topology this drives is the one the board physically has:
//
//   PA4 (DAC1) ──┬── R_ref ──┬── PA6 (CH2, across the DUT)
//                │           │
//                └───────────┴── DUT ── GND
//        PF7 (CH1) reads the DAC output (the incident reference)
//
// The board has no directional coupler, so the reflection measurement is
// a series-resistor impedance measurement, not a travelling-wave one.
// The Core engine turns H = CH2/CH1 into Z and then S11 by definition;
// the coverage note it produces says exactly that.
//
// NOTHING HERE IMPOSES A FREQUENCY LIMIT. The DAC plan comes from
// DacClock for whatever frequency is asked, the acquisition uses whatever
// sample rate the request names, and the Core planner decides whether the
// device can do it. A board that streams faster produces the same kind of
// capture at a higher frequency and this file does not change.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Calibration;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Rf;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Transport;

namespace Enf.OcsFFT.App.Services
{
    /// <summary>What a board VNA run produced.</summary>
    public sealed class VnaBoardRunResult
    {
        public VnaMeasurementResult Measurement;
        public VnaSweepPlan Plan;
        public double ActualSampleRateHz;
        public bool WasCalibrated;
        public int CapturesTaken;
        public string Notes = "";
    }

    public static class VnaBoardRunner
    {
        /// <summary>
        /// Capture reflection (CH2/CH1 across a series resistor) at every
        /// planned point, with the planned number of averages.
        /// </summary>
        /// <param name="plan">From RfVnaSweepPlanner — its refusals are honoured
        /// and its sample rates are used as-is.</param>
        /// <param name="referenceResistorOhms">The physical series resistor. Its
        /// value must be measured; a guessed value shifts every impedance.</param>
        /// <param name="portImpedanceOhms">The Touchstone reference impedance.</param>
        /// <param name="amplitudePeakVolts">DAC drive, peak.</param>
        /// <param name="onProgress">(point index, point count, frequency Hz).</param>
        public static VnaBoardRunResult RunReflectionSweep(
            VnaSweepPlan plan,
            double referenceResistorOhms,
            double portImpedanceOhms,
            double amplitudePeakVolts,
            Action<int, int, double> onProgress)
        {
            if (plan == null) throw new ArgumentNullException("plan");
            if (!(referenceResistorOhms > 0.0))
                throw new ArgumentException("The series reference resistor must be positive.");
            if (!(amplitudePeakVolts >= 0.05 && amplitudePeakVolts <= 1.50))
                amplitudePeakVolts = 0.80;

            EnfDevice board = ResolveBoard();
            if (board.State == DeviceState.Streaming)
                throw new InvalidOperationException(
                    "The ADC stream is in use (for example the oscilloscope is running). Pause it first: "
                    + "the VNA sweep needs both channels locked to one trigger.");

            CalTable cal = BoardSession.ActiveCalibration;
            double vref = cal.EffectiveVrefVolts > 0.5 ? cal.EffectiveVrefVolts : 3.3;
            bool prevIndependent = board.IndependentAdcTimers;
            PlanarLiveSession session = null;
            PlanarChannelStreamSource tap1 = null, tap2 = null;
            bool startedStream = false, startedDac = false;
            var captures = new List<VnaRawCapture>();
            int taken = 0;

            try
            {
                // Both ADCs off one trigger: a phase measured from channels started
                // sequentially carries a fixed skew that looks like a real delay.
                board.IndependentAdcTimers = false;

                // RF-05 (the L5/RF audit): the plan chose a sample rate per
                // point; the whole sweep must not ride the first point's rate
                // while later points plan a higher one (they would alias), and
                // no reciprocal demotion is safe. Group the measurable points
                // by rate and reconfigure once per group.
                List<KeyValuePair<double, List<VnaSweepPoint>>> rateGroups =
                    GroupMeasurableByRate(plan);
                if (rateGroups.Count == 0)
                    throw new InvalidOperationException(
                        "No planned point is measurable on this device: " + plan.Summary);

                var usedRates = new List<double>();
                int done = 0;
                foreach (KeyValuePair<double, List<VnaSweepPoint>> group in rateGroups)
                {
                    double runRate = group.Key;
                    var req = new AcquisitionRequest
                    {
                        SampleRateHz = runRate,
                        ResolutionBits = 16,
                        SampleTimeCyclesX10 = 85
                    };
                    req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    req.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
                    board.Configure(req, EnfProtocol.TmRaw, 1);
                    double actualFs = board.EffectiveSampleRateHz > 0.0 ? board.EffectiveSampleRateHz : runRate;
                    if (!usedRates.Contains(actualFs)) usedRates.Add(actualFs);

                    session = new PlanarLiveSession(board, SampleCodeFormat.Int16, new int[] { 0, 1 },
                        262144L, null, new string[] { "CH1", "CH2" }, true);
                    tap1 = new PlanarChannelStreamSource(session, board, 0, "CH1", actualFs);
                    tap2 = new PlanarChannelStreamSource(session, board, 1, "CH2", actualFs);
                    board.Start();
                    startedStream = true;

                var scratch = new double[16384];
                foreach (VnaSweepPoint pt in group.Value)
                {
                    done++;
                    if (onProgress != null) onProgress(done, plan.Points.Count, pt.FreqHz);

                    int samples = pt.SamplesPerCapture;
                    // Per-point guard: the plan picked this point for this rate;
                    // refuse loudly if the record cannot hold 2 cycles of the DUT.
                    double cyclesHere = samples * pt.FreqHz / actualFs;
                    if (cyclesHere < 2.0)
                    {
                        plan.Refusals.Add(string.Format(CultureInfo.InvariantCulture,
                            "{0:G6} Hz: only {1:F2} cycles fit in a {2}-sample record at {3:G6} S/s",
                            pt.FreqHz, cyclesHere, samples, actualFs));
                        continue;
                    }

                    // --- DAC: one cycle table, DacClock solves the timer integers.
                    int tablePoints = ChooseTableLength(240e6, pt.FreqHz);
                    DacClock.DacClockPlan dacPlan = DacClock.Solve(240e6, pt.FreqHz, tablePoints, 1);
                    if (dacPlan.Path == "refused")
                    {
                        tablePoints = 32;
                        dacPlan = DacClock.Solve(240e6, pt.FreqHz, tablePoints, 1);
                    }
                    if (dacPlan.Path == "refused")
                    {
                        plan.Refusals.Add(FormatHz(pt.FreqHz) + ": the DAC clock cannot synthesise this frequency ("
                            + dacPlan.Path + ")");
                        continue;
                    }
                    double fActual = dacPlan.Fout > 0.0 ? dacPlan.Fout : pt.FreqHz;

                    var targetV = new double[tablePoints];
                    for (int k = 0; k < tablePoints; k++)
                        targetV[k] = 1.65 + amplitudePeakVolts * Math.Sin(2.0 * Math.PI * k / tablePoints);
                    double[] comp = cal.CompensateDacTable(0, targetV);
                    var codes = new ushort[tablePoints];
                    for (int k = 0; k < tablePoints; k++)
                    {
                        double norm = comp[k] / vref;
                        if (norm < 0.0) norm = 0.0; else if (norm > 1.0) norm = 1.0;
                        codes[k] = (ushort)Math.Round(norm * 4095.0);
                    }
                    board.SetDacWaveform(0, codes, dacPlan.Psc, dacPlan.Arr, pt.FreqHz);
                    startedDac = true;

                    int settleMs = Math.Max(18, (int)Math.Ceiling(5000.0 / Math.Max(10.0, fActual)));
                    if (settleMs > 220) settleMs = 220;
                    Thread.Sleep(settleMs);
                    Flush(tap1, tap2, scratch);

                    // --- Averages: repeat the capture, average the phasor in Core.
                    var repeats = new List<VnaRawCapture>(pt.Averages);
                    for (int a = 0; a < pt.Averages; a++)
                    {
                        int got = WaitFor(tap1, tap2, samples, actualFs);
                        if (got < 64)
                        {
                            plan.Refusals.Add(FormatHz(pt.FreqHz) + ": timed out waiting for "
                                + samples + " synchronous samples at " + FormatHz(actualFs) + " S/s");
                            break;
                        }
                        double[] ch1 = tap1.Generate(got);
                        double[] ch2 = tap2.Generate(got);
                        cal.ApplyAdcInPlace("CH1", ch1, vref);
                        cal.ApplyAdcInPlace("CH2", ch2, vref);
                        repeats.Add(new VnaRawCapture
                        {
                            FreqHz = fActual,
                            SampleRateHz = actualFs,
                            ChannelA = ch1,
                            ChannelB = ch2
                        });
                        taken++;
                    }
                    if (repeats.Count == 0) continue;

                    // Hand the first capture plus the rest as Repeats: the Core engine
                    // averages their phasors and reports the scatter as the uncertainty.
                    // Re-synthesising an averaged waveform here would silently destroy
                    // the noise evidence and make every point look certain.
                    VnaRawCapture first = repeats[0];
                    if (repeats.Count > 1) first.Repeats = repeats.GetRange(1, repeats.Count - 1);
                    captures.Add(first);
                }

                board.Stop();
                startedStream = false;
                try { session.Dispose(); } catch (Exception) { }
                session = null; tap1 = null; tap2 = null;
                }

                double maxFs = 0.0;
                foreach (double r in usedRates) if (r > maxFs) maxFs = r;
                var result = RfVnaMeasurement.Assembly(captures, referenceResistorOhms, null,
                    portImpedanceOhms, Frequencies(plan));
                return new VnaBoardRunResult
                {
                    Measurement = result,
                    Plan = plan,
                    ActualSampleRateHz = maxFs,
                    WasCalibrated = cal.IsCalibrated,
                    CapturesTaken = taken,
                    Notes = string.Format(CultureInfo.InvariantCulture,
                        "{0} reflection point(s) from {1} capture(s) at {2} S/s; {3}",
                        captures.Count, taken, RatesText(usedRates),
                        result.Coverage)
                };
            }
            finally
            {
                if (startedStream) { try { board.Stop(); } catch (Exception) { } }
                if (session != null) { try { session.Dispose(); } catch (Exception) { } }
                if (startedDac) { try { board.SetDacStop(0); } catch (Exception) { } }
                try { board.IndependentAdcTimers = prevIndependent; } catch (Exception) { }
            }
        }

        /// <summary>
        /// Capture the INSERTION path: the DAC drives the DUT input, CH1 reads the
        /// drive and CH2 reads the DUT output. The engine returns S21_raw = CH2/CH1,
        /// which is the insertion transfer; an isolation+thru calibration turns it
        /// into a corrected S21.
        ///
        /// WHAT THIS PATH CAN AND CANNOT SAY. It gives |S21| and its phase exactly
        /// as measured, which is a real transmission measurement. It does NOT give
        /// S11 or S22 — those need a coupler — and it does not give the DUT's
        /// match, so a 2-port Touchstone written from this run will have S11 = 0
        /// only if the caller writes it as zero. This method therefore returns the
        /// S21 points alone and the caller is responsible for stating in the file
        /// that S11/S22 were not measured.
        /// </summary>
        public static VnaBoardRunResult RunTransmissionSweep(
            VnaSweepPlan plan,
            double portImpedanceOhms,
            double amplitudePeakVolts,
            Action<int, int, double> onProgress)
        {
            if (plan == null) throw new ArgumentNullException("plan");
            if (!(amplitudePeakVolts >= 0.05 && amplitudePeakVolts <= 1.50))
                amplitudePeakVolts = 0.80;

            EnfDevice board = ResolveBoard();
            if (board.State == DeviceState.Streaming)
                throw new InvalidOperationException(
                    "The ADC stream is in use. Pause the oscilloscope (or any other stream) first: "
                    + "the sweep needs both channels locked to one trigger.");

            CalTable cal = BoardSession.ActiveCalibration;
            double vref = cal.EffectiveVrefVolts > 0.5 ? cal.EffectiveVrefVolts : 3.3;
            bool prevIndependent = board.IndependentAdcTimers;
            PlanarLiveSession session = null;
            PlanarChannelStreamSource tap1 = null, tap2 = null;
            bool startedStream = false, startedDac = false;
            var captures = new List<VnaRawCapture>();
            int taken = 0;

            try
            {
                board.IndependentAdcTimers = false;
                // RF-05: group measurable points by their planned rate; one
                // stream configuration per group (see RunReflectionSweep).
                List<KeyValuePair<double, List<VnaSweepPoint>>> rateGroups =
                    GroupMeasurableByRate(plan);
                if (rateGroups.Count == 0)
                    throw new InvalidOperationException("No planned point is measurable on this device: " + plan.Summary);

                var usedRates = new List<double>();
                int done = 0;
                foreach (KeyValuePair<double, List<VnaSweepPoint>> group in rateGroups)
                {
                    double runRate = group.Key;
                    var req = new AcquisitionRequest
                    {
                        SampleRateHz = runRate,
                        ResolutionBits = 16,
                        SampleTimeCyclesX10 = 85
                    };
                    req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                    req.Channels.Add(new ChannelRequest { ChannelId = "CH2" });
                    board.Configure(req, EnfProtocol.TmRaw, 1);
                    double actualFs = board.EffectiveSampleRateHz > 0.0 ? board.EffectiveSampleRateHz : runRate;
                    if (!usedRates.Contains(actualFs)) usedRates.Add(actualFs);

                    session = new PlanarLiveSession(board, SampleCodeFormat.Int16, new int[] { 0, 1 },
                        262144L, null, new string[] { "CH1", "CH2" }, true);
                    tap1 = new PlanarChannelStreamSource(session, board, 0, "CH1", actualFs);
                    tap2 = new PlanarChannelStreamSource(session, board, 1, "CH2", actualFs);
                    board.Start();
                    startedStream = true;

                var scratch = new double[16384];
                foreach (VnaSweepPoint pt in group.Value)
                {
                    done++;
                    if (onProgress != null) onProgress(done, plan.Points.Count, pt.FreqHz);

                    double cyclesHere = pt.SamplesPerCapture * pt.FreqHz / actualFs;
                    if (cyclesHere < 2.0)
                    {
                        plan.Refusals.Add(FormatHz(pt.FreqHz) + ": only "
                            + cyclesHere.ToString("F2", CultureInfo.InvariantCulture)
                            + " cycles fit in the record at " + FormatHz(actualFs) + " S/s");
                        continue;
                    }

                    int tablePoints = ChooseTableLength(240e6, pt.FreqHz);
                    DacClock.DacClockPlan dacPlan = DacClock.Solve(240e6, pt.FreqHz, tablePoints, 1);
                    if (dacPlan.Path == "refused")
                    {
                        tablePoints = 32;
                        dacPlan = DacClock.Solve(240e6, pt.FreqHz, tablePoints, 1);
                    }
                    if (dacPlan.Path == "refused")
                    {
                        plan.Refusals.Add(FormatHz(pt.FreqHz) + ": the DAC clock cannot synthesise this frequency");
                        continue;
                    }
                    double fActual = dacPlan.Fout > 0.0 ? dacPlan.Fout : pt.FreqHz;

                    var targetV = new double[tablePoints];
                    for (int k = 0; k < tablePoints; k++)
                        targetV[k] = 1.65 + amplitudePeakVolts * Math.Sin(2.0 * Math.PI * k / tablePoints);
                    double[] comp = cal.CompensateDacTable(0, targetV);
                    var codes = new ushort[tablePoints];
                    for (int k = 0; k < tablePoints; k++)
                    {
                        double norm = comp[k] / vref;
                        if (norm < 0.0) norm = 0.0; else if (norm > 1.0) norm = 1.0;
                        codes[k] = (ushort)Math.Round(norm * 4095.0);
                    }
                    board.SetDacWaveform(0, codes, dacPlan.Psc, dacPlan.Arr, pt.FreqHz);
                    startedDac = true;

                    int settleMs = Math.Max(18, (int)Math.Ceiling(5000.0 / Math.Max(10.0, fActual)));
                    if (settleMs > 220) settleMs = 220;
                    Thread.Sleep(settleMs);
                    Flush(tap1, tap2, scratch);

                    var repeats = new List<VnaRawCapture>(pt.Averages);
                    for (int a = 0; a < pt.Averages; a++)
                    {
                        int got = WaitFor(tap1, tap2, pt.SamplesPerCapture, actualFs);
                        if (got < 64)
                        {
                            plan.Refusals.Add(FormatHz(pt.FreqHz) + ": timed out waiting for synchronous samples");
                            break;
                        }
                        double[] ch1 = tap1.Generate(got);
                        double[] ch2 = tap2.Generate(got);
                        cal.ApplyAdcInPlace("CH1", ch1, vref);
                        cal.ApplyAdcInPlace("CH2", ch2, vref);
                        repeats.Add(new VnaRawCapture { FreqHz = fActual, SampleRateHz = actualFs, ChannelA = ch1, ChannelB = ch2 });
                        taken++;
                    }
                    if (repeats.Count == 0) continue;
                    VnaRawCapture first = repeats[0];
                    if (repeats.Count > 1) first.Repeats = repeats.GetRange(1, repeats.Count - 1);
                    captures.Add(first);
                }

                board.Stop();
                startedStream = false;
                try { session.Dispose(); } catch (Exception) { }
                session = null; tap1 = null; tap2 = null;
                }

                double maxFs = 0.0;
                foreach (double r in usedRates) if (r > maxFs) maxFs = r;
                var result = RfVnaMeasurement.Assembly(null, 0.0, captures, portImpedanceOhms, Frequencies(plan));
                return new VnaBoardRunResult
                {
                    Measurement = result,
                    Plan = plan,
                    ActualSampleRateHz = maxFs,
                    WasCalibrated = cal.IsCalibrated,
                    CapturesTaken = taken,
                    Notes = string.Format(CultureInfo.InvariantCulture,
                        "{0} transmission point(s) from {1} capture(s) at {2} S/s. S21 is measured; "
                        + "S11 and S22 are NOT measurable on this path (no coupler), so a 2-port file "
                        + "written from this run carries no port match.",
                        captures.Count, taken, RatesText(usedRates))
                };
            }
            finally
            {
                if (startedStream) { try { board.Stop(); } catch (Exception) { } }
                if (session != null) { try { session.Dispose(); } catch (Exception) { } }
                if (startedDac) { try { board.SetDacStop(0); } catch (Exception) { } }
                try { board.IndependentAdcTimers = prevIndependent; } catch (Exception) { }
            }
        }

        private static int ChooseTableLength(double timclkHz, double freqHz)
        {
            // Aim for ~64 points per cycle at the DAC clock, clipped to the board's
            // 16..4096 table range; a short table at a high frequency is better
            // than no table at all, and DacClock reports what it actually achieved.
            double ideal = timclkHz / Math.Max(1.0, freqHz);
            int n = (int)Math.Round(Math.Max(16.0, Math.Min(512.0, ideal)));
            return n;
        }

        private static int WaitFor(PlanarChannelStreamSource tap1, PlanarChannelStreamSource tap2, int samples, double fs)
        {
            var sw = Stopwatch.StartNew();
            int budgetMs = Math.Max(250, (int)Math.Ceiling(1000.0 * samples / Math.Max(1.0, fs)) + 250);
            while ((tap1.BufferedCount < samples || tap2.BufferedCount < samples) && sw.ElapsedMilliseconds < budgetMs)
                Thread.Sleep(4);
            return Math.Min(samples, Math.Min(tap1.BufferedCount, tap2.BufferedCount));
        }

        private static void Flush(PlanarChannelStreamSource tap1, PlanarChannelStreamSource tap2, double[] scratch)
        {
            int flush = Math.Min(tap1.BufferedCount, tap2.BufferedCount);
            while (flush > 0)
            {
                int chunk = Math.Min(scratch.Length, flush);
                tap1.GenerateInto(scratch, chunk);
                tap2.GenerateInto(scratch, chunk);
                flush -= chunk;
            }
        }

        /// <summary>Group the measurable points of a plan by their planned
        /// sample rate (ascending). The VNA runner configures the stream once
        /// per group; points that need a higher rate never ride the first
        /// point's rate (they alias), and points that need a lower one keep
        /// their planned rate and its coherence.</summary>
        private static List<KeyValuePair<double, List<VnaSweepPoint>>> GroupMeasurableByRate(VnaSweepPlan plan)
        {
            var groups = new List<KeyValuePair<double, List<VnaSweepPoint>>>();
            for (int i = 0; i < plan.Points.Count; i++)
            {
                VnaSweepPoint p = plan.Points[i];
                if (!p.IsMeasurable) continue;          // already recorded in plan.Refusals
                double rate = p.SampleRateHz;
                int found = -1;
                for (int g = 0; g < groups.Count; g++)
                    if (groups[g].Key == rate) { found = g; break; }
                if (found < 0)
                {
                    groups.Add(new KeyValuePair<double, List<VnaSweepPoint>>(rate, new List<VnaSweepPoint> { p }));
                }
                else
                {
                    groups[found].Value.Add(p);
                }
            }
            groups.Sort(delegate(KeyValuePair<double, List<VnaSweepPoint>> a,
                                 KeyValuePair<double, List<VnaSweepPoint>> b)
            { return a.Key.CompareTo(b.Key); });
            return groups;
        }

        private static string RatesText(List<double> rates)
        {
            if (rates == null || rates.Count == 0) return "unknown";
            var parts = new List<string>(rates.Count);
            for (int i = 0; i < rates.Count; i++)
                parts.Add(rates[i].ToString("G6", CultureInfo.InvariantCulture));
            return string.Join(", ", parts);
        }

        private static double[] Frequencies(VnaSweepPlan plan)
        {
            var list = new List<double>();
            for (int i = 0; i < plan.Points.Count; i++)
                if (plan.Points[i].IsMeasurable) list.Add(plan.Points[i].FreqHz);
            return list.ToArray();
        }

        private static EnfDevice ResolveBoard()
        {
            EnfBoardSettings link = null;
            Application app = Application.Current;
            if (app != null)
            {
                app.Dispatcher.Invoke(new Action(delegate
                {
                    var typed = app as App;
                    link = (typed != null && typed.Config != null) ? typed.Config.EnfBoard : new EnfBoardSettings();
                }));
            }
            if (link == null) link = new EnfBoardSettings();
            EnfDevice board = BoardSession.Device ?? BoardSession.EnsureOpen(link);
            if (board == null || board.State == DeviceState.Disconnected)
                throw new InvalidOperationException(
                    "The board is not connected. Connect it, or use the offline path with a saved capture.");
            return board;
        }

        private static string FormatHz(double hz)
        {
            return hz.ToString("G6", CultureInfo.InvariantCulture);
        }
    }
}
