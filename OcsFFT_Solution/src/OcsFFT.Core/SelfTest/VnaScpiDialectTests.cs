// =====================================================================
// ENF OcsFFT — Core / SelfTest / VnaScpiDialectTests.cs
// ---------------------------------------------------------------------
// The fake instrument here models the one behaviour that makes a VNA
// dangerous: INIT starts a sweep, but the trace does not change until
// the sweep FINISHES. A client that fetches without waiting gets the
// previous sweep -- valid-looking data, wrong answer.
//
// The test that proves it is worth having: run the fake WITHOUT the
// wait and show a stale trace; then run the real runner and show a
// fresh one. If both give the same numbers, the fake is not modelling
// anything and the test is worthless.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Automation;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.Core
{
    internal static class VnaScpiDialectTests
    {
        /// <summary>
        /// A VNA that behaves like a real one: the trace is only replaced
        /// when the sweep COMPLETES, and a sweep completes on *OPC?.
        /// </summary>
        private sealed class FakeVna : IScpiLink
        {
            public readonly List<string> Sent = new List<string>();
            private readonly Queue<string> _pending = new Queue<string>();
            private readonly Queue<byte[]> _bytes = new Queue<byte[]>();

            public double StartHz = 2.0e9, StopHz = 3.0e9;
            public int Points = 5;
            /// <summary>The largest point count this fake will accept. An
            /// instrument that clamps would silently take a smaller number --
            /// which is exactly what must be believed, not "corrected".</summary>
            public int MaxPoints = int.MaxValue;
            public bool SweepPending;
            public int SweepsCompleted;
            /// <summary>Phase applied to the CURRENT trace, so a new sweep is
            /// visibly different from the old one.</summary>
            public int TraceGeneration;
            public readonly string Measurement = "CH1_S21";
            public int ErrorCode;
            /// <summary>When > 0, the trace payload is cut to this many pairs
            /// while the point count still reports <see cref="Points"/> -- an
            /// instrument that promises more than it delivers.</summary>
            public int ShortenPayloadTo;

            public bool IsOpen { get { return true; } }

            /// <summary>The question waiting to be answered. A real instrument
            /// answers AFTER the write, so the answer is produced on the read --
            /// queueing it inside Write() would be answered before the drain,
            /// which is not what a bench does.</summary>
            private string _outstanding;

            public void Write(string text)
            {
                Sent.Add(text);
                if (text == "INIT:IMM") { SweepPending = true; return; }
                // A query ends with '?' OR contains one followed by arguments
                // ("CALC:DATA? SDATA"). Testing only EndsWith missed the second
                // form entirely -- which is most VNA queries.
                int q = text.IndexOf('?');
                if (q > 0) { _outstanding = text; return; }
                if (text.StartsWith("SENS:FREQ:STAR")) { StartHz = Num(text); return; }
                if (text.StartsWith("SENS:FREQ:STOP")) { StopHz = Num(text); return; }
                if (text.StartsWith("SENS:SWE:POIN"))
                {
                    int asked = (int)Num(text);
                    Points = asked > MaxPoints ? MaxPoints : asked;   // clamp, like real hardware
                    return;
                }
            }

            private static double Num(string text)
            {
                int sp = text.LastIndexOf(' ');
                double v;
                double.TryParse(text.Substring(sp + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
                return v;
            }

            private void AnswerOutstanding()
            {
                string text = _outstanding;
                _outstanding = null;
                if (text == null) return;
                QueueAnswer(text);
            }

            private void QueueAnswer(string text)
            {
                if (text == "*IDN?") { _pending.Enqueue("ACME,VNA-SIM,0001,1.0"); return; }
                if (text == "*OPC?")
                {
                    // THE rule: the sweep completes HERE, not at INIT.
                    if (SweepPending) { SweepPending = false; SweepsCompleted++; TraceGeneration++; }
                    _pending.Enqueue("1");
                    return;
                }
                if (text.IndexOf("SYST:ERR", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _pending.Enqueue(ErrorCode.ToString() + ",\"No error\"");
                    return;
                }
                if (text.StartsWith("SENS:FREQ:STAR")) { _pending.Enqueue(StartHz.ToString("R", CultureInfo.InvariantCulture)); return; }
                if (text.StartsWith("SENS:FREQ:STOP")) { _pending.Enqueue(StopHz.ToString("R", CultureInfo.InvariantCulture)); return; }
                if (text.StartsWith("SENS:SWE:POIN")) { _pending.Enqueue(Points.ToString(CultureInfo.InvariantCulture)); return; }
                if (text.StartsWith("CALC:DATA?"))
                {
                    // Magnitude carries the generation, so a stale fetch is visible.
                    int emit = ShortenPayloadTo > 0 ? ShortenPayloadTo : Points;
                    var sb = new System.Text.StringBuilder();
                    for (int i = 0; i < emit; i++)
                    {
                        if (i > 0) sb.Append(',');
                        sb.Append((0.5 + 0.01 * TraceGeneration).ToString("R", CultureInfo.InvariantCulture));
                        sb.Append(',');
                        sb.Append((0.25).ToString("R", CultureInfo.InvariantCulture));
                    }
                    _pending.Enqueue(sb.ToString());
                    return;
                }
                _pending.Enqueue("0");
            }

            public string ReadLine()
            {
                if (_pending.Count == 0) AnswerOutstanding();
                return _pending.Count > 0 ? _pending.Dequeue() : null;
            }

            public byte[] ReadBytes(int count)
            {
                if (_bytes.Count == 0) return null;
                return _bytes.Dequeue();
            }

            public void Dispose() { }
        }

        private static void C(bool ok, string name, string detail = "")
        {
            SelfTestHost.Check(ok, name, detail);
        }

        public static void Run()
        {
            SelfTestHost.Section("VNA SCPI dialect: sequence, staleness, and honest axes");

            // ---------- parsing ----------
            int pairs; string problem;
            double[] v = VnaTraceParser.ParseAsciiPairs("1,2,3,4", out pairs, out problem);
            C(pairs == 2 && v.Length == 4, "VNA-D1: four ASCII numbers are two complex pairs", pairs.ToString());
            C(VnaTraceParser.ParseAsciiPairs("1,2,3", out pairs, out problem).Length == 0
                && problem.IndexOf("whole number of pairs", StringComparison.Ordinal) >= 0,
                "VNA-D1: an odd value count is REFUSED, not padded with a fabricated sample", problem);
            C(VnaTraceParser.ParseAsciiPairs("1,2,abc,4", out pairs, out problem).Length == 0
                && problem.IndexOf("not a number", StringComparison.Ordinal) >= 0,
                "VNA-D1: a non-numeric token is named, not read as zero", problem);

            // Locale safety: a comma decimal separator must not be applied.
            double[] locale = VnaTraceParser.ParseAsciiPairs("1.5,2.5", out pairs, out problem);
            C(pairs == 1 && Math.Abs(locale[0] - 1.5) < 1e-15,
                "VNA-D1: the decimal point is invariant -- the machine's locale cannot touch instrument data");

            // ---------- magnitude/phase is not complex ----------
            double[] reIm;
            C(VnaTraceParser.ToComplex(new[] { 1.0, 90.0 }, VnaDataMode.AsciiMagPhase, out reIm, out problem),
                "VNA-D2: a magnitude/phase pair converts");
            C(Math.Abs(reIm[0]) < 1e-12 && Math.Abs(reIm[1] - 1.0) < 1e-12,
                "VNA-D2: magnitude 1 at 90 deg becomes real 0, imag 1", reIm[0] + "," + reIm[1]);

            // Real/imag must be copied, never transformed.
            VnaTraceParser.ToComplex(new[] { 3.0, 4.0 }, VnaDataMode.AsciiRealImag, out reIm, out problem);
            C(reIm[0] == 3.0 && reIm[1] == 4.0, "VNA-D2: real/imag data passes through untouched");

            // ---------- binary ----------
            byte[] f32 = new byte[8];
            Array.Copy(BitConverter.GetBytes(0.5f), 0, f32, 0, 4);
            Array.Copy(BitConverter.GetBytes(-0.25f), 0, f32, 4, 4);
            double[] bin;
            C(VnaTraceParser.FromBinaryBlock(f32, VnaDataMode.BinaryRealImagFloat32, out bin, out problem)
                && Math.Abs(bin[0] - 0.5) < 1e-6 && Math.Abs(bin[1] + 0.25) < 1e-6,
                "VNA-D3: a float32 block decodes to the right real/imag pair");

            byte[] odd = new byte[6];
            C(!VnaTraceParser.FromBinaryBlock(odd, VnaDataMode.BinaryRealImagFloat32, out bin, out problem),
                "VNA-D3: a block that is not a whole number of floats is refused", problem);

            byte[] nan = new byte[8];
            Array.Copy(BitConverter.GetBytes(float.NaN), 0, nan, 0, 4);
            C(!VnaTraceParser.FromBinaryBlock(nan, VnaDataMode.BinaryRealImagFloat32, out bin, out problem)
                && problem.IndexOf("not finite", StringComparison.Ordinal) >= 0,
                "VNA-D3: a non-finite sample is a transfer fault, not a value to plot", problem);

            // ---------- THE staleness test ----------
            //
            // First: do it WRONG on purpose -- INIT then FETCH with no wait --
            // and show the trace is stale. Without this control the next test
            // proves nothing.
            var wrong = new FakeVna();
            var wrongClient = new ScpiInstrumentClient(wrong);
            wrongClient.Write("INIT:IMM");
            string staleText = wrongClient.Query("CALC:DATA? SDATA");
            int stalePairs;
            double[] stale = VnaTraceParser.ParseAsciiPairs(staleText, out stalePairs, out problem);
            C(wrong.TraceGeneration == 0 && Math.Abs(stale[0] - 0.50) < 1e-9,
                "VNA-D4: fetching before the sweep finishes returns the PREVIOUS sweep (the trap, reproduced)",
                "generation=" + wrong.TraceGeneration + " magnitude=" + stale[0].ToString("F3"));

            // Now the real runner: it must wait, so the number must be FRESH.
            var vna = new FakeVna();
            var client = new ScpiInstrumentClient(vna);
            var request = new VnaSweepRequest
            {
                StartHz = 2.0e9, StopHz = 3.0e9, Points = 5, MeasurementName = "CH1_S21"
            };
            VnaSweepResult result = VnaSweepRunner.Sweep(client, VnaDialect.KeysightEna(), request);
            C(result.Succeeded, "VNA-D4: the runner completes a sweep on a well-behaved instrument", result.Problem);
            if (result.Succeeded)
            {
                C(vna.SweepsCompleted == 1,
                    "VNA-D4: exactly one sweep was initiated and completed", vna.SweepsCompleted.ToString());
                C(Math.Abs(result.Trace.RealImag[0] - 0.51) < 1e-9,
                    "VNA-D4: the runner's trace is FRESH (magnitude 0.51), not the previous sweep",
                    result.Trace.RealImag[0].ToString("F4"));

                // Order matters: INIT must come before *OPC?, and *OPC? before the fetch.
                int iInit = -1, iOpc = -1, iFetch = -1;
                for (int i = 0; i < client.Log.Count; i++)
                {
                    if (client.Log[i].EndsWith("INIT:IMM")) iInit = i;
                    if (client.Log[i].EndsWith("*OPC?")) iOpc = i;
                    if (client.Log[i].IndexOf("CALC:DATA?", StringComparison.Ordinal) > 0) iFetch = i;
                }
                C(iInit >= 0 && iInit < iOpc && iOpc < iFetch,
                    "VNA-D4: the wire order is INIT -> *OPC? -> FETCH", iInit + "," + iOpc + "," + iFetch);

                C(result.Trace.Points == 5 && Math.Abs(result.Trace.FreqHz[0] - 2e9) < 1
                    && Math.Abs(result.Trace.FreqHz[4] - 3e9) < 1,
                    "VNA-D5: the frequency axis is derived from what the instrument read back",
                    result.Trace.Points + " points");
            }

            // ---------- clamping vs. lying ----------
            //
            // Two different behaviours, and the runner must treat them differently:
            //   CLAMPED: the instrument reports fewer points than asked AND sends
            //            that many. That is a real 3-point sweep -- believe it.
            //   LYING:   the instrument reports N points but sends M < N. That is
            //            a failed transfer -- refuse it.
            var clampVna = new FakeVna { Points = 5, MaxPoints = 3 };
            var clampClient = new ScpiInstrumentClient(clampVna);
            VnaSweepResult clampRes = VnaSweepRunner.Sweep(clampClient, VnaDialect.KeysightEna(),
                new VnaSweepRequest { StartHz = 2e9, StopHz = 3e9, Points = 5 });
            C(clampRes.Succeeded && clampRes.Trace.Points == 3,
                "VNA-D5: an instrument that clamped to 3 points is BELIEVED -- its own read-back is the axis",
                clampRes.Problem);

            // The lying instrument: reports 5, sends 3. Must be refused, and the
            // message must name both numbers.
            var liar = new FakeVna { Points = 5, ShortenPayloadTo = 3 };
            var liarClient = new ScpiInstrumentClient(liar);
            VnaSweepResult liarRes = VnaSweepRunner.Sweep(liarClient, VnaDialect.KeysightEna(),
                new VnaSweepRequest { StartHz = 2e9, StopHz = 3e9, Points = 5 });
            C(!liarRes.Succeeded
                && liarRes.Problem.IndexOf("3", StringComparison.Ordinal) >= 0
                && liarRes.Problem.IndexOf("5", StringComparison.Ordinal) >= 0,
                "VNA-D5: an instrument that promises 5 points and sends 3 is REFUSED with both numbers", liarRes.Problem);

            // ---------- an error in the queue stops the sweep ----------
            var errVna = new FakeVna();
            var errClient = new ScpiInstrumentClient(errVna);
            errVna.ErrorCode = -113;
            VnaSweepResult errRes = VnaSweepRunner.Sweep(errClient, VnaDialect.KeysightEna(),
                new VnaSweepRequest { StartHz = 2e9, StopHz = 3e9, Points = 5 });
            C(!errRes.Succeeded && errRes.Problem.IndexOf("-113", StringComparison.Ordinal) >= 0,
                "VNA-D6: an instrument error queue entry stops the sweep and names the code", errRes.Problem);

            // ---------- building an S-parameter set honestly ----------
            var trace = new VnaTrace
            {
                FreqHz = new[] { 1e9, 2e9 },
                RealImag = new[] { 0.5, 0.0, 0.25, 0.1 },
                WasMagPhase = false
            };
            trace.Provenance.Add("test");
            string why;
            SParameterSet twoPort = VnaSweepRunner.ToSParameterSet(trace, 2, 1, 2, "CH1_S21", out why);
            C(twoPort != null && twoPort.S[0, 1, 0] == new System.Numerics.Complex(0.5, 0.0),
                "VNA-D7: the trace lands in S21 (to-port 2, from-port 1)");
            C(double.IsNaN(twoPort.S[0, 0, 0].Real),
                "VNA-D7: an UNMEASURED S-parameter is NaN, not zero -- zero S11 would be a perfect match");
            C(twoPort.Comment.IndexOf("NaN, not zero", StringComparison.Ordinal) >= 0,
                "VNA-D7: the comment states the NaN convention so a reader is not surprised");
        }
    }
}
