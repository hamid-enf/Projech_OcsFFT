// =====================================================================
// ENF OcsFFT — Core / Signals / CircuitLabEngine.cs
// ---------------------------------------------------------------------
// DSP Lab Phase 1: Comprehensive analog circuit simulation & hardware-in-
// the-loop measurement analysis for RC, RL, Series RLC, and Parallel RLC.
//   * Exact ZOH state-space matrix exponential simulation (step, square
//     charge/discharge, impulse, or arbitrary stimulus)
//   * Analytical parameters (tau, fc / f0, omega0, zeta, Q, bandwidth,
//     damping regime, recommended stimulus frequency for DAC/scope)
//   * Exact Bode frequency response (magnitude dB + phase deg)
//   * Experimental step/charge-discharge analyzer for live Oscilloscope
//     captures (auto rising-edge alignment, measured tau at 63.2%,
//     rise time 10-90%, overshoot, settling time, log-decrement zeta,
//     and theory-vs-measured RMSE / correlation)
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Signals
{
    public enum CircuitTopology
    {
        RcSeries = 0,
        RlSeries = 1,
        RlcSeries = 2,
        RlcParallel = 3
    }

    public enum CircuitOutputNode
    {
        Primary = 0,   // RC: Vc | RL: Vr | Series RLC: Vc | Parallel RLC: V_tank
        Resistor = 1,  // RC: Vr | RL: Vr | Series RLC: Vr | Parallel RLC: V_Rseries
        Inductor = 2   // RC: (unused->Vc) | RL: Vl | Series RLC: Vl | Parallel RLC: V_tank
    }

    public enum CircuitStimulusMode
    {
        SquareChargeDischarge = 0,
        Step = 1,
        Impulse = 2,
        Chirp = 3
    }

    public sealed class CircuitSpec
    {
        public CircuitTopology Topology;
        public CircuitOutputNode OutputNode;
        public double ROhms;
        public double LHenries;
        public double CFarads;
        public double TauSeconds;
        public double CutoffOrResonanceHz;
        public double Omega0RadPerSec;
        public double Zeta;
        public double QualityFactor;
        public double BandwidthHz;
        public string DampingRegime;
        public double RecommendedSquareHz;
        public double RecommendedSampleRateHz;
    }

    public sealed class CircuitBodeResult
    {
        public double[] FrequenciesHz = new double[0];
        public double[] MagnitudeDb = new double[0];
        public double[] PhaseDeg = new double[0];
    }

    public sealed class CircuitSimulationResult
    {
        public CircuitSpec Spec;
        public double SampleRateHz;
        public double[] TimeSeconds = new double[0];
        public double[] InputVolts = new double[0];
        public double[] OutputVolts = new double[0];
        public SystemMetrics StepMetrics;
    }

    public sealed class CircuitMeasuredComparison
    {
        public bool Valid;
        public string StatusMessage = "";
        public double[] AlignedTimeSeconds = new double[0];
        public double[] MeasuredVolts = new double[0];
        public double[] TheoryVolts = new double[0];
        public double[] ErrorVolts = new double[0];
        public double MeasuredLowVolts;
        public double MeasuredHighVolts;
        public double MeasuredTauSeconds = double.NaN;
        public double TheoryTauSeconds = double.NaN;
        public double TauErrorPct = double.NaN;
        public double MeasuredRiseTimeSeconds = double.NaN;
        public double MeasuredOvershootPct = double.NaN;
        public double MeasuredSettlingSeconds = double.NaN;
        public double MeasuredZeta = double.NaN;
        public double RmseVolts = double.NaN;
        public double Correlation = double.NaN;
        public int EdgeSampleIndex;
    }

    public static class CircuitLabEngine
    {
        public static CircuitSpec Describe(
            CircuitTopology topology,
            CircuitOutputNode outputNode,
            double rOhms,
            double lHenries,
            double cFarads)
        {
            if (!(rOhms > 0.0) || double.IsNaN(rOhms) || double.IsInfinity(rOhms))
                throw new ArgumentOutOfRangeException("rOhms", "R must be positive.");

            double tau = 0.0;
            double f0 = 0.0;
            double w0 = 0.0;
            double zeta = 1.0;
            double q = 0.5;
            double bw = 0.0;
            string regime = "First-order";

            switch (topology)
            {
                case CircuitTopology.RcSeries:
                    if (!(cFarads > 0.0) || double.IsNaN(cFarads) || double.IsInfinity(cFarads))
                        throw new ArgumentOutOfRangeException("cFarads", "C must be positive.");
                    tau = rOhms * cFarads;
                    w0 = 1.0 / tau;
                    f0 = w0 / (2.0 * Math.PI);
                    bw = f0;
                    regime = "First-order RC (tau = RC)";
                    break;

                case CircuitTopology.RlSeries:
                    if (!(lHenries > 0.0) || double.IsNaN(lHenries) || double.IsInfinity(lHenries))
                        throw new ArgumentOutOfRangeException("lHenries", "L must be positive.");
                    tau = lHenries / rOhms;
                    w0 = 1.0 / tau;
                    f0 = w0 / (2.0 * Math.PI);
                    bw = f0;
                    regime = "First-order RL (tau = L/R)";
                    break;

                case CircuitTopology.RlcSeries:
                    if (!(lHenries > 0.0) || double.IsNaN(lHenries) || double.IsInfinity(lHenries))
                        throw new ArgumentOutOfRangeException("lHenries", "L must be positive.");
                    if (!(cFarads > 0.0) || double.IsNaN(cFarads) || double.IsInfinity(cFarads))
                        throw new ArgumentOutOfRangeException("cFarads", "C must be positive.");
                    w0 = 1.0 / Math.Sqrt(lHenries * cFarads);
                    f0 = w0 / (2.0 * Math.PI);
                    zeta = 0.5 * rOhms * Math.Sqrt(cFarads / lHenries);
                    q = zeta > 1e-12 ? (0.5 / zeta) : double.PositiveInfinity;
                    bw = q > 1e-12 && !double.IsInfinity(q) ? (f0 / q) : 0.0;
                    tau = (zeta > 1e-9) ? (1.0 / (zeta * w0)) : (2.0 * lHenries / rOhms);
                    regime = ClassifyDamping(zeta);
                    break;

                case CircuitTopology.RlcParallel:
                    if (!(lHenries > 0.0) || double.IsNaN(lHenries) || double.IsInfinity(lHenries))
                        throw new ArgumentOutOfRangeException("lHenries", "L must be positive.");
                    if (!(cFarads > 0.0) || double.IsNaN(cFarads) || double.IsInfinity(cFarads))
                        throw new ArgumentOutOfRangeException("cFarads", "C must be positive.");
                    w0 = 1.0 / Math.Sqrt(lHenries * cFarads);
                    f0 = w0 / (2.0 * Math.PI);
                    q = rOhms * Math.Sqrt(cFarads / lHenries);
                    zeta = q > 1e-12 ? (0.5 / q) : 1e6;
                    bw = f0 / Math.Max(q, 1e-12);
                    tau = 2.0 * rOhms * cFarads;
                    regime = ClassifyDamping(zeta);
                    break;
            }

            // Pick a square-wave frequency whose half-period spans ~6*tau so full charge & discharge settle cleanly
            double settleHalfPeriod = (topology == CircuitTopology.RcSeries || topology == CircuitTopology.RlSeries)
                ? (6.0 * tau)
                : Math.Max(5.0 / Math.Max(zeta * w0, 1e-3), 6.0 / Math.Max(f0, 1.0));
            double recSquareHz = 1.0 / Math.Max(2.0 * settleHalfPeriod, 1e-6);
            recSquareHz = Math.Max(1.0, Math.Min(50000.0, recSquareHz));

            double recFs = Math.Max(48000.0, Math.Min(1000000.0, Math.Max(recSquareHz * 200.0, f0 * 40.0)));

            return new CircuitSpec
            {
                Topology = topology,
                OutputNode = outputNode,
                ROhms = rOhms,
                LHenries = lHenries,
                CFarads = cFarads,
                TauSeconds = tau,
                CutoffOrResonanceHz = f0,
                Omega0RadPerSec = w0,
                Zeta = zeta,
                QualityFactor = q,
                BandwidthHz = bw,
                DampingRegime = regime,
                RecommendedSquareHz = recSquareHz,
                RecommendedSampleRateHz = recFs
            };
        }

        private static string ClassifyDamping(double zeta)
        {
            if (zeta < 0.98) return "Underdamped (zeta = " + zeta.ToString("F3", CultureInfo.InvariantCulture) + ")";
            if (zeta <= 1.02) return "Critically Damped (zeta ~ 1.0)";
            return "Overdamped (zeta = " + zeta.ToString("F3", CultureInfo.InvariantCulture) + ")";
        }

        public static double[] BuildStimulus(
            CircuitStimulusMode mode,
            double sampleRateHz,
            int nSamples,
            double amplitudeVolts,
            double dcOffsetVolts,
            double squareHz,
            CircuitSpec spec)
        {
            if (!(sampleRateHz > 0.0)) throw new ArgumentOutOfRangeException("sampleRateHz");
            if (nSamples < 8) throw new ArgumentOutOfRangeException("nSamples");

            var u = new double[nSamples];
            double dt = 1.0 / sampleRateHz;

            switch (mode)
            {
                case CircuitStimulusMode.Step:
                {
                    int stepStart = Math.Max(2, nSamples / 20);
                    for (int i = 0; i < nSamples; i++)
                        u[i] = dcOffsetVolts + (i >= stepStart ? amplitudeVolts : 0.0);
                    break;
                }

                case CircuitStimulusMode.SquareChargeDischarge:
                {
                    double f = squareHz > 0.0 ? squareHz : (spec != null ? spec.RecommendedSquareHz : 100.0);
                    for (int i = 0; i < nSamples; i++)
                    {
                        double phase = (i * dt * f) % 1.0;
                        u[i] = dcOffsetVolts + (phase < 0.5 ? amplitudeVolts : 0.0);
                    }
                    break;
                }

                case CircuitStimulusMode.Impulse:
                {
                    int pulseIdx = Math.Max(2, nSamples / 20);
                    int pulseWidth = Math.Max(1, nSamples / 200);
                    for (int i = 0; i < nSamples; i++)
                        u[i] = dcOffsetVolts + (i >= pulseIdx && i < pulseIdx + pulseWidth ? amplitudeVolts : 0.0);
                    break;
                }

                case CircuitStimulusMode.Chirp:
                {
                    double fCenter = spec != null && spec.CutoffOrResonanceHz > 0.0 ? spec.CutoffOrResonanceHz : 1000.0;
                    double f0 = Math.Max(5.0, fCenter * 0.05);
                    double f1 = Math.Min(sampleRateHz * 0.42, Math.Max(f0 * 4.0, fCenter * 10.0));
                    double totalT = nSamples * dt;
                    double k = Math.Log(f1 / f0) / Math.Max(totalT, 1e-9);
                    for (int i = 0; i < nSamples; i++)
                    {
                        double t = i * dt;
                        double phase = 2.0 * Math.PI * f0 * (Math.Exp(k * t) - 1.0) / k;
                        u[i] = dcOffsetVolts + 0.5 * amplitudeVolts * (1.0 + Math.Sin(phase));
                    }
                    break;
                }
            }
            return u;
        }

        public static CircuitSimulationResult Simulate(
            CircuitTopology topology,
            CircuitOutputNode outputNode,
            double rOhms,
            double lHenries,
            double cFarads,
            double[] inputVolts,
            double sampleRateHz)
        {
            if (inputVolts == null || inputVolts.Length < 4)
                throw new ArgumentException("Input waveform must have at least 4 samples.", "inputVolts");
            if (!(sampleRateHz > 0.0)) throw new ArgumentOutOfRangeException("sampleRateHz");

            CircuitSpec spec = Describe(topology, outputNode, rOhms, lHenries, cFarads);
            double dt = 1.0 / sampleRateHz;
            int n = inputVolts.Length;
            var t = new double[n];
            for (int i = 0; i < n; i++) t[i] = i * dt;

            double[] y = SimulateRaw(spec, inputVolts, dt);
            SystemMetrics metrics = MeasureWaveStep(y, dt, inputVolts);

            return new CircuitSimulationResult
            {
                Spec = spec,
                SampleRateHz = sampleRateHz,
                TimeSeconds = t,
                InputVolts = (double[])inputVolts.Clone(),
                OutputVolts = y,
                StepMetrics = metrics
            };
        }

        public static double[] SimulateRaw(CircuitSpec spec, double[] u, double dt)
        {
            int n = u.Length;
            var y = new double[n];

            switch (spec.Topology)
            {
                case CircuitTopology.RcSeries:
                {
                    // Exact ZOH for Vc' = (u - Vc)/(RC)
                    double a = Math.Exp(-dt / spec.TauSeconds);
                    double b = 1.0 - a;
                    double vc = 0.0;
                    for (int k = 0; k < n; k++)
                    {
                        double uk = u[k];
                        y[k] = (spec.OutputNode == CircuitOutputNode.Resistor) ? (uk - vc) : vc;
                        vc = a * vc + b * uk;
                    }
                    break;
                }

                case CircuitTopology.RlSeries:
                {
                    // Exact ZOH for I' = (u - R*I)/L => Vr = R*I, Vl = u - Vr
                    double a = Math.Exp(-dt / spec.TauSeconds);
                    double b = 1.0 - a;
                    double vr = 0.0;
                    for (int k = 0; k < n; k++)
                    {
                        double uk = u[k];
                        y[k] = (spec.OutputNode == CircuitOutputNode.Inductor) ? (uk - vr) : vr;
                        vr = a * vr + b * uk;
                    }
                    break;
                }

                case CircuitTopology.RlcSeries:
                {
                    // x = [Vc, I_L], x' = [[0, 1/C], [-1/L, -R/L]] x + [0, 1/L] u
                    var m = new double[3, 3];
                    m[0, 1] = dt / spec.CFarads;
                    m[1, 0] = -dt / spec.LHenries;
                    m[1, 1] = -(spec.ROhms / spec.LHenries) * dt;
                    m[1, 2] = dt / spec.LHenries;
                    double[,] phi = MatrixExp3x3(m);
                    double vc = 0.0, il = 0.0;
                    for (int k = 0; k < n; k++)
                    {
                        double uk = u[k];
                        double vr = spec.ROhms * il;
                        if (spec.OutputNode == CircuitOutputNode.Resistor) y[k] = vr;
                        else if (spec.OutputNode == CircuitOutputNode.Inductor) y[k] = uk - vc - vr;
                        else y[k] = vc;

                        double nvc = phi[0, 0] * vc + phi[0, 1] * il + phi[0, 2] * uk;
                        double nil = phi[1, 0] * vc + phi[1, 1] * il + phi[1, 2] * uk;
                        vc = nvc;
                        il = nil;
                    }
                    break;
                }

                case CircuitTopology.RlcParallel:
                {
                    // Source u drives series R into parallel L||C tank:
                    // x = [V_tank, I_L], V_tank' = (u - V_tank)/(R*C) - I_L/C, I_L' = V_tank/L
                    var m = new double[3, 3];
                    m[0, 0] = -dt / (spec.ROhms * spec.CFarads);
                    m[0, 1] = -dt / spec.CFarads;
                    m[0, 2] = dt / (spec.ROhms * spec.CFarads);
                    m[1, 0] = dt / spec.LHenries;
                    double[,] phi = MatrixExp3x3(m);
                    double vt = 0.0, il = 0.0;
                    for (int k = 0; k < n; k++)
                    {
                        double uk = u[k];
                        y[k] = (spec.OutputNode == CircuitOutputNode.Resistor) ? (uk - vt) : vt;
                        double nvt = phi[0, 0] * vt + phi[0, 1] * il + phi[0, 2] * uk;
                        double nil = phi[1, 0] * vt + phi[1, 1] * il + phi[1, 2] * uk;
                        vt = nvt;
                        il = nil;
                    }
                    break;
                }
            }
            return y;
        }

        public static CircuitBodeResult ComputeBode(
            CircuitTopology topology,
            CircuitOutputNode outputNode,
            double rOhms,
            double lHenries,
            double cFarads,
            double minHz,
            double maxHz,
            int numPoints = 256)
        {
            CircuitSpec spec = Describe(topology, outputNode, rOhms, lHenries, cFarads);
            if (!(minHz > 0.0) || !(maxHz > minHz))
            {
                double fc = Math.Max(1.0, spec.CutoffOrResonanceHz);
                minHz = Math.Max(0.1, fc / 100.0);
                maxHz = fc * 100.0;
            }
            if (numPoints < 8) numPoints = 8;

            var freqs = new double[numPoints];
            var magDb = new double[numPoints];
            var phaseDeg = new double[numPoints];

            double logMin = Math.Log10(minHz);
            double logMax = Math.Log10(maxHz);
            for (int k = 0; k < numPoints; k++)
            {
                double f = Math.Pow(10.0, logMin + (logMax - logMin) * k / (numPoints - 1));
                freqs[k] = f;
                Complex s = new Complex(0.0, 2.0 * Math.PI * f);
                Complex h = TransferFunction(spec, s);
                double mag = h.Magnitude;
                magDb[k] = mag > 1e-12 ? 20.0 * Math.Log10(mag) : -240.0;
                phaseDeg[k] = Math.Atan2(h.Imaginary, h.Real) * (180.0 / Math.PI);
            }

            return new CircuitBodeResult
            {
                FrequenciesHz = freqs,
                MagnitudeDb = magDb,
                PhaseDeg = phaseDeg
            };
        }

        public static Complex TransferFunction(CircuitSpec spec, Complex s)
        {
            switch (spec.Topology)
            {
                case CircuitTopology.RcSeries:
                {
                    // Polynomial ratio: no 1/(sC) at DC (0/0 or ∞/∞).
                    Complex z = s * spec.ROhms * spec.CFarads;
                    return spec.OutputNode == CircuitOutputNode.Resistor
                        ? z / (Complex.One + z) : Complex.One / (Complex.One + z);
                }
                case CircuitTopology.RlSeries:
                {
                    Complex z = s * spec.LHenries;
                    Complex den = spec.ROhms + z;
                    return spec.OutputNode == CircuitOutputNode.Inductor
                        ? z / den : spec.ROhms / den;
                }
                case CircuitTopology.RlcSeries:
                {
                    Complex z = s * spec.ROhms * spec.CFarads;
                    Complex lc = s * s * spec.LHenries * spec.CFarads;
                    Complex den = Complex.One + z + lc;
                    if (spec.OutputNode == CircuitOutputNode.Resistor) return z / den;
                    if (spec.OutputNode == CircuitOutputNode.Inductor) return lc / den;
                    return Complex.One / den;
                }
                case CircuitTopology.RlcParallel:
                {
                    // Ztank = sL/(1+s²LC), so neither DC nor the ideal
                    // parallel resonance needs a singular admittance.
                    Complex zl = s * spec.LHenries;
                    Complex den = spec.ROhms * (Complex.One + s*s*spec.LHenries*spec.CFarads) + zl;
                    Complex tank = zl / den;
                    return spec.OutputNode == CircuitOutputNode.Resistor
                        ? Complex.One - tank : tank;
                }
            }
            return Complex.One;
        }

        /// <summary>Analyze a real oscilloscope capture against theoretical step/square response.</summary>
        public static CircuitMeasuredComparison AnalyzeMeasuredStepResponse(
            CircuitSpec spec,
            double[] scopeSamples,
            double sampleRateHz,
            double expectedAmplitudeVolts = 0.0)
        {
            if (spec == null) throw new ArgumentNullException("spec");
            if (scopeSamples == null || scopeSamples.Length < 32)
            {
                return new CircuitMeasuredComparison { Valid = false, StatusMessage = "Need >= 32 captured scope samples." };
            }
            if (!(sampleRateHz > 0.0))
            {
                return new CircuitMeasuredComparison { Valid = false, StatusMessage = "Sample rate must be positive." };
            }

            // Determine min/max and detect a rising step transition (crossing 50% swing)
            double minV = double.PositiveInfinity, maxV = double.NegativeInfinity;
            for (int i = 0; i < scopeSamples.Length; i++)
            {
                double v = scopeSamples[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                if (v < minV) minV = v;
                if (v > maxV) maxV = v;
            }
            double swing = maxV - minV;
            if (!(swing > 1e-4))
            {
                return new CircuitMeasuredComparison { Valid = false, StatusMessage = "Scope signal is flat (swing < 0.1 mV); connect circuit & start DAC." };
            }

            double mid = minV + 0.5 * swing;
            int riseMidIdx = -1;
            int minSearch = Math.Max(4, scopeSamples.Length / 20);
            int maxSearch = scopeSamples.Length - Math.Max(16, scopeSamples.Length / 5);
            for (int i = minSearch; i < maxSearch; i++)
            {
                if (scopeSamples[i - 1] < mid && scopeSamples[i] >= mid)
                {
                    riseMidIdx = i;
                    break;
                }
            }

            // Walk backward to locate the 0.5% start of the rising edge
            int edgeStart = riseMidIdx >= 0 ? riseMidIdx : 0;
            if (riseMidIdx > 0)
            {
                double loThresh = minV + 0.005 * swing;
                for (int i = riseMidIdx; i >= 1; i--)
                {
                    edgeStart = i;
                    if (scopeSamples[i] <= loThresh) break;
                }
            }

            // Pre-edge baseline
            int preCount = Math.Min(edgeStart, Math.Max(4, scopeSamples.Length / 25));
            double vLow = minV;
            if (preCount >= 3)
            {
                double sum = 0.0;
                for (int i = edgeStart - preCount; i < edgeStart; i++) sum += scopeSamples[i];
                vLow = sum / preCount;
            }

            // Extract window starting shortly before the rising edge (include 4 pre-samples if available)
            int lead = Math.Min(4, edgeStart);
            int startIdx = edgeStart - lead;
            int segLen = Math.Min(scopeSamples.Length - startIdx, Math.Max(32, (int)Math.Round(Math.Max(spec.TauSeconds * 10.0, 1.0 / Math.Max(spec.CutoffOrResonanceHz, 1.0) * 6.0) * sampleRateHz)));
            if (segLen > scopeSamples.Length - startIdx) segLen = scopeSamples.Length - startIdx;
            if (segLen < 16) segLen = scopeSamples.Length - startIdx;

            // Find next falling edge inside segLen if square wave so we stop before discharge
            int highStop = segLen;
            for (int k = lead + Math.Max(6, segLen / 8); k < segLen; k++)
            {
                if (scopeSamples[startIdx + k] < mid && scopeSamples[startIdx + k - 1] >= mid)
                {
                    highStop = k;
                    break;
                }
            }
            segLen = Math.Max(16, highStop);

            var meas = new double[segLen];
            var time = new double[segLen];
            var uIdeal = new double[segLen];
            double dt = 1.0 / sampleRateHz;

            // Steady high estimate from last 15% of plateau
            int tailStart = Math.Max(lead + 2, (int)(segLen * 0.85));
            double sumHigh = 0.0;
            int highCnt = 0;
            for (int k = tailStart; k < segLen; k++)
            {
                sumHigh += scopeSamples[startIdx + k];
                highCnt++;
            }
            double vHigh = highCnt > 0 ? (sumHigh / highCnt) : maxV;
            double stepAmp = expectedAmplitudeVolts > 1e-4 ? expectedAmplitudeVolts : (vHigh - vLow);
            if (Math.Abs(vHigh - vLow) > 1e-4) stepAmp = vHigh - vLow;

            for (int k = 0; k < segLen; k++)
            {
                time[k] = (k - lead) * dt;
                meas[k] = scopeSamples[startIdx + k];
                uIdeal[k] = k >= lead ? stepAmp : 0.0;
            }

            double[] theoryZero = SimulateRaw(spec, uIdeal, dt);
            var theory = new double[segLen];
            var err = new double[segLen];
            double sumErrSq = 0.0, sumM = 0.0, sumT = 0.0;
            for (int k = 0; k < segLen; k++)
            {
                theory[k] = vLow + theoryZero[k];
                err[k] = meas[k] - theory[k];
                sumErrSq += err[k] * err[k];
                sumM += meas[k];
                sumT += theory[k];
            }

            double mMean = sumM / segLen, tMean = sumT / segLen;
            double cov = 0.0, vm = 0.0, vt = 0.0;
            for (int k = 0; k < segLen; k++)
            {
                double dm = meas[k] - mMean;
                double dth = theory[k] - tMean;
                cov += dm * dth;
                vm += dm * dm;
                vt += dth * dth;
            }
            double corr = (vm > 1e-18 && vt > 1e-18) ? (cov / Math.Sqrt(vm * vt)) : 0.0;
            double rmse = Math.Sqrt(sumErrSq / segLen);

            // Measure tau (63.2% crossing after lead)
            double tauMeas = double.NaN;
            double v632 = vLow + 0.6321205588 * (vHigh - vLow);
            for (int k = lead + 1; k < segLen; k++)
            {
                if (meas[k] >= v632)
                {
                    double dv = meas[k] - meas[k - 1];
                    double frac = Math.Abs(dv) > 1e-12 ? (v632 - meas[k - 1]) / dv : 0.0;
                    tauMeas = ((k - 1 + frac) - lead) * dt;
                    break;
                }
            }

            // Rise time, overshoot, settling on normalized positive plateau
            var normY = new double[segLen - lead];
            for (int k = 0; k < normY.Length; k++) normY[k] = meas[lead + k] - vLow;
            SystemMetrics sm = normY.Length >= 4
                ? LinearSystem2.MeasureStep(normY, dt, vHigh - vLow)
                : new SystemMetrics();

            double tauErr = (!double.IsNaN(tauMeas) && spec.TauSeconds > 1e-12)
                ? Math.Abs(tauMeas - spec.TauSeconds) / spec.TauSeconds * 100.0
                : double.NaN;

            double zetaMeas = double.NaN;
            if (sm.OvershootPct > 0.5 && sm.OvershootPct < 99.0)
            {
                double lnOs = Math.Log(sm.OvershootPct / 100.0);
                zetaMeas = -lnOs / Math.Sqrt(Math.PI * Math.PI + lnOs * lnOs);
            }

            return new CircuitMeasuredComparison
            {
                Valid = true,
                StatusMessage = "Captured live edge aligned @ sample " + edgeStart.ToString(CultureInfo.InvariantCulture)
                    + " (" + segLen.ToString(CultureInfo.InvariantCulture) + " samples).",
                AlignedTimeSeconds = time,
                MeasuredVolts = meas,
                TheoryVolts = theory,
                ErrorVolts = err,
                MeasuredLowVolts = vLow,
                MeasuredHighVolts = vHigh,
                MeasuredTauSeconds = tauMeas,
                TheoryTauSeconds = spec.TauSeconds,
                TauErrorPct = tauErr,
                MeasuredRiseTimeSeconds = sm.RiseTime10To90Seconds,
                MeasuredOvershootPct = sm.OvershootPct,
                MeasuredSettlingSeconds = sm.SettlingTime2PctSeconds,
                MeasuredZeta = zetaMeas,
                RmseVolts = rmse,
                Correlation = corr,
                EdgeSampleIndex = edgeStart
            };
        }

        private static SystemMetrics MeasureWaveStep(double[] y, double dt, double[] u)
        {
            if (y.Length < 8) return new SystemMetrics();
            // Find steady reference from max of u
            double maxU = 0.0;
            int stepIdx = 0;
            for (int i = 0; i < u.Length; i++)
            {
                if (u[i] > maxU) maxU = u[i];
                if (stepIdx == 0 && i > 0 && u[i] > u[0] + 1e-9) stepIdx = i;
            }
            int len = y.Length - stepIdx;
            if (len < 4) return new SystemMetrics();
            var seg = new double[len];
            Array.Copy(y, stepIdx, seg, 0, len);
            return LinearSystem2.MeasureStep(seg, dt, Math.Abs(maxU) > 1e-12 ? maxU : 1.0);
        }

        private static double[,] MatrixExp3x3(double[,] a)
        {
            double norm = 0.0;
            for (int r = 0; r < 3; r++)
            {
                double rowSum = Math.Abs(a[r, 0]) + Math.Abs(a[r, 1]) + Math.Abs(a[r, 2]);
                if (rowSum > norm) norm = rowSum;
            }
            int s = 0;
            while (norm > 0.25 && s < 40) { norm *= 0.5; s++; }
            double invPow = Math.Pow(0.5, s);

            var scaled = new double[3, 3];
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                    scaled[r, c] = a[r, c] * invPow;

            var res = Identity3();
            var term = Identity3();
            for (int k = 1; k <= 12; k++)
            {
                term = Mul3(term, scaled);
                double invK = 1.0 / k;
                for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 3; c++)
                    {
                        term[r, c] *= invK;
                        res[r, c] += term[r, c];
                    }
            }
            for (int i = 0; i < s; i++) res = Mul3(res, res);
            return res;
        }

        private static double[,] Identity3()
        {
            var m = new double[3, 3];
            m[0, 0] = 1.0; m[1, 1] = 1.0; m[2, 2] = 1.0;
            return m;
        }

        private static double[,] Mul3(double[,] a, double[,] b)
        {
            var res = new double[3, 3];
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                    res[r, c] = a[r, 0] * b[0, c] + a[r, 1] * b[1, c] + a[r, 2] * b[2, c];
            return res;
        }

        // ==============================================================
        // DUAL-CHANNEL HIL (Vin + Vout), MEASURED BODE & COMPONENT FIT
        // ==============================================================

        /// <summary>
        /// Two-channel Hardware-in-the-Loop transient comparison: feeds the
        /// actually captured Vin (DAC pin via Scope CH1) directly through the
        /// exact ZOH state-space model and compares against Vout (Scope CH2).
        /// </summary>
        public static CircuitMeasuredComparison AnalyzeDualChannelTransient(
            CircuitSpec spec,
            double[] vinScope,
            double[] voutScope,
            double sampleRateHz)
        {
            if (spec == null) throw new ArgumentNullException("spec");
            int n = Math.Min(vinScope != null ? vinScope.Length : 0, voutScope != null ? voutScope.Length : 0);
            if (n < 32 || !(sampleRateHz > 0.0))
            {
                return new CircuitMeasuredComparison
                {
                    Valid = false,
                    StatusMessage = "Need at least 32 synchronized Vin/Vout scope samples."
                };
            }

            var vin = new double[n];
            var vout = new double[n];
            Array.Copy(vinScope, vin, n);
            Array.Copy(voutScope, vout, n);

            double[] theory = SimulateRaw(spec, vin, 1.0 / sampleRateHz);

            // Find rising edge on Vin to extract step metrics & drop initial state transient (skip first 25% if periodic)
            double vinMin = double.PositiveInfinity, vinMax = double.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                if (vin[i] < vinMin) vinMin = vin[i];
                if (vin[i] > vinMax) vinMax = vin[i];
            }
            double stepAmp = vinMax - vinMin;
            int startIdx = 0;
            if (stepAmp > 1e-3)
            {
                double mid = 0.5 * (vinMin + vinMax);
                for (int i = 1; i < n - 8; i++)
                {
                    if (vin[i - 1] < mid && vin[i] >= mid)
                    {
                        startIdx = i;
                        if (i > n / 6) break; // prefer an edge after initial ZOH warm-up if present
                    }
                }
            }
            if (startIdx == 0 && n > 64) startIdx = n / 8;

            int len = n - startIdx;
            var t = new double[len];
            var thSlice = new double[len];
            var mSlice = new double[len];
            var errSlice = new double[len];
            double dt = 1.0 / sampleRateHz;

            double sumT = 0.0, sumM = 0.0, sumErr2 = 0.0;
            for (int i = 0; i < len; i++)
            {
                t[i] = i * dt;
                double tv = theory[startIdx + i];
                double mv = vout[startIdx + i];
                thSlice[i] = tv;
                mSlice[i] = mv;
                double d = mv - tv;
                errSlice[i] = d;
                sumT += tv;
                sumM += mv;
                sumErr2 += d * d;
            }
            double meanT = sumT / len;
            double meanM = sumM / len;
            double num = 0.0, denT = 0.0, denM = 0.0;
            for (int i = 0; i < len; i++)
            {
                double dt1 = thSlice[i] - meanT;
                double dm1 = mSlice[i] - meanM;
                num += dt1 * dm1;
                denT += dt1 * dt1;
                denM += dm1 * dm1;
            }
            double corr = (denT > 1e-24 && denM > 1e-24) ? (num / Math.Sqrt(denT * denM)) : 0.0;
            double rmse = Math.Sqrt(sumErr2 / len);

            // Also reuse step metric extraction on the measured output slice
            CircuitMeasuredComparison singleMetrics = AnalyzeMeasuredStepResponse(spec, vout, sampleRateHz, Math.Max(stepAmp, 0.1));
            return new CircuitMeasuredComparison
            {
                Valid = true,
                StatusMessage = string.Format(CultureInfo.InvariantCulture,
                    "2-Ch HIL live ({0} pts @ {1:0.#} Hz) — RMSE {2:0.0} mV, r={3:0.0000}",
                    len, sampleRateHz, rmse * 1000.0, corr),
                MeasuredTauSeconds = singleMetrics.MeasuredTauSeconds,
                TauErrorPct = singleMetrics.TauErrorPct,
                MeasuredRiseTimeSeconds = singleMetrics.MeasuredRiseTimeSeconds,
                MeasuredOvershootPct = singleMetrics.MeasuredOvershootPct,
                RmseVolts = rmse,
                Correlation = corr,
                AlignedTimeSeconds = t,
                TheoryVolts = thSlice,
                MeasuredVolts = mSlice,
                ErrorVolts = errSlice
            };
        }

        /// <summary>
        /// Welch cross-spectral measured Bode response H(f) = Syx(f) / Sxx(f)
        /// with magnitude-squared coherence gamma^2(f) from synchronized Vin/Vout captures.
        /// </summary>
        public static MeasuredBodeResult ComputeMeasuredBode(
            double[] vin,
            double[] vout,
            double sampleRateHz,
            int fftSize = 1024,
            double minCoherence = 0.20)
        {
            if (vin == null || vout == null) throw new ArgumentNullException("vin");
            int avail = Math.Min(vin.Length, vout.Length);
            if (avail < 64 || !(sampleRateHz > 0.0))
                throw new ArgumentException("Need at least 64 synchronized Vin/Vout samples.");

            int nfft = FftEngine.IsPowerOfTwo(fftSize) ? fftSize : FftEngine.NextPowerOfTwo(fftSize);
            while (nfft > avail && nfft > 64) nfft >>= 1;
            if (nfft < 64) nfft = 64;
            int hop = Math.Max(16, nfft / 2);

            int bins = nfft / 2 + 1;
            var sxx = new double[bins];
            var syy = new double[bins];
            var syxRe = new double[bins];
            var syxIm = new double[bins];

            int frames = 0;
            var reX = new double[nfft];
            var imX = new double[nfft];
            var reY = new double[nfft];
            var imY = new double[nfft];

            for (int start = 0; start + nfft <= avail; start += hop)
            {
                double meanX = 0.0, meanY = 0.0;
                for (int i = 0; i < nfft; i++) { meanX += vin[start + i]; meanY += vout[start + i]; }
                meanX /= nfft;
                meanY /= nfft;

                for (int i = 0; i < nfft; i++)
                {
                    double w = WindowFunctions.Value(WindowKind.Hann, i, nfft);
                    reX[i] = (vin[start + i] - meanX) * w;
                    imX[i] = 0.0;
                    reY[i] = (vout[start + i] - meanY) * w;
                    imY[i] = 0.0;
                }
                FftEngine.Forward(reX, imX);
                FftEngine.Forward(reY, imY);

                for (int k = 0; k < bins; k++)
                {
                    double xr = reX[k], xi = imX[k];
                    double yr = reY[k], yi = imY[k];
                    sxx[k] += xr * xr + xi * xi;
                    syy[k] += yr * yr + yi * yi;
                    // Y * conj(X) = (yr + j*yi)*(xr - j*xi)
                    syxRe[k] += yr * xr + yi * xi;
                    syxIm[k] += yi * xr - yr * xi;
                }
                frames++;
            }

            if (frames == 0)
            {
                for (int i = 0; i < nfft; i++)
                {
                    double w = WindowFunctions.Value(WindowKind.Hann, i, nfft);
                    reX[i] = i < avail ? vin[i] * w : 0.0;
                    imX[i] = 0.0;
                    reY[i] = i < avail ? vout[i] * w : 0.0;
                    imY[i] = 0.0;
                }
                FftEngine.Forward(reX, imX);
                FftEngine.Forward(reY, imY);
                for (int k = 0; k < bins; k++)
                {
                    double xr = reX[k], xi = imX[k];
                    double yr = reY[k], yi = imY[k];
                    sxx[k] = xr * xr + xi * xi;
                    syy[k] = yr * yr + yi * yi;
                    syxRe[k] = yr * xr + yi * xi;
                    syxIm[k] = yi * xr - yr * xi;
                }
                frames = 1;
            }

            var freqList = new List<double>();
            var magList = new List<double>();
            var phList = new List<double>();
            var cohList = new List<double>();

            double peakDb = double.NegativeInfinity;
            double peakHz = double.NaN;

            for (int k = 1; k < bins; k++)
            {
                double f = k * sampleRateHz / nfft;
                double den = sxx[k] * syy[k];
                double magSqCross = syxRe[k] * syxRe[k] + syxIm[k] * syxIm[k];
                double coh = den > 1e-30 ? Math.Min(1.0, magSqCross / den) : 0.0;
                if (coh < minCoherence || sxx[k] <= 1e-24) continue;

                double hRe = syxRe[k] / sxx[k];
                double hIm = syxIm[k] / sxx[k];
                double mag = Math.Sqrt(hRe * hRe + hIm * hIm);
                double magDb = mag > 1e-12 ? 20.0 * Math.Log10(mag) : -120.0;
                double phDeg = Math.Atan2(hIm, hRe) * (180.0 / Math.PI);

                freqList.Add(f);
                magList.Add(magDb);
                phList.Add(phDeg);
                cohList.Add(coh);
                if (magDb > peakDb) { peakDb = magDb; peakHz = f; }
            }

            double fc3Db = double.NaN;
            if (magList.Count >= 2)
            {
                double refDb = magList[0];
                for (int i = 1; i < magList.Count; i++)
                {
                    if (magList[i] <= refDb - 3.01) { fc3Db = freqList[i]; break; }
                }
            }

            return new MeasuredBodeResult
            {
                FrequenciesHz = freqList.ToArray(),
                MagnitudeDb = magList.ToArray(),
                PhaseDeg = phList.ToArray(),
                Coherence = cohList.ToArray(),
                FramesAveraged = frames,
                MeasuredCutoff3DbHz = fc3Db,
                MeasuredPeakHz = peakHz,
                MeasuredPeakDb = peakDb
            };
        }

        /// <summary>
        /// Inverse parameter fitting: estimates actual breadboard C / L / R
        /// (plus component tolerance %) by minimizing ZOH time-domain RMSE
        /// between SimulateRaw(Vin) and captured Vout.
        /// </summary>
        public static ComponentFitResult EstimateComponentValues(
            CircuitSpec nominal,
            double[] vin,
            double[] vout,
            double sampleRateHz)
        {
            if (nominal == null) throw new ArgumentNullException("nominal");
            int n = Math.Min(vin != null ? vin.Length : 0, vout != null ? vout.Length : 0);
            if (n < 32 || !(sampleRateHz > 0.0))
                throw new ArgumentException("Need at least 32 synchronized Vin/Vout samples.");

            var u = new double[n];
            var y = new double[n];
            Array.Copy(vin, u, n);
            Array.Copy(vout, y, n);
            int skip = Math.Min(n / 6, 32);

            double bestR = nominal.ROhms;
            double bestL = nominal.LHenries;
            double bestC = nominal.CFarads;
            double bestRmse = double.PositiveInfinity;

            Func<double, double, double, double> evalRmse = delegate (double r, double l, double c)
            {
                CircuitSpec candSpec = Describe(nominal.Topology, nominal.OutputNode, r, l, c);
                double[] sim = SimulateRaw(candSpec, u, 1.0 / sampleRateHz);
                double s2 = 0.0;
                int cnt = n - skip;
                for (int i = skip; i < n; i++)
                {
                    double d = sim[i] - y[i];
                    s2 += d * d;
                }
                return Math.Sqrt(s2 / Math.Max(1, cnt));
            };

            if (nominal.Topology == CircuitTopology.RcSeries)
            {
                // Fit effective C across [0.3x .. 3.0x] nominal (35 log steps + local zoom)
                for (int i = 0; i <= 40; i++)
                {
                    double cTry = nominal.CFarads * Math.Exp(Math.Log(0.3) + (Math.Log(3.0) - Math.Log(0.3)) * i / 40.0);
                    double err = evalRmse(nominal.ROhms, nominal.LHenries, cTry);
                    if (err < bestRmse) { bestRmse = err; bestC = cTry; }
                }
                double cCenter = bestC;
                for (int i = -15; i <= 15; i++)
                {
                    double cTry = cCenter * (1.0 + 0.005 * i);
                    double err = evalRmse(nominal.ROhms, nominal.LHenries, cTry);
                    if (err < bestRmse) { bestRmse = err; bestC = cTry; }
                }
            }
            else if (nominal.Topology == CircuitTopology.RlSeries)
            {
                for (int i = 0; i <= 40; i++)
                {
                    double lTry = nominal.LHenries * Math.Exp(Math.Log(0.3) + (Math.Log(3.0) - Math.Log(0.3)) * i / 40.0);
                    double err = evalRmse(nominal.ROhms, lTry, nominal.CFarads);
                    if (err < bestRmse) { bestRmse = err; bestL = lTry; }
                }
                double lCenter = bestL;
                for (int i = -15; i <= 15; i++)
                {
                    double lTry = lCenter * (1.0 + 0.005 * i);
                    double err = evalRmse(nominal.ROhms, lTry, nominal.CFarads);
                    if (err < bestRmse) { bestRmse = err; bestL = lTry; }
                }
            }
            else
            {
                // RLC: coarse 2D search over C and R (capturing inductor ESR + cap tolerance)
                for (int ic = 0; ic <= 20; ic++)
                {
                    double cTry = nominal.CFarads * (0.5 + 1.5 * ic / 20.0);
                    for (int ir = 0; ir <= 16; ir++)
                    {
                        double rTry = nominal.ROhms * (0.5 + 1.5 * ir / 16.0);
                        double err = evalRmse(rTry, nominal.LHenries, cTry);
                        if (err < bestRmse) { bestRmse = err; bestR = rTry; bestC = cTry; }
                    }
                }
                double r0 = bestR, c0 = bestC;
                for (int ic = -8; ic <= 8; ic++)
                {
                    double cTry = c0 * (1.0 + 0.008 * ic);
                    for (int ir = -8; ir <= 8; ir++)
                    {
                        double rTry = r0 * (1.0 + 0.01 * ir);
                        double err = evalRmse(rTry, nominal.LHenries, cTry);
                        if (err < bestRmse) { bestRmse = err; bestR = rTry; bestC = cTry; }
                    }
                }
            }

            return new ComponentFitResult
            {
                EstimatedROhms = bestR,
                EstimatedLHenries = bestL,
                EstimatedCFarads = bestC,
                RDeltaPct = (bestR - nominal.ROhms) / Math.Max(nominal.ROhms, 1e-18) * 100.0,
                LDeltaPct = (bestL - nominal.LHenries) / Math.Max(nominal.LHenries, 1e-18) * 100.0,
                CDeltaPct = (bestC - nominal.CFarads) / Math.Max(nominal.CFarads, 1e-18) * 100.0,
                FitRmseVolts = bestRmse
            };
        }
    }

    public sealed class MeasuredBodeResult
    {
        public double[] FrequenciesHz = new double[0];
        public double[] MagnitudeDb = new double[0];
        public double[] PhaseDeg = new double[0];
        public double[] Coherence = new double[0];
        public int FramesAveraged;
        public double MeasuredCutoff3DbHz = double.NaN;
        public double MeasuredPeakHz = double.NaN;
        public double MeasuredPeakDb = double.NegativeInfinity;
    }

    public sealed class ComponentFitResult
    {
        public double EstimatedROhms;
        public double EstimatedLHenries;
        public double EstimatedCFarads;
        public double RDeltaPct;
        public double LDeltaPct;
        public double CDeltaPct;
        public double FitRmseVolts;
    }
}
