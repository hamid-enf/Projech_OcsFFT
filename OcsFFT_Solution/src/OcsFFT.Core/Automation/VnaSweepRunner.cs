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
    }

    public static class VnaSweepRunner
    {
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
                client.Write(dialect.Initiate);
                trace.Provenance.Add(dialect.Initiate);

                // *OPC? blocks until the sweep is done. Skipping it returns the
                // PREVIOUS sweep, which is why it is written here and not left
                // to the caller.
                string opc = client.Query(dialect.WaitForSweep);
                trace.Provenance.Add(dialect.WaitForSweep + " -> " + opc + " (sweep complete)");

                // --- fetch ---
                double[] reIm;
                string parseProblem;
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

                trace.FreqHz = VnaTraceParser.LinearFrequencies(actualStart, actualStop, points);
                trace.RealImag = reIm;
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
