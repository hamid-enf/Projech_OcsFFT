// =====================================================================
// ENF OcsFFT — Core / SelfTest / VnaSweepTypeTests.cs
// ---------------------------------------------------------------------
// Round B. The runner used to build a LINEAR axis from start/stop/points,
// whatever the instrument was actually doing. On a log sweep that puts
// every interior point at the wrong frequency -- and the error is largest
// in the MIDDLE of the band, so the curve stays plausible.
//
// These tests drive the REAL VnaSweepRunner against a scripted instrument
// and check the trace's own frequencies, not the builder's helper.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Automation;

namespace Enf.OcsFFT.Core
{
    internal static class VnaSweepTypeTests
    {
        /// <summary>A instrument that answers by script: this is where the
        /// sweep type lives, so the runner must ASK rather than assume.</summary>
        private sealed class ScriptedVna : IScpiLink
        {
            public readonly List<string> Sent = new List<string>();
            private readonly Queue<string> _lines = new Queue<string>();
            private readonly Queue<byte[]> _bytes = new Queue<byte[]>();

            public double StartHz = 10e6;
            public double StopHz = 6e9;
            public int Points = 11;
            /// <summary>What the instrument says when asked for its sweep type.</summary>
            public string SweepTypeAnswer = "LIN";
            /// <summary>When false, the sweep-type query gets no answer at all --
            /// an older instrument, which must NOT be read as "linear".</summary>
            public bool AnswersSweepType = true;

            public bool IsOpen { get { return true; } }

            public void Write(string text)
            {
                Sent.Add(text);
                // A SCPI query is a command CONTAINING a '?', not one ENDING with
                // it: "CALC:DATA? SDATA" carries its parameter after the question
                // mark. Testing EndsWith("?") made this instrument answer nothing
                // to the trace fetch, the link then closed, and six assertions
                // failed with "the link closed while waiting for the answer to
                // 'CALC:DATA? SDATA'". The ENGINE was right and the double was
                // wrong -- the seventh time this session the test was the suspect
                // part rather than the code under test.
                if (text.IndexOf('?') < 0) return;

                if (text.StartsWith("*IDN", StringComparison.OrdinalIgnoreCase))
                { _lines.Enqueue("ENF,Scripted VNA,0,1.0"); return; }
                if (text.IndexOf("ERR", StringComparison.OrdinalIgnoreCase) >= 0)
                { _lines.Enqueue("0,\"No error\""); return; }
                if (text.StartsWith("*OPC", StringComparison.OrdinalIgnoreCase))
                { _lines.Enqueue("1"); return; }
                if (text.StartsWith("SENS:SWE:TYPE", StringComparison.OrdinalIgnoreCase))
                {
                    if (AnswersSweepType) _lines.Enqueue(SweepTypeAnswer);
                    return;   // no answer, no line: the client must cope
                }
                if (text.StartsWith("SENS:FREQ:STAR", StringComparison.OrdinalIgnoreCase))
                { _lines.Enqueue(StartHz.ToString("R", CultureInfo.InvariantCulture)); return; }
                if (text.StartsWith("SENS:FREQ:STOP", StringComparison.OrdinalIgnoreCase))
                { _lines.Enqueue(StopHz.ToString("R", CultureInfo.InvariantCulture)); return; }
                if (text.StartsWith("SENS:SWE:POIN", StringComparison.OrdinalIgnoreCase))
                { _lines.Enqueue(Points.ToString(CultureInfo.InvariantCulture)); return; }
                if (text.StartsWith("CALC:DATA", StringComparison.OrdinalIgnoreCase))
                {
                    // Interleaved real/imag ASCII, one point per pair. The values
                    // are irrelevant to this test: the axis is the subject.
                    var sb = new System.Text.StringBuilder();
                    for (int i = 0; i < Points; i++)
                    {
                        if (i > 0) sb.Append(',');
                        sb.Append("0.5,0.5");
                    }
                    _lines.Enqueue(sb.ToString());
                    return;
                }
                _lines.Enqueue("0");
            }

            public string ReadLine() { return _lines.Count > 0 ? _lines.Dequeue() : null; }
            public void PushBytes(byte[] b) { _bytes.Enqueue(b); }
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

        private static VnaSweepResult RunWith(string sweepTypeAnswer, bool answers, VnaSweepType desired = VnaSweepType.Unknown)
        {
            var link = new ScriptedVna { SweepTypeAnswer = sweepTypeAnswer, AnswersSweepType = answers };
            var client = new ScpiInstrumentClient(link);
            var request = new VnaSweepRequest
            {
                StartHz = link.StartHz,
                StopHz = link.StopHz,
                Points = link.Points,
                DesiredSweepType = desired
            };
            return VnaSweepRunner.Sweep(client, VnaDialect.KeysightEna(), request);
        }

