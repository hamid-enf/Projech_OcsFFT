// =====================================================================
// ENF OcsFFT — App / Services / FirewallHelper.cs
// ---------------------------------------------------------------------------
// R109 (S17d-04): the elevated firewall helper is a CHILD, not a windowed
// app. The old shape relaunched THE WHOLE APPLICATION elevated — a full
// WPF Application (config load, watchdogs, the splash) spun up for one
// COM call, and the helper path still showed the R282i-era modal boxes
// (dialogs a headless child has no right to show). The law:
// the helper branch (App.OnStartup) runs BEFORE any window exists, is
// UI-less on BOTH build targets — no dialogs, no window; the UAC
// prompt was Windows' own, back at the launch — does its one job
// through FirewallGate, writes an honest line to the app's log
// (best-effort; the child initialises nothing) and exits with a CODE:
//
//   0  the rule was added (scoped: ApplicationName = this exe,
//      RemoteAddresses = the board's address — the R282i/R86 laws ride)
//   2  bad port (not a parseable 1..65535)
//   3  missing or invalid board address — an any-host rule is REFUSED
//   4  the COM call failed (the reason is in the log; the parent's own
//      next Run QUERY — the un-elevated firewall check — tells the
//      user the truth)
// =====================================================================

using System;
using System.Globalization;
using System.IO;

namespace Enf.OcsFFT.App.Services
{
    /// <summary>The elevated helper: parse, scope, add, log, exit.</summary>
    public static class FirewallHelper
    {
        /// <summary>The rule was added (scoped to this app and the board).</summary>
        public const int ExitOk = 0;
        /// <summary>The port argument was not a parseable 1..65535.</summary>
        public const int ExitBadPort = 2;
        /// <summary>The board's address was missing or invalid (an
        /// any-host rule is refused — the R86 law).</summary>
        public const int ExitBadBoardAddress = 3;
        /// <summary>The COM call failed; the reason is in the log.</summary>
        public const int ExitRuleFailed = 4;

        /// <summary>The helper's whole life. Never touches a UI type;
        /// safe on the net10 build (no WPF dependency at all).</summary>
        public static int Run(string[] args)
        {
            int rulePort;
            if (args == null || args.Length < 2
                || !int.TryParse(args[1], NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out rulePort)
                || rulePort < 1 || rulePort > 65535)
            {
                LogHelperLine("ENF firewall helper: bad port '"
                    + (args != null && args.Length > 1 ? args[1] : "") + "'.");
                return ExitBadPort;
            }

            // R86 (S17d-01): the rule is SCOPED to the board's address —
            // a helper call without it REFUSES (never an any-host rule).
            string boardIp = args.Length >= 3 ? (args[2] ?? "").Trim() : "";
            System.Net.IPAddress parsedBoard;
            if (boardIp.Length == 0
                || !System.Net.IPAddress.TryParse(boardIp, out parsedBoard))
            {
                LogHelperLine("ENF firewall helper: the board's address is missing or invalid ('"
                    + boardIp + "') — an any-host rule is refused.");
                return ExitBadBoardAddress;
            }

            string failure = FirewallGate.TryAddInboundUdpRule(rulePort, boardIp);
            if (failure != null)
            {
                LogHelperLine("ENF firewall helper: could not add the rule — " + failure);
                return ExitRuleFailed;
            }
            LogHelperLine("ENF firewall helper: inbound UDP " + rulePort
                + " is now allowed for the ENF board stream — scoped to THIS app and the board at "
                + boardIp + " (the firewall stays ON).");
            return ExitOk;
        }

        /// <summary>One honest line, best-effort: the child initialises
        /// nothing (no Log.Init), so this writes straight to the app's
        /// own log directory. A locked file is not worth a crash — the
        /// exit code still carries the verdict.</summary>
        private static void LogHelperLine(string line)
        {
            try
            {
                string path = Path.Combine(Enf.OcsFFT.Core.AppPaths.LogDir(),
                    "firewall-helper.log");
                File.AppendAllText(path,
                    DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)
                    + " " + line + Environment.NewLine);
            }
            catch (Exception)
            {
                // the exit code is the verdict; the log line is a courtesy
            }
        }
    }
}
