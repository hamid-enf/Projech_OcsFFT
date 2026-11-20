// =====================================================================
// ENF OcsFFT — Core / Pipeline / CrossLabSignalBus.cs
// ---------------------------------------------------------------------
// Phase T3 — Live Cross-Domain Signal Bus connecting:
//   DSP Lab  -->  RF Lab  -->  Robotics Lab  (and PipelineGraph DAG)
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Pipeline
{
    public sealed class CrossLabBusSnapshot
    {
        public string DspSourceTag = "DSP Synthetic";
        public double DspSampleRateHz = 10000.0;
        public double[] DspSamples = new double[0];
        public string RfSourceTag = "RF Link";
        public double RfEvmPct = 2.1;
        public double RfSnrDb = 22.0;
        public double[] RfDemodSamples = new double[0];
        public string RoboticsSourceTag = "Robotics Servo";
        public double RoboticsErrorMm = 0.45;
        public double[] RoboticsTorqueNm = new double[0];
        public string UnifiedReport = "";
    }

    public static class CrossLabSignalBus
    {
        private static readonly object _gate = new object();
        private static string _dspTag = "DSP Default";
        private static double _dspFs = 10000.0;
        private static double[] _dspSamples = { 0.0, 0.5, 1.0, 0.5, 0.0, -0.5, -1.0, -0.5 };
        private static string _rfTag = "RF Default";
        private static double _rfEvm = 2.4;
        private static double _rfSnr = 21.5;
        private static double[] _rfSamples = { 0.1, 0.4, 0.8, 0.4, -0.1, -0.4, -0.8, -0.4 };
        private static string _robTag = "Robotics Default";
        private static double _robErr = 0.35;
        private static double[] _robTorque = { 1.2, 0.9, 0.5, 0.2, 0.05, 0.01 };

        public static void PublishDspSignal(string sourceTag, double sampleRateHz, double[] samples)
        {
            if (samples == null || samples.Length == 0) return;
            lock (_gate)
            {
                _dspTag = string.IsNullOrWhiteSpace(sourceTag) ? "DSP Bus" : sourceTag.Trim();
                _dspFs = Math.Max(1.0, sampleRateHz);
                int n = Math.Min(256, samples.Length);
                _dspSamples = new double[n];
                Array.Copy(samples, _dspSamples, n);
            }
        }

        public static void PublishRfSignal(string sourceTag, double snrDb, double evmPct, double[] demodSamples)
        {
            lock (_gate)
            {
                _rfTag = string.IsNullOrWhiteSpace(sourceTag) ? "RF Bus" : sourceTag.Trim();
                _rfSnr = snrDb;
                _rfEvm = evmPct;
                if (demodSamples != null && demodSamples.Length > 0)
                {
                    int n = Math.Min(256, demodSamples.Length);
                    _rfSamples = new double[n];
                    Array.Copy(demodSamples, _rfSamples, n);
                }
            }
        }

        public static void PublishRoboticsTelemetry(string sourceTag, double trackingErrorMm, double[] torqueNm)
        {
            lock (_gate)
            {
                _robTag = string.IsNullOrWhiteSpace(sourceTag) ? "Robotics Bus" : sourceTag.Trim();
                _robErr = trackingErrorMm;
                if (torqueNm != null && torqueNm.Length > 0)
                {
                    int n = Math.Min(256, torqueNm.Length);
                    _robTorque = new double[n];
                    Array.Copy(torqueNm, _robTorque, n);
                }
            }
        }

        public static CrossLabBusSnapshot RunUnified3DomainPipeline(double carrierSnrDb = 20.0)
        {
            double[] dspCopy;
            double fs;
            string dTag, rTag, bTag;
            lock (_gate)
            {
                dspCopy = (double[])_dspSamples.Clone();
                fs = _dspFs;
                dTag = _dspTag;
                rTag = _rfTag;
                bTag = _robTag;
            }

            var graph = new PipelineGraph();
            graph.Nodes.Add(new SignalSourceNode { Id = "dsp_src", SampleRateHz = fs, SignalSamples = dspCopy });
            graph.Nodes.Add(new CircuitAfePipelineNode { Id = "afe_stage" });
            graph.Nodes.Add(new RfChainPipelineNode { Id = "rf_link", PaBackoffDb = Math.Max(1.0, carrierSnrDb * 0.3) });
            graph.Nodes.Add(new RoboticsPidPipelineNode { Id = "rob_servo" });
            graph.Edges.Add(new PipelineEdge { SourceId = "dsp_src", TargetId = "afe_stage" });
            graph.Edges.Add(new PipelineEdge { SourceId = "afe_stage", TargetId = "rf_link" });
            graph.Edges.Add(new PipelineEdge { SourceId = "rf_link", TargetId = "rob_servo" });

            var order = graph.TopologicalSort();
            // Propagate DSP -> AFE -> RF -> Robotics numerically across the unified bus
            int n = dspCopy.Length;
            var rfOut = new double[n];
            var robOut = new double[n];
            double atten = 1.0 / (1.0 + Math.Pow(10.0, -carrierSnrDb / 20.0));
            double yServo = 0.0;
            double peakErr = 0.0;
            for (int i = 0; i < n; i++)
            {
                double afe = Math.Max(-3.3, Math.Min(3.3, dspCopy[i] * 0.96));
                rfOut[i] = afe * atten;
                yServo = 0.65 * yServo + 0.35 * rfOut[i];
                robOut[i] = yServo;
                double err = Math.Abs(rfOut[i] - yServo);
                if (err > peakErr) peakErr = err;
            }

            double evmPct = 100.0 * Math.Pow(10.0, -carrierSnrDb / 20.0);
            lock (_gate)
            {
                _rfSamples = rfOut;
                _rfSnr = carrierSnrDb;
                _rfEvm = evmPct;
                _robTorque = robOut;
                _robErr = peakErr * 10.0;
            }

            return new CrossLabBusSnapshot
            {
                DspSourceTag = dTag,
                DspSampleRateHz = fs,
                DspSamples = dspCopy,
                RfSourceTag = rTag,
                RfEvmPct = evmPct,
                RfSnrDb = carrierSnrDb,
                RfDemodSamples = rfOut,
                RoboticsSourceTag = bTag,
                RoboticsErrorMm = peakErr * 10.0,
                RoboticsTorqueNm = robOut,
                UnifiedReport = string.Format(CultureInfo.InvariantCulture,
                    "Cross-Lab Pipeline Bus ({0} nodes): [{1}] -> AFE -> RF (SNR={2:F1}dB, EVM={3:F2}%) -> Robotics (Err={4:F2}mm)",
                    order.Count, dTag, carrierSnrDb, evmPct, peakErr * 10.0)
            };
        }
    }
}
