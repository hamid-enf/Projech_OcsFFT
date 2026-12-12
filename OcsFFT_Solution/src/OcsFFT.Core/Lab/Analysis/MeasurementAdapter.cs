// =====================================================================
// ENF OcsFFT — Core / Lab/Analysis/MeasurementAdapter.cs
// ---------------------------------------------------------------------
// R297 Phase 1 step 8: the laboratory's waveform becomes a scope trace.
//
// The owner's standing rule is §16.2/§16.4: **do not build a second scope.**
// So this file is not a scope. It converts a simulated transient into the
// exact thing the existing scope already consumes — a `double[]` of samples at
// a stated sample rate, appended to a `CaptureBuffer` — and it records, in the
// buffer's own `SourceParams`, everything a reviewer needs to know that the
// trace is simulated rather than measured.
//
// Three properties are enforced here, and each of them is a way a simulated
// trace can quietly become a lie:
//
//   * a transient's time steps are NOT uniform, so a raw copy into a scope
//     buffer would misreport the time axis. The samples are resampled onto a
//     uniform grid at a declared rate;
//   * the resampling must not invent detail: a rate above the transient's own
//     resolution is declared, not assumed;
//   * the trace is TAGGED. A simulated trace that looks exactly like a
//     hardware trace is worse than no trace, because it will eventually be
//     screenshotted and cited as a measurement.
//
// Handbook: §16.2, §16.4, §20.4.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>
    /// The provenance keys written into a simulated trace's SourceParams. The
    /// scope UI reads SourceParams already; these keys let it mark the trace as
    /// simulated without the lab reaching into the UI.
    /// </summary>
    public static class SimulatedTraceKeys
    {
        /// <summary>"simulated" — never absent on a lab trace.</summary>
        public const string Origin = "origin";
        /// <summary>The integration method, e.g. "Trapezoidal".</summary>
        public const string Integration = "integration";
        /// <summary>The timestep in seconds the solver used.</summary>
        public const string StepSeconds = "step_s";
        /// <summary>The probe loading mode the run used (audit D4).</summary>
        public const string ProbeMode = "probe_mode";
        /// <summary>The net the trace came from.</summary>
        public const string Net = "net";
        /// <summary>True when the resample rate exceeded the transient's own
        /// resolution, so the extra points are interpolation, not detail.</summary>
        public const string Oversampled = "oversampled";
    }

    /// <summary>A simulated trace ready for the scope, with its honesty label.</summary>
    public sealed class SimulatedTrace
    {
        public string ChannelName = "";
        public double[] Samples = new double[0];
        public double SampleRateHz;
        public bool Oversampled;
        public string Description = "";
    }

    public static class MeasurementAdapter
    {
        /// <summary>
        /// Preserve a solver-time window for an offline bench display. Unlike
        /// ToTrace this deliberately does not assert a uniform capture rate or
        /// resample adaptive solver times. Both displays share this adapter;
        /// only ToTrace/AppendTo may publish into the uniform CaptureBuffer.
        /// </summary>
        public static double[] CopyNativeWindow(TransientResult run, ComponentInstanceId source, int first, int count)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            if(!run.Ok) throw new InvalidOperationException("Cannot display a failed simulated run.");
            var values=run.Voltage(source);
            if(values.Length!=run.Time.Length||first<0||count<2||first>values.Length-count)
                throw new ArgumentException("A native simulated window must fit its recorded time/voltage pairs.");
            var result=new double[count];
            for(int i=0;i<count;i++)
            {
                double t=run.Time[first+i],v=values[first+i];
                if(double.IsNaN(t)||double.IsInfinity(t)||double.IsNaN(v)||double.IsInfinity(v)
                    ||(i>0&&t<=run.Time[first+i-1])) throw new ArgumentException("Invalid native simulated samples.");
                result[i]=v;
            }
            return result;
        }

        /// <summary>
        /// Resample a transient waveform onto a uniform grid and wrap it as a
        /// trace. The requested rate is honoured; if it is finer than the
        /// transient can support, the trace says so in
        /// <see cref="SimulatedTrace.Oversampled"/>.
        /// </summary>
        public static SimulatedTrace ToTrace(TransientResult run, ComponentInstanceId source,
                                             double sampleRateHz, string channelName)
        {
            if (run == null) throw new ArgumentNullException(nameof(run));
            if (!(sampleRateHz > 0.0))
                throw new ArgumentException("a trace needs a positive sample rate",
                                            nameof(sampleRateHz));
            if (!run.Ok)
                throw new InvalidOperationException(
                    "cannot present a failed transient run as a trace: " + run.FailureDetail);

            double[] v = run.Voltage(source);
            if (v.Length == 0)
                throw new ArgumentException(
                    "component '" + source + "' has no recorded waveform in this run",
                    nameof(source));

            double duration = run.Time.Length > 0 ? run.Time[run.Time.Length - 1] : 0.0;
            int count = (int)Math.Floor(duration * sampleRateHz) + 1;
            if (count < 2) count = 2;

            var samples = new double[count];
            // The transient's own resolution is its step; asking for more points
            // than that is interpolation and must be reported.
            bool oversampled = sampleRateHz * run.StepSeconds > 1.0;

            for (int i = 0; i < count; i++)
            {
                double t = i / sampleRateHz;
                samples[i] = run.ValueAt(source, t);
            }

            return new SimulatedTrace
            {
                ChannelName = channelName ?? (source + " (simulated)"),
                Samples = samples,
                SampleRateHz = sampleRateHz,
                Oversampled = oversampled,
                Description = "simulated " + source + " from the Circuit Laboratory"
            };
        }

        /// <summary>
        /// Append a simulated trace to the existing capture buffer — the same
        /// one the real scope reads — with its provenance attached. This is the
        /// whole integration: no second scope, no parallel pipeline.
        /// </summary>
        public static void AppendTo(CaptureBuffer buffer, SimulatedTrace trace,
                                    TransientResult run, NetId net,
                                    ProbeLoadingMode probeMode)
        {
            if (buffer == null) throw new ArgumentNullException(nameof(buffer));
            if (trace == null) throw new ArgumentNullException(nameof(trace));
            if (trace.Samples == null || trace.Samples.Length == 0)
                throw new ArgumentException("an empty trace has nothing to append", nameof(trace));

            // A sample-rate mismatch would silently stretch the time axis, so it
            // is refused rather than rescaled: the buffer's rate is the axis.
            if (Math.Abs(buffer.SampleRateHz - trace.SampleRateHz) > 1e-9 * buffer.SampleRateHz)
                throw new InvalidOperationException(
                    "the trace was prepared at "
                    + trace.SampleRateHz.ToString("G6", CultureInfo.InvariantCulture)
                    + " Hz but the capture buffer runs at "
                    + buffer.SampleRateHz.ToString("G6", CultureInfo.InvariantCulture)
                    + " Hz; resample the trace to the buffer's rate instead of"
                    + " silently changing the time axis");

            buffer.Append(trace.Samples);

            buffer.SourceParams[SimulatedTraceKeys.Origin] = "simulated";
            buffer.SourceParams[SimulatedTraceKeys.Net] = net.Value;
            buffer.SourceParams[SimulatedTraceKeys.ProbeMode] = probeMode.ToString();
            if (run != null)
            {
                buffer.SourceParams[SimulatedTraceKeys.Integration] = run.Method.ToString();
                buffer.SourceParams[SimulatedTraceKeys.StepSeconds] = run.StepSeconds;
            }
            buffer.SourceParams[SimulatedTraceKeys.Oversampled] = trace.Oversampled;
        }
    }
}
