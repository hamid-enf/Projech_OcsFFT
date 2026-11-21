// =====================================================================
// ENF OcsFFT — Core / Automation / ScriptHost.cs
// ---------------------------------------------------------------------------
// R178 (E3.7): the in-app script host — the last open generation gap
// (G13 / domain D4 / roadmap 3.7): DRIVE INSTRUMENTS, AUTOMATE CAPTURES
// from inside the app. The script language is C# itself, compiled at
// run time with the IN-BOX CSharpCodeProvider (csc, C# 5) — zero NuGet
// by the standing Phase-1 rule; the WaveForms-class editors ship JS or
// Python via bundled engines we deliberately do not take as binaries,
// and C# is this product's own tongue. HONEST LIMITS, documented: the
// in-box compiler speaks C# 5 — no string interpolation, no
// null-conditional operators; scripts run IN-PROCESS, FULL TRUST (it
// is the user's own machine — the same trust every local tool earns).
//
// THE API (IScriptApi — the script's whole world, the 'app' argument):
//   app.Log(text)              one line to the output pane
//   app.Scpi(command)          drive the instrument through the SAME
//                              ScpiEngine the console speaks (queries
//                              return the response string; commands
//                              return null — the engine NEVER throws)
//   app.Sleep(milliseconds)    wait, Stop-aware (50 ms slices)
//   app.StopRequested          true after the Stop button
//
// THE SKELETON (ComposeSource): the user source becomes the BODY of
//   public static class UserScript { public static void Run(IScriptApi app)
//   { #line 1 "script" <body> #line hidden } }
// The '#line 1 "script"' directive makes the COMPILER ITSELF report
// USER line numbers in every compile error — the mapping is the
// compiler's job, not ours (PrefixLines is the cross-check pin).
//
// THE GUARD (GuardedApi): the host wraps the app-provided API so every
// implementation inherits the contract — StopRequested is checked
// BEFORE every Log/Scpi (a set flag cancels at the next call, throwing
// ScriptCancelledException -> outcome Cancelled), Log normalizes null
// to the empty string, Sleep runs in 50 ms slices with a check before
// each slice (non-positive Sleep returns immediately).
//
// HONESTY RULES: compile errors are reported VERBATIM with user line
// and column numbers, never swallowed; a runtime exception is reported
// as "TypeFullName: message"; cancellation is a first-class outcome,
// not an error; the outcome NEVER throws — argument problems excepted
// (a null api is a programmer error). Small custom UIs stay parked
// (a documented later round: the api grows an AddPanel surface).
//
// THREADING: Run() executes the script SYNCHRONOUSLY on the calling
// thread — the App runs it on a worker thread (the R75 doctrine: the
// UI never freezes) and marshals Log to the UI thread; ScpiEngine stays
// single-threaded BY CONTRACT (R116) — the App's Scpi implementation
// marshals onto the engine's UI thread and blocks the script until it
// returns. The mirror (mirror_r178.py, 17/17) pinned everything
// around the compile; the REAL compiles are the self-test's job.
// =====================================================================

#if !NET10_0_OR_GREATER
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;

namespace Enf.OcsFFT.Core.Automation
{
    /// <summary>The script's whole world: logging, the SCPI surface,
    /// waiting and the stop flag. Implemented by the App (over the
    /// ScpiEngine) and by the self-test fakes.</summary>
    public interface IScriptApi
    {
        /// <summary>Write one line to the output. Never throws.</summary>
        void Log(string text);

        /// <summary>Execute one SCPI command line through the engine.
        /// Returns the response text for queries, null for commands —
        /// the engine NEVER throws (errors queue in SYSTem:ERRor?).</summary>
        string Scpi(string command);

        /// <summary>Wait the given milliseconds (the guard slices it
        /// into Stop-aware 50 ms pieces).</summary>
        void Sleep(int milliseconds);

        /// <summary>True after the user pressed Stop.</summary>
        bool StopRequested { get; }
    }

    /// <summary>Thrown by the guard when the user stopped the script —
    /// unwound by the host into the Cancelled outcome (never an error).</summary>
    public sealed class ScriptCancelledException : Exception
    {
        public ScriptCancelledException() : base("the script was stopped by the user") { }
    }

