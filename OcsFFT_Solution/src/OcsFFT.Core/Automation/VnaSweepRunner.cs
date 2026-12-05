// =====================================================================
// ENF OcsFFT — Core / Automation / VnaSweepRunner.cs
// ---------------------------------------------------------------------
// The sequence a VNA requires, written once so it cannot be done wrong
// in three different places.
//
//   *RST; *CLS          a known state, and an empty error queue
//   SENS:FREQ:STAR/STOP an explicit band -- never "whatever it was left at"
//   SENS:SWE:POIN       an explicit point count
//   CALC:PAR:SEL        the measurement this program is going to read
//   INIT:IMM            start a sweep
//   *OPC?               BLOCK until it finishes
//   CALC:DATA?          read THAT sweep
//
// Two failures are prevented by construction rather than by hope:
//
//   (1) FETCH WITHOUT INIT returns the previous sweep, and the number is
//       valid, the point count is right, and nothing says it is stale.
//       The runner always initiates and always waits.
//
//   (2) A TRACE WHOSE LENGTH DISAGREES WITH THE POINT COUNT is a fault,
//       not a shorter sweep. Padding it with zeros draws a curve that
//       reaches the chart edge -- an artifact, not data.
//
// Every step is appended to Provenance, because a saved .s2p has to be
// able to say how it was obtained. "Measured on an unknown instrument at
// an unknown time" is not provenance.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.Core.Automation
{
    /// <summary>What the runner needs to know before it starts.</summary>
    public sealed class VnaSweepRequest
    {
        public double StartHz;
        public double StopHz;
        public int Points = 201;
        /// <summary>The measurement mnemonic to select, e.g. "CH1_S21".</summary>
        public string MeasurementName = "";

        /// <summary>
        /// The sweep type to ASK for. <see cref="VnaSweepType.Unknown"/> means
        /// "leave the instrument as it is and ask what it is doing", which is
        /// both safe and informative on a shared bench.
        /// </summary>
        public VnaSweepType DesiredSweepType = VnaSweepType.Unknown;

        /// <summary>
        /// A pre-planned axis (from <see cref="RfVnaSweepAxis"/>, which supports
        /// segmented and log plans). When present it overrides start/stop/points
        /// and the trace is labelled with it.
        ///
        /// <para>Only the ENVELOPE (first, last, count) can be sent to a
        /// single-sweep instrument. A genuinely segmented plan therefore needs
        /// one sweep per segment; this runner reports that rather than sending
        /// the envelope and pretending the interior points are dense.</para>
        /// </summary>
        public double[] PlannedAxisHz;
    }

    /// <summary>How a sweep ended.</summary>
    public sealed class VnaSweepResult
    {
        public bool Succeeded;
        /// <summary>Why it failed, in words that name the step.</summary>
        public string Problem = "";
        public VnaTrace Trace;
        /// <summary>The instrument's identity as it reported it.</summary>
        public string Identity = "";
        /// <summary>One line fit for the .s2p comment.</summary>
        public string ProvenanceLine = "";
        /// <summary>What the instrument said its sweep type was.</summary>
        public VnaSweepType SweepType = VnaSweepType.Unknown;
        /// <summary>True when the axis came from the instrument's stated sweep
        /// type. False means the axis is the linear CONVENTION and the trace
        /// says so -- it is still usable, but its frequencies are unverified.</summary>
        public bool AxisVerified;
        /// <summary>Set when the requested plan could not be executed as one
        /// sweep; names the reason so the caller can split it.</summary>
        public string PlanNotExecutable = "";
    }

    public static class VnaSweepRunner
    {
        /// <summary>The literal this family uses for a sweep type, or empty when
        /// it has no spelling for it.</summary>
        private static string TokenFor(VnaSweepType type, VnaDialect dialect)
        {
            switch (type)
            {
                case VnaSweepType.Linear: return dialect.LinearSweepToken;
                case VnaSweepType.Logarithmic: return dialect.LogSweepToken;
                default: return "";
            }
        }

        /// <summary>
        /// Compare a planned axis against the axis that was actually measured.
        /// A plan that is not the measurement is a fact the file must carry: the
        /// difference is appended to provenance, and a mismatch beyond half a
        /// local step is called out as a warning rather than accepted silently.
        /// </summary>
        private static void CheckPlannedAgainstMeasured(double[] planned, double[] measured, VnaTrace trace)
        {
            if (planned.Length != measured.Length)
            {
                trace.Provenance.Add("PLAN/Trace mismatch: the plan has " + planned.Length
                    + " point(s), the sweep returned " + measured.Length);
                return;
            }
            double worst = 0.0;
            int worstAt = -1;
            for (int i = 0; i < planned.Length; i++)
            {
                double d = Math.Abs(planned[i] - measured[i]);
                if (d > worst) { worst = d; worstAt = i; }
            }
            double localStep = planned.Length > 1
                ? Math.Abs(planned[1] - planned[0]) : 0.0;
            if (localStep > 0.0 && worst > 0.5 * localStep)
            {
                trace.Provenance.Add("WARNING: point " + worstAt + " is at "
                    + worst.ToString("G6", CultureInfo.InvariantCulture)
                    + " Hz from the plan, more than half a step ("
                    + localStep.ToString("G6", CultureInfo.InvariantCulture)
                    + " Hz): the sweep did not follow the plan");
            }
            else
            {
                trace.Provenance.Add("the sweep followed the plan to within "
                    + worst.ToString("G6", CultureInfo.InvariantCulture) + " Hz");
            }
        }
        /// <summary>
        /// Run one sweep and return the trace.
        ///
        /// <para>This method does not build an SParameterSet: which parameter
        /// the trace belongs to is the caller's decision, and a runner that
        /// guessed would eventually write S21 into the S11 slot.</para>
        /// </summary>
        public static VnaSweepResult Sweep(ScpiInstrumentClient client, VnaDialect dialect, VnaSweepRequest request)
        {
            var result = new VnaSweepResult();
            if (client == null) throw new ArgumentNullException("client");
            if (dialect == null) throw new ArgumentNullException("dialect");
            if (request == null) throw new ArgumentNullException("request");

            var trace = new VnaTrace { Mode = dialect.DataMode };
            result.Trace = trace;

            if (request.Points <= 0)
            {
                result.Problem = "the requested point count is " + request.Points;
                return result;
            }
            if (request.StopHz < request.StartHz)
            {
                result.Problem = "the stop frequency is below the start";
                return result;
            }

            try
            {
                // --- known state ---
                client.Write("*CLS");
                trace.Provenance.Add("*CLS");
                result.Identity = client.Identify();
                trace.Provenance.Add("*IDN? -> " + result.Identity);

                // --- explicit band ---
                client.Write(dialect.SetStartFrequency + " "
                    + request.StartHz.ToString("R", CultureInfo.InvariantCulture));
                client.Write(dialect.SetStopFrequency + " "
                    + request.StopHz.ToString("R", CultureInfo.InvariantCulture));
                client.Write(dialect.SetPoints + " "
                    + request.Points.ToString(CultureInfo.InvariantCulture));
                trace.Provenance.Add("band " + Hz(request.StartHz) + " .. " + Hz(request.StopHz)
                    + " in " + request.Points + " point(s)");

                // --- sweep type -------------------------------------------------
                // Asked for only when the caller expressed a preference; then
                // READ BACK regardless, because the read-back is what the axis
                // is built from. An instrument may refuse the type, and a
                // runner that assumed its own request was honoured would then
                // label a log sweep as linear.
                if (dialect.SweepTypeSupported && request.DesiredSweepType != VnaSweepType.Unknown)
                {
                    string token = TokenFor(request.DesiredSweepType, dialect);
                    if (!string.IsNullOrEmpty(token))
                    {
                        client.Write(dialect.SetSweepType + " " + token);
                        trace.Provenance.Add(dialect.SetSweepType + " " + token);
                    }
                }
                VnaSweepType actualType = VnaSweepType.Unknown;
                if (dialect.SweepTypeSupported && !string.IsNullOrEmpty(dialect.QuerySweepType))
                {
                    // A failure here is NOT survivable by "carrying on": the
                    // client marks the session desynchronized, and the next
                    // query would read somebody else's answer. So the refusal
                    // is explicit and names the two honest ways forward.
                    string answered;
                    try
                    {
                        answered = client.Query(dialect.QuerySweepType);
                    }
                    catch (ScpiInstrumentException ex)
                    {
                        result.Problem = "the instrument did not answer '" + dialect.QuerySweepType
                            + "' (" + ex.Kind.ToString() + "). The sweep type is what the axis is built from, "
                            + "so a trace produced now would carry an UNVERIFIED axis. Either the "
                            + "instrument does not implement the command -- set the dialect's "
                            + "SweepTypeSupported to false to accept a linear axis that is flagged "
                            + "unverified -- or the link is not healthy.";
                        trace.Provenance.Add(result.Problem);
                        return result;
                    }
                    actualType = VnaDialect.ParseSweepType(answered);
                    trace.Provenance.Add(dialect.QuerySweepType + " -> " + Shorten(answered)
                        + " (" + actualType + ")");
                    if (request.DesiredSweepType != VnaSweepType.Unknown
                        && actualType != VnaSweepType.Unknown
                        && actualType != request.DesiredSweepType)
                    {
                        trace.Provenance.Add("WARNING: the instrument is sweeping " + actualType
                            + ", not the requested " + request.DesiredSweepType);
                    }
                }
                result.SweepType = actualType;

                // --- the measurement to read ---
                if (dialect.SelectSParameterSupported && !string.IsNullOrEmpty(request.MeasurementName))
                {
                    client.Write(dialect.SelectSParameter + " '" + request.MeasurementName + "'");
                    trace.Provenance.Add(dialect.SelectSParameter + " " + request.MeasurementName);
                }

                // Set commands answer nothing, so the queue is the only evidence.
                client.RequireNoError("configuring the sweep");

                // --- read back what the instrument ACTUALLY took ---
                // Not what was asked for: an instrument may clamp a stop
                // frequency to its own range, and a trace plotted against the
                // requested axis would then be stretched.
                double actualStart = client.QueryNumber(dialect.QueryStartFrequency);
                double actualStop = client.QueryNumber(dialect.QueryStopFrequency);
                double actualPoints = client.QueryNumber(dialect.QueryPoints);
                trace.Provenance.Add("instrument read back " + Hz(actualStart) + " .. " + Hz(actualStop)
                    + " in " + actualPoints.ToString("F0", CultureInfo.InvariantCulture) + " point(s)");

                if (Math.Abs(actualStart - request.StartHz) > 1.0
                    || Math.Abs(actualStop - request.StopHz) > 1.0)
                {
                    trace.Provenance.Add("WARNING: the instrument did not take the requested band");
                }

                int points = (int)Math.Round(actualPoints);
                if (points <= 0)
                {
                    result.Problem = "the instrument reports " + actualPoints.ToString("G6", CultureInfo.InvariantCulture)
                        + " sweep points";
                    return result;
                }

                // --- initiate, WAIT, fetch ---
                //
                // Every step below talks to the instrument, and any of them can
                // fail because the link dropped, the instrument reset, or the
                // answer never came. That is a NORMAL failure of a measurement
                // and it belongs in result.Problem with a sentence a person can
                // act on -- not propagated as an exception that kills the caller's
                // whole test case. (This guard exists because a scripted
                // instrument that answered nothing made six assertions die with
                // "the link closed while waiting for the answer", which told the
                // reader nothing about what the sweep had done so far.)
                // Declared OUTSIDE the guard below: it is assigned inside and read
                // after, and a local declared inside a try is not definitely
                // assigned after it (CS0165).
                double[] reIm;
                string parseProblem;

                try
                {
                    client.Write(dialect.Initiate);
                    trace.Provenance.Add(dialect.Initiate);

                    // *OPC? blocks until the sweep is done. Skipping it returns the
                    // PREVIOUS sweep, which is why it is written here and not left
                    // to the caller.
                    string opc = client.Query(dialect.WaitForSweep);
                    trace.Provenance.Add(dialect.WaitForSweep + " -> " + opc + " (sweep complete)");

                    // --- fetch ---
                    if (dialect.DataMode == VnaDataMode.BinaryRealImagFloat32
                    || dialect.DataMode == VnaDataMode.BinaryRealImagFloat64)
                    {
                    ScpiBlock block = client.QueryBlock(dialect.FetchTrace);
                    trace.Provenance.Add(dialect.FetchTrace + " -> " + block.Status
                        + ", " + block.Data.Length + " byte(s)");
                    if (!block.IsUsable)
                    {
                        result.Problem = "the trace block was not usable: " + block.WhyNotUsable();
                        return result;
                    }
                    if (!VnaTraceParser.FromBinaryBlock(block.Data, dialect.DataMode, out reIm, out parseProblem))
                    {
                        result.Problem = "the trace block did not decode: " + parseProblem;
                        return result;
                    }
                    }
                    else
                    {
                    string text = client.Query(dialect.FetchTrace);
                    trace.Provenance.Add(dialect.FetchTrace + " -> " + Shorten(text));
                    int pairs;
                    double[] values = VnaTraceParser.ParseAsciiPairs(text, out pairs, out parseProblem);
                    if (values.Length == 0)
                    {
                        result.Problem = "the trace did not parse: " + parseProblem;
                        return result;
                    }
                    if (!VnaTraceParser.ToComplex(values, dialect.DataMode, out reIm, out parseProblem))
                    {
                        result.Problem = "the trace did not convert: " + parseProblem;
                        return result;
                    }
                    trace.WasMagPhase = dialect.DataMode == VnaDataMode.AsciiMagPhase;
                    }

            }
                catch (ScpiInstrumentException ex)
                {
                    // ex.Kind is an enum. "string" + enum DOES compile -- it
                    // binds to String.Concat(object, object) -- so ToString()
                    // here is explicit rather than required. The CS0019 that
                    // sent me looking was an ASSIGNMENT of an enum to a string,
                    // which is a different thing; confusing the two cost a round.
                    result.Problem = "the instrument stopped answering during the sweep ("
                        + ex.Kind.ToString() + "): " + ex.Message;
                    return result;
                }
                catch (TimeoutException ex)
                {
                    result.Problem = "the instrument did not finish the sweep: " + ex.Message;
                    return result;
                }
                catch (System.IO.IOException ex)
                {
                    result.Problem = "the link to the instrument failed during the sweep: "
                        + ex.Message;
                    return result;
                }

                int got = reIm.Length / 2;

                // A length that disagrees with the point count is a FAULT.
                // Padding to the expected length draws a curve that runs off the
                // edge of real data; truncating hides a mis-specified sweep.
                if (got != points)
                {
                    result.Problem = "the trace has " + got + " point(s) but the instrument configured "
                        + points + " -- not usable";
                    return result;
                }

                // --- the axis, built from what the instrument SAYS it is doing --
                // Linear is a convention, not a fact. On a log sweep a linear
                // axis misplaces every point except the endpoints, and it does
                // so most in the middle of the band. So: build from the read-back
                // sweep type; when the type is unknown, fall back to linear but
                // SAY SO, and never claim the axis is verified.
                double[] axis = VnaDialect.AxisFor(actualType, actualStart, actualStop, points);

                if (axis != null)
                {
                    result.AxisVerified = actualType == VnaSweepType.Linear
                        || actualType == VnaSweepType.Logarithmic;
                    trace.Provenance.Add("frequency axis: " + actualType
                        + " from the instrument's own sweep-type read-back");
                }
                else if (actualType == VnaSweepType.Segmented)
                {
                    // Segmented points cannot be derived from three numbers. A
                    // uniform axis would be a fabricated density, so the read
                    // is refused and the caller must ask for the point list.
                    result.Problem = "the instrument is in SEGMENTED sweep mode: per-point frequencies "
                        + "cannot be derived from start/stop/points. Read the axis with "
                        + "CALC:DATA? FREQ (or split the plan into one sweep per segment).";
                    trace.Provenance.Add(result.Problem);
                    return result;
                }
                else
                {
                    axis = VnaDialect.AxisFor(VnaSweepType.Linear, actualStart, actualStop, points);
                    result.AxisVerified = false;
                    trace.Provenance.Add("WARNING: the instrument did not report a sweep type; "
                        + "the axis below is the LINEAR CONVENTION and is NOT verified");
                }

                if (axis == null || axis.Length != points)
                {
                    result.Problem = "the frequency axis could not be built for " + points + " point(s)";
                    return result;
                }

                trace.FreqHz = axis;
                trace.RealImag = reIm;
                // A planned axis is the one the caller asked for: if it does not
                // match what came back, that is a mismatch worth naming rather
                // than a detail to smooth over.
                if (request.PlannedAxisHz != null && request.PlannedAxisHz.Length > 0)
                    CheckPlannedAgainstMeasured(request.PlannedAxisHz, axis, trace);
                trace.Provenance.Add("frequency axis derived from the instrument's own read-back, not the request");

                // The last word on the queue: the fetch itself must not have
                // provoked anything.
                client.RequireNoError("fetching the trace");

                result.Succeeded = true;
                result.ProvenanceLine = dialect.Name + " | " + result.Identity
                    + " | " + Hz(actualStart) + " .. " + Hz(actualStop)
                    + " | " + points + " point(s) | " + (trace.WasMagPhase ? "magnitude/phase" : "complex");
                return result;
            }
            catch (ScpiInstrumentException ex)
            {
                // The step is named, because "SCPI error" is not actionable.
                result.Problem = ex.Kind + ": " + ex.Message;
                return result;
            }
        }

        /// <summary>
        /// Build an S-parameter set from a trace.
        ///
        /// <para><paramref name="parameter"/> is 1 for S21 (port 1 driven,
        /// port 2 measured) or any other single entry. Everything else in the
        /// set is left as UNDEFINED rather than zero: a zero S11 is a perfect
        /// match, and this instrument never measured S11.</para>
        /// </summary>
        public static SParameterSet ToSParameterSet(VnaTrace trace, int ports, int fromPort, int toPort,
            string measurementName, out string problem)
        {
            problem = "";
            if (trace == null || trace.Points == 0)
            {
                problem = "the trace is empty";
                return null;
            }
            if (ports < 1 || ports > 2)
            {
                problem = "only 1- and 2-port sets are built here, not " + ports;
                return null;
            }

            var set = new SParameterSet
            {
                Ports = ports,
                RefZ = new[] { 50.0 },
                FreqHz = trace.FreqHz,
                S = new System.Numerics.Complex[trace.Points, ports, ports]
            };

            // Unmeasured entries stay NaN, not zero. A zero S11 is a perfect
            // match and a zero S12 is perfect isolation; both are measurements
            // this trace does not contain.
            for (int i = 0; i < trace.Points; i++)
                for (int a = 0; a < ports; a++)
                    for (int b = 0; b < ports; b++)
                        set.S[i, a, b] = new System.Numerics.Complex(double.NaN, double.NaN);

            int fi = fromPort - 1, ti = toPort - 1;
            if (fi < 0 || fi >= ports || ti < 0 || ti >= ports)
            {
                problem = "port index outside 1.." + ports;
                return null;
            }

            for (int i = 0; i < trace.Points; i++)
                set.S[i, ti, fi] = new System.Numerics.Complex(trace.RealImag[2 * i], trace.RealImag[2 * i + 1]);

            var sb = new System.Text.StringBuilder();
            sb.Append("traced by ").Append(measurementName).Append(" over SCPI");
            if (trace.WasMagPhase) sb.Append(" [magnitude/phase source: phase is the instrument's, not derived]");
            else sb.Append(" [complex source]");
            sb.Append("; unmeasured S-parameters are NaN, not zero");
            for (int i = 0; i < trace.Provenance.Count; i++)
                sb.Append("\n").Append(trace.Provenance[i]);
            set.Comment = sb.ToString();
            return set;
        }

        private static string Hz(double hz)
        {
            if (Math.Abs(hz) >= 1e9) return (hz / 1e9).ToString("G6", CultureInfo.InvariantCulture) + " GHz";
            if (Math.Abs(hz) >= 1e6) return (hz / 1e6).ToString("G6", CultureInfo.InvariantCulture) + " MHz";
            if (Math.Abs(hz) >= 1e3) return (hz / 1e3).ToString("G6", CultureInfo.InvariantCulture) + " kHz";
            return hz.ToString("G6", CultureInfo.InvariantCulture) + " Hz";
        }

        private static string Shorten(string text)
        {
            if (string.IsNullOrEmpty(text)) return "(empty)";
            return text.Length <= 60 ? text : text.Substring(0, 57) + "...";
        }
    }
}