        public static void Run()
        {
            SelfTestHost.Section("VNA sweep type: the axis follows the instrument, not a convention");

            // ---------- a LOG sweep must not get a linear axis ----------
            {
                VnaSweepResult r = RunWith("LOG", true);
                C(r.Succeeded, "sweeptype: a log sweep still completes", r.Problem);
                if (r.Succeeded)
                {
                    C(r.SweepType == VnaSweepType.Logarithmic,
                        "sweeptype: the result records that the instrument was LOGARITHMIC", r.SweepType.ToString());
                    C(r.AxisVerified, "sweeptype: and the axis is marked verified");

                    double[] f = r.Trace.FreqHz;
                    C(f.Length == 11, "sweeptype: all 11 points are present", f.Length + " points");
                    C(f[0] == 10e6 && f[10] == 6e9,
                        "sweeptype: the endpoints are exact");

                    // The distinguishing property: geometric, not arithmetic.
                    double r0 = f[1] / f[0];
                    bool geometric = true;
                    for (int i = 2; i < f.Length; i++)
                        if (Math.Abs(f[i] / f[i - 1] / r0 - 1.0) > 1e-9) { geometric = false; break; }
                    C(geometric, "sweeptype: the axis is GEOMETRIC -- every adjacent ratio is equal",
                        "ratio " + r0.ToString("F6", CultureInfo.InvariantCulture));

                    // Quantify the error a linear axis would have made: this is
                    // the number the old code was wrong by.
                    double worst = 0.0;
                    int worstAt = 0;
                    for (int i = 0; i < 11; i++)
                    {
                        double linear = 10e6 + (6e9 - 10e6) * i / 10.0;
                        double d = Math.Abs(linear - f[i]);
                        if (d > worst) { worst = d; worstAt = i; }
                    }
                    C(worst > 3.0e9,
                        "sweeptype: the old linear axis was ~3.3 GHz wrong at the middle of the band",
                        "worst " + (worst / 1e9).ToString("F2", CultureInfo.InvariantCulture)
                        + " GHz at point " + worstAt);
                }
            }

            // ---------- a LINEAR sweep still gets a linear axis ----------
            {
                VnaSweepResult r = RunWith("LIN", true);
                C(r.Succeeded && r.SweepType == VnaSweepType.Linear && r.AxisVerified,
                    "sweeptype: a linear sweep is recorded as linear and verified");
                if (r.Succeeded)
                {
                    double step = r.Trace.FreqHz[1] - r.Trace.FreqHz[0];
                    bool uniform = true;
                    for (int i = 2; i < r.Trace.FreqHz.Length; i++)
                        if (Math.Abs((r.Trace.FreqHz[i] - r.Trace.FreqHz[i - 1]) - step) > 1e-3)
                        { uniform = false; break; }
                    C(uniform, "sweeptype: and its axis really is uniform in Hz");
                }
            }

            // ---------- an instrument that will not say is NOT linear ----------
            // Two different things, deliberately two different outcomes:
            //   (a) the dialect HAS the command but the instrument does not
            //       answer -> the session is desynchronized, so the sweep is
            //       refused with the remedy named. Carrying on would read the
            //       next command's answer as this one's.
            //   (b) the dialect declares the family has no such command ->
            //       the sweep proceeds, and the axis is flagged UNVERIFIED.
            {
                VnaSweepResult silent = RunWith("LIN", false);
                C(!silent.Succeeded,
                    "sweeptype: an unanswered sweep-type query REFUSES the sweep "
                    + "(the session would be desynchronized)", silent.Problem);
                C(silent.Problem.IndexOf("SweepTypeSupported", StringComparison.Ordinal) >= 0,
                    "sweeptype: the refusal names the setting that accepts an unverified axis",
                    silent.Problem);
            }
            {
                var link = new ScriptedVna { AnswersSweepType = false };
                var client = new ScpiInstrumentClient(link);
                VnaDialect noType = VnaDialect.KeysightEna();
                noType.SweepTypeSupported = false;
                VnaSweepResult r = VnaSweepRunner.Sweep(client, noType, new VnaSweepRequest
                {
                    StartHz = link.StartHz, StopHz = link.StopHz, Points = link.Points
                });
                C(r.Succeeded, "sweeptype: a family with no sweep-type command still sweeps", r.Problem);
                C(!r.AxisVerified,
                    "sweeptype: but the axis is explicitly NOT verified -- silence is not a claim of linearity");
                C(r.SweepType == VnaSweepType.Unknown,
                    "sweeptype: and the type is Unknown, never guessed as Linear");
                bool said = false;
                for (int i = 0; i < r.Trace.Provenance.Count; i++)
                    if (r.Trace.Provenance[i].IndexOf("NOT verified", StringComparison.Ordinal) >= 0) { said = true; break; }
                C(said, "sweeptype: the provenance carries a warning that the axis is the LINEAR CONVENTION");
                if (r.Succeeded)
                {
                    double step = r.Trace.FreqHz[1] - r.Trace.FreqHz[0];
                    C(Math.Abs((r.Trace.FreqHz[2] - r.Trace.FreqHz[1]) - step) < 1e-3,
                        "sweeptype: the fallback axis is uniform, so its only flaw is that it is unverified");
                }
            }

            // ---------- SEGMENTED is refused, not fabricated ----------
            {
                VnaSweepResult r = RunWith("SEGM", true);
                C(!r.Succeeded,
                    "sweeptype: a SEGMENTED sweep is refused rather than given a fabricated uniform axis");
                C(r.Problem.IndexOf("SEGMENTED", StringComparison.OrdinalIgnoreCase) >= 0,
                    "sweeptype: and the refusal names segmentation and the remedy", r.Problem);
                C(r.Problem.IndexOf("CALC:DATA? FREQ", StringComparison.Ordinal) >= 0,
                    "sweeptype: the remedy is the command that reads the real point list", r.Problem);
            }

            // ---------- the parser never invents linearity ----------
            {
                C(VnaDialect.ParseSweepType("LIN") == VnaSweepType.Linear, "sweeptype: parses LIN");
                C(VnaDialect.ParseSweepType("lin") == VnaSweepType.Linear, "sweeptype: parsing is case-insensitive");
                C(VnaDialect.ParseSweepType("LOG") == VnaSweepType.Logarithmic, "sweeptype: parses LOG");
                C(VnaDialect.ParseSweepType("LOGF") == VnaSweepType.Logarithmic,
                    "sweeptype: parses LOGF (some families spell it so)");
                C(VnaDialect.ParseSweepType("SEGM") == VnaSweepType.Segmented, "sweeptype: parses SEGM");
                C(VnaDialect.ParseSweepType("0") == VnaSweepType.Linear, "sweeptype: parses numeric 0 as linear");
                C(VnaDialect.ParseSweepType("1") == VnaSweepType.Logarithmic, "sweeptype: parses numeric 1 as log");
                C(VnaDialect.ParseSweepType("2") == VnaSweepType.Segmented, "sweeptype: parses numeric 2 as segmented");
                C(VnaDialect.ParseSweepType("QUADRATIC") == VnaSweepType.Unknown,
                    "sweeptype: an unrecognised answer is UNKNOWN, not Linear");
                C(VnaDialect.ParseSweepType("") == VnaSweepType.Unknown,
                    "sweeptype: an empty answer is UNKNOWN, not Linear");
                C(VnaDialect.ParseSweepType(null) == VnaSweepType.Unknown,
                    "sweeptype: a null answer is UNKNOWN, not Linear");
            }

            // ---------- AxisFor: the geometry, directly ----------
            {
                double[] logAxis = VnaDialect.AxisFor(VnaSweepType.Logarithmic, 1e6, 1e9, 4);
                C(logAxis != null && logAxis.Length == 4
                    && logAxis[0] == 1e6 && logAxis[3] == 1e9,
                    "sweeptype: a 1 MHz-1 GHz log axis over 3 decades has exact endpoints");
                if (logAxis != null)
                {
                    C(Math.Abs(logAxis[1] - 1e7) < 1e-3 && Math.Abs(logAxis[2] - 1e8) < 1e-3,
                        "sweeptype: and its interior points ARE the decade boundaries (10, 100 MHz)",
                        logAxis[1].ToString("G6", CultureInfo.InvariantCulture) + " / "
                        + logAxis[2].ToString("G6", CultureInfo.InvariantCulture));
                }
                C(VnaDialect.AxisFor(VnaSweepType.Segmented, 1e6, 1e9, 4) == null,
                    "sweeptype: AxisFor(Segmented) is null -- it cannot be derived, and says so");
                C(VnaDialect.AxisFor(VnaSweepType.Unknown, 1e6, 1e9, 4) == null,
                    "sweeptype: AxisFor(Unknown) is null");
                C(VnaDialect.AxisFor(VnaSweepType.Logarithmic, 0.0, 1e9, 4) == null,
                    "sweeptype: a log axis from 0 Hz is null, not infinite");
            }
        }
    }
}
