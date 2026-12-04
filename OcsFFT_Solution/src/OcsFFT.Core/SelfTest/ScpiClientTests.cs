// =====================================================================
// ENF OcsFFT — Core / SelfTest / ScpiClientTests.cs
// ---------------------------------------------------------------------
// The tests that matter here are the ones where the instrument lies, is
// late, or closes halfway. A client tested only against a well-behaved
// fake proves that the happy path compiles.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Text;
using Enf.OcsFFT.Core.Automation;

namespace Enf.OcsFFT.Core
{
    internal static class ScpiClientTests
    {
        /// <summary>
        /// A scriptable instrument. It can be told to answer late, to answer
        /// nothing, to close, or to report an error code.
        /// </summary>
        private sealed class FakeInstrumentLink : IScpiLink
        {
            public readonly List<string> Sent = new List<string>();
            private readonly Queue<string> _pending = new Queue<string>();
            private readonly Queue<byte[]> _pendingBytes = new Queue<byte[]>();
            public int ErrorCode;
            public string ErrorText = "No error";
            /// <summary>Number of upcoming queries that answer nothing AT THE
            /// MOMENT of the read. This is what a timeout looks like: the
            /// instrument will answer, but not yet.</summary>
            public int SwallowNextQueries;
            /// <summary>The answer that was withheld, delivered later by
            /// <see cref="DeliverLateReply"/> -- modelling the instrument that
            /// finally got round to it while the app had moved on.</summary>
            public string StaleReply;
            public bool Closed;
            /// <summary>An answer that is owed but has not been released yet.</summary>
            public string Withheld;
            public bool IsOpen { get { return !Closed; } }

            /// <summary>The instrument finally answers its earlier question.
            /// Everything the app reads from now on belongs to the OLD command
            /// unless the client notices.</summary>
            public void DeliverLateReply()
            {
                if (Withheld != null) { StaleReply = Withheld; Withheld = null; }
            }

            public void Write(string text)
            {
                Sent.Add(text);
                if (Closed) throw new InvalidOperationException("the pipe is closed");
                if (text.EndsWith("?", StringComparison.Ordinal))
                {
                    if (SwallowNextQueries > 0)
                    {
                        SwallowNextQueries--;
                        // NOTHING is queued: at read time there is no answer.
                        // The reply is held and released later, which is exactly
                        // the asymmetry that makes a timeout dangerous.
                        Withheld = "LATE-ANSWER";
                        return;
                    }
                    if (text.IndexOf("ERR", StringComparison.OrdinalIgnoreCase) >= 0)
                        _pending.Enqueue(ErrorCode.ToString() + ",\"" + ErrorText + "\"");
                    else if (text.StartsWith("*IDN", StringComparison.OrdinalIgnoreCase))
                        _pending.Enqueue("ENF,Fake Instrument,0,1.0");
                    else
                        _pending.Enqueue("1.0E3");
                }
            }

            public string ReadLine()
            {
                if (Closed) return null;
                // A line read is always legal: the header line is queued BEFORE
                // the payload, so payload sitting in the pipe does not mean the
                // next read must be binary. Only the reverse would be a bug,
                // and ReadBytes reports it by returning null.
                if (_pending.Count > 0) return _pending.Dequeue();
                if (StaleReply != null)
                {
                    string s = StaleReply;
                    StaleReply = null;
                    return s;
                }
                return null;
            }

            public void PushBytes(byte[] data) { _pendingBytes.Enqueue(data); }

            /// <summary>Queue one header line, as the instrument would send
            /// before its binary payload.</summary>
            public void QueueHeaderLine(string line) { _pending.Enqueue(line); }

            public byte[] ReadBytes(int count)
            {
                if (_pendingBytes.Count == 0) return null;
                byte[] all = _pendingBytes.Dequeue();
                if (all.Length < count)
                {
                    byte[] shortData = new byte[all.Length];
                    Array.Copy(all, shortData, all.Length);
                    return shortData;
                }
                byte[] result = new byte[count];
                Array.Copy(all, result, count);
                return result;
            }

            public void Dispose() { Closed = true; }
        }

        private static void C(bool ok, string name, string detail = "")
        {
            SelfTestHost.Check(ok, name, detail);
        }

