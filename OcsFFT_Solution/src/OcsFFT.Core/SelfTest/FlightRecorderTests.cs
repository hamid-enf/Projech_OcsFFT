// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / FlightRecorderTests.cs
// R284: pins the crash-surviving flight recorder (in-process laws; the
// "survives kill -9" proof needs a child process and lives in the harness).
// =====================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Enf.OcsFFT.Core.Diagnostics;

namespace Enf.OcsFFT.Core
{
    internal static class FlightRecorderTests
    {
        public static void Run()
        {
            SelfTestHost.Section("Flight recorder (the black box that survives a native crash)");

            // R682c: this case used to ASSUME a virgin recorder, which was
            // true only while nothing installed one. The app now installs
            // it at startup (R682, F8/X1), so running the self-test from
            // inside the app found Enabled already true -- and the old
            // Install then returned true without creating anything, so the
            // read a line later threw DirectoryNotFoundException. A test
            // that needs a precondition must ESTABLISH it, and a test that
            // borrows a process-wide singleton must give it back: the host
            // app's black box is handed back in the finally below, because
            // a self-test run must not leave the app flying without one.
            string hostDirectory = FlightRecorder.CurrentDirectory;     // null when off
            FlightRecorder.Shutdown();

            // never throws and never records while off
            FlightRecorder.Mark("before install", 1, 2);
            FlightRecorder.Mark(null);
            SelfTestHost.Check(!FlightRecorder.Enabled, "FlightRecorder: a Mark before Install is a silent no-op");

            string dir = Path.Combine(Path.GetTempPath(), "enf_flight_test_" + Guid.NewGuid().ToString("N"));
            try
            {
                SelfTestHost.Check(FlightRecorder.Install(dir) && FlightRecorder.Enabled, "FlightRecorder: Install creates flight.rec and turns recording on");
                string path = Path.Combine(dir, "flight.rec");

                FlightRecorder.Mark("run start", 7, 9, 1);
                FlightRecorder.Mark("stop", 0, 0, 1);
                FlightRecorder.Mark(new string('x', 200));                      // over-long text is truncated, never throws
                FlightRecorder.Mark("naive \u00e9\u4e2d text");                // non-ASCII is replaced, never throws
                FlightRecorder.Mark(null, 5, 6);                                // null text is allowed
                List<FlightRecord> r = FlightRecorder.Read(path, 0);
                SelfTestHost.Check(r.Count == 6 && r[1].Text == "run start" && r[1].A == 7 && r[1].B == 9 && r[1].Kind == 1,
                    "FlightRecorder: records round-trip (text, numbers, kind) in sequence order");
                SelfTestHost.Check(r[3].Text.Length == 40 && r[4].Text.IndexOf('?') >= 0, "FlightRecorder: long text is truncated to 40, non-ASCII becomes '?'");

                // concurrency: 8 threads x 500 marks, every record intact and sequences unique
                Thread[] ts = new Thread[8];
                for (int t = 0; t < ts.Length; t++)
                {
                    int id = t;
                    ts[t] = new Thread(delegate ()
                    {
                        for (int i = 0; i < 500; i++) FlightRecorder.Mark("t" + id, id, i);
                    });
                    ts[t].Start();
                }
                for (int t = 0; t < ts.Length; t++) ts[t].Join();
                List<FlightRecord> all = FlightRecorder.Read(path, 0);
                HashSet<long> seqs = new HashSet<long>();
                bool unique = true, intact = true;
                foreach (FlightRecord fr in all)
                {
                    if (!seqs.Add(fr.Seq)) unique = false;
                    if (fr.Text.StartsWith("t") && fr.Text.Length == 2 && fr.Text != "t" + fr.A) intact = false;
                }
                SelfTestHost.Check(unique && intact && all.Count == 4006,
                    "FlightRecorder: 4000 concurrent marks from 8 threads read back unique and intact (" + all.Count + " records)");

                // no lost sequence increments: 16 threads x 2000 marks must advance the sequence by EXACTLY 32000
                long before = FlightRecorder.Read(path, 1)[0].Seq;
                Thread[] t2 = new Thread[16];
                for (int k = 0; k < t2.Length; k++)
                {
                    t2[k] = new Thread(delegate () { for (int i = 0; i < 2000; i++) FlightRecorder.Mark("c"); });
                    t2[k].Start();
                }
                for (int k = 0; k < t2.Length; k++) t2[k].Join();
                long after = FlightRecorder.Read(path, 1)[0].Seq;
                SelfTestHost.Check(after - before == 32000, "FlightRecorder: 16 threads x 2000 marks advance the sequence by exactly 32000 (no lost increments)");

                // wrap: write well past the capacity — only the newest Capacity records remain, the last one is the newest
                for (int i = 0; i < FlightRecorder.Capacity + 1000; i++) FlightRecorder.Mark("wrap", i, 0);
                List<FlightRecord> w = FlightRecorder.Read(path, 0);
                SelfTestHost.Check(w.Count == FlightRecorder.Capacity && w[w.Count - 1].A == FlightRecorder.Capacity + 999,
                    "FlightRecorder: the ring wraps — exactly the newest " + FlightRecorder.Capacity + " breadcrumbs survive, newest last");
                SelfTestHost.Check(FlightRecorder.Read(path, 10).Count == 10, "FlightRecorder: Read(last) returns just the last N");

                // torn record: a slot whose tail does not match its head is dropped, never misread
                FlightRecorder.Shutdown();
                byte[] raw = File.ReadAllBytes(path);
                int slot = 5;
                int p = 64 + slot * FlightRecorder.RecordSize;
                raw[p + 88] ^= 0x5A;                                            // corrupt this slot's tail
                File.WriteAllBytes(path, raw);
                List<FlightRecord> torn = FlightRecorder.Read(path, 0);
                SelfTestHost.Check(torn.Count == FlightRecorder.Capacity - 1, "FlightRecorder: a torn record (head != tail) is dropped by the reader");
                SelfTestHost.Check(FlightRecorder.Dump(path, 3).Split('\n').Length >= 3, "FlightRecorder: Dump renders the last records as text");
                SelfTestHost.Check(!FlightRecorder.Enabled, "FlightRecorder: Shutdown turns recording off");
                FlightRecorder.Mark("after shutdown");                          // must stay a no-op
            }
            finally
            {
                FlightRecorder.Shutdown();
                try { Directory.Delete(dir, true); } catch (Exception) { }
                if (hostDirectory != null)
                {
                    FlightRecorder.Install(hostDirectory);   // give the app its black box back
                }
            }
        }
    }
}
