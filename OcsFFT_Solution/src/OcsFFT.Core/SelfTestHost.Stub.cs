// =====================================================================
// ENF OcsFFT — Core / SelfTestHost.Stub.cs
// ---------------------------------------------------------------------------
// Minimal stub so the solution builds when the real self-test tree
// (SelfTest/**) is excluded from Compile (user requested "no tests").
// The original SelfTestHost.cs and all *Tests.cs stay on disk, just not
// compiled. This stub exposes the same public surface that App /
// Transport / Licensing call (RegisterExternal, Sections, RunAll, Check
// family) as no-ops, so `dotnet build -c Release` succeeds without
// CS0101 / CS0246. Re-enable by removing the <Compile Remove="SelfTest/**">
// in OcsFFT.Core.csproj and deleting this file.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core
{
    public sealed class SelfTestResult
    {
        public int Passed;
        public int Failed;
        public List<string> Failures = new List<string>();
        public string SectionFilter;
        public int SkippedCases;
        public List<string> SectionsSeen = new List<string>();
        public bool AllPassed { get { return Failed == 0; } }
    }

    public static class SelfTestHost
    {
        public static readonly string[] Sections = new string[]
        {
            "Signal Lab", "Oscilloscope", "FFT & spectrum",
            "Logic analyzer & decoders", "CAN bus", "Power & machines",
            "Audio & acoustics", "RF, modulation & FRA", "Automation",
            "Console & serial", "Capture & session", "Platform & system",
            "Sequencer"
        };

        public static void RegisterExternal(string name, string section, Action run)
        {
            // no-op while self-test is disabled
        }

        public static SelfTestResult RunAll(Action<string> log, string sectionFilter = null)
        {
            if (log != null)
            {
                try { log("Self-test disabled — stub Host (SelfTest/** excluded from build)"); } catch { }
                if (sectionFilter != null)
                    try { log("  filter was: '" + sectionFilter + "'"); } catch { }
            }
            return new SelfTestResult
            {
                Passed = 0,
                Failed = 0,
                Failures = new List<string>(),
                SectionFilter = sectionFilter,
                SkippedCases = 0,
                SectionsSeen = new List<string>()
            };
        }

        public static void Check(bool condition, string name, string detail = null) { }
        public static void CheckEqual<T>(T expected, T actual, string name) { }
        public static void CheckThrows<TException>(Action action, string name) where TException : Exception { }
        public static bool Throws<TException>(Action action) where TException : Exception { try { action(); return false; } catch (TException) { return true; } catch { return false; } }
        public static void Fail(string name, string detail) { }
        public static void Section(string title) { }
        public static void Run() { }

        // Snapshots used by TestSectionMapTests (now excluded) — kept as stubs in case anything calls them
        public static string SectionFilterSnapshot() { return null; }
        public static List<string> SectionsSeenSnapshot() { return new List<string>(); }
        public static Dictionary<string, int> CasesPerSectionSnapshot() { return new Dictionary<string, int>(); }
        public static void RunCase(string name, Action run) { }
    }
}