        public static void Run()
        {
            SelfTestHost.Section("SCPI client: drain, binary blocks, error queues, resource names");

            // ---------- resource names ----------
            ScpiResource ok = ScpiResource.Parse("TCPIP0::192.168.1.50::5025::SOCKET");
            C(ok.IsValid && ok.Host == "192.168.1.50" && ok.Port == 5025 && ok.IsSocket,
                "SCPI-R1: a raw-socket resource parses with its port", ok.Canonical());
            C(ok.Canonical() == "TCPIP0::192.168.1.50::5025::SOCKET",
                "SCPI-R1: the canonical form round-trips", ok.Canonical());

            ScpiResource noPort = ScpiResource.Parse("TCPIP0::host::SOCKET");
            C(!noPort.IsValid && noPort.Problem.IndexOf("must name its port", StringComparison.Ordinal) >= 0,
                "SCPI-R1: SOCKET without a port is REFUSED, not defaulted to 5025", noPort.Problem);

            ScpiResource vxi = ScpiResource.Parse("TCPIP0::192.168.1.50::INSTR");
            C(!vxi.IsValid && vxi.Problem.IndexOf("VISA runtime", StringComparison.Ordinal) >= 0,
                "SCPI-R1: a VXI-11 (::INSTR) resource is refused by name, not attempted", vxi.Problem);

            ScpiResource serial = ScpiResource.Parse("ASRL1::INSTR");
            C(!serial.IsValid && serial.InterfaceClass == "ASRL",
                "SCPI-R1: a serial resource names the missing VISA runtime", serial.Problem);

            C(!ScpiResource.Parse("").IsValid && !ScpiResource.Parse("nonsense").IsValid,
                "SCPI-R1: an empty string and an unknown class are both refused");

            // ---------- the drain rule ----------
            var link = new FakeInstrumentLink();
            var client = new ScpiInstrumentClient(link);
            C(client.Identify().IndexOf("ENF", StringComparison.Ordinal) >= 0,
                "SCPI-C1: *IDN? is answered", client.Identify());

            // A query whose answer has not arrived is a TIMEOUT: the client must
            // say so and mark the session, not return empty text.
            link.SwallowNextQueries = 1;
            bool threw = false;
            try { client.Query("MEAS:VOLT?"); }
            catch (ScpiInstrumentException ex)
            {
                threw = ex.Kind == ScpiErrorKind.Transport;
            }
            C(threw, "SCPI-C2: a query that times out throws instead of returning empty text");
            C(client.IsDesynchronized,
                "SCPI-C2: the session is marked desynchronized after the timeout");

            // The instrument answers the OLD question late. If the client reads
            // it as the answer to the NEXT question, every following reading is
            // shifted by one -- and each one still looks like a number.
            link.DeliverLateReply();
            string next = client.Query("MEAS:CURR?");
            C(next == "1.0E3",
                "SCPI-C2: the NEXT query discards the late reply instead of returning the previous command's answer", next);
            C(client.DrainCount == 1,
                "SCPI-C2: the discarded reply is COUNTED, so a shifted session is visible after the fact",
                client.DrainCount.ToString());
            C(!client.IsDesynchronized, "SCPI-C2: the session is back in step after the drain");

            // And the reverse: a timeout followed by a query with NOTHING waiting
            // means the old answer is still in flight. Reading now would answer
            // the wrong question, so the session must be declared unusable.
            var link5 = new FakeInstrumentLink();
            var client5 = new ScpiInstrumentClient(link5);
            link5.SwallowNextQueries = 1;
            try { client5.Query("A?"); } catch (ScpiInstrumentException) { }
            bool refused = false;
            try { client5.Query("B?"); }
            catch (ScpiInstrumentException ex) { refused = ex.Kind == ScpiErrorKind.Desynchronized; }
            C(refused,
                "SCPI-C2: after a timeout with NO stale reply waiting, the next query REFUSES rather than guessing");
            C(client5.IsDesynchronized,
                "SCPI-C2: the refused session stays marked until it is re-opened");

            // ---------- error queues ----------
            var link2 = new FakeInstrumentLink();
            var client2 = new ScpiInstrumentClient(link2);
            client2.RequireNoError("a clean set");
            C(true, "SCPI-C3: 0,\"No error\" is accepted as an empty queue");

            link2.ErrorCode = -113;
            link2.ErrorText = "Undefined header";
            bool commandError = false;
            try { client2.RequireNoError("BAD:COMMAND"); }
            catch (ScpiInstrumentException ex)
            {
                commandError = ex.IsCommandError && ex.ErrorCode == -113;
            }
            C(commandError, "SCPI-C3: a -113 (undefined header) is raised as a COMMAND error, named with its code");

            link2.ErrorCode = -222;
            link2.ErrorText = "Data out of range";
            ScpiInstrumentException exec = null;
            try { client2.RequireNoError("a set out of range"); }
            catch (ScpiInstrumentException ex) { exec = ex; }
            C(exec != null && exec.IsExecutionError && !exec.IsCommandError,
                "SCPI-C3: a -222 is an EXECUTION error, not a command error -- and both are told apart from a broken link");

            ScpiErrorEntry parsed = ScpiErrorEntry.Parse("-113,\"Undefined header\"");
            C(parsed.Code == -113 && parsed.Description == "Undefined header",
                "SCPI-C3: an error entry parses its code and quoted description", parsed.ToString());
            C(ScpiErrorEntry.Parse("0,\"No error\"").IsEmpty,
                "SCPI-C3: 0,\"No error\" is recognised as EMPTY rather than as error zero");

            // ---------- binary blocks ----------
            //
            // The codec reads the HEADER line, then exactly N bytes. A fake that
            // serves both from one queue gets the second read as a new line and
            // the block silently breaks -- so the fake models the two reads the
            // way a socket delivers them: header line, then raw payload.

            // A definite-length block whose payload CONTAINS newline bytes. This
            // is the case a line read truncates: the trace would be cut at a
            // sample that happens to equal 0x0A.
            byte[] payload = { 0x01, 0x0A, 0x02, 0x00, 0x0A, 0xFF };
            var blockLink = new FakeInstrumentLink();
            blockLink.QueueHeaderLine("#16");
            blockLink.PushBytes(payload);
            ScpiBlock b = ScpiBlockCodec.Read(blockLink);
            C(b.Status == ScpiBlockStatus.Definite && b.IsUsable && b.Data.Length == 6,
                "SCPI-B1: a definite-length block is read by LENGTH", b.Status + " " + b.Data.Length);
            C(b.Data[1] == 0x0A && b.Data[4] == 0x0A,
                "SCPI-B1: newline bytes inside the payload are DATA, not terminators -- the trace is not cut");
            C(b.DeclaredLength == 6 && b.LengthDigits == 1,
                "SCPI-B1: the declared length and its digit count are both reported");

            // Declared length above the cap: refused BEFORE allocation.
            var huge = new FakeInstrumentLink();
            huge.QueueHeaderLine("#9999999999");
            ScpiBlock hb = ScpiBlockCodec.Read(huge);
            C(hb.Status == ScpiBlockStatus.TooLarge,
                "SCPI-B2: a 999999999-byte declaration is refused BEFORE allocation", hb.WhyNotUsable());

            // A link that dies mid-payload must report truncation, not short data.
            var dying = new FakeInstrumentLink();
            // '#210' = two length digits, length 10 -- NOT '#110', which announces
            // ONE digit and therefore a length of 0. That mistake was mine: the
            // codec was right and the header was wrong.
            dying.QueueHeaderLine("#210");
            dying.PushBytes(new byte[] { 1, 2, 3 });        // only 3 of 10
            ScpiBlock tb = ScpiBlockCodec.Read(dying);
            C(tb.Status == ScpiBlockStatus.Truncated && !tb.IsUsable,
                "SCPI-B2: a link that closes mid-payload is TRUNCATED, never 'short but usable'", tb.WhyNotUsable());
            C(tb.WhyNotUsable().IndexOf("3 of 10", StringComparison.Ordinal) >= 0,
                "SCPI-B2: the truncation names how many bytes arrived of how many", tb.WhyNotUsable());

            // Text where a block was expected is named, not silently empty.
            var textLink = new FakeInstrumentLink();
            textLink.QueueHeaderLine("+1.0E3");
            ScpiBlock nb = ScpiBlockCodec.Read(textLink);
            C(nb.Status == ScpiBlockStatus.NotABlock && !nb.IsUsable,
                "SCPI-B2: a text reply to a block query is NotABlock, not empty data", nb.WhyNotUsable());

            // Encoding round-trip.
            byte[] rt = new byte[300];
            for (int i = 0; i < rt.Length; i++) rt[i] = (byte)(i & 0xFF);
            C(ScpiBlockCodec.Encode(rt) == "#3300",
                "SCPI-B3: encoding 300 bytes produces '#3300'", ScpiBlockCodec.Encode(rt));

            // ---------- a numeric answer that is not a number ----------
            var link4 = new FakeInstrumentLink();
            var client4 = new ScpiInstrumentClient(link4);
            bool badNumber = false;
            try { client4.QueryNumber("*IDN?"); }          // answers text
            catch (ScpiInstrumentException ex) { badNumber = ex.ErrorCode == -104; }
            C(badNumber, "SCPI-C4: a non-numeric answer to a numeric query is a -104 fault, not a zero");
        }
    }
}