    /// <summary>How a script run ended.</summary>
    public enum ScriptStatus
    {
        /// <summary>The body ran to completion.</summary>
        Ok,
        /// <summary>The source did not compile (errors reported verbatim).</summary>
        CompileError,
        /// <summary>The body threw (the exception is reported).</summary>
        RuntimeError,
        /// <summary>The user pressed Stop (or the flag was set).</summary>
        Cancelled
    }

    /// <summary>The result of one script run.</summary>
    public sealed class ScriptOutcome
    {
        public readonly ScriptStatus Status;
        /// <summary>Null for Ok and Cancelled; the formatted compile
        /// errors or "TypeFullName: message" otherwise.</summary>
        public readonly string Error;
        /// <summary>Wall-clock run duration in seconds (>= 0).</summary>
        public readonly double DurationSeconds;

        public ScriptOutcome(ScriptStatus status, string error, double durationSeconds)
        {
            Status = status;
            Error = error;
            DurationSeconds = durationSeconds;
        }
    }

    /// <summary>Compiles and runs user scripts against an IScriptApi.</summary>
    public static class ScriptHost
    {
        /// <summary>The number of lines ComposeSource puts before the
        /// user body (the body starts on composed line PrefixLines + 1;
        /// the '#line 1' directive makes the compiler report user lines
        /// directly — this constant is the cross-check pin).</summary>
        public const int PrefixLines = 12;

        /// <summary>R108 (S17a2-08): the assembly ledger — every
        /// SUCCESSFUL compile loads a fresh assembly the in-box CodeDom
        /// compiler can NEVER unload (a Framework platform fact; there
        /// are no collectible contexts there). The count is the honest
        /// meter (the ForeignDatagrams pattern): the Script Lab reports
        /// it with the platform truth instead of letting the growth
        /// stay silent. A compile error creates no assembly and never
        /// moves the count.</summary>
        public static long RunCount
        {
            get { return System.Threading.Interlocked.Read(ref _runCount); }
        }
        private static long _runCount;

        private const string Prefix =
            "// ENF Instrument Studio script - compiled and run in-process by ScriptHost (R178).\n"
            + "// The script language is C# 5 (the in-box compiler): no string\n"
            + "// interpolation, no null-conditional operators. The app argument\n"
            + "// of Run is the IScriptApi surface (Log / Scpi / Sleep / StopRequested).\n"
            + "using System;\n"
            + "using Enf.OcsFFT.Core.Automation;\n"
            + "\n"
            + "public static class UserScript\n"
            + "{\n"
            + "    public static void Run(IScriptApi app)\n"
            + "    {\n"
            + "#line 1 \"script\"\n";

        private const string Suffix = "\n#line hidden\n    }\n}\n";

        /// <summary>Wrap the user source in the runnable skeleton. The
        /// body is embedded VERBATIM (no normalization).</summary>
        public static string ComposeSource(string userSource)
        {
            return Prefix + (userSource ?? "") + Suffix;
        }

        /// <summary>Format the compile errors (user line/col, number,
        /// text — one per line, in collection order, warnings skipped).</summary>
        public static string FormatErrors(
            System.CodeDom.Compiler.CompilerErrorCollection errors)
        {
            if (errors == null) throw new ArgumentNullException("errors");
            var fatal = new List<System.CodeDom.Compiler.CompilerError>();
            foreach (System.CodeDom.Compiler.CompilerError error in errors)
            {
                if (!error.IsWarning) fatal.Add(error);
            }
            var lines = new List<string>();
            lines.Add("compile failed - " + fatal.Count.ToString(CultureInfo.InvariantCulture)
                + " error(s):");
            foreach (System.CodeDom.Compiler.CompilerError error in fatal)
            {
                lines.Add("line " + error.Line.ToString(CultureInfo.InvariantCulture)
                    + " col " + error.Column.ToString(CultureInfo.InvariantCulture)
                    + ": " + error.ErrorNumber + ": " + error.ErrorText);
            }
            return string.Join("\n", lines.ToArray());
        }

