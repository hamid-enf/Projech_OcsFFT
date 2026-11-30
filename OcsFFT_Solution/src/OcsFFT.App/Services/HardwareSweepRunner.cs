// R185: Calibrated synchronous STM32H743 hardware frequency-sweep runner
// shared by FraAnalyzerWindow (Bode Gain/Phase) and ImpedanceAnalyzerWindow
// (LCR |Z|/Phase/Series R-X via reference resistor R_ref).
//
// Hardware topology:
//   PA4 (DAC1_OUT1, calibrated) ─┬──► PF7 (CH1: Stimulus V_in)
//                                └──► [ DUT or R_ref ──┬──► PA6 (CH2: V_out) ]
//                                                      └──► [ DUT ──► GND ]
//
// Both ADCs (ADC3 + ADC2) are locked onto Shared TIM6_TRGO (0.0 ns sample-0
// inter-channel skew) during the sweep so high-frequency phase is never biased
// by sequential HAL_TIM_Base_Start delays.

using System;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Calibration;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Transport;

namespace Enf.OcsFFT.App.Services
{
    public sealed class HardwareSweepCapture
    {
        public double ActualSampleRateHz;
        public FraStep[] Steps;
        public bool WasCalibrated;
        public double EffectiveVrefVolts;
    }

    public static class HardwareSweepRunner
    {
        public static HardwareSweepCapture RunCalibratedSweep(
            double[] targetFreqsHz,
            double requestedFsHz,
            double amplitudePeakVolts,
            Action<int, int, double> onProgress)
        {
            if (targetFreqsHz == null || targetFreqsHz.Length == 0)
            {
                throw new ArgumentException("Sweep requires at least one frequency point.");
            }
            if (!(amplitudePeakVolts >= 0.05 && amplitudePeakVolts <= 1.50))
            {
                amplitudePeakVolts = 0.80;
            }

            EnfBoardSettings link = null;
            Application app = Application.Current;
            if (app != null)
            {
                app.Dispatcher.Invoke(new Action(delegate
                {
                    var typedApp = app as App;
                    link = (typedApp != null && typedApp.Config != null)
                        ? typedApp.Config.EnfBoard
                        : new EnfBoardSettings();
                }));
            }
            if (link == null) link = new EnfBoardSettings();

            EnfDevice board = BoardSession.Device ?? BoardSession.EnsureOpen(link);
            if (board == null || board.State == DeviceState.Disconnected)
            {
                throw new InvalidOperationException("STM32H743 board is not connected — check USB link or select a simulated DUT.");
            }
            if (board.State == DeviceState.Streaming)
            {
                throw new InvalidOperationException("Board ADC stream is currently in use (e.g. Oscilloscope Run). Pause Oscilloscope first so the sweep can lock CH1 + CH2.");
            }

            CalTable cal = BoardSession.ActiveCalibration;
            double vref = cal.EffectiveVrefVolts > 0.5 ? cal.EffectiveVrefVolts : 3.3;
            bool prevIndep = board.IndependentAdcTimers;

            PlanarLiveSession planarSession = null;
            PlanarChannelStreamSource tap1 = null;
            PlanarChannelStreamSource tap2 = null;
            bool startedStream = false;
            bool startedDac = false;

            try
            {
                // Enforce Shared TIM6_TRGO (0.0 ns inter-ADC phase alignment) for the sweep!
                board.IndependentAdcTimers = false;

                var req = new AcquisitionRequest
                {
                    SampleRateHz = requestedFsHz,
                    ResolutionBits = 16,
                    SampleTimeCyclesX10 = 85
                };
                req.Channels.Add(new ChannelRequest { ChannelId = "CH1" });
                req.Channels.Add(new ChannelRequest { ChannelId = "CH2" });

                board.Configure(req, EnfProtocol.TmRaw, 1);
                double actualFs = board.EffectiveSampleRateHz > 0.0 ? board.EffectiveSampleRateHz : requestedFsHz;

                planarSession = new PlanarLiveSession(
                    board,
                    SampleCodeFormat.Int16,
                    new int[] { 0, 1 },
                    262144L,
                    null,
                    new string[] { "CH1", "CH2" },
                    true);
                tap1 = new PlanarChannelStreamSource(planarSession, board, 0, "CH1", actualFs);
                tap2 = new PlanarChannelStreamSource(planarSession, board, 1, "CH2", actualFs);
                board.Start();
                startedStream = true;

                var steps = new FraStep[targetFreqsHz.Length];
                var drainScratch = new double[16384];

                for (int i = 0; i < targetFreqsHz.Length; i++)
                {
                    double fReq = targetFreqsHz[i];
                    if (onProgress != null) onProgress(i + 1, targetFreqsHz.Length, fReq);

                    int nPts = fReq <= 5000.0 ? 128 : (fReq <= 50000.0 ? 64 : (fReq <= 500000.0 ? 32 : 16));
                    DacClock.DacClockPlan plan = DacClock.Solve(240000000.0, fReq, nPts, 1);
                    if (plan.Path == "refused")
                    {
                        nPts = 32;
                        plan = DacClock.Solve(240000000.0, fReq, nPts, 1);
                    }
                    double fActual = plan.Fout > 0.0 ? plan.Fout : fReq;

                    var targetV = new double[nPts];
                    for (int k = 0; k < nPts; k++)
                    {
                        targetV[k] = 1.65 + amplitudePeakVolts * Math.Sin(2.0 * Math.PI * k / nPts);
                    }
                    double[] compV = cal.CompensateDacTable(0, targetV);
                    var codes = new ushort[nPts];
                    for (int k = 0; k < nPts; k++)
                    {
                        double norm = compV[k] / vref;
                        if (norm < 0.0) norm = 0.0;
                        else if (norm > 1.0) norm = 1.0;
                        codes[k] = (ushort)Math.Round(norm * 4095.0);
                    }
                    board.SetDacWaveform(0, codes, plan.Psc, plan.Arr, fReq);
                    startedDac = true;

                    // Allow DAC + analog network to settle (at least 5 cycles and >= 18 ms)
                    int settleMs = Math.Max(18, (int)Math.Ceiling(5000.0 / Math.Max(10.0, fActual)));
                    if (settleMs > 220) settleMs = 220;
                    Thread.Sleep(settleMs);

                    // Synchronously flush pre-settle samples from both taps in lockstep!
                    int b1 = tap1.BufferedCount;
                    int b2 = tap2.BufferedCount;
                    int flush = Math.Min(b1, b2);
                    int remFlush = flush;
                    while (remFlush > 0)
                    {
                        int chunk = Math.Min(drainScratch.Length, remFlush);
                        tap1.GenerateInto(drainScratch, chunk);
                        tap2.GenerateInto(drainScratch, chunk);
                        remFlush -= chunk;
                    }

                    // Measure at least 8 full cycles and >= 1024 samples (power-of-two friendly for FFT FromVI too!)
                    int minSamples = Math.Max(1024, (int)Math.Ceiling(8.0 * actualFs / Math.Max(1.0, fActual)));
                    if (minSamples > 32768) minSamples = 32768;

                    Stopwatch sw = Stopwatch.StartNew();
                    int waitBudgetMs = Math.Max(250, (int)Math.Ceiling(1000.0 * minSamples / actualFs) + 250);
                    while ((tap1.BufferedCount < minSamples || tap2.BufferedCount < minSamples)
                           && sw.ElapsedMilliseconds < waitBudgetMs)
                    {
                        Thread.Sleep(4);
                    }
                    int got = Math.Min(minSamples, Math.Min(tap1.BufferedCount, tap2.BufferedCount));
                    if (got < 64)
                    {
                        throw new InvalidOperationException("Hardware sweep timed out waiting for synchronous CH1/CH2 samples at "
                            + fActual.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " Hz.");
                    }

                    double[] ch1 = tap1.Generate(got);
                    double[] ch2 = tap2.Generate(got);
                    cal.ApplyAdcInPlace("CH1", ch1, 3.3);
                    cal.ApplyAdcInPlace("CH2", ch2, 3.3);

                    steps[i] = new FraStep
                    {
                        FreqHz = fActual,
                        Stimulus = ch1,
                        Response = ch2
                    };
                }

                return new HardwareSweepCapture
                {
                    ActualSampleRateHz = actualFs,
                    Steps = steps,
                    WasCalibrated = cal.IsCalibrated,
                    EffectiveVrefVolts = vref
                };
            }
            finally
            {
                if (startedStream) { try { board.Stop(); } catch (Exception) { } }
                if (planarSession != null) { try { planarSession.Dispose(); } catch (Exception) { } }
                if (startedDac) { try { board.SetDacStop(0); } catch (Exception) { } }
                try { board.IndependentAdcTimers = prevIndep; } catch (Exception) { }
            }
        }
    }
}
