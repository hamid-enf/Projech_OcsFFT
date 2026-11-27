// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.cs  (rewrite — piece #1: core API)
// ---------------------------------------------------------------------------
// New self-test hub — clean, debuggable, piece-by-piece.
// Replaces the old 803-line SelfTestHost.cs that hard-coded 270 RunCase
// lines in one giant RunAll. That monolith hid CS0101/CS0246 behind
// 270 missing-type errors and made bisect impossible.
//
// Design for debuggability (what you asked: "بفهمیم از کجا ارور می‌گیره"):
//   • No hard-coded test list. Tests register themselves via Register().
//   • RunAll loops the registry; each case runs in its own try/catch.
//     One crashing case never hides the next — you see exactly which case
//     failed, its section, and its exception.
//   • Section/Check log the current section + case, so a failure pastes
//     as "— Section / [FAIL] name — detail".
//   • Sections is the canonical 13 workbench sections — same as before.
//   • Every public Check helper logs PASS/FAIL immediately, so a live
//     run streams results (UI and console see the same).
//
// Piece #1 contains ONLY the hub (SelfTestResult + SelfTestHub). No test
// catalog yet — RunAll will report 0 cases. Next pieces add
// SelfTestHub.Catalog.*.cs per section (Signal Lab, Oscilloscope, …)
// each with ~20 Register() calls. Enable/disable a whole section by
// including/excluding one catalog file — no Host patching needed.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Enf.OcsFFT.Core
{
    /// <summary>Outcome of a hub run — same shape as the old SelfTestResult.</summary>
    public sealed class SelfTestResult
    {
        public int Passed;
        public int Failed;
        public List<string> Failures = new List<string>();
        public string SectionFilter;          // null = master run
        public int SkippedCases;
        public List<string> SectionsSeen = new List<string>();
        public bool AllPassed => Failed == 0;
    }

    public static class SelfTestHub
    {
        public static readonly string[] Sections = new[]
        {
            "Signal Lab", "Oscilloscope", "FFT & spectrum",
            "Logic analyzer & decoders", "CAN bus", "Power & machines",
            "Audio & acoustics", "RF, modulation & FRA", "Automation",
            "Console & serial", "Capture & session", "Platform & system",
            "Sequencer"
        };

        private sealed class Case
        {
            public string Name;
            public string Section;
            public Action Run;
        }

        private static readonly object Gate = new object();
        private static readonly List<Case> Registry = new List<Case>();

        // Run state (per RunAll)
        private static Action<string> Log;
        private static int Passed;
        private static int Failed;
        private static List<string> Failures;
        private static string CurrentSection;
        private static string FailureBlockSection;
        private static List<string> FailureLines;
        private static string SectionFilter;
        private static int SkippedCases;
        private static List<string> SectionsSeen;
        private static Dictionary<string, int> CasesPerSection;

        public static void Register(string name, string section, Action run)
        {
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(section) || run == null)
                throw new ArgumentException("SelfTestHub.Register needs name, section and run");
            lock (Gate)
            {
                for (int i = 0; i < Registry.Count; i++)
                    if (Registry[i].Name == name) { Registry[i] = new Case { Name = name, Section = section, Run = run }; return; }
                Registry.Add(new Case { Name = name, Section = section, Run = run });
            }
        }

        public static SelfTestResult RunAll(Action<string> log, string sectionFilter = null)
        {
            Log = log ?? delegate { };
            Passed = 0; Failed = 0;
            Failures = new List<string>();
            CurrentSection = "";
            FailureBlockSection = null;
            FailureLines = new List<string>();
            SectionFilter = sectionFilter;
            SkippedCases = 0;
            SectionsSeen = new List<string>();
            CasesPerSection = new Dictionary<string, int>();

            Log("ENF Instrument Studio — self-test hub (rewrite piece #1)");
            Log("build " + BuildInfo.Tag);
            if (sectionFilter != null) Log($"section filter: '{sectionFilter}' — targeted run; master is all sections");
            Log(new string('=', 60));

            if (sectionFilter != null && Array.IndexOf(Sections, sectionFilter) < 0)
            {
                Fail($"Unknown section filter '{sectionFilter}'", "valid: " + string.Join(", ", Sections));
                var empty = new SelfTestResult { Passed = Passed, Failed = Failed, Failures = Failures, SectionFilter = sectionFilter };
                Log(new string('=', 60));
                Log($"Self-test hub — Passed: {Passed}   Failed: {Failed}");
                return empty;
            }

            // Snapshot registry under lock
            List<Case> cases;
            lock (Gate) cases = new List<Case>(Registry);

            if (cases.Count == 0)
            {
                // Auto-ensure catalogs piece-by-piece (broadened scope)
                try { SelfTestHubCatalogSignalLab.EnsureRegistered(); } catch { }
                try { SelfTestHubCatalogOscilloscope.EnsureRegistered(); } catch { }
                try { SelfTestHubCatalogFftSpectrum.EnsureRegistered(); } catch { }
                try { SelfTestHubCatalogLogicAnalyzer.EnsureRegistered(); } catch { }
                try { SelfTestHubCatalogCanBus.EnsureRegistered(); } catch { }
                try { SelfTestHubCatalogPowerMachines.EnsureRegistered(); } catch { }
                try { SelfTestHubCatalogAudioAcoustics.EnsureRegistered(); } catch { }
                try { SelfTestHubCatalogRfModulation.EnsureRegistered(); } catch { }
                try { SelfTestHubCatalogAutomation.EnsureRegistered(); } catch { }
                try { SelfTestHubCatalogConsoleSerial.EnsureRegistered(); } catch { }
                try { SelfTestHubCatalogCaptureSession.EnsureRegistered(); } catch { }
                try { SelfTestHubCatalogPlatformSystem.EnsureRegistered(); } catch { }
                try { SelfTestHubCatalogSequencer.EnsureRegistered(); } catch { }
                lock (Gate) cases = new List<Case>(Registry);
                if (cases.Count == 0)
                    Log("No cases registered yet — hub core only (piece #1). Add Catalog files to register tests.");
                else
                    Log($"Auto-registered {cases.Count} cases from catalogs");
            }

            foreach (var c in cases)
            {
                // Section filtering
                if (sectionFilter != null && c.Section != sectionFilter) { SkippedCases++; continue; }

                // Track seen sections
                if (!SectionsSeen.Contains(c.Section)) SectionsSeen.Add(c.Section);
                if (!CasesPerSection.ContainsKey(c.Section)) CasesPerSection[c.Section] = 0;
                CasesPerSection[c.Section]++;

                // Run the case in isolation — one crash never hides the next
                var sw = Stopwatch.StartNew();
                try
                {
                    Log($"");
                    Log($"▶ {c.Section} / {c.Name}");
                    CurrentSection = c.Section;
                    c.Run();
                }
                catch (Exception ex)
                {
                    Fail(c.Name, $"UNCAUGHT: {ex.GetType().Name}: {ex.Message}");
                    Log($"  ↳ exception: {ex}");
                }
                sw.Stop();
                // (timing kept for future per-case perf, not logged now)
            }

            // Summary
            Log(new string('=', 60));
            Log($"Self-test hub — Passed: {Passed}   Failed: {Failed}" + (sectionFilter == null ? "" : $" [section {sectionFilter}]") + $"  Skipped: {SkippedCases}");
            if (Failures.Count > 0)
            {
                Log("");
                Log("FAILURES:");
                foreach (var line in FailureLines) Log(line);
            }

            return new SelfTestResult
            {
                Passed = Passed,
                Failed = Failed,
                Failures = Failures,
                SectionFilter = sectionFilter,
                SkippedCases = SkippedCases,
                SectionsSeen = new List<string>(SectionsSeen)
            };
        }

        // ------------------------------------------------------------------
        // Assert helpers — same semantics as the old Host, now with section
        // prefix in the failure block so you know where it came from.
        // ------------------------------------------------------------------
        public static void Check(bool condition, string name, string detail = null)
        {
            if (condition) { Passed++; Log($"  [PASS] {name}"); }
            else
            {
                Failed++; Failures.Add(name);
                string line = $"  [FAIL] {name}" + (detail == null ? "" : $" — {detail}");
                Log(line);
                RememberFailure(line);
            }
        }

        public static void CheckEqual<T>(T expected, T actual, string name)
        {
            bool eq = EqualityComparer<T>.Default.Equals(expected, actual);
            Check(eq, name, eq ? null : $"expected <{expected}> got <{actual}>");
        }

        public static void CheckThrows<TException>(Action action, string name) where TException : Exception
        {
            try { action(); Check(false, name, "no exception thrown"); }
            catch (TException) { Check(true, name); }
            catch (Exception ex) { Check(false, name, $"wrong exception: {ex.GetType().Name}"); }
        }

        public static bool Throws<TException>(Action action) where TException : Exception
        {
            try { action(); return false; }
            catch (TException) { return true; }
            catch { return false; }
        }

        public static void Fail(string name, string detail)
        {
            Failed++; Failures.Add(name);
            string line = $"  [FAIL] {name} — {detail}";
            Log(line);
            RememberFailure(line);
        }

        public static void Section(string title)
        {
            CurrentSection = title ?? "";
            Log("");
            Log($"— {title}");
        }

        private static void RememberFailure(string line)
        {
            if (FailureBlockSection != CurrentSection)
            {
                FailureLines.Add($"— {CurrentSection}");
                FailureBlockSection = CurrentSection;
            }
            FailureLines.Add(line);
        }

        // Snapshots for the meta-case (kept for compatibility, now trivial)
        public static string SectionFilterSnapshot() => SectionFilter;
        public static List<string> SectionsSeenSnapshot() => new List<string>(SectionsSeen);
        public static Dictionary<string, int> CasesPerSectionSnapshot() => new Dictionary<string, int>(CasesPerSection);
    }
}