        /// <summary>Compile the user source and run it synchronously
        /// against the api. NEVER throws for script problems — every
        /// failure is an honest outcome. (A null api is a programmer
        /// error and throws.)</summary>
        public static ScriptOutcome Run(string userSource, IScriptApi api)
        {
            if (api == null) throw new ArgumentNullException("api");
            Stopwatch watch = Stopwatch.StartNew();

            System.CodeDom.Compiler.CompilerResults results;
            using (var provider = new Microsoft.CSharp.CSharpCodeProvider(
                new Dictionary<string, string>
                {
                    { "CompilerVersion", "v4.0" }
                }))
            {
                var parameters = new System.CodeDom.Compiler.CompilerParameters();
                parameters.GenerateInMemory = true;
                parameters.GenerateExecutable = false;
                parameters.TreatWarningsAsErrors = false;
                parameters.ReferencedAssemblies.Add("System.dll");
                parameters.ReferencedAssemblies.Add("System.Core.dll");
                parameters.ReferencedAssemblies.Add(typeof(ScriptHost).Assembly.Location);
                results = provider.CompileAssemblyFromSource(parameters,
                    ComposeSource(userSource));
            }

            if (results.Errors.HasErrors)
            {
                return new ScriptOutcome(ScriptStatus.CompileError,
                    FormatErrors(results.Errors), watch.Elapsed.TotalSeconds);
            }

            // R108 (S17a2-08): the ledger ticks here and only here — this
            // run loaded an assembly the process will hold forever.
            System.Threading.Interlocked.Increment(ref _runCount);

            Type scriptType = results.CompiledAssembly.GetType("UserScript");
            if (scriptType == null)
            {
                return new ScriptOutcome(ScriptStatus.RuntimeError,
                    "System.InvalidOperationException: the compiled script declares no UserScript type",
                    watch.Elapsed.TotalSeconds);
            }
            System.Reflection.MethodInfo run = scriptType.GetMethod("Run",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (run == null)
            {
                return new ScriptOutcome(ScriptStatus.RuntimeError,
                    "System.InvalidOperationException: the compiled script declares no Run(IScriptApi) method",
                    watch.Elapsed.TotalSeconds);
            }

            IScriptApi guarded = new GuardedApi(api);
            try
            {
                run.Invoke(null, new object[] { guarded });
                return new ScriptOutcome(ScriptStatus.Ok, null, watch.Elapsed.TotalSeconds);
            }
            catch (System.Reflection.TargetInvocationException ex)
            {
                if (ex.InnerException is ScriptCancelledException)
                {
                    return new ScriptOutcome(ScriptStatus.Cancelled, null,
                        watch.Elapsed.TotalSeconds);
                }
                Exception inner = ex.InnerException ?? ex;
                return new ScriptOutcome(ScriptStatus.RuntimeError,
                    inner.GetType().FullName + ": " + inner.Message,
                    watch.Elapsed.TotalSeconds);
            }
            catch (Exception ex)
            {
                return new ScriptOutcome(ScriptStatus.RuntimeError,
                    ex.GetType().FullName + ": " + ex.Message,
                    watch.Elapsed.TotalSeconds);
            }
        }

        /// <summary>The host-side guard: every implementation inherits
        /// the cancellation contract, the null normalization and the
        /// Stop-aware sleep slicing.</summary>
        private sealed class GuardedApi : IScriptApi
        {
            private readonly IScriptApi _inner;

            public GuardedApi(IScriptApi inner)
            {
                _inner = inner;
            }

            public bool StopRequested
            {
                get { return _inner.StopRequested; }
            }

            public void Log(string text)
            {
                if (_inner.StopRequested) throw new ScriptCancelledException();
                _inner.Log(text ?? "");
            }

            public string Scpi(string command)
            {
                if (_inner.StopRequested) throw new ScriptCancelledException();
                return _inner.Scpi(command ?? "");
            }

            public void Sleep(int milliseconds)
            {
                int remaining = milliseconds;
                while (remaining > 0)
                {
                    if (_inner.StopRequested) throw new ScriptCancelledException();
                    int slice = Math.Min(50, remaining);
                    _inner.Sleep(slice);
                    remaining -= slice;
                }
            }
        }
    }
}
#endif   // R282at-B38: the in-box CodeDom compiler does not exist on .NET — the Script Lab feature-flags off in migration stage A (docs/MIGRATION_NET10.md)
