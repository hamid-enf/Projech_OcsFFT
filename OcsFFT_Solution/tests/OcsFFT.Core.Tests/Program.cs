// =====================================================================
// ENF OcsFFT — Tests / Program.cs
// ---------------------------------------------------------------------------
// Thin console wrapper: runs the core self-test suite (the same code the
// app's Test button runs) and then the licensing/transport integration
// tests that must live outside Core (they reference those assemblies).
//
// Run: build, then run Enf.OcsFFT.Core.Tests.exe or tests\\run-tests.bat.
// Exit code 0 = green.
// =====================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Licensing;
using Enf.OcsFFT.Transport;

namespace Enf.OcsFFT.Core.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main(string[] args)
        {
            Console.WriteLine("ENF Instrument Studio — full test suite (core self-test + licensing/transport integration)");
            Console.WriteLine();

            // R248 (P1 UI): the ENF acquisition wire-protocol battery joins
            // the composed suite (same rule as the App: Core never references
            // Transport; the runner composes the assemblies).
            Enf.OcsFFT.Core.SelfTestHost.RegisterExternal(
                "Transport/ENF protocol (R248)", "Platform & system",
                EnfProtocolSelfTest.Run);
            Enf.OcsFFT.Core.SelfTestHost.RegisterExternal(
                "Transport/ENF device (R248)", "Platform & system",
                EnfDeviceSelfTest.Run);
            // R286: the simulated ENF board, in its own section -- the whole
            // point of that section is that checking the simulator does not
            // cost a 9,000-case master run.
            Enf.OcsFFT.Core.SelfTestHost.RegisterExternal(
                "Transport/simulated ENF board (R286)",
                Enf.OcsFFT.Core.SelfTestHost.SimulatedBoardSection,
                SimulatedEnfBoardSelfTest.Run);

            // R286 (his order): "--section <name>" runs ONE workbench section.
            // Unknown names are refused by the host itself (a filter that
            // matches nothing must never look like a pass).
            string sectionFilter = null;
            for (int i = 0; args != null && i < args.Length; i++)
            {
                if (string.Equals(args[i], "--section", StringComparison.OrdinalIgnoreCase)
                    && i + 1 < args.Length)
                {
                    sectionFilter = args[i + 1];
                }
                else if (args[i].StartsWith("--section=", StringComparison.OrdinalIgnoreCase))
                {
                    sectionFilter = args[i].Substring("--section=".Length);
                }
                else if (string.Equals(args[i], "--sim", StringComparison.OrdinalIgnoreCase))
                {
                    sectionFilter = Enf.OcsFFT.Core.SelfTestHost.SimulatedBoardSection;
                }
            }

            DisableConsoleQuickEdit();

            SelfTestResult core = SelfTestHost.RunAll(Console.WriteLine, sectionFilter);
            if (sectionFilter != null)
            {
                // A targeted run is the whole job: the runner's extra
                // integration cases describe plans/licensing/loopback, not the
                // section asked for, and running them would make the answer
                // ambiguous. Exit on the section's own verdict.
                Console.WriteLine();
                Console.WriteLine("Targeted section '" + sectionFilter + "' — Passed: "
                                  + core.Passed + "   Failed: " + core.Failed);
                return core.Failed == 0 ? 0 : 1;
            }

            try
            {
                Console.WriteLine("  [RUN] runner/planar re-arm API contract");
                Check(PlanarRearmApiContract.Verify(), "planar re-arm public snapshot token across assembly boundary");
                Console.WriteLine("  [RUN] runner/licensing integration");
                LicensingTests.Run();
                Console.WriteLine("  [RUN] runner/loopback integration");
                LoopbackTests.Run();
            }
            catch (Exception ex)
            {
                Fail("UNCAUGHT", ex.ToString());
            }

            Console.WriteLine(new string('=', 60));
            Console.WriteLine("Runner total  —   Passed: " + (core.Passed + _passed)
                              + "   Failed: " + (core.Failed + _failed)
                              + "   (core: Passed " + core.Passed + " / Failed " + core.Failed
                              + "   Integration: Passed " + _passed + " / Failed " + _failed + ")");
            return (core.Failed + _failed) == 0 ? 0 : 1;
        }

        // R143: a click into a Windows console (QuickEdit selection)
        // blocks Console.Write indefinitely -- the suite looks frozen
        // at whatever line was printing ("stops somewhere different
        // each time"). Disarm QuickEdit for this process; best-effort
        // only (a redirected run has no console mode to tame).
        private const int STD_INPUT_HANDLE = -10;
        private const uint ENABLE_QUICK_EDIT_MODE = 0x0040;
        private const uint ENABLE_EXTENDED_FLAGS = 0x0080;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GetStdHandle(int nStdHandle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetConsoleMode(IntPtr hConsoleHandle, out uint lpMode);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetConsoleMode(IntPtr hConsoleHandle, uint dwMode);

        private static void DisableConsoleQuickEdit()
        {
            try
            {
                IntPtr input = GetStdHandle(STD_INPUT_HANDLE);
                uint mode;
                if (input != IntPtr.Zero && GetConsoleMode(input, out mode))
                {
                    SetConsoleMode(input,
                        (mode & ~ENABLE_QUICK_EDIT_MODE) | ENABLE_EXTENDED_FLAGS);
                }
            }
            catch
            {
                // best effort -- headless/redirected runs land here
            }
        }

        // ------------------------------------------------------------------
        // Assert helpers for the integration classes below
        // ------------------------------------------------------------------
        public static void Check(bool condition, string name, string detail = null)
        {
            if (condition)
            {
                _passed++;
                Console.WriteLine("  [PASS] " + name);
            }
            else
            {
                _failed++;
                Console.WriteLine("  [FAIL] " + name + (detail == null ? "" : " — " + detail));
            }
        }

        public static void CheckEqual<T>(T expected, T actual, string name)
        {
            bool equal = EqualityComparer<T>.Default.Equals(expected, actual);
            Check(equal, name, equal ? null : "expected <" + expected + "> got <" + actual + ">");
        }

        public static void CheckThrows<TException>(Action action, string name) where TException : Exception
        {
            try
            {
                action();
                Check(false, name, "no exception thrown");
            }
            catch (TException)
            {
                Check(true, name);
            }
            catch (Exception ex)
            {
                Check(false, name, "wrong exception: " + ex.GetType().Name);
            }
        }

        public static void Fail(string name, string detail)
        {
            _failed++;
            Console.WriteLine("  [FAIL] " + name + " — " + detail);
        }

        public static void Section(string title)
        {
            Console.WriteLine();
            Console.WriteLine("— " + title);
        }
    }

    // ====================================================================
    // Licensing (integration)
    // ====================================================================
    internal static class LicensingTests
    {
        public static void Run()
        {
            Program.Section("Licensing");

            LicenseManager.Initialize(new FreeDefaultProvider(), false);
            Program.CheckEqual(Edition.Free, LicenseManager.CurrentEdition, "default provider is Free");
            Program.Check(LicenseManager.IsFeatureEnabled(FeatureId.SerialCore), "free tier: serial core on");
            Program.Check(LicenseManager.IsFeatureEnabled(FeatureId.SerialHexTools), "free tier: hex tools on");
            Program.Check(!LicenseManager.IsFeatureEnabled(FeatureId.SerialUnlimitedButtons), "free tier: unlimited buttons off");
            Program.Check(!LicenseManager.IsFeatureEnabled(FeatureId.FftAnalyzer), "free tier: FFT analyzer off");
            Program.Check(!LicenseManager.IsFeatureEnabled(FeatureId.EthernetTransport), "free tier: ethernet off");

            LicenseManager.ApplyProvider(new DevLicenseProvider());
            Program.CheckEqual(Edition.Pro, LicenseManager.CurrentEdition, "dev provider is Pro");
            Program.Check(LicenseManager.IsFeatureEnabled(FeatureId.FftAnalyzer), "pro tier: FFT analyzer on");
            Program.Check(LicenseManager.IsFeatureEnabled(FeatureId.EthernetTransport), "pro tier: ethernet on");

            // The dev master-switch only gates what the EDITION does not
            // carry. PluginExtensions is IN the Pro set (Edition.cs), so
            // with the Pro dev provider above the switch has no observable
            // gate and the old assertion could never hold (the stale-test
            // FAIL of the 2026-09-30 console run). Test the switch against
            // the Free provider, where the gate is real.
            LicenseManager.ApplyProvider(new FreeDefaultProvider());
            LicenseManager.SetDevUnlockAll(true);
            Program.Check(LicenseManager.IsFeatureEnabled(FeatureId.PluginExtensions), "dev unlock opens what the edition gates (Free + switch)");

            LicenseManager.SetDevUnlockAll(false);
            Program.Check(!LicenseManager.IsFeatureEnabled(FeatureId.PluginExtensions), "dev unlock off restores the gates");

            // Expired licence degrades to Free.
            var expired = new LicenseInfo
            {
                Edition = Edition.Pro,
                ExpiresUtc = DateTime.UtcNow.AddDays(-1)
            };
            Program.Check(expired.IsExpired, "expiry detected");
            Program.CheckEqual(Edition.Free, expired.EffectiveEdition, "expired degrades to Free");

            // Edition feature sets are supersets.
            foreach (FeatureId feature in EditionFeatures.For(Edition.Free))
            {
                Program.Check(EditionFeatures.Contains(Edition.Pro, feature), "pro ⊇ free: " + feature);
            }

            LicenseManager.Initialize(new DevLicenseProvider(), true);
        }
    }

    // ====================================================================
    // Loopback transport (integration)
    // ====================================================================
    internal static class LoopbackTests
    {
        public static void Run()
        {
            Program.Section("Loopback transport");

            var transport = new LoopbackTransport();
            transport.Greeting = "boot ok\r\n";
            transport.AddRule("AT", "OK\r\n");

            transport.Open();
            Program.Check(transport.IsOpen, "opens");

            // Greeting readable.
            var buffer = new byte[256];
            int n = transport.Read(buffer, 0, buffer.Length);
            Program.Check(Encoding.UTF8.GetString(buffer, 0, n) == "boot ok\r\n", "greeting on open");

            // Echo + rule response.
            byte[] sent = Encoding.UTF8.GetBytes("AT+RST\n");
            transport.Write(sent, 0, sent.Length);
            n = transport.Read(buffer, 0, buffer.Length);
            string echoed = Encoding.UTF8.GetString(buffer, 0, n);
            Program.Check(echoed == "AT+RST\nOK\r\n", "echo + auto-reply: " + echoed.Replace("\r", "\\r").Replace("\n", "\\n"));

            transport.Close();
            Program.Check(!transport.IsOpen, "closes");
            Program.Check(transport.BytesAvailable == 0, "close purges rx");

            // Reader-thread pattern: push from a writer thread, drain in batches.
            var pump = new LoopbackTransport();
            pump.Open();
            var writer = new Thread(delegate()
            {
                for (int i = 0; i < 100; i++)
                {
                    byte[] frame = Encoding.UTF8.GetBytes("frame-" + i + ";");
                    pump.Write(frame, 0, frame.Length);
                }
            });
            writer.Start();

            var received = new StringBuilder();
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            while (received.Length < "frame-0;".Length * 100 && stopwatch.ElapsedMilliseconds < 5000)
            {
                int count = pump.Read(buffer, 0, buffer.Length);
                if (count > 0) received.Append(Encoding.UTF8.GetString(buffer, 0, count));
                else Thread.Sleep(2);
            }
            writer.Join(2000);
            Program.Check(received.ToString().Contains("frame-99;"), "threaded echo drains fully");
        }
    }
}
